using System.Collections.Generic;

namespace KatKat.Core
{
    /// <summary>Bir bölümün bütün mantıksal durumu. Sunum, kayıt ve zaman bilgisi içermez.</summary>
    public sealed class LevelState
    {
        public BoardState Board;
        public int MovesLeft;
        public readonly List<GoalState> Goals = new List<GoalState>();
        public bool RollEnabled;
        public bool RollSlotFull;
        /// <summary>v5 §2: büyük gruplar özel taş (rulo roketi, gökkuşağı) doğurur.</summary>
        public bool SpecialsEnabled;
        /// <summary>2026-12-05 su bölümü (kullanıcı: "roketlerden dikey roket olmasın yatay roket ve prizma olsun"): roket hep yatay.</summary>
        public bool RowRocketsOnly;
        public bool MatchTopLines;
        /// <summary>2026-12-04 blok indirme testi (TrialType "drop3d"): hamleden sonra taşlar aşağı oturur, hamlesizlik kaybettirmez.</summary>
        public bool DropMode;
        /// <summary>2026-12-05 kar bölümü (kullanıcı: "roket ve prizmada buzu çözsün"): özel taş buzlu taşı da kırar; etki alanındaki hücreler
        /// DropSpecialArea'ya yazılır (oyun oradaki kar ve buzu çözer, sonra listeyi boşaltır).</summary>
        public bool DropSpecialMeltsIce;
        /// <summary>2026-12-06 blok indirme kaydırma: yalnız yatay/dikey 3+ sıra ve 2x2 kare patlar (<see cref="LineMatch"/>).</summary>
        public bool DropLineMatch;
        /// <summary>2026-12-13 Drop, Match &amp; Move prototipi (Test 20–22): ChatGPT özel taş kuralları (4'lü dikey sıra dikey roket).</summary>
        public bool DmmRules;
        /// <summary>2026-12-08 kayan tahta: görünen ilk satır (0: hepsi görünür). Roket ve prizma yalnız görünen satırlara işler.</summary>
        public int DropViewTop;
        public readonly System.Collections.Generic.List<int> DropSpecialArea = new System.Collections.Generic.List<int>();
        /// <summary>
        /// 2026-12-04 blok indirme iki aşama (kullanıcı: "Bloklar tamamen inene kadar patlatma olmayacak ... bir sıra en üste varırsa
        /// diğer boşluklar rasgele dolacak hızlıca. Ardından hamle sayısı sınırlı olacak. oyuncu grupları patlatmaya başlayacak"):
        /// true = tahta doldu, patlatma aşaması (dokunuş hamle harcar). DropTotal: patlatma başındaki taş sayısı (yüzde ve yıldız).
        /// </summary>
        public bool DropFilled;
        public int DropTotal;
        /// <summary>2026-12-10 akvaryum: kazanılan bölümün yıldızı bitişteki su seviyesinden (0: blok indirmedeki gibi 3).</summary>
        public int DropStarsOverride;
        public bool CrystalDig;
        /// <summary>v5 §5: toplam puan (bitiş kutlaması dahil).</summary>
        public int Score;
        /// <summary>2 ve 3 yıldız puan eşikleri; yoksa null (kazanmak 3 yıldız).</summary>
        public int[] StarThresholds;
        /// <summary>M12: kalan boya damlası (bölüm başında verilir; biriktirme yok).</summary>
        public int PaintLeft;
        /// <summary>
        /// v6 özel taş tepsisi (kullanıcı: "taşların üzerinde olmasın, oyuncu istediği zaman kullansın"): büyük
        /// gruplarda doğan roket/Altın Rulo buraya girer; <see cref="CommandType.UseSpecial"/> ile hamle harcamadan
        /// seçilen hücrede ateşlenir. En çok <see cref="TrayCapacity"/>.
        /// </summary>
        public readonly List<SpecialKind> Tray = new List<SpecialKind>();
        public const int TrayCapacity = 4;
        /// <summary>Bu bölümde tepsiye giren en çok özel taş (≤ <see cref="TrayCapacity"/>). 2026-12-05 blok indirme (kullanıcı: "roket ve
        /// prizma alanı 4 değil 2 tane olsun"): 2.</summary>
        public int TrayLimit = TrayCapacity;
        public GameStatus Status;
        /// <summary>v12 deneme: bir kristal yığından katman soyuldu (bölüm kaybedilir).</summary>
        public bool ProtectedBroken;
        /// <summary>vr1 P3 aşamalı hedef: etkin aşama (0 tabanlı). Etkin aşamanın hedefleri tamamlanınca dalga sonunda bir
        /// sonrakine geçilir; dalganın fazlası aktarılmaz.</summary>
        public int ActiveStage;
        // vr1 P3 zincir mührü (SealWave/SealGate/SealOpen) v14'te kaldırıldı (kullanıcı 2026-11-16: zincir tamamen kaldırılsın).
        /// <summary>Konsept pilotu: hamle başı ilerleyen tehdit (yoksa null; ana katalogda hep null).</summary>
        public HazardState Hazard;
        /// <summary>2026-11-23 kova kipi (yoksa null): soyulan taşlar renk hedefine değil etkin kovaya gider; hedef teslimle ilerler.</summary>
        public BucketRun Bucket;
        /// <summary>2026-11-24 yukarıdan dolma (yoksa null): boşalan hücrelere üstten kayma ve sınırlı yeni yığın.</summary>
        public RefillRun Refill;
        /// <summary>
        /// 2026-11-26 su kovası (kullanıcı: "kova doldukça gönder diyelim … kovayı en az 3 kez gönderebileceğimiz şekilde olmalı"):
        /// kova kapasitesi (0 → kovasız: su doğrudan görevi ilerletir) ve kovadaki su. Akan su kovaya girer, kova doluysa fazlası taşar;
        /// gönderilince kovadaki su görevi ilerletir, kova boşalır.
        /// </summary>
        public int WaterCap, WaterHave;

