param(
  [string]$Exe = "QuickLauncher.Wpf\bin\Release\net10.0-windows\QuickLauncher.exe",
  [int]$Rounds = 5,
  [int]$ExpectedTabs = 3,
  # Folder names (localized display names) expected as tab titles.
  # Used to tell "this window is the one we just opened" apart from
  # Explorer windows the user already had open.
  [string[]]$ExpectTitles = @()
)

# NOTE: keep this file ASCII-only - Windows PowerShell 5.1 reads .ps1 as ANSI
# and non-ASCII characters would break parsing.
#
# End-to-end launch benchmark.
#   1. Start the app, wait for its window.
#   2. Click "Launch" via UI Automation.
#   3. Wait until Explorer shows <ExpectedTabs> tabs.
#   4. Report the elapsed time.
#
# Also reports the tab titles, so a run that "finished fast but opened the
# wrong folders" is visible instead of silently counted as a success.

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

$exePath = if ([System.IO.Path]::IsPathRooted($Exe)) { $Exe } else { Join-Path (Get-Location) $Exe }
if (-not (Test-Path $exePath)) { throw "Executable not found: $exePath" }

function Get-CabinetWindows {
  $condition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::ClassNameProperty, "CabinetWClass")
  return [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
    [System.Windows.Automation.TreeScope]::Children, $condition)
}

function Get-TabTitles($window) {
  $viewCondition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::ClassNameProperty, "Microsoft.UI.Xaml.Controls.TabView")
  $view = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $viewCondition)
  if ($null -eq $view) { return @() }

  $itemCondition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
    [System.Windows.Automation.ControlType]::TabItem)

  $titles = @()
  foreach ($item in $view.FindAll([System.Windows.Automation.TreeScope]::Descendants, $itemCondition)) {
    $titles += $item.Current.Name
  }
  return $titles
}

$results = @()
$failures = 0
$titlesFile = Join-Path $env:TEMP ("ql-bench-" + [System.Diagnostics.Process]::GetCurrentProcess().Id + ".tsv")
Remove-Item -Force -ErrorAction SilentlyContinue $titlesFile

for ($round = 1; $round -le $Rounds; $round++) {
  # Remember the windows that existed BEFORE the launch, by handle.
  # A window we did not see before is the one the app just opened.
  $known = @(Get-CabinetWindows | ForEach-Object { $_.Current.NativeWindowHandle })

  $process = Start-Process -FilePath $exePath -PassThru
  Start-Sleep -Milliseconds 2500
  $process.Refresh()
  if ($process.HasExited) { throw "app exited early" }

  $root = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
  $buttonCondition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::AutomationIdProperty, "LaunchButton")
  $button = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $buttonCondition)
  if ($null -eq $button) { throw "LaunchButton not found" }

  $watch = [System.Diagnostics.Stopwatch]::StartNew()
  $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

  $maxTabs = 0
  $titles = @()
  $deadline = (Get-Date).AddSeconds(60)
  while ((Get-Date) -lt $deadline) {
    foreach ($window in @(Get-CabinetWindows)) {
      $handle = $window.Current.NativeWindowHandle
      if ($known -notcontains $handle) {
        $candidate = Get-TabTitles $window
        # Only windows the app opened count. Explorer reuses an existing
        # window when one is already showing the requested folder, so a
        # pre-existing window can show up here with the right title but
        # the wrong tab count - ignore anything below the expected count.
        if ($candidate.Count -ge $ExpectedTabs -and $candidate.Count -gt $maxTabs) {
          $maxTabs = $candidate.Count
          $titles = $candidate
        }
      }
    }
    if ($maxTabs -ge $ExpectedTabs) { break }
    Start-Sleep -Milliseconds 20
  }
  $watch.Stop()

  $ok = ($maxTabs -ge $ExpectedTabs)
  if ($ok -and $ExpectTitles.Count -gt 0) {
    # Every expected title must be present among the tab titles.
    foreach ($expected in $ExpectTitles) {
      if (-not ($titles -contains $expected)) { $ok = $false }
    }
  }
  if (-not $ok) { $failures++ }

  Add-Content -Path $titlesFile -Value ("{0}`t{1}`t{2}" -f $round, $watch.ElapsedMilliseconds, ($titles -join "|")) -Encoding UTF8
  Write-Host ("   titles(utf8): " + ($titles -join " | "))

  $results += $watch.ElapsedMilliseconds
  Write-Host ("round {0}: {1} ms, tabs={2}/{3} {4} titles=[{5}]" -f `
    $round, $watch.ElapsedMilliseconds, $maxTabs, $ExpectedTabs,
    $(if ($ok) { "OK" } else { "FAIL" }), ($titles -join ", "))

  Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue

  # Close the Explorer windows this round opened. Without this they pile up,
  # and every extra window makes the next round slower (more UI trees to walk
  # and more Explorer windows to enumerate) - the numbers stop being comparable.
  foreach ($window in @(Get-CabinetWindows)) {
    try { $window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { }
  }
  Start-Sleep -Milliseconds 600
}

$sorted = $results | Sort-Object
$median = $sorted[[int]($sorted.Count / 2)]
Write-Host ""
Write-Host ("median: {0} ms   min: {1} ms   max: {2} ms   failures: {3}/{4}" -f `
  $median, $sorted[0], $sorted[-1], $failures, $Rounds)

if ($failures -gt 0) { exit 1 }
