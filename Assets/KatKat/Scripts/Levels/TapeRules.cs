using System;
using System.Collections.Generic;

namespace KatKat.Levels
{
    /// <summary>
    /// 2026-12-22 "Bant Kurtarma" prototipi (ChatGPT "bant çöz" sohbeti, Tasarım Belgesi V0.1; ChatGPT tasarımcı/analist, Claude yazılımcı).
    /// 6×8 ızgara, sol alt köken. Bant: (x,y)'den dir yönünde len hücre; büyük layer üstte. Bir bant ancak bütün hücrelerinde en üstteyse
    /// sarılır. Sarılınca ok yönündeki hemen sonraki hücrenin en üst bandı aynı renkte, aktif ve serbestse kendiliğinden sarılır (zincir,
    /// tek hamle; dallanmaz, boş hücre/çapraz yok). Penguen tek hücre, üzerinde bant kalmayınca kurtulur. Bütün penguenler kurtulunca kazanılır;
    /// hamle sınırı (L06+) bitince ve penguen kaldıysa kaybedilir. Geri alma sınırsız; ipucu BFS ile en kısa çözümün ilk bandı.
    /// </summary>
    public readonly struct TCell : IEquatable<TCell>
    {
        public readonly int x, y;
        public TCell(int x, int y) { this.x = x; this.y = y; }
        public static readonly TCell Up = new TCell(0, 1), Down = new TCell(0, -1), Left = new TCell(-1, 0), Right = new TCell(1, 0);
        public static TCell operator +(TCell a, TCell b) => new TCell(a.x + b.x, a.y + b.y);
        public static TCell operator -(TCell a, TCell b) => new TCell(a.x - b.x, a.y - b.y);
        public static TCell operator *(TCell a, int k) => new TCell(a.x * k, a.y * k);
        public static bool operator ==(TCell a, TCell b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(TCell a, TCell b) => !(a == b);
        public bool Equals(TCell o) => this == o;
        public override bool Equals(object o) => o is TCell c && this == c;
        public override int GetHashCode() => x * 397 ^ y;
        public override string ToString() => $"({x},{y})";
    }

    public sealed class TapeDef
    {
        public string Id;
        public string Color;
        public int X, Y, Len, Layer;
        public TCell Dir;
        public string DirName;
        /// <summary>Paket 2 çift katlı bandın alt katı: üstündeki bantla aynı hücreler, katmanı bir alt (Şartname V1.0 A2).</summary>
        public bool Under;
        /// <summary>Paket 3 buz tutmuş bant: başlangıç aşaması 0–3 (Şartname V1.0 A3).</summary>
        public int Ice;
        /// <summary>Paket 4 delikli bant: aynı kimliği taşıyan iki parça, delik çizgisinden dışa bakar; her biri ayrı hamle.</summary>
        public string Split;
        /// <summary>Paket 5 çift yönlü bant: iki ucu da ok; oyuncu sürüklemenin ilk 12 px'iyle yönü seçer.</summary>
        public bool Bidir;
        /// <summary>Paket 8 içe kıvrılmış bant: elle soyulamaz; aynı renk zincir ulaşınca kıvrım açılır ve soyulur.</summary>
        public bool Folded;
        /// <summary>Paket 6 yapışkan kenar: hedef bandın kimliği; hedef aktifken bu bant elle de zincirle de sökülmez.</summary>
        public string Glue;
        /// <summary>Paket 7 renk geçişli bant: çıkış rengi (zincir bununla devam eder); giriş rengi Color. null = tek renk.</summary>
        public string Color2;
        public string OutColor => Color2 ?? Color;
        public TCell Start => new TCell(X, Y);
        public TCell Cell(int i) => Start + Dir * i;
        public TCell End => Cell(Len - 1);
        public TCell Next => Start + Dir * Len;
    }

    /// <summary>
    /// 2026-12-23 Tasarım V3.1 M01 kilit–anahtar (yapımcı onayı: "chatgpt yazmış onaylıyorum al ve başla"). Kilit bir banda bağlıdır;
    /// anahtar hücresini örten son bant kalkınca (elle ya da zincirle) anahtar kurtulur ve kilit hamlesiz açılır. Kilitli bant elle
    /// sürüklenemez, zincir orada durur. Durum ayrıca saklanmaz: açık ⇔ anahtar hücresinde aktif bant yok.
    /// </summary>
    public sealed class TapeLock
    {
        public string Id, Style = "gold";
        public int Tape = -1;
        public TCell At, Key;
    }

    /// <summary>
    /// V3.1 M02 fermuar: bitişik iki paralel eşit bandı bağlar; kapalıyken ikisi de soyulamaz. Yol iki bandın hücre çiftleri; her çiftte
    /// iki hücrenin de en üstü kendi bandıysa parça açıktır. Açmak 1 hamle, bantları sökmez. Zincir fermuarı açmaz.
    /// </summary>
    public sealed class TapeZipper
    {
        public string Id, DirName = "right";
        public int A = -1, B = -1;
        public TCell Dir = TCell.Right;
    }

    /// <summary>
    /// V3.1 M03 iplik makarası: iplik kendi katmanındaki bantların önünde, üst katmanların altında. Sarım, erişilebilen dikişleri sırayla
    /// açar (ilk kapalı hücrede durur); en az bir dikiş açılırsa 1 hamle. Dikişi açılmamış bant soyulamaz. İlerleme kalıcıdır (0–4).
    /// </summary>
    public sealed class TapeSpool
    {
        public string Id;
        public int Layer = 1;
        public TCell Dock;
        public List<TCell> Path = new List<TCell>();
        public List<int> StitchAt = new List<int>(), StitchTape = new List<int>();
    }

    public sealed class TapeLevel
    {
        public int Id;
        public int Cols = 6, Rows = 8;
        /// <summary>-1 = sınırsız.</summary>
        public int Moves = -1;
        public List<TCell> Animals = new List<TCell>();
        /// <summary>Canlı türü (penguin, seal, otter, turtle); V0.2 çeşitlilik planı.</summary>
        public List<string> Kinds = new List<string>();
        public List<TapeDef> Tapes = new List<TapeDef>();
        public List<string> Solution = new List<string>();
        public bool Limited => Moves > 0;
        /// <summary>V3.2 G "Donmadan Kurtar": süre var, hamle sınırı yok (mode:"freeze", timeLimit sn). Donma görseldir, kurallar aynı.</summary>
        public string Mode;
        public float TimeLimit;
        public bool Freeze => Mode == "freeze" && TimeLimit > 0f;
        /// <summary>V3.2 F Tam Temizlik (mode:"clear"): canlılar kurtarılır ve bütün bantlar sökülür.</summary>
        public bool Clear => Mode == "clear";
        /// <summary>2026-12-23 Şartname V1.0 B3 tahta şekli: false = su (bant ve canlı yok). null = dolu tahta.</summary>
        public bool[] Mask;
        /// <summary>Şekil harfi (D, K, B, T, O, G, C, A) ve bölüm başı öğretici metni (yoksa null).</summary>
        public string Shape, Tip;
        /// <summary>V3.1 M01 kilitler (en çok iki: altın, gümüş).</summary>
        public List<TapeLock> Locks = new List<TapeLock>();
        public List<TapeZipper> Zippers = new List<TapeZipper>();
        public List<TapeSpool> Spools = new List<TapeSpool>();
        /// <summary>A3.1 taşlar (stones_tr.md): canlılı ya da bağımsız; kurtarma/hedef için HP 0 olmalı.</summary>
        public List<TapeStone> Stones = new List<TapeStone>();
        public bool CellOn(TCell c) => c.x >= 0 && c.y >= 0 && c.x < Cols && c.y < Rows && (Mask == null || Mask[c.y * Cols + c.x]);
    }

    public sealed class TapeStone
    {
        public string Id, Kind = "aqua";
        public TCell Cell;
        /// <summary>lv.Animals indeksi; −1 bağımsız taş.</summary>
        public int Animal = -1;
        public bool Required = true;
        public int Hp => Kind switch { "emerald" => 2, "sapphire" => 3, "pink" => 4, _ => 1 };
    }

    public sealed class TapeState
    {
        public bool[] Active;
        public bool[] Rescued;
        public int Used;
        /// <summary>Bant başına kalan buz (0 = çözülmüş).</summary>
        public int[] Ice;
        /// <summary>V3.1: açık fermuarlar ve makara ilerlemeleri (açılan dikiş sayısı).</summary>
        public bool[] Zip = new bool[0];
        public int[] Spool = new int[0];
        /// <summary>R3 Makas: bu bölümde kullanılan makas sayısı (geri alma stoku bununla iade eder).</summary>
        public int Cuts;
        /// <summary>A3.1: elektrik mavisi özel bantlar (combo ödülü; oksuz, iki yöne soyulur, komşularını söker).</summary>
        public bool[] Special = new bool[0];
        /// <summary>2026-12-31 P10: özel banttan hangileri altın Çapraz Bant (4'lü zincir ödülü; false = elektrik).</summary>
        public bool[] Cross = new bool[0];
        /// <summary>A3.1 araçlar: ısı tabancası kullanımı ve ekstra (+3 hamle) ile eklenen hamle hakkı (denemede bir kez).</summary>
        public int Heats, ExtraMoves;
        /// <summary>2026-12-28: hamle bitince ödüllü reklamla eklenen hamle (denemede bir kez, +5).</summary>
        public int AdMoves;
        /// <summary>2027-01-01: 3. kayıptan sonraki denemenin başında verilen hediye hamle (+2).</summary>
        public int GiftMoves;
        /// <summary>A3.1 taş kalan HP (lv.Stones sırasıyla).</summary>
        public int[] StoneHp = new int[0];
        public TapeState Clone() => new TapeState { Active = (bool[])Active.Clone(), Rescued = (bool[])Rescued.Clone(), Used = Used, Ice = (int[])Ice.Clone(), Zip = (bool[])Zip.Clone(), Spool = (int[])Spool.Clone(), Cuts = Cuts, Special = (bool[])Special.Clone(), Cross = (bool[])Cross.Clone(), Heats = Heats, ExtraMoves = ExtraMoves, AdMoves = AdMoves, GiftMoves = GiftMoves, StoneHp = (int[])StoneHp.Clone() };
        public bool IsSpecial(int t) => Special != null && t >= 0 && t < Special.Length && Special[t];
        public bool IsCross(int t) => IsSpecial(t) && t < Cross.Length && Cross[t];
    }

    /// <summary>Bir dokunuşun sonucu: sarılan bantlar sırayla (ilki manuel, gerisi zincir) ve her adımda kurtulan penguenler.</summary>
    public sealed class TapeTurn
    {
        public readonly List<int> Peeled = new List<int>();
        public readonly List<List<int>> Rescued = new List<List<int>>();
        public bool Won, Lost;
        /// <summary>Her söküm adımında buzu azalan bantlar (Peeled ile aynı sırada).</summary>
        public readonly List<List<int>> Thawed = new List<List<int>>();
        /// <summary>Çift yönlü bant ters yönde soyuldu mu (Peeled ile aynı sırada).</summary>
        public readonly List<bool> Reversed = new List<bool>();
        /// <summary>V3.1 M01: her söküm adımında açılan kilitler (lv.Locks indeksi, Peeled ile aynı sırada).</summary>
        public readonly List<List<int>> Unlocked = new List<List<int>>();
        /// <summary>A3.1: hamlede sökülen bant sayısı (combo ≥3), özel banda dönüşenler ve sığmayıp boşa giden ödül.</summary>
        public int Combo;
        public readonly List<int> Converted = new List<int>();
        public int Wasted;
        /// <summary>A3.1: özel bant patlaması (Peeled = tetiklenen özel bantlar + söktükleri), tetiklenen özeller, buzu 1 azalanlar.</summary>
        public bool Blast;
        /// <summary>P10: patlamayı başlatan bant altın Çapraz Bant.</summary>
        public bool Cross;
        /// <summary>A3.1 ısı tabancası: rulosuz erime (Peeled = eriyen bantlar).</summary>
        public bool Heat;
        public readonly List<int> Triggered = new List<int>();
        public readonly List<int> IceHit = new List<int>();
        /// <summary>P12: özel bandın etkisi (dalga ve temas hücreleri; görsel buna göre oynar).</summary>
        public BlastPlan Plan;
        /// <summary>A3.1 taş: her söküm adımında darbe alan taşlar (lv.Stones indeksi, Peeled ile aynı sırada; kırılanlar HP 0).</summary>
        public readonly List<List<int>> StoneHit = new List<List<int>>();
    }

    /// <summary>P12 özel bant etkisi: oyun, önizleme ve çözücü aynı sonucu kullanır (<see cref="TapeRules.PlanBlast"/>).</summary>
    public sealed class BlastPlan
    {
        /// <summary>Sırayla etkilenen bantlar, dalgaları (0 tabanlı), temas hücreleri; Ice: sökülmez, buzu 1 azalır.</summary>
        public readonly List<int> Tapes = new List<int>(), Wave = new List<int>();
        public readonly List<TCell> At = new List<TCell>();
        public readonly List<bool> Ice = new List<bool>();
        /// <summary>Çapraz: her taramada sağ, sol, yukarı, aşağı kolun uzunluğu (hücre).</summary>
        public readonly List<int[]> Arms = new List<int[]>();
        public int Count => Tapes.Count;
    }

    public static class TapeRules
    {
        public static TCell DirOf(string s) => s switch
        {
            "up" => TCell.Up, "down" => TCell.Down, "left" => TCell.Left, "right" => TCell.Right, _ => TCell.Up,
        };

        public static TapeState NewGame(TapeLevel lv)
        {
            var st = new TapeState { Active = new bool[lv.Tapes.Count], Rescued = new bool[lv.Animals.Count], Ice = new int[lv.Tapes.Count], Zip = new bool[lv.Zippers.Count], Spool = new int[lv.Spools.Count], Special = new bool[lv.Tapes.Count], Cross = new bool[lv.Tapes.Count], StoneHp = new int[lv.Stones.Count] };
            for (int i = 0; i < st.Active.Length; i++) { st.Active[i] = true; st.Ice[i] = lv.Tapes[i].Ice; }
            for (int k = 0; k < lv.Stones.Count; k++) st.StoneHp[k] = lv.Stones[k].Hp;
            return st;
        }

        public static bool Covers(TapeDef t, TCell c)
        {
            var d = c - t.Start;
            if (t.Dir.x != 0) return d.y == 0 && d.x * t.Dir.x >= 0 && d.x * t.Dir.x < t.Len;
            return d.x == 0 && d.y * t.Dir.y >= 0 && d.y * t.Dir.y < t.Len;
        }

        /// <summary>Hücredeki en üst aktif bant (yoksa -1).</summary>
        public static int Top(TapeLevel lv, TapeState st, TCell c)
        {
            int best = -1;
            for (int i = 0; i < lv.Tapes.Count; i++)
            {
                if (!st.Active[i] || !Covers(lv.Tapes[i], c)) continue;
                if (best < 0 || lv.Tapes[i].Layer > lv.Tapes[best].Layer) best = i;
            }
            return best;
        }

        /// <summary>V3.1 M01: anahtar hücresinde aktif bant kalmadıysa kilit açıktır.</summary>
        public static bool LockOpen(TapeLevel lv, TapeState st, int k)
        {
            var key = lv.Locks[k].Key;
            for (int i = 0; i < lv.Tapes.Count; i++) if (st.Active[i] && Covers(lv.Tapes[i], key)) return false;
            return true;
        }

        /// <summary>Bandı tutan kapalı kilit (yoksa −1).</summary>
        public static int LockedBy(TapeLevel lv, TapeState st, int t)
        {
            for (int k = 0; k < lv.Locks.Count; k++) if (lv.Locks[k].Tape == t && !LockOpen(lv, st, k)) return k;
            return -1;
        }

        // ---- V3.1 M02 fermuar ------------------------------------------------------------------------------------------------------
        /// <summary>Bandı bağlayan kapalı fermuar (yoksa −1).</summary>
        public static int ZippedBy(TapeLevel lv, TapeState st, int t)
        {
            for (int z = 0; z < lv.Zippers.Count; z++)
                if ((lv.Zippers[z].A == t || lv.Zippers[z].B == t) && !(z < st.Zip.Length && st.Zip[z])) return z;
            return -1;
        }

        /// <summary>Fermuar yolu: açılma yönüne göre sıralı hücre çiftleri (A, B).</summary>
        public static List<(TCell a, TCell b)> ZipPath(TapeLevel lv, int z)
        {
            var zp = lv.Zippers[z];
            var A = lv.Tapes[zp.A]; var B = lv.Tapes[zp.B];
            var r = new List<(TCell, TCell)>();
            bool horiz = A.Dir.x != 0;
            for (int i = 0; i < A.Len; i++)
            {
                var a = A.Cell(i);
                for (int j = 0; j < B.Len; j++)
                {
                    var b = B.Cell(j);
                    if (horiz ? b.x == a.x : b.y == a.y) { r.Add((a, b)); break; }
                }
            }
            int Proj((TCell a, TCell b) p) => p.a.x * zp.Dir.x + p.a.y * zp.Dir.y;
            r.Sort((p, q) => Proj(p).CompareTo(Proj(q)));
            return r;
        }

        /// <summary>Fermuar açılabilir: kapalı ve yolun her çiftinde iki hücrenin en üstü kendi bandı.</summary>
        public static bool CanUnzip(TapeLevel lv, TapeState st, int z)
        {
            if (z < 0 || z >= lv.Zippers.Count || st.Zip[z]) return false;
            var zp = lv.Zippers[z];
            foreach (var (a, b) in ZipPath(lv, z)) if (Top(lv, st, a) != zp.A || Top(lv, st, b) != zp.B) return false;
            return true;
        }

        /// <summary>Fermuarı açar (1 hamle). Bantlar sökülmez; canlı kurtarmaz.</summary>
        public static bool Unzip(TapeLevel lv, TapeState st, int z)
        {
            if (Over(lv, st) || !CanUnzip(lv, st, z)) return false;
            st.Zip[z] = true;
            st.Used++;
            return true;
        }

        /// <summary>Fermuar yolunu örten üst bantlar (uyarı ışığı için).</summary>
        public static List<int> ZipBlockers(TapeLevel lv, TapeState st, int z)
        {
            var r = new List<int>();
            var zp = lv.Zippers[z];
            foreach (var (a, b) in ZipPath(lv, z))
            {
                int ta = Top(lv, st, a), tb = Top(lv, st, b);
                if (ta != zp.A && ta >= 0 && !r.Contains(ta)) r.Add(ta);
                if (tb != zp.B && tb >= 0 && !r.Contains(tb)) r.Add(tb);
            }
            return r;
        }

        // ---- V3.1 M03 makara -------------------------------------------------------------------------------------------------------
        public static bool ThreadBlocked(TapeLevel lv, TapeState st, TCell c, int layer)
        {
            for (int i = 0; i < lv.Tapes.Count; i++) if (st.Active[i] && lv.Tapes[i].Layer > layer && Covers(lv.Tapes[i], c)) return true;
            return false;
        }

        /// <summary>Şartname §3.4: sarımla ulaşılabilen dikiş sayısı (ilerleme dahil). Makara noktası kapalıysa ilerleme aynı.</summary>
        public static int SpoolReach(TapeLevel lv, TapeState st, int s)
        {
            var sp = lv.Spools[s];
            int prog = st.Spool[s];
            if (ThreadBlocked(lv, st, sp.Dock, sp.Layer)) return prog;
            int next = prog, start = prog == 0 ? 0 : sp.StitchAt[prog - 1] + 1;
            for (int i = start; i < sp.Path.Count; i++)
            {
                if (ThreadBlocked(lv, st, sp.Path[i], sp.Layer)) break;
                if (next < sp.StitchAt.Count && sp.StitchAt[next] == i) next++;
            }
            return next;
        }

        public static bool CanWind(TapeLevel lv, TapeState st, int s) => s >= 0 && s < lv.Spools.Count && SpoolReach(lv, st, s) > st.Spool[s];

        /// <summary>Makarayı sarar: erişilebilen bütün dikişler açılır (1 hamle). Önceki ve yeni ilerleme döner; geçersizse −1.</summary>
        public static int Wind(TapeLevel lv, TapeState st, int s)
        {
            if (Over(lv, st) || !CanWind(lv, st, s)) return -1;
            int was = st.Spool[s];
            st.Spool[s] = SpoolReach(lv, st, s);
            st.Used++;
            return was;
        }

        /// <summary>Bandı tutan açılmamış dikiş: (makara, dikiş sırası); yoksa (−1, −1).</summary>
        public static (int s, int k) StitchedBy(TapeLevel lv, TapeState st, int t)
        {
            for (int s = 0; s < lv.Spools.Count; s++)
            {
                var sp = lv.Spools[s];
                for (int k = 0; k < sp.StitchTape.Count; k++) if (sp.StitchTape[k] == t && st.Spool[s] <= k) return (s, k);
            }
            return (-1, -1);
        }

        /// <summary>Makaranın ilk kapalı iplik hücresini örten bantlar (uyarı ışığı için).</summary>
        public static List<int> ThreadBlockers(TapeLevel lv, TapeState st, int s)
        {
            var r = new List<int>();
            var sp = lv.Spools[s];
            var cells = new List<TCell> { sp.Dock };
            int start = st.Spool[s] == 0 ? 0 : sp.StitchAt[st.Spool[s] - 1] + 1;
            for (int i = start; i < sp.Path.Count; i++) cells.Add(sp.Path[i]);
            foreach (var c in cells)
            {
                bool any = false;
                for (int i = 0; i < lv.Tapes.Count; i++)
                    if (st.Active[i] && lv.Tapes[i].Layer > sp.Layer && Covers(lv.Tapes[i], c)) { if (!r.Contains(i)) r.Add(i); any = true; }
                if (any) break;
            }
            return r;
        }

        public static bool CanPeel(TapeLevel lv, TapeState st, int t)
        {
            if (t < 0 || t >= lv.Tapes.Count || !st.Active[t]) return false;
            if (lv.Locks.Count > 0 && LockedBy(lv, st, t) >= 0) return false;
            if (lv.Zippers.Count > 0 && ZippedBy(lv, st, t) >= 0) return false;
            if (lv.Spools.Count > 0 && StitchedBy(lv, st, t).s >= 0) return false;
            if (st.Ice != null && st.Ice[t] > 0) return false; // buzlu bant elle de zincirle de kalkmaz
            var d = lv.Tapes[t];
            if (d.Glue != null) { int g = IndexOf(lv, d.Glue); if (g >= 0 && st.Active[g]) return false; }
            for (int i = 0; i < d.Len; i++) if (Top(lv, st, d.Cell(i)) != t) return false;
            return true;
        }

        /// <summary>Bandı örten (üstündeki) aktif bantlar.</summary>
        public static List<int> Blockers(TapeLevel lv, TapeState st, int t)
        {
            var r = new List<int>();
            var d = lv.Tapes[t];
            for (int i = 0; i < lv.Tapes.Count; i++)
            {
                if (i == t || !st.Active[i] || lv.Tapes[i].Layer <= d.Layer) continue;
                for (int k = 0; k < d.Len; k++) if (Covers(lv.Tapes[i], d.Cell(k))) { r.Add(i); break; }
            }
            if (d.Glue != null) { int g = IndexOf(lv, d.Glue); if (g >= 0 && st.Active[g] && !r.Contains(g)) r.Add(g); }
            return r;
        }

        public static bool Won(TapeLevel lv, TapeState st)
        {
            foreach (var r in st.Rescued) if (!r) return false;
            for (int k = 0; k < lv.Stones.Count; k++) if (lv.Stones[k].Animal < 0 && lv.Stones[k].Required && st.StoneHp[k] > 0) return false;
            if (lv.Clear) foreach (var a in st.Active) if (a) return false; // V3.2 F Tam Temizlik: bütün bantlar da sökülür
            return true;
        }

        public static bool Lost(TapeLevel lv, TapeState st) => !Won(lv, st) && ((lv.Limited && st.Used >= MoveCap(lv, st)) || Stuck(lv, st));

        /// <summary>Hamle hakkı: bölüm hakkı + ekstra aracıyla eklenen.</summary>
        public static int MoveCap(TapeLevel lv, TapeState st) => lv.Moves + st.ExtraMoves + st.AdMoves + st.GiftMoves;

        /// <summary>A3.1 ekstra: +3 hamle, denemede bir kez, bölüm bitmeden.</summary>
        public static bool CanExtra(TapeLevel lv, TapeState st) => lv.Limited && st.ExtraMoves == 0 && !Over(lv, st);
        public static bool Extra(TapeLevel lv, TapeState st) { if (!CanExtra(lv, st)) return false; st.ExtraMoves = 3; return true; }

        /// <summary>
        /// A3.1 ısı tabancası hedefi: serbest düz, çift yönlü, yarık parçası, çift katın üst bandı. Kapalı, buzlu, kilitli, yapışık,
        /// fermuarlı, dikili (CanPeel), kıvrık, renk geçişli ve özel bant uygun değil.
        /// </summary>
        public static bool CanHeat(TapeLevel lv, TapeState st, int t)
        {
            if (Over(lv, st) || t < 0 || t >= lv.Tapes.Count || st.IsSpecial(t) || !CanPeel(lv, st, t)) return false;
            var d = lv.Tapes[t];
            return !d.Folded && d.Color2 == null;
        }

        /// <summary>Seçilen renkteki uygun bantlar; liste işlem başında sabitlenir.</summary>
        public static List<int> HeatTargets(TapeLevel lv, TapeState st, string color)
        {
            var r = new List<int>();
            for (int i = 0; i < lv.Tapes.Count; i++) if (st.Active[i] && lv.Tapes[i].Color == color && CanHeat(lv, st, i)) r.Add(i);
            return r;
        }

        /// <summary>A3.1 ısı tabancası: hedefler erir; hamle harcanmaz, zincir ve combo yok. Buz, anahtar, kurtarma normal işlenir.</summary>
        public static TapeTurn Heat(TapeLevel lv, TapeState st, string color)
        {
            var targets = HeatTargets(lv, st, color);
            if (targets.Count == 0) return null;
            var turn = new TapeTurn { Heat = true };
            st.Heats++;
            var wasOpen = new bool[lv.Locks.Count];
            for (int k = 0; k < wasOpen.Length; k++) wasOpen[k] = LockOpen(lv, st, k);
            foreach (int t in targets)
            {
                st.Active[t] = false;
                turn.Peeled.Add(t); turn.Reversed.Add(false);
                Thaw(lv, st, t, turn);
                var un = new List<int>();
                for (int k = 0; k < wasOpen.Length; k++) if (!wasOpen[k] && LockOpen(lv, st, k)) { wasOpen[k] = true; un.Add(k); }
                turn.Unlocked.Add(un);
                turn.Rescued.Add(Settle(lv, st, t, turn));
            }
            turn.Won = Won(lv, st);
            turn.Lost = !turn.Won && Lost(lv, st);
            return turn;
        }

        /// <summary>P08: elle soyulabilecek bant kalmadı (kalanlar kıvrık, buzlu ya da yapışık).</summary>
        public static bool Stuck(TapeLevel lv, TapeState st)
        {
            for (int i = 0; i < lv.Tapes.Count; i++)
                if (st.Active[i] && !lv.Tapes[i].Folded && CanPeel(lv, st, i)) return false;
            for (int z = 0; z < lv.Zippers.Count; z++) if (CanUnzip(lv, st, z)) return false;
            for (int s = 0; s < lv.Spools.Count; s++) if (CanWind(lv, st, s)) return false;
            return true;
        }

        public static bool Over(TapeLevel lv, TapeState st) => Won(lv, st) || Lost(lv, st);

        /// <summary>Dokunuş: geçersizse null (hamle harcamaz). Geçerliyse bant + zinciri sarar, 1 hamle harcar.</summary>
        public static TapeTurn Tap(TapeLevel lv, TapeState st, int t, bool reverse = false)
        {
            if (Over(lv, st) || !CanPeel(lv, st, t) || lv.Tapes[t].Folded) return null;
            if (st.IsSpecial(t)) return Blast(lv, st, t);
            var turn = new TapeTurn();
            st.Used++;
            int cur = t;
            bool rev = reverse && lv.Tapes[t].Bidir;
            var wasOpen = new bool[lv.Locks.Count];
            for (int k = 0; k < wasOpen.Length; k++) wasOpen[k] = LockOpen(lv, st, k);
            while (cur >= 0)
            {
                st.Active[cur] = false;
                turn.Peeled.Add(cur);
                turn.Reversed.Add(rev);
                Thaw(lv, st, cur, turn);
                // Şartname V3.1 §1.3: buzdan sonra anahtar/kilit, sonra zincir adayı (yeni açılan kilitli banda zincir devam edebilir).
                List<int> un = null;
                for (int k = 0; k < wasOpen.Length; k++)
                    if (!wasOpen[k] && LockOpen(lv, st, k)) { wasOpen[k] = true; (un ??= new List<int>()).Add(k); }
                turn.Unlocked.Add(un ?? new List<int>());
                turn.Rescued.Add(Settle(lv, st, cur, turn));
                cur = ChainNext(lv, st, cur, rev, out rev);
            }
            turn.Won = Won(lv, st);
            turn.Combo = turn.Peeled.Count;
            if (!turn.Won) Reward(lv, st, turn);
            turn.Lost = !turn.Won && Lost(lv, st);
            return turn;
        }

        // ---- A3.1 combo ve elektrik mavisi özel bant ------------------------------------------------------------------------------
        public const int MaxSpecial = 3;

        /// <summary>P10 (2026-12-31): 3'lü zincir bir elektrik, 4'lü bir Çapraz, 5+ bir Çapraz ve bir elektrik; tahtada en çok 3.</summary>
        public static int ComboReward(int peeled) => peeled >= 5 ? 2 : peeled >= 3 ? 1 : 0;

        /// <summary>Ödülün k. bandı Çapraz mı.</summary>
        public static bool RewardCross(int peeled, int k) => peeled >= 4 && k == 0;

        private static void Reward(TapeLevel lv, TapeState st, TapeTurn turn)
        {
            int want = ComboReward(turn.Combo);
            if (want == 0) return;
            int have = 0;
            for (int i = 0; i < st.Special.Length; i++) if (st.Active[i] && st.Special[i]) have++;
            int last = turn.Peeled[turn.Peeled.Count - 1];
            for (int k = 0; k < want; k++)
            {
                bool cross = RewardCross(turn.Combo, k);
                int c = have < MaxSpecial ? PickSpecial(lv, st, last, cross) : -1;
                if (c < 0) { turn.Wasted++; continue; }
                st.Special[c] = true; st.Cross[c] = cross; have++;
                turn.Converted.Add(c);
            }
        }

        /// <summary>
        /// A3.1 aday: aktif, serbest, düz ve mekaniksiz (buz, kilit, fermuar, dikiş, yapışkan, kıvrık, çift yönlü, renk geçişli, yarık,
        /// çift katın üstü değil), en az bir etkilenebilir komşusu olan bant. Sıra: en çok komşu, canlıyı örten, son zincir bandına
        /// en yakın, küçük kimlik. Aday yoksa −1.
        /// </summary>
        public static int PickSpecial(TapeLevel lv, TapeState st, int last, bool cross = false)
        {
            int best = -1, bn = 0, bAnimal = 0, bDist = 0;
            for (int i = 0; i < lv.Tapes.Count; i++)
            {
                if (!SpecialCandidate(lv, st, i)) continue;
                int n = PlanOf(lv, st, i, cross).Count;
                if (n == 0) continue;
                int an = 0;
                for (int a = 0; a < lv.Animals.Count; a++) if (!st.Rescued[a] && Covers(lv.Tapes[i], lv.Animals[a])) an = 1;
                int dist = last < 0 ? 0 : Dist2(lv.Tapes[i], lv.Tapes[last]);
                bool better = best < 0 || n > bn || (n == bn && (an > bAnimal || (an == bAnimal && (dist < bDist || (dist == bDist && string.CompareOrdinal(lv.Tapes[i].Id, lv.Tapes[best].Id) < 0)))));
                if (better) { best = i; bn = n; bAnimal = an; bDist = dist; }
            }
            return best;
        }

        private static int Dist2(TapeDef a, TapeDef b)
        {
            int ax = a.Start.x + a.End.x, ay = a.Start.y + a.End.y, bx = b.Start.x + b.End.x, by = b.Start.y + b.End.y;
            return (ax - bx) * (ax - bx) + (ay - by) * (ay - by);
        }

        public static bool SpecialCandidate(TapeLevel lv, TapeState st, int i)
        {
            if (!st.Active[i] || st.IsSpecial(i) || !CanPeel(lv, st, i)) return false;
            var d = lv.Tapes[i];
            if (d.Folded || d.Bidir || d.Color2 != null || !string.IsNullOrEmpty(d.Split) || d.Glue != null || d.Ice > 0) return false;
            int u = UnderOf(lv, i);
            if (u >= 0 && st.Active[u]) return false;
            foreach (var lk in lv.Locks) if (lk.Tape == i) return false;
            foreach (var z in lv.Zippers) if (z.A == i || z.B == i) return false;
            foreach (var sp in lv.Spools) if (sp.StitchTape.Contains(i)) return false;
            return true;
        }

        // ---- P12 özel bant etkisi (2026-12-31) ---------------------------------------------------------------------------------------
        public const int ElectricMax = 5, CrossMax = 8, CrossPasses = 3; // kaynak bant dahil

        /// <summary>Hücre başına örten bantlar (üstten alta) ve bandın hücreleri; bölüm başına bir kez kurulur.</summary>
        private sealed class Geo { public int[][] Cover; public TCell[][] Cells; public string[] Id; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TapeLevel, Geo> Geos = new System.Runtime.CompilerServices.ConditionalWeakTable<TapeLevel, Geo>();

        private static Geo GeoOf(TapeLevel lv) => Geos.GetValue(lv, l =>
        {
            int n = l.Tapes.Count;
            var g = new Geo { Cover = new int[l.Cols * l.Rows][], Cells = new TCell[n][], Id = new string[n] };
            for (int i = 0; i < n; i++)
            {
                var c = new TCell[l.Tapes[i].Len];
                for (int k = 0; k < c.Length; k++) c[k] = l.Tapes[i].Cell(k);
                g.Cells[i] = c; g.Id[i] = l.Tapes[i].Id;
            }
            for (int y = 0; y < l.Rows; y++)
                for (int x = 0; x < l.Cols; x++)
                {
                    var at = new List<int>();
                    for (int j = 0; j < n; j++) if (Covers(l.Tapes[j], new TCell(x, y))) at.Add(j);
                    at.Sort((a, b) => l.Tapes[b].Layer != l.Tapes[a].Layer ? l.Tapes[b].Layer.CompareTo(l.Tapes[a].Layer) : a.CompareTo(b));
                    g.Cover[y * l.Cols + x] = at.ToArray();
                }
            return g;
        });

        private static readonly TCell[] Four = { TCell.Right, TCell.Left, TCell.Up, TCell.Down };

        /// <summary>
        /// Özel bandın etkisi. m: aktif bantlar; guard: hamle boyunca bağışık bantlar (başka özel, kilit, fermuar, dikiş, kıvrık, yapışık);
        /// iced: buzlu bantlar. Vurulan hücrede en üstte görünmek yeter; bant başka yerde örtülü olabilir.
        /// Elektrik: kendi izi ve komşuları, en çok 2 bant; sonra açılan yer ile sökülenlerin çevresi, en çok 2 bant daha. Buzluda buz 1 azalır.
        /// Çapraz: oklu ucun satırı ve sütunu, en çok 3 tarama ve 7 bant; bağışık ya da buzlu bant o kolu durdurur.
        /// </summary>
        private static BlastPlan PlanBlast(TapeLevel lv, int t, bool cross, long m, long guard, long iced)
        {
            var g = GeoOf(lv);
            var p = new BlastPlan();
            m &= ~(1L << t);
            var tip = lv.Tapes[t].End;
            long used = 0;
            int TopAt(TCell c)
            {
                if (!lv.CellOn(c)) return -1;
                foreach (int j in g.Cover[c.y * lv.Cols + c.x]) if ((m & (1L << j)) != 0) return j;
                return -1;
            }
            var cand = new List<(int grp, int dist, int y, int x, int j)>();
            void Add(int grp, TCell c, int j)
            {
                var k = (grp, dist: Math.Abs(c.x - tip.x) + Math.Abs(c.y - tip.y), y: -c.y, c.x, j);
                for (int i = 0; i < cand.Count; i++)
                    if (cand[i].j == j) { if ((k.grp, k.dist, k.y, k.x).CompareTo((cand[i].grp, cand[i].dist, cand[i].y, cand[i].x)) < 0) cand[i] = k; return; }
                cand.Add(k);
            }
            void Take(int wave, int max)
            {
                cand.Sort((a, b) =>
                {
                    int r = (a.grp, a.dist, a.y, a.x).CompareTo((b.grp, b.dist, b.y, b.x));
                    return r != 0 ? r : string.CompareOrdinal(g.Id[a.j], g.Id[b.j]);
                });
                for (int i = 0; i < cand.Count && i < max; i++)
                {
                    int j = cand[i].j;
                    bool ice = (iced & (1L << j)) != 0;
                    p.Tapes.Add(j); p.Wave.Add(wave); p.At.Add(new TCell(cand[i].x, -cand[i].y)); p.Ice.Add(ice);
                    used |= 1L << j;
                }
                cand.Clear();
                foreach (int i in p.Tapes) if ((iced & (1L << i)) == 0) m &= ~(1L << i);
            }
            if (cross)
            {
                for (int pass = 0; pass < CrossPasses && p.Count < CrossMax - 1; pass++)
                {
                    int mid = TopAt(tip);
                    var arms = new int[4];
                    if (mid >= 0 && ((guard | iced) & (1L << mid)) != 0) break;
                    if (mid >= 0) Add(0, tip, mid);
                    for (int a = 0; a < 4; a++)
                        for (var c = tip + Four[a]; c.x >= 0 && c.y >= 0 && c.x < lv.Cols && c.y < lv.Rows; c = c + Four[a])
                        {
                            int j = TopAt(c);
                            if (j >= 0 && ((guard | iced) & (1L << j)) != 0) break;
                            arms[a]++;
                            if (j >= 0) Add(0, c, j);
                        }
                    if (cand.Count == 0) break;
                    p.Arms.Add(arms);
                    Take(pass, CrossMax - 1 - p.Count);
                }
                return p;
            }
            void Look(int grp, TCell c)
            {
                int j = TopAt(c);
                if (j >= 0 && ((guard | used) & (1L << j)) == 0) Add(grp, c, j);
            }
            void Around(int grp, TCell[] cells) { foreach (var c in cells) foreach (var v in Four) Look(grp, c + v); }
            for (int wave = 0; wave < 2; wave++)
            {
                int before = p.Count;
                foreach (var c in g.Cells[t]) Look(0, c);
                Around(1, g.Cells[t]);
                if (wave == 1)
                    for (int i = 0; i < before; i++)
                        if (!p.Ice[i]) { foreach (var c in g.Cells[p.Tapes[i]]) Look(1, c); Around(1, g.Cells[p.Tapes[i]]); }
                Take(wave, (ElectricMax - 1) / 2);
                if (p.Count == before) break;
            }
            return p;
        }

        /// <summary>Durumdan etki: t'nin özel olması gerekmez (ödül adayını ve önizlemeyi de ölçer).</summary>
        public static BlastPlan PlanOf(TapeLevel lv, TapeState st, int t, bool cross)
        {
            long m = 0, guard = 0, iced = 0;
            for (int i = 0; i < lv.Tapes.Count; i++)
            {
                if (!st.Active[i]) continue;
                long b = 1L << i;
                m |= b;
                var d = lv.Tapes[i];
                if (st.IsSpecial(i) || d.Folded || LockedBy(lv, st, i) >= 0 || ZippedBy(lv, st, i) >= 0 || StitchedBy(lv, st, i).s >= 0) guard |= b;
                if (d.Glue != null) { int gl = IndexOf(lv, d.Glue); if (gl >= 0 && st.Active[gl]) guard |= b; }
                if (st.Ice != null && st.Ice[i] > 0) iced |= b;
            }
            return PlanBlast(lv, t, cross, m, guard, iced);
        }

        /// <summary>Özel bant kullanımı: 1 hamle; kaynak ve etkilediği bantlar kalkar. Yeni combo üretmez, başka özel bandı tetiklemez.</summary>
        public static TapeTurn Blast(TapeLevel lv, TapeState st, int t)
        {
            if (Over(lv, st) || !st.IsSpecial(t) || !CanPeel(lv, st, t)) return null;
            var turn = new TapeTurn { Blast = true, Cross = st.IsCross(t) };
            st.Used++;
            var plan = turn.Plan = PlanOf(lv, st, t, turn.Cross);
            turn.Triggered.Add(t);
            var order = new List<int> { t };
            for (int i = 0; i < plan.Count; i++)
                if (plan.Ice[i]) { st.Ice[plan.Tapes[i]]--; turn.IceHit.Add(plan.Tapes[i]); } else order.Add(plan.Tapes[i]);
            var wasOpen = new bool[lv.Locks.Count];
            for (int k = 0; k < wasOpen.Length; k++) wasOpen[k] = LockOpen(lv, st, k);
            for (int idx = 0; idx < order.Count; idx++)
            {
                int cur = order[idx];
                st.Active[cur] = false; st.Special[cur] = false; st.Cross[cur] = false;
                turn.Peeled.Add(cur); turn.Reversed.Add(false);
                if (idx == 0) turn.Thawed.Add(new List<int>(turn.IceHit)); // özel bandın kendisi buzu düşürmez
                else Thaw(lv, st, cur, turn);
                var un = new List<int>();
                for (int k = 0; k < wasOpen.Length; k++) if (!wasOpen[k] && LockOpen(lv, st, k)) { wasOpen[k] = true; un.Add(k); }
                turn.Unlocked.Add(un);
                turn.Rescued.Add(Settle(lv, st, cur, turn, idx == 0));
            }
            turn.Won = Won(lv, st);
            turn.Lost = !turn.Won && Lost(lv, st);
            return turn;
        }

        /// <summary>
        /// R3 Makas (docs rules_tr.md): yalnız üstte, tamamen açık, elle sökülebilir düz tek bant. Kıvrık, çift yönlü, renk geçişli,
        /// delikli (yarık) ve altında çift katı taşıyan bant reddedilir; o anda buzlu, kilitli, yapışık, dikili, fermuarlı bant CanPeel'de düşer.
        /// Çift katın alt bandı üstü kalkınca düz banttır ve seçilebilir.
        /// </summary>
        public static bool CanCut(TapeLevel lv, TapeState st, int t)
        {
            if (Over(lv, st) || t < 0 || t >= lv.Tapes.Count || !st.Active[t] || st.IsSpecial(t)) return false;
            // A3.1: üstü kısmen kapalı bant da kesilir (üsttekiler yerinde kalır); fiziksel engeller yine reddedilir.
            if (st.Ice != null && st.Ice[t] > 0) return false;
            if (lv.Locks.Count > 0 && LockedBy(lv, st, t) >= 0) return false;
            if (lv.Zippers.Count > 0 && ZippedBy(lv, st, t) >= 0) return false;
            if (lv.Spools.Count > 0 && StitchedBy(lv, st, t).s >= 0) return false;
            var d = lv.Tapes[t];
            if (d.Glue != null) { int g = IndexOf(lv, d.Glue); if (g >= 0 && st.Active[g]) return false; }
            if (d.Folded || d.Bidir || d.Color2 != null || !string.IsNullOrEmpty(d.Split)) return false;
            int u = UnderOf(lv, t);
            if (u >= 0 && st.Active[u]) return false;
            // A3.1 allowCoveredCut: kısmen kapalı bant kesilir, tamamen görünmeyen kesilemez.
            for (int k = 0; k < d.Len; k++) if (Top(lv, st, d.Cell(k)) == t) return true;
            return false;
        }

        /// <summary>
        /// R3 Makas: tek bant tamamen çıkar; hamle harcanmaz, zincir başlamaz. Söküm buz sayacını bir kez düşürür; anahtar, kilit ve
        /// kurtarma normal işlenir. Geçersizse null.
        /// </summary>
        public static TapeTurn Cut(TapeLevel lv, TapeState st, int t)
        {
            if (!CanCut(lv, st, t)) return null;
            var turn = new TapeTurn();
            st.Cuts++;
            var wasOpen = new bool[lv.Locks.Count];
            for (int k = 0; k < wasOpen.Length; k++) wasOpen[k] = LockOpen(lv, st, k);
            st.Active[t] = false;
            turn.Peeled.Add(t);
            turn.Reversed.Add(false);
            Thaw(lv, st, t, turn);
            var un = new List<int>();
            for (int k = 0; k < wasOpen.Length; k++) if (!wasOpen[k] && LockOpen(lv, st, k)) un.Add(k);
            turn.Unlocked.Add(un);
            turn.Rescued.Add(Settle(lv, st, t, turn));
            turn.Won = Won(lv, st);
            turn.Lost = !turn.Won && Lost(lv, st);
            return turn;
        }

        /// <summary>
        /// Şartname A3: kaldırılan bandın rengindeki bütün aktif buzlu bantların sayacı bir azalır (alt katmandakiler dahil, sıfırın
        /// altına inmez). Canlı ve zincir kontrolünden önce yapılır; buzu biten bant aynı zincirde soyulabilir.
        /// </summary>
        /// <summary>Canlı taşta mı (HP > 0 ise örtü kalksa da bekler).</summary>
        public static int StoneOf(TapeLevel lv, int animal)
        {
            for (int k = 0; k < lv.Stones.Count; k++) if (lv.Stones[k].Animal == animal) return k;
            return -1;
        }

        public static bool Touches(TapeDef d, TCell c) =>
            Covers(d, new TCell(c.x + 1, c.y)) || Covers(d, new TCell(c.x - 1, c.y)) || Covers(d, new TCell(c.x, c.y + 1)) || Covers(d, new TCell(c.x, c.y - 1));

        /// <summary>
        /// A3.1 taş + kurtarma (stones_tr.md §Olay): sökülen bant taşın dört kenar komşusundan birini örtüyorsa 1 darbe (bant başına taş
        /// başına bir); sökülen özel bandın komşusu taş HP 0. Ardından örtüsü kalkmış ve taşı kırılmış canlılar kurtulur.
        /// </summary>
        private static List<int> Settle(TapeLevel lv, TapeState st, int removed, TapeTurn turn, bool special = false)
        {
            if (lv.Stones.Count > 0)
            {
                List<int> hit = null;
                var d = lv.Tapes[removed];
                for (int k = 0; k < lv.Stones.Count; k++)
                {
                    if (st.StoneHp[k] <= 0 || !Touches(d, lv.Stones[k].Cell)) continue;
                    st.StoneHp[k] = special ? 0 : st.StoneHp[k] - 1;
                    (hit ??= new List<int>()).Add(k);
                }
                turn?.StoneHit.Add(hit ?? new List<int>());
            }
            else turn?.StoneHit.Add(new List<int>());
            var freed = new List<int>();
            for (int a = 0; a < lv.Animals.Count; a++)
            {
                if (st.Rescued[a] || Top(lv, st, lv.Animals[a]) >= 0) continue;
                int sk = lv.Stones.Count > 0 ? StoneOf(lv, a) : -1;
                if (sk >= 0 && st.StoneHp[sk] > 0) continue;
                st.Rescued[a] = true; freed.Add(a);
            }
            return freed;
        }

        private static void Thaw(TapeLevel lv, TapeState st, int removed, TapeTurn turn)
        {
            List<int> th = null;
            if (st.Ice != null)
            {
                string c = lv.Tapes[removed].Color, c2 = lv.Tapes[removed].OutColor;
                for (int i = 0; i < lv.Tapes.Count; i++)
                {
                    if (!st.Active[i] || st.Ice[i] <= 0 || (lv.Tapes[i].Color != c && lv.Tapes[i].Color != c2)) continue;
                    st.Ice[i]--;
                    (th ??= new List<int>()).Add(i);
                }
            }
            turn?.Thawed.Add(th ?? new List<int>());
        }

        /// <summary>Delikli bandın öbür parçası; yoksa −1.</summary>
        public static int SplitPartner(TapeLevel lv, int i)
        {
            var s = lv.Tapes[i].Split;
            if (string.IsNullOrEmpty(s)) return -1;
            for (int j = 0; j < lv.Tapes.Count; j++) if (j != i && lv.Tapes[j].Split == s) return j;
            return -1;
        }

        public static bool HasIce(TapeLevel lv) { foreach (var t in lv.Tapes) if (t.Ice > 0) return true; return false; }

        /// <summary>Zincir adayı: ok yönündeki sonraki hücrenin en üst bandı aynı renkte ve serbestse.</summary>
        public static int ChainNext(TapeLevel lv, TapeState st, int done) => ChainNext(lv, st, done, false, out _);

        /// <summary>
        /// Zincirin sonraki bandı. rev: biten bant ters yönde soyuldu (çıkış başlangıç ucunun ötesi). nextRev: sonraki çift yönlü bandın
        /// yönü — paralelse aynı yönde devam, dikse giriş hücresine en yakın uçtan; eşitlikte tanımlı yön (Şartname V1.0 A5).
        /// </summary>
        public static int ChainNext(TapeLevel lv, TapeState st, int done, bool rev, out bool nextRev)
        {
            nextRev = false;
            var d = lv.Tapes[done];
            var vec = rev ? new TCell(-d.Dir.x, -d.Dir.y) : d.Dir;
            var n = rev ? d.Start + vec : d.Next;
            if (!lv.CellOn(n)) return -1; // Şartname: zincir kalıcı boşluğa (su) ulaşınca biter
            int top = Top(lv, st, n);
            if (top < 0 || st.IsSpecial(top) || lv.Tapes[top].Color != d.OutColor || !CanPeel(lv, st, top)) return -1;
            if (lv.Tapes[top].Folded && !(lv.Tapes[top].Start == n)) return -1;   // P08: yalnız giriş hücresinden
            nextRev = Orient(lv.Tapes[top], n, vec);
            return top;
        }

        /// <summary>Zincir j'ye c hücresinden vec yönüyle girerse j ters yönde mi soyulur.</summary>
        public static bool Orient(TapeDef j, TCell c, TCell vec)
        {
            if (!j.Bidir) return false;
            if (j.Dir.x * vec.y - j.Dir.y * vec.x == 0) return !(j.Dir.x == vec.x && j.Dir.y == vec.y);
            int k = 0;
            for (; k < j.Len; k++) if (j.Cell(k).x == c.x && j.Cell(k).y == c.y) break;
            return k > j.Len - 1 - k;
        }

        /// <summary>Çift yönlü bandın yönünü kalıcı çevirir (başlangıç = eski son, ok ters). Görünüm ve sürükleme için.</summary>
        public static void Flip(TapeDef d)
        {
            var e = d.End;
            d.X = e.x; d.Y = e.y;
            d.Dir = new TCell(-d.Dir.x, -d.Dir.y);
            d.DirName = d.DirName switch { "up" => "down", "down" => "up", "left" => "right", _ => "left" };
        }

        // ---- İpucu: BFS (durum = aktif bant maskesi; eşit uzunlukta alfabetik ilk) -------------------------------------------------
        public static int Hint(TapeLevel lv, TapeState st)
        {
            var path = Solve(lv, st);
            return path != null && path.Count > 0 ? (path[0] < 0 ? ~path[0] : path[0]) : -1; // ≥10000: fermuar/makara eylemi
        }

        /// <summary>
        /// En kısa manuel dokunuş dizisi (bant sırası); çözüm yoksa null. Hamle sınırı dikkate alınmaz.
        /// 2026-12-23 (1000 bölüm, 22+ bant): bit maskeli — katmanlar sabit olduğu için her bandın engelleyici maskesi,
        /// canlı maskeleri ve zincir hücresinin bant listesi önceden hesaplanır.
        /// </summary>
        public static List<int> Solve(TapeLevel lv, TapeState st, int cap = 600000)
        {
            if (Won(lv, st)) return new List<int>();
            if (lv.Stones.Count > 0) return SolveState(lv, st, cap);
            int n = lv.Tapes.Count;
            if (n > 62) return null;
            var order = new List<int>();
            for (int i = 0; i < n; i++) order.Add(i);
            order.Sort((a, b) => string.CompareOrdinal(lv.Tapes[a].Id, lv.Tapes[b].Id));
            var block = new long[n];
            var next = new int[2 * n][];
            var acts = new List<int>();
            foreach (int t in order) { acts.Add(t); if (lv.Tapes[t].Bidir) acts.Add(t + n); }
            for (int i = 0; i < n; i++)
            {
                var d = lv.Tapes[i];
                for (int j = 0; j < n; j++)
                {
                    if (j == i || lv.Tapes[j].Layer <= d.Layer) continue;
                    for (int k = 0; k < d.Len; k++) if (Covers(lv.Tapes[j], d.Cell(k))) { block[i] |= 1L << j; break; }
                }
                if (d.Glue != null) { int g = IndexOf(lv, d.Glue); if (g >= 0) block[i] |= 1L << g; }
                // V3.1 M01: kilitli bandı, anahtar hücresini örten bantlar engeller (kilit durumu maskeden türetilir, ek bit yok).
                foreach (var lk in lv.Locks)
                    if (lk.Tape == i)
                        for (int j = 0; j < n; j++) if (j != i && Covers(lv.Tapes[j], lk.Key)) block[i] |= 1L << j;
                for (int o = 0; o < 2; o++)
                {
                    var lst = new List<int>();
                    if (o == 1 && !d.Bidir) { next[i + n * o] = lst.ToArray(); continue; }
                    var vec = o == 1 ? new TCell(-d.Dir.x, -d.Dir.y) : d.Dir;
                    var nc = o == 1 ? d.Start + vec : d.Next;
                    if (lv.CellOn(nc))
                        for (int j = 0; j < n; j++) if (Covers(lv.Tapes[j], nc)) lst.Add(j);
                    lst.Sort((a, b) => lv.Tapes[b].Layer.CompareTo(lv.Tapes[a].Layer));
                    // sonraki bant çift yönlüyse yönü kodlanır (j + n)
                    for (int k = 0; k < lst.Count; k++) if (Orient(lv.Tapes[lst[k]], nc, vec)) lst[k] += n;
                    // P08: kıvrık banda zincir yalnız giriş hücresinden girer; başka hücreden ulaşan zincir orada durur (-1 - j)
                    for (int k = 0; k < lst.Count; k++) if (lv.Tapes[lst[k] % n].Folded && !(lv.Tapes[lst[k] % n].Start == nc)) lst[k] = -1 - lst[k];
                    next[i + n * o] = lst.ToArray();
                }
            }
            var amask = new long[lv.Animals.Count];
            for (int a = 0; a < amask.Length; a++)
                for (int j = 0; j < n; j++) if (Covers(lv.Tapes[j], lv.Animals[a])) amask[a] |= 1L << j;
            bool WonM(long m) { if (lv.Clear && m != 0) return false; foreach (var am in amask) if ((m & am) != 0) return false; return true; }
            // Buz: bant başına 2 bit (buzlu bantlar sırayla), anahtarın ikinci yarısı.
            var iceIdx = new List<int>();
            for (int i = 0; i < n; i++) if (lv.Tapes[i].Ice > 0) iceIdx.Add(i);
            if (iceIdx.Count > 31) return null;
            long IcePack(int[] ice) { long r = 0; for (int k = 0; k < iceIdx.Count; k++) r |= (long)(ice[iceIdx[k]] & 3) << (2 * k); return r; }
            int IceOf(long pack, int tape) { int k = iceIdx.IndexOf(tape); return k < 0 ? 0 : (int)((pack >> (2 * k)) & 3); }
            // V3.1 fermuar (bit z) ve makara ilerlemesi (4 + 3s'den 3 bit): üçüncü anahtar parçası.
            int nz = lv.Zippers.Count, ns = lv.Spools.Count;
            var zipOf = new int[n]; var stS = new int[n]; var stK = new int[n];
            for (int i = 0; i < n; i++) { zipOf[i] = -1; stS[i] = -1; }
            var zipBlock = new long[nz];
            for (int z = 0; z < nz; z++)
            {
                var zp = lv.Zippers[z];
                zipOf[zp.A] = z; zipOf[zp.B] = z;
                foreach (var (a, b) in ZipPath(lv, z))
                    for (int j = 0; j < n; j++)
                    {
                        if (j != zp.A && lv.Tapes[j].Layer > lv.Tapes[zp.A].Layer && Covers(lv.Tapes[j], a)) zipBlock[z] |= 1L << j;
                        if (j != zp.B && lv.Tapes[j].Layer > lv.Tapes[zp.B].Layer && Covers(lv.Tapes[j], b)) zipBlock[z] |= 1L << j;
                    }
            }
            var dockBlock = new long[ns]; var pathBlock = new long[ns][];
            for (int sI = 0; sI < ns; sI++)
            {
                var sp = lv.Spools[sI];
                for (int k = 0; k < sp.StitchTape.Count; k++) { stS[sp.StitchTape[k]] = sI; stK[sp.StitchTape[k]] = k; }
                long CellBlock(TCell c) { long r = 0; for (int j = 0; j < n; j++) if (lv.Tapes[j].Layer > sp.Layer && Covers(lv.Tapes[j], c)) r |= 1L << j; return r; }
                dockBlock[sI] = CellBlock(sp.Dock);
                pathBlock[sI] = new long[sp.Path.Count];
                for (int i = 0; i < sp.Path.Count; i++) pathBlock[sI][i] = CellBlock(sp.Path[i]);
            }
            int Prog(int e, int sI) => (e >> (4 + 3 * sI)) & 7;
            bool Held(int e, int t) => (zipOf[t] >= 0 && ((e >> zipOf[t]) & 1) == 0) || (stS[t] >= 0 && Prog(e, stS[t]) <= stK[t]);
            int ext0 = 0;
            for (int z = 0; z < nz && z < st.Zip.Length; z++) if (st.Zip[z]) ext0 |= 1 << z;
            for (int sI = 0; sI < ns && sI < st.Spool.Length; sI++) ext0 |= (st.Spool[sI] & 7) << (4 + 3 * sI);
            // Özel bant: adayın sabit koşulları ve kimlik sırası; etki oyunla aynı PlanBlast'tan gelir.
            var candOk = new bool[n]; var under = new int[n]; var rank = new int[n];
            for (int k = 0; k < order.Count; k++) rank[order[k]] = k;
            for (int i = 0; i < n; i++)
            {
                var d = lv.Tapes[i];
                bool ok = !d.Folded && !d.Bidir && d.Color2 == null && string.IsNullOrEmpty(d.Split) && d.Glue == null && d.Ice <= 0;
                foreach (var lk in lv.Locks) if (lk.Tape == i) ok = false;
                if (zipOf[i] >= 0 || stS[i] >= 0) ok = false;
                candOk[i] = ok;
                under[i] = UnderOf(lv, i);
            }
            bool PeelM(int t, long m, long ice, int ext) => (m & (1L << t)) != 0 && (m & block[t]) == 0 && IceOf(ice, t) == 0 && !Held(ext, t);
            var keyCover = new long[lv.Locks.Count];
            for (int k = 0; k < keyCover.Length; k++)
                for (int j = 0; j < n; j++) if (j != lv.Locks[k].Tape && Covers(lv.Tapes[j], lv.Locks[k].Key)) keyCover[k] |= 1L << j;
            var glueOf = new int[n];
            long fold = 0;
            for (int i = 0; i < n; i++) { glueOf[i] = lv.Tapes[i].Glue != null ? IndexOf(lv, lv.Tapes[i].Glue) : -1; if (lv.Tapes[i].Folded) fold |= 1L << i; }
            BlastPlan PlanM(int t, bool cross, long m, long ice, int ext, long sp)
            {
                long guard = (sp | fold) & m, iced = 0;
                for (int k = 0; k < keyCover.Length; k++) if ((m & keyCover[k]) != 0) guard |= 1L << lv.Locks[k].Tape;
                for (int i = 0; i < n; i++) if (Held(ext, i) || glueOf[i] >= 0 && (m & (1L << glueOf[i])) != 0) guard |= 1L << i;
                for (int k = 0; k < iceIdx.Count; k++) if (((ice >> (2 * k)) & 3) > 0) iced |= 1L << iceIdx[k];
                return PlanBlast(lv, t, cross, m, guard, iced);
            }
            int Pop(long x) { int c = 0; while (x != 0) { x &= x - 1; c++; } return c; }
            long ThawBy(long ice, long nm, int tape)
            {
                if (iceIdx.Count == 0) return ice;
                string col = lv.Tapes[tape].Color, col2 = lv.Tapes[tape].OutColor;
                for (int k = 0; k < iceIdx.Count; k++)
                {
                    int ti = iceIdx[k];
                    long v = (ice >> (2 * k)) & 3;
                    if (v > 0 && (nm & (1L << ti)) != 0 && (lv.Tapes[ti].Color == col || lv.Tapes[ti].Color == col2)) ice = (ice & ~(3L << (2 * k))) | ((v - 1) << (2 * k));
                }
                return ice;
            }
            (long sp, long cx) Reward(int peeled, int last, long m, long ice, int ext, long sp, long cx)
            {
                int want = ComboReward(peeled);
                for (int w = 0; w < want; w++)
                {
                    if (Pop(sp & m) >= MaxSpecial) break;
                    bool cross = RewardCross(peeled, w);
                    int best = -1, bn = 0, ba = 0, bd = 0;
                    for (int i = 0; i < n; i++)
                    {
                        long bi = 1L << i;
                        if (!candOk[i] || (sp & bi) != 0 || !PeelM(i, m, ice, ext) || (under[i] >= 0 && (m & (1L << under[i])) != 0)) continue;
                        int cnt = PlanM(i, cross, m, ice, ext, sp).Count;
                        if (cnt == 0) continue;
                        int an = 0;
                        foreach (var am in amask) if ((am & bi) != 0 && (m & am) != 0) an = 1;
                        int dd = last < 0 ? 0 : Dist2(lv.Tapes[i], lv.Tapes[last]);
                        if (best < 0 || cnt > bn || (cnt == bn && (an > ba || (an == ba && (dd < bd || (dd == bd && rank[i] < rank[best])))))) { best = i; bn = cnt; ba = an; bd = dd; }
                    }
                    if (best < 0) continue;
                    sp |= 1L << best;
                    if (cross) cx |= 1L << best;
                }
                return (sp, cx);
            }
            long sp0 = 0, cx0 = 0;
            for (int i = 0; i < n && i < st.Special.Length; i++) if (st.Special[i] && st.Active[i]) { sp0 |= 1L << i; if (st.IsCross(i)) cx0 |= 1L << i; }
            var startKey = (Mask(st), st.Ice != null ? IcePack(st.Ice) : 0L, ext0, sp0, cx0);
            var prev = new Dictionary<(long, long, int, long, long), ((long, long, int, long, long) from, int tap)> { [startKey] = ((-1, -1, 0, 0, 0), -1) };
            var q = new Queue<(long, long, int, long, long)>();
            q.Enqueue(startKey);
            bool Push((long, long, int, long, long) from, (long m, long i, int e, long s, long c) nk, int tap, out List<int> found)
            {
                found = null;
                if (prev.ContainsKey(nk)) return false;
                prev[nk] = (from, tap);
                if (WonM(nk.m))
                {
                    found = new List<int>();
                    for (var k = nk; prev[k].from.Item1 != -1; k = prev[k].from) found.Add(prev[k].tap);
                    found.Reverse();
                    return true;
                }
                q.Enqueue(nk);
                return false;
            }
            while (q.Count > 0)
            {
                var key = q.Dequeue();
                long m = key.Item1, ice = key.Item2, spm = key.Item4, cxm = key.Item5;
                int ext = key.Item3;
                for (int z = 0; z < nz; z++)
                    if (((ext >> z) & 1) == 0 && (m & zipBlock[z]) == 0 && Push(key, (m, ice, ext | (1 << z), spm, cxm), 10000 + z, out var fz)) return fz;
                for (int sI = 0; sI < ns; sI++)
                {
                    var sp = lv.Spools[sI];
                    int pr = Prog(ext, sI);
                    if (pr >= sp.StitchAt.Count || (m & dockBlock[sI]) != 0) continue;
                    int nx2 = pr, st0 = pr == 0 ? 0 : sp.StitchAt[pr - 1] + 1;
                    for (int i = st0; i < sp.Path.Count; i++)
                    {
                        if ((m & pathBlock[sI][i]) != 0) break;
                        if (nx2 < sp.StitchAt.Count && sp.StitchAt[nx2] == i) nx2++;
                    }
                    if (nx2 > pr && Push(key, (m, ice, (ext & ~(7 << (4 + 3 * sI))) | (nx2 << (4 + 3 * sI)), spm, cxm), 20000 + sI, out var fs)) return fs;
                }
                if (prev.Count > cap) return null;
                foreach (int act in acts)
                {
                    int t = act % n;
                    if ((m & (1L << t)) == 0 || (m & block[t]) != 0 || IceOf(ice, t) > 0 || lv.Tapes[t].Folded || Held(ext, t)) continue;
                    if ((spm & (1L << t)) != 0)
                    {
                        // özel bandın kendisi buzu düşürmez, söktükleri düşürür
                        if (act >= n) continue;
                        var plan = PlanM(t, (cxm & (1L << t)) != 0, m, ice, ext, spm);
                        long rmB = 0, icB = 0;
                        for (int k = 0; k < plan.Count; k++) if (plan.Ice[k]) icB |= 1L << plan.Tapes[k]; else rmB |= 1L << plan.Tapes[k];
                        long bi2 = ice;
                        for (int k = 0; k < iceIdx.Count; k++)
                            if ((icB & (1L << iceIdx[k])) != 0) { long v = (bi2 >> (2 * k)) & 3; bi2 = (bi2 & ~(3L << (2 * k))) | ((v - 1) << (2 * k)); }
                        long gone = rmB | (1L << t);
                        long bm = m & ~gone;
                        for (int j = 0; j < n; j++) if ((rmB & (1L << j)) != 0) bi2 = ThawBy(bi2, bm, j);
                        if (Push(key, (bm, bi2, ext, spm & ~gone, cxm & ~gone), t, out var fb)) return fb;
                        if (prev.Count > cap) return null;
                        continue;
                    }
                    long nm = m, ni = ice;
                    int cur = t, co = act / n, cnt = 0, last = t;
                    while (cur >= 0)
                    {
                        nm &= ~(1L << cur); cnt++; last = cur;
                        if (iceIdx.Count > 0)
                        {
                            ni = ThawBy(ni, nm, cur);
                            for (int k = 0; k < iceIdx.Count; k++) if ((nm & (1L << iceIdx[k])) == 0) ni &= ~(3L << (2 * k)); // sökülenin buzu sıfır
                        }
                        int nx = -1, no = 0;
                        foreach (int jj0 in next[cur + n * co])
                        {
                            int jj = jj0 < 0 ? -1 - jj0 : jj0;
                            int j = jj % n;
                            if ((nm & (1L << j)) == 0) continue;
                            if (jj0 < 0) break;
                            if ((spm & (1L << j)) == 0 && lv.Tapes[j].Color == lv.Tapes[cur].OutColor && (nm & block[j]) == 0 && IceOf(ni, j) == 0 && !Held(ext, j)) { nx = j; no = jj / n; }
                            break;
                        }
                        cur = nx; co = no;
                    }
                    long nsp = spm, ncx = cxm;
                    if (cnt >= 3 && !WonM(nm)) (nsp, ncx) = Reward(cnt, last, nm, ni, ext, spm, cxm);
                    // ters yön: ~t; fermuar 10000 + z, makara 20000 + s
                    if (Push(key, (nm, ni, ext, nsp, ncx), act < n ? t : ~t, out var ft)) return ft;
                    if (prev.Count > cap) return null;
                }
            }
            return null;
        }

        /// <summary>
        /// A3.1 taşlı bölüm çözücüsü: kural motorunun kendisiyle (Tap/Unzip/Wind) en kısa yol BFS. Anahtar: aktif + buz + özel + fermuar
        /// + makara + taş HP. Yol kodları Solve ile aynı (t, ~t, 10000+z, 20000+s). Hamle sınırı yok sayılır.
        /// </summary>
        public static List<int> SolveState(TapeLevel lv, TapeState st, int cap = 600000)
        {
            var free = Unlimited(lv);
            string Key(TapeState s)
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < s.Active.Length; i++) sb.Append(s.Active[i] ? (s.Special[i] ? (s.Cross[i] ? 'X' : 'S') : (char)('a' + Math.Min(9, s.Ice[i]))) : '.');
                foreach (var z in s.Zip) sb.Append(z ? 'z' : 'Z');
                foreach (var p in s.Spool) sb.Append((char)('0' + p));
                foreach (var h in s.StoneHp) sb.Append((char)('0' + h));
                return sb.ToString();
            }
            var start = st.Clone(); start.Used = 0;
            var q = new Queue<TapeState>();
            var prev = new Dictionary<string, (string from, int act)>();
            string k0 = Key(start);
            prev[k0] = (null, 0);
            q.Enqueue(start);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                string ck = Key(cur);
                var tries = new List<int>();
                for (int t = 0; t < lv.Tapes.Count; t++)
                {
                    if (!cur.Active[t]) continue;
                    tries.Add(t);
                    if (lv.Tapes[t].Bidir) tries.Add(~t);
                }
                for (int z = 0; z < lv.Zippers.Count; z++) tries.Add(10000 + z);
                for (int sp = 0; sp < lv.Spools.Count; sp++) tries.Add(20000 + sp);
                foreach (int act in tries)
                {
                    var nx = cur.Clone();
                    bool ok = act >= 20000 ? Wind(free, nx, act - 20000) >= 0 : act >= 10000 ? Unzip(free, nx, act - 10000)
                        : Tap(free, nx, act < 0 ? ~act : act, act < 0) != null;
                    if (!ok) continue;
                    string nk = Key(nx);
                    if (prev.ContainsKey(nk)) continue;
                    prev[nk] = (ck, act);
                    if (Won(free, nx))
                    {
                        var path = new List<int>();
                        for (string kk = nk; prev[kk].from != null; kk = prev[kk].from) path.Add(prev[kk].act);
                        path.Reverse();
                        return path;
                    }
                    if (prev.Count > cap) return null;
                    q.Enqueue(nx);
                }
            }
            return null;
        }

