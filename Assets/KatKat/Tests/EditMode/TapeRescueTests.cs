using System.Collections.Generic;
using KatKat.Levels;
using KatKat.Meta;
using KatKat.UI;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>Kurtarma Merkezi: puan örnekleri (PUANLAMA.md), rekor birleştirme, hedef tablosu ve sahne verisi.</summary>
    public class TapeRescueTests
    {
        [TestCase(7, 28000, false, 1000, 3)]
        [TestCase(8, 34000, false, 920, 3)]
        [TestCase(10, 50000, false, 740, 2)]
        [TestCase(12, 60000, true, 475, 1)]
        public void Score_DocExamples(int used, int ms, bool assisted, int total, int stars)
        {
            var r = BurstScore.Evaluate(true, 12, 7, used, ms, 30000, assisted);
            Assert.AreEqual(total, r.Total);
            Assert.AreEqual(stars, r.Stars);
        }

        [Test]
        public void Merge_OnlyImprovementsCount()
        {
            var a = BurstScore.Merge(740, 1, BurstScore.Evaluate(true, 12, 7, 8, 34000, 30000, false));
            Assert.AreEqual(180, a.PointsAdded); Assert.AreEqual(1, a.StarsAdded);
            var b = BurstScore.Merge(920, 1, BurstScore.Evaluate(true, 12, 7, 10, 50000, 30000, false));
            Assert.AreEqual(0, b.PointsAdded); Assert.AreEqual(0, b.StarsAdded);
        }

        [Test]
        public void Best_RoundTrip_DoesNotMixLevels()
        {
            var log = new List<string>();
            BurstScore.SetBest(log, 5, 740); BurstScore.SetBest(log, 50, 920); BurstScore.SetBest(log, 5, 1000);
            Assert.AreEqual(1000, BurstScore.Best(log, 5)); Assert.AreEqual(920, BurstScore.Best(log, 50)); Assert.AreEqual(0, BurstScore.Best(log, 500));
            Assert.AreEqual(2, log.Count);
        }

        [Test]
        public void EveryLevel_GivesValidScore_EvenWhenDataDisagrees()
        {
            foreach (var lv in TapeStage.Levels)
            {
                int min = lv.Solution.Count;
                foreach (int used in new[] { 1, min, min + 1, 999 })
                    foreach (bool help in new[] { false, true })
                    {
                        var r = BurstScore.Evaluate(new BurstScore.Run { Budget = lv.Limited ? lv.Moves : 0, Minimum = min, Used = used, ActiveMs = 20000, TargetMs = BurstScore.TargetMs(min), Assisted = help });
                        Assert.That(r.Total, Is.InRange(400, help ? 900 : 1000), "bölüm " + lv.Id);
                    }
            }
        }

        /// <summary>Harita verisi: 16 ada projesi 175 SB Gold, ardından semtler; eşikler sırayla artar; ada bitmeden sonraki yerin projesi gelmez.</summary>
        [Test]
        public void Map_OrderPricesAndIslands()
        {
            var p = MapArt.Projects;
            Assert.AreEqual(MapArt.IslandCount + MapArt.City.Length, MapArt.Cam.rows.Length);
            Assert.AreEqual(p.Length, MapArt.Order.Length);
            CollectionAssert.AllItemsAreUnique(MapArt.Order);
            int sum = 0, level = 0, island = 0;
            var seen = new HashSet<string>();
            foreach (int i in MapArt.Order)
            {
                if (i < MapArt.IslandProjects) sum += p[i].gold;
                Assert.Greater(p[i].level, level, p[i].id); level = p[i].level;
                Assert.GreaterOrEqual(MapArt.IslandOf(i), island, p[i].id); island = MapArt.IslandOf(i);
                foreach (var r in p[i].requires) Assert.IsTrue(seen.Contains(r), p[i].id + " önkoşulu sırada sonra: " + r);
                seen.Add(p[i].id);
            }
            Assert.AreEqual(175, sum);
            Assert.AreEqual(100, p[MapArt.Order[15]].level);
            int[] cost = { 190, 210, 230, 250 };
            for (int k = 0; k < MapArt.City.Length; k++)
            {
                var d = MapArt.City[k]; int gold = 0, last = 0;
                foreach (var r in d.Rows) { gold += r.gold; last = System.Math.Max(last, r.level); Assert.That(r.level, Is.InRange(101 + 100 * k, 200 + 100 * k), r.id); }
                Assert.AreEqual(cost[k], gold, d.Id); Assert.AreEqual(200 + 100 * k, last, d.Id); Assert.AreEqual(d.Rows.Length, d.Bases.Length, d.Id);
                foreach (var a in d.Animals) { Assert.GreaterOrEqual(MapArt.Index(a.unlock), d.First, a.species); Assert.GreaterOrEqual(a.path.Length, 2, a.species); }
            }
        }

        [Test]
        public void Map_AllArtExists()
        {
            for (int i = 0; i < MapArt.Projects.Length; i++) { Assert.IsNotNull(MapArt.Tex(MapArt.Icon(i))); Assert.IsNotNull(MapArt.Tex(MapArt.Scene(i))); }
            foreach (var d in MapArt.City) { foreach (var r in d.Ground) Assert.IsNotNull(MapArt.Tex(r.art)); foreach (var r in d.Bases) Assert.IsNotNull(MapArt.Tex(r.art)); }
            foreach (var r in MapArt.Ground) Assert.IsNotNull(MapArt.Tex(r.art));
            foreach (var r in MapArt.Sky.rows) foreach (var c in r.parts) Assert.IsNotNull(MapArt.Tex("Cloud/" + c.art));
            foreach (var f in new[] { "DenizSh", "AkintiSh" }) Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.Shader>(MapArt.Dir + f), f);
            foreach (var f in new[] { "Sfx/land", "Sfx/magic", "Rank/kupa" }) Assert.IsNotNull(UnityEngine.Resources.Load(RescueArt.Dir + f), f);
        }

        /// <summary>2027-01-01 kayıp yardımı: 2. kayıptan sonra ipucu, yalnız 3. kayıptan sonraki denemede +2 hamle.</summary>
        [Test]
        public void LossHelp_HintAfterTwo_GiftOnceAfterThree()
        {
            Assert.AreEqual(10, KatKat.Game.GameController.TapeHeartFree);
            int k = TapeStage.Levels.FindIndex(l => l.Id > 11 && l.Limited && !l.Freeze) + 1;
            var go = new UnityEngine.GameObject("c", typeof(UnityEngine.RectTransform), typeof(UnityEngine.Canvas));
            try
            {
                for (int n = 0; n <= 5; n++)
                {
                    int losses = n; var given = new List<string>();
                    var st = TapeStage.Create((UnityEngine.RectTransform)go.transform, k);
                    st.Losses = _ => losses; st.Helped = (l, what) => given.Add(what);
                    st.ApplyHelp(); st.ApplyHelp();
                    Assert.AreEqual(n == 3 ? 2 : 0, st.GiftForTest, "hediye, kayıp " + n);
                    Assert.AreEqual(st.LevelForTest.Moves + st.GiftForTest, TapeRules.MoveCap(st.LevelForTest, st.StateForTest));
                    Assert.AreEqual(n >= 2, st.HelpHintForTest, "ipucu, kayıp " + n);
                    CollectionAssert.AreEqual(n == 3 ? new[] { "moves", "hint" } : n >= 2 ? new[] { "hint" } : new string[0], given);
                    if (n >= 2) { st.TapForTest(st.LevelForTest.Solution[0]); Assert.IsFalse(st.HelpHintForTest, "ilk hamleyle biter"); }
                    UnityEngine.Object.DestroyImmediate(st.gameObject);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        /// <summary>Yardımda gösterilen ilk hamle bütün bölümlerde başlangıçta oynanabilir.</summary>
        [Test]
        public void LossHelp_FirstStepPlayableInAllLevels()
        {
            foreach (var lv in TapeStage.Levels)
            {
                var s = TapeRules.NewGame(lv); string id = lv.Solution[0];
                if (id.StartsWith("ZIP:")) Assert.IsTrue(TapeRules.CanUnzip(lv, s, lv.Zippers.FindIndex(z => z.Id == id.Substring(4))), lv.Id + " " + id);
                else Assert.IsNotNull(TapeRules.Tap(lv, s, TapeRules.IndexOf(lv, id)), lv.Id + " " + id);
            }
        }

        /// <summary>Bütün yapılar (16 ada + semtler) sırayla kurulur: temel her boş yerde, çekiç yalnız sırası gelende, kapalı ada bulutlu; bedel yalnız KUR'da alınır.</summary>
        [Test]
        public void Map_BuildsEverythingInOrder()
        {
            var go = new UnityEngine.GameObject("c", typeof(UnityEngine.RectTransform), typeof(UnityEngine.Canvas));
            try
            {
                var h = RescueHome.Create((UnityEngine.RectTransform)go.transform);
                h.Sound = false;
                int gold = 0, bought = 0, done = 0;
                foreach (var r in MapArt.Projects) gold += r.gold;
                int total = MapArt.Order.Length;
                h.GoldNow = () => gold;
                h.Buy = i => { gold -= MapArt.Projects[i].gold; bought++; return true; };
                h.Finished = () => done++;
                h.Show(new RescueHome.State { Built = new bool[total], Completed = 500, Gold = gold, Next = 500 });
                for (int n = 0; n < total; n++)
                {
                    int i = MapArt.Order[n], island = MapArt.IslandOf(i);
                    var m = h.Map;
                    Assert.AreEqual(island, m.ActiveIsland);
                    Assert.IsTrue(m.HammerVisible, "çekiç " + n);
                    for (int k = 0; k < MapArt.Cam.rows.Length; k++) { Assert.AreEqual(k <= island, m.IslandOpen(k), "ada " + k); Assert.AreEqual(k > island && (k < 7 || island >= 6), m.CloudOver(k), "bulut " + k); }
                    for (int k = n; k < total; k++) Assert.AreEqual(MapArt.IslandOf(MapArt.Order[k]) == island, m.BaseVisible(MapArt.Order[k]), "temel");
                    if (n + 1 < total && MapArt.IslandOf(MapArt.Order[n + 1]) == island) { h.TapForTest(MapArt.Order[n + 1]); Assert.IsFalse(h.AskOpen, "sırası gelmeyen temel"); }
                    if (!m.Done) for (int k = 0; k <= island; k++) { var w = new UnityEngine.Vector2(MapArt.Cam.rows[k].x, MapArt.Cam.rows[k].y); Assert.Less((m.LookForTest(w, 0f) - w).magnitude, 1f, "açık ada ortalanabilir " + k); }
                    h.PressBuildForTest();
                    Assert.AreEqual(n, bought, "kart kapalıyken harcama yok");
                    h.TapForTest(i);
                    Assert.IsTrue(h.BuildEnabledForTest);
                    h.PressBuildForTest(); h.PressBuildForTest();
                    Assert.AreEqual(n + 1, bought, "tek harcama");
                    Assert.IsTrue(h.Running);
                    for (int f = 0; f < 900 && h.Running; f++) h.Tick(1f / 60f);
                    Assert.IsFalse(h.Running); Assert.IsTrue(m.IsBuilt(i)); Assert.AreEqual(n + 1, done);
                }
                Assert.AreEqual(0, gold);
                Assert.AreEqual(RescueHome.Stage.Done, h.Now(out _));
                for (int f = 0; f < 200; f++) h.Tick(1f / 60f);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void Map_GoalStates()
        {
            var go = new UnityEngine.GameObject("c", typeof(UnityEngine.RectTransform), typeof(UnityEngine.Canvas));
            try
            {
                var h = RescueHome.Create((UnityEngine.RectTransform)go.transform);
                h.Sound = false;
                h.Buy = i => { Assert.Fail("harcama olmamalı"); return false; };
                RescueHome.Stage Go(int level, int gold) { h.GoldNow = () => gold; h.Show(new RescueHome.State { Built = new bool[MapArt.Projects.Length], Completed = level, Gold = gold, Next = level + 1 }); return h.Now(out _); }
                Assert.AreEqual(RescueHome.Stage.Locked, Go(1, 100));
                Assert.IsFalse(h.Map.HammerVisible); h.TapForTest(0); Assert.IsTrue(h.AskOpen, "kart bölüm eşiğini söyler"); Assert.IsFalse(h.BuildEnabledForTest); h.PressBuildForTest();
                Assert.AreEqual(RescueHome.Stage.Short, Go(2, 4));
                h.TapForTest(0); Assert.IsTrue(h.AskOpen); Assert.IsFalse(h.BuildEnabledForTest); h.PressBuildForTest();
                Assert.AreEqual(RescueHome.Stage.Ready, Go(2, 5));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        /// <summary>Gerçek denetleyici ve kayıt: koyda 4 parçası olan oyuncuya ilk 4 yapı ücretsiz gelir; KUR bedeli bir kez alır ve diske yazar.</summary>
        [Test]
        public void Controller_MovesOldPiecesOnce_AndSavesPurchase()
        {
            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "katkat_map_test");
            if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            KatKat.Game.GameController Open(out UnityEngine.GameObject root, out UnityEngine.GameObject camGo)
            {
                camGo = new UnityEngine.GameObject("cam"); root = new UnityEngine.GameObject("Game");
                var gc = root.AddComponent<KatKat.Game.GameController>();
                gc.Setup(camGo.AddComponent<UnityEngine.Camera>(), new KatKat.Save.SaveService(dir));
                return gc;
            }
            var a = Open(out var r1, out var c1);
            try
            {
                var m = a.SaveService.Data.meta;
                for (int k = 1; k <= 60; k++) m.trialDone.Add($"tape_{k:00}#v1");
                m.rescueBuilt = 4; m.ingots = 12; m.mapMoved = false; m.mapBuilt.Clear();
                a.ShowLevels();
                var h = a.RescueNowForTest;
                Assert.AreEqual(4, m.mapBuilt.Count); Assert.AreEqual(12, m.ingots, "geçiş ücretsiz");
                for (int n = 0; n < 4; n++) Assert.IsTrue(h.Map.IsBuilt(MapArt.Order[n]));
                int next = MapArt.Order[4], price = MapArt.Projects[next].gold;
                Assert.AreEqual(10, price);
                h.TapForTest(next); h.PressBuildForTest(); h.PressBuildForTest();
                Assert.AreEqual(12 - price, m.ingots); Assert.AreEqual(5, m.mapBuilt.Count);
            }
            finally { UnityEngine.Object.DestroyImmediate(r1); UnityEngine.Object.DestroyImmediate(c1); }
            var b = Open(out var r2, out var c2);
            try
            {
                var m = b.SaveService.Data.meta;
                Assert.AreEqual(2, m.ingots, "bakiye diskte"); Assert.AreEqual(5, m.mapBuilt.Count, "yapı diskte"); Assert.IsTrue(m.mapMoved);
                b.ShowLevels();
                Assert.AreEqual(5, m.mapBuilt.Count, "ikinci geçiş yok");
                Assert.IsTrue(b.RescueNowForTest.Map.IsBuilt(MapArt.Order[4]));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(r2); UnityEngine.Object.DestroyImmediate(c2);
                foreach (var es in UnityEngine.Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>()) UnityEngine.Object.DestroyImmediate(es.gameObject);
                if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            }
        }

        /// <summary>Kartta görünen bütün harita yazıları 9 dilde var.</summary>
        [Test]
        public void Map_TextsInAllLanguages()
        {
            var keys = new List<string> { "KUR", "{0} SB Gold eksik", "{0}. bölümü bitir", "Kurtarma Merkezi" };
            foreach (var d in MapArt.City) keys.Add(d.Name);
            foreach (var r in MapArt.Projects) keys.Add(r.role);
            var rows = new Dictionary<string, string[]>();
            foreach (var l in UnityEngine.Resources.Load<UnityEngine.TextAsset>("Localization/auto").text.Split('\n')) { var c = l.TrimEnd('\r').Split('\t'); rows[c[0]] = c; }
            foreach (var k in keys)
            {
                Assert.IsTrue(rows.TryGetValue(k, out var c), k);
                Assert.AreEqual(9, c.Length, k);
                foreach (var x in c) Assert.IsNotEmpty(x, k);
            }
        }
    }
}
