using KatKat.Game;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-02 iki katlı şekil testi yakalaması: başlangıç (şekiller, kare taş + kare yuva), birkaç yer değiştirme sonrası,
    /// kilitlenme (kalan şekiller, alt kat açık). Çıktı Logs/captures/shapes/*.png. Komut: tools/unity.ps1 capture-shapes.
    /// </summary>
    public static class CaptureShapes
    {
        private static void Shot(string name, System.Action<GameController> act) =>
            GameCapture.ShotPublic($"shapes/{name}.png", 1080, 1920, null, gc => { gc.StartShapeTest(); act?.Invoke(gc); });

        public static void RunBatch()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "shapes"));
            Shot("01_baslangic", null);
            Shot("02_bes_hamle", gc => { for (int i = 0; i < 5; i++) gc.ShapeAutoSwapForTest(); });
            Shot("03_kilitlendi", gc => { for (int i = 0; i < 300 && gc.ShapePhaseActive; i++) if (!gc.ShapeAutoSwapForTest()) break; gc.Hud.HideToast(); });
            Shot("04_bos_yuvalar", gc => { for (int i = 0; i < 300 && gc.ShapePhaseActive; i++) if (!gc.ShapeAutoSwapForTest()) break; gc.Hud.HideToast(); gc.ShapeEmptyCellForTest(0, 0); gc.ShapeEmptyCellForTest(1, 0); gc.ShapeEmptyCellForTest(1, 1); });
        }
    }
}
