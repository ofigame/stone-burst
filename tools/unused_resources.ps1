# 2026-11-29 (kullanıcı: "kullanılmayan sesleri, kullanılmayan herşeyi temizleyelim ki tertemiz güncel bir paket olsun"):
# Resources altındaki kullanılmayan varlıkların listesi. Bir varlık ancak ÜÇ koşul birden tutarsa "kullanılmıyor" sayılır:
#  1) Çalışma kaydında yok (Logs/res_log.txt: KATKAT_RES_LOG ile testler + bütün ekran yakalamaları; "klasör/*" LoadAll).
#  2) Adı (uzantısız) Assets/KatKat/Scripts altındaki hiçbir .cs dosyasında geçmiyor (dinamik yol parçaları dahil).
#  3) GUID'i başka hiçbir varlıkta (.asset .mat .prefab .unity .controller .anim .shadergraph .fontsettings .spriteatlas) geçmiyor.
# Çıktı: Logs/unused_resources.tsv (boyut, yol). Silmez.
param([string]$Log = 'Logs/res_log.txt')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot; Set-Location $root
$res = (Resolve-Path 'Assets/KatKat/Resources').Path
$used = New-Object 'System.Collections.Generic.HashSet[string]'
$wild = New-Object System.Collections.Generic.List[string]
foreach ($l in (Get-Content $Log)) { $l = $l.Trim(); if (!$l) { continue }; if ($l.EndsWith('/*')) { $wild.Add($l.Substring(0, $l.Length - 2)) } else { [void]$used.Add($l) } }
$code = (Get-ChildItem 'Assets/KatKat/Scripts' -Recurse -Filter *.cs | % { [IO.File]::ReadAllText($_.FullName) }) -join "`n"
$refExt = '.asset', '.mat', '.prefab', '.unity', '.controller', '.anim', '.shadergraph', '.fontsettings', '.spriteatlas', '.overrideController', '.playable', '.mixer'
$refText = (Get-ChildItem 'Assets' -Recurse -File | ? { $refExt -contains $_.Extension } | % { [IO.File]::ReadAllText($_.FullName) }) -join "`n"
$out = New-Object System.Collections.Generic.List[string]
foreach ($f in Get-ChildItem $res -Recurse -File | ? { $_.Extension -ne '.meta' }) {
  $rel = $f.FullName.Substring($res.Length + 1).Replace('\', '/')
  $noExt = $rel.Substring(0, $rel.Length - $f.Extension.Length)
  if ($used.Contains($noExt)) { continue }
  $dir = [IO.Path]::GetDirectoryName($noExt).Replace('\', '/')
  $wildHit = $false; foreach ($w in $wild) { if ($dir -eq $w -or $dir.StartsWith($w + '/')) { $wildHit = $true; break } }; if ($wildHit) { continue }
  $base = [IO.Path]::GetFileNameWithoutExtension($f.Name)
  if ($code.Contains($base)) { continue }
  $meta = $f.FullName + '.meta'
  if (Test-Path $meta) { $m = [regex]::Match([IO.File]::ReadAllText($meta), 'guid: ([0-9a-f]{32})'); if ($m.Success -and $refText.Contains($m.Groups[1].Value)) { continue } }
  $out.Add(("{0}`t{1}" -f $f.Length, $rel))
}
$out | Sort-Object { [long]($_.Split("`t")[0]) } -Descending | Set-Content 'Logs/unused_resources.tsv' -Encoding UTF8
$sum = ($out | % { [long]($_.Split("`t")[0]) } | Measure-Object -Sum).Sum
"{0} dosya, {1:N1} MB → Logs/unused_resources.tsv" -f $out.Count, ($sum / 1MB)
