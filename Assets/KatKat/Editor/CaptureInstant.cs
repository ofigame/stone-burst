using KatKat.Game;
using KatKat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-13 "Drop, Match &amp; Move" prototipi A yakalaması (Test listesi 20–22): bloklar inerken her blok oyuncu gibi en çok kırılış
    /// gösteren yere kaydırılır; önizleme (taş gölgesi, yeşil çizgi, özel taş silüeti) göründüğü an çekilir. Çıktı
    /// Logs/captures/instant/*.png. Komut: Unity -batchmode -executeMethod KatKat.EditorTools.CaptureInstant.RunBatch
    /// </summary>
    public static class CaptureInstant
    {
        private static void Aim(GameController gc, int level, int want)
        {
            gc.StartV1(level);
            gc.Hud.HideRuleCard(false);
            int found = 0;
            for (int k = 0; k < 80; k++)
            {
                if (gc.DropPieceActive && gc.DropAimForTest() >= want && ++found >= 1) break;
                gc.DropStepsForTest(2);
            }
            gc.DropPreviewForTest();
            gc.FxStepForTest(1f);
        }

        /// <summary>İşçi ayrı kamerayla RenderTexture'a çizilir; oynatma dışında kendiliğinden çizilmez.</summary>
        private static void Worker(GameController gc)
        {
            gc.FxStepForTest(0.05f);
            gc.Hud.FinishDropAnims(); // yerleşim (işçi katmanı da)
            foreach (var c in UnityEngine.Object.FindObjectsByType<UnityEngine.Camera>(UnityEngine.FindObjectsSortMode.None))
                if (c.name == "WorkerCam" || c.name == "SnakeCam") c.Render();
        }

        public static void RunBatch()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "instant"));
                Vr1Proto.Override = true;
                GameController.DropCrateLayoutOverride = 0;
                GameController.DropSeedOverride = 11;
                for (int lv = 0; lv < GameController.PilotCount; lv++)
                {
                    int l = lv;
                    GameCapture.ShotPublic($"instant/{l + 1:00}_a_acilis.png", 1080, 2340, gc => { GameController.ToursOverride = false; gc.StartV1(l); gc.Hud.HideRuleCard(false); Worker(gc); GameController.ToursOverride = null; });
                    if (l >= 2) continue; // önizleme ve özel taş çekimleri yalnız A bölümlerinde
                    GameCapture.ShotPublic($"instant/{l + 1:00}_b_onizleme.png", 1080, 2340, gc => { GameController.ToursOverride = false; Aim(gc, l, 3); Worker(gc); GameController.ToursOverride = null; });
                    GameCapture.ShotPublic($"instant/{l + 1:00}_c_ozel.png", 1080, 2340, gc => { GameController.ToursOverride = false; Aim(gc, l, 4); Worker(gc); GameController.ToursOverride = null; });
                }
                // Prototip B: işçi bir adım yürüyüp kasayı bir kez itmiş.
                GameCapture.ShotPublic("instant/03_d_isci.png", 1080, 2340, gc =>
                {
                    GameController.ToursOverride = false;
                    gc.StartV1(2); gc.Hud.HideRuleCard(false);
                    gc.DmmSetEnergyForTest(6);
                    gc.DmmWorkerStepForTest(new UnityEngine.Vector2Int(1, 0));
                    gc.DmmWorkerStepForTest(new UnityEngine.Vector2Int(1, 0));
                    Worker(gc);
                    GameController.ToursOverride = null;
                });
                // Prototip C: yılan iki adım atmış (biri taş kırarak).
                GameCapture.ShotPublic("instant/06_d_yilan.png", 1080, 2340, gc =>
                {
                    GameController.ToursOverride = false;
                    gc.StartV1(5); gc.Hud.HideRuleCard(false);
                    gc.DmmSetEnergyForTest(6);
                    gc.DmmSnakeStepForTest(new UnityEngine.Vector2Int(1, 0));
                    gc.DmmSnakeStepForTest(new UnityEngine.Vector2Int(0, 1));
                    Worker(gc);
                    GameController.ToursOverride = null;
                });
                GameController.DropSeedOverride = null;
                GameController.DropCrateLayoutOverride = null;
                Vr1Proto.Override = null;
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { UnityEngine.Debug.LogError(e); EditorApplication.Exit(1); }
        }
    }
}
