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

        /// <summary>2026-12-13 Kristal Kaya ve Katmanlı Kaya: 7. bölüm açılışı, dip sırada tüm aşamalar yan yana (soldan Kristal 4/3/2/1,
        /// Katmanlı 3/2/1).</summary>
        public static void RunRocks()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "ekranlar"));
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
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "ekranlar"));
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

        /// <summary>2026-12-21 Home Tide 3.2 Kıyı Hazineleri (L01, L42, L52): maketlerle karşılaştırma kareleri (1080×2340).
        /// Komut: Unity -batchmode -executeMethod KatKat.EditorTools.CaptureScreens.RunTide → Logs/captures/tide/*.png</summary>
        public static void RunTide()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "tide"));
                KatKat.UI.CoastStage Open(GameController gc, int n)
                {
                    GameController.ToursOverride = false;
                    gc.StartV1(GameController.TideSlot + n - 1);
                    var st = gc.CoastStageForTest;
                    st.Tick(0.1f);
                    st.FastForward();
                    return st;
                }
                void Run(KatKat.UI.CoastStage st, float sec) { for (float t = 0f; t < sec; t += 1f / 60f) st.Tick(1f / 60f); }
                void G(string name, Action<GameController> act) => GameCapture.ShotPublic("tide/" + name + ".png", W, H, act);
                for (int n = 1; n <= 3; n++)
                {
                    int nn = n;
                    G($"L{nn}_01_acilis", gc => Open(gc, nn));
                    G($"L{nn}_02_takas", gc => { var st = Open(gc, nn); st.PlayBestForTest(); Run(st, 0.12f); });
                    G($"L{nn}_03_kirilis", gc => { var st = Open(gc, nn); st.PlayBestForTest(); Run(st, 0.27f); });
                    G($"L{nn}_04_dolum", gc => { var st = Open(gc, nn); st.PlayBestForTest(); Run(st, 0.48f); });
                    G($"L{nn}_05_uc_hamle", gc => { var st = Open(gc, nn); for (int k = 0; k < 3; k++) { st.PlayBestForTest(); st.FastForward(); } Run(st, 0.2f); });
                    G($"L{nn}_06_on_hamle", gc => { var st = Open(gc, nn); for (int k = 0; k < 10; k++) { st.PlayBestForTest(); st.FastForward(); } Run(st, 0.2f); });
                }
                G("L1_07_guc", gc => { var st = Open(gc, 1); st.TapFirstPowerForTest(); Run(st, 0.32f); });
                G("L1_08_kurtarma", gc => { var st = Open(gc, 1); st.ClearGoalForTest("wood"); st.PlayBestForTest(); Run(st, 1.4f); });
                G("L1_09_zafer", gc => { var st = Open(gc, 1); st.WinForTest(); Run(st, 1.2f); });
                G("L1_10_kayip", gc => { var st = Open(gc, 1); st.LoseForTest(); Run(st, 0.6f); });
                G("L1_11_duraklat", gc => { var st = Open(gc, 1); st.OpenPauseForTest(); Run(st, 0.5f); });
                EditorApplication.Exit(0);
            }
            catch (Exception e) { UnityEngine.Debug.LogError(e); EditorApplication.Exit(1); }
        }

        /// <summary>2026-12-20 Cam Atlas 1–10 (Test listesi): ChatGPT kalite incelemesi için ekranlar ve kare dizileri.
        /// Komut: Unity -batchmode -executeMethod KatKat.EditorTools.CaptureScreens.RunGlass → Logs/captures/cam/*.png, cam/video_*.jpg</summary>
        public static void RunGlass()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "cam"));
                KatKat.UI.GlassStage.ClearSavedForTest();
                KatKat.UI.GlassStage Open(GameController gc, int n)
                {
                    GameController.ToursOverride = false;
                    gc.StartV1(GameController.GlassSlot + n - 1);
                    var st = gc.GlassStageForTest;
                    st.Tick(0.5f);
                    return st;
                }
                void Play(KatKat.UI.GlassStage st, int steps)
                {
                    var l = st.LevelForTest;
                    for (int k = 0; k < steps && k < l.Witness.Count; k++) { st.ApplyForTest(l.Witness[k]); st.FastForward(); }
                }
                void Run(KatKat.UI.GlassStage st, float sec) { for (float t = 0f; t < sec; t += 1f / 60f) st.Tick(1f / 60f); }
                void G(string name, Action<GameController> act) => GameCapture.ShotPublic("cam/" + name + ".png", W, H, act);
                KatKat.Levels.GlassAction D(int c) => KatKat.Levels.GlassAction.Drop(c);
                KatKat.Levels.GlassAction S(int a, int b, int c, int d) => KatKat.Levels.GlassAction.Swap(a, b, c, d);
                // V1.1 P0.3: L07 son roket yolu — üç tanık takası, D1 D3 D5 D6 → 0 hamle, 1 roket, 1 çerçeve.
                var l07 = new[] { S(5, 2, 5, 3), S(5, 2, 6, 2), S(5, 1, 5, 2), D(1), D(3), D(5), D(6) };
                void Apply(KatKat.UI.GlassStage st, KatKat.Levels.GlassAction[] acts) { foreach (var a in acts) { st.ApplyForTest(a); st.FastForward(); } }
                // Temiz profil (P0.4): ilk zafer yalnız gövdeyi ve 1/10'u göstermeli.
                G("L01_acilis", gc => Open(gc, 1));
                G("L01_hazir_ipucu", gc => { var st = Open(gc, 1); st.IdleForTest(4.1f); Run(st, 0.2f); });
                G("L01_surukle", gc => { var st = Open(gc, 1); st.PreviewDropForTest(3); Run(st, 0.05f); });
                G("L01_kirilis", gc => { var st = Open(gc, 1); st.ApplyForTest(D(4)); Run(st, 0.46f); });
                G("L01_cerceve", gc => { var st = Open(gc, 1); st.ApplyForTest(D(4)); Run(st, 0.78f); });
                G("L01_zafer_akis", gc => { var st = Open(gc, 1); st.ApplyForTest(D(4)); Run(st, 1.15f); });
                G("L01_zafer", gc => { var st = Open(gc, 1); Play(st, 9); Run(st, 0.4f); st.FastForward(); });
                KatKat.UI.GlassStage.ClearSavedForTest();
                G("L01_koleksiyon", gc => { var st = Open(gc, 1); Play(st, 9); st.FastForward(); st.ContinueForTest(); Run(st, 1.0f); st.FastForward(); });
                G("kayip", gc => { var st = Open(gc, 1); st.LoseForTest(); st.FastForward(); });
                G("duraklat", gc => { var st = Open(gc, 4); st.OpenPauseForTest(); st.FastForward(); });
                G("L02_ipucu", gc => { var st = Open(gc, 2); st.IdleForTest(4.1f); Run(st, 0.3f); });
                G("L03_acilis", gc => Open(gc, 3));
                G("L04_roket", gc => { var st = Open(gc, 4); Play(st, 1); });
                G("L05_bomba", gc => { var st = Open(gc, 5); Play(st, 1); Run(st, 0.3f); });
                G("L06_acilis", gc => Open(gc, 6));
                G("L07_tepsi", gc => { var st = Open(gc, 7); Play(st, 2); Run(st, 0.3f); });
                G("L07_sonsans", gc => { var st = Open(gc, 7); Apply(st, l07); Run(st, 0.5f); });
                G("L07_zafer", gc => { var st = Open(gc, 7); Apply(st, l07); st.ApplyForTest(KatKat.Levels.GlassAction.Shot(3)); Run(st, 0.4f); st.FastForward(); });
                G("L08_acilis", gc => Open(gc, 8));
                for (int n = 1; n <= 9; n++) KatKat.UI.GlassStage.SaveSolvedForTest(n);
                G("L10_acilis", gc => Open(gc, 10));
                G("L10_ortasi", gc => { var st = Open(gc, 10); Play(st, 3); });
                G("L10_zafer", gc => { var st = Open(gc, 10); Play(st, 9); Run(st, 0.4f); st.FastForward(); });
                G("L10_koleksiyon", gc => { var st = Open(gc, 10); Play(st, 9); st.FastForward(); st.ContinueForTest(); Run(st, 1.3f); st.FastForward(); });
                // V1.2: 11–20 (destek, buz örtüsü, Sera).
                foreach (int n in new[] { 11, 12, 14, 16, 18, 20 }) G($"L{n}_acilis", gc => Open(gc, n));
                G("L11_kirilis", gc => { var st = Open(gc, 11); st.ApplyForTest(S(2, 2, 3, 2)); Run(st, 0.3f); });
                G("L16_ortasi", gc => { var st = Open(gc, 16); Play(st, 1); });
                G("L20_ortasi", gc => { var st = Open(gc, 20); Play(st, 3); });
                G("L20_kisayol", gc => { var st = Open(gc, 20); Apply(st, new[] { S(1, 3, 2, 3) }); st.ApplyForTest(KatKat.Levels.GlassAction.Merge(1, 2, 2, 2)); Run(st, 0.25f); });
                G("L20_zafer", gc => { for (int k = 11; k <= 19; k++) KatKat.UI.GlassStage.SaveSolvedForTest(k); var st = Open(gc, 20); Play(st, 9); Run(st, 0.4f); st.FastForward(); });
                G("L20_koleksiyon", gc => { var st = Open(gc, 20); Play(st, 9); st.FastForward(); st.ContinueForTest(); Run(st, 1.3f); st.FastForward(); });

                // Kare dizileri (30 kare/sn), ChatGPT'nin istediği üç sürekli kayıt:
                // A) temiz profil L01 açılış → bırakma → zafer → parça oturur → L02 takası; B) L07 roket dolumu + sıfır hamlede kurtarış;
                // C) dokuz parça kayıtlıyken L10 → son zafer → kelebek tamamlanır.
                void Video(string name, int total, Func<GameController, KatKat.UI.GlassStage> open, Action<KatKat.UI.GlassStage, int> step) =>
                    GameCapture.FramesPublic("cam/" + name, 720, 1560, gc => open(gc), total, (gc, f) => { step(gc.GlassStageForTest, f); gc.GlassStageForTest.Tick(1f / 30f); });
                void DriveDrop(KatKat.UI.GlassStage st, int f, int at, int fromCol, KatKat.Levels.GlassAction a)
                {
                    if (f >= at && f < at + 14) st.PreviewDropForTest(UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(UnityEngine.Mathf.Lerp(fromCol, a.A - 1, (f - at) / 13f)), 0, 6));
                    if (f == at + 14) st.ApplyForTest(a);
                }
                KatKat.UI.GlassStage.ClearSavedForTest();
                Video("video_A", 330, gc => Open(gc, 1), (st, f) =>
                {
                    if (st.LevelForTest.Id == 1)
                    {
                        DriveDrop(st, f, 60, 0, D(4));
                        if (f == 140) st.ContinueForTest();
                        if (f == 190) st.NextForTest();
                    }
                    else if (f == 260) st.ApplyForTest(st.LevelForTest.Witness[0]);
                });
                Video("video_B", 520, gc => Open(gc, 7), (st, f) =>
                {
                    for (int k = 0; k < l07.Length; k++)
                    {
                        int at = 30 + k * 54;
                        if (l07[k].Kind == 'D') DriveDrop(st, f, at, 3, l07[k]);
                        else if (f == at + 14) st.ApplyForTest(l07[k]);
                    }
                    int t = 30 + l07.Length * 54 + 40;
                    if (f == t) st.TapSocketForTest(0);
                    if (f == t + 24) st.ApplyForTest(KatKat.Levels.GlassAction.Shot(3));
                });
                for (int n = 1; n <= 9; n++) KatKat.UI.GlassStage.SaveSolvedForTest(n);
                {
                    var l10 = KatKat.UI.GlassStage.Level(10);
                    int per = 54, lead = 30, end = lead + l10.Witness.Count * per;
                    Video("video_C", end + 150, gc => Open(gc, 10), (st, f) =>
                    {
                        int k = (f - lead) / per, inK = (f - lead) % per;
                        if (f >= lead && k < l10.Witness.Count)
                        {
                            var a = l10.Witness[k];
                            if (a.Kind == 'D') DriveDrop(st, f, lead + k * per, 3, a);
                            else if (inK == 14) st.ApplyForTest(a);
                        }
                        if (f == end + 45) st.ContinueForTest();
                    });
                }
                KatKat.UI.GlassStage.ClearSavedForTest();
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
