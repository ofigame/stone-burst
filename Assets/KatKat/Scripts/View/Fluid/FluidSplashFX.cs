using System.Collections.Generic;
using UnityEngine;

namespace KatKat.View.Fluid
{
    /// <summary>
    /// 2026-12-01 tank prototipi: yardımcı sıçrama damlacıkları (yalnız görsel; su kütlesini değiştirmez). Hızla düşen su bir engele
    /// ya da dolu suya çarptığında hızla orantılı, çarpma yönüne uygun birkaç küçük damla; yer çekimiyle düşer, engele ya da suya
    /// değince söner. Havuzlu (en çok <see cref="Max"/>), kare başına ayırma yok.
    /// </summary>
    public sealed class FluidSplashFX
    {
        public const int Max = 96;
        public readonly Vector2[] Pos = new Vector2[Max], Vel = new Vector2[Max];
        public readonly float[] Life = new float[Max];
        public int Count { get; private set; }
        private uint _rng = 2463534242u;

        private float Rand() { _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5; return (_rng & 0xFFFFFF) / 16777216f; }

        public void Clear() { Count = 0; }

        public void Update(FluidWorld w, float dt, float intensity)
        {
            var sim = w.Sim;
            float g = w.Sy * 420f; // dünya/sn² (≈ 35 taş hücresi/sn²)
            // Söndür / ilerlet.
            for (int i = Count - 1; i >= 0; i--)
            {
                Life[i] -= dt;
                Vel[i].y -= g * dt;
                Pos[i] += Vel[i] * dt;
                bool dead = Life[i] <= 0f;
                if (!dead && w.ToCell(Pos[i], out int cx, out int cy))
                {
                    int k = cy * w.W + cx;
                    dead = sim.Solid[k] != 0 || (Vel[i].y < 0f && sim.Mass[k] > 0.55f);
                }
                if (dead) { Count--; Pos[i] = Pos[Count]; Vel[i] = Vel[Count]; Life[i] = Life[Count]; }
            }
            if (intensity <= 0f) return;
            sim.ActiveBox(out int x0, out int y0, out int x1, out int y1);
            if (x1 < x0) return;
            float toWorld = w.Sy / w.StepTime; // hücre/adım → dünya/sn
            int tries = 40;
            for (int t = 0; t < tries && Count < Max; t++)
            {
                int x = x0 + (int)(Rand() * (x1 - x0 + 1)), y = y0 + (int)(Rand() * (y1 - y0 + 1));
                if (y + 1 >= w.H) continue;
                int i = y * w.W + x;
                float vy = sim.Vy[i];
                if (vy < 0.22f || sim.Mass[i] < 0.15f) continue;
                int b = i + w.W;
                bool impact = sim.Solid[b] != 0 || sim.Mass[b] > 0.9f;
                if (!impact) continue;
                if (Rand() > 0.35f * intensity * Mathf.Clamp01(vy * 2f)) continue;
                int n = 1 + (Rand() < 0.4f ? 1 : 0);
                for (int k = 0; k < n && Count < Max; k++)
                {
                    float side = (Rand() - 0.5f) * 2f;
                    Pos[Count] = w.CellCenter(x, y);
                    Vel[Count] = new Vector2(side * vy * toWorld * 0.35f, vy * toWorld * (0.25f + 0.2f * Rand()));
                    Life[Count] = 0.35f + 0.3f * Rand();
                    Count++;
                }
            }
        }
    }
}
