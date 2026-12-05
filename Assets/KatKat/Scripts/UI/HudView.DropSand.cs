using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-05 kum (kullanıcı: "su gibi çakıl, kum ve lav yapacağız" → "evet başlayalım"): tank, boru, gider akıntısı ve görev simgesi
    /// için kum dokuları (sıcak altın sarısı, taneli). Su dokularıyla aynı ölçü ve düzende; seçim <see cref="HudView.DropWaterShow"/>'da.
    /// </summary>
    public sealed partial class HudView
    {
        private static Texture2D _sandGrad, _sandTop, _sandStream, _pipeSandTex;
        private static Sprite _sandIcon;

        private static readonly Color SandLight = new Color(0.98f, 0.84f, 0.55f), SandMid = new Color(0.90f, 0.70f, 0.40f),
            SandDark = new Color(0.72f, 0.50f, 0.26f);

        private static float Grain(int x, int y, int seed)
        {
            uint h = (uint)(x * 73856093 ^ y * 19349663 ^ seed * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xffff) / 65535f;
        }

        private static Color Grainy(Color c, int x, int y, int seed, float amt)
        {
            float g = Grain(x, y, seed);
            if (g > 0.93f) return Color.Lerp(c, new Color(1f, 0.96f, 0.85f), 0.6f);
            if (g < 0.08f) return Color.Lerp(c, SandDark * 0.85f, 0.5f);
            float k = (g - 0.5f) * amt;
            return new Color(Mathf.Clamp01(c.r + k), Mathf.Clamp01(c.g + k), Mathf.Clamp01(c.b + k * 0.8f), c.a);
        }

        /// <summary>Tank kumu: altta koyu, üstte açık, taneli.</summary>
        private static Texture2D SandGradient()
        {
            if (_sandGrad != null) return _sandGrad;
            const int W = 256, H = 160;
            _sandGrad = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "TankSand", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float k = y / (H - 1f);
                    var c = Color.Lerp(SandDark, SandMid, Mathf.Sqrt(k));
                    // Hafif yatay katmanlar.
                    c = Color.Lerp(c, SandLight, 0.12f * (0.5f + 0.5f * Mathf.Sin(y * 0.2f + Mathf.Sin(x * 0.04f) * 1.5f)));
                    // 2026-12-05 premium (kullanıcı: "görsel sorunlarını düzelt"): iri piksel kareler yerine ince tane ve yumuşak benek.
                    float mott = TileNoise(x, y, 16f, W / 16, H / 16, 5) * 0.6f + TileNoise(x, y, 6.4f, 40, 25, 6) * 0.4f;
                    c *= 0.94f + 0.1f * mott;
                    c.a = 1f;
                    _sandGrad.SetPixel(x, y, Grainy(c, x, y, 1, 0.07f));
                }
            _sandGrad.Apply(false, true);
            return _sandGrad;
        }

        /// <summary>Tank kum yüzeyi: yumuşak tümsekli, üstte açık parlak kenar.</summary>
        private static Texture2D SandTop()
        {
            if (_sandTop != null) return _sandTop;
            const int W = 128, H = 32;
            _sandTop = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "TankSandTop", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int x = 0; x < W; x++)
            {
                float a = x / (float)W * Mathf.PI * 2f;
                float crest = H * (0.5f + 0.12f * Mathf.Sin(a) + 0.06f * Mathf.Sin(a * 3f + 0.7f));
                for (int y = 0; y < H; y++)
                {
                    float d = crest - y;
                    Color c;
                    if (d < -1f) c = Color.clear;
                    else if (d < 2.5f) c = Color.Lerp(new Color(1f, 0.93f, 0.72f), SandMid, Mathf.Clamp01(d / 2.5f));
                    else c = Grainy(SandMid, x / 2, y / 2, 2, 0.08f);
                    if (d >= -1f && d < 0f) c.a *= 1f + d;
                    _sandTop.SetPixel(x, y, c);
                }
            }
            _sandTop.Apply(false, true);
            return _sandTop;
        }

        /// <summary>Gider akıntısı: dökülen kum taneleri (kenarlarda seyrek, ortada yoğun; dikeyde tekrarlanır).</summary>
        private static Texture2D SandStream()
        {
            if (_sandStream != null) return _sandStream;
            const int W = 32, H = 64;
            _sandStream = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "SandStream", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W;
                    float side = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.3f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / 0.3f));
                    float g = Grain(x, y, 3);
                    var c = Grainy(Color.Lerp(SandMid, SandLight, 0.4f + 0.3f * Mathf.Sin(u * 9f)), x, y, 4, 0.2f);
                    // Ortada dolu, kenarda seyrelen taneler.
                    c.a = side > g * 0.85f ? Mathf.Lerp(0.75f, 1f, side) : 0f;
                    _sandStream.SetPixel(x, y, c);
                }
            _sandStream.Apply(false, true);
            return _sandStream;
        }

        /// <summary>Borudaki kum: dikeyde altı koyu, üstü açık; taneli.</summary>
        private static Texture2D PipeSandTex()
        {
            if (_pipeSandTex != null) return _pipeSandTex;
            const int W = 64, H = 16;
            _pipeSandTex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "PipeSand", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var c = Grainy(Color.Lerp(SandDark, SandLight, y / (H - 1f)), x, y, 5, 0.2f);
                    c.a = 0.9f;
                    _pipeSandTex.SetPixel(x, y, c);
                }
            _pipeSandTex.Apply(false, true);
            return _pipeSandTex;
        }

        /// <summary>Görev simgesi: taneli kum tepeciği (alt kenarı düz, gölgeli yan, parlak sırt).</summary>
        private static Sprite SandIcon()
        {
            if (_sandIcon != null) return _sandIcon;
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "SandIcon", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S;
                    // Tepe: çan biçimi, taban v 0.16.
                    float top = 0.16f + 0.66f * Mathf.Exp(-u * u * 3.2f) - 0.04f;
                    float baseY = 0.16f - 0.06f * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u));
                    float inside = Mathf.Clamp01((top - v) * S * 0.5f) * Mathf.Clamp01((v - baseY) * S * 0.5f) * Mathf.Clamp01((0.98f - Mathf.Abs(u)) * S * 0.5f);
                    if (inside <= 0f) { tex.SetPixel(x, y, Color.clear); continue; }
                    // Işık soldan üstten: sol yamaç açık, sağ yamaç gölgeli; sırtta parlak çizgi; dış kenarda koyu hat.
                    float slope = -u * Mathf.Exp(-u * u * 3.2f);
                    var c = Color.Lerp(SandDark, SandLight, Mathf.Clamp01(0.55f + slope * 0.9f + (v - 0.3f) * 0.4f));
                    float rim = Mathf.Clamp01(1f - (top - v) * S / 6f);
                    c = Color.Lerp(c, new Color(1f, 0.95f, 0.78f), rim * 0.6f * Mathf.Clamp01(0.6f + slope));
                    c = Grainy(c, x / 2, y / 2, 6, 0.18f);
                    float edge = Mathf.Clamp01(1f - Mathf.Min(top - v, v - baseY) * S / 4f);
                    c = Color.Lerp(c, new Color(0.45f, 0.28f, 0.12f), edge * 0.7f);
                    c.a = inside;
                    tex.SetPixel(x, y, c);
                }
            tex.Apply(false, true);
            _sandIcon = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _sandIcon.hideFlags = HideFlags.DontSave;
            return _sandIcon;
        }
    }
}
