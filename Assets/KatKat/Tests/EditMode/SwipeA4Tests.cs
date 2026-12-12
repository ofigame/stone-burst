using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using KatKat.Core.Swipe;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// Master V2 A4 kabul testleri (17_ACCEPTANCE A4, 04_PHYSICS, 10_QA): su korunumu ve çıkış, tıkaç, kum (suyla karışmaz,
    /// tıkanınca bekler), lav 1:1, kaya, 32 alt adım sınırı, portal (tek yön, döngü reddi, engel altı tek kaynak), çok aşamalı
    /// görev (kalan hamle korunur), engel altı dolum, tohum tekrarı ve çevre adımı süresi.
    /// </summary>
    public sealed class SwipeA4Tests
    {
        private static readonly string[] Protos = { "proto_water", "proto_route", "proto_sand", "proto_lava", "proto_portal", "proto_phase" };
        private static readonly string[] EnvProtos = { "proto_water", "proto_route", "proto_sand", "proto_lava" };

        private static SwLevel Proto(string name) => SwLevelParser.Parse(Resources.Load<TextAsset>("SwipeLevels/" + name).text);

        private static SwLevel Lv(int cols, int rows, string[] grid, string[] env = null, string goals = "R:99", string extra = "")
        {
            var text = $"id=940\nsize={cols}x{rows}\ncolors=RWBT\nmoves=30\ngoals={goals}\nspecials=rocket,bomb\nstars=100,200,300\nseed=4\n{extra}" +
                       "grid:\n" + string.Join("\n", grid) + (env != null ? "\nenv:\n" + string.Join("\n", env) : "");
            return SwLevelParser.Parse(text);
        }

        private static string[] Dots(int cols, int rows, params (int r, int c, char ch)[] set)
        {
            var g = Enumerable.Range(0, rows).Select(_ => new string('.', cols).ToCharArray()).ToArray();
            foreach (var s in set) g[s.r][s.c] = s.ch;
            return g.Select(x => new string(x)).ToArray();
        }

        private static int Sum(SwEngine e) { int s = 0; for (int r = 0; r < e.Rows; r++) for (int c = 0; c < e.Cols; c++) s += e.AmountAt(r, c); return s; }

        /// <summary>Koşulu sağlayan ilk geçerli hamleyi (klon üzerinde deneyerek) uygular.</summary>
        private static SwTurn ApplyWhere(SwEngine e, System.Func<SwEngine, SwTurn, bool> ok)
        {
            var moves = SwBot.ValidMoves(e);
            for (int i = 0; i < moves.Count; i++)
            {
                var probe = e.Clone();
                var t = SwBot.Apply(probe, moves[i]);
                if (ok(probe, t)) return SwBot.Apply(e, moves[i]);
            }
            return null;
        }

        // ---- ayrıştırıcı -------------------------------------------------------------------------------------------------

        [Test]
        public void Parser_ReadsEnvCapPortalsAndPhases()
        {
            var w = Proto("proto_water");
            Assert.IsNotNull(w.Env);
            Assert.AreEqual(10, w.CapWater);
            Assert.AreEqual(SwGoalKind.Water, w.Goals[0].Kind);
            var p = Proto("proto_portal");
            Assert.AreEqual(4, p.Portals.Count);
            Assert.AreEqual(new SwPos(2, 2), p.Portals[0].Entry);
            Assert.AreEqual(new SwPos(4, 2), p.Portals[0].Exit);
            var ph = Proto("proto_phase");
            Assert.AreEqual(1, ph.Phases.Count);
            Assert.AreEqual(SwGoalKind.Chest, ph.Phases[0].Goals[0].Kind);
        }

        [Test]
        public void Parser_RejectsBadEnvAndPhase()
        {
            Assert.Throws<System.FormatException>(() => Lv(5, 5, Dots(5, 5), Dots(5, 5, (0, 0, 'z')))); // x artık geçit (Level Art W02/W03)
            Assert.Throws<System.FormatException>(() => Lv(5, 5, Dots(5, 5), Dots(5, 4)));
            var bad = "id=1\nsize=5x5\ncolors=RWBT\nmoves=9\ngoals=R:3\nstars=1,2,3\nseed=1\ngrid:\n" + string.Join("\n", Dots(5, 5)) +
                      "\nphase:\ngoals=R:3\ngrid:\n" + string.Join("\n", Dots(5, 4));
            Assert.Throws<System.FormatException>(() => SwLevelParser.Parse(bad));
        }

        [Test]
        public void Portal_LoopRejected_AndObstacleCellRejected()
        {
            // P0: (5,0) → (1,0); P1: (3,0) → (0,0). P0 çıkışının altında P1 girişi, P1 çıkışının altında P0 girişi: döngü.
            Assert.Throws<System.FormatException>(() => Lv(5, 6, Dots(5, 6), null, extra: "portals=5,0>1,0;3,0>0,0\n"));
            Assert.Throws<System.FormatException>(() => Lv(5, 6, Dots(5, 6, (2, 2, 'k')), null, extra: "portals=2,2>4,2\n"));
            // Engelle bölünmüş sütunda aynı çift döngü sayılmaz.
            // Aynı sütunda alttan üste portal: engel yoksa kendine döngü, araya engel girince döngü yok.
            Assert.Throws<System.FormatException>(() => Lv(5, 6, Dots(5, 6), null, extra: "portals=5,0>0,0\n"));
            Assert.DoesNotThrow(() => Lv(5, 6, Dots(5, 6, (2, 0, 's')), null, extra: "portals=5,0>0,0\n"));
        }

        // ---- su ----------------------------------------------------------------------------------------------------------

        [Test]
        public void Water_StopsAtPlug_AndConserves()
        {
            var lv = Lv(5, 6, Dots(5, 6, (2, 2, 'k')), new[] { "..w..", "..=..", "..=..", "..=..", "..=..", "..o.." }, "water:8", "cap=water:10\n");
            var e = new SwEngine(lv);
            var t = ApplyWhere(e, (p, _) => p.Cells[2, 2].Obstacle == SwObstacle.Wood);
            Assert.IsNotNull(t, "tıkacı kırmayan hamle bulunamadı");
            Assert.AreEqual(0, e.AmountAt(0, 2));
            Assert.AreEqual(2, e.AmountAt(1, 2), "debi 2: tıkacın üstünde birikir");
            Assert.AreEqual(0, e.AmountAt(3, 2));
            Assert.AreEqual(8, e.SourceLeft(0));
            Assert.AreEqual(0, e.CollectedWater);
            Assert.AreEqual(8, e.Goals[0].Remaining, "çıkışa ulaşmayan su hedefe sayılmaz");
            Assert.AreEqual(e.EnvTotal, e.EnvBalance());
        }

        [Test]
        public void Water_ReachesOutlet_GoalCountsOnlyCollected()
        {
            var lv = Lv(5, 6, Dots(5, 6), new[] { "..w..", "..=..", "..=..", "..=..", "..=..", "..o.." }, "water:20", "cap=water:10\n");
            var e = new SwEngine(lv);
            var t = SwBot.Apply(e, SwBot.ValidMoves(e)[0]);
            Assert.IsNotNull(t.Env);
            Assert.Greater(e.CollectedWater, 0);
            Assert.AreEqual(20 - e.CollectedWater, e.Goals[0].Remaining);
            Assert.AreEqual(e.CollectedWater, t.Env.Collected.Sum(x => x.Units));
            Assert.LessOrEqual(t.Env.SubSteps, SwEngine.MaxSubSteps);
            Assert.AreEqual(e.EnvTotal, e.EnvBalance());
        }

        [Test]
        public void Water_FlowsDownFirst_ThenLevelsSideways_NeverUp()
        {
            var lv = Lv(5, 5, Dots(5, 5), new[] { ".....", "=====", ".....", ".....", "....." });
            var e = new SwEngine(lv);
            e.SetEnvForTest(1, 2, 'w', 4);
            e.EnvTickForTest();
            int total = 0; for (int c = 0; c < 5; c++) { total += e.AmountAt(1, c); Assert.LessOrEqual(e.AmountAt(1, c), SwEngine.CellCapacity); }
            Assert.AreEqual(4, total);
            Assert.Less(e.AmountAt(1, 2), 4, "su yana yayılmalı");
            for (int c = 0; c < 5; c++) Assert.AreEqual(0, e.AmountAt(0, c), "yukarı akış yok");
        }

        [Test]
        public void SubSteps_Bounded_RemainderContinuesNextMove()
        {
            // Uzun yatay kıvrım: 32 alt adımda bitmeyen yayılma sonraki adımda sürer.
            var env = new[] { "w========", "........=", "=========", "=........", "=========", "........=", "=========", "=........", "========o" };
            var lv = Lv(9, 9, Dots(9, 9), env, "water:99", "cap=water:99\n");
            var e = new SwEngine(lv);
            var s1 = e.EnvTickForTest();
            Assert.AreEqual(SwEngine.MaxSubSteps, s1.SubSteps, "ilk adım 32 alt adımda kesilmeli");
            Assert.AreEqual(e.EnvTotal, e.EnvBalance());
            Assert.AreEqual(0, e.CollectedWater, "32 alt adımda çıkışa ulaşamaz");
            var s2 = e.EnvTickForTest();
            Assert.Greater(e.CollectedWater, 0, "kalan hacim sonraki hamlede akmaya devam eder");
            Assert.LessOrEqual(s2.SubSteps, SwEngine.MaxSubSteps);
            Assert.AreEqual(e.EnvTotal, e.EnvBalance());
        }

        // ---- kum ve lav --------------------------------------------------------------------------------------------------

        [Test]
        public void Sand_DoesNotMixWithWater_WaitsWhenBlocked()
        {
            var lv = Lv(5, 5, Dots(5, 5), new[] { "=....", "=....", "=....", "=....", "....." });
            var e = new SwEngine(lv);
            e.SetEnvForTest(1, 0, 's', 4);
            e.SetEnvForTest(2, 0, 'w', 4);
            e.SetEnvForTest(3, 0, 'w', 4);
            e.EnvTickForTest();
            Assert.AreEqual('s', e.MatAt(1, 0));
            Assert.AreEqual(4, e.AmountAt(1, 0), "tıkalı kum bekler");
            Assert.AreEqual('w', e.MatAt(2, 0));
            Assert.AreEqual(4, e.AmountAt(2, 0));
        }

        [Test]
        public void Sand_SlidesDiagonally_WaterDoesNot()
        {
            var lv = Lv(5, 5, Dots(5, 5), new[] { ".....", ".=.=.", "=....", ".....", "....." });
            var e = new SwEngine(lv);
            e.SetEnvForTest(1, 1, 's', 2);
            e.SetEnvForTest(1, 3, 'w', 2);
            e.EnvTickForTest();
            Assert.AreEqual(2, e.AmountAt(2, 0), "kum çapraz aşağı kayar");
            Assert.AreEqual(2, e.AmountAt(1, 3), "su çapraz akmaz");
        }

        [Test]
        public void Lava_ConsumesWaterOneToOne_LeavesRock_RockBreaksByMatch()
        {
            var lv = Lv(5, 5, Dots(5, 5), new[] { ".....", "=....", "=....", ".....", "....." });
            var e = new SwEngine(lv);
            e.SetEnvForTest(1, 0, 'l', 3);
            e.SetEnvForTest(2, 0, 'w', 2);
            e.EnvTickForTest();
            Assert.AreEqual(4, e.Drained, "1:1: iki lav + iki su");
            Assert.IsTrue(e.RockAt(2, 0));
            Assert.AreEqual(1, e.AmountAt(1, 0));
            e.EnvTickForTest();
            Assert.AreEqual(1, e.AmountAt(1, 0), "kaya kanalı kapatır");

            // Kayanın komşusunda eşleşme kayayı kırar.
            var t = ApplyWhere(e, (p, _) => !p.RockAt(2, 0));
            Assert.IsNotNull(t, "kayayı kıran hamle bulunamadı");
            Assert.IsFalse(e.RockAt(2, 0));
            Assert.IsTrue(t.Waves.SelectMany(w => w.Hits).Any(h => h.What == SwGoalKind.Rock));
        }

        [Test]
        public void Lava_PartialConsumption_NoRockWhileWaterRemains()
        {
            var lv = Lv(5, 5, Dots(5, 5), new[] { ".....", "=....", "=....", ".....", "....." });
            var e = new SwEngine(lv);
            e.SetEnvForTest(1, 0, 'l', 1);
            e.SetEnvForTest(2, 0, 'w', 3);
            e.EnvTickForTest();
            Assert.AreEqual(2, e.Drained);
            Assert.AreEqual(2, e.AmountAt(2, 0));
            Assert.IsFalse(e.RockAt(2, 0));
        }

        // ---- korunum ve tekrar ----------------------------------------------------------------------------------------------

        [Test]
        public void Conservation_HoldsEveryMove_AllEnvPrototypes([ValueSource(nameof(EnvProtos))] string name)
        {
            for (int seed = 0; seed < 12; seed++)
            {
                var e = new SwEngine(Proto(name));
                var rng = new SwRng(seed * 31 + 5);
                for (int g = 0; g < 60 && e.Result == SwResult.Playing; g++)
                {
                    var moves = SwBot.ValidMoves(e);
                    if (moves.Count == 0) break;
                    var t = SwBot.Apply(e, moves[rng.Next(moves.Count)]);
                    if (!e.HasEnv) break;
                    Assert.AreEqual(e.EnvTotal, e.EnvBalance(), $"{name} tohum {seed} hamle {g}");
                    Assert.LessOrEqual(t.Env.SubSteps, SwEngine.MaxSubSteps);
                    for (int r = 0; r < e.Rows; r++)
                        for (int c = 0; c < e.Cols; c++)
                        {
                            Assert.LessOrEqual(e.AmountAt(r, c), SwEngine.CellCapacity);
                            Assert.GreaterOrEqual(e.AmountAt(r, c), 0);
                            if (e.AmountAt(r, c) > 0) Assert.IsTrue(e.ChannelAt(r, c) && !e.RockAt(r, c) && e.Cells[r, c].Obstacle == SwObstacle.None || e.ChannelAt(r, c));
                        }
                }
            }
        }

        [Test]
        public void SeedReplay_IdenticalEnvironment([ValueSource(nameof(EnvProtos))] string name)
        {
            var a = new SwEngine(Proto(name));
            var b = new SwEngine(Proto(name));
            var rng = new SwRng(77);
            for (int g = 0; g < 25 && a.Result == SwResult.Playing; g++)
            {
                var moves = SwBot.ValidMoves(a);
                if (moves.Count == 0) break;
                var m = moves[rng.Next(moves.Count)];
                SwBot.Apply(a, m); SwBot.Apply(b, m);
                for (int r = 0; r < a.Rows; r++)
                    for (int c = 0; c < a.Cols; c++)
                    {
                        Assert.AreEqual(a.AmountAt(r, c), b.AmountAt(r, c));
                        Assert.AreEqual(a.Cells[r, c].Color, b.Cells[r, c].Color);
                    }
            }
        }

        // ---- portal ve engel altı dolum -------------------------------------------------------------------------------------

        [Test]
        public void Portal_OnlyRefillSourceBelowSteel()
        {
            var lv = Lv(5, 7, Dots(5, 7, (3, 2, 's')), null, extra: "portals=2,2>4,2\n");
            var e = new SwEngine(lv);
            var t = ApplyWhere(e, (p, tt) => tt.Waves.Any(w => w.Clears.Any(c => c.P.C == 2 && c.P.R >= 4)));
            Assert.IsNotNull(t, "çelik altını temizleyen hamle bulunamadı");
            var falls = t.Waves.SelectMany(w => w.Falls).ToList();
            Assert.IsFalse(falls.Any(f => f.Spawned && f.C == 2 && f.ToR >= 4), "çelik altında yeni taş doğmaz; tek kaynak portal");
            var tp = falls.Where(f => f.Teleport).ToList();
            Assert.IsNotEmpty(tp);
            foreach (var f in tp) { Assert.AreEqual(2, f.EntryR); Assert.AreEqual(2, f.EntryC); Assert.AreEqual(4, f.ExitR); Assert.GreaterOrEqual(f.ToR, 4); }
            for (int r = 0; r < e.Rows; r++) for (int c = 0; c < e.Cols; c++) Assert.IsFalse(e.Cells[r, c].IsEmpty && !e.Cells[r, c].Blocks, $"({r},{c}) boş kaldı");
        }

        [Test]
        public void Portal_CrossColumn_MovesStoneToOtherColumn()
        {
            var lv = Lv(5, 7, Dots(5, 7, (3, 4, 's')), null, extra: "portals=2,0>4,4\n");
            var e = new SwEngine(lv);
            var tp = new List<SwFall>();
            var rng = new SwRng(3);
            for (int g = 0; g < 40 && tp.Count == 0 && e.Result == SwResult.Playing; g++)
            {
                var moves = SwBot.ValidMoves(e);
                var t = SwBot.Apply(e, moves[rng.Next(moves.Count)]);
                tp.AddRange(t.Waves.SelectMany(w => w.Falls).Where(f => f.Teleport));
            }
            Assert.IsNotEmpty(tp);
            Assert.IsTrue(tp.All(f => f.FromC == 0 && f.C == 4));
        }

        [Test]
        public void UnderObstacle_SegmentRefillsFromItsTop()
        {
            var lv = Lv(5, 7, Dots(5, 7, (3, 2, 's')));
            var e = new SwEngine(lv);
            var t = ApplyWhere(e, (p, tt) => tt.Waves.Any(w => w.Clears.Any(c => c.P.C == 2 && c.P.R >= 4)));
            Assert.IsNotNull(t);
            var sp = t.Waves.SelectMany(w => w.Falls).Where(f => f.Spawned && f.C == 2 && f.ToR >= 4).ToList();
            Assert.IsNotEmpty(sp);
            Assert.IsTrue(sp.All(f => f.FromR == 4), "engel altı bölme kendi tepesinden dolar");
            for (int r = 0; r < e.Rows; r++) for (int c = 0; c < e.Cols; c++) Assert.IsFalse(e.Cells[r, c].IsEmpty && !e.Cells[r, c].Blocks);
        }

        // ---- çok aşamalı görev -------------------------------------------------------------------------------------------

        [Test]
        public void Phase_CarriesMoves_LoadsNewBoardAndGoals()
        {
            var text = "id=941\nsize=6x6\ncolors=RWBT\nmoves=30\ngoals=R:3\nspecials=rocket,bomb\nstars=1,2,3\nseed=8\ngrid:\n" + string.Join("\n", Dots(6, 6)) +
                       "\nphase:\ngoals=wood:2\ngrid:\n" + string.Join("\n", Dots(6, 6, (5, 0, 'k'), (5, 5, 'k')));
            var e = new SwEngine(SwLevelParser.Parse(text));
            SwTurn t = null;
            for (int g = 0; g < 30 && e.Phase == 0; g++)
            {
                int before = e.MovesLeft;
                t = ApplyWhere(e, (p, _) => p.Goals[0].Remaining < e.Goals[0].Remaining) ?? SwBot.Apply(e, SwBot.ValidMoves(e)[0]);
                Assert.AreEqual(before - 1, e.MovesLeft, "aşama geçişi ek hamle harcamaz");
            }
            Assert.AreEqual(1, e.Phase);
            Assert.IsTrue(t.PhaseChanged);
            Assert.AreEqual(SwResult.Playing, e.Result, "ilk aşama bitince kazanma yok");
            Assert.AreEqual(t.MovesLeft, e.MovesLeft);
            Assert.AreEqual(1, e.Goals.Count);
            Assert.AreEqual(SwGoalKind.Wood, e.Goals[0].Kind);
            Assert.AreEqual(SwObstacle.Wood, e.Cells[5, 0].Obstacle);
            Assert.IsFalse(e.AnyMatch());
            Assert.IsTrue(e.HasValidMove());
            Assert.AreEqual(SwResult.Win, SwBot.PlayGreedy(e));
        }

        // ---- prototip bölümleri -------------------------------------------------------------------------------------------

        [Test]
        public void Prototypes_BotSolvable([ValueSource(nameof(Protos))] string name)
        {
            var (greedy, random, left) = SwBot.Measure(Proto(name), 30);
            UnityEngine.Debug.Log($"[A4] {name}: açgözlü %{greedy * 100:0}, rastgele %{random * 100:0}, kalan hamle {left:0.0}");
            Assert.GreaterOrEqual(greedy, 0.8f, $"{name} açgözlü bot");
        }

        [Test]
        public void EnvTick_Performance_Budget()
        {
            var e = new SwEngine(Proto("proto_route"));
            var sw = Stopwatch.StartNew();
            int ticks = 0;
            for (; ticks < 400; ticks++) e.EnvTickForTest();
            sw.Stop();
            double ms = sw.Elapsed.TotalMilliseconds / ticks;
            UnityEngine.Debug.Log($"[A4] çevre adımı ortalama {ms:0.000} ms");
            Assert.Less(ms, 1.0, "çevre adımı 1 ms altında olmalı (editör)");
        }
    }
}
