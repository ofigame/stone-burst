using System.Collections;
using KatKat.Core;
using KatKat.Game;
using KatKat.Levels;
using KatKat.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace KatKat.Tests
{
    /// <summary>
    /// İlk bölüm yardımları (2026-11-30): bedava +5 hamle, ödül sandığı, otomatik ipucu; yeni oyuncunun doğrudan 1. bölüme
    /// girişi (2026-12-01). Gerçek GameController, HUD ve kayıt ile.
    /// </summary>
    public class EarlyHelpFlowTests
    {
        private GameController _gc;
        private RecordingAnalytics _sink;
        private static string SaveDir => System.IO.Path.Combine(Application.temporaryCachePath, "katkat_test_save");

        private IEnumerator Load(int requested, System.Action<string> prepareSave = null)
        {
            GameController.RequestedLevel = requested;
            GameController.SaveDirectoryOverride = SaveDir;
            GameController.FreeMovesEnabled = GameController.RewardChestEnabled = GameController.AutoHintEnabled = true;
            if (System.IO.Directory.Exists(SaveDir)) System.IO.Directory.Delete(SaveDir, true);
            prepareSave?.Invoke(SaveDir);
            _sink = new RecordingAnalytics();
            GameAnalytics.Sink = _sink;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            yield return null;
            _gc = Object.FindAnyObjectByType<GameController>();
            Assert.IsNotNull(_gc);
        }

        [TearDown]
        public void Restore()
        {
            GameAnalytics.Sink = null;
            GameController.FtueDirectForce = false;
            GameController.RequestedLevel = 0;
        }

        private IEnumerator WaitStable()
        {
            float limit = Time.realtimeSinceStartup + 20f;
            while (_gc.CurrentPhase == GameController.Phase.Animating && Time.realtimeSinceStartup < limit) yield return null;
            Assert.AreNotEqual(GameController.Phase.Animating, _gc.CurrentPhase, "Animasyon bitmedi");
        }

        private IEnumerator WaitCelebration()
        {
            float limit = Time.realtimeSinceStartup + 60f;
            while (_gc.IsCelebrating && Time.realtimeSinceStartup < limit) yield return null;
            Assert.IsFalse(_gc.IsCelebrating, "Kutlama bitmedi");
        }

        /// <summary>Son hamleyi kaybettiren dokunuş (kazandırmaz, tepsiye özel taş vermez).</summary>
        private Coord LosingTap()
        {
            var s = _gc.Session.State;
            foreach (var comp in GroupFinder.AllComponents(s.Board))
            {
                if (comp.Count < GroupFinder.MinGroup) continue;
                var c = Command.Tap(s.Board.X(comp[0]), s.Board.Y(comp[0]));
                var p = s.Clone();
                if (RulesEngine.TryApply(p, c).Accepted && p.Status == GameStatus.LostOutOfMoves && p.Tray.Count == 0) return new Coord(c.X, c.Y);
            }
            Assert.Inconclusive("kaybettiren dokunuş yok");
            return default;
        }

        private IEnumerator LoseByMoves()
        {
            yield return WaitStable();
            var st = _gc.Session.State;
            st.MovesLeft = 1;
            st.Tray.Clear();
            var t = LosingTap();
            _gc.OnCellPressed(t.X, t.Y);
            yield return WaitStable();
            Assert.AreEqual(GameStatus.LostOutOfMoves, _gc.Session.State.Status);
        }

        // ---- 1) Bedava +5 hamle -------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator FreeMoves_OncePerAttempt_BeforeLossCard_ResetsOnRestart_NotAfterLevel20()
        {
            yield return Load(5);
            _gc.Board.Director.TimeScale = 8f;
            yield return LoseByMoves();
            Assert.IsTrue(_gc.FreeMovesOfferShown, "önce bedava teklif");
            Assert.IsFalse(_gc.Hud.PanelOpen, "kayıp kartı henüz yok");
            Assert.IsFalse(_gc.ExtraMovesOffered, "reklam teklifi henüz yok");
            _gc.PressFreeMovesForTest(true);
            Assert.IsFalse(_gc.FreeMovesOfferShown);
            Assert.AreEqual(GameStatus.Idle, _gc.Session.State.Status, "oyun sürüyor");
            Assert.AreEqual(EarlyHelp.FreeMoves, _gc.Session.State.MovesLeft, "+5 hamle");
            Assert.AreEqual(GameController.Phase.Idle, _gc.CurrentPhase);
            Assert.AreEqual(1, _sink.Count("free_moves"));
            Assert.AreEqual(6, _sink.Last("free_moves")["level_number"]);
            Assert.IsFalse(_gc.LastOutcome != null && _gc.LastOutcome.Has(AssistFlags.RewardedAd), "reklamsız: reklam yardımı değil");

            // Aynı denemede ikinci kayıp: teklif yok, mevcut kayıp kartı ve reklam teklifi.
            yield return LoseByMoves();
            Assert.IsFalse(_gc.FreeMovesOfferShown, "aynı denemede ikinci kez yok");
            Assert.IsTrue(_gc.Hud.PanelOpen, "kayıp kartı");
            Assert.IsTrue(_gc.ExtraMovesOffered, "reklam teklifi aynen");

            // Yeniden başlatma yeni denemedir: teklif yeniden; ret → mevcut kayıp kartı.
            _gc.Restart();
            yield return LoseByMoves();
            Assert.IsTrue(_gc.FreeMovesOfferShown, "yeni denemede yeniden");
            _gc.PressFreeMovesForTest(false);
            Assert.IsFalse(_gc.FreeMovesOfferShown);
            Assert.IsTrue(_gc.Hud.PanelOpen, "ret: kayıp kartı");
            Assert.IsTrue(_gc.ExtraMovesOffered);
            Assert.AreEqual(1, _sink.Count("free_moves"), "ret sayılmaz");

            // 21+ bölüm: teklif yok.
            _gc.StartLevel(29);
            _gc.Hud.HideRuleCard(false);
            yield return LoseByMoves();
            Assert.IsFalse(_gc.FreeMovesOfferShown, "30. bölümde teklif yok");
            Assert.IsTrue(_gc.Hud.PanelOpen);
        }

        // ---- 2) Ödül sandığı ----------------------------------------------------------------------------------------

        private IEnumerator Win(int index)
        {
            _gc.StartLevel(index);
            _gc.Board.Director.TimeScale = 8f;
            foreach (var step in _gc.Catalog.Levels[index].Solution) { _gc.PlayStep(step); yield return WaitStable(); }
            yield return WaitCelebration();
            Assert.AreEqual(GameStatus.Won, _gc.Session.State.Status);
        }

        [UnityTest]
        public IEnumerator RewardChest_Level3FirstWinOnly_GrantsAndMarks_AnimatesAndCollects()
        {
            yield return Load(0);
            var meta = _gc.SaveService.Data.meta;
            int movesBefore = meta.boostMoves;
            yield return Win(2);
            Assert.IsTrue(_gc.RewardChestShown, "3. bölüm ilk kazanım: sandık");
            Assert.IsTrue(_gc.Hud.PanelOpen, "zafer kartı altta");
            Assert.AreEqual(movesBefore + 1, meta.boostMoves, "1 güçlendirici (+3 Hamle)");
            CollectionAssert.Contains(meta.rewardChests, "3");
            Assert.AreEqual("moves", _sink.Last("reward_chest")["items"]);
            Assert.AreEqual(3, _sink.Last("reward_chest")["level_number"]);
            Assert.IsFalse(_gc.Hud.ChestOpened);
            _gc.Hud.AdvanceEarlyHelp(KatKat.UI.HudView.ChestShakeEnd + 0.1f);
            Assert.IsTrue(_gc.Hud.ChestOpened, "sallandıktan sonra açıldı");
            _gc.Hud.AdvanceEarlyHelp(2f);
            Assert.AreEqual(1, _gc.Hud.ChestItemsLanded, "ödül yuvasına kondu");
            _gc.PressChestCollectForTest();
            Assert.IsFalse(_gc.RewardChestShown);
            Assert.IsTrue(_gc.Hud.PanelOpen, "zafer kartı açık kalır");

            // Kayıt diske yazıldı.
            var reread = new KatKat.Save.SaveService(SaveDir);
            CollectionAssert.Contains(reread.Data.meta.rewardChests, "3");

            // Tekrar oynayınca yeniden verilmez; sandıksız bölüm (4) vermez.
            yield return Win(2);
            Assert.IsFalse(_gc.RewardChestShown, "tekrar oyunda sandık yok");
            Assert.AreEqual(movesBefore + 1, meta.boostMoves);
            yield return Win(3);
            Assert.IsFalse(_gc.RewardChestShown, "4. bölümde sandık yok");
            Assert.AreEqual(1, _sink.Count("reward_chest"));
        }

        // ---- 3) Otomatik ipucu --------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator AutoHint_After8sIdle_PlannerGroup_FreeOfCharge_HidesOnTouch_Repeats()
        {
            yield return Load(5);
            yield return WaitStable();
            Assert.IsFalse(_gc.TourActive);
            _gc.SimulateTouchForTest(); // yükleme karelerinde gerçek Update boşta süreyi saymış olabilir
            _gc.AdvanceAutoHintForTest(7.5f);
            Assert.IsFalse(_gc.AutoHintVisible, "8 sn dolmadan yok (eski 5 sn hatırlatması da yok)");
            Assert.IsFalse(_gc.IdleHintShown);
            _gc.AdvanceAutoHintForTest(1f);
            Assert.IsTrue(_gc.AutoHintVisible, "8 sn sonra görünür");
            Assert.IsTrue(_gc.Board.IdleHintVisible && _gc.Board.IdleGlowOn, "ışıltılı nabız");
            if (_gc.Catalog.Levels[5].Solution.Count > 0 && _gc.Catalog.Levels[5].Solution[0].Type == "tap")
                Assert.IsTrue(_gc.AutoHintFromPlan, "ipucu planlayıcısının grubu");
            Assert.AreEqual(1, _sink.Count("auto_hint"));
            Assert.AreEqual(6, _sink.Last("auto_hint")["level_number"]);
            Assert.IsFalse(_gc.PaidHintUsed || _gc.HintCreditOpen || _gc.HintConsumed, "ipucu hakkı harcanmaz");

            // Nabız dokunulana kadar sürer.
            _gc.AdvanceAutoHintForTest(5f);
            Assert.IsTrue(_gc.AutoHintVisible);
            _gc.SimulateTouchForTest();
            Assert.IsFalse(_gc.AutoHintVisible, "dokununca söner");
            Assert.IsFalse(_gc.Board.IdleHintVisible);
            _gc.AdvanceAutoHintForTest(8.5f);
            Assert.IsTrue(_gc.AutoHintVisible, "yeniden 8 sn boşta: tekrar");
            Assert.AreEqual(2, _sink.Count("auto_hint"));

            // Kart açıkken çalışmaz.
            _gc.SimulateTouchForTest();
            _gc.OpenPauseForCapture();
            _gc.AdvanceAutoHintForTest(9f);
            Assert.IsFalse(_gc.AutoHintVisible, "duraklatma kartı açıkken yok");
            _gc.Hud.HidePanel();

            // 21+ bölümde otomatik ipucu yok (eski hatırlatma kalır).
            _gc.StartLevel(29);
            _gc.Hud.HideRuleCard(false);
            yield return WaitStable();
            _gc.AdvanceAutoHintForTest(9f);
            Assert.IsFalse(_gc.AutoHintVisible, "30. bölümde otomatik ipucu yok");
            Assert.AreEqual(2, _sink.Count("auto_hint"));
        }

        [UnityTest]
        public IEnumerator AutoHint_NotDuringTutorialTour()
        {
            PlayerPrefs.DeleteKey("katkat.tour." + LevelCatalog.Load().IdAt(0)); // önceki testte kazanılan tur yeniden açılsın
            GameController.ToursOverride = true; // toplu çalıştırmada turlar varsayılan kapalı
            try
            {
                yield return Load(0);
                yield return WaitStable();
                Assert.IsTrue(_gc.TourActive, "1. bölümde öğretici tur açık");
                _gc.AdvanceAutoHintForTest(10f);
                Assert.IsFalse(_gc.AutoHintVisible, "öğretici tur açıkken otomatik ipucu yok");
                Assert.AreEqual(0, _sink.Count("auto_hint"));
            }
            finally { GameController.ToursOverride = null; }
        }

        // ---- 2026-12-01: 2 su ve 3 torba öğretici; 4–10 koçluk ------------------------------------------------------

        /// <summary>2. bölüm su, 3. bölüm torba: yönlendirmeli tur açık, kural kartı yok, tur sürerken süre işlemez.</summary>
        [UnityTest]
        public IEnumerator Tutorial_Level2Water_Level3Bag_Guided_TimerHeld()
        {
            GameController.ToursOverride = true;
            try
            {
                foreach (int idx in new[] { 1, 2 })
                {
                    PlayerPrefs.DeleteKey("katkat.tour." + LevelCatalog.Load().IdAt(idx));
                    yield return Load(idx);
                    yield return WaitStable();
                    if (idx == 1) Assert.IsTrue(_gc.WaterLevel, "2. bölüm su"); else Assert.IsTrue(_gc.BucketLevel, "3. bölüm torba");
                    Assert.IsTrue(_gc.TourActive, "yönlendirmeli tur");
                    Assert.IsFalse(_gc.Hud.RuleCardOpen, "yazı kartı yerine adım adım tur");
                    float t0 = _gc.TimeLeft;
                    yield return new WaitForSeconds(1.2f);
                    Assert.AreEqual(t0, _gc.TimeLeft, 0.001f, "tur sürerken süre durur");
                    // Turdaki ilk adım dışındaki gönderim reddedilir (yönlendirme dokunuşla başlar).
                    var first = _gc.Catalog.Levels[idx].Solution[0];
                    Assert.AreEqual("tap", first.Type);
                    _gc.OnCellPressed(first.X, first.Y);
                    yield return WaitStable();
                    Assert.IsTrue(_gc.TourActive, "ilk gönderime kadar tur sürer");
                }
            }
            finally { GameController.ToursOverride = null; }
        }

        /// <summary>5. bölüm (normal): ilk hamlede hatırlatma 7 sn boşta kalınca çıkar (2026-12-02: 1 → 7 sn, önce oyuncu kendisi arasın).</summary>
        [UnityTest]
        public IEnumerator Coach_Level5_LeadHintImmediate()
        {
            GameController.ToursOverride = true;
            try
            {
                yield return Load(4);
                yield return WaitStable();
                Assert.IsFalse(_gc.BucketLevel || _gc.WaterLevel, "5. bölüm artık normal");
                Assert.IsFalse(_gc.TourActive);
                _gc.SimulateTouchForTest();
                _gc.AdvanceAutoHintForTest(EarlyHelp.CoachLeadDelay - 1f);
                Assert.IsFalse(_gc.AutoHintVisible, "7 sn dolmadan hatırlatma yok");
                _gc.AdvanceAutoHintForTest(1.5f);
                Assert.IsTrue(_gc.AutoHintVisible, "ilk hamle hatırlatması 7 sn sonra");
            }
            finally { GameController.ToursOverride = null; }
        }

        /// <summary>4–10: roket/Prizma doğunca hemen kullandırılır (yalnız gösterilen yuva ve hedef).</summary>
        [UnityTest]
        public IEnumerator Coach_Level4_SpecialForcedUse()
        {
            GameController.ToursOverride = true;
            try
            {
                yield return Load(3);
                yield return WaitStable();
                // Kayıtlı çözümü ilk "use" adımına kadar oyna: o adımdan önce tepsiye güç gelmiş olmalı.
                var sol = _gc.Catalog.Levels[3].Solution;
                int i = 0;
                while (i < sol.Count && sol[i].Type == "tap")
                {
                    _gc.OnCellPressed(sol[i].X, sol[i].Y);
                    yield return WaitStable();
                    i++;
                    if (_gc.CoachUsePending) break;
                }
                Assert.IsTrue(_gc.CoachUsePending, "özel taş doğunca zorunlu kullanım");
                Assert.IsTrue(_gc.TourActive);
                var target = _gc.CoachTarget.Value;
                int moves = _gc.Session.State.MovesLeft;
                // Başka bir hücreye dokunuş reddedilir.
                var b = _gc.Session.State.Board;
                for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (b[x, y].Active && (x != target.X || y != target.Y)) { _gc.OnCellPressed(x, y); y = b.Height; break; }
                Assert.AreEqual(moves, _gc.Session.State.MovesLeft, "başka dokunuş kabul edilmez");
                int slot = _gc.Session.State.Tray.Count - 1;
                _gc.PressTraySlot(slot);
                _gc.OnCellPressed(target.X, target.Y);
                yield return WaitStable();
                Assert.IsFalse(_gc.CoachUsePending, $"kullanıldı (tepsi {_gc.Session.State.Tray.Count}, hamle {_gc.Session.State.MovesLeft}->{moves}, hedef {target.X},{target.Y}, yeni hedef {_gc.CoachTarget})");
                Assert.IsFalse(_gc.TourActive, "tur kapandı");
            }
            finally { GameController.ToursOverride = null; }
        }

        // ---- 4) Yeni oyuncu doğrudan 1. bölüme ----------------------------------------------------------------------

        /// <summary>2026-12-01 (kullanıcı: "ilk bölümde öğretici yok"): açılışta doğrudan 1. bölüme girince yönlendirme halkası görünür.</summary>
        [UnityTest]
        public IEnumerator Ftue_NewPlayer_Level1ShowsTutorialGuide()
        {
            PlayerPrefs.DeleteKey("katkat.tour." + LevelCatalog.Load().IdAt(0));
            GameController.FtueDirectForce = true;
            GameController.ToursOverride = true;
            try
            {
                yield return Load(-1);
                Assert.AreEqual(0, _gc.LevelIndex, "yeni oyuncu: doğrudan 1. bölüm");
                float limit = Time.realtimeSinceStartup + 5f;
                while (!_gc.TourOverlayVisible && Time.realtimeSinceStartup < limit) yield return null;
                Assert.IsTrue(_gc.TourActive, "1. bölümde tur açık");
                Assert.IsTrue(_gc.TourOverlayVisible, "yönlendirme halkası ekranda");
            }
            finally { GameController.ToursOverride = null; }
        }

        [UnityTest]
        public IEnumerator Ftue_NewPlayer_OpensLevel1Directly_WinContinueOpensLevel2()
        {
            GameController.FtueDirectForce = true;
            yield return Load(-1);
            Assert.AreEqual(0, _gc.LevelIndex, "yeni oyuncu: doğrudan 1. bölüm");
            Assert.AreNotEqual(GameController.Phase.Loading, _gc.CurrentPhase, "bölüm açık (ana sayfa değil)");
            Assert.IsFalse(_gc.Menu.IsMapShown);
            Assert.AreEqual(1, _sink.Count("ftue_direct_level"));
            Assert.AreEqual(1, _sink.Last("ftue_direct_level")["level_number"]);

            _gc.Board.Director.TimeScale = 8f;
            foreach (var step in _gc.Catalog.Levels[0].Solution) { _gc.PlayStep(step); yield return WaitStable(); }
            yield return WaitCelebration();
            Assert.AreEqual(GameStatus.Won, _gc.Session.State.Status);
            Assert.IsTrue(_gc.Hud.PanelOpen, "zafer kartı");
            yield return new WaitForSeconds(1f);
            _gc.Hud.Panel.Press(0); // Devam
            yield return null;
            Assert.AreEqual(1, _gc.LevelIndex, "Devam doğrudan 2. bölüm");
            Assert.IsFalse(_gc.Menu.IsMapShown);
        }

        [UnityTest]
        public IEnumerator Ftue_LeftLevel1Unfinished_ReopensLevel1()
        {
            GameController.FtueDirectForce = true;
            // Önceki açılışta 1. bölüm denenmiş ama bitmemiş: kayıtta tamamlanan yok.
            yield return Load(-1, dir => { var s = new KatKat.Save.SaveService(dir); s.Data.meta.attemptedLevels.Add("x"); s.Save(); });
            Assert.AreEqual(0, _gc.LevelIndex);
            Assert.IsFalse(_gc.Menu.IsMapShown, "yine doğrudan 1. bölüm");
        }

        [UnityTest]
        public IEnumerator Ftue_Level1Done_OpensHome()
        {
            GameController.FtueDirectForce = true;
            var id = LevelCatalog.Load().IdAt(0);
            yield return Load(-1, dir => { var s = new KatKat.Save.SaveService(dir); s.Data.completed.Add(id); s.Data.highestUnlocked = 1; s.Save(); });
            Assert.IsTrue(_gc.Menu.IsMapShown, "1. bölümü bitirmiş oyuncu: ana sayfa (harita)");
            Assert.AreEqual(0, _sink.Count("ftue_direct_level"));
        }
    }
}
