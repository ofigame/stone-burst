using System;
using System.Collections.Generic;

namespace KatKat.Core.Swipe
{
    /// <summary>
    /// Master V2 kaydırma modu kural motoru (01_CORE, 02_SPECIALS, 03_OBSTACLES; A2–A3). Saf C#, Unity'den bağımsız,
    /// deterministik: aynı bölüm + deneme + girdi listesi her zaman aynı sonucu verir. Sıra:
    /// Swap → Validate → ResolveMatches → ResolveSpecialQueue → Damage → Collect → Gravity → Refill → CascadeScan → Evaluate.
    /// Geçersiz swap hamle tüketmez; geçerli hamlede önce sayaç düşer sonra çözülür; zincirleme ücretsizdir (50 dalga
    /// güvenlik sınırı); önce tüm hedefler (son hamlede kazanma öncelikli), sonra hamle = 0 kayıp; kararlı tahtada hamle
    /// yoksa taşlar karıştırılır (engel, buzlu taş ve özel sabit, hamle tüketmez).
    /// A3: avcı (2×2), yıldırım (enerji), girdap (şarj), 21 birleşim; çelik, buz örtüsü, buzlu kasa, hazine, 2×2 kafes.
    /// </summary>
    public sealed partial class SwEngine
    {
        public const int MaxWaves = 50;
        public const int ScoreStone = 10, ScoreObstacle = 20, ScoreSpecial = 30;
        public const int EnergyForLightning = 4, ChargeForVortex = 3, VortexWaves = 3;
        public const string ColorOrder = "RWBPT";

        public SwLevel Level { get; }
        public int Rows { get; }
        public int Cols { get; }
        public SwCell[,] Cells { get; private set; }
        public List<SwGoal> Goals { get; private set; }
        public int MovesLeft { get; private set; }
        public int Score { get; private set; }
        public SwResult Result { get; private set; }
        public int Turns { get; private set; }
        /// <summary>Yıldırım enerjisi (0..3); 4'te yıldırım oluşur. Yalnız bölümde yıldırım açıkken dolar.</summary>
        public int Energy { get; private set; }
        /// <summary>Girdap şarjı (0..2); 3'te girdap oluşur.</summary>
        public int Charge { get; private set; }
        /// <summary>Güvenlik sınırı aşımı ve benzeri hata kayıtları (normal tasarımda boş kalmalı).</summary>
        public List<string> Errors { get; } = new List<string>();

        /// <summary>Çok aşamalı görevde geçerli aşama (0 tabanlı).</summary>
        public int Phase { get; private set; }

        // ---- A4 çevre katmanı (04_PHYSICS): taş refill ile yarışmayan zemin kanal grafiği ----
        public const int CellCapacity = 4, MaxSubSteps = 32;
        public bool HasEnv => _chan != null;
        private bool[,] _chan, _rock;
        private int[,] _amt;
        private char[,] _mat;
        private SwPos[] _src;
        private char[] _srcMat;
        private int[] _srcLeft, _srcRate;
        private bool[,] _outlet;
        private int _envTicks;
        /// <summary>Çıkışa ulaşan (tüketilen) birimler: su, kum, lav.</summary>
        public int CollectedWater { get; private set; }
        public int CollectedSand { get; private set; }
        public int CollectedLava { get; private set; }
        /// <summary>Lav-su 1:1 karşılaşmasında tüketilen toplam birim (iki malzeme birlikte).</summary>
        public int Drained { get; private set; }
        /// <summary>Başlangıç toplam hacmi: kaynak kapasiteleri toplamı (korunum testi).</summary>
        public int EnvTotal { get; private set; }
        public List<(SwPos Entry, SwPos Exit)> Portals { get; private set; } = new List<(SwPos, SwPos)>();
        /// <summary>A6 konveyör yönleri (yalnız 1. aşama); null = yok.</summary>
        private char[,] _conv;
        public char ConveyorAt(int r, int c) => _conv == null ? '.' : _conv[r, c];
        public bool HasConveyor => _conv != null;
        /// <summary>Bekleyen varil patlamaları (HP0 olan variller; dalga içinde özel kuyruğundan sonra).</summary>
        private readonly List<(SwPos P, int Fire, int Delay)> _blasts = new List<(SwPos, int, int)>();

        public int AmountAt(int r, int c) => _amt == null ? 0 : _amt[r, c];
        public char MatAt(int r, int c) => _mat == null ? '\0' : _mat[r, c];
        public bool ChannelAt(int r, int c) => _chan != null && _chan[r, c];
        public bool RockAt(int r, int c) => _rock != null && _rock[r, c];
        /// <summary>Kanal hücresinden malzeme geçebilir mi (kaya, engel, kapalı geçit yok). Tıkanma ipucu için.</summary>
        public bool ChannelOpen(int r, int c) => _chan != null && Open(r, c);
        public bool OutletAt(int r, int c) => _outlet != null && _outlet[r, c];
        /// <summary>Level Art W02/W03: su çarkı / seviye göstergesi hücresi (içinden geçen birimi sayar).</summary>
        public bool WheelAt(int r, int c) => _wheel != null && _wheel[r, c];
        /// <summary>Kanal geçidi: çark/gösterge tamamlanana dek kapalı (akış yok).</summary>
        public bool GateAt(int r, int c) => _gateCell != null && _gateCell[r, c];
        public bool GatesOpen => _gatesOpen;
        /// <summary>Çarktan geçen toplam birim.</summary>
        public int WheelCount { get; private set; }
        private bool[,] _wheel, _gateCell;
        private bool _gatesOpen;
        public int SourceCount => _src?.Length ?? 0;
        public SwPos SourcePos(int i) => _src[i];
        public char SourceMat(int i) => _srcMat[i];
        public int SourceLeft(int i) => _srcLeft[i];

        /// <summary>Korunum: kaynakta kalan + kanaldaki + çıkışa ulaşan + lav-su tüketimi = başlangıç toplamı.</summary>
        public int EnvBalance()
        {
            if (!HasEnv) return 0;
            int s = CollectedWater + CollectedSand + CollectedLava + Drained;
            foreach (var x in _srcLeft) s += x;
            for (int r = 0; r < Rows; r++) for (int c = 0; c < Cols; c++) s += _amt[r, c];
            return s;
        }

        private SwRng _rng;
        private int _nextId = 1, _nextGroup = 1;

        public SwEngine(SwLevel level, int attempt = 0)
        {
            Level = level ?? throw new ArgumentNullException(nameof(level));
            Rows = level.Rows; Cols = level.Cols;
            MovesLeft = level.Moves;
            Goals = new List<SwGoal>();
            int tankGoal = 0;
            foreach (var g in level.Goals) Goals.Add(new SwGoal { Kind = g.Kind, Color = g.Color, Target = g.Target, Remaining = g.Target, Index = g.Kind == SwGoalKind.Tank ? tankGoal++ : 0 });
            if (level.Tanks.Count > 0)
            {
                _tankVol = new int[level.Tanks.Count]; _tankOpen = new bool[level.Tanks.Count];
                for (int i = 0; i < _tankVol.Length; i++) _tankVol[i] = level.Tanks[i].Capacity;
            }
            _void = BuildMask(level.Mask);
            InitPipe(level);
            Cells = BuildInitial(level, level.Grid, level.Seed);
            _rng = new SwRng(level.Seed * 7919 + attempt * 104729 + 17);
            Portals = new List<(SwPos, SwPos)>(level.Portals);
            InitEnv(level);
            if (level.Conveyor != null)
            {
                _conv = new char[Rows, Cols];
                for (int r = 0; r < Rows; r++) for (int c = 0; c < Cols; c++) _conv[r, c] = level.Conveyor[r][c];
            }
        }

        private void InitEnv(SwLevel lv)
        {
            if (lv.Env == null) return;
            _chan = new bool[Rows, Cols]; _rock = new bool[Rows, Cols]; _amt = new int[Rows, Cols]; _mat = new char[Rows, Cols]; _outlet = new bool[Rows, Cols];
            var src = new List<SwPos>(); var mats = new List<char>(); var left = new List<int>(); var rate = new List<int>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    char ch = lv.Env[r][c];
                    if (ch == '.') continue;
                    _chan[r, c] = true;
                    if (ch == 'o') _outlet[r, c] = true;
                    if (ch == 'h') { _wheel ??= new bool[Rows, Cols]; _wheel[r, c] = true; }
                    if (ch == 'x') { _gateCell ??= new bool[Rows, Cols]; _gateCell[r, c] = true; }
                    if (ch == 'w' || ch == 's' || ch == 'l')
                    {
                        src.Add(new SwPos(r, c)); mats.Add(ch);
                        left.Add(src.Count - 1 < lv.SourceCaps.Count ? lv.SourceCaps[src.Count - 1] : ch == 'w' ? lv.CapWater : ch == 's' ? lv.CapSand : lv.CapLava);
                        rate.Add(ch == 'w' ? lv.RateWater : ch == 's' ? lv.RateSand : lv.RateLava);
                    }
                }
            _src = src.ToArray(); _srcMat = mats.ToArray(); _srcLeft = left.ToArray(); _srcRate = rate.ToArray();
            EnvTotal = 0; foreach (var x in _srcLeft) EnvTotal += x;
        }

        private SwEngine(SwEngine o)
        {
            Level = o.Level; Rows = o.Rows; Cols = o.Cols;
            Cells = (SwCell[,])o.Cells.Clone();
            Goals = new List<SwGoal>();
            foreach (var g in o.Goals) Goals.Add(g.Copy());
            MovesLeft = o.MovesLeft; Score = o.Score; Result = o.Result; Turns = o.Turns; Energy = o.Energy; Charge = o.Charge;
            _rng = o._rng.Clone(); _nextId = o._nextId; _nextGroup = o._nextGroup;
            Phase = o.Phase; Portals = o.Portals; _conv = o._conv; _void = o._void; _islands = o._islands;
            if (o._tankVol != null) { _tankVol = (int[])o._tankVol.Clone(); _tankOpen = (bool[])o._tankOpen.Clone(); }
            if (o._tapHp != null) { _tapHp = (int[])o._tapHp.Clone(); _tapTrig = o._tapTrig; _tapCell = o._tapCell; _tapDist = o._tapDist; _tapLevel = o._tapLevel; PipeLength = o.PipeLength; }
            if (o._chan != null)
            {
                _chan = o._chan; _outlet = o._outlet; _src = o._src; _srcMat = o._srcMat; _srcRate = o._srcRate;
                _rock = (bool[,])o._rock.Clone(); _amt = (int[,])o._amt.Clone(); _mat = (char[,])o._mat.Clone(); _srcLeft = (int[])o._srcLeft.Clone();
                _wheel = o._wheel; _gateCell = o._gateCell; _gatesOpen = o._gatesOpen; WheelCount = o.WheelCount;
                _envTicks = o._envTicks; CollectedWater = o.CollectedWater; CollectedSand = o.CollectedSand; CollectedLava = o.CollectedLava; Drained = o.Drained; EnvTotal = o.EnvTotal;
            }
        }

        public SwEngine Clone() => new SwEngine(this);

        /// <summary>Arama kopyası (bot): dolum RNG ayrı tohumla; gelecekteki dolumları görmez.</summary>
        public SwEngine CloneForSearch(int salt) { var e = new SwEngine(this); e._rng = new SwRng(salt * 92821 + Turns); return e; }

        public int Stars
        {
            get
            {
                int s = 0;
                for (int i = 0; i < 3; i++) if (Score >= Level.Stars[i]) s = i + 1;
                return Result == SwResult.Win ? Math.Max(1, s) : s; // kazanma en az 1 yıldız
            }
        }

        /// <summary>Yıldız çubuğu ilerlemesi 0..1 (3. yıldız eşiğine göre).</summary>
        public float Progress => Level.Stars[2] <= 0 ? 0f : Math.Min(1f, Score / (float)Level.Stars[2]);

        public bool InBounds(SwPos p) => p.R >= 0 && p.R < Rows && p.C >= 0 && p.C < Cols;
        public SwCell At(SwPos p) => Cells[p.R, p.C];
        public bool AllGoalsDone { get { foreach (var g in Goals) if (g.Remaining > 0) return false; return true; } }

