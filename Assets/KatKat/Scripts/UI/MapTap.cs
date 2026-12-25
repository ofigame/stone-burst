using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>Dokunma: yerel koordinat (pivot merkezli) ile geri çağırır.</summary>
    internal sealed class MapTap : MonoBehaviour, IPointerClickHandler
    {
        public Action<Vector2> Act;

        public void OnPointerClick(PointerEventData e)
        {
            var rt = (RectTransform)transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var lp);
            Act?.Invoke(lp);
        }
    }
}
