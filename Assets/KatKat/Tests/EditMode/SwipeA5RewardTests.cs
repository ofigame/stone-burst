using KatKat.Meta;
using KatKat.Save;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// Master V2 A5 kabul testleri (17_ACCEPTANCE A5, 07_REWARDS, D7): ilk kazanma, tekrar, milestone, hazine, sandık ritmi,
    /// aynı işlemin tek ödemesi, bekleyen sunum ve çökme sonrası (kayıttan yeniden yükleme) tekrar ödeme olmaması, çevrimdışı
    /// birleşim; blok indirme ilerlemesinin değişmemesi.
    /// </summary>
    public sealed class SwipeA5RewardTests
    {
        private static MetaSave Meta(int ingots = 100) { var m = new MetaSave { ingots = ingots }; m.Sanitize(); return m; }

        [Test]
        public void FirstWin_PaysBasePlusStars_ReplayPaysNothing_StarsOnlyRise()
        {
            var m = Meta();
            var g = SwipeRewards.Grant(m, 1, 2, 0, "a1");
            Assert.IsTrue(g.Applied && g.FirstWin);
            Assert.AreEqual(30 + 2 * 5, g.Gold);
            Assert.AreEqual(140, m.ingots);
            Assert.AreEqual(2, m.swipe.StarsFor(1));

            var r = SwipeRewards.Grant(m, 1, 3, 0, "a2");
            Assert.IsTrue(r.Applied);
            Assert.IsFalse(r.FirstWin);
            Assert.AreEqual(0, r.Gold, "tekrar kazanmada altın yok");
            Assert.AreEqual(140, m.ingots);
            Assert.AreEqual(3, m.swipe.StarsFor(1), "yıldız farkı güncellenir");

            SwipeRewards.Grant(m, 1, 1, 0, "a3");
            Assert.AreEqual(3, m.swipe.StarsFor(1), "yıldız düşmez");
            Assert.AreEqual(1, m.swipe.firstWins);
        }

        [Test]
        public void SameTransaction_PaysOnce()
        {
            var m = Meta(0);
            var a = SwipeRewards.Grant(m, 4, 3, 0, "x");
            var b = SwipeRewards.Grant(m, 4, 3, 0, "x");
            Assert.IsTrue(a.Applied);
            Assert.IsFalse(b.Applied);
            Assert.AreEqual(45, m.ingots);
            Assert.AreEqual(1, m.swipe.pending.Count);
            Assert.AreEqual(1, m.swipe.ledger.Count);
        }

        [Test]
        public void Milestone_And_Treasure_OnFirstWinOnly()
        {
            var m = Meta(0);
            var g = SwipeRewards.Grant(m, 10, 1, 2, "a");
            Assert.IsTrue(g.Milestone);
            Assert.AreEqual(30 + 5 + 50 + 2 * 10, g.Gold);
            var r = SwipeRewards.Grant(m, 10, 3, 2, "b");
            Assert.AreEqual(0, r.Gold);
            Assert.IsFalse(SwipeRewards.Grant(m, 11, 1, 0, "c").Milestone);
        }

        [Test]
        public void ChestRhythm_3_5_7_10_ThenEvery10()
        {
            var c = SwipeRewards.Default;
            var expect = new[] { 3, 5, 7, 10, 20, 30, 40 };
            for (int k = 1; k <= 45; k++)
                Assert.AreEqual(System.Array.IndexOf(expect, k) >= 0, SwipeRewards.IsChestWin(c, k), $"ilk kazanma {k}");

            var m = Meta(0);
            int chests = 0, hammer = 0;
            for (int lv = 1; lv <= 12; lv++)
            {
                var g = SwipeRewards.Grant(m, lv, 1, 0, "t" + lv);
                if (g.Chest) { chests++; hammer += g.ChestHammer; Assert.AreEqual(50, g.ChestGold); }
            }
            Assert.AreEqual(4, chests);
            Assert.AreEqual(4, m.swipe.hammer);
            // Tekrar kazanma ilk kazanma sırasını ilerletmez, sandık vermez.
            for (int k = 0; k < 10; k++) Assert.IsFalse(SwipeRewards.Grant(m, 3, 3, 0, "r" + k).Chest);
            Assert.AreEqual(12, m.swipe.firstWins);
        }

        [Test]
        public void Pending_SurvivesCrash_ReplayAnimationNeverPaysAgain()
        {
            var d = new SaveData();
            d.meta.Sanitize();
            d.meta.ingots = 7;
            var g = SwipeRewards.Grant(d.meta, 2, 3, 0, "crash");
            int afterPay = d.meta.ingots;
            Assert.AreEqual(7 + 45, afterPay);

            // Çökme: kayıt diske yazılmış, sunum görülmemiş. Yeniden açılış = JSON'dan yükleme.
            var json = JsonUtility.ToJson(d);
            var re = JsonUtility.FromJson<SaveData>(json);
            re.meta.Sanitize();
            Assert.AreEqual(afterPay, re.meta.ingots, "bakiye doğru");
            Assert.AreEqual(1, re.meta.swipe.pending.Count, "sunum yeniden oynatılır");
            Assert.AreEqual(g.Key, re.meta.swipe.pending[0].key);
            // Aynı deneme kimliğiyle kazanım tekrar bildirilirse (örn. sonuç olayı ikinci kez) ödeme yok.
            Assert.IsFalse(SwipeRewards.Grant(re.meta, 2, 3, 0, "crash").Applied);
            Assert.IsTrue(SwipeRewards.Presented(re.meta, g.Key));
            Assert.AreEqual(0, re.meta.swipe.pending.Count);
            Assert.AreEqual(afterPay, re.meta.ingots, "animasyon ödeme yapmaz");
        }

        [Test]
        public void OfflineMerge_KeepsBothSides_NoDeletion()
        {
            var cloud = Meta(200);
            SwipeRewards.Grant(cloud, 1, 3, 0, "c1");
            SwipeRewards.Grant(cloud, 2, 1, 0, "c2");
            var local = Meta(100);
            SwipeRewards.Grant(local, 1, 2, 0, "l1");
            SwipeRewards.Grant(local, 2, 3, 0, "l2");
            SwipeRewards.Grant(local, 3, 2, 0, "l3");
            Wallet.MergeInto(cloud, local);
            var s = cloud.swipe;
            Assert.IsTrue(s.IsDone(1) && s.IsDone(2) && s.IsDone(3));
            Assert.AreEqual(3, s.StarsFor(1));
            Assert.AreEqual(3, s.StarsFor(2));
            Assert.AreEqual(2, s.StarsFor(3));
            Assert.AreEqual(5, s.ledger.Count);
            Assert.AreEqual(3, s.firstWins);
            Assert.AreEqual(4, s.NextLevel);
            // Birleşimden sonra aynı işlemler yeniden ödeme üretmez.
            int gold = cloud.ingots;
            Assert.IsFalse(SwipeRewards.Grant(cloud, 3, 2, 0, "l3").Applied);
            Assert.AreEqual(gold, cloud.ingots);
        }

        [Test]
        public void SwipeProgress_DoesNotTouchBlockDropProgress()
        {
            var d = new SaveData();
            d.meta.Sanitize();
            d.completed.Add("lv-1");
            d.starIds.Add("lv-1"); d.starCounts.Add(2);
            d.highestUnlocked = 1;
            SwipeRewards.Grant(d.meta, 1, 3, 0, "z");
            SwipeRewards.Grant(d.meta, 2, 3, 0, "z2");
            Assert.AreEqual(1, d.completed.Count);
            Assert.AreEqual(2, d.StarsFor("lv-1"));
            Assert.AreEqual(1, d.highestUnlocked);
            Assert.AreEqual(3, d.meta.swipe.NextLevel);
        }

        [Test]
        public void OldSave_WithoutSwipeSection_Sanitizes()
        {
            var re = JsonUtility.FromJson<SaveData>("{\"saveVersion\":3,\"meta\":{\"ingots\":5}}");
            re.meta.swipe = null;
            re.meta.Sanitize();
            Assert.IsNotNull(re.meta.swipe);
            Assert.AreEqual(1, re.meta.swipe.NextLevel);
            Assert.AreEqual(5, re.meta.ingots);
        }
    }
}
