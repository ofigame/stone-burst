using KatKat.Meta;
using KatKat.UI;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// 2026-12-03 koşu parkuru çözülebilirlik doğrulaması (teknik belge §14, §27: "Üç şeridi kapatan hatalı kombinasyonların
    /// reddedilmesi", "Rampa ödülünün erişilebilirliği") ve rakip yarışı tablosu.
    /// </summary>
    public class LaneRunValidateTests
    {
        [Test]
        public void GreenValley_SolvableAtAllLevelsMirrorsAndPhases()
        {
            // Her doğrulama ≈6 sn: seviye × ayna, hareketlilerin faz kayması L22'de ayrıca.
            foreach (var (lv, mirror, ph) in new[] { (22, false, 0f), (22, true, 0f), (22, false, 0.33f), (22, false, 0.66f), (100, false, 0f), (300, true, 0f) })
            {
                var v = LaneRunValidate.Check(LaneRunCourses.GreenValley(lv, mirror), ph);
                Debug.Log($"[KatKat] parkur L{lv} ayna={mirror} faz={ph}: {v}");
                Assert.IsTrue(v.Solvable, $"L{lv} ayna={mirror} faz={ph}: çözülemiyor, en ileri {v.FurthestS:0.0} m");
            }
        }

        [Test]
        public void GreenValley_RareRewardsReachableAndMostStars()
        {
            var v = LaneRunValidate.Check(LaneRunCourses.GreenValley(22));
            Debug.Log("[KatKat] ödül erişimi L22: " + v + " erişilemeyen nadir: " + string.Join(",", v.RareAll.FindAll(s => !v.RareReachable.Contains(s))));
            Assert.AreEqual(v.RareAll.Count, v.RareReachable.Count, "her nadir ödül temiz bir güzergâhta alınabilmeli");
            Assert.Greater(v.BestStars, v.TotalStars * 0.6f, "yıldızların çoğu tek güzergâhta toplanabilmeli");
        }

        [Test]
        public void ThreeLaneGap_IsRejected()
        {
            var c = new RunCourse { Speed = 9.4f };
            c.Seg(40).Seg(12f, 0f, 0f, RunSurf.Gap).Seg(40);
            var v = LaneRunValidate.Check(c);
            Assert.IsFalse(v.Solvable);
            Assert.That(v.FurthestS, Is.InRange(38f, 52f));
        }

        [Test]
        public void WallThenArchTooClose_IsRejected()
        {
            // Üç şeritte alçak duvar ve hemen arkasında kemer (kutuları örtüşür): zıplayan kemere çarpar, kayan duvara.
            var c = new RunCourse { Speed = 9.4f };
            c.Seg(90);
            c.Add(RunItemKind.LowWall, 40f, 0, lane2: 2).Add(RunItemKind.Arch, 40.5f, 0, lane2: 2);
            Assert.IsFalse(LaneRunValidate.Check(c).Solvable);
        }

        [Test]
        public void ThreeLaneBlockers_NotJumpable_IsRejected()
        {
            // 2026-12-03 bulgu: tepe ≈2,33 m, eski çarpışma tepesi 2,2 m → tam zamanlamayla üstünden atlanabiliyordu.
            Assert.Greater(LaneRunCourses.BlockTop, LaneRunCourses.JumpApex + 0.3f);
            var c = new RunCourse { Speed = 9.4f };
            c.Seg(80);
            c.Add(RunItemKind.Block, 40f, 0).Add(RunItemKind.Block, 40f, 1).Add(RunItemKind.Block, 40f, 2);
            var v = LaneRunValidate.Check(c);
            Assert.IsFalse(v.Solvable);
            Assert.That(v.FurthestS, Is.InRange(36f, 41f));
        }

        [Test]
        public void JumpAndSlide_AreRequiredAndFound()
        {
            var c = new RunCourse { Speed = 9.4f };
            c.Seg(90);
            c.Add(RunItemKind.LowWall, 35f, 0, lane2: 2).Add(RunItemKind.Arch, 55f, 0, lane2: 2);
            Assert.IsTrue(LaneRunValidate.Check(c).Solvable);
        }

        [Test]
        public void RivalBoard_RankAndNeighbours()
        {
            var b = RivalBoard.FromScores("x", new[] { 100, 500, 300, 900, 700 }, i => "p" + i);
            Assert.AreEqual(new[] { 900, 700, 500, 300, 100 }, b.Scores);
            Assert.AreEqual(1, b.RankFor(1000));
            Assert.AreEqual(3, b.RankFor(600));
            Assert.AreEqual(new[] { 0, 1 }, b.Neighbours(600).ToArray()); // öndeki iki kişi
            Assert.AreEqual(new[] { 0, 1 }, b.Neighbours(950).ToArray()); // zirvede: arkadaki iki kişi
            var s = RivalBoard.Sample("level_011", 11, new[] { 600, 1000 });
            Assert.IsTrue(s.IsSample && s.Usable);
            Assert.That(s.Average, Is.InRange(600, 1000));
            Assert.AreEqual(s.Average, RivalBoard.Sample("level_011", 11, new[] { 600, 1000 }).Average, "belirlenimli");
        }
    }
}
