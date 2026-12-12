using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art W04 "Kurtarma barajı" (2026-12-12; ChatGPT StoneBurst_Modular_11_W04). Tema dam:
    /// taş kanal (W02 maskeli kanal kancaları; yalnız dikey parça), kaynakta cam hazne (gövde + kalan suya göre dolan
    /// su maskesi + ön cam parlaması) ve altında açık vana, 3×3 baraj kafesi (arka + HP'ye göre ön parmaklık), alt
    /// kemer çıkışı ve havuz. Görseller SwipeDraft/modular/W04 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string DmDir = "SwipeDraft/modular/W04/";

        private bool ModularDam => E != null && E.Level.Theme == "dam" && SwipeArt.TemporaryAllowed;

        private Image _dmWater;
        private int _dmCap;

        private Image DmImg(Transform parent, string name, string sprite, float cx, float cy, float w, float h)
        {
            var img = UiFactory.Image(name, parent, WiSprite(sprite), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            Place(img.rectTransform, cx, cy, w, h);
            return img;
        }

        /// <summary>Kafes 3×3: arka (işçinin arkası) + can oranına göre ön parmaklık.</summary>
        private void DmCage(RectTransform rt, int hp, int maxHp)
        {
            int idx = Mathf.Clamp(Mathf.CeilToInt(hp * 3f / Mathf.Max(1, maxHp)), 1, 3);
            foreach (var (n, sp, a) in new[] { ("CageBack", "cage/back", 0.55f), ("CageFront", "cage/front_hp" + idx, 1f) })
            {
                var img = UiFactory.Image(n, rt, WiSprite(sp), new Color(1f, 1f, 1f, a));
                img.raycastTarget = false; img.preserveAspect = true;
                UiFactory.Stretch(img.rectTransform, -_stoneSize * 0.04f, -_stoneSize * 0.04f, -_stoneSize * 0.04f, -_stoneSize * 0.04f);
            }
        }

        /// <summary>Kaynak: tahtanın üstünde cam hazne + altında açık vana; çıkış: kemer + havuz.</summary>
        private void DmMouth(Transform parent, Vector2 p, float cell, bool source)
        {
            if (source)
            {
                float y = p.y + cell * 1.35f;
                DmImg(parent, "Valve", "valve/open", p.x, p.y - cell * 0.05f, cell * 1.0f, cell * 1.0f);
                DmImg(parent, "TankBody", "tank/body", p.x, y, cell * 2.7f, cell * 2.7f);
                _dmWater = DmImg(parent, "TankWater", "tank/water_mask", p.x, y, cell * 2.7f, cell * 2.7f);
                _dmWater.type = Image.Type.Filled; _dmWater.fillMethod = Image.FillMethod.Vertical; _dmWater.fillOrigin = 0;
                _dmWater.color = new Color(0.25f, 0.72f, 1f, 0.85f);
                _dmWater.rectTransform.sizeDelta *= 0.8f;
                DmImg(parent, "TankGlass", "tank/glass_highlight", p.x, y, cell * 2.7f, cell * 2.7f);
                _dmCap = Mathf.Max(1, E.SourceCount > 0 ? E.SourceLeft(0) : 1);
                DmTick(0f);
                return;
            }
            DmImg(parent, "Pool", "arch/pool", p.x, p.y - cell * 1.2f, cell * 3.0f, cell * 1.0f);
            DmImg(parent, "Outlet", "arch/outlet", p.x, p.y - cell * 0.4f, cell * 2.0f, cell * 1.0f);
        }

        private void DmTick(float dt)
        {
            if (!ModularDam || !_dmWater || E.SourceCount == 0) return;
            float k = Mathf.Clamp01(E.SourceLeft(0) / (float)_dmCap);
            _dmWater.fillAmount = Mathf.MoveTowards(_dmWater.fillAmount, 0.08f + 0.92f * k, dt <= 0f ? 1f : dt * 0.8f);
        }
    }
}
