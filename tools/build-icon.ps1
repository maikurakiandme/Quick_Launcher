# Build the Quick Launcher app icon from the SVG source of truth.
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File tools/build-icon.ps1
#
# Source of truth : QuickLauncher.Wpf/assets/icon.svg   (hand-authored, 1024x1024, transparent)
# Outputs          : QuickLauncher.Wpf/app.ico         (multi-size: 16/24/32/48/64/128/256)
#                    QuickLauncher.Wpf/assets/icon-*.png (per-size PNG for reference)
#                    shots/icon/preview-*.png           (light / dark / size strip previews)
#
# NOTE: this script is intentionally ASCII-only. PowerShell 5.1 reads .ps1 files
# as ANSI, and non-ASCII bytes get mangled.

[CmdletBinding()]
param(
    [string]$Svg = "",
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
if (-not $Svg)  { $Svg   = Join-Path $root "QuickLauncher.Wpf\assets\icon.svg" }
if (-not $OutDir) { $OutDir = Join-Path $root "QuickLauncher.Wpf\assets" }

$ico     = Join-Path $root "QuickLauncher.Wpf\app.ico"
$preview = Join-Path $root "shots\icon"

if (-not (Test-Path $Svg)) { throw "SVG source not found: $Svg" }

$magick = Get-Command magick -ErrorAction SilentlyContinue
if (-not $magick) { throw "ImageMagick 'magick' not found in PATH." }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
New-Item -ItemType Directory -Force -Path $preview | Out-Null

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$master = Join-Path $OutDir "icon-1024.png"

Write-Host "[1/4] Rendering SVG -> 1024px master"
& magick -background none $Svg -resize 1024x1024 $master
if ($LASTEXITCODE -ne 0) { throw "magick failed to render the SVG." }

Write-Host "[2/4] Rendering per-size PNGs"
foreach ($s in $sizes) {
    $out = Join-Path $OutDir ("icon-{0}.png" -f $s)
    & magick $master -resize ("{0}x{0}" -f $s) -strip -define png:color-type=6 $out
    if ($LASTEXITCODE -ne 0) { throw "magick failed to render $out" }
}

Write-Host "[3/4] Packing ICO ($($sizes -join '/'))"
& magick $master -define "icon:auto-resize=$($sizes -join ',')" -strip $ico
if ($LASTEXITCODE -ne 0) { throw "magick failed to write $ico" }

Write-Host "[4/4] Building previews"
# Large preview on a light background
& magick $master -background "#F3F3F3" -flatten (Join-Path $preview "preview-light.png")
# Large preview on a dark background (taskbar in dark mode)
& magick $master -background "#1F1F1F" -flatten (Join-Path $preview "preview-dark.png")
# Size strip, upscaled with nearest neighbour so pixel-level detail is visible
$strip = @()
foreach ($s in @(16, 24, 32, 48, 64, 128)) {
    $tmp = Join-Path $preview ("_strip-{0}.png" -f $s)
    & magick $master -resize ("{0}x{0}" -f $s) -filter point -resize 256x256 $tmp
    $strip += $tmp
}
$stripOut = Join-Path $preview "preview-sizes.png"
$stripTmp = Join-Path $preview "_strip-all.png"
Write-Host ('strip count=' + $strip.Count)
& magick $strip +append $stripTmp
& magick identify $stripTmp
& magick $stripTmp +repage -background "#F3F3F3" -flatten $stripOut
Remove-Item $stripTmp -ErrorAction SilentlyContinue
foreach ($s in @(16, 24, 32, 48, 64, 128)) {
    Remove-Item (Join-Path $preview ("_strip-{0}.png" -f $s)) -ErrorAction SilentlyContinue
}

Write-Host ""
Write-Host "Done."
& magick identify $ico | ForEach-Object { Write-Host "  $_" }
