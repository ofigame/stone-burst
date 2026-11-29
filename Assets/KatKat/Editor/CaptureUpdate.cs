using KatKat.UI;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>"Yeni güncelleme var" penceresi yakalaması (2026-11-29): Logs/captures/guncelleme/*.png, 9 dil + çentikli ekran.</summary>
    public static class CaptureUpdate
    {
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "guncelleme"));
            var keep = Loc.Code;
            try
            {
                foreach (var lang in new[] { "tr", "en", "es", "ar", "de", "it", "fr", "ja", "ko" })
                {
                    string l = lang;
                    GameCapture.ShotPublic($"guncelleme/{l}_1080x1920.png", 1080, 1920, null, gc =>
                    {
                        Loc.Set(l, false);
                        gc.ShowLevels();
                        gc.Menu.ShowUpdatePrompt(null);
                    });
                }
                GameCapture.ShotPublic("guncelleme/tr_tablet_1536x2048.png", 1536, 2048, null, gc =>
                {
                    Loc.Set("tr", false);
                    gc.ShowLevels();
                    gc.Menu.ShowUpdatePrompt(null);
                });
            }
            finally { Loc.Set(keep, false); }
        }
    }
}
