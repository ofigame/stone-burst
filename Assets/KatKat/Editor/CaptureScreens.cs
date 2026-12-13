using System;
using System.Reflection;
using KatKat.Core;
using KatKat.Game;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-13 (kullanıcı: "sayfa tasarımları için oyundan görüntüler paylaş"): ChatGPT tasarım istemi için ana oyunun güncel
    /// ekranları (harita, bölüm açılışı, dizme, kırma, zafer, kayıp, duraklat, sıralama, mağaza, günlük, koleksiyon).
    /// Çıktı Logs/captures/ekranlar/*.png. Komut: Unity -batchmode -executeMethod KatKat.EditorTools.CaptureScreens.RunBatch
    /// </summary>
    public static class CaptureScreens
    {
        private const string D = "ekranlar/";
        private const int W = 1080, H = 2340;

        private static void Invoke(GameController gc, string method)
        {
            var m = typeof(GameController).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (m == null) throw new MissingMethodException(method);
            m.Invoke(gc, null);
        }

        private static void Level(GameController gc, int index, int steps)
        {
            GameController.ToursOverride = false;
            gc.StartLevel(index);
            gc.Hud.HideRuleCard(false);
            if (steps > 0) gc.DropStepsForTest(steps);
            gc.FxStepForTest(1f);
        }

        /// <summary>Oyunun ana blok döngüsü (kendiliğinden kırılışlar dahil); DropStepsForTest yalnız düşüşü ilerletir.</summary>
        private static void Ticks(GameController gc, int n)
        {
            var m = typeof(GameController).GetMethod("DropTick", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(float) }, null);
            for (int i = 0; i < n; i++) { m.Invoke(gc, new object[] { 0.05f }); gc.FxStepForTest(0.05f); }
            gc.DropStepsForTest(1);
        }

        private static void Shot(string name, Action<GameController> act) =>
            GameCapture.ShotPublic(D + name + ".png", W, H, gc =>
            {
                GameController.HeartClock = null;
                gc.SaveService.Data.meta.heartsMissing = 0;
                gc.SaveService.Data.meta.heartsStamp = 0;
                act(gc);
            });

        /// <summary>2026-12-13 Burst Flow V2: elle tasarlanan ilk bölümlerin dizme ve kırma anı.</summary>
        public static void RunV2()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "ekranlar"));
                foreach (int i in new[] { 0, 1, 5, 9 })
                {
                    int k = i;
                    Shot($"v2_{k + 1:00}_dizme", gc => { CaptureV13Pages.Progress(gc, k); Level(gc, k, 6); });
                    Shot($"v2_{k + 1:00}_kirma", gc => { CaptureV13Pages.Progress(gc, k); Level(gc, k, 400); Ticks(gc, 1500); });
                }
                EditorApplication.Exit(0);
            }
            catch (Exception e) { UnityEngine.Debug.LogError(e); EditorApplication.Exit(1); }
        }

        public static void RunBatch()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "ekranlar"));
                GameController.DropSeedOverride = 11;
                Shot("01_harita", gc => { CaptureV13Pages.Progress(gc, 12); gc.ShowLevels(); });
                Shot("02_bolum_acilis", gc => { CaptureV13Pages.Progress(gc, 12); Level(gc, 12, 0); });
                Shot("03_bolum_dizme", gc => { CaptureV13Pages.Progress(gc, 12); Level(gc, 12, 18); });
                Shot("04_bolum_kirma", gc => { CaptureV13Pages.Progress(gc, 12); Level(gc, 12, 400); });
                Shot("05_akis_bolumu", gc => { CaptureV13Pages.Progress(gc, 33); Level(gc, 32, 400); });
                Shot("06_zafer", gc =>
                {
                    CaptureV13Pages.Progress(gc, 12); Level(gc, 12, 400);
                    Invoke(gc, "DropWin");
                    if (gc.IsCelebrating) gc.SkipCelebration();
                    CaptureV13Pages.Drain(gc);
                    CaptureV13Pages.Panels(gc);
                });
                Shot("07_kayip", gc => { CaptureV13Pages.Progress(gc, 12); Level(gc, 12, 400); gc.ShowLostForCapture(GameStatus.LostOutOfMoves); CaptureV13Pages.Panels(gc); });
                Shot("08_duraklat", gc => { CaptureV13Pages.Progress(gc, 12); Level(gc, 12, 400); gc.OpenPauseForCapture(); CaptureV13Pages.Panels(gc); });
                GameController.DevLeaderboardSample = true;
                Shot("09_siralama", gc => { GameController.DevLeaderboardSample = true; GameController.CountryOverride = "TR"; CaptureV13Pages.Progress(gc, 25); gc.Menu.NeedsSignIn = () => false; gc.ShowRanking(); });
                GameController.DevLeaderboardSample = false;
                GameController.CountryOverride = null;
                Shot("10_magaza", gc => { CaptureV13Pages.Progress(gc, 25); gc.ShowShop(); });
                Shot("11_gunluk", gc => { CaptureV13Pages.Progress(gc, 25); CaptureV13Pages.Own(gc); gc.ShowDaily(); });
                Shot("12_koleksiyon", gc => { CaptureV13Pages.Progress(gc, 25); CaptureV13Pages.Own(gc); gc.ShowCollection(); });
                GameController.DropSeedOverride = null;
                GameController.ToursOverride = null;
                EditorApplication.Exit(0);
            }
            catch (Exception e) { UnityEngine.Debug.LogError(e); EditorApplication.Exit(1); }
        }
    }
}
