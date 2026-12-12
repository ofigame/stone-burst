using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art P01 "Portal ikizleri" (2026-12-12; ChatGPT StoneBurst_Modular_15_P01). Tema portal:
    /// giriş portalı camgöbeği, çıkış altın (halka + altında dönen girdap 4×100 ms ve 360°/1600 ms), aralarında enerji
    /// ışını (4×45 ms, iki merkez arasına döndürülüp boyca ölçeklenir), üst adaların ve alt alanın altında kaya kütleleri.
    /// Görseller SwipeDraft/modular/P01 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string PtDir = "SwipeDraft/modular/P01/";

        private bool ModularPortal => E != null && E.Level.Theme == "portal" && SwipeArt.TemporaryAllowed;

        private readonly List<(Image img, string kind)> _ptVortex = new List<(Image, string)>();
        private readonly List<Image> _ptBeams = new List<Image>();
        private float _ptT;

        private Image PtImg(Transform parent, string name, string sprite, float cx, float cy, float w, float h, bool aspect = true)
        {
            var img = UiFactory.Image(name, parent, WiSprite(sprite), Color.white);
            img.raycastTarget = false; img.preserveAspect = aspect;
            Place(img.rectTransform, cx, cy, w, h);
            return img;
        }

        /// <summary>Bir portal çifti: giriş hücresinin altında, çıkış hücresinin üstünde; aralarında ışın.</summary>
        private void PtPair(Transform parent, Vector2 entry, Vector2 exit, float cell)
        {
            float s = cell * 1.0f;
            var a = new Vector2(entry.x, entry.y - cell * 0.78f);
            var b = new Vector2(exit.x, exit.y + cell * 0.78f);
            var d = b - a;
            var beam = PtImg(parent, "PortalBeam", "portal/beam_0", (a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, cell * 0.5f, Mathf.Max(cell * 0.4f, d.magnitude), false);
            beam.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            beam.color = new Color(1f, 1f, 1f, 0.8f);
            _ptBeams.Add(beam);
            foreach (var (p, kind) in new[] { (a, "entry"), (b, "exit") })
            {
                _ptVortex.Add((PtImg(parent, "Vortex_" + kind, "portal/" + kind + "_vortex_0", p.x, p.y, s * 0.72f, s * 0.72f), kind));
                PtImg(parent, "Ring_" + kind, "portal/" + kind + "_ring", p.x, p.y, s, s);
            }
        }

        /// <summary>Ada kütleleri: üst adaların (alt satırı boşluğa bakan bloklar) ve alt alanın altında.</summary>
        private void BuildPortalIslands()
        {
            if (!ModularPortal) return;
            var L = Layout;
            float P = L.Cell + SwipeLayout.CellGap;
            var root = UiFactory.Rect("PortalIslands", _root);
            UiFactory.Stretch(root);
            root.SetSiblingIndex(Mathf.Min(2, _root.childCount - 1));
            bool On(int r, int c) => r >= 0 && r < E.Rows && c >= 0 && c < E.Cols && !E.IsVoid(r, c);
            // Altı boş olan satır parçaları (yan yana açık hücre dizileri) birer kütle alır.
            for (int r = 0; r < E.Rows; r++)
            {
                int c = 0;
                while (c < E.Cols)
                {
                    if (!On(r, c) || On(r + 1, c)) { c++; continue; }
                    int c0 = c;
                    while (c < E.Cols && On(r, c) && !On(r + 1, c)) c++;
                    int n = c - c0;
                    var (xa, ya) = L.CellCenter(c0, r);
                    var (xb, _) = L.CellCenter(c - 1, r);
                    string part = n >= 4 ? "island/lower" : "island/upper";
                    float w = n * P + P * 0.5f;
                    PtImg(root, "IslandRock", part, (xa + xb) * 0.5f, ya - P * 0.5f - w * 0.15f * 0.5f, w, w * 0.3f);
                }
            }
        }

        /// <summary>BuildEnv başında: portal görselleri yeniden kurulacak.</summary>
        private void PtReset() { _ptT = 0f; _ptVortex.Clear(); _ptBeams.Clear(); }

        private void PtTick(float dt)
        {
            if (!ModularPortal || _ptVortex.Count == 0) return;
            _ptT += dt;
            int f = Mathf.FloorToInt(_ptT / 0.1f) % 4;
            float rot = -360f * (_ptT / 1.6f % 1f);
            foreach (var (img, kind) in _ptVortex)
            {
                if (!img) continue;
                img.sprite = WiSprite("portal/" + kind + "_vortex_" + f);
                img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, kind == "entry" ? rot : -rot);
            }
            int bf = Mathf.FloorToInt(_ptT / 0.045f) % 4;
            foreach (var b in _ptBeams) if (b) b.sprite = WiSprite("portal/beam_" + bf);
        }
    }
}
