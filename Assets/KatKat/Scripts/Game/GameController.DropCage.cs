using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-11 buzlu cam kafes (kullanıcı: "oyun tahtasının ortasında cam kafeste buz tutmuş cam kafeste kurtarılmayı bekleyen işçi
    /// olsun"; seçimler: "Yanında kırılışla çatlar", "Hamle sınırı geri gelsin", "Tahta yukarı uzasın"). Akvaryumun yerine.
    /// <para>Bölüm dosyasında <c>dropCage</c> (kafesin vuruş sayısı) ve dropMap'te <c>G</c> hücreleri (kafes; taş girmez). Blok inmez: tahta
    /// kurulu gelir, kırılan taşların yerine üstten yeni taşlar düşer; kafesin altındaki sütunlara yeni taşlar kafesin içinden iner. Kafese
    /// bitişik (yan ya da üst/alt) bir hücrede kırılış ya da patlama olan her dalga bir vuruş; kasası kalmayınca yarım roket/prizma da kafese
    /// gider. Vuruşlar bitince (ve varsa renk görevleri tamamsa) kafes kırılır, işçi çözülüp sevinir, sonra zafer kartı (yıldız kalan
    /// hamleden). Hamle biterse bölüm kaybedilir (reklamla +5 hamle).</para>
    /// </summary>
    public sealed partial class GameController
    {
        public const int CageReviveMoves = 5;

        private CageView _cage;
        private int _cageX0, _cageY0, _cageX1 = -1, _cageY1 = -1;
        private int _cageHp, _cageHp0;
        private bool _cageBroken, _cageWon;
        private float _cageT;
        private MoveResult _cageSeen;

        public bool CageOn => Drop3DActive && _level != null && _level.DropCage > 0 && _session != null && _cageX1 >= _cageX0;
        public int CageHp => _cageHp;

        private bool CageCell(int x, int y) => x >= _cageX0 && x <= _cageX1 && y >= _cageY0 && y <= _cageY1;

        /// <summary>DropMapApply başında: kafes sınırları sıfırlanır; <c>G</c> hücreleri bununla işaretlenir.</summary>
        private void CageMapReset() { _cageX0 = _cageY0 = int.MaxValue; _cageX1 = _cageY1 = -1; }

        private void CageMapMark(BoardState b, int x, int y)
        {
            b[x, y].Active = false;
            _cageX0 = Mathf.Min(_cageX0, x); _cageY0 = Mathf.Min(_cageY0, y);
            _cageX1 = Mathf.Max(_cageX1, x); _cageY1 = Mathf.Max(_cageY1, y);
        }

        /// <summary>DropBegin sonunda: kafes kurulur, tahta dolu sayılır (blok yok).</summary>
        private void CageBegin()
        {
            if (_cage != null) { _cage.Kill(); _cage = null; }
            _cageBroken = _cageWon = false;
            _cageT = 0f;
            _cageSeen = null;
            if (_session != null) _session.State.DropStarsOverride = 0;
            if (!CageOn) return;
            _cageHp = _cageHp0 = Mathf.Max(1, _level.DropCage);
            _cage = CageView.Create(_hud.Canvas, _cageHp);
            DropFill(); // blok inmez: boş hücreler (varsa) hemen dolar, kaydırma aşaması başlar
            _hud.ShowToast(Loc.T("cage.start"), 2.4f);
        }

        /// <summary>Görev ilerlemesi (0–1): kafes vuruşları ve renk görevleri.</summary>
        private float CageProgress
        {
            get
            {
                if (_session == null) return 0f;
                float sum = 1f - _cageHp / (float)Mathf.Max(1, _cageHp0); int parts = 1;
                foreach (var g in _session.State.Goals)
                {
                    if (g.Amount <= 0) continue;
                    sum += Mathf.Clamp01(g.Progress / (float)g.Amount);
                    parts++;
                }
                return sum / parts;
            }
        }

        /// <summary>Her kare (DropTick başında): kafesin yeri; kırıldıysa kurtarma sahnesi ve zafer kartı.</summary>
        private void CageTick(float dt)
        {
            if (_cage == null) return;
            if (!CageOn || _menu.IsOpen) { _cage.gameObject.SetActive(false); return; }
            if (!_cage.gameObject.activeSelf) _cage.gameObject.SetActive(true);
            CageLayout();
            if (!_cageBroken) return;
            _cageT += Mathf.Min(dt, 0.05f);
            _cage.Rescue = Mathf.Clamp01(_cageT / 2.2f);
            if (_cageT > 2.6f && !_cageWon) { _cageWon = true; DropWin(); }
        }

        private void CageLayout()
        {
            var a = _cam.WorldToScreenPoint(_board.CellCenter(_cageX0, _cageY0));
            var b = _cam.WorldToScreenPoint(_board.CellCenter(_cageX1, _cageY1));
            var n = _cam.WorldToScreenPoint(_board.CellCenter(Mathf.Min(_cageX0 + 1, _session.State.Board.Width - 1), _cageY0));
            float half = Mathf.Max(4f, Mathf.Abs(n.x - a.x) * 0.5f);
            if (_cageX0 + 1 >= _session.State.Board.Width) half = 40f;
            half *= 1.07f; // kafes hücrelerin dış kenarından biraz taşar (komşu taşların gölgesine biner)
            float x0 = Mathf.Min(a.x, b.x) - half, x1 = Mathf.Max(a.x, b.x) + half;
            float y0 = Mathf.Min(a.y, b.y) - half, y1 = Mathf.Max(a.y, b.y) + half;
            _cage.SetScreenRect(Rect.MinMaxRect(x0, y0, x1, y1));
        }

        /// <summary>Play başında: bu hamlenin kafese bitişik kırılışları vuruş olur (dalga başına bir).</summary>
        private void CageOnResult(MoveResult r)
        {
            if (!CageOn || _cageBroken || r == null || r == _cageSeen) return;
            _cageSeen = r;
            int hits = 0;
            foreach (var w in r.Waves)
            {
                bool touch = false;
                foreach (var c in w.Cells) if (CageNear(c.X, c.Y)) { touch = true; break; }
                if (touch) hits++;
            }
            for (int i = 0; i < hits; i++)
            {
                int k = i;
                _board.Later(180f + 140f * k, CageHit); // kırılış görünürken
            }
        }

        /// <summary>Kafesin dört yanındaki (kenar komşusu) hücre mi.</summary>
        private bool CageNear(int x, int y)
        {
            if (CageCell(x, y)) return false;
            bool col = x >= _cageX0 && x <= _cageX1, row = y >= _cageY0 && y <= _cageY1;
            return col && (y == _cageY0 - 1 || y == _cageY1 + 1) || row && (x == _cageX0 - 1 || x == _cageX1 + 1);
        }

        private void CageHit()
        {
            if (!CageOn || _cageBroken || _cageHp <= 0) return;
            _cageHp--;
            _session.State.Score += Scoring.CoverHit;
            _cage.Hit(_cageHp);
            if (!_sound.PlayV18("crate-armor")) _sound.Play(Sfx.ClipOpen, 0, 0.8f);
            Haptics.Light();
            DropProgress(true);
        }

        /// <summary>Kasası kalmayınca yarım roket/prizma kafese uçar (DropCrateLaunch'tan).</summary>
        private bool CageLaunch(int from, SpecialKind kind, int count)
        {
            if (!CageOn || _cageBroken || _cageHp <= 0) return false;
            var b = _session.State.Board;
            var br = Board3DBridge.IsOn ? Board3DBridge.Instance : null;
            for (int n = 0; n < count; n++)
            {
                if (br == null || KatKat.UI.Motion.Reduced) { CageHit(); continue; }
                int tx = n % 2 == 0 ? _cageX0 : _cageX1, ty = n / 2 % 2 == 0 ? _cageY0 : _cageY1;
                var p0 = br.CellWorld(b.X(from), b.Y(from));
                var p1 = (br.CellWorld(_cageX0, _cageY0) + br.CellWorld(_cageX1, _cageY1)) * 0.5f;
                float cell = _board.WorldCell;
                bool prism = kind == SpecialKind.Rainbow;
                Color trail = prism ? new Color(1f, 0.85f, 0.45f, 1f) : SpecialArt.RocketTint(Vector3.right);
                if (prism) { _board.BoltBetween(p0, p1, trail, 420f + n * 90f, 5001 + n, CageHit); continue; }
                var sprite = SpecialArt.HasV11 ? SpecialArt.Half(SpecialKind.RocketRow, 1) : SpecialArt.For(SpecialKind.RocketRow);
                float ang = Mathf.Atan2(p1.y - p0.y, p1.x - p0.x) * Mathf.Rad2Deg;
                float ms = 260f + Vector2.Distance(p0, p1) / Mathf.Max(1e-4f, cell) * 14f + n * 50f;
                _board.Booster.FlyIcon(sprite, ang, p0, p1, ms, cell * 0.55f, cell * 0.75f, 0.6f, 1.15f, DropFlyTrailRate, trail, true, CageHit);
            }
            _sound.Play(Sfx.Peel, 0, 0.5f);
            return true;
        }

        /// <summary>
        /// DropJudge'da (kafes bölümü kararı tümüyle burada): kafes kırıldıysa sahne sürer; vuruşlar ve görevler bittiyse kafes kırılır;
        /// hamle bittiyse (tepside özel taş yoksa) kayıp; kaydırma kalmadıysa taşlar yeniden boyanır.
        /// </summary>
        private bool? CageJudge(bool noSwap)
        {
            if (!CageOn) return null;
            var s = _session.State;
            if (_cageBroken) return false;
            if (_cageHp <= 0 && DropGoalsDone)
            {
                _cageBroken = true;
                _cageT = 0f;
                int lim = Mathf.Max(1, _level.MoveLimit);
                float left = s.MovesLeft / (float)lim;
                s.DropStarsOverride = left >= 0.35f ? 3 : left >= 0.15f ? 2 : 1;
                _cage.Break();
                if (!_sound.PlayV18("crate-break")) _sound.Play(Sfx.Peel, 0, 1f);
                Haptics.Strong();
                _hud.ShowToast(Loc.T("cage.saved"), 2f);
                SetPhase(Phase.Animating); // kurtarma sahnesinde kaydırma yok; zafer kartı sahne bitince (CageTick)
                return false;
            }
            if (s.MovesLeft <= 0)
            {
                if (s.Tray.Count > 0) return true; // tepsideki özel taşla son şans
                Haptics.Strong();
                DropLose();
                return false;
            }
            if (noSwap) { CageUnstick(); return true; }
            return true;
        }

        /// <summary>
        /// Kırılıştan sonra (taşlar oturunca): sütunların boşalan üst kısmına üstten, kafesin altındaki sütunların boşalan üst kısmına
        /// kafesin içinden yeni taşlar düşer; her taş oturacağı yerin komşularından farklı renk alır (kendiliğinden grup kurmasın).
        /// </summary>
        private bool CageTopUp()
        {
            bool cage = CageOn && !_cageBroken;
            if (!cage && !(PlatformOn && !PlatformEscape)) return false; // kaçış odası: yeni taş yok, boşluğa çakıl akar // platform prototipi: kırılan yerlere üstten yeni taş (boşluk kalmaz)
            var s = _session.State;
            if (!s.DropFilled || s.DropTotal <= 0 || _loose.Count > 0 || CurrentPhase != Phase.Idle || _specialMoving) return false;
            if (Board3DBridge.IsOn && Board3DBridge.Instance.Renderer.SwapAnimating) return false;
            var b = s.Board;
            var fin = new LayerColor?[b.Width, b.Height];
            for (int x = 0; x < b.Width; x++)
                for (int y = 0; y < b.Height; y++)
                    if (b[x, y].Active && b[x, y].Layers.Count > 0) fin[x, y] = b[x, y].Layers[b[x, y].Layers.Count - 1];
            bool any = false;
            for (int x = 0; x < b.Width; x++)
            {
                // Üst parça: tepeden ilk dolu hücreye dek.
                int e = Empties(b, x, 0);
                if (e > 0) { Spawn(b, fin, x, 0, e, e, false); any = true; }
                // Kafesin altı: kafesin dibinden aşağı (bir turda en çok kafes boyu kadar; kalanı sonraki turda).
                if (cage && x >= _cageX0 && x <= _cageX1 && _cageY1 + 1 < b.Height)
                {
                    int top = _cageY1 + 1, e2 = Empties(b, x, top);
                    if (e2 > 0) { Spawn(b, fin, x, top, e2, Mathf.Min(e2, _cageY1 - _cageY0 + 1), true); any = true; }
                }
            }
            return any;
        }

        private static int Empties(BoardState b, int x, int y0)
        {
            int n = 0;
            for (int y = y0; y < b.Height; y++)
            {
                if (!b[x, y].Active || b[x, y].Layers.Count > 0 || DropBlocks.Solid(b[x, y])) break;
                n++;
            }
            return n;
        }

        /// <summary><paramref name="count"/> taş: hedefleri parçanın en alt boş hücrelerinden yukarı; başlangıçları parçanın hemen üstü.</summary>
        private void Spawn(BoardState b, LayerColor?[,] fin, int x, int top, int empty, int count, bool cage)
        {
            var pool = new List<LayerColor>();
            for (int j = 0; j < count; j++)
            {
                int ty = top + empty - 1 - j; // oturacağı satır (alttan üste)
                int best = int.MaxValue;
                pool.Clear();
                foreach (var c in _dropPalette)
                {
                    int m = 0;
                    if (x > 0 && fin[x - 1, ty] == c) m++;
                    if (x + 1 < b.Width && fin[x + 1, ty] == c) m++;
                    if (ty + 1 < b.Height && fin[x, ty + 1] == c) m++;
                    if (ty > 0 && fin[x, ty - 1] == c) m++;
                    if (m < best) { best = m; pool.Clear(); }
                    if (m == best) pool.Add(c);
                }
                var col = pool[_dropRng.Next(pool.Count)];
                fin[x, ty] = col;
                _loose.Add(new Loose { X = x, Y = top - 1 - j, K = 0, L = 0, V = 0f, C = col, Cage = cage });
            }
        }

        /// <summary>Kaydırma kalmadıysa düz taşlar (özel, kasa, buz değil) yeniden boyanır; en az bir kaydırma çıkana dek.</summary>
        private void CageUnstick()
        {
            var s = _session.State;
            var b = s.Board;
            for (int tries = 0; tries < 40; tries++)
            {
                for (int i = 0; i < b.Count; i++)
                {
                    var c = b[i];
                    if (!c.Active || c.Layers.Count != 1 || c.HasSpecial || c.Crate > 0 || c.IceHitsRemaining > 0) continue;
                    c.Layers[0] = _dropPalette[_dropRng.Next(_dropPalette.Count)];
                }
                if (DropHasSwap(b)) break;
            }
            _board.Sync(s);
            _hud.ShowToast(Loc.T("cage.shuffle"), 1.6f);
        }

        /// <summary>Kayıptan reklamla dönüş: +5 hamle.</summary>
        private void CageRevive()
        {
            if (!CageOn) return;
            _session.State.MovesLeft = Mathf.Max(0, _session.State.MovesLeft) + CageReviveMoves;
            _hud.SetMoves(_session.State.MovesLeft);
        }
    }
}
