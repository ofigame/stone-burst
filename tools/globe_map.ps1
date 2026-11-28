# 2026-11-28 küre harita (kullanıcı: "haritamızın görsellerini bunlarla değiştirmeni istiyorum ... bir küre üzerinde küreyi
# çeviriyormuşum gibi"; "bir görseli 2 defa kullan art arda"; "bölüm noktaları sadece yollarda olacak köprülerde olmayacak").
# Kaynak: docs/varliklar/gorseller/harita/yeni/*.png (942×1670, üstte ve altta köprü, aralarında S yol).
# Çıktı: Assets/KatKat/Resources/PremiumV6/globe/g0..g8.png (1080 genişlik) ve globe-path.txt:
#   satır 1: "<parça sayısı> <yükseklik px (1080 genişlikte)> <adım px>"
#   her parça: "P <ad> <yolÜst px> <yolAlt px> <üstRenk r g b> <altRenk r g b>" (px: üstten, 1080 genişlikte),
#   ardından yolÜst..yolAlt arası her <adım> satırda yolun orta x'i (0..1). Renkler: ek yeri renk geçişi için kenar ortalaması.
# Kontrol görselleri: Logs/globe_map/<ad>-kontrol.png (kırmızı orta çizgi, sarı yol sınırları).
param([string]$Src = 'docs/varliklar/gorseller/harita/yeni')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class GlobeTrace
{
    public static byte[] Pixels(Bitmap b, out int stride)
    {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        stride = d.Stride;
        var buf = new byte[stride * b.Height];
        Marshal.Copy(d.Scan0, buf, 0, buf.Length);
        b.UnlockBits(d);
        return buf;
    }
    // Yol yüzeyi: açık bej/şeftali taş (sarı-turuncu kenar ve koyu tahta değil).
    static bool Road(byte[] p, int i)
    {
        int bl = p[i], g = p[i + 1], r = p[i + 2];
        return r > 225 && g > 135 && g < 240 && bl > 70 && bl < 200 && r - bl > 50;
    }
    // Dinamik programlama: satır başına puan(x) = x çevresindeki 160 px pencerede yol pikseli sayısı; tüm satırlarda
    // en yüksek toplam puanlı, satır başına en çok 3 px kayan iz (çatlak ve iskele/kum gibi yan yollardan etkilenmez).
    public static float[] Center(byte[] p, int stride, int w, int h, int y0, int y1)
    {
        const int S = 2, R = 80, MaxStep = 3;
        int cols = w / S, rows = y1 - y0 + 1;
        var score = new float[rows, cols];
        var pre = new int[w + 1];
        for (int r = 0; r < rows; r++)
        {
            int y = y0 + r;
            for (int x = 0; x < w; x++) pre[x + 1] = pre[x] + (Road(p, y * stride + x * 4) ? 1 : 0);
            for (int c = 0; c < cols; c++)
            {
                int x = c * S, a = Math.Max(0, x - R), b = Math.Min(w, x + R);
                score[r, c] = pre[b] - pre[a] - 0.15f * Math.Abs(x - w * 0.5f) * 0.05f;
            }
        }
        var acc = new float[rows, cols];
        var from = new int[rows, cols];
        for (int c = 0; c < cols; c++) acc[0, c] = score[0, c] - Math.Abs(c * S - w * 0.5f) * 2f; // üst köprüde ortadan başlar
        for (int r = 1; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                float best = float.MinValue; int bi = c;
                for (int d = -MaxStep; d <= MaxStep; d++)
                {
                    int cc = c + d; if (cc < 0 || cc >= cols) continue;
                    float v = acc[r - 1, cc] - Math.Abs(d) * 0.5f;
                    if (v > best) { best = v; bi = cc; }
                }
                acc[r, c] = best + score[r, c];
                from[r, c] = bi;
            }
        int end = 0; float eb = float.MinValue;
        for (int c = 0; c < cols; c++) { float v = acc[rows - 1, c] - Math.Abs(c * S - w * 0.5f) * 2f; if (v > eb) { eb = v; end = c; } }
        var xs = new float[h];
        for (int r = rows - 1; r >= 0; r--) { xs[y0 + r] = end * S; end = from[r, end]; }
        var sm = new float[h];
        for (int y = y0; y <= y1; y++)
        {
            float s = 0; int n = 0;
            for (int k = Math.Max(y0, y - 15); k <= Math.Min(y1, y + 15); k++) { s += xs[k]; n++; }
            sm[y] = s / n;
        }
        return sm;
    }    // Kenar bandı ortalama rengi (köprü sütunları hariç): satır y0..y1.
    public static int[] Avg(byte[] p, int stride, int w, int y0, int y1)
    {
        long r = 0, g = 0, b = 0, n = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = 0; x < w; x++)
            {
                if (x > w * 0.33 && x < w * 0.67) continue;
                int i = y * stride + x * 4;
                b += p[i]; g += p[i + 1]; r += p[i + 2]; n++;
            }
        return new[] { (int)(r / n), (int)(g / n), (int)(b / n) };
    }
}
'@

