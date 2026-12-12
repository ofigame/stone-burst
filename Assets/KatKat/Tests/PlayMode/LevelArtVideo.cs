using System.Collections;
using System.Collections.Generic;
using System.IO;
using KatKat.Core.Swipe;
using KatKat.Game;
using KatKat.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace KatKat.Tests
{
    /// <summary>
    /// Level Art aile oynanış videosu (K2, kullanıcı 2026-12-12: "her aile için ekran görüntüsü ve oynanış videosu"). Gerçek
    /// GameController ve kaydırma ekranı, gerçek animasyonlar; zaman sabit 30 kare/sn (Time.captureFramerate), kamera
    /// 1080×1920 dokuya. Hamleler açgözlü yakalama politikasıyla; bütçe içinde kazanan ve mümkünse roketin boşluğu geçtiği
    /// deneme seçilir. Kareler Logs/levelart/&lt;kod&gt;/video/f_00000.jpg; birleştirme tools/levelart-video.ps1.
    /// Yalnız açıkça çağrılınca çalışır: tools/unity.ps1 test-play -Filter LevelArtVideo
    /// </summary>
    [Explicit, Category("LevelArtVideo")]
    public class LevelArtVideo
    {
        private const int W = 1080, H = 1920, Fps = 30;
        private GameController _gc;
        private RenderTexture _rt;
        private Texture2D _tex;
        private Camera _cam;
        private string _dir;
        private int _frame;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameController.RequestedLevel = -1;
            GameController.ToursOverride = false;
            GameController.SaveDirectoryOverride = Path.Combine(Application.temporaryCachePath, "katkat_levelart_video");
            if (Directory.Exists(GameController.SaveDirectoryOverride)) Directory.Delete(GameController.SaveDirectoryOverride, true);
            Directory.CreateDirectory(GameController.SaveDirectoryOverride);
            SwipeMode.Override = true;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            yield return null;
            _gc = Object.FindAnyObjectByType<GameController>();
            Assert.IsNotNull(_gc);
            Time.timeScale = 1f;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureFramerate = 0;
            if (_cam != null) _cam.targetTexture = null;
            if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
            if (_tex != null) Object.Destroy(_tex);
            SwipeScreen.CaptureSize = null;
            SwipeScreen.CaptureDensity = null;
            SafeAreaFitter.NormalizedOverride = null;
            SwipeMode.Override = null;
            GameController.ToursOverride = null;
            GameController.SaveDirectoryOverride = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator C01_KristalHilal() => Record(1101, "C01");

        [UnityTest]
        public IEnumerator W01_SuKanali() => Record(1102, "W01");

        [UnityTest, Timeout(600000)]
        public IEnumerator W02_Adalar() => Record(1103, "W02");

        [UnityTest, Timeout(600000)]
        public IEnumerator W03_Degirmen() => Record(1104, "W03");

        [UnityTest, Timeout(600000)]
        public IEnumerator M01_Tapinak() => Record(1115, "M01");

        /// <summary>Güçlendiriciler: çekiç kasaya, bomba, prizma, swap (hamle harcamaz).</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator BS_Guclendirici() => Record(2, "BS", null, true);

        [UnityTest]
        public IEnumerator K01_AnahtarKulesi() => Record(1111, "K01");

        [UnityTest]
        public IEnumerator B01_Konveyor() => Record(1114, "B01");

        [UnityTest]
        public IEnumerator L01_Volkan() => Record(1107, "L01");

        [UnityTest]
        public IEnumerator T01_Hazine() => Record(1112, "T01");

        [UnityTest]
        public IEnumerator E01_Enerji() => Record(1110, "E01");

        [UnityTest]
        public IEnumerator I01_BuzMagarasi() => Record(1106, "I01");

        /// <summary>Özel taş vitrini: bütün özel taşlar tahtada, sırayla ateşlenir; sonra birkaç birleştirme hamlesi.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator SP_OzelTaslar() => Record(2, "SP", new[]
        {
            "RWBTRWB",
            "WBTxRWBT",
            "BThRTBlWT",
            "TRWbBRTW",
            "RvTWBRBW",
            "kkWuRkk",
            "kkkpTkkk",
        });

        // ---- kayıt ----------------------------------------------------------------------------------------------------------

        private IEnumerator Record(int level, string code, string[] board = null, bool boosters = false)
        {
            _dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "levelart", code, "video");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            _frame = 0;
            _cam = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
            _rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            _tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            _cam.targetTexture = _rt;
            SwipeScreen.CaptureSize = new Vector2Int(W, H);
            SwipeScreen.CaptureDensity = 2.625f;
            SafeAreaFitter.NormalizedOverride = new Rect(0f, 0f, 1f, 1f);
            Time.captureFramerate = Fps;

            var lv = GameController.LoadSwipeLevel(level);
            Assert.IsNotNull(lv, "Bölüm dosyası yok: " + level);
            int attempt = SwipeScreen.WinningAttempt(lv, 80, out bool crossing, out int used);
            Assert.GreaterOrEqual(attempt, 0, "Kazanan deneme bulunamadı");
            Debug.Log($"[LevelArtVideo] {code}: deneme {attempt}, boşluk geçişi {crossing}, {used} hamle");
            File.WriteAllText(Path.Combine(_dir, "..", "video_info.txt"), $"bölüm {level}\ndeneme {attempt}\nboşluk geçen roket {crossing}\nkullanılan hamle {used}/{lv.Moves}\n");

            _gc.OpenSwipeTest(level);
            yield return null;
            var s = _gc.Swipe;
            s.Show(GameController.SwipeData(lv, attempt), true);
            for (int i = 0; i < Fps * 2; i++) yield return Shot();       // hedef kartı
            s.SkipGoalCard();
            for (int i = 0; i < Fps / 2; i++) yield return Shot();
            var e = s.EngineForTest;
            if (boosters)
            {
                foreach (var (k, a, b) in new[] { (SwBooster.Hammer, new SwPos(5, 0), new SwPos(5, 0)), (SwBooster.Bomb, new SwPos(3, 3), new SwPos(3, 3)),
                                                  (SwBooster.Prism, new SwPos(1, 1), new SwPos(1, 1)), (SwBooster.Swap, new SwPos(2, 2), new SwPos(2, 3)) })
                {
                    bool ok = false;
                    s.StartCoroutine(Run(s.BoosterForTest(k, a, b), () => ok = true));
                    while (!ok) yield return Shot();
                    for (int i = 0; i < Fps / 2; i++) yield return Shot();
                }
                yield break;
            }
            if (board != null)
            {
                e.SetBoardForTest(board);
                e.SetMovesForTest(40);
                s.Rebuild();
                for (int i = 0; i < Fps / 2; i++) yield return Shot();
                var order = new[] { SwSpecial.RocketH, SwSpecial.Bomb, SwSpecial.Lightning, SwSpecial.RocketV, SwSpecial.Hunter, SwSpecial.Prism, SwSpecial.Vortex };
                foreach (var k in order)
                {
                    SwPos? at = null;
                    for (int r = 0; r < e.Rows && at == null; r++) for (int c = 0; c < e.Cols; c++) if (e.Cells[r, c].Special == k) { at = new SwPos(r, c); break; }
                    if (at == null || e.Result != SwResult.Playing) continue;
                    bool fired = false;
                    s.StartCoroutine(Run(s.PlayForTest(at.Value, at.Value), () => fired = true));
                    while (!fired) yield return Shot();
                    for (int i = 0; i < Fps / 2; i++) yield return Shot();
                }
                for (int n = 0; n < 6 && e.Result == SwResult.Playing; n++)
                {
                    var m = SwipeScreen.CaptureMove(e);
                    bool done2 = false;
                    s.StartCoroutine(Run(s.PlayForTest(m.A, m.Tap ? m.A : m.B), () => done2 = true));
                    while (!done2) yield return Shot();
                    for (int i = 0; i < Fps / 3; i++) yield return Shot();
                }
                for (int i = 0; i < Fps; i++) yield return Shot();
                yield break;
            }
            int guard = 0;
            while (e.Result == SwResult.Playing && guard++ < 60)
            {
                var m = SwipeScreen.CaptureMove(e);
                bool done = false;
                s.StartCoroutine(Run(s.PlayForTest(m.A, m.Tap ? m.A : m.B), () => done = true));
                // Aşama değişince ekran yeniden kurulur ve hamle eşyordamı durur: girdi yeniden açılınca sürer (en çok 8 sn).
                for (int w = 0; !done && w < Fps * 8; w++) { yield return Shot(); if (w > Fps && s.InputOpenForTest) break; }
                for (int i = 0; i < Fps / 3; i++) yield return Shot();   // hamleler arası kısa bekleme
            }
            for (int i = 0; i < Fps * 3; i++) yield return Shot();       // bitiş paneli
            Assert.AreEqual(SwResult.Win, e.Result, "Video kazanan denemeyle bitmeli");
        }

        private static IEnumerator Run(IEnumerator it, System.Action done) { yield return it; done(); }

        private IEnumerator Shot()
        {
            // Batch kipinde WaitForEndOfFrame tetiklenmez: bir kare ilerle, kamerayı elle doku hedefine çiz.
            yield return null;
            Canvas.ForceUpdateCanvases();
            _cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = _rt;
            _tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            _tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(_dir, $"f_{_frame++:00000}.jpg"), _tex.EncodeToJPG(90));
        }

    }
}
