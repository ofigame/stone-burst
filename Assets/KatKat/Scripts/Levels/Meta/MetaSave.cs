using System;
using System.Collections.Generic;

namespace KatKat.Meta
{
    /// <summary>
    /// v9 kayıt bölümü (saveVersion 2): koleksiyon taşları, günlük bulmaca hakları ve ödül günlüğü. Bölüm ilerlemesinden
    /// ayrı tutulur; normal ilerleme ve ödül günlüğü birbirine karışmaz. JsonUtility uyumlu (yalnız alanlar ve listeler).
    /// </summary>
    [Serializable]
    public sealed class MetaSave
    {
        /// <summary>Kalıcı kazanılmış koleksiyon taşı kimlikleri (tek seferlik; kazanım sırasıyla).</summary>
        public List<string> stones = new List<string>();
        /// <summary>Günlük bulmacada gücü kullanılacak seçili taş (boşsa ilk taş).</summary>
        public string selectedStone = "";
        /// <summary>Oyuncunun en az bir kez açtığı ana bölümler ("ilk deneme" ayrımı için).</summary>
        public List<string> attemptedLevels = new List<string>();
        /// <summary>Bugünün günlük bulmaca durumu (gün değişince sıfırlanır).</summary>
        public DailySave daily = new DailySave();
        /// <summary>Günlük başarı ödülleri: "gün|bulmaca|içerik sürümü" (gün başına bir kayıt).</summary>
        public List<string> rewardLog = new List<string>();
        /// <summary>+1 hamle ödülünün geçerli olduğu gün (dayId); başka günde etkisiz.</summary>
        public string moveBonusDay = "";
        /// <summary>v10 P5: ZPE ham girdileri (son 60 normal bölüm; algoritma değişince yeniden hesaplanır).</summary>
        public List<ZpeRecord> zpeHistory = new List<ZpeRecord>();
        /// <summary>v11 ZPE: oynanan bütün normal bölümlerin puan toplamı (her biri 0–1) ve sayısı → düz ortalama.</summary>
        public double zpeSum;
        public int zpeGames;
        /// <summary>v12 sıralama yıldızı: reklam yardımı olmadan kazanılmış en iyi yıldız ("bölümKimliği|n").</summary>
        public List<string> rankStars = new List<string>();
        /// <summary>v12 deneme seti: bitirilen deneme bölümleri (kimlik).</summary>
        public List<string> trialDone = new List<string>();
        /// <summary>v8: ana bölümlerde görülmüş bölüm türleri (tür tanıtım kartı yalnız ilk kez).</summary>
        public List<string> seenTypes = new List<string>();
        /// <summary>Günlük bulmacadan kazanılan yıldızların toplamı (kullanıcı, 2026-11-08: performansa göre 1–3, günde bir kez,
        /// ilk galibiyette). Toplam yıldıza ve taş eşiklerine sayılır; sıralamada sayılmaz.</summary>
        public int dailyStars;
        /// <summary>Kalp sistemi (2026-11-09): eksik kalp sayısı (0 = dolu) ve dolum sayacının başladığı an (Unix sn). Bkz. <see cref="Hearts"/>.</summary>
        public int heartsMissing;
        public long heartsStamp;
        /// <summary>2026-11-20 sınırsız can: bu Unix saniyesine kadar kalp harcanmaz, sayaç dolu görünür (0 = yok).</summary>
        public long heartsInfiniteUntil;
        /// <summary>2026-11-28: sınırın (5) üstündeki fazladan can (günlük bulmaca ödülü); kayıpta önce bu harcanır.</summary>
        public int heartsBonus;
        /// <summary>Uygulama içi puan isteği (2026-11-09): kaç kez istendi, son istek (Unix sn).</summary>
        public int reviewAsks;
        public long reviewLast;
        /// <summary>vr1 (onay 2026-11-11, 07 "Günlük ilk giriş ücretsiz"): oyuncunun ilk günlük girişi reklamsız yapıldı mı.</summary>
        public bool dailyFreeUsed;
        /// <summary>vr1 P1 (03_KOLEKSIYON_ODUL "Haritaya dönüş"): haritanın en son gösterdiği toplam yıldız ve tamamlanan bölüm
        /// sayısı. Haritaya dönüşte aradaki net fark bir kez özetlenir; -1 = henüz yok (eski kayıt: fark gösterilmez).</summary>
        public int mapSeenStars = -1;
        public int mapSeenLevels = -1;
        /// <summary>vr1 P1 (03 "pendingPresentation"): kazanılmış ama sunumu (vitrin) henüz görülmemiş taşlar. Uygulama
        /// sunumdan önce kapanırsa sonraki açılışta yeniden gösterilir; ödül yeniden verilmez (taş zaten <see cref="stones"/>'da).</summary>
        public List<string> pendingReveal = new List<string>();
        /// <summary>2026-11-20 mağaza: külçe, güçlendirici adetleri, deneme adedi verilmiş güçlendiriciler ("moves"…), külçe hediyesi
        /// alınmış taşlar, reklamsız ve başlangıç paketi. Bkz. <see cref="Wallet"/>.</summary>
        public int ingots;
        public int boostMoves, boostRecolor, boostBomb;
        public List<string> boostTrials = new List<string>();
        public List<string> stoneGifts = new List<string>();
        public bool noAds, starterBought;
        /// <summary>2026-11-22 çevrimdışı kuralları (GameController.Offline): internetsiz kazanılan bölüm sayısı (çevrimiçi
        /// girişte sıfırlanır) ve internete dönünce gösterilecek tek geçiş reklamı borcu.</summary>
        public int offlineWins;
        public bool offlineAdDue;
        /// <summary>2026-11-30 ilk bölüm ödül sandığı (<see cref="EarlyHelp"/>): sandığı verilmiş bölüm numaraları ("3", "5"…); tekrar oynayınca
        /// yeniden verilmez.</summary>
        public List<string> rewardChests = new List<string>();
        /// <summary>2026-12-28 akvaryum SB Gold ödülü (kullanıcı: "bir canlıdan belli sayılarda toplandığında sb gold versin, canlı üzerinde
        /// olsun, tıklandığında kazanılsın"): "tür:alınan eşik sayısı".</summary>
        public List<string> aquaClaims = new List<string>();
        /// <summary>2026-12-28 Okyanus günlük ödül sandığı (SatinDaily): son alınan gün (yyyy-MM-dd) ve döngüde alınan son
        /// gün (1–7; 2027-01-01'den beri gün atlanınca başa dönmez).</summary>
        public string dailyChestLast = "";
        public int dailyChestStreak;
        /// <summary>2027-01-01 kayıp yardımı: henüz geçilmemiş son kaybedilen bant bölümü ve oradaki kayıp sayısı.</summary>
        public int tapeLossLevel, tapeLossCount;
        /// <summary>2026-12-03 rakip yarışı: ortalamayı/hedefi geçme ödülü verilmiş bölümler (kimlik; bir kez) ve bölüm başı en iyi
        /// kazanma puanı ("bölüm|puan"; sunucuya yalnız artınca yazılır).</summary>
        public List<string> rivalBeat = new List<string>();
        public List<string> rivalBest = new List<string>();
        /// <summary>2026-12-31 Burst Score: bölüm başı en iyi deneme ("bölüm|puan|kural sürümü"). Kaydı olmayan ama geçilmiş bölüm 1 yıldız sayılır.</summary>
        public List<string> burstBest = new List<string>();
        /// <summary>Önceki koy sahnesinde kurulmuş parça sayısı (-1: hiç girilmedi). Yalnız haritaya ilk geçişte okunur.</summary>
        public int rescueBuilt = -1;
        /// <summary>2026-12-31 takımadalar haritası: kurulmuş projeler (kimlik; bedeli ödenmiş ya da eskiden taşınmış).</summary>
        public List<string> mapBuilt = new List<string>();
        /// <summary>Eski parçalar haritaya taşındı (bir kez) / ilk kurulum el işareti artık gerekmez.</summary>
        public bool mapMoved, mapGuided;
        /// <summary>Zafer penceresindeki KUR ile gelinip kurulmadan geçilen proje: aynı proje için yeniden yönlendirilmez.</summary>
        public string mapSkip = "";

