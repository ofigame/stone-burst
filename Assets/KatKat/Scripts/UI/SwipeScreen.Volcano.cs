using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art L01 "Volkan" (2026-12-12; ChatGPT StoneBurst_Modular_14_L01). Tema volcano:
    /// iç boşlukta dişli düzeneği (gövde + 1600 ms/tur dönen çark), lav şelalesi 4×90 ms, lav gölü 4×150 ms; taş su
    /// kanalı (W02 maskeli kanal kancaları), kaynakta vana, çıkışta ağız + buhar; lav taşı ('K', ahşap 2 can) sağlam/
    /// çatlak; 1×2 kafes ön parmaklık hp2/hp1 (paketin arka parçası yeşil geldi: yerine koyu yarı saydam zemin).
    /// Görseller SwipeDraft/modular/L01 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string LvDir = "SwipeDraft/modular/L01/";

        private bool ModularVolcano => E != null && E.Level.Theme == "volcano" && SwipeArt.TemporaryAllowed;

        private readonly HashSet<int> _lvStones = new HashSet<int>();
        private Image _lvFall, _lvPool, _lvSteam;
        private RectTransform _lvWheel;
        private float _lvT;

        private Image LvImg(Transform parent, string name, string sprite, float cx, float cy, float w, float h, bool aspect = true)
        {
            var img = UiFactory.Image(name, parent, WiSprite(sprite), Color.white);
            img.raycastTarget = false; img.preserveAspect = aspect;
            Place(img.rectTransform, cx, cy, w, h);
            return img;
        }

        /// <summary>Lav taşı: 2 canlı ahşap ('K'); ilk görüldüğü kimlik hatırlanır, canı 1'e inince çatlak.</summary>
        private bool LvStone(RectTransform rt, SwCell cell)
        {
            if (cell.Hp >= 2) _lvStones.Add(cell.Id);
            if (!_lvStones.Contains(cell.Id)) return false;
            var img = UiFactory.Image("LavaStone", rt, WiSprite(cell.Hp >= 2 ? "lavastone/intact" : "lavastone/cracked"), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            float e = _stoneSize * 0.05f;
            UiFactory.Stretch(img.rectTransform, -e, -e, -e, -e);
            return true;
        }

        private void LvCage(RectTransform rt, int hp, int max)
        {
            // CAGES17: boyalı bazalt arka + kızgın çatlaklı ön, dikey ve yatay ayrı set.
            string d = CageOrient(rt);
            if (d != null && WiSprite(d + "back") != null)
            {
                foreach (var (n, sp) in new[] { ("CageBack", d + "back"), ("CageFront", d + (hp >= max ? "front_hp2" : "front_hp1")) })
                {
                    var im = UiFactory.Image(n, rt, WiSprite(sp), Color.white);
                    im.raycastTarget = false; im.preserveAspect = false;
                    float m = _stoneSize * 0.04f;
                    UiFactory.Stretch(im.rectTransform, -m, -m, -m, -m);
                }
                return;
            }
            var bg = UiFactory.Image("CageBg", rt, null, new Color(0.08f, 0.05f, 0.05f, 0.55f));
            bg.raycastTarget = false;
            float i = _stoneSize * 0.06f;
            UiFactory.Stretch(bg.rectTransform, i, i, i, i);
            var f = UiFactory.Image("CageFront", rt, WiSprite(hp >= max ? "cage/front_hp2" : "cage/front_hp1"), Color.white);
            f.raycastTarget = false; f.preserveAspect = false;
            float e = _stoneSize * 0.04f;
            var sz = rt.sizeDelta;
            if (sz.x > sz.y * 1.2f)
            {
                // Yatay 1×2: dikey görsel 90° döndürülür, boyutlar yer değiştirir.
                f.rectTransform.anchorMin = f.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                f.rectTransform.sizeDelta = new Vector2(sz.y + 2f * e, sz.x + 2f * e);
                f.rectTransform.anchoredPosition = Vector2.zero;
                f.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                return;
            }
            UiFactory.Stretch(f.rectTransform, -e, -e, -e, -e);
        }

        private void LvMouth(Transform parent, Vector2 p, float cell, bool source)
        {
            if (source)
            {
                LvImg(parent, "Valve", "valve/open", p.x, p.y + cell * 0.15f, cell * 1.0f, cell * 1.0f);
                return;
            }
            LvImg(parent, "Outlet", "outlet/mouth", p.x, p.y - cell * 0.35f, cell * 2.0f, cell * 1.0f);
            _lvSteam = LvImg(parent, "Steam", "outlet/steam", p.x, p.y - cell * 0.1f, cell * 0.9f, cell * 0.9f);
        }

        /// <summary>İç boşluk sahnesi: iki yanı da tahta olan boş hücrelerin dikdörtgeni.</summary>
        private void BuildVolcano()
        {
            _lvT = 0f; _lvFall = _lvPool = _lvSteam = null; _lvWheel = null;
            if (!ModularVolcano) return;
            int r0 = -1, r1 = -1, c0 = E.Cols, c1 = -1;
            for (int r = 0; r < E.Rows; r++)
                for (int c = 1; c < E.Cols - 1; c++)
                {
                    if (!E.IsVoid(r, c)) continue;
                    bool left = false, right = false;
                    for (int k = c - 1; k >= 0; k--) if (!E.IsVoid(r, k)) { left = true; break; }
                    for (int k = c + 1; k < E.Cols; k++) if (!E.IsVoid(r, k)) { right = true; break; }
                    if (!left || !right) continue;
                    if (r0 < 0) r0 = r; r1 = r; c0 = Mathf.Min(c0, c); c1 = Mathf.Max(c1, c);
                }
            if (r0 < 0) return;
            var L = Layout;
            float P = L.Cell + SwipeLayout.CellGap;
            var (xa, ya) = L.CellCenter(c0, r0);
            var (xb, yb) = L.CellCenter(c1, r1);
            float cx = (xa + xb) * 0.5f, top = ya + P * 0.5f, bottom = yb - P * 0.5f;
            float w = xb - xa + P;
            var back = UiFactory.Rect("Volcano", _root);
            UiFactory.Stretch(back);
            back.SetSiblingIndex(Mathf.Min(2, _root.childCount - 1)); // çerçeve ve taşların altında
            float bodyH = P * 1.6f;
            _lvPool = LvImg(back, "LavaPool", "lava/pool_0", cx, bottom + P * 0.55f, w * 1.05f, P * 1.3f);
            _lvFall = LvImg(back, "LavaFall", "lava/fall_0", cx, (top - bodyH * 0.6f + bottom + P * 0.6f) * 0.5f, P * 1.3f, (top - bottom) - bodyH * 0.5f, false);
            LvImg(back, "GearBody", "lava/body", cx, top - bodyH * 0.45f, w * 0.95f, bodyH);
            var wheel = LvImg(back, "GearWheel", "lava/wheel", cx, top - bodyH * 0.55f, P * 1.1f, P * 1.1f);
            _lvWheel = wheel.rectTransform;
            LvTick(0f);
        }

        private void LvTick(float dt)
        {
            if (!ModularVolcano || !_lvFall) return;
            _lvT += dt;
            _lvFall.sprite = WiSprite("lava/fall_" + (Mathf.FloorToInt(_lvT / 0.09f) % 4));
            if (_lvPool) _lvPool.sprite = WiSprite("lava/pool_" + (Mathf.FloorToInt(_lvT / 0.15f) % 4));
            if (_lvWheel) _lvWheel.localRotation = Quaternion.Euler(0f, 0f, -360f * (_lvT / 1.6f % 1f));
            if (_lvSteam) _lvSteam.color = new Color(1f, 1f, 1f, 0.35f + 0.3f * Mathf.Sin(_lvT * 3f));
        }
    }
}
