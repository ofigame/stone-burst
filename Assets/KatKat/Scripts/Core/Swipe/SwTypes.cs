using System;
using System.Collections.Generic;

namespace KatKat.Core.Swipe
{
    /// <summary>Master V2 özel güçleri (02_SPECIALS). Sıra birleşim eşlemesinde kullanılır: roket &lt; bomba &lt; prizma &lt; avcı &lt; yıldırım &lt; girdap.</summary>
    public enum SwSpecial : byte { None, RocketH, RocketV, Bomb, Prism, Hunter, Lightning, Vortex }

    /// <summary>Sabit engeller (03_OBSTACLES): yer çekimi ve dolumu böler.</summary>
    public enum SwObstacle : byte { None, Wood, Steel, IceCrate, Cage, Chest, Barrel, Door, Energy, Gear, Valve }

    /// <summary>Taşın üstündeki örtü: buzlu taş swap edilemez ve düşmez; son katmanda taş kalır.</summary>
    public enum SwOverlay : byte { None, Ice, Chain }

    /// <summary>Hedef türü: renk ya da engel/örtü. Engel hedefi HP0 anında bir kez düşer.</summary>
    public enum SwGoalKind : byte { Color, Wood, Steel, Ice, IceCrate, Cage, Chest, Water, Sand, Rock, Chain, Barrel, Door, Energy, Gear, Tank }

    public enum SwResult { Playing, Win, Lose }

    /// <summary>Bölümde açık özel güçler (D3). Yıldırım ve girdap şekilden değil, enerji ve şarjdan oluşur.</summary>
    [Flags]
    public enum SwSpecialSet { None = 0, Rocket = 1, Bomb = 2, Prism = 4, Hunter = 8, Lightning = 16, Vortex = 32 }

    /// <summary>Hücre konumu: satır 0 üst, sütun 0 sol (01_CORE).</summary>
    public readonly struct SwPos : IEquatable<SwPos>
    {
        public readonly int R, C;
        public SwPos(int r, int c) { R = r; C = c; }
        public bool Equals(SwPos o) => R == o.R && C == o.C;
        public override bool Equals(object o) => o is SwPos p && Equals(p);
        public override int GetHashCode() => R * 397 ^ C;
        public static bool operator ==(SwPos a, SwPos b) => a.Equals(b);
        public static bool operator !=(SwPos a, SwPos b) => !a.Equals(b);
        public bool Adjacent(SwPos o) => Math.Abs(R - o.R) + Math.Abs(C - o.C) == 1;
        public int Distance(SwPos o) => Math.Abs(R - o.R) + Math.Abs(C - o.C);
        public override string ToString() => $"({R},{C})";
    }

    /// <summary>Bir hücre: taş (renk + isteğe bağlı özel + isteğe bağlı buz örtüsü) ya da sabit engel ya da boş.</summary>
    public struct SwCell
    {
        public char Color;          // '\0' = taş yok
        public SwSpecial Special;
        public SwObstacle Obstacle;
        public int Hp;              // engel canı (kafeste grup canı ayrı tutulur)
        public SwOverlay Overlay;
        public int OverlayHp;
        public int Id;              // kararlı varlık kimliği (özel kuyruğu tek çalışır)
        public int Group;           // 2×2 kafes ortak kimliği (0 = yok)
        /// <summary>A6: anahtar ve kapı numarası (1, 2). Anahtar: Color = 'K' olan taşınabilir nesne (eşleşmez). Enerji hücresinde
        /// Color hedef rengi ('\0' = her renk).</summary>
        public byte Key;

        public bool HasStone => Obstacle == SwObstacle.None && Color != '\0';
        public bool Movable => HasStone && Overlay == SwOverlay.None;
        public bool IsEmpty => Obstacle == SwObstacle.None && Color == '\0';
        public bool IsSpecial => HasStone && Special != SwSpecial.None;
        /// <summary>Anahtar (A6): taş değil; kaydırılır ve düşer, eşleşmez, kırılmaz; çıkışta tüketilir.</summary>
        public bool IsKey => Obstacle == SwObstacle.None && Color == 'K';
        /// <summary>Yer çekimini bölen hücre: sabit engel ya da buzlu taş.</summary>
        public bool Blocks => Obstacle != SwObstacle.None || Overlay != SwOverlay.None;
    }

