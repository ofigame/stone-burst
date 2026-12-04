using System.IO;
using System.Linq;
using KatKat.Core;
using KatKat.Levels;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// 2026-12-03 katmanlı yapı test bölümleri (Resources/Test/test_01–10, Editor/StackShapeLevels): yükseklikler farklı (en az
    /// üç farklı katman sayısı, en çok 5), tahta dikdörtgen değil ya da yükseklik kademeli; açılışta dev grup yok; kayıtlı çözüm
    /// gerçek kurallarla bölümü hamle sınırı içinde kazanır.
    /// </summary>
    public class StackLevelTests
    {
        private static LevelData Load(int i, bool board3d = false)
        {
            string id = board3d ? $"test3d_{i:00}" : $"test_{i:00}";
            string path = Path.Combine(Application.dataPath, board3d ? "KatKat/Resources/Test3D" : "KatKat/Resources/Test", id + ".json");
            Assert.IsTrue(File.Exists(path), path);
            return LevelParser.Parse(File.ReadAllText(path), id);
        }

        /// <summary>2026-12-04 gerçek 3D tahta test bölümleri (Resources/Test3D): en çok 4 katman (taş modeli), yükseklikler farklı,
        /// yıldız/su yok, oyun içi denetimden geçer, kayıtlı çözüm kazanır.</summary>
        [Test]
        public void Board3DLevels_VariedHeights_SolutionWins()
        {
            for (int i = 1; i <= KatKat.Game.GameController.Board3DCount; i++)
            {
                var d = Load(i, true);
                var heights = d.Cells.Where(c => c.Active).Select(c => c.Layers.Count).ToList();
                Assert.GreaterOrEqual(heights.Distinct().Count(), 3, d.Id + " farklı yükseklik");
                Assert.LessOrEqual(heights.Max(), 4, d.Id + " en çok 4 katman");
                Assert.IsFalse(d.Cells.Any(c => c.HasBottomStar), d.Id + " yıldız yok");
                d.TrialType = "board3d";
                var errors = LevelValidator.ValidateStatic(d, LevelValidator.ScopeFor(d));
                Assert.IsEmpty(errors, d.Id + " oyun içi denetim: " + string.Join("; ", errors));
                var s = LevelLoader.ToState(d);
                foreach (var step in d.Solution) Assert.IsTrue(RulesEngine.TryApply(s, LevelLoader.ToCommand(step)).Accepted, d.Id + " çözüm adımı");
                Assert.AreEqual(GameStatus.Won, s.Status, d.Id + " çözüm kazanır");
            }
        }

        [Test]
        public void TerraceMatch_RequiresDrag_AndSolutionCascades()
        {
            string path = Path.Combine(Application.dataPath, "KatKat/Resources/Test3D/top_line.json");
            var level = LevelParser.Parse(File.ReadAllText(path), "top_line");
            var state = LevelLoader.ToState(level);
            Assert.IsTrue(state.MatchTopLines);
            Assert.IsTrue(RulesEngine.HasLegalMove(state));
            Assert.AreNotEqual(RejectReason.None, RulesEngine.Validate(state, Command.Tap(1, 8), out _));
            for (int y = 0; y < state.Board.Height; y++)
                for (int x = 0; x < state.Board.Width; x++)
                {
                    var color = state.Board[x, y].Top;
                    if (x + 2 < state.Board.Width)
                        Assert.IsFalse(state.Board[x + 1, y].Top == color && state.Board[x + 2, y].Top == color);
                    if (y + 2 < state.Board.Height)
                        Assert.IsFalse(state.Board[x, y + 1].Top == color && state.Board[x, y + 2].Top == color);
                }
            bool cascade = false;
            foreach (var step in level.Solution)
            {
                var result = RulesEngine.TryApply(state, LevelLoader.ToCommand(step));
                Assert.IsTrue(result.Accepted, result.Reason.ToString());
                cascade |= result.Waves.Count > 1;
            }
            Assert.IsTrue(cascade);
            Assert.AreEqual(GameStatus.Won, state.Status);
        }

        [TestCase(4, SpecialKind.RocketRow)]
        [TestCase(5, SpecialKind.RocketRow2)]
        [TestCase(6, SpecialKind.Rainbow)]
        public void TerraceMatch_CreatesPowerAtDropCell(int length, SpecialKind power)
        {
            var board = new BoardState(6, 6);
            void Add(int x, int y, LayerColor color)
            {
                board[x, y].Active = true;
                board[x, y].Layers.Add(color);
            }
            for (int x = 0; x < (length == 6 ? 4 : length); x++)
                Add(x, 2, x == 2 ? LayerColor.Blue : LayerColor.Coral);
            Add(2, 1, LayerColor.Coral);
            if (length == 6)
            {
                Add(2, 3, LayerColor.Coral);
                Add(2, 4, LayerColor.Coral);
            }
            var state = new LevelState { Board = board, MovesLeft = 8, MatchTopLines = true, SpecialsEnabled = true };
            state.Goals.Add(new GoalState { Type = GoalType.CollectColor, Color = LayerColor.Navy, Amount = 20 });
            var swap = RulesEngine.TryApply(state, Command.Swap(2, 1, 1));
            Assert.IsTrue(swap.Accepted, swap.Reason.ToString());
            Assert.AreEqual(power, board[2, 2].Special);
            Assert.IsEmpty(state.Tray);
            if (power == SpecialKind.Rainbow)
            {
                Assert.AreNotEqual(RejectReason.None, RulesEngine.Validate(state, Command.Tap(2, 2), out _));
                var fired = RulesEngine.TryApply(state, Command.Swap(2, 2, 3));
                Assert.IsTrue(fired.Accepted, fired.Reason.ToString());
                Assert.AreEqual(0, board[2, 1].Layers.Count);
            }
            else
            {
                Assert.IsTrue(RulesEngine.TryApply(state, Command.Tap(2, 2)).Accepted);
            }
        }


        [Test]
        public void CrystalDig_ExposesOnlyTheConnectedCascade()
        {
            string path = Path.Combine(Application.dataPath, "KatKat/Resources/Test/crystal_dig.json");
            var level = LevelParser.Parse(File.ReadAllText(path), "crystal_dig");
            var state = LevelLoader.ToState(level);
            Assert.IsEmpty(LevelValidator.ValidateStatic(level, LevelValidator.ScopeFor(level)));
            var result = RulesEngine.TryApply(state, Command.Tap(2, 1));
            Assert.IsTrue(result.Accepted);
            Assert.AreEqual(2, result.Waves.Count);
            Assert.AreEqual(3, result.Waves[0].Cells.Count);
            Assert.AreEqual(5, result.Waves[1].Cells.Count);
            Assert.AreEqual(1, state.Goals[0].Progress);
            Assert.AreEqual(1, state.Board[2, 3].Layers.Count, "Unrelated ready group remains playable");
            Assert.IsTrue(RulesEngine.TryApply(state, Command.Tap(2, 3)).Accepted);
            Assert.AreEqual(GameStatus.Won, state.Status);

            var replay = LevelLoader.ToState(level);
            Assert.IsTrue(RulesEngine.TryApply(replay, Command.Tap(1, 0)).Accepted);
            Assert.IsTrue(RulesEngine.TryApply(replay, Command.Tap(2, 1)).Accepted);
            Assert.AreEqual(GameStatus.LostOutOfMoves, replay.Status);
        }

        [Test]
        public void TenLevels_VariedHeights_SolutionWins()
        {
            for (int i = 1; i <= 10; i++)
            {
                var d = Load(i);
                var heights = d.Cells.Where(c => c.Active).Select(c => c.Layers.Count).ToList();
                Assert.GreaterOrEqual(heights.Distinct().Count(), 3, d.Id + " farklı yükseklik");
                Assert.LessOrEqual(heights.Max(), 5, d.Id + " en çok 5 katman");
                Assert.IsNotEmpty(d.Solution, d.Id + " kayıtlı çözüm");
                d.TrialType = "stack"; // oyun Test listesinden açarken böyle (GameController.V1Level)
                var errors = LevelValidator.ValidateStatic(d, LevelValidator.ScopeFor(d));
                Assert.IsEmpty(errors, d.Id + " oyun içi denetim: " + string.Join("; ", errors));
                var s = LevelLoader.ToState(d);
                int startMax = GroupFinder.AllComponents(s.Board).Max(c => c.Count);
                Assert.LessOrEqual(startMax, 6, d.Id + " açılışta dev grup yok");
                foreach (var step in d.Solution)
                {
                    var r = RulesEngine.TryApply(s, LevelLoader.ToCommand(step));
                    Assert.IsTrue(r.Accepted, d.Id + " çözüm adımı geçerli");
                }
                Assert.AreEqual(GameStatus.Won, s.Status, d.Id + " çözüm kazanır");
            }
        }
    }
}
