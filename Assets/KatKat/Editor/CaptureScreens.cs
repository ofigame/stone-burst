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
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine("Logs/captures", "ekranlar"));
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

        /// <summary>2026-12-13 Kristal Kaya ve Katmanlı Kaya: 7. bölüm açılışı, dip sırada tüm aşamalar yan yana (soldan Kristal 4/3/2/1,
        /// Katmanlı 3/2/1).</summary>
        public static void RunRocks()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine("Logs/captures", "ekranlar"));
                Shot("kaya_acilis", gc => { CaptureV13Pages.Progress(gc, 6); Level(gc, 6, 0); });
                Shot("kaya_asamalar", gc =>
                {
                    CaptureV13Pages.Progress(gc, 6); Level(gc, 6, 0);
                    var b = gc.Session.State.Board;
                    int y = b.Height - 1;
                    int[] kind = { 1, 1, 1, 1, 2, 2, 2 }, hits = { 4, 3, 2, 1, 3, 2, 1 };
                    for (int x = 0; x < 7 && x < b.Width; x++) { b[x, y].CrateKind = kind[x]; b[x, y].Crate = hits[x]; }
                    var bv = typeof(GameController).GetField("_board", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(gc);
                    bv.GetType().GetMethod("Sync", new[] { typeof(LevelState) }).Invoke(bv, new object[] { gc.Session.State });
                });
                EditorApplication.Exit(0);
            }
            catch (Exception e) { UnityEngine.Debug.LogError(e); EditorApplication.Exit(1); }
        }

        /// <summary>2026-12-13 platform prototipi P01 Böcek Sürüsü: giriş, dokun, bulmaca (alt kartta sahne), atış, kaçış.</summary>
        public static void RunPlatform()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine("Logs/captures", "ekranlar"));
                void Open(GameController gc)
                {
                    GameController.ToursOverride = false;
                    gc.StartV1(GameController.PlatformSlot);
                    gc.Hud.HideRuleCard(false);
                }
                // Modüler kit (Mavi Liman 10 alt ortam): giriş sahnesi + bir bulmaca kartı.
                foreach (var sc in KatKat.UI.PlatformScene.Liman)
                {
                    var s0 = sc;
                    Shot("kit_" + s0.Id, gc => { GameController.PlatformSceneForce = s0; Open(gc); gc.PlatformStageForTest.Advance(2.4f); });
                }
                Shot("kit_bulmaca", gc => { GameController.PlatformSceneForce = KatKat.UI.PlatformScene.Liman[1]; Open(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.Advance(0.1f); });
                GameController.PlatformSceneForce = null;
                // Mavi Liman 1 Kırık İskele.
                void Open2(GameController gc) { GameController.ToursOverride = false; gc.StartV1(GameController.PlatformSlot + 1); gc.Hud.HideRuleCard(false); }
                Shot("k01_giris", gc => { Open2(gc); gc.PlatformStageForTest.Advance(3.2f); });
                Shot("k01_bulmaca", gc => { Open2(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.Advance(0.1f); });
                Shot("k01_vurus", gc => { Open2(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.CrabStrikeForTest(); st.Advance(0.47f); });
                Shot("k01_hasar", gc => { Open2(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.BridgeDamageForTest(0.3f); st.Advance(1.4f); st.CrabStrikeForTest(); st.Advance(0.25f); });
                Shot("k01_cokus", gc => { Open2(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.BridgeDamageForTest(0f); st.Advance(1.0f); });
                Shot("k01_acik", gc => { Open2(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); gc.PlatformCrackSteelForTest(2); Ticks(gc, 10); st.Advance(0.3f); });
                Shot("k01_parca", gc => { Open2(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); gc.PlatformBreakCratesForTest(1); st.Advance(1.0f); gc.PlatformBreakCratesForTest(1); st.Advance(0.35f); });
                Shot("k01_kurulum", gc => { Open2(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.BridgeDamageForTest(0.4f); st.Advance(1f); Invoke(gc, "PlatformWin"); st.Advance(1.35f); });
                Shot("k01_kazik", gc => { Open2(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.BridgeDamageForTest(0.4f); st.Advance(1f); Invoke(gc, "PlatformWin"); st.Advance(2.75f); });
                Shot("k01_cikis", gc => { Open2(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.BridgeDamageForTest(0.4f); st.Advance(1f); Invoke(gc, "PlatformWin"); st.Advance(5.6f); });
                // 2026-12-14 Kaçış Odası 1–2.
                void Open3(GameController gc, int k) { GameController.ToursOverride = false; gc.StartV1(GameController.PlatformSlot + 2 + k); gc.Hud.HideRuleCard(false); }
                Shot("e1_giris", gc => { Open3(gc, 0); gc.PlatformStageForTest.Advance(1.1f); });
                Shot("e1_dokun", gc => { Open3(gc, 0); gc.PlatformStageForTest.Advance(3.2f); });
                Shot("e1_bulmaca", gc => { Open3(gc, 0); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.Advance(0.1f); });
                Shot("e1_akis", gc => { Open3(gc, 0); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); gc.PlatformCarveForTest(12, 3f); st.Advance(0.6f);  });
                Shot("e1_duvar", gc => { Open3(gc, 0); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); gc.PlatformCarveForTest(12, 3f); st.Advance(0.6f); st.EscapeTimeForTest(0.3f); st.Advance(1.2f); });
                Shot("e1_ezilme", gc => { Open3(gc, 0); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.EscapeTimeForTest(0f); st.Advance(1.3f); });
                Shot("e1_kapi", gc => { Open3(gc, 0); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); gc.PlatformCarveForTest(12, 3f); st.Advance(0.6f); Invoke(gc, "PlatformWin"); st.Advance(1.3f); });
                Shot("e1_cikis", gc => { Open3(gc, 0); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); gc.PlatformCarveForTest(12, 3f); st.Advance(0.6f); Invoke(gc, "PlatformWin"); st.Advance(4.4f); });
                Shot("e2_dokun", gc => { Open3(gc, 1); gc.PlatformStageForTest.Advance(3.2f); });
                Shot("e2_tavan", gc => { Open3(gc, 1); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); gc.PlatformCarveForTest(12, 3f); st.Advance(0.6f); st.EscapeTimeForTest(0.25f); st.Advance(1.2f); });
                Shot("p01_giris", gc => { Open(gc); gc.PlatformStageForTest.Advance(1.2f); });
                Shot("p01_dokun", gc => { Open(gc); gc.PlatformStageForTest.Advance(3.2f); });
                Shot("p01_bulmaca", gc => { Open(gc); gc.PlatformStageForTest.Advance(3.2f); gc.PlatformStageForTest.OpenPuzzle(); gc.PlatformStageForTest.Advance(1f); Ticks(gc, 60); gc.PlatformStageForTest.Advance(0.1f); });
                Shot("p01_parca", gc => { Open(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); gc.PlatformBreakCratesForTest(2); st.Advance(0.3f); });
                Shot("p01_zehir", gc => { Open(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.HpForTest(0.62f); st.Advance(4.6f); });
                Shot("p01_yanma", gc => { Open(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); st.HpForTest(0.02f); st.Advance(6.6f); });
                Shot("p01_atis", gc => { Open(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); Invoke(gc, "PlatformWin"); st.Advance(2.0f); });
                Shot("p01_kacis", gc => { Open(gc); var st = gc.PlatformStageForTest; st.Advance(3.2f); st.OpenPuzzle(); st.Advance(1f); Ticks(gc, 60); Invoke(gc, "PlatformWin"); st.Advance(3.1f); });
                EditorApplication.Exit(0);
            }
            catch (Exception e) { UnityEngine.Debug.LogError(e); EditorApplication.Exit(1); }
        }


        public static void RunBatch()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine("Logs/captures", "ekranlar"));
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
