using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-08 (kullanıcı: "sonrasında buz ve kasa varsa onları temizlemek zorunlu olsun ama görev alanında bunlarda gösterilsinki
    /// oyuncu bilsin"): görev şeridinde renk görevlerinin sağında buzlu taş ve kasa kutusu; sayı tahtada kalanı gösterir, bitince onay.
    /// </summary>
    public sealed partial class HudView
    {
        private GoalChip _clearIce, _clearCrate;

        /// <summary>Kutular yerinde mi (görevler yeniden kurulunca yok olurlar; GameController yeniden ister).</summary>
        public bool DropClearChipsAlive => (_clearIce == null || _clearIce.Root != null) && (_clearCrate == null || _clearCrate.Root != null);

        /// <summary>Buz / kasa kutusu: sayı &lt; 0 ise kutu yok; 0 ise onaylı (tamam).</summary>
        public void DropClearGoals(int ice, int crate)
        {
            if (_dropGoals == null) return;
            _clearIce = ClearChip(_clearIce, ice, true);
            _clearCrate = ClearChip(_clearCrate, crate, false);
            LayoutDropGoalRow();
        }

        private GoalChip ClearChip(GoalChip c, int left, bool ice)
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
                c.Root.name = ice ? "DropGoalIce" : "DropGoalCrate";
                c.Root.anchorMin = c.Root.anchorMax = new Vector2(0.5f, 0.5f);
                c.Root.pivot = new Vector2(0.5f, 0.5f);
                var icon = c.Icon != null ? c.Icon.GetComponent<Image>() : null;
                if (ice)
                {
                    // 2026-12-08 (kullanıcı: "görev alanında buz görev taşı kullanıyorsun ama sadece buz olsun kalın bir buz"): taş yok, yalnız
                    // kalın buz bloğu.
                    var sp = KatKat.View.SpecialArt.Ice(false);
                    if (icon != null && sp != null)
                    {
                        icon.sprite = sp;
                        icon.color = Color.white;
                        icon.preserveAspect = true;
                    }
                }
                else if (icon != null)
                {
                    if (_wCrateSprite == null)
                    {
                        var tex = Resources.Load<Texture2D>("DropHud/Crate/CrateWood");
                        if (tex != null) _wCrateSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    }
                    if (_wCrateSprite != null) { icon.sprite = _wCrateSprite; icon.preserveAspect = true; }
                }
            }
            // Yeni buz / kasa gelirse (inen bloklar) toplam büyür; sayı hep kalanı gösterir.
            if (left > c.Goal.Amount) c.Goal.Amount = left;
            bool pulse = c.Shown != c.Goal.Amount - left;
            c.Set(c.Goal.Amount - left, pulse && c.Shown >= 0);
            return c;
        }

        /// <summary>Görev şeridindeki görünür kutuları (renk görevleri, sonra buz ve kasa) ortalı tek sıraya dizer.</summary>
        private void LayoutDropGoalRow()
        {
            var row = new List<RectTransform>();
            foreach (var c in _chips) if (c != null && c.Root != null && c.Root.gameObject.activeSelf) row.Add(c.Root);
            // 2026-12-08 (kullanıcı: "beyaz ve kırmızı taş görev alanında olursa kırmızı solda beyaz sağında olmalı").
            int red = -1, white = -1;
            foreach (var c in _chips)
            {
                var g = c?.Goal;
                int i = g != null ? row.IndexOf(c.Root) : -1;
                if (i < 0 || g.Type != GoalType.CollectColor) continue;
                if (g.Color == LayerColor.Coral) red = i;
                else if (g.Color == LayerColor.Yellow) white = i;
            }
            if (red >= 0 && white >= 0 && red > white) { var t = row[red]; row[red] = row[white]; row[white] = t; }
            if (_clearIce != null && _clearIce.Root != null) row.Add(_clearIce.Root);
            if (_clearCrate != null && _clearCrate.Root != null) row.Add(_clearCrate.Root);
            if (_dmmCrateChip != null && _dmmCrateChip.Root != null) row.Add(_dmmCrateChip.Root);
            if (_dmmFoodChip != null && _dmmFoodChip.Root != null) row.Add(_dmmFoodChip.Root);
            int n = row.Count;
            for (int i = 0; i < n; i++) row[i].anchoredPosition = new Vector2((i - (n - 1) * 0.5f) * (DropGoalSize + DropGoalGap), 0f);
        }
    }
}
