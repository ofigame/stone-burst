using System.IO;
using KatKat.Core;
using KatKat.Levels;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>2026-12-02 ilk sürüm testi, yeni 1. bölüm (Lab/lab_01): ilk hamle sonrası oyuncunun bulacağı 6'lı grup.</summary>
    public class V1TestLevelTests
    {
        private static LevelState Load()
        {
            var d = LevelParser.Parse(File.ReadAllText("Assets/KatKat/Resources/Lab/lab_01.json"), "lab_01");
            Assert.AreEqual(0, LevelValidator.ValidateStatic(d, LevelValidator.ScopeFor(d)).Count, "statik doğrulama");
            return LevelLoader.ToState(d);
        }

        private static int Biggest(BoardState b)
        {
            int best = 0;
            foreach (var c in GroupFinder.AllComponents(b)) if (c.Count > best) best = c.Count;
            return best;
        }

        [Test]
        public void TearTest_Board_ValidAndPlayable()
        {
            var d = LevelParser.Parse(File.ReadAllText("Assets/KatKat/Resources/Lab/tear_test.json"), "tear_test");
            Assert.AreEqual(0, LevelValidator.ValidateStatic(d, LevelValidator.ScopeFor(d)).Count, "statik doğrulama");
            Assert.AreEqual(5, d.Width);
            Assert.AreEqual(6, d.Height);
            Assert.IsTrue(GroupFinder.HasValidGroup(LevelLoader.ToState(d).Board), "başta hamle var");
        }

        [Test]
        public void Start_NoBigGroups_HasMoves()
        {
            var s = Load();
            Assert.Less(Biggest(s.Board), RulesEngine.RocketGroupSize, "başta 5+ grup yok");
            Assert.IsTrue(GroupFinder.HasValidGroup(s.Board), "başta hamle var");
        }

        [Test]
        public void GuidedMove_RevealsSixGroup_ThatEarnsRocket_NoPrism()
        {
            var s = Load();
            var r1 = RulesEngine.TryApply(s, Command.Tap(2, 3));
            Assert.IsTrue(r1.Accepted, "yönlendirmeli ilk hamle (mor 3'lü)");
            var g = GroupFinder.Component(s.Board, 1, 3);
            Assert.AreEqual(6, g.Count, "turkuaz 6'lı grup");
            Assert.Less(Biggest(s.Board), RulesEngine.DoubleRocketGroupSize, "çift roket/Prizma grubu yok");
            var r2 = RulesEngine.TryApply(s, Command.Tap(1, 3));
            Assert.IsTrue(r2.Accepted);
            Assert.IsTrue(r2.SpecialCreated.IsRocket(), "oyuncu roketi kazanır");
        }
    }
}
