using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// "Saten" ana sayfa ve akvaryum paketi (ChatGPT 2026-12-25, docs/varliklar/bant/saten_paket; unity_tr.md). Parçalar
    /// Resources/Tape/Satin; yerleşim CSV: x,y sol üst, w,h çizim ölçüsü, layer kardeş sırası, pivot Unity alttan.
    /// anchoredPosition = (x + w·px, −y − h·(1−py)), anchor (0,1). Yazı Nunito Bold (dinamik TMP), beyaz yazıda 5 px aşağı
    /// #002023 %31 gölge, stroke aynı tonun optik kalınlaştırması.
    /// </summary>
    public static class SatinKit
    {
        public const float W = 1080f, H = 2340f;
        public const string Dir = "Tape/Satin/";

        public sealed class Row
        {
            public string File, Id, Text, Color;
            public float X, Y, Wd, Ht, Px, Py, Font, Stroke;
            public int Layer;
            public bool IsText => File == "TMP";
        }

        private static float F(string s) =>
            string.IsNullOrEmpty(s) ? 0f : float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

        /// <summary>CSV satırı: çift tırnaklı alanlarda virgül korunur ("" = tırnak).</summary>
        private static string[] Split(string l)
        {
            var o = new List<string>(); var b = new System.Text.StringBuilder(); bool q = false;
            for (int i = 0; i < l.Length; i++)
            {
                char ch = l[i];
                if (q) { if (ch == '"') { if (i + 1 < l.Length && l[i + 1] == '"') { b.Append('"'); i++; } else q = false; } else b.Append(ch); }
                else if (ch == '"') q = true;
                else if (ch == ',') { o.Add(b.ToString()); b.Clear(); }
                else b.Append(ch);
            }
            o.Add(b.ToString());
            return o.ToArray();
        }

        public static List<Row> Csv(string name) => Csv(name, Dir);

        public static List<Row> Csv(string name, string dir)
        {
            var list = new List<Row>();
            var ta = Resources.Load<TextAsset>(dir + name);
            if (!ta) { Debug.LogWarning("[KatKat] saten verisi yok: " + name); return list; }
            var lines = ta.text.Replace("\r", "").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                var l = lines[i].Trim('\uFEFF', ' ');
                if (l.Length == 0) continue;
                var c = Split(l);
                if (c.Length < 9) continue;
                list.Add(new Row
                {
                    File = c[0], X = F(c[1]), Y = F(c[2]), Wd = F(c[3]), Ht = F(c[4]), Layer = (int)F(c[5]), Px = F(c[6]), Py = F(c[7]),
                    Id = c[8], Text = c.Length > 9 ? c[9] : "", Font = c.Length > 10 ? F(c[10]) : 0f,
                    Color = c.Length > 11 ? c[11] : "", Stroke = c.Length > 12 ? F(c[12]) : 0f,
                });
            }
            list.Sort((a, b) => a.Layer.CompareTo(b.Layer));
            return list;
        }

        /// <summary>catalog.csv: dosya → yerleşim (akvaryumdaki gizli türlerin başlangıç yerleri).</summary>
        public static Dictionary<string, Row> Catalog(string scene)
        {
            var d = new Dictionary<string, Row>();
            var ta = Resources.Load<TextAsset>(Dir + "catalog");
            if (!ta) return d;
            var lines = ta.text.Replace("\r", "").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                var c = lines[i].Trim('\uFEFF', ' ').Split(',');
                if (c.Length < 11 || c[10] != scene) continue;
                d[c[0]] = new Row { File = c[0], X = F(c[3]), Y = F(c[4]), Wd = F(c[5]), Ht = F(c[6]), Layer = (int)F(c[7]), Px = F(c[8]), Py = F(c[9]) };
            }
            return d;
        }

        public static Sprite S(string file) => S(file, Dir);
        public static Sprite S(string file, string dir) => Resources.Load<Sprite>(dir + file.Replace(".png", ""));

        /// <summary>
        /// 1080×2340 tuval: güvenli alanın üstüne yaslanır (üst çubuk güvenli alanın tepesinde), oran korunarak küçülür.
        /// Çentikli telefonlar (kullanıcı 2026-12-25): cam çubuğun üst dilimi güvenli alanın dışına, ekranın tepesine dek uzar;
        /// çentik bölgesi çubukla bütün görünür.
        /// </summary>
        public static RectTransform Stage(RectTransform parent, string name, bool center = false, float fitH = 0f)
        {
            var host = UiFactory.Stretch(UiFactory.Rect(name, parent));
            host.SetAsLastSibling();
            var r = parent.rect;
            // fitH > 0: sahne genişliği doldurur, alttaki boş kısım (fitH'den aşağısı) gerekirse kırpılır; yanlarda ince boşluk kalmaz.
            float s = r.height > 1f && r.width > 1f ? Mathf.Min(1f, r.height / (fitH > 0f ? fitH : H), r.width / W) : 1f;
            var bar = center ? null : S("common/glass_bar");
            if (bar)
            {
                var top = new GameObject("NotchBar", typeof(RectTransform)).AddComponent<RawImage>();
                top.transform.SetParent(host, false);
                top.texture = bar.texture;
                top.uvRect = new Rect(0f, 0.72f, 1f, 0.26f); // çubuğun düz üst dilimi (alt kenar ışığı hariç)
                top.raycastTarget = false;
                var trt = top.rectTransform;
                trt.anchorMin = new Vector2(0.5f, 1f); trt.anchorMax = new Vector2(0.5f, 1f);
                trt.pivot = new Vector2(0.5f, 0f);
                trt.sizeDelta = new Vector2(Mathf.Max(W * s, r.width) + 600f, 400f);
                trt.anchoredPosition = new Vector2(0f, -2f * s);
            }
            var st = UiFactory.Rect("Stage", host);
            st.anchorMin = st.anchorMax = new Vector2(0.5f, center ? 0.5f : 1f);
            st.pivot = new Vector2(0.5f, center ? 0.5f : 1f);
            st.sizeDelta = new Vector2(W, H);
            st.anchoredPosition = Vector2.zero;
            st.localScale = new Vector3(s, s, 1f);
            return st;
        }

        /// <summary>Tam ekran genişliği, verilen öğenin yerel biriminde (tablette sayfa dar sütuna kurulsa da zemin ekran kenarına uzar).</summary>
        public static float ScreenWidthIn(RectTransform rt)
        {
            float own = rt.rect.width;
            var c = rt.GetComponentInParent<Canvas>();
            if (!c) return own;
            var cr = (RectTransform)c.rootCanvas.transform;
            float a = rt.lossyScale.x;
            if (a <= 1e-6f) return own;
            return Mathf.Max(own, cr.rect.width * cr.lossyScale.x / a);
        }

        public static void Place(RectTransform rt, Row r) => Place(rt, r.X, r.Y, r.Wd, r.Ht, r.Px, r.Py);

        public static void Place(RectTransform rt, float x, float y, float w, float h, float px = 0.5f, float py = 0.5f)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(px, py);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x + w * px, -y - h * (1f - py));
        }

        public static Image Img(Transform parent, Row r, string file = null, string dir = null)
        {
            if (file == null && (r.File == "common/logo.png" || r.File == "ui/logo.png")) return Logo(parent, r);
            var img = UiFactory.Image(r.Id, parent, S(file ?? r.File, dir ?? Dir), Color.white);
            img.raycastTarget = false;
            Place(img.rectTransform, r);
            return img;
        }

        /// <summary>Oyunun orijinal Stone Burst logosu (PremiumV4), paket logosunun yerine; yuva merkezinde, oran korunur.</summary>
        public static Image Logo(Transform parent, Row r)
        {
            var sp = KatKat.View.PremiumArt.V4("ui/logo-stoneburst");
            if (!sp) return null;
            var img = UiFactory.Image("Logo", parent, sp, Color.white);
            img.raycastTarget = false;
            img.preserveAspect = true;
            float h = 120f, w = h * sp.rect.width / sp.rect.height; // kullanıcı 2026-12-25: alana göre biraz küçük
            float cx = r.X + r.Wd / 2f, cy = r.Y + r.Ht / 2f;
            Place(img.rectTransform, Mathf.Max(8f, cx - w / 2f), cy - h / 2f, w, h);
            return img;
        }

        /// <summary>
        /// Alt düğmeler önceki bant haritasının görselleriyle (kullanıcı 2026-12-25: yeşil OYNA, akvaryum kavanozu, harita):
        /// Resources/Tape/Map/ui. Saten yuvasının merkezine, oran korunarak.
        /// </summary>
        public static Image OldButton(Transform parent, string file, float cx, float cy, float w, float h)
        {
            var sp = Resources.Load<Sprite>("Tape/Map/ui/" + file);
            var img = UiFactory.Image(file, parent, sp, Color.white);
            img.raycastTarget = false;
            img.preserveAspect = true;
            Place(img.rectTransform, cx - w / 2f, cy - h / 2f, w, h);
            return img;
        }

        private static TMP_FontAsset _font;

        public static TMP_FontAsset Font
        {
            get
            {
                if (_font) return _font;
                var f = Resources.Load<Font>(Dir + "common/Nunito_700Bold");
                if (f) { _font = TMP_FontAsset.CreateFontAsset(f); if (_font) _font.name = "Nunito Bold (dinamik)"; }
                // Arapça / Korece / Japonca harfler için ortak yedek yazı tipleri (UiTypography).
                var main = UiTypography.Font;
                if (_font && main && main.fallbackFontAssetTable != null) _font.fallbackFontAssetTable = new List<TMP_FontAsset>(main.fallbackFontAssetTable);
                return _font;
            }
        }

        public static Color Hex(string s)
        {
            if (!string.IsNullOrEmpty(s) && ColorUtility.TryParseHtmlString(s.StartsWith("#") ? s : "#" + s, out var c)) return c;
            return Color.white;
        }

        /// <summary>Beyaz yazı gölgesi alfası (ChatGPT S02: %48; buzlu/açık bantlarda %58).</summary>
        public static float ShadowAlpha = 0.48f;
        /// <summary>Beyaz yazı gölgesi: ana sayfa 5 px #003E48 (S02); pencere paketi 3 px #002B26 %40.</summary>
        public static float ShadowY = 5f;
        public static Color ShadowRgb = new Color(0f, 0.243f, 0.282f);

        public static void PanelShadow() { ShadowY = 3f; ShadowRgb = new Color(0f, 0.169f, 0.149f); ShadowAlpha = 0.4f; }
        public static void HomeShadow(float alpha) { ShadowY = 5f; ShadowRgb = new Color(0f, 0.243f, 0.282f); ShadowAlpha = alpha; }

        /// <summary>
        /// CSV yazı satırı (metin değiştirilebilir). ChatGPT S01/S02 (2026-12-25): Nunito Bold + Face Dilate (bölüm numarası
        /// +0,12, diğerleri +0,07); beyaz yazıda #003E48 gölge 5 px aşağı ve %25 koyu kontur.
        /// </summary>
        public static TextMeshProUGUI Text(Transform parent, Row r, string text = null, float? size = null, float dilate = 0.07f)
        {
            var col = Hex(r.Color);
            bool white = col.r > 0.95f && col.g > 0.95f && col.b > 0.95f;
            var holder = UiFactory.Rect(r.Id, parent);
            Place(holder, r);
            float fs = size ?? r.Font;
            if (white)
            {
                var sh = MakeText(holder, "Shadow", text ?? r.Text, fs, new Color(ShadowRgb.r, ShadowRgb.g, ShadowRgb.b, ShadowAlpha), dilate, 0f, default);
                sh.rectTransform.anchoredPosition = new Vector2(0f, -ShadowY);
                if (r.Id != null && r.Id.StartsWith("left_")) sh.alignment = TextAlignmentOptions.Left;
                var wt = MakeText(holder, "Text", text ?? r.Text, fs, col, dilate, 1.8f, new Color(ShadowRgb.r, ShadowRgb.g, ShadowRgb.b, 0.25f));
                if (r.Id != null && r.Id.StartsWith("left_")) wt.alignment = TextAlignmentOptions.Left;
                return wt;
            }
            var dt = MakeText(holder, "Text", text ?? r.Text, fs, col, dilate, 0f, default);
            if (r.Id != null && r.Id.StartsWith("left_")) dt.alignment = TextAlignmentOptions.Left; // paket: left_ soldan
            return dt;
        }

        public static TextMeshProUGUI MakeText(Transform parent, string name, string text, float size, Color col, float dilate, float outlinePx, Color outline)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (Font) t.font = Font;
            Loc.Set(t, Loc.Auto(text));
            t.fontSize = size;
            t.color = col;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            // Çeviri Türkçeden uzun olabilir: Türkçe dışındaki dillerde yazı kutusuna sığmazsa %60'a dek küçülür.
            if (Loc.Code != Loc.Source && !string.IsNullOrEmpty(text) && System.Text.RegularExpressions.Regex.IsMatch(text, "[A-Za-zÇĞİÖŞÜçğıöşü]{2}") && size > 0f)
            { t.enableAutoSizing = true; t.fontSizeMax = size; t.fontSizeMin = size * 0.6f; }
            var mat = t.fontMaterial; // örnek malzeme (yazıya özel)
            mat.SetFloat(ShaderUtilities.ID_FaceDilate, dilate);
            if (outlinePx > 0f && size > 0f)
            {
                t.outlineWidth = Mathf.Clamp(outlinePx / size * 3f, 0f, 0.2f);
                t.outlineColor = outline;
            }
            UiFactory.Stretch(t.rectTransform);
            return t;
        }

        private static Sprite _disc;

        /// <summary>Yuvarlak (yumuşak kenarlı) beyaz disk: maske ve sayfa noktaları için.</summary>
        public static Sprite Disc
        {
            get
            {
                if (_disc) return _disc;
                const int n = 128;
                var tx = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = x + 0.5f - n / 2f, dy = y + 0.5f - n / 2f, d = Mathf.Sqrt(dx * dx + dy * dy);
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(n / 2f - d)));
                    }
                tx.SetPixels32(px);
                tx.Apply();
                _disc = Sprite.Create(tx, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
                return _disc;
            }
        }

        /// <summary>Dokunma: verilen görüntü dokunuşu alır.</summary>
        public static void Tap(Graphic g, Action act)
        {
            g.raycastTarget = true;
            var t = g.gameObject.AddComponent<MapTap>();
            t.Act = _ => act();
        }

        /// <summary>Düğme: basılı görüntü (varsa) ve küçük basma tepkisi.</summary>
        public static void Button(Image img, Action click, Sprite pressed = null)
        {
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            if (pressed)
            {
                b.transition = Selectable.Transition.SpriteSwap;
                b.spriteState = new SpriteState { pressedSprite = pressed };
            }
            else b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => click());
        }
    }

    /// <summary>Saten ekranlar için küçük canlandırıcı (Update içinde ilerler).</summary>
    public sealed class SatinAnim
    {
        private readonly List<Func<float, bool>> _list = new List<Func<float, bool>>();

        public void Add(float dur, Action<float> f)
        {
            float e = 0f;
            _list.Add(dt => { e += dt; float k = Mathf.Clamp01(e / dur); f(k); return k < 1f; });
        }

        public void Tick(float dt) { for (int i = _list.Count - 1; i >= 0; i--) if (!_list[i](dt)) _list.RemoveAt(i); }

        public void Clear() => _list.Clear();

        public static float EaseOut(float k) => 1f - (1f - k) * (1f - k);
    }

    /// <summary>Dikey sürükleme (eşik 16 px): Delta canlı, End toplam ve hız.</summary>
    internal sealed class SatinDrag : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public Action<float> Delta;
        public Action<float, float> End;
        private float _sum, _t0;

        private float Scale { get { var c = GetComponentInParent<Canvas>(); var s = transform.lossyScale.y; return (c ? c.scaleFactor : 1f) * (s > 0f && c ? s / c.transform.lossyScale.y : 1f); } }

        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = true;
        public void OnBeginDrag(PointerEventData e) { _sum = 0f; _t0 = Time.unscaledTime; }
        public void OnDrag(PointerEventData e) { float d = e.delta.y / Mathf.Max(0.01f, Scale); _sum += d; Delta?.Invoke(d); }
        public void OnEndDrag(PointerEventData e)
        {
            float dt = Mathf.Max(0.05f, Time.unscaledTime - _t0);
            End?.Invoke(_sum, _sum / dt);
        }
    }
}
