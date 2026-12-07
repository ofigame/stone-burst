using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Game;
using KatKat.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace KatKat.Tests
{
    /// <summary>Mağaza, külçe, koleksiyon hediyesi ve oyun içi güçlendiriciler (2026-11-20).</summary>
    public class ShopFlowTests
    {
        private GameController _gc;

        [UnitySetUp]
        public IEnumerator LoadGame()
        {
            GameController.RequestedLevel = 0;
            GameController.SaveDirectoryOverride = System.IO.Path.Combine(Application.temporaryCachePath, "katkat_test_save");
            if (System.IO.Directory.Exists(GameController.SaveDirectoryOverride)) System.IO.Directory.Delete(GameController.SaveDirectoryOverride, true);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            yield return null;
            _gc = Object.FindAnyObjectByType<GameController>();
            Assert.IsNotNull(_gc);
        }

        private IEnumerator WaitStable()
        {
            float limit = Time.realtimeSinceStartup + 20f;
            while (_gc.CurrentPhase == GameController.Phase.Animating && Time.realtimeSinceStartup < limit) yield return null;
            Assert.AreNotEqual(GameController.Phase.Animating, _gc.CurrentPhase, "Animasyon bitmedi");
        }

        private MetaSave Meta => _gc.SaveService.Data.meta;

        private static UnityEngine.UI.Button PanelButton(string label)
        {
            foreach (var b in Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (b.name == label && b.GetComponentInParent<KatKat.UI.ResultPanel>() != null) return b;
            return null;
        }

        private IEnumerator WaitPanel()
        {
            for (float until = Time.realtimeSinceStartup + 10f; !_gc.Hud.PanelOpen && Time.realtimeSinceStartup < until;) yield return null;
            Assert.IsTrue(_gc.Hud.PanelOpen, "kayıp kartı açıldı");
            yield return new WaitForSeconds(1f); // kart açılış animasyonu
        }

        private Coord BombTarget()
        {
            var b = _gc.Session.State.Board;
            for (int y = 1; y < b.Height - 1; y++)
            for (int x = 1; x < b.Width - 1; x++)
                if (b[x, y].IsSelectable) return new Coord(x, y);
            Assert.Fail("bomba hedefi yok");
            return default;
        }


        [UnityTest]
        public IEnumerator TopBarIngots_ShopTab_BuyBooster()
        {
            _gc.AddIngotsForTest(200);
            _gc.ShowLevels();
            yield return null;
            Assert.AreEqual(200, _gc.Menu.IngotShownForTest, "üstte külçe (yıldız yerine)");
            Assert.IsTrue(_gc.Menu.PressForTest(KatKat.UI.Loc.T("shop.tab")), "alt menüde Mağaza");
            yield return null;
            Assert.IsTrue(_gc.Menu.IsShopShown);
            _gc.Menu.BuyBoosterPressed(Booster.Bomb, 1);
            Assert.AreEqual(200 - ShopCatalog.Price(Booster.Bomb), Meta.ingots);
            Assert.AreEqual(1, Meta.boostBomb);
            Assert.AreEqual(Meta.ingots, _gc.Menu.IngotShownForTest, "sayaç güncellendi");
            _gc.Menu.BuyBoosterPressed(Booster.Bomb, 3);
            Assert.AreEqual(1, Meta.boostBomb, "külçe yetmez: değişmez");
            Assert.IsTrue(_gc.Menu.IsShopShown);
        }

        [UnityTest]
        public IEnumerator CollectionGift_MarkOnStoneGoal_ClaimOnce()
        {
            Meta.stones.Add("stone_tide");
            _gc.SaveService.Save();
            _gc.ShowLevels();
            yield return null;
            Assert.IsTrue(_gc.Menu.GiftMarkShown, "taş göstergesinde hediye işareti");
            _gc.ShowCollection();
            yield return null;
            int before = Meta.ingots;
            _gc.Menu.ClaimGiftPressed("stone_tide");
            Assert.AreEqual(before + 50, Meta.ingots);
            Assert.Contains("stone_tide", Meta.stones, "taş koleksiyonda kalır");
            _gc.Menu.ClaimGiftPressed("stone_tide");
            Assert.AreEqual(before + 50, Meta.ingots, "bir kez");
            _gc.ShowLevels();
            yield return null;
            Assert.IsFalse(_gc.Menu.GiftMarkShown, "işaret kalktı");
        }

    }
}