    public sealed class SwGoal
    {
        public SwGoalKind Kind;
        public char Color;                  // yalnız renk hedefinde
        public int Target;
        public int Remaining;
        public bool IsColor => Kind == SwGoalKind.Color;
        /// <summary>Modüler W01 depo hedefinde depo sırası (Kind == Tank).</summary>
        public int Index;
        public SwGoal Copy() => new SwGoal { Kind = Kind, Color = Color, Target = Target, Remaining = Remaining, Index = Index };
    }

    /// <summary>Bölüm verisi (09_TECH Level alanlarının A3 alt kümesi). Engel canları bölüm verisinden (D2).</summary>
    public sealed class SwLevel
    {
        public int Id;
        public int Version = 1;
        public string Title = "";
        public int Cols, Rows;
        public string Colors = "RWBT";
        public int Moves;
        public List<SwGoal> Goals = new List<SwGoal>();
        public SwSpecialSet Specials;
        public int[] Stars = { 0, 0, 0 };
        public int Seed;
        /// <summary>D2 ilk tanıtım değerleri varsayılan; "hp=" anahtarı değiştirir.</summary>
        public int HpWood = 1, HpSteel = 2, HpIce = 1, HpIceCrate = 2, HpCage = 3, HpChest = 2;
        /// <summary>A6: zincir örtüsü, varil ve enerji hücresi şarj sayısı.</summary>
        public int HpChain = 1, HpBarrel = 1, HpEnergy = 3;
        /// <summary>A7 dişli (D6): komşu eşleşmede dalga başına 90° döner; bu kadar dönüşte bağlı kapı/vana açılır.</summary>
        public int HpGear = 4;
        /// <summary>Level Art W02/W03: çark/göstergeden geçmesi gereken su birimi; dolunca kanal geçitleri ('x') açılır.</summary>
        public int HpWheel = 8;
        /// <summary>Level Art E01: tüm enerji hücreleri dolunca açılan kapı/vana numarası (0 = yok).</summary>
        public byte EnergyOpens;
        /// <summary>Level Art K3: kaynak başına kapasite (okuma sırasıyla; hazneler farklı boyda). Boş = malzeme kapasitesi.</summary>
        public List<int> SourceCaps = new List<int>();
        /// <summary>A6: anahtar çıkışları (anahtar bu hücrelere ulaşınca tüketilir, aynı numaralı kapı açılır).</summary>
        public List<SwPos> Exits = new List<SwPos>();
        /// <summary>A6: enerji hücrelerinin hedef renkleri, okuma sırasıyla ('.' ya da eksik = her renk).</summary>
        public string EnergyColors = "";
        /// <summary>A6 konveyör katmanı (yalnız 1. aşama): '.' yok, &lt; &gt; ^ v yön. Hücreler kapalı döngü(ler) oluşturmalı.</summary>
        public string[] Conveyor;
        /// <summary>
        /// Satır 0 üstte. '.' tohumlu rastgele taş; R W B P T sabit taş; i buzlu rastgele taş; k ahşap, s çelik, c buzlu kasa,
        /// j hazine, g kafes (2×2 blok); hazır özel (rengi tohumlu): &gt; yatay roket, ^ dikey roket, * bomba, @ prizma, % avcı,
        /// ! yıldırım, &amp; girdap. A6: z zincirli rastgele taş, v varil, d/D kapı 1/2, y/Y anahtar 1/2, n enerji hücresi. A7: q/Q dişli 1/2, m/M vana 1/2 (kanal üstünde akışı keser; aynı numaralı dişli açar).
        /// </summary>
        public string[] Grid;

