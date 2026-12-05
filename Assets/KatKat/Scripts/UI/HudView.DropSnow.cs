using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-05 kar bölümü (kullanıcı: "Su bölümündeki mekanizma olacak. ve suyun aktığı ağız kar püskürtecek"; onaylı tasarım): tank,
    /// boru, vana ağzı püskürtmesi ve görev simgesi için kar dokuları (yumuşak beyaz, mavi gölgeli, ışıltılı). Seçim
    /// <see cref="HudView.DropWaterShow"/>'da.
    /// </summary>
    public sealed partial class HudView
    {
        private static Texture2D _snowBody, _snowTop, _snowStream, _pipeSnowTex;
        private static Sprite _snowIcon;

        /// <summary>Kar rengi: <paramref name="shade"/> 0 gölgeli mavi … 1 parlak beyaz.</summary>
        private static Color SnowColor(float shade) => Color.Lerp(new Color(0.62f, 0.74f, 0.92f), new Color(0.98f, 0.99f, 1f), Mathf.Clamp01(shade));

        private static Texture2D SnowTex(string name, int w, int h, float cell, int seed, float baseShade, bool readable = false)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            int tw = Mathf.Max(1, Mathf.RoundToInt(w / cell)), th = Mathf.Max(1, Mathf.RoundToInt(h / cell));
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Yumuşak kabarık benekler (iki ölçek) ve seyrek ışıltılar.
                    float n = TileNoise(x, y, w / (float)tw, tw, th, seed) * 0.6f + TileNoise(x, y, w / (float)(tw * 3), tw * 3, th * 3, seed + 5) * 0.4f;
                    var c = SnowColor(baseShade + (n - 0.5f) * 0.45f);
                    float g = Grain(x, y, seed + 9);
                    if (g > 0.985f) c = Color.Lerp(c, Color.white, 0.9f);
                    else if (g < 0.02f) c = Color.Lerp(c, new Color(0.7f, 0.82f, 1f), 0.4f);
                    c.a = 1f;
                    t.SetPixel(x, y, c);
                }
            t.Apply(false, !readable);
            return t;
        }

        private static Texture2D SnowBody() => _snowBody != null ? _snowBody : (_snowBody = SnowTex("TankSnow", 256, 160, 20f, 41, 0.78f));

        /// <summary>Tank kar yüzeyi: yumuşak tümsekli, üstte parlak beyaz kenar.</summary>
        private static Texture2D SnowTop()
        {
            if (_snowTop != null) return _snowTop;
            const int W = 128, H = 32;
            _snowTop = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "TankSnowTop", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int x = 0; x < W; x++)
            {
                float a = x / (float)W * Mathf.PI * 2f;
                float crest = H * (0.58f + 0.14f * Mathf.Sin(a * 2f + 0.4f) + 0.06f * Mathf.Sin(a * 5f));
                for (int y = 0; y < H; y++)
                {
                    float d = crest - y;
                    Color c;
                    if (d < -1f) c = Color.clear;
                    else if (d < 3f) c = Color.Lerp(Color.white, SnowColor(0.9f), Mathf.Clamp01(d / 3f));
                    else c = SnowColor(0.84f - 0.04f * Mathf.Clamp01(d / 12f));
                    if (d >= -1f && d < 0f) c.a *= 1f + d;
                    _snowTop.SetPixel(x, y, c);
                }
            }
            _snowTop.Apply(false, true);
            return _snowTop;
        }

        /// <summary>Vana ağzından çıkan kar: dağınık tanelerden yumuşak kenarlı bulut (dikeyde tekrarlanır).</summary>
        private static Texture2D SnowStream()
        {
            if (_snowStream != null) return _snowStream;
            const int W = 32, H = 64;
            _snowStream = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "SnowStream", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W;
                    float side = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.3f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / 0.3f));
                    float n = TileNoise(x, y, 8f, 4, 8, 47);
                    float g = Grain(x / 2, y / 2, 48);
                    float a = Mathf.Clamp01(side * (0.35f + n * 0.5f) + (g > 0.8f ? side * 0.6f : 0f));
                    var c = SnowColor(0.85f + n * 0.15f);
                    c.a = a;
                    _snowStream.SetPixel(x, y, c);
                }
            _snowStream.Apply(false, true);
            return _snowStream;
        }

        private static Texture2D PipeSnowTex() => _pipeSnowTex != null ? _pipeSnowTex : (_pipeSnowTex = SnowTex("PipeSnow", 64, 16, 8f, 43, 0.8f));

        /// <summary>Görev ve vana simgesi: altı kollu buz mavisi kar tanesi (kollarda çatallar, ortada altıgen, parlak kenar).</summary>
        private static Sprite SnowIcon()
        {
            if (_snowIcon != null) return _snowIcon;
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "SnowIcon", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float th = Mathf.Atan2(v, u) + Mathf.PI / 2f;
                    // Altı kola katla: kol ekseni boyunca uzaklık (along) ve eksene dik uzaklık (across).
                    float seg = Mathf.PI / 3f;
                    float a6 = Mathf.Repeat(th + seg * 0.5f, seg) - seg * 0.5f;
                    float along = r * Mathf.Cos(a6), across = Mathf.Abs(r * Mathf.Sin(a6));
                    float arm = along > 0f && along < 0.86f ? across - 0.075f * (1f - along * 0.4f) : 9f;
                    // Çatallar: kolun 0,5 ve 0,7'sinde 60° açıyla dışa uzanan kısa dallar.
                    float br = 9f;
                    for (int k = 0; k < 2; k++)
                    {
                        float at = k == 0 ? 0.48f : 0.68f, len = k == 0 ? 0.24f : 0.16f;
                        float dx = along - at, dy = across;
                        // Dal yönü (cos 60, sin 60).
                        float pa = dx * 0.5f + dy * 0.866f, pc = Mathf.Abs(-dx * 0.866f + dy * 0.5f);
                        if (pa > 0f && pa < len) br = Mathf.Min(br, pc - 0.055f);
                    }
                    float hex = r - 0.2f;
                    float sd = Mathf.Min(Mathf.Min(arm, br), hex);
                    float a = Mathf.Clamp01(-sd * 60f + 0.5f);
                    if (a <= 0f) { tex.SetPixel(x, y, Color.clear); continue; }
                    // Gövde açık buz mavisi, kenarı koyu mavi çizgi, ortası beyaz parıltı.
                    var c = Color.Lerp(new Color(0.78f, 0.92f, 1f), Color.white, Mathf.Clamp01(1f - r * 1.6f));
                    c = Color.Lerp(c, new Color(0.25f, 0.5f, 0.85f), Mathf.Clamp01((sd + 0.03f) / 0.03f) * 0.75f);
                    c.a = a;
                    tex.SetPixel(x, y, c);
                }
            tex.Apply(false, true);
            _snowIcon = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _snowIcon.hideFlags = HideFlags.DontSave;
            return _snowIcon;
        }
    }
}
