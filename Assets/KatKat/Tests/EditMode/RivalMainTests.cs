using System.Collections.Generic;
using KatKat.Game.Online;
using KatKat.Meta;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>2026-12-03 rakip yarışı ana oyunda: hedef, en iyi puan kaydı, sunucu listesi ve REST gövdeleri.</summary>
    public class RivalMainTests
    {
        [Test]
        public void RivalBoard_RankAndNeighbours()
        {
            var b = RivalBoard.FromScores("x", new[] { 100, 500, 300, 900, 700 }, i => "p" + i);
            Assert.AreEqual(new[] { 900, 700, 500, 300, 100 }, b.Scores);
            Assert.AreEqual(1, b.RankFor(1000));
            Assert.AreEqual(3, b.RankFor(600));
            Assert.AreEqual(new[] { 0, 1 }, System.Linq.Enumerable.ToArray(b.Neighbours(600))); // öndeki iki kişi
            Assert.AreEqual(new[] { 0, 1 }, System.Linq.Enumerable.ToArray(b.Neighbours(950))); // zirvede: arkadaki iki kişi
        }

        [Test]
        public void Target_BetweenStarThresholds_NoPlayers()
        {
            var t = RivalBoard.Target("level_011", new[] { 1000, 2000 });
            Assert.IsTrue(t.IsTarget && t.Usable);
            Assert.AreEqual(0, t.Players);
            Assert.AreEqual(1420, t.Average);
            Assert.AreEqual(0, t.Average % 10);
        }

        [Test]
        public void Best_StoredOnlyWhenHigher()
        {
            var best = new List<string>();
            Assert.AreEqual(0, RivalBoard.BestOf(best, "level_011"));
            Assert.IsTrue(RivalBoard.SetBest(best, "level_011", 500));
            Assert.IsFalse(RivalBoard.SetBest(best, "level_011", 400));
            Assert.IsTrue(RivalBoard.SetBest(best, "level_011", 900));
            Assert.IsTrue(RivalBoard.SetBest(best, "level_0110", 50));
            Assert.AreEqual(900, RivalBoard.BestOf(best, "level_011"));
            Assert.AreEqual(50, RivalBoard.BestOf(best, "level_0110"));
            Assert.AreEqual(2, best.Count);
        }

        [Test]
        public void ScoreList_ToBoard_SortedWithNames_AndMinPlayers()
        {
            var l = new LevelScoreList();
            l.Add(300, "c"); l.Add(900, "a"); l.Add(0, "yok"); l.Add(600, "b");
            var b = l.ToBoard("level_020");
            Assert.AreEqual(new[] { 900, 600, 300 }, b.Scores);
            Assert.AreEqual("a", b.NameAt(0));
            Assert.AreEqual("c", b.NameAt(2));
            Assert.IsFalse(b.Usable, "20 kazanandan az");
            for (int i = 0; i < 20; i++) l.Add(100 + i, "p");
            Assert.IsTrue(l.ToBoard("level_020").Usable);
        }

        [Test]
        public void Rest_LevelScoreCommitAndParse()
        {
            string body = FirestoreRestCodec.LevelScoreCommit("proj", "level_011", "u1", "Ada \"K\"", 1234);
            StringAssert.Contains("projects/proj/databases/(default)/documents/levels/level_011/scores/u1", body);
            StringAssert.Contains("\"integerValue\":\"1234\"", body);
            StringAssert.Contains("REQUEST_TIME", body);
            StringAssert.Contains("Ada \\\"K\\\"", body);
            StringAssert.Contains("\"limit\":300", FirestoreRestCodec.LevelTopQuery(LevelScores.Limit));
            string resp = "[{\"document\":{\"name\":\"projects/p/databases/(default)/documents/levels/level_011/scores/u1\",\"fields\":{\"name\":{\"stringValue\":\"Ben\"},\"score\":{\"integerValue\":\"900\"}}}}," +
                          "{\"document\":{\"name\":\"projects/p/databases/(default)/documents/levels/level_011/scores/u2\",\"fields\":{\"name\":{\"stringValue\":\"Deniz\"},\"score\":{\"integerValue\":\"700\"}}}}]";
            var list = FirestoreRestCodec.ParseLevelTop(resp, "u1");
            Assert.AreEqual(new List<int> { 700 }, list.Scores, "kendi kaydı çıkarılır");
            Assert.AreEqual("Deniz", list.Names[0]);
            Assert.IsNull(FirestoreRestCodec.ParseLevelTop("bozuk", "u1"));
        }
    }
}