        // ---- A4 fizik (04_PHYSICS) ----
        /// <summary>Zemin kanal katmanı (yalnız 1. aşama): '.' yok, '=' kanal, w/s/l su/kum/lav kaynağı, o çıkış; Level Art: h çark/gösterge (geçen suyu sayar), x geçit (çark dolunca açılır). Null = fizik yok.</summary>
        public string[] Env;
        /// <summary>Kaynak başına kapasite (birim): cap=water:16,sand:12,lava:4.</summary>
        public int CapWater = 16, CapSand = 12, CapLava = 4;
        /// <summary>Kaynak başına hamle debisi (birim/hamle): rate=water:2,sand:2,lava:2.</summary>
        public int RateWater = 2, RateSand = 2, RateLava = 2;
        /// <summary>Tek yön portal çiftleri (yalnız 1. aşama); döngü yasak.</summary>
        public List<(SwPos Entry, SwPos Exit)> Portals = new List<(SwPos, SwPos)>();
        /// <summary>Çok aşamalı görev: 2. ve sonraki aşamalar (hedef + ızgara). Kalan hamle korunur.</summary>
        public List<SwPhase> Phases = new List<SwPhase>();

        // ---- Level Art (2026-12-12): maskeli tahta ----
        /// <summary>
        /// Tahta maskesi (satır 0 üst): '#' oynanabilir, '.' boşluk. Boşlukta taş, karo, dolum ve çarpışma yoktur; yer çekimi
        /// boşluğu geçmez (her bölme kendi tepesinden dolar). Null = tam dikdörtgen (mevcut bölümler).
        /// </summary>
        public string[] Mask;
        /// <summary>Görsel tema (arka plan ve çerçeve seti): forest, cosmic, waterfall, temple, ice, lava, desert. Boş = forest.</summary>
        public string Theme = "";

        // ---- Modüler paket W01 (2026-12-12, 01e MECHANICS) ----
        /// <summary>Tahta dışı depolar: kapı (çelik) kırılınca vana açılır; açıkken kendi sütun aralığında kırılan her normal taş PerStone birim tahliye eder.</summary>
        public List<SwTank> Tanks = new List<SwTank>();

        // ---- Kenar borusu (kullanıcı 2026-12-13): su taşların altından değil, tahtanın dışında kenar boyunca ----
        /// <summary>Tahta dışı boru: kaynaktan tahliyeye kenar boyunca; vanalar sırayla açılır. Null = boru yok.</summary>
        public SwPipe Pipe;
    }

    /// <summary>
    /// Kenar borusu. Yerler kenar+sıra: T sütun (üst), R satır (sağ), B sütun (alt), L satır (sol). Boru kaynaktan saat yönünde
    /// (Ccw: tersine) tahtanın çevresinden tahliyeye gider. Vananın tetik hücreleri: kenardaki komşu hücre ve kenar boyunca iki yanı;
    /// orada kırılan taş ya da darbe alan engel vanaya dalga başına bir vuruş verir. Su ilk kapalı vanada bekler; hepsi açılınca her
    /// hamle RateWater birim su hedefine sayılır.
    /// </summary>
    public sealed class SwPipe
    {
        public char SrcSide = 'T', OutSide = 'B';
        public int SrcIdx, OutIdx;
        public bool Ccw;
        public List<SwTap> Taps = new List<SwTap>();
    }

    public sealed class SwTap
    {
        public char Side;
        public int Idx;
        public int Hp = 1;
    }

    /// <summary>Bir hamlenin boru adımı: vana canları önce/sonra, su cephesi (ilk kapalı vana sırası), toplanan su.</summary>
    public sealed class SwPipeStep
    {
        public int[] HpBefore, HpAfter;
        public int FrontBefore, FrontAfter;
        public int Units;
        public int Goal = -1;
        public int[] GoalsAfter;
    }

    public sealed class SwTank
    {
        public int ColMin, ColMax, Capacity = 100, Target = 80, PerStone = 5;
        /// <summary>Vanayı kilitleyen kapı hücresi (çelik kasa); engel kalkınca vana açılır.</summary>
        public SwPos Gate;
        /// <summary>Görsel: tahliye çıkışının sütunu (tahtanın altında; 01e W01_Drain). -1 = depo merkezi.</summary>
        public int DrainCol = -1;
    }

