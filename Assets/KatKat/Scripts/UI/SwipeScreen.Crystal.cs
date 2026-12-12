using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art C01 "Kristal yay" (2026-12-12; ChatGPT StoneBurst_Modular_13_C01). Tema crystalarc:
    /// C tahtanın iç boşluğunda (taşsız uzay) sabit nebula + 4 kare × 350 ms çapraz alfa parıltı, tahta çevresinde
    /// mor/camgöbeği/pembe kristal kümeleri. Roket ışık izi (beam/) motor olayına bağlanmadı (sonraki tur).
    /// Görseller SwipeDraft/modular/C01 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string CrDir = "SwipeDraft/modular/C01/";

        private bool ModularCrystal => E != null && E.Level.Theme == "crystalarc" && SwipeArt.TemporaryAllowed;

        private Image _crGlowA, _crGlowB;
        private float _crT;

        private Image CrImg(Transform parent, string name, string sprite, float cx, float cy, float w, float h, bool aspect = true)
        {
            var img = UiFactory.Image(name, parent, WiSprite(sprite), Color.white);
            img.raycastTarget = false; img.preserveAspect = aspect;
            Place(img.rectTransform, cx, cy, w, h);
            return img;
        }

        private void BuildCrystal()
        {
            _crT = 0f; _crGlowA = _crGlowB = null;
            if (!ModularCrystal) return;
            var L = Layout;
            float P = L.Cell + SwipeLayout.CellGap;
            // İç boşluk: tahta içinde, kenara açık en büyük boş dikdörtgen (satır/sütun aralığı maskeden).
            int r0 = -1, r1 = -1, c0 = E.Cols, c1 = -1;
            for (int r = 1; r < E.Rows - 1; r++)
            {
                int first = -1;
                for (int c = 0; c < E.Cols; c++) if (E.IsVoid(r, c) && c > 0 && !E.IsVoid(r, c - 1)) { first = c; break; }
                if (first < 0) continue;
                if (r0 < 0) r0 = r; r1 = r;
                c0 = Mathf.Min(c0, first); c1 = E.Cols - 1;
            }
            var back = UiFactory.Rect("Crystal", _root);
            UiFactory.Stretch(back);
            back.SetSiblingIndex(Mathf.Min(2, _root.childCount - 1)); // çerçevenin ve taşların altında
            if (r0 >= 0)
            {
                var (xa, ya) = L.CellCenter(c0, r0);
                var (xb, yb) = L.CellCenter(c1, r1);
                float cx = (xa + xb) * 0.5f + P * 0.25f, cy = (ya + yb) * 0.5f;
                float w = (xb - xa) + P * 1.9f, h = (ya - yb) + P * 1.5f;
                CrImg(back, "Nebula", "void/nebula", cx, cy, w, h, false);
                _crGlowA = CrImg(back, "GlowA", "void/glow_0", cx, cy, w, h, false);
                _crGlowB = CrImg(back, "GlowB", "void/glow_1", cx, cy, w, h, false);
                // Boşluğun içinde küçük kristaller (taş yok, çarpışma yok).
                CrImg(back, "VoidCrystal", "crystal/cyan_small", xb - P * 0.2f, yb + P * 0.1f, P * 0.9f, P * 0.9f);
            }
            var front = UiFactory.Rect("CrystalDecor", _root);
            UiFactory.Stretch(front);
            var g = L.Grid;
            CrImg(front, "CrystalTL", "crystal/purple_large", g.X - P * 0.15f, g.YMax + P * 0.25f, P * 1.5f, P * 1.5f);
            CrImg(front, "CrystalBR", "crystal/pink_large", g.XMax + P * 0.05f, g.Y - P * 0.35f, P * 1.4f, P * 1.4f);
            CrImg(front, "CrystalBL", "crystal/cyan_small", g.X - P * 0.1f, g.Y - P * 0.3f, P * 0.9f, P * 0.9f);
            CrImg(front, "CrystalTR", "crystal/cyan_small", g.XMax + P * 0.05f, g.YMax + P * 0.2f, P * 0.85f, P * 0.85f);
            CrTick(0f);
        }

        private void CrTick(float dt)
        {
            if (!ModularCrystal || !_crGlowA) return;
            _crT += dt;
            float f = _crT / 0.35f;
            int i = Mathf.FloorToInt(f) % 4;
            float k = f - Mathf.Floor(f);
            _crGlowA.sprite = WiSprite("void/glow_" + i);
            _crGlowB.sprite = WiSprite("void/glow_" + ((i + 1) % 4));
            _crGlowA.color = new Color(1f, 1f, 1f, 1f - k);
            _crGlowB.color = new Color(1f, 1f, 1f, k);
        }
    }
}
