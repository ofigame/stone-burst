using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-20 Cam Atlas prototipi: ChatGPT'nin L01 maketindeki parçalar (docs/varliklar/tasarim_v1/L01) koddan çizilir — yuvarlak
    /// kutu ve halkalar (9 dilim), yumuşak gölge, kesik çizgili hayalet, ışın, parıltı, onay işareti ve 10 parçalı kelebek mozaiği.
    /// ChatGPT'nin varlık paftaları gelince aynı yerlere onların görselleri konur. Taşlar asıl taş görselleridir (DropRef/stones).
    /// </summary>
    public static class GlassArt
    {
        public static readonly Color Mist = Hex(0xE8F7F3), DeepTeal = Hex(0x0F4655), Jade = Hex(0x08716F), Porcelain = Color.white,
            Ivory = Hex(0xFFF9EA), Gold = Hex(0xF7D78C), Text = Hex(0x12384A), Brick = Hex(0xC4553F), GoldDeep = Hex(0xD9A441);

        public static Color Hex(int rgb, float a = 1f) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
        public static Color A(Color c, float a) { c.a = a; return c; }

        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        private const int R = 64;

        private static Texture2D Tex(int w, int h, string name) =>
            new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };

        private static float SdBox(float px, float py, float bx, float by, float r)
        {
            float qx = Mathf.Abs(px) - bx + r, qy = Mathf.Abs(py) - by + r;
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static Sprite Make(string key, int w, int h, System.Func<float, float, float> alpha, Vector4 border = default)
        {
            if (Cache.TryGetValue(key, out var s) && s) return s;
            var t = Tex(w, h, "Glass_" + key);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha(x + 0.5f, y + 0.5f)) * 255f));
            t.SetPixels32(px);
            t.Apply(false, true);
            s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            s.name = t.name;
            return Cache[key] = s;
        }

        /// <summary>Dolu (stroke 0) ya da halka yuvarlak kutu; köşe yarıçapı 64 px, 9 dilim.</summary>
        public static Sprite RoundSprite(int strokePx)
        {
            int n = 2 * R + 2;
            return Make("round" + strokePx, n, n, (x, y) =>
            {
                float d = SdBox(x - n * 0.5f, y - n * 0.5f, n * 0.5f - 0.5f, n * 0.5f - 0.5f, R);
                float a = Mathf.Clamp01(0.5f - d);
                if (strokePx > 0) a *= Mathf.Clamp01(0.5f + d + strokePx);
                return a;
            }, new Vector4(R + 1, R + 1, R + 1, R + 1));
        }

        /// <summary>Yumuşak gölge: kutunun çevresine <c>blur</c> kadar taşan (görüntü de o kadar büyük verilmeli).</summary>
        public static Sprite ShadowSprite()
        {
            const int B = 40;
            int n = 2 * (R + B) + 2;
            return Make("shadow", n, n, (x, y) =>
            {
                float d = SdBox(x - n * 0.5f, y - n * 0.5f, R + 1, R + 1, R);
                float t = Mathf.Clamp01((d + B * 0.35f) / B);
                return (1f - t) * (1f - t);
            }, new Vector4(R + B + 1, R + B + 1, R + B + 1, R + B + 1));
        }

        public static Sprite Disc() => Make("disc", 128, 128, (x, y) => Mathf.Clamp01(63.5f - Vector2.Distance(new Vector2(x, y), new Vector2(64, 64)) + 0.5f));

        public static Sprite DiscRing(float strokeFrac)
        {
            return Make("ring" + strokeFrac.ToString("0.00"), 256, 256, (x, y) =>
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(128, 128));
                return Mathf.Clamp01(127.5f - d + 0.5f) * Mathf.Clamp01(d - (127.5f - 128f * strokeFrac) + 0.5f);
            });
        }

        public static Sprite Glow() => Make("glow", 128, 128, (x, y) =>
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(64, 64)) / 64f;
            float a = Mathf.Clamp01(1f - d);
            return a * a;
        });

        /// <summary>Yatay ışın (roket): ortası parlak, uçlara doğru söner.</summary>
        public static Sprite Beam() => Make("beam", 256, 64, (x, y) =>
        {
            float v = (y - 32f) / 32f;
            float u = Mathf.Abs(x - 128f) / 128f;
            return Mathf.Exp(-v * v * 6f) * Mathf.Clamp01((1f - u) * 4f);
        });

        /// <summary>Aşağı bakan üçgen (çerçeve dişi).</summary>
        public static Sprite Tooth() => Make("tooth", 64, 48, (x, y) =>
        {
            float half = (y / 48f) * 32f; // tabanı üstte, ucu altta
            float d = Mathf.Abs(x - 32f) - half;
            return Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(y - 1f);
        });

        /// <summary>Kesik çizgili yuvarlak kare (iniş hayaleti).</summary>
        public static Sprite Dashed() => Make("dashed", 128, 128, (x, y) =>
        {
            float d = SdBox(x - 64f, y - 64f, 62f, 62f, 20f);
            float ring = Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(0.5f + d + 5f);
            float t = Mathf.Abs(x - 64f) > Mathf.Abs(y - 64f) ? y : x;
            return ring * (Mathf.Repeat(t, 22f) < 13f ? 1f : 0f);
        });

        public static Sprite Check() => Make("check", 128, 128, (x, y) =>
        {
            var p = new Vector2(x, y);
            float d = Mathf.Min(Seg(p, new Vector2(30, 66), new Vector2(54, 40)), Seg(p, new Vector2(54, 40), new Vector2(100, 92)));
            return Mathf.Clamp01(11f - d);
        });

        private static float Seg(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Dikey renk geçişi (zemin).</summary>
        public static Sprite Gradient(Color top, Color bottom)
        {
            string key = "grad" + ColorUtility.ToHtmlStringRGBA(top) + ColorUtility.ToHtmlStringRGBA(bottom);
            if (Cache.TryGetValue(key, out var s) && s) return s;
            var t = Tex(4, 256, key);
            for (int y = 0; y < 256; y++)
            {
                var c = Color.Lerp(bottom, top, y / 255f);
                for (int x = 0; x < 4; x++) t.SetPixel(x, y, c);
            }
            t.Apply(false, true);
            s = Sprite.Create(t, new Rect(0, 0, 4, 256), new Vector2(0.5f, 0.5f), 100f);
            return Cache[key] = s;
        }

        /// <summary>Prizma: gökkuşağı halkası.</summary>
        public static Sprite HueRing()
        {
            if (Cache.TryGetValue("hue", out var s) && s) return s;
            var t = Tex(128, 128, "Glass_hue");
            for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
            {
                float dx = x - 63.5f, dy = y - 63.5f, d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(63f - d) * Mathf.Clamp01(d - 40f);
                var c = Color.HSVToRGB(Mathf.Repeat(Mathf.Atan2(dy, dx) / (2f * Mathf.PI), 1f), 0.55f, 1f);
                c.a = a;
                t.SetPixel(x, y, c);
            }
            t.Apply(false, true);
            s = Sprite.Create(t, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f), 100f);
            return Cache["hue"] = s;
        }

        private static readonly Dictionary<string, Sprite> Loaded = new Dictionary<string, Sprite>();

        /// <summary>Resources dokusundan sprite (yoksa null).</summary>
        public static Sprite Res(string path)
        {
            if (Loaded.TryGetValue(path, out var s)) return s;
            var t = Resources.Load<Texture2D>(path);
            s = t ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f) : null;
            return Loaded[path] = s;
        }

        // ---- ChatGPT "Gameplay Art Pack V1" (Resources/Glass/Art) ----------------------------------------------------------
        /// <summary>9 dilimli sprite'ların kenarları (sol, alt, sağ, üst; kaynak piksel; manifest.json). Bunların pikseli tuval birimine eşit.</summary>
        private static readonly Dictionary<string, Vector4> Borders = new Dictionary<string, Vector4>
        {
            ["HUD_Shell"] = new Vector4(80, 82, 80, 78), ["Rail_Base"] = new Vector4(70, 34, 70, 34), ["HUD_CountPill"] = new Vector4(34, 22, 34, 22),
            ["HUD_Moves"] = new Vector4(54, 54, 54, 54), ["HUD_MovesLow"] = new Vector4(65, 48, 54, 48), ["Star_Track"] = new Vector4(39, 10, 39, 10),
            ["Star_Fill"] = new Vector4(28, 7, 28, 7), ["Board_Plinth"] = new Vector4(19, 4, 19, 4), ["Win_Continue"] = new Vector4(78, 58, 78, 58),
            ["Tray_Tutorial"] = new Vector4(78, 80, 78, 78), ["Win_Sheet"] = new Vector4(104, 105, 104, 108),
        };

        public static bool Sliced(string name) => Borders.ContainsKey(name);

        private static readonly Dictionary<string, Sprite> Sheets = new Dictionary<string, Sprite>();

        /// <summary>Sanat paketinden sprite (yoksa null; çağıran görsel boş kalır).</summary>
        public static Sprite Sheet(string name)
        {
            if (Sheets.TryGetValue(name, out var s) && s) return s;
            var t = Resources.Load<Texture2D>("Glass/Art/" + name);
            if (t == null) { Debug.LogWarning("[Glass] görsel yok: " + name); return Sheets[name] = null; }
            t.wrapMode = TextureWrapMode.Clamp;
            Borders.TryGetValue(name, out var b);
            s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, b);
            s.name = name;
            return Sheets[name] = s;
        }

        /// <summary>Asıl beyaz karo (2026-12-07 kullanıcı: bütün temalarda bu karo).</summary>
        public static Sprite Tile() => Res("DropRef/tile_empty");

        // ---- Kelebek (ChatGPT butterfly.json: 1229 × 997 ana görsel üzerinde 10 cam parça + kurşun çizgiler) ---------------
        /// <summary>Etkin eser (bölüm): 0 Kelebek, 1 Sera. Sera verisi Resources/Glass/Art/glasshouse.json (butterfly.json biçimi);
        /// görsel gelene dek Kelebek geometrisi yer tutucu olarak kullanılır.</summary>
        public static int Chapter
        {
            get => _chapter;
            set { _chapter = value; _art = null; }
        }
        private static int _chapter;
        private sealed class Artwork { public float W, H; public string[] Names; public RectInt[] Rects; public string Lead, Gold; }
        private static Artwork _art;

        private static Artwork Current
        {
            get
            {
                if (_art != null) return _art;
                if (_chapter == 1)
                {
                    var t = Resources.Load<TextAsset>("Glass/Art/glasshouse");
                    if (t != null)
                    {
                        var root = (Dictionary<string, object>)KatKat.Levels.MiniJson.Parse(t.text);
                        var m = (Dictionary<string, object>)root["master"];
                        var a = new Artwork { W = Num(m["w"]), H = Num(m["h"]), Names = new string[11], Rects = new RectInt[11], Lead = "Glasshouse_Lead", Gold = "Glasshouse_Gold" };
                        foreach (Dictionary<string, object> sl in (List<object>)root["slots"])
                        {
                            int k = (int)Num(sl["level"]);
                            if (k > 10) k -= 10;
                            if (k < 1 || k > 10) continue;
                            var src = (Dictionary<string, object>)sl["source"];
                            a.Names[k] = (string)sl["name"];
                            a.Rects[k] = new RectInt((int)Num(src["x"]), (int)Num(src["y"]), (int)Num(src["w"]), (int)Num(src["h"]));
                        }
                        return _art = a;
                    }
                }
                return _art = new Artwork { W = 1229f, H = 997f, Names = PieceNames, Rects = PieceRects, Lead = "Butterfly_Lead", Gold = "Butterfly_Gold" };
            }
        }

        private static float Num(object o) => o is double d ? (float)d : o is long l ? l : System.Convert.ToSingle(o);

        public static float MasterW => Current.W;
        public static float MasterH => Current.H;
        public static string LeadSprite => Current.Lead;
        public static string GoldSprite => Current.Gold;
        private static readonly string[] PieceNames =
        {
            "", "Glass_01_Body", "Glass_02_LeftInner", "Glass_03_RightInner", "Glass_04_LeftLower", "Glass_05_RightLower",
            "Glass_06_LeftRim", "Glass_07_RightRim", "Glass_08_LeftSpot", "Glass_09_RightSpot", "Glass_10_HeadAntennae",
        };
        private static readonly RectInt[] PieceRects =
        {
            default, new RectInt(534, 380, 149, 531), new RectInt(113, 297, 409, 298), new RectInt(698, 297, 414, 301),
            new RectInt(153, 583, 367, 382), new RectInt(696, 584, 363, 379), new RectInt(29, 150, 443, 344), new RectInt(746, 149, 454, 352),
            new RectInt(234, 785, 130, 133), new RectInt(852, 787, 129, 132), new RectInt(368, 2, 487, 359),
        };

        public static RectInt PieceRect(int k) => k >= 1 && k <= 10 ? Current.Rects[k] : default;

        /// <summary>Tek cam parça: çerçeve sayısı kadar dikey şerit, her şerit taş rengine boyanır (%35 beyaz + %65 taş, doğrusal).
        /// Boyanmamış parça nötr soluk camdır. Ebeveyn içinde parçanın kendi kutusunu doldurur.</summary>
        public static RectTransform Piece(Transform parent, int k, string inks, float neutralAlpha = 0.28f)
        {
            var rt = UiFactory.Rect("Piece" + k, parent);
            var spr = Sheet(Current.Names[k]);
            if (string.IsNullOrEmpty(inks))
            {
                var img = UiFactory.Image("Glass", rt, spr, A(Color.white, neutralAlpha));
                UiFactory.Stretch(img.rectTransform);
                return rt;
            }
            int n = inks.Length;
            for (int b = 0; b < n; b++)
            {
                var band = UiFactory.Rect("Band" + b, rt);
                band.anchorMin = new Vector2(b / (float)n, 0f);
                band.anchorMax = new Vector2((b + 1) / (float)n, 1f);
                band.offsetMin = band.offsetMax = Vector2.zero;
                band.gameObject.AddComponent<RectMask2D>();
                var img = UiFactory.Image("Glass", band, spr, GlassTone(inks[b]));
                // Görsel tüm parça boyunda; şerit maskesi kendi dilimini gösterir.
                img.rectTransform.anchorMin = new Vector2(-b, 0f);
                img.rectTransform.anchorMax = new Vector2(n - b, 1f);
                img.rectTransform.offsetMin = img.rectTransform.offsetMax = Vector2.zero;
            }
            return rt;
        }

        /// <summary>Kelebek: <paramref name="width"/> genişlikte ana görsel; verilen parçalar renkli, diğerleri nötr; üstte kurşun çizgiler.
        /// <paramref name="skip"/> parçası çizilmez (kazanınca ayrıca uçar).</summary>
        public static RectTransform Butterfly(Transform parent, float width, IDictionary<int, string> inks, int skip = 0, float neutralAlpha = 0.28f, bool lead = true)
        {
            var root = UiFactory.Rect("Butterfly", parent);
            float s = width / MasterW;
            root.sizeDelta = new Vector2(width, MasterH * s);
            for (int k = 1; k <= 10; k++)
            {
                if (k == skip) continue;
                string ink = inks != null && inks.TryGetValue(k, out var v) ? v : null;
                var p = Piece(root, k, ink, neutralAlpha);
                PlacePiece(p, k, s);
            }
            if (lead)
            {
                var l = UiFactory.Image("Lead", root, Sheet(Current.Lead), Color.white);
                l.raycastTarget = false;
                UiFactory.Stretch(l.rectTransform);
            }
            return root;
        }

        /// <summary>Parçayı ana görsel ölçeğinde (sol üst kaynak koordinatı) yerleştirir.</summary>
        public static void PlacePiece(RectTransform p, int k, float scale)
        {
            var r = Current.Rects[k];
            p.anchorMin = p.anchorMax = new Vector2(0f, 1f);
            p.pivot = new Vector2(0.5f, 0.5f);
            p.sizeDelta = new Vector2(r.width * scale, r.height * scale);
            p.anchoredPosition = new Vector2((r.x + r.width * 0.5f) * scale, -(r.y + r.height * 0.5f) * scale);
        }

        public static Sprite Stone(char c)
        {
            // V1.2 kimlik tablosu: B = mavi daire (stone_navy), Q = turkuaz üçgen (stone_blue), G = yeşil yaprak (stone_green).
            string n = c switch { 'C' => "coral", 'B' => "navy", 'Y' => "yellow", 'P' => "purple", 'Q' => "blue", _ => "green" };
            return Res("DropRef/stones/stone_" + n);
        }

        /// <summary>Cama işlenen mürekkep rengi (taşın baskın tonu).</summary>
        public static Color Ink(char c) => c switch
        {
            // Cam paleti (ChatGPT butterfly.json); taş görselleri hiçbir zaman bununla boyanmaz.
            'C' => Hex(0xED5338), 'B' => Hex(0x1463CF), 'Y' => Hex(0xF9C225), 'P' => Hex(0xAB40DD), 'Q' => Hex(0x18B38F), 'G' => Hex(0x63A73D), _ => Hex(0x8FA9B0),
        };

        /// <summary>Tasarım kuralı: %65 taş tonu, %35 inci taban (doğrusal ışıkta).</summary>
        public static Color GlassTone(char c)
        {
            var ink = Ink(c).linear;
            var pearl = Hex(0xF7F3EC).linear;
            return Color.Lerp(pearl, ink, 0.65f).gamma;
        }

        // ---- Kelebek mozaiği (10 parça) ------------------------------------------------------------------------------------
        public const int MapN = 256;
        private static byte[] _map;

        /// <summary>Piksel → parça (0 yok, 1 gövde, 2 baş/antenler, 3 üst kanat uçları, 4 gövdeye yakın şerit, 5/6 sol/sağ üst kanat,
        /// 7/8 sol/sağ alt kanat, 9 alt kanat kuyrukları, 10 kanat kenarı). Üstten aşağı koordinat (y=0 üst).</summary>
        public static byte[] Map
        {
            get
            {
                if (_map != null) return _map;
                var m = new byte[MapN * MapN];
                for (int y = 0; y < MapN; y++)
                for (int x = 0; x < MapN; x++)
                    m[y * MapN + x] = Piece(x + 0.5f, y + 0.5f);
                return _map = m;
            }
        }

        private static float Ell(float x, float y, float cx, float cy, float rx, float ry, float deg)
        {
            float a = deg * Mathf.Deg2Rad, dx = x - cx, dy = y - cy;
            float u = dx * Mathf.Cos(a) + dy * Mathf.Sin(a), v = -dx * Mathf.Sin(a) + dy * Mathf.Cos(a);
            float k = Mathf.Sqrt(u * u / (rx * rx) + v * v / (ry * ry));
            return (1f - k) * Mathf.Min(rx, ry); // yaklaşık içerideki uzaklık (dışarıda negatif)
        }

        private static byte Piece(float x, float y)
        {
            const float cx = 128f;
            if (Ell(x, y, cx, 146f, 9f, 62f, 0f) > 0f) return 1;
            if (Ell(x, y, cx, 74f, 12f, 12f, 0f) > 0f) return 2;
            float ax = Mathf.Abs(x - cx);
            if (Seg(new Vector2(ax, y), new Vector2(5f, 64f), new Vector2(30f, 22f)) < 3f) return 2;
            if (Vector2.Distance(new Vector2(ax, y), new Vector2(30f, 22f)) < 6f) return 2;
            if (ax < 13f) return 0;
            float side = x < cx ? -1f : 1f;
            float up = Ell(ax, y, 58f, 100f, 58f, 50f, side * 0f - 18f);
            float lo = Ell(ax, y, 42f, 182f, 40f, 42f, 28f);
            float inside = Mathf.Max(up, lo);
            if (inside <= 0f) return 0;
            if (inside < 6f) return 10;
            if (up >= lo)
            {
                if (ax < 34f) return 4;
                if (ax > 86f) return 3;
                return (byte)(x < cx ? 5 : 6);
            }
            if (y > 204f) return 9;
            return (byte)(x < cx ? 7 : 8);
        }

        /// <summary>Mozaik: tamamlanan parçalar renkli cam (çerçeve sırasına göre eşit dikey şeritler), diğerleri ince çizgi.
        /// <paramref name="only"/> verilirse yalnız o parça çizilir (kazanınca uçan parça).</summary>
        public static Sprite Mosaic(IDictionary<int, string> inks, int only = 0, float lockedFill = 0.06f, float lineA = 0.35f)
        {
            var map = Map;
            var t = Tex(MapN, MapN, "Glass_mosaic");
            var px = new Color32[MapN * MapN];
            var minX = new int[11]; var maxX = new int[11];
            for (int k = 0; k < 11; k++) { minX[k] = MapN; maxX[k] = 0; }
            for (int i = 0; i < map.Length; i++) { int k = map[i]; if (k == 0) continue; int x = i % MapN; if (x < minX[k]) minX[k] = x; if (x > maxX[k]) maxX[k] = x; }
            var line = Text;
            for (int y = 0; y < MapN; y++)
            for (int x = 0; x < MapN; x++)
            {
                int k = map[y * MapN + x];
                var c = new Color(0, 0, 0, 0);
                if (k != 0 && (only == 0 || only == k))
                {
                    bool edge = false;
                    for (int d = 0; d < 4 && !edge; d++)
                    {
                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= MapN || ny >= MapN || map[ny * MapN + nx] != k) edge = true;
                    }
                    if (inks != null && inks.TryGetValue(k, out var s) && !string.IsNullOrEmpty(s))
                    {
                        float u = maxX[k] > minX[k] ? (x - minX[k]) / (float)(maxX[k] - minX[k] + 1) : 0f;
                        char ink = s[Mathf.Clamp((int)(u * s.Length), 0, s.Length - 1)];
                        c = GlassTone(ink);
                        float shine = Mathf.Clamp01(1f - y / (float)MapN) * 0.18f; // üstten hafif ışık
                        c = Color.Lerp(c, Color.white, shine);
                        if (edge) c = Color.Lerp(c, line, 0.55f);
                        c.a = 1f;
                    }
                    else c = edge ? A(line, lineA) : A(line, lockedFill);
                }
                // Üstten aşağı harita → doku alttan yukarı.
                px[(MapN - 1 - y) * MapN + x] = c;
            }
            t.SetPixels32(px);
            t.Apply(false, true);
            var sp = Sprite.Create(t, new Rect(0, 0, MapN, MapN), new Vector2(0.5f, 0.5f), 100f);
            sp.name = t.name;
            return sp;
        }

        /// <summary>Parçanın mozaikteki merkezi (0..1, sol alttan).</summary>
        public static Vector2 PieceCenter(int k)
        {
            var map = Map;
            double sx = 0, sy = 0; int n = 0;
            for (int i = 0; i < map.Length; i++) if (map[i] == k) { sx += i % MapN; sy += i / MapN; n++; }
            if (n == 0) return new Vector2(0.5f, 0.5f);
            return new Vector2((float)(sx / n) / MapN, 1f - (float)(sy / n) / MapN);
        }

        // ---- UI yardımcıları ------------------------------------------------------------------------------------------------

        /// <summary>Yuvarlak köşeli kutu (köşe yarıçapı birim cinsinden; stroke 0 dolu).</summary>
        public static Image Box(string name, Transform parent, Color color, float radius, float stroke = 0f)
        {
            radius = Mathf.Max(1f, radius);
            int sp = stroke > 0f ? Mathf.Max(1, Mathf.RoundToInt(stroke * R / radius)) : 0;
            var img = UiFactory.Image(name, parent, RoundSprite(sp), color);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = R / radius;
            img.raycastTarget = false;
            return img;
        }

        public static Image Shadow(string name, Transform parent, Color color, float radius)
        {
            var img = UiFactory.Image(name, parent, ShadowSprite(), color);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = R / Mathf.Max(1f, radius);
            img.raycastTarget = false;
            return img;
        }

        public static Image Pic(string name, Transform parent, Sprite s, Color color)
        {
            var img = UiFactory.Image(name, parent, s, color);
            img.raycastTarget = false;
            img.preserveAspect = true;
            return img;
        }

        public static Text Label(string name, Transform parent, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var t = UiFactory.Text(name, parent, Loc.Auto(text), size, color, anchor, FontStyle.Bold); // Nunito 800; Loc.Auto: Türkçe kaynak → dil
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        /// <summary>Kübik Bezier eğrisi (CSS cubic-bezier) — tasarımdaki O/I/S/P eğrileri.</summary>
        public static float Bezier(float x1, float y1, float x2, float y2, float t)
        {
            t = Mathf.Clamp01(t);
            float u = t;
            for (int i = 0; i < 8; i++)
            {
                float bx = 3f * (1 - u) * (1 - u) * u * x1 + 3f * (1 - u) * u * u * x2 + u * u * u - t;
                float dx = 3f * (1 - u) * (1 - u) * x1 + 6f * (1 - u) * u * (x2 - x1) + 3f * u * u * (1 - x2);
                if (Mathf.Abs(dx) < 1e-5f) break;
                u = Mathf.Clamp01(u - bx / dx);
            }
            return 3f * (1 - u) * (1 - u) * u * y1 + 3f * (1 - u) * u * u * y2 + u * u * u;
        }

        public static float EO(float t) => Bezier(0.16f, 0.80f, 0.24f, 1f, t);
        public static float EI(float t) => Bezier(0.48f, 0f, 0.88f, 0.52f, t);
        public static float ES(float t) => Bezier(0.42f, 0f, 0.58f, 1f, t);
        public static float EP(float t) => Bezier(0.20f, 0.90f, 0.26f, 1.20f, t);
    }
}
