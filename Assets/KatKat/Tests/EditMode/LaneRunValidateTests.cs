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

        private static RunCourse BranchCourse(bool blockBranch)
        {
            // Ana yol 60. m'de üç şeritte kapalı; sağ şeritten 30–90 m arası ayrılan güzergâh tek çıkış.
            var c = new RunCourse { Speed = 9.4f };
            c.Seg(130);
            c.Branches.Add(new RunBranch { Id = 1, Lane = 2, S0 = 30f, S1 = 90f });
            c.Add(RunItemKind.Block, 60f, 0, lane2: 2);
            c.Pattern(RunStarPattern.RiskPath, 55f, 2, 5, track: 1);
            if (blockBranch) { c.Add(RunItemKind.Block, 62f, 2); var it = c.Items[c.Items.Count - 1]; it.Track = 1; c.Items[c.Items.Count - 1] = it; }
            return c;
        }

        [Test]
        public void Branch_IsSeparateRoute_AndLaneLocked()
        {
            var v = LaneRunValidate.Check(BranchCourse(false));
            Debug.Log("[KatKat] güzergâh: " + v);
            Assert.IsTrue(v.Solvable, "ana yol kapalıyken güzergâhtan geçilebilmeli");
            Assert.AreEqual(5, v.BestStars, "güzergâh yıldızları güzergâhta toplanır");
            // Güzergâhta kapalıyken ana yola geçilemez (şerit kilidi) → çözülemez.
            Assert.IsFalse(LaneRunValidate.Check(BranchCourse(true)).Solvable);
            // Ayna: güzergâh sola geçer, yine çözülebilir.
            var m = BranchCourse(false).Mirror();
            Assert.AreEqual(0, m.Branches[0].Lane);
            Assert.Less(m.Branches[0].Offset, 0f);
            Assert.IsTrue(LaneRunValidate.Check(m).Solvable);
        }

        [Test]
        public void Branch_JoinsSmoothly()
        {
            var b = new RunBranch { S0 = 10f, S1 = 70f };
            Assert.AreEqual(0f, b.Off(10f), 1e-4f);
            Assert.AreEqual(0f, b.Off(70f), 1e-4f);
            Assert.AreEqual(b.Offset, b.Off(40f), 1e-4f);
            // Sürekli ve türevi küçük (yumuşak adım): 0,1 m'de kayma farkı küçük.
            for (float s = 10f; s < 70f; s += 0.1f) Assert.Less(Mathf.Abs(b.Off(s + 0.1f) - b.Off(s)), 0.07f);
        }

        [Test]
        public void ObstacleDef_MaskActionWarning()
        {
            var c = new RunCourse { Speed = 10f };
            c.Add(RunItemKind.Block, 20f, 0, lane2: 1).Add(RunItemKind.LowWall, 40f, 0, lane2: 2).Add(RunItemKind.Arch, 60f, 1).Add(RunItemKind.Gate, 80f, 2, param: 2f);
            var d0 = RunObstacles.Def(c.Items[0], c.Speed);
            Assert.AreEqual(0b011, d0.LaneMask);
            Assert.AreEqual(RunAction.ChangeLane, d0.Required);
            var d1 = RunObstacles.Def(c.Items[1], c.Speed);
            Assert.AreEqual(0b111, d1.LaneMask);
            Assert.AreEqual(RunAction.Jump, d1.Required);
            Assert.AreEqual(10f * (0.8f + 0.15f + 0.3f), d1.WarningDistance, 1e-3f);
            Assert.AreEqual(RunAction.Slide, RunObstacles.Def(c.Items[2], c.Speed).Required);
            var d3 = RunObstacles.Def(c.Items[3], c.Speed);
            Assert.AreEqual(RunMove.VerticalGate, d3.Pattern);
            Assert.AreEqual(0b100, d3.LaneMask);
        }

        [Test]
        public void StarPatterns_FollowPhysics()
        {
            var c = new RunCourse { Speed = 9.4f };
            c.Pattern(RunStarPattern.JumpArc, 50f, 1, 7);
            float top = 0f;
            foreach (var it in c.Items) top = Mathf.Max(top, it.Y);
            Assert.AreEqual(7, c.Items.Count);
            Assert.That(top, Is.InRange(0.9f + LaneRunCourses.JumpApex * 0.9f, 0.9f + LaneRunCourses.JumpApex + 0.01f));
            // Zıplama yayındaki yıldızlar zıplayınca toplanabilir.
            var t = new RunCourse { Speed = 9.4f };
            t.Seg(100).Add(RunItemKind.LowWall, 50f, 0, lane2: 2).Pattern(RunStarPattern.JumpArc, 50f, 1, 5);
            Assert.AreEqual(5, LaneRunValidate.Check(t).BestStars);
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
