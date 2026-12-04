using KatKat.Core;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>2026-12-04 blok indirme testi kuralları (DropBlocks): tek kat, taşlar aşağı oturur.</summary>
    public class DropBlocksTests
    {
        private static BoardState Board(int w, int h)
        {
            var b = new BoardState(w, h);
            for (int i = 0; i < b.Count; i++) b[i].Active = true;
            return b;
        }

        private static DropBlocks.Piece Single(int col, LayerColor c)
        {
            var p = new DropBlocks.Piece { Cells = new[,] { { 0, 0 } }, Column = col };
            p.Colors[0] = new[] { c };
            return p;
        }

        /// <summary>2026-12-04 (kullanıcı: "tek kat olsun blok indirme"): blok tek kat; taş engelin önünde durur.</summary>
        [Test]
        public void SingleLayer_StoneStopsOnStone()
        {
            Assert.AreEqual(1, DropBlocks.Layers);
            var b = Board(3, 5);
            b[1, 4].Layers.Add(LayerColor.Blue);
            var p = Single(1, LayerColor.Coral);
            int guard = 0;
            while (!DropBlocks.Step(b, p) && guard++ < 20) { }
            CollectionAssert.AreEqual(new[] { LayerColor.Blue }, b[1, 4].Layers, "alttaki taş yerinde");
            CollectionAssert.AreEqual(new[] { LayerColor.Coral }, b[1, 3].Layers, "inen taş üstünde durur");
        }

        [Test]
        public void Settle_StonesFall()
        {
            var b = Board(2, 4);
            b[0, 0].Layers.Add(LayerColor.Coral);
            Assert.IsTrue(DropBlocks.Settle(b));
            CollectionAssert.AreEqual(new[] { LayerColor.Coral }, b[0, 3].Layers);
            Assert.AreEqual(0, b[0, 0].Layers.Count);
            Assert.IsFalse(DropBlocks.Settle(b), "kararlı");
        }

        [Test]
        public void Spawn_NullWhenTopIsFull()
        {
            var b = Board(4, 4);
            for (int x = 0; x < 4; x++)
                for (int y = 0; y < 4; y++) b[x, y].Layers.Add(LayerColor.Blue);
            Assert.IsNull(DropBlocks.Spawn(b, new System.Random(1), new[] { LayerColor.Coral }));
            var e = Board(4, 6);
            var p = DropBlocks.Spawn(e, new System.Random(1), new[] { LayerColor.Coral, LayerColor.Purple });
            Assert.IsNotNull(p);
            Assert.AreEqual(p.Count, p.Colors[0].Length);
        }

        [Test]
        public void DropMode_NoGroupIsNotALoss()
        {
            var b = Board(3, 3);
            b[0, 2].Layers.Add(LayerColor.Coral);
            var s = new LevelState { Board = b, MovesLeft = 10, DropMode = true };
            s.Goals.Add(new GoalState { Type = GoalType.CollectColor, Color = LayerColor.Coral, Amount = 5 });
            Assert.AreEqual(GameStatus.Idle, RulesEngine.Evaluate(s));
        }

        /// <summary>2026-12-04 Test listesi: 10 blok indirme bölümü, kolon 8'den 12'ye artar, oyun içi denetimden geçer.</summary>
        [Test]
        public void DropLevels_ColumnsGrow_8To12_AndValidate()
        {
            int prev = 0;
            for (int i = 1; i <= KatKat.Game.GameController.DropCount; i++)
            {
                string id = $"drop_{i:00}";
                string path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "KatKat/Resources/Test3D", id + ".json");
                var d = KatKat.Levels.LevelParser.Parse(System.IO.File.ReadAllText(path), id);
                d.TrialType = "drop3d";
                Assert.GreaterOrEqual(d.Width, prev, id + " kolon artar");
                prev = d.Width;
                if (i == 1) Assert.AreEqual(8, d.Width);
                if (i == KatKat.Game.GameController.DropCount) Assert.AreEqual(12, d.Width);
                var errors = KatKat.Levels.LevelValidator.ValidateStatic(d, KatKat.Levels.LevelValidator.ScopeFor(d));
                Assert.IsEmpty(errors, id + ": " + string.Join("; ", errors));
                var s = KatKat.Levels.LevelLoader.ToState(d);
                Assert.IsTrue(s.DropMode);
                Assert.IsFalse(DropBlocks.Settle(s.Board), id + " açılışta havada taş yok");
                for (int c = 0; c < s.Board.Count; c++) Assert.LessOrEqual(s.Board[c].Layers.Count, 1, id + " tek kat");
                // Her renk 3D'de ayrı modelle çizilir (aynı görünen iki renk grup olmaz; yeşilin modeli yok).
                var models = new System.Collections.Generic.Dictionary<string, LayerColor>();
                for (int c = 0; c < s.Board.Count; c++)
                    foreach (var col in s.Board[c].Layers)
                    {
                        string m = KatKat.Board3D.BoardRenderer3D.PrefabName(col);
                        if (models.TryGetValue(m, out var other)) Assert.AreEqual(other, col, id + ": " + col + " ve " + other + " aynı görünür (" + m + ")");
                        else models[m] = col;
                    }
            }
        }
    }
}
