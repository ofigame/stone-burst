using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-06 yılan bölümleri (kullanıcı: "kırmızı çerçeveye aldığım alanda bir kafes olacak. kafeste yılan olacak. Bu bölümde yukarıdaki
    /// su vanaları olmayacak, aşağıdaki gider olmayacak … kapısı olacak. Kapı tahtadaki görev tamamlanınca açılacak. Yılan kafesten çıkacak.
    /// Oyun tahtasında boşalan hücrelerde yıldızlar yılan mamaları olacak. Yılan belli seviyede mama topladığında görev tamamlanacak";
    /// "yılan yuvasından kendisi çıkar sonra oyuncu yönlendirir … Zor bölümlerde tahtada yılan için engeller olacak sabit engeller …
    /// Engel tahtada taş görevi bittikten sonra çıkacak. tahtada taş görevi bittiğinde kalan taşlar oldukları yerde duracaklar").
    /// <para>Kafes tahtanın alt kenarının ortasında (HUD, HudView.DropSnake). Renk görevi bitince taşlar donar (blok, patlama, yerçekimi
    /// durur), engelli bölümde çelik kasalar belirir, kapı açılır; yılan ortadaki sütundan yukarı kendisi çıkar, sonra oyuncu kaydırarak
    /// yönlendirir. Yılan durmadan ilerler; önü kapalıysa (taş, kasa, duvar, kendi gövdesi) durur ve yeni yön bekler (ölmez). Boş
    /// hücrelerde aynı anda <see cref="SnakeFoodOnBoard"/> yıldız mama; her mamada bir boy uzar. Mama hedefi dolunca bölüm kazanılır.</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Bir hücre ilerleme süresi (sn).</summary>
        public const float SnakeStepSec = 0.24f;
        /// <summary>Kapının açılma süresi ve yılanın çıkmadan önce beklemesi (sn).</summary>
        public const float SnakeDoorSec = 0.7f, SnakeWakeSec = 0.35f;
        /// <summary>Tahtada aynı anda duran mama; varsayılan mama hedefi (bölüm dosyasında yoksa).</summary>
        public const int SnakeFoodOnBoard = 2, SnakeFoodDefault = 8;
        /// <summary>Yılanın başlangıç boyu (kafeste kıvrık).</summary>
        public const int SnakeStartLength = 3;
        /// <summary>Kaydırmanın yön sayılması için en az yol (sütun).</summary>
        public const float SnakeSwipeMin = 0.35f;

        private bool _snakeOn;
        private float _snakeT, _snakeDoor, _snakeWake;
        private readonly List<Vector2Int> _snake = new List<Vector2Int>();
        private readonly List<Vector2Int> _snakePrev = new List<Vector2Int>();
        private readonly List<Vector2Int> _snakeFood = new List<Vector2Int>();
        private Vector2Int _snakeDir = new Vector2Int(0, -1), _snakeWant = new Vector2Int(0, -1);
        private int _snakeEaten, _snakeTarget;
        private bool _snakeBlocked, _snakeHeld, _snakeTurned, _snakeWon;
        private Vector2 _snakePress;
        private System.Random _snakeRng;

        /// <summary>Bu bölüm yılan bölümü mü (0 değil: 1 engelsiz, 2 engelli).</summary>
        public int DropSnakeKind => Drop3DActive && _level != null ? _level.DropSnake : 0;
        /// <summary>Yılan aşaması sürüyor mu (testler).</summary>
        public bool DropSnakeOn => _snakeOn;
        public int DropSnakeEaten => _snakeEaten;
        public int DropSnakeTarget => _snakeTarget;
        public IReadOnlyList<Vector2Int> DropSnakeBody => _snake;
        public IReadOnlyList<Vector2Int> DropSnakeFoodCells => _snakeFood;

        /// <summary>Kafesin ve yılanın çıkış sütunu (tahtanın ortası).</summary>
        private int SnakeExitX => _session.State.Board.Width / 2;

        /// <summary>Bölüm başında: yılan kafeste uyur, kapı kapalı.</summary>
        private void DropSnakeReset()
        {
            _snakeOn = false;
            _snakeWon = false;
            _snakeFood.Clear();
            _snake.Clear();
            _snakePrev.Clear();
            _snakeEaten = 0;
            _snakeHeld = false;
            _snakeBlocked = false;
            _snakeTurned = false;
            int kind = DropSnakeKind;
            if (kind <= 0 || _session == null) { _hud.DropSnakeShow(false); return; }
            var b = _session.State.Board;
            int cx = SnakeExitX;
            for (int i = 0; i < SnakeStartLength; i++) _snake.Add(new Vector2Int(cx, b.Height + i));
            _snakePrev.AddRange(_snake);
            _snakeDir = _snakeWant = new Vector2Int(0, -1);
            _snakeTarget = _level.DropSnakeFood > 0 ? _level.DropSnakeFood : SnakeFoodDefault;
            _snakeRng = new System.Random(DropSeedOverride ?? System.Environment.TickCount);
            _hud.DropSnakeShow(true);
            DropSnakeShowNow();
        }

        /// <summary>Renk görevi bitti: taşlar donar, engeller (zor bölüm) belirir, kapı açılır, mama görevi başlar.</summary>
        private void DropSnakeBegin()
        {
            if (_snakeOn || _snakeWon) return;
            _snakeOn = true;
            _snakeT = 0f;
            _snakeDoor = 0f;
            _snakeWake = 0f;
            _loose.Clear();
            _dropFast = false;
            CancelBoosterMode();
            var s = _session.State;
            var b = s.Board;
            int cx = SnakeExitX;
            // Çıkış hücresi taşla kapalıysa kapı açılırken o taş kalkar (yılan tahtaya girebilsin).
            var exit = b[cx, b.Height - 1];
            if (exit.Layers.Count > 0 || exit.Crate > 0) { exit.Layers.Clear(); exit.Mystery = false; exit.Crate = 0; }
            if (DropSnakeKind >= 2) DropSnakeObstacles();
            _board.Sync(s);
            for (int i = 0; i < SnakeFoodOnBoard; i++) DropSnakeSpawnFood();
            _hud.DropSnakeGoal(_snakeTarget);
            _hud.ShowToast(KatKat.UI.Loc.T("drop.snake.open"), 2.5f);
            _sound.Play(Sfx.ClipOpen);
            Haptics.Medium();
            DropSnakeShowNow();
        }

        /// <summary>
        /// Engelli bölüm: boş hücrelere sabit çelik kasalar (taş görevi bittikten sonra). Desen tahtanın ortasına göre; dolu hücre,
        /// çıkış sütununun alt üç sırası ve yılanın önü atlanır.
        /// </summary>
        private void DropSnakeObstacles()
        {
            var b = _session.State.Board;
            int w = b.Width, h = b.Height, cx = SnakeExitX;
            var spots = new List<Vector2Int>
            {
                new Vector2Int(1, h / 2 - 3), new Vector2Int(2, h / 2 - 3),
                new Vector2Int(w - 3, h / 2 - 1), new Vector2Int(w - 2, h / 2 - 1),
                new Vector2Int(cx, h / 2 - 5), new Vector2Int(cx - 1, h / 2 + 1), new Vector2Int(cx + 2, h / 2 + 2),
                new Vector2Int(1, h / 2 + 2), new Vector2Int(w - 2, h / 2 - 5),
            };
            foreach (var p in spots)
            {
                if (!b.InBounds(p.x, p.y)) continue;
                if (p.x == cx && p.y >= h - 3) continue;
                var c = b[p.x, p.y];
                if (!c.Active || c.Layers.Count > 0 || c.HasSpecial || c.Crate > 0) continue;
                c.Crate = 2; // çelik: yılan geçemez, kırılmaz (taş patlaması yok)
            }
        }

        private bool SnakeFree(int x, int y, bool ignoreTail)
        {
            var b = _session.State.Board;
            if (!b.InBounds(x, y)) return false;
            var c = b[x, y];
            if (!c.Active || c.Layers.Count > 0 || c.Crate > 0 || c.HasSpecial || c.IceHitsRemaining > 0) return false;
            int n = _snake.Count - (ignoreTail ? 1 : 0);
            for (int i = 0; i < n; i++) if (_snake[i].x == x && _snake[i].y == y) return false;
            return true;
        }

        /// <summary>Yeni mama: başa yolu açık boş hücre (en az üç adım uzakta tercih); yoksa herhangi bir boş hücre.</summary>
        private void DropSnakeSpawnFood()
        {
            var b = _session.State.Board;
            var head = _snake[0];
            // Yılan henüz kafesteyse arama çıkış hücresinden başlar.
            var start = head.y >= b.Height ? new Vector2Int(SnakeExitX, b.Height - 1) : head;
            var dist = new Dictionary<int, int>();
            var q = new Queue<Vector2Int>();
            if (SnakeFree(start.x, start.y, false) || start == head) { q.Enqueue(start); dist[start.y * b.Width + start.x] = 0; }
            var far = new List<Vector2Int>();
            var near = new List<Vector2Int>();
            while (q.Count > 0)
            {
                var p = q.Dequeue();
                int d = dist[p.y * b.Width + p.x];
                bool food = _snakeFood.Contains(p);
                if (p != head && !food && SnakeFree(p.x, p.y, false)) (d >= 3 ? far : near).Add(p);
                foreach (var o in Dirs4)
                {
                    var n = p + o;
                    if (!b.InBounds(n.x, n.y) || dist.ContainsKey(n.y * b.Width + n.x) || !SnakeFree(n.x, n.y, false)) continue;
                    dist[n.y * b.Width + n.x] = d + 1;
                    q.Enqueue(n);
                }
            }
            var pick = far.Count > 0 ? far : near;
            if (pick.Count == 0)
            {
                for (int y = 0; y < b.Height; y++)
                    for (int x = 0; x < b.Width; x++)
                        if (SnakeFree(x, y, false) && !_snakeFood.Contains(new Vector2Int(x, y))) pick.Add(new Vector2Int(x, y));
            }
            if (pick.Count == 0) return;
            _snakeFood.Add(pick[_snakeRng.Next(pick.Count)]);
        }

        private static readonly Vector2Int[] Dirs4 = { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) };

        /// <summary>Her kare (yılan aşamasında DropTick yerine).</summary>
        private void DropSnakeTick(float dt)
        {
            if (!_snakeOn || _snakeWon) { DropSnakeShowNow(); return; }
            if (_snakeDoor < 1f)
            {
                _snakeDoor = Mathf.Min(1f, _snakeDoor + dt / SnakeDoorSec);
                DropSnakeShowNow();
                return;
            }
            if (_snakeWake < SnakeWakeSec) { _snakeWake += dt; DropSnakeShowNow(); return; }
            _snakeT += dt / SnakeStepSec;
            while (_snakeT >= 1f && !_snakeWon)
            {
                _snakeT -= 1f;
                DropSnakeStep();
            }
            DropSnakeShowNow();
        }

        /// <summary>Yılan tahtaya tamamen girene dek (baş çıkıştan iki hücre içeri) kendisi yukarı gider.</summary>
        private bool SnakeLeaving
        {
            get
            {
                var b = _session.State.Board;
                return _snake[0].y >= b.Height - 2 && _snake[0].x == SnakeExitX && !_snakeTurned;
            }
        }

        private void DropSnakeStep()
        {
            var b = _session.State.Board;
            _snakePrev.Clear();
            _snakePrev.AddRange(_snake);
            if (SnakeLeaving) _snakeWant = new Vector2Int(0, -1);
            // Geri dönüş yok (gövdeye çarpardı).
            if (_snakeWant + _snakeDir != Vector2Int.zero) _snakeDir = _snakeWant;
            var head = _snake[0];
            var next = head + _snakeDir;
            bool eat = _snakeFood.Contains(next);
            bool inCage = next.y >= b.Height && next.x == SnakeExitX && head.y >= b.Height;
            if (!inCage && !eat && !SnakeFree(next.x, next.y, true) && SnakeTrapped() && SnakeChew(ref next)) { }
            else if (!inCage && !SnakeFree(next.x, next.y, !eat))
            {
                // Önü kapalı: durur, yeni yön bekler (kısa sarsıntı ve ses yalnız ilk çarpışta).
                if (!_snakeBlocked) { _sound.Play(Sfx.Invalid, 0, 0.5f); Haptics.Light(); }
                _snakeBlocked = true;
                return;
            }
            _snakeBlocked = false;
            _snake.Insert(0, next);
            if (eat)
            {
                _snakeFood.Remove(next);
                _snakeEaten++;
                _snakePrev.Add(_snakePrev[_snakePrev.Count - 1]); // uzayan kuyruk yerinde doğar
                _sound.Play(Sfx.Star);
                Haptics.Light();
                _hud.DropSnakeEat(_snakeEaten, Loc_FoodWorld(next));
                if (_snakeEaten >= _snakeTarget) { DropSnakeWin(); return; }
                DropSnakeSpawnFood();
            }
            else _snake.RemoveAt(_snake.Count - 1);
        }

        /// <summary>Baş hiçbir yöne gidemiyor mu (geri dönüş hariç; mama sayılır).</summary>
        private bool SnakeTrapped()
        {
            var h = _snake[0];
            foreach (var d in SnakeDirs)
            {
                if (d + _snakeDir == Vector2Int.zero && _snake.Count > 1) continue;
                var p = h + d;
                if (_snakeFood.Contains(p) || SnakeFree(p.x, p.y, true)) return false;
            }
            return true;
        }

        private static readonly Vector2Int[] SnakeDirs = { new Vector2Int(0, -1), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 0) };

        /// <summary>
        /// Sıkıştı: önündeki (yoksa yanındaki) taşı kemirip yol açar; kasa engeli kemirilmez. Kalan taşlar yılanı sonsuza dek
        /// kilitlemesin diye.
        /// </summary>
        private bool SnakeChew(ref Vector2Int next)
        {
            var b = _session.State.Board;
            var h = _snake[0];
            var order = new[] { _snakeDir, new Vector2Int(-_snakeDir.y, _snakeDir.x), new Vector2Int(_snakeDir.y, -_snakeDir.x) };
            foreach (var d in order)
            {
                var p = h + d;
                if (!b.InBounds(p.x, p.y)) continue;
                var c = b[p.x, p.y];
                if (!c.Active || c.Crate > 0 || c.Layers.Count == 0) continue;
                c.Layers.Clear(); c.Mystery = false;
                _board.Sync(_session.State);
                _sound.PlayBreak();
                Haptics.Light();
                _snakeDir = _snakeWant = d;
                next = p;
                return true;
            }
            return false;
        }

        private Vector3 Loc_FoodWorld(Vector2Int c) =>
            KatKat.Board3D.Board3DBridge.IsOn ? KatKat.Board3D.Board3DBridge.Instance.CellWorld(c.x, c.y) : Vector3.zero;

        private void DropSnakeWin()
        {
            _snakeWon = true;
            _snakeOn = false;
            DropSnakeShowNow();
            _board.Later(450f, () => { if (_session != null && _session.State.Status == GameStatus.Idle) DropWin(); });
        }

        /// <summary>Yılan aşamasında dokunuş: kaydırma yönü yılanın yeni yönü olur (bir dokunuşta bir dönüş).</summary>
        private bool DropSnakeInput()
        {
            bool touch = Input.touchCount > 0;
            bool down = touch ? Input.GetTouch(0).phase != TouchPhase.Ended && Input.GetTouch(0).phase != TouchPhase.Canceled : Input.GetMouseButton(0);
            Vector2 cur = touch ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
            if (!_snakeHeld)
            {
                if (!down) return true;
                _snakeHeld = true;
                _snakePress = cur;
                return true;
            }
            if (!down) { _snakeHeld = false; return true; }
            float pitch = Mathf.Max(1f, DropColumnPixels());
            var d = (cur - _snakePress) / pitch;
            if (d.magnitude < SnakeSwipeMin) return true;
            // Ekranda yukarı = satır dizini azalır.
            var dir = Mathf.Abs(d.x) >= Mathf.Abs(d.y) ? new Vector2Int(d.x > 0f ? 1 : -1, 0) : new Vector2Int(0, d.y > 0f ? -1 : 1);
            DropSnakeTurn(dir);
            _snakePress = cur; // parmak kalkmadan yeni yöne de kaydırılabilir
            return true;
        }

        /// <summary>Yön ver (testler ve girdi). Kafesten çıkarken yok sayılır.</summary>
        public void DropSnakeTurn(Vector2Int dir)
        {
            if (!_snakeOn || _snake.Count == 0) return;
            if (dir + _snakeDir == Vector2Int.zero && _snake.Count > 1) return;
            if (_snake[0].y >= _session.State.Board.Height) return; // baş henüz kafeste
            _snakeWant = dir;
            _snakeTurned = true;
            if (_snakeBlocked) _snakeT = Mathf.Max(_snakeT, 0.85f); // durduysa hemen yürür
        }

        /// <summary>Testler: yılan aşamasını hemen başlatır (renk görevi bitmiş sayılır).</summary>
        public void DropSnakeBeginForTest()
        {
            if (DropSnakeKind <= 0) return;
            _snakeTurned = false;
            DropSnakeBegin();
        }

        /// <summary>Testler: kapı ve bekleme atlanır, yılan <paramref name="steps"/> adım yürür.</summary>
        public void DropSnakeStepsForTest(int steps)
        {
            _snakeDoor = 1f;
            _snakeWake = SnakeWakeSec;
            for (int i = 0; i < steps && _snakeOn; i++) DropSnakeStep();
            DropSnakeShowNow();
        }

        /// <summary>HUD'a yılan, mama ve kapı durumu (ara konumlar adım ilerlemesine göre).</summary>
        private void DropSnakeShowNow()
        {
            if (DropSnakeKind <= 0 || _snake.Count == 0) return;
            float u = _snakeOn && _snakeDoor >= 1f && _snakeWake >= SnakeWakeSec && !_snakeBlocked ? Mathf.Clamp01(_snakeT) : 0f;
            if (_snakeWon) u = 0f;
            _hud.DropSnakeSet(_snake, _snakePrev, u, _snakeDir, _snakeFood, _snakeOn || _snakeWon ? _snakeDoor : 0f);
        }
    }
}
