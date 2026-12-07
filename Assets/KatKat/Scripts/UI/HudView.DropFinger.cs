using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-08 hızlı indirme öğretimi (kullanıcı: "ilk bölümlerde parmağı kullanarak oyuncuya bloğu hızlı indirmeyi öğretmek amacıyla
    /// ekranın sağ tarafında tahta içerisinde boş bir alanda parmak çıksın ve aşağı kaydırma yapsın parmağın altındada aşağı ok olsun";
    /// "videolar için kullandığımız parmağı kullan"): reklam videolarındaki 3D el (Resources/DropHud/hand3d, docs/varliklar/gorseller/
    /// reklam/el-3d.png'den) parmak ucu verilen üst hücrede belirir, alt hücreye kayar ve söner; ucunun hemen altında aşağı ok.
    /// Her kare <see cref="DropFingerSet"/> ile beslenir; beslenmediği karede (panel, kazanç) kendiliğinden gizlenir.
    /// </summary>
    public sealed partial class HudView
    {
        private const float FingerCycle = 1.7f;
        private static readonly Vector2 FingerTip = new Vector2(0.351f, 0.85f); // dokudaki parmak ucu (TrailerPromo.Hand3DTip)

        private RectTransform _fingerRoot, _fingerHand, _fingerArrow;
        private Image _fingerHandImg, _fingerArrowImg;
        private Vector3 _fingerFrom, _fingerTo;
        private int _fingerFrame = -10;
        private float _fingerT;
        private bool _fingerFailed;

        /// <summary>Parmak gösterilsin mi; dünyada parmak ucunun başlangıç (üst) ve bitiş (alt) hücre merkezi.</summary>
        public void DropFingerSet(bool on, Vector3 fromWorld, Vector3 toWorld)
        {
            if (!on) { if (_fingerRoot != null) _fingerRoot.gameObject.SetActive(false); _fingerT = 0f; _fingerFrame = -10; return; }
            if (_fingerRoot == null && !BuildFinger()) return;
            _fingerFrom = fromWorld;
            _fingerTo = toWorld;
            _fingerFrame = Time.frameCount;
        }

        /// <summary>Testler: parmak görünüyor mu.</summary>
        public bool DropFingerVisible => _fingerRoot != null && _fingerRoot.gameObject.activeSelf;

        private bool BuildFinger()
        {
            if (_fingerFailed) return false;
            var tex = Resources.Load<Texture2D>("DropHud/hand3d");
            if (tex == null) { _fingerFailed = true; return false; }
            _fingerRoot = UiFactory.Rect("DropFinger", transform);
            _fingerRoot.anchorMin = _fingerRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _fingerRoot.sizeDelta = Vector2.zero;
            var arrowSp = RefArt("chevron") ?? DropArt("chevron2");
            _fingerArrowImg = UiFactory.Image("Arrow", _fingerRoot, arrowSp, Color.white);
            _fingerArrowImg.raycastTarget = false;
            _fingerArrow = _fingerArrowImg.rectTransform;
            _fingerArrow.anchorMin = _fingerArrow.anchorMax = new Vector2(0.5f, 0.5f);
            _fingerArrow.pivot = new Vector2(0.5f, 1f);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), FingerTip, 100f);
            _fingerHandImg = UiFactory.Image("Hand", _fingerRoot, sp, Color.white);
            _fingerHandImg.raycastTarget = false;
            _fingerHand = _fingerHandImg.rectTransform;
            _fingerHand.anchorMin = _fingerHand.anchorMax = new Vector2(0.5f, 0.5f);
            _fingerHand.pivot = FingerTip;
            _fingerRoot.SetAsLastSibling();
            return true;
        }

        private void TickDropFinger(float dt)
        {
            if (_fingerRoot == null) return;
            if (Time.frameCount - _fingerFrame > 1) { if (_fingerRoot.gameObject.activeSelf) _fingerRoot.gameObject.SetActive(false); _fingerT = 0f; return; }
            var cam = _canvas != null ? _canvas.worldCamera : null;
            if (cam == null) return;
            var root = (RectTransform)transform;
            var rr = root.rect;
            Vector2 Local(Vector3 w) { var v = cam.WorldToViewportPoint(w); return new Vector2(rr.xMin + v.x * rr.width, rr.yMin + v.y * rr.height); }
            Vector2 a = Local(_fingerFrom), b = Local(_fingerTo);
            float cell = Mathf.Max(20f, (a - b).magnitude / 3f);
            if (!_fingerRoot.gameObject.activeSelf) { _fingerRoot.gameObject.SetActive(true); _fingerRoot.SetAsLastSibling(); }
            _fingerRoot.localPosition = Vector3.zero;
            _fingerHand.sizeDelta = Vector2.one * cell * 1.9f;
            _fingerArrow.sizeDelta = new Vector2(66f, 60f) * (cell / 75f);

            // Döngü: belir (üstte bastırır), aşağı kay, alta varınca sön, kısa bekle.
            _fingerT = (_fingerT + dt) % FingerCycle;
            float t = _fingerT;
            float alpha, move, press;
            if (t < 0.25f) { alpha = t / 0.25f; move = 0f; press = t / 0.25f; }
            else if (t < 1.05f) { alpha = 1f; float u = (t - 0.25f) / 0.8f; move = u * u * (3f - 2f * u); press = 1f; }
            else if (t < 1.35f) { alpha = 1f - (t - 1.05f) / 0.3f; move = 1f; press = 1f - (t - 1.05f) / 0.3f; }
            else { alpha = 0f; move = 1f; press = 0f; }
            var tip = Vector2.Lerp(a, b, move);
            _fingerHand.localPosition = tip;
            _fingerHand.localScale = Vector3.one * (1f - 0.08f * press);
            _fingerHandImg.color = new Color(1f, 1f, 1f, alpha);
            // Ok elin hemen altında (bileğin altı), elle birlikte iner.
            _fingerArrow.localPosition = tip + new Vector2(cell * 0.3f, -cell * 1.7f);
            _fingerArrowImg.color = new Color(1f, 1f, 1f, alpha);
        }
    }
}
