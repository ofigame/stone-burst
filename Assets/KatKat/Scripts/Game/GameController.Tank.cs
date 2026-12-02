using System.Collections.Generic;
using KatKat.Core;
using KatKat.UI;
using KatKat.View;
using KatKat.View.Fluid;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Tank boşaltma PROTOTİPİ — yalnız bölüm verisinde "tank" olan bölümde (Resources/Lab/tank_test; StoneBurst.exe -tanktest);
    /// diğer bölümler etkilenmez (kullanıcı 2026-12-01: "bu istediğimi sadece teste uygula. oyunun geneline değil").
    /// Kurallar (kullanıcı, 2026-12-01, sırayla): tank tepsi bandı ile tahta arasında, önü açık; gideri tahtanın üst satırındaki bir
    /// hücreye çerçevesiz bağlı; tahtanın altı çerçevesiz ama payı var; tüm katlar soyulunca yol açılır; taşlar boşalan hücreye düşer,
    /// su yerleşmelerini bekler; oyuncu boşta kalırsa yol köşelerden kapanır; tankın doluluğu görünenden çok; tank boşalınca kazanılır.
    /// Su ("Premium Realistic Water Physics" belgesi): alt-ızgara kütle korunumlu hücresel akışkan (KatKat.Core.Fluid.FluidSimulation,
    /// <see cref="FluidWorld"/>), sınırı taş yüzü (bitişik taşlar arası kapalı), kesintisiz yüzey (<see cref="FluidRenderer"/>),
    /// sıçrama (<see cref="FluidSplashFX"/>), hata ayıklama (<see cref="FluidDebugView"/>, F3). Tank suyu tek kütle (KatKatTankWater).
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Tahta üstünde tank için ayrılan yer (tuval birimi).</summary>
        public const float TankReserveRef = 300f;
        private const float TankIdleBeforeClose = 6f, TankCloseEvery = 1.6f;
        /// <summary>Taş yüzünün hücre kenarından içeri payı (hücre oranı).</summary>
        private const float StoneInset = 0.07f;
        /// <summary>Kalite profili (Low/Medium/High); komut satırı "Low" / "High".</summary>
        public static string FluidQuality = "Medium";

        private bool _tank;
        private float _tankIdle, _tankCloseClock, _tankDrainShown = -1f;
        private bool[] _tankSolidOpen;
        private int _obstacleKey;
        private FluidWorld _fluid;
        private FluidRenderer _fluidRenderer;
        private readonly FluidSplashFX _splash = new FluidSplashFX();
        private FluidDebugView _fluidDebug;
        private Transform _tankRoot;
        private readonly List<SpriteRenderer> _tankPool = new List<SpriteRenderer>();
        private int _tankPoolUsed;
        private static Sprite _white;
        private Mesh _quadMesh;
        private Material _tankWaterMat;
        private MeshRenderer _tankWater;

        public bool TankLevel => _tank;
        public FluidWorld FluidWorldForTest => _fluid;
        public string FluidDebugText => _fluidDebug != null ? _fluidDebug.Text() : "";

        private struct TankGeo
        {
            public bool HasBar; public Rect Bar; public float Cw, Ch, Pad, SlabBottom, BoardL, BoardR, BoardTop, BoardBottom, FloorTop, TankTop, HoleL, HoleR, ScreenL, ScreenR, ScreenB, Z;
        }

        /// <summary>Begin'den, tahta kurulmadan önce: tank bölümünde üstte yer, tahtanın gider sütunu ve altı çerçevesiz.</summary>
        private void TankPrepare()
        {
            _tank = _level != null && _level.TankX >= 0;
            _hud.ExtraTopReserve = _tank ? TankReserveRef : 0f;
            _board.OpenTopColumn = _tank ? _level.TankX : -1;
            _board.OpenBottom = _tank;
        }

        /// <summary>Begin'den, tahta kurulduktan sonra (ve yeniden başlatmada).</summary>
        private void TankBegin()
        {
            if (!_tank) { if (_tankRoot != null) _tankRoot.gameObject.SetActive(false); return; }
            if (_tankRoot == null) { _tankRoot = new GameObject("Tank").transform; _tankRoot.SetParent(transform, false); } // denetleyiciyle birlikte silinir
            _tankRoot.gameObject.SetActive(true);
            foreach (var a in System.Environment.GetCommandLineArgs()) if (a == "Low" || a == "High") FluidQuality = a;
            var profile = FluidSimulationProfile.Load(FluidQuality);
            var g = Geo();
            int res = Mathf.Clamp(profile.Resolution, 4, 32);
            float sx = g.Cw / res, sy = g.Ch / res;
            var rect = FluidWorld.Align(Rect.MinMaxRect(g.ScreenL, g.ScreenB - 2f * sy, g.ScreenR, g.FloorTop), g.BoardL, g.BoardTop, sx, sy);
            _fluid = FluidWorld.Create(profile, rect, g.Cw, g.Ch, (double)_level.TankAmount * profile.TankUnitsPerAmount);
            _fluid.SetSource(g.HoleL, g.HoleR, 0);
            _tankSolidOpen = null;
            _obstacleKey = 0;
            TankSyncSolids(true);
            TankObstacles(g, true);
            _splash.Clear();
            if (_fluidRenderer == null) _fluidRenderer = new FluidRenderer(_tankRoot, 60);
            if (_fluidDebug == null)
            {
                _fluidDebug = _tankRoot.gameObject.AddComponent<FluidDebugView>();
                _fluidDebug.World = () => _fluid;
                _fluidDebug.Renderer = () => _fluidRenderer;
                foreach (var a in System.Environment.GetCommandLineArgs()) if (a == "-tankdebug") _fluidDebug.Show = true;
            }
            _tankIdle = _tankCloseClock = 0f;
            _tankDrainShown = -1f;
            TankGoal(0);
        }

        /// <summary>Bu hamlede taşın düştüğü (ayrıldığı ya da vardığı) hücreler: tahta durulana kadar su için eski hâlinde kalır.</summary>
        private readonly HashSet<int> _tankFallCells = new HashSet<int>();

        private void TankOnAccepted(MoveResult r)
        {
            _tankIdle = 0f; _tankCloseClock = 0f;
            if (!_tank || r == null) return;
            var b = _session.State.Board;
            foreach (var f in r.Falls) { _tankFallCells.Add(f.From.Y * b.Width + f.From.X); _tankFallCells.Add(f.To.Y * b.Width + f.To.X); }
        }

        /// <summary>Hücre su için açık mı (tahta durulduğundaki hâl; düşen taşlar yerleşmeden yeni boşluk açılmaz).</summary>
        private bool TankOpen(int x, int y)
        {
            var b = _session.State.Board;
            if (!b.InBounds(x, y) || _tankSolidOpen == null) return false;
            return _tankSolidOpen[y * b.Width + x];
        }

        private bool TankOpenLive(int x, int y)
        {
            var b = _session.State.Board;
            if (!b.InBounds(x, y)) return false;
            var c = b[x, y];
            return c.Active && c.Layers.Count == 0 && !c.HasSpecial;
        }

        /// <summary>
        /// Hücre açıklığını canlı durumdan alır; değiştiyse true. 2026-12-01 (kullanıcı: "Suyun hemen altındaki taş temizlendiğinde anında
        /// suyun dolması gerekli"): taş düşmesine karışmayan hücre hemen güncellenir (soyulan taşın yerine su anında akar); bu hamlede
        /// taşın düştüğü hücreler ("önce aşağıya konumlanan taşları beklemeli") tahta durulana kadar eski hâlinde kalır.
        /// </summary>
        private bool TankSyncSolids(bool force)
        {
            var b = _session.State.Board;
            bool settled = force || (CurrentPhase == Phase.Idle && !_board.IsPlaying);
            if (settled) _tankFallCells.Clear();
            if (_tankSolidOpen == null || _tankSolidOpen.Length != b.Count) { _tankSolidOpen = new bool[b.Count]; settled = true; }
            bool changed = false;
            for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++)
            {
                if (!settled && _tankFallCells.Contains(y * b.Width + x)) continue;
                bool o = TankOpenLive(x, y);
                if (_tankSolidOpen[y * b.Width + x] != o) { _tankSolidOpen[y * b.Width + x] = o; changed = true; }
            }
            return changed;
        }

        private TankGeo Geo()
        {
            var bt = _board.transform;
            var g = new TankGeo();
            g.Cw = Mathf.Abs(bt.lossyScale.x) * _board.ColPitch;
            g.Ch = Mathf.Abs(bt.lossyScale.y) * _board.RowPitch;
            var b = _session.State.Board;
            Vector3 c00 = bt.TransformPoint(_board.CellCenter(0, 0)), cwh = bt.TransformPoint(_board.CellCenter(b.Width - 1, b.Height - 1));
            g.BoardL = c00.x - g.Cw * 0.5f; g.BoardR = cwh.x + g.Cw * 0.5f;
            g.BoardTop = c00.y + g.Ch * 0.5f; g.BoardBottom = cwh.y - g.Ch * 0.5f;
            g.Pad = _board.FloorPadWorld * Mathf.Abs(bt.lossyScale.y);
            g.SlabBottom = g.BoardTop + g.Pad;
            g.FloorTop = g.SlabBottom + g.Ch * 0.22f;
            var area = _hud.BoardWorldRect(_cam);
            g.TankTop = Mathf.Max(g.FloorTop + g.Ch, area.yMax + TankReserveRef * HudView.WorldPerRef - g.Ch * 0.1f);
            var d = bt.TransformPoint(_board.CellCenter(_level.TankX, 0));
            float ins = g.Cw * StoneInset;
            g.HoleL = d.x - g.Cw * 0.5f + ins; g.HoleR = d.x + g.Cw * 0.5f - ins;
            float camH = _cam.orthographicSize, camW = camH * _cam.aspect;
            g.ScreenL = _cam.transform.position.x - camW; g.ScreenR = _cam.transform.position.x + camW;
            g.ScreenB = _cam.transform.position.y - camH;
            g.HasBar = _hud.BoosterBarWorld(_cam, out g.Bar);
            g.Z = bt.position.z;
            return g;
        }

        /// <summary>Taşlı hücrenin katı dikdörtgeni: yalnız boş komşuya bakan kenarlar taş yüzüne çekilir (bitişik taşlar arası kapalı).</summary>
        private Rect StoneRect(TankGeo g, int x, int y)
        {
            float ins = g.Cw * StoneInset, insY = g.Ch * StoneInset;
            float x0 = g.BoardL + x * g.Cw, x1 = x0 + g.Cw, y1 = g.BoardTop - y * g.Ch, y0 = y1 - g.Ch;
            if (TankOpen(x - 1, y)) x0 += ins;
            if (TankOpen(x + 1, y)) x1 -= ins;
            if (TankOpen(x, y - 1) || (y == 0 && x == _level.TankX)) y1 -= insY;
            if (TankOpen(x, y + 1) || y == _session.State.Board.Height - 1) y0 += insY;
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        /// <summary>
        /// Engel haritası (alt hücre): tankın altında yalnız gider deliği açık; tahta içinde taş yüzleri; tahtanın yanları kapalı; altta
        /// açık hava, görünen güçlendirici plakası ve ekran kenarları kapalı; en alt satır tahliye.
        /// </summary>
        private void TankObstacles(TankGeo g, bool force)
        {
            var b = _session.State.Board;
            int key = 17;
            for (int i = 0; i < _tankSolidOpen.Length; i++) key = key * 31 + (_tankSolidOpen[i] ? 1 : 0);
            key = key * 31 + (g.HasBar ? Mathf.RoundToInt(g.Bar.yMax * 100f) : 0);
            if (!force && key == _obstacleKey) return;
            _obstacleKey = key;
            var stones = new Rect[b.Count];
            for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++) stones[y * b.Width + x] = TankOpen(x, y) ? default : StoneRect(g, x, y);
            float edge = _fluid.Sx;
            _fluid.BuildObstacles(p =>
            {
                if (p.y > g.BoardTop) return !(p.x > g.HoleL && p.x < g.HoleR);
                if (p.y >= g.BoardBottom)
                {
                    if (p.x < g.BoardL || p.x > g.BoardR) return true;
                    int cx = Mathf.Clamp(Mathf.FloorToInt((p.x - g.BoardL) / g.Cw), 0, b.Width - 1), cy = Mathf.Clamp(Mathf.FloorToInt((g.BoardTop - p.y) / g.Ch), 0, b.Height - 1);
                    return !TankOpen(cx, cy) && InStone(g, stones[cy * b.Width + cx], cx, cy, p);
                }
                if (g.HasBar && p.x >= g.Bar.xMin && p.x <= g.Bar.xMax && p.y <= g.Bar.yMax) return true;
                return p.x < g.ScreenL + edge || p.x > g.ScreenR - edge;
            });
        }

        /// <summary>
        /// Taş katısı: dikdörtgen, iki yüzü de boşluğa bakan köşeler taşın görselindeki gibi yuvarlak (su köşenin etrafından dolanır;
        /// yan yana taşların arası kapalı kalır).
        /// </summary>
        private bool InStone(TankGeo g, Rect r, int cx, int cy, Vector2 p)
        {
            if (!r.Contains(p)) return false;
            float rad = g.Cw * 0.2f;
            int h = _session.State.Board.Height;
            bool oL = TankOpen(cx - 1, cy), oR = TankOpen(cx + 1, cy);
            bool oU = TankOpen(cx, cy - 1) || (cy == 0 && cx == _level.TankX), oD = TankOpen(cx, cy + 1) || cy == h - 1;
            if (oL && oU && p.x < r.xMin + rad && p.y > r.yMax - rad) return (p - new Vector2(r.xMin + rad, r.yMax - rad)).sqrMagnitude <= rad * rad;
            if (oR && oU && p.x > r.xMax - rad && p.y > r.yMax - rad) return (p - new Vector2(r.xMax - rad, r.yMax - rad)).sqrMagnitude <= rad * rad;
            if (oL && oD && p.x < r.xMin + rad && p.y < r.yMin + rad) return (p - new Vector2(r.xMin + rad, r.yMin + rad)).sqrMagnitude <= rad * rad;
            if (oR && oD && p.x > r.xMax - rad && p.y < r.yMin + rad) return (p - new Vector2(r.xMax - rad, r.yMin + rad)).sqrMagnitude <= rad * rad;
            return true;
        }

        private void TankTick(float dt)
        {
            if (!_tank || _session == null || _fluid == null) return;
            var s = _session.State;
            bool playing = s.Status == GameStatus.Idle && !_hud.PanelOpen && !_menu.IsOpen && CurrentPhase != Phase.Ended;
            if (playing)
            {
                TankStepFrame(dt);
                TankCloseTick(dt);
            }
            TankDraw();
        }

        private void LateUpdate()
        {
            if (_tank && _fluid != null && _fluidRenderer != null) _fluidRenderer.Render(_fluid, _cam, _splash, _level.TankKind, _board.transform.position.z - 0.5f, TankBody());
        }

        /// <summary>Tank suyu: akan suyla aynı yüzeyle çizilir (tek malzeme; delikte dikiş yok).</summary>
        private FluidTankBody TankBody()
        {
            var g = Geo();
            return new FluidTankBody
            {
                Left = g.ScreenL - g.Cw, Right = g.ScreenR + g.Cw, Bottom = g.FloorTop - _fluid.Sy * 0.5f, Surface = TankSurfaceY(g),
                HoleX = (g.HoleL + g.HoleR) * 0.5f, HoleW = g.HoleR - g.HoleL,
                Flow = Mathf.Clamp01(_fluid.SourceRateNow / Mathf.Max(1f, _fluid.Profile.SourceFlowRate)), Amp = _level.TankKind == "water" ? g.Ch * 0.07f : 0f, // taneli yığın dalgalanmaz
            };
        }

        /// <summary>Görünen tank seviyesi (dünya y): tank kütlesiyle tekdüze, yavaş iner (doluluk görünenden çok).</summary>
        private float TankSurfaceY(TankGeo g)
        {
            double frac = _fluid.TankInitial > 0 ? _fluid.TankMass / _fluid.TankInitial : 0;
            if (frac <= 1e-5) return g.FloorTop - g.Ch;
            return g.FloorTop + (g.TankTop - g.FloorTop) * (0.12f + 0.68f * (float)frac);
        }

        private void TankStepFrame(float dt)
        {
            TankSyncSolids(false);
            var g = Geo();
            TankObstacles(g, false);
            _fluid.Pressure = Mathf.Clamp01((TankSurfaceY(g) - g.FloorTop) / Mathf.Max(1e-4f, g.TankTop - g.FloorTop));
            _fluid.Tick(dt, true);
            _splash.Update(_fluid, dt, _fluid.Profile.SplashIntensity);
            TankGoal(Mathf.FloorToInt((float)(1.0 - _fluid.TankMass / System.Math.Max(1e-6, _fluid.TankInitial)) * 100f));
            if (_fluid.TankMass <= 0.5) TankWin();
        }

        private void TankGoal(int pct)
        {
            pct = Mathf.Clamp(pct, 0, 100);
            if (Mathf.Approximately(_tankDrainShown, pct)) return;
            _tankDrainShown = pct;
            foreach (var gl in _session.State.Goals) if (gl.Type == GoalType.DrainTank) gl.Progress = pct * gl.Amount / 100;
            _hud.SetGoalsImmediate(_session.State.Goals);
        }

        private void TankWin()
        {
            var s = _session.State;
            if (s.Status != GameStatus.Idle || CurrentPhase != Phase.Idle) return;
            foreach (var gl in s.Goals) if (gl.Type == GoalType.DrainTank) gl.Progress = gl.Amount;
            _hud.SetGoalsImmediate(s.Goals);
            s.Status = RulesEngine.Evaluate(s);
            if (s.Status != GameStatus.Won) return;
            _session.MarkVictoryRecorded();
            SetPhase(Phase.Ended);
            _celebrationScore = s.Score;
            StartCelebration();
        }

        /// <summary>Oyuncu boşta kalınca açık yol köşelerden kapanır: altı dolu (ya da en alt satır), en çok kapalı komşulu boş hücreye taş gelir.</summary>
        private void TankCloseTick(float dt)
        {
            if (CurrentPhase != Phase.Idle) return;
            _tankIdle += dt;
            if (_tankIdle < TankIdleBeforeClose) return;
            _tankCloseClock += dt;
            if (_tankCloseClock < TankCloseEvery) return;
            _tankCloseClock = 0f;
            var b = _session.State.Board;
            int best = -1, bestScore = 1;
            for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++)
            {
                if (!TankOpenLive(x, y)) continue;
                bool supported = y == b.Height - 1 || !TankOpenLive(x, y + 1);
                if (!supported) continue;
                int blocked = 0;
                if (!TankOpenLive(x - 1, y)) blocked++;
                if (!TankOpenLive(x + 1, y)) blocked++;
                if (!TankOpenLive(x, y + 1)) blocked++;
                int score = blocked * 10 + Random.Range(0, 9);
                if (blocked >= 2 && score > bestScore) { bestScore = score; best = y * b.Width + x; }
            }
            if (best < 0) return;
            int cx = best % b.Width, cy = best / b.Width;
            var cols = new List<LayerColor>();
            foreach (var (nx, ny) in new[] { (cx - 1, cy), (cx + 1, cy), (cx, cy - 1), (cx, cy + 1) })
                if (b.InBounds(nx, ny) && b[nx, ny].Active && b[nx, ny].Layers.Count > 0) cols.Add(b[nx, ny].Top);
            if (cols.Count == 0) cols.Add(LayerColor.Coral);
            b[cx, cy].Layers.Add(cols[Random.Range(0, cols.Count)]);
            _session.DropUndo();
            _board.Sync(_session.State);
            TankSyncSolids(true); // yeni taş: altındaki su yanlara/yukarı itilir (kütle korunur)
            _sound.Play(Sfx.Tap, 0, 0.6f);
            Haptics.Light();
        }

        // ---- Çizim: tank (önü açık cam kutu + tek parça su) -------------------------------------------------------

        private void TankDraw()
        {
            _tankPoolUsed = 0;
            if (!_tank || _fluid == null) { TankFlush(); return; }
            var g = Geo();
            float z = g.Z - 0.4f;
            float wt = g.FloorTop - g.SlabBottom;
            Quad(g.ScreenL, g.FloorTop, g.ScreenR, g.TankTop, new Color(0.08f, 0.14f, 0.22f, 0.55f), z, 40);
            Quad(g.ScreenL, g.FloorTop, g.ScreenR, g.FloorTop + g.Ch * 0.25f, new Color(0f, 0f, 0f, 0.18f), z - 0.01f, 40);
            Quad(g.ScreenL, g.TankTop - g.Ch * 0.06f, g.ScreenR, g.TankTop, new Color(0.75f, 0.85f, 0.95f, 0.5f), z - 0.01f, 43);
            var topFace = new Color(0.78f, 0.74f, 0.68f, 1f);
            var front = new Color(0.45f, 0.41f, 0.36f, 1f);
            Quad(g.ScreenL, g.SlabBottom + wt * 0.45f, g.HoleL, g.FloorTop, topFace, z - 0.02f, 42);
            Quad(g.HoleR, g.SlabBottom + wt * 0.45f, g.ScreenR, g.FloorTop, topFace, z - 0.02f, 42);
            Quad(g.ScreenL, g.SlabBottom, g.HoleL, g.SlabBottom + wt * 0.45f, front, z - 0.02f, 42);
            Quad(g.HoleR, g.SlabBottom, g.ScreenR, g.SlabBottom + wt * 0.45f, front, z - 0.02f, 42);
            Quad(g.HoleL, g.SlabBottom, g.HoleL + g.Cw * 0.05f, g.FloorTop, new Color(0f, 0f, 0f, 0.25f), z - 0.02f, 42);
            Quad(g.HoleR - g.Cw * 0.05f, g.SlabBottom, g.HoleR, g.FloorTop, new Color(0f, 0f, 0f, 0.15f), z - 0.02f, 42);
            TankFlush();
            TankWaterBody(g);
        }

        private void TankWaterBody(TankGeo g)
        {
            if (_tankWaterMat == null)
            {
                var tw = Res.Load<Shader>("Shaders/KatKatTankWater");
                if (tw == null) return;
                _tankWaterMat = new Material(tw) { hideFlags = HideFlags.DontSave };
            }
            if (_tankWater == null)
            {
                _quadMesh = new Mesh { name = "tank_quad" };
                _quadMesh.SetVertices(new List<Vector3> { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) });
                _quadMesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                _quadMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
                var go = new GameObject("TankWater");
                go.transform.SetParent(_tankRoot, false);
                go.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
                _tankWater = go.AddComponent<MeshRenderer>();
                _tankWater.sharedMaterial = _tankWaterMat;
                _tankWater.sortingOrder = 41;
            }
            var P = _fluid.Profile;
            float kind = _level.TankKind == "gravel" ? 1f : _level.TankKind == "sand" ? 2f : 0f;
            var sh = P.WaterColor; sh.a = 1f - P.WaterTransparency;
            var dp = P.WaterDepthColor; dp.a = 0.92f;
            _tankWaterMat.SetFloat("_Kind", kind); _tankWaterMat.SetColor("_Shallow", sh); _tankWaterMat.SetColor("_Deep", dp);
            float surf = TankSurfaceY(g);
            _tankWater.gameObject.SetActive(false); // 2026-12-01: tank suyu artık ortak sıvı yüzeyinde (FluidRenderer)
            _tankWater.transform.position = new Vector3((g.ScreenL + g.ScreenR) * 0.5f, (g.FloorTop + g.TankTop) * 0.5f, g.Z - 0.45f);
            _tankWater.transform.localScale = new Vector3(g.ScreenR - g.ScreenL, g.TankTop - g.FloorTop, 1f);
            _tankWaterMat.SetFloat("_Surface", surf);
            _tankWaterMat.SetFloat("_Bottom", g.FloorTop);
            _tankWaterMat.SetFloat("_HoleX", (g.HoleL + g.HoleR) * 0.5f);
            _tankWaterMat.SetFloat("_HoleW", g.HoleR - g.HoleL);
            _tankWaterMat.SetFloat("_Flow", Mathf.Clamp01(_fluid.SourceRateNow / Mathf.Max(1f, P.SourceFlowRate)));
            _tankWaterMat.SetFloat("_Amp", g.Ch * 0.07f);
        }

        private void Quad(float x0, float y0, float x1, float y1, Color col, float z, int order)
        {
            if (x1 < x0) { var t = x0; x0 = x1; x1 = t; }
            if (y1 < y0) { var t = y0; y0 = y1; y1 = t; }
            if (x1 - x0 < 1e-4f || y1 - y0 < 1e-4f) return;
            if (_white == null)
            {
                var tex = Texture2D.whiteTexture;
                _white = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            }
            SpriteRenderer sr;
            if (_tankPoolUsed < _tankPool.Count) sr = _tankPool[_tankPoolUsed];
            else
            {
                var go = new GameObject("TankQuad");
                go.transform.SetParent(_tankRoot, false);
                sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = _white;
                _tankPool.Add(sr);
            }
            _tankPoolUsed++;
            sr.gameObject.SetActive(true);
            sr.color = col;
            sr.sortingOrder = order;
            sr.transform.position = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, z);
            sr.transform.localScale = new Vector3(x1 - x0, y1 - y0, 1f);
        }

        private void TankFlush()
        {
            for (int i = _tankPoolUsed; i < _tankPool.Count; i++) if (_tankPool[i].gameObject.activeSelf) _tankPool[i].gameObject.SetActive(false);
        }

        /// <summary>Yakalama/test: akışı girdisiz ilerletir (sabit 60 kare/sn), çizer ve yüzeyi basar.</summary>
        public void AdvanceTankForTest(float sec)
        {
            if (!_tank || _fluid == null) return;
            TankSyncSolids(true);
            for (float t = 0f; t < sec; t += 1f / 60f) TankStepFrame(1f / 60f);
            TankDraw();
            _fluidRenderer?.Render(_fluid, _cam, _splash, _level.TankKind, _board.transform.position.z - 0.5f, TankBody());
        }

        /// <summary>Yakalama: hücrenin bütün katlarını kaldırır (yol açılmış gibi).</summary>
        public void TankClearForTest(int x, int y) { _session.State.Board[x, y].Layers.Clear(); _board.Sync(_session.State); TankSyncSolids(true); }

        /// <summary>Yakalama: hücreye taş koyar (suyun itilmesi).</summary>
        public void TankFillForTest(int x, int y) { _session.State.Board[x, y].Layers.Add(LayerColor.Coral); _board.Sync(_session.State); TankSyncSolids(true); }

        /// <summary>Yakalama: hata ayıklama görünümü (0 normal, 1 engel, 2 akış).</summary>
        public void TankDebugViewForTest(int v) { if (_fluidRenderer != null) _fluidRenderer.DebugView = v; }

        // ---- Exe testi: StoneBurst.exe -tanktest ---------------------------------------------------------------

        /// <summary>Komut satırında "-tanktest" varsa açılışta Resources/Lab/tank_test.json açılır (prototip denemesi).</summary>
        private bool TryTankTestStart()
        {
            bool want = false;
            string kind = "water";
            foreach (var a in System.Environment.GetCommandLineArgs())
            {
                if (a == "-tanktest") want = true;
                if (a == "gravel" || a == "cakil") kind = "gravel";
                if (a == "sand" || a == "kum") kind = "sand";
            }
            if (!want) return false;
            StartTankTest(kind);
            return true;
        }

        /// <summary>Tank test bölümü; <paramref name="kind"/>: water, gravel (çakıl), sand (kum) — 2026-12-01: "aynı şekilde çakıl taşları ve kum test bölümlerini de yap".</summary>
        public void StartTankTest(string kind = null)
        {
            var asset = Res.Load<TextAsset>("Lab/tank_test");
            if (asset == null) { Debug.LogError("[KatKat] Lab/tank_test yok"); return; }
            var d = KatKat.Levels.LevelParser.Parse(asset.text, asset.name);
            if (!string.IsNullOrEmpty(kind)) d.TankKind = kind;
            _menu.Hide();
            _hud.HidePanel();
            _levelIndex = 0;
            _nextKind = KatKat.Meta.SessionKind.Custom;
            Begin(d, 0);
        }
    }
}
