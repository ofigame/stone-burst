using System;
using System.Collections.Generic;

namespace KatKat.Core.Swipe
{
    /// <summary>
    /// Çözülebilirlik ve zorluk ölçümü için botlar (08_LEVELS, D8). Açgözlü bot her geçerli hamleyi ayrı tohumlu bir
    /// kopyada dener (gelecek dolumları görmez) ve hedef ilerlemesi en yüksek olanı seçer; rastgele bot geçerli hamleler
    /// arasından rastgele seçer. Rastgele kazanma oranı yüksekse bölüm "rastgele geçiliyor" demektir.
    /// </summary>
    public static class SwBot
    {
        public readonly struct Move
        {
            public readonly SwPos A, B; public readonly bool Tap;
            public Move(SwPos a, SwPos b, bool tap) { A = a; B = b; Tap = tap; }
        }

        public static List<Move> ValidMoves(SwEngine e)
        {
            var list = new List<Move>();
            for (int r = 0; r < e.Rows; r++)
                for (int c = 0; c < e.Cols; c++)
                {
                    var p = new SwPos(r, c);
                    var cell = e.At(p);
                    if (!cell.HasStone) continue;
                    if (cell.IsSpecial) list.Add(new Move(p, p, true));
                    foreach (var q in new[] { new SwPos(r, c + 1), new SwPos(r + 1, c) })
                    {
                        if (!e.InBounds(q) || !e.At(q).HasStone) continue;
                        var probe = e.Clone();
                        if (probe.Swap(p, q).Valid) list.Add(new Move(p, q, false));
                    }
                }
            return list;
        }

        public static SwTurn Apply(SwEngine e, Move m) => m.Tap ? e.Tap(m.A) : e.Swap(m.A, m.B);

        private static int GoalLeft(SwEngine e) { int s = 0; foreach (var g in e.Goals) s += g.Remaining; return s; }

        /// <summary>A6: anahtarların en yakın çıkışa toplam Manhattan uzaklığı (anahtar yoksa 0).</summary>
        public static int KeyDistance(SwEngine e)
        {
            int sum = 0;
            for (int r = 0; r < e.Rows; r++)
                for (int c = 0; c < e.Cols; c++)
                {
                    if (!e.Cells[r, c].IsKey) continue;
                    int best = 99;
                    foreach (var x in e.Level.Exits) best = System.Math.Min(best, System.Math.Abs(x.R - r) + System.Math.Abs(x.C - c));
                    sum += best;
                }
            return sum;
        }

        /// <summary>A6: enerji hücrelerinde kalan şarj toplamı.</summary>
        private static int EnergyLeft(SwEngine e)
        {
            int sum = 0;
            for (int r = 0; r < e.Rows; r++) for (int c = 0; c < e.Cols; c++) if (e.Cells[r, c].Obstacle == SwObstacle.Energy || e.Cells[r, c].Obstacle == SwObstacle.Gear) sum += e.Cells[r, c].Hp;
            return sum;
        }

        /// <summary>Level Art su aileleri: kanal üstündeki engel canı (tıkaç ve vana); kırmak akışı açar.</summary>
        private static int ChannelBlocks(SwEngine e)
        {
            if (!e.HasEnv) return 0;
            int sum = 0;
            for (int r = 0; r < e.Rows; r++)
                for (int c = 0; c < e.Cols; c++)
                    if (e.ChannelAt(r, c) && e.Cells[r, c].Obstacle != SwObstacle.None) sum += Math.Max(1, e.Cells[r, c].Hp);
            return sum;
        }

        public static SwResult PlayGreedy(SwEngine e, int salt = 1) => Play(e, salt, false);

        /// <summary>Kombinasyon arayan bot (08_LEVELS): hedefe ek olarak özel taş doğuran ve özel ateşleyen hamleleri öne alır.</summary>
        public static SwResult PlayCombo(SwEngine e, int salt = 1) => Play(e, salt, true);

