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
        public IEnumerator Levels1to30_PlayToEnd_ViewsStayInSync([NUnit.Framework.Range(0, 29)] int index)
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

            int phase0 = e.Phase;
            for (int turn = 0; turn < 40 && e.Result == SwResult.Playing; turn++)
            {
                if (s.GoalCardVisible) s.SkipGoalCard();   // aşama geçişinde yeni hedef kartı
                if (e.HasEnv) Assert.AreEqual(e.EnvTotal, e.EnvBalance(), "su/kum korunumu");
                Assert.IsTrue(e.FindHint(out var a, out var b), "Kararlı tahtada hamle olmalı (gerekirse karıştırılır).");
                int before = e.MovesLeft;
                yield return s.PlayForTest(a, b);
                Assert.AreEqual(before - 1, e.MovesLeft, "Geçerli hamle tek hamle.");
                Assert.AreEqual(0, s.LastSyncFixes, $"Tur {turn}: görünüm motordan ayrıştı.");
            }
            Assert.AreNotEqual(SwResult.Playing, e.Result);
            if (e.Level.Phases.Count > 0 && e.Result == SwResult.Win) Assert.AreEqual(e.Level.Phases.Count, e.Phase - phase0);
            Assert.IsTrue(s.EndVisible, "Bölüm sonu paneli açılmalı.");
            Debug.Log($"[SwipeA2] Bölüm {index + 1}: {e.Result}, kalan hamle {e.MovesLeft}, puan {e.Score}, yıldız {e.Stars}");
        }

        /// <summary>A7: katalog bölümlerinden örnek (her odak bandından; dişli, su+vana, enerji, kum, buz, lav, portal, birleşik, çok aşama, final).</summary>
        [UnityTest]
        public IEnumerator Catalog_PlayToEnd_ViewsStayInSync([Values(30, 44, 99, 129, 179, 229, 279, 349, 449, 599, 749, 999)] int index)
            => Levels1to30_PlayToEnd_ViewsStayInSync(index);

        [UnityTest]
        public IEnumerator PhaseLevel_TransitionRebuildsBoard_ViewsStayInSync()
        {
            _gc.OpenSwipe(1005); // geliştirme prototipi proto_phase (1006. sıra)
            yield return null;
            var s = _gc.Swipe;
            s.SkipGoalCard();
            var e = s.EngineForTest;
            Assert.AreEqual(1, e.Level.Phases.Count);
            e.SetMovesForTest(80);
            int turn = 0;
            while (e.Phase == 0 && e.Result == SwResult.Playing && turn++ < 80)
            {
                Assert.IsTrue(e.FindHint(out var a, out var b));
                yield return s.PlayForTest(a, b);
            }
            Assert.AreEqual(1, e.Phase, "ilk aşama bitmeli");
            Assert.IsTrue(s.GoalCardVisible, "aşama geçişinde yeni hedef kartı");
            int left = e.MovesLeft;
            s.SkipGoalCard();
            for (int k = 0; k < 5 && e.Result == SwResult.Playing; k++)
            {
                Assert.IsTrue(e.FindHint(out var a, out var b));
                yield return s.PlayForTest(a, b);
                Assert.AreEqual(0, s.LastSyncFixes, "ikinci aşamada görünüm motordan ayrıştı");
            }
            Assert.AreEqual(left - 5, e.MovesLeft, "kalan hamle ikinci aşamaya taşınır");
        }

        /// <summary>
        /// A5 ölçüm (editör, batch): bölüm 5 (birleşim), 17 (su rotası) ve 19 (konveyör) oynanırken kare süresi ve kare başı GC ayırması.
        /// Cihaz ölçümü ertelendi (kullanıcı 2026-12-11: denemeler sona). Eşik gevşek: yalnız gerilemeyi yakalar.
        /// </summary>
        [UnityTest]
        public IEnumerator Profile_FrameTimeAndGc([Values(4, 16, 18)] int index)
        {
            _gc.OpenSwipe(index);
            yield return null;
            var s = _gc.Swipe;
            s.SkipGoalCard();
            var e = s.EngineForTest;
            e.SetMovesForTest(40);
            var frames = new System.Collections.Generic.List<float>();
            long gc0 = System.GC.GetTotalMemory(false);
            int collections0 = System.GC.CollectionCount(0);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int turn = 0; turn < 8 && e.Result == SwResult.Playing; turn++)
            {
                Assert.IsTrue(e.FindHint(out var a, out var b));
                bool done = false;
                s.StartCoroutine(Wrap(s.PlayForTest(a, b), () => done = true));
                var last = watch.Elapsed.TotalMilliseconds;
                while (!done) { yield return null; var now = watch.Elapsed.TotalMilliseconds; frames.Add((float)(now - last)); last = now; }
            }
            frames.Sort();
            float avg = 0f; foreach (var x in frames) avg += x; avg /= Mathf.Max(1, frames.Count);
            float p95 = frames.Count > 0 ? frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * 0.95f))] : 0f;
            int gcRuns = System.GC.CollectionCount(0) - collections0;
            Debug.Log($"[A5-ölçüm] bölüm {index + 1}: {frames.Count} kare, ortalama {avg:0.0} ms, p95 {p95:0.0} ms, GC0 {gcRuns}, bellek farkı {(System.GC.GetTotalMemory(false) - gc0) / 1024} KB");
            Assert.Greater(frames.Count, 10);
        }

        /// <summary>
        /// A5: kazanınca ödül kayda hemen yazılır (panel ödülü gösterir), haritaya dönüşte sunum oynar ve bekleyen kayıt düşer;
        /// sunum altın eklemez. Aynı bölüm tekrar kazanılınca altın yok. Kazanılan bölümden sonra harita bir sonraki düğümü açar.
        /// </summary>
        [UnityTest]
        public IEnumerator Reward_SaveFirst_MapPresentation_ReplayNoGold()
        {
            var meta = _gc.SaveService.Data.meta;
            int gold0 = meta.ingots;
            _gc.OpenSwipe(0);
            yield return null;
            var s = _gc.Swipe;
            s.SkipGoalCard();
            var e = s.EngineForTest;
            e.SetMovesForTest(60);
            for (int turn = 0; turn < 60 && e.Result == SwResult.Playing; turn++)
            {
                Assert.IsTrue(e.FindHint(out var a, out var b));
                yield return s.PlayForTest(a, b);
            }
            Assert.AreEqual(SwResult.Win, e.Result);
            Assert.IsTrue(s.EndVisible);
            var r = s.RewardForTest;
            Assert.IsTrue(r.Has && r.FirstWin);
            Assert.AreEqual(30 + e.Stars * 5, r.Gold);
            // Kayıt önce: dosyadan yeniden okununca ödül ve bekleyen sunum orada.
            var disk = JsonUtility.FromJson<KatKat.Save.SaveData>(File.ReadAllText(Path.Combine(GameController.SaveDirectoryOverride, KatKat.Save.SaveService.FileName)));
            Assert.AreEqual(gold0 + r.Gold, disk.meta.ingots, "ödeme diske yazıldı");
            Assert.AreEqual(1, disk.meta.swipe.pending.Count);
            Assert.AreEqual(gold0 + r.Gold, meta.ingots);

            s.ContinueForTest();
            yield return null;
            Assert.IsTrue(_gc.Menu.SwipeRewardPlaying, "haritada sunum oynar");
            for (float t = 0; t < 6f && _gc.Menu.SwipeRewardPlaying; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsFalse(_gc.Menu.SwipeRewardPlaying);
            Assert.AreEqual(0, meta.swipe.pending.Count);
            Assert.AreEqual(gold0 + r.Gold, meta.ingots, "sunum ödeme yapmaz");
            Assert.AreEqual(2, meta.swipe.NextLevel);

            // Tekrar kazanma: altın yok.
            _gc.OpenSwipe(0);
            yield return null;
            s = _gc.Swipe; s.SkipGoalCard(); e = s.EngineForTest; e.SetMovesForTest(60);
            for (int turn = 0; turn < 60 && e.Result == SwResult.Playing; turn++)
            {
                Assert.IsTrue(e.FindHint(out var a, out var b));
                yield return s.PlayForTest(a, b);
            }
            Assert.AreEqual(SwResult.Win, e.Result);
            Assert.IsFalse(s.RewardForTest.FirstWin);
            Assert.AreEqual(0, s.RewardForTest.Gold);
            Assert.AreEqual(gold0 + r.Gold, meta.ingots);
        }

        private static IEnumerator Wrap(IEnumerator it, System.Action done) { yield return it; done(); }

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
