using KatKat.Core;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>2026-12-02 iki katlı şekil testi, üst kat kuralları.</summary>
    public class ShapeGridTests
    {
        private static bool[] All(int n) { var a = new bool[n]; for (int i = 0; i < n; i++) a[i] = true; return a; }

        [Test]
        public void Start_NoMatches_HasMove()
        {
            for (int seed = 0; seed < 30; seed++)
            {
                var g = new ShapeGrid(6, 7, All(42), 4, 20, seed);
                Assert.AreEqual(0, g.FindMatches().Count, "başta eşleşme yok");
                Assert.IsTrue(g.HasMove(), "başta en az bir hamle");
                Assert.AreEqual(42, g.Count);
            }
        }

        [Test]
        public void InvalidSwap_ChangesNothing()
        {
            var g = new ShapeGrid(6, 7, All(42), 4, 20, 3);
            var before = (int[])g.Kind.Clone();
            for (int i = 0; i < 42; i++)
                if (i % 6 + 1 < 6 && !g.CanSwap(i, i + 1))
                {
                    Assert.IsNull(g.TrySwap(i, i + 1));
                    CollectionAssert.AreEqual(before, g.Kind);
                    return;
                }
        }

        [Test]
        public void ValidSwaps_UseRefill_ThenLock_AndShapesRemain()
        {
            var g = new ShapeGrid(6, 7, All(42), 4, 10, 11);
            int swaps = 0;
            while (!g.Locked && swaps < 500)
            {
                bool done = false;
                for (int i = 0; i < 42 && !done; i++)
                {
                    if (i % 6 + 1 < 6 && g.CanSwap(i, i + 1)) { Assert.NotNull(g.TrySwap(i, i + 1)); done = true; }
                    else if (i + 6 < 42 && g.CanSwap(i, i + 6)) { Assert.NotNull(g.TrySwap(i, i + 6)); done = true; }
                }
                Assert.IsTrue(done);
                Assert.AreEqual(0, g.FindMatches().Count, "zincir bitince eşleşme kalmaz");
                swaps++;
            }
            Assert.IsTrue(g.Locked, "sonunda kilitlenir");
            Assert.AreEqual(0, g.RefillLeft, "sayaç biter");
            Assert.Less(g.Count, 42, "boşalan hücreler kalır (alt kat görünür)");
        }

        [Test]
        public void Gravity_EmptiesStayOnTop()
        {
            var g = new ShapeGrid(5, 6, All(30), 4, 0, 5);
            for (int k = 0; k < 50 && !g.Locked; k++)
            {
                for (int i = 0; i < 30; i++)
                {
                    if (i % 5 + 1 < 5 && g.CanSwap(i, i + 1)) { g.TrySwap(i, i + 1); break; }
                    if (i + 5 < 30 && g.CanSwap(i, i + 5)) { g.TrySwap(i, i + 5); break; }
                }
            }
            for (int x = 0; x < 5; x++)
            {
                bool seenShape = false;
                for (int y = 0; y < 6; y++)
                {
                    bool has = g.Has(g.Index(x, y));
                    if (has) seenShape = true;
                    else Assert.IsFalse(seenShape, "sütunda şeklin altında boşluk kalmaz");
                }
            }
        }
    }
}
