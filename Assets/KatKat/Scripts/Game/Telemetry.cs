using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-20 Analitik sözleşmesi 2.0 (kullanıcı: "firebase ile elde ettiğimiz verilerin daha efektif ve daha analiz edilebilir
    /// olmasını istiyorum"; ChatGPT docs/varliklar/tasarim_v1/v1_3/paket/analytics/events.json). Her olaya ortak alanlar eklenir:
    /// schema_version 2, build_channel (test/live), mode, sb_session_id, app_version, event_id, seq_no. Tahta olaylarına ayrıca
    /// level_id, level_number, chapter, attempt, attempt_id, content_rev, is_replay. Değerler yalnız string ya da long.
    /// Faz 1: Cam Atlas akışı, oturum, kurulum özellikleri. Faz 2: ekonomi/reklam defteri ve blok indirmenin eski 49 çağrısı.
    /// </summary>
    public static class Telemetry
    {
        public const int SchemaVersion = 2;
        private const long SessionGapMs = 1_800_000L, SpanHeartbeatMs = 30_000L;
        private const string KSeq = "sb.an.seq", KSid = "sb.an.sid", KLast = "sb.an.last", KInstallDay = "sb.an.install_day",
            KInstallBuild = "sb.an.install_build", KInstallKind = "sb.an.install_kind";

#if KATKAT_VR1PROTO || KATKAT_TEST_ADS || KATKAT_TEST_GOLD || UNITY_EDITOR || DEVELOPMENT_BUILD
        public const string Channel = "test";
#else
        public const string Channel = "live";
#endif

        /// <summary>Tahta bağlamı: tek deneme boyunca değişmez.</summary>
        public sealed class Run
        {
            public string Mode = "glass", LevelId, ContentRev = "v1";
            public int LevelNumber, Chapter, Attempt;
            public string AttemptId;
            public bool Replay;
            public int ActionIndex;
            public float ReadyAt = -1f, LastInputAt = -1f, StartedAt;
            public bool FirstMoveSent, Ended;
        }

        /// <summary>İlk foreground_open gönderildi mi.</summary>
        public static bool Started => _foregroundSent;

        private static string _sid;
        private static bool _foregroundSent;
        private static string _mode = "meta";
        private static double _spanMs;
        private static string _spanScreen = "board";

        public static string NewId() => Guid.NewGuid().ToString("N");

        private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        private static long Seq()
        {
            int s = PlayerPrefs.GetInt(KSeq, 0) + 1;
            PlayerPrefs.SetInt(KSeq, s);
            return s;
        }

        /// <summary>Oturum: 30 dk arka plan sonrası yeni kimlik; kısa yeniden açılışta korunur.</summary>
        public static string SessionId
        {
            get
            {
                if (_sid != null) return _sid;
                long last = long.TryParse(PlayerPrefs.GetString(KLast, ""), out var l) ? l : 0;
                string stored = PlayerPrefs.GetString(KSid, "");
                long now = NowMs();
                _sid = stored.Length == 32 && last > 0 && now >= last && now - last < SessionGapMs ? stored : NewId();
                PlayerPrefs.SetString(KSid, _sid);
                Touch();
                return _sid;
            }
        }

        private static void Touch() => PlayerPrefs.SetString(KLast, NowMs().ToString(CultureInfo.InvariantCulture));

        private static List<(string, object)> Common(string mode)
        {
            return new List<(string, object)>
            {
                ("schema_version", (long)SchemaVersion), ("build_channel", Channel), ("mode", mode),
                ("sb_session_id", SessionId), ("app_version", Application.version), ("event_id", NewId()), ("seq_no", Seq()),
            };
        }

        private static void AddRun(List<(string, object)> p, Run r)
        {
            p.Add(("level_id", r.LevelId)); p.Add(("level_number", (long)r.LevelNumber)); p.Add(("chapter", (long)r.Chapter));
            p.Add(("attempt", (long)r.Attempt)); p.Add(("attempt_id", r.AttemptId)); p.Add(("content_rev", r.ContentRev));
            p.Add(("is_replay", r.Replay ? 1L : 0L));
        }

        private static object Wire(object v)
        {
            switch (v)
            {
                case null: return null;
                case string s: return s.Length > 100 ? s.Substring(0, 100) : s;
                case bool b: return b ? 1L : 0L;
                case int i: return (long)i;
                case long l: return l;
                case float f: return (long)Mathf.Round(f);
                case double d: return (long)Math.Round(d);
                default: return v.ToString();
            }
        }

        private static void Send(string name, List<(string, object)> p, (string key, object value)[] extra)
        {
            foreach (var (k, v) in extra)
            {
                var w = Wire(v);
                if (w != null) p.Add((k, w)); // yok olan isteğe bağlı alan gönderilmez
            }
            if (p.Count > 25) p.RemoveRange(25, p.Count - 25);
            GameAnalytics.Log(name, p.ToArray());
            Touch();
        }

        /// <summary>Uygulama kapsamlı olay (tahta dışı).</summary>
        public static void App(string name, string mode, params (string key, object value)[] extra) => Send(name, Common(mode), extra);

        /// <summary>Tahta kapsamlı olay: ortak alanlar + deneme bağlamı.</summary>
        public static void Board(string name, Run r, params (string key, object value)[] extra)
        {
            if (r == null) return;
            var p = Common(r.Mode);
            AddRun(p, r);
            Send(name, p, extra);
        }

        /// <summary>Yeni deneme: sıra numarası kurulum + mod + bölüm başına kalıcı.</summary>
        public static Run Begin(string mode, string levelId, int levelNumber, int chapter, string contentRev, bool replay)
        {
            string k = "sb.an.att." + levelId;
            int att = PlayerPrefs.GetInt(k, 0) + 1;
            PlayerPrefs.SetInt(k, att);
            PlayerPrefs.Save();
            return new Run
            {
                Mode = mode, LevelId = levelId, LevelNumber = levelNumber, Chapter = chapter, Attempt = att, AttemptId = NewId(),
                ContentRev = contentRev, Replay = replay, StartedAt = Time.unscaledTime,
            };
        }

        // ---- Ön plan, oturum süresi, kurulum özellikleri ------------------------------------------------------------------

        /// <summary>Açılışta ve gerçek arka plan dönüşünde. hadSave: önceki oyun kaydı var mı (yükseltme/yeni kurulum ayrımı).</summary>
        public static void Foreground(bool hadSave)
        {
            string kind = !_foregroundSent ? (PlayerPrefs.GetInt(KSeq, 0) == 0 ? "first" : "cold") : "resume";
            if (!PlayerPrefs.HasKey(KInstallDay))
            {
                bool fresh = !hadSave && PlayerPrefs.GetInt(KSeq, 0) == 0;
                PlayerPrefs.SetString(KInstallDay, fresh ? DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : "unknown");
                PlayerPrefs.SetString(KInstallBuild, fresh ? Application.version : "unknown");
                PlayerPrefs.SetString(KInstallKind, fresh ? "new" : "existing");
            }
            _foregroundSent = true;
            string day = PlayerPrefs.GetString(KInstallDay, "unknown");
            GameAnalytics.Property("build_channel", Channel);
            GameAnalytics.Property("install_day", day);
            GameAnalytics.Property("cohort", Cohort(day));
            GameAnalytics.Property("install_build", PlayerPrefs.GetString(KInstallBuild, "unknown"));
            GameAnalytics.Property("experiment_arm", "unassigned");
            App("foreground_open", "meta", ("launch_kind", kind), ("install_day", day),
                ("install_kind", PlayerPrefs.GetString(KInstallKind, "unknown")), ("source_group", "unknown"),
                ("experiment_id", "none"), ("experiment_arm", "unassigned"));
        }

        private static string Cohort(string day)
        {
            if (!DateTime.TryParseExact(day, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return "unknown";
            return ISOWeek.GetYear(d).ToString(CultureInfo.InvariantCulture) + "_w" + ISOWeek.GetWeekOfYear(d).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>Her karede (ölçeksiz süre): 30 sn'de bir session_span.</summary>
        public static void Tick(float dt)
        {
            if (!_foregroundSent || GameAnalytics.Sink == null) return;
            _spanMs += dt * 1000.0;
            if (_spanMs >= SpanHeartbeatMs) Flush("heartbeat");
        }

        /// <summary>Etkin modu değiştirir; önceki modun süresi kapatılır.</summary>
        public static void SetMode(string mode, string screen)
        {
            if (mode == _mode) { _spanScreen = screen ?? _spanScreen; return; }
            Flush("mode");
            _mode = mode;
            _spanScreen = screen ?? "menu";
        }

        public static void Flush(string cut)
        {
            long ms = (long)_spanMs;
            _spanMs = 0;
            if (ms <= 0 || !_foregroundSent) return;
            App("session_span", _mode, ("span_ms", ms), ("cut", cut), ("screen", _spanScreen));
        }

        /// <summary>Arka plana geçiş: süreyi kapat, son etkin zamanı yaz.</summary>
        public static void Background()
        {
            Flush("background");
            Touch();
            PlayerPrefs.Save();
            _sid = null; // dönüşte 30 dk kuralı yeniden değerlendirilir
        }
    }
}
