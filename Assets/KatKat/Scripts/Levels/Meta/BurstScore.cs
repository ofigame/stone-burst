using System;
using System.Collections.Generic;
using System.Globalization;

namespace KatKat.Meta
{
    /// <summary>
    /// Burst Score v1 (ChatGPT Kurtarma Merkezi paketi 2026-12-31, docs/varliklar/bant/kurtarma_merkezi/Docs/PUANLAMA.md): bir denemenin
    /// puanı 0–1000 (tamamlama 400, hamle 350, süre 150, yardımsız 100) ve 1–3 yıldızı. Hesap tam sayı; bölüm başına en iyi deneme
    /// saklanır, yıldızlar harcanmaz.
    /// </summary>
    public static class BurstScore
    {
        public const int Version = 1;

        public struct Result
        {
            public int Completion, Moves, Time, Clean;
            public int Total => Completion + Moves + Time + Clean;
            public int Stars => StarsFor(Total);
            public bool Perfect => Total == 1000;
        }

        public struct Delta
        {
            public int NewBest, PointsAdded, NewStars, StarsAdded;
            public bool FirstPerfect;
        }

        /// <summary>Bir denemenin ölçümü (TapeStage doldurur).</summary>
        public struct Run
        {
            public int Budget, Minimum, Used;
            public long ActiveMs, TargetMs;
            public bool Assisted;
        }

        public static int StarsFor(int n) => n >= 850 ? 3 : n >= 650 ? 2 : n >= 400 ? 1 : 0;

        public static Result Evaluate(bool won, int originalBudget, int minimum, int used, long activeMs, long targetMs, bool assisted)
        {
            if (originalBudget < 1 || minimum < 1 || minimum > originalBudget || used < 0 || activeMs < 0 || targetMs < 1 || targetMs > 86400000)
                throw new ArgumentOutOfRangeException(nameof(originalBudget), "Bölüm parametreleri");
            if (!won) return new Result();
            if (!assisted && (used < minimum || used > originalBudget))
                throw new ArgumentException("Yardımsız sonuç ile bölüm tanımı çelişiyor");
            int effective = Math.Max(minimum, used);
            int moves = effective == minimum ? 350 : effective >= originalBudget ? 0
                : (int)(350L * (originalBudget - effective) / (originalBudget - minimum));
            int time = activeMs <= targetMs ? 150 : activeMs >= 3 * targetMs ? 0
                : (int)(150L * (3 * targetMs - activeMs) / (2 * targetMs));
            return new Result { Completion = 400, Moves = moves, Time = time, Clean = assisted ? 0 : 100 };
        }

        /// <summary>
        /// Oyundan gelen ölçüm: tanımla çelişen değerler (bölüm verisindeki çözümden kısa çözüm vb.) kazanılmış bölümü bozmasın diye
        /// sınırlara çekilir. Hamle sınırı olmayan eğitim bölümünde sanal hak = en az hamle × 1,5 (en az +3).
        /// </summary>
        public static Result Evaluate(Run r)
        {
            int min = Math.Max(1, r.Minimum);
            int budget = r.Budget > 0 ? Math.Max(min, r.Budget) : Math.Max(min + 3, (min * 3 + 1) / 2);
            int used = r.Assisted ? Math.Max(0, r.Used) : Math.Min(budget, Math.Max(min, r.Used));
            long target = Math.Min(86400000L, Math.Max(1L, r.TargetMs));
            return Evaluate(true, budget, min, used, Math.Max(0L, r.ActiveMs), target, r.Assisted);
        }

        /// <summary>Hedef süre (geçici, ölçüm toplanana kadar): 10 sn + en az hamle başına 3 sn; yalnız oyuncunun düşünme süresi sayılır.</summary>
        public static long TargetMs(int minimum) => 1000L * (10 + 3 * Math.Max(1, minimum));

        /// <summary>Eski sürümden yalnız tamamlanma bilgisi varsa seedStars=1, best=0.</summary>
        public static Delta Merge(int best, int seedStars, Result run)
        {
            if (best < 0 || best > 1000 || (best != 0 && best < 400) || seedStars < 0 || seedStars > 3)
                throw new ArgumentOutOfRangeException(nameof(best));
            int oldStars = Math.Max(StarsFor(best), seedStars);
            int next = Math.Max(best, run.Total), stars = Math.Max(oldStars, StarsFor(next));
            return new Delta { NewBest = next, PointsAdded = next - best, NewStars = stars, StarsAdded = stars - oldStars, FirstPerfect = next == 1000 && best < 1000 };
        }

        public static int Project(int totalStars, int start, int cost)
        {
            if (start < 0 || cost < 1 || totalStars < 0) throw new ArgumentOutOfRangeException(nameof(start));
            return Math.Min(cost, Math.Max(0, totalStars - start));
        }

        // ---- Kayıt: "bölüm|en iyi puan|kural sürümü" -------------------------------------------------------------------------------

        public static int Best(List<string> log, int level)
        {
            string p = level.ToString(CultureInfo.InvariantCulture) + "|";
            foreach (var e in log)
            {
                if (e == null || !e.StartsWith(p, StringComparison.Ordinal)) continue;
                var a = e.Split('|');
                if (a.Length > 1 && int.TryParse(a[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 400 && n <= 1000) return n;
            }
            return 0;
        }

        public static void SetBest(List<string> log, int level, int best)
        {
            string p = level.ToString(CultureInfo.InvariantCulture) + "|";
            log.RemoveAll(e => e == null || e.StartsWith(p, StringComparison.Ordinal));
            log.Add(p + best.ToString(CultureInfo.InvariantCulture) + "|" + Version);
        }
    }
}
