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
        /// <summary>Örnek (gerçek oyuncu değil) veri mi; ekranda etiketlenir.</summary>
        public bool IsSample;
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

        // ---- Örnek veri (test) ----------------------------------------------------------------------------------------

        private static readonly string[] Names =
        {
            "Deniz", "Elif", "Can", "Zeynep", "Emre", "Selin", "Kerem", "Ece", "Mert", "Defne", "Arda", "İpek", "Baran", "Ada",
            "Kaan", "Nehir", "Eren", "Duru", "Lucas", "Mia", "Noah", "Emma", "Liam", "Sofia", "Yuki", "Hana", "Minho", "Jisoo",
            "Lena", "Jonas", "Chloé", "Hugo", "Giulia", "Marco", "Lucía", "Mateo", "Lina", "Sara", "Leo", "Nora", "Omar", "Rania",
            "Ayla", "Tuna", "Sena", "Berk", "Irmak", "Umut", "Luna", "Felix", "Clara", "Paul", "Alba", "Diego", "Aiko", "Ren",
        };

        /// <summary>
        /// Örnek tablo: bölüm kimliğinden belirlenimli (her açılışta aynı). Kazanan sayısı ileri bölümlerde azalır; puanlar
        /// 2★ eşiği ile 3★ eşiği arasında yoğun (ortalama 2★ ile 3★ arasına düşer, ulaşılabilir hedef).
        /// </summary>
        public static RivalBoard Sample(string levelId, int levelNumber, int[] thresholds)
        {
            int seed = Hash(levelId ?? "");
            var rng = new Random(seed);
            int t2 = thresholds != null && thresholds.Length >= 1 && thresholds[0] > 0 ? thresholds[0] : 2000;
            int t3 = thresholds != null && thresholds.Length >= 2 && thresholds[1] > t2 ? thresholds[1] : t2 + t2 / 2;
            int players = (int)Math.Round(2200.0 * Math.Exp(-Math.Max(0, levelNumber - 11) / 90.0)) + 250 + rng.Next(0, 160);
            double mean = t2 + (t3 - t2) * 0.38, sd = (t3 - t2) * 0.55 + t2 * 0.06;
            var a = new int[players];
            for (int i = 0; i < players; i++)
            {
                // Box–Muller; sağa hafif kuyruk (usta oyuncular).
                double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
                double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
                if (z > 0) z *= 1.15;
                double s = mean + z * sd;
                s = Math.Max(t2 * 0.42, Math.Min(t3 * 1.55, s));
                a[i] = (int)(Math.Round(s / 10.0) * 10);
            }
            Array.Sort(a);
            Array.Reverse(a);
            return new RivalBoard
            {
                LevelId = levelId ?? "", IsSample = true, Scores = a, Average = (int)(Math.Round(TrimmedMean(a) / 10.0) * 10),
                _name = i => SampleName(seed, i),
            };
        }

        private static string SampleName(int seed, int i)
        {
            uint h = (uint)(seed * 31 + i * 7919) ^ 0x9E3779B9u;
            h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
            string n = Names[(int)(h % (uint)Names.Length)];
            uint tag = (h >> 8) % 10u;
            return tag < 3 ? n + (10 + (h >> 4) % 89) : n; // bazıları oyun adı gibi sayılı
        }

        private static int Hash(string s)
        {
            unchecked
            {
                int h = (int)2166136261;
                foreach (char c in s) h = (h ^ c) * 16777619;
                return h & 0x7FFFFFFF;
            }
        }
    }
}
