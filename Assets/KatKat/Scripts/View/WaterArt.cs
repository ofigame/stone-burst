using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// Su kipi görselleri (2026-11-25, kullanıcı: "Gerçekten hücrenin dibinde su olacak … hücre dibindeki su tepsinin içine akacak ve
    /// tepsinin dibinden yukarıya doğru su akıttıkça artacak"). Kodla çizilir: hücre dibindeki su birikintisi, kabarcık, köpük.
    /// Tepsideki su ve akan şerit <see cref="BoardView"/>'de ağ olarak çizilir (<see cref="Material"/>).
    /// </summary>
    public static partial class WaterArt
    {
        public static readonly Color Surface = new Color(0.55f, 0.90f, 1f), Deep = new Color(0.06f, 0.36f, 0.86f);
        private static Sprite _puddle, _bubble;
        private static Material _mat;

        public static Sprite Puddle => _puddle ? _puddle : (_puddle = MakePuddle());
        public static Sprite Bubble => _bubble ? _bubble : (_bubble = MakeBubble());
        private static Sprite _crack;
        /// <summary>Tepsi yarığı: alt kenardan yukarı dallanan koyu çatlak, kenarlarında ince açık ışık.</summary>
        public static Sprite Crack => _crack ? _crack : (_crack = MakeCrack());

        private static Sprite MakeCrack()
        {
            const int W = 128, H = 96;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "TrayCrack" };
            // Kırık çizgi: alttan (64, 0) yukarı zikzak + iki dal (doku koordinatı, y yukarı).
            var pts = new[] { new Vector2(64, 0), new Vector2(58, 18), new Vector2(70, 34), new Vector2(60, 52), new Vector2(68, 70), new Vector2(62, 92) };
            var b1 = new[] { new Vector2(70, 34), new Vector2(88, 44), new Vector2(104, 40) };
            var b2 = new[] { new Vector2(60, 52), new Vector2(42, 62), new Vector2(26, 58) };
            float Seg(Vector2 p, Vector2 a, Vector2 b) { var ab = b - a; float tt = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude)); return (p - (a + ab * tt)).magnitude; }
            float Poly(Vector2 p, Vector2[] q, float w0, float w1, out float along)
            {
                float best = 1e9f; along = 0f;
                for (int i = 0; i < q.Length - 1; i++)
                {
                    float d = Seg(p, q[i], q[i + 1]);
                    float aw = Mathf.Lerp(w0, w1, (i + 0.5f) / (q.Length - 1));
                    if (d - aw < best) { best = d - aw; along = i / (float)(q.Length - 1); }
                }
                return best;
            }
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float d = Mathf.Min(Poly(p, pts, 6f, 1.2f, out _), Mathf.Min(Poly(p, b1, 2.5f, 0.6f, out _), Poly(p, b2, 2.5f, 0.6f, out _)));
                float core = Mathf.Clamp01(0.5f - d);
                float glow = Mathf.Clamp01(1f - (d - 0.5f) / 2.5f) * (1f - core);
                var c = Color.Lerp(new Color(1f, 0.95f, 0.85f, glow * 0.6f), new Color(0.12f, 0.06f, 0.03f, 1f), core);
                px[y * W + x] = c;
            }
            t.SetPixels(px);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0.5f, 0f), W);
        }

        // ---- Oyuktaki su (2026-11-25, kullanıcı: "Su taşın ortasında resim gibi duruyor. Ben o boşluk şeklin su dolmasını istiyorum
        // doğal görünecek"; "su orada canlı olsun") -----------------------------------------------------------------------------
        // Taş görselindeki (PremiumV6/stones.png) oyuk şekiller ölçülerek tanımlı (birim: taş yüzü, merkez 0, y yukarı). Su oyuğu
        // kenarına kadar doldurur; kontur yok. Yarı saydam (oyuğun dibi altından görünür), kenarda hafif koyu (derinlik), üstten
        // bakılan havuz gibi kayan ışık ağı (kostik) ve parıltı. Kare: ışık evresi.

        public const int FillFrames = 16;
        private static readonly System.Collections.Generic.Dictionary<int, Sprite> _fills = new System.Collections.Generic.Dictionary<int, Sprite>();
        private static readonly System.Collections.Generic.Dictionary<int, float[]> _fillBase = new System.Collections.Generic.Dictionary<int, float[]>();
        /// <summary>Oyuğun dikey sınırları (doku v: −0,5..0,5): alt, üst.</summary>
        private static readonly System.Collections.Generic.Dictionary<int, Vector2> _fillBounds = new System.Collections.Generic.Dictionary<int, Vector2>();
        private const int FillN = 128;
        /// <summary>Atlas hücresi 512 px, taş yüzü ortadaki 496 px: hücre biriminden yüz birimine.</summary>
        private const float CellToFace = 512f / 496f * 0.95f; // oyuğun çeperine tam otursun (%5 geniş)

        /// <summary>Oyuk dolum seviyesi basamağı: 0 boş … 8 dolu (2026-11-25, kullanıcı: "Hücrede su dolu olsun boşalırken en altından
        /// akarak boşalsın").</summary>
        public const int FillLevels = 8;

        // ---- Sulu taş yüzü görselleri (2026-11-28, kullanıcı: "masaüstü/Parlak Sulu Beşli İkon Seti.png bunları kullanalım") ----
        // Oyuğu suyla dolu hazır taş yüzleri: kırmızı daire, turkuaz üçgen, inci dalga, mor karo, mavi yıldız. Yaprak (yeşil) sette
        // yok: o renk eski oyuk dolgusuyla. Oyuktaki suya hareket: görselden çıkarılan su maskesinde kayan ışık ağı (parıltı katmanı).

        private static readonly System.Collections.Generic.Dictionary<int, Sprite> _icons = new System.Collections.Generic.Dictionary<int, Sprite>();
        private static readonly System.Collections.Generic.Dictionary<int, float[]> _iconMask = new System.Collections.Generic.Dictionary<int, float[]>();
        private static readonly System.Collections.Generic.Dictionary<int, Sprite> _shimmer = new System.Collections.Generic.Dictionary<int, Sprite>();
        private const int ShimN = 192;

        private static string IconName(KatKat.Core.LayerColor c)
        {
            switch (c)
            {
                case KatKat.Core.LayerColor.Coral: return "coral";
                case KatKat.Core.LayerColor.Blue: return "blue";
                case KatKat.Core.LayerColor.Yellow: return "yellow";
                case KatKat.Core.LayerColor.Purple: return "purple";
                case KatKat.Core.LayerColor.Navy: return "navy";
                default: return null;
            }
        }

        /// <summary>Rengin sulu taş yüzü (yoksa null: eski oyuk dolgusu). Sprite 1 birim = taş hücresi.</summary>
        public static Sprite WaterIcon(KatKat.Core.LayerColor c)
        {
            if (_icons.TryGetValue((int)c, out var sp)) return sp;
            string n = IconName(c);
            sp = n != null ? KatKat.View.Res.Load<Sprite>("PremiumV6/water/" + n) : null;
            _icons[(int)c] = sp;
            return sp;
        }

        /// <summary>Görselden su maskesi: oyuğun camgöbeği suyu (yeşil ve mavi yüksek, kırmızı düşük), merkez bölgede.</summary>
        private static float[] IconMask(KatKat.Core.LayerColor c)
        {
            if (_iconMask.TryGetValue((int)c, out var m)) return m;
            m = new float[ShimN * ShimN];
            string n = IconName(c);
            var tex = n != null ? KatKat.View.Res.Load<Texture2D>("PremiumV6/water/" + n + "-mask") : null;
            Color[] src = null;
            int sw = 0, sh = 0;
            try { if (tex != null && tex.isReadable) { src = tex.GetPixels(); sw = tex.width; sh = tex.height; } } catch { src = null; }
            if (src != null)
                for (int y = 0; y < ShimN; y++)
                for (int x = 0; x < ShimN; x++)
                {
                    // Maske PNG'si yukarıdan aşağı yazıldı; Unity dokusu aşağıdan yukarı okur (ikisi de görüntü yönünde: aynı).
                    var p = src[Mathf.Clamp(y * sh / ShimN, 0, sh - 1) * sw + Mathf.Clamp(x * sw / ShimN, 0, sw - 1)];
                    m[y * ShimN + x] = p.a;
                }
            _iconMask[(int)c] = m;
            return m;
        }

        /// <summary>Oyuk suyunun hareketli ışığı (kare 0..FillFrames-1): kayan kostik ağı ve süzülen parıltı; yalnız su maskesinde.</summary>
        public static Sprite IconShimmer(KatKat.Core.LayerColor c, int frame)
        {
            frame = ((frame % FillFrames) + FillFrames) % FillFrames;
            int key = (int)c * FillFrames + frame;
            if (_shimmer.TryGetValue(key, out var sp) && sp) return sp;
            var m = IconMask(c);
            var t = new Texture2D(ShimN, ShimN, TextureFormat.RGBA32, false) { name = "WaterIconShimmer" };
            var px = new Color[ShimN * ShimN];
            float ph = frame / (float)FillFrames * Mathf.PI * 2f;
            for (int y = 0; y < ShimN; y++)
            for (int x = 0; x < ShimN; x++)
            {
                float a = m[y * ShimN + x];
                if (a <= 0.01f) { px[y * ShimN + x] = new Color(1f, 1f, 1f, 0f); continue; }
                float u = (x + 0.5f) / ShimN - 0.5f, v = (y + 0.5f) / ShimN - 0.5f;
                // Kostik: iki dalga ağının parlak düğümleri, evreyle kayar (döngü kapalı: tam tur).
                float k1 = Mathf.Sin(u * 44f + v * 16f + ph) + Mathf.Sin(-u * 21f + v * 39f + ph + 1.3f);
                float k2 = Mathf.Sin(u * 31f - v * 34f - ph + 2.1f) + 0.6f * Mathf.Sin(u * 57f + v * 9f + ph * 2f);
                float caustic = Mathf.Clamp01(((k1 + k2) * 0.33f - 0.42f) * 2.2f);
                // Süzülen geniş parıltı.
                float gx = (u - 0.18f * Mathf.Sin(ph)) / 0.1f, gy = (v - 0.08f * Mathf.Cos(ph)) / 0.07f;
                float glint = Mathf.Clamp01(1f - gx * gx - gy * gy) * 0.45f;
                px[y * ShimN + x] = new Color(0.9f, 1f, 1f, Mathf.Clamp01(caustic * 0.75f + glint) * a);
            }
            t.SetPixels(px);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.Apply(false, true);
            sp = Sprite.Create(t, new Rect(0, 0, ShimN, ShimN), new Vector2(0.5f, 0.5f), ShimN);
            _shimmer[key] = sp;
            return sp;
        }

        public static Sprite SymbolFill(KatKat.Core.LayerColor color, int level, int frame)
        {
            frame = ((frame % FillFrames) + FillFrames) % FillFrames;
            level = Mathf.Clamp(level, 0, FillLevels);
            int key = ((int)color * (FillLevels + 1) + level) * FillFrames + frame;
            if (DropStyle) key = level * FillFrames + frame + 100000;
            if (_fills.TryGetValue(key, out var sp) && sp) return sp;
            sp = DropStyle ? (CascadeStyle ? MakePit3D(frame, level / (float)FillLevels) : MakeDrop(frame, level / (float)FillLevels)) : MakeFill(color, frame, level / (float)FillLevels);
            _fills[key] = sp;
            return sp;
        }

        /// <summary>Oyuğun içi mi (hücre birimi: merkez 0, y yukarı; görselden ölçüldü, kenar çizgisinin biraz içi).</summary>
        private static bool Hollow(KatKat.Core.LayerColor c, float x, float y)
        {
            switch (c)
            {
                case KatKat.Core.LayerColor.Coral: { float dx = x + 0.008f, dy = y - 0.03f; return dx * dx + dy * dy < 0.245f * 0.245f; }
                case KatKat.Core.LayerColor.Blue: // üçgen: tepe (0, 0.265), taban y = −0.17, taban yarı genişliği 0.255 (köşeler yuvarlak)
                {
                    if (y < -0.17f || y > 0.265f) return false;
                    float half = 0.255f * (0.265f - y) / 0.435f;
                    return Mathf.Abs(x) < half - 0.012f;
                }
                case KatKat.Core.LayerColor.Purple: return Mathf.Abs(x) / 0.258f + Mathf.Abs(y - 0.023f) / 0.275f < 0.97f;
                case KatKat.Core.LayerColor.Navy:
                {
                    float dx = x, dy = y - 0.012f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dx, dy);
                    float seg = Mathf.PI * 2f / 5f;
                    float t = Mathf.Abs(Mathf.Repeat(a + seg * 0.5f, seg) - seg * 0.5f) / (seg * 0.5f); // 0 uç, 1 iç köşe
                    // Kenarlar düz: uç ile iç köşe arası doğrusal yarıçap (biraz kavisli).
                    float rr = Mathf.Lerp(0.272f, 0.122f, Mathf.Pow(t, 0.85f));
                    return r < rr;
                }
                case KatKat.Core.LayerColor.Green: // yaprak: 45° eğik mercek
                {
                    float ca = 0.7071f;
                    float u = (x + y - 0.01f) * ca, v = (y - x - 0.01f) * ca;
                    float hl = 0.34f, hw = 0.16f;
                    return Mathf.Abs(u) < hl && Mathf.Abs(v) < hw * (1f - (u / hl) * (u / hl));
                }
                default: // inci: iki dalga oyuğu
                {
                    if (x < -0.31f || x > 0.30f) return false;
                    for (int i = 0; i < 2; i++)
                    {
                        float c0 = i == 0 ? 0.125f : -0.045f;
                        float tt = (x + 0.31f) / 0.61f;
                        float yc = c0 + 0.028f * Mathf.Sin(tt * Mathf.PI * 2f + 0.6f) + 0.05f * Mathf.Pow(tt, 4f);
                        float th = 0.03f * Mathf.Sin(Mathf.Clamp01(tt) * Mathf.PI) + 0.004f;
                        if (Mathf.Abs(y - yc) < th) return true;
                    }
                    return false;
                }
            }
        }

        /// <summary>Rengin sabit katmanı: [kaplama, kenar yakınlığı] (piksel başına iki değer); bir kez hesaplanır.</summary>
        private static float[] FillBase(KatKat.Core.LayerColor color)
        {
            if (_fillBase.TryGetValue((int)color, out var b)) return b;
            const int N = FillN, SS = 3;
            b = new float[N * N * 2];
            float px = 1f / N;
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                int inside = 0;
                for (int sy = 0; sy < SS; sy++)
                for (int sx = 0; sx < SS; sx++)
                {
                    float fu = ((x + (sx + 0.5f) / SS) / N - 0.5f) / CellToFace, fv = ((y + (sy + 0.5f) / SS) / N - 0.5f) / CellToFace;
                    if (Hollow(color, fu, fv)) inside++;
                }
                float cov = inside / (float)(SS * SS);
                float edge = 0f;
                if (cov > 0f)
                {
                    // Kenara yakınlık: 8 yönde 2 ve 4 piksel ötesi oyuğun dışındaysa koyulaşır.
                    float cu = ((x + 0.5f) / N - 0.5f) / CellToFace, cv = ((y + 0.5f) / N - 0.5f) / CellToFace;
                    int outN = 0;
                    for (int d = 0; d < 8; d++)
                    {
                        float ang = d * Mathf.PI / 4f;
                        for (int s = 1; s <= 2; s++)
                            if (!Hollow(color, cu + Mathf.Cos(ang) * px * 2.5f * s, cv + Mathf.Sin(ang) * px * 2.5f * s)) outN++;
                    }
                    edge = outN / 16f;
                }
                b[(y * N + x) * 2] = cov;
                b[(y * N + x) * 2 + 1] = edge;
            }
            float lo = 1f, hi = -1f;
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
                if (b[(y * N + x) * 2] > 0.5f) { float v = (y + 0.5f) / N - 0.5f; lo = Mathf.Min(lo, v); hi = Mathf.Max(hi, v); }
            _fillBounds[(int)color] = new Vector2(lo, hi);
            _fillBase[(int)color] = b;
            return b;
        }

        private static Sprite MakeFill(KatKat.Core.LayerColor color, int frame, float fill)
        {
            const int N = FillN;
            var b = FillBase(color);
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "HollowWater" };
            var px = new Color[N * N];
            float ph = frame / (float)FillFrames * Mathf.PI * 2f;
            // 2026-11-25 (kullanıcı: "Yarısı dolu olsun şeklin"): su oyuğun alt yarısında; yüzey çalkalanır ve dalgalanır, üstü boş oyuk.
            var bnd = _fillBounds[(int)color];
            // Dolu oyukta yüzey üst kenarın biraz üstünde (menisküs görünmez, su ağzına kadar); boşalırken iner.
            float mid = fill >= 1f ? bnd.y + 0.05f : Mathf.Lerp(bnd.x - 0.02f, bnd.y, fill);
            // 2026-11-25 (kullanıcı: "suyun rengini biraz daha açalım"): açık turkuaz su.
            var deep = new Color(0.22f, 0.64f, 1f);
            var shallow = new Color(0.68f, 0.96f, 1f);
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float cov = b[(y * N + x) * 2];
                if (cov <= 0f) { px[y * N + x] = new Color(0, 0, 0, 0); continue; }
                float edge = b[(y * N + x) * 2 + 1];
                float u = (x + 0.5f) / N - 0.5f, v = (y + 0.5f) / N - 0.5f;
                float surf = mid + (fill >= 1f ? 0f : 0.10f * Mathf.Sin(ph) * u) + 0.012f * Mathf.Sin(u * 30f + ph * 2f) + 0.006f * Mathf.Sin(u * 61f - ph * 3f);
                float wet = Mathf.Clamp01((surf - v) * N + 0.5f);
                float meniscus = Mathf.Clamp01(1f - Mathf.Abs(v - surf) * N / 1.6f);
                if (wet <= 0f && meniscus <= 0f) { px[y * N + x] = new Color(0, 0, 0, 0); continue; }
                // Su gövdesi: ortası açık, kenara doğru derin (oyuğun çeperi); hafif saydam (taşın dibi altından okunur).
                var c = Color.Lerp(shallow, deep, 0.35f + 0.55f * edge);
                float a = 0.72f + 0.18f * edge;
                // Kayan ışık ağı (üstten bakılan havuz): iki dalga ağının parlak düğümleri, kare evresiyle kayar.
                float k1 = Mathf.Sin(u * 38f + v * 14f + ph) + Mathf.Sin(u * -17f + v * 33f + ph * 1f + 1.3f);
                float k2 = Mathf.Sin(u * 25f - v * 29f - ph + 2.1f);
                float caustic = Mathf.Clamp01((k1 + k2) * 0.4f - 0.3f);
                c = Color.Lerp(c, Color.white, caustic * 0.9f * (1f - edge * 0.5f));
                a = Mathf.Max(a, caustic * 0.85f);
                // Kenarın ışıklı yanı (ışık sol üstten): çeperde ince parlak çizgi (menisküs).
                float lit = Mathf.Clamp01((-u + v) * 2.2f + 0.2f);
                float rim = Mathf.Clamp01((edge - 0.45f) * 3f) * lit;
                c = Color.Lerp(c, new Color(0.9f, 0.98f, 1f), rim * 0.7f);
                // Gezinen parıltı.
                float gx = (u - (-0.06f + 0.05f * Mathf.Sin(ph))) / 0.05f, gy = (v - (mid - 0.04f)) / 0.025f;
                float glint = Mathf.Clamp01(1f - gx * gx - gy * gy);
                c = Color.Lerp(c, Color.white, glint * 0.8f);
                a = Mathf.Max(a, glint * 0.9f);
                // Yüzey çizgisi (menisküs): beyaz, tam opak.
                c = Color.Lerp(c, Color.white, meniscus * 0.9f);
                c.a = Mathf.Max(a * wet, meniscus * 0.95f) * cov;
                px[y * N + x] = c;
            }
            t.SetPixels(px);
            return Finish(t);
        }

        /// <summary>
        /// 2026-11-28 (kullanıcı: "sulu bölümde taşlarda olan su pek belli olmuyor. özellikle beyaz taştaki. Başka bir stil bulalım
        /// belirginleşmesi için"): oyuk dolgusu yerine taşın ortasında cam damla. Koyu lacivert çerçeve ve gölge her taş renginde
        /// seçilir; içi koyu-canlı mavi su, dalgalı beyaz yüzey, kostik ışık, kabarcık, sol üstte cam parıltısı. Boşalırken su
        /// damlanın dibine iner. false: eski oyuk dolgusu.
        /// </summary>
        public const bool DropStyle = false; // 2026-11-28: sulu taş yüzleri ikon setinden; ikonsuz renk (yaprak) oyuk dolgusunda

        // Damla geometrisi (taş yüzü birimi, merkez 0, y yukarı): alt daire + sivri tepe.
        private const float DropCy = -0.09f, DropR = 0.255f, DropTip = 0.345f;

        private static float DropSd(float x, float y)
        {
            float dc = Mathf.Sqrt(x * x + (y - DropCy) * (y - DropCy)) - DropR;
            float d = DropTip - DropCy;
            float py = DropCy + DropR * DropR / d, pxx = DropR * Mathf.Sqrt(1f - (DropR / d) * (DropR / d));
            // Tepeden teğet noktalarına giden iki kenarın yarım düzlemleri (dışa doğru pozitif).
            var e = new Vector2(pxx, py - DropTip).normalized; // tepe → sağ teğet
            var nR = new Vector2(-e.y, e.x); if (nR.x < 0f) nR = -nR;
            float dR = (x - 0f) * nR.x + (y - DropTip) * nR.y;
            float dL = (-x) * nR.x + (y - DropTip) * nR.y;
            float tri = Mathf.Max(Mathf.Max(dR, dL), py - y); // teğet noktalarının altı dairede
            return Mathf.Min(dc, tri);
        }

        /// <summary>
        /// 2026-11-28 (kullanıcı, çerçeveli görselle: "kırmızı çerçeveye aldığım alanı oyuk yap içine su koy ve süs havuzlarının
        /// ortasından fışkıran su efekti yap"): taş yüzünün ortası köşeleri yuvarlak kare bir havuz gibi oyulmuş (ışık sol üstten:
        /// sol üst iç duvar gölgede, sağ alt duvar ve dış dudak ışıklı). İçi dalgalı, kostikli su; ortasından fıskiye fışkırır,
        /// damlalar iki yana yay çizip suya düşer, dibinde halkalar yayılır. Boşalırken su seviyesi iner, fıskiye durur.
        /// </summary>
        private const float PoolHx = 0.335f, PoolHy = 0.30f, PoolR = 0.10f, PoolCy = -0.01f;
        /// <summary>Fıskiyenin suya girdiği nokta (taş yüzü birimi, y; halkaların merkezi). Fıskiye: <see cref="WaterFountain"/>.</summary>
        public const float FountainBaseY = PoolCy * CellToFace; // 2026-11-28 kullanıcı: "tam ortasından dikey yükselen olsun"
        /// <summary>Dokuya düz çizilen eski fıskiye (sütun, taç, damla); 3B fıskiye gelince kapalı, halkalar dokuda kalır.</summary>
        private const bool FlatFountain = false;
        /// <summary>Havuz ortasındaki 3B fıskiye (<see cref="WaterFountain"/>); şelaleli çukurla kapalı.</summary>
        public const bool Fountain3D = false;
        /// <summary>
        /// 2026-11-28 (kullanıcı, kenarı kırmızıya boyalı görselle: "kırmızı alandan havuzun içine akan, içi derin çukur gibi su
        /// dolan kırmızı alan ise şelale gibi olacak"): havuzun kenar bandı dört yandan içe dökülen şelale; ortası derin çukur.
        /// </summary>
        public const bool CascadeStyle = false;
        private const float CascadeBand = 0.115f;

        /// <summary>
        /// Şelaleli çukur (kuşbakışı): dış dudakta suyun kenardan kıvrıldığı parlak çizgi; bant boyunca içe (aşağı) düşen su perdesi:
        /// içe doğru koyulaşır (derinleşir), merkeze bakan ışınsal beyaz çizgiler ve içe kayan köpük bantları akışı gösterir; bandın
        /// dibinde suyun çukura çarptığı köpük halkası (çalkantılı). Ortadaki çukur suyu derin lacivert, kenardan içe yayılan
        /// halkalar ve hafif kostik ışık. Boşalırken şelale durur (kuru duvar), çukurdaki su koyulaşıp çekilir.
        /// </summary>
        /// <summary>Çukurun arka (üst) kenarının x'teki y'si (yuvarlak köşeli dikdörtgen).</summary>
        private static float PitTop(float x)
        {
            float ax = Mathf.Abs(x), inner = PoolHx - PoolR;
            if (ax <= inner) return PoolCy + PoolHy;
            float dx = Mathf.Min(ax - inner, PoolR);
            return PoolCy + (PoolHy - PoolR) + Mathf.Sqrt(Mathf.Max(0f, PoolR * PoolR - dx * dx));
        }

        private static float Hash(float x, float y) { float h = Mathf.Sin(x * 127.1f + y * 311.7f) * 43758.5453f; return h - Mathf.Floor(h); }

        private static float Noise(float x, float y)
        {
            float ix = Mathf.Floor(x), iy = Mathf.Floor(y), fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix, iy), b = Hash(ix + 1f, iy), c = Hash(ix, iy + 1f), d = Hash(ix + 1f, iy + 1f);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>
        /// 2026-11-28 (kullanıcı: "doğal olmalı bu yaptıkların hiç doğal değil. 3 boyutlu yap"): çukur gerçek derinlikle, oyunun bakış
        /// açısından (önden-yukarıdan; derinlik ekranda yukarı kayar) ışın izlenerek çizilir. Taş yüzündeki her noktadan bakış ışını
        /// çukura iner: su yüzeyine ulaşmadan arka kenarı geçerse arka iç duvara çarpar (yalnız arka duvar görünür; yanlar bakış
        /// doğrultusunda, ön duvar dudağın altında kalır). Arka duvardan şelale iner (aşağı kayan ışık çizgileri, yarı saydam perde,
        /// altta köpük ve sis); su yüzeyi dalgalı (gürültüden normal), arka duvarı ve şelaleyi titrek yansıtır, duvarların dibinde
        /// çarpma köpüğü; yüzey kenarlarında su dudaktan kıvrılıp içe döker (parlak taç). Boşalırken su iner, şelale durur, ıslak
        /// koyu taş duvar görünür.
        /// </summary>
        private static Sprite MakePit3D(int frame, float fill)
        {
            const int N = FillN;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "WaterPit3D" };
            var px = new Color[N * N];
            float cyc = frame / (float)FillFrames, ph = cyc * Mathf.PI * 2f;
            float pix = 1f / (N * CellToFace);
            const float K = 0.62f;            // derinliğin ekrana izdüşümü (bakış eğimi)
            const float Deep = 0.42f;         // çukur derinliği (yüz birimi)
            float hw = Mathf.Lerp(Deep * 0.9f, 0.21f, Mathf.Clamp01(fill)); // su yüzeyinin derinliği
            float flow = fill >= 1f ? 1f : 0f;
            var stoneHi = new Color(0.46f, 0.52f, 0.58f);
            var stoneLo = new Color(0.05f, 0.07f, 0.12f);
            for (int yy = 0; yy < N; yy++)
            for (int xx = 0; xx < N; xx++)
            {
                float x = ((xx + 0.5f) / N - 0.5f) / CellToFace, y = ((yy + 0.5f) / N - 0.5f) / CellToFace;
                float sd = PoolSd(x, y);
                var c = new Color(0f, 0f, 0f, 0f);
                // Dış dudak: kesik taş kenarı; şelale akarken üstünden su kıvrılır (parlak, titrek taç).
                if (sd > -0.004f && sd < 0.026f)
                {
                    float gx = PoolSd(x + 0.004f, y) - PoolSd(x - 0.004f, y), gy = PoolSd(x, y + 0.004f) - PoolSd(x, y - 0.004f);
                    float gl = Mathf.Max(1e-5f, Mathf.Sqrt(gx * gx + gy * gy));
                    float facing = Mathf.Clamp01(0.5f + 0.5f * (gx - gy) / gl / 1.4142f * 1.6f);
                    float lip = Mathf.Clamp01(1f - Mathf.Abs(sd - 0.011f) / 0.013f);
                    var lc = Color.Lerp(new Color(0.12f, 0.10f, 0.18f, 0.55f), new Color(1f, 1f, 1f, 0.85f), facing);
                    float ang = Mathf.Atan2(y - PoolCy, x);
                    float crest = flow * (0.75f + 0.25f * Noise(ang * 9f + ph * 0.8f, cyc * 3f));
                    var wc = Color.Lerp(new Color(0.55f, 0.88f, 1f), Color.white, 0.55f + 0.45f * Noise(ang * 16f - ph, sd * 80f));
                    lc = Color.Lerp(lc, new Color(wc.r, wc.g, wc.b, 0.95f), crest * 0.85f);
                    lc.a *= lip;
                    c = lc;
                }
                float inside = Mathf.Clamp01(0.5f - sd / pix);
                if (inside > 0f)
                {
                    float top = PitTop(x);
                    float yw = y + hw * K; // bakış ışınının su yüzeyine indiği nokta (yüzey izdüşümü)
                    Color o;
                    if (yw >= top)
                    {
                        // Arka duvar: çarpma derinliği z.
                        float z = Mathf.Clamp((top - y) / K, 0f, hw);
                        float zn = z / Mathf.Max(0.01f, hw);
                        // Taş duvar: derine indikçe kararır; köşelerde duvar dönerken ışık değişir.
                        float side = Mathf.Clamp01(0.5f - x / (PoolHx * 2.2f));
                        var wall = Color.Lerp(stoneHi, stoneLo, Mathf.Pow(zn, 0.6f) * 0.8f + 0.15f);
                        wall = Color.Lerp(wall, wall * 0.6f, 1f - side);
                        wall = Color.Lerp(wall, new Color(0.12f, 0.2f, 0.3f), 0.35f); // ıslak taş
                        wall.a = 1f;
                        // Şelale perdesi: x boyunca ince akış iplikleri, aşağı kayan parlak bantlar, dipte köpük ve sis.
                        float threads = Noise(x * 70f, z * 6f - ph * 0.5f) * 0.6f + Noise(x * 140f, z * 12f - ph) * 0.4f;
                        float slide = Noise(x * 40f, z * 22f - cyc * 22f);
                        var fall = Color.Lerp(new Color(0.20f, 0.58f, 0.95f), new Color(0.85f, 0.97f, 1f), Mathf.Clamp01(threads * 0.9f + slide * 0.5f - 0.25f));
                        fall = Color.Lerp(fall, new Color(0.08f, 0.30f, 0.65f), zn * 0.35f);
                        float mist = Mathf.Clamp01((zn - 0.62f) / 0.38f);
                        float foamN = Noise(x * 60f + ph, z * 40f - cyc * 30f);
                        fall = Color.Lerp(fall, new Color(0.94f, 0.99f, 1f), mist * (0.55f + 0.45f * foamN));
                        fall.a = 0.9f;
                        o = Color.Lerp(wall, fall, flow * fall.a);
                        o.a = 1f;
                    }
                    else
                    {
                        // Su yüzeyi: dalga normali (gürültü), arka duvar/şelale yansıması, derinlik rengi, kenarlarda çarpma köpüğü.
                        float wx = x, wyy = yw;
                        float e = 0.015f, f = 11f;
                        float hC = Noise(wx * f + cyc * 3f, wyy * f * 1.6f - cyc * 5f) + 0.5f * Noise(wx * f * 2.3f - cyc * 4f, wyy * f * 3.1f + cyc * 6f);
                        float hX = Noise((wx + e) * f + cyc * 3f, wyy * f * 1.6f - cyc * 5f) + 0.5f * Noise((wx + e) * f * 2.3f - cyc * 4f, wyy * f * 3.1f + cyc * 6f);
                        float hY = Noise(wx * f + cyc * 3f, (wyy + e) * f * 1.6f - cyc * 5f) + 0.5f * Noise(wx * f * 2.3f - cyc * 4f, (wyy + e) * f * 3.1f + cyc * 6f);
                        float nx = (hX - hC) * (0.3f + 0.3f * flow), ny = (hY - hC) * (0.3f + 0.3f * flow);
                        float distBack = top - yw; // su üstünde arka duvara uzaklık
                        float dEdge = -PoolSd(wx, wyy);  // su yüzeyinin duvara uzaklığı (her yan)
                        var deepC = Color.Lerp(new Color(0.06f, 0.40f, 0.86f), new Color(0.02f, 0.14f, 0.42f), Mathf.Clamp01(dEdge / 0.18f));
                        // Yansıma: bakış ışını yansır, arka duvara/şelaleye çarpar; ona yakın yerde ve dalga eğimine göre titrer.
                        float refl = Mathf.Exp(-distBack / 0.10f) * 0.55f;
                        var reflC = flow > 0f ? new Color(0.70f, 0.92f, 1f) : new Color(0.25f, 0.32f, 0.4f);
                        float rs = Noise(wx * 50f + nx * 30f, distBack * 20f + cyc * 8f);
                        var wcol = Color.Lerp(deepC, reflC, refl * (0.6f + 0.4f * rs));
                        // Gökyüzü parıltısı: normal sol üste eğikse ışık.
                        float spec = Mathf.Clamp01((-nx + ny) * 4f - 0.05f) * 0.55f;
                        wcol = Color.Lerp(wcol, Color.white, spec * 0.8f);
                        // Kenarlarda çarpma köpüğü (şelale düştüğü her yanda), arka duvarın dibinde en yoğun.
                        float foamBand = Mathf.Clamp01(1f - dEdge / (0.022f + 0.035f * Mathf.Exp(-distBack / 0.04f)));
                        float foamN = Noise(wx * 55f + cyc * 6f, wyy * 55f - cyc * 9f);
                        float foam = flow * foamBand * Mathf.Clamp01(0.35f + foamN);
                        // Köpükten sürüklenen kabarcık lekeleri.
                        float specks = flow * Mathf.Clamp01((Noise(wx * 60f - cyc * 4f, wyy * 60f + cyc * 7f) - 0.82f) * 6f) * Mathf.Clamp01(1f - dEdge / 0.07f);
                        wcol = Color.Lerp(wcol, new Color(0.95f, 0.99f, 1f), Mathf.Max(foam * 0.9f, specks * 0.7f));
                        // Su ile ön/yan duvar birleşiminde ince koyu temas çizgisi (derinlik).
                        float contact = (1f - flow) * Mathf.Clamp01(1f - dEdge / 0.012f);
                        wcol = Color.Lerp(wcol, stoneLo, contact * 0.6f);
                        wcol.a = 1f;
                        o = wcol;
                    }
                    o.a *= inside;
                    c = o.a >= c.a ? o : c;
                }
                px[yy * N + xx] = c;
            }
            t.SetPixels(px);
            return Finish(t);
        }

        private static Sprite MakeCascade(int frame, float fill)
        {
            const int N = FillN;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "WaterCascade" };
            var px = new Color[N * N];
            float cyc = frame / (float)FillFrames, ph = cyc * Mathf.PI * 2f;
            float pix = 1f / (N * CellToFace);
            float flow = fill >= 1f ? 1f : 0f;
            for (int yy = 0; yy < N; yy++)
            for (int xx = 0; xx < N; xx++)
            {
                float x = ((xx + 0.5f) / N - 0.5f) / CellToFace, y = ((yy + 0.5f) / N - 0.5f) / CellToFace;
                float sd = PoolSd(x, y);
                var c = new Color(0f, 0f, 0f, 0f);
                float gx = PoolSd(x + 0.004f, y) - PoolSd(x - 0.004f, y), gy = PoolSd(x, y + 0.004f) - PoolSd(x, y - 0.004f);
                float gl = Mathf.Max(1e-5f, Mathf.Sqrt(gx * gx + gy * gy));
                float facing = Mathf.Clamp01(0.5f + 0.5f * (gx - gy) / gl / 1.4142f * 1.6f);
                // Dış dudak (taşın kesik kenarı).
                float lip = Mathf.Clamp01(1f - Mathf.Abs(sd - 0.012f) / 0.012f);
                if (lip > 0f && sd > 0f)
                {
                    var lc = Color.Lerp(new Color(0.10f, 0.08f, 0.16f, 0.6f), new Color(1f, 1f, 1f, 0.9f), facing);
                    lc.a *= lip;
                    c = lc;
                }
                float inside = Mathf.Clamp01(0.5f - sd / pix);
                if (inside > 0f)
                {
                    float d = -sd; // kenardan içeri uzaklık
                    float ang = Mathf.Atan2(y - PoolCy, x);
                    Color o;
                    if (d < CascadeBand)
                    {
                        float tt = d / CascadeBand; // 0 dudak, 1 çukurun ağzı
                        // Kuru duvar (boşken): dudaktan içe koyulaşan taş; sol üst duvar gölgede.
                        var dry = Color.Lerp(Color.Lerp(new Color(0.55f, 0.6f, 0.68f), new Color(0.08f, 0.1f, 0.18f), tt), new Color(0.02f, 0.04f, 0.1f), (1f - facing) * 0.5f);
                        dry.a = 0.95f;
                        // Şelale perdesi.
                        float streak = 0.5f + 0.5f * Mathf.Sin(ang * 46f + Mathf.Sin(ang * 9f) * 2f);
                        float fall = 0.5f + 0.5f * Mathf.Sin(tt * 14f - ph * 3f + Mathf.Sin(ang * 23f) * 1.5f);
                        var sheet = Color.Lerp(new Color(0.55f, 0.90f, 1f), new Color(0.05f, 0.34f, 0.86f), Mathf.Pow(tt, 0.8f));
                        sheet = Color.Lerp(sheet, new Color(0.02f, 0.18f, 0.55f), (1f - facing) * 0.35f * tt);
                        float lines = Mathf.Clamp01((streak - 0.55f) * 2.5f);
                        sheet = Color.Lerp(sheet, Color.white, Mathf.Max(lines * 0.7f, streak * fall * 0.5f) * (1f - tt * 0.45f));
                        // Dudakta kenardan kıvrılan parlak su çizgisi.
                        float crest = Mathf.Clamp01(1f - Mathf.Abs(tt - 0.08f) / 0.1f);
                        sheet = Color.Lerp(sheet, Color.white, crest * 0.9f);
                        // Dipte çarpma köpüğü.
                        float foamN = 0.5f + 0.5f * Mathf.Sin(ang * 31f + ph * 2f) * Mathf.Sin(ang * 17f - ph * 3f + tt * 9f);
                        float foam = Mathf.Clamp01((tt - 0.72f) / 0.28f) * (0.55f + 0.45f * foamN);
                        sheet = Color.Lerp(sheet, new Color(0.92f, 0.98f, 1f), foam * 0.9f);
                        sheet.a = 0.97f;
                        o = Color.Lerp(dry, sheet, flow);
                    }
                    else
                    {
                        // Çukur: derin su; ağız köpüğünden içe yayılan halkalar.
                        float dd = d - CascadeBand;
                        // Derinlik: ağızda açık (köpüklü sığlık), ortaya doğru koyu lacivert (çukurun dibi görünmez).
                        float rc = Mathf.Sqrt(x * x / (PoolHx * PoolHx) + (y - PoolCy) * (y - PoolCy) / (PoolHy * PoolHy));
                        float deepK = Mathf.Clamp01(dd / 0.13f) * 0.6f + Mathf.Clamp01(1f - rc / 0.55f) * 0.4f;
                        var deepW = Color.Lerp(new Color(0.10f, 0.50f, 1f), new Color(0.01f, 0.07f, 0.32f), deepK);
                        // Çalkantı: ağızdan içe kayan yumuşak ışık dalgacıkları ve hafif kostik.
                        float k1 = Mathf.Sin(x * 34f + y * 13f + ph) + Mathf.Sin(-x * 17f + y * 31f + ph + 1.3f);
                        float caustic = Mathf.Clamp01((k1 + Mathf.Sin(x * 23f - y * 27f - ph * 2f)) * 0.4f - 0.55f);
                        float swirl = Mathf.Clamp01(Mathf.Sin(rc * 26f + ph * 2f + Mathf.Sin(Mathf.Atan2(y - PoolCy, x) * 3f + ph) * 1.2f) - 0.6f) * 2.5f;
                        deepW = Color.Lerp(deepW, new Color(0.55f, 0.88f, 1f), (caustic * 0.5f + swirl * 0.18f * flow) * (1f - deepK * 0.6f));
                        // Mantık ve boşalma: su azaldıkça çukur kararır (su çekilir).
                        var empty = new Color(0.02f, 0.05f, 0.12f);
                        o = Color.Lerp(empty, deepW, Mathf.Clamp01(fill * 1.2f));
                        // Çukurun ağzında ince koyu gölge çizgisi (derinlik).
                        float lipIn = Mathf.Clamp01(1f - dd / 0.02f);
                        o = Color.Lerp(o, new Color(0.01f, 0.08f, 0.3f), lipIn * 0.5f * (1f - flow * 0.6f));
                        o.a = 0.98f;
                    }
                    o.a *= inside;
                    c = o.a >= c.a ? o : c;
                }
                px[yy * N + xx] = c;
            }
            t.SetPixels(px);
            return Finish(t);
        }

        private static float PoolSd(float x, float y)
        {
            float qx = Mathf.Abs(x) - (PoolHx - PoolR), qy = Mathf.Abs(y - PoolCy) - (PoolHy - PoolR);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - PoolR;
        }

        private static Color Over(Color dst, Color src)
        {
            float a = src.a + dst.a * (1f - src.a);
            if (a <= 1e-5f) return new Color(0f, 0f, 0f, 0f);
            var c = (src * src.a + dst * dst.a * (1f - src.a)) / a;
            c.a = a;
            return c;
        }

        private static Sprite MakeDrop(int frame, float fill)
        {
            const int N = FillN;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "WaterPool" };
            var px = new Color[N * N];
            float cyc = frame / (float)FillFrames;
            float ph = cyc * Mathf.PI * 2f;
            float pix = 1f / (N * CellToFace);
            const float wall = 0.05f;
            float bottom = PoolCy - PoolHy, top = PoolCy + PoolHy;
            float surfMid = fill >= 1f ? top + 0.1f : Mathf.Lerp(bottom - 0.03f, top - wall, fill);
            bool fountain = fill >= 1f;
            var deep = new Color(0.03f, 0.36f, 0.90f);
            var shallow = new Color(0.30f, 0.80f, 1f);
            // Fıskiye: dipten (havuz ortası) yükselen sütun, tepesi nabız gibi atar.
            float baseY = PoolCy;
            float jetTop = PoolCy + 0.20f + 0.035f * Mathf.Sin(ph * 2f);
            for (int yy = 0; yy < N; yy++)
            for (int xx = 0; xx < N; xx++)
            {
                float x = ((xx + 0.5f) / N - 0.5f) / CellToFace, y = ((yy + 0.5f) / N - 0.5f) / CellToFace;
                float sd = PoolSd(x, y);
                var c = new Color(0f, 0f, 0f, 0f);
                float gx = PoolSd(x + 0.004f, y) - PoolSd(x - 0.004f, y), gy = PoolSd(x, y + 0.004f) - PoolSd(x, y - 0.004f);
                float gl = Mathf.Max(1e-5f, Mathf.Sqrt(gx * gx + gy * gy));
                float facing = Mathf.Clamp01(0.5f + 0.5f * (gx - gy) / gl / 1.4142f * 1.6f); // 1: sağ-alt kenar
                // Dış dudak: kesik kenar (sağ altta ışık, sol üstte koyu).
                float lip = Mathf.Clamp01(1f - Mathf.Abs(sd - 0.013f) / 0.013f);
                if (lip > 0f && sd > 0f)
                {
                    var lc = Color.Lerp(new Color(0.10f, 0.08f, 0.16f, 0.6f), new Color(1f, 1f, 1f, 0.9f), facing);
                    lc.a *= lip;
                    c = lc;
                }
                float inside = Mathf.Clamp01(0.5f - sd / pix);
                if (inside > 0f)
                {
                    float wallK = Mathf.Clamp01(1f + sd / wall);
                    var floor = new Color(0.05f, 0.11f, 0.24f, 0.8f);
                    var cav = Color.Lerp(floor, Color.Lerp(new Color(0.02f, 0.04f, 0.10f, 0.92f), new Color(0.84f, 0.89f, 0.95f, 0.88f), facing), wallK * wallK);
                    float slosh = fountain ? 0f : 0.04f * Mathf.Sin(ph);
                    float surf = surfMid + slosh * x / 0.3f + 0.012f * Mathf.Sin(x * 30f + ph * 2f) + 0.006f * Mathf.Sin(x * 63f - ph * 3f);
                    float wet = Mathf.Clamp01((surf - y) / pix + 0.5f) * Mathf.Clamp01(0.5f - (sd + wall * 0.5f) / pix);
                    if (wet > 0f && fill > 0.01f)
                    {
                        float depth = Mathf.Clamp01((surf - y) / 0.5f);
                        float r = Mathf.Sqrt(x * x + (y - baseY) * (y - baseY)); // kuşbakışı: halkalar daire
                        var water = Color.Lerp(shallow, deep, Mathf.Clamp01(0.25f + (fountain ? r * 1.4f : depth) * 0.7f));
                        float shadow = Mathf.Clamp01(1f + (sd + wall * 0.5f) / 0.05f) * (1f - facing);
                        water = Color.Lerp(water, new Color(0.02f, 0.16f, 0.48f), shadow * 0.65f);
                        float k1 = Mathf.Sin(x * 40f + y * 15f + ph) + Mathf.Sin(-x * 19f + y * 35f + ph + 1.3f);
                        float k2 = Mathf.Sin(x * 27f - y * 31f - ph * 2f + 2.1f);
                        float caustic = Mathf.Clamp01((k1 + k2) * 0.45f - 0.45f);
                        water = Color.Lerp(water, new Color(0.80f, 0.97f, 1f), caustic * 0.75f * (1f - shadow * 0.5f));
                        if (fountain)
                        {
                            // Fıskiyenin düştüğü yerden yayılan halkalar.
                            for (int j = 0; j < 3; j++)
                            {
                                float u = Mathf.Repeat(cyc + j / 3f, 1f);
                                float rr = 0.05f + 0.26f * u;
                                float ring = Mathf.Clamp01(1f - Mathf.Abs(r - rr) / (pix * 1.8f)) * (1f - u);
                                water = Color.Lerp(water, Color.white, ring * 0.8f);
                            }
                        }
                        else
                        {
                            float line = Mathf.Clamp01(1f - Mathf.Abs(y - surf) / (pix * 1.7f));
                            water = Color.Lerp(water, Color.white, line * 0.95f);
                        }
                        water.a = 0.96f;
                        cav = Color.Lerp(cav, water, wet);
                    }
                    cav.a *= inside;
                    c = cav.a >= c.a ? cav : c;
                }
                if (fountain && FlatFountain)
                {
                    // Dipte köpük.
                    float fx = x / 0.08f, fy = (y - baseY) / 0.036f;
                    float foam = Mathf.Clamp01(1.4f * (1f - fx * fx - fy * fy));
                    if (foam > 0f) c = Over(c, new Color(0.95f, 1f, 1f, foam * 0.95f));
                    // Sütun: yukarı incelir, dalgalanır; ortası beyaz, kenarı açık mavi.
                    if (y > baseY - 0.01f && y < jetTop + 0.03f)
                    {
                        float tt = Mathf.Clamp01((y - baseY) / Mathf.Max(0.01f, jetTop - baseY));
                        float cx = 0.006f * Mathf.Sin(y * 60f - ph * 3f);
                        float hw = 0.038f * (1f - 0.45f * tt) + 0.004f * Mathf.Sin(y * 90f - ph * 4f);
                        float d = Mathf.Abs(x - cx) - hw;
                        float a = Mathf.Clamp01(0.5f - d / pix) * Mathf.Clamp01((jetTop + 0.02f - y) / 0.02f);
                        if (a > 0f)
                        {
                            float core = Mathf.Clamp01(1f - Mathf.Abs(x - cx - hw * 0.25f) / Mathf.Max(0.004f, hw * 0.6f));
                            var jc = Color.Lerp(new Color(0.35f, 0.75f, 1f), Color.white, 0.4f + 0.6f * core);
                            jc.a = a * 0.97f;
                            c = Over(c, jc);
                        }
                    }
                    // Tepedeki taç ve iki yana yay çizip düşen damlalar.
                    float cr = Mathf.Sqrt(x * x + (y - jetTop) * (y - jetTop) / 0.6f);
                    float crown = Mathf.Clamp01((0.042f - cr) / pix + 0.5f);
                    if (crown > 0f) c = Over(c, new Color(0.92f, 1f, 1f, crown));
                    const int K = 12;
                    for (int k = 0; k < K; k++)
                    {
                        float side = (k & 1) == 0 ? 1f : -1f;
                        float s = Mathf.Repeat(cyc * 1.5f + k / (float)K, 1f);
                        float spread = 0.16f + 0.08f * ((k / 2) % 3) / 2f;
                        float dxp = side * spread * s;
                        float dyp = jetTop + 0.06f * s - (jetTop - baseY + 0.06f) * s * s;
                        float rad = 0.021f * (1f - 0.35f * s);
                        float dd = Mathf.Sqrt((x - dxp) * (x - dxp) + (y - dyp) * (y - dyp));
                        float da = Mathf.Clamp01((rad - dd) / pix + 0.5f);
                        if (da > 0f)
                        {
                            var dc = Color.Lerp(new Color(0.55f, 0.88f, 1f), Color.white, Mathf.Clamp01(1f - dd / rad + 0.3f));
                            dc.a = da;
                            c = Over(c, dc);
                        }
                    }
                }
                px[yy * N + xx] = c;
            }
            t.SetPixels(px);
            return Finish(t);
        }

        /// <summary>Tepsi suyu ve akan şerit: köşe renkli, saydam, aydınlatmasız.</summary>
        public static Material Material
        {
            get
            {
                if (_mat) return _mat;
                var sh = Shader.Find("Sprites/Default");
                _mat = new Material(sh) { name = "KatKatWater", hideFlags = HideFlags.DontSave };
                _mat.mainTexture = Texture2D.whiteTexture;
                return _mat;
            }
        }

        private static Sprite Finish(Texture2D t)
        {
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), t.width);
        }

        /// <summary>
        /// Hücre dibindeki su: yuvarlatılmış kare, kenarda koyu mavi derinlik, içte açık turkuaz, üst kenarda ışık çizgisi ve iki
        /// dalga kırışığı. Yığının altından taşan kenarı görünür (tepsi açık renkli; mavi kontrast verir).
        /// </summary>
        private static Sprite MakePuddle()
        {
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "WaterPuddle" };
            var px = new Color[N * N];
            float r = 0.2f;
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N, v = (y + 0.5f) / N;
                float qx = Mathf.Max(Mathf.Abs(u - 0.5f) - (0.5f - r), 0f), qy = Mathf.Max(Mathf.Abs(v - 0.5f) - (0.5f - r), 0f);
                float dist = Mathf.Sqrt(qx * qx + qy * qy) - r; // < 0 içeride
                float inside = -dist * N;
                float a = Mathf.Clamp01(inside + 0.5f);
                if (a <= 0f) { px[y * N + x] = new Color(0, 0, 0, 0); continue; }
                float edge = Mathf.Clamp01(1f - inside / 14f); // kenara yakın koyu
                var c = Color.Lerp(Surface, Deep, edge * 0.9f + (1f - v) * 0.15f);
                // Üst kenar ışığı ve kırışıklar.
                float rim = Mathf.Clamp01(1f - Mathf.Abs(inside - 4f) / 2.5f) * Mathf.Clamp01((v - 0.45f) * 3f);
                c = Color.Lerp(c, Color.white, rim * 0.8f);
                float wave = Mathf.Sin(u * 18f + Mathf.Sin(v * 9f) * 1.5f) * 0.5f + 0.5f;
                float ripple = Mathf.Clamp01(1f - Mathf.Abs(v - 0.30f - 0.04f * Mathf.Sin(u * 12f)) / 0.02f) + Mathf.Clamp01(1f - Mathf.Abs(v - 0.70f - 0.04f * Mathf.Sin(u * 10f + 1f)) / 0.018f);
                c = Color.Lerp(c, Color.white, ripple * 0.35f * (1f - edge) + wave * 0.05f);
                c.a = a * Mathf.Lerp(0.95f, 0.85f, 1f - edge);
                px[y * N + x] = c;
            }
            t.SetPixels(px);
            return Finish(t);
        }

        /// <summary>Kabarcık: ince açık halka, sol üstte parıltı, içi çok saydam.</summary>
        private static Sprite MakeBubble()
        {
            const int N = 64;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "WaterBubble" };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N - 0.5f, v = (y + 0.5f) / N - 0.5f;
                float d = Mathf.Sqrt(u * u + v * v) * N; // piksel
                float ring = Mathf.Clamp01(1f - Mathf.Abs(d - 27f) / 2.5f);
                float fill = Mathf.Clamp01(27f - d) * 0.18f;
                float hx = (u + 0.14f) / 0.08f, hy = (v - 0.15f) / 0.06f;
                float hl = Mathf.Clamp01(1f - (hx * hx + hy * hy));
                float a = Mathf.Max(ring * 0.9f, Mathf.Max(fill, hl));
                px[y * N + x] = new Color(1f, 1f, 1f, a);
            }
            t.SetPixels(px);
            return Finish(t);
        }
    }
}
