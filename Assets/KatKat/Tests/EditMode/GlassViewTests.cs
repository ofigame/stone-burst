using System.Collections.Generic;
using System.IO;
using System.Linq;
using KatKat.Levels;
using KatKat.UI;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// 2026-12-20 Cam Atlas V1.1.1: ChatGPT'nin Glass_Atlas_V11_ViewChecks.json paketi. Unity'nin gerçekten çizdiği görünüm denetlenir:
    /// eski eşleşme çizgisi kalmamalı (P0-01), açılmış her cam kalıcı görünmeli (P0-02), geri alma önceki durumu birebir kurmalı.
    /// </summary>
    public class GlassViewTests
    {
        private GameObject _canvas;

        [TearDown]
        public void Down()
        {
            if (_canvas) Object.DestroyImmediate(_canvas);
            GlassStage.ClearSavedForTest();
        }

        private GlassStage Open(int level)
        {
            GlassStage.ClearSavedForTest();
            _canvas = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
            var rt = (RectTransform)_canvas.transform;
            rt.sizeDelta = new Vector2(1080f, 2340f);
            var st = GlassStage.Create(rt, level);
            st.Tick(0.5f);
            st.FastForward();
            return st;
        }

        private static Dictionary<string, object> Pack()
        {
            var path = Path.Combine(Application.dataPath, "KatKat/Tests/EditMode/Glass_Atlas_V11_ViewChecks.json");
            return (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(path));
        }

        private static int Cell(object o)
        {
            var l = (List<object>)o;
            return GlassRules.Pos((int)(double)l[0], (int)(double)l[1]);
        }

        private static List<int> Cells(object o) => ((List<object>)o).Select(Cell).OrderBy(x => x).ToList();

        private static GlassAction Act(List<object> a)
        {
            string k = (string)a[0];
            int n(int i) => (int)(double)a[i];
            switch (k)
            {
                case "D": return GlassAction.Drop(n(1));
                case "S": return GlassAction.Swap(n(1), n(2), n(3), n(4));
                case "A": return GlassAction.Activate(n(1), n(2));
                default: return GlassAction.Shot(n(1));
            }
        }

        private static string Fmt(IEnumerable<int> cells) =>
            "[" + string.Join(" ", cells.OrderBy(x => x).Select(c => "(" + GlassRules.X(c) + "," + GlassRules.Y(c) + ")")) + "]";

        /// <summary>P0.1: ChatGPT ViewChecks_001_020 — 48 durum (20 birincil yol, açılış rotaları, onarım). Her bırakmadan önce 1–7 sütun
        /// taraması eşleşme çizgisini birebir vermeli; her girdiden sonra tahta (dolum sonrası), cam, görünen pencere, buz, kasa, hamle,
        /// tepsi ve şerit kutusu tutmalı; eski nişan görseli kalmamalı.</summary>
        [Test]
        public void ViewChecks_P01_AllCases()
        {
            var path = Path.Combine(Application.dataPath, "KatKat/Tests/EditMode/ViewChecks_001_020.json");
            var root = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(path));
            var cases = (List<object>)root["cases"];
            Assert.Greater(cases.Count, 0);
            var fails = new List<string>();
            foreach (Dictionary<string, object> cs in cases)
            {
                string id = (string)cs["caseId"];
                int level = (int)(double)cs["level"];
                var st = Open(level);
                foreach (Dictionary<string, object> step in (List<object>)cs["steps"])
                {
                    string at = id + " adım " + step["number"];
                    if (step.TryGetValue("previewSweep", out var sw) && sw is List<object> swl)
                        foreach (Dictionary<string, object> p in swl)
                        {
                            int col = (int)(double)p["column"] - 1;
                            st.SweepForTest(col);
                            var want = Cells(p["matchOutlineCells"]);
                            var got = st.MarkCellsForTest().OrderBy(x => x).ToList();
                            if (!want.SequenceEqual(got)) fails.Add($"{at} sütun {col + 1}: çizgi {Fmt(got)} beklenen {Fmt(want)}");
                        }
                    if (step.ContainsKey("previewSweep")) st.CancelDragForTest();
                    var raw = (List<object>)step["action"];
                    var act = (string)raw[0] == "M"
                        ? GlassAction.Merge((int)(double)raw[1], (int)(double)raw[2], (int)(double)raw[3], (int)(double)raw[4])
                        : Act(raw);
                    if (act.Kind == 'T') st.TapSocketForTest(0);
                    if (!st.ApplyForTest(act)) { fails.Add(at + ": hamle kabul edilmedi " + act); break; }
                    st.FastForward();
                    var rows = string.Concat(((List<object>)step["rowsBottomUp"]).Cast<string>());
                    if (new string(st.StateForTest.Board) != rows) { fails.Add(at + ": tahta farklı " + new string(st.StateForTest.Board) + " beklenen " + rows); break; }
                    string glass = (string)step["glass"];
                    if (st.GlassForTest() != glass) fails.Add($"{at}: cam {st.GlassForTest()} beklenen {glass}");
                    int inked = glass.Count(c => c != '.');
                    if (st.OpenWindowsForTest().Count != inked) fails.Add($"{at}: görünen pencere {st.OpenWindowsForTest().Count} beklenen {inked}");
                    var ice = Cells(step["ice"]);
                    if (!ice.SequenceEqual(st.FrostCellsForTest().OrderBy(x => x))) fails.Add($"{at}: buz {Fmt(st.FrostCellsForTest())} beklenen {Fmt(ice)}");
                    var braces = Cells(step["braces"]);
                    if (!braces.SequenceEqual(st.BraceCellsForTest().OrderBy(x => x))) fails.Add($"{at}: kasa {Fmt(st.BraceCellsForTest())} beklenen {Fmt(braces)}");
                    int moves = (int)(double)step["movesAfter"];
                    if (st.StateForTest.MovesLeft != moves) fails.Add($"{at}: hamle {st.StateForTest.MovesLeft} beklenen {moves}");
                    if (step.TryGetValue("trayCount", out var tc) && st.StateForTest.TrayRockets != (int)(double)tc) fails.Add($"{at}: tepsi {st.StateForTest.TrayRockets} beklenen {tc}");
                    if (step.TryGetValue("goalUnits", out var gu) && GlassRules.Units(st.StateForTest, st.LevelForTest) != (int)(double)gu)
                        fails.Add($"{at}: kalan {GlassRules.Units(st.StateForTest, st.LevelForTest)} beklenen {gu}");
                    if (st.MarkCellsForTest().Count > 0 || st.AimVisibleForTest) fails.Add(at + ": nişan görseli kaldı");
                }
                Object.DestroyImmediate(_canvas);
            }
            Assert.IsEmpty(fails, string.Join("\n", fails.Take(40)));
        }

        /// <summary>P0-01: L07 çözüm yolunun ilk üç hamlesinden sonra 100 ardışık sütun değişiminde tek bir eski çizgi kalmamalı.</summary>
        [Test]
        public void AimSweep_NoStaleOutlines()
        {
            var st = Open(7);
            for (int k = 0; k < 3; k++)
            {
                st.ApplyForTest(st.LevelForTest.Witness[k]);
                st.FastForward();
            }
            var rnd = new System.Random(7);
            for (int k = 0; k < 100; k++)
            {
                int col = rnd.Next(0, GlassRules.W);
                st.SweepForTest(col);
                var want = new HashSet<int>();
                var clone = st.StateForTest.Clone();
                int land = GlassRules.DropLanding(clone.Board, col);
                if (land >= 0)
                {
                    var res = GlassRules.Advance(clone, GlassAction.Drop(col + 1), st.LevelForTest);
                    if (res != null && res.Waves.Count > 0) foreach (var g in res.Waves[0].Groups) foreach (int c in g) want.Add(c);
                }
                Assert.AreEqual(Fmt(want), Fmt(st.MarkCellsForTest()), "tarama " + k + " sütun " + (col + 1));
            }
            st.CancelDragForTest();
            Assert.IsEmpty(st.MarkCellsForTest());
            Assert.IsFalse(st.AimVisibleForTest, "iptal sonrası nişan");
        }

        /// <summary>P0-02: L10'da açılan pencereler sonraki hamlelerde ve geri almada kalıcı.</summary>
        [Test]
        public void Windows_PersistAndUndo()
        {
            var st = Open(10);
            var l = st.LevelForTest;
            string prevGlass = st.GlassForTest();
            var prevOpen = st.OpenWindowsForTest();
            for (int k = 0; k < l.Witness.Count - 1; k++)
            {
                st.ApplyForTest(l.Witness[k]);
                st.FastForward();
                var open = st.OpenWindowsForTest();
                Assert.AreEqual(st.GlassForTest().Count(c => c != '.'), open.Count, "adım " + (k + 1) + " cam " + st.GlassForTest());
                st.Undo();
                st.FastForward();
                Assert.AreEqual(prevGlass, st.GlassForTest(), "geri al " + (k + 1));
                Assert.AreEqual(Fmt(prevOpen), Fmt(st.OpenWindowsForTest()), "geri al pencere " + (k + 1));
                st.ApplyForTest(l.Witness[k]);
                st.FastForward();
                prevGlass = st.GlassForTest();
                prevOpen = st.OpenWindowsForTest();
            }
        }

        /// <summary>İlk geçiş defteri: toplam 50 Test altını; tekrar 0.</summary>
        [Test]
        public void ReceiptLedger_Matches()
        {
            var audit = (Dictionary<string, object>)Pack()["receiptAudit"];
            var gold = ((List<object>)audit["firstClearGoldByLevel"]).Select(o => (int)(double)o).ToArray();
            int sum = 0;
            var tools = new List<string>();
            for (int n = 1; n <= 10; n++)
            {
                var r = GlassStage.FirstClearForTest(n);
                Assert.AreEqual(gold[n - 1], r.gold, "L" + n);
                sum += r.gold;
                if (r.tool != null) tools.Add(n + ":" + r.tool);
            }
            Assert.AreEqual("5:swap 7:bomb 10:plus3", string.Join(" ", tools));
            Assert.AreEqual(50, sum);
        }
    }
}
