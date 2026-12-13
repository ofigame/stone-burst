using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-05 blok indirme kaydırma oyunu (kullanıcı: "taşları dokunarak patlatma değilde kaydırarak grup yapma patlatma oyununa
    /// dönüştüreceğiz"; "blokları yine indirecek oyuncu. Ve tüm taşlar tahtaya indiğinde grup olan taşlar patlayacak. Kalanlar ise
    /// kaydırma ile oynanmaya devam edilecek"; kural: "Bitişik 3+ grup").
    /// <para>Dizme aşaması aynı. Patlatma aşamasında tahta oturunca 3+ bitişik aynı renk gruplar kendiliğinden patlar (hamle harcamaz;
    /// düşüşle oluşan yeni gruplar da zincirleme). Oyuncu bir taşı komşusuna doğru kaydırır: yer değiştirme 3+ grup oluşturursa taşlar
    /// kayar ve grup patlar (bir hamle); oluşturmazsa taşlar yarı yoldan geri döner. Özel taşa dokunuş ateşler, sürükleme eski birleşim.</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Patlatma aşaması kaydırmayla (false: eski dokunarak patlatma; testler).</summary>
        public static bool DropSwapPlay = true;
        /// <summary>Kaydırmanın sayılması için parmağın gitmesi gereken yol (sütun payı).</summary>
        public const float DropSwapStart = 0.35f;

        private bool _swHeld, _swDone;
        private int _swX, _swY;
        private Vector2 _swPress;

        private bool DropSwapMode => DropSwapPlay && Drop3DActive && _session != null && _session.State.DropFilled;

        private bool DropSwapInput()
        {
            if (!_swHeld)
            {
                if (!TryGetPress(out var sp)) return true;
                _swHeld = true;
                _swDone = false;
                _swPress = sp;
                if (!_board.TryCellAt(_cam.ScreenToWorldPoint(sp), out _swX, out _swY)) _swX = -1;
                return true;
            }
            bool touch = Input.touchCount > 0;
            bool down = touch ? Input.GetTouch(0).phase != TouchPhase.Ended && Input.GetTouch(0).phase != TouchPhase.Canceled : Input.GetMouseButton(0);
            Vector2 cur = touch ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
            if (!_swDone && _swX >= 0 && _boosterMode == null) // güçlendirici seçiliyken kaydırma yok, dokunuş hedef seçer
            {
                float pitch = Mathf.Max(1f, DropColumnPixels());
                float dx = (cur.x - _swPress.x) / pitch, dy = (cur.y - _swPress.y) / pitch; // yukarı +
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) > DropSwapStart)
                {
                    int dir = Mathf.Abs(dx) >= Mathf.Abs(dy) ? (dx > 0f ? 0 : 2) : (dy > 0f ? 3 : 1);
                    _swDone = true;
                    DropSwapTry(_swX, _swY, dir);
                }
            }
            if (down) return true;
            _swHeld = false;
            if (!_swDone && _swX >= 0) DropSwapTap(_swX, _swY);
            return true;
        }

        /// <summary>Kaydırmasız dokunuş: yalnız özel taş ateşlenir.</summary>
        private void DropSwapTap(int x, int y)
        {
            var b = _session.State.Board;
            // 2026-12-13: Bomba / Taş Değiştir hedefi (kırma aşamasında, taşlar otururken değil).
            if (_boosterMode != null)
            {
                if (b.InBounds(x, y) && CurrentPhase == Phase.Idle && !_specialMoving && _loose.Count == 0 && _session.State.DropFilled) OnCellPressed(x, y);
                return;
            }
            if (!b.InBounds(x, y) || !b[x, y].HasSpecial || CurrentPhase != Phase.Idle || _specialMoving) return;
            // 2026-12-08 (534 incelemesi): dolum sürerken ya da blok inerken dokunuş alınmaz (kaydırmadaki kural gibi); yoksa roket büyüyüp
            // ateşlenmeden büyük kalıyordu.
            if (Drop3DActive && !_bombFusing && (!_session.State.DropFilled || _loose.Count > 0)) return;
            var group = new List<int> { b.Index(x, y) };
            // 2026-12-08 (kullanıcı: "Bomba pini çekilmiş gibi şişip titreyecek sonra patlayacak"): bomba önce şişip titrer, sonra patlar.
            // Aynı gün (kullanıcı: "Rokete ve prizma kullanıldığında belirgin şekilde büyüyüp aktif olsunlar"): roket ve prizma da önce
            // yerinde belirgin büyür (titremeden), sonra ateşlenir.
            if (!_bombFusing && _session.State.DropLineMatch)
            {
                var st0 = _session.State;
                var k0 = b[x, y].Special;
                if (DropBombFuse(b.Index(x, y), () => StartCoroutine(DropBombFire(st0, x, y, k0)))) return;
            }
            int moves = _session.State.MovesLeft;
            OnCellPressed(x, y);
            if (_session.State.MovesLeft < moves) { DropAfterPop(group); DropChainStart(); }
        }

        /// <summary>2026-12-08 bomba fitili süresi (sn): şişip titreme, sonra patlama.</summary>
        public const float DropBombFuseSec = 0.6f;
        /// <summary>2026-12-08 roket/prizma aktifleşme büyümesi (sn).</summary>
        public const float DropChargeSec = 0.32f;
        private bool _bombFusing, _bombPending;

        /// <summary>Fitil bitti: tahta boşa çıkınca (kendiliğinden kırılış sürüyorsa bekler) bomba patlar.</summary>
        private System.Collections.IEnumerator DropBombFire(LevelState st, int x, int y, SpecialKind kind)
        {
            // Bomba bekliyorken kendiliğinden kırılış başlamaz (DropAutoPop), süren dalga bitince patlar.
            _bombPending = true;
            try
            {
                for (float t = 0f; t < 20f; t += Time.unscaledDeltaTime)
                {
                    if (_session == null || _session.State != st || !st.Board[x, y].HasSpecial || st.Board[x, y].Special != kind) yield break;
                    if (CurrentPhase == Phase.Idle && !_specialMoving && _loose.Count == 0) break;
                    yield return null;
                }
                if (_session == null || _session.State != st || !st.Board[x, y].HasSpecial) yield break;
                _bombFusing = true;
                try { DropSwapTap(x, y); } finally { _bombFusing = false; }
            }
            finally { _bombPending = false; }
        }

        /// <summary>
        /// Özel taş görünümü aktifleşir: bomba şişip titrer, roket/prizma titremeden büyür; bitince <paramref name="fire"/>. Görünüm yoksa
        /// false (çağıran hemen ateşler).
        /// </summary>
        private bool DropBombFuse(int index, System.Action fire)
        {
            var rend = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            var st = _session.State;
            var k = st.Board[index].Special;
            bool bomb = k == SpecialKind.Bomb;
            if (rend == null || !(bomb || k.IsRocket() || k == SpecialKind.Rainbow)) return false;
            if (!rend.FuseSpecial(index, bomb ? DropBombFuseSec : DropChargeSec, bomb, () => { _specialMoving = false; fire(); })) return false;
            _specialMoving = true;
            if (!bomb || !_sound.PlayV17("bomb-charge")) _sound.Play(Sfx.Tap);
            Haptics.Light();
            return true;
        }

        /// <summary>
        /// 2026-12-08 sürüklenen roket/prizma vardığı hücrede önce belirgin büyür, sonra <paramref name="go"/> (ateşleme). Görünüm yoksa
        /// hemen ateşler.
        /// </summary>
        private void DropChargeThen(KatKat.Board3D.BoardRenderer3D rend, int viewIndex, bool bomb, System.Action go)
        {
            if (rend != null && rend.FuseSpecial(viewIndex, bomb ? DropBombFuseSec : DropChargeSec, bomb, () => { _specialMoving = false; go(); }))
            {
                _specialMoving = true;
                return;
            }
            _specialMoving = false;
            go();
        }

        /// <summary>Kaydırma (0 sağ, 1 aşağı, 2 sol, 3 yukarı). Testler doğrudan çağırabilir.</summary>
        public void DropSwapTry(int x, int y, int dir)
        {
            if (_session == null || CurrentPhase != Phase.Idle || _loose.Count > 0 || _specialMoving) return;
            var st = _session.State;
            // 2026-12-08 (bot ölçümü): görev sayıları dolum oturunca belirlenir (DropTotal); ondan önce kaydırma yok (dokunuştaki kural gibi).
            if (st.DropTotal <= 0) return;
            var b = st.Board;
            int nx = x + (dir == 0 ? 1 : dir == 2 ? -1 : 0), ny = y + (dir == 1 ? 1 : dir == 3 ? -1 : 0);
            if (!b.InBounds(x, y) || !b.InBounds(nx, ny)) return;
            var rend = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            int moves = st.MovesLeft;
            if (b[x, y].HasSpecial)
            {
                // Özel taş sürüklemesi (Altın Rulo / çift roket): eski kural.
                var g = new List<int> { b.Index(x, y), b.Index(nx, ny) };
                // 2026-12-06 (kullanıcı: "prizmayı sürüklediğimde görüntü olarak yerinden hareket etmiyor"): geçerli sürüklemede özel taş
                // önce sürüklendiği hücreye kayar, varınca patlar; geçersizde sallanır.
                if (rend != null && st.DropLineMatch)
                {
                    int ia = b.Index(x, y), ib = b.Index(nx, ny);
                    var kind = b[x, y].Special;
                    // 2026-12-08 (kullanıcı: "Roket prizma bomba yan hücrelerindeki taşlara asla sürüklenmiyor. Mutlaka sürüklenebilmeli
                    // veya … oyuncu sürüklediğinde de tıklamış gibi algılasın"): roket ve bomba yandaki taşla yer değiştirir, taşın hücresinde
                    // ateşlenir; yer değiştirilemeyen hedefte (kasa, buz, boşluk, kenar) sürükleme dokunuş sayılır.
                    bool toSpecial = b[nx, ny].HasSpecial && b[nx, ny].Special != SpecialKind.Shovel;
                    if (!toSpecial && (kind.IsRocket() || kind == SpecialKind.Bomb))
                    {
                        var tc = b[nx, ny];
                        bool canSwap = tc.Active && tc.Layers.Count > 0 && tc.IceHitsRemaining <= 0 && tc.Crate <= 0 && tc.Area == b[x, y].Area
                            && b[x, y].Layers.Count == 0 && rend.HasSpecialView(ia);
                        if (!canSwap) { DropSwapTap(x, y); return; }
                        var a0 = b[x, y];
                        a0.Layers.AddRange(tc.Layers);
                        tc.Layers.Clear();
                        a0.Mystery = tc.Mystery; tc.Mystery = false;
                        tc.Special = a0.Special; tc.SpecialColor = a0.SpecialColor;
                        a0.Special = SpecialKind.None;
                        rend.MoveStoneViews(ny, nx, y, x);
                        _sound.PlayV18("stone-swap");
                        _board.Sync(st);
                        _specialMoving = true;
                        bool bombK = kind == SpecialKind.Bomb;
                        rend.ShiftSpecial(ia, ib, SpecialSlideTime * 1.6f, () => DropChargeThen(rend, ib, bombK, () =>
                        {
                            _specialMoving = false;
                            if (_session == null || _session.State != st || !b[nx, ny].HasSpecial) return;
                            _bombFusing = true;
                            try { DropSwapTap(nx, ny); } finally { _bombFusing = false; }
                        }));
                        return;
                    }
                    if (RulesEngine.ValidateSpecialDrag(b, Command.Swap(x, y, dir), true) != RejectReason.None)
                    {
                        // Geçersiz sürükleme (ör. prizma kasaya): dokunuş gibi yerinde ateşlenir.
                        DropSwapTap(x, y);
                        return;
                    }
                    if (b[nx, ny].HasSpecial && b[nx, ny].Layers.Count == 0)
                    {
                        // 2026-12-06 (kullanıcı: "Oyuncu onları birbirine sürüklediğinde ikisi de yükselsin ve çarpışıp; … ve tahta altındaki
                        // alana roket versinler eğer boşsa"): iki özel taş yükselip çarpışır, varınca birleşim ateşlenir, yuvaya roket.
                        _sound.Play(Sfx.Peel, 0, 0.7f);
                        Haptics.Light();
                        if (rend.CollideSpecials(ia, ib, DropCollideTime, () =>
                            {
                                _specialMoving = false;
                                if (_session == null || _session.State != st || !b[x, y].HasSpecial || !b[nx, ny].HasSpecial) return;
                                int mv = st.MovesLeft;
                                OnSwap(x, y, dir);
                                if (st.MovesLeft < mv) { DropAfterPop(g); DropChainStart(); DropGrantTrayRocket(new Coord(nx, ny)); }
                            }))
                        {
                            _specialMoving = true;
                            return;
                        }
                    }
                    else if (b[nx, ny].Layers.Count > 0 && b[nx, ny].IceHitsRemaining <= 0 && b[nx, ny].Crate <= 0 && b[x, y].Layers.Count == 0 && rend.HasSpecialView(ia))
                    {
                        // 2026-12-06 (kullanıcı: "Prizmayı sürüklediğimde sürüklediğim taş ile yer değiştirsin. Bunu mutlaka yapsın"): özel
                        // taş ile taş aynı anda yer değiştirir (taş özel taşın eski hücresine kayar); özel taş varınca yeni hücresinden
                        // ateşlenir. Kullanıcı: "Prizma kaydırılıp patlatıldığında kaydırma yaptığı taşta patlamalı" — yer değiştirdiği taş da patlar
                        // (prizma o taşın rengini hedefler, taş ona bitişik olduğu için en yakın taşların içindedir).
                        var a = b[x, y];
                        var t = b[nx, ny];
                        a.Layers.AddRange(t.Layers);
                        t.Layers.Clear();
                        a.Mystery = t.Mystery; t.Mystery = false;
                        t.Special = a.Special; t.SpecialColor = a.SpecialColor;
                        a.Special = SpecialKind.None;
                        rend.MoveStoneViews(ny, nx, y, x);
                        _sound.PlayV18("stone-swap");
                        _board.Sync(st);
                        _specialMoving = true;
                        rend.ShiftSpecial(ia, ib, SpecialSlideTime * 1.6f, () => DropChargeThen(rend, ib, false, () =>
                        {
                            _specialMoving = false;
                            if (_session == null || _session.State != st || !b[nx, ny].HasSpecial) return;
                            int mv = st.MovesLeft;
                            OnSwap(nx, ny, (dir + 2) % 4);
                            if (st.MovesLeft < mv) { DropAfterPop(g); DropChainStart(); }
                        }));
                        return;
                    }
                    else if (rend.MoveSpecial(ia, nx, ny, SpecialSlideTime, () => DropChargeThen(rend, ia, false, () =>
                        {
                            _specialMoving = false;
                            if (_session == null || _session.State != st || !b[x, y].HasSpecial) return;
                            int mv = st.MovesLeft;
                            OnSwap(x, y, dir);
                            if (st.MovesLeft < mv) { DropAfterPop(g); DropChainStart(); }
                        })))
                    {
                        _specialMoving = true;
                        return;
                    }
                }
                OnSwap(x, y, dir);
                if (st.MovesLeft < moves) { DropAfterPop(g); DropChainStart(); }
                return;
            }
            // 2026-12-08 (kullanıcı: "Prizma bazen yer değişmiyor işlevsiz kalıyor"): taş, yanındaki özel taşa doğru sürüklenince özel taş
            // o taşa sürüklenmiş sayılır (önce sıradan kaydırma diye reddediliyordu).
            if (b[nx, ny].Active && b[nx, ny].HasSpecial && b[nx, ny].Layers.Count == 0 && b[x, y].Layers.Count > 0 && !b[x, y].HasSpecial)
            {
                DropSwapTry(nx, ny, (dir + 2) % 4);
                return;
            }
            var why = RulesEngine.ValidateSwap(b, Command.Swap(x, y, dir), out _, st.DropLineMatch);
            if (why != RejectReason.None)
            {
                bool bounce = why == RejectReason.SwapNoMatch || why == RejectReason.SameColor;
                if (bounce) { rend?.SwapStones(y, x, ny, nx, false); _sound.PlayV18("stone-swap"); }
                else _board.ShakeCells(new[] { new Coord(x, y) });
                _sound.Play(Sfx.Invalid);
                Haptics.Light();
                if ((b[x, y].IceHitsRemaining > 0 && b[x, y].Crate <= 0) || (b[nx, ny].IceHitsRemaining > 0 && b[nx, ny].Crate <= 0 && b[nx, ny].Layers.Count > 0)) _hud.ShowToast(Loc.T("toast.ice"));
                return;
            }
            rend?.SwapStones(y, x, ny, nx, true);
            // 2026-12-06 (kullanıcı: "taşın yerini değiştirirken de bir ses çıksın … kiremitleri birbirine sürtüyormuş gibi"): V18 stone-swap.
            _sound.PlayV18("stone-swap");
            OnSwap(x, y, dir);
            if (st.MovesLeft < moves)
            {
                var g = new List<int>();
                if (_lastResult != null) foreach (var c in _lastResult.TappedGroup) g.Add(b.Index(c.X, c.Y));
                DropAfterPop(g);
                DropChainStart();
            }
            else rend?.SwapStones(y, x, ny, nx, true); // kabul edilmedi (ör. hamle bitti): taşlar geri
        }

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Roket ile prizma veya roket ile roket veya prizma ile prizma yan yana veya alt alta geldiğinde otomatik
        /// patlamasın. Oyuncu onları birbirine sürüklediğinde …"): yanında (kenar komşusu) başka özel taş olan roket kendiliğinden ateşlenmez.
        /// </summary>
        private static bool DropSpecialNeighbor(BoardState b, int i)
        {
            int x = b.X(i), y = b.Y(i);
            for (int d = 0; d < 4; d++)
            {
                int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                if (b.InBounds(nx, ny) && b[nx, ny].Active && b[nx, ny].HasSpecial && b[nx, ny].Layers.Count == 0) return true;
            }
            return false;
        }

        // ---- Art arda patlama: tahta altındaki roket yuvasına roket ------------------------------------------------------------

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Tahtanın alt kısmındaki roket alanımızda 2 yer olsun. Üst üste 3 patlama olduğunda yatay roket versin"):
        /// oyuncu hamlesiyle başlayan zincirde her <see cref="DropChainRocketAt"/>. patlamada (hamle + kendiliğinden patlamalar) yuvada yer
        /// varsa yatay roket.
        /// </summary>
        public const int DropChainRocketAt = 3;
        /// <summary>Yuvaya uçan roketin süresi (ms).</summary>
        public const float DropTrayFlyMs = 360f;
        /// <summary>
        /// 2026-12-06 (kullanıcı: "alt yuvaya roket giderken çok yavaş gidiyor ve oyun komple yavaşlıyor"): uçan simge izinin ms başına
        /// parçacık oranı. Eskiden 80 (karede ~1300 parçacık) verilmişti; tepsi uçuşlarıyla aynı ölçek (0.12–0.16).
        /// </summary>
        public const float DropFlyTrailRate = 0.14f;
        private int _dropChain;
        public int DropChainCount => _dropChain;

        private void DropChainStart() => _dropChain = 1;

        private void DropChainPop()
        {
            if (_dropChain <= 0) return;
            _dropChain++;
            if (_dropChain % DropChainRocketAt == 0) DropGrantTrayRocket(_lastResult != null && _lastResult.TappedGroup.Count > 0 ? _lastResult.TappedGroup[0] : (Coord?)null);
        }

        /// <summary>Yuvada yer varsa yatay roket ekler (patlama noktasından yuvaya uçar). Eklediyse true.</summary>
        private bool DropGrantTrayRocket(Coord? from)
        {
            var s = _session.State;
            if (s.Tray.Count >= s.TrayLimit) return false;
            s.Tray.Add(SpecialKind.RocketRow);
            int slot = s.Tray.Count - 1;
            var sprite = SpecialArt.For(SpecialKind.RocketRow);
            Vector3 to = _hud.TraySlotPosition(slot);
            if (from.HasValue && Board3DBridge.IsOn && sprite != null && !KatKat.UI.Motion.Reduced)
            {
                // Simge yuvaya uçarken yuva boş görünür; varınca dolar.
                _hud.SetTray(s.Tray.GetRange(0, slot), _traySlot);
                var p0 = Board3DBridge.Instance.CellWorld(from.Value.X, from.Value.Y);
                float cell = _board.WorldCell;
                var st = s;
                _board.Booster.FlyIcon(sprite, 0f, p0, to, DropTrayFlyMs, cell * 0.7f, cell * 0.9f, 0.6f, 1.2f, DropFlyTrailRate, SpecialArt.RocketTint(Vector3.right), true, () =>
                {
                    if (_session == null || _session.State != st) return;
                    _hud.SetTray(st.Tray, _traySlot);
                    _hud.PulseTray();
                    _sound.Play(Sfx.Peel, 0, 0.9f);
                });
            }
            else { _hud.SetTray(s.Tray, _traySlot); _hud.PulseTray(); }
            return true;
        }

        /// <summary>Prizma nefesinin ikinci tepe noktası: bitişik taşlara zararsız kısa kıvılcım (yalnız görüntü).</summary>
        private void DropPrismSpark(int row, int col)
        {
            if (!Drop3DActive || _session == null || KatKat.UI.Motion.Reduced || !Board3DBridge.IsOn || _specialMoving) return;
            var b = _session.State.Board;
            if (!b.InBounds(col, row) || b[col, row].Special != SpecialKind.Rainbow || b[col, row].Layers.Count > 0) return;
            var br = Board3DBridge.Instance;
            var p0 = br.CellWorld(col, row);
            for (int d = 0; d < 4; d++)
            {
                int x = col + (d == 0 ? 1 : d == 1 ? -1 : 0), y = row + (d == 2 ? 1 : d == 3 ? -1 : 0);
                if (!b.InBounds(x, y) || !b[x, y].Active || b[x, y].Layers.Count == 0) continue;
                var hc = Color.HSVToRGB(Random.value, 0.35f, 1f);
                _board.BoltBetween(p0, br.CellWorld(x, y), new Color(hc.r, hc.g, hc.b, 0.9f), 40f, Random.Range(1, 99999), null);
            }
        }

        private bool _specialMoving;
        /// <summary>Sürüklenen özel taşın komşu hücreye kayma süresi (sn).</summary>
        public const float SpecialSlideTime = 0.16f;
        /// <summary>İki özel taşın yükselip çarpışma süresi (sn).</summary>
        public const float DropCollideTime = 0.42f;

        private void DropAfterPop(List<int> group)
        {
            DropIceAfterPop(group);
            DropLavaAfterPop(group);
            DropCrateAfterPop();
        }

        /// <summary>
        /// Tahta oturunca kendiliğinden patlama: en alttaki 3+ grup (hamle harcamaz). Bir patlama başlattıysa true (yargı beklesin).
        /// </summary>
        private bool DropAutoPop()
        {
            if (!DropSwapMode) return false;
            var s = _session.State;
            if (s.DropTotal <= 0 || _loose.Count > 0 || _iceFlying > 0 || CurrentPhase != Phase.Idle) return false;
            if (Board3DBridge.IsOn && Board3DBridge.Instance.Renderer.SwapAnimating) return true;
            if (_specialMoving || _bombPending) return true;
            if (DropSpecialsSettle(s.Board)) return true;
            if (s.DropFilled && !_dropGoalsSet) DropSetGoals();
            var b = s.Board;
            List<int> best = null;
            int bestY = -1;
            foreach (var g in DropGroups(b))
            {
                if (g.Count < GroupFinder.MinGroup) continue;
                int my = 0, mn = int.MaxValue;
                foreach (int i in g) { my = Mathf.Max(my, b.Y(i)); mn = Mathf.Min(mn, b.Y(i)); }
                // 2026-12-08 (kullanıcı: "Ekranın üst satırındaki alanlarda gruplar oluşsa bile patlama olmasın görünen satırlara
                // girdiğinde patlasınlar"): kayan tahtada grubun bütün taşları görünen satırlarda olmalı.
                if (mn < DropTopRow) continue;
                if (my > bestY) { best = g; bestY = my; }
            }
            // 2026-12-06 (kullanıcı: "roket kendiliğinden patlasın ama taşlar yeni konumlarını aldıktan sonra"; sonra "Roket oluştuğu
            // çalışsın, diğer patlamaları beklemesin"): taşlar oturur oturmaz tahtadaki roket (en alttaki önce) sıradaki kendiliğinden
            // patlamalardan ve kasaya uçan yarım roketten önce ateşlenir.
            // 2026-12-08 (kullanıcı: "Prizma roket bomba bunların hiçbiri otomatik patlamasın ya oyuncu dokunduğunda veya sürüklediğimde
            // yada diğer skill denk geldiğinde patlasınlar"): kapalı (DropRocketAutoFire = false).
            if (DropRocketAutoFire)
            {
                int rk = -1;
                for (int i = 0; i < b.Count; i++)
                    if (b[i].Active && b[i].Layers.Count == 0 && b[i].Special.IsRocket() && b.Y(i) >= DropTopRow && !DropSpecialNeighbor(b, i) && (rk < 0 || b.Y(i) >= b.Y(rk))) rk = i;
                if (rk >= 0 && DropFreePress(b.X(rk), b.Y(rk)))
                {
                    DropAfterPop(new List<int> { rk });
                    return true;
                }
            }
            if (_crateStrikes > 0) return true; // kasaya uçan yarım roket/prizma varmadan sıradaki patlama yok
            if (best == null)
            {
                if (!_dropSettled)
                {
                    _dropSettled = true;
                    BurstTip("break");
                    DropReveal();
                    DropSetGoals(true);
                    return true;
                }
                // Yeni bloğun sürpriz taşları oturunca bürünür (görev sayısı değişmez).
                bool myst = false;
                for (int i = 0; i < b.Count && !myst; i++) myst = b[i].Mystery && b[i].Layers.Count > 0;
                if (myst) { DropReveal(); return true; }
                return false;
            }
            // 2026-12-06 (kullanıcı: "tek roketin oluşumu sırasında otomatik bir patlama daha olursa çift roket olur"): bekleyen tek
            // roket, ardından gelen kendiliğinden patlamada çift rokete döner ve ikinci yarım roketi bir kasaya gönderir.
            // 2026-12-08: roket artık beklediği için bu dönüşüm de kapalı (her kendiliğinden patlama bütün roketleri çift yapardı).
            var waiting = new List<int>();
            if (DropRocketAutoFire)
                for (int i = 0; i < b.Count; i++) if (b[i].Layers.Count == 0 && b[i].Special == SpecialKind.RocketRow) waiting.Add(i);
            int c = best[0];
            if (!DropFreePress(b.X(c), b.Y(c))) return false;
            DropAfterPop(best);
            DropChainPop();
            foreach (int i in waiting)
            {
                if (b[i].Special != SpecialKind.RocketRow || b[i].Layers.Count > 0) continue;
                b[i].Special = SpecialKind.RocketRow2;
                DropCrateLaunch(i, SpecialKind.RocketRow, 1);
            }
            return true;
        }

        private bool _dropGoalsSet;
        /// <summary>2026-12-08: tahtadaki roket kendiliğinden ateşlenir mi (kullanıcı: özel taşlar yalnız dokunuş, sürükleme ya da başka skille).</summary>
        public static bool DropRocketAutoFire = false;

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Görev çok çabuk tamamlanıyor görev sayıları çok az. Öylebir ayarla ki neredeyse tüm tahta boşalmaya
        /// yakın olsun. Görev sayılarını tüm tahta yerleştiği anda belirle"): dolum bitip bütün taşlar oturunca, ilk kendiliğinden
        /// patlamadan önce her renk görevinin sayısı tahtadaki o renk taşların (kasa altındakiler dahil, sürpriz taş hariç) %90'ı olur.
        /// </summary>
        private void DropSetGoals(bool afterReveal = false)
        {
            _dropGoalsSet = true;
            if (!DropSwapPlay) return;
            var s = _session.State;
            var b = s.Board;
            bool any = false;
            int myst = 0;
            for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].Mystery) myst++;
            foreach (var g in s.Goals)
            {
                if (g.Type != GoalType.CollectColor) continue;
                int n = 0;
                for (int i = 0; i < b.Count; i++)
                {
                    var c = b[i];
                    if (!c.Active || c.Mystery) continue;
                    foreach (var l in c.Layers) if (l == g.Color) n++;
                }
                // 2026-12-08: tahtada o renk kalmadıysa görev şimdiye dek toplananla tamam sayılır (önce en az 1 kalıyor, bölüm kazanılamıyordu).
                int want = (n > 0 ? Mathf.Max(1, Mathf.RoundToInt(n * DropGoalShareFor(_dropTier))) : 0) + g.Progress;
                if (_level != null && _level.DropGoalsFixed) want = g.Amount; // elle tasarlanan bölüm: dosyadaki sayı
                if (want <= 0) want = 1;
                // Sürpriz taşlar bürününce (kendiliğinden patlamalardan sonra) o renge dönenler de sayıya eklenir; sayı hiç azalmaz.
                g.Amount = afterReveal ? Mathf.Max(g.Amount, want) : want;
                // 2026-12-08 (bot ölçümü, bölüm 14): görev tahtanın hâlâ verebileceğinden büyük kalamaz (toplanan + kalan o renk + sürpriz).
                g.Amount = Mathf.Max(1, Mathf.Min(g.Amount, g.Progress + n + myst));
                any = true;
            }
            if (any) _hud.SetGoalAmounts(s.Goals);
        }

        private bool _dropSystemPress;

        /// <summary>Hamle harcamadan dokunuş (kendiliğinden patlama, roket ateşi). Patladıysa true.</summary>
        private bool DropFreePress(int x, int y)
        {
            var s = _session.State;
            int moves = s.MovesLeft;
            s.MovesLeft = moves + 1;
            _dropSystemPress = true;
            try { OnCellPressed(x, y); }
            finally { _dropSystemPress = false; }
            bool popped = s.MovesLeft <= moves;
            s.MovesLeft = moves;
            if (popped) _hud.SetMoves(moves);
            return popped;
        }

        /// <summary>
        /// İlk kendiliğinden patlamalar bitti (tahta oturdu, grup yok): bu andan sonra vana açılır (DropWaterTick) ve sürpriz taşlar
        /// bürünür.
        /// </summary>
        private bool _dropSettled;

        /// <summary>Testler: ilk patlamalar bitti mi.</summary>
        public bool DropSettled => _dropSettled;

        /// <summary>Başlangıçta dizili hazır sıra sayısı.</summary>
        public const int DropStartRowCount = 2;

        /// <summary>
        /// 2026-12-05 (kullanıcı: "oyun başlar başlamaz 2 sıra grup olmayacak şekilde dizili hazır taşlar olacak"): alttaki iki sıranın
        /// hücreleri dolar (bölüm dosyasının açılış taşları yerine); her taş sol ve alt komşusundan farklı renk alır (yan yana aynı renk
        /// yok, grup hiç yok).
        /// </summary>
        private void DropStartRows()
        {
            if (!DropSwapPlay || _dropPalette.Count == 0) return;
            var b = _session.State.Board;
            var pool = new List<LayerColor>();
            // Bölüm dosyasındaki açılış taşları kalkar (renk sınırıyla yan yana aynı renk kalabiliyordu); yerine yalnız iki sıra.
            for (int i = 0; i < b.Count; i++) { b[i].Layers.Clear(); b[i].Mystery = false; }
            bool any = true;
            for (int y = b.Height - 1; y >= b.Height - DropStartRowCount && y >= 0; y--)
                for (int x = 0; x < b.Width; x++)
                {
                    var cell = b[x, y];
                    if (!cell.Active || cell.Layers.Count > 0) continue;
                    int best = int.MaxValue;
                    pool.Clear();
                    foreach (var c in _dropPalette)
                    {
                        int m = 0;
                        if (x > 0 && b[x - 1, y].Layers.Count > 0 && b[x - 1, y].Top == c) m++;
                        if (x + 1 < b.Width && b[x + 1, y].Layers.Count > 0 && b[x + 1, y].Top == c) m++;
                        if (y + 1 < b.Height && b[x, y + 1].Layers.Count > 0 && b[x, y + 1].Top == c) m++;
                        if (m < best) { best = m; pool.Clear(); }
                        if (m == best) pool.Add(c);
                    }
                    cell.Layers.Add(pool[_dropRng.Next(pool.Count)]);
                    cell.Mystery = false;
                    any = true;
                }
            if (any) _board.Sync(_session.State);
        }

        /// <summary>Sıradaki blok; kaydırma oyununda bir taşı sürpriz taş.</summary>
        private DropBlocks.Piece DropMake()
        {
            var hand = BurstFixedPiece();
            if (hand != null) return hand;
            bool small = _session != null && _session.State.Board.Width <= DropSmallBoardWidth;
            var p = DropBlocks.Make(_dropRng, _dropPalette, _dropSame, small);
            // 2026-12-06 (kullanıcı: "Bloklarda 2 değil 1 soru işaretli taş olsun. Diğer taşlarda aynı renkte olmasın"): tek sürpriz taş;
            // kalan taşlar birbirinden farklı renk (renk sayısı yetmezse sırayla döner, yan yana aynı renk gelmez).
            if (p != null && DropSwapPlay && p.Count > 0)
            {
                // 2026-12-06: sürpriz taş ilk üç bölümde ve zor bölümlerde (bkz. DropLevelMystery).
                p.MysteryMask = DropLevelMystery(_dropLv) ? 1 << _dropRng.Next(p.Count) : 0;
                // 2026-12-08 (kullanıcı: "çoğunlukla otomatik patlamalar ile oyun bitiyor ... İnen bloklarda taşlardan biri buzlu olsun 3.
                // Bölümden sonra ... Soru işareti olmayacak buz olacak. İleri bölümlerde kasa olacak"): bir taş buzlu (ileri bölümlerde
                // kimi blokta kasalı); buzlu/kasalı taş kendiliğinden gruba girmez, olduğu yerde donuk durur.
                p.IceMask = p.CrateMask = 0;
                // Bir blok atlayarak (kullanıcı: "her blokta olmasın bir blok atlayarak olsun"): tahta buzla kilitlenmesin.
                // 2026-12-08 (kullanıcı: "kasa çoksa buz sayısını dengeleyelim dengeli buz insin bloklarla. Hem oyunun otomatik patlamalarla
                // biranda bitmesini engellesin hemde dengeli buz kasa sayısı sağlasın"): tahtadaki buz + kasa toplamı bölüme göre bir
                // hedefe (DropObstacleBudget) dengelenir. Hedefe ulaşıldıysa blok buzsuz; hedefin yarısından azsa her blokta, arada
                // 2 blokta bir buz (ileri bölümlerde kimi zaman kasa).
                int need = DropObstacleBudget() - DropObstacleCount();
                int made = _dropMade++;
                bool turn = made % DropBlockIceEvery == 0;
                // 2026-12-08 (kullanıcı: "Sabitte zaten çok fazla olan kasa ve buz varsa 5 blokta bir kasa veya buz olsun"): tahtadaki buz +
                // kasa hedefe ulaştıysa da büsbütün kesilmez, 5 blokta bir iner.
                bool crowded = need <= 0 && made % DropBlockIceCrowdedEvery == 0;
                if (_dropLv > DropBlockIceFrom && (crowded || need > 0 && (turn || need * 2 >= DropObstacleBudget())))
                {
                    int bit = 1 << _dropRng.Next(p.Count);
                    if (_dropRng.NextDouble() < DropBlockCrateChance(_dropLv)) p.CrateMask = bit; else p.IceMask = bit;
                }
                if (_dropPalette.Count > 0)
                    for (int k = 0; k < p.Colors.Length; k++)
                    {
                        if (p.Colors[k] == null) continue;
                        var order = new List<LayerColor>(_dropPalette);
                        for (int i = order.Count - 1; i > 0; i--) { int j = _dropRng.Next(i + 1); var t = order[i]; order[i] = order[j]; order[j] = t; }
                        int n = 0;
                        for (int i = 0; i < p.Count; i++)
                        {
                            if (p.IsMystery(i)) continue;
                            p.Colors[k][i] = order[n++ % order.Count];
                        }
                    }
            }
            return p;
        }

        /// <summary>
        /// Sürpriz taşlar bürünür (kullanıcı: "bitişindeki taşlardan grup oluşturmayacak şekilde bir taşa bürünecek"): her biri, aldığında
        /// bulunduğu grubu en küçük bırakan renge (3'ün altı; eşitlerden rastgele); alttan üste, soldan sağa sırayla. Taşlar dalga gibi
        /// arka arkaya şişip renklenir.
        /// </summary>
        private void DropReveal()
        {
            var b = _session.State.Board;
            var rend = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            var pool = new List<LayerColor>();
            int n = 0;
            for (int y = b.Height - 1; y >= 0; y--)
                for (int x = 0; x < b.Width; x++)
                {
                    var cell = b[x, y];
                    if (!cell.Mystery) continue;
                    cell.Mystery = false;
                    if (cell.Layers.Count == 0) continue;
                    int best = int.MaxValue;
                    pool.Clear();
                    foreach (var col in _dropPalette)
                    {
                        cell.Layers[cell.Layers.Count - 1] = col;
                        // Sıra/kare kuralında patlayacak dizilim büyük ceza; sonra en küçük bitişik küme.
                        int size = GroupFinder.Component(b, x, y).Count + (_session.State.DropLineMatch && LineMatch.Local(b, x, y) ? 100 : 0);
                        if (size < best) { best = size; pool.Clear(); }
                        if (size == best) pool.Add(col);
                    }
                    cell.Layers[cell.Layers.Count - 1] = pool[_dropRng.Next(pool.Count)];
                    rend?.MysteryReveal(y, x, 0.05f + n * 0.06f);
                    n++;
                }
            if (n == 0) return;
            _board.Sync(_session.State);
            _sound.Play(Sfx.Peel, 0, 0.7f);
            Haptics.Light();
        }

        /// <summary>Kaydırmayla grup kurulabiliyor mu (ya da tahtada özel taş/grup var mı). Tahta değişmedikçe önbellekten.</summary>
        private bool DropHasSwap(BoardState b)
        {
            int sig = 17;
            for (int i = 0; i < b.Count; i++)
            {
                var c = b[i];
                sig = sig * 31 + (c.Active ? 1 + c.Layers.Count * 7 + (c.Layers.Count > 0 ? (int)c.Layers[c.Layers.Count - 1] * 13 : 0) + c.IceHitsRemaining * 101 + (int)c.Special * 211 : 0);
            }
            sig = sig * 31 + DropTopRow;
            if (sig == _swSig) return _swHas;
            _swSig = sig;
            _swHas = DropHasSwapScan(b, _session.State.DropLineMatch, DropTopRow);
            return _swHas;
        }

        private int _swSig = int.MinValue;
        private bool _swHas;

        /// <summary>Patlayacak gruplar: sıra/kare kuralında <see cref="LineMatch"/>, değilse bitişik bileşenler.</summary>
        private List<List<int>> DropGroups(BoardState b) => _session.State.DropLineMatch ? LineMatch.Groups(b) : GroupFinder.AllComponents(b);

        private static bool DropHasSwapScan(BoardState b, bool lines, int minRow = 0)
        {
            if (minRow <= 0) { if (lines ? LineMatch.Any(b) : GroupFinder.HasValidGroup(b)) return true; }
            else
                foreach (var g in lines ? LineMatch.Groups(b) : GroupFinder.AllComponents(b))
                {
                    if (g.Count < GroupFinder.MinGroup) continue;
                    foreach (int i in g) if (b.Y(i) >= minRow) return true;
                }
            for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].HasSpecial && b.Y(i) >= minRow) return true;
            for (int y = minRow; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    for (int d = 0; d < 2; d++)
                    {
                        int nx = x + (d == 0 ? 1 : 0), ny = y + (d == 1 ? 1 : 0);
                        if (!b.InBounds(nx, ny)) continue;
                        if (RulesEngine.ValidateSwapFast(b, x, y, nx, ny, lines) || RulesEngine.ValidateSwapFast(b, nx, ny, x, y, lines)) return true;
                    }
            return false;
        }
    }
}
