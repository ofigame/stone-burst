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

        private static bool Has(System.Collections.Generic.List<RunIssue> l, string code)
        {
            foreach (var i in l) if (i.Code == code && i.Level == RunIssueLevel.Error) return true;
            return false;
        }

        [Test]
        public void GreenHill_ScenarioIsValidCompleteAndDeterministic()
        {
            var c = LaneRunScenario.GreenHill(LaneRunScenario.GreenHillSeed);
            var issues = RunCourseCheck.Run(c);
            foreach (var i in issues) Debug.Log("[KatKat] Yeşil Tepe denetim: " + i);
            Assert.AreEqual(0, RunCourseCheck.Errors(issues), "doğrulanmış yedek tohum hatasız olmalı");
            float secs = c.Length / c.Speed;
            Debug.Log($"[KatKat] Yeşil Tepe {c.Length:0} m ≈{secs:0.0} sn");
            Assert.That(secs, Is.InRange(35f, 45f), "belge §28: 35–45 sn");
            // Belge §28 içerik listesi.
            var tr = new RunTrack(c.Segs);
            bool bridge = false, gap = false, up = false, down = false, curve = false;
            for (float s = 0f; s < c.Length; s += 1f)
            {
                bridge |= tr.Surf(s) == RunSurf.Bridge; gap |= tr.Surf(s) == RunSurf.Gap;
                up |= tr.SlopeDeg(s) > 8f; down |= tr.SlopeDeg(s) < -8f; curve |= Mathf.Abs(tr.Curvature(s)) > 0.01f;
            }
            Assert.IsTrue(bridge && gap && up && down && curve);
            bool ramp = false, big = false, mover = false, gate = false, m2 = false, m3 = false, fixedOb = false;
            foreach (var it in c.Items)
            {
                ramp |= it.Kind == RunItemKind.Ramp; big |= it.Kind == RunItemKind.BigRamp; mover |= it.Kind == RunItemKind.Mover; gate |= it.Kind == RunItemKind.Gate;
                m2 |= it.Kind == RunItemKind.Moves && Mathf.RoundToInt(it.Param) == 2; m3 |= it.Kind == RunItemKind.Moves && Mathf.RoundToInt(it.Param) == 3;
                fixedOb |= it.Kind == RunItemKind.Block;
            }
            Assert.IsTrue(ramp && big && mover && gate && m2 && m3 && fixedOb);
            Assert.AreEqual(1, c.Branches.Count);
            // Aynı tohum aynı parkur; farklı tohum farklı.
            var c2 = LaneRunScenario.GreenHill(LaneRunScenario.GreenHillSeed);
            Assert.AreEqual(c.Items.Count, c2.Items.Count);
            for (int i = 0; i < c.Items.Count; i++) Assert.AreEqual(c.Items[i].S, c2.Items[i].S);
            var c3 = LaneRunScenario.GreenHill(LaneRunScenario.GreenHillSeed + 1);
            bool differs = c3.Items.Count != c.Items.Count;
            for (int i = 0; !differs && i < c.Items.Count; i++) differs = c.Items[i].Kind != c3.Items[i].Kind || c.Items[i].Lane != c3.Items[i].Lane || c.Items[i].S != c3.Items[i].S;
            Assert.IsTrue(differs);
            // Ayna da hatasız.
            Assert.AreEqual(0, RunCourseCheck.Errors(RunCourseCheck.Run(LaneRunScenario.GreenHill(LaneRunScenario.GreenHillSeed, 1, true))));
        }

        [Test]
        public void Check_FindsDesignErrors()
        {
            // Dik yokuş (eğim), dar viraj, boşlukta engel, engelin içinde yıldız, güvensiz rampa inişi.
            var c = new RunCourse { Speed = 9.4f };
            c.Seg(30).Seg(12, 0f, 6f).Seg(20).Seg(10, 60f).Seg(20).Seg(4, 0f, 0f, RunSurf.Gap).Seg(30).Seg(30, 0f, 0f, RunSurf.Gap).Seg(30);
            c.Add(RunItemKind.Block, 94f, 1).Add(RunItemKind.Star, 20f, 1, 0.9f).Add(RunItemKind.Block, 20f, 1);
            c.Add(RunItemKind.Ramp, 120f, 1, 0.7f, 3f, LaneRunCourses.RampVy);
            var l = RunCourseCheck.Run(c, false);
            foreach (var i in l) Debug.Log("[KatKat] denetim: " + i);
            Assert.IsTrue(Has(l, "eğim"), "eğim");
            Assert.IsTrue(Has(l, "viraj"), "viraj");
            Assert.IsTrue(Has(l, "boşluk"), "boşluk");
            Assert.IsTrue(Has(l, "yıldız"), "yıldız");
            Assert.IsTrue(Has(l, "rampa"), "rampa");
        }

        [Test]
        public void Check_HiddenBehindCrest()
        {
            // Keskin tepe ve hemen arkasında alçak duvar: uyarı mesafesinden kamera görmez.
            var c = new RunCourse { Speed = 9.4f };
            c.Seg(30).Seg(14, 0f, 7f).Seg(14, 0f, -7f).Seg(40);
            c.Add(RunItemKind.LowWall, 50f, 0, lane2: 2);
            var tr = new RunTrack(c.Segs);
            Assert.IsFalse(RunCourseCheck.Visible(c, tr, c.Items[0], c.Speed, out string why));
            Debug.Log("[KatKat] görünmüyor: " + why);
            // Düzlükte görünür.
            var f = new RunCourse { Speed = 9.4f };
            f.Seg(100).Add(RunItemKind.LowWall, 50f, 0, lane2: 2);
            Assert.IsTrue(RunCourseCheck.Visible(f, new RunTrack(f.Segs), f.Items[0], f.Speed, out _));
        }

        [Test]
        public void GreenValley_CheckReport()
        {
            var l = RunCourseCheck.Run(LaneRunCourses.GreenValley(22), false);
            foreach (var i in l) Debug.Log("[KatKat] Yeşil Vadi denetim: " + i);
            Assert.Pass($"{l.Count} bulgu, {RunCourseCheck.Errors(l)} hata");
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