        public static SwGoalKind GoalKindOf(SwObstacle o) => o switch
        {
            SwObstacle.Wood => SwGoalKind.Wood,
            SwObstacle.Steel => SwGoalKind.Steel,
            SwObstacle.IceCrate => SwGoalKind.IceCrate,
            SwObstacle.Cage => SwGoalKind.Cage,
            SwObstacle.Chest => SwGoalKind.Chest,
            SwObstacle.Barrel => SwGoalKind.Barrel,
            SwObstacle.Door => SwGoalKind.Door,
            SwObstacle.Energy => SwGoalKind.Energy,
            SwObstacle.Gear => SwGoalKind.Gear,
            _ => SwGoalKind.Color,
        };

        /// <summary>Kafes bloğunun sol-üst hücresi (2×2 kafes ya da Level Art dikdörtgen kapı/kafes 'G').</summary>
        public SwPos CageOrigin(SwPos p)
        {
            int g = Cells[p.R, p.C].Group;
            int r = p.R, c = p.C;
            while (r > 0 && Cells[r - 1, c].Obstacle == SwObstacle.Cage && Cells[r - 1, c].Group == g) r--;
            while (c > 0 && Cells[r, c - 1].Obstacle == SwObstacle.Cage && Cells[r, c - 1].Group == g) c--;
            return new SwPos(r, c);
        }

        /// <summary>Kafes bloğunun boyu (satır, sütun); sol-üst hücreden.</summary>
        public (int rows, int cols) CageSize(SwPos o)
        {
            int g = Cells[o.R, o.C].Group, h = 1, w = 1;
            while (o.R + h < Rows && Cells[o.R + h, o.C].Obstacle == SwObstacle.Cage && Cells[o.R + h, o.C].Group == g) h++;
            while (o.C + w < Cols && Cells[o.R, o.C + w].Obstacle == SwObstacle.Cage && Cells[o.R, o.C + w].Group == g) w++;
            return (h, w);
        }

        private static int Rank(SwSpecial s) => s switch
        {
            SwSpecial.RocketH => 0, SwSpecial.RocketV => 0, SwSpecial.Bomb => 1, SwSpecial.Prism => 2,
            SwSpecial.Hunter => 3, SwSpecial.Lightning => 4, SwSpecial.Vortex => 5, _ => -1,
        };

        private static bool IsRocket(SwSpecial s) => s == SwSpecial.RocketH || s == SwSpecial.RocketV;

        // ---- başlangıç tahtası ---------------------------------------------------------------------------------------

        private SwCell FixedCell(SwLevel lv, char ch)
        {
            switch (ch)
            {
                case 'k': return new SwCell { Obstacle = SwObstacle.Wood, Hp = lv.HpWood, Id = _nextId++ };
                case 'K': return new SwCell { Obstacle = SwObstacle.Wood, Hp = 2, Id = _nextId++ };
                case 's': return new SwCell { Obstacle = SwObstacle.Steel, Hp = lv.HpSteel, Id = _nextId++ };
                case 'c': return new SwCell { Obstacle = SwObstacle.IceCrate, Hp = lv.HpIceCrate, Id = _nextId++ };
                case 'j': return new SwCell { Obstacle = SwObstacle.Chest, Hp = lv.HpChest, Id = _nextId++ };
                case 'g': return new SwCell { Obstacle = SwObstacle.Cage, Hp = lv.HpCage, Id = _nextId++ };
                case 'G': return new SwCell { Obstacle = SwObstacle.Cage, Hp = lv.HpCage, Id = _nextId++, Key = 9 }; // Level Art: 1×2 kilitli kapı (dikey)
                case 'v': return new SwCell { Obstacle = SwObstacle.Barrel, Hp = lv.HpBarrel, Id = _nextId++ };
                case 'd': return new SwCell { Obstacle = SwObstacle.Door, Hp = 1, Key = 1, Id = _nextId++ };
                case 'D': return new SwCell { Obstacle = SwObstacle.Door, Hp = 1, Key = 2, Id = _nextId++ };
                case 'n':
                {
                    char col = _energyIdx < lv.EnergyColors.Length ? lv.EnergyColors[_energyIdx] : '.';
                    _energyIdx++;
                    return new SwCell { Obstacle = SwObstacle.Energy, Hp = lv.HpEnergy, Color = col == '.' ? '\0' : col, Id = _nextId++ };
                }
                case 'q': return new SwCell { Obstacle = SwObstacle.Gear, Hp = lv.HpGear, Key = 1, Id = _nextId++ };
                case 'Q': return new SwCell { Obstacle = SwObstacle.Gear, Hp = lv.HpGear, Key = 2, Id = _nextId++ };
                case 'm': return new SwCell { Obstacle = SwObstacle.Valve, Hp = 1, Key = 1, Id = _nextId++ };
                case 'M': return new SwCell { Obstacle = SwObstacle.Valve, Hp = 1, Key = 2, Id = _nextId++ };
                case 'y': return new SwCell { Color = 'K', Key = 1, Id = _nextId++ };
                case 'Y': return new SwCell { Color = 'K', Key = 2, Id = _nextId++ };
            }
            return default;
        }

        private int _energyIdx;

        private static SwSpecial GridSpecial(char ch) => ch switch
        {
            '>' => SwSpecial.RocketH, '^' => SwSpecial.RocketV, '*' => SwSpecial.Bomb, '@' => SwSpecial.Prism, '%' => SwSpecial.Hunter, '!' => SwSpecial.Lightning, '&' => SwSpecial.Vortex,
            _ => SwSpecial.None,
        };

