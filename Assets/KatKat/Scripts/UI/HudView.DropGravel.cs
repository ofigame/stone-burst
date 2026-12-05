using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-05 çakıl (kullanıcı: "Uygun, çakıla geç"): tank, boru, gider akıntısı ve görev simgesi için yuvarlak, gri-kahve çakıl
    /// taşı dokuları (Voronoi; taş araları koyu, sol üstten ışık). Seçim <see cref="HudView.DropWaterShow"/>'da.
    /// </summary>
    public sealed partial class HudView
    {
        private static Texture2D _gravelBody, _gravelTop, _gravelStream, _pipeGravelTex;
        private static Sprite _gravelIcon;

        /// <summary>Çakıl taşı rengi (taşa göre değişir): açık gri, sıcak bej, koyu kahve-gri.</summary>
        private static Color PebbleColor(float h)
        {
            if (h < 0.35f) return Color.Lerp(new Color(0.62f, 0.60f, 0.58f), new Color(0.74f, 0.72f, 0.69f), h / 0.35f);
            if (h < 0.7f) return Color.Lerp(new Color(0.70f, 0.60f, 0.48f), new Color(0.80f, 0.70f, 0.56f), (h - 0.35f) / 0.35f);
            return Color.Lerp(new Color(0.46f, 0.41f, 0.37f), new Color(0.56f, 0.50f, 0.44f), (h - 0.7f) / 0.3f);
        }

        /// <summary>Piksel (x, y) için çakıl rengi; <paramref name="cell"/> taş boyu (piksel), döşeme <paramref name="tw"/> × <paramref name="th"/>
        /// ızgara hücresinde tekrarlanır. a: taş içi (0 aralık).</summary>
        private static Color Pebble(float x, float y, float cell, int tw, int th, int seed)
        {
            float gx = x / cell, gy = y / cell;
            int ix = Mathf.FloorToInt(gx), iy = Mathf.FloorToInt(gy);
            float f1 = 9f, f2 = 9f;
            Vector2 c1 = default;
            int id = 0;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int cx = ix + i, cy = iy + j;
                    int wx = ((cx % tw) + tw) % tw, wy = th > 0 ? ((cy % th) + th) % th : cy;
                    var p = new Vector2(cx + 0.2f + 0.6f * Grain(wx, wy, seed), cy + 0.2f + 0.6f * Grain(wx, wy, seed + 7));
                    float d = (p - new Vector2(gx, gy)).magnitude;
                    if (d < f1) { f2 = f1; f1 = d; c1 = p; id = wx * 131 + wy * 17; }
                    else if (d < f2) f2 = d;
                }
            float gap = f2 - f1;
            float inside = Mathf.Clamp01((gap - 0.18f) / 0.1f);
            var col = PebbleColor(Grain(id, 3, seed + 11));
            // Yuvarlak çakıl: kenara uzaklıkla kubbe yüksekliği, sol üstten ışık, parlak benek.
            var off = new Vector2(gx, gy) - c1;
            float hgt = Mathf.Sqrt(Mathf.Clamp01((gap - 0.2f) / 0.4f));
            var dir = off.sqrMagnitude > 1e-6f ? off.normalized : Vector2.zero;
            float lit = Mathf.Clamp01(0.55f + Vector2.Dot(dir, new Vector2(-0.7f, 0.7f)) * (1f - hgt) * 0.9f);
            col *= (0.55f + 0.45f * hgt) * Mathf.Lerp(0.75f, 1.2f, lit);
            float hl = Mathf.Clamp01(1f - (off - new Vector2(-0.12f, 0.12f)).magnitude / 0.12f) * hgt;
            col = Color.Lerp(col, Color.white, hl * 0.45f);
            var dark = Color.Lerp(new Color(0.12f, 0.10f, 0.08f), PebbleColor(Grain(id, 9, seed)) * 0.42f, 0.5f + 0.5f * Mathf.Sin(gx * 9f + gy * 7f));
            var c = Color.Lerp(dark, col, inside);
            c.a = 1f;
            return c;
        }

        private static Texture2D PebbleTex(string name, int w, int h, float cell, int seed, float alpha)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            int tw = Mathf.RoundToInt(w / cell), th = Mathf.RoundToInt(h / cell);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = Pebble(x + 0.5f, y + 0.5f, w / (float)tw, tw, th, seed);
                    c.a = alpha;
                    t.SetPixel(x, y, c);
                }
            t.Apply(false, true);
            return t;
        }

        private static Texture2D GravelBody() => _gravelBody != null ? _gravelBody : (_gravelBody = PebbleTex("TankGravel", 128, 96, 16f, 21, 1f));

        /// <summary>Tank çakıl yüzeyi: tümsekli üst kenar, üstte tek tek duran taşlar.</summary>
        private static Texture2D GravelTop()
        {
            if (_gravelTop != null) return _gravelTop;
            const int W = 128, H = 32;
            _gravelTop = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "TankGravelTop", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int x = 0; x < W; x++)
            {
                float a = x / (float)W * Mathf.PI * 2f;
                float crest = H * (0.5f + 0.1f * Mathf.Sin(a * 2f) + 0.08f * Mathf.Sin(a * 7f + 0.4f));
                for (int y = 0; y < H; y++)
                {
                    var c = Pebble(x + 0.5f, y + 0.5f, 16f, 8, 0, 22);
                    float d = crest - y;
                    c.a = Mathf.Clamp01(d + 1f);
                    _gravelTop.SetPixel(x, y, c);
                }
            }
            _gravelTop.Apply(false, true);
            return _gravelTop;
        }

        /// <summary>Gider akıntısı: düşen çakıl taşları (ortada yoğun, kenarda seyrek).</summary>
        private static Texture2D GravelStream()
        {
            if (_gravelStream != null) return _gravelStream;
            const int W = 32, H = 64;
            _gravelStream = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "GravelStream", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W;
                    var c = Pebble(x + 0.5f, y + 0.5f, 8f, 4, 8, 23);
                    float side = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.25f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / 0.25f));
                    // Taş araları saydam: düşen ayrı taşlar.
                    float lum = c.r + c.g + c.b;
                    c.a = lum > 0.75f ? side : 0f;
                    _gravelStream.SetPixel(x, y, c);
                }
            _gravelStream.Apply(false, true);
            return _gravelStream;
        }

        private static Texture2D PipeGravelTex() => _pipeGravelTex != null ? _pipeGravelTex : (_pipeGravelTex = PebbleTex("PipeGravel", 64, 16, 8f, 24, 0.95f));

        /// <summary>Görev simgesi: üç çakıl taşından küçük yığın.</summary>
        private static Sprite GravelIcon()
        {
            if (_gravelIcon != null) return _gravelIcon;
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "GravelIcon", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            // Taşlar: merkez, yarıçap (x, y), renk tohumu; arkadan öne.
            var stones = new[]
            {
                new Vector4(42f, 46f, 30f, 24f), new Vector4(88f, 44f, 32f, 25f), new Vector4(64f, 82f, 30f, 24f),
            };
            float[] tone = { 0.2f, 0.55f, 0.85f };
            var px = new Color[S * S];
            for (int k = 0; k < stones.Length; k++)
            {
                var s = stones[k];
                var baseC = PebbleColor(tone[k]);
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float dx = (x + 0.5f - s.x) / s.z, dy = (y + 0.5f - s.y) / s.w;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        if (r > 1.04f) continue;
                        float a = Mathf.Clamp01((1.04f - r) * 18f);
                        float lit = Mathf.Clamp01(0.55f + (-dx + dy) * 0.45f);
                        var c = baseC * Mathf.Lerp(0.7f, 1.15f, lit);
                        float hl = Mathf.Clamp01(1f - new Vector2(dx + 0.35f, dy - 0.4f).magnitude / 0.35f);
                        c = Color.Lerp(c, Color.white, hl * 0.45f);
                        c = Color.Lerp(c, new Color(0.22f, 0.18f, 0.15f), Mathf.Clamp01((r - 0.86f) / 0.18f) * 0.85f);
                        c.a = 1f;
                        int i = y * S + x;
                        px[i] = Color.Lerp(px[i], c, a);
                        px[i].a = Mathf.Max(px[i].a, a);
                    }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            _gravelIcon = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _gravelIcon.hideFlags = HideFlags.DontSave;
            return _gravelIcon;
        }
    }
}
