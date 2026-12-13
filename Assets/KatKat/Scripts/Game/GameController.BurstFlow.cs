using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-13 "Burst Flow" (kullanıcı: "chatgpt planına göre ilerleyelim"; özet Logs/oyun_yazarligi/chatgpt_tutma_stratejisi_ozet.md).
    /// <list type="bullet">
    /// <item>Yerleşim ustalığı (dizme): her blok, kurduğu yeni kırılabilir grup için puan alır (3'lü 1, 4'lü/kare 2, 5'li 3, 6+ 4; görev
    /// rengi +1, kasa/buz komşusu +1, aynı blokla iki grup +1; blok başına en çok 6; büyütülen grupta yalnız fark). Eşikler 10 / 20 / 30:
    /// tepsi roketi, takviye bloğu, tepsi roketi (ilk 10 bölümde 5 / 10 / 16).</item>
    /// <item>Sıradaki 2 blok üst panelde görünür.</item>
    /// <item>Takviye dalgaları (kırma): oynanabilir taş başlangıçtakinin %60'ının, sonra %35'inin altına inince 2'şer blok; oyuncu
    /// yönlendirir; dalgalar arasında en az 3 kırma hamlesi; bloklar bölüm numarasından üretilir (her oynayışta aynı).</item>
    /// <item>Tıkanınca sıra: tepsi/tahta özel taşı → erken dalga → kazanılmış takviye → bölümde bir kurtarma bloğu (dikey 3 aynı renk,
    /// nereye inerse insin bir kırılış kurar). Hiçbiri hamle harcamaz, satılmaz.</item>
    /// </list>
    /// Akış (su, kum, lav, kar, çakıl) ve kafes bölümlerinde dalga/takviye/kurtarma yok (ayrıca denenecek); ustalığın takviye ödülü orada
    /// roket olur.
    /// </summary>
    public sealed partial class GameController
    {
        public static bool BurstFlowOn = true;
        public static readonly int[] BurstSteps = { 10, 20, 30 };
        public static readonly int[] BurstStepsEarly = { 5, 10, 16 };
        public const float BurstWave1 = 0.60f, BurstWave2 = 0.35f;
        public const int BurstWaves = 2, BurstWaveBlocks = 2, BurstWaveGapMoves = 3, BurstPlaceCap = 6;
        public const float BurstSpawnWait = 0.35f;

        private int _burstPts, _burstStep, _burstRocketsOwed, _burstReinforce, _burstWave, _burstWaveMoves, _burstBase;
        private bool _burstRescueUsed;
        private float _burstWaitT;
        private System.Random _burstRng;
        private DropBlocks.Piece _dropAfter;
        private readonly List<DropBlocks.Piece> _burstQueue = new List<DropBlocks.Piece>();
        private readonly List<DropBlocks.Piece> _burstWavePieces = new List<DropBlocks.Piece>();
        private readonly List<int> _burstNew = new List<int>();
        private readonly Dictionary<int, int> _burstCredit = new Dictionary<int, int>();

        public int BurstPoints => _burstPts;
        public int BurstReinforce => _burstReinforce;
        public int BurstWave => _burstWave;
        public bool BurstRescueUsed => _burstRescueUsed;
        public int BurstQueued => _burstQueue.Count;

        private bool BurstOn => BurstFlowOn && Drop3DActive && _session != null && DropSwapPlay;
        /// <summary>Kırmada dalga, takviye ve kurtarma: akış ve kafes bölümlerinde yok.</summary>
        private bool BurstWavesOn => BurstOn && _water == null && !CageOn;
        /// <summary>Bölümün dalga sayısı (dosyada dropWaves; yoksa 2).</summary>
        private int BurstWaveCount => !BurstWavesOn ? 0 : _level != null && _level.DropWaves >= 0 ? Mathf.Min(_level.DropWaves, BurstWaves) : BurstWaves;
        private int _dropFixed;

        /// <summary>Elle tasarlanan bölümde sıradaki sabit blok (dosyada dropBlocks); bitince null.</summary>
        private DropBlocks.Piece BurstFixedPiece()
        {
            var list = _level?.DropBlocks;
            if (list == null || _dropFixed >= list.Length) return null;
            var p = ParseBlock(list[_dropFixed++]);
            return p;
        }

        /// <summary>"00/.0": satırlar "/" ile, rakam renk, "." boş.</summary>
        public static DropBlocks.Piece ParseBlock(string s)
        {
            var rows = (s ?? "").Split('/');
            var cells = new List<(int y, int x, LayerColor c)>();
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    char ch = rows[y][x];
                    if (ch >= '0' && ch <= '5') cells.Add((y, x, (LayerColor)(ch - '0')));
                }
            if (cells.Count == 0) return null;
            var p = new DropBlocks.Piece { Cells = new int[cells.Count, 2], Column = -1 };
            p.Colors[0] = new LayerColor[cells.Count];
            for (int i = 0; i < cells.Count; i++) { p.Cells[i, 0] = cells[i].y; p.Cells[i, 1] = cells[i].x; p.Colors[0][i] = cells[i].c; }
            return p;
        }

        /// <summary>Öğretici ipucu: dizme başında "place", kırma başında "break".</summary>
        private void BurstTip(string phase)
        {
            if (_level == null || string.IsNullOrEmpty(_level.DropTip)) return;
            string key = "tip." + _level.DropTip + "." + phase;
            if (Loc.Has(key)) _hud.ShowToast(Loc.T(key), 4.5f);
        }

        private int[] BurstStepsNow => _dropLv <= 10 ? BurstStepsEarly : BurstSteps;
        public int BurstMax => BurstStepsNow[BurstStepsNow.Length - 1];

        /// <summary>DropBegin sonunda (palet hazır).</summary>
        private void BurstBegin()
        {
            _burstPts = _burstStep = _burstRocketsOwed = _burstReinforce = _burstWave = _burstWaveMoves = _burstBase = 0;
            _burstRescueUsed = false;
            _burstWaitT = 0f;
            _burstQueue.Clear();
            _burstNew.Clear();
            _burstCredit.Clear();
            _burstWavePieces.Clear();
            _burstRng = new System.Random(_dropLv * 7919 + 101);
            for (int i = 0; i < BurstWaveCount * BurstWaveBlocks; i++) _burstWavePieces.Add(BurstMake());
            _hud.SetSatinMastery(0, BurstStepsNow, BurstOn, BurstWavesOn);
            _hud.SetSatinReinforce(0, false);
            _hud.SetSatinWaves(0, BurstWaveCount);
            BurstShowNext();
        }

        /// <summary>Takviye bloğu: 2–3 taşlık küçük şekil, bölüm palinden (bölüm numarası tohumlu).</summary>
        private DropBlocks.Piece BurstMake()
        {
            DropBlocks.Piece p = null;
            for (int i = 0; i < 12; i++)
            {
                p = DropBlocks.Make(_burstRng, _dropPalette, _dropSame, true);
                if (p.Count <= 3) break;
            }
            return p;
        }

        private void BurstShowNext()
        {
            bool show = BurstOn && !_session.State.DropFilled;
            _hud.SetSatinNext(show ? _dropNext : null, show ? _dropAfter : null);
        }

        // ---- Yerleşim ustalığı ---------------------------------------------------------------------------------------

        /// <summary>Dizmede bloğun bir taşı oturdu.</summary>
        private void BurstLanded(int x, int y)
        {
            if (!BurstOn || _session.State.DropFilled) return;
            _burstNew.Add(_session.State.Board.Index(x, y));
        }

        public static int BurstGroupScore(int n) => n >= 6 ? 4 : n == 5 ? 3 : n == 4 ? 2 : n >= 3 ? 1 : 0;

        /// <summary>Blok bütünüyle oturdu: yeni/büyüyen gruplar puanlanır.</summary>
        private void BurstPlaced()
        {
            if (!BurstOn || _burstNew.Count == 0) { _burstNew.Clear(); return; }
            var s = _session.State;
            var b = s.Board;
            int gain = 0, made = 0, at = -1;
            foreach (var g in LineMatch.Groups(b))
            {
                int hit = -1;
                foreach (int i in g) if (_burstNew.Contains(i)) { hit = i; break; }
                if (hit < 0) continue;
                int score = BurstGroupScore(g.Count);
                int prev = 0;
                foreach (int i in g) if (_burstCredit.TryGetValue(i, out int v)) prev = Mathf.Max(prev, v);
                int add = score - prev;
                if (add <= 0) continue;
                made++;
                if (prev == 0)
                {
                    var c = b[g[0]].Layers.Count > 0 ? b[g[0]].Layers[b[g[0]].Layers.Count - 1] : default;
                    foreach (var goal in s.Goals)
                        if (goal.Type == GoalType.CollectColor && goal.Color == c && !goal.IsComplete) { add++; break; }
                    if (BurstNearObstacle(b, g)) add++;
                }
                gain += add;
                if (at < 0) at = hit;
                foreach (int i in g) _burstCredit[i] = Mathf.Max(score, _burstCredit.TryGetValue(i, out int v) ? v : 0);
            }
            if (made >= 2) gain++;
            _burstNew.Clear();
            gain = Mathf.Min(gain, BurstPlaceCap);
            if (gain > 0) BurstAdd(gain, at >= 0 ? new Coord(b.X(at), b.Y(at)) : (Coord?)null);
        }

        private static bool BurstNearObstacle(BoardState b, List<int> g)
        {
            foreach (int i in g)
            {
                int x = b.X(i), y = b.Y(i);
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 2 ? -1 : 0), ny = y + (d == 1 ? 1 : d == 3 ? -1 : 0);
                    if (!b.InBounds(nx, ny) || !b[nx, ny].Active) continue;
                    if (b[nx, ny].Crate > 0 || b[nx, ny].IceHitsRemaining > 0) return true;
                }
            }
            return false;
        }

        private void BurstAdd(int n, Coord? at)
        {
            _burstPts += n;
            var steps = BurstStepsNow;
            _hud.SatinMasteryGain(n, _burstPts);
            if (!_sound.PlayV18("crystal")) _sound.Play(Sfx.Coin, 0, 0.55f);
            Haptics.Light();
            while (_burstStep < steps.Length && _burstPts >= steps[_burstStep])
            {
                BurstReward(_burstStep, at);
                _burstStep++;
            }
        }

        /// <summary>Eşik ödülü: 0 ve 2 tepsi roketi, 1 takviye bloğu (dalgasız bölümde roket).</summary>
        private void BurstReward(int step, Coord? at)
        {
            _hud.SatinMasteryReward(step);
            if (step == 1 && BurstWavesOn)
            {
                _burstReinforce++;
                _hud.SetSatinReinforce(_burstReinforce, true);
                _hud.ShowToast(Loc.T("burst.reinforce.got"), 2.2f);
                _sound.Play(Sfx.Star);
                return;
            }
            if (!DropGrantTrayRocket(at)) _burstRocketsOwed++;
            _hud.ShowToast(Loc.T("burst.rocket.got"), 2f);
        }

        // ---- Kırma: dalgalar, takviye, kurtarma -------------------------------------------------------------------------

        private static int BurstPlayable(BoardState b)
        {
            int n = 0;
            for (int i = 0; i < b.Count; i++)
            {
                var c = b[i];
                if (c.Active && c.Layers.Count > 0 && c.Crate <= 0) n += c.Layers.Count;
            }
            return n;
        }

        /// <summary>DropTick'te kendiliğinden kırılıştan sonra, yargıdan önce. true: yargı beklesin.</summary>
        private bool BurstTick(float dt)
        {
            if (!BurstOn) return false;
            var s = _session.State;
            if (!s.DropFilled || s.DropTotal <= 0 || !_dropSettled || _loose.Count > 0) return false;
            if (_burstRocketsOwed > 0 && s.Tray.Count < s.TrayLimit && DropGrantTrayRocket(null)) _burstRocketsOwed--;
            if (!BurstWavesOn) return false;
            if (_burstBase <= 0) _burstBase = Mathf.Max(1, BurstPlayable(s.Board));
            if (_burstQueue.Count > 0)
            {
                bool busy = _crateStrikes > 0 || _iceFlying > 0 || _specialMoving || _bombPending
                    || (Board3DBridge.IsOn && (Board3DBridge.Instance.Renderer.SwapAnimating || Board3DBridge.Instance.Renderer.CrateBusy));
                if (busy) { _burstWaitT = 0f; return true; }
                _burstWaitT += dt;
                if (_burstWaitT < BurstSpawnWait) return true;
                _burstWaitT = 0f;
                var p = _burstQueue[0];
                _burstQueue.RemoveAt(0);
                if (!BurstSpawn(p)) _burstQueue.Clear();
                return true;
            }
            if (_burstWave < BurstWaveCount && s.MovesLeft > 0 && !DropRefillGoalsDone())
            {
                float thr = _burstWave == 0 ? BurstWave1 : BurstWave2;
                bool gap = _burstWave == 0 || _burstWaveMoves - s.MovesLeft >= BurstWaveGapMoves;
                if (gap && BurstPlayable(s.Board) < thr * _burstBase) { BurstStartWave(); return true; }
            }
            return false;
        }

        private void BurstStartWave()
        {
            int w = _burstWave++;
            _burstWaveMoves = _session.State.MovesLeft;
            for (int i = 0; i < BurstWaveBlocks; i++)
            {
                int k = w * BurstWaveBlocks + i;
                _burstQueue.Add(k < _burstWavePieces.Count ? _burstWavePieces[k] : BurstMake());
            }
            _hud.SetSatinWaves(_burstWave, BurstWaveCount);
            _hud.SatinWaveStrip();
            _sound.Play(Sfx.Star);
            Haptics.Medium();
            _burstWaitT = -0.3f; // şerit okunsun
        }

        /// <summary>Tıkanma (kaydırma yok, tepsi boş, hamle var): erken dalga → kazanılmış takviye → kurtarma bloğu. true: blok geliyor.</summary>
        private bool BurstRescue()
        {
            if (!BurstWavesOn || _burstQueue.Count > 0 || DropRefillGoalsDone()) return _burstQueue.Count > 0;
            if (_burstWave < BurstWaveCount) { BurstStartWave(); return true; }
            if (_burstReinforce > 0) { BurstUseReinforce(); return true; }
            if (_burstRescueUsed || _level != null && _level.DropNoRescue) return false;
            _burstRescueUsed = true;
            _burstQueue.Add(BurstRescuePiece());
            _hud.ShowToast(Loc.T("burst.rescue"), 2.4f);
            _hud.SatinWaveStrip(Loc.T("burst.rescue.strip"));
            _sound.Play(Sfx.Star);
            return true;
        }

        /// <summary>Kurtarma bloğu: dikey 3 taş, eksik görevin renginde (yoksa paletin ilki); nereye inerse insin dikey sıra kurar.</summary>
        private DropBlocks.Piece BurstRescuePiece()
        {
            LayerColor c = _dropPalette.Count > 0 ? _dropPalette[0] : default;
            foreach (var g in _session.State.Goals)
                if (g.Type == GoalType.CollectColor && !g.IsComplete) { c = g.Color; break; }
            var p = new DropBlocks.Piece { Cells = new[,] { { 0, 0 }, { 1, 0 }, { 2, 0 } }, Column = -1 };
            p.Colors[0] = new[] { c, c, c };
            return p;
        }

        private void BurstUseReinforce()
        {
            _burstReinforce--;
            _hud.SetSatinReinforce(_burstReinforce, false);
            _burstQueue.Add(BurstMake());
            _hud.SatinWaveStrip();
            _burstWaitT = -0.3f;
        }

        /// <summary>Alt paneldeki takviye yuvası.</summary>
        private void OnReinforcePressed()
        {
            if (_session == null || !Drop3DActive) return;
            var s = _session.State;
            if (_burstReinforce <= 0) { _hud.ShowToast(Loc.T("burst.reinforce.how"), 2.4f); return; }
            if (!s.DropFilled) { _hud.ShowToast(Loc.T("burst.reinforce.later"), 2.2f); return; }
            if (s.Status != GameStatus.Idle || CurrentPhase != Phase.Idle || _pieceLeft > 0 || _burstQueue.Count > 0) return;
            _sound.Play(Sfx.Tap);
            BurstUseReinforce();
        }

        public void PressReinforceForTest() => OnReinforcePressed();

        /// <summary>Kapsülden blok indirir (dizmedeki gibi yavaş; oyuncu yönlendirir). Yer yoksa yatay biçimini dener.</summary>
        private bool BurstSpawn(DropBlocks.Piece p)
        {
            var s = _session.State;
            var b = s.Board;
            if (!DropBlocks.PlaceCentered(b, p, DropTopRow) && !DropRefillColumn(b, p))
            {
                // Dikey kurtarma bloğu sığmazsa yatay sıra.
                if (p.Count != 3 || p.Dx(2) != 0) return false;
                p.Cells = new[,] { { 0, 0 }, { 0, 1 }, { 0, 2 } };
                if (!DropBlocks.PlaceCentered(b, p, DropTopRow) && !DropRefillColumn(b, p)) return false;
            }
            float v = 1f / DropInterval;
            int n = 0;
            for (int k = 0; k < DropBlocks.Layers; k++)
                for (int i = 0; i < p.Count; i++)
                {
                    _loose.Add(new Loose { X = p.Column + p.Dx(i), Y = DropTopRow + p.Dy(i), K = k, L = k, V = v, C = p.Colors[k][i], Piece = true, Refill = true });
                    n++;
                }
            _pieceLeft = n;
            _dropFast = false;
            s.DropTotal += n;
            return true;
        }
    }
}
