using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using KatKat.Game;
using KatKat.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using UnityEngine.TestTools;

namespace KatKat.Tests
{
    /// <summary>
    /// v9 B kabul akışı (gerçek GameController ile): eski kayıtla açılış → ilk taş → günlük giriş (iptal edilen reklam
    /// hakkı eksiltmez) → ilk deneme → uygulama kapanıp açılınca aynı deneme → taş gücü (bir kez) → ücretsiz tekrar →
    /// başarı → normal bölümde +1 hamle → gün değişince ödül biter. Normal ilerleme ve ödül günlüğü karışmaz.
    /// </summary>
    public class DailyFlowTests
    {
        private const float Speed = 8f;
        private GameController _gc;
        private FixedDayClock _clock;

        private IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            yield return null;
            _gc = Object.FindAnyObjectByType<GameController>();
            Assert.IsNotNull(_gc);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameController.RequestedLevel = -1;
            GameController.ToursOverride = false;
            GameController.SaveDirectoryOverride = Path.Combine(Application.temporaryCachePath, "katkat_daily_test");
            if (Directory.Exists(GameController.SaveDirectoryOverride)) Directory.Delete(GameController.SaveDirectoryOverride, true);
            Directory.CreateDirectory(GameController.SaveDirectoryOverride);
            // Yeni oyun (v3) kaydı: 1–10 tamamlandı, bazı yıldızlar.
            var ids = new System.Text.StringBuilder();
            for (int i = 1; i <= 10; i++) ids.Append(i > 1 ? "," : "").Append($"\"drop_{i:0000}\"");
            File.WriteAllText(Path.Combine(GameController.SaveDirectoryOverride, KatKat.Save.SaveService.FileName),
                "{\"saveVersion\":3,\"highestUnlocked\":10,\"completed\":[" + ids + "],\"sound\":true,\"vibration\":true,\"starIds\":[\"drop_0001\"],\"starCounts\":[3]}");
            _clock = new FixedDayClock { DayId = "2026-11-06" };
            GameController.ClockOverride = _clock;
            GameController.FakeAds.Next = AdOutcome.Rewarded;
            GameController.FakeAds.DuplicateCallback = false;
            GameController.FakeAdFree.Owned = false;
            yield return Load();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameController.ClockOverride = null;
            GameController.ToursOverride = null;
            yield return null;
        }

        private IEnumerator WaitStable()
        {
            float limit = Time.realtimeSinceStartup + 20f;
            while (_gc.CurrentPhase == GameController.Phase.Animating && Time.realtimeSinceStartup < limit) yield return null;
            Assert.AreNotEqual(GameController.Phase.Animating, _gc.CurrentPhase, "Animasyon bitmedi");
        }


        [UnityTest]
        public IEnumerator LeavingDailyMidAttempt_SpendsIt_NoFreeRestartByReentering()
        {
            _gc.ShowDaily();
            _gc.PressDailyEnterForTest();
            Assert.IsTrue(_gc.StartDaily());
            _gc.ShowLevels(); // bilerek çıkış
            Assert.IsFalse(_gc.Daily.State.attemptOpen);
            Assert.AreEqual(1, _gc.Daily.AttemptsLeft);
            Assert.IsTrue(_gc.LastOutcome.Finished && !_gc.LastOutcome.Success);
            yield return null;
        }

