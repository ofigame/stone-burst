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
    /// yönlendirir. Yılan durmadan ilerler; taşı kırıp geçer, kasa engeline, tahta kenarına ya da kendi gövdesine çarparsa kısa bir bekleme
    /// payından sonra yanar (iki hak; ikincisinde bölüm kaybedilir). Zor bölümde dokunulmazlık yemi yanmayı bir süre önler. Boş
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
        public const float SnakeSwipeMin = 0.22f;
        /// <summary>Yanacağı yere çarpınca bekleme payı (adım); bu sürede yön verilirse kurtulur.</summary>
        public const float SnakeGraceSteps = 0.75f;
        /// <summary>Adımın bu payında verilen yön adımı yeniden yapar (anında dönüş).</summary>
        public const float SnakeTurnWindow = 0.45f;
        /// <summary>Toplam hak (biri yedek), yanma efekti süresi, dokunulmazlık süresi (sn).</summary>
        public const int SnakeLives = 2;
        private float SnakeStepNow => (_level != null && _level.DropSnakeStepMs > 0 ? _level.DropSnakeStepMs / 1000f : SnakeStepSec) * _snakeSlow;

        /// <summary>
        /// 2026-12-07 (kullanıcı: "O yemler tahtanın heryerinde çok olsun yılan birsürü yem yesin. Ve yılan görevi bitince olduğu yerde
        /// duruyor direk. Durmasın, görev tamamlansın yılan otomatik tahtadaki gerikalan yemleri toplasın sonra durmadan yumuşak yavaşlamayla
        /// bölüm tamamlansın"): kapı açılınca boş hücrelerin bu payı kadar mama (en az hedef + <see cref="SnakeFoodExtra"/>, en çok
        /// <see cref="SnakeFoodMax"/>), birbirine bitişik olmadan dağılır. Hedef dolunca yılan kendi kendine kalan mamaları toplar,
        /// mama kalmayınca birkaç adımda yavaşlayarak bölüm biter.
        /// </summary>
        public const float SnakeFoodShare = 0.3f;
        public const int SnakeFoodExtra = 4, SnakeFoodMax = 36;
        /// <summary>Son mamadan sonra yavaşlayan adım sayısı ve her adımda adım süresinin çarpanı.</summary>
        public const int SnakeCoastSteps = 4;
        public const float SnakeCoastSlow = 1.45f;
        private bool _snakeAuto;
        private int _snakeCoast, _snakeStuck;
        /// <summary>Otomatik toplamada adım süresi çarpanı (oyuncudan biraz hızlı).</summary>
        public const float SnakeAutoPace = 0.7f;
        private float _snakeSlow = 1f;
        /// <summary>Hedef doldu, yılan kalan mamaları kendisi topluyor (testler).</summary>
        public bool DropSnakeAuto => _snakeAuto;

        public const float SnakeBurnSec = 0.9f, SnakeShieldSec = 6f;
        /// <summary>Dokunulmazlık yemi her bu kadar mamada bir çıkar.</summary>
        public const int SnakeShieldEvery = 4;

        private bool _snakeOn;
        private float _snakeT, _snakeDoor, _snakeWake;
        private readonly List<Vector2Int> _snake = new List<Vector2Int>();
        private readonly List<Vector2Int> _snakePrev = new List<Vector2Int>();
        private readonly List<Vector2Int> _snakeFood = new List<Vector2Int>();
        private readonly List<Vector2Int> _snakeShieldFood = new List<Vector2Int>();
        private int _snakeLives;
        private float _snakeBurn = -1f, _snakeShield;
        private bool _snakeGrace, _snakeLastPlain;
        private Vector2Int _snakePrevDir = new Vector2Int(0, -1);
        private Vector2Int _snakeDir = new Vector2Int(0, -1), _snakeWant = new Vector2Int(0, -1);
        private int _snakeEaten, _snakeTarget;
        private bool _snakeBlocked, _snakeHeld, _snakeTurned, _snakeWon;
        private Vector2 _snakePress;
        private System.Random _snakeRng;

        /// <summary>
        /// 2026-12-07 (kullanıcı: "yılan kontrolünde sorunlar var yılan kontrolünü kusursuz yap"): yön kuyruğu. Bir adım içinde art arda
        /// verilen yönler (ör. yukarı sonra sola) kaybolmaz, sırayla uygulanır; kafesten çıkarken verilen yön de saklanır, baş tahtaya
        /// girince uygulanır.
        /// </summary>
        private readonly List<Vector2Int> _snakeQueue = new List<Vector2Int>();
        public const int SnakeQueueMax = 2;

        /// <summary>
        /// 2026-12-07 (kullanıcı: "son kalan yemini aldığında görev bitince yılanın otomatik gezmesinden önce yılan şişsin kutlama yapsın
        /// sonra otomatik toplasın kalanları"): hedef dolunca yılan durur, şişip söner (kutlama), sonra kalanları kendisi toplar.
        /// </summary>
        public const float SnakePartySec = 1.4f;
        private float _snakeParty = -1f;
        /// <summary>Kutlama sürüyor mu (testler).</summary>
        public bool DropSnakeParty => _snakeParty >= 0f;

        /// <summary>Bu bölüm yılan bölümü mü (0 değil: 1 engelsiz, 2 engelli).</summary>
        public int DropSnakeKind => Drop3DActive && _level != null ? _level.DropSnake : 0;
        /// <summary>Yılan aşaması sürüyor mu (testler).</summary>
        public bool DropSnakeOn => _snakeOn;
        public int DropSnakeEaten => _snakeEaten;
        public int DropSnakeTarget => _snakeTarget;
        public IReadOnlyList<Vector2Int> DropSnakeBody => _snake;
        public IReadOnlyList<Vector2Int> DropSnakeFoodCells => _snakeFood;
        public IReadOnlyList<Vector2Int> DropSnakeShieldCells => _snakeShieldFood;
        public int DropSnakeLivesLeft => _snakeLives;
        /// <summary>Yılan iki kez yandı (kayıp kartı yılana özel mesaj gösterir).</summary>
        private bool SnakeBurnedOut => _level != null && _level.DropSnake > 0 && _snakeLives <= 0;
        public bool DropSnakeShielded => _snakeShield > 0f;
        public bool DropSnakeBurning => _snakeBurn >= 0f;

        /// <summary>Kafesin ve yılanın çıkış sütunu (tahtanın ortası).</summary>
        private int SnakeExitX => _session.State.Board.Width / 2;

        /// <summary>Bölüm başında: yılan kafeste uyur, kapı kapalı.</summary>
        private void DropSnakeReset()
        {
            _snakeOn = false;
            _snakeWon = false;
            _snakeAuto = false;
            _snakeCoast = 0;
            _snakeSlow = 1f;
            _snakeQueue.Clear();
            _snakeParty = -1f;
            _snakeFood.Clear();
            _snakeShieldFood.Clear();
            _snakeLives = SnakeLives;
            _snakeBurn = -1f;
            _snakeShield = 0f;
            _snakeGrace = false;
            _snakeLastPlain = false;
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
            DropSnakeScatterFood();
            _hud.DropSnakeGoal(_snakeTarget);
            _hud.DropSnakeLives(_snakeLives - 1);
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
        private void DropSnakeSpawnFood(List<Vector2Int> into)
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
                bool food = _snakeFood.Contains(p) || _snakeShieldFood.Contains(p);
                if (p != head && !food && SnakeFree(p.x, p.y, false)) (d >= 3 ? far : near).Add(p);
                foreach (var o in Dirs4)
                {
                    var n = SnakeWrap(p + o);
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
                        if (SnakeFree(x, y, false) && !_snakeFood.Contains(new Vector2Int(x, y)) && !_snakeShieldFood.Contains(new Vector2Int(x, y))) pick.Add(new Vector2Int(x, y));
            }
            if (pick.Count == 0) return;
            into.Add(pick[_snakeRng.Next(pick.Count)]);
        }

        /// <summary>Kapı açılınca: çıkışa yolu olan boş hücrelere çok sayıda mama, bitişik olmadan (çıkış sütununun alt iki sırası boş kalır).</summary>
        private void DropSnakeScatterFood()
        {
            var b = _session.State.Board;
            int cx = SnakeExitX;
            var cells = new List<Vector2Int>();
            var seen = new HashSet<int>();
            var q = new Queue<Vector2Int>();
            var start = new Vector2Int(cx, b.Height - 1);
            q.Enqueue(start); seen.Add(start.y * b.Width + start.x);
            while (q.Count > 0)
            {
                var p = q.Dequeue();
                if (!(p.x == cx && p.y >= b.Height - 2) && SnakeFree(p.x, p.y, false)) cells.Add(p);
                foreach (var o in Dirs4)
                {
                    var n = SnakeWrap(p + o);
                    if (!b.InBounds(n.x, n.y) || seen.Contains(n.y * b.Width + n.x) || !b[n.x, n.y].Active || b[n.x, n.y].Crate > 0) continue; // taş kırılarak geçilir
                    seen.Add(n.y * b.Width + n.x);
                    q.Enqueue(n);
                }
            }
            int want = Mathf.Clamp(Mathf.RoundToInt(cells.Count * SnakeFoodShare), _snakeTarget + SnakeFoodExtra, SnakeFoodMax);
            for (int i = cells.Count - 1; i > 0; i--) { int j = _snakeRng.Next(i + 1); var tmp = cells[i]; cells[i] = cells[j]; cells[j] = tmp; }
            // Önce bitişik olmayanlar; yetmezse bitişikler de.
            for (int pass = 0; pass < 2 && _snakeFood.Count < want; pass++)
                foreach (var c in cells)
                {
                    if (_snakeFood.Count >= want) break;
                    if (_snakeFood.Contains(c)) continue;
                    bool near = false;
                    if (pass == 0) foreach (var f in _snakeFood) if (Mathf.Abs(f.x - c.x) + Mathf.Abs(f.y - c.y) < 2) { near = true; break; }
                    if (!near) _snakeFood.Add(c);
                }
            while (_snakeFood.Count < _snakeTarget) { int before = _snakeFood.Count; DropSnakeSpawnFood(_snakeFood); if (_snakeFood.Count == before) break; }
        }

        /// <summary>Hedef doldu: görev tamam, yılan oyuncudan bağımsız kalan mamaları toplar.</summary>
        private void SnakeAutoStart()
        {
            _snakeAuto = true;
            _snakeQueue.Clear();
            _snakeParty = -1f;
            _snakeHeld = false;
            _snakeGrace = false;
            _snakeBlocked = false;
            _snakeShield = 0f;
            _snakeShieldFood.Clear();
            _snakeCoast = 0;
            _snakeStuck = 0;
            _snakeSlow = SnakeAutoPace;
        }

        /// <summary>
        /// Otomatik yön: en yakın mamaya en kısa yol (taşı kırarak geçebilir; kasa, kenar ve gövde kapalı). Mama kalmayınca yavaşlayarak
        /// birkaç güvenli adım, sonra bölüm biter. false: adım atılmaz (bitti).
        /// </summary>
        private bool SnakeAutoSteer()
        {
            var b = _session.State.Board;
            var head = _snake[0];
            Vector2Int first = Vector2Int.zero;
            if (_snakeFood.Count > 0)
            {
                var from = new Dictionary<int, Vector2Int>();
                var q = new Queue<Vector2Int>();
                int Key(Vector2Int p) => p.y * b.Width + p.x;
                foreach (var o in Dirs4)
                {
                    var n = SnakeWrap(head + o);
                    if (o + _snakeDir == Vector2Int.zero || SnakeHit(n) == 2 || from.ContainsKey(Key(n))) continue;
                    from[Key(n)] = o;
                    q.Enqueue(n);
                }
                while (q.Count > 0)
                {
                    var p = q.Dequeue();
                    if (_snakeFood.Contains(p)) { first = from[Key(p)]; break; }
                    foreach (var o in Dirs4)
                    {
                        var n = SnakeWrap(p + o);
                        if (!b.InBounds(n.x, n.y) || from.ContainsKey(Key(n)) || SnakeHit(n) == 2) continue;
                        from[Key(n)] = from[Key(p)];
                        q.Enqueue(n);
                    }
                }
            }
            if (first != Vector2Int.zero) _snakeStuck = 0;
            else if (_snakeFood.Count > 0 && ++_snakeStuck > 16) _snakeFood.Clear(); // ulaşılamayan mamalar bırakılır
            if (first == Vector2Int.zero)
            {
                // Mama kalmadı (ya da yolu yok): adımlar uzayarak yavaşlar, sonra bölüm biter.
                // Mama var ama yolu gövdeyle geçici kapalı: aynı hızla güvenli bir adım (yavaşlama yalnız son mamadan sonra).
                if (_snakeFood.Count == 0)
                {
                    if (_snakeCoast >= SnakeCoastSteps) { DropSnakeWin(); return false; }
                    _snakeCoast++;
                    _snakeSlow *= SnakeCoastSlow;
                }
                // Önce düz devam; değilse en açık yan yön (boş hücre taşa tercih).
                int best = int.MaxValue;
                foreach (var o in new[] { _snakeDir, new Vector2Int(-_snakeDir.y, _snakeDir.x), new Vector2Int(_snakeDir.y, -_snakeDir.x) })
                {
                    int hit = SnakeHit(head + o);
                    if (hit == 2) continue;
                    int cost = hit * 2 + (o == _snakeDir ? 0 : 1);
                    if (cost < best) { best = cost; first = o; }
                }
                if (first == Vector2Int.zero) { DropSnakeWin(); return false; }
            }
            _snakeWant = first;
            _snakeTurned = true;
            return true;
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
            if (_snakeBurn >= 0f)
            {
                // Yanma: yılan kararıp söner; sonra yedek hakla kafesten yeniden çıkar ya da bölüm kaybedilir.
                _snakeBurn += dt;
                if (_snakeBurn >= SnakeBurnSec)
                {
                    _snakeBurn = -1f;
                    if (_snakeLives <= 0) { _snakeOn = false; DropSnakeShowNow(); DropLose(); return; }
                    SnakeRespawn();
                }
                DropSnakeShowNow();
                return;
            }
            if (_snakeWake < SnakeWakeSec) { _snakeWake += dt; DropSnakeShowNow(); return; }
            if (_snakeParty >= 0f)
            {
                // Kutlama: yılan yerinde şişip söner; bitince kalan mamaları kendisi toplar.
                _snakeParty += dt;
                if (_snakeParty >= SnakePartySec) { SnakeAutoStart(); _snakeT = 0f; }
                DropSnakeShowNow();
                return;
            }
            if (_snakeShield > 0f) _snakeShield = Mathf.Max(0f, _snakeShield - dt);
            // 2026-12-07 (kullanıcı: "16. ve 17. bölümlerdeki yılanın hızı orta seviye yılan bölümünde olsun. Düşük seviye yılan
            // bölümünde daha yavaş olsun"): hız bölüm dosyasından (snakeStepMs).
            _snakeT += dt / SnakeStepNow;
            while (_snakeT >= 1f && !_snakeWon && _snakeOn && _snakeBurn < 0f && _snakeParty < 0f)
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

        /// <summary>
        /// 2026-12-07 (kullanıcı: "yılan yana geçtiğinde diğer taraftan çıksın"): tahtanın sağ/sol kenarından çıkan yılan karşı kenardan
        /// girer (yalnız tahta satırlarında; üst kenar yine yakar, kafes satırları sarılmaz).
        /// </summary>
        private Vector2Int SnakeWrap(Vector2Int p)
        {
            var b = _session.State.Board;
            if (p.y < 0 || p.y >= b.Height) return p;
            int w = b.Width;
            return new Vector2Int(((p.x % w) + w) % w, p.y);
        }

        /// <summary>Önündeki hücre: 0 boş, 1 taş (kırılır), 2 yakar (tahta kenarı, kasa engeli, kendi gövdesi).</summary>
        private int SnakeHit(Vector2Int p)
        {
            p = SnakeWrap(p);
            var b = _session.State.Board;
            if (!b.InBounds(p.x, p.y)) return 2;
            var c = b[p.x, p.y];
            if (!c.Active || c.Crate > 0) return 2;
            // Kuyruk ucu bu adımda kalkar (mama yenmiyorsa), oraya girilebilir.
            for (int i = 0; i < _snake.Count - 1; i++) if (_snake[i] == p) return 2;
            if (c.Layers.Count > 0 || c.HasSpecial || c.IceHitsRemaining > 0) return 1;
            return 0;
        }

        private void DropSnakeStep()
        {
            var b = _session.State.Board;
            _snakeLastPlain = false;
            _snakePrevDir = _snakeDir;
            if (_snake[0].y >= b.Height || SnakeLeaving) _snakeWant = new Vector2Int(0, -1); // kafesten çıkarken düz yukarı (kuyruk bekler)
            else if (_snakeAuto) { if (!SnakeAutoSteer()) return; }
            else if (_snakeQueue.Count > 0) { _snakeWant = _snakeQueue[0]; _snakeQueue.RemoveAt(0); }
            // Geri dönüş yok (gövdeye çarpardı).
            if (_snakeWant + _snakeDir != Vector2Int.zero) _snakeDir = _snakeWant;
            var head = _snake[0];
            var next = SnakeWrap(head + _snakeDir);
            bool eat = _snakeFood.Contains(next);
            bool shield = _snakeShieldFood.Contains(next);
            bool inCage = next.y >= b.Height && next.x == SnakeExitX && head.y >= b.Height;
            bool chew = false;
            if (!inCage && !eat && !shield)
            {
                int hit = SnakeHit(next);
                if (hit == 2 && _snakeAuto) { DropSnakeWin(); return; }
                if (hit == 2)
                {
                    _snakePrev.Clear();
                    _snakePrev.AddRange(_snake);
                    if (_snakeShield > 0f)
                    {
                        // Dokunulmaz: yanmaz, önü açılana (yeni yön) dek bekler.
                        if (!_snakeBlocked) { _sound.Play(Sfx.Invalid, 0, 0.4f); Haptics.Light(); }
                        _snakeBlocked = true;
                        return;
                    }
                    if (!_snakeGrace)
                    {
                        // 2026-12-06 (kullanıcı: "yılan yanacağı yere çarptığında çok az bir tölerans payı olsun, oyuncu manevra yaparsa
                        // kurtarabilsin"): ilk çarpışta durur ve kısa süre (SnakeGraceSteps adım) yeni yön bekler.
                        _snakeGrace = true;
                        _snakeT = Mathf.Min(_snakeT, 1f - SnakeGraceSteps);
                        Haptics.Light();
                        return;
                    }
                    SnakeCrash();
                    return;
                }
                chew = hit == 1;
            }
            _snakeGrace = false;
            _snakeBlocked = false;
            _snakePrev.Clear();
            _snakePrev.AddRange(_snake);
            if (chew) SnakeChewStone(next);
            _snake.Insert(0, next);
            if (shield)
            {
                _snakeShieldFood.Remove(next);
                _snakeShield = SnakeShieldSec;
                _snake.RemoveAt(_snake.Count - 1);
                _sound.Play(Sfx.ClipOpen);
                Haptics.Medium();
                return;
            }
            if (eat)
            {
                _snakeFood.Remove(next);
                _snakeEaten++;
                _snakePrev.Add(_snakePrev[_snakePrev.Count - 1]); // uzayan kuyruk yerinde doğar
                _sound.Play(Sfx.Star);
                Haptics.Light();
                _hud.DropSnakeEat(Mathf.Min(_snakeEaten, _snakeTarget), Loc_FoodWorld(next));
                if (_snakeEaten >= _snakeTarget && !_snakeAuto && _snakeParty < 0f)
                {
                    // Görev tamam: önce kutlama (şişme), sonra otomatik toplama (DropSnakeTick).
                    _snakeParty = 0f;
                    _snakeQueue.Clear();
                    _snakeGrace = false;
                    _snakeBlocked = false;
                    _snakeShield = 0f;
                    _snakeShieldFood.Clear();
                    _snakePrev.Clear();
                    _snakePrev.AddRange(_snake); // yerinde durur (ara konum geri sekmez)
                    _snakeT = 0f;
                    _sound.Play(Sfx.ClipOpen);
                    Haptics.Medium();
                    return;
                }
                if (_snakeAuto) return;
                // Kalan mama hedefe yetmezse yenisi çıkar.
                if (_snakeFood.Count < _snakeTarget - _snakeEaten) DropSnakeSpawnFood(_snakeFood);
                // Zor bölüm: arada bir dokunulmazlık yemi (aynı anda tek; dokunulmazken çıkmaz).
                if (_level != null && _level.DropSnakeShield > 0 && _snakeShieldFood.Count == 0 && _snakeShield <= 0f && _snakeEaten % SnakeShieldEvery == 2)
                    DropSnakeSpawnFood(_snakeShieldFood);
                return;
            }
            _snake.RemoveAt(_snake.Count - 1);
            _snakeLastPlain = !chew && !inCage;
        }

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Yılan taşlara çarptığında kırsın"): önündeki taş (kat kat, özel taş ve buz dahil) yerinde kırılır
        /// (3D kırılış efekti ve sesi), yılan içinden geçer.
        /// </summary>
        private void SnakeChewStone(Vector2Int p)
        {
            var s = _session.State;
            var c = s.Board[p.x, p.y];
            var stack = _board.StackAt(p.x, p.y);
            if (stack != null && _board.Blast != null)
                for (int k = stack.Layers.Count; k > 0; k--)
                    _board.Blast.Play(stack, new KatKat.View.StoneBlast.Args { BurstAt = 90f + 40f * (stack.Layers.Count - 1), Tapped = true });
            bool sync = c.HasSpecial || c.IceHitsRemaining > 0;
            c.Layers.Clear();
            c.Mystery = false;
            c.Special = SpecialKind.None;
            c.IceHitsRemaining = 0;
            if (sync) _board.Sync(s);
            Haptics.Light();
        }

        /// <summary>Yandı: bir hak gider; yanma efekti biter bitmez yeniden doğar ya da bölüm kaybedilir.</summary>
        private void SnakeCrash()
        {
            _snakeQueue.Clear();
            _snakeGrace = false;
            _snakeBlocked = false;
            _snakeLives--;
            _snakeBurn = 0f;
            _snakeShield = 0f;
            _sound.Play(Sfx.Invalid);
            if (!_sound.PlayV18("crate-break")) _sound.Play(Sfx.Peel);
            Haptics.Strong();
            _hud.DropSnakeLives(Mathf.Max(0, _snakeLives - 1));
        }

        /// <summary>Yedek hak: yılan baştaki boyuyla kafesten yeniden çıkar; yediği mamalar sayılı kalır.</summary>
        private void SnakeRespawn()
        {
            var b = _session.State.Board;
            int cx = SnakeExitX;
            _snake.Clear();
            for (int i = 0; i < SnakeStartLength; i++) _snake.Add(new Vector2Int(cx, b.Height + i));
            _snakePrev.Clear();
            _snakePrev.AddRange(_snake);
            _snakeDir = _snakeWant = _snakePrevDir = new Vector2Int(0, -1);
            _snakeQueue.Clear();
            _snakeTurned = false;
            _snakeWake = 0f;
            _snakeT = 0f;
            _snakeLastPlain = false;
            // Çıkış hücresi açık kalsın (yılan girebilsin).
            var exit = b[cx, b.Height - 1];
            if (exit.Layers.Count > 0 || exit.Crate > 0) { exit.Layers.Clear(); exit.Mystery = false; exit.Crate = 0; _board.Sync(_session.State); }
            _snakeFood.Remove(new Vector2Int(cx, b.Height - 1));
            _snakeShieldFood.Remove(new Vector2Int(cx, b.Height - 1));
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
            // Çapraz (kararsız) kaydırmada biraz daha yol beklenir: yanlış yöne dönmez.
            float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y);
            if (Mathf.Min(ax, ay) > 0.7f * Mathf.Max(ax, ay) && d.magnitude < SnakeSwipeMin * 2.5f) return true;
            // Ekranda yukarı = satır dizini azalır.
            var dir = Mathf.Abs(d.x) >= Mathf.Abs(d.y) ? new Vector2Int(d.x > 0f ? 1 : -1, 0) : new Vector2Int(0, d.y > 0f ? -1 : 1);
            DropSnakeTurn(dir);
            _snakePress = cur; // parmak kalkmadan yeni yöne de kaydırılabilir
            return true;
        }

        /// <summary>
        /// Yön ver (testler ve girdi). Kafesten çıkarken yok sayılır. 2026-12-06 (kullanıcı: "Yılan yön almayı biraz gecikmeli
        /// algılıyor"): adımın ilk <see cref="SnakeTurnWindow"/> payında verilen yön o adımı yeni yönde yeniden yapar (baş hemen döner);
        /// durmuş ya da çarpmak üzere bekleyen yılan hemen yürür.
        /// </summary>
        public void DropSnakeTurn(Vector2Int dir)
        {
            if (_snakeAuto || _snakeParty >= 0f || !_snakeOn || _snake.Count == 0 || _snakeBurn >= 0f) return;
            var b = _session.State.Board;
            // Kuyruktaki son yön (yoksa şimdiki yön) ile karşılaştırılır: aynı yön ya da tam geri dönüş yok sayılır.
            var last = _snakeQueue.Count > 0 ? _snakeQueue[_snakeQueue.Count - 1] : _snakeDir;
            if (dir == last) return;
            if (dir + last == Vector2Int.zero && _snake.Count > 1) return;
            _snakeTurned = true;
            // Baş henüz kafesteyse ya da çıkış hücresindeyse yön saklanır, tahtaya girince uygulanır.
            if (_snake[0].y >= b.Height) { if (_snakeQueue.Count < SnakeQueueMax) _snakeQueue.Add(dir); return; }
            if (_snakeBlocked || _snakeGrace)
            {
                _snakeQueue.Clear();
                _snakeQueue.Add(dir);
                _snakeT = Mathf.Max(_snakeT, 0.999f);
                return;
            }
            // Adımın başında verilen ilk yön o adımı yeni yönde yeniden yapar (baş hemen döner).
            if (_snakeQueue.Count == 0 && _snakeLastPlain && _snakeT < SnakeTurnWindow && dir != _snakeDir && dir + _snakePrevDir != Vector2Int.zero
                && _snakePrev.Count == _snake.Count && _snakeDoor >= 1f && _snakeWake >= SnakeWakeSec)
            {
                float keep = _snakeT;
                _snake.Clear();
                _snake.AddRange(_snakePrev);
                _snakeDir = _snakePrevDir;
                _snakeQueue.Add(dir);
                DropSnakeStep();
                _snakeT = keep;
                return;
            }
            if (_snakeQueue.Count < SnakeQueueMax) _snakeQueue.Add(dir);
            else _snakeQueue[_snakeQueue.Count - 1] = dir;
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
            for (int i = 0; i < steps && _snakeOn; i++)
            {
                if (_snakeParty >= 0f) SnakeAutoStart(); // kutlama testte beklenmez
                DropSnakeStep();
            }
            DropSnakeShowNow();
        }

        /// <summary>HUD'a yılan, mama ve kapı durumu (ara konumlar adım ilerlemesine göre).</summary>
        private void DropSnakeShowNow()
        {
            if (DropSnakeKind <= 0 || _snake.Count == 0) return;
            float u = _snakeOn && _snakeDoor >= 1f && _snakeWake >= SnakeWakeSec && !_snakeBlocked && !_snakeGrace && _snakeBurn < 0f ? Mathf.Clamp01(_snakeT) : 0f;
            if (_snakeWon) u = 0f;
            _hud.DropSnakeSet(_snake, _snakePrev, u, _snakeDir, _snakeFood, _snakeOn || _snakeWon ? _snakeDoor : 0f,
                _snakeBurn >= 0f ? Mathf.Clamp01(_snakeBurn / SnakeBurnSec) : -1f, _snakeShield, _snakeShieldFood, _snakeGrace, !_snakeOn && !_snakeWon);
            _hud.DropSnakeParty(_snakeParty >= 0f ? Mathf.Clamp01(_snakeParty / SnakePartySec) : -1f);
        }
    }
}
