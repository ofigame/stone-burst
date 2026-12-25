using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace KatKat.UI
{
    // 2026-12-25: Cam Atlas kaldırılınca bant ekranının kullandığı dokunma sınıfları buraya taşındı.
    internal static class GlassExt
    {
        public static T Let<T>(this T o, Action<T> f) { f(o); return o; }
    }

    /// <summary>Basma/sürükleme olaylarını sahneye iletir.</summary>
    public sealed class GlassPointer : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public Action<PointerEventData> Down, Drag, Up;
        public void OnPointerDown(PointerEventData e) => Down?.Invoke(e);
        public void OnDrag(PointerEventData e) => Drag?.Invoke(e);
        public void OnPointerUp(PointerEventData e) => Up?.Invoke(e);
    }

    /// <summary>Tasarım F4 ortak basış: 0.955 ve 4 birim aşağı (65 ms O), bırakınca 130 ms P yayı.</summary>
    public sealed class GlassPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
    {
        public RectTransform Target;
        public Action Click;
        private bool _down;
        private float _t, _from = 1f, _k = 1f;
        private Vector2 _base;
        private bool _hasBase;

        public void OnPointerDown(PointerEventData e) { Set(true); }
        public void OnPointerUp(PointerEventData e) { Set(false); }
        public void OnPointerExit(PointerEventData e) { if (_down) Set(false); }
        public void OnPointerClick(PointerEventData e) { Click?.Invoke(); }

        private void Set(bool down)
        {
            if (!_hasBase && Target) { _base = Target.anchoredPosition; _hasBase = true; }
            _down = down; _t = 0f; _from = _k;
        }

        private void Update()
        {
            if (!Target || !_hasBase) return;
            _t += Time.unscaledDeltaTime;
            float d = _down ? 0.065f : 0.13f;
            float e = _down ? GlassArt.EO(_t / d) : GlassArt.EP(_t / d);
            float target = _down ? 0f : 1f;
            _k = Mathf.LerpUnclamped(_from, target, e);
            float s = Mathf.LerpUnclamped(0.955f, 1f, _k);
            Target.localScale = new Vector3(s, s, 1f);
            Target.anchoredPosition = _base + new Vector2(0f, -4f * (1f - _k));
        }
    }
}