        /// <summary>2×2 'g' bloklarına ortak kafes kimliği verir.</summary>
        private void GroupCages()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    if (Cells[r, c].Obstacle != SwObstacle.Cage || Cells[r, c].Group != 0) continue;
                    int g = _nextGroup++;
                    if (Cells[r, c].Key == 9)
                    {
                        // Level Art 'G': bitişik 'G' hücreleri tek blok (1×2 kapı, 3×3 kafes …).
                        var st = new Stack<SwPos>(); st.Push(new SwPos(r, c)); Cells[r, c].Group = g;
                        while (st.Count > 0)
                        {
                            var q = st.Pop();
                            foreach (var n in Neighbors(q))
                                if (Cells[n.R, n.C].Obstacle == SwObstacle.Cage && Cells[n.R, n.C].Key == 9 && Cells[n.R, n.C].Group == 0) { Cells[n.R, n.C].Group = g; st.Push(n); }
                        }
                        continue;
                    }
                    for (int dr = 0; dr < 2; dr++)
                        for (int dc = 0; dc < 2; dc++)
                            if (r + dr < Rows && c + dc < Cols && Cells[r + dr, c + dc].Obstacle == SwObstacle.Cage && Cells[r + dr, c + dc].Group == 0 && Cells[r + dr, c + dc].Key != 9) Cells[r + dr, c + dc].Group = g;
                }
        }

        /// <summary>
        /// Bölüm ızgarasından başlangıç tahtası: sabit hücreler aynen, rastgele hücreler ('.', 'i', hazır özel) bölüm
        /// tohumuyla hazır eşleşme oluşturmayacak renklerle. Sonuç eşleşmesiz ve en az bir geçerli hamleli olmalı; 100
        /// denemede bulunamazsa hata (bölüm verisi hatalı).
        /// </summary>
        private SwCell[,] BuildInitial(SwLevel lv, string[] grid, int seed)
        {
            var rng = new SwRng(seed);
            for (int attempt = 0; attempt < 100; attempt++)
            {
                var g = new SwCell[Rows, Cols];
                Cells = g;
                _energyIdx = 0;
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                    {
                        char ch = grid[r][c];
                        if (IsVoid(r, c)) { g[r, c] = SwLevelParser.VoidMechs.IndexOf(ch) >= 0 ? FixedCell(lv, ch) : default; continue; }
                        if ("RWBPT".IndexOf(ch) >= 0) g[r, c] = new SwCell { Color = ch, Id = _nextId++ };
                        else g[r, c] = FixedCell(lv, ch);
                    }
                GroupCages();
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                    {
                        char ch = grid[r][c];
                        if (IsVoid(r, c)) continue;
                        var sp = GridSpecial(ch);
                        if (ch != '.' && ch != 'i' && ch != 'z' && sp == SwSpecial.None) continue;
                        int start = rng.Next(lv.Colors.Length);
                        char pick = lv.Colors[start];
                        for (int k = 0; k < lv.Colors.Length; k++)
                        {
                            char cc = lv.Colors[(start + k) % lv.Colors.Length];
                            g[r, c].Color = cc;
                            if (!MatchAt(new SwPos(r, c))) { pick = cc; break; }
                        }
                        g[r, c] = new SwCell { Color = pick, Special = sp, Id = _nextId++ };
                        if (ch == 'i') { g[r, c].Overlay = SwOverlay.Ice; g[r, c].OverlayHp = lv.HpIce; }
                        if (ch == 'z') { g[r, c].Overlay = SwOverlay.Chain; g[r, c].OverlayHp = lv.HpChain; }
                    }
                if (!AnyMatch() && HasValidMove()) return g;
            }
            throw new InvalidOperationException($"Bölüm {lv.Id}: eşleşmesiz ve hamleli başlangıç tahtası kurulamadı (sabit hücreleri denetle).");
        }

        // ---- eşleşme sorguları ---------------------------------------------------------------------------------------

        /// <summary>Eşleşme rengi: özel taş renksizdir (görselde taş yok); yalnız kaydırma/dokunma/alan ile ateşlenir.</summary>
        private char ColorAt(int r, int c) => r < 0 || r >= Rows || c < 0 || c >= Cols || !Cells[r, c].HasStone || Cells[r, c].IsSpecial || Cells[r, c].IsKey ? '\0' : Cells[r, c].Color;

        /// <summary>p hücresinin taşı yatay/dikey 3'lü ya da 2×2 eşleşmenin parçası mı (buzlu taş da renk olarak sayılır).</summary>
        public bool MatchAt(SwPos p)
        {
            char ch = ColorAt(p.R, p.C);
            if (ch == '\0') return false;
            int h = 1; for (int c = p.C - 1; ColorAt(p.R, c) == ch; c--) h++; for (int c = p.C + 1; ColorAt(p.R, c) == ch; c++) h++;
            if (h >= 3) return true;
            int v = 1; for (int r = p.R - 1; ColorAt(r, p.C) == ch; r--) v++; for (int r = p.R + 1; ColorAt(r, p.C) == ch; r++) v++;
            if (v >= 3) return true;
            for (int dr = -1; dr <= 0; dr++)
                for (int dc = -1; dc <= 0; dc++)
                {
                    int r0 = p.R + dr, c0 = p.C + dc;
                    if (ColorAt(r0, c0) == ch && ColorAt(r0 + 1, c0) == ch && ColorAt(r0, c0 + 1) == ch && ColorAt(r0 + 1, c0 + 1) == ch) return true;
                }
            return false;
        }

        public bool AnyMatch()
        {
            for (int r = 0; r < Rows; r++) for (int c = 0; c < Cols; c++) if (MatchAt(new SwPos(r, c))) return true;
            return false;
        }

        /// <summary>Oyuncunun kaydırabildiği taş: buzsuz taş.</summary>
        private bool Movable(SwPos p) => InBounds(p) && Cells[p.R, p.C].Movable;

        private void SwapCells(SwPos a, SwPos b) { var t = Cells[a.R, a.C]; Cells[a.R, a.C] = Cells[b.R, b.C]; Cells[b.R, b.C] = t; }

        /// <summary>Kararlı tahtada geçerli hamle var mı: özel taş (dokunma geçerli) ya da eşleşme kuran komşu swap.</summary>
        public bool HasValidMove() => FindHint(out _, out _);

        /// <summary>Geçerli bir hamle bulur; özel oluşturanı tercih eder. Yalnız özel taş varsa a = b = özel taş (dokunma).</summary>
        public bool FindHint(out SwPos a, out SwPos b)
        {
            a = b = default;
            bool found = false; int best = -1;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var p = new SwPos(r, c);
                    if (!Movable(p)) continue;
                    for (int d = 0; d < 2; d++)
                    {
                        var q = d == 0 ? new SwPos(r, c + 1) : new SwPos(r + 1, c);
                        if (!Movable(q)) continue;
                        if (Cells[p.R, p.C].IsSpecial || Cells[q.R, q.C].IsSpecial) continue;
                        if (Cells[p.R, p.C].Color == Cells[q.R, q.C].Color) continue;
                        SwapCells(p, q);
                        bool ok = MatchAt(p) || MatchAt(q);
                        int score = ok ? Math.Max(RunScore(p), RunScore(q)) : -1;
                        if (ok && (TapRunTouch(p) || TapRunTouch(q))) score += 100; // kenar borusu: sıradaki vanayı açan hamle önce
                        SwapCells(p, q);
                        if (ok && score > best) { best = score; a = p; b = q; found = true; }
                    }
                }
            if (found) return true;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (Cells[r, c].IsSpecial && Cells[r, c].Movable) { a = b = new SwPos(r, c); return true; }
            return false;
        }

        private int RunScore(SwPos p)
        {
            char ch = ColorAt(p.R, p.C);
            if (ch == '\0') return 0;
            int h = 1; for (int c = p.C - 1; ColorAt(p.R, c) == ch; c--) h++; for (int c = p.C + 1; ColorAt(p.R, c) == ch; c++) h++;
            int v = 1; for (int r = p.R - 1; ColorAt(r, p.C) == ch; r--) v++; for (int r = p.R + 1; ColorAt(r, p.C) == ch; r++) v++;
            int sq = 0;
            if ((Level.Specials & SwSpecialSet.Hunter) != 0)
            for (int dr = -1; dr <= 0; dr++)
                for (int dc = -1; dc <= 0; dc++)
                {
                    int r0 = p.R + dr, c0 = p.C + dc;
                    if (ColorAt(r0, c0) == ch && ColorAt(r0 + 1, c0) == ch && ColorAt(r0, c0 + 1) == ch && ColorAt(r0 + 1, c0 + 1) == ch) sq = 4;
                }
            return Math.Max((h >= 3 ? h : 0) + (v >= 3 ? v : 0), sq);
        }

        // ---- girdiler -------------------------------------------------------------------------------------------------

        private struct FireReq
        {
            public SwPos P;
            public char Target;
            public int Parent, Delay;
            public bool HasPartner;
            public SwPos Partner;
        }

        /// <summary>
        /// Oyuncu a'daki taşı b'ye kaydırdı (b = swap hedefi). Normal swap yeni eşleşme kurmazsa geçersiz: tahta ve hamle
        /// değişmez. Özel taşla swap her zaman geçerlidir; özel taş yeni yerinde ateşlenir. İki özel taş birleşir: merkez
        /// swap hedefi, iki kaynak tüketilir, tek hamle (02_SPECIALS).
        /// </summary>
        public SwTurn Swap(SwPos a, SwPos b)
        {
            var t = new SwTurn { A = a, B = b };
            if (Result != SwResult.Playing || !a.Adjacent(b) || !Movable(a) || !Movable(b)) return Finish(t, false);
            bool sa = Cells[a.R, a.C].IsSpecial, sb = Cells[b.R, b.C].IsSpecial;
            SwapCells(a, b);
            if (!sa && !sb && !MatchAt(a) && !MatchAt(b))
            {
                SwapCells(a, b);
                return Finish(t, false);
            }
            t.Valid = true;
            MovesLeft--;
            Turns++;
            var fires = new List<FireReq>();
            // Özel taş artık karşı hücrede: a'daki özel b'de, b'deki özel a'da. Prizma takas edilen normal rengi siler.
            if (sa && sb) fires.Add(new FireReq { P = b, Parent = -1, HasPartner = true, Partner = a });
            else if (sa) fires.Add(new FireReq { P = b, Target = Cells[a.R, a.C].Color, Parent = -1 });
            else if (sb) fires.Add(new FireReq { P = a, Target = Cells[b.R, b.C].Color, Parent = -1 });
            int matchWaves = Resolve(t, b, a, fires);
            matchWaves += ConveyorStep(t);
            TankStep(t);
            PipeStep(t);
            EnvTick(t);
            CreateCharged(t, matchWaves);
            return Finish(t, true);
        }

        /// <summary>Özel taşa dokunma: geçerli, bir hamle.</summary>
        public SwTurn Tap(SwPos p)
        {
            var t = new SwTurn { A = p, B = p, IsTap = true };
            if (Result != SwResult.Playing || !InBounds(p) || !Cells[p.R, p.C].IsSpecial || !Cells[p.R, p.C].Movable) return Finish(t, false);
            t.Valid = true;
            MovesLeft--;
            Turns++;
            int matchWaves = Resolve(t, p, p, new List<FireReq> { new FireReq { P = p, Parent = -1 } });
            matchWaves += ConveyorStep(t);
            TankStep(t);
            PipeStep(t);
            EnvTick(t);
            CreateCharged(t, matchWaves);
            return Finish(t, true);
        }

        // ---- güçlendiriciler (D4: çekiç, bomba, prizma, swap; kullanıcı 2026-12-13 "işlevsel yapalım") ------------------

        /// <summary>
        /// Güçlendirici kullanımı: hamle harcamaz. Çekiç: tek hücre (taş kırılır, engel/örtü/kaya bir darbe alır, özel taş
        /// ateşlenir). Bomba: normal taşta 3×3 bomba patlaması. Prizma: normal taşın rengindeki bütün taşlar. Swap: bitişik iki
        /// taşı eşleşme şartı olmadan yer değiştirir. Geçersiz hedefte tahta değişmez (Valid=false).
        /// </summary>
        public SwTurn UseBooster(SwBooster kind, SwPos p, SwPos q)
        {
            var t = new SwTurn { A = p, B = kind == SwBooster.Swap ? q : p, IsTap = kind != SwBooster.Swap, Booster = kind };
            if (Result != SwResult.Playing || !InBounds(p) || IsVoid(p.R, p.C)) return Finish(t, false);
            var cell = Cells[p.R, p.C];
            bool plain = cell.HasStone && !cell.IsSpecial && cell.Movable && cell.Overlay == SwOverlay.None && !cell.IsKey;
            var fires = new List<FireReq>();
            switch (kind)
            {
                case SwBooster.Hammer:
                    if (cell.IsSpecial && cell.Movable) { fires.Add(new FireReq { P = p, Parent = -1 }); break; }
                    bool hittable = RockAt(p.R, p.C) || (cell.Obstacle != SwObstacle.None && cell.Obstacle != SwObstacle.Door && cell.Obstacle != SwObstacle.Valve
                        && cell.Obstacle != SwObstacle.Energy && cell.Obstacle != SwObstacle.Gear) || cell.Overlay != SwOverlay.None || plain;
                    if (!hittable) return Finish(t, false);
                    {
                        var w = new SwWave();
                        t.Waves.Add(w);
                        if (RockAt(p.R, p.C)) HitRock(w, p, -1, 0);
                        else if (plain) Collect(w, p, -1, 0);
                        else HitBlocker(w, p, -1, 0, new HashSet<int>());
                        while (_blasts.Count > 0) { var bl = _blasts[0]; _blasts.RemoveAt(0); var x0 = new WaveCtx { W = w }; BarrelBlast(x0, bl.P, bl.Fire, bl.Delay); while (x0.Queue.Count > 0) Fire(x0, x0.Queue.Dequeue()); }
                        Gravity(w);
                        w.ScoreAfter = Score;
                        w.GoalsAfter = new int[Goals.Count];
                        for (int i = 0; i < Goals.Count; i++) w.GoalsAfter[i] = Goals[i].Remaining;
                    }
                    break;
                case SwBooster.Bomb:
                    if (!plain) return Finish(t, false);
                    Cells[p.R, p.C].Special = SwSpecial.Bomb;
                    fires.Add(new FireReq { P = p, Parent = -1 });
                    break;
                case SwBooster.Prism:
                    if (!plain) return Finish(t, false);
                    char col = cell.Color;
                    Cells[p.R, p.C].Special = SwSpecial.Prism;
                    fires.Add(new FireReq { P = p, Target = col, Parent = -1 });
                    break;
                case SwBooster.Swap:
                    if (!p.Adjacent(q) || !Movable(p) || !Movable(q) || !Cells[p.R, p.C].HasStone || !Cells[q.R, q.C].HasStone) return Finish(t, false);
                    SwapCells(p, q);
                    break;
            }
            t.Valid = true;
            Turns++;
            Resolve(t, kind == SwBooster.Swap ? q : p, p, fires);
            TankStep(t);
            PipeStep(t);
            EnvTick(t);
            return Finish(t, true);
        }

