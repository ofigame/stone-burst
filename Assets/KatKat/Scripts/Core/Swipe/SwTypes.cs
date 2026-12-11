using System;
using System.Collections.Generic;

namespace KatKat.Core.Swipe
{
    /// <summary>Master V2 özel güçleri (02_SPECIALS). A2'de roket, bomba ve temel prizma; avcı, yıldırım, girdap A3.</summary>
    public enum SwSpecial : byte { None, RocketH, RocketV, Bomb, Prism }

    /// <summary>Sabit engeller (03_OBSTACLES). A2'de yalnız ahşap kasa.</summary>
    public enum SwObstacle : byte { None, Wood }

    public enum SwResult { Playing, Win, Lose }

    /// <summary>Bölümde açık özel güçler (D3): tanıtılmamış şekil normal eşleşme olarak kırılır.</summary>
    [Flags]
    public enum SwSpecialSet { None = 0, Rocket = 1, Bomb = 2, Prism = 4 }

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
        public override string ToString() => $"({R},{C})";
    }

    /// <summary>Bir hücre: ya taş (renk + isteğe bağlı özel) ya sabit engel ya boş.</summary>
    public struct SwCell
    {
        public char Color;          // '\0' = taş yok
        public SwSpecial Special;
        public SwObstacle Obstacle;
        public int Hp;
        public int Id;              // kararlı varlık kimliği (özel kuyruğu tek çalışır)

        public bool HasStone => Obstacle == SwObstacle.None && Color != '\0';
        public bool IsEmpty => Obstacle == SwObstacle.None && Color == '\0';
        public bool IsSpecial => HasStone && Special != SwSpecial.None;
    }

    public sealed class SwGoal
    {
        public char Color;                  // renk hedefi; engel hedefinde '\0'
        public SwObstacle Obstacle;         // engel hedefi
        public int Target;
        public int Remaining;
        public bool IsColor => Obstacle == SwObstacle.None;
        public SwGoal Copy() => new SwGoal { Color = Color, Obstacle = Obstacle, Target = Target, Remaining = Remaining };
    }

    /// <summary>Bölüm verisi (09_TECH Level alanlarının A2 alt kümesi).</summary>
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
        /// <summary>Satır 0 üstte. '.' tohumlu rastgele taş; R W B P T sabit taş; k ahşap kasa (1 can), K ahşap kasa (2 can).</summary>
        public string[] Grid;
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
    }

    public sealed class SwHit
    {
        public SwPos P;
        public SwObstacle Obstacle;
        public int HpAfter;
        public int Goal = -1;
        public int Fire = -1;
        public int Delay;
    }

    public sealed class SwFire
    {
        public SwPos P;
        public SwSpecial Kind;
        public char Color;
        public char TargetColor;    // prizma
        public int Parent = -1;     // bu ateşi tetikleyen ateş (-1: oyuncu ya da eşleşme)
        public int ParentDelay;     // ebeveyn merkezinden uzaklık (hücre)
        public List<SwPos> Area = new List<SwPos>();
    }

    public sealed class SwBorn
    {
        public SwPos P;
        public SwSpecial Kind;
        public char Color;
    }

    public sealed class SwFall
    {
        public int C, FromR, ToR;   // FromR < 0: tahtanın üstünden yeni taş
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

    public sealed class SwTurn
    {
        public bool Valid;
        public bool IsTap;
        public SwPos A, B;
        public readonly List<SwWave> Waves = new List<SwWave>();
        /// <summary>Kararlı tahtada hamle kalmadı; taşlar karıştırıldı (hamle tüketmez). Karıştırma sonrası tahta.</summary>
        public bool Shuffled;
        public SwCell[,] AfterShuffle;
        /// <summary>50 dalga güvenlik sınırı aşıldı; güvenli kararlı yeniden kurulum yapıldı (hata kaydı).</summary>
        public bool SafetyRebuild;
        public SwResult Result;
        public int MovesLeft;
        public int Score;
    }
}
