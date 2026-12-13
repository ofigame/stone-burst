using KatKat.Core;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-13 Drop, Match &amp; Move prototipi B (ChatGPT tasarımı; sırayı kullanıcı bana bıraktı: "Bu kararları sen ver"): işçi baştan
    /// tahtada durur, kafesten çıkmaz. İşçiden başlayan kaydırma onu bir hücre yürütür ya da önündeki görev kasasını iter; her adım 1 enerji.
    /// İşçi yalnız boş hücreye girer (taşın üstünden geçmez, taşı itmez); yolu oyuncu eşleşmeyle açar. İşçi ve görev kasası yerçekiminden
    /// etkilenmez, üstlerine taş oturur; görev kasası patlamadan ve özel taştan zarar görmez (CellState.Dmm). Kasa hedef halkasına varınca
    /// tahtadan kalkar, +2 enerji. Bölüm renk görevleri ve görev kasası birlikte bitince kazanılır. Blok ve eşleşme enerji istemez.
    /// <para>Bölüm dosyası: "dmmWorker": "işçiX,işçiY;kasaX,kasaY;hedefX,hedefY".</para>
    /// </summary>
    public sealed partial class GameController
    {
        private bool _dmmWork, _dmmCrateDone, _dmmHeld, _dmmSwiped;
        private Vector2 _dmmPress;
        private Vector2Int? _dmmQueued;

        /// <summary>Prototip B açık mı (tahtada işçi var).</summary>
        public bool DmmWorkerOn => _dmmWork && DmmOn;

        /// <summary>Görev kasası hedefte mi (işçisiz bölümde her zaman true).</summary>
        public bool DmmWorkerDone => !DmmWorkerOn || _dmmCrateDone;

        /// <summary>Prototip görevleri (görev kasası ve mamalar) bitti mi.</summary>
        private bool DmmDone => DmmWorkerDone && DmmSnakeDone;

        /// <summary>Bölüm dosyasındaki "x,y;x,y" listesi (tahta dışındakiler atlanır).</summary>
        private System.Collections.Generic.List<Vector2Int> DmmPoints(string spec)
        {
            var list = new System.Collections.Generic.List<Vector2Int>();
            if (string.IsNullOrEmpty(spec)) return list;
            var b = _session.State.Board;
            foreach (var part in spec.Split(';'))
            {
                var xy = part.Split(',');
                if (xy.Length < 2 || !int.TryParse(xy[0].Trim(), out int x) || !int.TryParse(xy[1].Trim(), out int y) || !b.InBounds(x, y)) continue;
                list.Add(new Vector2Int(x, y));
            }
            return list;
        }

        /// <summary>Prototip açılışı: koridor taşları (komşusuyla aynı renk değil), çelik kasalar, işçi ve yılan.</summary>
        private void DmmWorkerBegin()
        {
            _dmmWork = _dmmCrateDone = _dmmHeld = false;
            _dmmQueued = null;
            _hud.DropDmmGoals(-1, -1);
            DmmSnakeClear();
            if (!DmmOn || _level == null) return;
            var b = _session.State.Board;
            foreach (var p in DmmPoints(_level.DmmSteel))
            {
                var cell = b[p.x, p.y];
                cell.Layers.Clear(); cell.Special = SpecialKind.None; cell.Mystery = false;
                cell.Crate = 2; cell.CrateFixed = false; // çelik: ilk vuruşta ahşaba döner
            }
            foreach (var p in DmmPoints(_level.DmmStones))
            {
                var cell = b[p.x, p.y];
                if (cell.Layers.Count > 0 || cell.Crate > 0) continue;
                var pool = new System.Collections.Generic.List<LayerColor>();
                foreach (var col in _dropPalette)
                {
                    bool bad = false;
                    foreach (var d in new[] { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down })
                    {
                        var q = p + d;
                        if (b.InBounds(q.x, q.y) && b[q.x, q.y].Layers.Count > 0 && b[q.x, q.y].Top == col) { bad = true; break; }
                    }
                    if (!bad) pool.Add(col);
                }
                if (pool.Count == 0) pool.AddRange(_dropPalette);
                if (pool.Count > 0) cell.Layers.Add(pool[_dropRng.Next(pool.Count)]);
            }
            DmmSnakeBegin();
            var pts = DmmPoints(_level.DmmWorker);
            if (pts.Count < 3) { _board.Sync(_session.State); return; }
            Vector2Int w = pts[0], c = pts[1], t = pts[2];
            foreach (var p in new[] { w, c })
            {
                var cell = b[p.x, p.y];
                cell.Layers.Clear(); cell.Special = SpecialKind.None; cell.IceHitsRemaining = 0; cell.Mystery = false; cell.Crate = 0; cell.CrateFixed = false;
            }
            b[w.x, w.y].Dmm = 1;
            b[c.x, c.y].Crate = 1;
            b[c.x, c.y].Dmm = 2;
            _workCrates.Clear(); _workCrates.Add(c);
            _workTargets.Clear(); _workTargets.Add(t);
            _workUndo.Clear();
            _workPos = _workFrom = w;
            _workDir = new Vector2Int(0, -1);
            _workMoveT = 1f; _workBump = -1f; _workHappy = -1f; _workParty = -1f; _workPushing = false;
            _dmmWork = true;
            _hud.DropSnakeShow(true, true, true);
            _hud.DropDmmGoals(1, -1);
            _board.Sync(_session.State);
            DmmWorkerShow();
        }

        /// <summary>Her kare (DropTick): adım animasyonu, sıradaki yön, görünüm.</summary>
        private void DmmWorkerTick(float dt)
        {
            DmmSnakeTick(dt);
            if (DmmOn) _hud.DropDmmGoals(DmmWorkerOn ? (_dmmCrateDone ? 0 : 1) : -1, DmmSnakeOn ? DmmSnakeFoodLeft : -1);
            if (!DmmWorkerOn) return;
            if (_workBump >= 0f) { _workBump += dt; if (_workBump > 0.25f) _workBump = -1f; }
            if (_workHappy >= 0f) { _workHappy += dt; if (_workHappy > 1.6f) _workHappy = -1f; }
            if (_workMoveT < 1f)
            {
                _workMoveT = Mathf.Min(1f, _workMoveT + dt / _workMoveDur);
                if (_workMoveT >= 1f) DmmArrived();
            }
            if (_workMoveT >= 1f && _dmmQueued.HasValue)
            {
                var q = _dmmQueued.Value;
                _dmmQueued = null;
                DmmStep(q);
            }
            DmmWorkerShow();
        }

        private void DmmWorkerShow()
        {
            float u = Mathf.SmoothStep(0f, 1f, _workMoveT);
            var p = Vector2.Lerp(_workFrom, _workPos, u);
            bool won = _session != null && _session.State.Status == GameStatus.Won;
            int anim = won ? 4 : _workMoveT < 1f ? (_workPushing ? 2 : 1) : _workHappy >= 0f ? 3 : 0;
            float bump = _workBump >= 0f ? Mathf.Sin(_workBump / 0.25f * Mathf.PI) * 0.12f : 0f;
            _hud.DropWorkerSet(p + (Vector2)_workDir * bump, _workDir, anim, 1f, 1f, _workTargets, _workCrates, false);
        }

        /// <summary>İşçinin girebileceği hücre: boş, engelsiz, üstünden taş düşmüyor.</summary>
        private bool DmmFree(Vector2Int p)
        {
            var b = _session.State.Board;
            if (!b.InBounds(p.x, p.y)) return false;
            var c = b[p.x, p.y];
            if (!c.Active || c.Layers.Count > 0 || c.HasSpecial || c.Crate > 0 || c.Dmm != 0 || c.IceHitsRemaining > 0 || c.Gravel) return false;
            foreach (var o in _loose) if (o.X == p.x && Mathf.Abs(o.RowF - p.y) < 1f) return false;
            return true;
        }

        /// <summary>Bir adım (girdi ve testler). Yürürken verilen yön sıraya alınır.</summary>
        private void DmmStep(Vector2Int dir)
        {
            if (!DmmWorkerOn || _dmmCrateDone || _session.State.Status != GameStatus.Idle) return;
            if (_workMoveT < 1f) { _dmmQueued = dir; return; }
            var b = _session.State.Board;
            _workDir = dir;
            var next = _workPos + dir;
            if (_dmmEnergy <= 0)
            {
                WorkBumped();
                _hud.ShowToast(KatKat.UI.Loc.T("dmm.noenergy"), 1.8f);
                return;
            }
            int ci = _workCrates.IndexOf(next);
            if (ci < 0 && !DmmFree(next)) { WorkBumped(); return; }
            if (ci >= 0)
            {
                var beyond = next + dir;
                if (!DmmFree(beyond)) { WorkBumped(); return; }
                var cf = b[next.x, next.y];
                var ct = b[beyond.x, beyond.y];
                cf.Crate = 0; cf.Dmm = 0;
                ct.Crate = 1; ct.Dmm = 2; ct.CrateFixed = false;
                _workCrates[ci] = beyond;
                var br = KatKat.Board3D.Board3DBridge.IsOn ? KatKat.Board3D.Board3DBridge.Instance : null;
                br?.Renderer?.ShiftCrate(b.Index(next.x, next.y), b.Index(beyond.x, beyond.y), WorkPushSec, true);
                _workPushing = true;
                _sound.Play(Sfx.Peel, 0, 0.5f);
            }
            else _workPushing = false;
            b[_workPos.x, _workPos.y].Dmm = 0;
            b[next.x, next.y].Dmm = 1;
            _workFrom = _workPos;
            _workPos = next;
            _workMoveDur = _workPushing ? WorkPushSec : WorkStepSec;
            _workMoveT = 0f;
            _dmmEnergy--;
            _hud.SetDropEnergy(_dmmEnergy);
            DropLoosen(); // işçinin ya da kasanın boşalttığı hücreye üstteki taşlar düşer
            Haptics.Light();
        }

        /// <summary>Adım bitti: kasa hedefteyse tahtadan kalkar, +2 enerji.</summary>
        private void DmmArrived()
        {
            bool pushed = _workPushing;
            _workPushing = false;
            if (!pushed || _workCrates.Count == 0 || !_workTargets.Contains(_workCrates[0])) return;
            var s = _session.State;
            var b = s.Board;
            var c = _workCrates[0];
            int i = b.Index(c.x, c.y);
            if (KatKat.Board3D.Board3DBridge.IsOn) KatKat.Board3D.Board3DBridge.Instance.Renderer?.CrateHitNow(i);
            b[c.x, c.y].Crate = 0;
            b[c.x, c.y].Dmm = 0;
            _workCrates.Clear();
            _workTargets.Clear();
            _dmmCrateDone = true;
            DmmEnergyAdd(2);
            _workHappy = 0f;
            _sound.Play(Sfx.Star);
            Haptics.Medium();
            _hud.ShowToast(KatKat.UI.Loc.T("dmm.crate"), 2f);
            DropLoosen();
        }

        /// <summary>İşçinin hücresinden başlayan kaydırma: bir adım. İşlediyse true (blok ve takas girdisi o dokunuşu görmez).</summary>
        private bool DmmWorkerInput()
        {
            if (DmmSnakeInput()) return true;
            if (!DmmWorkerOn || _dmmCrateDone) { _dmmHeld = false; return false; }
            bool touch = Input.touchCount > 0;
            bool down = touch ? Input.GetTouch(0).phase != TouchPhase.Ended && Input.GetTouch(0).phase != TouchPhase.Canceled : Input.GetMouseButton(0);
            Vector2 cur = touch ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
            if (!_dmmHeld)
            {
                if (_dropHeld || _swHeld) return false;
                if (!TryGetPress(out var sp)) return false;
                var w = _cam.ScreenToWorldPoint(sp);
                if (!_board.TryCellAt(w, out int cx, out int cy) || cx != _workPos.x || cy != _workPos.y) return false;
                _dmmHeld = true;
                _dmmSwiped = false;
                _dmmPress = sp;
                return true;
            }
            if (!down) { _dmmHeld = false; return true; }
            if (_dmmSwiped) return true;
            float pitch = Mathf.Max(1f, DropColumnPixels());
            var d = (cur - _dmmPress) / pitch;
            if (d.magnitude < 0.3f) return true;
            float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y);
            // Ekranda yukarı = satır dizini azalır.
            var dir = ax >= ay ? new Vector2Int(d.x > 0f ? 1 : -1, 0) : new Vector2Int(0, d.y > 0f ? -1 : 1);
            DmmStep(dir);
            _dmmSwiped = true;
            return true;
        }

        /// <summary>Testler: işçiyi bir adım yürütür ve adımı hemen bitirir.</summary>
        public void DmmWorkerStepForTest(Vector2Int dir)
        {
            DmmStep(dir);
            if (_workMoveT < 1f) { _workMoveT = 1f; DmmArrived(); }
            DmmWorkerShow();
        }

        /// <summary>Testler: enerjiyi ayarlar.</summary>
        public void DmmSetEnergyForTest(int n)
        {
            _dmmEnergy = Mathf.Clamp(n, 0, KatKat.UI.HudView.ProtoEnergyMax);
            _hud.SetDropEnergy(_dmmEnergy);
        }
    }
}
