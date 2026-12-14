param(
  [string]$Exe = "QuickLauncher.Wpf\bin\Release\net10.0-windows\QuickLauncher.exe",
  [int]$WaitMs = 2500
)
# End-to-end check for the folder list: drag to reorder + double click to change path.
# NOTE: keep this file ASCII-only - Windows PowerShell 5.1 reads .ps1 as ANSI
# and non-ASCII characters would break parsing.
#
# It writes a throw-away folders.json next to the exe (backing the real one up),
# drives the app with synthetic mouse input and checks the resulting order.
# The real config is restored at the end.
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
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, IntPtr extra);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
  [DllImport("user32.dll", CharSet = CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder s, int max);
  public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

  public const uint LEFTDOWN = 0x0002, LEFTUP = 0x0004;

  public static void Click(int x, int y) {
    SetCursorPos(x, y);
    System.Threading.Thread.Sleep(120);
    mouse_event(LEFTDOWN, 0, 0, 0, IntPtr.Zero);
    System.Threading.Thread.Sleep(60);
    mouse_event(LEFTUP, 0, 0, 0, IntPtr.Zero);
  }

  public static void DoubleClick(int x, int y) {
    SetCursorPos(x, y);
    System.Threading.Thread.Sleep(120);
    for (int i = 0; i < 2; i++) {
      mouse_event(LEFTDOWN, 0, 0, 0, IntPtr.Zero);
      System.Threading.Thread.Sleep(40);
      mouse_event(LEFTUP, 0, 0, 0, IntPtr.Zero);
      System.Threading.Thread.Sleep(60);
    }
  }

  public static void DragStart(int x, int y) {
    SetCursorPos(x, y);
    System.Threading.Thread.Sleep(150);
    mouse_event(LEFTDOWN, 0, 0, 0, IntPtr.Zero);
    System.Threading.Thread.Sleep(200);
  }

  public static void DragMove(int x1, int y1, int x2, int y2) {
    for (int i = 1; i <= 10; i++) {
      int x = x1 + (x2 - x1) * i / 10;
      int y = y1 + (y2 - y1) * i / 10;
      SetCursorPos(x, y);
      System.Threading.Thread.Sleep(40);
    }
    System.Threading.Thread.Sleep(300);
  }

  public static void DragEnd() {
    mouse_event(LEFTUP, 0, 0, 0, IntPtr.Zero);
  }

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
$binDir = Split-Path -Parent $exePath
$cfgPath = Join-Path $binDir "folders.json"
$bakPath = Join-Path $binDir "folders.json.dragtest.bak"

$testConfig = @'
{
  "groups": [
    {
      "name": "dragtest",
      "folders": [
        { "path": "C:\\DragTest\\A" },
        { "path": "C:\\DragTest\\B" },
        { "path": "C:\\DragTest\\C" },
        { "path": "C:\\DragTest\\D" }
      ]
    }
  ],
  "activeGroup": "dragtest"
}
'@

if (Test-Path $cfgPath) { Copy-Item $cfgPath $bakPath -Force } else { Remove-Item $bakPath -ErrorAction SilentlyContinue }
Set-Content -Path $cfgPath -Value $testConfig -Encoding UTF8

function Get-Rows($rootEl) {
  $cond = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
    [System.Windows.Automation.ControlType]::DataItem)
  $items = $rootEl.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
  $rows = @()
  for ($i = 0; $i -lt $items.Count; $i++) {
    $item = $items[$i]
    # The row name is the object type - the visible path is a Text child.
    $textCond = New-Object System.Windows.Automation.PropertyCondition(
      [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
      [System.Windows.Automation.ControlType]::Text)
    $texts = $item.FindAll([System.Windows.Automation.TreeScope]::Descendants, $textCond)
    $label = ""
    for ($j = 0; $j -lt $texts.Count; $j++) {
      if ($texts[$j].Current.Name -ne "") { $label = $texts[$j].Current.Name; break }
    }
    $rows += [PSCustomObject]@{ Label = $label; Rect = $item.Current.BoundingRectangle }
  }
  return $rows
}

$fail = 0
try {
  $p = Start-Process -FilePath $exePath -PassThru
  Start-Sleep -Milliseconds $WaitMs
  $p.Refresh()
  if ($p.HasExited) { Write-Host "APP EXITED with code $($p.ExitCode)"; exit 1 }
  $hwnd = $p.MainWindowHandle
  [Win32]::ShowWindow($hwnd, 5) | Out-Null
  [Win32]::SetForegroundWindow($hwnd) | Out-Null
  Start-Sleep -Milliseconds 800

  $rootEl = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
  $rows = Get-Rows $rootEl
  $before = @($rows | ForEach-Object { $_.Label })
  Write-Host "before: $($before -join ' | ')"
  if ($before.Count -ne 4) { Write-Host "FAIL: expected 4 rows, got $($before.Count)"; $fail = 1 }

  # --- drag row 1 onto the lower half of row 3 -> row 1 becomes row 2 ---
  $rects = @($rows | ForEach-Object { $_.Rect })
  if ($rects.Count -ge 3) {
    $src = $rects[0]
    $dst = $rects[2]
    $x = [int]($src.Left + 60)
    $y1 = [int]($src.Top + $src.Height / 2)
    $y2 = [int]($dst.Top + $dst.Height * 0.75)
    [Win32]::DragStart($x, $y1)
    [Win32]::DragMove($x, $y1, $x, $y2)
    # screenshot while the drag is still running -> shows the drop indicator
    $shot = Join-Path $root "shot-drag-indicator.png"
    $wr = New-Object Win32+RECT
    [Win32]::GetWindowRect($hwnd, [ref]$wr) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap ($wr.Right - $wr.Left), ($wr.Bottom - $wr.Top)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen((New-Object System.Drawing.Point $wr.Left, $wr.Top), [System.Drawing.Point]::Empty, (New-Object System.Drawing.Size ($wr.Right - $wr.Left), ($wr.Bottom - $wr.Top)))
    $bmp.Save($shot, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Host "saved: $shot"
    [Win32]::DragEnd()
    Start-Sleep -Milliseconds 900
    $rows = Get-Rows $rootEl
    $after = @($rows | ForEach-Object { $_.Label })
    Write-Host "after:  $($after -join ' | ')"
    # dragged onto the lower half of row 3 -> it lands right after that row
    if ($after[2] -ne $before[0]) { Write-Host "FAIL: drag did not reorder"; $fail = 1 }
    else { Write-Host "OK: drag reordered the list" }
  }

  # --- double click a row -> the folder picker must open ---
  $rows = Get-Rows $rootEl
  $rects = @($rows | ForEach-Object { $_.Rect })
  if ($rects.Count -ge 1) {
    $r = $rects[0]
    [Win32]::DoubleClick([int]($r.Left + 60), [int]($r.Top + $r.Height / 2))
    Start-Sleep -Milliseconds 1800
    $dialogFound = $false
    foreach ($w in [Win32]::WindowsOfProcess([uint32]$p.Id)) {
      if ($w -ne $hwnd) { $dialogFound = $true; break }
    }
    if ($dialogFound) {
      Write-Host "OK: double click opened the folder picker"
      # close it again (ESC)
      [System.Windows.Forms.SendKeys]::SendWait("{ESC}")
      Start-Sleep -Milliseconds 800
    } else {
      Write-Host "FAIL: double click did not open a dialog"
      $fail = 1
    }
  }
}
finally {
  try { $p.Kill() } catch {}
  Start-Sleep -Milliseconds 400
  if (Test-Path $bakPath) { Move-Item $bakPath $cfgPath -Force }
  else { Remove-Item $cfgPath -ErrorAction SilentlyContinue }
}

if ($fail -ne 0) { Write-Host "RESULT: FAILED"; exit 1 }
Write-Host "RESULT: OK"