        private static readonly Dictionary<TapeLevel, TapeLevel> FreeCache = new Dictionary<TapeLevel, TapeLevel>();

        private static TapeLevel Unlimited(TapeLevel lv)
        {
            if (FreeCache.TryGetValue(lv, out var f)) return f;
            f = new TapeLevel { Id = lv.Id, Cols = lv.Cols, Rows = lv.Rows, Moves = -1, Animals = lv.Animals, Kinds = lv.Kinds, Tapes = lv.Tapes, Locks = lv.Locks, Zippers = lv.Zippers, Spools = lv.Spools, Mask = lv.Mask, Mode = lv.Mode, TimeLimit = lv.TimeLimit, Stones = lv.Stones };
            FreeCache[lv] = f;
            return f;
        }

        private static long Mask(TapeState st)
        {
            long m = 0;
            for (int i = 0; i < st.Active.Length; i++) if (st.Active[i]) m |= 1L << i;
            return m;
        }

        private static TapeState FromMask(TapeLevel lv, long m)
        {
            var st = NewGame(lv);
            for (int i = 0; i < st.Active.Length; i++) st.Active[i] = (m & (1L << i)) != 0;
            for (int a = 0; a < lv.Animals.Count; a++) st.Rescued[a] = Top(lv, st, lv.Animals[a]) < 0;
            return st;
        }

