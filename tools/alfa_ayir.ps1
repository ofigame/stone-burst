# Siyah ve beyaz zeminde yakalanmış aynı görüntüden saydam PNG çıkarır; sonra parçaları ayırıp kırpar.
# Kullanım: tools/alfa_ayir.ps1 -Siyah a.png -Beyaz b.png -Cikis klasor -Ad maskot [-Izgara "2x4"] [-Ust 0] [-Birlestir 24]
param(
    [Parameter(Mandatory)] [string]$Siyah,
    [Parameter(Mandatory)] [string]$Beyaz,
    [Parameter(Mandatory)] [string]$Cikis,
    [Parameter(Mandatory)] [string]$Ad,
    [string]$Izgara = "",
    [int]$Ust = 0,
    [int]$Birlestir = 24,
    [int]$EnAz = 2500,
    [int]$Pay = 8
)
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class AlfaAyir {
  static byte[] Oku(Bitmap b, out int st) {
    var d = b.LockBits(new Rectangle(0,0,b.Width,b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    st = d.Stride; var a = new byte[st*b.Height]; Marshal.Copy(d.Scan0, a, 0, a.Length); b.UnlockBits(d); return a; }
  public static Bitmap Alfa(string siyah, string beyaz) {
    var bk = new Bitmap(siyah); var wh = new Bitmap(beyaz);
    int w = Math.Min(bk.Width, wh.Width), h = Math.Min(bk.Height, wh.Height);
    int s1, s2; var B = Oku(bk, out s1); var W = Oku(wh, out s2);
    var o = new Bitmap(w, h, PixelFormat.Format32bppArgb);
    var od = o.LockBits(new Rectangle(0,0,w,h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
    var O = new byte[od.Stride*h];
    for (int y=0;y<h;y++) for (int x=0;x<w;x++) {
      int i1=y*s1+x*4, i2=y*s2+x*4, io=y*od.Stride+x*4;
      double diff = ((W[i2]-B[i1]) + (W[i2+1]-B[i1+1]) + (W[i2+2]-B[i1+2])) / 3.0;
      double a = 1.0 - diff/255.0; if (a < 0) a = 0; if (a > 1) a = 1;
      if (a < 0.03) a = 0;
      for (int c=0;c<3;c++) { double v = a > 0 ? B[i1+c]/a : 0; O[io+c] = (byte)Math.Max(0, Math.Min(255, v)); }
      O[io+3] = (byte)Math.Round(a*255);
    }
    Marshal.Copy(O, 0, od.Scan0, O.Length); o.UnlockBits(od); bk.Dispose(); wh.Dispose(); return o;
  }
  // Alfa > eşik pikselleri, 'birlestir' yarıçapında birleşen bileşenlere ayırır; kutuları döndürür.
  public static List<Rectangle> Parcalar(Bitmap o, int ust, int birlestir, int enAz) {
    int st; var A = Oku(o, out st); int w=o.Width, h=o.Height; int g = Math.Max(1, birlestir/3);
    int gw=(w+g-1)/g, gh=(h+g-1)/g; var dolu = new bool[gw,gh]; var say = new int[gw,gh];
    for (int y=ust;y<h;y++) for (int x=0;x<w;x++) if (A[y*st+x*4+3] > 40) say[x/g,y/g]++;
    for (int y=0;y<gh;y++) for (int x=0;x<gw;x++) dolu[x,y] = say[x,y] > 0;
    int r = Math.Max(1, birlestir/g); var lab = new int[gw,gh]; var kut = new List<Rectangle>(); int n=0;
    for (int y=0;y<gh;y++) for (int x=0;x<gw;x++) {
      if (!dolu[x,y] || lab[x,y]!=0) continue; n++; var q = new Queue<int>(); q.Enqueue(x+y*gw); lab[x,y]=n;
      int x0=x,x1=x,y0=y,y1=y; long pix=0;
      while (q.Count>0) { int p=q.Dequeue(); int px=p%gw, py=p/gw; pix+=say[px,py];
        x0=Math.Min(x0,px); x1=Math.Max(x1,px); y0=Math.Min(y0,py); y1=Math.Max(y1,py);
        for (int dy=-r;dy<=r;dy++) for (int dx=-r;dx<=r;dx++) { int nx=px+dx, ny=py+dy;
          if (nx<0||ny<0||nx>=gw||ny>=gh||!dolu[nx,ny]||lab[nx,ny]!=0) continue; lab[nx,ny]=n; q.Enqueue(nx+ny*gw); } }
      if (pix >= enAz) kut.Add(new Rectangle(x0*g, y0*g, Math.Min(w,(x1+1)*g)-x0*g, Math.Min(h,(y1+1)*g)-y0*g));
    }
    kut.Sort((a,b)=> Math.Abs(a.Y-b.Y) > 60 ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
    return kut;
  }
  // Kutu içinde alfa sınırına sıkı kırpar.
  public static Rectangle Siki(Bitmap o, Rectangle k) {
    int st; var A = Oku(o, out st); int x0=int.MaxValue,y0=int.MaxValue,x1=-1,y1=-1;
    for (int y=k.Top;y<k.Bottom;y++) for (int x=k.Left;x<k.Right;x++) if (A[y*st+x*4+3] > 8) { x0=Math.Min(x0,x); x1=Math.Max(x1,x); y0=Math.Min(y0,y); y1=Math.Max(y1,y); }
    return x1 < 0 ? k : Rectangle.FromLTRB(x0,y0,x1+1,y1+1);
  }
}
"@
New-Item -ItemType Directory -Force $Cikis | Out-Null
$o = [AlfaAyir]::Alfa((Resolve-Path $Siyah), (Resolve-Path $Beyaz))
$o.Save((Join-Path $Cikis "$($Ad)_sayfa.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$kutular = @()
if ($Izgara) {
    $r, $c = $Izgara.Split('x') | ForEach-Object { [int]$_ }
    $cw = $o.Width / $c; $ch = ($o.Height - $Ust) / $r
    for ($y = 0; $y -lt $r; $y++) { for ($x = 0; $x -lt $c; $x++) {
        $kutular += [AlfaAyir]::Siki($o, (New-Object System.Drawing.Rectangle ([int]($x*$cw)), ([int]($Ust+$y*$ch)), ([int]$cw), ([int]$ch)))
    } }
} else {
    foreach ($k in [AlfaAyir]::Parcalar($o, $Ust, $Birlestir, $EnAz)) { $kutular += [AlfaAyir]::Siki($o, $k) }
}
$i = 0
foreach ($k in $kutular) {
    $i++
    $bm = New-Object System.Drawing.Bitmap ($k.Width + 2*$Pay), ($k.Height + 2*$Pay), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bm)
    $g.DrawImage($o, (New-Object System.Drawing.Rectangle $Pay, $Pay, $k.Width, $k.Height), $k, [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose()
    $f = Join-Path $Cikis ("{0}_{1:00}.png" -f $Ad, $i)
    $bm.Save($f, [System.Drawing.Imaging.ImageFormat]::Png); $bm.Dispose()
    "{0}  {1}x{2} @ {3},{4}" -f (Split-Path $f -Leaf), $k.Width, $k.Height, $k.X, $k.Y
}
$o.Dispose()
