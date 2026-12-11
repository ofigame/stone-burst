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

        public static SwResult PlayGreedy(SwEngine e, int salt = 1)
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
                    int before = GoalLeft(probe), sc0 = probe.Score;
                    Apply(probe, moves[i]);
                    int v = (probe.Phase > e.Phase ? 50000 : (before - GoalLeft(probe)) * 1000) + (probe.Score - sc0) + (probe.Result == SwResult.Win ? 100000 : 0);
                    if (v > bestScore) { bestScore = v; best = moves[i]; }
                }
                Apply(e, best);
            }
            return e.Result;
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
