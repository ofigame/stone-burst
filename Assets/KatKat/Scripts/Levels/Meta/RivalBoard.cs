using System;
using System.Collections.Generic;

namespace KatKat.Meta
{
    /// <summary>
    /// Bölüm rakip tablosu (2026-12-03, kullanıcı: "o bölümü diğer oyuncuların ortalama performansını koyalım ve ortalamayı
    /// geçerse ödül alacağını bilsin. Ve sıralamasınıda gösterelim. Anlık dinamik … Kendisini ve önünde olan 2 kişiyi
    /// gösterelim"; "en doğru kararları ver"). Ölçü: bölüm puanı (yıldız çubuğunun puanı). Tablo = o bölümü KAZANANLARIN en iyi
    /// puanları (büyükten küçüğe). Ortalama: uçlardaki %10'lar atılmış ortalama (birkaç uç oyuncu hedefi kaydırmasın).
    /// Anlık sıra = 1 + oyuncunun şu anki puanından yüksek puanlı kazanan sayısı.
    /// Ana oyunda gerçek veri (<see cref="LevelScoreList"/>, Firestore <c>levels/{id}/scores</c>) ya da yeterli oyuncu yoksa
    /// <see cref="Target"/>; Test listesi 13 <see cref="Sample"/> verisiyle (ekranda "örnek" etiketli).
    /// </summary>
    public sealed class RivalBoard
    {
        /// <summary>Ortalamayı geçerek kazanınca verilen SB Gold (günlük bulmaca 5 verir; bölüm başı daha küçük).</summary>
        public const int BeatGold = 2;
        /// <summary>Bu kadar kazanandan azsa ortalama ve sıra gösterilmez (anlamsız ve kolay sahtelenir).</summary>
        public const int MinPlayers = 20;

        public string LevelId = "";
        /// <summary>2026-12-03 ana oyun: bölümde henüz yeterli gerçek oyuncu yok → oyuncu adı ve sıra yok, yalnız bölüm tasarımından
        /// "Hedef" puanı (<see cref="Target"/>). Kullanıcı kararı: "Gerçek veri + geçiş".</summary>
        public bool IsTarget;
        /// <summary>Büyükten küçüğe kazanan puanları.</summary>
        public int[] Scores = Array.Empty<int>();
        public int Average;
        private Func<int, string> _name = _ => "?";

        public int Players => Scores.Length;
        public bool Usable => IsTarget ? Average > 0 : Scores.Length >= MinPlayers;

        /// <summary>i. sıradaki (0 tabanlı) oyuncunun adı.</summary>
        public string NameAt(int i) => _name(i);

        /// <summary>Puandan yüksek puanlı kazanan sayısı (ikili arama; eşitler oyuncunun arkasında sayılmaz).</summary>
        public int Above(int score)
        {
            int lo = 0, hi = Scores.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (Scores[mid] > score) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>Anlık sıra (1 tabanlı).</summary>
        public int RankFor(int score) => Above(score) + 1;

        /// <summary>
        /// Gösterilecek iki rakip (0 tabanlı sıra indisleri, iyiden kötüye): normalde hemen öndeki iki kişi; oyuncu ilk ikideyse
        /// öndeki kalan ve arkasındaki(ler). Tabloda kimse yoksa boş.
        /// </summary>
        public List<int> Neighbours(int score)
        {
            var r = new List<int>(2);
            int k = Above(score);
            if (Scores.Length == 0) return r;
            if (k >= 2) { r.Add(k - 2); r.Add(k - 1); return r; }
            for (int i = 0; i < k; i++) r.Add(i);
            for (int i = k; r.Count < 2 && i < Scores.Length; i++) r.Add(i);
            return r;
        }

        /// <summary>Kırpılmış ortalama (uçlardan %10'ar).</summary>
        public static int TrimmedMean(int[] desc)
        {
            if (desc == null || desc.Length == 0) return 0;
            int cut = desc.Length / 10;
            long sum = 0; int n = 0;
            for (int i = cut; i < desc.Length - cut; i++) { sum += desc[i]; n++; }
            return n == 0 ? desc[desc.Length / 2] : (int)Math.Round(sum / (double)n);
        }

        /// <summary>Sunucudan gelen puanlardan (sıra önemsiz) tablo.</summary>
        public static RivalBoard FromScores(string levelId, IList<int> scores, Func<int, string> name)
        {
            var a = new int[scores.Count];
            scores.CopyTo(a, 0);
            Array.Sort(a);
            Array.Reverse(a);
            return new RivalBoard { LevelId = levelId, Scores = a, Average = TrimmedMean(a), _name = name ?? (_ => "?") };
        }

        /// <summary>
        /// Gerçek oyuncu yokken hedef: 2★ ile 3★ eşiği arasında (örnek tablonun ortalamasına yakın), 10'a yuvarlı. Oyuncu adı
        /// ve sıra gösterilmez; ekranda "Hedef".
        /// </summary>
        public static RivalBoard Target(string levelId, int[] thresholds)
        {
            int t2 = thresholds != null && thresholds.Length >= 1 && thresholds[0] > 0 ? thresholds[0] : 2000;
            int t3 = thresholds != null && thresholds.Length >= 2 && thresholds[1] > t2 ? thresholds[1] : t2 + t2 / 2;
            int avg = (int)(Math.Round((t2 + (t3 - t2) * 0.42) / 10.0) * 10);
            return new RivalBoard { LevelId = levelId ?? "", IsTarget = true, Average = avg };
        }

        /// <summary>Kayıtlı en iyi puan listesinden ("bölüm|puan") okur; yoksa 0.</summary>
        public static int BestOf(List<string> best, string levelId)
        {
            if (best == null || string.IsNullOrEmpty(levelId)) return 0;
            string key = levelId + "|";
            foreach (var s in best)
                if (s != null && s.StartsWith(key, StringComparison.Ordinal) && int.TryParse(s.Substring(key.Length), out int v)) return v;
            return 0;
        }

        /// <summary>En iyi puanı yazar (yalnız büyükse); değiştiyse true.</summary>
        public static bool SetBest(List<string> best, string levelId, int score)
        {
            if (best == null || string.IsNullOrEmpty(levelId) || score <= BestOf(best, levelId)) return false;
            string key = levelId + "|";
            best.RemoveAll(s => s != null && s.StartsWith(key, StringComparison.Ordinal));
            best.Add(key + score);
            return true;
        }
    }
}
