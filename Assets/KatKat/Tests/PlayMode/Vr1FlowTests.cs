using System.Collections;
using System.IO;
using System.Linq;
using KatKat.Game;
using KatKat.Meta;
using KatKat.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace KatKat.Tests
{
    /// <summary>
    /// vr1 P1 prototipi (03_KOLEKSIYON_ODUL, 06_TEST_KABUL C01/C03/C06) gerçek GameController ile: anahtar kapalıyken eski
    /// kart; açıkken buzlu taş, haritaya dönüşte tek özet (tekrar girişte çift yıldız yok), eşikte taş bir kez kazanılır,
    /// kabuk kırılınca vitrin açılır.
    /// </summary>
    public class Vr1FlowTests
    {
        private GameController _gc;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameController.RequestedLevel = -1;
            GameController.ToursOverride = false;
            GameController.DropCrateLayoutOverride = 0; // kasa seçim kartı açılmasın (kasasız, iki hazır sıra)
            GameController.SaveDirectoryOverride = Path.Combine(Application.temporaryCachePath, "katkat_vr1_test");
            if (Directory.Exists(GameController.SaveDirectoryOverride)) Directory.Delete(GameController.SaveDirectoryOverride, true);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            yield return null;
            _gc = Object.FindAnyObjectByType<GameController>();
            Assert.IsNotNull(_gc);
        }

        [TearDown]
        public void TearDown()
        {
            Vr1Proto.Override = null;
            GameController.DropCrateLayoutOverride = null;
            KatKat.UI.Vr2.Enabled = true;
            GameController.ToursOverride = null;
        }

        private void Progress(int n, int extraStars = 0)
        {
            var d = _gc.SaveService.Data;
            for (int i = 0; i < n; i++)
            {
                _gc.SaveService.MarkCompleted(_gc.Catalog.IdAt(i), i, _gc.Catalog.Count);
                _gc.SaveService.RecordStars(_gc.Catalog.IdAt(i), 2);
            }
            d.meta.dailyStars = extraStars;
        }

        private static GameObject Find(string name)
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.gameObject.activeInHierarchy && t.name == name) return t.gameObject;
            return null;
        }

        [UnityTest]
        public IEnumerator ProtoOff_KeepsOldCard_NoReturnFx()
        {
            Vr1Proto.Override = false;
            Progress(10);
            _gc.SaveService.Data.meta.mapSeenStars = 0;
            _gc.SaveService.Data.meta.mapSeenLevels = 0;
            _gc.ShowLevels();
            yield return null;
            Assert.IsNotNull(Find("Lock"), "eski kilitli kart");
            Assert.IsNull(Find("IceRim"));
            Assert.IsNull(_gc.Menu.Vr1Fx, "anahtar kapalı: dönüş animasyonu yok");
            Assert.AreEqual(_gc.SaveService.Data.TotalStars, _gc.SaveService.Data.meta.mapSeenStars, "görülme işareti yine güncellenir");
        }

        private IEnumerator WaitStable()
        {
            float limit = Time.realtimeSinceStartup + 20f;
            while ((_gc.CurrentPhase == GameController.Phase.Animating || _gc.IsCelebrating) && Time.realtimeSinceStartup < limit) yield return null;
        }

        /// <summary>2026-12-03: Test listesi; düğme yalnız prototip anahtarı açıkken. 2026-12-04: ilk 20 bölüm gerçek 3D tahtada
        /// (Board3DBridge açık, 3D yükseklikler mantıkla eşit, patlatınca 3D'de de iner), 21.–30. katmanlı yapı kalın taş görünümüyle;
        /// ana bölümde 3D tahta ve kalın görünüm kapalı.</summary>
        [UnityTest]
        public IEnumerator TestList_StackLevels_ThickView_MainUntouched()
        {
            // 2026-12-04: liste yalnız blok indirme (15 bölüm, 7→11 kolon, her kolonda kolay/orta/zor).
            Assert.AreEqual(15, GameController.PilotCount);
            Vr1Proto.Override = false;
            _gc.ShowLevels();
            yield return null;
            Assert.IsNull(Find("PilotButton"), "anahtar kapalıyken düğme yok");
            Vr1Proto.Override = true;
            _gc.ShowLevels();
            yield return null;
            Assert.IsNotNull(Find("PilotButton"));
            _gc.ShowPilots();
            Assert.AreEqual(7, _gc.Trial(0).Width, "ilk bölüm 7 kolon");
            Assert.AreEqual(11, _gc.Trial(14).Width, "15. bölüm 11 kolon");
            for (int i = 1; i < GameController.PilotCount; i++) Assert.GreaterOrEqual(_gc.Trial(i).Width, _gc.Trial(i - 1).Width, "kolon artar");
            GameController.DropSeedOverride = 3;
            _gc.StartV1(0);
            yield return null;
            Assert.IsTrue(_gc.InV1Test);
            Assert.AreEqual("drop_01", _gc.CurrentLevel.Id);
            Assert.IsTrue(_gc.Session.State.DropMode);
            Assert.IsTrue(_gc.Hud.NoGoals, "hedef kartı yerine güç bandı");
            Assert.IsTrue(_gc.Hud.TrayVisible, "roket/prizma tepsisi görünür");
            Assert.IsTrue(KatKat.Board3D.Board3DBridge.IsOn, "blok indirmede gerçek 3D tahta");
            Assert.IsTrue(KatKat.View.StackView.Hidden3D, "2B taş gövdesi çizilmez");
            _gc.Hud.HideRuleCard(false);
            _gc.DropStepsForTest(30);
            Assert.Greater(_gc.DropBlockCount, 1, "bloklar iner ve oturur");
            _gc.DropSettleForTest();
            var br = KatKat.Board3D.Board3DBridge.Instance;
            yield return null;
            br.SettleForTest();
            Assert.AreEqual(0f, _gc.Hud.DropProgressShown, 1e-4f, "dizme aşamasında yüzde 0");
            // 2026-12-06: 3 renkli ilk bölümde dolum sonrası kendiliğinden patlama başlayabilir; karşılaştırma patlama ve düşüşler bitince.
            float tw = Time.realtimeSinceStartup;
            while ((_gc.CurrentPhase.ToString() != "Idle" || _gc.DropLooseCount > 0) && Time.realtimeSinceStartup - tw < 15f) yield return null;
            br.SettleForTest();
            var b3 = _gc.Session.State.Board;
            for (int y = 0; y < b3.Height; y++)
                for (int x = 0; x < b3.Width; x++)
                    Assert.AreEqual(b3[x, y].Layers.Count, br.Renderer.Height(y, x), $"3D yükseklik ({x},{y})");
            GameController.DropSeedOverride = null;
            _gc.StartLevel(0);
            yield return null;
            Assert.IsFalse(_gc.Hud.DropHeader, "ana bölümde eski üst alan");
            yield return null;
            Assert.IsFalse(KatKat.View.StackView.Thick, "ana bölümde ince taş");
            Assert.IsFalse(KatKat.Board3D.Board3DBridge.IsOn, "ana bölümde 3D tahta yok");
            Assert.IsFalse(KatKat.View.StackView.Hidden3D, "ana bölümde 2B taşlar çizilir");
        }

        /// <summary>
        /// 2026-12-04 blok indirme fiziği: her taş kendi engeline kadar iner (havada taş kalmaz, kat 2 yalnız kat 1 üstünde); blok
        /// sürüklemeyle yönlenir; patlamadan sonra desteksiz taşlar düşer.
        /// </summary>
        [UnityTest]
        public IEnumerator Drop_StonePhysics_Steer_AndPopSettles()
        {
            Vr1Proto.Override = true;
            GameController.DropSeedOverride = 11;
            _gc.StartV1(0);
            yield return null;
            _gc.Hud.HideRuleCard(false);
            Assert.IsTrue(_gc.Hud.DropHeader, "blok indirme üst alanı");
            Assert.AreEqual(0f, _gc.Hud.DropProgressShown, 1e-4f);
            Assert.Greater(_gc.Hud.DropPreviewShown, 0, "ilk blok pencerede hazır");
            _gc.DropStepsForTest(3);
            Assert.IsTrue(_gc.DropPieceActive, "blok doğdu");
            int c0 = _gc.DropPieceColumnMin;
            bool moved = _gc.DropSteer(c0 > 0 ? -1 : 1);
            Assert.IsTrue(moved, "blok yana kayar");
            Assert.AreEqual(c0 + (c0 > 0 ? -1 : 1), _gc.DropPieceColumnMin);
            for (int round = 0; round < 6; round++)
            {
                _gc.DropStepsForTest(10);
                _gc.DropSettleForTest();
                var b = _gc.Session.State.Board;
                Assert.IsFalse(KatKat.Core.DropBlocks.Settle(b.Clone()), "havada taş yok");
                // Bir grup varsa patlat: üstündekiler oturur.
                var comps = KatKat.Core.GroupFinder.AllComponents(b);
                var big = comps.Find(c => c.Count >= 3);
                if (big == null || _gc.Session.State.Status != KatKat.Core.GameStatus.Idle) continue;
                _gc.OnCellPressed(b.X(big[0]), b.Y(big[0]));
                float t0 = Time.realtimeSinceStartup;
                while (_gc.CurrentPhase != GameController.Phase.Idle && Time.realtimeSinceStartup - t0 < 8f) yield return null;
                int looseAfter = _gc.DropLooseCount;
                _gc.DropSettleForTest();
                Assert.IsFalse(KatKat.Core.DropBlocks.Settle(_gc.Session.State.Board.Clone()), $"patlamadan sonra havada taş yok (faz {_gc.CurrentPhase}, durum {_gc.Session.State.Status}, serbest {looseAfter}→{_gc.DropLooseCount}, tur {round})");
            }
            GameController.DropSeedOverride = null;
        }

        /// <summary>
        /// 2026-12-04 blok indirme iki aşama; 2026-12-05 kaydırma oyunu (kullanıcı: "blokları yine indirecek oyuncu. Ve tüm taşlar tahtaya
        /// indiğinde grup olan taşlar patlayacak. Kalanlar ise kaydırma ile oynanmaya devam edilecek"; "inen bloklarda taşlardan biri
        /// sürpriz bağımsız bir taş olacak"; "vananın açılması otomatik grupların patlaması sonrasında açılacak"): dizmede dokunuş patlatmaz
        /// ve hamle harcamaz; tahta dolunca gruplar kendiliğinden patlar, sürpriz taşlar grup kurmayan renge bürünür, vana sonra açılır;
        /// geçerli kaydırma bir hamle harcar ve taş patlatır.
        /// </summary>
        [UnityTest]
        public IEnumerator Drop_TwoPhases_FillThenAutoPopThenSwap()
        {
            Vr1Proto.Override = true;
            GameController.DropSeedOverride = 7;
            _gc.StartV1(2); // 3. bölüm zor: blokta sürpriz taş
            yield return null;
            _gc.Hud.HideRuleCard(false);
            var s = _gc.Session.State;
            _gc.DropStepsForTest(4);
            var b = s.Board;
            var g0 = KatKat.Core.GroupFinder.AllComponents(b).Find(c => c.Count >= 3);
            if (g0 != null)
            {
                _gc.OnCellPressed(b.X(g0[0]), b.Y(g0[0]));
                Assert.AreEqual(GameController.Phase.Idle, _gc.CurrentPhase, "dizmede patlatma yok");
            }
            int moves = s.MovesLeft;
            for (int i = 0; i < 400 && !s.DropFilled && s.Status == KatKat.Core.GameStatus.Idle; i++) _gc.DropStepsForTest(4);
            Assert.IsTrue(s.DropFilled, "tepeye varınca dizme biter");
            Assert.AreEqual(moves, s.MovesLeft, "dizme hamle harcamaz");
            int mystery = 0;
            for (int i = 0; i < b.Count; i++) if (b[i].Mystery && b[i].Layers.Count > 0) mystery++;
            Assert.Greater(mystery, 0, "inen bloklarda sürpriz taş var");
            Assert.IsFalse(_gc.DropWaterState.Started, "vana kendiliğinden patlamalardan önce açılmaz");
            float t0 = Time.realtimeSinceStartup;
            while (!_gc.DropSettled && s.Status == KatKat.Core.GameStatus.Idle && Time.realtimeSinceStartup - t0 < 60f) yield return null;
            Assert.IsTrue(_gc.DropSettled, "kendiliğinden patlamalar biter");
            Assert.AreEqual(moves, s.MovesLeft, "kendiliğinden patlama hamle harcamaz");
            for (int i = 0; i < b.Count; i++) Assert.IsFalse(b[i].Mystery && b[i].Layers.Count > 0, "sürpriz taşlar büründü");
            yield return null;
            yield return null;
            Assert.IsTrue(_gc.DropWaterState.Started, "vana açıldı");
            // Kendiliğinden patlamalar dinince geçerli bir kaydırma bul ve yap.
            t0 = Time.realtimeSinceStartup;
            while ((_gc.CurrentPhase != GameController.Phase.Idle || _gc.DropLooseCount > 0 || KatKat.Core.LineMatch.Any(b)) && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            int sx = -1, sy = -1;
            for (int y = b.Height - 1; y >= 0 && sx < 0; y--)
                for (int x = 0; x + 1 < b.Width && sx < 0; x++)
                    if (KatKat.Core.RulesEngine.ValidateSwapFast(b, x, y, x + 1, y, true)) { sx = x; sy = y; }
            if (sx >= 0)
            {
                int stones = KatKat.Core.DropBlocks.Stones(b);
                int m0 = s.MovesLeft;
                _gc.DropSwapTry(sx, sy, 0);
                Assert.AreEqual(m0 - 1, s.MovesLeft, "kaydırma bir hamle");
                Assert.Less(KatKat.Core.DropBlocks.Stones(b), stones, "kaydırmayla grup patlar");
            }
            GameController.DropSeedOverride = null;
        }
        /// <summary>
        /// 2026-12-05 kar bölümü (kullanıcı: "Su bölümündeki mekanizma olacak. ve suyun aktığı ağız kar püskürtecek"; "altta beyaz boyadığım
        /// gibi yağacak kar"): 1. bölümde vana açılınca kar alttan birikir; sürpriz taşlar büründükten sonra başlar.
        /// </summary>
        /// <summary>
        /// 2026-12-06 kasa dizilimi (kullanıcı: V vadisi 5,4,3,2,1,…; "seviye ilerler alt zırh üst normal olur"): 5. bölümde V vadisi, alt
        /// iki sıra çelik; her kasanın altında taş; dolumda taşlar kasaların üstüne oturur.
        /// </summary>
        [UnityTest]
        public IEnumerator Drop_CratesValleyAndFill()
        {
            Vr1Proto.Override = true;
            GameController.DropSeedOverride = 5;
            GameController.DropCrateLayoutOverride = 1;
            _gc.StartV1(4); // drop_05: 8 kolon orta, su; zırh alttaki iki sıra ahşap
            yield return null;
            _gc.Hud.HideRuleCard(false);
            var s = _gc.Session.State;
            var b = s.Board;
            int crates = 0, steel = 0, want = 0;
            for (int x = 0; x < b.Width; x++) { int h = GameController.CrateHeight(1, x, b.Width); want += h; }
            for (int i = 0; i < b.Count; i++) { if (b[i].Crate > 0) crates++; if (b[i].Crate == 2) steel++; }
            Assert.AreEqual(want, crates, "V vadisi");
            Assert.AreEqual(0, steel, "8 kolonda kasalar ahşap");
            // Her kasanın altında bir taş; dipteki CrateFloorRows satırın boş hücreleri de taşla dolu (kasada olsa boşta olsa).
            int floor = GameController.CrateFloorRows(b.Width), extra = 0;
            for (int x = 0; x < b.Width; x++) extra += Mathf.Max(0, floor - GameController.CrateHeight(1, x, b.Width));
            Assert.AreEqual(crates + extra, KatKat.Core.DropBlocks.Stones(b), "kasa altı + dip satır taşları");
            for (int k = 0; k < floor; k++)
                for (int x = 0; x < b.Width; x++) Assert.AreEqual(1, b[x, b.Height - 1 - k].Layers.Count, "dip satırlarda boş hücre yok");
            Assert.IsFalse(KatKat.Core.LineMatch.Any(b), "dip taşları sıra kurmaz");
            for (int i = 0; i < 400 && !s.DropFilled && s.Status == KatKat.Core.GameStatus.Idle; i++) _gc.DropStepsForTest(4);
            for (int i = 0; i < b.Count; i++) if (b[i].Crate > 0) Assert.AreEqual(1, b[i].Layers.Count, "kasanın altında tek taş; üstüne taş binmez");
            GameController.DropSeedOverride = null;
            GameController.DropCrateLayoutOverride = null;
        }

        /// <summary>2026-12-06: kasalı bölümde (13. bölümden önce) kar yağmaz, hamle sınırsız kalır; kolay bölümde tek görev; ilk bölümlerde blokta sürpriz taş.</summary>
        [UnityTest]
        public IEnumerator Drop_CratesStopSnowBeforeAdvanced()
        {
            Vr1Proto.Override = true;
            GameController.DropSeedOverride = 5;
            GameController.DropCrateLayoutOverride = 1;
            _gc.StartV1(0);
            yield return null;
            _gc.Hud.HideRuleCard(false);
            var s = _gc.Session.State;
            Assert.AreEqual("snow", _gc.CurrentLevel.DropFlow);
            Assert.AreEqual(0, _gc.DropLevelTier, "1. bölüm kolay");
            Assert.AreEqual(1, s.Goals.Count, "kolayda tek görev taşı");
            Assert.IsTrue(_gc.DropCrateNoSnow, "kasalı bölümde kar kapalı");
            Assert.IsFalse(_gc.DropWaterOn, "kar akışı yok");
            Assert.Greater(s.MovesLeft, 1000, "hamle yine sınırsız");
            for (int i = 0; i < 400 && !s.DropFilled && s.Status == KatKat.Core.GameStatus.Idle; i++) _gc.DropStepsForTest(4);
            // 2026-12-06 (kullanıcı: "ilk bölümler 3 renk taş olsun. Bloklardan biri soru işareti olsun"): 1. bölümde blokta sürpriz taş.
            Assert.IsTrue(GameController.DropLevelMystery(1), "ilk bölümde sürpriz taş");
            GameController.DropSeedOverride = null;
            GameController.DropCrateLayoutOverride = null;
        }

        [UnityTest]
        public IEnumerator Drop_SnowRisesFromBottom()
        {
            Vr1Proto.Override = true;
            GameController.DropSeedOverride = 3;
            GameController.DropCrateLayoutOverride = 0; // kasasız: kar açık
            _gc.StartV1(0);
            yield return null;
            _gc.Hud.HideRuleCard(false);
            var s = _gc.Session.State;
            var b = s.Board;
            Assert.AreEqual(KatKat.Core.DropFlowKind.Snow, _gc.DropWaterState.Kind);
            for (int i = 0; i < 400 && !s.DropFilled && s.Status == KatKat.Core.GameStatus.Idle; i++) _gc.DropStepsForTest(4);
            float t0 = Time.realtimeSinceStartup;
            while (!_gc.DropSettled && s.Status == KatKat.Core.GameStatus.Idle && Time.realtimeSinceStartup - t0 < 60f) yield return null;
            if (s.Status != KatKat.Core.GameStatus.Idle) { GameController.DropSeedOverride = null; yield break; } // görevler kendiliğinden bitti
            t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 4f && s.Status == KatKat.Core.GameStatus.Idle) yield return null;
            if (s.Status != KatKat.Core.GameStatus.Idle) { GameController.DropSeedOverride = null; yield break; }
            float snow = 0f;
            for (int x = 0; x < b.Width; x++) snow += _gc.DropSnowAt(x, b.Height - 1);
            Assert.Greater(snow, 0.05f, "kar alttan birikir");
            float top = 0f;
            for (int x = 0; x < b.Width; x++) top += _gc.DropSnowAt(x, 0);
            Assert.AreEqual(0f, top, 1e-3f, "kar tepeden başlamaz");
            GameController.DropSeedOverride = null;
        }
        /// <summary>2026-12-04 blok indirme: tahtadaki her taşa dokunuş arayüze takılmadan doğru hücreye ulaşır.</summary>
        [UnityTest]
        public IEnumerator Drop_EveryStoneTapReachesItsCell()
        {
            Vr1Proto.Override = true;
            foreach (int lv in new[] { 0, 14 })
            {
                GameController.DropSeedOverride = 5;
                _gc.StartV1(lv);
                yield return null;
                _gc.Hud.HideRuleCard(false);
                _gc.DropStepsForTest(40);
                _gc.DropSettleForTest();
                yield return null;
                KatKat.Board3D.Board3DBridge.Instance.SettleForTest();
                yield return null;
                var b = _gc.Session.State.Board;
                var bad = new System.Collections.Generic.List<string>();
                for (int y = 0; y < b.Height; y++)
                    for (int x = 0; x < b.Width; x++)
                    {
                        if (b[x, y].Layers.Count == 0) continue;
                        var why = _gc.DropTapProbe(x, y);
                        if (why != null) bad.Add($"({x},{y}) k{b[x, y].Layers.Count}: {why}");
                    }
                Assert.IsEmpty(bad, $"bölüm {lv + 1}: " + string.Join("; ", bad));
            }
            GameController.DropSeedOverride = null;
        }

        /// <summary>
        /// 2026-11-23 kova kipi (test bölümleri): kova güç bandının ortasında, tepside iki yuva; kovanın rengindeki grup kovayı
        /// doldurur (gösterim mantıkla eşit), kovaya dokununca yarım kova gider, yenisi gelir, eksik kısım sıranın sonunda.
        /// </summary>
        [UnityTest]
        public IEnumerator Catalog_BucketLevel_FillsAndSendsBucket()
        {
            // 2026-11-25: test alanı su bölümlerine geçti; torba bölümü katalogdan (15. bölüm).
            _gc.StartLevel(14);
            yield return null;
            _gc.Hud.HideRuleCard(false);
            Assert.AreEqual("level_015", _gc.CurrentLevel.Id);
            Assert.IsTrue(_gc.BucketLevel, "15. bölüm torbalı");
            Assert.IsTrue(_gc.Hud.BucketMode);
            Assert.IsTrue(_gc.TimedActive, "kovalı bölüm süreli");
            var st = _gc.Session.State;
            Assert.AreEqual(st.Bucket.Color, _gc.Hud.BucketShownColor);
            Assert.AreEqual(st.Bucket.Need, _gc.Hud.BucketShownNeed);
            Assert.AreEqual(0f, _gc.Hud.BucketShownSwell, 0.01f, "torba boş gelir (şişmemiş)");
            _gc.Board.Director.TimeScale = 10f;
            // Kovanın renginde bir grup bul ve dokun (kova dolarsa kendisi gider; yarım kalırsa elle gönderilir).
            var b = st.Board;
            var color = st.Bucket.Color;
            int need = st.Bucket.Need;
            var group = KatKat.Core.GroupFinder.AllComponents(b).FirstOrDefault(g => g.Count >= KatKat.Core.GroupFinder.MinGroup && b[g[0]].Top == color);
            Assert.IsNotNull(group, "kova renginde grup var");
            _gc.OnCellPressed(b.X(group[0]), b.Y(group[0]));
            yield return WaitStable();
            for (int i = 0; i < 120 && _gc.Hud.BucketBusy; i++) yield return null;
            _gc.Hud.BucketFinishForTest();
            st = _gc.Session.State;
            Assert.AreEqual(st.Bucket.Color, _gc.Hud.BucketShownColor, "gösterim mantıkla eşit (renk)");
            Assert.AreEqual(st.Bucket.Have, _gc.Hud.BucketShownHave, "gösterim mantıkla eşit (dolum)");
            if (st.Bucket.Have > 0) Assert.Greater(_gc.Hud.BucketShownSwell, 0f, "taş girince torba şişer");
            if (st.Bucket.Have > 0 && st.Bucket.Have < st.Bucket.Need)
            {
                int have = st.Bucket.Have, queued = st.Bucket.Queue.Count;
                var sent = st.Bucket.Color;
                _gc.SendBucket();
                yield return WaitStable();
                _gc.Hud.BucketFinishForTest();
                st = _gc.Session.State;
                Assert.AreEqual(queued, st.Bucket.Queue.Count, "bir kova çıktı, eksik kısım sona eklendi");
                Assert.AreEqual(sent, st.Bucket.Queue.Last().Color);
                Assert.AreEqual(st.Bucket.Color, _gc.Hud.BucketShownColor, "yeni kova görünür");
                Assert.AreEqual(0, _gc.Hud.BucketShownHave);
                Assert.AreEqual(have, st.Goals.First(g => g.Color == sent).Progress, "yarım kova teslim edildi");
            }
            else Assert.Greater(st.Goals.First(g => g.Color == color).Progress, 0, "dolan kova teslim edildi");
            Assert.AreEqual(KatKat.Core.GameStatus.Idle, st.Status);
        }

        /// <summary>
        /// 2026-11-25 su kipi (test bölümleri): sulu hücrelerin dibinde su; dibine kadar boşalan hücrenin suyu tepsiye dökülür, tepsi
        /// alttan dolar (gizli sayaç), gösterim mantık ilerlemesine eşitlenir.
        /// </summary>
        [UnityTest]
        public IEnumerator Lab_WaterLevel_DrainsIntoBucket()
        {
            Vr1Proto.Override = true;
            _gc.StartLevel(18); // 2026-12-02: ilk 10da su yok; ilk su bölümü 19
            yield return null;
            _gc.Hud.HideRuleCard(false);
            Assert.AreEqual("level_019", _gc.CurrentLevel.Id);
            Assert.IsTrue(_gc.WaterLevel, "test bölümü sulu");
            Assert.AreEqual(0, _gc.Board.WaterShown, "tepsi boş başlar");
            Assert.IsTrue(_gc.TimedActive, "su bölümü süreli (2026-11-25)");
            var st = _gc.Session.State;
            var wetCell = Enumerable.Range(0, st.Board.Count).First(i => st.Board[i].Water > 0);
            Assert.AreEqual(st.Board[wetCell].Water, _gc.Board.StackAt(st.Board.X(wetCell), st.Board.Y(wetCell)).WaterUnits, "hücre dibinde su");
            _gc.Board.Director.TimeScale = 10f;
            var goal = st.Goals.First(g => g.Type == KatKat.Core.GoalType.FillWater);
            for (int k = 0; k < 30 && st.WaterHave == 0 && goal.Progress == 0 && st.Status == KatKat.Core.GameStatus.Idle; k++)
            {
                var b = st.Board;
                var groups = KatKat.Core.GroupFinder.AllComponents(b).Where(g => g.Count >= KatKat.Core.GroupFinder.MinGroup).ToList();
                var pick = groups.FirstOrDefault(g => g.Any(i => b[i].Water > 0 && b[i].Layers.Count == 1))
                    ?? groups.OrderByDescending(g => g.Sum(i => b[i].Water > 0 ? 3 : 1)).FirstOrDefault();
                Assert.IsNotNull(pick, "oynanacak grup var");
                _gc.OnCellPressed(b.X(pick[0]), b.Y(pick[0]));
                yield return WaitStable();
                st = _gc.Session.State;
                goal = st.Goals.First(g => g.Type == KatKat.Core.GoalType.FillWater);
            }
            // 2026-11-26 kova: su kovaya girer (kapasiteye kadar); görev yalnız "Gönder" ile ilerler.
            Assert.Greater(st.WaterCap, 0, "kova kapasitesi var");
            Assert.LessOrEqual(st.WaterCap * 3, goal.Amount, "en az 3 gönderim");
            Assert.Greater(st.WaterHave, 0, "su kovaya aktı");
            Assert.AreEqual(0, goal.Progress, "görev gönderimden önce ilerlemez");
            float limit = Time.realtimeSinceStartup + 4f;
            while ((_gc.Board.WaterFlying || _gc.Board.WaterShown != st.WaterHave) && Time.realtimeSinceStartup < limit) yield return null;
            Assert.AreEqual(st.WaterHave, _gc.Board.WaterShown, "kova suyu mantıkla eşit");
            limit = Time.realtimeSinceStartup + 3f;
            while (_gc.Board.WaterLevel01 < 0.001f && Time.realtimeSinceStartup < limit) yield return null;
            Assert.Greater(_gc.Board.WaterLevel01, 0f, "kovada su yükseldi");
            int sent = st.WaterHave;
            _gc.SendWaterBucket();
            yield return WaitStable();
            st = _gc.Session.State;
            goal = st.Goals.First(g => g.Type == KatKat.Core.GoalType.FillWater);
            Assert.AreEqual(sent, goal.Progress, "kovadaki su göreve aktı");
            Assert.AreEqual(0, st.WaterHave, "kova boşaldı");
            limit = Time.realtimeSinceStartup + 3f;
            while (_gc.Hud.WaterBarShown < 0.001f && Time.realtimeSinceStartup < limit) yield return null;
            Assert.Greater(_gc.Hud.WaterBarShown, 0f, "görev kartı suyla doldu");
            var bl = _gc.Board.BucketLocal;
            Assert.Less(bl.y, _gc.Board.CellCenter(0, _gc.Session.State.Board.Height - 1).y, "kova tahtanın alt kısmında");
        }

        /// <summary>C03: taş kazanıldı, uygulama sunumdan önce kapandı → sonraki açılışta vitrin bir kez; taş ikinci kez verilmez.</summary>
        [UnityTest]
        public IEnumerator PendingReveal_SurvivesRestart_ShownOnce()
        {
            var d = _gc.SaveService.Data;
            var stone = _gc.Stones.Stones.Find(s => s.Category == StoneCategory.StarStone);
            if (!d.meta.stones.Contains(stone.StoneId)) d.meta.stones.Add(stone.StoneId);
            d.meta.pendingReveal.Add(stone.StoneId);
            int owned = d.meta.stones.Count;
            _gc.SaveService.Save();
            // Uygulama yeniden açılır (aynı kayıt klasörü).
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            yield return null;
            _gc = Object.FindAnyObjectByType<GameController>();
            yield return null;
            Assert.IsTrue(_gc.Showcase.IsOpen, "bekleyen sunum yeniden gösterilir");
            _gc.Showcase.Close();
            yield return null;
            d = _gc.SaveService.Data;
            Assert.IsFalse(d.meta.pendingReveal.Contains(stone.StoneId), "görüldü kaydı");
            Assert.AreEqual(owned, d.meta.stones.Count, "ödül yeniden verilmez");
        }

        /// <summary>Azaltılmış hareket: kabuk titremesi ve parçacık yok; 180 ms geçişle açılır, vitrin yine gelir.</summary>
        [UnityTest]
        public IEnumerator ReducedMotion_ShatterIsCrossfade()
        {
            Vr1Proto.Override = true;
            KatKat.UI.Motion.Reduced = true;
            try
            {
                Progress(10);
                var d = _gc.SaveService.Data;
                CollectionRules.GrantUnlocked(d.meta, _gc.Stones, d.IsCompleted);
                d.meta.dailyStars = 0;
                d.meta.dailyStars = Mathf.Max(0, 58 - d.TotalStars);
                _gc.ShowLevels();
                yield return null;
                d.meta.dailyStars += 3;
                typeof(GameController).GetMethod("CheckStoneUnlocks", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(_gc, null);
                _gc.ShowLevels();
                yield return null;
                var fx = _gc.Menu.Vr1Fx;
                Assert.IsNotNull(fx);
                fx.Advance(4000f);
                Assert.IsTrue(fx.Revealed);
                Assert.IsNull(Find("Shard"), "parçacık yok");
                Assert.IsTrue(_gc.Showcase.IsOpen);
            }
            finally { KatKat.UI.Motion.Reduced = false; }
        }

        /// <summary>Anahtar kapalı/açık gerçek süreli tek hamle (kayıtlı çözümün ilk adımı) oynatma süresi.</summary>
        private IEnumerator TimeFirstMove(int level, bool proto, System.Action<float> result)
        {
            Vr1Proto.Override = proto;
            _gc.StartLevel(level);
            _gc.Board.Director.TimeScale = 1f;
            yield return null;
            var before = _gc.Session.State.Clone();
            float t0 = Time.realtimeSinceStartup;
            _gc.PlayStep(_gc.CurrentLevel.Solution[0]);
            while (_gc.CurrentPhase == GameController.Phase.Animating && Time.realtimeSinceStartup - t0 < 15f) yield return null;
            result(Time.realtimeSinceStartup - t0);
        }

        /// <summary>
        /// 04 animasyon tablosu (taslak): prototipte hamle oynatması kısalır; motor sonucu aynıdır (süre ZPE karar süresine
        /// zaten girmez, P0). Ölçüm editörde, cihaz kare süresi değildir.
        /// </summary>
        [UnityTest]
        public IEnumerator AnimationTable_ShorterPlayback_SameResult()
        {
            float off = 0f, on = 0f;
            // 2026-11-26: ortak taş patlaması (StoneBlast) vr1 tablosundan bağımsız ve iki kipte aynı kısa süreli; tablo karşılaştırması
            // eski soyulma akışıyla ölçülür.
            var blast = KatKat.View.BoosterFxConfig.Current.Blast;
            bool was = blast.Enabled;
            blast.Enabled = false;
            KatKat.Core.LevelState stateOff, stateOn;
            try
            {
                yield return TimeFirstMove(10, false, t => off = t);
                stateOff = _gc.Session.State.Clone();
                yield return TimeFirstMove(10, true, t => on = t);
                stateOn = _gc.Session.State.Clone();
            }
            finally { blast.Enabled = was; }
            Debug.Log($"[KatKat] vr1 animasyon: ilk hamle eski {off * 1000f:0} ms, prototip {on * 1000f:0} ms");
            Assert.IsTrue(stateOff.ContentEquals(stateOn), "aynı komut aynı sonuç");
            Assert.Less(on, off * 0.8f, "prototip oynatma belirgin kısa"); // v14: zincirsiz tek dalga; oran ~0,75 sınırda oynuyordu
        }

        /// <summary>
        /// C05 → v14 (kullanıcı 2026-11-16: "ortası delik tahtaları kaldıralım"): ana katalogda iç boşluklu tahta yok; buzlu
        /// merkez taşı (yalnız var olan iç boşluğa konur, yeni delik açılmaz) bu yüzden hiçbir ana bölümde çıkmaz — eski
        /// görünüm (VR2 kapalı) ve prototip anahtarı açıkken de.
        /// </summary>
        [UnityTest]
        public IEnumerator Catalog_HasNoInteriorHoles_CenterIceNeverPlaced()
        {
            for (int i = 0; i < _gc.Catalog.Count; i++)
            {
                var st = KatKat.Levels.LevelLoader.ToState(_gc.Catalog.Levels[i]);
                Assert.IsFalse(KatKat.Levels.BoardHoles.Largest(st.Board).Has, $"{_gc.Catalog.Levels[i].Id}: iç boşluk olmamalı");
            }
            KatKat.UI.Vr2.Enabled = false;
            Vr1Proto.Override = true;
            foreach (int i in new[] { 0, 99, 150, 499, _gc.Catalog.Count - 1 })
            {
                _gc.StartLevel(i);
                yield return null;
                Assert.IsNull(_gc.CenterIce, $"{i + 1}. bölüm: boşluk yok, yeni delik açılmaz");
            }
        }

        /// <summary>C06: haritaya dönüş özeti tek receipt; harita yeniden açılınca aynı yıldızlar tekrar uçmaz.</summary>
        [UnityTest]
        public IEnumerator ReturnSummary_ShownOnce()
        {
            Vr1Proto.Override = true;
            Progress(10);
            var meta = _gc.SaveService.Data.meta;
            int total = _gc.SaveService.Data.TotalStars;
            meta.mapSeenStars = total - 4;
            meta.mapSeenLevels = 8;
            _gc.ShowLevels();
            yield return null;
            Assert.IsNotNull(Find("IceRim"), "buzlu taş");
            var fx = _gc.Menu.Vr1Fx;
            Assert.IsNotNull(fx);
            Assert.AreEqual(3, fx.StarsLaunched, "en çok 3 uçan yıldız");
            StringAssert.Contains("2", _gc.Menu.ToastText ?? "", "özet: 2 yeni bölüm");
            fx.Advance(3000f);
            Assert.IsTrue(fx.Counted);
            Assert.IsTrue(fx.Done);
            Assert.AreEqual(total, meta.mapSeenStars);
            _gc.ShowLevels();
            yield return null;
            Assert.IsNull(_gc.Menu.Vr1Fx, "ikinci açılışta özet yok");
        }

        /// <summary>C01/C03: 58 → 61 yıldız: 60 eşikli taş bir kez kazanılır; kabuk kırılınca vitrin açılır, sonra harita sıradaki hedefe geçer.</summary>
        [UnityTest]
        public IEnumerator Unlock_ShatterThenShowcase_Once()
        {
            Vr1Proto.Override = true;
            Progress(10);
            var d = _gc.SaveService.Data;
            CollectionRules.GrantUnlocked(d.meta, _gc.Stones, d.IsCompleted);
            d.meta.dailyStars = 0;
            d.meta.dailyStars = Mathf.Max(0, 58 - d.TotalStars);
            _gc.ShowLevels(); // görülme işareti 58
            yield return null;
            d.meta.dailyStars += 3; // 61
            var target = _gc.Stones.Stones.Find(s => s.Category == StoneCategory.StarStone && s.UnlockType == StoneUnlock.StarsTotal && s.UnlockValue == 60);
            Assert.IsNotNull(target);
            Assert.IsFalse(d.meta.stones.Contains(target.StoneId));
            typeof(GameController).GetMethod("CheckStoneUnlocks", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(_gc, null);
            Assert.IsTrue(d.meta.stones.Contains(target.StoneId), "kazanım kayıtta (sunumdan önce)");
            int owned = d.meta.stones.Count;
            _gc.ShowLevels();
            yield return null;
            var fx = _gc.Menu.Vr1Fx;
            Assert.IsNotNull(fx);
            Assert.IsFalse(_gc.Showcase.IsOpen, "vitrin kabuk kırılmadan açılmaz");
            fx.Advance(4000f);
            Assert.IsTrue(fx.Revealed);
            Assert.IsTrue(_gc.Showcase.IsOpen, "kırılmadan sonra vitrin");
            Assert.AreEqual(owned, d.meta.stones.Count, "sunum taşı ikinci kez vermez");
        }
    }
}
