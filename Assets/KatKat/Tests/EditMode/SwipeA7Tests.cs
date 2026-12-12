using System;
using System.Collections.Generic;
using System.Linq;
using KatKat.Core.Swipe;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// Master V2 A7 kabul testleri (17_ACCEPTANCE A7): dişli ve vana (D6), üretici (tohumdan deterministik, geçerli aday),
    /// 31–1000 katalog dosyaları (ayrıştırma, kararlı başlangıç, simetri, son 10 bölümle benzerlik yok, örnek bot ölçümü).
    /// </summary>
    public sealed class SwipeA7Tests
    {
        private static readonly string[] Empty7 = Enumerable.Repeat(".......", 7).ToArray();

        private static SwLevel Parse(string head, params string[] grid) =>
            SwLevelParser.Parse("id=960\ncolors=RWBT\nspecials=rocket,bomb,prism\nstars=100,200,300\nseed=6\nsize=7x7\nmoves=10\n" + head + "\ngrid:\n" + string.Join("\n", grid));

        private static readonly string[] Matchless = { "WBTWBTW", "TWBTWBT", "WBRRWTW", "TWBqRBT", "BTWBTWB", "WBTWBTW", "dmTWBTd" };

        // ---- dişli ve vana ---------------------------------------------------------------------------------------------

        [Test]
        public void Gear_TurnsOncePerWaveOnAdjacentMatch_AnyColour()
        {
            var lv = Parse("goals=gear:1,W:99\nhp=gear:3", "...q...", ".......", ".......", ".......", ".......", ".......", "d.....d");
            var e = new SwEngine(lv);
            e.SetBoardForTest(Matchless);
            Assert.AreEqual(SwObstacle.Gear, e.Cells[3, 3].Obstacle);
            Assert.AreEqual(3, e.Cells[3, 3].Hp);
            var t = e.Swap(new SwPos(2, 4), new SwPos(3, 4)); // satır 2: R R R, dişlinin üstünde
            Assert.IsTrue(t.Valid);
            var h = t.Waves[0].Hits.Where(x => x.What == SwGoalKind.Gear).ToList();
            Assert.AreEqual(1, h.Count, "dalga başına tek dönüş");
            Assert.AreEqual(2, h[0].HpAfter);
        }

        [Test]
        public void Gear_NotTurnedBySpecials()
        {
            var lv = Parse("goals=gear:1,W:99\nhp=gear:3", "...q...", ".......", ".......", ".......", ".......", ".......", "d.....d");
            var e = new SwEngine(lv);
            var rows = (string[])Matchless.Clone();
            rows[3] = "hTTWqRBT";
            e.SetBoardForTest(rows);
            e.Tap(new SwPos(3, 0)); // yatay roket dişlinin satırında
            Assert.AreEqual(SwObstacle.Gear, e.Cells[3, 3].Obstacle);
            Assert.AreEqual(3, e.Cells[3, 3].Hp, "dişli yalnız komşu eşleşmeyle döner (D6)");
        }

        [Test]
        public void Gear_LastTurn_OpensSameNumberDoorsAndValves()
        {
            var lv = Parse("goals=gear:1,door:1,W:99\nhp=gear:1", "...q...", ".......", ".......", ".......", ".......", ".......", "dm...md");
            var e = new SwEngine(lv);
            var rows = (string[])Matchless.Clone(); rows[6] = "dmTWTmd";
            e.SetBoardForTest(rows);
            Assert.AreEqual(SwObstacle.Valve, e.Cells[6, 1].Obstacle);
            var t = e.Swap(new SwPos(2, 4), new SwPos(3, 4));
            Assert.IsTrue(t.Valid);
            Assert.AreNotEqual(SwObstacle.Gear, e.Cells[3, 3].Obstacle, "görevini yapan dişli çıkar");
            foreach (var c in new[] { 0, 1, 5, 6 }) Assert.AreEqual(SwObstacle.None, e.Cells[6, c].Obstacle, $"(6,{c}) açılmalı");
            Assert.AreEqual(0, e.Goals.Single(g => g.Kind == SwGoalKind.Gear).Remaining);
            Assert.AreEqual(0, e.Goals.Single(g => g.Kind == SwGoalKind.Door).Remaining);
        }

        [Test]
        public void Valve_BlocksFlowUntilOpened()
        {
            var text = "id=961\ncolors=RWBT\nspecials=rocket\nstars=100,200,300\nseed=3\nsize=7x7\nmoves=10\ngoals=water:4\ncap=water:8\nrate=water:2\n" +
                       "grid:\n.......\n.......\n...m...\n.......\n.......\n.q.....\n.......\nenv:\n...w...\n...=...\n...=...\n...=...\n...=...\n...=...\n...o...";
            Assert.Throws<FormatException>(() => SwLevelParser.Parse(text.Replace(".q.....", ".......")), "vana dişlisiz olamaz");
            var e = new SwEngine(SwLevelParser.Parse(text));
            for (int k = 0; k < 6; k++) e.EnvTickForTest();
            Assert.AreEqual(0, e.CollectedWater, "kapalı vana suyu geçirmez");
            Assert.AreEqual(e.EnvTotal, e.EnvBalance(), "korunum");
        }

        [TestCase("m......", TestName = "Valve_WithoutGear_Rejected")]
        [TestCase("M..q...", TestName = "Valve2_WithGear1_Rejected")]
        public void Valve_Invalid_Rejected(string row)
        {
            var g = Empty7.ToArray(); g[3] = row;
            Assert.Throws<FormatException>(() => Parse("goals=R:9", g));
        }

        // ---- üretici ----------------------------------------------------------------------------------------------------

        private static List<SwCatalogEntry> Catalog() =>
            SwGenerator.ParseCatalog(System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "../StoneBurst_Master_V2/levels/catalog.json")));

        [Test]
        public void Catalog_Has1000_WithFocusBands()
        {
            var c = Catalog();
            Assert.AreEqual(1000, c.Count);
            Assert.AreEqual("gear", c[30].Focus);
            Assert.AreEqual("final", c[999].Focus);
        }

        [Test]
        public void Generator_IsDeterministic_AndCoversEveryFocus()
        {
            var cat = Catalog();
            foreach (var focus in new[] { "gear", "water", "energy", "sand", "ice", "lava", "portal", "combined", "phases", "final" })
            {
                var entry = cat.First(x => x.Focus == focus && x.Id > 30);
                var a = SwGenerator.Build(entry, 0);
                var b = SwGenerator.Build(entry, 0);
                Assert.AreEqual(a.Text, b.Text, $"{focus}: aynı tohum aynı tahta");
                bool any = false;
                for (int v = 0; v < 12 && !any; v++) any = SwGenerator.Build(entry, v).Reject == null;
                Assert.IsTrue(any, $"{focus}: geçerli aday üretilemedi");
            }
        }

        [Test]
        public void Similarity_SameBoardAndGoals_IsRejected()
        {
            var e = Catalog().First(x => x.Id == 31);
            var a = SwGenerator.Build(e, 0);
            Assert.IsTrue(SwGenerator.TooSimilar(a, SwGenerator.Build(e, 0), out float j));
            Assert.AreEqual(1f, j);
        }

        // ---- 31–1000 dosyaları ---------------------------------------------------------------------------------------------

        private static SwLevel Load(int n)
        {
            var ta = Resources.Load<TextAsset>($"SwipeLevels/level_{n:000}");
            Assert.IsNotNull(ta, $"Bölüm {n} dosyası yok");
            return SwLevelParser.Parse(ta.text);
        }

        private const string Blockers = "kKscjgizvdDnqQmM";

        [Test]
        public void Levels31to1000_ParseStableSymmetric()
        {
            var bad = new List<string>();
            for (int n = 31; n <= 1000; n++)
            {
                SwLevel lv;
                try { lv = Load(n); } catch (Exception ex) { bad.Add($"{n}: {ex.Message}"); continue; }
                if (lv.Id != n) bad.Add($"{n}: id {lv.Id}");
                if (lv.Moves < 6 || lv.Moves > 40) bad.Add($"{n}: hamle {lv.Moves}");
                var e = new SwEngine(lv, 0);
                if (e.AnyMatch() || !e.HasValidMove() || e.Errors.Count > 0) bad.Add($"{n}: başlangıç kararsız");
                foreach (var grid in new[] { lv.Grid }.Concat(lv.Phases.Select(p => p.Grid)))
                    for (int r = 0; r < lv.Rows; r++)
                        for (int c = 0; c < lv.Cols; c++)
                        {
                            char a = grid[r][c], b = grid[r][lv.Cols - 1 - c];
                            bool o = Blockers.IndexOf(a) >= 0, m = Blockers.IndexOf(b) >= 0;
                            if (o != m || o && a != b) { bad.Add($"{n}: ({r},{c}) simetri"); r = lv.Rows; break; }
                        }
            }
            Assert.IsEmpty(bad, string.Join("\n", bad.Take(30)));
        }

        [Test]
        public void Levels1to1000_NoSimilarComboWithinTen()
        {
            var sig = new Dictionary<int, SwCandidate>();
            var bad = new List<string>();
            for (int n = 1; n <= 1000; n++)
            {
                sig[n] = SwGenerator.Signature(Load(n));
                if (n <= 30) continue; // ilk 30 el yapımı (A6 testi ayrı)
                for (int k = Math.Max(1, n - 10); k < n; k++)
                    if (SwGenerator.TooSimilar(sig[n], sig[k], out float j)) bad.Add($"{n}~{k} (J {j:0.00})");
            }
            Assert.IsEmpty(bad, string.Join(", ", bad.Take(30)));
        }

        [Test]
        public void Levels31to1000_BotSample([NUnit.Framework.Range(50, 1000, 50)] int n)
        {
            var (greedy, random, left) = SwBot.Measure(Load(n), 20);
            Debug.Log($"[SwipeA7] Bölüm {n}: açgözlü {greedy:P0}, rastgele {random:P0}, kalan hamle {left:F1}");
            Assert.GreaterOrEqual(greedy, 0.6f, "mantıkla çözülebilir (örnek ölçüm, 20 tohum)");
            Assert.LessOrEqual(random, 0.5f, "rastgele oyunla geçilmemeli");
        }
    }
}
