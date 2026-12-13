param(
  [string]$Exe = "QuickLauncher.Wpf\bin\Release\net10.0-windows\QuickLauncher.exe",
  # On  = autoExitAfterLaunch = true  -> the app must close itself after the launch
  # Off = autoExitAfterLaunch = false -> the app must stay open
  [ValidateSet("On", "Off")]
  [string]$Mode = "On",
  [int]$TimeoutSec = 90
)
# NOTE: keep this file ASCII-only - Windows PowerShell 5.1 reads .ps1 as ANSI
# and non-ASCII characters would break parsing.
#
# End-to-end check of the "quit after the tabs are opened" feature:
#   On  -> start the app, click Launch, expect the process to exit by itself
#   Off -> same, but the app has to stay alive
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$exePath = Join-Path $root $Exe
$dir = Split-Path -Parent $exePath
$settingsPath = Join-Path $dir "settings.json"

# Back up the existing settings so the test never eats the user's config.
$backup = $null
if (Test-Path $settingsPath) {
  $backup = $settingsPath + ".autexit-backup"
  Copy-Item $settingsPath $backup -Force
}

function Write-Settings([bool]$autoExit) {
  # JSON booleans must be lowercase - "True" would make the whole file invalid
  # and the app would silently fall back to the defaults.
  $flag = $autoExit.ToString().ToLowerInvariant()
  $json = "{`n  `"theme`": `"System`",`n  `"autoLaunchOnStartup`": false,`n  `"checkUpdateOnStartup`": false,`n  `"autoExitAfterLaunch`": $flag`n}`n"
  Set-Content -Path $settingsPath -Value $json -Encoding ASCII
}

function Invoke-Launch($proc) {
  $rootEl = [System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
  $cond = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::AutomationIdProperty, "LaunchButton")
  $btn = $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
  if ($null -eq $btn) { throw "LaunchButton not found (UI Automation)" }
  $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

try {
  $autoExit = ($Mode -eq "On")
  Write-Settings $autoExit
  Write-Host "mode=$Mode (autoExitAfterLaunch=$autoExit)"

  $proc = Start-Process -FilePath $exePath -PassThru
  Start-Sleep -Milliseconds 3500
  $proc.Refresh()
  if ($proc.HasExited) { throw "app exited before the launch ($($proc.ExitCode))" }

  Invoke-Launch $proc
  Write-Host "launch clicked, waiting for the app to finish..."

  $deadline = (Get-Date).AddSeconds($TimeoutSec)
  $exited = $false
  while ((Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    $proc.Refresh()
    if ($proc.HasExited) { $exited = $true; break }
  }

  if ($autoExit) {
    if ($exited) {
      Write-Host "PASS: the app closed itself after the launch (exit code $($proc.ExitCode))"
      exit 0
    }
    Write-Host "FAIL: the app is still running after $TimeoutSec seconds"
    exit 1
  }
  else {
    if ($exited) {
      Write-Host "FAIL: the app closed itself although auto-exit is off"
      exit 1
    }
    Write-Host "PASS: the app stayed open (auto-exit is off)"
    exit 0
  }
}
finally {
  try { if (-not $proc.HasExited) { $proc.Kill() } } catch {}
  if ($null -ne $backup) {
    Move-Item $backup $settingsPath -Force
  }
  elseif (Test-Path $settingsPath) {
    Remove-Item $settingsPath -Force
  }
}
