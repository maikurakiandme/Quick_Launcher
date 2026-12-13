# Quick Launcher - SendKeys simulation
# No QTTabBar needed. Simulates Ctrl+T + path + Enter on native Win11 explorer.
# 1. Start explorer.exe with the first folder
# 2. For each remaining folder: Ctrl+T, type path, Enter

$ErrorActionPreference = "Continue"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$configPath = Join-Path $scriptDir "folders.json"
# Fresh clone has no folders.json -> fall back to the shipped sample (1:1 with MainViewModel.ResolveConfigPath)
if (-not (Test-Path $configPath)) {
    $configPath = Join-Path $scriptDir "folders.example.json"
}
$logPath = Join-Path $scriptDir "launcher.log"

"=== Quick Launcher (SendKeys) at $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') ===" | Out-File $logPath -Encoding UTF8

function Log($msg) {
    Write-Host $msg
    $msg | Out-File $logPath -Append -Encoding UTF8
}

# Win32 API (single-quoted here-string avoids PS evaluating [] as attributes)
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;

public class CabinetInfo {
    public IntPtr Hwnd;
    public uint Pid;
    public string Title;
}

public class Win32 {
    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool AllowSetForegroundWindow(uint dwProcessId);

    public const int SW_RESTORE = 9;

    // Enumerate all visible top-level windows with class CabinetWClass
    public static List<CabinetInfo> FindCabinetWindows() {
        var list = new List<CabinetInfo>();
        EnumWindows((hWnd, lParam) => {
            if (!IsWindowVisible(hWnd)) return true;
            var classBuf = new StringBuilder(256);
            GetClassName(hWnd, classBuf, 256);
            if (classBuf.ToString() != "CabinetWClass") return true;
            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);
            var titleBuf = new StringBuilder(512);
            GetWindowText(hWnd, titleBuf, 512);
            list.Add(new CabinetInfo {
                Hwnd = hWnd,
                Pid = pid,
                Title = titleBuf.ToString()
            });
            return true;
        }, IntPtr.Zero);
        return list;
    }
}
'@ -ErrorAction SilentlyContinue

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

# Tab counting via UI Automation - the Explorer tab bar is a XAML TabView.
# Needed because a Ctrl+T sent before the tab bar exists is silently swallowed.
# Keep in sync with ExplorerTabBar (C#).
function Get-TabCount([IntPtr]$hwnd) {
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
        if ($null -eq $root) { return -1 }
        $viewCond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ClassNameProperty,
            "Microsoft.UI.Xaml.Controls.TabView")
        $tabView = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $viewCond)
        $itemCond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::TabItem)
        if ($null -ne $tabView) {
            return $tabView.FindAll([System.Windows.Automation.TreeScope]::Descendants, $itemCond).Count
        }
        # No tab strip: count only tab-strip items (the ribbon also has TabItems)
        $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $itemCond)
        $n = 0
        foreach ($i in $all) { if ($i.Current.ClassName -eq "ListViewItem") { $n++ } }
        if ($n -gt 0) { return $n }
        return -2   # no tab bar (Windows 10 / tabs disabled)
    } catch {
        return -1   # unknown
    }
}

# Read config
if (-not (Test-Path $configPath)) {
    Log "[ERROR] Config not found: $configPath"
    return
}

try {
    $config = Get-Content $configPath -Raw -Encoding UTF8 | ConvertFrom-Json
} catch {
    Log "[ERROR] JSON parse failed: $_"
    return
}

# Determine active group's folders (v3 schema with v2 fallback for backward compat)
$folders = $null
if ($config.groups) {
    $activeName = $config.activeGroup
    $activeGroup = $config.groups | Where-Object { $_.name -eq $activeName } | Select-Object -First 1
    if (-not $activeGroup) { $activeGroup = $config.groups[0] }
    $folders = $activeGroup.folders
    Log "[INFO] Active group: $($activeGroup.name) ($($folders.Count) folders)"
} elseif ($config.folders) {
    # v2 schema: single anonymous group
    $folders = $config.folders
    Log "[INFO] v2 config detected, using single group"
}

