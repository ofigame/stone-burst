using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Zafer penceresinin sol kartı (ChatGPT P04, 2026-12-31): kazanılan 1–3 yıldız, haritada sıradaki yapı ve bedeli; bölüm eşiği
    /// gelmediyse "N bölüm kaldı", hepsi kuruluysa kupa ve bölüm. Ölçüler 1080 birim. Yalnız gösterir; kayıt çoktan yapılmıştır.
    /// </summary>
    public sealed class RescueWin
    {
        private const float Start = 1.0f; // ödül kartı göründükten sonra
        public readonly RectTransform Root;
        private readonly RawImage[] _stars = new RawImage[3];
        private readonly int _won;
        private readonly bool _still;
        private float _t;

        /// <param name="piece">Sıradaki proje (MapArt.Projects dizini); -1: hepsi kurulu.</param>
        /// <param name="level">En son geçilmiş bölüm.</param>
        public RescueWin(RectTransform card, Vector2 at, int won, int piece, int level, bool still)
        {
            _won = won; _still = still;
            var pr = piece < 0 ? null : MapArt.Projects[piece];
            Root = UiFactory.Rect("RescueWin", card);
            Root.anchorMin = Root.anchorMax = new Vector2(0f, 1f);
            Root.pivot = new Vector2(0.5f, 0.5f);
            Root.sizeDelta = new Vector2(234f, 264f);
            Root.anchoredPosition = at;
            var bg = UiFactory.Rect("Panel", Root).gameObject.AddComponent<Image>();
            bg.sprite = RescueArt.Sliced("UI/progress", new Vector4(52, 52, 52, 52)); bg.type = Image.Type.Sliced; bg.raycastTarget = false;
            UiFactory.Stretch(bg.rectTransform);
            for (int k = 0; k < 3; k++) _stars[k] = Img("Star" + (k + 1), Resources.Load<Texture2D>(RescueArt.Dir + "UI/prize"), 27f + 61f * k, 13f, 57f, 55f);
            Fit("Piece", pr == null ? Resources.Load<Texture2D>(RescueArt.Dir + "Rank/kupa") : MapArt.Tex(MapArt.Icon(piece)), 32f, 70f, 170f, 112f, pr == null ? 0f : pr.w / pr.h);
            bool cost = pr != null && level >= pr.level;
            int left = pr == null ? 0 : pr.level - level;
            // 2027-01-01: "7/13" yerine yapıya kalan bölüm.
            string text = pr == null ? level.ToString() : cost ? pr.gold.ToString() : left == 1 ? Loc.Auto("1 bölüm kaldı") : Loc.AutoF("{0} bölüm kaldı", left);
            Texture2D icon = pr == null ? null : cost ? Resources.Load<Texture2D>("Tape/Okyanus/daily/kulce") : null;
            var count = UiFactory.Text("Count", Root, "", 42, new Color32(0xFF, 0xF7, 0xE4, 0xFF));
            count.enableAutoSizing = true; count.fontSizeMax = 44f; count.fontSizeMin = 15f; count.textWrappingMode = TextWrappingModes.NoWrap;
            Place(count.rectTransform, icon ? 104f : 25f, 190f, icon ? 112f : 184f, 60f);
            Loc.Set(count, text);
            if (icon) Fit("Icon", icon, 22f, 192f, 80f, 54f);
            Tick(0f);
        }

        private RawImage Img(string id, Texture2D t, float x, float y, float w, float h)
        {
            var r = UiFactory.Rect(id, Root).gameObject.AddComponent<RawImage>();
            r.texture = t; r.raycastTarget = false;
            Place(r.rectTransform, x, y, w, h);
            return r;
        }

        /// <summary>Kutuya oranını koruyarak sığdırır; harita çizimlerinin dokusu içe aktarmada esnetildiği için oranı veriden gelir.</summary>
        private void Fit(string id, Texture2D t, float x, float y, float w, float h, float ratio = 0f)
        {
            if (!t) { Debug.LogError("[KatKat] Zafer kartı görseli yok: " + id); return; }
            if (ratio <= 0f) ratio = (float)t.width / t.height;
            float a = Mathf.Min(w, h * ratio), b = a / ratio;
            Img(id, t, x + (w - a) / 2f, y + (h - b) / 2f, a, b);
        }

        private static void Place(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(w, h); r.anchoredPosition = new Vector2(x + w / 2f, -y - h / 2f);
        }

        public void Tick(float dt)
        {
            _t += dt;
            float t = _still ? 99f : _t - Start;
            for (int k = 0; k < 3; k++)
            {
                float q = Mathf.Clamp01((t - (0.18f + 0.14f * k)) / 0.22f);
                bool on = k < _won && q > 0f;
                _stars[k].color = new Color(1f, 1f, 1f, on ? 1f : 0.25f);
                _stars[k].rectTransform.localScale = Vector3.one * (on ? 1f + 0.35f * Mathf.Sin(q * Mathf.PI) : 1f);
            }
        }
    }
}
