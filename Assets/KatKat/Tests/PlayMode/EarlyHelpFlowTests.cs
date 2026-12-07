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


        // ---- 3) Otomatik ipucu --------------------------------------------------------------------------------------

        /// <summary>2026-12-02 (kullanıcı: "Son yaptığımız hatırlatıcıları kaldıralım"): boşta kalınca kendiliğinden ipucu yok.</summary>
        [UnityTest]
        public IEnumerator NoAutomaticHints_WhenIdle()
        {
            foreach (int idx in new[] { 4, 14, 29 })
            {
                yield return Load(idx);
                yield return WaitStable();
                _gc.Hud.HideRuleCard(false);
                _gc.SimulateTouchForTest();
                _gc.AdvanceAutoHintForTest(30f);
                Assert.IsFalse(_gc.AutoHintVisible, $"{idx + 1}. bölüm: otomatik ipucu yok");
                Assert.IsFalse(_gc.IdleHintShown, $"{idx + 1}. bölüm: boşta grup gösterimi yok");
                Assert.IsFalse(_gc.Board.IdleHintVisible);
            }
            Assert.AreEqual(0, _sink.Count("auto_hint"));
        }


        // ---- 2026-12-02: ilk 10 bölümde su/torba yok; ilk su (19) ve ilk torba (15) tek seferlik öğretim -----------------



        /// <summary>2026-12-02: özel taş kazanılınca zorunlu kullanım ve hatırlatma yok.</summary>
        [UnityTest]
        public IEnumerator Coach_Removed_NoForcedSpecialUse()
        {
            GameController.ToursOverride = true;
            try
            {
                yield return Load(3);
                yield return WaitStable();
                var sol = _gc.Catalog.Levels[3].Solution;
                for (int i = 0; i < sol.Count && sol[i].Type == "tap"; i++)
                {
                    _gc.OnCellPressed(sol[i].X, sol[i].Y);
                    yield return WaitStable();
                    Assert.IsFalse(_gc.CoachUsePending, "zorunlu kullanım yok");
                }
                Assert.IsFalse(_gc.TourActive || _gc.TourOverlayVisible);
            }
            finally { GameController.ToursOverride = null; }
        }

        // ---- 4) Yeni oyuncu doğrudan 1. bölüme ----------------------------------------------------------------------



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
