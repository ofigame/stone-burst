using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// 2026-12-05 sürpriz taş (kullanıcı: "inen bloklarda taşlardan biri sürpriz bağımsız bir taş olacak"): gümüş-lila sedef yüz,
    /// yumuşak kabartma kenarı ve ortada parlak altın soru işareti. 3D taşın üst yüz kapağı (önceden çarpılmış alfa) ve sıradaki blok
    /// önizlemesinin simgesi aynı çizimden.
    /// </summary>
    public static class MysteryArt
    {
        private static Texture2D _premul, _plain;
        private static Sprite _sprite;

        /// <summary>Taş gövdesinin (yan yüzler) sürprizdeki rengi.</summary>
        public static readonly Color Body = new Color(0.74f, 0.70f, 0.90f);

        public static Texture2D Tex(bool premultiplied)
        {
            if (premultiplied && _premul != null) return _premul;
            if (!premultiplied && _plain != null) return _plain;
            const int S = 128;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = premultiplied ? "MysteryCap" : "MysteryIcon", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                    // Yuvarlak köşeli kare.
                    float qx = Mathf.Abs(u) - 0.72f, qy = Mathf.Abs(v) - 0.72f;
                    float box = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - 0.24f;
                    float a = Mathf.Clamp01(-box * 60f);
                    if (a <= 0f) { t.SetPixel(x, y, Color.clear); continue; }
                    // Sedef: üstten aydınlık lila-gümüş, altta koyu mor; çapraz yumuşak parıltı.
                    var c = Color.Lerp(new Color(0.55f, 0.48f, 0.80f), new Color(0.95f, 0.93f, 1f), Mathf.SmoothStep(0f, 1f, (v + 1f) * 0.5f));
                    float sheen = Mathf.Exp(-Mathf.Pow((u + v) * 1.4f - 0.5f, 2f) * 3f) * 0.18f;
                    c += new Color(sheen, sheen * 0.95f, sheen * 1.1f);
                    // Kabartma kenarı: içte parlak çizgi, en dışta koyu kontur.
                    float edge = -box;
                    c = Color.Lerp(c, new Color(1f, 1f, 1f), Mathf.Clamp01(1f - Mathf.Abs(edge - 0.07f) / 0.03f) * 0.45f * Mathf.Clamp01(v + 0.6f));
                    c = Color.Lerp(c, new Color(0.30f, 0.22f, 0.52f), Mathf.Clamp01(1f - edge / 0.035f) * 0.7f);
                    // Soru işareti: yay + kuyruk + nokta.
                    // 2026-12-07: önizleme simgesi (düz doku) soru işaretsiz, beyaz boş platform; tahtada sürpriz taş boş platform.
                    if (!premultiplied)
                    {
                        c = Color.Lerp(new Color(0.86f, 0.84f, 0.93f), new Color(1f, 1f, 1f), Mathf.SmoothStep(0f, 1f, (v + 1f) * 0.5f));
                        c = Color.Lerp(c, new Color(0.62f, 0.58f, 0.76f), Mathf.Clamp01(1f - edge / 0.035f) * 0.6f);
                        c.a = a;
                        t.SetPixel(x, y, c);
                        continue;
                    }
                    float q = Question(u, v * 1.05f + 0.02f);
                    float qa = Mathf.Clamp01(-q * 60f + 0.5f);
                    if (qa > 0f)
                    {
                        // 2026-12-05 (kullanıcı: "soru işaretini çukur gibi yap tıpkı diğer taşlar gibi"): yüzeye oyulmuş, taşla aynı tonda
                        // koyu çukur. Işık üstten: oyuğun üst iç duvarı gölgede, alt iç duvarı aydınlık; dibi yumuşak koyu.
                        const float W = 0.045f;
                        float above = Question(u, (v + W) * 1.05f + 0.02f), below = Question(u, (v - W) * 1.05f + 0.02f);
                        float shadow = Mathf.Clamp01(above * 40f + 0.5f);
                        float lit = Mathf.Clamp01(below * 40f + 0.5f);
                        var hole = c * 0.72f;
                        hole = Color.Lerp(hole, c * 0.5f, shadow * 0.8f);
                        hole = Color.Lerp(hole, Color.Lerp(c, Color.white, 0.35f), lit * 0.75f);
                        hole.a = 1f;
                        c = Color.Lerp(c, hole, qa);
                    }
                    else
                    {
                        // Oyuğun dış kenarı: altta ince parlak dudak.
                        float lip = Mathf.Clamp01(1f - q / 0.025f) * Mathf.Clamp01(Question(u, (v + 0.03f) * 1.05f + 0.02f) * -30f + 0.5f);
                        c = Color.Lerp(c, Color.white, lip * 0.3f);
                    }
                    c.a = a;
                    if (premultiplied) { c.r *= a; c.g *= a; c.b *= a; }
                    t.SetPixel(x, y, c);
                }
            t.Apply(true, true);
            if (premultiplied) _premul = t; else _plain = t;
            return t;
        }

        /// <summary>Soru işaretinin işaretli uzaklığı (içi negatif).</summary>
        private static float Question(float u, float v)
        {
            var p = new Vector2(u, v);
            var c = new Vector2(0f, 0.24f);
            const float R = 0.3f, T = 0.09f;
            var d = p - c;
            float th = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            var e0 = c + new Vector2(Mathf.Cos(200f * Mathf.Deg2Rad), Mathf.Sin(200f * Mathf.Deg2Rad)) * R;
            var e1 = c + new Vector2(Mathf.Cos(-55f * Mathf.Deg2Rad), Mathf.Sin(-55f * Mathf.Deg2Rad)) * R;
            float arc = th >= -55f || th <= -160f ? Mathf.Abs(d.magnitude - R) - T : Mathf.Min((p - e0).magnitude, (p - e1).magnitude) - T;
            var tailEnd = new Vector2(0f, -0.2f);
            float tail = Seg(p, e1, tailEnd) - T;
            float dot = (p - new Vector2(0f, -0.47f)).magnitude - 0.11f;
            return Mathf.Min(arc, Mathf.Min(tail, dot));
        }

        private static float Seg(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - a - ab * h).magnitude;
        }

        public static Sprite Sprite()
        {
            if (_sprite != null) return _sprite;
            var t = Tex(false);
            _sprite = UnityEngine.Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
            _sprite.hideFlags = HideFlags.DontSave;
            return _sprite;
        }
    }
}
