using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-05 lav (kullanıcı: "Uygun, lava geç"): tank, boru, gider akıntısı ve görev simgesi için parlak, akkor lav dokuları
    /// (sarı-turuncu akkor damarlar, aralarda koyu kızıl kabuk). Seçim <see cref="HudView.DropWaterShow"/>'da.
    /// </summary>
    public sealed partial class HudView
    {
        private static Texture2D _lavaBody, _lavaTop, _lavaStream, _pipeLavaTex;
        private static Sprite _lavaIcon;

        /// <summary>Yumuşak tekrarlı gürültü (döşemede dikiş yok): <paramref name="p"/> piksel, <paramref name="cell"/> ölçek.</summary>
        private static float TileNoise(float x, float y, float cell, int tw, int th, int seed)
        {
            float gx = x / cell, gy = y / cell;
            int ix = Mathf.FloorToInt(gx), iy = Mathf.FloorToInt(gy);
            float fx = gx - ix, fy = gy - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float H(int a, int b) => Grain(((a % tw) + tw) % tw, th > 0 ? ((b % th) + th) % th : b, seed);
            return Mathf.Lerp(Mathf.Lerp(H(ix, iy), H(ix + 1, iy), fx), Mathf.Lerp(H(ix, iy + 1), H(ix + 1, iy + 1), fx), fy);
        }

        /// <summary>Lav rengi: <paramref name="heat"/> 0 koyu kabuk … 1 akkor sarı.</summary>
        private static Color LavaColor(float heat)
        {
            // 2026-12-05 (kullanıcı: "daha kızıl ve yoğun olsun"): tahtadaki lavla aynı kesit (KatKatWater LavaCol).
            if (heat < 0.4f) return Color.Lerp(new Color(0.30f, 0.02f, 0.01f), new Color(0.78f, 0.06f, 0.01f), heat / 0.4f);
            if (heat < 0.75f) return Color.Lerp(new Color(0.78f, 0.06f, 0.01f), new Color(1f, 0.28f, 0.02f), (heat - 0.4f) / 0.35f);
            return Color.Lerp(new Color(1f, 0.28f, 0.02f), new Color(1f, 0.72f, 0.22f), Mathf.Clamp01((heat - 0.75f) / 0.25f));
        }

        private static Texture2D LavaTex(string name, int w, int h, float cell, int seed, float alpha, float hot, bool readable = false)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            int tw = Mathf.RoundToInt(w / cell), th = Mathf.RoundToInt(h / cell);
            int tw2 = tw * 2, th2 = th * 2;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float n = TileNoise(x, y, w / (float)tw, tw, th, seed) * 0.65f + TileNoise(x, y, w / (float)tw2, tw2, th2, seed + 3) * 0.35f;
                    // Akkor damarlar: gürültünün orta değerleri boyunca ince parlak çizgiler; aralar kabuk.
                    float vein = 1f - Mathf.Clamp01(Mathf.Abs(n - 0.5f) / 0.06f);
                    float heat = Mathf.Clamp01(hot * 0.68f + vein * 0.45f + (n - 0.5f) * 0.35f);
                    var c = LavaColor(heat);
                    c.a = alpha;
                    t.SetPixel(x, y, c);
                }
            t.Apply(false, !readable);
            return t;
        }

        private static Texture2D LavaBody() => _lavaBody != null ? _lavaBody : (_lavaBody = LavaTex("TankLava", 128, 96, 16f, 31, 1f, 0.75f));

        /// <summary>Tank lav yüzeyi: yavaş dalgalı, akkor parlak kenarlı.</summary>
        private static Texture2D LavaTop()
        {
            if (_lavaTop != null) return _lavaTop;
            const int W = 128, H = 32;
            _lavaTop = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "TankLavaTop", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int x = 0; x < W; x++)
            {
                float a = x / (float)W * Mathf.PI * 2f;
                float crest = H * (0.55f + 0.12f * Mathf.Sin(a * 2f) + 0.06f * Mathf.Sin(a * 5f + 1f));
                for (int y = 0; y < H; y++)
                {
                    float d = crest - y;
                    Color c;
                    if (d < -1f) c = Color.clear;
                    else if (d < 3f) c = Color.Lerp(new Color(1f, 0.92f, 0.5f), LavaColor(0.8f), Mathf.Clamp01(d / 3f));
                    else c = LavaColor(0.75f + 0.15f * Mathf.Sin(x * 0.3f + y * 0.2f));
                    if (d >= -1f && d < 0f) c.a *= 1f + d;
                    _lavaTop.SetPixel(x, y, c);
                }
            }
            _lavaTop.Apply(false, true);
            return _lavaTop;
        }

        /// <summary>Gider akıntısı: akkor, kenarları koyulaşan kalın lav (dikeyde tekrarlanır).</summary>
        private static Texture2D LavaStream()
        {
            if (_lavaStream != null) return _lavaStream;
            const int W = 32, H = 64;
            _lavaStream = LavaTex("LavaStream", W, H, 8f, 32, 1f, 0.95f, true);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W;
                    float side = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.2f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / 0.2f));
                    var c = _lavaStream.GetPixel(x, y);
                    c = Color.Lerp(LavaColor(0.3f), c, Mathf.Clamp01(side * 1.6f));
                    c.a = side;
                    _lavaStream.SetPixel(x, y, c);
                }
            _lavaStream.Apply(false, true);
            return _lavaStream;
        }

        private static Texture2D PipeLavaTex() => _pipeLavaTex != null ? _pipeLavaTex : (_pipeLavaTex = LavaTex("PipeLava", 64, 16, 8f, 33, 0.92f, 0.85f));

        /// <summary>Görev simgesi: akkor lav damlası (alt yuvarlak, üst sivri), koyu kabuk lekeleri ve parlak benek.</summary>
        private static Sprite LavaIcon()
        {
            if (_lavaIcon != null) return _lavaIcon;
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "LavaIcon", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                    // Damla: alt daire (merkez v -0.25, yarıçap 0.62) + üste sivrilen koni.
                    float dc = new Vector2(u, v + 0.25f).magnitude;
                    float cone = v > -0.25f ? Mathf.Abs(u) - 0.62f * Mathf.Clamp01(1f - (v + 0.25f) / 1.12f) : 9f;
                    float sd = Mathf.Min(dc - 0.62f, cone);
                    float a = Mathf.Clamp01(-sd * 40f);
                    if (a <= 0f) { tex.SetPixel(x, y, Color.clear); continue; }
                    float n = TileNoise(x, y, 18f, 8, 8, 34);
                    float vein = 1f - Mathf.Clamp01(Mathf.Abs(n - 0.5f) / 0.1f);
                    float heat = Mathf.Clamp01(0.55f + vein * 0.4f + (0.2f - dc) * 0.3f);
                    var c = LavaColor(heat);
                    float hl = Mathf.Clamp01(1f - new Vector2(u + 0.22f, v + 0.05f).magnitude / 0.22f);
                    c = Color.Lerp(c, new Color(1f, 0.97f, 0.8f), hl * 0.7f);
                    c = Color.Lerp(c, new Color(0.25f, 0.03f, 0.02f), Mathf.Clamp01((sd + 0.08f) / 0.08f) * 0.8f);
                    c.a = a;
                    tex.SetPixel(x, y, c);
                }
            tex.Apply(false, true);
            _lavaIcon = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _lavaIcon.hideFlags = HideFlags.DontSave;
            return _lavaIcon;
        }
    }
}
