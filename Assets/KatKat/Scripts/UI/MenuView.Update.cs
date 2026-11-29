using System;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>"Yeni güncelleme var" penceresi (2026-11-29; denetim <see cref="KatKat.Game.AppUpdate"/>).</summary>
    public sealed partial class MenuView
    {
        private RectTransform _updateCard;

        public bool UpdatePromptShown => _updateCard != null;

        /// <summary>Başka pencere açık değil (güncelleme penceresi araya girmesin).</summary>
        public bool NoModalShown => !UpdatePromptShown && !DeleteConfirmShown && !NameEditorShown && !IsHeartsCardShown
            && !NotifyAskShown && !IsDailyShown && !RankReminderShown && !IsZpeShown && !IsTrialListShown && !LiveIntroShown;

        /// <summary>Başlık, açıklama, "Güncelle" (mağazayı açar) ve "Sonra".</summary>
        public void ShowUpdatePrompt(Action update)
        {
            CloseUpdatePrompt();
            if (_page == null) return;
            const float W = 860f, H = 620f;
            var card = U3Modal(_page, "UpdateCard", W, H, CloseUpdatePrompt, out var root);
            _updateCard = root;
            var title = U3Text("Title", card, Loc.T("update.title"), 52, true, Ui3.Ink);
            U3In(title.rectTransform, W, 90f, 52f, 680f, 80f);
            FitText(title, 32);
            var info = U3Text("Info", card, Loc.T("update.info"), 34, false, Ui3.InkSecondary);
            info.textWrappingMode = TMPro.TextWrappingModes.Normal;
            U3In(info.rectTransform, W, 60f, 150f, 740f, 170f);
            FitText(info, 22);
            Ui1.Button("Update", card, Loc.T("update.btn"), true, new Vector2(0.5f, 1f), new Vector2(0f, -(350f + 56f)), new Vector2(748f, 112f),
                () => { CloseUpdatePrompt(); update?.Invoke(); }, null, 42);
            Ui1.Button("Later", card, Loc.T("rank.remind.later"), false, new Vector2(0.5f, 1f), new Vector2(0f, -(480f + 50f)), new Vector2(748f, 100f), CloseUpdatePrompt, null, 38);
        }

        public void CloseUpdatePrompt()
        {
            if (_updateCard != null) UiFactory.Kill(_updateCard.gameObject);
            _updateCard = null;
        }
    }
}
