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
            public string File, Id, Text, Color, Anchor, Key;
            public float X, Y, Wd, Ht, Px, Py, Font, Stroke, MinPx, Curve;
            public int Layer;
            /// <summary>Okyanus HD (V2, 2026-12-28): 1080×2160 tuval; yazıda açı, eğri derinliği, sığdırma genişliği, stil, sola yaslı.</summary>
            public bool V2, Left, Btn;
            public float Angle, Depth, MaxW;
            public int Style;
            public Row Copy(float dy = 0f) { var r = (Row)MemberwiseClone(); r.Y += dy; return r; }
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
            bool v2 = lines.Length > 0 && lines[0].Contains(",style,");
            for (int i = 1; i < lines.Length; i++)
            {
                var l = lines[i].Trim('\uFEFF', ' ');
                if (l.Length == 0) continue;
                var c = Split(l);
                if (c.Length < 9) continue;
                if (v2)
                {
                    // file,x,y,w,h,layer,pivot_x,pivot_y,id,text,font_px,color,stroke_px,anchor,key,angle,depth,maxW,style,button[,left]
                    string G(int k) => c.Length > k ? c[k] : "";
                    list.Add(new Row
                    {
                        V2 = true, File = c[0], X = F(c[1]), Y = F(c[2]), Wd = F(c[3]), Ht = F(c[4]), Layer = (int)F(c[5]),
                        Px = c[6].Length > 0 ? F(c[6]) : 0.5f, Py = c[7].Length > 0 ? F(c[7]) : 0.5f, Id = c[8], Text = G(9), Font = F(G(10)),
                        Color = G(11), Stroke = F(G(12)), Anchor = G(13).Length > 0 ? G(13) : null, Key = G(14), Angle = F(G(15)),
                        Depth = F(G(16)), MaxW = F(G(17)), Style = (int)F(G(18)), Btn = G(19) == "True", Left = G(20) == "True",
                    });
                    continue;
                }
                list.Add(new Row
                {
                    File = c[0], X = F(c[1]), Y = F(c[2]), Wd = F(c[3]), Ht = F(c[4]), Layer = (int)F(c[5]), Px = F(c[6]), Py = F(c[7]),
                    Id = c[8], Text = c.Length > 9 ? c[9] : "", Font = c.Length > 10 ? F(c[10]) : 0f,
                    Color = c.Length > 11 ? c[11] : "", Stroke = c.Length > 12 ? F(c[12]) : 0f,
                    // Okyanus paketi (2026-12-27): anchor, key, min_px, curve_px, align.
                    Anchor = c.Length > 13 && c[13].Length > 0 ? c[13] : null, MinPx = c.Length > 15 ? F(c[15]) : 0f, Curve = c.Length > 16 ? F(c[16]) : 0f,
                });
            }
            // Kararlı sıra: aynı katmanda dosya sırası (HD_Kurulum.md).
            var idx = new Dictionary<Row, int>(); for (int i = 0; i < list.Count; i++) idx[list[i]] = i;
            list.Sort((a, b) => a.Layer != b.Layer ? a.Layer.CompareTo(b.Layer) : idx[a].CompareTo(idx[b]));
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
        public static Sprite S(string file, string dir)
        {
            string f = file.Replace(".png", "");
            if (dir == "Tape/Okyanus/" && Alias.TryGetValue(f, out var a)) f = a;
            return Resources.Load<Sprite>(dir + f);
        }

        /// <summary>Okyanus V1 parça adları → HD (2026-12-28) karşılıkları; kod içindeki durum değişimleri (seçili/pasif) için.</summary>
        private static readonly Dictionary<string, string> Alias = new Dictionary<string, string>
        {
            { "ui/amber", "ui/07_win_next" }, { "ui/aqua", "ui/06_pause_restart" }, { "ui/disabled", "ui/ext_old_disabled" },
            { "ui/sb_off", "ui/ext_old_sb_off" }, { "ui/on", "ui/ext_old_on" }, { "ui/off", "ui/ext_old_off" }, { "ui/dot", "ui/ext_old_dot" },
            { "ui/track", "ui/04_regions_fill0" }, { "ui/ocean", "ui/openwater" }, { "ui/head", "ui/00_home_top_bar" },
            { "ui/frost", "ui/ext_old_frost" },
        };

        /// <summary>
        /// 1080×2340 tuval: güvenli alanın üstüne yaslanır (üst çubuk güvenli alanın tepesinde), oran korunarak küçülür.
        /// Çentikli telefonlar (kullanıcı 2026-12-25): cam çubuğun üst dilimi güvenli alanın dışına, ekranın tepesine dek uzar;
        /// çentik bölgesi çubukla bütün görünür.
        /// </summary>
        public static RectTransform Stage(RectTransform parent, string name, bool center = false, float fitH = 0f, string notchDir = null, float designH = H)
        {
            var host = UiFactory.Stretch(UiFactory.Rect(name, parent));
            host.SetAsLastSibling();
            var r = parent.rect;
            // fitH > 0: sahne genişliği doldurur, alttaki boş kısım (fitH'den aşağısı) gerekirse kırpılır; yanlarda ince boşluk kalmaz.
            float s = r.height > 1f && r.width > 1f ? Mathf.Min(1f, r.height / (fitH > 0f ? fitH : designH), r.width / W) : 1f;
            // Okyanus: çentik dolgusu üst çubuğun (head) düz üst dilimi.
            // HD: üst çubuk kendi 9 dilimiyle çentiğe uzar (SatinPanel.WideHead); ayrı çentik dolgusu yok.
            var bar = center || designH < H ? null : notchDir != null ? S("ui/head", notchDir) : S("common/glass_bar");
            if (bar)
            {
                var top = new GameObject("NotchBar", typeof(RectTransform)).AddComponent<RawImage>();
                top.transform.SetParent(host, false);
                top.texture = bar.texture;
                top.uvRect = notchDir != null ? new Rect(0.2f, 0.85f, 0.6f, 0.1f) : new Rect(0f, 0.72f, 1f, 0.26f); // çubuğun düz üst dilimi (alt kenar ışığı hariç)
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
            st.sizeDelta = new Vector2(W, designH);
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
            if (file == null && (r.File == "common/logo.png" || r.File == "ui/logo.png" || r.File == "BRAND" || r.File == "ui/00_home_logo.png" || r.File == "ui/ext_logo.png")) return Logo(parent, r);
            if (r.File == "BOARD" || r.File == "SHADE") return null; // tahta yer tutucusu; karartma ayrı (tam ekran)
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
            float asp = sp.rect.width / sp.rect.height;
            float h = r.V2 ? Mathf.Min(r.Ht * 0.76f, r.Wd * 0.86f / asp) : 120f, w = h * asp; // kullanıcı 2026-12-25: alana göre biraz küçük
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
            if (r.V2) return HdText(parent, r, text, size);
            if (r.Anchor != null) return OceanText(parent, r, text, size);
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

        /// <summary>
        /// Okyanus yazısı (Tipografi.md): Nunito Bold, tek katman; kontur stroke_px/font_px #002E44 (koyu yazıda kendi rengi),
        /// başlıkta (curve_px > 0) Face Dilate 0,135, alt gölge #00203A D2 ve yay; diğer kalın yazıda 0,055. Sığmazsa min_px'e dek küçülür.
        /// </summary>
        public static TextMeshProUGUI OceanText(Transform parent, Row r, string text = null, float? size = null)
        {
            var col = Hex(r.Color);
            var holder = UiFactory.Rect(r.Id, parent);
            Place(holder, r);
            float fs = size ?? r.Font;
            bool title = r.Curve > 0f;
            var t = MakeText(holder, "Text", text ?? r.Text, fs, col, r.Stroke > 0f ? (title ? 0.135f : 0.055f) : 0f, 0f, default);
            if (r.Id != null && r.Id.StartsWith("left_")) t.alignment = TextAlignmentOptions.Left;
            if (fs > 0f) { t.enableAutoSizing = true; t.fontSizeMax = fs; t.fontSizeMin = r.MinPx > 0f ? Mathf.Min(r.MinPx, fs) : fs * 0.6f; }
            t.overflowMode = TextOverflowModes.Ellipsis;
            if (r.Stroke > 0f && fs > 0f)
            {
                bool dark = r.Color != null && (r.Color.StartsWith("#5") || r.Color.StartsWith("#0"));
                t.outlineWidth = Mathf.Clamp(r.Stroke / fs, 0f, 0.3f);
                t.outlineColor = dark ? (Color32)col : new Color32(0, 46, 68, 255);
            }
            if (title)
            {
                var m = t.fontMaterial;
                m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                m.SetColor(ShaderUtilities.ID_UnderlayColor, new Color32(0, 32, 58, 210));
                m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.56f);
                m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.15f);
                float depth = r.Curve;
                t.OnPreRenderText += info => Curve(info, depth);
            }
            return t;
        }

        private static readonly Dictionary<string, Material> HdMats = new Dictionary<string, Material>();

        /// <summary>
        /// Okyanus HD yazısı (Tipografi.md V2): Nunito Bold, tek satır. Stil 0 beyaz → #FFEACA dikey geçiş, kontur #00223485 0,04,
        /// Face Dilate 0,14, gölge #001228CA Y −0,65; stil 1 sayaç #004949; stil 2 altın düğme #532000 (kontur açık, 0,035, dilate 0,11);
        /// 1–2'de gölge Y −0,2. Genişlik maxW'yi aşarsa iki eksende orantılı daralır; başlıkta depth yayı ve angle eğimi.
        /// </summary>
        public static TextMeshProUGUI HdText(Transform parent, Row r, string text = null, float? size = null)
        {
            var holder = UiFactory.Rect(r.Id, parent);
            Place(holder, r);
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(holder, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (Font) t.font = Font;
            t.fontSize = size ?? r.Font;
            t.alignment = r.Left ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            t.richText = false;
            UiFactory.Stretch(t.rectTransform);
            if (r.Left) t.rectTransform.offsetMax = new Vector2(Mathf.Max(0f, r.MaxW - r.Wd), 0f); // sola yaslı: kutu yalnız sağa uzar
            var col = Hex(r.Color);
            bool light = col.r > 0.85f && col.g > 0.85f && col.b > 0.8f;
            int style = r.Style == 0 && !light ? 3 : r.Style; // 3: paketteki koyu yazı (kendi rengi, açık kontur)
            string key = style.ToString();
            if (!HdMats.TryGetValue(key, out var m) || !m)
            {
                var src = t.font ? t.font.material : t.fontSharedMaterial;
                m = new Material(src);
                bool gold = style == 2;
                m.SetFloat(ShaderUtilities.ID_FaceDilate, gold ? 0.11f : 0.14f);
                m.SetFloat(ShaderUtilities.ID_OutlineWidth, gold ? 0.035f : 0.04f);
                m.SetColor(ShaderUtilities.ID_OutlineColor, style == 0 ? new Color32(0, 34, 52, 133) : new Color32(255, 246, 209, 255));
                m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                m.SetColor(ShaderUtilities.ID_UnderlayColor, style == 0 ? new Color32(0, 18, 40, 202) : new Color32(0, 18, 40, 90));
                m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, style == 0 ? -0.65f : -0.2f);
                m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.23f);
                HdMats[key] = m;
            }
            t.fontSharedMaterial = m;
            if (style == 0)
            {
                t.color = Color.white;
                t.enableVertexGradient = true;
                Color low = new Color32(255, 234, 202, 255);
                t.colorGradient = new VertexGradient(Color.white, Color.white, low, low);
            }
            else t.color = style == 1 ? (Color)new Color32(0, 73, 73, 255) : style == 2 ? (Color)new Color32(83, 32, 0, 255) : col;
            float maxW = r.MaxW > 0f ? r.MaxW : r.Wd * 1.15f, depth = r.Depth, angle = r.Angle; bool left = r.Left;
            t.OnPreRenderText += info => Bend(info, maxW, depth, angle, left);
            Loc.Set(t, Loc.Auto(text ?? r.Text));
            return t;
        }

        /// <summary>Tipografi.md V2: s = min(1, maxW/W); u = 2(x−merkez)/W; d = min(depth, 0,065·W·s); y += d(u²−0,38); −angle döndür.</summary>
        private static void Bend(TMP_TextInfo info, float maxW, float depth, float angle, bool left)
        {
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity, top = hi, bottom = lo;
            for (int i = 0; i < info.characterCount; i++)
            {
                var c = info.characterInfo[i]; if (!c.isVisible) continue;
                lo = Mathf.Min(lo, c.origin); hi = Mathf.Max(hi, c.xAdvance);
                top = Mathf.Max(top, c.ascender); bottom = Mathf.Min(bottom, c.descender);
            }
            if (!(hi > lo)) return;
            float width = hi - lo, s = Mathf.Min(1f, maxW / width), cx = (hi + lo) * 0.5f, cy = (top + bottom) * 0.5f;
            if (s >= 0.999f && depth <= 0f && Mathf.Abs(angle) < 0.01f) return;
            float d = Mathf.Min(depth, width * s * 0.065f);
            var rot = Quaternion.Euler(0f, 0f, -angle);
            float ox = left ? lo + width * s * 0.5f : cx; // sola yaslıda sol kenar sabit
            for (int i = 0; i < info.characterCount; i++)
            {
                var c = info.characterInfo[i]; if (!c.isVisible) continue;
                var arr = info.meshInfo[c.materialReferenceIndex].vertices;
                for (int j = c.vertexIndex; j < c.vertexIndex + 4; j++)
                {
                    float u = 2f * (arr[j].x - cx) / width;
                    var v = new Vector3((arr[j].x - cx) * s, (arr[j].y - cy) * s + d * (u * u - 0.38f), 0f);
                    arr[j] = rot * v + new Vector3(ox, cy, 0f);
                }
            }
        }

        /// <summary>Şerit yayı (Tipografi.md): d = min(curve, 0,058W); y' = y + d(u² − 0,35); merkez aşağı, uçlar yukarı.</summary>
        private static void Curve(TMP_TextInfo info, float depth)
        {
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            for (int i = 0; i < info.characterCount; i++) { var c = info.characterInfo[i]; if (!c.isVisible) continue; lo = Mathf.Min(lo, c.bottomLeft.x); hi = Mathf.Max(hi, c.topRight.x); }
            if (!(hi > lo)) return;
            float w = hi - lo; depth = Mathf.Min(depth, 0.058f * w);
            for (int i = 0; i < info.characterCount; i++)
            {
                var c = info.characterInfo[i]; if (!c.isVisible) continue;
                var v = info.meshInfo[c.materialReferenceIndex].vertices;
                for (int j = c.vertexIndex; j < c.vertexIndex + 4; j++) { float u = (2f * v[j].x - lo - hi) / w; v[j].y += depth * (u * u - 0.35f); }
            }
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
