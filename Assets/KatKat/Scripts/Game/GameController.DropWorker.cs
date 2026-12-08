using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-08 işçi bölümü (kullanıcı: "yılan bölümü gibi kafeste bekleyen işçimiz olsun. Daha önce verdiğim bir 3d model karakter vardı
    /// onu kullanırız. Bu karakter kafesten çıkacak. ve kasa itme oyunu oynayacak tahtada"; önerilen kurallar onaylandı: "Evet, başla").
    /// <para>Renk görevi bitince taşlar donar, kafes açılır, işçi yürüyerek tahtaya çıkar. Kapı açılırken oyun, kasaları hedeflerden geriye
    /// doğru çekerek (ters oynatma) çözümü kesin bir bulmaca kurar: ahşap kasalar ve parlayan hedef hücreler. Oyuncu kaydırdıkça işçi bir hücre
    /// yürür; önünde kasa varsa ve kasanın önü boşsa iter. Taşlar, çelik kasalar ve tahta kenarı duvardır. Hamle sınırlı (çözüm yolunun
    /// biraz fazlası); geri al ve baştan dene serbesttir (hamleyi geri verir). Bütün kasalar hedefteyse işçi sevinir, bölüm kazanılır;
    /// hamle biterse kayıp.</para>
    /// </summary>
    public sealed partial class GameController
    {
        public const float WorkStepSec = 0.2f, WorkPushSec = 0.3f, WorkExitSec = 1.2f, WorkPartySec = 2.2f;

        private bool _workOn, _workWon, _workLost;
        private float _workDoor, _workExitT, _workMoveT = 1f, _workMoveDur = 1f, _workParty = -1f, _workBump = -1f;
        private Vector2Int _workPos, _workFrom, _workDir = new Vector2Int(0, -1);
        private bool _workPushing;
        private readonly List<Vector2Int> _workCrates = new List<Vector2Int>();
        private readonly List<Vector2Int> _workTargets = new List<Vector2Int>();
        private readonly List<WorkSnap> _workUndo = new List<WorkSnap>();
        private int _workMovesMax;
        private Vector2Int? _workQueued;
        private bool _workHeld, _workSwiped, _workStuckShown;
        private Vector2 _workPress;
        private float _workHappy = -1f;

        private struct WorkSnap
        {
            public Vector2Int Pos, Dir;
            public int Crate;               // itilen kasanın sırası (-1: yalnız yürüdü)
            public Vector2Int CrateFrom;
        }

        /// <summary>Bu bölüm işçi bölümü mü (0 değil).</summary>
        public int DropWorkerKind => Drop3DActive && _level != null ? _level.DropWorker : 0;
        public bool DropWorkerOn => _workOn;
        public Vector2Int DropWorkerPos => _workPos;
        public IReadOnlyList<Vector2Int> DropWorkerCrates => _workCrates;
        public IReadOnlyList<Vector2Int> DropWorkerTargets => _workTargets;
        public int DropWorkerPlaced { get { int n = 0; foreach (var c in _workCrates) if (_workTargets.Contains(c)) n++; return n; } }
        /// <summary>Yılan ya da işçi aşaması (taşlar donuk, blok/yerçekimi yok).</summary>
        private bool DropPhase2 => _snakeOn || _snakeWon || _workOn || _workWon;
        private bool WorkerOutOfMoves => _workLost;

        /// <summary>Bölüm başında: işçi kafeste bekler (etrafına bakınır).</summary>
        private void DropWorkerReset()
        {
            _workOn = _workWon = _workLost = false;
            _workDoor = 0f; _workExitT = 0f; _workMoveT = 1f; _workParty = -1f; _workBump = -1f; _workHappy = -1f;
            _workCrates.Clear(); _workTargets.Clear(); _workUndo.Clear();
            _workQueued = null; _workHeld = false; _workStuckShown = false; _workPushing = false;
            if (DropWorkerKind <= 0 || _session == null) return;
            var b = _session.State.Board;
            _workPos = _workFrom = new Vector2Int(SnakeExitX, b.Height - 1);
            _workDir = new Vector2Int(0, -1);
            _hud.DropSnakeShow(true, true);
            _hud.WorkerUndo = DropWorkerUndo;
            _hud.WorkerRestart = DropWorkerRestart;
            DropWorkerShowNow();
        }

        /// <summary>Renk görevi bitti: bulmaca kurulur, kapı açılır, işçi çıkar.</summary>
        private void DropWorkerBegin()
        {
            if (_workOn || _workWon) return;
            _workOn = true;
            _loose.Clear();
            DropShow(); // havadaki blok da kalkar
            _dropFast = false;
            CancelBoosterMode();
            var s = _session.State;
            var b = s.Board;
            int cx = SnakeExitX;
            // Renk görevi tahta doluyken de bitebilir: kalan taşlar yerinde kırılır (yılanın taş kırışı), kasalar kalkar; tahta açık alan olur.
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    var c = b[x, y];
                    if (!c.Active) continue;
                    if (c.Layers.Count > 0 || c.HasSpecial || c.IceHitsRemaining > 0) SnakeChewStone(new Vector2Int(x, y));
                    c.Crate = 0; c.CrateFixed = false;
                }
            var rng = new System.Random(DropSeedOverride ?? System.Environment.TickCount);
            int n = Mathf.Max(1, _level.DropWorkerCrates > 0 ? _level.DropWorkerCrates : 2);
            int pulls = Mathf.Max(2, _level.DropWorkerPulls > 0 ? _level.DropWorkerPulls : 4);
                        // Duvarlar (çelik kasalar) bulmacayla birlikte seçilir; 150. bölümden sonra kasa en az iki kez yön değiştirir.
            int minTurns = _dropLv >= 150 ? 2 : 1;
            int len = WorkBuild(b, new Vector2Int(cx, b.Height - 1), n, pulls, minTurns, rng, _workCrates, _workTargets);
            if (len < 0)
            {
                // Tahtada yer yok (çok taş kaldı): bulmaca kurulamadı, bölüm kazanılır.
                _workOn = false; _workWon = true;
                _hud.DropSnakeShow(false);
                DropWin();
                return;
            }
            foreach (var c in _workCrates) { b[c.x, c.y].Crate = 1; b[c.x, c.y].CrateFixed = false; }
            _workMovesMax = Mathf.CeilToInt(len * 1.35f) + 6;
            s.MovesLeft = _workMovesMax;
            _hud.SetMoves(s.MovesLeft);
            _board.Sync(s);
            _workPos = _workFrom = new Vector2Int(cx, b.Height - 1);
            _workDir = new Vector2Int(0, -1);
            _workDoor = 0f; _workExitT = 0f; _workMoveT = 1f;
            _hud.DropWorkerGoal(_workCrates.Count, DropWorkerPlaced);
            _hud.DropWorkerButtons(true);
            _hud.ShowToast(KatKat.UI.Loc.T("drop.worker.open"), 2.8f);
            _sound.Play(Sfx.ClipOpen);
            Haptics.Medium();
            DropWorkerShowNow();
        }

        /// <summary>
        /// 2026-12-08 (kullanıcı: "bu blok bulmacası kolay değil mi hedef direk kasanın önünde" → önerilen kurallar: "Yap"): duvar dizilimi
        /// bulmacayla birlikte seçilir. Birkaç rastgele duvar dizilimi denenir; her birinde WorkGenerate en iyi puanlı bulmacayı arar, en
        /// yüksek puanlı dizilim + bulmaca kalır. <paramref name="minTurns"/>: kasanın en az kaç kez yön değiştirmesi gerektiği.
        /// </summary>
        public static int WorkBuild(BoardState b, Vector2Int start, int crates, int pulls, int minTurns, System.Random rng,
            List<Vector2Int> outCrates, List<Vector2Int> outTargets)
        {
            int wallCount = Mathf.RoundToInt(b.Width * b.Height * 0.11f);
            float bestScore = float.MinValue; int bestLen = -1;
            List<Vector2Int> bestWalls = null, bestC = null, bestT = null;
            var cr = new List<Vector2Int>(); var tg = new List<Vector2Int>();
            for (int layout = 0, layouts = crates >= 2 ? 3 : 6; layout < layouts; layout++)
            {
                var walls = WorkWalls(b, start, wallCount, rng);
                int len = WorkGenerate(b, start, crates, pulls, minTurns, rng, cr, tg, out float score);
                if (len >= 0 && score > bestScore) { bestScore = score; bestLen = len; bestWalls = walls; bestC = new List<Vector2Int>(cr); bestT = new List<Vector2Int>(tg); }
                foreach (var w in walls) { b[w.x, w.y].Crate = 0; b[w.x, w.y].CrateFixed = false; }
            }
            outCrates.Clear(); outTargets.Clear();
            if (bestLen < 0) return -1;
            foreach (var w in bestWalls) { b[w.x, w.y].Crate = 2; b[w.x, w.y].CrateFixed = true; }
            outCrates.AddRange(bestC); outTargets.AddRange(bestT);
            return bestLen;
        }

        /// <summary>Boş hücrelere en çok <paramref name="count"/> çelik kasa; her biri ancak boş alanı ikiye bölmüyorsa kalır. Dönüş: konanlar.</summary>
        public static List<Vector2Int> WorkWalls(BoardState b, Vector2Int start, int count, System.Random rng)
        {
            var cells = new List<Vector2Int>();
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (!(x == start.x && y >= start.y - 2) && WorkFloor(b, new Vector2Int(x, y))) cells.Add(new Vector2Int(x, y));
            for (int i = cells.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (cells[i], cells[j]) = (cells[j], cells[i]); }
            var placed = new List<Vector2Int>();
            foreach (var p in cells)
            {
                if (placed.Count >= count) break;
                int before = WorkDistances(b, start, null).Count;
                var c = b[p.x, p.y];
                c.Crate = 2; c.CrateFixed = true;
                if (WorkDistances(b, start, null).Count != before - 1) { c.Crate = 0; c.CrateFixed = false; continue; }
                placed.Add(p);
            }
            return placed;
        }

        private static bool WorkFloor(BoardState b, Vector2Int p)
        {
            if (!b.InBounds(p.x, p.y)) return false;
            var c = b[p.x, p.y];
            return c.Active && c.Layers.Count == 0 && c.Crate <= 0 && !c.HasSpecial && c.IceHitsRemaining <= 0;
        }

        /// <summary>
        /// Çözümü kesin bulmaca: hedeflere konan kasalar ters yönde (işçi kasayı kendine çekerek) çekilir; ters oynatmanın tersi geçerli bir
        /// çözümdür. Kurallar: her kasa hedefinden en az 3 karo uzakta ve hedefiyle aynı satır/sütunda değil (en az bir köşe dönüşü), kasa
        /// başına en az <paramref name="minTurns"/> yön değişimi. Puan: itme + 3×dönüş + 2×yeniden konumlanma (işçinin kasanın başka yanına
        /// dolaşması). Tek kasada kesin çözücü en kısa çözümü bulur; kurallar o çözüme göre de sağlanmalı, hamle bütçesi ondan hesaplanır.
        /// Dönüş: çözüm yolunun uzunluğu (yürüme + itme), kurulamazsa -1.
        /// </summary>
        public static int WorkGenerate(BoardState b, Vector2Int start, int crates, int pulls, int minTurns, System.Random rng,
            List<Vector2Int> outCrates, List<Vector2Int> outTargets, out float bestScore)
        {
            outCrates.Clear(); outTargets.Clear();
            bestScore = float.MinValue;
            var region = WorkReach(b, start, null);
            var cand = new List<Vector2Int>();
            foreach (var p in region)
                if (!(p.x == start.x && p.y >= start.y - 1)) cand.Add(p);
            int best = -1;
            List<Vector2Int> bestC = null, bestT = null;
            for (int n = crates; n >= 1 && best < 0; n--)
            {
                if (cand.Count < n * 4) continue;
                for (int attempt = 0, tries = n >= 2 ? 40 : 70; attempt < tries; attempt++)
                {
                    var targets = new List<Vector2Int>();
                    for (int guard = 0; targets.Count < n && guard < 200; guard++)
                    {
                        var t = cand[rng.Next(cand.Count)];
                        if (!targets.Contains(t)) targets.Add(t);
                    }
                    if (targets.Count < n) continue;
                    var cr = new List<Vector2Int>(targets);
                    var player = cand[rng.Next(cand.Count)];
                    if (cr.Contains(player)) continue;
                    int length = 0, done = 0, lastCrate = -1, pushes = 0, repos = 0;
                    var turns = new int[n];
                    var lastDirOf = new Vector2Int[n];
                    Vector2Int lastDir = Vector2Int.zero;
                    for (int step = 0; step < pulls * 8 && done < pulls * n; step++)
                    {
                        var dist = WorkDistances(b, player, cr);
                        var opts = new List<(int ci, Vector2Int p, Vector2Int e, int w)>();
                        for (int ci = 0; ci < cr.Count; ci++)
                            foreach (var e in WorkDirs)
                            {
                                var p = cr[ci] - e;
                                var back = p - e;
                                if (!WorkFloor(b, p) || !WorkFloor(b, back) || cr.Contains(p) || cr.Contains(back)) continue;
                                if (!dist.TryGetValue(p, out _)) continue;
                                if (p.x == start.x && p.y >= start.y - 1) continue; // çıkış koridoruna kasa çekilmez
                                // Aynı kasayı başka yöne çekmek (köşe) öne çıkar; düz çizgi de olur ama daha az.
                                int w = ci == lastCrate && e == lastDir ? 3 : ci == lastCrate ? 5 : 2;
                                opts.Add((ci, p, e, w));
                            }
                        if (opts.Count == 0) break;
                        int sum = 0; foreach (var o in opts) sum += o.w;
                        int r = rng.Next(sum);
                        var pick = opts[0];
                        foreach (var o in opts) { r -= o.w; if (r < 0) { pick = o; break; } }
                        int walkTo = dist[pick.p];
                        length += walkTo + 1;
                        if (walkTo > 0 || pick.ci != lastCrate) repos++;
                        if (lastDirOf[pick.ci] != Vector2Int.zero && lastDirOf[pick.ci] != pick.e) turns[pick.ci]++;
                        lastDirOf[pick.ci] = pick.e;
                        cr[pick.ci] = pick.p;
                        player = pick.p - pick.e;
                        lastCrate = pick.ci; lastDir = pick.e;
                        done++; pushes++;
                    }
                    bool ok = done >= n * 2 && !cr.Contains(start);
                    int turnSum = 0;
                    for (int i = 0; ok && i < cr.Count; i++)
                    {
                        if (targets.Contains(cr[i])) ok = false;
                        else if (Mathf.Abs(cr[i].x - targets[i].x) + Mathf.Abs(cr[i].y - targets[i].y) < 3) ok = false;
                        else if (cr[i].x == targets[i].x || cr[i].y == targets[i].y) ok = false;
                        else if (turns[i] < minTurns) ok = false;
                        turnSum += turns[i];
                    }
                    if (!ok) continue;
                    var fromStart = WorkDistances(b, start, cr);
                    if (!fromStart.TryGetValue(player, out int walk)) continue;
                    length += walk;
                    float pre = pushes + 3f * turnSum + 2f * repos + 1f;
                    if (pre <= bestScore) continue;
                    if (n == 1)
                    {
                        // Kesin çözücü: en kısa çözüm de kurallara uymalı (oyuncunun bulacağı kestirme yol kolay olmasın).
                        if (!WorkSolve1(b, start, cr[0], targets[0], out int optMoves, out int optPushes, out int optTurns)) continue;
                        if (optTurns < minTurns || optPushes < 3) continue;
                        length = optMoves;
                        pushes = optPushes; turnSum = optTurns;
                    }
                    float score = pushes + 3f * turnSum + 2f * repos + (float)rng.NextDouble();
                    if (score > bestScore) { bestScore = score; best = length; bestC = cr; bestT = targets; }
                }
            }
            if (best < 0) return -1;
            outCrates.AddRange(bestC);
            outTargets.AddRange(bestT);
            return best;
        }

        /// <summary>Tek kasa için kesin çözücü (işçi, kasa) durumları üzerinde enine arama: en az hamleli çözüm; itme ve kasanın yön değişimi sayısı.</summary>
        public static bool WorkSolve1(BoardState b, Vector2Int start, Vector2Int crate, Vector2Int target, out int moves, out int pushes, out int turns)
        {
            moves = pushes = turns = 0;
            int W = b.Width, H = b.Height, N = W * H;
            int Key(Vector2Int pl, Vector2Int c) => (pl.y * W + pl.x) * N + c.y * W + c.x;
            var prev = new int[N * N];
            var dirOf = new sbyte[N * N]; // -1 yürüme, 0-3 itme yönü
            for (int i = 0; i < prev.Length; i++) prev[i] = -2; // -2 görülmedi, -1 başlangıç
            var q = new Queue<(Vector2Int pl, Vector2Int c)>();
            int k0 = Key(start, crate);
            prev[k0] = -1; dirOf[k0] = -1; q.Enqueue((start, crate));
            int goal = -1;
            while (q.Count > 0)
            {
                var (pl, c) = q.Dequeue();
                int k = Key(pl, c);
                if (c == target) { goal = k; break; }
                for (int d = 0; d < 4; d++)
                {
                    var np = pl + WorkDirs[d];
                    if (!WorkFloor(b, np)) continue;
                    var nc = c;
                    bool push = np == c;
                    if (push) { nc = c + WorkDirs[d]; if (!WorkFloor(b, nc)) continue; }
                    int nk = Key(np, nc);
                    if (prev[nk] != -2) continue;
                    prev[nk] = k; dirOf[nk] = (sbyte)(push ? d : -1);
                    q.Enqueue((np, nc));
                }
            }
            if (goal < 0) return false;
            int lastPush = -1;
            for (int k = goal; prev[k] >= 0; k = prev[k])
            {
                moves++;
                int d = dirOf[k];
                if (d < 0) continue;
                pushes++;
                if (lastPush >= 0 && lastPush != d) turns++;
                lastPush = d;
            }
            return true;
        }

        private static readonly Vector2Int[] WorkDirs = { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) };

        private static List<Vector2Int> WorkReach(BoardState b, Vector2Int s, List<Vector2Int> crates) => new List<Vector2Int>(WorkDistances(b, s, crates).Keys);

        /// <summary>İşçinin yürüme uzaklıkları (kasalar ve duvarlar kapalı).</summary>
        private static Dictionary<Vector2Int, int> WorkDistances(BoardState b, Vector2Int s, List<Vector2Int> crates)
        {
            var d = new Dictionary<Vector2Int, int>();
            if (!WorkFloor(b, s)) return d;
            var q = new Queue<Vector2Int>();
            d[s] = 0; q.Enqueue(s);
            while (q.Count > 0)
            {
                var p = q.Dequeue();
                foreach (var e in WorkDirs)
                {
                    var n = p + e;
                    if (d.ContainsKey(n) || !WorkFloor(b, n) || (crates != null && crates.Contains(n))) continue;
                    d[n] = d[p] + 1;
                    q.Enqueue(n);
                }
            }
            return d;
        }

        /// <summary>Her kare (işçi aşamasında DropTick yerine).</summary>
        private void DropWorkerTick(float dt)
        {
            if (_workWon || !_workOn) { DropWorkerShowNow(); return; }
            if (_workDoor < 1f) { _workDoor = Mathf.Min(1f, _workDoor + dt / SnakeDoorSec); DropWorkerShowNow(); return; }
            if (_workExitT < 1f) { _workExitT = Mathf.Min(1f, _workExitT + dt / WorkExitSec); DropWorkerShowNow(); return; }
            if (_workBump >= 0f) { _workBump += dt; if (_workBump > 0.25f) _workBump = -1f; }
            if (_workHappy >= 0f) { _workHappy += dt; if (_workHappy > 1.6f) _workHappy = -1f; }
            if (_workParty >= 0f)
            {
                _workParty += dt;
                if (_workParty >= WorkPartySec) { _workParty = -1f; DropWorkerWin(); }
                DropWorkerShowNow();
                return;
            }
            if (_workMoveT < 1f)
            {
                _workMoveT = Mathf.Min(1f, _workMoveT + dt / _workMoveDur);
                if (_workMoveT >= 1f) WorkArrived();
            }
            if (_workMoveT >= 1f && _workQueued.HasValue && _workOn && _workParty < 0f)
            {
                var q = _workQueued.Value;
                _workQueued = null;
                WorkTry(q);
            }
            DropWorkerShowNow();
        }

        /// <summary>Yön ver (girdi ve testler). Yürürken verilen yön sıraya alınır.</summary>
        public void DropWorkerMove(Vector2Int dir)
        {
            if (!_workOn || _workParty >= 0f || _workDoor < 1f || _workExitT < 1f) return;
            if (_workMoveT < 1f) { _workQueued = dir; return; }
            WorkTry(dir);
        }

        private bool WorkWall(BoardState b, Vector2Int p) => !WorkFloor(b, p) && !_workCrates.Contains(p);

        private void WorkTry(Vector2Int dir)
        {
            var s = _session.State;
            var b = s.Board;
            _workDir = dir;
            var next = _workPos + dir;
            int ci = _workCrates.IndexOf(next);
            if (s.MovesLeft <= 0 || WorkWall(b, next)) { WorkBumped(); return; }
            var snap = new WorkSnap { Pos = _workPos, Dir = _workDir, Crate = -1 };
            if (ci >= 0)
            {
                var beyond = next + dir;
                if (!WorkFloor(b, beyond) || _workCrates.Contains(beyond)) { WorkBumped(); return; }
                snap.Crate = ci; snap.CrateFrom = next;
                WorkMoveCrate(ci, beyond, WorkPushSec);
                _workPushing = true;
                _sound.Play(Sfx.Peel, 0, 0.5f);
            }
            else _workPushing = false;
            _workUndo.Add(snap);
            _workFrom = _workPos;
            _workPos = next;
            _workMoveDur = _workPushing ? WorkPushSec : WorkStepSec;
            _workMoveT = 0f;
            s.MovesLeft--;
            _hud.SetMoves(s.MovesLeft);
            Haptics.Light();
        }

        private void WorkBumped()
        {
            _workBump = 0f;
            _sound.Play(Sfx.Invalid, 0, 0.35f);
            Haptics.Light();
        }

        private void WorkMoveCrate(int ci, Vector2Int to, float dur)
        {
            var b = _session.State.Board;
            var from = _workCrates[ci];
            var cf = b[from.x, from.y];
            var ct = b[to.x, to.y];
            ct.Crate = cf.Crate > 0 ? cf.Crate : 1; cf.Crate = 0;
            ct.CrateFixed = false;
            _workCrates[ci] = to;
            var br = KatKat.Board3D.Board3DBridge.IsOn ? KatKat.Board3D.Board3DBridge.Instance : null;
            br?.Renderer?.ShiftCrate(b.Index(from.x, from.y), b.Index(to.x, to.y), dur, true);
        }

        /// <summary>Adım bitti: hedef sayımı, sıkışma uyarısı, kazanç ya da hamle bitince kayıp.</summary>
        private void WorkArrived()
        {
            var s = _session.State;
            int placed = DropWorkerPlaced;
            var last = _workUndo.Count > 0 ? _workUndo[_workUndo.Count - 1] : default;
            if (_workPushing && last.Crate >= 0)
            {
                var c = _workCrates[last.Crate];
                if (_workTargets.Contains(c)) { _workHappy = 0f; _sound.Play(Sfx.Star); Haptics.Medium(); }
                else if (WorkCornered(c) && !_workStuckShown) { _workStuckShown = true; _hud.ShowToast(KatKat.UI.Loc.T("drop.worker.stuck"), 2.6f); }
            }
            _workPushing = false;
            _hud.DropWorkerGoal(_workCrates.Count, placed);
            if (placed >= _workCrates.Count)
            {
                _workParty = 0f;
                _workQueued = null;
                _hud.DropWorkerButtons(false);
                _sound.Play(Sfx.ClipOpen);
                Haptics.Medium();
                return;
            }
            if (s.MovesLeft <= 0)
            {
                _workLost = true;
                _workOn = false;
                _hud.DropWorkerButtons(false);
                DropLose();
            }
        }

        /// <summary>Hedef dışında köşeye sıkışan kasa (iki dik yanı duvar): artık itilemez.</summary>
        private bool WorkCornered(Vector2Int c)
        {
            var b = _session.State.Board;
            bool Wall(Vector2Int p) => !WorkFloor(b, p) && !_workCrates.Contains(p);
            bool v = Wall(c + Vector2Int.up) || Wall(c + Vector2Int.down);
            bool h = Wall(c + Vector2Int.left) || Wall(c + Vector2Int.right);
            return v && h;
        }

        /// <summary>Son adımı geri al (hamle geri gelir).</summary>
        public void DropWorkerUndo()
        {
            if (!_workOn || _workParty >= 0f || _workUndo.Count == 0) return;
            if (_workMoveT < 1f) { _workMoveT = 1f; WorkArrivedQuiet(); }
            var u = _workUndo[_workUndo.Count - 1];
            _workUndo.RemoveAt(_workUndo.Count - 1);
            if (u.Crate >= 0) WorkMoveCrate(u.Crate, u.CrateFrom, 0.15f);
            _workFrom = _workPos;
            _workPos = u.Pos;
            _workDir = u.Dir;
            _workMoveDur = 0.15f;
            _workMoveT = 0f;
            _workQueued = null;
            _workStuckShown = false;
            var s = _session.State;
            s.MovesLeft = Mathf.Min(_workMovesMax, s.MovesLeft + 1);
            _hud.SetMoves(s.MovesLeft);
            _hud.DropWorkerGoal(_workCrates.Count, DropWorkerPlaced);
            _sound.Play(Sfx.Peel, 0, 0.3f);
        }

        private void WorkArrivedQuiet() { _workPushing = false; }

        /// <summary>Baştan dene: bütün adımlar geri alınır.</summary>
        public void DropWorkerRestart()
        {
            if (!_workOn || _workParty >= 0f || _workUndo.Count == 0) return;
            while (_workUndo.Count > 0)
            {
                var u = _workUndo[_workUndo.Count - 1];
                _workUndo.RemoveAt(_workUndo.Count - 1);
                if (u.Crate >= 0) WorkMoveCrate(u.Crate, u.CrateFrom, 0.25f);
                _workPos = u.Pos;
                _workDir = u.Dir;
            }
            _workFrom = _workPos;
            _workMoveT = 1f;
            _workQueued = null;
            _workStuckShown = false;
            var s = _session.State;
            s.MovesLeft = _workMovesMax;
            _hud.SetMoves(s.MovesLeft);
            _hud.DropWorkerGoal(_workCrates.Count, DropWorkerPlaced);
            _sound.Play(Sfx.ClipOpen, 0, 0.5f);
        }

        private void DropWorkerWin()
        {
            _workWon = true;
            _workOn = false;
            DropWorkerShowNow();
            _board.Later(300f, () => { if (_session != null && _session.State.Status == GameStatus.Idle) DropWin(); });
        }

        /// <summary>İşçi aşamasında dokunuş: her kaydırma tek adım (2026-12-08 kullanıcı: "her kaydırma bir adım olacak"); yeni adım için
        /// parmak kalkıp yeniden kaydırılır.</summary>
        private bool DropWorkerInput()
        {
            bool touch = Input.touchCount > 0;
            bool down = touch ? Input.GetTouch(0).phase != TouchPhase.Ended && Input.GetTouch(0).phase != TouchPhase.Canceled : Input.GetMouseButton(0);
            Vector2 cur = touch ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
            if (!_workHeld)
            {
                if (!down) return true;
                _workHeld = true;
                _workSwiped = false;
                _workPress = cur;
                return true;
            }
            if (!down) { _workHeld = false; return true; }
            if (_workSwiped) return true;
            float pitch = Mathf.Max(1f, DropColumnPixels());
            var d = (cur - _workPress) / pitch;
            if (d.magnitude < 0.3f) return true;
            float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y);
            if (Mathf.Min(ax, ay) > 0.7f * Mathf.Max(ax, ay) && d.magnitude < 0.75f) return true;
            // Ekranda yukarı = satır dizini azalır.
            var dir = ax >= ay ? new Vector2Int(d.x > 0f ? 1 : -1, 0) : new Vector2Int(0, d.y > 0f ? -1 : 1);
            DropWorkerMove(dir);
            _workSwiped = true;
            return true;
        }

        /// <summary>Testler: aşamayı hemen başlatır, kapı ve çıkış atlanır.</summary>
        public void DropWorkerBeginForTest()
        {
            if (DropWorkerKind <= 0) return;
            DropWorkerBegin();
            _workDoor = 1f;
            _workExitT = 1f;
        }

        /// <summary>Testler: adımı hemen bitirir.</summary>
        public void DropWorkerSettleForTest()
        {
            if (_workMoveT < 1f) { _workMoveT = 1f; WorkArrived(); }
        }

        private void DropWorkerShowNow()
        {
            if (DropWorkerKind <= 0) return;
            float u = Mathf.SmoothStep(0f, 1f, _workMoveT);
            var p = Vector2.Lerp(_workFrom, _workPos, u);
            int anim; // 0 bekleme (bakınma), 1 yürüme, 2 itme, 3 sevinç (el), 4 zafer
            if (_workParty >= 0f || _workWon) anim = 4;
            else if (!_workOn && !_workWon) anim = 0;
            else if (_workExitT < 1f && _workDoor >= 1f) anim = 1;
            else if (_workMoveT < 1f) anim = _workPushing ? 2 : 1;
            else if (_workHappy >= 0f) anim = 3;
            else anim = 0;
            float bump = _workBump >= 0f ? Mathf.Sin(_workBump / 0.25f * Mathf.PI) * 0.12f : 0f;
            _hud.DropWorkerSet(p + (Vector2)_workDir * bump, _workDir, anim, _workOn || _workWon ? _workDoor : 0f, _workExitT, _workTargets, _workCrates, !_workOn && !_workWon);
            WorkGuideUpdate();
        }

        // 2026-12-08 (kullanıcı: "İşçi kasa itme görevi başladığında ilk 2 kasa itme görevinde kasanın yolunu okla göstersin yanıp
        // sönen okla"): ilk iki işçi bölümünde (35, 36) hedefe konmamış bir kasanın hedefe giden yolu yanıp sönen oklarla gösterilir;
        // yol her itişten sonra kasanın o anki yerinden yeniden çözülür.
        private const int WorkGuideUpTo = 36;
        private readonly List<Vector2Int> _workGuide = new List<Vector2Int>();
        private string _workGuideKey;

        private void WorkGuideUpdate()
        {
            bool on = _workOn && !_workWon && _workParty < 0f && _workDoor >= 1f && _workExitT >= 1f && _workMoveT >= 1f
                && _dropLv <= WorkGuideUpTo && _sessionKind != KatKat.Meta.SessionKind.Daily;
            if (!on) { if (_workGuideKey != null) { _workGuideKey = null; _workGuide.Clear(); _hud.DropWorkerGuide(null); } return; }
            var sb = new System.Text.StringBuilder();
            sb.Append(_workPos.x).Append(',').Append(_workPos.y);
            foreach (var c in _workCrates) sb.Append(';').Append(c.x).Append(',').Append(c.y);
            string key = sb.ToString();
            if (key == _workGuideKey) return;
            _workGuideKey = key;
            WorkGuidePath(_workGuide);
            _hud.DropWorkerGuide(_workGuide);
        }

        /// <summary>Hedefe konmamış ilk kasanın boş bir hedefe en az hamleli yolu (kasanın geçtiği hücreler, başı kasanın yeri). Yoksa boş.</summary>
        private void WorkGuidePath(List<Vector2Int> trail)
        {
            trail.Clear();
            var b = _session.State.Board;
            int W = b.Width, H = b.Height, N = W * H;
            for (int ci = 0; ci < _workCrates.Count; ci++)
            {
                var crate = _workCrates[ci];
                if (_workTargets.Contains(crate)) continue;
                bool Floor(Vector2Int p)
                {
                    if (!b.InBounds(p.x, p.y)) return false;
                    int i = _workCrates.IndexOf(p);
                    if (i >= 0) return false;
                    return WorkFloor(b, p) || (b[p.x, p.y].Active && b[p.x, p.y].Crate == 1 && !b[p.x, p.y].CrateFixed && b[p.x, p.y].Layers.Count == 0);
                }
                int Key(Vector2Int pl, Vector2Int c) => (pl.y * W + pl.x) * N + c.y * W + c.x;
                var prev = new int[N * N];
                for (int i = 0; i < prev.Length; i++) prev[i] = -2;
                var q = new Queue<(Vector2Int pl, Vector2Int c)>();
                int k0 = Key(_workPos, crate);
                prev[k0] = -1; q.Enqueue((_workPos, crate));
                int goal = -1;
                while (q.Count > 0)
                {
                    var (pl, c) = q.Dequeue();
                    int k = Key(pl, c);
                    if (_workTargets.Contains(c) && !_workCrates.Contains(c)) { goal = k; break; }
                    for (int d = 0; d < 4; d++)
                    {
                        var np = pl + WorkDirs[d];
                        var nc = c;
                        if (np == c) { nc = c + WorkDirs[d]; if (!Floor(nc) && nc != crate) continue; }
                        else if (!Floor(np) && np != crate) continue;
                        int nk = Key(np, nc);
                        if (prev[nk] != -2) continue;
                        prev[nk] = k;
                        q.Enqueue((np, nc));
                    }
                }
                if (goal < 0) continue;
                for (int k = goal; k >= 0; k = prev[k])
                {
                    int cc = k % N;
                    var c = new Vector2Int(cc % W, cc / W);
                    if (trail.Count == 0 || trail[trail.Count - 1] != c) trail.Add(c);
                    if (prev[k] < 0) break;
                }
                trail.Reverse();
                return;
            }
        }
    }
}