        public void Sanitize()
        {
            stones ??= new List<string>();
            selectedStone ??= "";
            attemptedLevels ??= new List<string>();
            daily ??= new DailySave();
            daily.Sanitize();
            rewardLog ??= new List<string>();
            moveBonusDay ??= "";
            zpeHistory ??= new List<ZpeRecord>();
            rankStars ??= new List<string>();
            trialDone ??= new List<string>();
            seenTypes ??= new List<string>();
            pendingReveal ??= new List<string>();
            boostTrials ??= new List<string>();
            stoneGifts ??= new List<string>();
            rewardChests ??= new List<string>();
            rivalBeat ??= new List<string>();
            rivalBest ??= new List<string>();
            burstBest ??= new List<string>();
            mapBuilt ??= new List<string>();
            mapSkip ??= "";
            if (ingots < 0) ingots = 0;
            dailyChestLast ??= "";
            if (dailyChestStreak < 0) dailyChestStreak = 0;
            if (boostMoves < 0) boostMoves = 0;
            if (boostRecolor < 0) boostRecolor = 0;
            if (boostBomb < 0) boostBomb = 0;
            if (zpeGames < 0 || double.IsNaN(zpeSum) || zpeSum < 0) { zpeGames = 0; zpeSum = 0; }
            if (dailyStars < 0) dailyStars = 0;
            if (heartsMissing < 0 || heartsMissing > Hearts.Max) heartsMissing = 0;
            if (heartsStamp < 0) heartsStamp = 0;
            if (heartsBonus < 0 || heartsBonus > Hearts.MaxBonus) heartsBonus = Math.Max(0, Math.Min(Hearts.MaxBonus, heartsBonus));
            if (reviewAsks < 0) reviewAsks = 0;
            if (reviewLast < 0) reviewLast = 0;
        }
    }