        /// <summary>v10 P2.6: koleksiyon 22 öğeyi kategorilerle gösterir; görseller gerçek sprite; kilitli hazinenin adı gizli.</summary>
        [Test]
        public void Collection_Shows12Items_WithRealArt_TreasuresHidden()
        {
            foreach (var s in _gc.Stones.Stones)
            {
                var sp = Resources.Load<Sprite>(s.ArtKey);
                Assert.IsNotNull(sp, s.StoneId + ": görsel sprite olarak yüklenmedi (" + s.ArtKey + ")");
            }
            _gc.ShowCollection();
            var cells = new List<GameObject>();
            foreach (var rt in Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None))
                if (rt.gameObject.activeInHierarchy && rt.name.StartsWith("Item_")) cells.Add(rt.gameObject);
            // 2026-11-11: hazine bulma bölümlere bağlı olmadığından bulunmamış Gizli Hazineler gösterilmez (10 yıldız + 2 efsane).
            Assert.AreEqual(12, cells.Count);
            var tide = cells.Find(c => c.name == "Item_stone_tide");
            Assert.AreEqual("stone_tide", tide.transform.Find("Icon").GetComponent<Image>().sprite.name, "Gelgit Taşı gerçek görselle");
            Assert.IsNull(cells.Find(c => c.name == "Item_treasure_ruby_cup"), "bulunmamış hazine gösterilmez");
            Assert.AreEqual(1, Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Count(r => r.gameObject.activeInHierarchy && r.name == "Section"), "ilk kategori sabit kapsülde, efsaneler içerikte");
            Assert.IsNotNull(GameObject.Find("CategoryCapsule"), "sabit kategori kapsülü");
        }

        [UnityTest]
        public IEnumerator DailyAndCollection_BackButtonAndTabs_ReturnToMap()
        {
            string map = KatKat.UI.Loc.T("ui.map"), settings = KatKat.UI.Loc.T("ui.settings");

            // v10: günlük haritanın üstünde modal; kapatınca harita yerinde kalır.
            _gc.ShowDaily();
            Assert.IsTrue(_gc.Menu.IsMapShown, "günlük modalının altında harita");
            Assert.IsTrue(_gc.Menu.IsDailyShown);
            Assert.IsTrue(_gc.Menu.PressForTest("Back"), "günlük: kapat düğmesi");
            Assert.IsFalse(_gc.Menu.IsDailyShown);
            Assert.IsTrue(_gc.Menu.IsMapShown, "günlük → kapat → harita");

            _gc.ShowDaily();
            Assert.IsTrue(_gc.Menu.PressForTest("Dim"), "günlük: karartmaya dokunma kapatır");
            Assert.IsFalse(_gc.Menu.IsDailyShown);
            Assert.IsTrue(_gc.Menu.IsMapShown);

            // 2026-11-22: alt menüde Günlük yok (ortada Canlı Maç); Günlük Bulmaca haritanın sol sütununda rozet.
            _gc.ShowCollection();
            Assert.IsFalse(_gc.Menu.PressForTest(KatKat.UI.Loc.T("daily.short")), "taşlar: alt menüde Günlük sekmesi yok");

            _gc.ShowCollection();
            Assert.IsFalse(_gc.Menu.IsMapShown);
            Assert.IsTrue(_gc.Menu.PressForTest("Back"), "taşlar: geri düğmesi");
            Assert.IsTrue(_gc.Menu.IsMapShown, "taşlar → geri → harita");

            _gc.ShowCollection();
            Assert.IsTrue(_gc.Menu.PressForTest(map), "taşlar: Harita sekmesi");
            Assert.IsTrue(_gc.Menu.IsMapShown);

            _gc.ShowCollection();
            Assert.IsTrue(_gc.Menu.PressForTest(settings), "taşlar: Ayarlar sekmesi");
            Assert.IsFalse(_gc.Menu.IsMapShown, "ayarlar açıldı");
            Assert.IsTrue(_gc.Menu.PressForTest(map), "ayarlar: Harita sekmesi");
            Assert.IsTrue(_gc.Menu.IsMapShown);

            // Alt menü: Harita | Günlük | Mağaza (Oyna yok; 2026-11-20 Taşlar yerine Mağaza); Ayarlar haritada sağ üstte.
            string daily = KatKat.UI.Loc.T("daily.short"), stones = KatKat.UI.Loc.T("shop.tab");
            Assert.IsFalse(_gc.Menu.PressForTest("Play"), "alt menüde Oyna yok");
            Assert.IsTrue(_gc.Menu.PressForTest("DailyButton"), "harita: Günlük Bulmaca rozeti");
            Assert.IsTrue(_gc.Menu.IsMapShown && _gc.Menu.IsDailyShown, "günlük harita üstünde modal");
            _gc.Menu.CloseDaily();
            Assert.IsTrue(_gc.Menu.PressForTest(stones), "harita: Mağaza sekmesi");
            Assert.IsTrue(_gc.Menu.IsShopShown, "mağaza açıldı");
            Assert.IsTrue(_gc.Menu.PressForTest(map));
            Assert.IsTrue(_gc.Menu.PressForTest(settings), "harita: sağ üst Ayarlar");
            Assert.IsFalse(_gc.Menu.IsMapShown);
            yield return null;
        }

        private static int SaveDataVersion => KatKat.Save.SaveData.CurrentVersion;
    }
}
