using System;
using KatKat.Core.Fluid;
using UnityEngine;

namespace KatKat.View.Fluid
{
    /// <summary>
    /// 2026-12-01 tank prototipi: sıvı ızgarasının dünyadaki yeri (alt hücre boyu taş hücresi / çözünürlük), engel haritası
    /// (FluidObstacleMap görevi: <see cref="BuildObstacles"/>), tank kaynağı (FluidSource) ve tahliye (FluidDrain), sabit adımlı
    /// zamanlama ve kütle muhasebesi (tank + ızgara + tahliye = başlangıç). Oyun (GameController.Tank) ve WaterPhysicsTest sahnesi
    /// aynı sınıfı kullanır.
    /// </summary>
    public sealed class FluidWorld
    {
        public FluidSimulation Sim;
        public FluidSimulationProfile Profile;
        /// <summary>Izgaranın sol üst köşesi (dünya) ve alt hücre boyu.</summary>
        public float Left, Top, Sx, Sy;
        public int W => Sim.Width;
        public int H => Sim.Height;

        // ---- Kütle muhasebesi --------------------------------------------------------------------------------------
        public double TankInitial, TankMass;
        public double BoardMass => Sim.TotalMass();
        public double Drained => Sim.Drained;
        public double MassError => TankMass + BoardMass + Drained - TankInitial;

        // ---- Kaynak ------------------------------------------------------------------------------------------------
        /// <summary>Kaynak sütunları (gider deliği) ve satırı.</summary>
        public int SourceX0, SourceX1, SourceRow;
        /// <summary>Tank basıncı 0–1 (görünen derinlik oranı); debi kareköküyle artar.</summary>
        public float Pressure = 1f;
        /// <summary>Son adımlardaki gerçek çıkış debisi (kütle/sn) — tank yüzeyi çökmesi ve akış kalınlığı.</summary>
        public float SourceRateNow { get; private set; }
        public float SimMs { get; private set; }
        public int StepsLastFrame { get; private set; }

        private float _acc;
        private readonly System.Diagnostics.Stopwatch _sw = new System.Diagnostics.Stopwatch();

        public float StepTime => Profile.TimeStep * 12f / Mathf.Max(4, Profile.Resolution); // çözünürlükten bağımsız hız

        public static FluidWorld Create(FluidSimulationProfile profile, Rect worldRect, float cellW, float cellH, double tankMass)
        {
            int res = Mathf.Clamp(profile.Resolution, 4, 32);
            float sx = cellW / res, sy = cellH / res;
            int w = Mathf.Max(4, Mathf.CeilToInt(worldRect.width / sx)), h = Mathf.Max(4, Mathf.CeilToInt(worldRect.height / sy));
            var fw = new FluidWorld
            {
                Profile = profile,
                Sim = new FluidSimulation(w, h, profile.ToSettings()),
                Left = worldRect.xMin, Top = worldRect.yMax, Sx = sx, Sy = sy,
                TankInitial = tankMass, TankMass = tankMass,
            };
            return fw;
        }

        /// <summary>Izgara hizası: verilen dünya x/y'sinin bir alt hücre kenarına düşmesi için sol/üst kaydırılır.</summary>
        public static Rect Align(Rect r, float anchorX, float anchorY, float sx, float sy)
        {
            float l = anchorX - Mathf.Ceil((anchorX - r.xMin) / sx) * sx;
            float t = anchorY + Mathf.Ceil((r.yMax - anchorY) / sy) * sy;
            return Rect.MinMaxRect(l, r.yMin, r.xMax, t);
        }

        public Vector2 CellCenter(int gx, int gy) => new Vector2(Left + (gx + 0.5f) * Sx, Top - (gy + 0.5f) * Sy);
        public Rect WorldRect => Rect.MinMaxRect(Left, Top - H * Sy, Left + W * Sx, Top);

        public bool ToCell(Vector2 p, out int gx, out int gy)
        {
            gx = Mathf.FloorToInt((p.x - Left) / Sx); gy = Mathf.FloorToInt((Top - p.y) / Sy);
            return gx >= 0 && gy >= 0 && gx < W && gy < H;
        }

        /// <summary>
        /// Engel haritası: her alt hücrenin merkezi için <paramref name="solidAt"/> sorulur; en alt satır tahliye. Değişen hücrelerdeki
        /// su itilir; yerleştirilemeyen kütle tanka döner (kütle korunur).
        /// </summary>
        public void BuildObstacles(Func<Vector2, bool> solidAt, bool drainBottomRow = true)
        {
            var solid = new byte[W * H];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++) solid[y * W + x] = (byte)(solidAt(CellCenter(x, y)) ? 1 : 0);
            for (int x = 0; x < W; x++) Sim.Drain[(H - 1) * W + x] = (byte)(drainBottomRow ? 1 : 0);
            float lost = Sim.ApplySolid(solid);
            TankMass += lost;
        }

        /// <summary>Kaynak sütunlarını delik dünya aralığından ayarlar.</summary>
        public void SetSource(float holeL, float holeR, int row = 0)
        {
            SourceX0 = Mathf.Clamp(Mathf.CeilToInt((holeL - Left) / Sx), 0, W - 1);
            SourceX1 = Mathf.Clamp(Mathf.FloorToInt((holeR - Left) / Sx) - 1, SourceX0, W - 1);
            SourceRow = row;
        }

        /// <summary>
        /// Sabit adımlarla ilerler (kare hızından bağımsız). Her adımda tank deliğinden basınçla besleme: akıntı kalınlığı debiyle
        /// (ortadaki sütun sayısı), giderin altı kapalı ya da doluysa kabul edilmez (kütle tankta kalır).
        /// </summary>
        public void Tick(float dt, bool sourceOpen)
        {
            _sw.Restart();
            float st = StepTime;
            _acc += Mathf.Min(dt, 0.1f);
            int steps = 0;
            float injected = 0f;
            while (_acc >= st && steps < Mathf.Max(1, Profile.MaxSubsteps))
            {
                _acc -= st;
                steps++;
                if (sourceOpen && TankMass > 1e-4)
                {
                    float rate = Profile.SourceFlowRate * Mathf.Sqrt(Mathf.Clamp01(Pressure)) * st; // bu adımın kütlesi
                    int cols = SourceX1 - SourceX0 + 1;
                    // Akıntı kalınlığı debiyle: her sütun yoğun (≈0,75) bırakılır, sütun sayısı debiye göre (ince ya da kalın akıntı).
                    int use = Mathf.Clamp(Mathf.CeilToInt(rate / 0.75f), 1, cols);
                    int c0 = SourceX0 + (cols - use) / 2;
                    float per = (float)Math.Min(rate, TankMass) / use;
                    for (int k = 0; k < use; k++)
                    {
                        float a = Sim.Inject(c0 + k, SourceRow, per);
                        TankMass -= a; injected += a;
                    }
                    if (TankMass < 0) TankMass = 0;
                }
                Sim.Step();
            }
            if (steps == Mathf.Max(1, Profile.MaxSubsteps)) _acc = 0f; // geride kalma birikmesin
            StepsLastFrame = steps;
            float now = steps > 0 ? injected / (steps * st) : 0f;
            SourceRateNow = Mathf.Lerp(SourceRateNow, now, 0.15f);
            _sw.Stop();
            SimMs = (float)_sw.Elapsed.TotalMilliseconds;
        }
    }
}
