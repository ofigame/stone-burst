using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Küre harita bükmesi (2026-11-28, kullanıcı: "küre gibi çeviriyormuşum gibi"; "alt kısım küre olmayacak üst kısım küre olacak.
    /// alt kısım normal görünecek"; "incelterek küre görüntüsü verme. sağdan soldan tam ekran olsun görsel. Üstten %15 boşluk ver
    /// o boşlukta gökyüzü ve bulutlar olsun").
    /// <para>Sınır satırının (<see cref="Yb"/>) altı düz; üstünde yüzey yalnız dikeyde R yarıçaplı kürenin üstünden kıvrılıp
    /// bakandan uzaklaşır (θ = (y − Yb)/R, perspektifle kısalır); θ = 90° ufuk: düz, tam genişlik. Ufkun arkası görünmez; üstünde
    /// gökyüzü ve bulutlar (MenuView.Globe).</para>
    /// </summary>
    public static class GlobeWarp
    {
        public static bool On;
        public static float Yb, R = 1000f, Dist = 3f;
        public const float Limb = Mathf.PI * 0.5f;

        /// <summary>Parçaların yarı genişliği (yanlar daralmaz: tam ekran).</summary>
        public static float HalfWidthToLimb => Mathf.Max(560f, ScreenHalf);

        /// <summary>
        /// Görünümün yarı genişliği (içerik birimi). 2026-11-29 (kullanıcı: "tablet boyutunda kenarlar kötü duruyor. harita sağdan
        /// soldan tam ekran olmalı"): tablette görünüm 1080'lik sütundan geniş; karolar kenara kadar aynalanarak uzar.
        /// </summary>
        public static float ScreenHalf = 560f;

        /// <summary>
        /// Bükülmüş konum (içerik uzayı); <paramref name="vis"/> görünürlük (0 ufkun arkası). 2026-11-28 (kullanıcı: "o kısmı
        /// incelterek küre görüntüsü verme. sağdan soldan tam ekran olsun görsel"): x değişmez; yalnız dikeyde sınırın üstü
        /// R yarıçaplı kürenin üstünden ufka kıvrılır (perspektifle kısalır), ufuk düz ve tam genişlikte.
        /// </summary>
        private static Vector2 Bend(Vector2 p, out float vis)
        {
            vis = 1f;
            float d = p.y - Yb;
            if (d <= 0f) return p;
            float th = Mathf.Min(d / R, Limb + 0.25f);
            float y = R * Mathf.Sin(th), z = -R * (1f - Mathf.Cos(th));
            float q = Dist * R / (Dist * R - z);
            // 2026-11-28 (kullanıcı: "o geçişi bulutla kapatma geçişteki çizgiyi yok et"): yüzey ufka yaklaşırken yumuşakça
            // saydamlaşır, gökyüzünün ufuk pusuna erir (keskin kenar yok).
            float f = Mathf.Clamp01((Limb - th) / 0.5f);
            vis = f * f * (3f - 2f * f);
            return new Vector2(p.x, Yb + y * q);
        }

        /// <summary>Ufkun görünümdeki yüksekliği (sınırın üstünde).</summary>
        public static float HorizonAbove => R * Dist / (Dist + 1f);
        public static Vector2 Map(Vector2 p) => Bend(p, out _);

        /// <summary>Konum ve yerel ölçek (alan çarpanının karekökü); arkadaysa ölçek 0.</summary>
        public static Vector2 Map(Vector2 p, out float s)
        {
            var o = Bend(p, out float vis);
            if (vis <= 0f) { s = 0f; return o; }
            const float e = 4f;
            var a = Bend(p + new Vector2(e, 0f), out _) - o;
            var b = Bend(p + new Vector2(0f, e), out _) - o;
            s = Mathf.Sqrt(Mathf.Abs(a.x * b.y - a.y * b.x)) / e * Mathf.Clamp01(vis * 1.5f);
            return o;
        }

        public static float Alpha(Vector2 p) { Bend(p, out float v); return v; }

        /// <summary>Aydınlık: düz kısım tam; ufka doğru hafif kararır.</summary>
        public static float Light(Vector2 p)
        {
            float d = p.y - Yb;
            if (d <= 0f) return 1f;
            float th = Mathf.Min(d / R, Limb);
            return Mathf.Clamp01(1f - 0.35f * (1f - Mathf.Cos(th)));
        }

        /// <summary>Ufuk çizgisi (içerik uzayı): tam genişlikte.</summary>
        public static System.Collections.Generic.List<Vector2> Outline()
        {
            var pts = new System.Collections.Generic.List<Vector2>();
            float half = Mathf.Max(640f, ScreenHalf + 100f); // tablette ekran kenarına kadar (2026-11-29)
            for (int i = 0; i <= 24; i++) pts.Add(new Vector2(Mathf.Lerp(-half, half, i / 24f), Yb + HorizonAbove));
            return pts;
        }
    }
    /// <summary>Bir gezegen parçası: dokulu ızgara ağı, her köşe küreye sarılır, gölgelenir; arka yüz saydam.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class GlobeTileGraphic : MaskableGraphic
    {
        public Texture Tex;
        public Rect Uv = new Rect(0, 0, 1, 1);
        /// <summary>İçerikte alt kenar y, yükseklik, genişlik.</summary>
        public float Y0, H, W = 1080f;
        private const int Cols = 24, Rows = 56;

        public override Texture mainTexture => Tex != null ? Tex : s_WhiteTexture;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            // Küre açıkken yanlar kürenin kenarına kadar ayna gibi uzatılır (resmin kenar şeridi yansır).
            float half = GlobeWarp.On ? Mathf.Max(W * 0.5f, GlobeWarp.HalfWidthToLimb + 20f) : Mathf.Max(W * 0.5f, GlobeWarp.ScreenHalf + 20f);
            for (int r = 0; r <= Rows; r++)
            for (int c = 0; c <= Cols; c++)
            {
                float v = r / (float)Rows;
                float x = -half + 2f * half * c / Cols;
                float f = (x + W * 0.5f) / W;
                float u = f < 0f ? -f : f > 1f ? 2f - f : f;
                var p = new Vector2(x, Y0 + H * v);
                float l = 1f, a = 1f;
                if (GlobeWarp.On) { l = GlobeWarp.Light(p); a = GlobeWarp.Alpha(p); p = GlobeWarp.Map(p); }
                vh.AddVert(p, new Color(l, l, l, a), new Vector2(Uv.x + Uv.width * u, Uv.y + Uv.height * v));
                if (r > 0 && c > 0)
                {
                    int i = r * (Cols + 1) + c;
                    vh.AddTriangle(i - Cols - 2, i - 1, i);
                    vh.AddTriangle(i - Cols - 2, i, i - Cols - 1);
                }
            }
        }
    }

    /// <summary>
    /// İki gezegen arasındaki ek yeri (kullanıcı: "görsellerde renk farklılıkları var bu nedenle bağlantı noktalarında yumuşak bir
    /// geçiş yapman lazım"): komşu görsel ek yerinden ayna gibi bu yana uzatılır ve sönerek karışır. <see cref="Up"/>: alttaki
    /// görsel ek yerinin üstüne yansır; değilse üstteki görsel alta. Ek yerinde iki görsel yarı yarıya (kesintisiz), <see cref="B"/>
    /// uzaklıkta yalnız kendi görseli. Köprü sütunları karışmaz (alfa 0).
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class GlobeSeamGraphic : MaskableGraphic
    {
        public Texture Tex;
        public Rect Uv = new Rect(0, 0, 1, 1);
        public float Y, B = 420f, H = 1915f, W = 1080f;
        public bool Up;
        private static readonly float[] Us = { 0f, 0.09f, 0.18f, 0.27f, 0.355f, 0.395f, 0.605f, 0.645f, 0.73f, 0.82f, 0.91f, 1f };
        private static readonly float[] Ax = { 1f, 1f, 1f, 1f, 1f, 0f, 0f, 1f, 1f, 1f, 1f, 1f };
        private const int Rows = 16;

        public override Texture mainTexture => Tex != null ? Tex : s_WhiteTexture;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            int cols = Us.Length;
            for (int r = 0; r <= Rows; r++)
            {
                float d = B * r / Rows;
                float y = Up ? Y + d : Y - d;
                float v = Up ? (H - d) / H : d / H;
                float a = 0.5f * Mathf.Pow(1f - d / B, 1.3f);
                for (int c = 0; c < cols; c++)
                {
                    var p = new Vector2(-W * 0.5f + W * Us[c], y);
                    float l = 1f, vis = 1f;
                    if (GlobeWarp.On) { l = GlobeWarp.Light(p); vis = GlobeWarp.Alpha(p); p = GlobeWarp.Map(p); }
                    vh.AddVert(p, new Color(l, l, l, a * Ax[c] * vis), new Vector2(Uv.x + Uv.width * Us[c], Uv.y + Uv.height * v));
                    if (r > 0 && c > 0)
                    {
                        int i = r * cols + c;
                        vh.AddTriangle(i - cols - 1, i - 1, i);
                        vh.AddTriangle(i - cols - 1, i, i - cols);
                    }
                }
            }
        }
    }

    /// <summary>Kürenin silüeti boyunca beyaz-mavi atmosfer parıltısı (görünüm alanı yereli; içerikten + OffY).</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class GlobeRimGraphic : MaskableGraphic
    {
        public float OffY;
        /// <summary>2026-11-29 (kullanıcı: "birleşme noktasındaki beyazlığı gökyüzüne göre optimize et"): parıltı rengi ve gücü
        /// o anki gökyüzünün ufuk renginden (TickSkyPalette).</summary>
        public Color Glow = new Color(0.94f, 0.98f, 1f, 0.8f);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!GlobeWarp.On) return;
            var pts = GlobeWarp.Outline();
            var center = new Vector2(0f, GlobeWarp.Yb - 2000f);
            var inside = new Color(Glow.r, Glow.g, Glow.b, 0f);
            var line = Glow;
            var outer = new Color(Glow.r, Glow.g, Glow.b, 0f);
            for (int i = 0; i < pts.Count; i++)
            {
                var a = pts[Mathf.Max(0, i - 1)]; var b = pts[Mathf.Min(pts.Count - 1, i + 1)];
                var d = (b - a).normalized;
                var n = new Vector2(-d.y, d.x);
                if (Vector2.Dot(n, pts[i] - center) < 0f) n = -n;
                var p = pts[i] + new Vector2(0f, OffY);
                vh.AddVert(p - n * 18f, inside, Vector2.zero);
                vh.AddVert(p, line, Vector2.zero);
                vh.AddVert(p + n * 100f, outer, Vector2.zero);
                if (i > 0)
                {
                    int k = i * 3;
                    vh.AddTriangle(k - 3, k, k + 1); vh.AddTriangle(k - 3, k + 1, k - 2);
                    vh.AddTriangle(k - 2, k + 1, k + 2); vh.AddTriangle(k - 2, k + 2, k - 1);
                }
            }
        }
    }
    /// <summary>
    /// Zemin: açık, geçişli gökyüzü (2026-11-28, kullanıcı: "kızıl yapmayalım mavi gökyüzü yapalım" → "gökyüzü ise daha açık ve
    /// geçişli renk olsun düz mavi yapmışsın"): üstte yumuşak gök mavisi, aşağı doğru açılıp ufukta beyazımsı pusa döner; sağ üstte
    /// güneş ışıması, en üstte çok soluk yıldızlar. Bulutlar ayrı sprite (<see cref="Cloud"/>).
    /// </summary>
    public static class GlobeSpace
    {
        /// <summary>
        /// 2026-11-29 (kullanıcı: "gökyüzü haritanın konseptine göre renk alsın. Kızıl gezegene göre, marsa göre, uzaya göre ... gerçekçi
        /// şekilde adapte et"): gezegen sırasına göre gökyüzü paleti (üst, orta, ufuk, güneş ışıması, yıldız yoğunluğu, bulut
        /// görünürlüğü ve rengi). 0 tepe: gündüz mavisi; 1 ada: tropik camgöbeği; 2 fener: gün batımı; 3 şehir: lavanta alacakaranlık;
        /// 4 bulut: pastel pembe-mavi; 5 çöl: sıcak pus; 6 mars: tozlu turuncu-kızıl; 7 ay: kara uzay; 8 neon: mor uzay.
        /// </summary>
        public struct SkyPal { public Color Top, Mid, Low, Sun; public float SunAmt, Stars, Clouds; public Color CloudTint; }

        public static readonly SkyPal[] Pals =
        {
            new SkyPal { Top = new Color(0.024f, 0.56f, 1f), Mid = new Color(0.13f, 0.66f, 0.99f), Low = new Color(0.45f, 0.82f, 1f), Sun = new Color(0.85f, 0.95f, 1f), SunAmt = 0.25f, Stars = 0.25f, Clouds = 1f, CloudTint = Color.white },
            new SkyPal { Top = new Color(0.02f, 0.50f, 0.92f), Mid = new Color(0.10f, 0.72f, 0.98f), Low = new Color(0.62f, 0.94f, 1f), Sun = new Color(1f, 0.98f, 0.85f), SunAmt = 0.35f, Stars = 0.15f, Clouds = 1f, CloudTint = Color.white },
            new SkyPal { Top = new Color(0.16f, 0.20f, 0.52f), Mid = new Color(0.78f, 0.42f, 0.50f), Low = new Color(1f, 0.72f, 0.42f), Sun = new Color(1f, 0.85f, 0.55f), SunAmt = 0.6f, Stars = 0.7f, Clouds = 0.9f, CloudTint = new Color(1f, 0.82f, 0.78f) },
            new SkyPal { Top = new Color(0.26f, 0.30f, 0.72f), Mid = new Color(0.58f, 0.55f, 0.92f), Low = new Color(0.95f, 0.82f, 0.95f), Sun = new Color(1f, 0.9f, 0.95f), SunAmt = 0.35f, Stars = 0.55f, Clouds = 0.9f, CloudTint = new Color(0.95f, 0.9f, 1f) },
            new SkyPal { Top = new Color(0.38f, 0.55f, 0.98f), Mid = new Color(0.74f, 0.68f, 1f), Low = new Color(1f, 0.84f, 0.94f), Sun = new Color(1f, 0.95f, 0.98f), SunAmt = 0.4f, Stars = 0.3f, Clouds = 1f, CloudTint = new Color(1f, 0.94f, 0.98f) },
            new SkyPal { Top = new Color(0.12f, 0.46f, 0.88f), Mid = new Color(0.48f, 0.72f, 0.94f), Low = new Color(1f, 0.88f, 0.66f), Sun = new Color(1f, 0.96f, 0.8f), SunAmt = 0.55f, Stars = 0.1f, Clouds = 0.6f, CloudTint = new Color(1f, 0.96f, 0.88f) },
            new SkyPal { Top = new Color(0.20f, 0.05f, 0.06f), Mid = new Color(0.62f, 0.24f, 0.12f), Low = new Color(0.95f, 0.62f, 0.38f), Sun = new Color(1f, 0.85f, 0.65f), SunAmt = 0.35f, Stars = 0.6f, Clouds = 0f, CloudTint = new Color(1f, 0.75f, 0.6f) },
            new SkyPal { Top = new Color(0.01f, 0.01f, 0.04f), Mid = new Color(0.03f, 0.04f, 0.11f), Low = new Color(0.13f, 0.16f, 0.28f), Sun = new Color(0.7f, 0.8f, 1f), SunAmt = 0.15f, Stars = 1.6f, Clouds = 0f, CloudTint = Color.white },
            new SkyPal { Top = new Color(0.04f, 0.01f, 0.10f), Mid = new Color(0.18f, 0.05f, 0.32f), Low = new Color(0.46f, 0.20f, 0.62f), Sun = new Color(0.95f, 0.6f, 1f), SunAmt = 0.3f, Stars = 1.4f, Clouds = 0f, CloudTint = Color.white },
        };

        private static readonly Sprite[] _skies = new Sprite[Pals.Length];
        public static Sprite Sprite => Sky(0);

        public static Sprite Sky(int pal)
        {
            pal = Mathf.Clamp(pal, 0, Pals.Length - 1);
            if (_skies[pal]) return _skies[pal];
            var P = Pals[pal];
            const int W = 360, H = 780;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "GlobeSky" + pal, hideFlags = HideFlags.DontSave };
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float v = y / (float)H, u = x / (float)W; // v: 0 alt, 1 üst
                float k = Mathf.SmoothStep(0f, 1f, v);
                Color c = k > 0.5f ? Color.Lerp(P.Mid, P.Top, (k - 0.5f) * 2f) : Color.Lerp(P.Low, P.Mid, k * 2f);
                float dx = u - 0.82f, dy = v - 0.88f;
                float sun = Mathf.Exp(-(dx * dx * 6f + dy * dy * 14f));
                c = Color.Lerp(c, P.Sun, sun * P.SunAmt);
                // Ufuk ışıması (gün batımı/toz pusu): ufka yakın bant.
                float hz = Mathf.Exp(-Mathf.Pow((v - 0.3f) / 0.14f, 2f));
                c = Color.Lerp(c, P.Low, hz * 0.25f);
                float haze = (Mathf.PerlinNoise(u * 2f + 11f, v * 4f) - 0.5f) * 0.05f;
                c += new Color(haze, haze, haze * 0.5f, 0f);
                // Uzayda hafif bulutsu (nebula) lekeleri.
                if (P.Stars > 1f)
                {
                    float neb = Mathf.PerlinNoise(u * 3f + pal, v * 5f + 2f) * Mathf.PerlinNoise(u * 7f + 5f, v * 9f);
                    c = Color.Lerp(c, P.Sun * 0.5f, Mathf.Clamp01(neb - 0.25f) * 0.35f);
                }
                c.a = 1f;
                px[y * W + x] = c;
            }
            var rnd = new System.Random(4242 + pal);
            int count = Mathf.RoundToInt(160 * P.Stars);
            for (int s = 0; s < count; s++)
            {
                float sx = (float)rnd.NextDouble() * W, sv = (P.Stars > 1f ? 0.25f : 0.5f) + (P.Stars > 1f ? 0.75f : 0.5f) * (float)rnd.NextDouble();
                float sy = sv * H;
                float kk = Mathf.Clamp01((sv - 0.4f) / 0.5f);
                float bright = (0.18f + 0.32f * (float)rnd.NextDouble()) * (0.35f + 0.65f * kk) * (P.Stars > 1f ? 1.8f : 1f);
                float rad = rnd.NextDouble() < 0.15 ? 1.8f : 1.1f;
                for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    int x = Mathf.RoundToInt(sx) + dx, y = Mathf.RoundToInt(sy) + dy;
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    float d = Mathf.Sqrt((x - sx) * (x - sx) + (y - sy) * (y - sy));
                    px[y * W + x] = Color.Lerp(px[y * W + x], Color.white, Mathf.Clamp01(bright * Mathf.Exp(-(d * d) / (rad * rad))));
                }
            }
            t.SetPixels(px);
            t.wrapMode = TextureWrapMode.Clamp;
            t.Apply(false, true);
            return _skies[pal] = Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        }
        // ---- 2026-11-29 (kullanıcı: "bulut olmayan gökyüzlerinde büyük yıldızlar olsun yıldızlar parlayıp sönsün. hareket eden
        // gezegenlerde koyalım bulut olmayanlara"): parlayan büyük yıldız ve gezegen sprite'ları (kodla çizilir). ----

        private static Sprite _bigStar;

        /// <summary>Dört kollu, yumuşak haleli parlak yıldız (beyaz; renk Image.color ile).</summary>
        public static Sprite BigStar
        {
            get
            {
                if (_bigStar) return _bigStar;
                const int S = 96;
                var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "GlobeBigStar", hideFlags = HideFlags.DontSave };
                var px = new Color[S * S];
                for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float core = Mathf.Exp(-r * r * 90f);
                    float halo = Mathf.Exp(-r * r * 9f) * 0.35f;
                    // Kollar: yatay/dikey ince, çapraz kısa.
                    float arm = Mathf.Exp(-Mathf.Abs(u) * 40f) * Mathf.Clamp01(1f - Mathf.Abs(v)) + Mathf.Exp(-Mathf.Abs(v) * 40f) * Mathf.Clamp01(1f - Mathf.Abs(u));
                    float du = (u + v) * 0.7071f, dv = (u - v) * 0.7071f;
                    float diag = (Mathf.Exp(-Mathf.Abs(du) * 50f) * Mathf.Clamp01(1f - Mathf.Abs(dv) * 2.2f) + Mathf.Exp(-Mathf.Abs(dv) * 50f) * Mathf.Clamp01(1f - Mathf.Abs(du) * 2.2f)) * 0.45f;
                    float a = Mathf.Clamp01(core + halo + arm * 0.9f + diag);
                    float edge = Mathf.Clamp01((1f - r) * 4f); // kare kenarında sıfır
                    a *= edge;
                    px[y * S + x] = new Color(1f, 1f, 1f, a);
                }
                t.SetPixels(px); t.wrapMode = TextureWrapMode.Clamp; t.Apply(false, true);
                return _bigStar = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        private static Sprite _lampRays;

        /// <summary>
        /// 2026-11-29 (kullanıcı: "sokak lambalarına fenerdeki gibi ışık saçma koyalım"): lambanın camından dışa yayılan ışık
        /// huzmeleri: 14 yumuşak, uca doğru incelip sönen ışın + sıcak hale. Beyaz; renk Image.color ile, yavaşça döndürülür.
        /// </summary>
        public static Sprite LampRays
        {
            get
            {
                if (_lampRays) return _lampRays;
                const int S = 192;
                const int N = 14;
                var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "GlobeLampRays", hideFlags = HideFlags.DontSave };
                var px = new Color[S * S];
                for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float ang = Mathf.Atan2(v, u);
                    // Işın genişliği düzensiz: uzun/kısa ışınlar sırayla.
                    float beam = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(ang * N), 3.5f);
                    int idx = Mathf.FloorToInt((ang + Mathf.PI) / (2f * Mathf.PI) * N + 0.5f) % N;
                    float len = idx % 2 == 0 ? 1f : 0.72f;
                    float fall = Mathf.Clamp01(1f - r / len);
                    float rays = beam * fall * Mathf.Clamp01(r * 6f);
                    float halo = Mathf.Exp(-r * r * 14f) * 0.75f;
                    float a = Mathf.Clamp01(rays + halo) * Mathf.Clamp01((1f - r) * 5f);
                    px[y * S + x] = new Color(1f, 1f, 1f, a);
                }
                t.SetPixels(px); t.wrapMode = TextureWrapMode.Clamp; t.Apply(false, true);
                return _lampRays = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        private static readonly Sprite[] _planets = new Sprite[3];

        /// <summary>
        /// Uzak gezegen: 0 mavi-yeşil (bulutlu dünya), 1 halkalı kum sarısı, 2 pembe-mor buzul. Sol üstten aydınlık, sağ altta
        /// gece yüzü, ince atmosfer kenarı; 1'de eğik halka (arka yarısı gezegenin arkasında). Oran: halkalı 2:1, diğerleri 1:1.
        /// </summary>
        public static Sprite Planet(int kind)
        {
            kind = ((kind % _planets.Length) + _planets.Length) % _planets.Length;
            if (_planets[kind]) return _planets[kind];
            bool ring = kind == 1;
            int H = 192, W = ring ? 384 : 192;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "GlobePlanet" + kind, hideFlags = HideFlags.DontSave };
            var px = new Color[W * H];
            Color a0, a1, atm;
            switch (kind)
            {
                case 0: a0 = new Color(0.16f, 0.46f, 0.86f); a1 = new Color(0.30f, 0.70f, 0.38f); atm = new Color(0.55f, 0.85f, 1f); break;
                case 1: a0 = new Color(0.93f, 0.74f, 0.45f); a1 = new Color(0.78f, 0.52f, 0.30f); atm = new Color(1f, 0.88f, 0.6f); break;
                default: a0 = new Color(0.86f, 0.52f, 0.92f); a1 = new Color(0.55f, 0.40f, 0.95f); atm = new Color(1f, 0.7f, 1f); break;
            }
            float R = H * 0.40f, cx = W * 0.5f, cy = H * 0.5f;
            const float tilt = 0.30f, rot = -0.32f; // halka eğikliği ve dönüklüğü
            float cr = Mathf.Cos(rot), sr = Mathf.Sin(rot);
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float dx = (x + 0.5f - cx) / R, dy = (y + 0.5f - cy) / R;
                float d2 = dx * dx + dy * dy;
                Color c = Color.clear;
                // Halka koordinatı (eğik düzlem).
                float ru = dx * cr - dy * sr, rv = (dx * sr + dy * cr) / tilt;
                float rr = Mathf.Sqrt(ru * ru + rv * rv);
                bool inRing = ring && rr > 1.35f && rr < 2.05f;
                Color ringC = Color.clear;
                if (inRing)
                {
                    float band = 0.55f + 0.45f * Mathf.Sin(rr * 26f);
                    float edge = Mathf.Clamp01((rr - 1.35f) * 12f) * Mathf.Clamp01((2.05f - rr) * 12f);
                    ringC = Color.Lerp(new Color(0.95f, 0.85f, 0.65f), new Color(0.75f, 0.6f, 0.45f), band);
                    ringC.a = 0.85f * edge * (0.6f + 0.4f * band);
                }
                bool front = rv < 0f; // halkanın ön yarısı (aşağıda)
                if (d2 < 1f)
                {
                    float z = Mathf.Sqrt(1f - d2);
                    // Yüzey deseni: enlem bantları + gürültü.
                    float lat = dy, n = Mathf.PerlinNoise(dx * 2.6f + kind * 5f, dy * 2.6f + 3f);
                    float pat = kind == 0 ? (n > 0.52f ? 1f : 0f) : 0.5f + 0.5f * Mathf.Sin(lat * (kind == 1 ? 11f : 7f) + n * 3f);
                    Color s = Color.Lerp(a0, a1, pat);
                    if (kind == 0) s = Color.Lerp(s, Color.white, Mathf.Clamp01((Mathf.PerlinNoise(dx * 4f + 9f, dy * 6f) - 0.6f) * 3f)); // bulutlar
                    // Işık sol üstten.
                    float lit = Mathf.Clamp01(-0.55f * dx + 0.55f * dy + 0.62f * z);
                    s *= 0.22f + 0.95f * lit;
                    float rim = Mathf.Pow(1f - z, 3f);
                    s = Color.Lerp(s, atm, rim * 0.7f * (0.4f + 0.6f * lit));
                    float aa = Mathf.Clamp01((1f - Mathf.Sqrt(d2)) * R * 0.9f);
                    s.a = aa;
                    c = s;
                    if (inRing && front) c = Color.Lerp(c, new Color(ringC.r, ringC.g, ringC.b, 1f), ringC.a);
                }
                else
                {
                    // İnce atmosfer halesi.
                    float out1 = Mathf.Sqrt(d2) - 1f;
                    float glow = Mathf.Exp(-out1 * 14f) * 0.45f;
                    c = new Color(atm.r, atm.g, atm.b, glow);
                    if (inRing) { float a = ringC.a + c.a * (1f - ringC.a); c = new Color(ringC.r, ringC.g, ringC.b, a); }
                }
                px[y * W + x] = c;
            }
            t.SetPixels(px); t.wrapMode = TextureWrapMode.Clamp; t.Apply(false, true);
            return _planets[kind] = Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        }

        private static readonly Sprite[] _clouds = new Sprite[4];

        private static float Fbm(float x, float y)
        {
            float s = 0f, a = 0.5f, f = 1f;
            for (int o = 0; o < 5; o++) { s += a * Mathf.PerlinNoise(x * f + 17.3f * o, y * f + 9.1f * o); f *= 2.03f; a *= 0.5f; }
            return s;
        }

        /// <summary>
        /// Gerçekçi kümülüs bulutu (kullanıcı: "Bulutlar olmamış daha doğal ve gerçekçi olsun"): üst üste binen kabarık yumrular +
        /// fraktal gürültü; tabanı düzleşir; üstten aydınlık (beyaz), alta ve yumru aralarına doğru gri-mavi gölge, kenarlar yumuşak.
        /// Oran 2:1, dört çeşit.
        /// </summary>
        public static Sprite Cloud(int variant)
        {
            variant = ((variant % _clouds.Length) + _clouds.Length) % _clouds.Length;
            if (_clouds[variant]) return _clouds[variant];
            const int W = 320, H = 160;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "GlobeCloud", hideFlags = HideFlags.DontSave };
            var px = new Color[W * H];
            var rnd = new System.Random(900 + variant * 31);
            int n = 6 + rnd.Next(4);
            var bx = new float[n]; var by = new float[n]; var br = new float[n];
            for (int i = 0; i < n; i++)
            {
                float u = 0.18f + 0.64f * (i + (float)rnd.NextDouble() * 0.6f) / n;
                float mid = 1f - Mathf.Abs(u - 0.5f) * 1.6f; // ortadakiler yüksek ve büyük
                br[i] = (0.13f + 0.11f * mid) * (0.8f + 0.4f * (float)rnd.NextDouble());
                bx[i] = u;
                by[i] = 0.3f + br[i] * 0.8f + 0.08f * mid * (float)rnd.NextDouble();
            }
            float seed = variant * 13.7f;
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W, v = (y + 0.5f) / H * 0.5f; // v ölçeği: piksel kare (oran 2:1)
                float d = 0f, hi = 0f;
                for (int i = 0; i < n; i++)
                {
                    float dx = u - bx[i], dy = (v - by[i] * 0.5f) * 1.0f;
                    float g = Mathf.Exp(-(dx * dx + dy * dy * 1.3f) / (br[i] * br[i] * 0.55f));
                    d += g;
                    hi = Mathf.Max(hi, g * Mathf.Clamp01((v - by[i] * 0.5f) / br[i] * 0.9f + 0.55f));
                }
                float noise = Fbm(u * 7f + seed, v * 7f + seed);
                d = d * 0.9f + (noise - 0.5f) * 0.55f;
                // Düz taban.
                d *= Mathf.SmoothStep(0f, 1f, (v - 0.13f) / 0.06f);
                float ta = Mathf.Clamp01((d - 0.38f) / 0.24f); float a = ta * ta * (3f - 2f * ta); // Mathf.SmoothStep eşik değil, ara değerdir
                if (a <= 0.003f) { px[y * W + x] = new Color(1f, 1f, 1f, 0f); continue; }
                // Işık: yukarı ve yumru tepelerine doğru beyaz; alt ve iç kısım gri-mavi.
                float light = Mathf.Clamp01(0.35f + hi * 0.75f + (v - 0.15f) * 1.1f + (noise - 0.5f) * 0.4f);
                var c = Color.Lerp(new Color(0.70f, 0.77f, 0.88f), Color.white, light);
                // Kenarda ince aydınlık (arkadan vuran ışık).
                float rim = Mathf.Clamp01(1f - Mathf.Abs(a - 0.35f) / 0.35f) * 0.25f;
                c = Color.Lerp(c, Color.white, rim);
                c.a = a;
                px[y * W + x] = c;
            }
            t.SetPixels(px);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.Apply(false, true);
            return _clouds[variant] = Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}