using System;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-06 test bölümü kasa dizilimi seçimi (kullanıcı: "gerçek bölümleri oluştururken karar vereceğim. Şimdilik test bölümlerinde
    /// açılışta seçtir"): bölüm açılırken dizilim düğmeleri; seçilince kart kapanır ve bloklar inmeye başlar.
    /// </summary>
    public sealed partial class HudView
    {
        private RectTransform _crateCard;
        private Action<int> _cratePick;

        public bool CratePickerOpen => _crateCard != null;

        public void ShowCratePicker(string title, string[] options, Action<int> pick)
        {
            CloseCratePicker();
            const float W = 860f, Row = 104f;
            float h = 200f + options.Length * Row;
            var card = MenuView.U3Modal((RectTransform)transform, "CratePicker", W, h, null, out var root);
            root.SetAsLastSibling();
            _crateCard = root;
            _cratePick = pick;
            var t = UiFactory.Text("Title", card, title, 54, Ui3.Ink);
            t.raycastTarget = false;
            MenuView.U3In(t.rectTransform, W, 56f, 40f, 748f, 84f);
            t.enableAutoSizing = true; t.fontSizeMax = 54; t.fontSizeMin = 28;
            for (int i = 0; i < options.Length; i++)
            {
                int k = i;
                Ui1.Button("Opt" + i, card, options[i], i == 0, new Vector2(0.5f, 1f), new Vector2(0f, -(150f + i * Row + Row * 0.45f)), new Vector2(700f, Row - 18f),
                    () => { var p = _cratePick; CloseCratePicker(); p?.Invoke(k); }, null, 36);
            }
        }

        public void CloseCratePicker()
        {
            if (_crateCard != null) UiFactory.Kill(_crateCard.gameObject);
            _crateCard = null;
            _cratePick = null;
        }
    }
}
