using System;
using System.IO;
using KatKat.Core;
using KatKat.Game;
using KatKat.UI;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// App Store ekran görüntüleri (2026-11-29; kullanıcı: Play görselleri yerine "Gerçek ekran görüntüsü al"): oyunun kendisinden,
    /// İngilizce, iPhone 6,9" (1320×2868, çentik payı) ve iPad 13" (2064×2752). Harita, çakıl (120), su kovası (123), torba (15),
    /// Altın Rulo / roket anı. Çıktı Logs/captures/appstore/. Canlı kayda yazılmaz.
    /// </summary>
    public static class CaptureAppStore
    {
        private static readonly (string tag, int w, int h, Rect? safe)[] Sizes =
        {
            ("iphone69", 1320, 2868, new Rect(0f, 102f / 2868f, 1f, (2868f - 177f - 102f) / 2868f)),
            ("ipad13", 2064, 2752, null),
        };

        public static void Run()
        {
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, "appstore"));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var keep = Loc.Code;
            Loc.Set("en", false);
            GameController.ToursOverride = false;
            try
            {
                foreach (var s in Sizes)
                {
                    Shot($"appstore/{s.tag}_1_harita.png", s, gc => { Progress(gc, 118); gc.ShowLevels(); });
                    Shot($"appstore/{s.tag}_2_cakil.png", s, gc => { Progress(gc, 119); Level(gc, 119, 3); });
                    Shot($"appstore/{s.tag}_3_su.png", s, gc => { Progress(gc, 122); Level(gc, 122, 2); });
                    Shot($"appstore/{s.tag}_4_torba.png", s, gc => { Progress(gc, 14); Level(gc, 14, 3); });
                    Shot($"appstore/{s.tag}_5_rulo.png", s, gc => { Progress(gc, 37); Fire(gc, SpecialKind.Rainbow, 650); });
                    Shot($"appstore/{s.tag}_6_roket.png", s, gc => { Progress(gc, 37); Fire(gc, SpecialKind.RocketRow2, 480); });
                }
            }
            finally
            {
                GameController.ToursOverride = null;
                Loc.Set(keep, false);
            }
        }

        private static void Progress(GameController gc, int completed)
        {
            // Mağaza derlemesinde olmayan girişler (Test Bölümleri, konsept) görünmesin. Canlı maç kalır (kullanıcı 2026-11-29:
            // "alt menüde ortada günlük bulmaca iconu var o eskisiydi" / "yenisinde canlı maç var").
            gc.Menu.PilotPressed = null; gc.Menu.ConceptPressed = null;
            for (int i = 0; i < completed; i++) gc.SaveService.MarkCompleted(gc.Catalog.IdAt(i), i, gc.Catalog.Count);
            for (int lv = 1; lv <= completed + 1; lv++) KatKat.Meta.Wallet.GrantTrials(gc.SaveService.Data.meta, lv);
        }

        /// <summary>Bölümü açar ve kayıtlı çözümün ilk <paramref name="steps"/> adımını oynar (oyun ortasından bir an).</summary>
        private static void Level(GameController gc, int index, int steps)
        {
            gc.StartLevel(index);
            gc.Hud.HideRuleCard(false);
            gc.Hud.HideToast();
            Advance(gc, 800);
            var sol = gc.CurrentLevel.Solution;
            for (int k = 0; k < steps && k < sol.Count; k++)
            {
                gc.PlayStep(sol[k]);
                Advance(gc, 2200);
            }
            gc.Hud.HideToast();
            Advance(gc, 400);
        }

        private static void Fire(GameController gc, SpecialKind kind, int ms)
        {
            gc.StartLevel(37);
            gc.Hud.HideRuleCard(false);
            gc.Hud.HideToast();
            var st = gc.Session.State;
            st.Tray.Clear();
            st.Tray.Add(kind);
            gc.Hud.SetTrayVisible(true);
            gc.Hud.SetTray(st.Tray, -1);
            var b = st.Board;
            int cx = b.Width / 2, cy = b.Height / 2;
            for (int r = 0; r < Math.Max(b.Width, b.Height) && !(b[cx, cy].Active && b[cx, cy].Layers.Count > 0); r++)
            {
                cx = (cx + 1) % b.Width;
                if (cx == 0) cy = (cy + 1) % b.Height;
            }
            gc.PlayStep(new KatKat.Levels.StepData { Type = "use", Row = 0, X = cx, Y = cy });
            Advance(gc, ms);
        }

        private static void Advance(GameController gc, int ms)
        {
            for (int k = 0; k < ms / 16; k++) { gc.Board.Advance(16f); gc.Board.Director.Advance(16f); gc.Hud.AdvanceBucket(0.016f); gc.Hud.AdvanceWaterBar(0.016f); }
        }

        private static void Shot(string file, (string tag, int w, int h, Rect? safe) s, Action<GameController> act) =>
            GameCapture.ShotPublic(file, s.w, s.h, s.safe, act);
    }
}
