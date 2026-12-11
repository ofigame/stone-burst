using System;
using System.Collections.Generic;

namespace KatKat.Core.Swipe
{
    /// <summary>
    /// Master V2 kaydırma modu kural motoru (01_CORE, 02_SPECIALS, 03_OBSTACLES; A2). Saf C#, Unity'den bağımsız,
    /// deterministik: aynı bölüm + deneme + girdi listesi her zaman aynı sonucu verir. Sıra:
    /// Swap → Validate → ResolveMatches → ResolveSpecialQueue → Damage → Collect → Gravity → Refill → CascadeScan → Evaluate.
    /// Geçersiz swap hamle tüketmez; geçerli hamlede önce sayaç düşer sonra çözülür; zincirleme ücretsizdir (50 dalga
    /// güvenlik sınırı); önce tüm hedefler (son hamlede kazanma öncelikli), sonra hamle = 0 kayıp; kararlı tahtada hamle
    /// yoksa taşlar karıştırılır (engel ve özel sabit, hamle tüketmez).
    /// </summary>
    public sealed class SwEngine
    {
        public const int MaxWaves = 50;
        public const int ScoreStone = 10, ScoreObstacle = 20, ScoreSpecial = 30;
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
        /// <summary>Güvenlik sınırı aşımı ve benzeri hata kayıtları (normal tasarımda boş kalmalı).</summary>
        public List<string> Errors { get; } = new List<string>();

        private SwRng _rng;
        private int _nextId = 1;

        public SwEngine(SwLevel level, int attempt = 0)
        {
            Level = level ?? throw new ArgumentNullException(nameof(level));
            Rows = level.Rows; Cols = level.Cols;
            MovesLeft = level.Moves;
            Goals = new List<SwGoal>();
            foreach (var g in level.Goals) Goals.Add(new SwGoal { Color = g.Color, Obstacle = g.Obstacle, Target = g.Target, Remaining = g.Target });
            Cells = BuildInitial(level);
            _rng = new SwRng(level.Seed * 7919 + attempt * 104729 + 17);
        }

