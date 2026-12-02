using KatKat.Meta;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>İlk bölüm yardımlarının kuralları (2026-11-30; <see cref="EarlyHelp"/>).</summary>
    public class EarlyHelpTests
    {
        [Test]
        public void FreeMoves_OnlyLevels1To20_OutOfMoves_OncePerAttempt_MainLevelsOnly()
        {
            for (int n = 1; n <= 20; n++) Assert.IsTrue(EarlyHelp.CanOfferFreeMoves(true, n, true, false), "bölüm " + n);
            Assert.IsFalse(EarlyHelp.CanOfferFreeMoves(true, 21, true, false), "21. bölümde yok");
            Assert.IsFalse(EarlyHelp.CanOfferFreeMoves(true, 0, true, false));
            Assert.IsFalse(EarlyHelp.CanOfferFreeMoves(true, 5, true, true), "aynı denemede ikinci kez yok");
            Assert.IsFalse(EarlyHelp.CanOfferFreeMoves(true, 5, false, false), "hamle bitmesi dışındaki kayıpta yok");
            Assert.IsFalse(EarlyHelp.CanOfferFreeMoves(false, 5, true, false), "günlük/deneme/torba/su bölümünde yok");
            Assert.AreEqual(5, EarlyHelp.FreeMoves);
        }

        /// <summary>2026-12-02 (kullanıcı: "Son yaptığımız hatırlatıcıları kaldıralım"): otomatik ipucu ve koçluk kapalı.</summary>
        [Test]
        public void AutoHint_And_Coach_Off()
        {
            for (int n = 1; n <= 30; n++)
            {
                Assert.IsFalse(EarlyHelp.AutoHintOn(true, n));
                Assert.AreEqual(0, EarlyHelp.CoachLeadMoves(n));
                Assert.IsFalse(EarlyHelp.CoachForceSpecial(n));
                Assert.IsFalse(EarlyHelp.CoachNudgeSpecial(n));
            }
        }

        [Test]
        public void Chest_Levels3_5_7_10_Contents()
        {
            CollectionAssert.AreEqual(new[] { 3, 5, 7, 10 }, EarlyHelp.ChestLevels);
            Assert.AreEqual(1, EarlyHelp.ChestFor(3).Count);
            Assert.AreEqual(2, EarlyHelp.ChestFor(5).Count);
            Assert.AreEqual(2, EarlyHelp.ChestFor(7).Count);
            Assert.AreEqual(3, EarlyHelp.ChestFor(10).Count);
            foreach (int n in new[] { 1, 2, 4, 6, 8, 9, 11, 20, 30 }) Assert.AreEqual(0, EarlyHelp.ChestFor(n).Count, "bölüm " + n);
            Assert.AreEqual("moves,recolor,bomb", EarlyHelp.ItemsKey(EarlyHelp.ChestFor(10)));
        }

        [Test]
        public void Chest_GrantsBoostersOnce_MarksSave_NotOnReplay()
        {
            var m = new MetaSave();
            Assert.IsTrue(EarlyHelp.ChestDue(m, true, 5, false));
            var got = EarlyHelp.GrantChest(m, 5);
            CollectionAssert.AreEqual(new[] { Booster.Moves, Booster.Recolor }, got);
            Assert.AreEqual(1, m.boostMoves);
            Assert.AreEqual(1, m.boostRecolor);
            Assert.AreEqual(0, m.boostBomb);
            CollectionAssert.Contains(m.rewardChests, "5");
            Assert.IsTrue(EarlyHelp.ChestClaimed(m, 5));

            // Tekrar: verilmez, cüzdan değişmez.
            Assert.IsFalse(EarlyHelp.ChestDue(m, true, 5, false));
            Assert.AreEqual(0, EarlyHelp.GrantChest(m, 5).Count);
            Assert.AreEqual(1, m.boostMoves);

            // Daha önce bitirilmiş (eski kayıt) bölümü yeniden kazanmak sandık vermez; normal dışı bölüm de vermez.
            Assert.IsFalse(EarlyHelp.ChestDue(m, true, 7, true));
            Assert.IsFalse(EarlyHelp.ChestDue(m, false, 7, false));
            Assert.IsFalse(EarlyHelp.ChestDue(m, true, 4, false), "sandıksız bölüm");

            // Bütün sandıklar: toplam 8 güçlendirici.
            var all = new MetaSave();
            foreach (int n in EarlyHelp.ChestLevels) EarlyHelp.GrantChest(all, n);
            Assert.AreEqual(3, all.boostMoves);
            Assert.AreEqual(3, all.boostRecolor);
            Assert.AreEqual(2, all.boostBomb);
            Assert.AreEqual(4, all.rewardChests.Count);
        }

        [Test]
        public void Chest_SaveMark_SurvivesSanitizeAndCloudMerge()
        {
            var old = new MetaSave { rewardChests = null };
            old.Sanitize();
            Assert.IsNotNull(old.rewardChests, "eski kayıt: boş liste");

            var local = new MetaSave();
            EarlyHelp.GrantChest(local, 3);
            var cloud = new MetaSave();
            EarlyHelp.GrantChest(cloud, 5);
            Wallet.MergeInto(cloud, local);
            CollectionAssert.AreEquivalent(new[] { "3", "5" }, cloud.rewardChests, "birleşim: iki cihazdaki sandık işaretleri");
            Assert.IsFalse(EarlyHelp.ChestDue(cloud, true, 3, false));
        }
    }
}
