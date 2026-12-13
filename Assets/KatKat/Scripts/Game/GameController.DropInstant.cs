using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-13 "Drop, Match &amp; Move" prototipi A (kullanıcı: "Blok inmede başarılı dizilim yapana bir etkileşim vermek gerek asıl
    /// tıkanıklık blok indirmenin amaçsız olmalı"; ChatGPT tasarımı; "prototipi yapmaya başla"). Yalnız bölüm dosyasında
    /// <c>dropInstant</c> (blok hakkı) olan Test listesi bölümlerinde; ana oyun değişmez.
    /// <para>Dizme aşamasında da oturan blok 3+ sıra/kare kurarsa eşleşme hemen kırılır (tahtanın dolması beklenmez); 4'lü sıra ve kare
    /// roket, 5'li ya da L/T bomba, 6+ prizma doğar (blokla gelen taşın hücresinde). Desteksiz kalan taşlar düşer, zincirler de kırılır.
    /// Blok kaydırılırken oturacağı yer yarı saydam taş gölgesiyle, kırılacak taşlar yeşil ışıklı çizgiyle ve doğacak özel taş silüetle
    /// önceden görünür. Hamle sayacı bu aşamada kalan blok hakkını gösterir; hak bitince (ya da tahta dolunca) kalan boşluklar dolar ve
    /// bilinen kaydırma aşaması başlar.</para>
    /// </summary>
    public sealed partial class GameController
    {
        private int _instantLeft;
        private bool _instantOn;
        private readonly List<int> _instantLanded = new List<int>();
        private string _pvKey;

        /// <summary>Prototip A açık ve dizme aşamasında mı.</summary>
        public bool DropInstantOn => _instantOn && Drop3DActive && _session != null && !_session.State.DropFilled;

        /// <summary>Testler: kalan blok hakkı.</summary>
        public int DropInstantLeft => _instantLeft;

        private void DropInstantBegin()
        {
            _instantOn = _level != null && _level.DropInstant > 0;
            _instantLeft = _instantOn ? _level.DropInstant : 0;
            _instantLanded.Clear();
            _pvKey = null;
            _session.State.DmmRules = _instantOn; // 2026-12-13 ChatGPT özel taş ve enerji kuralları (GameController.DmmEnergy)
            DmmBegin();
            DmmWorkerBegin();
            if (!_instantOn) return;
            _hud.DropLevelNo = 0; // sağ üst rozet: önce kalan blok hakkı, dolumdan sonra kalan hamle
            _hud.SetMoves(_instantLeft);
            // 2026-12-13 ChatGPT kuralı: özel taşlar tahtada kalır, alt bölgede yuva yok (zincir roketi yuvaya gitmez).
            _session.State.TrayLimit = 0;
        }

        /// <summary>Blok hakkı bitti mi (DropSpawn: yeni blok yerine dolum).</summary>
        private bool DropInstantSpent => DropInstantOn && _instantLeft <= 0;

        private void DropInstantSpawned()
        {
            if (!DropInstantOn) return;
            _instantLeft--;
            _instantLanded.Clear();
            _dmmChain = 0;
            _hud.SetMoves(_instantLeft);
        }

        private void DropInstantLanded(int x, int y)
        {
            if (DropInstantOn) _instantLanded.Add(_session.State.Board.Index(x, y));
        }

        /// <summary>Dolum başladı: sayaç yeniden kaydırma hamlelerini gösterir.</summary>
        private void DropInstantEnd()
        {
            if (!_instantOn) return;
            _hud.SetMoves(_session.State.MovesLeft);
            if (Board3DBridge.IsOn) Board3DBridge.Instance.Renderer.HideDropPreview();
            _pvKey = null;
        }

        /// <summary>Dizme aşamasında tahtadaki eşleşmeyi kırar (en alttaki önce). Kırılış başlattıysa ya da beklenecek iş varsa true.</summary>
        private bool DropInstantPop()
        {
            if (!DropInstantOn) return false;
            var s = _session.State;
            if (_loose.Count > 0 || _iceFlying > 0 || CurrentPhase != Phase.Idle) return false;
            if (Board3DBridge.IsOn && Board3DBridge.Instance.Renderer.SwapAnimating) return true;
            if (_specialMoving || _bombPending || _crateStrikes > 0) return true;
            if (DropSpecialsSettle(s.Board)) return true;
            var b = s.Board;
            List<int> best = null;
            int bestY = -1;
            foreach (var g in LineMatch.Groups(b))
            {
                if (g.Count < GroupFinder.MinGroup) continue;
                int my = 0, mn = int.MaxValue;
                foreach (int i in g) { my = Mathf.Max(my, b.Y(i)); mn = Mathf.Min(mn, b.Y(i)); }
                if (mn < DropTopRow) continue;
                if (my > bestY) { best = g; bestY = my; }
            }
            if (best == null) return false;
            // Özel taş blokla gelen taşın hücresinde doğsun (kural motoru dokunulan hücreyi esas alır).
            int at = best[0];
            foreach (int i in best) if (_instantLanded.Contains(i)) { at = i; break; }
            bool popped;
            // Kural motoru ve dokunuş dizme aşamasında kırılışa izin vermez; yalnız bu çağrı süresince dolu sayılır.
            s.DropFilled = true;
            try { popped = DropFreePress(b.X(at), b.Y(at)); }
            finally { _session.State.DropFilled = false; s.DropFilled = false; }
            _hud.SetMoves(_instantLeft);
            if (!popped) return false;
            DmmEnergyDropMatch(b, best);
            if (Board3DBridge.IsOn) Board3DBridge.Instance.Renderer.HideDropPreview();
            _pvKey = null;
            DropAfterPop(best);
            return true;
        }

        /// <summary>İnen bloğun önizlemesi: oturacağı hücreler, kırılacak taşlar, doğacak özel taş.</summary>
        private void DropPreviewTick(float dt)
        {
            var rend = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            if (rend == null) return;
            bool want = DropInstantOn && _pieceLeft > 0 && CurrentPhase == Phase.Idle && !_dropFast;
            Loose first = null;
            if (want) foreach (var o in _loose) if (o.Piece) { first = o; break; }
            if (!want || first == null)
            {
                if (_pvKey != null) { rend.HideDropPreview(); _pvKey = null; }
                return;
            }
            var piece = new List<Loose>();
            foreach (var o in _loose) if (o.Piece) piece.Add(o);
            var sb = new System.Text.StringBuilder();
            foreach (var o in piece) sb.Append(o.X).Append(':').Append(Mathf.FloorToInt(o.RowF + 1e-4f)).Append(':').Append((int)o.C).Append(';');
            string key = sb.ToString();
            if (key != _pvKey)
            {
                _pvKey = key;
                var p = DropPreviewCompute(piece);
                if (p.ghost.Count == 0) rend.HideDropPreview();
                else rend.ShowDropPreview(p.ghost, p.match, p.special, p.at);
            }
            rend.TickDropPreview(dt);
        }

        /// <summary>Önizleme hesabı: bloğun taşları sütunlarında en alttaki önce iner; sanal tahtada oluşan sıra/kare grupları.</summary>
        private (List<KeyValuePair<int, LayerColor>> ghost, HashSet<int> match, SpecialKind special, int at) DropPreviewCompute(List<Loose> piece)
        {
            var c = _session.State.Board.Clone();
            var ghost = new List<KeyValuePair<int, LayerColor>>();
            var landed = new HashSet<int>();
            piece.Sort((a, q) => q.RowF.CompareTo(a.RowF));
            foreach (var o in piece)
            {
                int x = o.X, y = Mathf.FloorToInt(o.RowF + 1e-4f);
                bool Free(int yy) => yy < 0 ? x >= 0 && x < c.Width : c.InBounds(x, yy) && c[x, yy].Active && !DropBlocks.Occupied(c, x, yy, 0);
                if (!Free(y) && y >= 0) continue;
                while (Free(y + 1)) y++;
                if (y < 0 || !c.InBounds(x, y)) continue;
                c[x, y].Layers.Add(o.C);
                int i = c.Index(x, y);
                landed.Add(i);
                ghost.Add(new KeyValuePair<int, LayerColor>(i, o.C));
            }
            var match = new HashSet<int>();
            int bestRank = 0, bestAt = -1;
            bool bestVert = false;
            foreach (var g in LineMatch.Groups(c))
            {
                if (g.Count < GroupFinder.MinGroup) continue;
                bool touch = false;
                foreach (int i in g) if (landed.Contains(i)) { touch = true; break; }
                if (!touch) continue;
                foreach (int i in g) match.Add(i);
                int run = LineMatch.LongestRun(c, g);
                bool cross = LineMatch.Crossing(c, g);
                int rank = run >= 6 || (cross && g.Count >= 6) ? 3 : run >= 5 || cross ? 2 : run >= 4 || LineMatch.Square(c, g) ? 1 : 0;
                if (rank <= bestRank) continue;
                bestRank = rank;
                bestVert = run >= 4 && LineMatch.LongestIsVertical(c, g);
                bestAt = g[0];
                foreach (int i in g) if (landed.Contains(i)) { bestAt = i; break; }
            }
            var kind = bestRank == 3 ? SpecialKind.Rainbow : bestRank == 2 ? SpecialKind.Bomb : bestRank == 1 ? (bestVert && _session.State.DmmRules ? SpecialKind.RocketColumn : SpecialKind.RocketRow) : SpecialKind.None;
            return (ghost, match, kind, bestAt);
        }

        /// <summary>Testler: önizlemenin kırılacak gördüğü hücre sayısı (önizleme yoksa 0).</summary>
        public int DropPreviewMatchCount()
        {
            if (!DropInstantOn) return 0;
            var piece = new List<Loose>();
            foreach (var o in _loose) if (o.Piece) piece.Add(o);
            return piece.Count == 0 ? 0 : DropPreviewCompute(piece).match.Count;
        }

        /// <summary>Testler ve yakalama: oyuncu gibi bloğu dört dönüş ve bütün sütunlarda dener, önizlemenin en çok kırılış gösterdiği
        /// yerde bırakır; o kırılış sayısını döndürür.</summary>
        public int DropAimForTest()
        {
            int best = -1, bestRot = 0, bestCol = 0;
            for (int rot = 0; rot < 4; rot++)
            {
                while (DropSteer(-1)) { }
                for (int col = 0; ; col++)
                {
                    int m = DropPreviewMatchCount();
                    if (m > best) { best = m; bestRot = rot; bestCol = col; }
                    if (!DropSteer(1)) break;
                }
                DropRotate();
            }
            for (int r = 0; r < bestRot; r++) DropRotate();
            while (DropSteer(-1)) { }
            for (int c = 0; c < bestCol; c++) DropSteer(1);
            DropShow();
            return Mathf.Max(0, best);
        }

        /// <summary>Yakalama: önizlemeyi hemen kurar (oynatma dışında DropTick çalışmaz).</summary>
        public void DropPreviewForTest()
        {
            _pvKey = null;
            DropPreviewTick(0.3f);
        }
    }
}