        private SwEngine(SwEngine o)
        {
            Level = o.Level; Rows = o.Rows; Cols = o.Cols;
            Cells = (SwCell[,])o.Cells.Clone();
            Goals = new List<SwGoal>();
            foreach (var g in o.Goals) Goals.Add(g.Copy());
            MovesLeft = o.MovesLeft; Score = o.Score; Result = o.Result; Turns = o.Turns;
            _rng = o._rng.Clone(); _nextId = o._nextId;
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

        // ---- başlangıç tahtası ---------------------------------------------------------------------------------------

        /// <summary>
        /// Bölüm ızgarasından başlangıç tahtası: sabit hücreler aynen, '.' hücreler bölüm tohumuyla hazır eşleşme oluşturmayacak
        /// renklerle. Sonuç eşleşmesiz ve en az bir geçerli hamleli olmalı; 100 denemede bulunamazsa hata (bölüm verisi hatalı).
        /// </summary>
        private SwCell[,] BuildInitial(SwLevel lv)
        {
            var rng = new SwRng(lv.Seed);
            for (int attempt = 0; attempt < 100; attempt++)
            {
                var g = new SwCell[Rows, Cols];
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                    {
                        char ch = lv.Grid[r][c];
                        if (ch == 'k' || ch == 'K') g[r, c] = new SwCell { Obstacle = SwObstacle.Wood, Hp = ch == 'k' ? 1 : 2, Id = _nextId++ };
                        else if (ch != '.') g[r, c] = new SwCell { Color = ch, Id = _nextId++ };
                    }
                Cells = g;
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                    {
                        if (lv.Grid[r][c] != '.') continue;
                        int start = rng.Next(lv.Colors.Length);
                        char pick = lv.Colors[start];
                        for (int k = 0; k < lv.Colors.Length; k++)
                        {
                            char ch = lv.Colors[(start + k) % lv.Colors.Length];
                            g[r, c].Color = ch;
                            if (!MatchAt(new SwPos(r, c))) { pick = ch; break; }
                        }
                        g[r, c] = new SwCell { Color = pick, Id = _nextId++ };
                    }
                if (!AnyMatch() && HasValidMove()) return g;
            }
            throw new InvalidOperationException($"Bölüm {lv.Id}: eşleşmesiz ve hamleli başlangıç tahtası kurulamadı (sabit hücreleri denetle).");
        }

        // ---- eşleşme sorguları ---------------------------------------------------------------------------------------

        private char ColorAt(int r, int c) => r < 0 || r >= Rows || c < 0 || c >= Cols || !Cells[r, c].HasStone ? '\0' : Cells[r, c].Color;

        /// <summary>p hücresinin taşı yatay/dikey 3'lü ya da 2×2 eşleşmenin parçası mı.</summary>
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

        private bool Movable(SwPos p) => InBounds(p) && Cells[p.R, p.C].HasStone;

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
                        SwapCells(p, q);
                        if (ok && score > best) { best = score; a = p; b = q; found = true; }
                    }
                }
            if (found) return true;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (Cells[r, c].IsSpecial) { a = b = new SwPos(r, c); return true; }
            return false;
        }

        private int RunScore(SwPos p)
        {
            char ch = ColorAt(p.R, p.C);
            if (ch == '\0') return 0;
            int h = 1; for (int c = p.C - 1; ColorAt(p.R, c) == ch; c--) h++; for (int c = p.C + 1; ColorAt(p.R, c) == ch; c++) h++;
            int v = 1; for (int r = p.R - 1; ColorAt(r, p.C) == ch; r--) v++; for (int r = p.R + 1; ColorAt(r, p.C) == ch; r++) v++;
            return (h >= 3 ? h : 0) + (v >= 3 ? v : 0);
        }

        // ---- girdiler -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Oyuncu a'daki taşı b'ye kaydırdı (b = swap hedefi). Normal swap yeni eşleşme kurmazsa geçersiz: tahta ve hamle
        /// değişmez. Özel taşla swap her zaman geçerlidir; özel taş yeni yerinde ateşlenir.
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
            var fires = new List<(SwPos p, char target)>();
            // Özel taş artık karşı hücrede: a'daki özel b'de, b'deki özel a'da. Prizma takas edilen normal rengi siler.
            if (sa) fires.Add((b, sb ? '\0' : Cells[a.R, a.C].Color));
            if (sb) fires.Add((a, sa ? '\0' : Cells[b.R, b.C].Color));
            Resolve(t, b, a, fires);
            return Finish(t, true);
        }

        /// <summary>Özel taşa dokunma: geçerli, bir hamle.</summary>
        public SwTurn Tap(SwPos p)
        {
            var t = new SwTurn { A = p, B = p, IsTap = true };
            if (Result != SwResult.Playing || !InBounds(p) || !Cells[p.R, p.C].IsSpecial) return Finish(t, false);
            t.Valid = true;
            MovesLeft--;
            Turns++;
            Resolve(t, p, p, new List<(SwPos, char)> { (p, '\0') });
            return Finish(t, true);
        }

        private SwTurn Finish(SwTurn t, bool evaluate)
        {
            if (evaluate) Evaluate(t);
            t.Result = Result; t.MovesLeft = MovesLeft; t.Score = Score;
            return t;
        }

        private void Evaluate(SwTurn t)
        {
            if (AllGoalsDone) { Result = SwResult.Win; return; }     // son hamlede kazanma öncelikli
            if (MovesLeft <= 0) { Result = SwResult.Lose; return; }
            if (!HasValidMove())
            {
                Shuffle();
                t.Shuffled = true;
                t.AfterShuffle = (SwCell[,])Cells.Clone();
            }
        }

        // ---- çözüm döngüsü --------------------------------------------------------------------------------------------

        private sealed class Group
        {
            public readonly HashSet<SwPos> Cells = new HashSet<SwPos>();
            public char Color;
            public int MaxH, MaxV;
            public bool Square;
        }

        private void Resolve(SwTurn t, SwPos target, SwPos source, List<(SwPos p, char target)> initialFires)
        {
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
                if (groups.Count == 0 && (wave > 0 || initialFires.Count == 0)) break;
                var w = new SwWave();
                t.Waves.Add(w);
                var cleared = new HashSet<SwPos>();
                var newborn = new HashSet<SwPos>();
                var fireQueue = new Queue<(SwPos p, char target, int fromFire, int delay)>();
                var queuedIds = new HashSet<int>();

                // Oyuncunun özel taş hamlesi (yalnız ilk dalga).
                if (wave == 0)
                    foreach (var f in initialFires)
                        if (queuedIds.Add(Cells[f.p.R, f.p.C].Id)) fireQueue.Enqueue((f.p, f.target, -1, 0));

                // Eşleşmeler: grup başına en çok bir özel; konum swap hedefi, sonra kaynak, sonra en alt / en sol.
                var adjacentObstacles = new HashSet<SwPos>();
                foreach (var g in groups)
                {
                    var kind = SpecialFor(g);
                    SwPos? born = null;
                    if (kind != SwSpecial.None)
                    {
                        SwPos? pick = null;
                        if (wave == 0 && g.Cells.Contains(target) && !Cells[target.R, target.C].IsSpecial) pick = target;
                        else if (wave == 0 && g.Cells.Contains(source) && !Cells[source.R, source.C].IsSpecial) pick = source;
                        else
                            foreach (var p in g.Cells)
                                if (!Cells[p.R, p.C].IsSpecial && (pick == null || p.R > pick.Value.R || (p.R == pick.Value.R && p.C < pick.Value.C))) pick = p;
                        born = pick; // uygun hücre yoksa oluşum ertelenir (bu grup normal kırılır)
                    }
                    foreach (var p in Sorted(g.Cells))
                    {
                        foreach (var n in Neighbors(p))
                            if (Cells[n.R, n.C].Obstacle != SwObstacle.None) adjacentObstacles.Add(n);
                        if (cleared.Contains(p)) continue;
                        var cell = Cells[p.R, p.C];
                        if (cell.IsSpecial)
                        {
                            // Eşleşmeye giren özel taş tetiklenir (kuyrukta hücresi silinir).
                            if (queuedIds.Add(cell.Id)) fireQueue.Enqueue((p, '\0', -1, 0));
                            continue;
                        }
                        if (born.HasValue && born.Value == p)
                        {
                            var c = Collect(w, p, -1, 0);
                            c.BecomesSpecial = true;
                            Cells[p.R, p.C] = new SwCell { Color = g.Color, Special = kind, Id = _nextId++ };
                            w.Born.Add(new SwBorn { P = p, Kind = kind, Color = g.Color });
                            newborn.Add(p);
                            cleared.Add(p);
                            continue;
                        }
                        Collect(w, p, -1, 0);
                        cleared.Add(p);
                    }
                }
                // Komşu eşleşme hasarı: her engel dalga başına tek normal hasar.
                foreach (var o in Sorted(adjacentObstacles)) Damage(w, o, -1, 0);

                // Özel kuyruğu: kaynak kimliğiyle tek çalışır; farklı özel kaynaklar ayrı hasar verir.
                while (fireQueue.Count > 0)
                {
                    var (p, tgt, parent, delay0) = fireQueue.Dequeue();
                    var cell = Cells[p.R, p.C];
                    if (!cell.IsSpecial) continue;
                    var fire = new SwFire { P = p, Kind = cell.Special, Color = cell.Color, Parent = parent, ParentDelay = delay0 };
                    int fi = w.Fires.Count;
                    w.Fires.Add(fire);
                    Score += ScoreSpecial;
                    if (cell.Special == SwSpecial.Prism) fire.TargetColor = tgt != '\0' ? tgt : MostFrequentColor();
                    Collect(w, p, fi, 0);
                    cleared.Add(p);
                    fire.Area.AddRange(Area(fire));
                    foreach (var q in fire.Area)
                    {
                        if (q == p) continue;
                        int d = Math.Abs(q.R - p.R) + Math.Abs(q.C - p.C);
                        var qc = Cells[q.R, q.C];
                        if (qc.Obstacle != SwObstacle.None) { Damage(w, q, fi, d); continue; }
                        if (!qc.HasStone || cleared.Contains(q) || newborn.Contains(q)) continue; // doğduğu dalgada tetiklenmez
                        if (qc.IsSpecial)
                        {
                            if (queuedIds.Add(qc.Id)) fireQueue.Enqueue((q, '\0', fi, d));
                            continue;
                        }
                        Collect(w, q, fi, d);
                        cleared.Add(q);
                    }
                }

                Gravity(w);
                w.ScoreAfter = Score;
                w.GoalsAfter = new int[Goals.Count];
                for (int i = 0; i < Goals.Count; i++) w.GoalsAfter[i] = Goals[i].Remaining;
            }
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
            for (int i = 0; i < Goals.Count; i++)
                if (Goals[i].IsColor && Goals[i].Color == cell.Color && Goals[i].Remaining > 0) { Goals[i].Remaining--; c.Goal = i; break; }
            Score += ScoreStone;
            Cells[p.R, p.C] = default;
            w.Clears.Add(c);
            return c;
        }

        private void Damage(SwWave w, SwPos p, int fire, int delay)
        {
            var cell = Cells[p.R, p.C];
            if (cell.Obstacle == SwObstacle.None || cell.Hp <= 0) return;
            cell.Hp--;
            Score += ScoreObstacle;
            var h = new SwHit { P = p, Obstacle = cell.Obstacle, HpAfter = cell.Hp, Fire = fire, Delay = delay };
            if (cell.Hp == 0)
            {
                // Hedef ilerlemesi HP0 anında bir kez; hücre refill'e açılır.
                for (int i = 0; i < Goals.Count; i++)
                    if (Goals[i].Obstacle == cell.Obstacle && Goals[i].Remaining > 0) { Goals[i].Remaining--; h.Goal = i; break; }
                cell = default;
            }
            Cells[p.R, p.C] = cell;
            w.Hits.Add(h);
        }

        private char MostFrequentColor()
        {
            var n = new int[ColorOrder.Length];
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var cell = Cells[r, c];
                    if (cell.HasStone && !cell.IsSpecial) { int i = ColorOrder.IndexOf(cell.Color); if (i >= 0) n[i]++; }
                }
            int best = 0;
            for (int i = 1; i < n.Length; i++) if (n[i] > n[best]) best = i; // eşitlikte R, W, B, P, T sırası
            return ColorOrder[best];
        }

        private List<SwPos> Area(SwFire f)
        {
            var a = new List<SwPos>();
            switch (f.Kind)
            {
                case SwSpecial.RocketH:
                    for (int c = 0; c < Cols; c++) a.Add(new SwPos(f.P.R, c));
                    break;
                case SwSpecial.RocketV:
                    for (int r = 0; r < Rows; r++) a.Add(new SwPos(r, f.P.C));
                    break;
                case SwSpecial.Bomb:
                    for (int r = f.P.R - 1; r <= f.P.R + 1; r++)
                        for (int c = f.P.C - 1; c <= f.P.C + 1; c++)
                            if (InBounds(new SwPos(r, c))) a.Add(new SwPos(r, c));
                    break;
                case SwSpecial.Prism:
                    for (int r = 0; r < Rows; r++)
                        for (int c = 0; c < Cols; c++)
                            if (Cells[r, c].HasStone && Cells[r, c].Color == f.TargetColor) a.Add(new SwPos(r, c));
                    break;
            }
            // Sıralı darbe: merkeze yakın önce.
            a.Sort((x, y) =>
            {
                int dx = Math.Abs(x.R - f.P.R) + Math.Abs(x.C - f.P.C), dy = Math.Abs(y.R - f.P.R) + Math.Abs(y.C - f.P.C);
                return dx != dy ? dx.CompareTo(dy) : x.R != y.R ? x.R.CompareTo(y.R) : x.C.CompareTo(y.C);
            });
            return a;
        }

        /// <summary>Öncelik: 5+ düz prizma; L/T bomba; 4 düz roket (yatay→yatay, dikey→dikey); 2×2 avcı (A3). Kapalıysa normal.</summary>
        private SwSpecial SpecialFor(Group g)
        {
            var on = Level.Specials;
            if (g.MaxH >= 5 || g.MaxV >= 5) return (on & SwSpecialSet.Prism) != 0 ? SwSpecial.Prism : SwSpecial.None;
            if (g.MaxH >= 3 && g.MaxV >= 3) return (on & SwSpecialSet.Bomb) != 0 ? SwSpecial.Bomb : SwSpecial.None;
            if (g.MaxH == 4) return (on & SwSpecialSet.Rocket) != 0 ? SwSpecial.RocketH : SwSpecial.None;
            if (g.MaxV == 4) return (on & SwSpecialSet.Rocket) != 0 ? SwSpecial.RocketV : SwSpecial.None;
            return SwSpecial.None; // 2×2 avcı A3'te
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
            int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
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

        /// <summary>
        /// Yer çekimi ve dolum: sütun aşağı; sabit engel sütunu bölmelere ayırır. A2'de her bölmenin dolum kaynağı bölmenin
        /// tepesidir (tahta üstü ya da engelin hemen altı).
        /// </summary>
        private void Gravity(SwWave w)
        {
            for (int c = 0; c < Cols; c++)
            {
                int bottom = Rows - 1;
                while (bottom >= 0)
                {
                    while (bottom >= 0 && Cells[bottom, c].Obstacle != SwObstacle.None) bottom--;
                    if (bottom < 0) break;
                    int top = bottom;
                    while (top - 1 >= 0 && Cells[top - 1, c].Obstacle == SwObstacle.None) top--;
                    int wr = bottom;
                    for (int r = bottom; r >= top; r--)
                    {
                        if (!Cells[r, c].HasStone) continue;
                        if (r != wr)
                        {
                            var cell = Cells[r, c];
                            Cells[wr, c] = cell; Cells[r, c] = default;
                            w.Falls.Add(new SwFall { C = c, FromR = r, ToR = wr, Color = cell.Color, Special = cell.Special });
                        }
                        wr--;
                    }
                    for (int r = wr, i = 0; r >= top; r--, i++)
                    {
                        char ch = Level.Colors[_rng.Next(Level.Colors.Length)];
                        Cells[r, c] = new SwCell { Color = ch, Id = _nextId++ };
                        w.Falls.Add(new SwFall { C = c, FromR = top - 1 - i, ToR = r, Color = ch, Spawned = true });
                    }
                    bottom = top - 1;
                }
            }
        }

        // ---- karıştırma ve güvenli kurulum ----------------------------------------------------------------------------

        /// <summary>
        /// Normal taşların renklerini karıştırır (engel ve özel sabit). Sonuç eşleşmesiz ve hamleli olmalı; 100 denemede
        /// olmazsa deterministik yeniden doldurma.
        /// </summary>
        public void Shuffle()
        {
            var pos = new List<SwPos>();
            var colors = new List<char>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (Cells[r, c].HasStone && !Cells[r, c].IsSpecial) { pos.Add(new SwPos(r, c)); colors.Add(Cells[r, c].Color); }
            for (int attempt = 0; attempt < 100; attempt++)
            {
                for (int i = colors.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); var t = colors[i]; colors[i] = colors[j]; colors[j] = t; }
                for (int i = 0; i < pos.Count; i++) Cells[pos[i].R, pos[i].C].Color = colors[i];
                if (!AnyMatch() && HasValidMove()) return;
            }
            SafeRebuild();
        }

        /// <summary>Normal taşları eşleşmesiz yeniden doldurur ve en az bir hamle garanti eder (deterministik).</summary>
        private void SafeRebuild()
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                    {
                        if (!Cells[r, c].HasStone || Cells[r, c].IsSpecial) continue;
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

        /// <summary>Yalnız testler: tahtayı doğrudan kur ("RWBT" taş, 'k' kasa, satır 0 üst). Özel: h/v/b/p + renk sonraki.</summary>
        public void SetBoardForTest(string[] rows)
        {
            for (int r = 0; r < Rows; r++)
            {
                int c = 0;
                for (int i = 0; i < rows[r].Length; i++, c++)
                {
                    char ch = rows[r][i];
                    if (ch == 'k' || ch == 'K') { Cells[r, c] = new SwCell { Obstacle = SwObstacle.Wood, Hp = ch == 'k' ? 1 : 2, Id = _nextId++ }; continue; }
                    var sp = ch switch { 'h' => SwSpecial.RocketH, 'v' => SwSpecial.RocketV, 'b' => SwSpecial.Bomb, 'p' => SwSpecial.Prism, _ => SwSpecial.None };
                    if (sp != SwSpecial.None) { ch = rows[r][++i]; }
                    Cells[r, c] = new SwCell { Color = ch == '.' ? '\0' : ch, Special = sp, Id = _nextId++ };
                }
            }
        }

        public void SetMovesForTest(int m) => MovesLeft = m;
    }
}