    /// <summary>Bir günün günlük bulmaca durumu. Kimlik: dayId + challengeId + contentVersion.</summary>
    [Serializable]
    public sealed class DailySave
    {
        public string dayId = "";
        public string challengeId = "";
        public string contentVersion = "";
        /// <summary>v10 P3.4: o günün seviye grubu (ilk açılışta sabitlenir; gün içinde ilerleme değiştirmez). 0 = yok.</summary>
        public int tier;
        /// <summary>Günlük giriş hakkı açıldı (ödüllü reklam ya da reklamsız hak).</summary>
        public bool entered;
        /// <summary>"ad" | "adFree" | "debug".</summary>
        public string entrySource = "";
        /// <summary>Açılan deneme sayısı (ilk deneme + ücretsiz tekrar).</summary>
        public int attemptsUsed;
        /// <summary>İzin verilen deneme sayısı (giriş açılınca yazılır).</summary>
        public int attemptsAllowed;
        /// <summary>Kalıcı oturum kaydı açık: uygulama kapanırsa aynı deneme yeniden açılır, hak yeniden harcanmaz.</summary>
        public bool attemptOpen;
        /// <summary>Açık denemede taş gücü harcandı.</summary>
        public bool powerUsed;
        public bool won;
        /// <summary>Bu gün kazanılan günlük yıldızı (0 = henüz yok; 1–3).</summary>
        public int stars;
        /// <summary>İşlenmiş reklam ödül kimlikleri (aynı geri çağrı iki kez gelirse yeni hak üretmez).</summary>
        public List<string> adTokens = new List<string>();

        public string Key => DailyKey(dayId, challengeId, contentVersion);

        public static string DailyKey(string day, string challenge, string version) => $"{day}|{challenge}|{version}";

        public void Sanitize()
        {
            dayId ??= ""; challengeId ??= ""; contentVersion ??= ""; entrySource ??= "";
            adTokens ??= new List<string>();
            if (attemptsUsed < 0) attemptsUsed = 0;
            if (attemptsAllowed < 0) attemptsAllowed = 0;
        }
    }
}