        public static int IndexOf(TapeLevel lv, string id) { id = id?.TrimEnd('<'); return lv.Tapes.FindIndex(t => t.Id == id); }

        /// <summary>Bandın hemen altındaki çift kat (aynı hücreler, katman −1, "under"); yoksa −1.</summary>
        public static int UnderOf(TapeLevel lv, int top)
        {
            var t = lv.Tapes[top];
            for (int j = 0; j < lv.Tapes.Count; j++)
            {
                var u = lv.Tapes[j];
                if (j == top || !u.Under || u.Layer != t.Layer - 1 || u.Len != t.Len || u.Dir.x != 0 != (t.Dir.x != 0)) continue;
                bool same = true;
                for (int k = 0; k < t.Len && same; k++) same = Covers(u, t.Cell(k));
                if (same) return j;
            }
            return -1;
        }

        /// <summary>Hücreyi örten aktif bant sayısı (mimik: 2+'dan 1'e inince heyecan).</summary>
        public static int CoverCount(TapeLevel lv, TapeState st, TCell c)
        {
            int n = 0;
            for (int i = 0; i < lv.Tapes.Count; i++) if (st.Active[i] && Covers(lv.Tapes[i], c)) n++;
            return n;
        }

        // ---- JSON ------------------------------------------------------------------------------------------------------------------
        /// <summary>Levels.json: bölüm dizisi (ChatGPT şeması) ya da {"levels":[…]}; isteğe bağlı "solution":["a","b"].</summary>
        public static List<TapeLevel> Parse(string json)
        {
            var list = new List<TapeLevel>();
            object root = MiniJson.Parse(json);
            if (root is Dictionary<string, object> d0 && d0.TryGetValue("levels", out var lv0)) root = lv0;
            if (!(root is List<object> arr)) return list;
            foreach (var o in arr)
            {
                if (!(o is Dictionary<string, object> d)) continue;
                var lv = new TapeLevel { Id = I(d, "id", list.Count + 1), Cols = I(d, "cols", 6), Rows = I(d, "rows", 8) };
                lv.Moves = d.TryGetValue("moves", out var mv) && mv != null ? Convert.ToInt32(mv) : -1;
                if (d.TryGetValue("animals", out var an) && an is List<object> al)
                    foreach (var a in al)
                        if (a is Dictionary<string, object> ad)
                        {
                            lv.Animals.Add(new TCell(I(ad, "x", 0), I(ad, "y", 0)));
                            lv.Kinds.Add(ad.TryGetValue("kind", out var kv) && kv is string ks ? ks : "penguin");
                        }
                if (d.TryGetValue("tapes", out var tp) && tp is List<object> tl)
                    foreach (var t in tl)
                    {
                        if (!(t is Dictionary<string, object> td)) continue;
                        string dir = td.TryGetValue("dir", out var dv) ? (string)dv : "up";
                        lv.Tapes.Add(new TapeDef
                        {
                            Id = td.TryGetValue("id", out var iv) ? Convert.ToString(iv) : "t" + lv.Tapes.Count,
                            Color = td.TryGetValue("color", out var cv) ? (string)cv : "red",
                            X = I(td, "x", 0), Y = I(td, "y", 0), Len = Math.Max(1, I(td, "len", 2)), Layer = I(td, "layer", 1),
                            DirName = dir, Dir = DirOf(dir),
                            Under = td.TryGetValue("under", out var uv) && uv is bool ub && ub,
                            Ice = I(td, "ice", 0),
                            Split = td.TryGetValue("split", out var spv) ? spv as string : null,
                            Bidir = td.TryGetValue("bidir", out var bdv) && bdv is bool bdb && bdb,
                            Folded = td.TryGetValue("folded", out var fov) && fov is bool fob && fob,
                            Glue = td.TryGetValue("glue", out var glv) ? glv as string : null,
                            Color2 = td.TryGetValue("color2", out var c2v) ? c2v as string : null,
                        });
                    }
                if (d.TryGetValue("solution", out var so) && so is List<object> sl) foreach (var s in sl) lv.Solution.Add(Convert.ToString(s));
                // "mask": 8 satır, yukarıdan aşağıya (y = Rows-1 … 0), "1" aktif "0" su.
                if (d.TryGetValue("mask", out var mk) && mk is List<object> ml && ml.Count == lv.Rows)
                {
                    lv.Mask = new bool[lv.Cols * lv.Rows];
                    for (int r = 0; r < lv.Rows; r++)
                    {
                        string row = Convert.ToString(ml[r]);
                        int y = lv.Rows - 1 - r;
                        for (int x = 0; x < lv.Cols; x++) lv.Mask[y * lv.Cols + x] = x < row.Length && row[x] == '1';
                    }
                }
                if (d.TryGetValue("locks", out var lkv) && lkv is List<object> lkl)
                    foreach (var o2 in lkl)
                    {
                        if (!(o2 is Dictionary<string, object> ld)) continue;
                        var lk = new TapeLock
                        {
                            Id = ld.TryGetValue("id", out var li) ? Convert.ToString(li) : "L" + (lv.Locks.Count + 1),
                            Style = ld.TryGetValue("style", out var ls) && ls is string lss ? lss : "gold",
                            Tape = IndexOf(lv, ld.TryGetValue("tape", out var lt) ? Convert.ToString(lt) : null),
                            At = Cell(ld, "at"), Key = Cell(ld, "key"),
                        };
                        if (lk.Tape >= 0) lv.Locks.Add(lk);
                    }
                if (d.TryGetValue("zippers", out var zpv) && zpv is List<object> zpl)
                    foreach (var o3 in zpl)
                    {
                        if (!(o3 is Dictionary<string, object> zd) || !(zd.TryGetValue("tapes", out var zt) && zt is List<object> ztl && ztl.Count == 2)) continue;
                        string zdir = zd.TryGetValue("dir", out var zdv) && zdv is string zds ? zds : "right";
                        var zp = new TapeZipper
                        {
                            Id = zd.TryGetValue("id", out var zi) ? Convert.ToString(zi) : "Z" + (lv.Zippers.Count + 1),
                            A = IndexOf(lv, Convert.ToString(ztl[0])), B = IndexOf(lv, Convert.ToString(ztl[1])), DirName = zdir, Dir = DirOf(zdir),
                        };
                        if (zp.A >= 0 && zp.B >= 0) lv.Zippers.Add(zp);
                    }
                if (d.TryGetValue("spools", out var spv2) && spv2 is List<object> spl)
                    foreach (var o4 in spl)
                    {
                        if (!(o4 is Dictionary<string, object> sd)) continue;
                        var sp = new TapeSpool
                        {
                            Id = sd.TryGetValue("id", out var si) ? Convert.ToString(si) : "S" + (lv.Spools.Count + 1),
                            Layer = I(sd, "layer", 1), Dock = Cell(sd, "dock"),
                        };
                        if (sd.TryGetValue("path", out var pv) && pv is List<object> pl)
                            foreach (var c in pl) if (c is List<object> cl && cl.Count >= 2) sp.Path.Add(new TCell(Convert.ToInt32(cl[0]), Convert.ToInt32(cl[1])));
                        if (sd.TryGetValue("stitches", out var stv) && stv is List<object> stl)
                            foreach (var o5 in stl)
                                if (o5 is Dictionary<string, object> std)
                                {
                                    int ti = IndexOf(lv, std.TryGetValue("tape", out var tt) ? Convert.ToString(tt) : null);
                                    if (ti >= 0) { sp.StitchAt.Add(I(std, "index", 0)); sp.StitchTape.Add(ti); }
                                }
                        if (sp.Path.Count > 0 && sp.StitchAt.Count > 0) lv.Spools.Add(sp);
                    }
                if (d.TryGetValue("stones", out var stnv) && stnv is List<object> stnl)
                    foreach (var o6 in stnl)
                    {
                        if (!(o6 is Dictionary<string, object> sd2)) continue;
                        var sn = new TapeStone
                        {
                            Id = sd2.TryGetValue("id", out var sni) ? Convert.ToString(sni) : "s" + lv.Stones.Count,
                            Kind = sd2.TryGetValue("kind", out var snk) && snk is string snks ? snks : "aqua",
                            Cell = new TCell(I(sd2, "x", 0), I(sd2, "y", 0)),
                            Animal = sd2.TryGetValue("animalIndex", out var sna) && sna != null ? Convert.ToInt32(sna) : -1,
                            Required = !(sd2.TryGetValue("required", out var snr) && snr is bool snrb && !snrb),
                        };
                        lv.Stones.Add(sn);
                    }
                if (d.TryGetValue("shape", out var sh) && sh is string shs) lv.Shape = shs;
                if (d.TryGetValue("tip", out var tp2) && tp2 is string tps && tps.Length > 0) lv.Tip = tps;
                if (d.TryGetValue("mode", out var md) && md is string mds) lv.Mode = mds;
                if (d.TryGetValue("timeLimit", out var tlim) && tlim != null) lv.TimeLimit = Convert.ToSingle(tlim, System.Globalization.CultureInfo.InvariantCulture);
                list.Add(lv);
            }
            return list;
        }

        private static TCell Cell(Dictionary<string, object> d, string k) =>
            d.TryGetValue(k, out var v) && v is List<object> l && l.Count >= 2 ? new TCell(Convert.ToInt32(l[0]), Convert.ToInt32(l[1])) : new TCell(-1, -1);

        private static int I(Dictionary<string, object> d, string k, int def) => d.TryGetValue(k, out var v) && v != null ? Convert.ToInt32(v) : def;
    }
}
