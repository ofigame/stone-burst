using System.Linq;
using KatKat.Core.Swipe;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>D4 güçlendiricileri (2026-12-13): hamle harcamaz; çekiç tek hücre, bomba 3×3, prizma tek renk, swap eşleşmesiz geçerli.</summary>
    public sealed class SwipeBoosterTests
    {
        private static SwEngine Board(string hp = null)
        {
            var text = "id=902\nsize=7x7\ncolors=RWBT\nmoves=20\ngoals=R:99\nspecials=rocket,bomb,prism\nstars=100,200,300\nseed=9\n" +
                       (hp != null ? $"hp={hp}\n" : "") + "grid:\n" + string.Join("\n", Enumerable.Repeat(".......", 7));
            var e = new SwEngine(SwLevelParser.Parse(text));
            var rows = new string[7];
            for (int r = 0; r < 7; r++) { var sb = new System.Text.StringBuilder(); for (int c = 0; c < 7; c++) sb.Append("RWBT"[(c + (r % 2) * 2) % 4]); rows[r] = sb.ToString(); }
            rows[6] = "RWkWRWB".Substring(0, 7);
            e.SetBoardForTest(rows);
            return e;
        }

        [Test]
        public void Hammer_BreaksOneStone_NoMove()
        {
            var e = Board();
            int moves = e.MovesLeft;
            var t = e.UseBooster(SwBooster.Hammer, new SwPos(3, 3), default);
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(moves, e.MovesLeft, "güçlendirici hamle harcamaz");
            Assert.AreEqual(1, t.Waves[0].Clears.Count, "çekiç tek taş kırar");
        }

        [Test]
        public void Hammer_HitsCrate()
        {
            var e = Board();
            var t = e.UseBooster(SwBooster.Hammer, new SwPos(6, 2), default);
            Assert.IsTrue(t.Valid);
            Assert.IsTrue(t.Waves[0].Hits.Any(h => h.P == new SwPos(6, 2)));
        }

        [Test]
        public void Bomb_Clears3x3()
        {
            var e = Board();
            var t = e.UseBooster(SwBooster.Bomb, new SwPos(3, 3), default);
            Assert.IsTrue(t.Valid);
            Assert.GreaterOrEqual(t.Waves[0].Clears.Count, 9);
        }

        [Test]
        public void Prism_ClearsWholeColor()
        {
            var e = Board();
            char col = e.Cells[3, 3].Color;
            int n = 0;
            for (int r = 0; r < 7; r++) for (int c = 0; c < 7; c++) if (e.Cells[r, c].Color == col && e.Cells[r, c].Obstacle == SwObstacle.None) n++;
            var t = e.UseBooster(SwBooster.Prism, new SwPos(3, 3), default);
            Assert.IsTrue(t.Valid);
            Assert.GreaterOrEqual(t.Waves[0].Clears.Count, n);
        }

        [Test]
        public void Swap_ValidWithoutMatch_NoMove()
        {
            var e = Board();
            int moves = e.MovesLeft;
            char a = e.Cells[0, 0].Color, b = e.Cells[0, 1].Color;
            var t = e.UseBooster(SwBooster.Swap, new SwPos(0, 0), new SwPos(0, 1));
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(moves, e.MovesLeft);
            Assert.AreEqual(b, e.Cells[0, 0].Color);
            Assert.AreEqual(a, e.Cells[0, 1].Color);
        }

        [Test]
        public void Swap_NotAdjacent_Invalid()
        {
            var e = Board();
            Assert.IsFalse(e.UseBooster(SwBooster.Swap, new SwPos(0, 0), new SwPos(2, 2)).Valid);
        }
    }
}
