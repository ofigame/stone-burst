using System.Collections.Generic;

namespace KatKat.Levels
{
    /// <summary>
    /// Seviye dosyasının alan tabanlı karşılığı. schemaVersion 1: bölüm 1–60 biçimi (kapsam bölüm numarasından).
    /// schemaVersion 2: hücre örtüsü (overlay) ve açık yetenek listesi (capabilities). Oyun sırasında değiştirilmez.
    /// </summary>
    public sealed class LevelData
    {
        public int SchemaVersion;
        /// <summary>schemaVersion 2: bölümün kullandığı mekanikler ("clip", "star", "ice", "colorLock").</summary>
        public readonly List<string> Capabilities = new List<string>();
        public string Id;
        /// <summary>İsteğe bağlı oyuncuya gösterilen ad; yoksa sıra numarası kullanılır.</summary>
        public string Title;
        /// <summary>İsteğe bağlı kısa öğretici metni.</summary>
        public string Tutorial;
        public int Width;
        public int Height;
        public int MoveLimit;
        /// <summary>2026-11-21 süreli bölüm (kullanıcı: "süreli bölümlerde hamle sınırsız olsun süre olsun sadece"): saniye; 0 → süresiz.</summary>
        public int TimeLimit;
        public bool RollEnabled;
        public bool StartingRoll;
        /// <summary>v5 §5: 2 ve 3 yıldız puan eşikleri; yoksa null.</summary>
        public int[] StarThresholds;
        /// <summary>M12: başlangıç boya damlası sayısı (0 = yok).</summary>
        public int Paint;
        /// <summary>v5 §2: "specials" yeteneği — büyük gruplar özel taş doğurur.</summary>
        public bool SpecialsEnabled => Capabilities.Contains("specials");
        /// <summary>v12 deneme: bölüm türü (ör. "exact", "aha", "reverse"…); kural kartı başlığı. Boşsa normal bölüm.</summary>
        public string TrialType;
        /// <summary>2026-12-05 blok indirme buz makinesi (kullanıcı: "blokları dizme işi yarıya geldiğinde alttan 3 satırı buz makinası
        /// çıkacak ve donduracak"): alttan satır satır buz kalınlığı (dizi uzunluğu = donan satır); null ise buz yok.</summary>
        public int[] DropIce;
        /// <summary>2026-12-05 (kullanıcı: "Kar 3 satırı kaplamak zorunda değil kimi bölümde merdiven yapabilir kiminde piramit kiminde
        /// dağınık"): buzun biçimi — "rows" (boş: alt satırların hepsi), "stairs" / "stairsR" (soldan / sağdan yükselen merdiven),
        /// "pyramid" (ortada yüksek), "scatter" (dağınık). Bkz. GameController.DropIceMask.</summary>
        public string DropIceShape;
        /// <summary>2026-12-05 blok indirme suyu (kullanıcı: "taşlar dizildikten sonra yukarıda blokların geldiği yerden tahtamıza su
        /// dolacak … görevimiz taşları patlatarak alt taraftan suyu tahliye etmek"): tahliye edilecek su (hücre birimi; 0 → su yok),
        /// tank (0 → görevin 1,6 katı) ve görev renkleri yerine taş renkleri ("dropColors").</summary>
        public int DropWater, DropWaterTank;
        /// <summary>2026-12-05 musluktan gelen malzeme ("water", "sand", "gravel", "lava"; boş → su).</summary>
        public string DropFlow;
        /// <summary>2026-12-06 yılan bölümü (kullanıcı: "kafeste yılan olacak … kapı tahtadaki görev tamamlanınca açılacak"): 0 yok,
        /// 1 engelsiz, 2 engelli (engeller taş görevi bitince çıkar). <see cref="DropSnakeFood"/> toplanacak mama.</summary>
        public int DropSnake, DropSnakeFood, DropSnakeShield;
        /// <summary>2026-12-07 yılanın bir hücre ilerleme süresi (ms; 0 → <c>SnakeStepSec</c>). Düşük seviye yavaş, orta seviye 240.</summary>
        public int DropSnakeStepMs;
        /// <summary>2026-12-08 işçi bölümü (kafesten çıkan işçi kasa iter): 0 yok, 1 var; itilecek kasa sayısı ve kasa başına ters çekiş
        /// (zorluk; çözüm uzunluğu). 0 → varsayılan (2 kasa, 4 çekiş).</summary>
        public int DropWorker, DropWorkerCrates, DropWorkerPulls;
        /// <summary>2026-12-08 kayan tahta: görünen satır sayısı (0: hepsi görünür; tahta bunun iki katı yükseklikte).</summary>
        public int DropView;
        /// <summary>2026-12-10 akvaryum kurtarma (kullanıcı: "blok inmeyi kaldırıyoruz Taşlar kurulu gelecek ... akvaryuma düşmüş işçimiz ve yavaş yavaş akvaryumda yükselen su"): akvaryumun boşken ağzına kadar dolma süresi (sn); 0 → akvaryum yok.</summary>
        public int DropCage;
        /// <summary>2026-12-05 kar bölümü: donma süresi (sn) ve püskürtme hızı (yüzde hücre/sn); 0 → varsayılan.</summary>
        public int DropSnowFreeze, DropSnowRate;
        public readonly List<string> DropColors = new List<string>();
        /// <summary>2026-12-07 ana oyun (1000 bölüm): bölüm sırası (zorluk, renk sayısı, kasa zırhı bundan); 0 → kimlikten (drop_NN).</summary>
        public int DropLevel;
        /// <summary>2026-12-07 açılış dizilimi, satırlar yukarıdan aşağı, tahta genişliğinde: "." boş, "o" taş, "w" ahşap kasa, "W"/"S" ortadaki sabit kasa (içinden geçilir),
        /// "s" çelik kasa, "i" buzlu taş, "I" çift buzlu taş. Varsa kasa seçim kartı açılmaz; üretici (tools/drop-levels.js) yazar.</summary>
        public string[] DropMap;
        /// <summary>2026-12-13 elle tasarlanan bölüm (Burst Flow V2, 1–10): sırayla inen bloklar; her blok satırları "/" ile ayrılmış,
        /// rakam renk (LayerColor: 0 mercan, 1 mavi, 2 inci, 3 mor, 4 yeşil, 5 lacivert), "." boş. Bitince bloklar rastgele.
        /// Haritada (<see cref="DropMap"/>) da rakam o renkte hazır taştır.</summary>
        public string[] DropBlocks;
        /// <summary>Sabit tohum (0: rastgele): dolum ve sonraki bloklar her oynayışta aynı.</summary>
        public int DropSeed;
        /// <summary>Görev sayıları dosyadaki gibi kalır (tahtaya göre yeniden hesaplanmaz; yalnız tahtanın verebileceğine kırpılır).</summary>
        public bool DropGoalsFixed;
        /// <summary>Takviye dalgası sayısı (-1: varsayılan 2; 0: yok) ve kurtarma bloğu kapalı mı.</summary>
        public int DropWaves = -1;
        public bool DropNoRescue;
        /// <summary>Öğretici ipucu anahtarı: dizme başında "tip.&lt;anahtar&gt;.place", kırma başında "tip.&lt;anahtar&gt;.break" (varsa).</summary>
        public string DropTip;
        /// <summary>v12 deneme: oyuncuya gösterilen kurallar ("exact", "protect", "noSpecials", "scarce"). v14: "chainOnly" kaldırıldı, doğrulayıcı reddeder.</summary>
        public readonly List<string> Rules = new List<string>();
        public readonly List<GoalData> Goals = new List<GoalData>();
        public readonly List<CellData> Cells = new List<CellData>();
        public readonly List<StepData> Solution = new List<StepData>();
        /// <summary>vr1 P3 zincir mührü: {wave, gate}; 0 = yok. v14 (kullanıcı 2026-11-16: zincir tamamen kaldırılsın): motor
        /// kullanmaz; eski veri çökmesin diye okunur, doğrulayıcı "desteklenmiyor" der.</summary>
        public int SealWave, SealGate;
        /// <summary>Konsept pilotu: hamle başı tehdit (yoksa null; ana katalogda kullanılmaz).</summary>
        public HazardData Hazard;
        /// <summary>2026-11-23 kova kipi: sırayla gelen kova siparişleri (renk kimliği, miktar). Boşsa kova yok.</summary>
        public readonly List<KeyValuePair<string, int>> Buckets = new List<KeyValuePair<string, int>>();
        /// <summary>2026-11-24 yukarıdan dolma: girecek yeni yığın sayısı (0 → dolma yok) ve yeni yığının kat aralığı.</summary>
        public int RefillCount, RefillMinLayers = 2, RefillMaxLayers = 3;
        /// <summary>2026-11-28: dolma tohumu (boşsa bölüm kimliği). Günlük bulmaca üretildiği kimliğin tohumunu taşır; kayıtlı çözüm ve zorluk ölçümü o diziyle.</summary>
        public string RefillSeed;
        /// <summary>2026-11-26 su kovası kapasitesi ("waterCap"; 0 → kovasız).</summary>
        public int WaterCap;
        public bool HasRefill;
    }
}
