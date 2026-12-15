param(
  [string]$Exe = "QuickLauncher.Wpf\bin\Release\net10.0-windows\QuickLauncher.exe",
  [string]$Out = "docs\screenshot-tabs.png",
  [int]$WaitMs = 3000,
  [int]$TimeoutMs = 20000,
  # Extra wait after the window appears so every tab finishes navigating
  [int]$SettleMs = 7000,
  # By default only the top banner (tab strip + address/command bar) is saved:
  # the Explorer navigation pane lists PERSONAL folder trees (OneDrive names
  # etc.), so a full-window shot must never go public. Use -FullWindow to keep
  # everything (only for private debugging then).
  [switch]$FullWindow
)
# Screenshot of the RESULT: one Explorer window with one tab per configured folder.
#
# Starts the app, clicks the Launch button (UI Automation), waits for a NEW
# Explorer window (CabinetWClass) to appear, brings it to the front and saves a
# PNG of that window. The Explorer window opened here is closed afterwards, so
# the script leaves the desktop as it found it.
#
# Run it with a folders.json that contains no personal paths first (the image
# shows whatever the folder list contains).
#
# NOTE: keep this file ASCII-only - Windows PowerShell 5.1 reads .ps1 as ANSI
# and non-ASCII characters would break parsing.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public class Win32Tabs {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll", CharSet = CharSet.Auto)] public static extern int GetClassName(IntPtr hWnd, StringBuilder s, int max);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hWnd);
  public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

  // All visible top-level windows of the given class (e.g. "CabinetWClass").
  public static List<IntPtr> VisibleOfClass(string className) {
    var list = new List<IntPtr>();
    EnumWindows((h, l) => {
      if (!IsWindowVisible(h)) return true;
      var sb = new StringBuilder(256);
      GetClassName(h, sb, 256);
      if (sb.ToString() == className) list.Add(h);
      return true;
    }, IntPtr.Zero);
    return list;
  }
}
"@
[Win32Tabs]::SetProcessDPIAware() | Out-Null
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$exePath = Join-Path $root $Exe

# Snapshot the Explorer windows that already exist - only a NEW one is ours.
$before = New-Object 'System.Collections.Generic.HashSet[IntPtr]'
foreach ($h in [Win32Tabs]::VisibleOfClass("CabinetWClass")) { [void]$before.Add($h) }

$p = Start-Process -FilePath $exePath -PassThru
Start-Sleep -Milliseconds $WaitMs
$p.Refresh()
if ($p.HasExited) { Write-Host "APP EXITED with code $($p.ExitCode)"; exit 1 }
$hwnd = $p.MainWindowHandle
if ($hwnd -eq [IntPtr]::Zero) { Write-Host "NO APP WINDOW"; try { $p.Kill() } catch {}; exit 1 }
[Win32Tabs]::ShowWindow($hwnd, 5) | Out-Null
[Win32Tabs]::SetForegroundWindow($hwnd) | Out-Null
Start-Sleep -Milliseconds 500

# Click Launch.
$appRoot = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
$cond = New-Object System.Windows.Automation.PropertyCondition(
  [System.Windows.Automation.AutomationElement]::AutomationIdProperty, "LaunchButton")
$btn = $appRoot.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
if ($null -eq $btn) { Write-Host "LaunchButton NOT FOUND"; try { $p.Kill() } catch {}; exit 1 }
$btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

# Wait for the new Explorer window to show up.
$newHwnd = [IntPtr]::Zero
$deadline = [DateTime]::UtcNow.AddMilliseconds($TimeoutMs)
while ([DateTime]::UtcNow -lt $deadline) {
  foreach ($h in [Win32Tabs]::VisibleOfClass("CabinetWClass")) {
    if (-not $before.Contains($h)) { $newHwnd = $h; break }
  }
  if ($newHwnd -ne [IntPtr]::Zero) { break }
  Start-Sleep -Milliseconds 500
}
if ($newHwnd -eq [IntPtr]::Zero) {
  Write-Host "NO NEW EXPLORER WINDOW within $TimeoutMs ms"
  try { $p.Kill() } catch {}
  exit 1
}

# Let the tabs settle (navigation is async), then capture the window.
Start-Sleep -Milliseconds $SettleMs
[Win32Tabs]::ShowWindow($newHwnd, 5) | Out-Null
[Win32Tabs]::SetForegroundWindow($newHwnd) | Out-Null
Start-Sleep -Milliseconds 700

$r = New-Object Win32Tabs+RECT
[Win32Tabs]::GetWindowRect($newHwnd, [ref]$r) | Out-Null
$x = $r.Left; $y = $r.Top; $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen((New-Object System.Drawing.Point $x, $y), [System.Drawing.Point]::Empty, (New-Object System.Drawing.Size $w, $h))
$g.Dispose()
if (-not $FullWindow) {
  # Crop the top banner. Toolbar heights are fixed in LOGICAL pixels, so the
  # crop height scales with the window DPI (GetDpiForWindow, 96 = 100%).
  $dpi = [Win32Tabs]::GetDpiForWindow($newHwnd)
  if ($dpi -eq 0) { $dpi = 96 }
  $stripH = [int](138 * $dpi / 96.0)
  if ($stripH -gt $bmp.Height) { $stripH = $bmp.Height }
  # Shave 3px/2px off the edges: DWM rounded corners make CopyFromScreen pick
  # up whatever window is behind at the corners, and the top row is shadow.
  $strip = $bmp.Clone([System.Drawing.Rectangle]::new(3, 2, $bmp.Width - 6, $stripH - 4), $bmp.PixelFormat)
  $bmp.Dispose()
  $bmp = $strip
}
$outPath = Join-Path $root $Out
$bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
$shotW = $bmp.Width; $shotH = $bmp.Height
$bmp.Dispose()
Write-Host "saved: $outPath ($shotW x $shotH)"

# Clean up: close the Explorer window we opened, then the app.
[void][Win32Tabs]::SendMessage($newHwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)  # WM_CLOSE
try { $p.Kill() } catch {}
