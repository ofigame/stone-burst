using System.Collections;
using System.IO;
using KatKat.Core.Swipe;
using KatKat.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace KatKat.Tests
{
    /// <summary>
    /// Master V2 A2 oynanış dumanı (gerçek GameController ve ekran): bayrak açıkken 1–3. bölüm açılır, ipucu hamleleri
    /// gerçek animasyonlarla oynanır; her tur sonunda görünüm motorla birebir (düzeltme gerekmez), hata günlüğü yok,
    /// bölüm kazanma ya da kaybetme paneliyle biter. Geçersiz kaydırma hamle düşürmez.
    /// </summary>
    public class SwipeA2PlayTests
    {
        private GameController _gc;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameController.RequestedLevel = -1;
            GameController.ToursOverride = false;
            GameController.SaveDirectoryOverride = Path.Combine(Application.temporaryCachePath, "katkat_swipe_a2_test");
            if (Directory.Exists(GameController.SaveDirectoryOverride)) Directory.Delete(GameController.SaveDirectoryOverride, true);
            Directory.CreateDirectory(GameController.SaveDirectoryOverride);
            SwipeMode.Override = true;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            yield return null;
            _gc = Object.FindAnyObjectByType<GameController>();
            Assert.IsNotNull(_gc);
            Time.timeScale = 4f;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            SwipeMode.Override = null;
            GameController.ToursOverride = null;
            GameController.SaveDirectoryOverride = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Levels1to10_PlayToEnd_ViewsStayInSync([Values(0, 1, 2, 3, 4, 5, 6, 7, 8, 9)] int index)
        {
            _gc.OpenSwipe(index);
            yield return null;
            var s = _gc.Swipe;
            Assert.IsNotNull(s);
            s.SkipGoalCard();
            var e = s.EngineForTest;
            Assert.IsNotNull(e, "Bölüm dosyası motorla açılmalı.");
            Assert.AreEqual(index + 1, e.Level.Id);

            // Geçersiz kaydırma: hamle düşmez, tahta aynı kalır.
            int moves0 = e.MovesLeft;
            if (FindInvalid(e, out var ia, out var ib))
            {
                yield return s.PlayForTest(ia, ib);
                Assert.AreEqual(moves0, e.MovesLeft);
            }

            for (int turn = 0; turn < 40 && e.Result == SwResult.Playing; turn++)
            {
                Assert.IsTrue(e.FindHint(out var a, out var b), "Kararlı tahtada hamle olmalı (gerekirse karıştırılır).");
                int before = e.MovesLeft;
                yield return s.PlayForTest(a, b);
                Assert.AreEqual(before - 1, e.MovesLeft, "Geçerli hamle tek hamle.");
                Assert.AreEqual(0, s.LastSyncFixes, $"Tur {turn}: görünüm motordan ayrıştı.");
            }
            Assert.AreNotEqual(SwResult.Playing, e.Result);
            Assert.IsTrue(s.EndVisible, "Bölüm sonu paneli açılmalı.");
            Debug.Log($"[SwipeA2] Bölüm {index + 1}: {e.Result}, kalan hamle {e.MovesLeft}, puan {e.Score}, yıldız {e.Stars}");
        }

        private static bool FindInvalid(SwEngine e, out SwPos a, out SwPos b)
        {
            for (int r = 0; r < e.Rows; r++)
                for (int c = 0; c + 1 < e.Cols; c++)
                {
                    a = new SwPos(r, c); b = new SwPos(r, c + 1);
                    if (!e.At(a).HasStone || !e.At(b).HasStone || e.At(a).IsSpecial || e.At(b).IsSpecial) continue;
                    if (!e.Clone().Swap(a, b).Valid) return true;
                }
            a = b = default;
            return false;
        }
    }
}