// ---- Modüler W01 depoları (01e MECHANICS, 2026-12-12) ----------------------------------------------------------

        private int[] _tankVol;
        private bool[] _tankOpen;

        public bool HasTanks => _tankVol != null;
        public int TankVolume(int i) => _tankVol[i];
        public bool TankOpen(int i) => _tankOpen[i];

        /// <summary>
        /// Hamle sonu depo adımı. Kapı (çelik) kalktıysa vana açılır ve kalıcı açık kalır. Açık depoda bu hamlede kendi sütun
        /// aralığında kırılan her normal taş (cascade dahil, özel taş ve engel hariç) PerStone birim tahliye eder; kapıyı kıran
        /// hamle de sayılır. Tahliye depo hacmiyle sınırlı; depo hedefi Target - tahliye.
        /// </summary>
        private void TankStep(SwTurn t)
        {
            if (_tankVol == null) return;
            var step = new SwTankStep { Before = (int[])_tankVol.Clone(), Opened = new bool[_tankVol.Length] };
            for (int i = 0; i < _tankVol.Length; i++)
            {
                var tk = Level.Tanks[i];
                if (!_tankOpen[i] && Cells[tk.Gate.R, tk.Gate.C].Obstacle != SwObstacle.Steel) { _tankOpen[i] = true; step.Opened[i] = true; }
                if (!_tankOpen[i]) continue;
                int n = 0;
                foreach (var w in t.Waves)
                    foreach (var c in w.Clears)
                        if (c.Special == SwSpecial.None && c.P.C >= tk.ColMin && c.P.C <= tk.ColMax) n++;
                int out1 = Math.Min(_tankVol[i], n * tk.PerStone);
                _tankVol[i] -= out1;
                int drained = tk.Capacity - _tankVol[i];
                foreach (var g in Goals)
                    if (g.Kind == SwGoalKind.Tank && g.Index == i) g.Remaining = Math.Max(0, g.Target - drained);
            }
            step.After = (int[])_tankVol.Clone();
            t.Tank = step;
        }

        private SwTurn Finish(SwTurn t, bool evaluate)
        {
            if (evaluate) Evaluate(t);
            t.Result = Result; t.MovesLeft = MovesLeft; t.Score = Score;
            return t;
        }

        private void Evaluate(SwTurn t)
        {
            if (AllGoalsDone)
            {
                // Çok aşamalı görev: aşama biter, yeni tahta ve hedefler yüklenir; kalan hamle korunur (04_PHYSICS).
                if (Phase < Level.Phases.Count) { AdvancePhase(t); return; }
                Result = SwResult.Win; return;                         // son hamlede kazanma öncelikli
            }
            if (MovesLeft <= 0) { Result = SwResult.Lose; return; }
            if (!HasValidMove())
            {
                Shuffle();
                t.Shuffled = true;
                t.AfterShuffle = (SwCell[,])Cells.Clone();
            }
        }

        private void AdvancePhase(SwTurn t)
        {
            var ph = Level.Phases[Phase];
            Phase++;
            Goals = new List<SwGoal>();
            foreach (var g in ph.Goals) Goals.Add(new SwGoal { Kind = g.Kind, Color = g.Color, Target = g.Target, Remaining = g.Target });
            if (ph.Mask != null) { _void = BuildMask(ph.Mask); _islands = null; t.MaskChanged = true; }
            Cells = BuildInitial(Level, ph.Grid, Level.Seed + 7777 * Phase);
            // Çevre ve portallar yalnız 1. aşamada.
            _chan = null; _rock = null; _amt = null; _mat = null; _outlet = null; _src = null; _srcMat = null; _srcLeft = null; _srcRate = null;
            Portals = new List<(SwPos, SwPos)>();
            _conv = null;
            t.PhaseChanged = true;
        }

        /// <summary>
        /// Yıldırım: her özel tetiklenmesi 1 enerji, 4'te yıldırım. Girdap: oyuncu hamlesinde 3+ eşleşme dalgası 1 şarj,
        /// 3'te girdap. Tur başına en çok birer tane; uygun taş yoksa oluşum ertelenir (şarj korunur).
        /// </summary>
        private void CreateCharged(SwTurn t, int matchWaves)
        {
            if ((Level.Specials & SwSpecialSet.Vortex) != 0 && matchWaves >= VortexWaves) Charge++;
            if ((Level.Specials & SwSpecialSet.Lightning) != 0 && Energy >= EnergyForLightning && Place(t, SwSpecial.Lightning)) Energy -= EnergyForLightning;
            if ((Level.Specials & SwSpecialSet.Vortex) != 0 && Charge >= ChargeForVortex && Place(t, SwSpecial.Vortex)) Charge -= ChargeForVortex;
        }

        private bool Place(SwTurn t, SwSpecial kind)
        {
            var cand = new List<SwPos>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (Cells[r, c].Movable && !Cells[r, c].IsSpecial && !Cells[r, c].IsKey) cand.Add(new SwPos(r, c));
            if (cand.Count == 0) return false;
            var p = cand[_rng.Next(cand.Count)];
            Cells[p.R, p.C].Special = kind;
            t.Created.Add(new SwBorn { P = p, Kind = kind, Color = Cells[p.R, p.C].Color });
            return true;
        }

        // ---- çözüm döngüsü --------------------------------------------------------------------------------------------

        private sealed class Group
        {
            public readonly HashSet<SwPos> Cells = new HashSet<SwPos>();
            public char Color;
            public int MaxH, MaxV;
            public bool Square;
        }

        private sealed class WaveCtx
        {
            public SwWave W;
            public readonly HashSet<SwPos> Cleared = new HashSet<SwPos>();
            public readonly HashSet<SwPos> Newborn = new HashSet<SwPos>();
            public readonly HashSet<SwPos> Hunted = new HashSet<SwPos>();
            public readonly Queue<FireReq> Queue = new Queue<FireReq>();
            public readonly HashSet<int> Queued = new HashSet<int>();
        }

        /// <summary>Çözer; eşleşme içeren dalga sayısını döndürür (girdap şarjı).</summary>
        private int Resolve(SwTurn t, SwPos target, SwPos source, List<FireReq> initialFires)
        {
            int matchWaves = 0;
            for (int wave = 0; ; wave++)
            {
                if (wave >= MaxWaves)
                {
                    Errors.Add($"Bölüm {Level.Id} tur {Turns}: {MaxWaves} dalga güvenlik sınırı; güvenli yeniden kurulum.");
                    t.SafetyRebuild = true;
                    SafeRebuild();
                    break;
                }
                var groups = FindGroups();
                bool keyOut = KeyOnExit();
                if (groups.Count == 0 && !keyOut && (wave > 0 || initialFires.Count == 0)) break;
                if (groups.Count > 0) matchWaves++;
                var w = new SwWave();
                t.Waves.Add(w);
                var x = new WaveCtx { W = w };

                // Oyuncunun özel taş hamlesi (yalnız ilk dalga).
                if (wave == 0)
                    foreach (var f in initialFires)
                        if (x.Queued.Add(Cells[f.P.R, f.P.C].Id))
                        {
                            if (f.HasPartner) x.Queued.Add(Cells[f.Partner.R, f.Partner.C].Id);
                            x.Queue.Enqueue(f);
                        }

                // Eşleşmeler: grup başına en çok bir özel; konum swap hedefi, sonra kaynak, sonra en alt / en sol.
                var normal = new List<SwPos>();
                var normalSet = new HashSet<SwPos>();
                var rocks = new HashSet<SwPos>();
                var energy = new HashSet<SwPos>();
                if (keyOut) ExitKeys(w);
                foreach (var g in groups)
                {
                    var kind = SpecialFor(g);
                    SwPos? born = null;
                    if (kind != SwSpecial.None)
                    {
                        bool Free(SwPos p) => Cells[p.R, p.C].Movable && !Cells[p.R, p.C].IsSpecial;
                        SwPos? pick = null;
                        if (wave == 0 && g.Cells.Contains(target) && Free(target)) pick = target;
                        else if (wave == 0 && g.Cells.Contains(source) && Free(source)) pick = source;
                        else
                            foreach (var p in g.Cells)
                                if (Free(p) && (pick == null || p.R > pick.Value.R || (p.R == pick.Value.R && p.C < pick.Value.C))) pick = p;
                        born = pick; // uygun hücre yoksa oluşum ertelenir (bu grup normal kırılır)
                    }
                    foreach (var p in Sorted(g.Cells))
                    {
                        if (RockAt(p.R, p.C)) rocks.Add(p);
                        foreach (var n in Neighbors(p))
                        {
                            if (RockAt(n.R, n.C)) rocks.Add(n);
                            var nc = Cells[n.R, n.C];
                            if (nc.Obstacle == SwObstacle.Energy) { if (nc.Color == '\0' || nc.Color == g.Color) energy.Add(n); continue; }
                            if (nc.Obstacle == SwObstacle.Gear) { energy.Add(n); continue; } // dişli: her renk eşleşmesi döndürür (D6)
                            if (nc.Obstacle == SwObstacle.Valve) continue;
                            if ((nc.Obstacle != SwObstacle.None || nc.Overlay != SwOverlay.None) && normalSet.Add(n)) normal.Add(n);
                        }
                        if (x.Cleared.Contains(p)) continue;
                        var cell = Cells[p.R, p.C];
                        if (cell.Overlay != SwOverlay.None)
                        {
                            // Buzlu taş eşleşmeye girer ama kırılmaz: buz bir katman kaybeder (dalga başına bir).
                            if (normalSet.Add(p)) normal.Add(p);
                            continue;
                        }
                        if (cell.IsSpecial)
                        {
                            // Eşleşmeye giren özel taş tetiklenir (kuyrukta hücresi silinir).
                            if (x.Queued.Add(cell.Id)) x.Queue.Enqueue(new FireReq { P = p, Parent = -1 });
                            continue;
                        }
                        if (born.HasValue && born.Value == p)
                        {
                            var c = Collect(w, p, -1, 0);
                            c.BecomesSpecial = true;
                            Cells[p.R, p.C] = new SwCell { Color = g.Color, Special = kind, Id = _nextId++ };
                            w.Born.Add(new SwBorn { P = p, Kind = kind, Color = g.Color });
                            x.Newborn.Add(p);
                            x.Cleared.Add(p);
                            continue;
                        }
                        Collect(w, p, -1, 0);
                        x.Cleared.Add(p);
                    }
                }
                // Komşu eşleşme hasarı: her engel (kafes: her blok) dalga başına tek normal hasar.
                var cageDone = new HashSet<int>();
                foreach (var o in Sorted(normal)) HitBlocker(w, o, -1, 0, cageDone);
                foreach (var o in Sorted(rocks)) HitRock(w, o, -1, 0);
                // Boşluk dişlisi (Level Art G01): aynı numaralı boşluk dişli hücreleri tek büyük dişlidir; dalga başına bir kez döner.
                var voidGear = new HashSet<byte>();
                foreach (var o in Sorted(energy))
                {
                    if (IsVoid(o.R, o.C) && Cells[o.R, o.C].Obstacle == SwObstacle.Gear && !voidGear.Add(Cells[o.R, o.C].Key)) continue;
                    ChargeEnergy(w, o);
                }

                // Özel kuyruğu: kaynak kimliğiyle tek çalışır; farklı özel kaynaklar ayrı hasar verir. Varil patlamaları kuyruk
                // boşaldıkça sırayla (patlama yeni özel ya da varil tetikleyebilir).
                while (x.Queue.Count > 0 || _blasts.Count > 0)
                {
                    if (x.Queue.Count > 0) { Fire(x, x.Queue.Dequeue()); continue; }
                    var bl = _blasts[0]; _blasts.RemoveAt(0);
                    BarrelBlast(x, bl.P, bl.Fire, bl.Delay);
                }

                Gravity(w);
                w.ScoreAfter = Score;
                w.GoalsAfter = new int[Goals.Count];
                for (int i = 0; i < Goals.Count; i++) w.GoalsAfter[i] = Goals[i].Remaining;
            }
            return matchWaves;
        }

        private static List<SwPos> Sorted(IEnumerable<SwPos> s)
        {
            var l = new List<SwPos>(s);
            l.Sort((x, y) => x.R != y.R ? x.R.CompareTo(y.R) : x.C.CompareTo(y.C));
            return l;
        }

        private IEnumerable<SwPos> Neighbors(SwPos p)
        {
            if (p.R > 0) yield return new SwPos(p.R - 1, p.C);
            if (p.R < Rows - 1) yield return new SwPos(p.R + 1, p.C);
            if (p.C > 0) yield return new SwPos(p.R, p.C - 1);
            if (p.C < Cols - 1) yield return new SwPos(p.R, p.C + 1);
        }

        /// <summary>Taşı tahtadan alır; hedefe sayar, puan ekler.</summary>
        private SwClear Collect(SwWave w, SwPos p, int fire, int delay)
        {
            var cell = Cells[p.R, p.C];
            var c = new SwClear { P = p, Color = cell.Color, Special = cell.Special, Fire = fire, Delay = delay };
            if (!cell.IsSpecial) // özel taş renksiz: renk hedefine sayılmaz
                for (int i = 0; i < Goals.Count; i++)
                    if (Goals[i].IsColor && Goals[i].Color == cell.Color && Goals[i].Remaining > 0) { Goals[i].Remaining--; c.Goal = i; break; }
            Score += ScoreStone;
            Cells[p.R, p.C] = default;
            w.Clears.Add(c);
            return c;
        }

        private int TakeGoal(SwGoalKind k)
        {
            for (int i = 0; i < Goals.Count; i++)
                if (Goals[i].Kind == k && Goals[i].Remaining > 0) { Goals[i].Remaining--; return i; }
            return -1;
        }

        private bool GoalOpen(SwGoalKind k) { foreach (var g in Goals) if (g.Kind == k && g.Remaining > 0) return true; return false; }
        private bool ColorGoalOpen(char ch) { foreach (var g in Goals) if (g.IsColor && g.Color == ch && g.Remaining > 0) return true; return false; }

        /// <summary>Engel ya da buz örtüsüne bir darbe. Kafes bloğu cageDone ile kaynak başına bir kez.</summary>
        private void HitBlocker(SwWave w, SwPos p, int fire, int delay, HashSet<int> cageDone)
        {
            var cell = Cells[p.R, p.C];
            if (cell.Obstacle == SwObstacle.Cage)
            {
                if (!cageDone.Add(cell.Group)) return;
                var o = CageOrigin(p);
                int hp = cell.Hp - 1;
                Score += ScoreObstacle;
                var h = new SwHit { P = o, What = SwGoalKind.Cage, HpAfter = hp, Fire = fire, Delay = delay };
                var (ch, cw) = CageSize(o);
                for (int dr = 0; dr < ch; dr++)
                    for (int dc = 0; dc < cw; dc++)
                    {
                        int rr = o.R + dr, cc = o.C + dc;
                        if (rr >= Rows || cc >= Cols || Cells[rr, cc].Obstacle != SwObstacle.Cage || Cells[rr, cc].Group != cell.Group) continue; // 1×2 kapıda komşu korunur
                        if (hp <= 0) Cells[rr, cc] = default; // karakter çıkar; hücreler dolum için açılır
                        else Cells[rr, cc].Hp = hp;
                    }
                if (hp <= 0) h.Goal = TakeGoal(SwGoalKind.Cage);
                w.Hits.Add(h);
                return;
            }
            if (cell.Obstacle == SwObstacle.Door || cell.Obstacle == SwObstacle.Energy || cell.Obstacle == SwObstacle.Gear || cell.Obstacle == SwObstacle.Valve) return; // kapı/vana hasar almaz; enerji ve dişli yalnız komşu eşleşmeyle
            if (cell.Obstacle != SwObstacle.None)
            {
                if (cell.Hp <= 0) return;
                cell.Hp--;
                Score += ScoreObstacle;
                var h = new SwHit { P = p, What = GoalKindOf(cell.Obstacle), HpAfter = cell.Hp, Fire = fire, Delay = delay };
                if (cell.Hp == 0)
                {
                    // Hedef ilerlemesi HP0 anında bir kez; hücre dolum için açılır.
                    h.Goal = TakeGoal(GoalKindOf(cell.Obstacle));
                    if (cell.Obstacle == SwObstacle.Barrel) _blasts.Add((p, fire, delay));
                    cell = default;
                }
                Cells[p.R, p.C] = cell;
                w.Hits.Add(h);
                return;
            }
            if (cell.Overlay != SwOverlay.None && cell.OverlayHp > 0)
            {
                cell.OverlayHp--;
                Score += ScoreObstacle;
                var kind = cell.Overlay == SwOverlay.Chain ? SwGoalKind.Chain : SwGoalKind.Ice;
                var h = new SwHit { P = p, What = kind, HpAfter = cell.OverlayHp, Fire = fire, Delay = delay };
                if (cell.OverlayHp == 0) { cell.Overlay = SwOverlay.None; h.Goal = TakeGoal(kind); } // son katmanda taş kalır
                Cells[p.R, p.C] = cell;
                w.Hits.Add(h);
            }
        }

        /// <summary>Soğumuş lav kayası (kanalı kapatır): komşu eşleşme ya da özel alan kırar.</summary>
        private void HitRock(SwWave w, SwPos p, int fire, int delay)
        {
            if (!RockAt(p.R, p.C)) return;
            _rock[p.R, p.C] = false;
            Score += ScoreObstacle;
            // Level Art L01: soğumuş kaya hedefi (rock:N) kırılınca düşer.
            w.Hits.Add(new SwHit { P = p, What = SwGoalKind.Rock, HpAfter = 0, Fire = fire, Delay = delay, Goal = TakeGoal(SwGoalKind.Rock) });
        }

