using System;
using System.Collections.Generic;
using System.Linq;
using KatKat.Core.Swipe;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// Master V2 A6 kabul testleri (17_ACCEPTANCE A6, FIRST30): zincir, varil zincirleme patlaması, anahtar → çıkış → kapı,
    /// konveyör döngüsü ve doğrulaması, renkli enerji hücresi; 11–30. bölüm verisi (simetri, benzerlik, çözülebilirlik).
    /// </summary>
    public sealed class SwipeA6Tests
    {
        private static SwLevel Parse(string head, params string[] grid) =>
            SwLevelParser.Parse("id=950\ncolors=RWBT\nspecials=rocket,bomb,prism\nstars=100,200,300\nseed=6\n" + head + "\ngrid:\n" + string.Join("\n", grid));

        private static readonly string[] Empty7 = Enumerable.Repeat(".......", 7).ToArray();

        /// <summary>Eşleşmesiz dolgu (A3 ile aynı) üzerine hücre işaretleri.</summary>
        private static string[] Grid(params (int r, int c, string tok)[] set)
        {
            var g = new string[7, 7];
            for (int r = 0; r < 7; r++) for (int c = 0; c < 7; c++) g[r, c] = "RWBT"[(c + (r % 2) * 2) % 4].ToString();
            foreach (var s in set) g[s.r, s.c] = s.tok;
            return Enumerable.Range(0, 7).Select(r => string.Concat(Enumerable.Range(0, 7).Select(c => g[r, c]))).ToArray();
        }

        private static IEnumerable<SwHit> Hits(SwTurn t) => t.Waves.SelectMany(w => w.Hits);

        // ---- zincir ---------------------------------------------------------------------------------------------------

        [Test]
        public void Chain_StoneCannotMove_MatchBreaksChain_StoneStays()
        {
            var lv = Parse("size=7x7\nmoves=10\ngoals=chain:1,R:99", Empty7);
            var e = new SwEngine(lv);
            e.SetBoardForTest(Grid((2, 1, "zR")));
            Assert.AreEqual(SwOverlay.Chain, e.Cells[2, 1].Overlay);
            Assert.IsFalse(e.Swap(new SwPos(2, 1), new SwPos(1, 1)).Valid, "zincirli taş kaydırılamaz");

            var t = e.Swap(new SwPos(1, 2), new SwPos(2, 2)); // satır 2: R zR R
            Assert.IsTrue(t.Valid);
            var h = Hits(t).Single(x => x.What == SwGoalKind.Chain);
            Assert.AreEqual(new SwPos(2, 1), h.P);
            Assert.AreEqual(0, h.HpAfter);
            Assert.AreEqual(0, e.Goals.Single(g => g.Kind == SwGoalKind.Chain).Remaining);
            for (int r = 0; r < 7; r++) for (int c = 0; c < 7; c++) Assert.AreNotEqual(SwOverlay.Chain, e.Cells[r, c].Overlay);
        }

        // ---- varil ----------------------------------------------------------------------------------------------------

        [Test]
        public void Barrel_HitExplodes3x3_ChainsIntoNeighbourBarrel()
        {
            var lv = Parse("size=7x7\nmoves=10\ngoals=barrel:2,R:99", Empty7);
            var e = new SwEngine(lv);
            e.SetBoardForTest(Grid((3, 0, "hR"), (3, 3, "V"), (4, 4, "V")));
            Assert.AreEqual(SwObstacle.Barrel, e.Cells[3, 3].Obstacle);
            var t = e.Tap(new SwPos(3, 0));
            Assert.IsTrue(t.Valid);
            var blasts = t.Waves.SelectMany(w => w.Fires).Where(f => f.Barrel).ToList();
            Assert.AreEqual(2, blasts.Count, "roket ilk varili, ilk varilin patlaması ikinciyi tetikler");
            Assert.IsTrue(blasts.All(f => f.Kind == SwSpecial.Bomb));
            Assert.AreEqual(0, e.Goals.Single(g => g.Kind == SwGoalKind.Barrel).Remaining);
            for (int r = 0; r < 7; r++) for (int c = 0; c < 7; c++) Assert.AreNotEqual(SwObstacle.Barrel, e.Cells[r, c].Obstacle);
        }

        // ---- anahtar ve kapı -------------------------------------------------------------------------------------------

        private static SwLevel KeyLevel() => Parse("size=7x7\nmoves=10\ngoals=door:1,R:99\nexits=6,3",
            "d......", ".......", ".......", ".......", ".......", "...y...", ".......");

        [Test]
        public void Key_NeverMatches_NotHitByBomb()
        {
            var e = new SwEngine(KeyLevel());
            e.SetBoardForTest(Grid((0, 0, "d"), (2, 3, "y"), (2, 4, "bR")));
            Assert.IsTrue(e.Cells[2, 3].IsKey);
            var t = e.Tap(new SwPos(2, 4));
            Assert.IsTrue(t.Valid);
            Assert.IsFalse(t.Waves.SelectMany(w => w.Clears).Any(c => c.Color == 'K' && c.Fire >= 0), "bomba anahtarı kırmaz");
            Assert.IsFalse(t.Waves.SelectMany(w => w.Clears).Any(c => c.Color == 'K' && c.Fire < 0 && c.P.R != 6), "anahtar yalnız çıkışta ayrılır");
        }

        [Test]
        public void Key_ReachesExit_LeavesBoard_OpensDoor()
        {
            var e = new SwEngine(KeyLevel());
            e.SetBoardForTest(Grid((0, 0, "d"), (5, 3, "y"), (6, 4, "bR")));
            Assert.AreEqual(SwObstacle.Door, e.Cells[0, 0].Obstacle);
            var t = e.Tap(new SwPos(6, 4)); // (6,3) boşalır, anahtar çıkışa düşer
            Assert.IsTrue(t.Valid);
            Assert.IsTrue(t.Waves.SelectMany(w => w.Clears).Any(c => c.Color == 'K'), "anahtar çıkışta tahtadan ayrılır");
            Assert.IsTrue(Hits(t).Any(h => h.What == SwGoalKind.Door), "kapı açılır");
            Assert.AreNotEqual(SwObstacle.Door, e.Cells[0, 0].Obstacle);
            Assert.AreEqual(0, e.Goals.Single(g => g.Kind == SwGoalKind.Door).Remaining);
        }

        [Test]
        public void Door_IgnoresSpecialHits()
        {
            var e = new SwEngine(KeyLevel());
            e.SetBoardForTest(Grid((0, 0, "d"), (5, 3, "y"), (0, 3, "hR")));
            e.Tap(new SwPos(0, 3)); // yatay roket kapının satırında
            Assert.AreEqual(SwObstacle.Door, e.Cells[0, 0].Obstacle, "kapı yalnız anahtarla açılır");
        }

        // ---- enerji hücresi -------------------------------------------------------------------------------------------

        [Test]
        public void Energy_ChargedByOwnColourMatchNextToIt()
        {
            var lv = Parse("size=7x7\nmoves=10\ngoals=energy:1,W:99\nenergy=R",
                ".......", ".......", ".......", "...n...", ".......", ".......", ".......");
            var e = new SwEngine(lv);
            e.SetBoardForTest(new[] { "WBTWBTW", "TWBTWBT", "WBRRWTW", "TWBnRBT", "BTWBTWB", "WBTWBTW", "TWBTWBT" });
            Assert.AreEqual(SwObstacle.Energy, e.Cells[3, 3].Obstacle);
            Assert.AreEqual('R', e.Cells[3, 3].Color);
            int hp0 = e.Cells[3, 3].Hp;
            Assert.AreEqual(lv.HpEnergy, hp0);
            var t = e.Swap(new SwPos(2, 4), new SwPos(3, 4)); // satır 2: R R R, enerji hücresinin üstünde
            Assert.IsTrue(t.Valid);
            var first = t.Waves[0].Hits.Where(h => h.What == SwGoalKind.Energy).ToList();
            Assert.AreEqual(1, first.Count, "dalga başına hücre başı tek şarj");
            Assert.AreEqual(hp0 - 1, first[0].HpAfter);
        }

        [Test]
        public void Energy_OtherColourDoesNotCharge()
        {
            var lv = Parse("size=7x7\nmoves=10\ngoals=energy:1,W:99\nenergy=B",
                ".......", ".......", ".......", "...n...", ".......", ".......", ".......");
            var e = new SwEngine(lv);
            e.SetBoardForTest(new[] { "WBTWBTW", "TWBTWBT", "WBRRWTW", "TWBnRBT", "BTWBTWB", "WBTWBTW", "TWBTWBT" });
            var t = e.Swap(new SwPos(2, 4), new SwPos(3, 4));
            Assert.IsTrue(t.Valid);
            Assert.IsFalse(t.Waves[0].Hits.Any(h => h.What == SwGoalKind.Energy), "kırmızı eşleşme mavi hücreyi şarj etmez");
        }

        // ---- konveyör -------------------------------------------------------------------------------------------------

        private static SwLevel ConvLevel() => SwLevelParser.Parse(
            "id=951\ncolors=RWBT\nspecials=rocket\nstars=100,200,300\nseed=7\nsize=7x7\nmoves=10\ngoals=R:99\ngrid:\n" +
            string.Join("\n", Empty7) + "\nconveyor:\n.......\n.......\n..>v...\n..^<...\n.......\n.......\n.......");

        [Test]
        public void Conveyor_ClosedLoop_ShiftsAllCellsOneStep()
        {
            var e = new SwEngine(ConvLevel());
            Assert.IsTrue(e.HasConveyor);
            e.SetBoardForTest(Grid());
            int a = e.Cells[2, 2].Id, b = e.Cells[2, 3].Id, c = e.Cells[3, 3].Id, d = e.Cells[3, 2].Id, other = e.Cells[0, 0].Id;
            var t = e.ConveyorForTest();
            Assert.AreEqual(0, t.Waves.Count, "bu dizilimde dönüş eşleşme kurmaz");
            Assert.AreEqual(4, t.Conveyor.Count);
            Assert.AreEqual(a, e.Cells[2, 3].Id);
            Assert.AreEqual(b, e.Cells[3, 3].Id);
            Assert.AreEqual(c, e.Cells[3, 2].Id);
            Assert.AreEqual(d, e.Cells[2, 2].Id);
            Assert.AreEqual(other, e.Cells[0, 0].Id, "bant dışı hücre yerinde");
        }

        [Test]
        public void Conveyor_RunsAfterEachValidMove()
        {
            var e = new SwEngine(ConvLevel());
            Assert.IsTrue(e.FindHint(out var p, out var q));
            var t = e.Swap(p, q);
            Assert.IsTrue(t.Valid);
            Assert.GreaterOrEqual(t.ConveyorAt, 0, "geçerli hamleden sonra bant bir adım döner");
        }

        [TestCase("..>....\n.......", TestName = "Conveyor_OpenChain_Rejected")]
        [TestCase("..>v<..\n..^<^..", TestName = "Conveyor_TwoIntoOne_Rejected")]
        public void Conveyor_Invalid_Rejected(string rows23)
        {
            string conv = ".......\n.......\n" + rows23 + "\n.......\n.......\n.......";
            Assert.Throws<FormatException>(() => SwLevelParser.Parse(
                "id=952\ncolors=RWBT\nspecials=rocket\nstars=100,200,300\nsize=7x7\nmoves=10\ngoals=R:9\ngrid:\n" + string.Join("\n", Empty7) + "\nconveyor:\n" + conv));
        }

        [Test]
        public void Conveyor_OverBlocker_Rejected()
        {
            var g = Empty7.ToArray(); g[2] = "..k....";
            Assert.Throws<FormatException>(() => SwLevelParser.Parse(
                "id=953\ncolors=RWBT\nspecials=rocket\nstars=100,200,300\nsize=7x7\nmoves=10\ngoals=R:9\ngrid:\n" + string.Join("\n", g) +
                "\nconveyor:\n.......\n.......\n..>v...\n..^<...\n.......\n.......\n......."));
        }

        [TestCase("d......", "", TestName = "Door_WithoutKey_Rejected")]
        [TestCase("...y...", "", TestName = "Key_WithoutExit_Rejected")]
        [TestCase("...y...", "exits=6,0\n", TestName = "Exit_OnBlocker_Rejected")]
        public void KeyDoor_Invalid_Rejected(string row0, string exits)
        {
            var g = Empty7.ToArray(); g[0] = row0; g[6] = "k......";
            Assert.Throws<FormatException>(() => SwLevelParser.Parse(
                "id=954\ncolors=RWBT\nspecials=rocket\nstars=100,200,300\nsize=7x7\nmoves=10\ngoals=R:9\n" + exits + "grid:\n" + string.Join("\n", g)));
        }

        // ---- 11–30. bölüm verisi ---------------------------------------------------------------------------------------

        private static SwLevel Load(int n) => SwLevelParser.Parse(Resources.Load<TextAsset>($"SwipeLevels/level_{n:000}").text);

        private const string Blockers = "kKscjgizvdDn";

        [Test]
        public void Levels11to30_ParseAndStartStable([NUnit.Framework.Range(11, 30)] int n)
        {
            var lv = Load(n);
            Assert.AreEqual(n, lv.Id);
            Assert.GreaterOrEqual(lv.Moves, 6);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var e = new SwEngine(lv, attempt);
                Assert.IsFalse(e.AnyMatch(), $"Bölüm {n}: başlangıçta hazır eşleşme");
                Assert.IsTrue(e.HasValidMove(), $"Bölüm {n}: başlangıçta hamle yok");
                Assert.IsEmpty(e.Errors);
            }
        }

        /// <summary>Kullanıcı kararı (2026-12-11): engel dizilimi sol-sağ ayna simetrik. Anahtar çiftinde (y/Y) yalnız konum aynalanır; tek anahtar serbest.</summary>
        [Test]
        public void Levels1to30_ObstacleLayout_IsSymmetric([NUnit.Framework.Range(1, 30)] int n)
        {
            var lv = Load(n);
            int keyCount = lv.Grid.Sum(row => row.Count(ch => ch == 'y' || ch == 'Y'));
            for (int r = 0; r < lv.Rows; r++)
                for (int c = 0; c < lv.Cols; c++)
                {
                    char a = lv.Grid[r][c], b = lv.Grid[r][lv.Cols - 1 - c];
                    bool o = Blockers.IndexOf(a) >= 0, m = Blockers.IndexOf(b) >= 0;
                    Assert.AreEqual(o, m, $"Bölüm {n}: ({r},{c}) engel dizilimi simetrik değil.");
                    if (o) Assert.AreEqual(a, b, $"Bölüm {n}: ({r},{c}) eş engel farklı.");
                    if (keyCount >= 2) Assert.AreEqual(a == 'y' || a == 'Y', b == 'y' || b == 'Y', $"Bölüm {n}: ({r},{c}) anahtar konumu simetrik değil.");
                }
        }

        /// <summary>08_LEVELS benzerlik kuralı: aynı tahta + hedef + engel birleşimi son 10 bölümde tekrar etmez.</summary>
        [Test]
        public void Levels1to30_NoRepeatWithinTen()
        {
            var sig = new Dictionary<int, string>();
            for (int n = 1; n <= 30; n++)
            {
                var lv = Load(n);
                var kinds = string.Join(",", lv.Goals.Select(g => g.Kind == SwGoalKind.Color ? "C" : g.Kind.ToString()).OrderBy(x => x));
                var obst = string.Concat(lv.Grid.Select(row => string.Concat(row.Select(ch => Blockers.IndexOf(ch) >= 0 ? ch : '.'))));
                sig[n] = $"{lv.Cols}x{lv.Rows}|{kinds}|{obst}";
                for (int k = Math.Max(1, n - 10); k < n; k++)
                    Assert.AreNotEqual(sig[k], sig[n], $"Bölüm {n}, bölüm {k} ile aynı tahta+hedef+engel.");
            }
        }

        /// <summary>D3: yıldırım 24'ten, girdap 25'ten önce açılmaz; ilk 30'da lav ve portal yok.</summary>
        [Test]
        public void Levels1to30_IntroOrder()
        {
            for (int n = 1; n <= 30; n++)
            {
                var lv = Load(n);
                var text = Resources.Load<TextAsset>($"SwipeLevels/level_{n:000}").text;
                string sp = text.Split('\n').FirstOrDefault(l => l.StartsWith("specials=")) ?? "";
                if (n < 24) Assert.IsFalse(sp.Contains("lightning"), $"Bölüm {n}: yıldırım 24'ten önce");
                if (n < 25) Assert.IsFalse(sp.Contains("vortex"), $"Bölüm {n}: girdap 25'ten önce");
                Assert.AreEqual(0, lv.Portals.Count, $"Bölüm {n}: portal ilk 30'da yok");
            }
        }

        [Test]
        public void Levels11to30_BotSolvability([NUnit.Framework.Range(11, 30)] int n)
        {
            var (greedy, random, left) = SwBot.Measure(Load(n), 30);
            TestContext.WriteLine($"Bölüm {n}: açgözlü {greedy:P0}, rastgele {random:P0}, kazanınca ort. kalan hamle {left:F1}");
            Debug.Log($"[SwipeA6] Bölüm {n}: açgözlü {greedy:P0}, rastgele {random:P0}, kalan hamle {left:F1}");
            Assert.GreaterOrEqual(greedy, 0.7f, "Mantıkla çözülebilir olmalı (açgözlü bot).");
            Assert.LessOrEqual(random, 0.6f, "Rastgele oyunla geçilmemeli.");
        }
    }
}
