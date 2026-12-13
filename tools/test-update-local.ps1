param(
  # Keep the port free; 0 = pick one automatically
  [int]$Port = 0,
  [switch]$KeepWorkDir,
  # Self-contained (like the real MSI install) - exercises the runtime-identity check
  [switch]$SelfContained
)
# Offline end-to-end test of the in-app update.
#
# What it does:
#   1. publishes the app twice into temp dirs (version 1.0.0 = "installed", 1.0.1 = "new")
#   2. builds the release payload + app-manifest.json with the app itself
#   3. zips the payload and writes a fake GitHub "releases/latest" JSON
#   4. serves them from 127.0.0.1 with python http.server
#   5. runs the "installed" app, clicks 检查更新 -> 确定, and checks the files were replaced
#
# No network, no GitHub, no PowerShell script for the helper: the whole
# check-update -> download -> replace -> restart chain runs locally in seconds.
#
# NOTE: keep this file ASCII-only (Windows PowerShell 5.1 reads .ps1 as ANSI).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$work = Join-Path $env:TEMP ("ql-local-update-" + [guid]::NewGuid().ToString("N").Substring(0, 8))
$installDir = Join-Path $work "installed"
$newDir = Join-Path $work "new"
$serveDir = Join-Path $work "serve"
New-Item -ItemType Directory -Force -Path $installDir, $newDir, $serveDir | Out-Null

function Say($msg) { Write-Host ("[local-update] " + $msg) }

try {
    # ---------------------------------------------------------------- publish
    Say "publishing old version (1.0.0) -> installed"
    & dotnet publish (Join-Path $root "QuickLauncher.Wpf\QuickLauncher.Wpf.csproj") -c Release -r win-x64 --self-contained $(if ($SelfContained) { "true" } else { "false" }) -p:Version=1.0.0 -o $installDir --nologo -v q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "publish old failed" }

    Say "publishing new version (1.0.1) -> payload"
    & dotnet publish (Join-Path $root "QuickLauncher.Wpf\QuickLauncher.Wpf.csproj") -c Release -r win-x64 --self-contained $(if ($SelfContained) { "true" } else { "false" }) -p:Version=1.0.1 -o $newDir --nologo -v q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "publish new failed" }

    # --------------------------------------------------- manifest + payload zip
    Say "generating app-manifest.json"
    & (Join-Path $newDir "QuickLauncher.exe") --export-manifest $newDir | Out-Null
    $manifestPath = Join-Path $newDir "app-manifest.json"
    if (-not (Test-Path $manifestPath)) { throw "manifest not generated" }

    $manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
    $files = @($manifest.files | ForEach-Object { $_.name })
    Say ("payload files: " + ($files -join ", "))

    $zipPath = Join-Path $serveDir "QuickLauncher-1.0.1-app.zip"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::Open($zipPath, 'Create')
    try {
        foreach ($f in ($files + @("app-manifest.json"))) {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $newDir $f), $f) | Out-Null
        }
    }
    finally { $zip.Dispose() }
    if (-not (Test-Path $zipPath)) { throw "zip failed" }

    # ------------------------------------------------------- fake release JSON
    if ($Port -eq 0) {
        $listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
        $listener.Start()
        $Port = $listener.LocalEndpoint.Port
        $listener.Stop()
    }
    $base = "http://127.0.0.1:$Port"
    $size = (Get-Item $zipPath).Length

    $release = @"
{
  "tag_name": "v1.0.1",
  "html_url": "$base/releases",
  "prerelease": false,
  "assets": [
    {
      "name": "QuickLauncher-1.0.1-app.zip",
      "browser_download_url": "$base/QuickLauncher-1.0.1-app.zip",
      "size": $size
    }
  ]
}
"@
    New-Item -ItemType Directory -Force -Path (Join-Path $serveDir "releases") | Out-Null
    Set-Content -Path (Join-Path $serveDir "releases\latest") -Value $release -Encoding ASCII

    Say "starting local release server on $base"
    $server = Start-Process -FilePath "python" -ArgumentList "-m", "http.server", $Port, "--bind", "127.0.0.1", "--directory", $serveDir -PassThru -WindowStyle Hidden
    Start-Sleep -Seconds 2

    # ------------------------------------------------------------- run + drive
    $env:QUICKLAUNCHER_UPDATE_API = $base
    $app = Start-Process -FilePath (Join-Path $installDir "QuickLauncher.exe") -PassThru
    Start-Sleep -Seconds 5

    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public class LU {
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
  public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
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
}
"@
    function FindById($hwnd, $id) {
        $rootEl = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
        return $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    }

    $main = $app.MainWindowHandle
    if ($main -eq [IntPtr]::Zero) { throw "app window not found" }
    Say "opening settings"
    (FindById $main "SettingsButton").GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 2

    $settings = $null
    foreach ($w in [LU]::WindowsOfProcess([uint32]$app.Id)) { if ($w -ne $main) { $settings = $w; break } }
    if ($null -eq $settings) { throw "settings window not found" }

    Say "clicking check-update"
    (FindById $settings "CheckUpdateButton").GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

    function StatusText($hwnd) {
        $rootEl = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Text)
        $items = $rootEl.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
        $out = @()
        foreach ($i in $items) { if ($i.Current.Name) { $out += $i.Current.Name } }
        return ($out -join " | ")
    }

    $deadline = (Get-Date).AddSeconds(90)
    $confirmed = $false
    $lastStatus = ""
    while ((Get-Date) -lt $deadline -and -not $confirmed) {
        foreach ($w in [LU]::WindowsOfProcess([uint32]$app.Id)) {
            $btn = FindById $w "ConfirmButton"
            if ($null -ne $btn) {
                Say "confirm dialog found -> clicking"
                $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                $confirmed = $true
                break
            }
        }
        if (-not $confirmed) {
            $st = StatusText $settings
            if ($st -ne $lastStatus) { Say ("status: " + $st); $lastStatus = $st }
            Start-Sleep -Milliseconds 500
        }
    }
    if (-not $confirmed) { throw "confirm dialog never appeared" }

    Say "waiting for the helper to apply the update"
    Start-Sleep -Seconds 25

    # ------------------------------------------------------------------ assert
    $version = (Get-Item (Join-Path $installDir "QuickLauncher.dll")).VersionInfo.ProductVersion
    # 结果文件会被重启后的应用读走并改名成 .last.txt
    $lastPath = Join-Path $env:TEMP "QuickLauncher\quicklauncher-update-result.last.txt"
    $result = if (Test-Path $lastPath) { (Get-Content $lastPath -Raw).Trim() } else { "<none>" }

    Say ("installed version now: " + $version)
    Say ("result file: " + $result)

    $fail = $false
    if ($version -ne "1.0.1") { Say "FAIL: version is not 1.0.1"; $fail = $true }
    if ($result -ne "ok") { Say "FAIL: result file is not ok"; $fail = $true }
    if (Test-Path (Join-Path $installDir "QuickLauncher.dll.qlold")) { Say "FAIL: leftover .qlold"; $fail = $true }

    if ($fail) { exit 1 }
    Say "PASS: update applied locally, no network involved"
    exit 0
}
finally {
    Remove-Item Env:\QUICKLAUNCHER_UPDATE_API -ErrorAction SilentlyContinue
    Get-Process QuickLauncher -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    if ($server -and -not $server.HasExited) { $server.Kill() }
    if (-not $KeepWorkDir -and (Test-Path $work)) { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue }
}
