using System.IO;
using KatKat.Core;
using KatKat.Game.Ads;
using KatKat.Meta;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>v12 reklam kuralları (kullanıcı, 2026-11-08; docs/v12/PLAN.md §1).</summary>
    public class AdsTests
    {
        private static string Bits(int n, params int[] on)
        {
            var c = new string('0', n).ToCharArray();
            foreach (int i in on) c[i - 1] = '1';
            return new string(c);
        }

        [Test]
        public void AdConsent_FollowsPlayersChoice()
        {
            // 2026-12-29: reklam ölçümü izni oyuncunun onayına bağlı; belirsizlikte hep kapalı.
            string google = Bits(800, 755), all = "1111111111";
            var none = default(AdConsent.State);
            var full = new AdConsent.State(true, true, true);
            Assert.AreEqual(full, AdConsent.Decide(AdConsent.Form.NotRequired, null, null), "AB dışı");
            Assert.AreEqual(none, AdConsent.Decide(AdConsent.Form.NotRequired, null, null, false), "iOS'ta ATT izni yok");
            Assert.AreEqual(none, AdConsent.Decide(AdConsent.Form.Unknown, all, google));
            Assert.AreEqual(none, AdConsent.Decide(AdConsent.Form.Required, all, google), "form yanıtlanmadı");
            Assert.AreEqual(full, AdConsent.Decide(AdConsent.Form.Obtained, all, google), "kabul");
            Assert.AreEqual(none, AdConsent.Decide(AdConsent.Form.Obtained, "0000000000", google), "ret");
            Assert.AreEqual(none, AdConsent.Decide(AdConsent.Form.Obtained, all, Bits(800, 754)), "Google onaylanmadı");
            Assert.AreEqual(none, AdConsent.Decide(AdConsent.Form.Obtained, "", ""), "kayıt boş");
            Assert.AreEqual(none, AdConsent.Decide(AdConsent.Form.Obtained, null, null), "kayıt yok");
            Assert.AreEqual(new AdConsent.State(true, true, false), AdConsent.Decide(AdConsent.Form.Obtained, Bits(10, 1, 7), google), "yalnız ölçüm");
            Assert.AreEqual(new AdConsent.State(true, false, true), AdConsent.Decide(AdConsent.Form.Obtained, Bits(10, 1, 3, 4), google));
        }

        [Test]
        public void Interstitial_FromLevel8_EveryThreeLevels_150s_NotAfterRewarded()
        {
            // 2026-11-26 (kullanıcı: "hem oyuncuyu boğmayalım hem de para kazanalım"): ilk 7 bölüm yok, 3 bölümde bir, 150 sn,
            // ödüllüden sonra 90 sn.
            var p = new InterstitialPolicy(new AdConfig { InterstitialEveryLevels = 3, InterstitialMinSeconds = 150f, InterstitialAfterRewardedSeconds = 90f });
            for (int lv = 1; lv <= 7; lv++) { p.LevelCompleted(lv); Assert.IsFalse(p.ShouldShow(lv, 1000), $"bölüm {lv}"); }
            p.LevelCompleted(8); p.LevelCompleted(9);
            Assert.IsFalse(p.ShouldShow(9, 1000), "8. bölümden beri yalnız 2 bölüm");
            p.LevelCompleted(10);
            Assert.IsTrue(p.ShouldShow(10, 1000));
            p.Shown(1000);
            for (int lv = 11; lv <= 13; lv++) p.LevelCompleted(lv);
            Assert.IsFalse(p.ShouldShow(13, 1100), "150 sn dolmadı");
            Assert.IsTrue(p.ShouldShow(13, 1151));
            p.RewardedShown(1100);
            Assert.IsFalse(p.ShouldShow(13, 1151), "ödüllüden 90 sn geçmedi");
            Assert.IsTrue(p.ShouldShow(13, 1191));
        }

        [Test]
        public void Interstitial_SessionCap()
        {
            var p = new InterstitialPolicy(new AdConfig { InterstitialSessionCap = 2, InterstitialMinSeconds = 0, InterstitialEveryLevels = 1 });
            double t = 0;
            for (int i = 0; i < 2; i++) { p.LevelCompleted(20); Assert.IsTrue(p.ShouldShow(20, t)); p.Shown(t); t += 1; }
            p.LevelCompleted(20);
            Assert.IsFalse(p.ShouldShow(20, t));
        }

        [Test]
        public void ShippedAdConfig_Parses()
        {
            var res = Path.GetDirectoryName(ProductionLevelTests.LevelsDir());
            var c = AdConfig.Parse(File.ReadAllText(Path.Combine(res, "Ads", "ad_config.json")));
            Assert.AreEqual(5f, c.SearchSeconds);
            Assert.AreEqual(2, c.ExtraMoves); // 2026-11-29: +2 hamle
            Assert.AreEqual(1, c.ExtraMovesPerLevel);
            Assert.AreEqual(11, c.InterstitialFirstLevel); // 2026-12-31: 11. bölüm, sonra 5'te bir, ≥180 sn, ödüllüden sonra 240 sn
            Assert.AreEqual(5, c.InterstitialEveryLevels);
            Assert.AreEqual(180f, c.InterstitialMinSeconds);
            Assert.AreEqual(240f, c.InterstitialAfterRewardedSeconds);
            Assert.AreEqual(6, c.InterstitialSessionCap);
        }

        [Test]
        public void GrantMoves_RevivesOutOfMoves_KeepsUndoConsistent()
        {
            var s = new LevelState { Board = new BoardState(1, 1), MovesLeft = 0, Status = GameStatus.LostOutOfMoves };
            var session = new GameSession(s);
            Assert.IsTrue(session.GrantMoves(3));
            Assert.AreEqual(3, session.State.MovesLeft);
            Assert.AreEqual(GameStatus.Idle, session.State.Status);
            var stuck = new GameSession(new LevelState { Board = new BoardState(1, 1), Status = GameStatus.LostNoLegalMoves });
            Assert.IsFalse(stuck.GrantMoves(3), "hamle yok kaybında ek hamle işe yaramaz");
        }

        [Test]
        public void Zpe_Retract_UndoesAdd()
        {
            var meta = new MetaSave();
            var a = new ZpeRecord { levelId = "x", success = true, firstAttempt = true, movesUsed = 4, moveLimit = 10, seconds = 20 };
            Zpe.Add(meta, a);
            double sum = meta.zpeSum;
            var lost = new ZpeRecord { levelId = "y", success = false, movesUsed = 10, moveLimit = 10 };
            Zpe.Add(meta, lost);
            Zpe.Retract(meta, lost);
            Assert.AreEqual(1, meta.zpeGames);
            Assert.AreEqual(sum, meta.zpeSum, 1e-9);
            CollectionAssert.DoesNotContain(meta.zpeHistory, lost);
        }

        [Test]
        public void RankStars_BestWithoutAds()
        {
            var meta = new MetaSave();
            RankStars.Record(meta, "level_001", 1);
            RankStars.Record(meta, "level_001", 3);
            RankStars.Record(meta, "level_001", 2);
            RankStars.Record(meta, "level_002", 2);
            Assert.AreEqual(3, RankStars.For(meta, "level_001"));
            Assert.AreEqual(5, RankStars.Total(meta));
        }

        [Test]
        public void Tape_Interstitial_At11_ThenEvery5()
        {
            // 2026-12-31 kullanıcı ("reklamlar 11. bölümde gelsin"): ilk 10 bölümde hiç yok, sonra 5'te bir; süre korumaları ayrıca (TimeOk).
            foreach (int k in new[] { 11, 16, 21, 26, 496 }) Assert.IsTrue(KatKat.Game.GameController.TapeAdAfter(k), "bölüm " + k);
            foreach (int k in new[] { 1, 5, 6, 9, 10, 12, 15, 500 }) Assert.IsFalse(KatKat.Game.GameController.TapeAdAfter(k), "bölüm " + k);
        }

        [Test]
        public void Interstitial_TimeOk_RespectsGaps()
        {
            var p = new InterstitialPolicy(new AdConfig { InterstitialMinSeconds = 120f, InterstitialAfterRewardedSeconds = 180f });
            Assert.IsTrue(p.TimeOk(1000));
            p.Shown(1000);
            Assert.IsFalse(p.TimeOk(1100));
            Assert.IsTrue(p.TimeOk(1121));
            p.RewardedShown(1200);
            Assert.IsFalse(p.TimeOk(1350));
            Assert.IsTrue(p.TimeOk(1381));
        }

        [Test]
        public void Tape_AdDailyCaps()
        {
            Assert.AreEqual(3, KatKat.Game.GameController.AdDailyCap(KatKat.Game.GameController.AdTapeTool));
            Assert.AreEqual(10, KatKat.Game.GameController.AdDailyCap(KatKat.Game.GameController.AdTapeWinGold));
            Assert.AreEqual(10, KatKat.Game.GameController.AdDailyCap(KatKat.Game.GameController.AdAquaDouble));
            Assert.AreEqual(0, KatKat.Game.GameController.AdDailyCap(KatKat.Game.GameController.AdTapeMoves));
            Assert.AreEqual(8, KatKat.Game.GameController.AdDailyCap(KatKat.Game.GameController.AdTapeWinRi));
        }

        /// <summary>2026-12-31 kullanıcı: "sb gold miktarlarını ölçülü yapalım". Sandık, akvaryum ve reklam hiç alınmasa da yapılar eşiğinde kurulabilir.</summary>
        [Test]
        public void Gold_BuildsNeverWait()
        {
            int gold = 0, spent = 0, earned = 0, at = 0;
            var order = KatKat.UI.MapArt.Order;
            for (int k = 1; k <= 500; k++)
            {
                int w = KatKat.Game.GameController.TapeGoldFor(k); gold += w; earned += w;
                while (at < order.Length && KatKat.UI.MapArt.Projects[order[at]].level <= k)
                {
                    var p = KatKat.UI.MapArt.Projects[order[at++]];
                    Assert.GreaterOrEqual(gold, p.gold, p.id + " bölüm " + k); gold -= p.gold; spent += p.gold;
                }
            }
            Assert.AreEqual(order.Length, at);
            Assert.LessOrEqual(earned, spent * 5 / 4, "bölüm ödülü yapı bedellerini çok aşmasın");
        }

        [Test]
        public void Tape_RewardedInterstitial_NextLevelAfterInterstitial()
        {
            // 2026-12-31: kendiliğinden başlayan ödüllü reklam kapalı; açılırsa geçiş reklamından bir sonraki bölümde.
            for (int k = 1; k <= 500; k++) Assert.IsFalse(KatKat.Game.GameController.TapeRiAfter(k), "kapalı " + k);
            KatKat.Game.GameController.TapeAutoRewarded = true;
            try
            {
            foreach (int k in new[] { 12, 17, 22, 497 }) Assert.IsTrue(KatKat.Game.GameController.TapeRiAfter(k), "bölüm " + k);
            foreach (int k in new[] { 1, 7, 11, 13, 16 }) Assert.IsFalse(KatKat.Game.GameController.TapeRiAfter(k), "bölüm " + k);
            for (int k = 1; k <= 500; k++)
                Assert.IsFalse(KatKat.Game.GameController.TapeRiAfter(k) && KatKat.Game.GameController.TapeAdAfter(k), "çakışma " + k);
            }
            finally { KatKat.Game.GameController.TapeAutoRewarded = false; }
        }

        [Test]
        public void Interstitial_FullScreenShown_StartsGapOnly()
        {
            var p = new InterstitialPolicy(new AdConfig { InterstitialMinSeconds = 90f, InterstitialAfterRewardedSeconds = 180f });
            p.FullScreenShown(1000);
            Assert.IsFalse(p.TimeOk(1080));
            Assert.IsTrue(p.TimeOk(1091));
            Assert.AreEqual(0, p.ShownThisSession);
        }
    }
}
