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
                case "inci": return (C(0xC9, 0xB6, 0x97), C(0xA0, 0x70, 0x3C));
                case "mavi": return (C(0x17, 0x52, 0xD8), C(0x5C, 0x95, 0xFF));
            }
            return (Color.white, Color.white);
        }

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f, 1f);

        /// <summary>
        /// 2026-12-04 (kullanıcı: "taşların üst yüzeyine kristal taş görünümü ver … orijinal 2d taşlarımızdaki gibi"): üstten düzlemsel
        /// izdüşümlü (u = x + 0,5, v = z + 0,5) kristal doku. 2B taşlardaki gibi: kendi renginde bulutlu iç desen (açık ve koyu damarlar),
        /// pahın iç çizgisinde ince parlak hat, dış kenarda kendi renginin açık tonunda ışıltı; parlaklık sol üst ve sağ alt köşelerde
        /// yoğun. Yan yüzler dış kenar tonunu alır (açık, kendi renginde): alttaki taşların rengi okunur.
        /// </summary>
        /// <summary>
        /// Yuvarlak kare çevresinde konum (0–4): kenarlar sırayla +x, +z, −x, −z yüzü; her yüz 0–1 aralığı.
        /// </summary>
        private static float Perimeter(float x, float z)
        {
            float a = Mathf.Atan2(z, x) / (Mathf.PI * 0.5f); // −2…2, yüz merkezleri tam sayılarda
            if (a < 1.5f) a += 4f;                           // 1,5…5,5: sarım dikişi sol arka köşede (kameradan görünmez)
            int face = Mathf.FloorToInt(a + 0.5f);
            // Yüz içinde: merkezden kenara doğru düz koordinat (yuvarlak köşede açıya göre).
            float t;
            switch (face % 4)
            {
                case 0: t = z; break;
                case 1: t = -x; break;
                case 2: t = -z; break;
                default: t = x; break;
            }
            // Köşe yayında iki yüzün t değeri ±0,44 civarında buluşur; u sürekli artar, aynalı sarım deseni kesintisiz tutar.
            float along = t;
            return face + 0.5f + Mathf.Clamp(along, -0.5f, 0.5f);
        }

        /// <summary>
        /// Yan yüz dokusu: 2B taş yüzünün simgesiz sol şeridinden (kenar parıltısının hemen içi, bulutlu kristal desen) kesit; ortalaması
        /// gövde rengine eşitlenir, karşıtlık biraz azaltılır (yan yüz üst yüzle karışmasın).
        /// </summary>
        public static Texture2D SideTexture(Texture2D face, string n, int w = 256, int h = 128)
        {
            var (body, _) = Colors(n);
            var px = new Color[w * h];
            Color sum = Color.black;
            for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
            {
                // Sol kenar şeridi (simgeler x ≈ 0,16 sonrasında başlar, kenar parıltısı 0,07 öncesinde): u ← dikey konum, v ← yatay.
                var c = face.GetPixelBilinear(0.085f + 0.065f * (j + 0.5f) / h, 0.2f + 0.6f * (i + 0.5f) / w);
                px[j * w + i] = c; sum += c;
            }
            var mean = sum / (w * h);
            for (int k = 0; k < px.Length; k++)
            {
                var c = Color.Lerp(mean, px[k], 0.75f);
                c = new Color(c.r * body.r / Mathf.Max(0.02f, mean.r), c.g * body.g / Mathf.Max(0.02f, mean.g), c.b * body.b / Mathf.Max(0.02f, mean.b), 1f);
                px[k] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "stone_" + n + "_yan" };
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Açıkken simgeler 3D oyulur (eski yol); kapalıyken üst yüz 2B taş PNG'sini taşır.</summary>
        public const bool EngraveSymbols = false;

        /// <summary>
        /// Oyunun 2B taş atlasından (Resources/PremiumV6/stones.png, 4 × 2 hücre, 512 piksel) taşın yüz görselini kırpar: saydam olmayan
        /// alanın sınır kutusu, kare <paramref name="size"/> boyuna; saydam köşeler gövde rengiyle doldurulur.
        /// </summary>
        public static Texture2D FaceTexture(string n, int size = 512)
        {
            var atlas = new Texture2D(2, 2);
            atlas.LoadImage(System.IO.File.ReadAllBytes("Assets/KatKat/Resources/PremiumV6/stones.png"));
            // Görsel satırı üstten: 0 = inci, mor; 1 = kırmızı, turkuaz, (yeşil), mavi.
            int col, row;
            switch (n) { case "inci": col = 0; row = 0; break; case "mor": col = 1; row = 0; break; case "kirmizi": col = 0; row = 1; break; case "turkuaz": col = 1; row = 1; break; default: col = 3; row = 1; break; }
            int cell = atlas.width / 4, x0 = col * cell, y0 = atlas.height - (row + 1) * cell; // Unity dokusu alttan
            int minX = cell, minY = cell, maxX = 0, maxY = 0;
            for (int y = 0; y < cell; y++)
            for (int x = 0; x < cell; x++)
                if (atlas.GetPixel(x0 + x, y0 + y).a > 0.5f) { minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y); }
            var (body, _) = Colors(n);
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "stone_" + n + "_yuz" };
            var px = new Color[size * size];
            float w = maxX - minX + 1, h = maxY - minY + 1;
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float u = (x0 + minX + (i + 0.5f) / size * w) / atlas.width, v = (y0 + minY + (j + 0.5f) / size * h) / atlas.height;
                var c = atlas.GetPixelBilinear(u, v);
                var o = Color.Lerp(body, c, c.a);
                Color.RGBToHSV(o, out float hue, out float saturation, out float value);
                // Keep near-white glints and strengthen pearl more gently than the other crystals.
                float colorWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.46f, saturation));
                float intensity = n == "inci" ? 1.24f : 1.65f;
                float vivid = 1f - Mathf.Pow(1f - saturation, intensity);
                o = Color.HSVToRGB(hue, Mathf.Lerp(saturation, vivid, colorWeight), value);
                o.a = 1f;
                px[j * size + i] = o;
            }
            tex.SetPixels(px);
            tex.Apply(true);
            Object.DestroyImmediate(atlas);
            return tex;
        }

        public static Texture2D CrystalTexture(string n, int size = 256)
        {
            var (body, _) = Colors(n);
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "stone_" + n + "_kristal" };
            var px = new Color[size * size];
            float seed = (n.GetHashCode() & 0xff) * 3.17f;
            Color Lighten(Color c, float k) => new Color(c.r + (1f - c.r) * k, c.g + (1f - c.g) * k, c.b + (1f - c.b) * k, 1f);
            float Fbm(float x, float y)
            {
                float v = 0f, a = 0.5f, f = 1f;
                for (int o = 0; o < 4; o++) { v += a * Mathf.PerlinNoise(x * f + seed, y * f + seed * 0.7f); a *= 0.5f; f *= 2.1f; }
                return v / 0.9375f;
            }
            var hiDir = new Vector2(-0.7071f, 0.7071f);
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = (i + 0.5f) / size - 0.5f, y = (j + 0.5f) / size - 0.5f;
                // Yuvarlak kare (yarı kenar 0,5, köşe 0,2) kenarına uzaklık.
                float qx = Mathf.Abs(x) - 0.3f, qy = Mathf.Abs(y) - 0.3f;
                float sd = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - 0.2f;
                float e = Mathf.Max(0f, -sd);
                // Bulutlu iç desen: alan bükülmeli gürültü.
                float wx = Fbm(x * 3f + 5.2f, y * 3f + 1.3f), wy = Fbm(x * 3f + 9.7f, y * 3f + 4.1f);
                float cn = Fbm(x * 4f + wx * 1.6f, y * 4f + wy * 1.6f);
                var c = body;
                c = Color.Lerp(c, Lighten(body, 0.3f), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.52f, 0.8f, cn)) * 0.5f);
                c = Color.Lerp(c, body * 0.82f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.2f, cn)) * 0.5f);
                // Köşe vurgusu: sol üst ve sağ alt.
                var dir = new Vector2(x, y);
                float ang = dir.sqrMagnitude > 1e-6f ? Mathf.Abs(Vector2.Dot(dir.normalized, hiDir)) : 0f;
                float hl = 0.35f + 0.65f * Mathf.Pow(ang, 3f);
                // Dış kenar ışıltısı (kendi renginin açık tonu) ve pah iç çizgisi (beyaza yakın ince hat).
                // Işıltı pahın üstünde (e ≈ 0,05); yan yüzler (e = 0) gövde renginde kalır.
                float outer = Mathf.Exp(-Mathf.Pow((e - 0.05f) / 0.03f, 2f)) * (0.35f + 0.65f * hl);
                float line = Mathf.Exp(-Mathf.Pow((e - 0.135f) / 0.012f, 2f)) * hl;
                c = Color.Lerp(c, Lighten(body, 0.4f), outer * 0.8f);
                c = Color.Lerp(c, Lighten(body, 0.8f), line * 0.75f);
                c.a = 1f;
                px[j * size + i] = c;
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Tepsi rengi: oyunun turkuaz tepsisi (dokulu eski tepsinin ortalama tonu).</summary>
        public static readonly Color TrayColor = new Color(0.20f, 0.58f, 0.66f, 1f);

        /// <summary>
        /// Taş ağı (kullanıcının smart mesh küpünden ölçülen köşe yarıçapıyla temiz yuvarlak kutu; küpü doğrudan inceltmek şişkin yan
        /// duvarda sırt yapıyordu). 2026-12-04 kararları (kullanıcı: "taşlar tepsiye alt yüzeyi tamamen eşit şekilde oturuyormuş gibi
        /// durmalı", "alttaki taşın üst yüzeyi yuvarlak olmamalı ki taşlar tam otursun", "şekilleri derinlik olarak koy"):
        /// Her katın kenarları yuvarlatılır. <paramref name="crown"/> yığının görünür üst yüzünü seçer.
        /// Gömülü taşların üstü simgesiz ve ortası düzdür. Alt ağ 0 gövde, 1 simge oyuğu (duvar + taban). Sonuç birim yükseklikte (Visual ölçeği StoneHeight).
        /// </summary>
        public static Mesh BakeStone(Mesh src, string n, float height, bool crown, StringBuilder log)
        {
            var v = src.vertices;
            var b = Board3DBuild.BoundsOf(v);
            float sx = 1f / b.size.x, sz = 1f / b.size.z, sy = (sx + sz) * 0.5f;
            var p = v.Select(x => new Vector3((x.x - b.center.x) * sx, (x.y - b.min.y) * sy, (x.z - b.center.z) * sz)).ToArray();
            float h0 = p.Max(x => x.y);
            // Dikey köşe yarıçapı: gövde ortasında köşegen uzaklıktan (yuvarlak kare: d = √2(0,5 − r) + r).
            float diag = p.Where(x => Mathf.Abs(x.y - h0 * 0.5f) < h0 * 0.12f).Select(x => (Mathf.Abs(x.x) + Mathf.Abs(x.z)) / Mathf.Sqrt(2f)).DefaultIfEmpty(0.6f).Max();
            float rc = Mathf.Clamp((Mathf.Sqrt(2f) * 0.5f - diag) / (Mathf.Sqrt(2f) - 1f), 0.04f, 0.2f);
            // Yük taşıyan yüzeyler düz kalırken her katmanın kavisli kenarı ışık alır.
            float bottom = Mathf.Min(rc, 0.035f);
            float topH = Mathf.Min(rc, crown ? 0.14f : 0.055f);
            float topV = crown ? 0.1f : 0.055f;
            // 2026-12-04 (kullanıcı: "Orijinal png olan taşlarımızı bu 3d taşların üst kısmına maskeleyemez misin" → "Dene"): simge ve
            // oyuğu PNG çiziyor; 3D oyma kapalı (açılırsa simge iki kez görünür).
            var regions = crown && EngraveSymbols ? Symbol(n) : new List<Region>();
            var mb = new MeshBuild();
            CapLog = log;
            RoundedBox(mb, height, rc, bottom, 0.045f, topH, topV, regions);
            int bodyTris = mb.T.Count;
            const float depth = 0.05f;
            foreach (var reg in regions) Engrave(mb, reg, height, depth);
            log?.AppendLine($"  - {n} {(crown ? "taç" : "gömülü")}: köşe yarıçapı {rc:0.###}, üst pah {topH:0.###}/{topV:0.###}, alt pah {bottom:0.###}/0.045, {(crown ? $"oyma derinliği {depth}" : "simgesiz")}, {mb.T.Count / 3 + mb.S.Count / 3} üçgen");
            var m = new Mesh { name = "stone_" + n + (crown ? "" : "_flat") };
            m.vertices = mb.V.Select(x => new Vector3(x.x, x.y / height, x.z)).ToArray();
            m.normals = mb.N.Select(x => new Vector3(x.x, x.y * height, x.z).normalized).ToArray();
            // Kristal doku için üstten düzlemsel UV (yan yüzler kenar tonunu alır).
            m.uv = mb.V.Select(x => new Vector2(x.x + 0.5f, x.z + 0.5f)).ToArray();
            if (!EngraveSymbols)
            {
                // Alt ağ 0: üst yüz ve pahın üst kısmı (2B taş PNG'si); alt ağ 1: yan yüzler (taşın düz canlı rengi).
                var top = new List<int>(); var side = new List<int>();
                for (int i = 0; i < mb.T.Count; i += 3)
                {
                    var fn = Vector3.Cross(mb.V[mb.T[i + 1]] - mb.V[mb.T[i]], mb.V[mb.T[i + 2]] - mb.V[mb.T[i]]).normalized;
                    (fn.y > 0.45f ? top : side).AddRange(new[] { mb.T[i], mb.T[i + 1], mb.T[i + 2] });
                }
                mb.T.Clear(); mb.T.AddRange(top);
                // 2026-12-04 (kullanıcı: "2d modelindeki o kristal elmas dokusunu yan taraflarına da veremez miyiz" → "Olur"): yan
                // üçgenler kendi köşelerini alır, UV çevre boyunca sarılır (u: her yüz bir tekrar, aynalı sarım köşede kesintisiz; v: yükseklik).
                var verts = new List<Vector3>(m.vertices); var norms = new List<Vector3>(m.normals); var uvs = new List<Vector2>(m.uv);
                var map = new Dictionary<int, int>();
                mb.S.Clear();
                foreach (int vi in side)
                {
                    if (!map.TryGetValue(vi, out int ni))
                    {
                        ni = verts.Count; map[vi] = ni;
                        var sp = mb.V[vi];
                        verts.Add(verts[vi]); norms.Add(norms[vi]);
                        uvs.Add(new Vector2(Perimeter(sp.x, sp.z), sp.y / height));
                    }
                    mb.S.Add(ni);
                }
                m.vertices = verts.ToArray(); m.normals = norms.ToArray(); m.uv = uvs.ToArray();
            }
            m.subMeshCount = 2;
            m.SetTriangles(mb.T, 0);
            m.SetTriangles(mb.S, 1);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        /// <summary>Ağ biriktirici: köşe, normal, gövde üçgenleri (T) ve simge üçgenleri (S).</summary>
        private sealed class MeshBuild
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<int> T = new List<int>();
            public readonly List<int> S = new List<int>();
            public int Add(Vector3 p, Vector3 n) { V.Add(p); N.Add(n); return V.Count - 1; }

            /// <summary>Üçgeni <paramref name="face"/> yönüne bakacak sargıyla ekler (Unity: Cross(b−a, c−a) ön yüz normali).</summary>
            public void Tri(List<int> into, int a, int b, int c, Vector3 face)
            {
                var fn = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
                if (Vector3.Dot(fn, face) >= 0f) { into.Add(a); into.Add(b); into.Add(c); }
                else { into.Add(a); into.Add(c); into.Add(b); }
            }
        }

        /// <summary>Oyulacak bölge: dış çevre (CCW) ve içindeki adalar (ör. halkanın ortası; tepe yüzeyi olarak kalır).</summary>
        private sealed class Region
        {
            public List<Vector2> Outer;
            public List<List<Vector2>> Islands = new List<List<Vector2>>();
        }

        /// <summary>
        /// Yuvarlak kutu (genişlik/derinlik 1, yükseklik h, pivot alt merkez): dikey köşe yarıçapı rc; alt kenar pahı (bh, bv), üst kenar
        /// pahı (th, tv), eliptik. Üst kapak, oyulacak bölgeler delik bırakılarak üçgenlenir.
        /// </summary>
        private static void RoundedBox(MeshBuild mb, float h, float rc, float bh, float bv, float th, float tv, List<Region> holes)
        {
            const int cornerSeg = 12, bevelSeg = 8;
            var ring = new List<(Vector2 p, Vector2 d)>();
            Vector2[] cc = { new Vector2(0.5f - rc, 0.5f - rc), new Vector2(-(0.5f - rc), 0.5f - rc), new Vector2(-(0.5f - rc), -(0.5f - rc)), new Vector2(0.5f - rc, -(0.5f - rc)) };
            for (int c = 0; c < 4; c++)
                for (int q = 0; q <= cornerSeg; q++)
                {
                    float a = (c * 90f + q * 90f / cornerSeg) * Mathf.Deg2Rad;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    ring.Add((cc[c] + d * rc, d));
                }
            int rn = ring.Count;
            // Profil: (içe kayma, yükseklik, normal yatay, normal dikey).
            var prof = new List<(float inset, float y, float nh, float nv)>();
            for (int q = 0; q <= bevelSeg; q++)
            {
                float t = q / (float)bevelSeg * Mathf.PI / 2f, ch = Mathf.Sin(t), cv = Mathf.Cos(t);
                var nrm = new Vector2(ch / bh, cv / bv).normalized;
                prof.Add((bh * (1f - ch), bv * (1f - cv), nrm.x, -nrm.y));
            }
            for (int q = 0; q <= bevelSeg; q++)
            {
                float t = q / (float)bevelSeg * Mathf.PI / 2f, ch = Mathf.Cos(t), cv = Mathf.Sin(t);
                var nrm = new Vector2(ch / th, cv / tv).normalized;
                prof.Add((th * (1f - ch), h - tv + tv * cv, nrm.x, nrm.y));
            }
            int start = mb.V.Count;
            foreach (var (inset, y, nh, nv) in prof)
                foreach (var (p, d) in ring)
                {
                    var c = p - d * rc;
                    float r = Mathf.Max(0.001f, rc - inset);
                    mb.Add(new Vector3(c.x + d.x * r, y, c.y + d.y * r), new Vector3(d.x * nh, nv, d.y * nh).normalized);
                }
            for (int k = 0; k < prof.Count - 1; k++)
                for (int i = 0; i < rn; i++)
                {
                    int i1 = (i + 1) % rn;
                    int a0 = start + k * rn + i, a1 = start + k * rn + i1, b0 = start + (k + 1) * rn + i, b1 = start + (k + 1) * rn + i1;
                    var outward = new Vector3(ring[i].d.x, 0f, ring[i].d.y) + Vector3.up * prof[k].nv;
                    mb.Tri(mb.T, a0, b0, b1, outward);
                    mb.Tri(mb.T, a0, b1, a1, outward);
                }
            // Alt kapak.
            var bottom = Enumerable.Range(0, rn).Select(i => new Vector2(mb.V[start + i].x, mb.V[start + i].z)).ToList();
            Cap(mb, mb.T, bottom, new List<List<Vector2>>(), 0f, Vector3.down);
            // Üst kapak: oyulacak bölgelerin dış çevresi delik; adalar ayrıca üst yüzey.
            int last = start + (prof.Count - 1) * rn;
            var top = Enumerable.Range(0, rn).Select(i => new Vector2(mb.V[last + i].x, mb.V[last + i].z)).ToList();
            Cap(mb, mb.T, top, holes.Select(x => x.Outer).ToList(), h, Vector3.up);
            foreach (var reg in holes)
                foreach (var isl in reg.Islands) Cap(mb, mb.T, isl, new List<List<Vector2>>(), h, Vector3.up);
        }

        /// <summary>Delikli düz yüzey (y sabit) üçgenleme ve ekleme.</summary>
        public static StringBuilder CapLog;

        private static void Cap(MeshBuild mb, List<int> into, List<Vector2> outer, List<List<Vector2>> holes, float y, Vector3 face)
        {
            var pts = Triangulate(outer, holes, out var tris);
            if (CapLog != null)
            {
                float want = Mathf.Abs(Area(outer)) - holes.Sum(hh => Mathf.Abs(Area(hh))), got = 0f;
                for (int i = 0; i < tris.Count; i += 3) got += Mathf.Abs(Cross(pts[tris[i + 1]] - pts[tris[i]], pts[tris[i + 2]] - pts[tris[i]])) * 0.5f;
                if (Mathf.Abs(want - got) > 1e-4f) CapLog.AppendLine($"    ! kapak alanı {got:0.#####} beklenen {want:0.#####} (delik {holes.Count})");
            }
            int s = mb.V.Count;
            foreach (var q in pts) mb.Add(new Vector3(q.x, y, q.y), face);
            for (int i = 0; i < tris.Count; i += 3) mb.Tri(into, s + tris[i], s + tris[i + 1], s + tris[i + 2], face);
        }

        /// <summary>
        /// Simge oyuğu: bölge sınırları boyunca üst yüzden <paramref name="depth"/> aşağı duvar (normal oyuğun içine), altta düz taban
        /// (adalar delik). Simge alt ağına (S).
        /// </summary>
        private static void Engrave(MeshBuild mb, Region reg, float h, float depth)
        {
            float y0 = h - depth;
            void Wall(List<Vector2> loop, bool island)
            {
                // Oyuk, dış çevrenin içinde ve adanın dışında: duvar normali oyuğa doğru.
                var ccw = EnsureCcw(loop);
                int n = ccw.Count;
                for (int i = 0; i < n; i++)
                {
                    var a = ccw[i]; var c = ccw[(i + 1) % n];
                    var e = (c - a).normalized;
                    var left = new Vector2(-e.y, e.x); // CCW çevrede içe
                    var nrm = island ? -left : left;
                    var nn = new Vector3(nrm.x, 0f, nrm.y);
                    int p0 = mb.Add(new Vector3(a.x, h, a.y), nn), p1 = mb.Add(new Vector3(c.x, h, c.y), nn);
                    int q0 = mb.Add(new Vector3(a.x, y0, a.y), nn), q1 = mb.Add(new Vector3(c.x, y0, c.y), nn);
                    mb.Tri(mb.S, p0, q0, q1, nn);
                    mb.Tri(mb.S, p0, q1, p1, nn);
                }
            }
            Wall(reg.Outer, false);
            foreach (var isl in reg.Islands) Wall(isl, true);
            Cap(mb, mb.S, reg.Outer, reg.Islands, y0, Vector3.up);
        }

        /// <summary>
        /// Simgeler (LayerPalette eşlemesi): kırmızı halka, turkuaz üçgen, mor elmas, inci iki dalga, mavi yıldız. 2B y ekseni +Z
        /// (simgenin üstü kameradan uzağa). Genişlik birimi; üst düz yüzün (yarı genişlik ~0,36) içinde kalır.
        /// </summary>
        private static List<Region> Symbol(string n)
        {
            var l = new List<Region>();
            switch (n)
            {
                case "kirmizi":
                    // 2026-12-04 (kullanıcı: "Kırmızı taşın içindeki yuvarlak halka olmuş ama direkt boş olmalı"): dolu daire oyuk, ada yok.
                    l.Add(new Region { Outer = Circle(0.25f, 72) });
                    break;
                case "turkuaz":
                    l.Add(new Region { Outer = RoundedRegular(3, 0.29f, 0.07f, 90f, 1f, 1f, -0.03f) });
                    break;
                case "mor":
                    l.Add(new Region { Outer = RoundedRegular(4, 0.28f, 0.05f, 90f, 0.82f, 1.05f, 0f) });
                    break;
                case "inci":
                    for (int j = -1; j <= 1; j += 2)
                    {
                        var line = new List<Vector2>();
                        for (int q = 0; q <= 40; q++)
                        {
                            float t = q / 40f, x = Mathf.Lerp(-0.22f, 0.22f, t);
                            line.Add(new Vector2(x, j * 0.085f + 0.045f * Mathf.Sin(t * Mathf.PI * 2f)));
                        }
                        l.Add(new Region { Outer = StripOutline(line, 0.036f) });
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
                        l.Add(new Region { Outer = Offset(pts, -0.015f) });
                        break;
                    }
            }
            foreach (var r in l) { r.Outer = EnsureCcw(r.Outer); for (int i = 0; i < r.Islands.Count; i++) r.Islands[i] = EnsureCcw(r.Islands[i]); }
            return l;
        }

        /// <summary>Açık orta çizgi + yarı genişlik → uçları yarım daire kapalı çevre.</summary>
        private static List<Vector2> StripOutline(List<Vector2> line, float half)
        {
            int cnt = line.Count;
            var left = new List<Vector2>(); var right = new List<Vector2>();
            for (int i = 0; i < cnt; i++)
            {
                var dir = (line[Mathf.Min(cnt - 1, i + 1)] - line[Mathf.Max(0, i - 1)]).normalized;
                var nrm = new Vector2(-dir.y, dir.x);
                left.Add(line[i] + nrm * half); right.Add(line[i] - nrm * half);
            }
            Vector2 Rot(Vector2 d, float a) => new Vector2(d.x * Mathf.Cos(a) - d.y * Mathf.Sin(a), d.x * Mathf.Sin(a) + d.y * Mathf.Cos(a));
            var a0 = line[0]; var z = line[cnt - 1];
            var da = (line[1] - line[0]).normalized; var dz = (line[cnt - 1] - line[cnt - 2]).normalized;
            var o = new List<Vector2>();
            o.AddRange(right);
            for (int q = 1; q < 8; q++) o.Add(z + Rot(dz, -Mathf.PI / 2f + q * Mathf.PI / 8f) * half);
            for (int i = cnt - 1; i >= 0; i--) o.Add(left[i]);
            for (int q = 1; q < 8; q++) o.Add(a0 + Rot(da, Mathf.PI / 2f + q * Mathf.PI / 8f) * half);
            return o;
        }

        private static float Area(List<Vector2> pts)
        {
            float a = 0f;
            for (int i = 0; i < pts.Count; i++) { var p = pts[i]; var c = pts[(i + 1) % pts.Count]; a += p.x * c.y - c.x * p.y; }
            return a * 0.5f;
        }

        private static List<Vector2> EnsureCcw(List<Vector2> pts)
        {
            if (Area(pts) > 0f) return pts;
            var r = new List<Vector2>(pts); r.Reverse(); return r;
        }

        /// <summary>
        /// Delikli çokgen üçgenleme (kulak kırpma): delikler en sağ köşelerinden görünür bir dış köşeye köprüyle dış çevreye katılır.
        /// Dönüş: nokta listesi ve üçgen indisleri (CCW).
        /// </summary>
        private static List<Vector2> Triangulate(List<Vector2> outer, List<List<Vector2>> holes, out List<int> tris)
        {
            var poly = new List<Vector2>(EnsureCcw(outer));
            var hs = holes.Select(hh => { var c = new List<Vector2>(EnsureCcw(hh)); c.Reverse(); return c; })
                .OrderByDescending(hh => hh.Max(q => q.x)).ToList();
            for (int hi = 0; hi < hs.Count; hi++)
            {
                var hole = hs[hi];
                int hv = 0;
                for (int i = 1; i < hole.Count; i++) if (hole[i].x > hole[hv].x) hv = i;
                var hp = hole[hv];
                int best = -1; float bestD = float.MaxValue;
                // Önceki köprülerin çift köşeleri aday değil (yanlış kopyaya bağlanmak çokgeni kendi üstüne katlar).
                var dup = new HashSet<int>();
                for (int i = 0; i < poly.Count; i++)
                    for (int j = i + 1; j < poly.Count; j++)
                        if ((poly[i] - poly[j]).sqrMagnitude < 1e-12f) { dup.Add(i); dup.Add(j); }
                for (int i = 0; i < poly.Count; i++)
                {
                    if (dup.Contains(i)) continue;
                    float d = (poly[i] - hp).sqrMagnitude;
                    if (d >= bestD) continue;
                    if (!Visible(hp, poly[i], poly, hs, hi)) continue;
                    best = i; bestD = d;
                }
                if (best < 0) best = 0;
                var merged = new List<Vector2>(poly.Count + hole.Count + 2);
                for (int i = 0; i <= best; i++) merged.Add(poly[i]);
                for (int i = 0; i <= hole.Count; i++) merged.Add(hole[(hv + i) % hole.Count]);
                for (int i = best; i < poly.Count; i++) merged.Add(poly[i]);
                poly = merged;
            }
            // Kulak kırpma.
            tris = new List<int>();
            var idx = Enumerable.Range(0, poly.Count).ToList();
            int guard = 0;
            while (idx.Count > 3 && guard++ < 100000)
            {
                bool cut = false;
                for (int k = 0; k < idx.Count; k++)
                {
                    int ia = idx[(k - 1 + idx.Count) % idx.Count], ib = idx[k], ic = idx[(k + 1) % idx.Count];
                    var a = poly[ia]; var b = poly[ib]; var c = poly[ic];
                    if (Cross(b - a, c - b) <= 1e-9f) continue;
                    bool inside = false;
                    foreach (int j in idx)
                    {
                        if (j == ia || j == ib || j == ic) continue;
                        var q = poly[j];
                        if ((q - a).sqrMagnitude < 1e-12f || (q - b).sqrMagnitude < 1e-12f || (q - c).sqrMagnitude < 1e-12f) continue;
                        if (InTri(q, a, b, c)) { inside = true; break; }
                    }
                    if (inside) continue;
                    tris.Add(ia); tris.Add(ib); tris.Add(ic);
                    idx.RemoveAt(k);
                    cut = true;
                    break;
                }
                if (!cut)
                {
                    // Sayısal sıkışma: en küçük açılı köşeyi zorla kes.
                    tris.Add(idx[idx.Count - 1]); tris.Add(idx[0]); tris.Add(idx[1]);
                    idx.RemoveAt(0);
                }
            }
            if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
            return poly;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
            return d1 >= -1e-9f && d2 >= -1e-9f && d3 >= -1e-9f;
        }

        private static bool Visible(Vector2 p, Vector2 q, List<Vector2> poly, List<List<Vector2>> holes, int fromHole)
        {
            bool Hits(List<Vector2> loop)
            {
                for (int i = 0; i < loop.Count; i++)
                {
                    var a = loop[i]; var b = loop[(i + 1) % loop.Count];
                    if ((a - p).sqrMagnitude < 1e-12f || (b - p).sqrMagnitude < 1e-12f || (a - q).sqrMagnitude < 1e-12f || (b - q).sqrMagnitude < 1e-12f) continue;
                    if (SegX(p, q, a, b)) return true;
                }
                return false;
            }
            if (Hits(poly)) return false;
            for (int i = fromHole; i < holes.Count; i++) if (Hits(holes[i])) return false;
            return true;
        }

        private static bool SegX(Vector2 p1, Vector2 p2, Vector2 q1, Vector2 q2)
        {
            float d1 = Cross(p2 - p1, q1 - p1), d2 = Cross(p2 - p1, q2 - p1), d3 = Cross(q2 - q1, p1 - q1), d4 = Cross(q2 - q1, p2 - q1);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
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
            return l.Select(x => new Vector2(x.x * scaleX, x.y * scaleY + shiftY)).ToList();
        }

        /// <summary>Kapalı çokgeni köşe dış normali boyunca kaydırır (eksi: içe), sivri köşede gönye sınırlı.</summary>
        public static List<Vector2> Offset(List<Vector2> pts, float d)
        {
            int n = pts.Count;
            var o = new List<Vector2>(n);
            float sgn = Area(pts) > 0 ? 1f : -1f;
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
