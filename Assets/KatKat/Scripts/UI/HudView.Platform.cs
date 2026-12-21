using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Platform prototipi (P01 Böcek Sürüsü) bulmaca ekranı, ChatGPT maketi docs/varliklar/platform/kaynak/bulmaca_ekran_v1.png
    /// (830 × 1896): büyük turkuaz panel ve alttaki boş kutular yok. Üstte yarı saydam ince bilgi şeridi (duraklat, bölüm, iki görev,
    /// hamle), altında ekranın üst ~%40'ında platform sahnesi, sahnenin çimeninde silah ilerleme çubuğu, altta tahta ve en altta üç
    /// güçlendirici. Yalnız Test listesindeki platform bölümünde açılır; ana oyunun Crystal Satin ekranı değişmez.
    /// </summary>
    public sealed partial class HudView
    {
        /// <summary>Platform düzeni açık mı (tahta kurulmadan önce denetleyici söyler; 3D tahtanın alt payı buna göre).</summary>
        public static bool PlatformLayoutOn;
        /// <summary>Tahtanın altında güçlendirici sırası payı (tuval birimi; maket: tahta altı y 1640 → ekran altına 256 px).</summary>
        private const float PlatBottomReserve = 196f;
        /// <summary>Güçlendirici sırasının merkezi ekran altından (maket y 1760).</summary>
        private const float PlatBoosterY = 98f;
        /// <summary>Güçlendirici düğmelerinin ölçeği (kullanıcı: "Alttaki güçlendiricilerin alanını daraltabiliriz").</summary>
        private const float PlatBoosterScale = 0.72f;
        /// <summary>Üst bilgi şeridi boyu (maket y 0–135).</summary>
        private const float PlatTopH = 170f;
        private const float Mk = 1080f / 830f; // maket pikseli → tuval birimi

        private Image _platTop, _platGun;
        private RectTransform _platGoalsLabel, _platDivider;
        private bool _platApplied;

        /// <summary>Platform sahnesi bulmaca kipinde bu kökün hemen altında (bilgi şeridi ve ilerleme çubuğu sahnenin üstünde).</summary>
        public RectTransform PlatformHead => _dropHead;

        /// <summary>Düzeni uygular ya da Crystal Satin düzenine döner.</summary>
        public void PlatformLayout(bool on)
        {
            if (!Satin.On || _dropHead == null) return;
            if (!on && !_platApplied) return;
            _platApplied = on;
            if (_platGoalsLabel == null) _platGoalsLabel = _dropHead.Find("SatGoalsLabel") as RectTransform;
            if (_platDivider == null) _platDivider = _dropHead.Find("SatDivider") as RectTransform;
            if (_satPanelBg != null) _satPanelBg.gameObject.SetActive(!on);
            if (_platGoalsLabel != null) _platGoalsLabel.gameObject.SetActive(!on);
            if (_satStripImg != null) _satStripImg.gameObject.SetActive(!on);
            if (_satBottom != null) _satBottom.gameObject.SetActive(!on && _dropOn);
            if (_trayRoot != null && on) _trayRoot.gameObject.SetActive(false);

            if (!on)
            {
                if (_platTop != null) _platTop.gameObject.SetActive(false);
                if (_platGun != null) _platGun.gameObject.SetActive(false);
                if (_satMovesBox != null) _satMovesBox.sizeDelta = new Vector2(130f, 70f) * Satin.K;
                if (_satMoves != null) { _satMoves.rectTransform.offsetMin = new Vector2(30f, 8f); _satMoves.rectTransform.offsetMax = new Vector2(-30f, -4f); }
                if (_dropBarImg != null) _dropBarImg.rectTransform.localScale = Vector3.one;
                SatApply();
                return;
            }

            // Bilgi şeridi: koyu turkuaz, yarı saydam; çentik payı için yukarı taşar.
            if (_platTop == null)
            {
                _platTop = UiFactory.Image("PlatTop", _dropHead, null, new Color(0.02f, 0.20f, 0.26f, 0.62f));
                _platTop.raycastTarget = false;
                var r = _platTop.rectTransform;
                r.anchorMin = new Vector2(0f, 1f); r.anchorMax = new Vector2(1f, 1f); r.pivot = new Vector2(0.5f, 0f);
                r.offsetMin = new Vector2(-8f, -PlatTopH); r.offsetMax = new Vector2(8f, 200f - PlatTopH);
                r.SetAsFirstSibling();
                var line = UiFactory.Image("Line", r, null, new Color(0.55f, 0.95f, 0.95f, 0.35f));
                line.raycastTarget = false;
                var lr = line.rectTransform;
                lr.anchorMin = new Vector2(0f, 0f); lr.anchorMax = new Vector2(1f, 0f); lr.pivot = new Vector2(0.5f, 0f);
                lr.offsetMin = Vector2.zero; lr.offsetMax = new Vector2(0f, 3f);
            }
            _platTop.gameObject.SetActive(true);

            // Maket merkezleri (x, y): duraklat (62, 68), bölüm (228, 68), görevler (410 ve 530, 68), ayraç (612), hamle (730, 68).
            float y = -68f * Mk;
            if (_dropPauseImg != null) _dropPauseImg.rectTransform.anchoredPosition = new Vector2(62f * Mk, y);
            if (_dropCounterImg != null)
            {
                _dropCounterImg.rectTransform.anchoredPosition = new Vector2((228f - 415f) * Mk, y + 4f);
                _dropCounterImg.rectTransform.localScale = Vector3.one * 0.82f;
            }
            if (_dropGoals != null)
            {
                _dropGoals.anchoredPosition = new Vector2((470f - 415f) * Mk, y);
                _dropGoals.localScale = Vector3.one * 0.95f;
            }
            if (_platDivider != null)
            {
                _platDivider.anchoredPosition = new Vector2((612f - 415f) * Mk, y);
                _platDivider.sizeDelta = new Vector2(_platDivider.sizeDelta.x, 96f * Mk);
            }
            if (_satMovesBox != null)
            {
                _satMovesBox.anchoredPosition = new Vector2((730f - 415f) * Mk, y);
                _satMovesBox.sizeDelta = new Vector2(160f, 100f) * Mk;
                _satMovesBox.localScale = Vector3.one;
                if (_satMoves != null) { _satMoves.rectTransform.offsetMin = new Vector2(34f, 4f); _satMoves.rectTransform.offsetMax = new Vector2(-34f, -52f); }
            }
            if (_satMovesLabel != null)
            {
                _satMovesLabel.anchoredPosition = new Vector2((730f - 415f) * Mk, y + 21f * Mk);
                _satMovesLabel.localScale = Vector3.one * 0.78f;
                _satMovesLabel.SetAsLastSibling();
            }
            LayoutSatinBoosters();
        }

        /// <summary>
        /// Silah ilerleme çubuğu sahnenin çimeninde: merkezi tahtanın üst kenarının <paramref name="lift"/> birim üstünde (HUD kökü
        /// yerel y'si verilir). Çubuğun dolgu ucunda küçük silah simgesi.
        /// </summary>
        public void PlatformBarAt(float boardTopRootY, float lift = 92f)
        {
            if (!_platApplied || _dropBarImg == null) return;
            var root = (RectTransform)transform;
            var w = root.TransformPoint(new Vector3(0f, boardTopRootY + lift, 0f));
            float ly = _dropHead.InverseTransformPoint(w).y;
            var br = _dropBarImg.rectTransform;
            br.anchoredPosition = new Vector2(0f, ly);
            br.localScale = Vector3.one * (640f * Mk / Mathf.Max(1f, br.sizeDelta.x));
            if (_platGun == null && _dropFillTrack != null)
            {
                var tex = Resources.Load<Texture2D>("Platform/P01/gun_base");
                if (tex != null)
                {
                    var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    _platGun = UiFactory.Image("PlatGun", _dropFillTrack, sp, Color.white);
                    _platGun.raycastTarget = false;
                    _platGun.preserveAspect = true;
                    var gr = _platGun.rectTransform;
                    gr.anchorMin = gr.anchorMax = new Vector2(0f, 0.5f);
                    gr.pivot = new Vector2(0.5f, 0.42f);
                    float gh = _dropFillTrack.rect.height > 1f ? _dropFillTrack.rect.height * 1.9f : 64f;
                    gr.sizeDelta = new Vector2(gh * tex.width / tex.height, gh);
                }
            }
            if (_platGun != null) { _platGun.gameObject.SetActive(true); SizeDropFill(); }
        }

        /// <summary>Silah simgesi dolgu ucunda (SizeDropFill çağırır).</summary>
        private void PlatformGunAt(float x)
        {
            if (_platGun == null || !_platApplied) return;
            _platGun.rectTransform.anchoredPosition = new Vector2(x, 2f);
        }
    }
}
