using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>2026-12-13 Drop, Match &amp; Move prototipi: görev şeridinde görev kasası ve mama kutuları (mama simgesi mevcut yılanınki).</summary>
    public sealed partial class HudView
    {
        private GoalChip _dmmCrateChip, _dmmFoodChip;

        /// <summary>Görev kasası ve mama kutuları: sayı &lt; 0 ise kutu yok; 0 ise onaylı.</summary>
        public void DropDmmGoals(int crateLeft, int foodLeft)
        {
            if (_dropGoals == null) return;
            _dmmCrateChip = DmmChip(_dmmCrateChip, crateLeft, "DropGoalTaskCrate", PArt("taskcrate"));
            _dmmFoodChip = DmmChip(_dmmFoodChip, foodLeft, "DropGoalFood", FoodSprite());
            LayoutDropGoalRow();
        }

        private GoalChip DmmChip(GoalChip c, int left, string name, Sprite sp)
        {
            if (c != null && c.Root == null) c = null;
            if (left < 0)
            {
                if (c != null) UiFactory.Kill(c.Root.gameObject);
                return null;
            }
            if (c == null)
            {
                var g = new GoalState { Type = GoalType.CollectColor, Color = LayerColor.Blue, Amount = Mathf.Max(1, left), Progress = 0 };
                c = GoalChip.CreateDrop(_dropGoals, g, DropGoalSize);
                c.Root.name = name;
                c.Root.anchorMin = c.Root.anchorMax = new Vector2(0.5f, 0.5f);
                c.Root.pivot = new Vector2(0.5f, 0.5f);
                var icon = c.Icon != null ? c.Icon.GetComponent<Image>() : null;
                if (icon != null && sp != null) { icon.sprite = sp; icon.color = Color.white; icon.preserveAspect = true; }
            }
            if (left > c.Goal.Amount) c.Goal.Amount = left;
            int done = c.Goal.Amount - left;
            if (c.Shown != done) c.Set(done, c.Shown >= 0);
            return c;
        }
    }
}
