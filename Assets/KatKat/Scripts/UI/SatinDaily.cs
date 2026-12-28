using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Okyanus günlük ödül sandığı (ChatGPT paketi Okyanus_Sandik_01–03, 2026-12-28; kaynak docs/varliklar/bant/okyanus_sandik).
    /// Paketteki OceanDaily.cs'nin proje uyarlaması: varlıklar Resources/Tape/Okyanus/daily (yerlesim.csv 1080×2160, 18 PNG),
    /// yazı tipi SatinKit.Font, metinler Loc.Auto ile 9 dil. Akış birebir: kapalı sandık + "Sandığı aç" → 1,18 sn açılış
    /// (titreşim, dış kapak katlanır, iç kapak açılır, kurdeleler saçılır, külçe yükselir, miktar büyür) → "Al". Ödül yalnız Al'a
    /// dokununca istenir (Claim; doğrulama ve kayıt GameController'da), başarıda katman söner.
    /// </summary>
    public sealed class SatinDaily : MonoBehaviour
    {
        private const string Dir = "Tape/Okyanus/daily/";

        /// <summary>Al'a dokunuldu: true dönerse ödül kaydedildi, katman kapanır; false ise Al yeniden açılır.</summary>
        public Func<bool> Claim;
        public Action Closed;

        public enum Phase { Closed, Opening, Ready, Saving, Done }
        public Phase State { get; private set; }
        public int Day { get; private set; }
        public int Amount { get; private set; }

        private sealed class Item
        {
            public RectTransform R; public CanvasGroup G; public Vector2 Home; public string Mode; public TextMeshProUGUI Text;
        }

        private readonly Dictionary<string, Item> _map = new Dictionary<string, Item>();
        private RectTransform _stage, _bg;
        private float _time, _clock, _fade = -1f;
        private CanvasGroup _root;
        private bool _reduced;

        private static float F(string v) => float.Parse(v, CultureInfo.InvariantCulture);

        private static RectTransform New(string name, Transform root)
        {
            var r = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            r.SetParent(root, false);
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            return r;
        }

        public static SatinDaily Create(RectTransform parent, int day, int amount)
        {
            var go = new GameObject("SatinDaily", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            UiFactory.Stretch((RectTransform)go.transform);
            go.transform.SetAsLastSibling();
            var d = go.AddComponent<SatinDaily>();
            d._reduced = SatinPanel.ReducedMotion;
            d.Build();
            d.Show(day, amount);
            return d;
        }

        private void Build()
        {
            _root = gameObject.AddComponent<CanvasGroup>();
            // Alt sayfanın girişlerini tamamen keser (tam ekran görünmez yüzey).
            var block = gameObject.AddComponent<Image>();
            block.color = new Color(0f, 0.08f, 0.16f, 1f);
            block.raycastTarget = true;

            var ta = Resources.Load<TextAsset>(Dir + "yerlesim");
            if (!ta) { Debug.LogWarning("[KatKat] günlük sandık yerleşimi yok"); return; }
            _bg = New("Okyanus", transform);
            _stage = New("Sahne", transform);
            _stage.sizeDelta = new Vector2(1080f, 2160f);
            bool rtl = Loc.IsRtl;
            foreach (var line in ta.text.Split('\n'))
            {
                var a = line.TrimEnd('\r').Split(',');
                if (a.Length != 14 || a[0] == "file") continue;
                string id = a[8];
                var r = id == "bg" ? _bg : New(id, _stage);
                var v = new Item { R = r, Mode = a[13], G = r.gameObject.AddComponent<CanvasGroup>() };
                _map[id] = v;
                r.pivot = new Vector2(F(a[6]), F(a[7]));
                r.sizeDelta = new Vector2(F(a[3]), F(a[4]));
                r.anchoredPosition = v.Home = new Vector2(F(a[1]) + r.pivot.x * r.sizeDelta.x - 540f, 1080f - F(a[2]) - (1f - r.pivot.y) * r.sizeDelta.y);
                if (a[0] != "")
                {
                    var img = r.gameObject.AddComponent<Image>();
                    img.sprite = Resources.Load<Sprite>(Dir + a[0].Replace(".png", ""));
                    if (!img.sprite) Debug.LogWarning("[KatKat] günlük sandık görseli yok: " + a[0]);
                    img.raycastTarget = id == "button" || id == "lid" || id == "body";
                    if (img.raycastTarget)
                    {
                        var b = r.gameObject.AddComponent<Button>();
                        b.targetGraphic = img;
                        b.transition = Selectable.Transition.None;
                        string tapId = id;
                        b.onClick.AddListener(() => Tap(tapId));
                    }
                }
                else
                {
                    var t = MakeText(r, a[9], F(a[10]), a[11]);
                    v.Text = t;
                    float stroke = F(a[12]);
                    // Koyu kenar #042746 (stroke_px görsel hedef): dinamik atlas dolgusu dar, kalınlık 0,28'de sınırlı.
                    if (stroke > 0f) Style(t, "s" + stroke + "_" + a[10], new Color32(4, 39, 70, 255), Mathf.Clamp(stroke / F(a[10]) * 2.4f, 0.12f, 0.28f), 0.1f);
                    else Style(t, "plain", new Color32(0, 0, 0, 0), 0f, 0.06f);
                    if (id == "title" || id == "congrats")
                    {
                        if (!rtl) t.OnPreRenderText += Arch; // Arapça bitişik harflerde eğri kapalı (paket notu)
                        Depth(id + "_ink", v, new Color32(1, 36, 68, 255), 39f, rtl);
                        Depth(id + "_edge", v, new Color32(233, 152, 40, 255), 14f, rtl);
                    }
                }
            }
            SetLabel("title", Loc.Auto("Günlük Ödül"));
            SetLabel("congrats", Loc.Auto("Tebrikler!"));
            SetLabel("currency", "SB Gold");
            SetLabel("open_btn", Loc.Auto("Sandığı aç"));
            SetLabel("claim_btn", Loc.Auto("Al"));
            Fit();
        }

        private static TextMeshProUGUI MakeText(RectTransform r, string text, float size, string color)
        {
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            if (SatinKit.Font) t.font = SatinKit.Font;
            t.text = text;
            t.raycastTarget = false;
            t.alignment = TextAlignmentOptions.Center;
            t.fontSizeMax = size; t.fontSizeMin = size * 0.54f; t.fontSize = size;
            t.enableAutoSizing = true;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.richText = false;
            if (!string.IsNullOrEmpty(color) && ColorUtility.TryParseHtmlString(color, out var col)) t.color = col;
            return t;
        }

        private static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        /// <summary>Yazı malzemesi: kontur rengi/kalınlığı ve yüz genişletmesi (paylaşılan, anahtarla önbellekli).</summary>
        private static void Style(TextMeshProUGUI t, string key, Color32 outline, float width, float dilate)
        {
            if (!Mats.TryGetValue(key, out var m) || !m)
            {
                var src = t.font ? t.font.material : t.fontSharedMaterial;
                if (!src) return;
                m = new Material(src);
                m.SetFloat(ShaderUtilities.ID_FaceDilate, dilate + width * 0.5f);
                m.SetFloat(ShaderUtilities.ID_OutlineWidth, width);
                m.SetColor(ShaderUtilities.ID_OutlineColor, outline);
                if (width > 0f) m.EnableKeyword("OUTLINE_ON");
                ShaderUtilities.UpdateShaderRatios(m);
                Mats[key] = m;
            }
            t.fontSharedMaterial = m;
        }

        private void Depth(string id, Item v, Color32 c, float down, bool rtl)
        {
            var r = New(id, _stage);
            r.SetSiblingIndex(v.R.GetSiblingIndex());
            r.sizeDelta = v.R.sizeDelta;
            r.anchoredPosition = v.Home + Vector2.down * down;
            var t = MakeText(r, v.Text.text, v.Text.fontSizeMax, null);
            t.color = c;
            Style(t, "depth" + c.r, c, down > 20f ? 0.28f : 0.2f, 0.1f);
            if (!rtl) t.OnPreRenderText += Arch;
            _map[id] = new Item { R = r, G = r.gameObject.AddComponent<CanvasGroup>(), Mode = v.Mode, Text = t, Home = r.anchoredPosition };
        }

        /// <summary>Başlık yayı: her glif ±15° döner, merkezle uç arasında 102 birim (paket).</summary>
        private static void Arch(TMP_TextInfo info)
        {
            if (info.characterCount == 0) return;
            float mid = (info.characterInfo[0].origin + info.characterInfo[info.characterCount - 1].xAdvance) * 0.5f;
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible) continue;
                var pts = info.meshInfo[ch.materialReferenceIndex].vertices;
                float x = (ch.origin + ch.xAdvance) * 0.5f, d = (x - mid) / 480f;
                var p = new Vector3(x, (ch.ascender + ch.descender) * 0.5f, 0f);
                var rot = Quaternion.Euler(0f, 0f, -15f * d);
                for (int j = ch.vertexIndex; j < ch.vertexIndex + 4; j++) pts[j] = p + rot * (pts[j] - p) + Vector3.up * (34f - 102f * d * d);
            }
        }

        public void SetLabel(string id, string value)
        {
            if (!_map.TryGetValue(id, out var it) || it.Text == null) return;
            Loc.Set(it.Text, value);
            if (_map.TryGetValue(id + "_ink", out var ink)) Loc.Set(ink.Text, value);
            if (_map.TryGetValue(id + "_edge", out var edge)) Loc.Set(edge.Text, value);
        }

        public void Show(int day, int amount)
        {
            Day = day; Amount = amount; _time = 0f; State = Phase.Closed;
            SetLabel("day", Loc.AutoF("{0}. Gün", day.ToString()));
            SetLabel("amount", "+" + amount);
            Draw();
        }

        public void Tap(string id)
        {
            if (State == Phase.Closed) { _time = 0f; State = Phase.Opening; }
            else if (State == Phase.Ready && id == "button")
            {
                State = Phase.Saving;
                bool ok = Claim == null || Claim();
                if (ok) { State = Phase.Done; _fade = 0f; }
                else State = Phase.Ready;
            }
        }

        private void Fit()
        {
            var host = (RectTransform)transform;
            var size = host.rect.size;
            if (size.x <= 0f || size.y <= 0f || !_stage) return;
            float s = Mathf.Min(size.x / 1080f, size.y / 2160f);
            if (Screen.width > 0 && Screen.height > 0)
            {
                var safe = Screen.safeArea;
                var k = new Vector2(size.x / Screen.width, size.y / Screen.height);
                _stage.anchoredPosition = Vector2.Scale(safe.center, k) - size * 0.5f;
                s = Mathf.Min(safe.width * k.x / 1080f, safe.height * k.y / 2160f);
            }
            _stage.localScale = new Vector3(s, s, 1f);
            if (_bg) _bg.sizeDelta = new Vector2(1080f, 2160f) * Mathf.Max(size.x / 1080f, size.y / 2160f) * 1.02f;
        }

        private void Update() { if (Application.isPlaying) Tick(Time.unscaledDeltaTime); }

        /// <summary>Yakalama oynatma dışında elle ilerletilir.</summary>
        public void Tick(float dt)
        {
            Fit();
            _clock += dt;
            if (State == Phase.Opening)
            {
                _time += dt;
                if (_time >= (_reduced ? 0.18f : 1.18f)) State = Phase.Ready;
            }
            Draw();
            if (_fade >= 0f)
            {
                _fade += dt;
                float k = Mathf.Clamp01(_fade / 0.25f);
                if (_root) _root.alpha = 1f - k;
                if (k >= 1f)
                {
                    _fade = -1f;
                    Closed?.Invoke();
                    gameObject.SetActive(false);
                    if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
                }
            }
        }

        private static float E(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        private void Draw()
        {
            float t = State == Phase.Closed ? 0f : State == Phase.Opening ? _time : 2f;
            float change = _reduced ? E(t, 0f, 0.18f) : E(t, 0.29f, 0.40f);
            foreach (var kv in _map)
            {
                string id = kv.Key; var v = kv.Value;
                if (id == "bg") continue;
                float alpha = v.Mode == "both" ? 1f : v.Mode == "open" ? change : 1f - change;
                float dx = 0f, dy = 0f, s = 1f, sy = 1f, angle = 0f;
                if (!_reduced)
                {
                    if (id == "lid" || id == "body" || id == "seam" || id == "base") dx = 7f * Mathf.Sin(t * 63f) * (1f - E(t, 0.1f, 0.23f));
                    if (id == "lid") { sy = 1f - 0.92f * E(t, 0.19f, 0.37f); dy = 40f * E(t, 0.19f, 0.37f); }
                    if (id == "base") alpha = E(t, 0.13f, 0.19f);
                    if (id == "inner") sy = 0.07f + 0.93f * E(t, 0.31f, 0.64f) + 0.04f * (E(t, 0.51f, 0.64f) - E(t, 0.64f, 0.74f));
                    if (id == "seam") alpha *= 0.84f + 0.16f * Mathf.Cos(_clock * 3f);
                    if (id == "day" || id == "day_bg" || id.StartsWith("title")) alpha = 1f - E(t, 0.05f, 0.25f);
                    if (id.StartsWith("congrats") || id == "claim_btn") alpha = E(t, 0.65f, 1f);
                    if (id == "gold" || id == "amount" || id == "currency")
                    {
                        float delay = id == "gold" ? 0.46f : id == "amount" ? 0.63f : 0.71f;
                        float p = E(t, delay, delay + 0.35f);
                        alpha = E(t, delay, delay + 0.14f);
                        dy = -(1f - p) * (id == "gold" ? 336f : 48f);
                        s = 0.38f + 0.62f * p + 0.10f * (E(t, delay, delay + 0.31f) - E(t, delay + 0.31f, delay + 0.45f));
                    }
                    if (id.StartsWith("conf"))
                    {
                        float p = E(t, 0.43f, 0.95f);
                        alpha = p; dx = -v.Home.x * (1f - p); dy = (-280f - v.Home.y) * (1f - p); s = 0.18f + 0.82f * p; angle = (1f - p) * 85f;
                    }
                    if (id.StartsWith("star")) s = 0.90f + 0.18f * Mathf.Sin(_clock * 4f + v.Home.x);
                    if (id == "button" || id.EndsWith("_btn")) s = 1f - 0.055f * (E(t, 0f, 0.065f) - E(t, 0.065f, 0.16f));
                }
                v.G.alpha = alpha;
                v.G.blocksRaycasts = alpha > 0.9f;
                v.R.anchoredPosition = v.Home + new Vector2(dx, dy);
                v.R.localScale = new Vector3(s, s * sy, 1f);
                v.R.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
        }
    }
}
