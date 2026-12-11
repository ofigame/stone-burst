using System;
using System.Collections.Generic;

namespace KatKat.Meta
{
    /// <summary>
    /// Master V2 kaydırma modu ilerlemesi (A5, 07_REWARDS). Blok indirme ilerlemesinden (SaveData.completed/starIds) ayrı
    /// tutulur: eski kayıt hiç değişmez. Altın mevcut cüzdana (MetaSave.ingots, SB Gold) yazılır. JsonUtility uyumlu.
    /// </summary>
    [Serializable]
    public sealed class SwipeSave
    {
        /// <summary>İlk kez kazanılmış bölüm numaraları ("1", "2"…); ilk kazanma tekilliği (oyuncu + bölüm).</summary>
        public List<string> done = new List<string>();
        /// <summary>Bölüm başına en iyi yıldız (paralel listeler).</summary>
        public List<string> starIds = new List<string>();
        public List<int> starCounts = new List<int>();
        /// <summary>İşlenmiş kazanım işlemleri: "bölüm|ödülSürümü|denemeKimliği". Aynı işlem ikinci kez ödeme üretmez.</summary>
        public List<string> ledger = new List<string>();
        /// <summary>A6 oyuncu hunisi: bölüm başına başlatılan deneme sayısı (bölüm numarası metin; tryCounts eş dizin).</summary>
        public List<string> tryIds = new List<string>();
        public List<int> tryCounts = new List<int>();
        /// <summary>İlk kazanma sayısı (sandık ritmi) ve sandığı verilmiş ilk kazanma sıraları.</summary>
        public int firstWins;
        public List<string> chests = new List<string>();
        /// <summary>D4 yeni güçlendirici envanteri (çekiç, bomba, prizma, takas); eski envanterden ayrı.</summary>
        public int hammer, bomb, prism, swap;
        /// <summary>Ödenmiş ama haritada sunumu görülmemiş kazanımlar. Çökme sonrası yeniden oynatılır; ödeme tekrarlanmaz.</summary>
        public List<SwipePresentation> pending = new List<SwipePresentation>();

        public void Sanitize()
        {
            done ??= new List<string>();
            starIds ??= new List<string>();
            starCounts ??= new List<int>();
            while (starCounts.Count < starIds.Count) starCounts.Add(0);
            ledger ??= new List<string>();
            tryIds ??= new List<string>();
            tryCounts ??= new List<int>();
            while (tryCounts.Count < tryIds.Count) tryCounts.Add(0);
            chests ??= new List<string>();
            pending ??= new List<SwipePresentation>();
            pending.RemoveAll(p => p == null);
            if (firstWins < 0) firstWins = 0;
            if (hammer < 0) hammer = 0;
            if (bomb < 0) bomb = 0;
            if (prism < 0) prism = 0;
            if (swap < 0) swap = 0;
        }

        public bool IsDone(int level) => done.Contains(level.ToString());

        /// <summary>Bölüm denemesini sayar; bu denemenin sırasını döndürür (1 = ilk deneme).</summary>
        public int CountTry(int level)
        {
            string id = level.ToString();
            int i = tryIds.IndexOf(id);
            if (i < 0) { tryIds.Add(id); tryCounts.Add(1); return 1; }
            return ++tryCounts[i];
        }

        public int TriesFor(int level) { int i = tryIds.IndexOf(level.ToString()); return i >= 0 ? tryCounts[i] : 0; }

        public int StarsFor(int level)
        {
            int i = starIds.IndexOf(level.ToString());
            return i >= 0 && i < starCounts.Count ? starCounts[i] : 0;
        }

        /// <summary>Kazanılmış en yüksek bölüm + 1 (oynanabilir son bölüm, 1 tabanlı).</summary>
        public int NextLevel
        {
            get
            {
                int best = 0;
                foreach (var d in done) if (int.TryParse(d, out int n) && n > best) best = n;
                return best + 1;
            }
        }
    }

    /// <summary>Haritada oynatılacak kazanım sunumu (ödeme değil; ödeme kayıtta yapılmıştır).</summary>
    [Serializable]
    public sealed class SwipePresentation
    {
        public string key = "";
        public int level;
        public int stars, starsBefore;
        public int gold;
        public bool firstWin, milestone, chest;
        public int chestGold, chestHammer;
    }

    /// <summary>Tek bir kazanımın sonucu (sunum ve test için).</summary>
    public struct SwipeGrant
    {
        /// <summary>false: aynı işlem daha önce işlenmiş; hiçbir şey değişmedi.</summary>
        public bool Applied;
        public bool FirstWin, Milestone, Chest;
        public int Gold, StarsBefore, StarsAfter, ChestGold, ChestHammer;
        public string Key;
    }

    /// <summary>
    /// Kaydırma modu ödül kuralları (07_REWARDS; D7: geliştirme/test ekonomisi onaylı, canlı için ayrı onay, değerler
    /// yapılandırılabilir). Kazanım atomiktir: önce bütün değerler hesaplanır, sonra tek seferde yazılır; çağıran hemen kaydeder
    /// (kayıt önce, animasyon sonra). Animasyon ödeme yapmaz.
    /// </summary>
    public static class SwipeRewards
    {
        public sealed class Config
        {
            public int RewardVersion = 1;
            public int FirstWinGold = 30;
            public int PerStarGold = 5;
            public int MilestoneEvery = 10;
            public int MilestoneGold = 50;
            public int TreasureGold = 10;
            /// <summary>Mevcut ilk sandık ritmi (3/5/7/10. ilk kazanma), sonra her 10 ilk kazanmada.</summary>
            public int[] ChestWins = { 3, 5, 7, 10 };
            public int ChestEvery = 10;
            public int ChestGold = 50;
            public int ChestHammer = 1;
        }

