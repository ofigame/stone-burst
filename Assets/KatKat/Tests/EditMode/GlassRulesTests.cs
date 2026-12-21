using System.Collections.Generic;
using KatKat.Levels;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// 2026-12-21 Cam Atlas P0.1 kural motoru: ChatGPT'nin rules.py/verify.py doğrulamasının Unity karşılığı. 20 bölümün çözüm yolu
    /// (dolum ve Renk Şeridi dahil) beklenen kararlı tahtaları, camı, kalan birimi ve şerit kutusunu birebir vermeli; her yönlü açılış
    /// rotası kazanmalı.
    /// </summary>
    public class GlassRulesTests
    {
        private static List<GlassLevel> Levels()
        {
            var t = Resources.Load<TextAsset>("Glass/levels_v1");
            Assert.NotNull(t, "Resources/Glass/levels_v1 yok");
            return GlassLevel.Parse(t.text);
        }

        private static string Glass(GlassState s, GlassLevel l)
        {
            var sb = new System.Text.StringBuilder();
            foreach (int f in l.Frames) sb.Append(s.Inks.TryGetValue(f, out var c) ? c : '.');
            return sb.ToString();
        }

        private static GlassState Replay(GlassLevel l, List<GlassAction> route, bool checkExpected)
        {
            var s = GlassState.Start(l);
            for (int n = 0; n < route.Count; n++)
            {
                Assert.Greater(GlassRules.Units(s, l), 0, $"L{l.Id} hamle {n} öncesi zaten bitmiş");
                if (route[n].Kind != 'T')
                {
                    var legal = GlassRules.Actions(s, l);
                    Assert.IsTrue(legal.Exists(a => a.Same(route[n])), $"L{l.Id} hamle {n} ({route[n]}) yasal değil");
                }
                var r = GlassFeed.Step(s, l, route[n], out _);
                Assert.NotNull(r, $"L{l.Id} hamle {n} uygulanamadı");
                if (checkExpected && n < l.Expected.Count)
                {
                    var e = l.Expected[n];
                    Assert.AreEqual(e.rows, new string(s.Board), $"L{l.Id} hamle {n} ({route[n]}) tahta");
                    Assert.AreEqual(e.glass, Glass(s, l), $"L{l.Id} hamle {n} cam");
                    Assert.AreEqual(e.remaining, GlassRules.Units(s, l), $"L{l.Id} hamle {n} kalan");
                    if (l.ExpectedSlot[n] >= 0) Assert.AreEqual(l.ExpectedSlot[n], s.Slot, $"L{l.Id} hamle {n} şerit");
                }
            }
            return s;
        }

        [Test]
        public void TwentyLevelsParse()
        {
            var ls = Levels();
            Assert.AreEqual(20, ls.Count);
            for (int i = 0; i < ls.Count; i++)
            {
                var l = ls[i];
                Assert.AreEqual(i + 1, l.Id);
                Assert.AreEqual(GlassRules.N, l.Board.Length);
                Assert.IsEmpty(GlassRules.Matches(l.Board.ToCharArray()), $"L{l.Id} başlangıçta eşleşme var");
                Assert.IsTrue(GlassFeed.Uses(l), $"L{l.Id} şerit/dolum verisi yok");
                Assert.That(l.Ribbon.Length, Is.InRange(16, 22), $"L{l.Id} şerit uzunluğu");
                Assert.That(l.Moves, Is.InRange(27, 36), $"L{l.Id} hamle");
            }
        }

        [Test]
        public void WitnessRoutesMatchReference()
        {
            foreach (var l in Levels())
            {
                var s = Replay(l, l.Witness, true);
                Assert.AreEqual(0, GlassRules.Units(s, l), $"L{l.Id} çözüm yolu kazanmıyor");
                Assert.AreEqual(l.Frames.Count, s.Inks.Count, $"L{l.Id} cam eksik");
                Assert.GreaterOrEqual(l.Witness.Count, 16, $"L{l.Id} tek/kısa hamlede bitmemeli");
                Assert.Less(l.Witness.Count, l.Moves, $"L{l.Id} hamle payı yok");
            }
        }

        [Test]
        public void EveryOpeningRouteWins()
        {
            foreach (var l in Levels())
                foreach (var route in l.Openings)
                {
                    var s = Replay(l, route, false);
                    Assert.AreEqual(0, GlassRules.Units(s, l), $"L{l.Id} açılış {route[0]} kazanmıyor");
                }
        }

        [Test]
        public void RibbonNeedsThreeInOneInput()
        {
            var l = Levels()[0];
            var s = GlassState.Start(l);
            char want = GlassFeed.Current(l, s);
            var r = GlassFeed.Step(s, l, l.Witness[0], out var o);
            Assert.NotNull(r);
            Assert.AreEqual(GlassFeed.Count(r, want) >= 3 ? 1 : 0, s.Slot, "kutu yalnız tek girdide 3+ ile dolar");
            Assert.AreEqual(1, s.Tick);
            Assert.LessOrEqual(s.Slot, 1, "bir girdi en çok bir kutu doldurur");
        }

        [Test]
        public void IceLocksStoneAgainstSwapAndGravity()
        {
            var l = Levels()[0];
            var s = GlassState.Start(l);
            for (int i = 0; i < GlassRules.N; i++) s.Board[i] = '.';
            int iced = GlassRules.Pos(2, 3);
            s.Board[iced] = 'C';
            s.Ice[iced] = true;
            GlassRules.Settle(s.Board, s.Origin, null, s.Ice);
            Assert.AreEqual('C', s.Board[iced], "buzlu taş düşmez");
            s.Board[GlassRules.Pos(1, 1)] = 'B'; s.Board[GlassRules.Pos(3, 3)] = 'B'; s.Board[GlassRules.Pos(4, 3)] = 'B';
            s.Board[GlassRules.Pos(2, 2)] = 'B';
            foreach (var a in GlassRules.Actions(s, l))
                if (a.Kind == 'S') Assert.IsFalse(GlassRules.Pos(a.A, a.B) == iced || GlassRules.Pos(a.C, a.D) == iced, "buzlu taş yer değiştirmez");
        }

        [Test]
        public void TrayShotClearsRowAsFreshWave()
        {
            var l = Levels()[0];
            var s = GlassState.Start(l);
            var r = GlassRules.Advance(s, GlassAction.Shot(1), l);
            Assert.NotNull(r);
            Assert.GreaterOrEqual(r.Waves.Count, 1);
            Assert.AreEqual(7, r.Waves[0].Removed.Count);
            Assert.IsNull(GlassRules.Advance(GlassState.Start(l), GlassAction.Shot(9), l), "boş satıra atış olmaz");
        }
    }
}
