using System.Collections;
using KatKat.Core;
using KatKat.Game;
using KatKat.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace KatKat.Tests
{
    /// <summary>
    /// 2026-12-03 rakip yarışı ana oyunda (kullanıcı: "Rakip yarışını oyunun içine sokalım"; "Gerçek veri + geçiş",
    /// "+2 SB Gold verilsin"). Gerçek GameController, HUD ve kayıt ile.
    /// </summary>
    public class RivalFlowTests
    {
        private GameController _gc;
        private static string SaveDir => System.IO.Path.Combine(Application.temporaryCachePath, "katkat_test_save");

        private IEnumerator Load()
        {
            GameController.RequestedLevel = 0;
            GameController.SaveDirectoryOverride = SaveDir;
            GameController.RivalCacheClearForTest();
            if (System.IO.Directory.Exists(SaveDir)) System.IO.Directory.Delete(SaveDir, true);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            yield return null;
            _gc = Object.FindAnyObjectByType<GameController>();
            Assert.IsNotNull(_gc);
        }

        [TearDown]
        public void Restore() => GameController.RivalCacheClearForTest();

        private IEnumerator WaitStable()
        {
            float limit = Time.realtimeSinceStartup + 20f;
            while (_gc.CurrentPhase == GameController.Phase.Animating && Time.realtimeSinceStartup < limit) yield return null;
        }

        private IEnumerator PlayToWin(int index)
        {
            _gc.Board.Director.TimeScale = 8f;
            foreach (var step in _gc.Catalog.Levels[index].Solution) { _gc.PlayStep(step); yield return WaitStable(); }
            float limit = Time.realtimeSinceStartup + 60f;
            while (_gc.IsCelebrating && Time.realtimeSinceStartup < limit) yield return null;
            Assert.AreEqual(GameStatus.Won, _gc.Session.State.Status);
        }

        private static LevelScoreList Low(int n, int score)
        {
            var l = new LevelScoreList();
            for (int i = 0; i < n; i++) l.Add(score + i, "p" + i);
            return l;
        }

        [UnityTest]
        public IEnumerator MainLevels_TargetThenRealBoard_RewardOnce()
        {
            yield return Load();
            var meta = _gc.SaveService.Data.meta;

            // 10. bölüm: rakip yarışı yok.
            _gc.StartLevel(9);
            yield return null;
            Assert.IsFalse(_gc.RivalOnForTest, "10. bölümde yok");
            Assert.IsNull(_gc.RivalStripForTest);

            // 11. bölüm: sunucu verisi yok → hedef.
            _gc.StartLevel(10);
            yield return null;
            Assert.IsTrue(_gc.RivalOnForTest);
            Assert.IsNotNull(_gc.RivalStripForTest);
            Assert.IsTrue(_gc.RivalBoardForTest.IsTarget, "gerçek oyuncu yokken hedef");
            Assert.Greater(_gc.RivalBoardForTest.Average, 0);

            // 20'den az kazanan: hedef kalır; 25 kazanan: gerçek tablo.
            string id = _gc.Catalog.Levels[10].Id;
            _gc.RivalReceiveForTest(id, Low(5, 10));
            Assert.IsTrue(_gc.RivalBoardForTest.IsTarget);
            _gc.RivalReceiveForTest(id, Low(25, 10));
            Assert.IsFalse(_gc.RivalBoardForTest.IsTarget);
            Assert.AreEqual(25, _gc.RivalBoardForTest.Players);
            Assert.IsFalse(_gc.RivalBoardForTest.IsSample);

            int before = meta.ingots;
            yield return PlayToWin(10);
            Assert.AreEqual(before + RivalBoard.BeatGold, meta.ingots, "ortalama geçildi: +2 SB Gold");
            CollectionAssert.Contains(meta.rivalBeat, id);
            Assert.IsTrue(_gc.Hud.PanelOpen);
            Assert.IsTrue(new KatKat.Save.SaveService(SaveDir).Data.meta.rivalBeat.Contains(id), "kayda yazıldı");

            // Tekrar oynayınca yeniden verilmez (önbellekteki gerçek tablo kullanılır).
            _gc.StartLevel(10);
            yield return null;
            Assert.IsFalse(_gc.RivalBoardForTest.IsTarget, "önbellekten gerçek tablo");
            yield return PlayToWin(10);
            Assert.AreEqual(before + RivalBoard.BeatGold, meta.ingots, "ikinci kez ödül yok");

            // Haritaya dönünce şerit kalkar.
            _gc.ShowLevels();
            yield return null;
            Assert.IsNull(_gc.RivalStripForTest);
        }
    }
}