if (-not $folders -or $folders.Count -eq 0) {
    Log "[WARN] No folders configured"
    return
}

# Normalize folder entries to plain path strings.
# v3 (written by the WPF app) stores objects: { "path": "C:\\..." }
# v2 / hand-written files store plain strings: "C:\\..."
# Keep in sync with MainViewModel (C#) - both must accept both shapes.
$paths = @(
    $folders | ForEach-Object {
        if ($_ -is [string]) { $_ }
        elseif ($_ -and ($_.PSObject.Properties.Name -contains 'path')) { $_.path }
        else { $null }
    } | Where-Object { $_ -and $_.Trim().Length -gt 0 }
)

# Expand %USERPROFILE% etc. and fix the legacy "YourName" placeholder.
# Keep in sync with PathExpander (C#) - the shipped template uses %USERPROFILE%
# so a fresh clone works for whoever runs it.
$profile = [Environment]::GetFolderPath('UserProfile')
$paths = @($paths | ForEach-Object {
    $p = [System.Environment]::ExpandEnvironmentVariables($_.Trim())
    if ($profile) {
        $p = [regex]::Replace($p, '(?<drive>[A-Za-z]:)?\\Users\\YourName', {
            param($m)
            $drive = $m.Groups['drive'].Value
            if (-not $drive) { return $profile }
            if ($profile.StartsWith($drive, [System.StringComparison]::OrdinalIgnoreCase)) { return $profile }
            return $drive + '\Users\' + [Environment]::UserName
        }, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }
    $p
})

if ($paths.Count -eq 0) {
    Log "[WARN] No folder paths found in config"
    return
}

Log "Folders to open as Tabs:"
foreach ($f in $paths) {
    # Keep in sync with PathRules (C#): network paths are refused on purpose
    # (they trigger SMB authentication) and relative paths are ambiguous.
    if ($f.StartsWith("\\") -or $f.StartsWith("//")) {
        Log "  [SKIP] $f  (network path - skipped on purpose)"
        continue
    }
    if (-not [System.IO.Path]::IsPathRooted($f)) {
        Log "  [SKIP] $f  (not an absolute path)"
        continue
    }
    $exists = Test-Path -LiteralPath $f
    if ($exists) { Log "  [OK]   $f" } else { Log "  [MISS] $f" }
}

$validFolders = @($paths | Where-Object {
    ($_ -notmatch '^\\\\') -and ($_ -notmatch '^//') -and [System.IO.Path]::IsPathRooted($_) -and (Test-Path -LiteralPath $_)
})
if ($validFolders.Count -eq 0) {
    Log "[ERROR] No valid folders to open"
    return
}
$tabCount = $validFolders.Count - 1
Log "Will open 1 window + $tabCount new tab(s)"

# SendKeys special-character escaping
function Escape-SendKeys([string]$text) {
    $r = $text
    $r = $r -replace '\+',  '{+}'
    $r = $r -replace '\^',  '{^}'
    $r = $r -replace '%',   '{%}'
    $r = $r -replace '~',   '{~}'
    $r = $r -replace '\(',  '{(}'
    $r = $r -replace '\)',  '{)}'
    $r = $r -replace '\{',  '{{}'
    $r = $r -replace '\}',  '}}'
    $r = $r -replace '\[',  '{[}'
    $r = $r -replace '\]',  '{]}'
    return $r
}

# Start first explorer (do NOT use -PassThru; explorer double-forks, MainWindowHandle ends up empty)
# Remember the Explorer windows that already exist: without this we would grab
# the FIRST CabinetWClass window on the desktop, which is often an unrelated
# window the user already had open. Keep in sync with ExplorerLauncher (C#).
$knownHwnds = @{}
foreach ($c in [Win32]::FindCabinetWindows()) { $knownHwnds[[string]$c.Hwnd] = $true }

$firstFolder = $validFolders[0]
Log ""
Log "[1] Starting first explorer: $firstFolder"
Start-Process -FilePath (Join-Path $env:WINDIR "explorer.exe") -ArgumentList "`"$firstFolder`""

# Allow ourselves to take foreground (helps SetForegroundWindow succeed in Win11)
[Win32]::AllowSetForegroundWindow([uint32][System.Diagnostics.Process]::GetCurrentProcess().Id) | Out-Null

# Wait for explorer to fully load (Win11 25H2 is slower; give 4s baseline)
Log "[2] Waiting 4s for explorer to load..."
Start-Sleep -Milliseconds 4000

# Find the new explorer window by enumerating all CabinetWClass windows
Log "[3] Finding explorer window (CabinetWClass enumeration)..."
$hwnd = [System.IntPtr]::Zero
$foundPid = 0
$foundTitle = ""
$leaf = Split-Path $firstFolder -Leaf
for ($retry = 0; $retry -lt 30; $retry++) {
    $cabinets = [Win32]::FindCabinetWindows()
    if ($cabinets.Count -gt 0) {
        $target = $null

        # 1) a window that did not exist before this launch
        foreach ($c in $cabinets) {
            if (-not $knownHwnds.ContainsKey([string]$c.Hwnd)) { $target = $c; break }
        }
        if ($target) {
            Log "    Found new explorer window (was not open before)."
        } else {
            # 2) an already open window showing the folder we asked for
            if ($leaf) {
                foreach ($c in $cabinets) {
                    if ($c.Title -like "*$leaf*") { $target = $c; break }
                }
                if ($target) { Log "    Reusing existing explorer window showing '$leaf'." }
            }
            # 3) last resort: the first window (the new one may still be starting)
            if (-not $target -and $retry -ge 3) {
                $target = $cabinets[0]
                Log "    [WARN] No new window appeared - falling back to the first explorer window."
            }
        }

        if ($target) {
            $hwnd = $target.Hwnd
            $foundPid = $target.Pid
            $foundTitle = $target.Title
            break
        }
    }
    Log "    Retry $retry - no CabinetWClass yet, waiting 1s..."
    Start-Sleep -Milliseconds 1000
}
Log "    Window handle: $hwnd  PID: $foundPid  Title: $foundTitle"
if ($hwnd -eq [System.IntPtr]::Zero) {
    Log "[ERROR] Could not find CabinetWClass window. Explorer failed to start?"
    return
}

# Bring to foreground
Log "[4] Bringing window to foreground"
[Win32]::ShowWindow($hwnd, [Win32]::SW_RESTORE) | Out-Null
[Win32]::BringWindowToTop($hwnd) | Out-Null
[Win32]::SetForegroundWindow($hwnd) | Out-Null
Start-Sleep -Milliseconds 800

$fgHwnd = [Win32]::GetForegroundWindow()
if ($fgHwnd -eq $hwnd) {
    Log "    OK - explorer is in foreground"
} else {
    Log "    [WARN] Explorer NOT in foreground (got $fgHwnd, want $hwnd)"
    Log "            SendKeys may not work. Please click explorer window once."
}

# Wait until the tab bar exists - a Ctrl+T sent earlier is swallowed by Explorer
# and the folder lands in the current tab instead of a new one.
$waited = 0
while ($waited -lt 15000) {
    $tabCount = Get-TabCount $hwnd
    if ($tabCount -eq -2) {
        Log "    [INFO] This Explorer window has no tab bar (Windows 10?) - folders will open in separate windows."
        break
    }
    if ($tabCount -gt 0) {
        Log "    Tab bar ready ($tabCount tab(s))."
        break
    }
    if ($waited -eq 0) { Log "    Waiting for the Explorer tab bar to appear..." }
    Start-Sleep -Milliseconds 500
    $waited += 500
}

# Add remaining folders as new Tabs
for ($i = 1; $i -lt $validFolders.Count; $i++) {
    $folder = $validFolders[$i]
    Log ""
    Log "[5.$i] Adding new Tab: $folder"

    # Re-foreground
    [Win32]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 200

    # Ctrl+T (new tab)
    Log "      Sending Ctrl+T..."
    $tabsBefore = Get-TabCount $hwnd
    [System.Windows.Forms.SendKeys]::SendWait("^t")
    Start-Sleep -Milliseconds 800

    # Verify the tab really appeared; retry when Explorer swallowed the key.
    if ($tabsBefore -ge 0) {
        $added = $false
        for ($attempt = 0; $attempt -le 3; $attempt++) {
            Start-Sleep -Milliseconds 300
            $tabsAfter = Get-TabCount $hwnd
            if ($tabsAfter -lt 0 -or $tabsAfter -gt $tabsBefore) { $added = $true; break }
            if ($attempt -lt 3) {
                Log "      [WARN] The new tab did not appear - retrying..."
                [Win32]::SetForegroundWindow($hwnd) | Out-Null
                Start-Sleep -Milliseconds 200
                $tabsBefore = Get-TabCount $hwnd
                [System.Windows.Forms.SendKeys]::SendWait("^t")
                Start-Sleep -Milliseconds 800
            }
        }
        if (-not $added) { Log "      [WARN] Could not create a new tab - the folder may land in the current tab." }
    }

    # Ctrl+L (force focus into address bar - otherwise SendKeys routes to Cortana)
    Log "      Sending Ctrl+L (focus address bar)..."
    [System.Windows.Forms.SendKeys]::SendWait("^l")
    Start-Sleep -Milliseconds 400

    # Paste path via clipboard (avoids Chinese IME intercepting `\` as `,`)
    # Capture ALL clipboard formats, not just text: the user may have copied
    # files or an image that must survive this launch. Keep in sync with
    # ClipboardService (C#).
    $savedClip = $null
    $savedClipData = $null
    try {
        $src = [System.Windows.Forms.Clipboard]::GetDataObject()
        if ($null -ne $src) {
            $dst = New-Object System.Windows.Forms.DataObject
            $copied = $false
            foreach ($fmt in $src.GetFormats($false)) {
                try {
                    $data = $src.GetData($fmt, $false)
                    if ($null -ne $data) { $dst.SetData($fmt, $data); $copied = $true }
                } catch { }
            }
            if ($copied) { $savedClipData = $dst }
        }
        if ($null -eq $savedClipData -and [System.Windows.Forms.Clipboard]::ContainsText()) {
            $savedClip = [System.Windows.Forms.Clipboard]::GetText()
        }
    } catch { }
    try {
        $pasted = $false
        for ($try = 0; $try -lt 10; $try++) {
            try { [System.Windows.Forms.Clipboard]::SetText($folder); $pasted = $true; break } catch { Start-Sleep -Milliseconds 150 }
        }
        if ($pasted) {
            Start-Sleep -Milliseconds 100
            Log "      Pasting path (Ctrl+V)..."
            [System.Windows.Forms.SendKeys]::SendWait("^v")
            Start-Sleep -Milliseconds 300
        } else {
            # Clipboard is locked by another application: type the path instead
            # of aborting the whole launch.
            Log "      [WARN] Clipboard is busy - typing the path instead."
            [System.Windows.Forms.SendKeys]::SendWait((Escape-SendKeys $folder))
            Start-Sleep -Milliseconds 300
        }
    } finally {
        # Restore the original clipboard (all formats)
        try {
            if ($null -ne $savedClipData) {
                [System.Windows.Forms.Clipboard]::SetDataObject($savedClipData, $true)
            } elseif ($null -ne $savedClip) {
                [System.Windows.Forms.Clipboard]::SetText($savedClip)
            } else {
                [System.Windows.Forms.Clipboard]::Clear()
            }
        } catch { }
    }

    # Enter
    Log "      Sending Enter..."
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    Start-Sleep -Milliseconds 1500
}

# Final foreground
[Win32]::SetForegroundWindow($hwnd) | Out-Null
[Win32]::BringWindowToTop($hwnd) | Out-Null

Log ""
Log "===== Done ====="
Log "Requested: 1 window + $tabCount new tab(s)"
Log ""
Log "Verification checklist:"
Log "  [1] ONE explorer window?"
Log "  [2] Tab bar shows $($validFolders.Count) tabs?"
Log "  [3] Tab paths correct?"
Log ""
Log "If SendKeys lost focus, click explorer once and press Ctrl+T manually."
