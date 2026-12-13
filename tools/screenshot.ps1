param(
  [string]$Exe = "QuickLauncher.Wpf\bin\Release\net10.0-windows\QuickLauncher.exe",
  [string]$Out = "shot.png",
  [int]$WaitMs = 3000,
  [switch]$FullScreen,
  # Click the settings gear (UI Automation) and screenshot that window instead
  [switch]$OpenSettings,
  # Click any button by its AutomationProperties.AutomationId, then screenshot
  # the window that popped up (dialogs)
  [string]$Click = "",
  # Expand the first ComboBox (to inspect the dropdown list)
  [switch]$ExpandCombo
)
# NOTE: keep this file ASCII-only - Windows PowerShell 5.1 reads .ps1 as ANSI
# and non-ASCII characters would break parsing.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public class Win32 {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
  [DllImport("user32.dll", CharSet = CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder s, int max);
  public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

  // All visible top-level windows that belong to the given process.
  public static List<IntPtr> WindowsOfProcess(uint targetPid) {
    var list = new List<IntPtr>();
    EnumWindows((h, l) => {
      if (!IsWindowVisible(h)) return true;
      uint pid; GetWindowThreadProcessId(h, out pid);
      if (pid == targetPid) list.Add(h);
      return true;
    }, IntPtr.Zero);
    return list;
  }

  public static string TitleOf(IntPtr h) {
    var sb = new StringBuilder(256);
    GetWindowText(h, sb, 256);
    return sb.ToString();
  }
}
"@
[Win32]::SetProcessDPIAware() | Out-Null
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$exePath = Join-Path $root $Exe
$p = Start-Process -FilePath $exePath -PassThru
Start-Sleep -Milliseconds $WaitMs
$p.Refresh()
if ($p.HasExited) { Write-Host "APP EXITED with code $($p.ExitCode)"; exit 1 }
$hwnd = $p.MainWindowHandle
Write-Host "hwnd=$hwnd"
if ($hwnd -ne [IntPtr]::Zero) {
  [Win32]::ShowWindow($hwnd, 5) | Out-Null
  [Win32]::SetForegroundWindow($hwnd) | Out-Null
  Start-Sleep -Milliseconds 900

  $target = $hwnd

  if ($OpenSettings -or $Click -ne "") {
    # Locate the button by AutomationId (ASCII, no localization issues)
    $rootEl = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $automationId = if ($Click -ne "") { $Click } else { "SettingsButton" }
    $cond = New-Object System.Windows.Automation.PropertyCondition(
      [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $automationId)
    $btn = $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($null -eq $btn) { Write-Host "BUTTON '$automationId' NOT FOUND" }
    else {
      $invoker = $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
      $invoker.Invoke()
      Start-Sleep -Milliseconds 1500
      # A modal dialog / the settings window is a separate top-level window
      foreach ($w in [Win32]::WindowsOfProcess([uint32]$p.Id)) {
        if ($w -ne $hwnd) { $target = $w; break }
      }
      [Win32]::ShowWindow($target, 5) | Out-Null
      [Win32]::SetForegroundWindow($target) | Out-Null
      Start-Sleep -Milliseconds 700
    }
  }

  if ($ExpandCombo) {
    $rootEl = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $cond = New-Object System.Windows.Automation.PropertyCondition(
      [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
      [System.Windows.Automation.ControlType]::ComboBox)
    $combo = $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($null -eq $combo) { Write-Host "COMBOBOX NOT FOUND" }
    else {
      $pattern = $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
      $pattern.Expand()
      Start-Sleep -Milliseconds 900
    }
  }

  if ($FullScreen) {
    $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $x = $bounds.X; $y = $bounds.Y; $w = $bounds.Width; $h = $bounds.Height
  } else {
    $r = New-Object Win32+RECT
    [Win32]::GetWindowRect($target, [ref]$r) | Out-Null
    $x = $r.Left; $y = $r.Top; $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
  }
  $bmp = New-Object System.Drawing.Bitmap $w, $h
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen((New-Object System.Drawing.Point $x, $y), [System.Drawing.Point]::Empty, (New-Object System.Drawing.Size $w, $h))
  $outPath = Join-Path $root $Out
  $bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  Write-Host "saved: $outPath ($w x $h)"
}
try { $p.Kill() } catch {}
