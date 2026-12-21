using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using KatKat.Game;
using KatKat.Levels;
using KatKat.UI;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>2026-12-20 Analitik 2.0 (ChatGPT events.json): Cam Atlas olay sırası, ortak alanlar ve Firebase sınırları.</summary>
    public class GlassAnalyticsTests
    {
        private GameObject _canvas;
        private IAnalyticsSink _prev;
        private RecordingAnalytics _rec;

        private static readonly string[] Common = { "schema_version", "build_channel", "mode", "sb_session_id", "app_version", "event_id", "seq_no" };
        private static readonly string[] RunFields = { "level_id", "level_number", "chapter", "attempt", "attempt_id", "content_rev", "is_replay" };
        private static readonly HashSet<string> RunEvents = new HashSet<string>
        {
            "level_start", "board_ready", "first_move", "move_executed", "turn_resolved", "special_event", "tray_event", "lesson_event",
            "last_chance", "loss_offer", "level_end", "win_screen_shown", "continue_clicked", "piece_seated", "chapter_complete", "aid_event",
        };

        [SetUp]
        public void Up()
        {
            _prev = GameAnalytics.Sink;
            _rec = new RecordingAnalytics();
            GameAnalytics.Sink = _rec;
        }

        [TearDown]
        public void Down()
        {
            GameAnalytics.Sink = _prev;
            if (_canvas) Object.DestroyImmediate(_canvas);
            GlassStage.ClearSavedForTest();
        }

        private GlassStage Open(int level)
        {
            GlassStage.ClearSavedForTest();
            _canvas = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
            ((RectTransform)_canvas.transform).sizeDelta = new Vector2(1080f, 2340f);
            var st = GlassStage.Create((RectTransform)_canvas.transform, level);
            st.Tick(0.5f);
            st.FastForward();
            return st;
        }

        private void CheckContract()
        {
            var name = new Regex("^[a-z][a-z0-9_]{0,39}$");
            foreach (var (ev, p) in _rec.Events)
            {
                Assert.IsTrue(name.IsMatch(ev), "olay adı " + ev);
                Assert.LessOrEqual(p.Count, 25, ev + " parametre sayısı");
                foreach (var k in Common) Assert.IsTrue(p.ContainsKey(k), ev + " ortak alan yok: " + k);
                if (RunEvents.Contains(ev)) foreach (var k in RunFields) Assert.IsTrue(p.ContainsKey(k), ev + " deneme alanı yok: " + k);
                foreach (var kv in p)
                {
                    Assert.IsTrue(name.IsMatch(kv.Key), ev + " parametre adı " + kv.Key);
                    Assert.IsTrue(kv.Value is string || kv.Value is long, $"{ev}.{kv.Key} tür {kv.Value?.GetType()}");
                    if (kv.Value is string s) Assert.LessOrEqual(s.Length, 100, $"{ev}.{kv.Key}");
                }
                Assert.AreEqual(2L, p["schema_version"]);
                Assert.AreEqual("test", p["build_channel"]);
            }
            var ids = _rec.Events.Select(e => (string)e.p["event_id"]).ToList();
            Assert.AreEqual(ids.Count, ids.Distinct().Count(), "event_id tekil");
            var seq = _rec.Events.Select(e => (long)e.p["seq_no"]).ToList();
            for (int i = 1; i < seq.Count; i++) Assert.Greater(seq[i], seq[i - 1], "seq_no artan");
        }

        [Test]
        public void WitnessWin_EmitsLifecycleOnce()
        {
            var st = Open(1);
            var lv = st.LevelForTest;
            foreach (var a in lv.Witness) { Assert.IsTrue(st.ApplyForTest(a), a.ToString()); st.FastForward(); }
            st.Tick(2f); st.FastForward();
            Assert.AreEqual(1, _rec.Count("level_start"));
            Assert.AreEqual(1, _rec.Count("board_ready"));
            Assert.AreEqual(1, _rec.Count("first_move"));
            Assert.AreEqual(lv.Witness.Count, _rec.Count("move_executed"));
            Assert.AreEqual(lv.Witness.Count, _rec.Count("turn_resolved"));
            Assert.AreEqual(1, _rec.Count("level_end"));
            var end = _rec.Events.Last(e => e.name == "level_end").p;
            Assert.AreEqual("win", end["outcome"]);
            Assert.AreEqual("true", end["success"]);
            Assert.AreEqual((long)lv.Witness.Count, end["actions"]);
            Assert.AreEqual("glass_0001", end["level_id"]);
            Assert.AreEqual(1, _rec.Count("win_screen_shown"));
            var last = _rec.Events.Last(e => e.name == "turn_resolved").p;
            Assert.AreEqual(0L, last["remaining_goals"]);
            CheckContract();
        }

        [Test]
        public void RestartAndLoss_OneTerminalPerAttempt()
        {
            var st = Open(1);
            st.ApplyForTest(GlassAction.Drop(1)); st.FastForward();
            st.Restart();
            st.FastForward();
            var ends = _rec.Events.Where(e => e.name == "level_end").Select(e => (string)e.p["outcome"]).ToList();
            CollectionAssert.AreEqual(new[] { "restart" }, ends);
            Assert.AreEqual(2, _rec.Count("level_start"));
            var atts = _rec.Events.Where(e => e.name == "level_start").Select(e => (long)e.p["attempt"]).ToList();
            Assert.AreEqual(atts[0] + 1, atts[1], "yeniden deneme sıra numarasını artırır");
            CheckContract();
        }
    }
}