        public static readonly Config Default = new Config();

        public static string TxKey(int level, int version, string attemptId) => $"{level}|{version}|{attemptId}";

        public static bool IsChestWin(Config c, int firstWinOrdinal)
        {
            foreach (var w in c.ChestWins) if (w == firstWinOrdinal) return true;
            int last = c.ChestWins.Length > 0 ? c.ChestWins[c.ChestWins.Length - 1] : 0;
            return c.ChestEvery > 0 && firstWinOrdinal > last && (firstWinOrdinal - last) % c.ChestEvery == 0;
        }

        /// <summary>
        /// Kazanımı işler. İlk kazanma: 30 + yıldız×5 (+50 milestone, +10×hazine), sandık sırasıysa sandık. Tekrar kazanma: altın
        /// yok, yalnız yıldız artışı. Aynı (bölüm, sürüm, deneme) ikinci kez gelirse hiçbir şey yapmaz.
        /// </summary>
        public static SwipeGrant Grant(MetaSave meta, int level, int stars, int treasures, string attemptId, Config c = null)
        {
            c ??= Default;
            var s = meta.swipe;
            stars = Math.Max(1, Math.Min(3, stars));   // kazanma en az 1 yıldız
            var g = new SwipeGrant { Key = TxKey(level, c.RewardVersion, attemptId) };
            if (s.ledger.Contains(g.Key)) return g;

            // 1) Hesap.
            string id = level.ToString();
            g.FirstWin = !s.done.Contains(id);
            g.StarsBefore = s.StarsFor(level);
            g.StarsAfter = Math.Max(g.StarsBefore, stars);
            if (g.FirstWin)
            {
                g.Gold = c.FirstWinGold + stars * c.PerStarGold + Math.Max(0, treasures) * c.TreasureGold;
                g.Milestone = c.MilestoneEvery > 0 && level % c.MilestoneEvery == 0;
                if (g.Milestone) g.Gold += c.MilestoneGold;
                int ordinal = s.firstWins + 1;
                g.Chest = IsChestWin(c, ordinal) && !s.chests.Contains(ordinal.ToString());
                if (g.Chest) { g.ChestGold = c.ChestGold; g.ChestHammer = c.ChestHammer; }
            }

            // 2) Tek seferde yazım.
            s.ledger.Add(g.Key);
            if (g.FirstWin)
            {
                s.done.Add(id);
                s.firstWins++;
                if (g.Chest) s.chests.Add(s.firstWins.ToString());
                meta.ingots += g.Gold + g.ChestGold;
                s.hammer += g.ChestHammer;
            }
            if (g.StarsAfter > g.StarsBefore)
            {
                int i = s.starIds.IndexOf(id);
                if (i < 0) { s.starIds.Add(id); s.starCounts.Add(g.StarsAfter); }
                else s.starCounts[i] = g.StarsAfter;
            }
            s.pending.Add(new SwipePresentation
            {
                key = g.Key, level = level, stars = g.StarsAfter, starsBefore = g.StarsBefore, gold = g.Gold, firstWin = g.FirstWin,
                milestone = g.Milestone, chest = g.Chest, chestGold = g.ChestGold, chestHammer = g.ChestHammer,
            });
            g.Applied = true;
            return g;
        }

        /// <summary>Sunum oynatıldı: bekleyen kayıt kaldırılır (ödeme değişmez).</summary>
        public static bool Presented(MetaSave meta, string key) => meta.swipe.pending.RemoveAll(p => p.key == key) > 0;

        /// <summary>
        /// Bulut/yerel birleşimi (çevrimdışı kazanım kaybolmaz, veri silinmez): ilk kazanma ve işlem defteri birleşim, yıldız en
        /// yüksek, sayaç ve envanter en büyük, bekleyen sunum anahtara göre birleşim. Altın mevcut cüzdan kuralıyla birleşir.
        /// </summary>
        public static void MergeInto(SwipeSave target, SwipeSave local)
        {
            if (target == null || local == null) return;
            target.Sanitize(); local.Sanitize();
            foreach (var d in local.done) if (!target.done.Contains(d)) target.done.Add(d);
            foreach (var k in local.ledger) if (!target.ledger.Contains(k)) target.ledger.Add(k);
            foreach (var c in local.chests) if (!target.chests.Contains(c)) target.chests.Add(c);
            for (int i = 0; i < local.starIds.Count; i++)
            {
                int j = target.starIds.IndexOf(local.starIds[i]);
                if (j < 0) { target.starIds.Add(local.starIds[i]); target.starCounts.Add(local.starCounts[i]); }
                else target.starCounts[j] = Math.Max(target.starCounts[j], local.starCounts[i]);
            }
            for (int i = 0; i < local.tryIds.Count; i++)
            {
                int j = target.tryIds.IndexOf(local.tryIds[i]);
                if (j < 0) { target.tryIds.Add(local.tryIds[i]); target.tryCounts.Add(local.tryCounts[i]); }
                else target.tryCounts[j] = Math.Max(target.tryCounts[j], local.tryCounts[i]);
            }
            target.firstWins = Math.Max(Math.Max(target.firstWins, local.firstWins), target.done.Count);
            target.hammer = Math.Max(target.hammer, local.hammer);
            target.bomb = Math.Max(target.bomb, local.bomb);
            target.prism = Math.Max(target.prism, local.prism);
            target.swap = Math.Max(target.swap, local.swap);
            foreach (var p in local.pending)
                if (!target.pending.Exists(x => x.key == p.key)) target.pending.Add(p);
        }
    }
}
