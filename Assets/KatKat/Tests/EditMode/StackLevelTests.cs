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
