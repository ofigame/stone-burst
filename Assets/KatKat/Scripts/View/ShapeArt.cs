using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// 2026-12-02 iki katlı bölüm testi, üst kat şekilleri (kullanıcı: "ilk katta mevcut taşlarımız değil şekiller olacak"). Koddan
    /// üretilen parlak, kabarık şekiller: altın daire, mavi üçgen, pembe baklava, yeşil altıgen. Dolgu üstten alta açıktan koyuya,
    /// beyaz kontur, sol üstte parlama, altta yumuşak gölge. Doku bir kez üretilir.
    /// </summary>
    public static class ShapeArt
    {
        public const int Count = 4;
        private static readonly Sprite[] _sprites = new Sprite[Count];

        private static readonly Color[] Top =
        {
            new Color(1f, 0.86f, 0.36f), new Color(0.45f, 0.75f, 1f), new Color(1f, 0.55f, 0.75f), new Color(0.5f, 0.9f, 0.5f),
        };
        private static readonly Color[] Bottom =
        {
            new Color(0.93f, 0.55f, 0.08f), new Color(0.12f, 0.38f, 0.85f), new Color(0.82f, 0.18f, 0.45f), new Color(0.1f, 0.6f, 0.3f),
        };

        public static Color Tint(int kind) => Bottom[Mathf.Clamp(kind, 0, Count - 1)];

        public static Sprite Get(int kind)
        {
            kind = Mathf.Clamp(kind, 0, Count - 1);
            if (_sprites[kind] != null) return _sprites[kind];
            const int N = 160;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "shape_" + kind };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    // p: −1..1, y yukarı +
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float d = Sdf(kind, u, v);             // içeride −
                    float ds = Sdf(kind, u - 0.03f, v + 0.07f); // gölge (aşağı kaymış)
                    float aa = 1.5f / N * 2f;
                    var c = new Color(0f, 0f, 0f, 0f);
                    // gölge
                    float sa = Mathf.Clamp01(0.5f - ds / 0.06f) * 0.35f;
                    c = new Color(0.05f, 0.04f, 0.08f, sa);
                    if (d < aa)
                    {
                        float body = Mathf.Clamp01(0.5f - d / aa);
                        float t = Mathf.Clamp01((v + 0.85f) / 1.7f); // 0 alt, 1 üst
                        var fill = Color.Lerp(Bottom[kind], Top[kind], t);
                        // iç kenara doğru hafif koyulaşma (kabarıklık)
                        float rim = Mathf.Clamp01(1f + d / 0.22f);
                        fill = Color.Lerp(fill, Bottom[kind] * 0.85f, rim * 0.35f);
                        // beyaz kontur
                        float outline = Mathf.Clamp01(1f - Mathf.Abs(d + 0.045f) / 0.04f);
                        fill = Color.Lerp(fill, Color.white, outline * 0.95f);
                        // parlama (sol üst elips)
                        float gx = (u + 0.22f) / 0.42f, gy = (v - 0.36f) / 0.2f;
                        float g = Mathf.Clamp01(1f - (gx * gx + gy * gy));
                        fill = Color.Lerp(fill, Color.white, g * 0.55f * (d < -0.08f ? 1f : 0f));
                        fill.a = 1f;
                        c = Color.Lerp(c, fill, body);
                        c.a = Mathf.Max(c.a, body);
                    }
                    px[y * N + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _sprites[kind] = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
            return _sprites[kind];
        }

        private static Sprite _slab;

        private static float Box(float x, float y, float h, float r)
        {
            float qx = Mathf.Abs(x) - h + r, qy = Mathf.Abs(y) - h + r;
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        /// <summary>
        /// Kare taş + kare yuva (kullanıcı: "alt katmandaki mevcut taşlarımız kare bir taşa sabit olacak. hücre çukurumuz yerine kare
        /// taşımızın kare yuvası olacak"): kumtaşı rengi kabarık kare (üst-sol ışık, alt-sağ gölge pahı), ortada gömük kare yuva
        /// (üst-sol iç gölge, alt-sağ ışık kenarı). Hücre boyunda çizilir; katlı taşlar yuvada durur.
        /// </summary>
        public static Sprite Slab
        {
            get
            {
                if (_slab != null) return _slab;
                const int N = 200;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "square_slab" };
                var px = new Color32[N * N];
                var top = new Color(0.84f, 0.78f, 0.67f);
                var lite = new Color(0.97f, 0.94f, 0.87f);
                var dark = new Color(0.52f, 0.46f, 0.37f);
                var pit = new Color(0.42f, 0.37f, 0.3f);
                var pitDeep = new Color(0.25f, 0.21f, 0.17f);
                float aa = 2f / N;
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f; // v yukarı +
                        float d = Box(u, v, 0.96f, 0.12f);
                        var c = new Color(0f, 0f, 0f, 0f);
                        if (d < aa)
                        {
                            float cov = Mathf.Clamp01(0.5f - d / aa);
                            const float bev = 0.1f;
                            float edge = Mathf.Clamp01(1f + d / bev);
                            float dir = Mathf.Clamp((v - u) / 1.2f, -1f, 1f); // üst-sol +, alt-sağ −
                            var col = Color.Lerp(top, dir > 0f ? lite : dark, edge * (0.25f + 0.65f * Mathf.Abs(dir)));
                            // ince taş dokusu
                            float n = Mathf.Sin(x * 0.37f + y * 0.11f) * Mathf.Sin(y * 0.29f - x * 0.07f);
                            col = Color.Lerp(col, n > 0f ? lite : dark, Mathf.Abs(n) * 0.06f);
                            // yuva
                            float dp = Box(u, v, 0.74f, 0.1f);
                            if (dp < aa)
                            {
                                float pc = Mathf.Clamp01(0.5f - dp / aa);
                                float inner = Mathf.Clamp01(1f + dp / 0.16f);
                                float wall = Mathf.Clamp((v - u) / 1.1f, -1f, 1f);
                                var pcol = Color.Lerp(pit, wall > 0f ? pitDeep : Color.Lerp(pit, lite, 0.45f), inner * Mathf.Abs(wall));
                                col = Color.Lerp(col, pcol, pc);
                            }
                            col.a = cov;
                            c = col;
                        }
                        px[y * N + x] = c;
                    }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                _slab = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
                return _slab;
            }
        }

        /// <summary>İşaretli uzaklık (−1..1 alanında; içeride negatif).</summary>
        private static float Sdf(int kind, float x, float y)
        {
            switch (kind)
            {
                case 0: return Mathf.Sqrt(x * x + y * y) - 0.78f; // daire
                case 1: // üçgen (yukarı bakan, yuvarlatılmış)
                {
                    const float r = 0.1f;
                    float k = Mathf.Sqrt(3f);
                    float px = Mathf.Abs(x), py = y + 0.22f;
                    float s = 0.8f - r;
                    px -= s; py += s / k;
                    if (px + k * py > 0f) { float nx = (px - k * py) * 0.5f, ny = (-k * px - py) * 0.5f; px = nx; py = ny; }
                    px -= Mathf.Clamp(px, -2f * s, 0f);
                    return -Mathf.Sqrt(px * px + py * py) * Mathf.Sign(py) - r;
                }
                case 2: // baklava
                    return (Mathf.Abs(x) * 0.95f + Mathf.Abs(y) * 0.8f) - 0.72f;
                default: // altıgen
                {
                    float px = Mathf.Abs(x), py = Mathf.Abs(y);
                    const float kx = -0.866025f, ky = 0.5f, r = 0.68f;
                    float dot = Mathf.Min(kx * px + ky * py, 0f) * 2f;
                    px -= dot * kx; py -= dot * ky;
                    px -= Mathf.Clamp(px, -0.577f * r, 0.577f * r);
                    py -= r;
                    return Mathf.Sqrt(px * px + py * py) * Mathf.Sign(py) - 0.06f;
                }
            }
        }
    }
}
