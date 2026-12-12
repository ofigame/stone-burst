# Level Art aile oynanış videosu (2026-12-12, K2). Önce kareler: tools/unity.ps1 test-play -Filter LevelArtVideo
# (Logs/levelart/<kod>/video/f_00000.jpg). Çıktı: Logs/levelart/<kod>/<kod>_oynanis.mp4 (1080x1920, 30 fps, sessiz),
# üstte aile kodu ve TASLAK notu.
param([string]$Code = "C01", [string]$Label = "")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $root "Logs\levelart\$Code"
$frames = Join-Path $dir 'video\f_%05d.jpg'
$out = Join-Path $dir "$($Code)_oynanis.mp4"
if (-not $Label) { $Label = "$Code - TASLAK gorseller (yalniz test)" }
$lf = Join-Path $dir 'label.txt'
[IO.File]::WriteAllText($lf, $Label, (New-Object Text.UTF8Encoding $false))
$lfx = ($lf -replace "\\", "/") -replace ":", "\:"
$font = 'C\:/Windows/Fonts/arialbd.ttf'
$vf = "drawtext=fontfile='$font':textfile='$lfx':fontsize=34:fontcolor=white:borderw=4:bordercolor=black@0.8:x=(w-text_w)/2:y=h-70"
& ffmpeg -loglevel error -y -framerate 30 -i $frames -vf $vf -c:v libx264 -pix_fmt yuv420p -crf 21 -preset medium $out
if ($LASTEXITCODE -ne 0) { throw "ffmpeg $Code" }
Write-Host "Video: $out"