$order = @(
  @{ src = 'Parlak Sembollü Küre Tepe Yolu'; id = 'tepe' },
  @{ src = 'Renkli Ada Yolu ve Deniz Manzarası'; id = 'ada' },
  @{ src = 'Camino Encantado entre Faroles'; id = 'fener' },
  @{ src = 'Renkli Küresel Şehir Macerası'; id = 'sehir' },
  @{ src = 'Şeker Renkli Bulutlar Adası Yolu'; id = 'bulut' },
  @{ src = 'Çöl Gezegeni_ Kristalli S Kervan Yolu'; id = 'col' },
  @{ src = 'Mars Kristallerinin Sihirli Yolu'; id = 'mars' },
  @{ src = 'Ay Işığında Kristal Kraterler'; id = 'ay' },
  @{ src = 'Neon Uzay Gezegeni Haritası'; id = 'neon' }
)
$W = 1080; $H = 1915; $Step = 4
$outDir = 'Assets/KatKat/Resources/PremiumV6/globe'; New-Item -ItemType Directory -Force $outDir | Out-Null
$chk = 'Logs/globe_map'; New-Item -ItemType Directory -Force $chk | Out-Null
# Köprü sınırları (1670 yüksekliğinde kaynakta ölçüldü: üst köprü direkleri ~80–130, alt köprü ~1480'den aşağı).
$roadTop = [int](150 * $H / 1670); $roadBot = [int](1465 * $H / 1670)
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("$($order.Count) $H $Step")
for ($i = 0; $i -lt $order.Count; $i++) {
  $f = Get-ChildItem $Src -Filter "$($order[$i].src)*.png" | Select-Object -First 1
  if (-not $f) { throw "yok: $($order[$i].src)" }
  $s = [System.Drawing.Bitmap]::FromFile($f.FullName)
  $b = New-Object System.Drawing.Bitmap $W, $H, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($b); $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
  $g.DrawImage($s, 0, 0, $W, $H); $g.Dispose(); $s.Dispose()
  $b.Save("$outDir/g$i.png", [System.Drawing.Imaging.ImageFormat]::Png)
  $stride = 0; $px = [GlobeTrace]::Pixels($b, [ref]$stride)
  $xs = [GlobeTrace]::Center($px, $stride, $W, $H, $roadTop, $roadBot)
  $top = [GlobeTrace]::Avg($px, $stride, $W, 0, 60); $bot = [GlobeTrace]::Avg($px, $stride, $W, $H - 61, $H - 1)
  $lines.Add("P $($order[$i].id) $roadTop $roadBot $($top -join ' ') $($bot -join ' ')")
  for ($y = $roadTop; $y -le $roadBot; $y += $Step) { $lines.Add(([Math]::Round($xs[$y] / $W, 4)).ToString([Globalization.CultureInfo]::InvariantCulture)) }
  # Kontrol görseli.
  $g = [System.Drawing.Graphics]::FromImage($b)
  $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::Red), 5
  $yl = New-Object System.Drawing.Pen ([System.Drawing.Color]::Yellow), 4
  for ($y = $roadTop; $y -lt $roadBot - $Step; $y += $Step) { $g.DrawLine($pen, $xs[$y], $y, $xs[$y + $Step], $y + $Step) }
  $g.DrawLine($yl, 0, $roadTop, $W, $roadTop); $g.DrawLine($yl, 0, $roadBot, $W, $roadBot)
  $g.Dispose()
  $sm = New-Object System.Drawing.Bitmap 360, 638; $g = [System.Drawing.Graphics]::FromImage($sm); $g.InterpolationMode = 'HighQualityBicubic'; $g.DrawImage($b, 0, 0, 360, 638); $g.Dispose()
  $sm.Save("$chk/$($order[$i].id)-kontrol.png"); $sm.Dispose(); $b.Dispose()
  Write-Host "g$i $($order[$i].id) tamam"
}
[IO.File]::WriteAllText("$outDir/globe-path.txt", ($lines -join "`n"))
# Kaynağın kopyası (ad sırası) ve kontrol kolajı.
$tw = 360; $th = 638
$col = New-Object System.Drawing.Bitmap ($tw * 5), ($th * 2); $g = [System.Drawing.Graphics]::FromImage($col); $g.Clear([System.Drawing.Color]::Black)
for ($i = 0; $i -lt $order.Count; $i++) { $c = [System.Drawing.Bitmap]::FromFile((Resolve-Path "$chk/$($order[$i].id)-kontrol.png")); $g.DrawImage($c, ($i % 5) * $tw, [Math]::Floor($i / 5) * $th); $c.Dispose() }
$g.Dispose(); $col.Save("$chk/_kolaj.png"); $col.Dispose()
Write-Host "globe-path.txt: $($lines.Count) satır"
