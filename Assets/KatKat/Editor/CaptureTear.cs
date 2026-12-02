using KatKat.Core;
using KatKat.Game;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-02 yırtık hücre testi yakalaması: başlangıç tahtası, bir hamleden sonra cluk animasyonunun kareleri (fırlama,
    /// yay, oturma), bitiş. Çıktı Logs/captures/tear/*.png. Komut: tools/unity.ps1 capture-tear.
    /// </summary>
    public static class CaptureTear
    {
        private static void Shot(string name, System.Action<GameController> act) =>
            GameCapture.ShotPublic($"tear/{name}.png", 1080, 1920, null, gc =>
            {
                gc.ShowPilots();
                gc.StartV1(GameController.TearSlot);
                gc.Hud.HideRuleCard(false);
                gc.TearStepForTest(0.05f);
                act?.Invoke(gc);
            });

        private static void PlayFirstGroup(GameController gc)
        {
            var b = gc.Session.State.Board;
            foreach (var comp in GroupFinder.AllComponents(b))
            {
                if (comp.Count < GroupFinder.MinGroup) continue;
                gc.OnCellPressed(b.X(comp[0]), b.Y(comp[0]));
                gc.Board.CompleteImmediately();
                return;
            }
        }

        public static void RunBatch()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "tear"));
            Shot("01_baslangic", null);
            foreach (var ms in new[] { 150, 400, 650, 1150 })
            {
                int m = ms;
                Shot($"02_cluk_{m:000}ms", gc => { PlayFirstGroup(gc); gc.TearStepForTest(m / 1000f); });
            }
        }
    }
}
