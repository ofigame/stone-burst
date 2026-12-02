using System;
using System.Collections.Generic;

namespace KatKat.Meta
{
    /// <summary>
    /// İlk bölümlerde oyuncuyu tutan yardımlar (kullanıcı, 2026-11-30: "reklamla gelen yeni oyuncuların yarısı ilk gün oyunu
    /// siliyor"; ilk bölümler daha eğlenceli ve tutucu olsun). Yalnız normal ana bölümler (günlük, canlı maç, deneme/torba/su
    /// hariç); kurallar saf, Unity'siz (EditMode ve tools/CoreTests sınar).
    /// <list type="bullet">
    /// <item>İlk kayıpta bedava +5 hamle: 1–20. bölümde hamle bitip kaybedilince, reklam/altın teklifinden ÖNCE, denemede bir kez.</item>
    /// <item>Bölüm sonu ödül sandığı: 3, 5, 7, 10. bölüm ilk kez kazanılınca güçlendirici hediyesi; kayıtta işaretlenir.</item>
    /// <item>Takılınca otomatik ipucu: 1–20. bölümde 8 sn dokunulmazsa ipucu planlayıcısının grubu nabızla gösterilir (hak harcamaz).</item>
    /// </list>
    /// </summary>
    public static class EarlyHelp
    {
        /// <summary>Bedava hamle ve otomatik ipucunun geçerli olduğu son bölüm (1 tabanlı).</summary>
        public const int LastLevel = 20;
        /// <summary>Bedava teklifin verdiği hamle.</summary>
        public const int FreeMoves = 5;
        /// <summary>Otomatik ipucu için dokunuşsuz bekleme (sn).</summary>
        public const float AutoHintDelay = 8f;

        public static bool InEarlyRange(int levelNumber) => levelNumber >= 1 && levelNumber <= LastLevel;

        /// <param name="mainLevel">Normal ana bölüm (günlük/deneme/özel/torba/su değil).</param>
        /// <param name="outOfMoves">Kayıp nedeni hamle bitmesi (kristal/çıkışsız/süre kaybında teklif yok).</param>
        /// <param name="usedThisAttempt">Bu denemede teklif zaten çıktı (kabul ya da ret).</param>
        public static bool CanOfferFreeMoves(bool mainLevel, int levelNumber, bool outOfMoves, bool usedThisAttempt) =>
            mainLevel && outOfMoves && !usedThisAttempt && InEarlyRange(levelNumber);

        // 2026-12-02 (kullanıcı: "Son yaptığımız hatırlatıcıları kaldıralım hem mantıksız öneriler veriyor hemde zevksiz oluyor"):
        // otomatik ipucu, ilk hamle hatırlatması, zorunlu/hatırlatmalı özel taş kullanımı kapalı. Ücretli ipucu düğmesi aynı.
        public static bool AutoHintOn(bool mainLevel, int levelNumber) => false;

        // ---- Koçluk (2026-12-01, kullanıcı: "3. bölümden sonra doğru hamle hatırlatmaları yapalım … 10uncu bölümden sonra bunları
        // daha çok oyuncunun kontrolünde yaptıralım"; 1–3 öğretici turlu) --------------------------------------------------------

        public const int CoachFirst = 4;
        /// <summary>İlk hamle hatırlatmasının boşta gecikmesi (sn). 2026-12-02 (danışman belgesi, Test listesinde denendi): 1 → 7 sn; oyuncu önce kendisi arasın.</summary>
        public const float CoachLeadDelay = 7f;
        /// <summary>"Parlayan gruba dokun" yazısı bu bölüme kadar (denemede bir kez).</summary>
        public const int CoachLeadToastUntil = 6;
        /// <summary>Hamle bu kadara inince tepside güç kaldıysa hatırlatma (11–20; 4–10'da güç zaten hemen kullanılır).</summary>
        public const int CoachLowMoves = 3;

        public static bool InCoachRange(int levelNumber) => levelNumber >= CoachFirst && levelNumber <= LastLevel;