        /// <summary>Aşama sayısı (hedeflerin en büyük aşaması + 1).</summary>
        public int StageCount { get { int m = 0; foreach (var g in Goals) if (g.Stage > m) m = g.Stage; return m + 1; } }

        public bool IsTerminal => Status != GameStatus.Idle;
        public bool AllGoalsComplete
        {
            get
            {
                foreach (var g in Goals) if (!g.IsComplete) return false;
                return true;
            }
        }

        public int Stars => DropMode && DropTotal > 0
            // 2026-12-07 (kullanıcı: "başarılı bir şekilde bitiriyorsam mantıken tam yıldız almalıyım"): kazanılan blok indirme bölümü
            // temizlenen orandan bağımsız 3 yıldız.
            ? (Status == GameStatus.Won ? (DropStarsOverride > 0 ? DropStarsOverride : 3) : 0)
            : Scoring.Stars(Status == GameStatus.Won, Score, StarThresholds);

        public LevelState Clone()
        {
            var s = new LevelState
            {
                Board = Board.Clone(),
                MovesLeft = MovesLeft,
                RollEnabled = RollEnabled,
                RollSlotFull = RollSlotFull,
                SpecialsEnabled = SpecialsEnabled,
                RowRocketsOnly = RowRocketsOnly,
                DropSpecialMeltsIce = DropSpecialMeltsIce,
                DropLineMatch = DropLineMatch, DmmRules = DmmRules, DropViewTop = DropViewTop,
                TrayLimit = TrayLimit,
                MatchTopLines = MatchTopLines,
                DropMode = DropMode,
                DropFilled = DropFilled,
                DropTotal = DropTotal,
                DropStarsOverride = DropStarsOverride,
                CrystalDig = CrystalDig,
                Score = Score,
                StarThresholds = StarThresholds,
                PaintLeft = PaintLeft,
                Status = Status,
                ProtectedBroken = ProtectedBroken,
                ActiveStage = ActiveStage,
                Hazard = Hazard?.Clone(),
                Bucket = Bucket?.Clone(),
                Refill = Refill?.Clone(),
                WaterCap = WaterCap,
                WaterHave = WaterHave,
            };
            foreach (var g in Goals) s.Goals.Add(g.Clone());
            s.Tray.AddRange(Tray);
            return s;
        }

        public bool ContentEquals(LevelState o)
        {
            if (MovesLeft != o.MovesLeft || RollEnabled != o.RollEnabled || RollSlotFull != o.RollSlotFull || Status != o.Status
                || CrystalDig != o.CrystalDig || MatchTopLines != o.MatchTopLines || DropMode != o.DropMode || DropFilled != o.DropFilled || DropTotal != o.DropTotal || SpecialsEnabled != o.SpecialsEnabled || Score != o.Score || PaintLeft != o.PaintLeft || ProtectedBroken != o.ProtectedBroken
                || ActiveStage != o.ActiveStage || WaterCap != o.WaterCap || WaterHave != o.WaterHave) return false;
            if ((Hazard == null) != (o.Hazard == null) || (Hazard != null && !Hazard.ContentEquals(o.Hazard))) return false;
            if ((Bucket == null) != (o.Bucket == null) || (Bucket != null && !Bucket.ContentEquals(o.Bucket))) return false;
            if ((Refill == null) != (o.Refill == null) || (Refill != null && !Refill.ContentEquals(o.Refill))) return false;
            if (!Board.ContentEquals(o.Board) || Goals.Count != o.Goals.Count || Tray.Count != o.Tray.Count) return false;
            for (int i = 0; i < Tray.Count; i++) if (Tray[i] != o.Tray[i]) return false;
            for (int i = 0; i < Goals.Count; i++) if (!Goals[i].ContentEquals(o.Goals[i])) return false;
            return true;
        }
    }
}
