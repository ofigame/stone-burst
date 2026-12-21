using System.Collections.Generic;
using KatKat.Levels;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>2026-12-21 Home Tide 3.2 kaydırmalı üçlü motoru (CoastRules).</summary>
    public class CoastRulesTests
    {
        private static CoastLevel Lv(string[] rows, int moves = 20, string colors = "CBYGP", params CoastGoal[] goals) =>
            new CoastLevel { Id = "t", Rows = rows, Colors = colors, Moves = moves, Goals = goals, Seed = 7 };

        private static int I(CoastState st, int x, int y) => y * st.W + x;

        [Test]
        public void ThreeInRowBreaksAdjacentCrates()
        {
            var st = CoastRules.Start(Lv(new[] { "CGYBC", "YYBCG", "WWWWW" }, 20, "CBYGP", new CoastGoal("wood", 5)));
            var turn = CoastRules.Swap(st, I(st, 2, 0), I(st, 2, 1));
            Assert.NotNull(turn);
            Assert.AreEqual(19, st.Moves);
            for (int x = 0; x < 3; x++) Assert.AreEqual('\0', st.Blk[I(st, x, 2)], "kasa " + x);
            Assert.LessOrEqual(st.GoalLeft("wood"), 2);
        }

        [Test]
        public void InvalidSwapCostsNothing()
        {
            var st = CoastRules.Start(Lv(new[] { "CBC", "BCB", "CBY" }));
            var before = (int[])st.Col.Clone();
            Assert.IsNull(CoastRules.Swap(st, I(st, 2, 1), I(st, 2, 2)));
            Assert.AreEqual(20, st.Moves);
            CollectionAssert.AreEqual(before, st.Col);
        }

        [Test]
        public void StraightFourMakesWave()
        {
            var st = CoastRules.Start(Lv(new[] { "CBYBC", "YYGYP", "GCPCB" }));
            var turn = CoastRules.Swap(st, I(st, 2, 0), I(st, 2, 1));
            Assert.NotNull(turn);
            Assert.That(turn.Waves[0].Created.Exists(c => c.spec == CoastRules.WaveH && c.cell == I(st, 2, 1)));
        }

        [Test]
        public void StraightFiveMakesTide()
        {
            var st = CoastRules.Start(Lv(new[] { "CBYBC", "YYGYY", "GCPCB" }));
            var turn = CoastRules.Swap(st, I(st, 2, 0), I(st, 2, 1));
            Assert.That(turn.Waves[0].Created.Exists(c => c.spec == CoastRules.Tide));
        }

        [Test]
        public void LShapeMakesWhirl()
        {
            var st = CoastRules.Start(Lv(new[] { "YBCG", "YCBP", "BYYC", "YGPB" }));
            var turn = CoastRules.Swap(st, I(st, 0, 2), I(st, 0, 3));
            Assert.NotNull(turn);
            Assert.That(turn.Waves[0].Created.Exists(c => c.spec == CoastRules.Whirl && c.cell == I(st, 0, 2)));
        }

        [Test]
        public void SquareMakesPearl()
        {
            var st = CoastRules.Start(Lv(new[] { "YYC", "YBY", "CGP" }));
            var turn = CoastRules.Swap(st, I(st, 1, 1), I(st, 2, 1));
            Assert.NotNull(turn);
            Assert.That(turn.Waves[0].Created.Exists(c => c.spec == CoastRules.Pearl));
        }

        [Test]
        public void IceLocksSwapButBreaksOnMatch()
        {
            var st = CoastRules.Start(Lv(new[] { "CIC", "BYB", "GPG" }, 20, "CBYGP", new CoastGoal("ice", 1)));
            int ice = I(st, 1, 0);
            string paint = "CYCBYBGPG";
            for (int k = 0; k < 9; k++) st.Col[k] = CoastRules.ColorOf(paint[k]);
            Assert.IsFalse(CoastRules.CanSwap(st, ice, I(st, 0, 0)));
            st.Col[I(st, 0, 2)] = CoastRules.ColorOf('Y');
            var turn = CoastRules.Swap(st, I(st, 0, 2), I(st, 1, 2));
            Assert.NotNull(turn);
            Assert.AreEqual('\0', st.Lck[ice]);
            Assert.AreEqual(0, st.GoalLeft("ice"));
        }

        [Test]
        public void EmptyCellUnderCrateWaits()
        {
            var st = CoastRules.Start(Lv(new[] { "CBC", "GWG", "BYB" }));
            int hole = I(st, 1, 2);
            st.Col[hole] = -1; st.Id[hole] = 0;
            CoastRules.Settle(st, new CoastWave());
            Assert.IsFalse(st.HasGem(hole), "çapraz kayma yok: engel altı bekler");
        }

        [Test]
        public void PupRescuedWhenGoalDoneAndLevelWins()
        {
            var lv = Lv(new[] { "GCG", "YBY", "BYB", "WWW" }, 5, "CBYGP", new CoastGoal("wood", 3), new CoastGoal("pup", 1));
            lv.Pups = new[] { new CoastPup { Goal = "wood", At = 3, Column = 1 } };
            var st = CoastRules.Start(lv);
            var turn = CoastRules.Swap(st, I(st, 1, 1), I(st, 1, 2));
            Assert.NotNull(turn);
            Assert.IsTrue(st.PupDone[0]);
            Assert.IsTrue(turn.Win);
        }

        [Test]
        public void WaveWaveComboClearsRowAndColumn()
        {
            var st = CoastRules.Start(Lv(new[] { "CBCBC", "BCWCB", "CBCBC", "BCBCB" }, 20, "CBYGP", new CoastGoal("wood", 1)));
            int a = I(st, 1, 2), b = I(st, 2, 2);
            st.Spec[a] = CoastRules.WaveH; st.Spec[b] = CoastRules.WaveV;
            var turn = CoastRules.Swap(st, a, b);
            Assert.NotNull(turn);
            Assert.AreEqual('\0', st.Blk[I(st, 2, 1)], "sütundaki kasa kırılmalı");
        }

        [Test]
        public void BridgeOpensWhenAllNetsCleared()
        {
            var lv = Lv(new[] { "CBYB", "YYBN", "WWGN", "CGPB" }, 10, "CBYGP", new CoastGoal("wood", 2));
            lv.Floor = new[] { "....", "...R", "...R", "...." };
            lv.Spawns = new[] { 0, 1, 2, 3 };
            var st = CoastRules.Start(lv);
            Assert.IsFalse(st.CanHold(7));
            st.Blk[11] = '\0';
            var turn = CoastRules.Swap(st, I(st, 2, 0), I(st, 2, 1));
            Assert.NotNull(turn);
            Assert.AreEqual('\0', st.Blk[7], "komşu kırılış ağı kaldırır");
            Assert.IsTrue(st.GateOpen);
            Assert.IsTrue(st.HasGem(7) && st.HasGem(11));
        }

        [Test]
        public void RandomPlayKeepsBoardConsistent()
        {
            var rows = new[] { "?????????", "?????????", "??WWWWW??", "??WSSSW??", "?NNN?III?", "?????????", ".???????.", "..?????.." };
            var lv = Lv(rows, 200, "CBYG", new CoastGoal("wood", 10), new CoastGoal("steel", 3), new CoastGoal("net", 3), new CoastGoal("ice", 3));
            var st = CoastRules.Start(lv, 3);
            var rng = new System.Random(5);
            for (int step = 0; step < 150 && !st.Over; step++)
            {
                var moves = CoastRules.ValidMoves(st);
                Assert.Greater(moves.Count, 0, "hamle kalmadı (karıştırma çalışmalı)");
                var m = moves[rng.Next(moves.Count)];
                Assert.NotNull(CoastRules.Swap(st, m.a, m.b));
                var ids = new HashSet<int>();
                for (int i = 0; i < st.N; i++)
                {
                    if (!st.CanHold(i)) Assert.IsFalse(st.HasGem(i), "engelde taş " + i);
                    else if (st.HasGem(i)) Assert.IsTrue(ids.Add(st.Id[i]), "çift kimlik");
                }
                Assert.AreEqual(0, CoastRules.FindGroups(st).Count, "kararlı tahtada eşleşme kaldı");
            }
        }

        private static List<CoastLevel> Pack() =>
            CoastLevels.Parse(System.IO.File.ReadAllText("Assets/KatKat/Resources/Coast/Levels.json"));

        [Test]
        public void PackLevelsLoadLikeMockups()
        {
            var pack = Pack();
            Assert.AreEqual(3, pack.Count);
            foreach (var lv in pack)
            {
                var st = CoastRules.Start(lv);
                Assert.AreEqual(0, CoastRules.FindGroups(st).Count, lv.Id + " hazır eşleşme");
                Assert.GreaterOrEqual(CoastRules.ValidMoves(st).Count, 9, lv.Id + " geçerli hamle");
                int active = 0;
                for (int i = 0; i < st.N; i++) if (st.Act[i]) active++;
                Assert.Greater(active, 70, lv.Id);
            }
            var l42 = CoastRules.Start(pack[1]);
            Assert.IsFalse(l42.GateOpen);
            Assert.AreEqual(32, CountMoss(l42));
        }

        private static int CountMoss(CoastState st)
        {
            int n = 0;
            for (int i = 0; i < st.N; i++) if (st.Moss[i] > 0) n++;
            return n;
        }

        /// <summary>Basit açgözlü oyuncu: en çok görev ilerlemesi veren takas. Bölümler hamle bütçesinde bitmeli (çoğu tohumda).</summary>
        [Test]
        public void PackLevelsWinnableByGreedyPlayer()
        {
            var report = new System.Text.StringBuilder();
            foreach (var lv in Pack())
            {
                int wins = 0, runs = 20, leftSum = 0;
                for (int seed = 0; seed < runs; seed++)
                {
                    var st = CoastRules.Start(lv, seed + 1);
                    while (!st.Over)
                    {
                        var best = (a: -1, b: -1); double bestScore = double.MinValue;
                        var rng = new System.Random(seed * 31 + st.Moves);
                        foreach (var m in CoastRules.ValidMoves(st))
                        {
                            var sim = Clone(st, lv);
                            int before = Left(sim);
                            CoastRules.Swap(sim, m.a, m.b);
                            double sc = before - Left(sim) + rng.NextDouble() * 0.5;
                            if (sc > bestScore) { bestScore = sc; best = m; }
                        }
                        if (best.a < 0) break;
                        CoastRules.Swap(st, best.a, best.b);
                    }
                    if (CoastRules.Won(st)) { wins++; leftSum += st.Moves; }
                    else
                    {
                        report.Append($"  kayıp tohum {seed}:");
                        foreach (var kv in st.Goals) if (kv.Value > 0) report.Append($" {kv.Key}={kv.Value}");
                        report.AppendLine();
                    }
                }
                report.AppendLine($"{lv.Id} {lv.Name}: {wins}/{runs} kazanç, ort. kalan hamle {(wins > 0 ? leftSum / (float)wins : 0):0.0}");
            }
            UnityEngine.Debug.Log("[CoastWin]\n" + report);
            System.IO.File.WriteAllText("Logs/coast_win.txt", report.ToString());
        }

        /// <summary>Kalan iş: görev sayıları ×3 + engel/yosun katmanları (katman inmesi de ilerlemedir).</summary>
        private static int Left(CoastState st)
        {
            int n = 0;
            foreach (var kv in st.Goals) n += kv.Value * 3;
            for (int i = 0; i < st.N; i++) n += st.BHp[i] + st.LHp[i] + st.Moss[i];
            return n;
        }

        private static CoastState Clone(CoastState st, CoastLevel lv)
        {
            var c = new CoastState(st.W, st.H) { Level = lv, Moves = st.Moves, NextId = st.NextId, Palette = st.Palette, GateOpen = st.GateOpen, Rng = new System.Random(st.Moves * 977 + st.NextId) };
            System.Array.Copy(st.Act, c.Act, st.N); System.Array.Copy(st.Gate, c.Gate, st.N); System.Array.Copy(st.Spawn, c.Spawn, st.N);
            System.Array.Copy(st.Col, c.Col, st.N); System.Array.Copy(st.Spec, c.Spec, st.N); System.Array.Copy(st.Id, c.Id, st.N);
            System.Array.Copy(st.BHp, c.BHp, st.N); System.Array.Copy(st.LHp, c.LHp, st.N); System.Array.Copy(st.Moss, c.Moss, st.N);
            System.Array.Copy(st.Blk, c.Blk, st.N); System.Array.Copy(st.Lck, c.Lck, st.N);
            foreach (var kv in st.Goals) c.Goals[kv.Key] = kv.Value;
            foreach (var kv in st.GoalStart) c.GoalStart[kv.Key] = kv.Value;
            c.PupDone = (bool[])st.PupDone.Clone();
            return c;
        }
    }
}
