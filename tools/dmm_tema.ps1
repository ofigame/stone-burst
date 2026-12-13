# Drop, Match & Move prototip teması: Logs/oyun_yazarligi/varliklar parçalarından Resources/DropThemes/dmm (yalnız Test listesi).
param([string]$V = "Logs/oyun_yazarligi/varliklar", [string]$O = "Assets/KatKat/Resources/DropThemes/dmm")
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path .).Path
$V = Join-Path $root $V; $O = Join-Path $root $O
New-Item -ItemType Directory -Force $O, (Join-Path $O 'stones') | Out-Null
function Load([string]$p) { [System.Drawing.Bitmap]::FromFile((Join-Path $V $p)) }
function New-Canvas([int]$w, [int]$h) { $b = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb); $g = [System.Drawing.Graphics]::FromImage($b); $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.SmoothingMode = 'AntiAlias'; return @($b, $g) }
function Save($b, [string]$n) { $b.Save((Join-Path $O $n), [System.Drawing.Imaging.ImageFormat]::Png) }
function New-Rf([float]$x, [float]$y, [float]$w, [float]$h) { New-Object System.Drawing.RectangleF $x, $y, $w, $h }
function Draw($g, $img, $dst, $src) { $g.DrawImage($img, $dst, $src, [System.Drawing.GraphicsUnit]::Pixel) }
function Fit($g, $img, [float]$x, [float]$y, [float]$w, [float]$h) { $k = [Math]::Min($w / $img.Width, $h / $img.Height); $dw = $img.Width * $k; $dh = $img.Height * $k; Draw $g $img (New-Rf ($x + ($w - $dw) / 2) ($y + ($h - $dh) / 2) $dw $dh) (New-Rf 0 0 $img.Width $img.Height) }
# Yatay 3 dilim: uçlar oranı korur, orta uzar.
function Slice3($g, $img, [float]$x, [float]$y, [float]$w, [float]$h, [float]$cap) {
  $k = $h / $img.Height; $c = $cap * $k; $iw = $img.Width; $ih = $img.Height
  Draw $g $img (New-Rf $x $y $c $h) (New-Rf 0 0 $cap $ih)
  Draw $g $img (New-Rf ($x + $c) $y ($w - 2 * $c) $h) (New-Rf $cap 0 ($iw - 2 * $cap) $ih)
  Draw $g $img (New-Rf ($x + $w - $c) $y $c $h) (New-Rf ($iw - $cap) 0 $cap $ih)
}
# Arka plan (içe aktarıcı en çok 1024).
$a = [System.Drawing.Bitmap]::FromFile((Join-Path $V 'arka/arka_plan_1080x2340.png')); $c = New-Canvas 473 1024; Draw $c[1] $a (New-Rf 0 0 473 1024) (New-Rf 0 0 $a.Width $a.Height); Save $c[0] 'bg.png'
# Taşlar (LayerColor: coral, blue, yellow, purple, green, navy ← kırmızı, mavi, altın, mor, turkuaz, buz mavisi).
$map = @{ coral = '01'; blue = '02'; yellow = '06'; purple = '03'; green = '04'; navy = '05' }
foreach ($k in $map.Keys) { $s = Load "tas2/tas_$($map[$k]).png"; $c = New-Canvas 256 256; Fit $c[1] $s 4 4 248 248; Save $c[0] "stones/stone_$k.png" }
# Karo: beyaz hücre gövdesi (148 × 152, sol üst 8,6) 164 × 172 görselde.
$t = Load 'tahta/tahta_02.png'; $c = New-Canvas 164 172; Draw $c[1] $t (New-Rf 4 2 156 160) (New-Rf 0 0 $t.Width $t.Height); Save $c[0] 'tile_empty.png'
# Çerçeve (ChatGPT konsepti): dört yanı yuvarlak köşeli bant; dışta altın kenar, mor gövde, içte ince altın çizgi. 600 × 800, bant 36 px.
$c = New-Canvas 600 800; $g = $c[1]
function RR([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) { $p = New-Object System.Drawing.Drawing2D.GraphicsPath; $d = 2 * $r; $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90); $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90); $p.CloseFigure(); return $p }
$outer = RR 1 1 598 798 46; $inner = RR 36 36 528 728 14
$gold = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point 0, 800), ([System.Drawing.Color]::FromArgb(255, 255, 214, 92)), ([System.Drawing.Color]::FromArgb(255, 214, 140, 30))
$g.FillPath($gold, $outer)
$mid = RR 6 6 588 788 41; $pur = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point 0, 800), ([System.Drawing.Color]::FromArgb(255, 140, 84, 214)), ([System.Drawing.Color]::FromArgb(255, 96, 48, 170)); $g.FillPath($pur, $mid)
$hl = RR 9 9 582 782 38; $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(110, 255, 255, 255)), 2), $hl)
$il = RR 32 32 536 736 17; $g.FillPath($gold, $il)
$g.CompositingMode = 'SourceCopy'; $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0, 0, 0, 0))), $inner); $g.CompositingMode = 'SourceOver'
Save $c[0] 'frame.png'
# Üst bölge zemini (ChatGPT: dalgalı iç katman, altta hafif oval altın kenar); içe aktarıcı sınırı 1024.
$s = Load 'ustzemin/ustzemin_01.png'; $c = New-Canvas 1024 362; Draw $c[1] $s (New-Rf 0 0 1024 362) (New-Rf 0 0 $s.Width $s.Height); Save $c[0] 'topbg.png'
# Görevler / yıldız kutusu (9 dilim) ve enerji parçaları.
$s = Load 'ust/ust_02.png'; $c = New-Canvas 234 235; Draw $c[1] $s (New-Rf 0 0 234 235) (New-Rf 0 0 $s.Width $s.Height); Save $c[0] 'goalbox.png'
foreach ($p in @(@('ust/ust_09.png', 'energy_frame.png'), @('ust/ust_10.png', 'energy_on.png'), @('ust/ust_11.png', 'energy_off.png'), @('ust/ust_12.png', 'bolt.png'), @('alt/alt_04.png', 'gear.png'), @('alt/alt_05.png', 'b_hammer.png'), @('alt/alt_06.png', 'b_bomb.png'), @('alt/alt_07.png', 'b_rocket.png'), @('alt/alt_08.png', 'b_prism.png'), @('alt/alt_09.png', 'b_shovel.png'), @('alt/alt_10.png', 'b_plus.png'), @('alt/alt_11.png', 'badge_worker.png'), @('alt/alt_12.png', 'badge_snake.png'))) { $s = Load $p[0]; $c = New-Canvas $s.Width $s.Height; Draw $c[1] $s (New-Rf 0 0 $s.Width $s.Height) (New-Rf 0 0 $s.Width $s.Height); Save $c[0] $p[1] }
# Üst: duraklat, hamle kutusu, yıldızlar, görev yuvası, üst panel.
foreach ($p in @(@('ust/ust_04.png', 'pause.png', 166, 166), @('ust/ust_03.png', 'moves.png', 166, 170), @('ust/ust_02.png', 'goalslot.png', 136, 136), @('alt/alt_02.png', 'socket.png', 138, 132))) { $s = Load $p[0]; $c = New-Canvas $p[2] $p[3]; Fit $c[1] $s 0 0 $p[2] $p[3]; Save $c[0] $p[1] }
$st = Load 'ust/ust_08.png'; foreach ($n in @(@('star0.png', 108), @('star1.png', 98), @('star2.png', 98))) { $c = New-Canvas $n[1] 75; Fit $c[1] $st 0 0 $n[1] 75; Save $c[0] $n[0] }
$s = Load 'ust/ust_01.png'; $c = New-Canvas 497 198; Draw $c[1] $s (New-Rf 0 0 497 198) (New-Rf 0 0 $s.Width $s.Height); Save $c[0] 'toppanel.png'
# Yıldız çubuğu: oluk izi (32,58)-(605,104) üstünde 3 dilimli ust_05.
$s = Load 'ust/ust_05.png'; $c = New-Canvas 638 140; Slice3 $c[1] $s 14 44 610 74 55; Save $c[0] 'bar.png'
# Dolgu: pembe-mor yuvarlak çubuk (9 dilim 22).
$c = New-Canvas 64 44; $g = $c[1]; $path = New-Object System.Drawing.Drawing2D.GraphicsPath; $path.AddArc(1, 1, 42, 42, 90, 180); $path.AddArc(21, 1, 42, 42, 270, 180); $path.CloseFigure()
$br = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point 0, 44), ([System.Drawing.Color]::FromArgb(255, 255, 120, 245)), ([System.Drawing.Color]::FromArgb(255, 176, 40, 214)); $g.FillPath($br, $path)
$hi = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(110, 255, 255, 255)); $g.FillEllipse($hi, 12, 6, 40, 10); Save $c[0] 'fill.png'
# Alt panel 1080 × 250 (3 dilim, kenar payı 280 ile aynı görünür).
$s = Load 'alt/alt_01.png'; $c = New-Canvas 1080 250; Slice3 $c[1] $s 0 0 1080 250 70; Save $c[0] 'base.png'
# Aşağı ok: yeşil ok 90° döndürülür.
$s = Load 'tahta/tahta_11.png'; $s.RotateFlip([System.Drawing.RotateFlipType]::Rotate90FlipNone); $c = New-Canvas 120 110; Fit $c[1] $s 0 0 120 110; Save $c[0] 'chevron.png'
# Maskot ifadeleri.
foreach ($i in 1..8) { $s = Load ('maskot/maskot_{0:00}.png' -f $i); $c = New-Canvas 300 360; Fit $c[1] $s 0 0 300 360; Save $c[0] ('mascot{0}.png' -f $i) }
"tamam"

# 2026-12-13 prototip B: baretli çocuk işçi (isci2 01–10), görev kasası (ozel 09), kasa hedefi halkası (ozel 10).
foreach ($i in 1..10) { $s = Load ('isci2/isci_{0:00}.png' -f $i); $c = New-Canvas 240 360; Fit $c[1] $s 0 0 240 360; Save $c[0] ('kid{0}.png' -f $i) }
# Arka plaka (yarı saydam kare) 3D malzemede pembe saçak yapıyor: kasanın kendisi kırpılır.
$s = Load 'ozel/ozel_09.png'; $m = [int]($s.Width * 0.075); $c = New-Canvas 256 256; Draw $c[1] $s (New-Rf 0 0 256 256) (New-Rf $m $m ($s.Width - 2 * $m) ($s.Height - 2 * $m)); Save $c[0] 'taskcrate.png'
$s = Load 'ozel/ozel_10.png'; $c = New-Canvas 256 256; Fit $c[1] $s 0 0 256 256; Save $c[0] 'target.png'