/// <summary>Enerji hücresi (03_OBSTACLES): komşu hedef renk eşleşmesi dalga başına bir şarj; dolunca açılır (hedef +1).</summary>
        private void ChargeEnergy(SwWave w, SwPos p)
        {
            var cell = Cells[p.R, p.C];
            if (cell.Obstacle == SwObstacle.Gear) { TurnGear(w, p); return; }
            if (cell.Obstacle != SwObstacle.Energy || cell.Hp <= 0) return;
            cell.Hp--;
            Score += ScoreObstacle;
            var h = new SwHit { P = p, What = SwGoalKind.Energy, HpAfter = cell.Hp };
            if (cell.Hp == 0) { h.Goal = TakeGoal(SwGoalKind.Energy); cell = default; }
            Cells[p.R, p.C] = cell;
            w.Hits.Add(h);
            // Level Art E01: son enerji hücresi dolunca jeneratör bağlı kapıyı (energyopens=N) açar.
            if (cell.Hp == 0 && Level.EnergyOpens > 0)
            {
                bool any = false;
                for (int r = 0; r < Rows && !any; r++) for (int c = 0; c < Cols; c++) if (Cells[r, c].Obstacle == SwObstacle.Energy) { any = true; break; }
                if (!any) OpenLinked(w, Level.EnergyOpens);
            }
        }

        /// <summary>Dişli (D6): dalga başına 90° (Hp bir azalır); son dönüşte aynı numaralı kapı ve vanalar açılır, dişli hedefi +1.</summary>
        private void TurnGear(SwWave w, SwPos p)
        {
            var cell = Cells[p.R, p.C];
            if (cell.Hp <= 0) return;
            if (IsVoid(p.R, p.C)) { TurnVoidGear(w, cell.Key); return; }
            cell.Hp--;
            Score += ScoreObstacle;
            var h = new SwHit { P = p, What = SwGoalKind.Gear, HpAfter = cell.Hp };
            Cells[p.R, p.C] = cell;
            w.Hits.Add(h);
            if (cell.Hp > 0) return;
            h.Goal = TakeGoal(SwGoalKind.Gear);
            Cells[p.R, p.C] = default; // görevini yapan dişli yerinden çıkar, hücre boşalır
            OpenLinked(w, cell.Key);
        }

        /// <summary>
        /// Boşluk dişlisi (Level Art G01, 2026-12-12): boşluktaki aynı numaralı dişli hücreleri tek gövdedir. Kenarındaki ada
        /// eşleşmesi dalga başına 90° döndürür (her hücrenin canı birlikte azalır, olay ilk hücrede); son dönüşte bağlı kapı ve
        /// vanalar açılır, dişli hedefi +1, gövde boşluk olarak kalır.
        /// </summary>
        private void TurnVoidGear(SwWave w, byte key)
        {
            SwHit first = null; int hp = 0;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var g = Cells[r, c];
                    if (!IsVoid(r, c) || g.Obstacle != SwObstacle.Gear || g.Key != key || g.Hp <= 0) continue;
                    g.Hp--; hp = g.Hp;
                    Cells[r, c] = g;
                    if (first == null) { first = new SwHit { P = new SwPos(r, c), What = SwGoalKind.Gear, HpAfter = g.Hp }; w.Hits.Add(first); Score += ScoreObstacle; }
                }
            if (first == null || hp > 0) return;
            first.Goal = TakeGoal(SwGoalKind.Gear);
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (IsVoid(r, c) && Cells[r, c].Obstacle == SwObstacle.Gear && Cells[r, c].Key == key) Cells[r, c] = default;
            OpenLinked(w, key);
        }

        /// <summary>Aynı numaralı kapı ve vanaları açar (kapı hedefi numara başına +1, vana hedef değildir).</summary>
        private void OpenLinked(SwWave w, byte key)
        {
            bool first = true;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var dc = Cells[r, c];
                    if ((dc.Obstacle != SwObstacle.Door && dc.Obstacle != SwObstacle.Valve) || dc.Key != key) continue;
                    var h = new SwHit { P = new SwPos(r, c), What = SwGoalKind.Door, HpAfter = 0 };
                    if (first && dc.Obstacle == SwObstacle.Door) { h.Goal = TakeGoal(SwGoalKind.Door); first = false; }
                    Cells[r, c] = default;
                    w.Hits.Add(h);
                }
        }

        /// <summary>Varil (03_OBSTACLES): HP0'da bir kez 3×3 patlar; patlama özel değildir, alanında taş kırar, engele bir darbe.</summary>
        private void BarrelBlast(WaveCtx x, SwPos p, int parent, int delay)
        {
            var fire = new SwFire { P = p, Kind = SwSpecial.Bomb, Barrel = true, Parent = parent, ParentDelay = delay };
            int fi = x.W.Fires.Count;
            x.W.Fires.Add(fire);
            HitCells(x, fire, fi, Box(p, 1), new HashSet<int>());
        }

        /// <summary>Çıkış hücresinde anahtar var mı (A6).</summary>
        private bool KeyOnExit()
        {
            foreach (var e in Level.Exits) if (e.R < Rows && e.C < Cols && Cells[e.R, e.C].IsKey) return true;
            return false;
        }

        /// <summary>Çıkıştaki anahtarlar tüketilir; aynı numaralı tüm kapı hücreleri açılır (kapı hedefi numara başına +1).</summary>
        private void ExitKeys(SwWave w)
        {
            foreach (var e in Level.Exits)
            {
                var kc = Cells[e.R, e.C];
                if (!kc.IsKey) continue;
                w.Clears.Add(new SwClear { P = e, Color = 'K' });
                Cells[e.R, e.C] = default;
                Score += ScoreSpecial;
                OpenLinked(w, kc.Key);
            }
        }

        /// <summary>
        /// Konveyör (04_PHYSICS): çözülmüş tahtada tur başına bir adım; tüm konveyör hücrelerinin içeriği (taş, özel, anahtar)
        /// eşzamanlı olarak yön hücresine geçer. Sonra oluşan eşleşmeler ve çıkış ücretsiz çözülür. Eşleşme dalga sayısını döndürür.
        /// </summary>
        private int ConveyorStep(SwTurn t)
        {
            if (_conv == null || Result != SwResult.Playing) return 0;
            var snap = (SwCell[,])Cells.Clone();
            t.ConveyorAt = t.Waves.Count;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    char ch = _conv[r, c];
                    if (ch == '.') continue;
                    var to = SwLevelParser.ConveyorNext(r, c, ch);
                    Cells[to.R, to.C] = snap[r, c];
                    if (snap[r, c].HasStone) t.Conveyor.Add(new SwMove(new SwPos(r, c), to));
                }
            return Resolve(t, new SwPos(-1, -1), new SwPos(-1, -1), new List<FireReq>());
        }

        private char MostFrequentColor()
        {
            var n = new int[ColorOrder.Length];
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var cell = Cells[r, c];
                    if (cell.Movable && !cell.IsSpecial) { int i = ColorOrder.IndexOf(cell.Color); if (i >= 0) n[i]++; }
                }
            int best = 0;
            for (int i = 1; i < n.Length; i++) if (n[i] > n[best]) best = i; // eşitlikte R, W, B, P, T sırası
            return ColorOrder[best];
        }

        // ---- özel ateş ------------------------------------------------------------------------------------------------

        private void Fire(WaveCtx x, FireReq req)
        {
            var w = x.W;
            var p = req.P;
            var cell = Cells[p.R, p.C];
            if (!cell.IsSpecial) return;
            var fire = new SwFire { P = p, Kind = cell.Special, Color = cell.Color, Parent = req.Parent, ParentDelay = req.Delay };
            int fi = w.Fires.Count;
            w.Fires.Add(fire);
            Score += ScoreSpecial;
            if (req.HasPartner && Cells[req.Partner.R, req.Partner.C].IsSpecial)
            {
                var k2 = Cells[req.Partner.R, req.Partner.C].Special;
                Score += ScoreSpecial;
                Collect(w, req.Partner, fi, 1).Source = true;
                x.Cleared.Add(req.Partner);
                if (Rank(k2) < Rank(fire.Kind)) { fire.Kind2 = fire.Kind; fire.Kind = k2; }
                else fire.Kind2 = k2;
            }
            if ((Level.Specials & SwSpecialSet.Lightning) != 0 && fire.Kind != SwSpecial.Lightning && fire.Kind2 != SwSpecial.Lightning) Energy++;
            Collect(w, p, fi, 0).Source = true;
            x.Cleared.Add(p);
            var cageDone = new HashSet<int>();

            void HitAll(IEnumerable<SwPos> cells) => HitCells(x, fire, fi, cells, cageDone);
            void Convert(Func<SwPos, SwSpecial> kindOf)
            {
                char col = MostFrequentColor();
                fire.TargetColor = col;
                var list = new List<SwPos>();
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                    {
                        var q = new SwPos(r, c);
                        var qc = Cells[r, c];
                        if (qc.Movable && !qc.IsSpecial && qc.Color == col && !x.Cleared.Contains(q) && !x.Newborn.Contains(q)) list.Add(q);
                    }
                SortByDistance(list, p);
                foreach (var q in list)
                {
                    Cells[q.R, q.C].Special = kindOf(q);
                    fire.Converted.Add(q);
                    x.Queued.Add(Cells[q.R, q.C].Id);
                    x.Queue.Enqueue(new FireReq { P = q, Parent = fi, Delay = q.Distance(p) });
                }
            }
            List<SwPos> ColorCells(char col)
            {
                var l = new List<SwPos>();
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                        if (Cells[r, c].HasStone && !Cells[r, c].IsSpecial && Cells[r, c].Color == col) l.Add(new SwPos(r, c));
                return l;
            }

            var k1 = fire.Kind;
            var kb = fire.Kind2;
            var rocket = IsRocket(k1) ? k1 : SwSpecial.RocketH;
            if (kb == SwSpecial.None)
            {
                switch (k1)
                {
                    case SwSpecial.RocketH: HitAll(Sweep(p, true, fire)); break;
                    case SwSpecial.RocketV: HitAll(Sweep(p, false, fire)); break;
                    case SwSpecial.Bomb: HitAll(Box(p, 1)); break;
                    case SwSpecial.Prism:
                        fire.TargetColor = req.Target != '\0' ? req.Target : MostFrequentColor();
                        HitAll(ColorCells(fire.TargetColor));
                        break;
                    case SwSpecial.Hunter:
                        foreach (var t in PickTargets(x, p, 1, false)) { fire.Targets.Add(t); HitAll(new[] { t }); }
                        break;
                    case SwSpecial.Lightning:
                        fire.Targets.AddRange(PickTargets(x, p, 5, true));
                        HitAll(fire.Targets);
                        break;
                    case SwSpecial.Vortex:
                        Pull(x, fire, p, 1);
                        HitAll(Cross(p));
                        break;
                }
            }
            else if (IsRocket(k1) && IsRocket(kb)) HitAll(Concat(Sweep(p, true), Sweep(p, false)));
            else if (IsRocket(k1) && kb == SwSpecial.Bomb)
            {
                var l = new List<SwPos>();
                for (int d = -1; d <= 1; d++) { l.AddRange(Sweep(new SwPos(p.R + d, p.C), true)); l.AddRange(Sweep(new SwPos(p.R, p.C + d), false)); }
                HitAll(l);
            }
            else if (IsRocket(k1) && kb == SwSpecial.Prism) Convert(q => (q.R + q.C) % 2 == 0 ? SwSpecial.RocketH : SwSpecial.RocketV);
            else if (IsRocket(k1) && kb == SwSpecial.Hunter)
            {
                foreach (var t in PickTargets(x, p, 1, false)) { fire.Targets.Add(t); HitAll(Sweep(t, rocket == SwSpecial.RocketH)); }
            }
            else if (IsRocket(k1) && kb == SwSpecial.Lightning)
            {
                fire.Targets.AddRange(PickTargets(x, p, 5, true));
                foreach (var t in fire.Targets) HitAll(Sweep(t, rocket == SwSpecial.RocketH));
            }
            else if (IsRocket(k1) && kb == SwSpecial.Vortex) { Pull(x, fire, p, 1); HitAll(Concat(Sweep(p, true), Sweep(p, false))); }
            else if (k1 == SwSpecial.Bomb && kb == SwSpecial.Bomb) HitAll(Box(p, 2));
            else if (k1 == SwSpecial.Bomb && kb == SwSpecial.Prism) Convert(q => SwSpecial.Bomb);
            else if (k1 == SwSpecial.Bomb && kb == SwSpecial.Hunter)
            {
                foreach (var t in PickTargets(x, p, 1, false)) { fire.Targets.Add(t); HitAll(Box(t, 1)); }
            }
            else if (k1 == SwSpecial.Bomb && kb == SwSpecial.Lightning)
            {
                fire.Targets.AddRange(PickTargets(x, p, 5, true));
                var l = new List<SwPos>();
                foreach (var t in fire.Targets) l.AddRange(Box(t, 1));
                HitAll(l);
            }
            else if (k1 == SwSpecial.Bomb && kb == SwSpecial.Vortex) { Pull(x, fire, p, 1); HitAll(Box(p, 2)); }
            else if (k1 == SwSpecial.Prism && kb == SwSpecial.Prism) HitAll(Box(p, Math.Max(Rows, Cols)));
            else if (k1 == SwSpecial.Prism && kb == SwSpecial.Hunter) Convert(q => SwSpecial.Hunter);
            else if (k1 == SwSpecial.Prism && kb == SwSpecial.Lightning)
            {
                fire.TargetColor = MostFrequentColor();
                HitAll(ColorCells(fire.TargetColor));
                fire.Targets.AddRange(PickTargets(x, p, 5, true));
                HitAll(fire.Targets);
            }
            else if (k1 == SwSpecial.Prism && kb == SwSpecial.Vortex)
            {
                fire.TargetColor = MostFrequentColor();
                HitAll(ColorCells(fire.TargetColor));
                Pull(x, fire, p, 2);
                HitAll(Cross(p));
            }
            else if (k1 == SwSpecial.Hunter && kb == SwSpecial.Hunter)
            {
                fire.Targets.AddRange(PickTargets(x, p, 3, false));
                HitAll(fire.Targets);
            }
            else if (k1 == SwSpecial.Hunter && kb == SwSpecial.Lightning)
            {
                fire.Targets.AddRange(PickTargets(x, p, 3, false));
                var l = new List<SwPos>(fire.Targets);
                foreach (var t in fire.Targets)
                    foreach (var n in Neighbors(t))
                        if (!x.Cleared.Contains(n) && !fire.Targets.Contains(n) && !Cells[n.R, n.C].IsEmpty) { l.Add(n); break; }
                HitAll(l);
            }
            else if (k1 == SwSpecial.Hunter && kb == SwSpecial.Vortex)
            {
                foreach (var t in PickTargets(x, p, 1, false)) { fire.Targets.Add(t); HitAll(Cross(t)); }
            }
            else if (k1 == SwSpecial.Lightning && kb == SwSpecial.Lightning)
            {
                fire.Targets.AddRange(PickTargets(x, p, 10, true));
                HitAll(fire.Targets);
            }
            else if (k1 == SwSpecial.Lightning && kb == SwSpecial.Vortex)
            {
                Pull(x, fire, p, 1);
                fire.Targets.AddRange(PickTargets(x, p, 8, true));
                HitAll(fire.Targets);
            }
            else if (k1 == SwSpecial.Vortex && kb == SwSpecial.Vortex) { Pull(x, fire, p, 2); HitAll(Box(p, 1)); }
        }

        /// <summary>
        /// Alan darbesi (merkeze yakın önce): engel ve buza bir katman, taş kırılır, özel taş kuyruğa eklenir. Aynı ateş aynı
        /// hücreye bir darbe; kafes bloğu ateş başına bir. Doğduğu dalgadaki özel taşa dokunulmaz.
        /// </summary>
        private void HitCells(WaveCtx x, SwFire fire, int fi, IEnumerable<SwPos> cells, HashSet<int> cageDone)
        {
            var list = new List<SwPos>();
            foreach (var q in cells) if (InBounds(q) && (!IsVoid(q.R, q.C) || Cells[q.R, q.C].Obstacle != SwObstacle.None) && !fire.Area.Contains(q)) list.Add(q); // K5: boşlukta darbe yok (boşluk mekanizması gerçek hedeftir)
            SortByDistance(list, fire.P);
            foreach (var q in list)
            {
                if (fire.Area.Contains(q)) continue;
                fire.Area.Add(q);
                int d = q.Distance(fire.P);
                if (RockAt(q.R, q.C)) HitRock(x.W, q, fi, d);
                if (x.Cleared.Contains(q)) continue;
                var qc = Cells[q.R, q.C];
                if (qc.Obstacle != SwObstacle.None || (qc.HasStone && qc.Overlay != SwOverlay.None))
                {
                    HitBlocker(x.W, q, fi, d, cageDone);
                    continue;
                }
                if (!qc.HasStone || x.Newborn.Contains(q) || qc.IsKey) continue;
                if (qc.IsSpecial)
                {
                    if (x.Queued.Add(qc.Id)) x.Queue.Enqueue(new FireReq { P = q, Parent = fi, Delay = d });
                    continue;
                }
                Collect(x.W, q, fi, d);
                x.Cleared.Add(q);
            }
        }

        private static void SortByDistance(List<SwPos> l, SwPos from) =>
            l.Sort((a, b) =>
            {
                int da = a.Distance(from), db = b.Distance(from);
                return da != db ? da.CompareTo(db) : a.R != b.R ? a.R.CompareTo(b.R) : a.C.CompareTo(b.C);
            });

        private IEnumerable<SwPos> Row(int r) { if (r >= 0 && r < Rows) for (int c = 0; c < Cols; c++) yield return new SwPos(r, c); }
        private IEnumerable<SwPos> Col(int c) { if (c >= 0 && c < Cols) for (int r = 0; r < Rows; r++) yield return new SwPos(r, c); }
        /// <summary>
        /// Roket süpürmesi (K5, kullanıcı 2026-12-12): başlangıçtan iki yana; oynanabilir hücre olmayan boşluk roketi durdurmaz
        /// (karşı adadaki hedefler vurulur, boşlukta darbe yok), kırılmaz fiziksel bariyer (kapalı kapı) durdurur. Kombinasyonlar
        /// da bu süpürmeyi kullanır. Başlangıç bariyer ya da tahta dışıysa süpürme yok.
        /// </summary>
        private List<SwPos> Sweep(SwPos s, bool horizontal, SwFire record = null)
        {
            var l = new List<SwPos>();
            if (!InBounds(s) || StopsRocket(s)) return l;
            l.Add(s);
            int dr = horizontal ? 0 : 1, dc = horizontal ? 1 : 0;
            for (int sign = -1; sign <= 1; sign += 2)
                for (var q = new SwPos(s.R + dr * sign, s.C + dc * sign); InBounds(q); q = new SwPos(q.R + dr * sign, q.C + dc * sign))
                {
                    if (StopsRocket(q))
                    {
                        if (record != null) { int i = horizontal ? q.C : q.R; if (sign < 0) record.StopLo = i; else record.StopHi = i; }
                        break;
                    }
                    l.Add(q);
                }
            return l;
        }

        /// <summary>K5: kırılmaz fiziksel bariyer (roketi durdurur). Kapı yalnız anahtar/bağlı tetikle açılır, darbe almaz.</summary>
        private bool StopsRocket(SwPos q) => !IsVoid(q.R, q.C) && Cells[q.R, q.C].Obstacle == SwObstacle.Door;
        private static IEnumerable<SwPos> Concat(IEnumerable<SwPos> a, IEnumerable<SwPos> b) { foreach (var p in a) yield return p; foreach (var p in b) yield return p; }

        private IEnumerable<SwPos> Box(SwPos p, int rad)
        {
            for (int r = p.R - rad; r <= p.R + rad; r++)
                for (int c = p.C - rad; c <= p.C + rad; c++)
                    if (InBounds(new SwPos(r, c))) yield return new SwPos(r, c);
        }

        private IEnumerable<SwPos> Cross(SwPos p)
        {
            yield return p;
            foreach (var n in Neighbors(p)) yield return n;
        }

        /// <summary>
        /// Hedef önceliği (avcı, yıldırım): 0 kalan görev engeli, 1 hedef nesnesi (kafes, hazine), 2 hedef renk, 3 normal.
        /// -1 hedef olamaz (boş, özel taş, kafesin sol-üst dışı hücresi).
        /// </summary>
        private int TargetClass(SwPos q)
        {
            var c = Cells[q.R, q.C];
            if (c.Obstacle == SwObstacle.Cage) return CageOrigin(q) == q ? (GoalOpen(SwGoalKind.Cage) ? 1 : 3) : -1;
            if (c.Obstacle == SwObstacle.Chest) return GoalOpen(SwGoalKind.Chest) ? 1 : 3;
            if (c.Obstacle == SwObstacle.Door || c.Obstacle == SwObstacle.Energy || c.Obstacle == SwObstacle.Gear || c.Obstacle == SwObstacle.Valve) return -1;
            if (c.Obstacle != SwObstacle.None) return GoalOpen(GoalKindOf(c.Obstacle)) ? 0 : 3;
            if (!c.HasStone || c.IsKey) return -1;
            if (c.Overlay != SwOverlay.None) return GoalOpen(c.Overlay == SwOverlay.Chain ? SwGoalKind.Chain : SwGoalKind.Ice) ? 0 : 3;
            if (c.IsSpecial) return -1;
            return ColorGoalOpen(c.Color) ? 2 : 3;
        }

        /// <summary>
        /// Farklı hedefler seçer. Avcı (byDistance false): öncelik, eşitlikte satır/sütun. Yıldırım (true): görev hedefleri
        /// önce, Manhattan mesafe, satır/sütun. Bu dalgada seçilmiş hedefler tekrar seçilmez.
        /// </summary>
        private List<SwPos> PickTargets(WaveCtx x, SwPos from, int n, bool byDistance)
        {
            var cand = new List<(SwPos p, int cls)>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var q = new SwPos(r, c);
                    if (q == from || x.Cleared.Contains(q) || x.Newborn.Contains(q) || x.Hunted.Contains(q)) continue;
                    int cls = TargetClass(q);
                    if (cls >= 0) cand.Add((q, cls));
                }
            cand.Sort((a, b) =>
            {
                if (byDistance)
                {
                    int ga = a.cls <= 2 ? 0 : 1, gb = b.cls <= 2 ? 0 : 1;
                    if (ga != gb) return ga.CompareTo(gb);
                    int da = a.p.Distance(from), db = b.p.Distance(from);
                    if (da != db) return da.CompareTo(db);
                }
                else if (a.cls != b.cls) return a.cls.CompareTo(b.cls);
                return a.p.R != b.p.R ? a.p.R.CompareTo(b.p.R) : a.p.C.CompareTo(b.p.C);
            });
            var res = new List<SwPos>();
            foreach (var (p, _) in cand)
            {
                if (res.Count >= n) break;
                res.Add(p);
                x.Hunted.Add(p);
            }
            return res;
        }

        /// <summary>
        /// Girdap çekimi: merkez etrafındaki (yarıçap rad) hareketli taşlar merkeze doğru bir hücre kayar (hedef boşsa).
        /// Sabit engel ve buzlu taş taşınmaz.
        /// </summary>
        private void Pull(WaveCtx x, SwFire fire, SwPos center, int rad)
        {
            var cells = new List<SwPos>(Box(center, rad));
            cells.Remove(center);
            cells.Sort((a, b) =>
            {
                int da = Math.Max(Math.Abs(a.R - center.R), Math.Abs(a.C - center.C)), db = Math.Max(Math.Abs(b.R - center.R), Math.Abs(b.C - center.C));
                if (da != db) return da.CompareTo(db);
                int ma = a.Distance(center), mb = b.Distance(center);
                if (ma != mb) return ma.CompareTo(mb);
                return a.R != b.R ? a.R.CompareTo(b.R) : a.C.CompareTo(b.C);
            });
            foreach (var q in cells)
            {
                var qc = Cells[q.R, q.C];
                if (!qc.Movable || x.Cleared.Contains(q) || x.Newborn.Contains(q)) continue;
                var to = new SwPos(q.R - Math.Sign(q.R - center.R), q.C - Math.Sign(q.C - center.C));
                if (IsVoid(to.R, to.C) || !Cells[to.R, to.C].IsEmpty) continue;
                Cells[to.R, to.C] = qc;
                Cells[q.R, q.C] = default;
                x.Cleared.Remove(to);
                x.Cleared.Add(q);
                fire.Pulls.Add(new SwMove(q, to));
            }
        }

        /// <summary>Öncelik: 5+ düz prizma; L/T bomba; 4 düz roket (yatay→yatay, dikey→dikey); 2×2 avcı. Kapalıysa normal.</summary>
        private SwSpecial SpecialFor(Group g)
        {
            var on = Level.Specials;
            if (g.MaxH >= 5 || g.MaxV >= 5) return (on & SwSpecialSet.Prism) != 0 ? SwSpecial.Prism : SwSpecial.None;
            if (g.MaxH >= 3 && g.MaxV >= 3) return (on & SwSpecialSet.Bomb) != 0 ? SwSpecial.Bomb : SwSpecial.None;
            if (g.MaxH == 4) return (on & SwSpecialSet.Rocket) != 0 ? SwSpecial.RocketH : SwSpecial.None;
            if (g.MaxV == 4) return (on & SwSpecialSet.Rocket) != 0 ? SwSpecial.RocketV : SwSpecial.None;
            if (g.Square) return (on & SwSpecialSet.Hunter) != 0 ? SwSpecial.Hunter : SwSpecial.None;
            return SwSpecial.None;
        }

        /// <summary>Yatay/dikey 3+ ve 2×2 eşleşmeler; çakışan (ortak hücreli) aynı renk parçalar birleşir.</summary>
        private List<Group> FindGroups()
        {
            var parts = new List<(char color, List<SwPos> cells, int h, int v, bool sq)>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols;)
                {
                    char ch = ColorAt(r, c); int e = c + 1;
                    while (ch != '\0' && ColorAt(r, e) == ch) e++;
                    if (ch != '\0' && e - c >= 3) { var l = new List<SwPos>(); for (int k = c; k < e; k++) l.Add(new SwPos(r, k)); parts.Add((ch, l, e - c, 0, false)); }
                    c = e;
                }
            for (int c = 0; c < Cols; c++)
                for (int r = 0; r < Rows;)
                {
                    char ch = ColorAt(r, c); int e = r + 1;
                    while (ch != '\0' && ColorAt(e, c) == ch) e++;
                    if (ch != '\0' && e - r >= 3) { var l = new List<SwPos>(); for (int k = r; k < e; k++) l.Add(new SwPos(k, c)); parts.Add((ch, l, 0, e - r, false)); }
                    r = e;
                }
            for (int r = 0; r + 1 < Rows; r++)
                for (int c = 0; c + 1 < Cols; c++)
                {
                    char ch = ColorAt(r, c);
                    if (ch != '\0' && ColorAt(r + 1, c) == ch && ColorAt(r, c + 1) == ch && ColorAt(r + 1, c + 1) == ch)
                        parts.Add((ch, new List<SwPos> { new SwPos(r, c), new SwPos(r, c + 1), new SwPos(r + 1, c), new SwPos(r + 1, c + 1) }, 0, 0, true));
                }
            // Birleşim (union-find) ortak hücre üzerinden.
            var parent = new int[parts.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int v) { while (parent[v] != v) v = parent[v] = parent[parent[v]]; return v; }
            var owner = new Dictionary<SwPos, int>();
            for (int i = 0; i < parts.Count; i++)
                foreach (var p in parts[i].cells)
                {
                    if (owner.TryGetValue(p, out int j)) parent[Find(i)] = Find(j);
                    else owner[p] = i;
                }
            var map = new Dictionary<int, Group>();
            var result = new List<Group>();
            for (int i = 0; i < parts.Count; i++)
            {
                int root = Find(i);
                if (!map.TryGetValue(root, out var g)) { g = new Group { Color = parts[i].color }; map[root] = g; result.Add(g); }
                foreach (var p in parts[i].cells) g.Cells.Add(p);
                g.MaxH = Math.Max(g.MaxH, parts[i].h);
                g.MaxV = Math.Max(g.MaxV, parts[i].v);
                g.Square |= parts[i].sq;
            }
            return result;
        }

        private bool IsPortalExit(int r, int c) { foreach (var p in Portals) if (p.Exit.R == r && p.Exit.C == c) return true; return false; }

        // ---- Level Art maskesi (2026-12-12) ------------------------------------------------------------------------------

        private bool[,] _void;
        private int[,] _islands;

        /// <summary>Tahtada boşluk (oynanamaz hücre) var mı.</summary>
        public bool HasMask => _void != null;

        /// <summary>Oynanamaz boşluk: taş, karo, dolum ve çarpışma yok.</summary>
        public bool IsVoid(int r, int c) => _void != null && _void[r, c];

        /// <summary>Yer çekimini bölen hücre: boşluk, sabit engel ya da örtülü taş (boşluğu geçen düşüş yok).</summary>
        private bool Blk(int r, int c) => IsVoid(r, c) || Cells[r, c].Blocks;

        private bool[,] BuildMask(string[] mask)
        {
            if (mask == null) return null;
            var v = new bool[Rows, Cols];
            for (int r = 0; r < Rows; r++) for (int c = 0; c < Cols; c++) v[r, c] = mask[r][c] == '.';
            return v;
        }

        /// <summary>Ada kimliği (4 komşulu bağlı oynanabilir bölge, 1'den; boşluk 0). Maskesiz tahta tek ada.</summary>
        public int IslandOf(int r, int c)
        {
            if (IsVoid(r, c)) return 0;
            if (_void == null) return 1;
            if (_islands == null)
            {
                var isl = new int[Rows, Cols];
                int n = 0;
                var stack = new Stack<SwPos>();
                for (int r0 = 0; r0 < Rows; r0++)
                    for (int c0 = 0; c0 < Cols; c0++)
                    {
                        if (_void[r0, c0] || isl[r0, c0] != 0) continue;
                        n++;
                        isl[r0, c0] = n;
                        stack.Push(new SwPos(r0, c0));
                        while (stack.Count > 0)
                        {
                            var p = stack.Pop();
                            foreach (var q in Neighbors(p))
                                if (!_void[q.R, q.C] && isl[q.R, q.C] == 0) { isl[q.R, q.C] = n; stack.Push(q); }
                        }
                    }
                _islands = isl;
            }
            return _islands[r, c];
        }

        /// <summary>
        /// Yer çekimi ve dolum (01_CORE, 04_PHYSICS): sütun aşağı; sabit engel ve buzlu taş bölmeleri ayırır. Her bölmenin açık
        /// dolum kaynağı vardır: bölme tepesi (tahta üstü ya da engelin altı) ya da tepesi portal çıkışıysa yalnız portal. Portal
        /// boş çıkışa giriş taşını aktarır; taş başına dalgada bir transfer. Her taş için tek olay (başlangıç → son konum).
        /// </summary>
        private void Gravity(SwWave w)
        {
            var start = new Dictionary<int, (int r, int c, bool spawned)>();
            var tele = new Dictionary<int, (int er, int ec, int xr)>();
            var spawnK = new Dictionary<int, int>(); // bölme tepesi anahtarı → bu dalgada doğan sayısı
            for (int guard = 0; guard < 1000; guard++)
            {
                bool changed = false;
                // 1) Bölme içi sıkıştırma (dolumsuz).
                for (int c = 0; c < Cols; c++)
                {
                    int wr = -1;
                    for (int r = Rows - 1; r >= 0; r--)
                    {
                        if (Blk(r, c)) { wr = -1; continue; }
                        if (wr < 0) wr = r;
                        if (!Cells[r, c].HasStone) continue;
                        if (r != wr)
                        {
                            var cell = Cells[r, c];
                            if (!start.ContainsKey(cell.Id)) start[cell.Id] = (r, c, false);
                            Cells[wr, c] = cell; Cells[r, c] = default;
                            changed = true;
                        }
                        wr--;
                    }
                }
                if (changed) continue;
                // 2) Portal aktarımı.
                foreach (var (en, ex) in Portals)
                {
                    var ce = Cells[en.R, en.C];
                    if (!ce.Movable || !Cells[ex.R, ex.C].IsEmpty || tele.ContainsKey(ce.Id)) continue;
                    if (!start.ContainsKey(ce.Id)) start[ce.Id] = (en.R, en.C, false);
                    tele[ce.Id] = (en.R, en.C, ex.R);
                    Cells[ex.R, ex.C] = ce; Cells[en.R, en.C] = default;
                    changed = true;
                }
                if (changed) continue;
                // 3) Dolum: tepesi portal çıkışı olmayan bölmelerin boş tepe hücreleri.
                for (int c = 0; c < Cols; c++)
                    for (int r = 0; r < Rows; r++)
                    {
                        if (Blk(r, c) || Cells[r, c].HasStone) continue;
                        int top = r;
                        while (top - 1 >= 0 && !Blk(top - 1, c)) top--;
                        if (IsPortalExit(top, c)) continue;
                        int key = top * 64 + c;
                        spawnK.TryGetValue(key, out int k);
                        spawnK[key] = k + 1;
                        char ch = Level.Colors[_rng.Next(Level.Colors.Length)];
                        var cell = new SwCell { Color = ch, Id = _nextId++ };
                        Cells[r, c] = cell;
                        start[cell.Id] = (top == 0 ? -1 - k : top, c, true); // engel altı: bölme tepesinde belirir
                        changed = true;
                        break; // sütun başına bir doğum; sıkıştırma sonra
                    }
                if (!changed) break;
            }
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var cell = Cells[r, c];
                    if (!cell.HasStone || !start.TryGetValue(cell.Id, out var st)) continue;
                    if (!st.spawned && st.r == r && st.c == c && !tele.ContainsKey(cell.Id)) continue;
                    var fall = new SwFall { C = c, ToR = r, FromR = st.r, FromC = st.c, Color = cell.Color, Special = cell.Special, Spawned = st.spawned };
                    if (tele.TryGetValue(cell.Id, out var tp)) { fall.Teleport = true; fall.EntryR = tp.er; fall.EntryC = tp.ec; fall.ExitR = tp.xr; }
                    w.Falls.Add(fall);
                }
        }

        // ---- çevre adımı (04_PHYSICS) ---------------------------------------------------------------------------------

        private bool Open(int r, int c) => r >= 0 && r < Rows && c >= 0 && c < Cols && _chan[r, c] && !_rock[r, c] && Cells[r, c].Obstacle == SwObstacle.None
            && !(_gateCell != null && _gateCell[r, c] && !_gatesOpen);

        /// <summary>
        /// Her geçerli hamle sonrası kararlı tahtada çevre adımı: kaynaklar boşalır, malzeme kanalda akar (en fazla 32 alt adım;
        /// kalan sonraki hamlede). Su/lav: önce aşağı, sonra yana (tick paritesine göre sol/sağ sırası), yukarı yok. Kum: aşağı,
        /// sonra çapraz aşağı; suyla karışmaz, tıkanırsa bekler. Hücre kapasitesi 4. Çıkış tüketir; hedef yalnız çıkışa ulaşan
        /// birimle artar. Lav ve su karşılaşınca 1:1 tükenir, hücrede soğumuş kaya kalır.
        /// </summary>
        private void EnvTick(SwTurn t)
        {
            if (!HasEnv || Result != SwResult.Playing) return;
            var step = new SwEnvStep { Before = (int[,])_amt.Clone(), MatBefore = (char[,])_mat.Clone() };
            bool leftFirst = (_envTicks++ & 1) == 0;
            var budget = (int[])_srcRate.Clone();
            var dist = DrainDistance();
            int sub = 0;
            for (; sub < MaxSubSteps; sub++)
            {
                bool moved = false;
                for (int i = 0; i < _src.Length; i++)
                {
                    var p = _src[i];
                    if (_srcLeft[i] <= 0 || !Open(p.R, p.C)) continue;
                    char m = _srcMat[i];
                    if (_mat[p.R, p.C] != '\0' && _mat[p.R, p.C] != m) continue;
                    int add = Math.Min(Math.Min(CellCapacity - _amt[p.R, p.C], _srcLeft[i]), budget[i]);
                    if (add <= 0) continue;
                    _amt[p.R, p.C] += add; _mat[p.R, p.C] = m; _srcLeft[i] -= add; budget[i] -= add; moved = true;
                }
                var snap = (int[,])_amt.Clone();
                var snapMat = (char[,])_mat.Clone();
                for (int r = Rows - 1; r >= 0; r--)
                    for (int k = 0; k < Cols; k++)
                    {
                        int c = leftFirst ? k : Cols - 1 - k;
                        char m = snapMat[r, c];
                        if (m == '\0' || _mat[r, c] != m) continue;
                        int avail = Math.Min(snap[r, c], _amt[r, c]);
                        if (avail <= 0) continue;
                        int sent = Flow(step, r, c, r + 1, c, m, avail);
                        avail -= sent; moved |= sent > 0;
                        if (avail <= 0) continue;
                        int d1 = leftFirst ? -1 : 1, d2 = -d1;
                        if (m == 's')
                        {
                            foreach (int d in new[] { d1, d2 })
                            {
                                if (avail <= 0) break;
                                int sd = Flow(step, r, c, r + 1, c + d, m, avail);
                                avail -= sd; moved |= sd > 0;
                            }
                        }
                        else
                        {
                            foreach (int d in new[] { d1, d2 })
                            {
                                if (avail <= 0) break;
                                int nc = c + d;
                                if (!Open(r, nc)) continue;
                                int own = _amt[r, c], nb = _mat[r, nc] == m ? _amt[r, nc] : (_mat[r, nc] == '\0' ? 0 : -1);
                                if (_outlet[r, nc]) nb = 0;
                                // Çıkışa giden yol üzerindeyse (boşalma mesafesi azalıyorsa) serbest akar; değilse seviyeler eşitlenir.
                                bool downhill = dist[r, nc] < dist[r, c];
                                int want = nb < 0 || downhill ? avail : (own - nb) / 2; // karşı malzemeye (lav/su) tamamı denenir
                                if (want <= 0) continue;
                                int sd = Flow(step, r, c, r, nc, m, Math.Min(avail, want));
                                avail -= sd; moved |= sd > 0;
                            }
                        }
                    }
                if (!moved) break;
            }
            step.SubSteps = sub;
            step.After = (int[,])_amt.Clone();
            step.MatAfter = (char[,])_mat.Clone();
            step.RockAfter = (bool[,])_rock.Clone();
            step.SourceLeft = (int[])_srcLeft.Clone();
            step.GoalsAfter = new int[Goals.Count];
            for (int i = 0; i < Goals.Count; i++) step.GoalsAfter[i] = Goals[i].Remaining;
            t.Env = step;
        }

        /// <summary>
        /// Boşalma mesafesi: her açık kanal hücresinden, aşağı ya da yana adımlarla (yukarı yok) en yakın çıkışa ya da aşağı
        /// açılan hücreye uzaklık. Yatay kanalda suyu çıkışa yönlendirir (eğimde takılmaz, gidip gelmez). Ulaşılamayan: büyük.
        /// </summary>
        private int[,] DrainDistance()
        {
            const int Far = 1 << 20;
            var d = new int[Rows, Cols];
            var q = new Queue<(int r, int c)>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    d[r, c] = Far;
                    if (!Open(r, c)) continue;
                    // Level Art W03: geçitler kapalıyken çark da hedeftir (su çarka yönelir, sayaç dolar).
                    if (_outlet[r, c] || (_wheel != null && _wheel[r, c] && !_gatesOpen)) { d[r, c] = 0; q.Enqueue((r, c)); }
                }
            while (q.Count > 0)
            {
                var (r, c) = q.Dequeue();
                // Öncüller: üstteki hücre (aşağı akar) ve yandakiler (yana akar).
                foreach (var (pr, pc) in new[] { (r - 1, c), (r, c - 1), (r, c + 1) })
                {
                    if (!Open(pr, pc) || d[pr, pc] != Far) continue;
                    d[pr, pc] = d[r, c] + 1;
                    q.Enqueue((pr, pc));
                }
            }
            return d;
        }

        /// <summary>(r,c) → (tr,tc) en çok n birim; aktarılanı döndürür.</summary>
        private int Flow(SwEnvStep step, int r, int c, int tr, int tc, char m, int n)
        {
            if (n <= 0 || !Open(tr, tc)) return 0;
            int moved;
            if (_outlet[tr, tc])
            {
                moved = n;
                if (m == 'w') CollectedWater += n; else if (m == 's') CollectedSand += n; else CollectedLava += n;
                int goal = -1;
                var kind = m == 'w' ? SwGoalKind.Water : m == 's' ? SwGoalKind.Sand : SwGoalKind.Color;
                for (int u = 0; u < n && kind != SwGoalKind.Color; u++) { int g = TakeGoal(kind); if (g >= 0) goal = g; }
                step.Collected.Add((new SwPos(tr, tc), m, n, goal));
            }
            else
            {
                char tm = _mat[tr, tc];
                bool opposite = (m == 'l' && tm == 'w') || (m == 'w' && tm == 'l');
                if (opposite)
                {
                    moved = Math.Min(n, _amt[tr, tc]);
                    _amt[tr, tc] -= moved;
                    Drained += 2 * moved;
                    if (_amt[tr, tc] == 0) { _mat[tr, tc] = '\0'; _rock[tr, tc] = true; }
                }
                else
                {
                    if (tm != '\0' && tm != m) return 0;   // kum suyla karışmaz; tıkanırsa bekler
                    moved = Math.Min(n, CellCapacity - _amt[tr, tc]);
                    if (moved <= 0) return 0;
                    _amt[tr, tc] += moved; _mat[tr, tc] = m;
                    if (_wheel != null && _wheel[tr, tc] && m == 'w')
                    {
                        // Level Art W03: çarktan geçen su sayılır; eşik dolunca bağlı geçitler açılır (bir kez).
                        WheelCount += moved;
                        step.WheelAfter = WheelCount;
                        if (!_gatesOpen && WheelCount >= Level.HpWheel) { _gatesOpen = true; step.GatesOpened = true; }
                    }
                }
            }
            _amt[r, c] -= moved;
            if (_amt[r, c] == 0) _mat[r, c] = '\0';
            return moved;
        }

        // ---- karıştırma ve güvenli kurulum ----------------------------------------------------------------------------

        /// <summary>
        /// Normal taşların renklerini karıştırır (engel, buzlu taş ve özel sabit). Sonuç eşleşmesiz ve hamleli olmalı; 100
        /// denemede olmazsa deterministik yeniden doldurma.
        /// </summary>
        public void Shuffle()
        {
            var pos = new List<SwPos>();
            var colors = new List<char>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (Cells[r, c].Movable && !Cells[r, c].IsSpecial && !Cells[r, c].IsKey) { pos.Add(new SwPos(r, c)); colors.Add(Cells[r, c].Color); }
            for (int attempt = 0; attempt < 100; attempt++)
            {
                if (_void == null)
                {
                    for (int i = colors.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); var t = colors[i]; colors[i] = colors[j]; colors[j] = t; }
                    for (int i = 0; i < pos.Count; i++) Cells[pos[i].R, pos[i].C].Color = colors[i];
                }
                else ShuffleIslands(pos);
                if (!AnyMatch() && HasValidMove()) return;
            }
            SafeRebuild();
        }

        /// <summary>Maskeli tahta (Level Art): renkler yalnız kendi adası içinde karışır; adalar arası taş geçişi olmaz.</summary>
        private void ShuffleIslands(List<SwPos> pos)
        {
            var by = new SortedDictionary<int, List<SwPos>>();
            foreach (var p in pos)
            {
                int id = IslandOf(p.R, p.C);
                if (!by.TryGetValue(id, out var l)) by[id] = l = new List<SwPos>();
                l.Add(p);
            }
            foreach (var l in by.Values)
            {
                var cols = new List<char>();
                foreach (var p in l) cols.Add(Cells[p.R, p.C].Color);
                for (int i = cols.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); var t = cols[i]; cols[i] = cols[j]; cols[j] = t; }
                for (int i = 0; i < l.Count; i++) Cells[l[i].R, l[i].C].Color = cols[i];
            }
        }

        /// <summary>Normal taşları eşleşmesiz yeniden doldurur ve en az bir hamle garanti eder (deterministik).</summary>
        private void SafeRebuild()
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                    {
                        if (!Cells[r, c].Movable || Cells[r, c].IsSpecial || Cells[r, c].IsKey) continue;
                        int start = _rng.Next(Level.Colors.Length);
                        for (int k = 0; k < Level.Colors.Length; k++)
                        {
                            Cells[r, c].Color = Level.Colors[(start + k) % Level.Colors.Length];
                            if (!MatchAt(new SwPos(r, c))) break;
                        }
                    }
                if (!AnyMatch() && HasValidMove()) return;
            }
            Errors.Add($"Bölüm {Level.Id}: güvenli yeniden kurulum hamle bulamadı.");
        }

        // ---- test ve araç yardımcıları --------------------------------------------------------------------------------

        /// <summary>
        /// Yalnız testler: tahtayı doğrudan kur (satır 0 üst). "RWBPT" taş, '.' boş; engeller k (ahşap, bölüm canı),
        /// K (ahşap 2), s çelik, c buzlu kasa, j hazine, g kafes (2×2). Önek + renk: h/v yatay/dikey roket, b bomba,
        /// p prizma, u avcı, l yıldırım, x girdap, i buzlu taş, z zincirli taş. A6: V varil, d/D kapı, n enerji, y/Y anahtar.
        /// </summary>
        public void SetBoardForTest(string[] rows)
        {
            _energyIdx = 0;
            for (int r = 0; r < Rows; r++)
            {
                int c = 0;
                for (int i = 0; i < rows[r].Length; i++, c++)
                {
                    char ch = rows[r][i];
                    if ("kKscjgdDnyYqQmM".IndexOf(ch) >= 0) { Cells[r, c] = FixedCell(Level, ch); continue; }
                    if (ch == 'V') { Cells[r, c] = FixedCell(Level, 'v'); continue; } // varil (v roket öneki)
                    var sp = ch switch
                    {
                        'h' => SwSpecial.RocketH, 'v' => SwSpecial.RocketV, 'b' => SwSpecial.Bomb, 'p' => SwSpecial.Prism,
                        'u' => SwSpecial.Hunter, 'l' => SwSpecial.Lightning, 'x' => SwSpecial.Vortex, _ => SwSpecial.None,
                    };
                    bool ice = ch == 'i', chain = ch == 'z';
                    if (sp != SwSpecial.None || ice || chain) ch = rows[r][++i];
                    Cells[r, c] = new SwCell { Color = ch == '.' ? '\0' : ch, Special = sp, Id = _nextId++ };
                    if (ice) { Cells[r, c].Overlay = SwOverlay.Ice; Cells[r, c].OverlayHp = Level.HpIce; }
                    if (chain) { Cells[r, c].Overlay = SwOverlay.Chain; Cells[r, c].OverlayHp = Level.HpChain; }
                }
            }
            for (int r = 0; r < Rows; r++) for (int c = 0; c < Cols; c++) Cells[r, c].Group = 0;
            GroupCages();
        }

        /// <summary>Test: hücreye malzeme/kaya yazar (kanal olmalı). Korunum toplamı değişmez; yalnız birim testleri için.</summary>
        public void SetEnvForTest(int r, int c, char mat, int amount, bool rock = false)
        {
            _amt[r, c] = amount; _mat[r, c] = amount > 0 ? mat : (char)0; _rock[r, c] = rock;
        }

        /// <summary>Test: hamlesiz tek çevre adımı.</summary>
        public SwEnvStep EnvTickForTest() { var t = new SwTurn(); EnvTick(t); return t.Env; }

        public void SetMovesForTest(int m) => MovesLeft = m;
        /// <summary>Test: hamlesiz tek konveyör adımı (ve ardından ücretsiz çözüm).</summary>
        public SwTurn ConveyorForTest() { var t = new SwTurn(); ConveyorStep(t); return t; }
        public void SetEnergyForTest(int energy, int charge) { Energy = energy; Charge = charge; }
    }
}
