using KatKat.Game;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-02 ilk sürüm paketi testi yakalaması: Test listesi, yeni 1. bölüm (yönlendirmeli ilk hamle), ilk hamleden sonra
    /// oyuncunun bulacağı 6'lı grup, 4. bölüm (yeni kurallar). Çıktı Logs/captures/v1test/*.png. Komut: tools/unity.ps1 capture-v1.
    /// </summary>
    public static class CaptureV1Test
    {
        private static void Shot(string name, System.Action<GameController> act) =>
            GameCapture.ShotPublic($"v1test/{name}.png", 1080, 1920, null, gc =>
            {
                GameController.ToursOverride = true;
                act(gc);
                GameController.ToursOverride = null;
            });

        public static void RunBatch()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "v1test"));
            Shot("01_test_listesi", gc => { gc.ShowLevels(); gc.ShowPilots(); });
            Shot("02_yeni_bolum1_ilk_hamle", gc => { gc.StartV1(0); gc.Hud.HideRuleCard(false); });
            Shot("03_ilk_hamleden_sonra", gc =>
            {
                gc.StartV1(0);
                gc.Hud.HideRuleCard(false);
                gc.OnCellPressed(2, 3);
                gc.Board.CompleteImmediately();
            });
            Shot("04_bolum4_yeni_kurallar", gc => { gc.StartV1(3); gc.Hud.HideRuleCard(false); });
        }
    }
}
