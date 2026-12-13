# Pafta kesici: aynı paftanın siyah ve beyaz zemin üzerindeki görüntülerinden
# gerçek şeffaflığı hesaplar (fark matlaması), parçaları ayırıp ayrı PNG kaydeder.
# Kullanım: tools\pafta_kes.ps1 -Black siyah.png -White beyaz.png -Out klasor -Names "a,b,c" [-Merge 10]
param(
  [Parameter(Mandatory)] [string]$Black,
  [Parameter(Mandatory)] [string]$White,
  [Parameter(Mandatory)] [string]$Out,
  [string]$Names = "",
  [int]$Merge = 10,
  [int]$MinArea = 600,
  [double]$Thresh = 0.08
)
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Drawing.Imaging; using System.Collections.Generic;
public static class PaftaKes {
  static byte[] Px(Bitmap b, out int stride) {
    var d = b.LockBits(new Rectangle(0,0,b.Width,b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    stride = d.Stride; var a = new byte[stride*b.Height];
    System.Runtime.InteropServices.Marshal.Copy(d.Scan0, a, 0, a.Length); b.UnlockBits(d); return a;
  }
  public static string Run(string bp, string wp, string outDir, string[] names, int merge, int minArea, double thresh) {
    if (names == null) names = new string[0];
    var bb = new Bitmap(bp); var wb = new Bitmap(wp);
    int w = Math.Min(bb.Width, wb.Width), h = Math.Min(bb.Height, wb.Height);
    int sb, sw; var B = Px(bb, out sb); var W = Px(wb, out sw);
    var rgba = new byte[w*h*4]; var mask = new bool[w*h];
    for (int y=0;y<h;y++) for (int x=0;x<w;x++) {
      int ib=y*sb+x*4, iw=y*sw+x*4, o=(y*w+x)*4;
      double diff = ((W[iw]-B[ib]) + (W[iw+1]-B[ib+1]) + (W[iw+2]-B[ib+2]))/3.0;
      double a = 1.0 - diff/255.0; if (a<0) a=0; if (a>1) a=1;
      if (a < 0.02) a = 0;
      for (int c=0;c<3;c++) { double v = a>0 ? B[ib+c]/a : 0; if (v>255) v=255; rgba[o+c]=(byte)v; }
      rgba[o+3]=(byte)Math.Round(a*255);
      mask[y*w+x] = a > thresh;
    }
    // birleştirme için genişletilmiş maske (kare yarıçap merge)
    var grow = new bool[w*h];
    var rowAny = new int[w*h];
    for (int y=0;y<h;y++){ int last=-100000; for(int x=0;x<w;x++){ if(mask[y*w+x]) last=x; rowAny[y*w+x]= (x-last<=merge)?1:0; } last=100000; for(int x=w-1;x>=0;x--){ if(mask[y*w+x]) last=x; if(last-x<=merge) rowAny[y*w+x]=1; } }
    for (int x=0;x<w;x++){ int last=-100000; for(int y=0;y<h;y++){ if(rowAny[y*w+x]==1) last=y; if(y-last<=merge) grow[y*w+x]=true; } last=100000; for(int y=h-1;y>=0;y--){ if(rowAny[y*w+x]==1) last=y; if(last-y<=merge) grow[y*w+x]=true; } }
    var lab = new int[w*h]; var boxes = new List<int[]>(); int id=0; var st = new Stack<int>();
    for (int i=0;i<w*h;i++) if (grow[i] && lab[i]==0) {
      id++; int x0=w,y0=h,x1=-1,y1=-1,area=0; st.Push(i); lab[i]=id;
      while (st.Count>0){ int p=st.Pop(); int px=p%w, py=p/w;
        if (mask[p]){ area++; if(px<x0)x0=px; if(py<y0)y0=py; if(px>x1)x1=px; if(py>y1)y1=py; }
        for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++){ int nx=px+dx, ny=py+dy; if(nx<0||ny<0||nx>=w||ny>=h) continue; int q=ny*w+nx; if(grow[q]&&lab[q]==0){lab[q]=id; st.Push(q);} } }
      if (area>=minArea && x1>=0) boxes.Add(new[]{x0,y0,x1,y1,id});
    }
    // satır satır sırala: önce üst kenar kümesi, sonra x
    boxes.Sort((p,q)=>{ int cy=(p[1]+p[3])/2, qy=(q[1]+q[3])/2; if (Math.Abs(p[1]-q[1])>60 && (cy<q[1] || qy<p[1] || Math.Abs(cy-qy)>80)) return cy.CompareTo(qy); return p[0].CompareTo(q[0]); });
    System.IO.Directory.CreateDirectory(outDir);
    var sbOut = new System.Text.StringBuilder(); int n=0;
    foreach (var bx in boxes) {
      int pad=3; int x0=Math.Max(0,bx[0]-pad), y0=Math.Max(0,bx[1]-pad), x1=Math.Min(w-1,bx[2]+pad), y1=Math.Min(h-1,bx[3]+pad);
      int cw=x1-x0+1, ch=y1-y0+1; var bm = new Bitmap(cw,ch,PixelFormat.Format32bppArgb);
      var d = bm.LockBits(new Rectangle(0,0,cw,ch), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
      var buf = new byte[d.Stride*ch];
      for(int y=0;y<ch;y++) for(int x=0;x<cw;x++){ int s=((y0+y)*w+(x0+x))*4; int t=y*d.Stride+x*4; int l=lab[(y0+y)*w+(x0+x)]; bool own = l==bx[4];
        buf[t]=rgba[s]; buf[t+1]=rgba[s+1]; buf[t+2]=rgba[s+2]; buf[t+3]= own ? rgba[s+3] : (byte)0; }
      System.Runtime.InteropServices.Marshal.Copy(buf,0,d.Scan0,buf.Length); bm.UnlockBits(d);
      string name = n<names.Length && names[n].Trim().Length>0 ? names[n].Trim() : ("parca_"+(n+1).ToString("00"));
      bm.Save(System.IO.Path.Combine(outDir, name+".png"), ImageFormat.Png); bm.Dispose();
      sbOut.AppendLine(string.Format("{0}\t{1}x{2}\t@{3},{4}", name, cw, ch, x0, y0)); n++;
    }
    bb.Dispose(); wb.Dispose();
    return sbOut.ToString();
  }
}
'@
$nm = if ($Names) { $Names.Split(',') } else { @() }
[PaftaKes]::Run((Resolve-Path $Black).Path, (Resolve-Path $White).Path, [IO.Path]::GetFullPath($Out), $nm, $Merge, $MinArea, $Thresh)
