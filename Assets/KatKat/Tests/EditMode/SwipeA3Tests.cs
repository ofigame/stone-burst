using System.Collections.Generic;
using System.Linq;
using KatKat.Core.Swipe;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// Master V2 A3 kabul testleri (17_ACCEPTANCE A3, 02_SPECIALS, 03_OBSTACLES): avcı, yıldırım, girdap ve 21 birleşim;
    /// çelik, buz örtüsü, buzlu kasa, hazine ve 2×2 kafes can aşamaları; kaynak başına tek darbe, hedef HP0 anında bir
    /// kez; 4–10. bölüm verisi ve çözülebilirlik.
    /// </summary>
    public sealed class SwipeA3Tests
    {
        private const string All = "rocket,bomb,prism,hunter,lightning,vortex";

        private static SwLevel Lv(string goals = "R:99", string specials = All, int cols = 7, int rows = 7, string hp = null, int moves = 20)
        {
            var text = $"id=901\nsize={cols}x{rows}\ncolors=RWBT\nmoves={moves}\ngoals={goals}\nspecials={specials}\nstars=100,200,300\nseed=9\n" +
                       (hp != null ? $"hp={hp}\n" : "") + "grid:\n" + string.Join("\n", Enumerable.Repeat(new string('.', cols), rows));
            return SwLevelParser.Parse(text);
        }

        /// <summary>Eşleşmesiz dolgu (satır başına 2 kaydırmalı RWBT) üzerine belirtilen hücre işaretleri.</summary>
        private static string[] Grid(int cols, int rows, params (int r, int c, string tok)[] set)
        {
            var g = new string[rows, cols];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    g[r, c] = "RWBT"[(c + (r % 2) * 2) % 4].ToString();
            foreach (var s in set) g[s.r, s.c] = s.tok;
            var res = new string[rows];
            for (int r = 0; r < rows; r++) { var sb = new System.Text.StringBuilder(); for (int c = 0; c < cols; c++) sb.Append(g[r, c]); res[r] = sb.ToString(); }
            return res;
        }

        private static SwEngine Board(SwLevel lv, params (int r, int c, string tok)[] set)
        {
            var e = new SwEngine(lv);
            e.SetBoardForTest(Grid(lv.Cols, lv.Rows, set));
            return e;
        }

        private static string Snapshot(SwEngine e)
        {
            var sb = new System.Text.StringBuilder();
            for (int r = 0; r < e.Rows; r++)
            {
                for (int c = 0; c < e.Cols; c++) { var x = e.Cells[r, c]; sb.Append(x.Color == '\0' ? '.' : x.Color).Append((int)x.Special).Append((int)x.Obstacle).Append(x.Hp).Append(x.OverlayHp); }
                sb.Append('|');
            }
            return sb.ToString();
        }

        // ---- yeni özel güçler -----------------------------------------------------------------------------------------

        [Test]
        public void Square2x2_MakesHunter_WhenIntroduced()
        {
            var e = Board(Lv(), (3, 2, "R"), (3, 3, "R"), (4, 2, "R"), (4, 4, "R"), (5, 2, "W"));
            var t = e.Swap(new SwPos(4, 4), new SwPos(4, 3));
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(SwSpecial.Hunter, t.Waves[0].Born.Single().Kind);
            Assert.AreEqual(new SwPos(4, 3), t.Waves[0].Born.Single().P, "Konum: swap hedefi.");
        }

        [Test]
        public void Square2x2_BreaksNormally_WhenHunterNotIntroduced()
        {
            var e = Board(Lv(specials: "rocket,bomb"), (3, 2, "R"), (3, 3, "R"), (4, 2, "R"), (4, 4, "R"), (5, 2, "W"));
            var t = e.Swap(new SwPos(4, 4), new SwPos(4, 3));
            Assert.IsTrue(t.Valid);
            Assert.IsEmpty(t.Waves[0].Born);
            Assert.AreEqual(4, t.Waves[0].Clears.Count(c => c.Fire < 0));
        }

        [Test]
        public void Hunter_PrefersRemainingGoalObstacle()
        {
            var e = Board(Lv(goals: "wood:1"), (0, 0, "uR"), (6, 6, "k"));
            var t = e.Tap(new SwPos(0, 0));
            var f = t.Waves[0].Fires[0];
            Assert.AreEqual(SwSpecial.Hunter, f.Kind);
            Assert.AreEqual(new SwPos(6, 6), f.Targets.Single(), "Öncelik: kalan görev engeli.");
            Assert.AreEqual(SwResult.Win, t.Result);
        }

        [Test]
        public void Lightning_HitsFiveDistinctNearestTargets()
        {
            var e = Board(Lv(goals: "W:40"), (3, 3, "lR"));
            var before = (SwCell[,])e.Cells.Clone();
            var t = e.Tap(new SwPos(3, 3));
            var f = t.Waves[0].Fires[0];
            Assert.AreEqual(5, f.Targets.Count);
            Assert.AreEqual(5, f.Targets.Distinct().Count());
            Assert.IsTrue(f.Targets.All(p => before[p.R, p.C].Color == 'W'), "Önce hedef renk.");
            var ds = f.Targets.Select(p => p.Distance(f.P)).ToList();
            CollectionAssert.AreEqual(ds.OrderBy(d => d).ToList(), ds, "Manhattan mesafe sırası.");
        }

        [Test]
        public void Vortex_PullsThenHitsCenterAndFourNeighbours()
        {
            var e = Board(Lv(), (3, 3, "xR"));
            var t = e.Tap(new SwPos(3, 3));
            var f = t.Waves[0].Fires[0];
            Assert.AreEqual(SwSpecial.Vortex, f.Kind);
            Assert.GreaterOrEqual(f.Pulls.Count, 1, "Merkeze çekim.");
            CollectionAssert.IsSubsetOf(new[] { new SwPos(3, 3), new SwPos(2, 3), new SwPos(4, 3), new SwPos(3, 2), new SwPos(3, 4) }, f.Area);
            Assert.AreEqual(5, f.Area.Count);
        }

        [Test]
        public void Energy_FourSpecialFires_CreateLightning_AtTurnEnd()
        {
            var e = Board(Lv(specials: "rocket,bomb,lightning"), (0, 0, "hR"));
            e.SetEnergyForTest(3, 0);
            var t = e.Tap(new SwPos(0, 0));
            Assert.AreEqual(SwSpecial.Lightning, t.Created.Single().Kind);
            Assert.AreEqual(SwSpecial.Lightning, e.Cells[t.Created[0].P.R, t.Created[0].P.C].Special);
            Assert.AreEqual(0, e.Energy);
        }

        [Test]
        public void Energy_DoesNotCharge_WhenLightningNotIntroduced()
        {
            var e = Board(Lv(specials: "rocket,bomb"), (0, 0, "hR"));
            var t = e.Tap(new SwPos(0, 0));
            Assert.AreEqual(0, e.Energy);
            Assert.IsEmpty(t.Created);
        }

        [Test]
        public void Charge_ThreeCascadeTurns_CreateVortex()
        {
            // Rastgele oyunda her tur eşleşme dalgası sayılır; 3+ dalga 1 şarj, 3 şarjda girdap (tahmin motorla birebir).
            int created = 0;
            for (int attempt = 0; attempt < 30 && created < 2; attempt++)
            {
                var e = new SwEngine(Lv(goals: "R:999", specials: "rocket,bomb,vortex", moves: 200), attempt);
                var rng = new System.Random(attempt);
                int charge = 0;
                for (int turn = 0; turn < 150 && e.Result == SwResult.Playing; turn++)
                {
                    var moves = SwBot.ValidMoves(e);
                    if (moves.Count == 0) break;
                    var t = SwBot.Apply(e, moves[rng.Next(moves.Count)]);
                    int matchWaves = t.Waves.Count(w => w.Clears.Any(c => c.Fire < 0) || w.Born.Count > 0);
                    if (matchWaves >= SwEngine.VortexWaves) charge++;
                    bool expect = charge >= SwEngine.ChargeForVortex;
                    Assert.AreEqual(expect, t.Created.Any(b => b.Kind == SwSpecial.Vortex), $"Tur {turn}: girdap oluşumu şarjla uyuşmalı.");
                    if (expect) { charge -= SwEngine.ChargeForVortex; created++; }
                    Assert.AreEqual(charge, e.Charge);
                }
            }
            Assert.GreaterOrEqual(created, 1, "Uzun oyunda en az bir girdap oluşmalı.");
        }

        [Test]
        public void Special_IsColorless_NoColorMatchNoColorGoal()
        {
            // Kullanıcı kararı (2026-12-11): özel taşın altında taş yok; renk eşleşmesine ve renk hedefine girmez.
            var e = Board(Lv(goals: "R:5"), (3, 0, "R"), (3, 1, "R"), (3, 2, "hR"), (2, 2, "W"), (4, 2, "T"));
            Assert.IsFalse(e.MatchAt(new SwPos(3, 1)));
            var t = e.Tap(new SwPos(3, 2));
            Assert.AreEqual(-1, t.Waves[0].Clears.Single(c => c.Source).Goal);
        }

        // ---- 21 birleşim ----------------------------------------------------------------------------------------------

        private static readonly string[] Kinds = { "h", "b", "p", "u", "l", "x" };

        private static IEnumerable<TestCaseData> Pairs()
        {
            for (int i = 0; i < Kinds.Length; i++)
                for (int j = i; j < Kinds.Length; j++)
                    yield return new TestCaseData(Kinds[i], Kinds[j]).SetName($"Combo_{Kinds[i]}_{Kinds[j]}");
        }

        private static SwSpecial KindOf(string k) => k switch
        {
            "h" => SwSpecial.RocketH, "b" => SwSpecial.Bomb, "p" => SwSpecial.Prism, "u" => SwSpecial.Hunter, "l" => SwSpecial.Lightning, _ => SwSpecial.Vortex,
        };

        [TestCaseSource(nameof(Pairs))]
        public void Combo_AllTwentyOne(string k1, string k2)
        {
            SwTurn Run(out SwEngine e)
            {
                e = Board(Lv(goals: "wood:9", hp: "wood:3"), (3, 3, k1 + "R"), (3, 4, k2 + "B"), (6, 0, "k"), (6, 6, "k"), (0, 6, "k"));
                return e.Swap(new SwPos(3, 4), new SwPos(3, 3));
            }
            var t = Run(out var eng);
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(19, eng.MovesLeft, "Birleşim tek hamle.");
            var w = t.Waves[0];
            var f = w.Fires[0];
            Assert.IsTrue(f.IsCombo);
            Assert.AreEqual(new SwPos(3, 3), f.P, "Merkez swap hedefi.");
            var a = KindOf(k1); var b = KindOf(k2);
            CollectionAssert.AreEquivalent(new[] { a, b }, new[] { f.Kind, f.Kind2 });
            Assert.AreEqual(2, w.Clears.Count(c => c.Source && c.Fire == 0), "İki kaynak tüketilir.");
            Assert.AreEqual(f.Area.Count, f.Area.Distinct().Count(), "Aynı hücreye bir darbe.");
            foreach (var fire in w.Fires)
                Assert.LessOrEqual(w.Hits.Count(h => h.Fire == w.Fires.IndexOf(fire) && h.P == new SwPos(6, 0)), 1, "Kaynak başına engele tek darbe.");

            bool Has(params SwPos[] ps) => ps.All(p => f.Area.Contains(p));
            IEnumerable<SwPos> Row(int r) => Enumerable.Range(0, 7).Select(c => new SwPos(r, c));
            IEnumerable<SwPos> Col(int c) => Enumerable.Range(0, 7).Select(r => new SwPos(r, c));
            IEnumerable<SwPos> Box(SwPos p, int rad) => from r in Enumerable.Range(p.R - rad, 2 * rad + 1) from c in Enumerable.Range(p.C - rad, 2 * rad + 1) where r >= 0 && r < 7 && c >= 0 && c < 7 select new SwPos(r, c);
            var pair = (f.Kind, f.Kind2);
            switch (k1 + k2)
            {
                case "hh": Assert.IsTrue(Has(Row(3).Concat(Col(3)).ToArray())); break;
                case "hb": Assert.IsTrue(Has(Row(2).Concat(Row(3)).Concat(Row(4)).Concat(Col(2)).Concat(Col(3)).Concat(Col(4)).ToArray())); break;
                case "hp":
                case "bp":
                case "pu":
                    Assert.Greater(f.Converted.Count, 0, "En sık renk dönüşür.");
                    Assert.AreEqual(f.Converted.Count, w.Fires.Count(x => x.Parent == 0 && f.Converted.Contains(x.P)), "Dönüşenler sırayla ateşlenir.");
                    var want = k1 + k2 == "bp" ? SwSpecial.Bomb : k1 + k2 == "pu" ? SwSpecial.Hunter : SwSpecial.None;
                    foreach (var x in w.Fires.Where(x => x.Parent == 0 && f.Converted.Contains(x.P)))
                        if (want != SwSpecial.None) Assert.AreEqual(want, x.Kind);
                        else Assert.AreEqual((x.P.R + x.P.C) % 2 == 0 ? SwSpecial.RocketH : SwSpecial.RocketV, x.Kind, "Yön satır+sütun paritesine göre.");
                    break;
                case "hu": Assert.AreEqual(1, f.Targets.Count); Assert.IsTrue(Has(Row(f.Targets[0].R).ToArray())); break;
                case "hl": Assert.AreEqual(5, f.Targets.Count); foreach (var tg in f.Targets) Assert.IsTrue(Has(Row(tg.R).ToArray())); break;
                case "hx": Assert.IsTrue(Has(Row(3).Concat(Col(3)).ToArray())); break;
                case "bb": Assert.IsTrue(Has(Box(f.P, 2).ToArray())); break;
                case "bu": Assert.AreEqual(1, f.Targets.Count); Assert.IsTrue(Has(Box(f.Targets[0], 1).ToArray())); break;
                case "bl": Assert.AreEqual(5, f.Targets.Count); foreach (var tg in f.Targets) Assert.IsTrue(Has(Box(tg, 1).ToArray())); break;
                case "bx": Assert.IsTrue(Has(Box(f.P, 2).ToArray())); break;
                case "pp": Assert.AreEqual(49, f.Area.Count, "Tüm aktif hücreler."); break;
                case "pl": Assert.AreNotEqual('\0', f.TargetColor); Assert.AreEqual(5, f.Targets.Count); break;
                case "px": Assert.AreNotEqual('\0', f.TargetColor); Assert.IsTrue(Has(f.P, new SwPos(2, 3), new SwPos(4, 3), new SwPos(3, 2), new SwPos(3, 4))); break;
                case "uu": Assert.AreEqual(3, f.Targets.Distinct().Count()); break;
                case "ul": Assert.AreEqual(3, f.Targets.Count); Assert.GreaterOrEqual(f.Area.Count, 6, "Her hedef ve en yakın komşusu."); break;
                case "ux": Assert.AreEqual(1, f.Targets.Count); Assert.IsTrue(Has(f.Targets[0])); break;
                case "ll": Assert.AreEqual(10, f.Targets.Distinct().Count()); break;
                case "lx": Assert.AreEqual(8, f.Targets.Distinct().Count()); break;
                case "xx": Assert.IsTrue(Has(Box(f.P, 1).ToArray())); break;
                default: Assert.Fail("Eşlenmemiş birleşim " + k1 + k2); break;
            }
            // Deterministik: aynı tahta + girdi aynı sonuç.
            Run(out var eng2);
            Assert.AreEqual(Snapshot(eng), Snapshot(eng2));
            Assert.IsEmpty(eng.Errors);
        }

        [Test]
        public void Hunter_Goal_TargetsTop_PriorityThenRowColumn()
        {
            var e = Board(Lv(goals: "steel:2", hp: "steel:3"), (0, 0, "uR"), (5, 1, "s"), (5, 5, "s"));
            var t = e.Tap(new SwPos(0, 0));
            Assert.AreEqual(new SwPos(5, 1), t.Waves[0].Fires[0].Targets.Single(), "Eşitlikte satır/sütun sırası.");
        }

        // ---- engeller --------------------------------------------------------------------------------------------------

        [Test]
        public void Ice_CannotSwap_NoMoveSpent()
        {
            var e = Board(Lv(goals: "ice:1"), (3, 2, "iR"));
            var t = e.Swap(new SwPos(3, 2), new SwPos(3, 1));
            Assert.IsFalse(t.Valid);
            Assert.AreEqual(20, e.MovesLeft);
        }

        [Test]
        public void Ice_InMatch_LosesLayer_StoneStays()
        {
            var e = Board(Lv(goals: "ice:1,R:99"), (3, 2, "iR"), (3, 3, "R"), (2, 4, "R"));
            var t = e.Swap(new SwPos(2, 4), new SwPos(3, 4));
            Assert.IsTrue(t.Valid);
            var w = t.Waves[0];
            var hit = w.Hits.Single(h => h.P == new SwPos(3, 2));
            Assert.AreEqual(SwGoalKind.Ice, hit.What);
            Assert.AreEqual(0, hit.HpAfter);
            Assert.AreEqual(0, hit.Goal, "Buz hedefi HP0 anında.");
            Assert.IsFalse(w.Clears.Any(c => c.P == new SwPos(3, 2)), "Son katmanda taş kalır.");
            Assert.AreEqual(0, e.Goals[0].Remaining);
        }

        [Test]
        public void FrozenStone_BlocksGravity()
        {
            var e = Board(Lv(), (4, 3, "iB"), (0, 3, "hR"));
            var t = e.Tap(new SwPos(0, 3));
            Assert.IsTrue(t.Waves.SelectMany(w => w.Falls).All(f => !(f.C == 3 && f.FromR < 4 && f.ToR > 4)), "Buzlu taşın üstünden geçen düşme olmaz.");
            Assert.AreEqual(SwOverlay.Ice, e.Cells[4, 3].Overlay);
        }

        [TestCase("s", "steel:1", "steel:2", SwGoalKind.Steel)]
        [TestCase("c", "icecrate:1", "icecrate:2", SwGoalKind.IceCrate)]
        [TestCase("j", "chest:1", "chest:2", SwGoalKind.Chest)]
        [TestCase("k", "wood:1", "wood:2", SwGoalKind.Wood)]
        public void TwoHpObstacle_TwoSources_TwoLayers_GoalOnce(string tok, string goal, string hp, SwGoalKind kind)
        {
            // Sütun 6: üstte dikey roket, ortada engel, altta dikey roket. Üst roket alttakini tetikler: iki ayrı kaynak.
            var e = Board(Lv(goals: goal, hp: hp), (0, 6, "vR"), (3, 6, tok), (6, 6, "vW"));
            var t = e.Tap(new SwPos(0, 6));
            var hits = t.Waves.SelectMany(w => w.Hits).Where(h => h.P == new SwPos(3, 6)).ToList();
            Assert.AreEqual(2, hits.Count, "Farklı özel kaynaklar ayrı hasar verir.");
            Assert.AreEqual(kind, hits[0].What);
            Assert.AreEqual(1, hits[0].HpAfter);
            Assert.AreEqual(-1, hits[0].Goal, "Ara katman hedef değil.");
            Assert.AreEqual(0, hits[1].HpAfter);
            Assert.AreEqual(0, hits[1].Goal, "Son darbe tek hedef olayı.");
            Assert.AreEqual(SwResult.Win, t.Result);
            Assert.AreEqual(1, t.Waves.SelectMany(w => w.Hits).Count(h => h.Goal >= 0));
        }

        [Test]
        public void Steel_SameSourceHitsOnce()
        {
            var e = Board(Lv(goals: "steel:1", hp: "steel:2"), (3, 3, "bR"), (3, 4, "s"));
            var t = e.Tap(new SwPos(3, 3));
            var hit = t.Waves[0].Hits.Single(h => h.P == new SwPos(3, 4));
            Assert.AreEqual(1, hit.HpAfter, "Bomba alanı tek kaynak: tek katman.");
            Assert.AreEqual(-1, hit.Goal);
            Assert.AreEqual(1, t.Waves[0].GoalsAfter[0]);
        }

        [Test]
        public void Cage_2x2_SharedHp_OneHitPerSourceAndPerWave()
        {
            var e = Board(Lv(goals: "cage:1", hp: "cage:3"), (2, 5, "g"), (2, 6, "g"), (3, 5, "g"), (3, 6, "g"), (0, 6, "vR"), (6, 6, "vW"));
            var t = e.Tap(new SwPos(0, 6));
            var hits = t.Waves[0].Hits.Where(h => h.What == SwGoalKind.Cage).ToList();
            Assert.AreEqual(2, hits.Count, "İki kaynak, her biri bloğa bir darbe (iki hücreye değse de).");
            Assert.AreEqual(new SwPos(2, 5), hits[0].P, "Kafes olayı sol-üst hücrede.");
            CollectionAssert.AreEqual(new[] { 2, 1 }, hits.Select(h => h.HpAfter));
        }

        [Test]
        public void Cage_NormalMatchAdjacentToTwoCells_OneHit()
        {
            var e = Board(Lv(goals: "cage:1", hp: "cage:3"), (5, 2, "g"), (5, 3, "g"), (6, 2, "g"), (6, 3, "g"),
                (4, 1, "T"), (4, 2, "T"), (4, 3, "R"), (3, 3, "T"), (4, 4, "W"), (3, 4, "B"), (3, 2, "W"), (5, 1, "W"));
            var t = e.Swap(new SwPos(3, 3), new SwPos(4, 3));
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(1, t.Waves[0].Hits.Count(h => h.What == SwGoalKind.Cage));
            Assert.AreEqual(2, t.Waves[0].Hits.First(h => h.What == SwGoalKind.Cage).HpAfter);
        }

        [Test]
        public void Cage_Broken_ReleasesFourCells_GoalOnce()
        {
            var e = Board(Lv(goals: "cage:1", hp: "cage:1"), (2, 5, "g"), (2, 6, "g"), (3, 5, "g"), (3, 6, "g"), (0, 6, "vR"), (6, 6, "vW"));
            var t = e.Tap(new SwPos(0, 6));
            var hits = t.Waves.SelectMany(w => w.Hits).Where(h => h.What == SwGoalKind.Cage).ToList();
            Assert.AreEqual(1, hits.Count, "Kırılan kafese ikinci kaynak darbe vermez.");
            Assert.AreEqual(0, hits[0].Goal);
            for (int r = 2; r <= 3; r++) for (int c = 5; c <= 6; c++) Assert.AreNotEqual(SwObstacle.Cage, e.Cells[r, c].Obstacle);
            Assert.AreEqual(SwResult.Win, t.Result);
        }

        [Test]
        public void Parser_RejectsBrokenCage()
        {
            var text = "id=1\nsize=5x5\nmoves=5\ngoals=cage:1\nstars=1,2,3\nseed=1\ngrid:\n.....\n.g...\n.....\n.....\n.....";
            Assert.Throws<System.FormatException>(() => SwLevelParser.Parse(text));
        }

        // ---- 4–10. bölümler ---------------------------------------------------------------------------------------------

        private static SwLevel Load(int n) => SwLevelParser.Parse(Resources.Load<TextAsset>($"SwipeLevels/level_{n:000}").text);

        [Test]
        public void Levels4to10_ParseAndStartStable([NUnit.Framework.Range(4, 10)] int n)
        {
            var lv = Load(n);
            Assert.AreEqual(n, lv.Id);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var e = new SwEngine(lv, attempt);
                Assert.IsFalse(e.AnyMatch());
                Assert.IsTrue(e.HasValidMove());
            }
        }

        [Test]
        public void Level5_PresetRocketBomb_Combo()
        {
            var e = new SwEngine(Load(5));
            var t = e.Swap(new SwPos(2, 2), new SwPos(2, 3));
            Assert.IsTrue(t.Waves[0].Fires[0].IsCombo);
            Assert.AreEqual(SwSpecial.Bomb, t.Waves[0].Fires[0].Kind2);
        }

        [Test]
        public void Level9_PresetPrismRocket_Converts()
        {
            var e = new SwEngine(Load(9));
            var t = e.Swap(new SwPos(2, 4), new SwPos(2, 3));
            Assert.Greater(t.Waves[0].Fires[0].Converted.Count, 0);
        }

        [Test]
        public void Level7_FiveLine_MakesPrism()
        {
            var e = new SwEngine(Load(7));
            var t = e.Swap(new SwPos(3, 3), new SwPos(4, 3));
            Assert.AreEqual(SwSpecial.Prism, t.Waves[0].Born.Single().Kind);
        }

        [Test]
        public void Level_BotSolvability([NUnit.Framework.Range(4, 10)] int n)
        {
            var (greedy, random, left) = SwBot.Measure(Load(n), 40);
            TestContext.WriteLine($"Bölüm {n}: açgözlü {greedy:P0}, rastgele {random:P0}, kazanınca ort. kalan hamle {left:F1}");
            Debug.Log($"[SwipeA3] Bölüm {n}: açgözlü {greedy:P0}, rastgele {random:P0}, kalan hamle {left:F1}");
            Assert.GreaterOrEqual(greedy, 0.85f, "İlk bölümlerde amaç başarı (D2).");
        }
    }
}
