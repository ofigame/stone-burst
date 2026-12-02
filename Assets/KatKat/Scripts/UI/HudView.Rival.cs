using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-03 rakip yarışı testi (Test listesi 13): yıldız çubuğunda bölüm ortalaması işareti ve canlı sıralama şeridinin
    /// yerleşimi için bilgiler (<see cref="RivalStrip"/>).
    /// </summary>
    public sealed partial class HudView
    {
        private RectTransform _scoreMark;
        private Image _scoreMarkLine, _scoreMarkTag;
        private Text _scoreMarkText;
        private float _scoreMarkPop = 9f;
        private bool _scoreMarkReached;

        /// <summary>Çubukta görünen (yumuşak yükselen) puan.</summary>
        public float ScoreShown => _scoreShown;

        /// <summary>Güvenli alan üstünden tahtanın üstüne kadar ayrılan pay (referans px; ek pay hariç).</summary>
        public float TopReserveRef => TopReserve;

        /// <summary>Güç bandının ebeveyni (güvenli alan kökü).</summary>
        public RectTransform SafeRoot => _safe;

        /// <summary>Çubuğa ortalama işareti koyar (puan çubuk tavanını aşıyorsa uçta durur).</summary>
        public void SetScoreMarker(int value, string label)
        {
            ClearScoreMarker();
            if (_scoreTrack == null || value <= 0) return;
            float max = _thresholds != null && _thresholds.Length >= 2 && _thresholds[1] > 0 ? _thresholds[1] : 1000f;
            float w = _scoreTrack.sizeDelta.x, h = _scoreTrack.sizeDelta.y;
            float x = Mathf.Clamp(value / max, 0.04f, 0.985f) * w;
            _scoreMark = UiFactory.Rect("AvgMark", _scoreTrack);
            UiFactory.Place(_scoreMark, new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(12f, h + 22f));
            _scoreMarkLine = UiFactory.Image("Line", _scoreMark, UiArt.Box, Color.white, true);
            _scoreMarkLine.raycastTarget = false;
            UiFactory.Stretch(_scoreMarkLine.rectTransform, 3f, 3f, 0f, 0f);
            var sh = _scoreMarkLine.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.45f);
            sh.effectDistance = new Vector2(2f, -2f);
            // Üstte küçük etiket kapsülü (hamle kapsülü ile çubuk arasındaki boşlukta).
            _scoreMarkTag = Ui3.Surface("Tag", _scoreMark, 17f, Ui3.PurpleDark, 3f, Ui3.Brass);
            _scoreMarkTag.raycastTarget = false;
            UiFactory.Place(_scoreMarkTag.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 22f), new Vector2(118f, 38f));
            _scoreMarkText = UiFactory.Text("Text", _scoreMarkTag.transform, label, 22, Ui3.OnTeal);
            _scoreMarkText.raycastTarget = false;
            UiFactory.Stretch(_scoreMarkText.rectTransform, 6f, 6f, 0f, 2f);
            _scoreMarkText.enableAutoSizing = true; _scoreMarkText.fontSizeMax = 22; _scoreMarkText.fontSizeMin = 14;
            _scoreMarkReached = false;
            _scoreMarkPop = 9f;
        }

        /// <summary>Ortalama geçildi: işaret yeşile döner ve bir kez zıplar.</summary>
        public void ScoreMarkerReached(bool reached)
        {
            if (_scoreMark == null || _scoreMarkReached == reached) return;
            _scoreMarkReached = reached;
            _scoreMarkLine.color = reached ? new Color(0.55f, 1f, 0.7f) : Color.white;
            _scoreMarkTag.color = reached ? new Color(0.55f, 1.25f, 0.8f) : Color.white;
            if (reached) _scoreMarkPop = 0f;
        }

        public void ClearScoreMarker()
        {
            if (_scoreMark != null) UiFactory.Kill(_scoreMark.gameObject);
            _scoreMark = null;
        }

        private void TickScoreMarker(float dt)
        {
            if (_scoreMark == null || _scoreMarkPop > 1f) return;
            _scoreMarkPop += dt / 0.5f;
            float x = Mathf.Clamp01(_scoreMarkPop);
            _scoreMark.localScale = Vector3.one * (1f + 0.45f * Mathf.Sin(x * Mathf.PI));
        }
    }
}
