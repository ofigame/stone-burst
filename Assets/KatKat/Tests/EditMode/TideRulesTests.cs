using KatKat.Levels;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>
    /// 2026-12-21 Home Tide L01 (ChatGPT Part VII): tanık yolu 12 bırakışta üç yavruyu kurtarır, her döngüde bağlı patlama ve tam
    /// sütun akıntısı; ara tahtalar Python benzetimiyle (scratchpad htsim/sim.py) aynı.
    /// </summary>
    public class TideRulesTests
    {
        private static string Rows(TideState s, int rows)
        {
            var sb = new System.Text.StringBuilder();
            for (int y = rows - 1; y >= 0; y--)
            {
                for (int x = 0; x < TideRules.W; x++) sb.Append(s.Board[TideRules.At(x, y)]);
                if (y > 0) sb.Append('/');
            }
            return sb.ToString();
        }

        [Test]
        public void L01WitnessRescuesAllInTwelve()
        {
            var lv = TideLevel.L01;
            var st = TideState.Start(lv);
            string[] expect = { "C.CYCBB/Y.YWBWC", "C.C..B./Y.Y.BYC", "......./C.....C" };
            for (int k = 0; k < lv.Witness.Length; k++)
            {
                var r = TideRules.Drop(st, lv, lv.Witness[k]);
                Assert.NotNull(r, "bırakış " + (k + 1));
                if (k % 4 == 3)
                {
                    Assert.IsTrue(r.Fourth);
                    Assert.IsTrue(r.Linked, "döngü " + (k / 4 + 1) + " bağlı olmalı");
                    Assert.IsTrue(r.Rescue, "döngü " + (k / 4 + 1) + " kurtarmalı");
                    Assert.AreEqual(expect[k / 4], Rows(st, 2), "döngü " + (k / 4 + 1));
                }
                else Assert.IsFalse(r.Fourth);
            }
            Assert.IsTrue(st.Over);
            Assert.AreEqual(3, st.Rescued);
            Assert.AreEqual(12, st.Next);
        }

        [Test]
        public void BuildDropsKeepChargedStones()
        {
            var lv = TideLevel.L01;
            var st = TideState.Start(lv);
            TideRules.Drop(st, lv, 2);
            TideRules.Drop(st, lv, 3);
            var r = TideRules.Drop(st, lv, 4);
            Assert.AreEqual(0, r.Waves.Count);
            var ch = TideRules.Charged(st.Board);
            Assert.IsTrue(ch[TideRules.At(2, 2)] && ch[TideRules.At(4, 3)], "mavi ve sarı sıralar yüklü kalmalı");
        }

        [Test]
        public void FourthDropElsewhereDoesNotRescue()
        {
            var lv = TideLevel.L01;
            var st = TideState.Start(lv);
            TideRules.Drop(st, lv, 2);
            TideRules.Drop(st, lv, 3);
            TideRules.Drop(st, lv, 4);
            var r = TideRules.Drop(st, lv, 0);
            Assert.IsTrue(r.Fourth);
            Assert.IsFalse(r.Rescue);
            Assert.AreEqual(3, st.PupsLeft);
        }

        [Test]
        public void SteelTakesTwoHits()
        {
            var lv = new TideLevel { Rows = new[] { "T......" }, Queue = new[] { "BB", "BB", "CC", "CC", "BB" }, Pups = new[] { 6 } };
            var st = TideState.Start(lv);
            TideRules.Drop(st, lv, 1);
            TideRules.Drop(st, lv, 1);
            TideRules.Drop(st, lv, 0);
            var r = TideRules.Drop(st, lv, 0);
            Assert.IsTrue(r.Linked);
            Assert.AreEqual('D', st.Board[TideRules.At(0, 0)], "akıntı + bitişik kırılış aynı dalgada tek vuruş");
        }

        [Test]
        public void FullColumnRejectsPair()
        {
            var lv = new TideLevel { Rows = new[] { "W", "W", "W", "W", "W", "W", "W", "W", "W" }, Queue = new[] { "BC", "BC" }, Pups = new[] { 3 } };
            var st = TideState.Start(lv);
            Assert.IsFalse(TideRules.CanDrop(st, 0));
            Assert.IsNull(TideRules.Drop(st, lv, 0));
            Assert.IsTrue(TideRules.CanDrop(st, 1));
        }
    }
}
