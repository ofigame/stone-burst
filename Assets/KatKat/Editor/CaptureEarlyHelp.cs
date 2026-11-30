using KatKat.UI;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>
    /// İlk bölüm yardımları yakalaması (2026-11-30): bedava +5 hamle kartı, ödül sandığı (sallanma, açılış, ödüller yerinde),
    /// otomatik ipucu nabzı. Çıktı Logs/captures/ilk_yardim/*.png. Komut: tools/unity.ps1 capture-early.
    /// </summary>
    public static class CaptureEarlyHelp
    {
        public static void RunBatch()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const string D = "ilk_yardim/";
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "ilk_yardim"));
            var keep = Loc.Code;
            try
            {
                foreach (var lang in new[] { "tr", "en", "ar" })
                {
                    string l = lang;
                    GameCapture.ShotPublic($"{D}bedava_hamle_{l}.png", 1080, 1920, null, gc =>
                    {
                        Loc.Set(l, false);
                        gc.StartLevel(8);
                        gc.Hud.HideRuleCard(false);
                        gc.ShowFreeMovesForCapture();
                        gc.Hud.AdvanceEarlyHelp(0.6f);
                    });
                }
                Loc.Set("tr", false);
                foreach (var at in new[] { 0.9f, 1.45f, 3.2f })
                {
                    float t = at;
                    GameCapture.ShotPublic($"{D}sandik_10_{(int)(t * 1000)}ms.png", 1080, 1920, null, gc =>
                    {
                        CaptureV13Pages.WinLevel(gc, 9);
                        CaptureV13Pages.Panels(gc);
                        gc.Hud.AdvanceEarlyHelp(t);
                    });
                }
                GameCapture.ShotPublic($"{D}sandik_3_bitti.png", 1080, 1920, null, gc =>
                {
                    gc.SaveService.Data.completed.Remove(gc.Catalog.IdAt(2));
                    CaptureV13Pages.WinLevel(gc, 2);
                    CaptureV13Pages.Panels(gc);
                    gc.Hud.AdvanceEarlyHelp(3f);
                });
                GameCapture.ShotPublic($"{D}otomatik_ipucu.png", 1080, 1920, null, gc =>
                {
                    gc.StartLevel(8);
                    gc.Hud.HideRuleCard(false);
                    gc.AdvanceAutoHintForTest(8.5f);
                    gc.Board.AdvanceIdleHint(0.45f);
                });
            }
            finally { Loc.Set(keep, false); }
        }
    }
}
