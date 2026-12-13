param(
  [string]$Exe = "QuickLauncher.Wpf\bin\Release\net10.0-windows\QuickLauncher.exe",
  [string]$Out = "shot-settings.png",
  [int]$WaitMs = 3000
)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public class Win32 {
  public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  public static List<IntPtr> WindowsOf(uint target) {
    var list = new List<IntPtr>();
    EnumWindows((h, l) => {
      uint pid; GetWindowThreadProcessId(h, out pid);
      if (pid == target && IsWindowVisible(h)) list.Add(h);
      return true;
    }, IntPtr.Zero);
    return list;
  }
  public static string Title(IntPtr h) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); return sb.ToString(); }
}
"@
[Win32]::SetProcessDPIAware() | Out-Null
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$p = Start-Process -FilePath (Join-Path $root $Exe) -PassThru
Start-Sleep -Milliseconds $WaitMs
$p.Refresh()
$hwnd = $p.MainWindowHandle
[Win32]::SetForegroundWindow($hwnd) | Out-Null
Start-Sleep -Milliseconds 700

# 点击「设置」按钮
$rootEl = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
$buttons = $rootEl.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
$target = $null
foreach ($b in $buttons) { if ($b.Current.Name -like "*设置*") { $target = $b; break } }
if ($target -eq $null) { Write-Host "settings button not found"; try { $p.Kill() } catch {}; exit 1 }
$target.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 1500

$shwnd = [IntPtr]::Zero
foreach ($h in [Win32]::WindowsOf([uint32]$p.Id)) {
  Write-Host ("window: " + [Win32]::Title($h))
  if ([Win32]::Title($h) -like "*设置*") { $shwnd = $h }
}
if ($shwnd -eq [IntPtr]::Zero) { Write-Host "settings window not found"; try { $p.Kill() } catch {}; exit 1 }
[Win32]::SetForegroundWindow($shwnd) | Out-Null
Start-Sleep -Milliseconds 700
$r = New-Object Win32+RECT
[Win32]::GetWindowRect($shwnd, [ref]$r) | Out-Null
$w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen((New-Object System.Drawing.Point $r.Left, $r.Top), [System.Drawing.Point]::Empty, (New-Object System.Drawing.Size $w, $h))
$outPath = Join-Path $root $Out
$bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Host "saved: $outPath ($w x $h)"
try { $p.Kill() } catch {}
