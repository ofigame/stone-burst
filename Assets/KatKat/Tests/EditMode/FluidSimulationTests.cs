using System;
using KatKat.Core.Fluid;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>2026-12-01 tank prototipi: alt-ızgara hücresel sıvının fizik kuralları (<see cref="FluidSimulation"/>).</summary>
    public class FluidSimulationTests
    {
        private static FluidSimulation Box(int w, int h)
        {
            var s = new FluidSimulation(w, h);
            for (int x = 0; x < w; x++) { s.Solid[s.Index(x, h - 1)] = 1; }
            for (int y = 0; y < h; y++) { s.Solid[s.Index(0, y)] = 1; s.Solid[s.Index(w - 1, y)] = 1; }
            return s;
        }

        /// <summary>Hedef kütle eklenene kadar üst satırdan döker (kaynak hücre doluysa bekler).</summary>
        private static void Pour(FluidSimulation s, int x, float total)
        {
            double put = 0; int guard = 0;
            while (put < total && guard++ < 20000) { put += s.Inject(x, 0, Math.Min(0.5f, (float)(total - put))); s.Step(); }
        }

        private static float Row(FluidSimulation s, int y)
        {
            float m = 0f;
            for (int x = 0; x < s.Width; x++) m += s.Mass[s.Index(x, y)];
            return m;
        }

        [Test]
        public void MassIsConserved_WithObstaclesAndDrain()
        {
            var s = new FluidSimulation(40, 40);
            var rng = new Random(7);
            for (int i = 0; i < 260; i++) s.Solid[rng.Next(40 * 38)] = 1;
            for (int x = 0; x < 40; x++) s.Drain[s.Index(x, 39)] = 1;
            double injected = 0;
            for (int step = 0; step < 1500; step++)
            {
                if (step < 600) for (int x = 18; x < 22; x++) injected += s.Inject(x, 0, 0.3f);
                s.Step();
                Assert.That(Array.TrueForAll(s.Mass, m => m >= 0f), "negatif kütle yok");
            }
            double total = s.TotalMass() + s.Drained;
            Assert.AreEqual(injected, total, injected * 1e-4 + 1e-3, "toplam = ızgara + tahliye");
            Assert.Greater(s.Drained, 0.0, "alttan tahliye oldu");
        }

        [Test]
        public void WaterFalls_ThenFillsContainerFromBottom()
        {
            var s = Box(12, 20);
            Pour(s, 6, 20f);
            for (int step = 0; step < 600; step++) s.Step();
            // 20 kütle, iç genişlik 10: en alt iki iç satır dolu, üstü boş.
            Assert.Greater(Row(s, 18), 9.5f, "en alt satır dolu");
            Assert.Greater(Row(s, 17), 9.5f, "ikinci satır dolu");
            Assert.Less(Row(s, 10), 0.05f, "yukarısı boş");
        }

        [Test]
        public void ConnectedPockets_LevelsEqualize()
        {
            // U boru: iki kol (x 1–3 ve 7–9), altta birleşik; su yalnız sol koldan dökülür.
            int w = 11, h = 24;
            var s = new FluidSimulation(w, h);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool open = (y >= 20 && y <= 22 && x >= 1 && x <= 9) || (x >= 1 && x <= 3 && y < 20) || (x >= 7 && x <= 9 && y < 20);
                s.Solid[s.Index(x, y)] = (byte)(open ? 0 : 1);
            }
            Pour(s, 2, 36f);
            for (int step = 0; step < 6000; step++) s.Step();
            float left = 0f, right = 0f;
            for (int y = 0; y < 20; y++) { for (int x = 1; x <= 3; x++) left += s.Mass[s.Index(x, y)]; for (int x = 7; x <= 9; x++) right += s.Mass[s.Index(x, y)]; }
            Assert.Greater(right, 0.5f, "sağ kola geçti");
            Assert.AreEqual(left, right, Math.Max(1.2f, left * 0.12f), "kollarda seviye dengelendi");
        }

        [Test]
        public void NewSolidOverWater_DisplacesMass()
        {
            var s = Box(10, 10);
            Pour(s, 5, 30f);
            for (int step = 0; step < 300; step++) s.Step();
            double before = s.TotalMass();
            var solid = (byte[])s.Solid.Clone();
            for (int x = 3; x <= 6; x++) solid[s.Index(x, 8)] = 1; // dolu alt satıra taş yerleşti
            float lost = s.ApplySolid(solid);
            Assert.AreEqual(0f, lost, 1e-4f, "yer bulundu");
            Assert.AreEqual(before, s.TotalMass(), 1e-3, "kütle korundu");
            for (int x = 3; x <= 6; x++) Assert.AreEqual(0f, s.Mass[s.Index(x, 8)], "taşın içinde su yok");
        }

        [Test]
        public void NoDirectionalBias_SymmetricSpread()
        {
            var s = Box(21, 8);
            Pour(s, 10, 10f);
            for (int step = 0; step < 800; step++) s.Step();
            float l = 0f, r = 0f;
            for (int y = 0; y < 8; y++) { for (int x = 1; x < 10; x++) l += s.Mass[s.Index(x, y)]; for (int x = 11; x < 20; x++) r += s.Mass[s.Index(x, y)]; }
            Assert.AreEqual(l, r, Math.Max(0.3f, (l + r) * 0.05f), "sağ/sol eğilim yok");
        }
    }
}
