using System.Collections.Generic;
using System.Linq;
using KatKat.Core.Swipe;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// Level Art aşama B (2026-12-12): maskeli tahta. Boşlukta taş/karo/dolum yok, yer çekimi boşluğu geçmez (her bölme
    /// kendi tepesinden dolar), karıştırma ada içinde, roket boşluğu geçer ama kapıda durur (K5), bomba maskeye kırpılır,
    /// maske verisi denetlenir; C01 "Kristal hilal" (1101) bölüm dosyası.
    /// </summary>
    public sealed class SwipeMaskTests
    {
        private const string All = "rocket,bomb,prism,hunter,lightning,vortex";
        private static readonly string[] C01 = { "..####.", ".######", "###....", "###....", "###....", ".######", "..####." };
        private static readonly string[] TwoIslands = { "###.###", "###.###", "###.###", "###.###", "###.###", "###.###", "###.###" };

        private static string Rows(IEnumerable<string> rows) => string.Join("\n", rows);

        private static string Text(string[] mask, string goals = "R:99", int moves = 30, string extra = "", string[] grid = null)
        {
            int rows = mask?.Length ?? 7, cols = mask?[0].Length ?? 7;
            grid ??= Enumerable.Repeat(new string('.', cols), rows).ToArray();
            return $"id=902\nsize={cols}x{rows}\ncolors=RWBT\nmoves={moves}\ngoals={goals}\nspecials={All}\nstars=100,200,300\nseed=9\n{extra}" +
                   (mask != null ? $"mask:\n{Rows(mask)}\n" : "") + $"grid:\n{Rows(grid)}";
        }

        private static SwLevel Lv(string[] mask, string goals = "R:99", int moves = 30) => SwLevelParser.Parse(Text(mask, goals, moves));

        /// <summary>Eşleşmesiz dolgu (oynanabilir hücrelerde RWBT kaydırmalı), boşlukta '.', üstüne belirtilen işaretler.</summary>
        private static string[] Board(string[] mask, params (int r, int c, string tok)[] set)
        {
            int rows = mask.Length, cols = mask[0].Length;
            var g = new string[rows, cols];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    g[r, c] = mask[r][c] == '.' ? "." : "RWBT"[(c + (r % 2) * 2) % 4].ToString();
            foreach (var s in set) g[s.r, s.c] = s.tok;
            var res = new string[rows];
            for (int r = 0; r < rows; r++) { var sb = new System.Text.StringBuilder(); for (int c = 0; c < cols; c++) sb.Append(g[r, c]); res[r] = sb.ToString(); }
            return res;
        }

        private static SwEngine Engine(string[] mask, params (int r, int c, string tok)[] set)
        {
            var e = new SwEngine(Lv(mask));
            e.SetBoardForTest(Board(mask, set));
            return e;
        }

        private static void AssertVoidsEmpty(SwEngine e, string when)
        {
            for (int r = 0; r < e.Rows; r++)
                for (int c = 0; c < e.Cols; c++)
                    if (e.IsVoid(r, c))
                    {
                        var x = e.Cells[r, c];
                        Assert.IsTrue(x.Color == '\0' && x.Obstacle == SwObstacle.None && x.Overlay == SwOverlay.None, $"{when}: boşluk ({r},{c}) dolu");
                        Assert.AreEqual(0, e.AmountAt(r, c), $"{when}: boşlukta malzeme");
                    }
        }

        private static string Snapshot(SwEngine e)
        {
            var sb = new System.Text.StringBuilder();
            for (int r = 0; r < e.Rows; r++)
            {
                for (int c = 0; c < e.Cols; c++) { var x = e.Cells[r, c]; sb.Append(x.Color == '\0' ? '.' : x.Color).Append((int)x.Special).Append((int)x.Obstacle).Append(x.Hp); }
                sb.Append('|');
            }
            return sb.Append(e.Score).Append('/').Append(e.MovesLeft).ToString();
        }

        // ---- C01 bölüm dosyası ----------------------------------------------------------------------------------------

        [Test]
        public void C01_File_MaskThemeAndGoalsAsBrief()
        {
            var ta = Resources.Load<TextAsset>("SwipeLevels/level_1101");
            Assert.IsNotNull(ta, "level_1101 bulunamadı");
            var lv = SwLevelParser.Parse(ta.text);
            Assert.AreEqual(1101, lv.Id);
            Assert.AreEqual("crystalarc", lv.Theme); // 2026-12-12: modüler C01 teması
            CollectionAssert.AreEqual(C01, lv.Mask, "Maske paketteki C01.json ile birebir olmalı");
            Assert.AreEqual(29, lv.Mask.Sum(row => row.Count(ch => ch == '#')));
            Assert.AreEqual(SwGoalKind.Wood, lv.Goals.Single().Kind);
            Assert.AreEqual(11, lv.Goals.Single().Target);
            // Kasalar iç kenarda: her kasanın en az bir komşusu iç boşluk (satır 2–4, sütun 3–6) ya da kasa sütunu iç boşluğa bakar.
            for (int r = 0; r < lv.Rows; r++)
                for (int c = 0; c < lv.Cols; c++)
                    if (lv.Grid[r][c] == 'k')
                    {
                        bool inner = (r == 1 || r == 5) && c >= 3 || c == 2 && r >= 2 && r <= 4;
                        Assert.IsTrue(inner, $"Kasa ({r},{c}) iç kenarda değil");
                    }
            var e = new SwEngine(lv);
            AssertVoidsEmpty(e, "başlangıç");
            Assert.IsFalse(e.AnyMatch(), "Başlangıçta hazır eşleşme olmamalı (otomatik kazanma yok)");
            Assert.IsTrue(e.HasValidMove());
            Assert.AreEqual(1, e.IslandOf(0, 2), "C01 tek alan");
            for (int r = 0; r < 7; r++) for (int c = 0; c < 7; c++) Assert.AreEqual(C01[r][c] == '.', e.IsVoid(r, c));
        }

        [Test]
        public void C01_GreedyAlwaysSolvesWithLargeBudget()
        {
            var lv = SwLevelParser.Parse(Resources.Load<TextAsset>("SwipeLevels/level_1101").text);
            lv.Moves = 60;
            for (int seed = 0; seed < 20; seed++)
                Assert.AreEqual(SwResult.Win, SwBot.PlayGreedy(new SwEngine(lv, seed), seed * 31 + 7), $"tohum {seed}: hedefe erişim yok");
        }

        // ---- boşluk kuralları -------------------------------------------------------------------------------------------

        [Test]
        public void Voids_NeverHoldStones_OverManyBotTurns()
        {
            var lv = SwLevelParser.Parse(Resources.Load<TextAsset>("SwipeLevels/level_1101").text);
            lv.Moves = 80;
            lv.Specials = SwSpecialSet.Rocket | SwSpecialSet.Bomb | SwSpecialSet.Prism | SwSpecialSet.Hunter | SwSpecialSet.Lightning | SwSpecialSet.Vortex;
            for (int seed = 0; seed < 12; seed++)
            {
                var e = new SwEngine(lv, seed);
                var rng = new SwRng(seed + 5);
                for (int turn = 0; turn < 80 && e.Result == SwResult.Playing; turn++)
                {
                    var moves = SwBot.ValidMoves(e);
                    if (moves.Count == 0) break;
                    var t = SwBot.Apply(e, moves[rng.Next(moves.Count)]);
                    AssertVoidsEmpty(e, $"tohum {seed} tur {turn}");
                    foreach (var w in t.Waves)
                    {
                        foreach (var f in w.Fires) foreach (var q in f.Area) Assert.IsFalse(e.IsVoid(q.R, q.C), "Boşlukta darbe (hayali hücre) olmamalı");
                        foreach (var fl in w.Falls) Assert.IsFalse(e.IsVoid(fl.ToR, fl.C), "Boşluğa düşüş olmamalı");
                        foreach (var cl in w.Clears) Assert.IsFalse(e.IsVoid(cl.P.R, cl.P.C));
                    }
                }
            }
        }

        [Test]
        public void Gravity_DoesNotCrossVoid_EachSegmentRefillsFromItsOwnTop()
        {
            // Sütun 3: üst kol (satır 0–1) ve alt kol (satır 5–6) arasında boşluk. Alt kolda eşleşme: üst kol taşları yerinde kalır.
            var e = Engine(C01, (6, 2, "R"), (6, 3, "R"), (6, 4, "W"), (5, 4, "R"), (6, 5, "B"));
            var t = e.Swap(new SwPos(5, 4), new SwPos(6, 4));
            Assert.IsTrue(t.Valid);
            bool spawnedLow = false;
            foreach (var w in t.Waves)
                foreach (var f in w.Falls)
                {
                    if (f.C != 3 && f.C != 4 || f.ToR < 5) continue;
                    if (f.Spawned) { Assert.AreEqual(5, f.FromR, "Alt kol kendi tepesinden (satır 5) dolar"); spawnedLow = true; }
                    else Assert.GreaterOrEqual(f.FromR, 5, "Boşluğun üstünden taş gelmemeli");
                }
            Assert.IsTrue(spawnedLow, "Alt kolda dolum olmalı");
            AssertVoidsEmpty(e, "eşleşme sonrası");
        }

        [Test]
        public void Shuffle_KeepsColorsWithinEachIsland()
        {
            var e = Engine(TwoIslands);
            Assert.AreNotEqual(e.IslandOf(0, 0), e.IslandOf(0, 4));
            Assert.AreEqual(0, e.IslandOf(0, 3));
            string Bag(int island)
            {
                var l = new List<char>();
                for (int r = 0; r < 7; r++) for (int c = 0; c < 7; c++) if (e.IslandOf(r, c) == island && e.Cells[r, c].HasStone) l.Add(e.Cells[r, c].Color);
                l.Sort();
                return new string(l.ToArray());
            }
            string a = Bag(1), b = Bag(2);
            e.Shuffle();
            Assert.AreEqual(a, Bag(1));
            Assert.AreEqual(b, Bag(2));
            AssertVoidsEmpty(e, "karıştırma");
            Assert.IsFalse(e.AnyMatch());
            Assert.IsTrue(e.HasValidMove());
        }

        // ---- K5 roket, bomba --------------------------------------------------------------------------------------------

        [Test]
        public void RocketV_CrossesVoid_HitsCrateOnOtherArm()
        {
            var e = Engine(C01, (0, 3, "vR"), (1, 3, "k"), (5, 3, "k"));
            var t = e.Tap(new SwPos(0, 3));
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(SwObstacle.None, e.Cells[1, 3].Obstacle);
            Assert.AreEqual(SwObstacle.None, e.Cells[5, 3].Obstacle, "Roket boşluğu geçip karşı koldaki kasayı vurmalı");
            var fire = t.Waves.SelectMany(w => w.Fires).First(f => f.Kind == SwSpecial.RocketV);
            CollectionAssert.Contains(fire.Area, new SwPos(6, 3));
            Assert.IsFalse(fire.Area.Any(q => e.IsVoid(q.R, q.C)), "Boşlukta darbe yok");
            Assert.AreEqual(-1, fire.StopLo); Assert.AreEqual(-1, fire.StopHi);
        }

        [Test]
        public void RocketH_CrossesVoid_BetweenIslands()
        {
            var e = Engine(TwoIslands, (3, 1, "hR"), (3, 5, "k"));
            e.Tap(new SwPos(3, 1));
            Assert.AreEqual(SwObstacle.None, e.Cells[3, 5].Obstacle, "Karşı adadaki kasa vurulmalı");
            AssertVoidsEmpty(e, "roket");
        }

        [Test]
        public void Rocket_StopsAtUnbreakableDoor()
        {
            var e = new SwEngine(Lv(null));
            e.SetBoardForTest(Board(Enumerable.Repeat("#######", 7).ToArray(), (3, 0, "k"), (3, 2, "hR"), (3, 4, "d"), (3, 6, "k")));
            var t = e.Tap(new SwPos(3, 2));
            var fire = t.Waves.SelectMany(w => w.Fires).First(f => f.Kind == SwSpecial.RocketH);
            Assert.AreEqual(SwObstacle.None, e.Cells[3, 0].Obstacle, "Bariyersiz yön tahta sonuna gider");
            Assert.AreEqual(SwObstacle.Door, e.Cells[3, 4].Obstacle, "Kapı darbe almaz");
            Assert.AreEqual(SwObstacle.Wood, e.Cells[3, 6].Obstacle, "Kapının ardı vurulmaz (K5)");
            Assert.AreEqual(4, fire.StopHi);
            Assert.AreEqual(-1, fire.StopLo);
        }

        [Test]
        public void RocketCombo_StopsAtDoorToo()
        {
            var e = new SwEngine(Lv(null));
            e.SetBoardForTest(Board(Enumerable.Repeat("#######", 7).ToArray(), (3, 2, "hR"), (3, 3, "vW"), (3, 5, "d"), (3, 6, "k"), (0, 3, "d"), (1, 2, "k")));
            e.Swap(new SwPos(3, 2), new SwPos(3, 3));
            Assert.AreEqual(SwObstacle.Wood, e.Cells[3, 6].Obstacle, "Birleşim de kapıda durur");
        }

        [Test]
        public void Bomb_ClippedToMask()
        {
            var e = Engine(C01, (1, 2, "bR"));
            var t = e.Tap(new SwPos(1, 2));
            var fire = t.Waves.SelectMany(w => w.Fires).First(f => f.Kind == SwSpecial.Bomb);
            Assert.IsFalse(fire.Area.Any(q => e.IsVoid(q.R, q.C)), "Bomba alanı maskeye kırpılır");
            CollectionAssert.Contains(fire.Area, new SwPos(2, 2));
            CollectionAssert.DoesNotContain(fire.Area, new SwPos(0, 1));
        }

        // ---- veri ve deterministiklik -----------------------------------------------------------------------------------

        [Test]
        public void SameSeedAndMoves_SameResult()
        {
            var lv = SwLevelParser.Parse(Resources.Load<TextAsset>("SwipeLevels/level_1101").text);
            var a = new SwEngine(lv, 3); var b = new SwEngine(lv, 3);
            for (int i = 0; i < 12 && a.Result == SwResult.Playing; i++)
            {
                var m = SwBot.ValidMoves(a)[0];
                SwBot.Apply(a, m); SwBot.Apply(b, m);
                Assert.AreEqual(Snapshot(a), Snapshot(b));
            }
        }

        [Test]
        public void MaskValidation_RejectsBadData()
        {
            var grid = Enumerable.Repeat(".......", 7).ToArray();
            grid[0] = "k......";
            Assert.Throws<System.FormatException>(() => SwLevelParser.Parse(Text(C01, grid: grid)), "Boşlukta ızgara işareti");
            Assert.Throws<System.FormatException>(() => SwLevelParser.Parse(Text(new[] { "..####.", ".######", "###x...", "###....", "###....", ".######", "..####." })), "Bilinmeyen maske işareti");
            Assert.Throws<System.FormatException>(() => SwLevelParser.Parse(Text(C01.Take(6).ToArray(), grid: Enumerable.Repeat(".......", 7).ToArray()).Replace("size=7x6", "size=7x7")), "Maske satır sayısı");
            Assert.Throws<System.FormatException>(() => SwLevelParser.Parse(Text(C01, extra: "theme=moon\n")), "Bilinmeyen tema");
            // Level Art su aileleri: kanal boşlukta durabilir (boru/şelale/hazne); konveyör duramaz.
            var env = "env:\n" + Rows(new[] { "w......", "=......", "o......", ".......", ".......", ".......", "......." }) + "\n";
            Assert.DoesNotThrow(() => SwLevelParser.Parse(Text(C01, extra: "") + "\n" + env), "Boşlukta kanal geçerli");
            var conv = "conveyor:\n" + Rows(new[] { ">v.....", "^<.....", ".......", ".......", ".......", ".......", "......." }) + "\n";
            Assert.Throws<System.FormatException>(() => SwLevelParser.Parse(Text(C01, extra: "") + "\n" + conv), "Boşlukta konveyör");
            var bad = Enumerable.Repeat(".......", 7).ToArray(); bad[0] = "k......";
            Assert.Throws<System.FormatException>(() => SwLevelParser.Parse(Text(C01, grid: bad)), "Boşlukta kasa (mekanizma değil)");
            Assert.Throws<System.FormatException>(() => SwLevelParser.Parse(Text(new[] { ".......", ".......", ".......", "..#....", "..#....", ".......", "......." })), "En az 9 hücre");
            // '#' ile başlayan maske satırı yorum sayılmaz.
            Assert.DoesNotThrow(() => SwLevelParser.Parse(Text(C01, extra: "theme=cosmic\n")));
        }

        [Test]
        public void PhaseMask_IsParsed()
        {
            var text = Text(TwoIslands, "R:3") + "\nphase:\ngoals=W:3\nmask:\n" + Rows(Enumerable.Repeat("#######", 7)) + "\ngrid:\n" + Rows(Enumerable.Repeat(".......", 7));
            var lv = SwLevelParser.Parse(text);
            Assert.AreEqual(1, lv.Phases.Count);
            Assert.IsNotNull(lv.Phases[0].Mask);
            Assert.AreEqual("#######", lv.Phases[0].Mask[3]);
        }

        [Test]
        public void ExistingRectangularLevels_HaveNoMask()
        {
            for (int n = 1; n <= 30; n++)
            {
                var lv = SwLevelParser.Parse(Resources.Load<TextAsset>($"SwipeLevels/level_{n:000}").text);
                Assert.IsNull(lv.Mask, $"Bölüm {n} değişmemeli");
                Assert.IsFalse(new SwEngine(lv).HasMask);
            }
        }
    }
}
