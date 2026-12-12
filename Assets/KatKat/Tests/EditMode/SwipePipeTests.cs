using System.Linq;
using KatKat.Core.Swipe;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// Kenar borusu (kullanıcı 2026-12-13: "su boruları taşların altından değil, tahtanın kenarlarından borular ile gitsin";
    /// "kenar vanaları kırılınca açılsın"): vanalar boru sırasıyla, tetik hücresinde eşleşme vuruş verir, su ilk kapalı vanada
    /// bekler, hepsi açılınca her hamle rate kadar su sayılır; ipucu sıradaki vanayı açan hamleyi önce gösterir.
    /// </summary>
    public sealed class SwipePipeTests
    {
        private static readonly string Text = "id=903\nsize=7x7\ncolors=RWBT\nmoves=20\ngoals=water:9\nspecials=rocket,bomb,prism\nrate=water:3\n" +
            "pipe=T1,B5\ntaps=R3:2,T4\nstars=100,200,300\nseed=9\ngrid:\n" + string.Join("\n", Enumerable.Repeat(".......", 7));

        private static SwEngine Board()
        {
            var e = new SwEngine(SwLevelParser.Parse(Text));
            var rows = new string[7];
            for (int r = 0; r < 7; r++) { var sb = new System.Text.StringBuilder(); for (int c = 0; c < 7; c++) sb.Append("RWBT"[(c + (r % 2) * 2) % 4]); rows[r] = sb.ToString(); }
            rows[0] = "BWTRBRW";
            rows[1] = rows[1].Substring(0, 4) + "R" + rows[1].Substring(5);
            e.SetBoardForTest(rows);
            return e;
        }

        [Test]
        public void Taps_SortedAlongPipe_WithEdgeTriggers()
        {
            var e = Board();
            Assert.IsTrue(e.HasPipe);
            Assert.AreEqual(2, e.TapCount);
            Assert.AreEqual(new SwPos(0, 4), e.TapCell(0), "Boru üstten saat yönünde: önce üst vana");
            Assert.AreEqual(new SwPos(3, 6), e.TapCell(1));
            CollectionAssert.AreEquivalent(new[] { new SwPos(0, 3), new SwPos(0, 4), new SwPos(0, 5) }, e.TapTriggers(0).ToArray(), "Kenar boyunca iki yanı");
            CollectionAssert.AreEquivalent(new[] { new SwPos(2, 6), new SwPos(3, 6), new SwPos(4, 6) }, e.TapTriggers(1).ToArray());
            Assert.AreEqual(2, e.TapHp(1));
            Assert.AreEqual(0, e.PipeFront);
        }

        [Test]
        public void MatchOnTrigger_OpensTap_WaterWaitsAtNextClosedTap()
        {
            var e = Board();
            int water = e.Goals[0].Remaining;
            var t = e.Swap(new SwPos(0, 4), new SwPos(1, 4));
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(0, e.TapHp(0), "Vananın yanındaki eşleşme vanayı açar");
            Assert.IsNotNull(t.Pipe);
            Assert.GreaterOrEqual(t.Pipe.FrontAfter, 1);
            if (!e.PipeOpen) Assert.AreEqual(water, e.Goals[0].Remaining, "Kapalı vana varken su tahliyeye ulaşmaz");
        }

        [Test]
        public void AllTapsOpen_EachMoveCollectsRate()
        {
            var e = Board();
            e.UseBooster(SwBooster.Hammer, new SwPos(0, 4), default);
            Assert.AreEqual(0, e.TapHp(0));
            e.UseBooster(SwBooster.Hammer, new SwPos(3, 6), default);
            Assert.AreEqual(1, e.TapHp(1), "İki vuruşluk vana");
            Assert.IsFalse(e.PipeOpen);
            Assert.AreEqual(9, e.Goals[0].Remaining);
            var t = e.UseBooster(SwBooster.Hammer, new SwPos(3, 6), default);
            Assert.IsTrue(e.PipeOpen);
            Assert.AreEqual(3, t.Pipe.Units, "Vanayı açan hamle de sayılır");
            Assert.AreEqual(6, e.Goals[0].Remaining);
            e.UseBooster(SwBooster.Hammer, new SwPos(6, 0), default);
            Assert.AreEqual(3, e.Goals[0].Remaining, "Açık boru her hamle rate kadar");
        }

        [Test]
        public void Hint_PrefersMoveThatHitsActiveTap()
        {
            var e = Board();
            Assert.IsTrue(e.FindHint(out var a, out var b));
            e.Swap(a, b);
            Assert.AreEqual(0, e.TapHp(0), $"İpucu ({a.R},{a.C})↔({b.R},{b.C}) sıradaki vanayı açmalı");
            var f = Board();
            Assert.IsTrue(f.FindTapHint(out var c, out var d));
        }

        [Test]
        public void WaterFamilies_UseEdgePipe_NoUnderStoneChannel()
        {
            foreach (int id in new[] { 1103, 1104, 1105, 1106, 1107, 1109 })
            {
                var ta = Resources.Load<TextAsset>($"SwipeLevels/level_{id}");
                var lv = SwLevelParser.Parse(ta.text);
                Assert.IsNull(lv.Env, id + ": kanal taşların altında olmaz");
                Assert.IsNotNull(lv.Pipe, id + ": kenar borusu");
                var e = new SwEngine(lv, 0);
                Assert.GreaterOrEqual(e.TapCount, 2, id + ": en az iki vana");
                Assert.IsTrue(lv.Goals.Any(g => g.Kind == SwGoalKind.Water), id + ": su hedefi");
            }
        }
    }
}
