using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-04 kullanıcının Tripo "smart mesh" (dörtgen, dokusuz) taş ve tepsi modelleri (Art3D/Smart): ölçüm ve önizleme.
    /// Komut: tools/unity.ps1 board3d-smart → Logs/board3d_smart.md, Logs/captures/smart/*.png.
    /// </summary>
    public static class Board3DSmart
    {
        public const string Dir = "Assets/KatKat/Art3D/Smart/";

        public static void MeasureBatch()
        {
            try
            {
                var sb = new StringBuilder("# Smart mesh ölçümü\n\n");
                var outDir = Path.Combine(Directory.GetCurrentDirectory(), "Logs/captures/smart");
                Directory.CreateDirectory(outDir);
                foreach (var n in new[] { "tas", "tepsi" })
                {
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + n + ".fbx");
                    var meshes = AssetDatabase.LoadAllAssetsAtPath(Dir + n + ".fbx").OfType<Mesh>().ToArray();
                    sb.AppendLine($"## {n}\n");
                    foreach (var m in meshes)
                    {
                        var b = m.bounds;
                        sb.AppendLine($"- ağ {m.name}: {m.vertexCount} köşe, {m.triangles.Length / 3} üçgen, {m.subMeshCount} alt ağ, uv {(m.uv.Length > 0)}, sınır {b.size.x:0.####} × {b.size.y:0.####} × {b.size.z:0.####}, merkez {b.center}");
                    }
                    foreach (var t in go.GetComponentsInChildren<Transform>())
                        sb.AppendLine($"- düğüm {t.name}: konum {t.localPosition}, dönüş {t.localEulerAngles}, ölçek {t.localScale}");
                    var mm = meshes.OrderByDescending(x => x.vertexCount).First();
                    var v = mm.vertices;
                    // Eksen başına köşe dağılımı (yükseklik ekseni küçük olandır).
                    for (int ax = 0; ax < 3; ax++)
                    {
                        var vals = v.Select(p => p[ax]).OrderBy(x => x).ToArray();
                        var hist = new int[20];
                        float lo = vals[0], hi = vals[vals.Length - 1];
                        foreach (var x in vals) hist[Mathf.Clamp((int)((x - lo) / Mathf.Max(1e-6f, hi - lo) * 20), 0, 19)]++;
                        sb.AppendLine($"- eksen {"XYZ"[ax]}: {lo:0.####}…{hi:0.####} dağılım {string.Join(" ", hist)}");
                    }
                    sb.AppendLine();
                    Preview(go, outDir, n);
                }
                File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), "Logs/board3d_smart.md"), sb.ToString());
                Debug.Log("[KatKat] board3d-smart\n" + sb);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogError(e); EditorApplication.Exit(1); }
        }

        public static bool Available => File.Exists(Dir + "tas.fbx") && File.Exists(Dir + "tepsi.fbx");

        public static Mesh LoadMesh(string n)
        {
            var m = AssetDatabase.LoadAllAssetsAtPath(Dir + n + ".fbx").OfType<Mesh>().OrderByDescending(x => x.vertexCount).FirstOrDefault();
            if (m == null) throw new System.Exception("smart ağ yok: " + n);
            return m;
        }

        /// <summary>
        /// Taş renkleri (2B LayerPalette yan şerit tonlarına yakın, doygun). Gamma uzayında yatay yüz ışıkta ~1,45 kat parlar; açık
        /// tonlar beyaza kaçmasın diye biraz koyu tutulur (kullanıcı 2026-12-04: "beyaz parlaklık olmasın. Her taş kendi renginde
        /// canlı ve parlak olacak"). Simge: gövdenin açık tonu (inci taşta sıcak bej, koyu).
        /// </summary>
        public static (Color body, Color symbol) Colors(string n)
        {
            switch (n)
            {
                case "kirmizi": return (C(0xE8, 0x3F, 0x30), C(0xFF, 0x7E, 0x6A));
                case "turkuaz": return (C(0x0B, 0xA8, 0xA2), C(0x45, 0xD6, 0xCC));
                case "mor": return (C(0x8E, 0x3F, 0xD6), C(0xB8, 0x7C, 0xF4));
                case "inci": return (C(0xDA, 0xCB, 0xB2), C(0xB8, 0x86, 0x4E));
                case "mavi": return (C(0x17, 0x52, 0xD8), C(0x5C, 0x95, 0xFF));
            }
            return (Color.white, Color.white);
        }

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f, 1f);

        /// <summary>Tepsi rengi: oyunun turkuaz tepsisi (dokulu eski tepsinin ortalama tonu).</summary>
        public static readonly Color TrayColor = new Color(0.20f, 0.58f, 0.66f, 1f);

        /// <summary>
        /// Smart mesh küpünden taş: X/Z 1'e, yükseklik <paramref name="height"/>'e (genişlik birimi) indirilir. Parçalı: üst ve alt pah
        /// bölgesi korunur (gerekirse hafif küçülür), yalnız yan duvarın ortası kısalır — pah yuvarlaklığı basıklaşmaz. Sonra simge
        /// kabartması (ikinci alt ağ) üst yüze oturur. Sonuç birim yükseklikte (Visual ölçeği StoneHeight); normaller ters ölçekli.
        /// </summary>
        public static Mesh BakeStone(Mesh src, string n, float height, StringBuilder log)
        {
            var v = src.vertices;
            var nr = src.normals;
            var b = Board3DBuild.BoundsOf(v);
            float sx = 1f / b.size.x, sz = 1f / b.size.z, sy = (sx + sz) * 0.5f;
            var p = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
                p[i] = new Vector3((v[i].x - b.center.x) * sx, (v[i].y - b.min.y) * sy, (v[i].z - b.center.z) * sz);
            var nn = nr.Select(x => new Vector3(x.x / sx, x.y / sy, x.z / sz).normalized).ToArray();
            float h0 = p.Max(x => x.y);
            // Yan duvar: normali yatay (|n.y| küçük) ve dış sınıra yakın köşeler.
            var wall = Enumerable.Range(0, p.Length).Where(i => Mathf.Abs(nn[i].y) < 0.06f && Mathf.Max(Mathf.Abs(p[i].x), Mathf.Abs(p[i].z)) > 0.45f).Select(i => p[i].y).ToArray();
            float w0 = wall.Length > 0 ? wall.Min() : h0 * 0.3f, w1 = wall.Length > 0 ? wall.Max() : h0 * 0.7f;
            float bLo = w0, bHi = h0 - w1;
            float k = Mathf.Min(1f, height * 0.85f / Mathf.Max(1e-4f, bLo + bHi));
            // Dikey köşe yarıçapı: duvar ortasında köşegen uzaklıktan (yuvarlak kare: d = √2(0,5 − r) + r).
            float wy = (w0 + w1) * 0.5f, band = (w1 - w0) * 0.25f;
            float diag = p.Where(x => Mathf.Abs(x.y - wy) < band).Select(x => (Mathf.Abs(x.x) + Mathf.Abs(x.z)) / Mathf.Sqrt(2f)).DefaultIfEmpty(0.6f).Max();
            float rc = Mathf.Clamp((Mathf.Sqrt(2f) * 0.5f - diag) / (Mathf.Sqrt(2f) - 1f), 0.04f, 0.2f);
            float rv = Mathf.Max(bLo, bHi) * k, rh = Mathf.Min(Mathf.Max(bLo, bHi), rc);
            // Kullanıcının küpü inceltilince şişkin yan duvar orta çizgide sırt yapıyordu (2026-12-04 yakalama): gövde, küpten ölçülen
            // köşe ve pah yuvarlaklığıyla temiz yuvarlak kutu olarak kurulur.
            RoundedBox(height, rc, rh, rv, out var bodyV, out var bodyN, out var bodyT);
            log?.AppendLine($"  - {n}: küp {b.size.x:0.###} × {b.size.y:0.###} × {b.size.z:0.###}; duvar {w0:0.###}…{w1:0.###}, pah alt {bLo:0.###} üst {bHi:0.###} → köşe yarıçapı {rc:0.###}, pah yatay {rh:0.###} dikey {rv:0.###}, gövde {bodyT.Length / 3} üçgen");
            float top = height;
            var sym = new SymbolBuilder();
            Symbol(n, sym);
            sym.Extrude(top - 0.004f, 0.032f, 0.011f, out var symV, out var symN, out var symT);
            // Birim yükseklik: y / height, normal y × height.
            var allV = bodyV.Concat(symV).Select(x => new Vector3(x.x, x.y / height, x.z)).ToArray();
            var allN = bodyN.Concat(symN).Select(x => new Vector3(x.x, x.y * height, x.z).normalized).ToArray();
            var m = new Mesh { name = "stone_" + n + "_smart" };
            m.vertices = allV;
            m.normals = allN;
            m.subMeshCount = 2;
            m.SetTriangles(bodyT, 0);
            m.SetTriangles(symT.Select(t => t + bodyV.Length).ToArray(), 1);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        /// <summary>
        /// Yuvarlak kutu (genişlik/derinlik 1, yükseklik h, pivot alt merkez): dikey köşe yarıçapı rc, üst ve alt kenar pahı eliptik
        /// (yatay rh, dikey rv). Kesit halkaları: alt kapak, alt pah, duvar, üst pah, üst kapak; normaller analitik.
        /// </summary>
        private static void RoundedBox(float h, float rc, float rh, float rv, out Vector3[] verts, out Vector3[] norms, out int[] tris)
        {
            const int cornerSeg = 12, bevelSeg = 10;
            // Yuvarlak kare çevresi (inset 0): nokta + dış normal.
            var ring = new List<(Vector2 p, Vector2 n)>();
            Vector2[] cc = { new Vector2(0.5f - rc, 0.5f - rc), new Vector2(-(0.5f - rc), 0.5f - rc), new Vector2(-(0.5f - rc), -(0.5f - rc)), new Vector2(0.5f - rc, -(0.5f - rc)) };
            for (int c = 0; c < 4; c++)
                for (int q = 0; q <= cornerSeg; q++)
                {
                    float a = (c * 90f + q * 90f / cornerSeg) * Mathf.Deg2Rad;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    ring.Add((cc[c] + d * rc, d));
                }
            // Profil: (içe kayma, yükseklik, normal yatay pay, normal dikey pay).
            var prof = new List<(float inset, float y, float nh, float nv)>();
            for (int q = 0; q <= bevelSeg; q++)
            {
                float t = q / (float)bevelSeg * Mathf.PI / 2f; // 0: alt merkez yönü, π/2: yatay
                float ch = Mathf.Sin(t), cv = Mathf.Cos(t);
                var nrm = new Vector2(ch / rh, cv / rv).normalized;
                prof.Add((rh * (1f - ch), rv * (1f - cv), nrm.x, -nrm.y));
            }
            for (int q = 0; q <= bevelSeg; q++)
            {
                float t = q / (float)bevelSeg * Mathf.PI / 2f; // 0: yatay, π/2: üst
                float ch = Mathf.Cos(t), cv = Mathf.Sin(t);
                var nrm = new Vector2(ch / rh, cv / rv).normalized;
                prof.Add((rh * (1f - ch), h - rv + rv * cv, nrm.x, nrm.y));
            }
            var v = new List<Vector3>(); var nl = new List<Vector3>(); var t3 = new List<int>();
            int rn = ring.Count;
            foreach (var (inset, y, nh, nv) in prof)
                foreach (var (p, d) in ring)
                {
                    float r = Mathf.Max(0.001f, rc - inset);
                    // Köşe merkezine göre içe kayma: düz kenar da inset kadar içeri.
                    var c = p - d * rc;
                    v.Add(new Vector3(c.x + d.x * r, y, c.y + d.y * r));
                    nl.Add(new Vector3(d.x * nh, nv, d.y * nh).normalized);
                }
            for (int k = 0; k < prof.Count - 1; k++)
                for (int i = 0; i < rn; i++)
                {
                    int i1 = (i + 1) % rn;
                    int a0 = k * rn + i, a1 = k * rn + i1, b0 = (k + 1) * rn + i, b1 = (k + 1) * rn + i1;
                    // Halka saat yönü tersi (yukarıdan); dışa bakan yüz: (a0, b0, b1), (a0, b1, a1).
                    t3.Add(a0); t3.Add(b0); t3.Add(b1); t3.Add(a0); t3.Add(b1); t3.Add(a1);
                }
            // Kapaklar: merkezden yelpaze.
            int bc = v.Count; v.Add(new Vector3(0, 0, 0)); nl.Add(Vector3.down);
            int bs = v.Count; for (int i = 0; i < rn; i++) { v.Add(v[i]); nl.Add(Vector3.down); }
            for (int i = 0; i < rn; i++) { t3.Add(bc); t3.Add(bs + i); t3.Add(bs + (i + 1) % rn); }
            int last = (prof.Count - 1) * rn;
            int tc = v.Count; v.Add(new Vector3(0, h, 0)); nl.Add(Vector3.up);
            int ts = v.Count; for (int i = 0; i < rn; i++) { v.Add(v[last + i]); nl.Add(Vector3.up); }
            for (int i = 0; i < rn; i++) { t3.Add(tc); t3.Add(ts + (i + 1) % rn); t3.Add(ts + i); }
            verts = v.ToArray(); norms = nl.ToArray(); tris = t3.ToArray();
        }

        /// <summary>
        /// Simgeler (LayerPalette eşlemesi): kırmızı halka, turkuaz üçgen, mor elmas, inci dalga, mavi yıldız. 2B y ekseni +Z
        /// (simgenin üstü kameradan uzağa). Genişlik birimi (taş 1).
        /// </summary>
        private static void Symbol(string n, SymbolBuilder s)
        {
            switch (n)
            {
                case "kirmizi":
                    s.Strip(Circle(0.205f, 64), 0.05f, true);
                    break;
                case "turkuaz":
                    s.Fan(RoundedRegular(3, 0.29f, 0.07f, 90f, 1f, 1f, 0f));
                    break;
                case "mor":
                    s.Fan(RoundedRegular(4, 0.29f, 0.05f, 90f, 0.82f, 1.05f, 0f));
                    break;
                case "inci":
                    for (int j = -1; j <= 1; j += 2)
                    {
                        var line = new List<Vector2>();
                        for (int q = 0; q <= 40; q++)
                        {
                            float t = q / 40f, x = Mathf.Lerp(-0.23f, 0.23f, t);
                            line.Add(new Vector2(x, j * 0.085f + 0.045f * Mathf.Sin(t * Mathf.PI * 2f)));
                        }
                        s.Strip(line, 0.034f, false);
                    }
                    break;
                case "mavi":
                    {
                        var pts = new List<Vector2>();
                        for (int q = 0; q < 10; q++)
                        {
                            float a = (90f + q * 36f) * Mathf.Deg2Rad, r = q % 2 == 0 ? 0.3f : 0.135f;
                            pts.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                        }
                        s.Fan(Offset(pts, -0.02f));
                        break;
                    }
            }
        }

        private static List<Vector2> Circle(float r, int seg)
        {
            var l = new List<Vector2>();
            for (int i = 0; i < seg; i++) { float a = i * Mathf.PI * 2f / seg; l.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r); }
            return l;
        }

        /// <summary>Köşeleri yuvarlatılmış düzgün çokgen (köşe çemberlerinin dış zarfı), sonra eksen ölçeği ve dikey kayma.</summary>
        private static List<Vector2> RoundedRegular(int sides, float R, float r, float startDeg, float scaleX, float scaleY, float shiftY)
        {
            var l = new List<Vector2>();
            float half = 180f / sides;
            for (int i = 0; i < sides; i++)
            {
                float th = startDeg + i * 360f / sides;
                var c = new Vector2(Mathf.Cos(th * Mathf.Deg2Rad), Mathf.Sin(th * Mathf.Deg2Rad)) * (R - r);
                for (int q = 0; q <= 8; q++)
                {
                    float a = (th - half + q * (2f * half) / 8f) * Mathf.Deg2Rad;
                    l.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            }
            var b = l.Aggregate(new Vector2(0, 0), (a, x) => a + x) / l.Count;
            return l.Select(x => new Vector2((x.x - b.x) * scaleX, (x.y - b.y) * scaleY + shiftY)).ToList();
        }

        /// <summary>Kapalı çokgeni köşe dış normali boyunca kaydırır (eksi: içe), sivri köşede gönye sınırlı.</summary>
        public static List<Vector2> Offset(List<Vector2> pts, float d)
        {
            int n = pts.Count;
            var o = new List<Vector2>(n);
            float area = 0f;
            for (int i = 0; i < n; i++) { var a = pts[i]; var c = pts[(i + 1) % n]; area += a.x * c.y - c.x * a.y; }
            float sgn = area > 0 ? 1f : -1f; // CCW: dış normal = (dy, -dx)
            for (int i = 0; i < n; i++)
            {
                var a = pts[(i - 1 + n) % n]; var p0 = pts[i]; var c = pts[(i + 1) % n];
                var e0 = (p0 - a).normalized; var e1 = (c - p0).normalized;
                var n0 = new Vector2(e0.y, -e0.x) * sgn; var n1 = new Vector2(e1.y, -e1.x) * sgn;
                var nv = (n0 + n1).normalized;
                float cos = Mathf.Max(0.35f, Vector2.Dot(nv, n0));
                o.Add(p0 + nv * d / cos);
            }
            return o;
        }

        /// <summary>
        /// Kabartma simge ağı: kapalı yıldız biçimli çokgen (merkezden yelpaze) veya şerit (orta çizgi + yarı genişlik, açık/kapalı).
        /// Kesit: gömülü taban → dik yan duvar → pah → düz üst.
        /// </summary>
        private sealed class SymbolBuilder
        {
            private readonly List<List<Vector2>> _fans = new List<List<Vector2>>();
            private readonly List<(List<Vector2> line, float half, bool closed)> _strips = new List<(List<Vector2>, float, bool)>();

            public void Fan(List<Vector2> outline) => _fans.Add(outline);
            public void Strip(List<Vector2> line, float half, bool closed) => _strips.Add((line, half, closed));

            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<Vector3> _n = new List<Vector3>();
            private readonly List<int> _t = new List<int>();

            private int V(Vector2 p, float y, Vector3 n) { _v.Add(new Vector3(p.x, y, p.y)); _n.Add(n); return _v.Count - 1; }

            public void Extrude(float baseY, float height, float chamfer, out Vector3[] verts, out Vector3[] norms, out int[] tris)
            {
                float y0 = baseY - 0.01f, y1 = baseY + height - chamfer, y2 = baseY + height;
                foreach (var outline in _fans)
                {
                    var ol = EnsureCcw(outline);
                    var inner = Offset(ol, -chamfer);
                    Wall(ol, inner, y0, y1, y2, true);
                    // Üst yelpaze.
                    var cen = inner.Aggregate(Vector2.zero, (a, x) => a + x) / inner.Count;
                    int ci = V(cen, y2, Vector3.up);
                    int first = _v.Count;
                    foreach (var q in inner) V(q, y2, Vector3.up);
                    for (int i = 0; i < inner.Count; i++) TriUp(ci, first + (i + 1) % inner.Count, first + i);
                }
                foreach (var (line, half, closed) in _strips)
                {
                    // Şerit: sol ve sağ kenar çizgileri; kapalıysa iki halka (dış CCW, iç CW duvar).
                    int cnt = line.Count;
                    var left = new List<Vector2>(); var right = new List<Vector2>();
                    var leftIn = new List<Vector2>(); var rightIn = new List<Vector2>();
                    for (int i = 0; i < cnt; i++)
                    {
                        Vector2 dir;
                        if (closed) dir = (line[(i + 1) % cnt] - line[(i - 1 + cnt) % cnt]).normalized;
                        else dir = (line[Mathf.Min(cnt - 1, i + 1)] - line[Mathf.Max(0, i - 1)]).normalized;
                        var nrm = new Vector2(-dir.y, dir.x);
                        left.Add(line[i] + nrm * half); right.Add(line[i] - nrm * half);
                        leftIn.Add(line[i] + nrm * (half - chamfer)); rightIn.Add(line[i] - nrm * (half - chamfer));
                    }
                    if (closed)
                    {
                        // Dış ve iç halka (ortalama yarıçapa göre).
                        float rl = left.Average(q => q.magnitude), rr = right.Average(q => q.magnitude);
                        if (rl > rr) { Wall(left, leftIn, y0, y1, y2, true); Wall(right, rightIn, y0, y1, y2, true, true); }
                        else { Wall(right, rightIn, y0, y1, y2, true); Wall(left, leftIn, y0, y1, y2, true, true); }
                        Band(leftIn, rightIn, y2, true);
                    }
                    else
                    {
                        // Açık şerit: uçlarda yarım daire kapakla tek kapalı çevre.
                        var outline = new List<Vector2>();
                        var a = line[0]; var z = line[cnt - 1];
                        var da = (line[1] - line[0]).normalized; var dz = (line[cnt - 1] - line[cnt - 2]).normalized;
                        outline.AddRange(right);
                        for (int q = 1; q < 8; q++) { float ang = -Mathf.PI / 2f + q * Mathf.PI / 8f; outline.Add(z + Rot(dz, ang) * half); }
                        for (int i = cnt - 1; i >= 0; i--) outline.Add(left[i]);
                        for (int q = 1; q < 8; q++) { float ang = Mathf.PI / 2f + q * Mathf.PI / 8f; outline.Add(a + Rot(da, ang) * half); }
                        var ol = EnsureCcw(outline);
                        var inner = Offset(ol, -chamfer);
                        Wall(ol, inner, y0, y1, y2, true);
                        // Üst: orta çizgi boyunca şerit üçgenleme (yıldız biçimli değil).
                        Band(leftIn, rightIn, y2, false);
                        // Uç kapakları: orta noktadan yarım daire yelpazesi.
                        Cap(z, dz, half - chamfer, y2, -1f);
                        Cap(a, da, half - chamfer, y2, 1f);
                    }
                }
                verts = _v.ToArray(); norms = _n.ToArray(); tris = _t.ToArray();
            }

            private static Vector2 Rot(Vector2 d, float a) => new Vector2(d.x * Mathf.Cos(a) - d.y * Mathf.Sin(a), d.x * Mathf.Sin(a) + d.y * Mathf.Cos(a));

            private void Cap(Vector2 c, Vector2 dir, float r, float y, float side)
            {
                int ci = V(c, y, Vector3.up);
                int first = _v.Count;
                for (int q = 0; q <= 8; q++)
                {
                    float ang = side > 0 ? Mathf.PI / 2f + q * Mathf.PI / 8f : -Mathf.PI / 2f + q * Mathf.PI / 8f;
                    V(c + Rot(dir, ang) * r, y, Vector3.up);
                }
                for (int q = 0; q < 8; q++) TriUp(ci, first + q + 1, first + q);
            }

            private void Band(List<Vector2> a, List<Vector2> b, float y, bool closed)
            {
                int n = a.Count, s0 = _v.Count;
                foreach (var p in a) V(p, y, Vector3.up);
                foreach (var p in b) V(p, y, Vector3.up);
                int segs = closed ? n : n - 1;
                for (int i = 0; i < segs; i++)
                {
                    int i1 = (i + 1) % n;
                    TriUp(s0 + i, s0 + i1, s0 + n + i1);
                    TriUp(s0 + i, s0 + n + i1, s0 + n + i);
                }
            }

            /// <summary>Üst yüz üçgeni: yönü yukarı bakacak biçimde (Unity saat yönü = ön yüz, yukarıdan bakınca).</summary>
            private void TriUp(int a, int b, int c)
            {
                var pa = _v[a]; var pb = _v[b]; var pc = _v[c];
                float cross = (pb.x - pa.x) * (pc.z - pa.z) - (pb.z - pa.z) * (pc.x - pa.x);
                if (cross > 0) Tri(a, c, b); else Tri(a, b, c);
            }

            private void Tri(int a, int b, int c) { _t.Add(a); _t.Add(b); _t.Add(c); }

            /// <summary>Yan duvar + pah. <paramref name="hole"/>: iç halka (normal merkeze doğru, sargı ters).</summary>
            private void Wall(List<Vector2> outer, List<Vector2> inner, float y0, float y1, float y2, bool smooth, bool hole = false)
            {
                int n = outer.Count;
                float area = 0f;
                for (int i = 0; i < n; i++) { var a = outer[i]; var c = outer[(i + 1) % n]; area += a.x * c.y - c.x * a.y; }
                float sgn = (area > 0 ? 1f : -1f) * (hole ? -1f : 1f);
                var vn = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    var a = outer[(i - 1 + n) % n]; var p = outer[i]; var c = outer[(i + 1) % n];
                    var e0 = (p - a).normalized; var e1 = (c - p).normalized;
                    vn[i] = ((new Vector2(e0.y, -e0.x) + new Vector2(e1.y, -e1.x)) * sgn).normalized;
                }
                int s = _v.Count;
                for (int i = 0; i < n; i++)
                {
                    var wn = new Vector3(vn[i].x, 0f, vn[i].y);
                    var cn = (wn + Vector3.up).normalized;
                    V(outer[i], y0, wn); V(outer[i], y1, wn); V(outer[i], y1, cn); V(inner[i], y2, cn);
                }
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    int a = s + i * 4, b = s + j * 4;
                    Quad(a, b, b + 1, a + 1, vn[i]);
                    Quad(a + 2, b + 2, b + 3, a + 3, vn[i]);
                }
            }

            /// <summary>Dörtgen; yüz normali dışa (<paramref name="outN"/> yönünde) bakacak sargı.</summary>
            private void Quad(int a, int b, int c, int d, Vector2 outN)
            {
                var pa = _v[a]; var pb = _v[b]; var pd = _v[d];
                var fn = Vector3.Cross(pb - pa, pd - pa);
                var want = new Vector3(outN.x, 0.5f, outN.y);
                // Unity: Cross(b-a, c-a) ön yüz normali (RecalculateNormals ile aynı).
                if (Vector3.Dot(fn, want) > 0) { Tri(a, b, c); Tri(a, c, d); }
                else { Tri(a, d, c); Tri(a, c, b); }
            }

            private static List<Vector2> EnsureCcw(List<Vector2> pts)
            {
                float area = 0f;
                for (int i = 0; i < pts.Count; i++) { var a = pts[i]; var c = pts[(i + 1) % pts.Count]; area += a.x * c.y - c.x * a.y; }
                if (area > 0) return pts;
                var r = new List<Vector2>(pts); r.Reverse(); return r;
            }
        }

        private static void Preview(GameObject prefab, string outDir, string n)
        {
            var go = Object.Instantiate(prefab);
            go.transform.position = new Vector3(0, -3000, 0);
            var mat = new Material(Shader.Find("Standard"));
            mat.color = new Color(0.8f, 0.3f, 0.3f);
            mat.SetFloat("_Glossiness", 0.7f);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => mat).ToArray();
            var bounds = go.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
            var light = new GameObject("l").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50, 30, 0);
            var cam = new GameObject("c").AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.15f, 0.17f, 0.2f);
            var rt = new RenderTexture(512, 512, 24);
            cam.targetTexture = rt;
            float size = bounds.extents.magnitude * 1.1f;
            cam.orthographicSize = size;
            var views = new (string, Vector3)[] { ("on", new Vector3(0, 0, -1)), ("yan", new Vector3(1, 0, 0)), ("ust", new Vector3(0, 1, 0.0001f)), ("ustten_on", new Vector3(0, 1, -1)), ("alt", new Vector3(0, -1, 0.0001f)) };
            foreach (var (vn, dir) in views)
            {
                cam.transform.position = bounds.center + dir.normalized * size * 4f;
                cam.transform.LookAt(bounds.center);
                cam.nearClipPlane = 0.01f; cam.farClipPlane = size * 10f;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(512, 512, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                File.WriteAllBytes(Path.Combine(outDir, $"{n}_{vn}.png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            RenderTexture.active = null;
            Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(light.gameObject); Object.DestroyImmediate(go); rt.Release();
        }
    }
}