        private static SwResult Play(SwEngine e, int salt, bool combo)
        {
            int guard = 0;
            while (e.Result == SwResult.Playing && guard++ < 500)
            {
                var moves = ValidMoves(e);
                if (moves.Count == 0) break;
                Move best = moves[0]; int bestScore = int.MinValue;
                for (int i = 0; i < moves.Count; i++)
                {
                    var probe = e.CloneForSearch(salt + i);
                    int before = GoalLeft(probe), sc0 = probe.Score, kd0 = KeyDistance(probe), en0 = EnergyLeft(probe), cb0 = ChannelBlocks(probe), tp0 = TapLeft(probe);
                    Apply(probe, moves[i]);
                    int v = (probe.Phase > e.Phase ? 50000 : (before - GoalLeft(probe)) * 1000) + (probe.Score - sc0) + (probe.Result == SwResult.Win ? 100000 : 0)
                        + (kd0 - KeyDistance(probe)) * 300 + (en0 - EnergyLeft(probe)) * 300 + (cb0 - ChannelBlocks(probe)) * 400 + (tp0 - TapLeft(probe)) * 700;
                    if (combo) v += ComboValue(Apply(e.CloneForSearch(salt + i), moves[i]));
                    if (v > bestScore) { bestScore = v; best = moves[i]; }
                }
                Apply(e, best);
            }
            return e.Result;
        }

        /// <summary>Kenar borusu: kapalı vanaların kalan canı (sıradaki vana önde; açılınca su her hamle sayılır).</summary>
        private static int TapLeft(SwEngine e)
        {
            int n = 0;
            for (int i = 0; i < e.TapCount; i++) n += e.TapHp(i);
            return n;
        }

        private static int ComboValue(SwTurn t)
        {
            int v = 0;
            foreach (var w in t.Waves) { v += w.Born.Count * 1500; foreach (var f in w.Fires) v += f.IsCombo ? 3000 : f.Barrel ? 0 : 800; }
            return v;
        }

        public static SwResult PlayRandom(SwEngine e, int seed)
        {
            var rng = new SwRng(seed);
            int guard = 0;
            while (e.Result == SwResult.Playing && guard++ < 500)
            {
                var moves = ValidMoves(e);
                if (moves.Count == 0) break;
                Apply(e, moves[rng.Next(moves.Count)]);
            }
            return e.Result;
        }

        /// <summary>Bölümü n denemede oynatır: (açgözlü kazanma oranı, rastgele kazanma oranı, açgözlü ortalama kalan hamle).</summary>
        /// <summary>A6 raporu: üç bot, n tohum. Kazanma oranları ve açgözlü kazanınca kullanılan ortalama hamle.</summary>
        public static (float greedy, float combo, float random, float usedGreedy) Measure3(SwLevel lv, int n)
        {
            int g = 0, cb = 0, rnd = 0, used = 0;
            for (int i = 0; i < n; i++)
            {
                var e = new SwEngine(lv, i);
                if (PlayGreedy(e, i * 31 + 7) == SwResult.Win) { g++; used += lv.Moves - e.MovesLeft; }
                if (PlayCombo(new SwEngine(lv, i), i * 17 + 3) == SwResult.Win) cb++;
                if (PlayRandom(new SwEngine(lv, i), i * 13 + 5) == SwResult.Win) rnd++;
            }
            return (g / (float)n, cb / (float)n, rnd / (float)n, g == 0 ? 0 : used / (float)g);
        }

        public static (float greedy, float random, float movesLeft) Measure(SwLevel lv, int n)
        {
            int g = 0, rnd = 0, left = 0;
            for (int i = 0; i < n; i++)
            {
                var e = new SwEngine(lv, i);
                if (PlayGreedy(e, i * 31 + 7) == SwResult.Win) { g++; left += e.MovesLeft; }
                if (PlayRandom(new SwEngine(lv, i), i * 13 + 5) == SwResult.Win) rnd++;
            }
            return (g / (float)n, rnd / (float)n, g == 0 ? 0 : left / (float)g);
        }
    }
}