    /// <summary>Bir hamlenin depo adımı (görsel: tahliye animasyonu bu değerlerle).</summary>
    public sealed class SwTankStep
    {
        public int[] Before, After;
        public bool[] Opened;
    }

    public sealed class SwPhase
    {
        public List<SwGoal> Goals = new List<SwGoal>();
        public string[] Grid;
        /// <summary>Bu aşamanın tahta maskesi (görev tamamlandıkça açılan alan); null = önceki maske sürer.</summary>
        public string[] Mask;
    }

    /// <summary>Taşınabilir deterministik RNG (xorshift64*). Yalnız model kullanır; görsel efekt ayrı (09_TECH).</summary>
    public sealed class SwRng
    {
        private ulong _s;
        public SwRng(int seed) { _s = ((ulong)(uint)seed + 1UL) * 0x9E3779B97F4A7C15UL ^ 0xD1B54A32D192ED03UL; if (_s == 0) _s = 1; Next(); }
        private SwRng(ulong s) { _s = s; }
        public SwRng Clone() => new SwRng(_s);
        public uint Next()
        {
            _s ^= _s >> 12; _s ^= _s << 25; _s ^= _s >> 27;
            return (uint)((_s * 0x2545F4914F6CDD1DUL) >> 32);
        }
        public int Next(int n) => n <= 1 ? 0 : (int)(Next() % (uint)n);
    }

    // ---- sunum olayları: mantık animasyon beklemeden üretir, sunum sırayı korur (06_ANIMATION) ----------------------

    public sealed class SwClear
    {
        public SwPos P;
        public char Color;
        public SwSpecial Special;
        public int Goal = -1;       // düşülen hedef dizini; -1 hedef değil
        public int Fire = -1;       // silen özel ateşin dizini; -1 = eşleşme
        public int Delay;           // ateş merkezine uzaklık (hücre): sıralı darbe
        public bool BecomesSpecial; // özel taşın doğduğu hücre (eski taş hedefe sayılır, hücre silinmez)
        public bool Source;         // ateşlenen özel taşın kendisi (birleşimde iki kaynak)
    }

    public sealed class SwHit
    {
        public SwPos P;             // kafeste grubun sol-üst hücresi
        public SwGoalKind What;     // Wood, Steel, Ice/Chain (örtü), IceCrate, Cage, Chest, Barrel, Door (açılış), Energy (şarj)
        public int HpAfter;
        public int Goal = -1;
        public int Fire = -1;
        public int Delay;
    }

    /// <summary>Girdap çekiminde bir taşın bir hücre kayması.</summary>
    public readonly struct SwMove { public readonly SwPos From, To; public SwMove(SwPos f, SwPos t) { From = f; To = t; } }

    public sealed class SwFire
    {
        public SwPos P;
        public SwSpecial Kind;
        public SwSpecial Kind2;     // birleşimde ikinci özel (Kind ≤ Kind2); tek özel ateşte None
        public char Color;
        public char TargetColor;    // prizma / prizma birleşimi
        public int Parent = -1;     // bu ateşi tetikleyen ateş (-1: oyuncu ya da eşleşme)
        public int ParentDelay;     // ebeveyn merkezinden uzaklık (hücre)
        public List<SwPos> Area = new List<SwPos>();
        /// <summary>K5 (2026-12-12): tek roket kırılmaz bariyerde durursa bariyerin satır/sütun indeksi (Lo: sol/üst, Hi: sağ/alt; -1 durmadı).</summary>
        public int StopLo = -1, StopHi = -1;
        /// <summary>Avcı, yıldırım ve birleşimlerin seçtiği hedefler (uçuş/şimşek görseli için).</summary>
        public List<SwPos> Targets = new List<SwPos>();
        /// <summary>Prizma birleşiminde özel taşa dönüşen hücreler.</summary>
        public List<SwPos> Converted = new List<SwPos>();
        /// <summary>Girdap çekimi: darbeden önce uygulanır.</summary>
        public List<SwMove> Pulls = new List<SwMove>();
        public bool IsCombo => Kind2 != SwSpecial.None;
        /// <summary>A6: varil patlaması (3×3, Kind = Bomb görünümü); özel taş değildir.</summary>
        public bool Barrel;
    }

