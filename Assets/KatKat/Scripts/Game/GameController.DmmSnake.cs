using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-13 Drop, Match &amp; Move prototipi C (ChatGPT tasarımı; kullanıcı: "O eksikleri de yap"): yılan baştan tahtadadır,
    /// gerçek zamanlı akmaz. Başından başlayan kaydırma onu bir hücre ilerletir; her adım 1 enerji. Önündeki taşı kırarak geçer (tünel
    /// açar); kasa, buz, tahta kenarı ve kendi gövdesi yolunu keser. Mamayı (mevcut yılanın malzeme maması) yiyince +1 enerji ve görev ilerler. Gövdesi
    /// yerçekiminden etkilenmez, taş üstüne oturur; kuyruğun boşalttığı hücreye üstteki taşlar düşer (açılan tünel yeni blok alanı olur).
    /// Bölüm renk görevleri ve bütün mamalar bitince kazanılır.
    /// <para>Bölüm dosyası: "dmmSnake": "başX,başY;…;kuyrukX,kuyrukY", "dmmFood": "x,y;x,y".</para>
    /// </summary>
    public sealed partial class GameController
    {
        public const float DmmSnakeStepSec = 0.18f;

        private readonly List<Vector2Int> _dsBody = new List<Vector2Int>(), _dsPrev = new List<Vector2Int>(), _dsFood = new List<Vector2Int>();
        private bool _dsOn, _dsHeld, _dsSwiped;
        private int _dsFoodTotal, _dsEaten;
        private float _dsT = 1f, _dsBump = -1f;
        private Vector2Int _dsDir = new Vector2Int(1, 0);
        private Vector2Int? _dsQueued;
        private Vector2 _dsPress;

        public bool DmmSnakeOn => _dsOn && DmmOn;
        public bool DmmSnakeDone => !DmmSnakeOn || _dsEaten >= _dsFoodTotal;
        public IReadOnlyList<Vector2Int> DmmSnakeBody => _dsBody;
        public int DmmSnakeFoodLeft => _dsFoodTotal - _dsEaten;

        private void DmmSnakeClear()
        {
            _dsOn = _dsHeld = false;
            _dsBody.Clear(); _dsPrev.Clear(); _dsFood.Clear();
            _dsFoodTotal = _dsEaten = 0;
            _dsT = 1f; _dsBump = -1f;
            _dsQueued = null;
        }

        private void DmmSnakeBegin()
        {
            var body = DmmPoints(_level.DmmSnake);
            if (body.Count < 2) return;
            var b = _session.State.Board;
            foreach (var p in body)
            {
                var c = b[p.x, p.y];
                c.Layers.Clear(); c.Special = SpecialKind.None; c.IceHitsRemaining = 0; c.Mystery = false; c.Crate = 0; c.CrateFixed = false;
                c.Dmm = 3;
            }
            _dsBody.AddRange(body);
            _dsPrev.AddRange(body);
            _dsFood.AddRange(DmmPoints(_level.DmmFood));
            _dsFoodTotal = _dsFood.Count;
            _dsDir = body[0] - body[1];
            _dsOn = true;
            _hud.DropSnakeShow(true, false, true);
            _hud.DropDmmGoals(-1, _dsFoodTotal);
            _board.Sync(_session.State);
            DmmSnakeShow();
        }

        private void DmmSnakeTick(float dt)
        {
            if (!DmmSnakeOn) return;
            if (_dsBump >= 0f) { _dsBump += dt; if (_dsBump > 0.25f) _dsBump = -1f; }
            if (_dsT < 1f) _dsT = Mathf.Min(1f, _dsT + dt / DmmSnakeStepSec);
            if (_dsT >= 1f && _dsQueued.HasValue)
            {
                var q = _dsQueued.Value;
                _dsQueued = null;
                DmmSnakeStep(q);
            }
            DmmSnakeShow();
        }

        private void DmmSnakeShow()
        {
            if (!_dsOn) return;
            // 2026-12-13 (kullanıcı: "Yılan zaten mevcut yılanımız ile aynı"): oyundaki yılan çizimi (baş, pullu gövde, kuyruk, dünyanın
            // malzeme maması); kafes yok, kapı açık.
            _hud.DropSnakeSet(_dsBody, _dsPrev, _dsT, _dsDir, _dsFood, 1f);
        }

        /// <summary>Başın girebileceği hücre: tahtada, kasasız, buzsuz, gövde değil; taş olabilir (kırılır). Üstünden taş düşüyorsa bekler.</summary>
        private bool DmmSnakeCanEnter(Vector2Int p)
        {
            var b = _session.State.Board;
            if (!b.InBounds(p.x, p.y)) return false;
            var c = b[p.x, p.y];
            if (!c.Active || c.Crate > 0 || c.IceHitsRemaining > 0 || c.Gravel || c.Dmm != 0) return false;
            foreach (var o in _loose) if (o.X == p.x && Mathf.Abs(o.RowF - p.y) < 1f) return false;
            return true;
        }

        private void DmmSnakeStep(Vector2Int dir)
        {
            if (!DmmSnakeOn || DmmSnakeDone || _session.State.Status != GameStatus.Idle) return;
            if (_dsT < 1f) { _dsQueued = dir; return; }
            var head = _dsBody[0];
            if (_dsBody.Count > 1 && head + dir == _dsBody[1]) return; // geri dönemez
            _dsDir = dir;
            var next = head + dir;
            if (_dmmEnergy <= 0)
            {
                DmmSnakeBumped();
                _hud.ShowToast(KatKat.UI.Loc.T("dmm.noenergy"), 1.8f);
                return;
            }
            if (!DmmSnakeCanEnter(next)) { DmmSnakeBumped(); return; }
            var s = _session.State;
            var b = s.Board;
            bool chew = b[next.x, next.y].Layers.Count > 0 || b[next.x, next.y].HasSpecial;
            if (chew) { SnakeChewStone(next); _sound.Play(Sfx.Peel, 0, 0.7f); }
            _dsPrev.Clear(); _dsPrev.AddRange(_dsBody);
            var tail = _dsBody[_dsBody.Count - 1];
            _dsBody.RemoveAt(_dsBody.Count - 1);
            _dsBody.Insert(0, next);
            b[tail.x, tail.y].Dmm = 0;
            b[next.x, next.y].Dmm = 3;
            _dsT = 0f;
            _dmmEnergy--;
            _hud.SetDropEnergy(_dmmEnergy);
            if (_dsFood.Remove(next))
            {
                _dsEaten++;
                DmmEnergyAdd(1);
                _sound.Play(Sfx.Star);
                Haptics.Medium();
            }
            else Haptics.Light();
            if (chew) _board.Sync(s);
            DropLoosen(); // kuyruğun boşalttığı hücreye üstteki taşlar düşer
        }

        private void DmmSnakeBumped()
        {
            _dsBump = 0f;
            _sound.Play(Sfx.Invalid, 0, 0.35f);
            Haptics.Light();
        }

        /// <summary>Başından başlayan kaydırma: bir adım. İşlediyse true.</summary>
        private bool DmmSnakeInput()
        {
            if (!DmmSnakeOn || DmmSnakeDone) { _dsHeld = false; return false; }
            bool touch = Input.touchCount > 0;
            bool down = touch ? Input.GetTouch(0).phase != TouchPhase.Ended && Input.GetTouch(0).phase != TouchPhase.Canceled : Input.GetMouseButton(0);
            Vector2 cur = touch ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
            if (!_dsHeld)
            {
                if (_dropHeld || _swHeld) return false;
                if (!TryGetPress(out var sp)) return false;
                var w = _cam.ScreenToWorldPoint(sp);
                var head = _dsBody[0];
                if (!_board.TryCellAt(w, out int cx, out int cy) || cx != head.x || cy != head.y) return false;
                _dsHeld = true;
                _dsSwiped = false;
                _dsPress = sp;
                return true;
            }
            if (!down) { _dsHeld = false; return true; }
            if (_dsSwiped) return true;
            float pitch = Mathf.Max(1f, DropColumnPixels());
            var d = (cur - _dsPress) / pitch;
            if (d.magnitude < 0.3f) return true;
            float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y);
            var dir = ax >= ay ? new Vector2Int(d.x > 0f ? 1 : -1, 0) : new Vector2Int(0, d.y > 0f ? -1 : 1);
            DmmSnakeStep(dir);
            _dsSwiped = true;
            return true;
        }

        /// <summary>Testler: yılanı bir adım ilerletir ve adımı hemen bitirir.</summary>
        public void DmmSnakeStepForTest(Vector2Int dir)
        {
            DmmSnakeStep(dir);
            _dsT = 1f;
            DmmSnakeShow();
        }
    }
}
