using System.Collections.Generic;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-05 blok indirme buz makinesi (kullanıcı: "alttan 3 satırı buz makinası çıkacak ve donduracak. Üstleri buz kaplanacak";
    /// "buz seviyeye göre kalın olur"; "Taşların üzeri buz kaplı olsun aralarıda kar gibi buz olsun daha yoğun ... taşları ayıran çizgi
    /// gibi görünecek"; "Buzun bittiği noktadaki köşesi keskin olmasın, daha oval olsun. Taşların arasına dolan buz daha alçakta olsun").
    /// <para>Her buzlu hücrede iki katman: taşın üst yüzünde yarı saydam buz kapağı (kalınlıkla koyulaşır, çatlar) ve taşın yarı
    /// yüksekliğinde, komşu hücrelere taşan kar yatağı. Kar yatağı taşların altında kaldığı için yalnız taş aralarında ve buzlu alanın
    /// kenarında görünür; dışa bakan köşeleri yuvarlak. Kat kırılınca sarsılır, son kat kırılınca küçülüp kaybolur.</para>
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private sealed class IceCap
        {
            public Transform Root;
            public MeshRenderer Top, Bed;
            public int Hits, Sides = -1;
            public float T, Delay;
            public bool Leaving, Fresh;
        }

        private IceCap[] _ice = new IceCap[0];
        private bool _iceShapeDirty;
        private static readonly Texture2D[] IceTex = new Texture2D[4];
        private static readonly Dictionary<int, Texture2D> SnowTex = new Dictionary<int, Texture2D>();
        private readonly Dictionary<int, Material> _iceMats = new Dictionary<int, Material>();

        /// <summary>Kar yatağının yüksekliği (taş boyunun oranı) ve hücreden taşma payı.</summary>
        private const float SnowBedHeight = 1f, SnowBedSpread = 1.5f;
        /// <summary>Taş arası kar oluğunun hücre kenarından içe genişliği ve taş yüzündeki buz kapağının hücreye oranı.</summary>
        private const float SnowGroove = 0.075f, CapSize = 0.9f;

        /// <summary>Hücrenin buz kalınlığı (0 yok). <paramref name="delay"/>: yeni kapağın belirme gecikmesi (sn).</summary>
        public void SetIce(int row, int col, int hits, float delay = 0f)
        {
            if (_cellRoots == null || _rows <= 0) return;
            int i = row * _cols + col;
            if (i < 0 || i >= _cellRoots.Length || _cellRoots[i] == null) return;
            if (_ice.Length != _cellRoots.Length) { IceClear(); _ice = new IceCap[_cellRoots.Length]; }
            var cap = _ice[i];
            hits = Mathf.Clamp(hits, 0, 3);
            if (hits == 0)
            {
                if (cap != null && !cap.Leaving) { cap.Leaving = true; cap.T = 0f; cap.Delay = 0f; _iceShapeDirty = true; }
                return;
            }
            if (cap == null || cap.Root == null)
            {
                cap = _ice[i] = MakeCap(i);
                cap.Hits = hits; cap.Delay = delay; cap.Fresh = true;
                cap.Top.sharedMaterial = IceMaterial(hits);
                cap.Root.localScale = new Vector3(0f, 1f, 0f);
                _iceShapeDirty = true;
                return;
            }
            if (cap.Leaving) { cap.Leaving = false; cap.T = 0f; _iceShapeDirty = true; }
            if (cap.Hits != hits)
            {
                cap.Hits = hits;
                cap.Top.sharedMaterial = IceMaterial(hits);
                cap.T = 0f; // sarsıntı yeniden
                cap.Delay = 0f;
            }
        }

        public int IceAt(int row, int col)
        {
            int i = row * _cols + col;
            return i >= 0 && i < _ice.Length && _ice[i] != null && !_ice[i].Leaving ? _ice[i].Hits : 0;
        }

        private IceCap MakeCap(int i)
        {
            var s = S;
            var root = new GameObject("Ice").transform;
            root.SetParent(_cellRoots[i], false);
            var cap = new IceCap { Root = root };
            cap.Top = Quad(root, "IceTop", s.StoneHeight + 0.03f, new Vector3(s.CellSizeX * CapSize, 1f, s.CellSizeZ * CapSize));
            cap.Bed = Quad(root, "Snow", s.StoneHeight * SnowBedHeight + 0.015f, new Vector3(s.CellSizeX * SnowBedSpread, 1f, s.CellSizeZ * SnowBedSpread));
            return cap;
        }

        private static MeshRenderer Quad(Transform parent, string name, float y, Vector3 scale)
        {
            var go = new GameObject(name);
            go.layer = FloorLayer;
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            go.transform.localScale = scale;
            return r;
        }

        private bool IceOn(int r, int c)
        {
            if (r < 0 || c < 0 || r >= _rows || c >= _cols) return false;
            var cap = _ice[r * _cols + c];
            return cap != null && cap.Root != null && !cap.Leaving;
        }

        /// <summary>Kar yatağının dışa bakan kenarları (bit: 1 üst, 2 sağ, 4 alt, 8 sol = komşu buzsuz) değişince doku seçilir.</summary>
        private void IceShapes()
        {
            _iceShapeDirty = false;
            for (int r = 0; r < _rows; r++)
                for (int c = 0; c < _cols; c++)
                {
                    var cap = _ice[r * _cols + c];
                    if (cap == null || cap.Root == null) continue;
                    int sides = (IceOn(r - 1, c) ? 0 : 1) | (IceOn(r, c + 1) ? 0 : 2) | (IceOn(r + 1, c) ? 0 : 4) | (IceOn(r, c - 1) ? 0 : 8);
                    if (sides == cap.Sides) continue;
                    cap.Sides = sides;
                    cap.Bed.sharedMaterial = SnowMaterial(sides, c, r);
                }
        }

        private void IceTick(float dt)
        {
            if (_ice.Length == 0) return;
            if (_iceShapeDirty) IceShapes();
            for (int i = 0; i < _ice.Length; i++)
            {
                var c = _ice[i];
                if (c == null || c.Root == null) continue;
                if (c.Delay > 0f) { c.Delay -= dt; continue; }
                c.T += dt;
                float k;
                if (c.Leaving)
                {
                    // Son kat: kısa şişme, sonra küçülüp kaybolur.
                    float u = Mathf.Clamp01(c.T / 0.28f);
                    k = u < 0.3f ? 1f + 0.12f * (u / 0.3f) : 1.12f * (1f - (u - 0.3f) / 0.7f);
                    if (u >= 1f) { KillIce(c.Root.gameObject); _ice[i] = null; _iceShapeDirty = true; continue; }
                }
                else
                {
                    float u = Mathf.Clamp01(c.T / 0.32f);
                    if (c.Fresh)
                    {
                        // Belirme: sıfırdan biraz taşarak oturur.
                        float b = u - 1f;
                        k = 1f + 2.4f * b * b * b + 1.4f * b * b;
                        if (u >= 1f) c.Fresh = false;
                    }
                    else k = u >= 1f ? 1f : 1f - Mathf.Sin(u * Mathf.PI * 2.5f) * 0.12f * (1f - u); // kat kırılması: sarsıntı
                    k = Mathf.Max(0f, k);
                }
                c.Root.localScale = new Vector3(k, 1f, k);
            }
        }

        /// <summary>Buz kapağı animasyonlarını anında bitirir (yakalama ve test).</summary>
        private void IceFinish()
        {
            for (int i = 0; i < _ice.Length; i++)
            {
                var c = _ice[i];
                if (c == null || c.Root == null) continue;
                if (c.Leaving) { KillIce(c.Root.gameObject); _ice[i] = null; continue; }
                c.Delay = 0f; c.Fresh = false; c.T = 1f;
                c.Root.localScale = Vector3.one;
            }
            if (_ice.Length > 0) IceShapes();
        }

        private void IceClear()
        {
            foreach (var c in _ice) if (c != null && c.Root != null) KillIce(c.Root.gameObject);
            _ice = new IceCap[0];
        }

        private static void KillIce(GameObject go)
        {
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
        }

        private Material IceMaterial(int hits) => Mat(hits, IceTexture(hits), 3050);

        private Material SnowMaterial(int sides, int col, int row) => Mat(1000 + (row * 64 + col) * 16 + sides, SnowTexture(sides, col, row), 3040);

        private Material Mat(int key, Texture2D tex, int queue)
        {
            if (_iceMats.TryGetValue(key, out var m) && m != null) return m;
            var sh = Resources.Load<Shader>("Shaders/KatKatBoard3D");
            m = new Material(sh) { name = "Ice" + key, hideFlags = HideFlags.DontSave };
            m.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            m.renderQueue = queue;
            m.mainTexture = tex;
            _iceMats[key] = m;
            return m;
        }

        /// <summary>Taş yüzündeki buz kapağı (önceden çarpılmış alfa): buz mavisi, kırağı kenarı, köşe parlaması; kalınlıkla koyulaşır, çatlar.</summary>
        private static Texture2D IceTexture(int hits)
        {
            if (IceTex[hits] != null) return IceTex[hits];
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Ice" + hits, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float fill = hits == 1 ? 0.6f : hits == 2 ? 0.72f : 0.82f;
            var deep = new Color(0.42f, 0.76f, 1f);
            var light = new Color(0.86f, 0.97f, 1f);
            float radius = n * 0.2f, rim = n * (0.07f + 0.015f * hits);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float ex = Mathf.Min(fx, n - fx), ey = Mathf.Min(fy, n - fy);
                float inner = ex < radius && ey < radius
                    ? radius - Mathf.Sqrt((radius - ex) * (radius - ex) + (radius - ey) * (radius - ey))
                    : Mathf.Min(ex, ey);
                if (inner <= 0f) { px[y * n + x] = default; continue; }
                float edgeA = Mathf.Clamp01(inner / 1.5f);
                float g = (fx + (n - fy)) / (2f * n);
                var c = Color.Lerp(deep, light, g * 0.7f);
                float a = fill;
                float grain = Hash(x, y, hits);
                // Kenarda topaklı kırağı (aradaki kar yatağıyla birleşir).
                float clump = Noise(fx / 6f, fy / 6f, hits);
                float fe = rim * (0.6f + 0.8f * clump);
                if (inner < fe)
                {
                    float r = 1f - inner / fe;
                    float f = Mathf.Clamp01(r * 1.4f + (grain - 0.5f) * 0.3f);
                    c = Color.Lerp(c, new Color(0.95f, 0.98f, 1f), 0.85f * f);
                    a = Mathf.Lerp(a, 0.96f, f);
                }
                if (Hash(x * 3 + 7, y * 5 + 1, hits) > 0.975f) { c = Color.Lerp(c, Color.white, 0.7f); a = Mathf.Max(a, 0.8f); }
                float hx = fx / n - 0.27f, hy = (n - fy) / n - 0.25f;
                float hl = Mathf.Clamp01(1f - Mathf.Sqrt(hx * hx * 2.2f + hy * hy * 5f) / 0.2f);
                if (hl > 0f) { c = Color.Lerp(c, Color.white, 0.75f * hl); a = Mathf.Lerp(a, 0.9f, hl); }
                if (hits >= 2 && Crack(fx / n, fy / n, hits)) { c = Color.Lerp(c, Color.white, 0.85f); a = 0.92f; }
                a *= edgeA;
                px[y * n + x] = new Color32((byte)(c.r * a * 255f), (byte)(c.g * a * 255f), (byte)(c.b * a * 255f), (byte)(a * 255f));
            }
            t.SetPixels32(px);
            t.Apply(true, false);
            IceTex[hits] = t;
            return t;
        }

        /// <summary>
        /// Kar yatağı: taş aralarındaki olukta yoğun, topaklı kar (taşa yakın kenarı gölgeli). Buzlu alanın dışa bakan kenarında kar
        /// doğal biçimde taşar (kullanıcı: "Kar bitişindeki alana kısmen doğal olarak taşsın. Görünüm ve dağılımı doğal olsun"):
        /// kenar boyunca düzensiz genişlikte yığıntı, yer yer dil gibi uzanan topaklar, ötede seyrek kar taneleri; iki kenarı da dışa
        /// bakan köşe oval. Desen tahta koordinatıyla örneklenir: komşu hücrelerin taşması kesintisiz sürer, tekrar eden görüntü olmaz.
        /// </summary>
        private static Texture2D SnowTexture(int sides, int col, int row)
        {
            int key = (row * 64 + col) * 16 + sides;
            if (SnowTex.TryGetValue(key, out var cached) && cached != null) return cached;
            const int n = 192;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Snow" + key, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            
            // Doku v=1 dünya +z (ekranın üstü, satır -1).
            bool up = (sides & 1) != 0, right = (sides & 2) != 0, down = (sides & 4) != 0, left = (sides & 8) != 0;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float u = (fx / n - 0.5f) * SnowBedSpread + 0.5f, v = (fy / n - 0.5f) * SnowBedSpread + 0.5f;
                float gx = col + u, gy = v - row; // tahta koordinatı (üst satırın altı = bu satırın üstü)
                bool outX = u < 0f || u > 1f, outY = v < 0f || v > 1f;
                bool hC = u < 0.5f ? left : right, vC = v < 0.5f ? down : up;
                // Komşu buzlu hücreye doğru taşan kısım o hücrenin; çapraz taşma yalnız dışa bakan (oval) köşede.
                if ((outX && !hC) || (outY && !vC)) { px[y * n + x] = default; continue; }
                float el = left ? u : 1e5f, er = right ? 1f - u : 1e5f, eb = down ? v : 1e5f, et = up ? 1f - v : 1e5f;
                float ex = Mathf.Min(el, er), ey = Mathf.Min(eb, et);
                // Dışa bakan sınıra işaretli uzaklık (içeride +); oval köşe dışarıda da daire olarak sürer.
                const float or = 0.24f;
                float outer = hC && vC && ex < or && ey < or ? or - Mathf.Sqrt((or - ex) * (or - ex) + (or - ey) * (or - ey)) : Mathf.Min(ex, ey);
                // Taşma: kenar boyunca değişen genişlik (yığıntı + dil gibi uzanan topaklar).
                // Uzun dalga: kenarın bir kısmında kalın yığıntı, bir kısmında yok denecek kadar ince; kısa dalga: dil gibi uzanan topaklar.
                float n1 = Noise(gx * 1.4f + 3.1f, gy * 1.4f + 5.7f, 21), n2 = Noise(gx * 4.5f, gy * 4.5f, 22);
                float drift = Mathf.Clamp01((n1 - 0.32f) / 0.55f);
                float spill = Mathf.Min(0.21f, 0.008f + 0.15f * drift * drift + 0.06f * Mathf.Max(0f, n2 - 0.5f) * 2f * (0.3f + drift));
                float a, depth;
                Color c;
                float grain = Hash(x + col * 977, y + row * 613, 11);
                float shade = Noise(gx * 32f, gy * 32f, 12);
                var snow = Color.Lerp(new Color(0.8f, 0.9f, 1f), new Color(0.98f, 0.99f, 1f), Mathf.Clamp01(shade * 1.2f + (grain - 0.5f) * 0.25f));
                if (outer < 0f)
                {
                    // Alanın dışı: taşan kar; uca doğru incelir, ötede seyrek kar taneleri.
                    float o = -outer;
                    if (o < spill)
                    {
                        float tip = Mathf.Clamp01((spill - o) / 0.03f);
                        a = 0.95f * tip;
                        c = Color.Lerp(snow, new Color(0.72f, 0.84f, 1f), (1f - tip) * 0.5f);
                    }
                    else
                    {
                        float fleck = Noise(gx * 26f, gy * 26f, 23);
                        float reach = Mathf.Clamp01(1f - (o - spill) / 0.06f) * Mathf.Clamp01((0.24f - o) / 0.02f);
                        if (fleck < 0.74f || reach <= 0f) { px[y * n + x] = default; continue; }
                        a = Mathf.Clamp01((fleck - 0.74f) / 0.06f) * reach * 0.9f;
                        c = snow;
                    }
                    if (grain > 0.97f) c = Color.white;
                    px[y * n + x] = new Color32((byte)(c.r * a * 255f), (byte)(c.g * a * 255f), (byte)(c.b * a * 255f), (byte)(a * 255f));
                    continue;
                }
                // 2026-12-05 (kullanıcı: "Taşların arasına dolan buz daha alçakta olsun"): içeride kar yalnız taş aralarındaki olukta
                // (hücre kenarından içe SnowGroove, taş köşesi kadar yuvarlak); taşa yakın kenarı gölgeli (taş duvarının gölgesi).
                float cx = Mathf.Min(u, 1f - u), cy = Mathf.Min(v, 1f - v);
                const float cr = 0.2f;
                float d = cx < cr && cy < cr && cx > 0f && cy > 0f ? cr - Mathf.Sqrt((cr - cx) * (cr - cx) + (cr - cy) * (cr - cy)) : Mathf.Min(cx, cy);
                // Dışa bakan kenarda oluk biraz daha geniş (taşma ile birleşir).
                float groove = SnowGroove * (0.8f + 0.45f * Noise(gx * 27f, gy * 27f, 6)) + (outer < 0.1f ? 0.03f * (1f - outer / 0.1f) : 0f);
                if (d >= groove) { px[y * n + x] = default; continue; }
                depth = Mathf.Clamp01(d / groove);
                a = 0.97f * Mathf.Clamp01((groove - d) / (groove * 0.18f));
                c = Color.Lerp(snow, new Color(0.5f, 0.64f, 0.86f), depth * depth * 0.75f);
                if (grain > 0.975f && depth < 0.6f) c = Color.white;
                px[y * n + x] = new Color32((byte)(c.r * a * 255f), (byte)(c.g * a * 255f), (byte)(c.b * a * 255f), (byte)(a * 255f));
            }
            t.SetPixels32(px);
            t.Apply(true, false);
            SnowTex[key] = t;
            return t;
        }

        /// <summary>Yumuşak değer gürültüsü (0–1).</summary>
        private static float Noise(float x, float y, int k)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix, iy, k), b = Hash(ix + 1, iy, k), c = Hash(ix, iy + 1, k), d = Hash(ix + 1, iy + 1, k);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Hash(int x, int y, int k)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + k * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        private static bool Crack(float u, float v, int hits)
        {
            // Merkeze yakın bir noktadan çıkan kırık çizgiler (2 kat: 3 kol, 3 kat: 5 kol).
            float cx = 0.58f, cy = 0.42f;
            float dx = u - cx, dy = v - cy, r = Mathf.Sqrt(dx * dx + dy * dy);
            if (r < 0.04f || r > 0.4f) return false;
            float ang = Mathf.Atan2(dy, dx);
            int arms = hits == 2 ? 3 : 5;
            for (int k = 0; k < arms; k++)
            {
                float a0 = k * Mathf.PI * 2f / arms + 0.4f + 0.18f * Mathf.Sin(r * 22f + k);
                float da = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, a0 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                if (Mathf.Abs(da) * r < 0.011f) return true;
            }
            return false;
        }
    }
}