        /// <summary>Hatırlatmanın hemen (planlayıcının grubu) gösterildiği ilk hamle sayısı: 4–10 üç, 11–15 bir, sonra yok.</summary>
        public static int CoachLeadMoves(int levelNumber) => 0; // 2026-12-02 kaldırıldı (eski: 4–10 üç, 11–15 bir)

        /// <summary>2026-12-02 (kullanıcı: "4. bölüm şimdiki gibi olsun, diğer bölümlerde zorunluluğu kaldıralım, kazanılınca hatırlatalım"):
        /// yalnız 4. bölümde kazanılan roket/Prizma hemen kullandırılır (yuva ve hedef gösterilir, başka girdi yok).</summary>
        public static bool CoachForceSpecial(int levelNumber) => false; // 2026-12-02 kaldırıldı (eski: 4. bölüm)

        /// <summary>5–20: kazanınca yalnız uyarı ve tepsi nabzı; tepsideki taşa dokununca hedef taş gösterilir (oyuncunun kontrolünde).</summary>
        public static bool CoachNudgeSpecial(int levelNumber) => false; // 2026-12-02 kaldırıldı (eski: 5–20)

        // ---- Ödül sandığı -------------------------------------------------------------------------------------------

        private static readonly Dictionary<int, Booster[]> Chests = new Dictionary<int, Booster[]>
        {
            // Güçlendiriciler 11 (+3 Hamle), 16 (Taş Değiştir), 25 (Bomba) bölümde açılır; sandık bunları önceden çantaya koyar.
            { 3, new[] { Booster.Moves } },
            { 5, new[] { Booster.Moves, Booster.Recolor } },
            { 7, new[] { Booster.Recolor, Booster.Bomb } },
            { 10, new[] { Booster.Moves, Booster.Recolor, Booster.Bomb } },
        };

        /// <summary>Sandıklı bölüm numaraları (artan).</summary>
        public static readonly int[] ChestLevels = { 3, 5, 7, 10 };

        /// <summary>Bölümün sandık içeriği (sandık yoksa boş).</summary>
        public static IReadOnlyList<Booster> ChestFor(int levelNumber) =>
            Chests.TryGetValue(levelNumber, out var c) ? c : Array.Empty<Booster>();

        public static bool ChestClaimed(MetaSave m, int levelNumber) =>
            m != null && m.rewardChests != null && m.rewardChests.Contains(levelNumber.ToString());

        /// <summary>Sandık bu kazanımda verilmeli mi: sandıklı bölüm, normal ana bölüm, ilk kazanım ve daha önce verilmemiş.</summary>
        public static bool ChestDue(MetaSave m, bool mainLevel, int levelNumber, bool completedBefore) =>
            mainLevel && !completedBefore && ChestFor(levelNumber).Count > 0 && !ChestClaimed(m, levelNumber);

        /// <summary>
        /// Sandığı açar: güçlendiriciler cüzdana eklenir, bölüm kayıtta işaretlenir. Daha önce verildiyse ya da sandık yoksa
        /// hiçbir şey değişmez ve boş liste döner. Kaydı çağıran yazar.
        /// </summary>
        public static List<Booster> GrantChest(MetaSave m, int levelNumber)
        {
            var got = new List<Booster>();
            if (m == null) return got;
            m.rewardChests ??= new List<string>();
            var items = ChestFor(levelNumber);
            if (items.Count == 0 || ChestClaimed(m, levelNumber)) return got;
            m.rewardChests.Add(levelNumber.ToString());
            foreach (var b in items) { Wallet.Add(m, b, 1); got.Add(b); }
            return got;
        }

        /// <summary>Analitik için içerik: "moves,recolor".</summary>
        public static string ItemsKey(IReadOnlyList<Booster> items)
        {
            if (items == null || items.Count == 0) return "";
            var parts = new string[items.Count];
            for (int i = 0; i < items.Count; i++) parts[i] = ShopCatalog.Key(items[i]);
            return string.Join(",", parts);
        }
    }
}
