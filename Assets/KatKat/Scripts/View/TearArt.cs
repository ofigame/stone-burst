using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// 2026-12-02 yırtık hücre testi (kullanıcı görseli: krem kâğıt zemin, üstte yırtık; yırtığın içinde sıradaki taş). Koddan:
    /// <list type="bullet">
    /// <item><see cref="Ground"/>: krem, hafif kâğıt dokulu kare hücre zemini; delikli sürümde üstte yırtık delik — tırtıklı,
    /// açık renkli kâğıt lifleri, dışa kıvrılan kenar ve deliğin içine düşen gölge (alttaki taşın üstüne biner).</item>
    /// <item><see cref="Cavity"/>: deliğin dibi (koyu boşluk, sıradaki taşın arkasında).</item>
    /// </list>
    /// Ölçüler hücre birimi (1 = hücre); delik merkezi hücre merkezine göre <see cref="HoleY"/>.
    /// </summary>
    public static class TearArt
    {
        public const float HoleY = 0.375f, HoleRx = 0.165f, HoleRy = 0.082f;
        private const int N = 256;
        private static Sprite _ground, _groundHole, _cavity;

        public static Sprite Ground(bool hole)
        {
            if (hole ? _groundHole != null : _ground != null) return hole ? _groundHole : _ground;
            var s = Make(hole);
            if (hole) _groundHole = s; else _ground = s;
            return s;
        }

        private static float Hash(float x) { x = Mathf.Sin(x * 127.1f) * 43758.5453f; return x - Mathf.Floor(x); }

        /// <summary>Yırtığın açıya bağlı tırtıklı yarıçapı (1 = düz elips).</summary>
        private static float Jag(float a)
        {
            float j = 1f + 0.10f * Mathf.Sin(5f * a + 1.3f) + 0.06f * Mathf.Sin(11f * a + 0.4f);
            // keskin dişler: açı dilimleri başına rastgele uzunluk
            float k = a * 9.5f, f = k - Mathf.Floor(k);
            float tooth = Mathf.Lerp(Hash(Mathf.Floor(k)), Hash(Mathf.Floor(k) + 1f), f);
            float saw = 1f - Mathf.Abs(f * 2f - 1f);
            return j + 0.10f * tooth * saw;
        }

        private static Sprite Make(bool hole)
        {
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = hole ? "tear_ground_hole" : "tear_ground" };
            var px = new Color32[N * N];
            var cream = new Color(0.968f, 0.929f, 0.871f);
            var creamDark = new Color(0.90f, 0.85f, 0.77f);
            var fiber = new Color(1f, 0.985f, 0.95f);
            var curlShade = new Color(0.78f, 0.68f, 0.55f);
            float aa = 1.6f / N;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N - 0.5f, v = (y + 0.5f) / N - 0.5f; // hücre birimi, merkez 0, y yukarı
                    // yuvarlak köşeli kare (komşuyla neredeyse bitişik)
                    float qx = Mathf.Abs(u) - 0.5f + 0.035f, qy = Mathf.Abs(v) - 0.5f + 0.035f;
                    float box = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f)) + Mathf.Min(Mathf.Max(qx, qy), 0f) - 0.035f;
                    float cov = Mathf.Clamp01(0.5f - box / aa);
                    if (cov <= 0f) { px[y * N + x] = new Color32(0, 0, 0, 0); continue; }
                    // kâğıt dokusu ve kenara doğru hafif koyulaşma
                    float n = 0.5f * Hash(x * 0.37f + y * 1.31f) + 0.5f * (Mathf.Sin(x * 0.21f) * Mathf.Sin(y * 0.17f) * 0.5f + 0.5f);
                    var c = Color.Lerp(cream, creamDark, Mathf.Clamp01((box + 0.06f) / 0.06f) * 0.35f + n * 0.05f);
                    float a = cov;
                    if (hole)
                    {
                        float dx = u / HoleRx, dy = (v - HoleY) / HoleRy;
                        float e = Mathf.Sqrt(dx * dx + dy * dy);
                        float ang = Mathf.Atan2(dy, dx);
                        float j = Jag(ang);
                        // dışa kıvrılan kâğıt dilleri: dişli, geniş (görseldeki gibi); dişler deliğin tırtığıyla aynı açılarda
                        float k2 = ang * 7.5f, f2 = k2 - Mathf.Floor(k2);
                        float flap = Mathf.Lerp(Hash(Mathf.Floor(k2) + 7f), Hash(Mathf.Floor(k2) + 8f), f2) * (1f - Mathf.Abs(f2 * 2f - 1f));
                        float rim = j + 0.22f + 0.32f * flap + 0.05f * Mathf.Sin(23f * ang);
                        if (e < j)
                        {
                            // delik: saydam; üst kenarın kâğıt saçağı sıradaki taşa koyu gölge düşürür, kenarlarda derinlik
                            float edgeShade = Mathf.Clamp01((e - (j - 0.5f)) / 0.5f);
                            float top = Mathf.Clamp01(dy * 0.9f + 0.35f);
                            float sh = Mathf.Clamp01(edgeShade * edgeShade * 0.6f + top * edgeShade * 0.55f);
                            px[y * N + x] = new Color32(52, 30, 14, (byte)(sh * 215f * cov));
                            continue;
                        }
                        if (e < j + 0.07f)
                        {
                            // kâğıt kalınlığı: kesik kenarda ince kahverengi çizgi
                            float t = (e - j) / 0.07f;
                            c = Color.Lerp(new Color(0.62f, 0.47f, 0.32f), new Color(0.84f, 0.72f, 0.56f), t);
                        }
                        else if (e < rim)
                        {
                            // kıvrık dil: içeride açık (ışık alır), dışa doğru kremle birleşir; lifli doku; alt yarı hafif gölgede
                            float t = (e - j - 0.07f) / Mathf.Max(1e-3f, rim - j - 0.07f);
                            var fc = Color.Lerp(fiber, cream, t * 0.75f);
                            float fib = Hash(Mathf.Floor(ang * 70f) + Mathf.Floor(e * 30f) * 3.1f);
                            fc = Color.Lerp(fc, Color.white, fib * 0.3f * (1f - t));
                            fc = Color.Lerp(fc, new Color(0.86f, 0.77f, 0.64f), Mathf.Clamp01(-dy * 0.8f) * 0.35f * (1f - t));
                            c = fc;
                        }
                        else if (e < rim + 0.3f)
                        {
                            // dilin kâğıda düşen yumuşak kahverengi gölgesi (alt-sağa doğru biraz daha koyu)
                            float t = (e - rim) / 0.3f;
                            float side = 0.65f + 0.35f * Mathf.Clamp01(-dy * 0.6f + dx * 0.2f);
                            c = Color.Lerp(c, curlShade, (1f - t) * (1f - t) * 0.45f * side);
                        }
                    }
                    c.a = a;
                    px[y * N + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }

        /// <summary>Deliğin dibi: sıradaki taşın arkasındaki koyu boşluk (elips; 1 birim = hücre).</summary>
        public static Sprite Cavity
        {
            get
            {
                if (_cavity != null) return _cavity;
                const int M = 128;
                var tex = new Texture2D(M, M, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "tear_cavity" };
                var px = new Color32[M * M];
                for (int y = 0; y < M; y++)
                    for (int x = 0; x < M; x++)
                    {
                        float u = (x + 0.5f) / M * 2f - 1f, v = (y + 0.5f) / M * 2f - 1f;
                        float e = Mathf.Sqrt(u * u + v * v);
                        float a = Mathf.Clamp01((1f - e) * 8f);
                        var c = Color.Lerp(new Color(0.16f, 0.1f, 0.06f), new Color(0.36f, 0.24f, 0.15f), Mathf.Clamp01(-v * 0.5f + 0.3f));
                        px[y * M + x] = new Color(c.r, c.g, c.b, a);
                    }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                _cavity = Sprite.Create(tex, new Rect(0, 0, M, M), new Vector2(0.5f, 0.5f), M);
                return _cavity;
            }
        }
    }
}
