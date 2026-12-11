using System.Linq;
using KatKat.Core.Swipe;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// Master V2 A2 çekirdek kabul testleri (17_ACCEPTANCE A2, 01_CORE, 10_QA): geçersiz swap hamle tüketmez, geçerli swap
    /// bir hamle, zincirleme ücretsiz, son hamlede kazanma öncelikli, karıştırma, 4'lü roket / L-T bomba / kapalı özel,
    /// ahşap kasa dalga başına tek hasar, özel ateşleme ve zincir, tohum + girdi ile aynı sonuç, 1–3. bölüm verisi.
    /// </summary>
    public sealed class SwipeA2Tests
    {
        private static SwLevel TestLevel(int moves = 12, string goals = "R:3", string specials = "rocket,bomb")
        {
            var text = $"id=900\nsize=5x5\ncolors=RWBT\nmoves={moves}\ngoals={goals}\nspecials={specials}\nstars=100,200,300\nseed=5\ngrid:\n" +
                       string.Join("\n", Enumerable.Repeat(".....", 5));
            return SwLevelParser.Parse(text);
        }

        private static SwEngine Board(SwLevel lv, params string[] rows)
        {
            var e = new SwEngine(lv);
            e.SetBoardForTest(rows);
            return e;
        }

        // Geçerli swap: (1,2) R aşağı → satır 2 RRR.
        private static readonly string[] Basic = { "RWBTR", "WBRTW", "RRWBT", "TRWBT", "RWBTR" };

        private static string Snapshot(SwEngine e)
        {
            var sb = new System.Text.StringBuilder();
            for (int r = 0; r < e.Rows; r++) { for (int c = 0; c < e.Cols; c++) { var x = e.Cells[r, c]; sb.Append(x.Obstacle != SwObstacle.None ? 'k' : x.Color == '\0' ? '.' : x.Color).Append((int)x.Special); } sb.Append('|'); }
            return sb.ToString();
        }

        [Test]
        public void InvalidSwap_ConsumesNoMove_BoardUnchanged()
        {
            var e = Board(TestLevel(), Basic);
            string before = Snapshot(e);
            var t = e.Swap(new SwPos(0, 0), new SwPos(0, 1));
            Assert.IsFalse(t.Valid);
            Assert.AreEqual(12, e.MovesLeft);
            Assert.AreEqual(before, Snapshot(e));
            Assert.IsEmpty(t.Waves);
        }

        [Test]
        public void ValidSwap_ConsumesExactlyOneMove_CascadeFree()
        {
            var e = Board(TestLevel(goals: "R:30"), Basic);
            var t = e.Swap(new SwPos(1, 2), new SwPos(2, 2));
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(11, e.MovesLeft, "Zincirleme dalga sayısı ne olursa olsun tek hamle düşer.");
            Assert.GreaterOrEqual(t.Waves.Count, 1);
            Assert.IsFalse(e.AnyMatch(), "Tur sonunda tahta kararlı.");
        }

        [Test]
        public void NonAdjacentOrObstacleSwap_Rejected()
        {
            var e = Board(TestLevel(), "RWBTR", "WBRTW", "RRWBT", "TkWBT", "RWBTR");
            Assert.IsFalse(e.Swap(new SwPos(0, 0), new SwPos(2, 0)).Valid);
            Assert.IsFalse(e.Swap(new SwPos(2, 1), new SwPos(3, 1)).Valid, "Kilitli/sabit hücre swap edilemez.");
            Assert.AreEqual(12, e.MovesLeft);
        }

        [Test]
        public void LastMove_WinHasPriority()
        {
            var e = Board(TestLevel(moves: 1, goals: "R:3"), Basic);
            var t = e.Swap(new SwPos(1, 2), new SwPos(2, 2));
            Assert.AreEqual(0, e.MovesLeft);
            Assert.AreEqual(SwResult.Win, t.Result);
            Assert.GreaterOrEqual(e.Stars, 1, "Kazanma en az 1 yıldız.");
        }

        [Test]
        public void MovesZero_GoalsLeft_Lose()
        {
            var e = Board(TestLevel(moves: 1, goals: "R:40"), Basic);
            Assert.AreEqual(SwResult.Lose, e.Swap(new SwPos(1, 2), new SwPos(2, 2)).Result);
            Assert.IsFalse(e.Swap(new SwPos(0, 0), new SwPos(0, 1)).Valid, "Bölüm bitince girdi alınmaz.");
        }

        [Test]
        public void FourInRow_MakesRocketAtSwapTarget()
        {
            var e = Board(TestLevel(goals: "R:30"), "WBTWB", "TWRBW", "RRWRT", "BTBWB", "WBTBW");
            var t = e.Swap(new SwPos(1, 2), new SwPos(2, 2));
            var born = t.Waves[0].Born;
            Assert.AreEqual(1, born.Count);
            Assert.AreEqual(new SwPos(2, 2), born[0].P);
            Assert.AreEqual(SwSpecial.RocketH, born[0].Kind, "4 yatay → yatay roket.");
            Assert.IsTrue(t.Waves[0].Clears.Any(c => c.P == new SwPos(2, 2) && c.BecomesSpecial), "Eski taş hedefe sayılır.");
        }

        [Test]
        public void LShape_MakesBomb()
        {
            var e = Board(TestLevel(goals: "B:30"), "TWTWT", "WTBTW", "BBWTW", "TWBWT", "WTBTW");
            var t = e.Swap(new SwPos(1, 2), new SwPos(2, 2));
            Assert.AreEqual(SwSpecial.Bomb, t.Waves[0].Born.Single().Kind);
            Assert.AreEqual(new SwPos(2, 2), t.Waves[0].Born[0].P);
        }

        [Test]
        public void SpecialNotIntroduced_BreaksAsNormalMatch()
        {
            var e = Board(TestLevel(goals: "B:30", specials: "none"), "TWTWT", "WTBTW", "BBWTW", "TWBWT", "WTBTW");
            var t = e.Swap(new SwPos(1, 2), new SwPos(2, 2));
            Assert.IsTrue(t.Valid);
            Assert.IsEmpty(t.Waves[0].Born);
            Assert.AreEqual(5, t.Waves[0].Clears.Count(c => c.Color == 'B' && c.Fire < 0));
        }

        [Test]
        public void WoodCrate_AdjacentMatch_OneDamagePerWave()
        {
            var e = Board(TestLevel(goals: "wood:1"), "RWBTR", "WBRTW", "RRWBT", "TKWBT", "RWBTR");
            var t = e.Swap(new SwPos(1, 2), new SwPos(2, 2));
            var hits = t.Waves[0].Hits.Where(h => h.P == new SwPos(3, 1)).ToList();
            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(1, hits[0].HpAfter);
            Assert.AreEqual(-1, hits[0].Goal, "Hedef yalnız HP0 anında düşer.");
        }

        [Test]
        public void RocketTap_ClearsRow_DamagesCrate_OneMove()
        {
            var e = Board(TestLevel(goals: "wood:1"), "RWBTR", "WBTRW", "hRWBkT", "TRWBT", "RWBTR");
            var t = e.Tap(new SwPos(2, 0));
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(11, e.MovesLeft);
            var w = t.Waves[0];
            Assert.AreEqual(SwSpecial.RocketH, w.Fires[0].Kind);
            Assert.AreEqual(5, w.Fires[0].Area.Count);
            var hit = w.Hits.Single(h => h.P == new SwPos(2, 3));
            Assert.AreEqual(0, hit.HpAfter);
            Assert.AreEqual(0, hit.Goal);
            Assert.AreEqual(SwResult.Win, t.Result);
        }

        [Test]
        public void TapOnNormalStone_Invalid()
        {
            var e = Board(TestLevel(), Basic);
            Assert.IsFalse(e.Tap(new SwPos(0, 0)).Valid);
            Assert.AreEqual(12, e.MovesLeft);
        }

        [Test]
        public void RocketHitsBomb_ChainsOnce()
        {
            var e = Board(TestLevel(goals: "R:40"), "RWBTR", "WBTRW", "hRWbBTR", "TRWBT", "RWBTR");
            var t = e.Tap(new SwPos(2, 0));
            var fires = t.Waves[0].Fires;
            Assert.AreEqual(2, fires.Count, "Roket bombayı tetikler; her özel tek kez.");
            Assert.AreEqual(SwSpecial.Bomb, fires[1].Kind);
            var cells = t.Waves[0].Clears.Select(c => c.P).ToList();
            Assert.AreEqual(cells.Count, cells.Distinct().Count(), "Dalgada hücre tek silinir.");
        }

        [Test]
        public void SpecialSwapWithNormal_FiresAtNewCell()
        {
            var e = Board(TestLevel(goals: "R:40"), "RWBTR", "WBTRW", "WvRBTR", "TRWBT", "RWBTR");
            var t = e.Swap(new SwPos(2, 1), new SwPos(2, 2));
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(new SwPos(2, 2), t.Waves[0].Fires[0].P);
            Assert.AreEqual(SwSpecial.RocketV, t.Waves[0].Fires[0].Kind);
        }

        [Test]
        public void Shuffle_KeepsSpecialsAndObstacles_LeavesValidMoveNoMatch()
        {
            var e = Board(TestLevel(), "RWBTR", "WBkRW", "hRWBTR", "TRWBT", "RWBTk");
            e.Shuffle();
            Assert.AreEqual(SwObstacle.Wood, e.Cells[1, 2].Obstacle);
            Assert.AreEqual(SwObstacle.Wood, e.Cells[4, 4].Obstacle);
            Assert.AreEqual(SwSpecial.RocketH, e.Cells[2, 0].Special);
            Assert.IsFalse(e.AnyMatch());
            Assert.IsTrue(e.HasValidMove());
        }

        [Test]
        public void Shuffle_NoSpecials_FindsSwapMove()
        {
            var e = Board(TestLevel(), Basic);
            e.Shuffle();
            Assert.IsFalse(e.AnyMatch());
            Assert.IsTrue(e.FindHint(out var a, out var b));
            Assert.AreNotEqual(a, b, "Özel yokken ipucu bir swap olmalı.");
            Assert.IsTrue(e.Clone().Swap(a, b).Valid);
        }

        [Test]
        public void SameSeedAndInputs_SameResult()
        {
            var lv = Load(1);
            var e1 = new SwEngine(lv, 3); var e2 = new SwEngine(lv, 3);
            for (int i = 0; i < 6 && e1.Result == SwResult.Playing; i++)
            {
                Assert.IsTrue(e1.FindHint(out var a, out var b));
                var t1 = a == b ? e1.Tap(a) : e1.Swap(a, b);
                var t2 = a == b ? e2.Tap(a) : e2.Swap(a, b);
                Assert.AreEqual(t1.Waves.Count, t2.Waves.Count);
                Assert.AreEqual(Snapshot(e1), Snapshot(e2));
                Assert.AreEqual(e1.Score, e2.Score);
            }
        }

        private static SwLevel Load(int n)
        {
            var ta = Resources.Load<TextAsset>($"SwipeLevels/level_{n:000}");
            Assert.IsNotNull(ta, $"Bölüm {n} dosyası yok");
            return SwLevelParser.Parse(ta.text);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void Level_ParsesAndStartsStable(int n)
        {
            var lv = Load(n);
            Assert.AreEqual(n, lv.Id);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                var e = new SwEngine(lv, attempt);
                Assert.IsFalse(e.AnyMatch(), "İlk tahta otomatik eşleşmesiz.");
                Assert.IsTrue(e.HasValidMove(), "İlk tahtada en az bir geçerli hamle.");
            }
            if (n == 1) { Assert.AreEqual(7, lv.Cols); Assert.AreEqual(6, lv.Rows); } // D8
        }

        [Test]
        public void Level1_FirstSwipe_MakesRocket_HintPointsToIt()
        {
            var e = new SwEngine(Load(1));
            Assert.IsTrue(e.FindHint(out var a, out var b));
            Assert.That(new[] { a, b }, Is.EquivalentTo(new[] { new SwPos(3, 3), new SwPos(4, 3) }));
            var t = e.Swap(new SwPos(3, 3), new SwPos(4, 3));
            Assert.AreEqual(SwSpecial.RocketH, t.Waves[0].Born.Single().Kind);
        }

        [Test]
        public void Level3_CenterT_MakesBomb_BombBreaksTwoCrates()
        {
            var e = new SwEngine(Load(3));
            var t = e.Swap(new SwPos(2, 3), new SwPos(3, 3));
            Assert.AreEqual(SwSpecial.Bomb, t.Waves[0].Born.Single().Kind);
            Assert.AreEqual(SwSpecial.Bomb, e.Cells[5, 3].Special, "Bomba (5,3)'e düşer.");
            var tap = e.Tap(new SwPos(5, 3));
            var broken = tap.Waves[0].Hits.Where(h => h.HpAfter == 0).Select(h => h.P).ToList();
            Assert.That(broken, Is.EquivalentTo(new[] { new SwPos(6, 2), new SwPos(6, 4) }));
        }

        /// <summary>Kullanıcı kararı (2026-12-11): kasa/engel dizilimi rastgele değil; dikey eksene göre simetrik.</summary>
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void Level_ObstacleLayout_IsSymmetric(int n)
        {
            var lv = Load(n);
            for (int r = 0; r < lv.Rows; r++)
                for (int c = 0; c < lv.Cols; c++)
                {
                    bool o = "kK".IndexOf(lv.Grid[r][c]) >= 0, m = "kK".IndexOf(lv.Grid[r][lv.Cols - 1 - c]) >= 0;
                    Assert.AreEqual(o, m, $"Bölüm {n}: ({r},{c}) engel dizilimi simetrik değil.");
                    if (o) Assert.AreEqual(lv.Grid[r][c], lv.Grid[r][lv.Cols - 1 - c], $"Bölüm {n}: ({r},{c}) eş engelin canı farklı.");
                }
        }

        [TestCase(1, 0.95f)]
        [TestCase(2, 0.85f)]
        [TestCase(3, 0.85f)]
        public void Level_BotSolvability(int n, float minGreedy)
        {
            var (greedy, random, left) = SwBot.Measure(Load(n), 60);
            TestContext.WriteLine($"Bölüm {n}: açgözlü {greedy:P0}, rastgele {random:P0}, kazanınca ort. kalan hamle {left:F1}");
            Debug.Log($"[SwipeA2] Bölüm {n}: açgözlü {greedy:P0}, rastgele {random:P0}, kalan hamle {left:F1}");
            Assert.GreaterOrEqual(greedy, minGreedy, "İlk bölümlerde amaç başarı (D2).");
        }
    }
}