    public sealed class SwBorn
    {
        public SwPos P;
        public SwSpecial Kind;
        public char Color;
    }

    public sealed class SwFall
    {
        public int C, FromR, ToR;   // FromR < 0: bölme tepesinin üstünden yeni taş
        public int FromC;           // başlangıç sütunu (portalla farklı olabilir)
        public bool Teleport;       // portal: (FromR,FromC) → giriş (EntryR,EntryC), çıkış (ExitR,C) → ToR
        public int EntryR, EntryC, ExitR;
        public char Color;
        public SwSpecial Special;
        public bool Spawned;
    }

    public sealed class SwWave
    {
        public readonly List<SwFire> Fires = new List<SwFire>();
        public readonly List<SwClear> Clears = new List<SwClear>();
        public readonly List<SwHit> Hits = new List<SwHit>();
        public readonly List<SwBorn> Born = new List<SwBorn>();
        public readonly List<SwFall> Falls = new List<SwFall>();
        public int ScoreAfter;
        public int[] GoalsAfter;
    }

    /// <summary>D4 güçlendiricileri (alt sıra sırası).</summary>
    public enum SwBooster { None = -1, Hammer = 0, Bomb = 1, Prism = 2, Swap = 3 }

    public sealed class SwTurn
    {
        public bool Valid;
        /// <summary>Güçlendirici turu (hamle harcamaz); None: oyuncu hamlesi.</summary>
        public SwBooster Booster = SwBooster.None;
        public bool IsTap;
        public SwPos A, B;
        public readonly List<SwWave> Waves = new List<SwWave>();
        /// <summary>Tur sonunda enerji/şarjla oluşan yıldırım ve girdap (D3).</summary>
        public readonly List<SwBorn> Created = new List<SwBorn>();
        /// <summary>Kararlı tahtada hamle kalmadı; taşlar karıştırıldı (hamle tüketmez). Karıştırma sonrası tahta.</summary>
        public bool Shuffled;
        public SwCell[,] AfterShuffle;
        /// <summary>50 dalga güvenlik sınırı aşıldı; güvenli kararlı yeniden kurulum yapıldı (hata kaydı).</summary>
        public bool SafetyRebuild;
        /// <summary>Çevre adımı (su/kum/lav); fizik yoksa null.</summary>
        public SwEnvStep Env;
        /// <summary>Modüler W01 depo adımı; depo yoksa null.</summary>
        public SwTankStep Tank;
        /// <summary>Kenar borusu adımı; boru yoksa null.</summary>
        public SwPipeStep Pipe;
        /// <summary>Aşama bitti, yeni tahta ve hedefler yüklendi (giriş kilitli geçiş).</summary>
        public bool PhaseChanged;
        /// <summary>Aşama geçişinde tahta maskesi değişti (görev tamamlandıkça açılan alan).</summary>
        public bool MaskChanged;
        /// <summary>A6 konveyör adımı: Waves[ConveyorAt..] adımdan sonraki dalgalar; -1 = konveyör yok.</summary>
        public int ConveyorAt = -1;
        public readonly List<SwMove> Conveyor = new List<SwMove>();
        public SwResult Result;
        public int MovesLeft;
        public int Score;
    }

    /// <summary>Bir hamlenin çevre adımı: önce/sonra hacimler, çıkışa ulaşan birimler, oluşan kaya.</summary>
    public sealed class SwEnvStep
    {
        public int[,] Before, After;
        public char[,] MatBefore, MatAfter;   // 'w' su, 's' kum, 'l' lav, '\0' boş
        public bool[,] RockAfter;
        public int[] SourceLeft;
        public readonly List<(SwPos Outlet, char Mat, int Units, int Goal)> Collected = new List<(SwPos, char, int, int)>();
        public int SubSteps;
        /// <summary>Level Art W02/W03: bu adım sonunda çarktan geçen toplam (-1 değişmedi) ve geçitlerin açıldığı adım.</summary>
        public int WheelAfter = -1;
        public bool GatesOpened;
        public int[] GoalsAfter;
    }
}
