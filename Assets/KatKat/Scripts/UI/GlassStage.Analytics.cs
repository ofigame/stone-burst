using System.Collections.Generic;
using KatKat.Game;
using KatKat.Levels;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-20 Analitik 2.0 — Cam Atlas olayları (ChatGPT events.json): level_select, level_start, board_ready, first_move,
    /// move_executed, turn_resolved, special_event, tray_event, lesson_event, last_chance, loss_offer, level_end, win_screen_shown,
    /// continue_clicked, piece_seated, chapter_complete, surface_seen. Animasyon/parçacık başına olay yok; tur başına tek özet.
    /// </summary>
    public sealed partial class GlassStage
    {
        public const string ContentRev = "v1.2";
        private Telemetry.Run _run;
        private int _anFramesTotal, _anCratesTotal, _anIceTotal;
        private bool _anLastShown;
        private readonly Dictionary<string, float> _anInvalidAt = new Dictionary<string, float>();
        private int _anInvalidCount;

        public static string GlassLevelId(int n) => "glass_" + n.ToString("0000");

        /// <summary>Kesintisiz temizlenen en yüksek Cam Atlas bölümü (glass_progress).</summary>
        public static int ContiguousCleared()
        {
            int n = 0;
            while (n < LevelCount && BestStars(n + 1) > 0) n++;
            return n;
        }

        private static string Ctl(char k) => k switch { 'D' => "pair_drop", 'S' => "swap", 'A' => "special_tap", 'M' => "special_merge", 'T' => "tray_rocket", _ => "other" };

        private static string SpecialKind(char c) => c switch { 'H' => "rocket_h", 'V' => "rocket_v", 'O' => "bomb", 'X' => "prism", _ => "other" };

        private static int Cell(int x, int y) => x + GlassRules.W * (y - 1);

        /// <summary>Yeni deneme (Load): seçim, başlangıç ve tahtanın sayımları.</summary>
        private void AnBegin(string origin)
        {
            if (_run != null && !_run.Ended) AnEnd("quit");
            bool replay = BestStars(_lv.Id) > 0;
            _run = Telemetry.Begin("glass", GlassLevelId(_lv.Id), _lv.Id, ChapterOf(_lv.Id) + 1, ContentRev, replay);
            _anLastShown = false;
            _anAidUsed = false; _anLossOpen = false;
            _anLessons.Clear();
            _anInvalidCount = 0;
            _anInvalidAt.Clear();
            Telemetry.SetMode("glass", "board");
            Telemetry.App("level_select", "glass", ("selected_level", _run.LevelId), ("selection_id", _run.AttemptId), ("origin", origin));
            _anFramesTotal = _lv.Frames.Count;
            _anCratesTotal = 0; _anIceTotal = 0;
            for (int i = 0; i < N; i++) { if (GlassRules.IsCrate(_st.Board[i])) _anCratesTotal++; if (_st.Ice[i]) _anIceTotal++; }
            Telemetry.Board("level_start", _run, ("level_name", _run.LevelId), ("budget", _lv.Moves), ("entry", origin),
                ("goal_units", GlassRules.Cost(_st)));
        }

        /// <summary>İlk oynanabilir kare.</summary>
        private void AnReady(float loadSeconds)
        {
            if (_run == null || _run.ReadyAt >= 0f) return;
            _run.ReadyAt = Time.unscaledTime;
            Telemetry.Board("board_ready", _run, ("load_ms", (long)(loadSeconds * 1000f)), ("frame_total", _anFramesTotal),
                ("crate_total", _anCratesTotal), ("ice_total", _anIceTotal), ("quota_total", _st.ColorLeft));
            AnSurface("board", "direct");
        }

        /// <summary>Kabul edilen her hamle (kaskattan önce).</summary>
        private void AnMove(GlassAction act, int movesBefore)
        {
            if (_run == null) return;
            if (_run.ReadyAt < 0f) AnReady(0f);
            _run.ActionIndex++;
            string a = Ctl(act.Kind);
            long gap = _run.LastInputAt < 0f ? 0 : (long)((Time.unscaledTime - _run.LastInputAt) * 1000f);
            _run.LastInputAt = Time.unscaledTime;
            if (!_run.FirstMoveSent)
            {
                _run.FirstMoveSent = true;
                Telemetry.Board("first_move", _run, ("action", a), ("latency_ms", (long)((Time.unscaledTime - _run.ReadyAt) * 1000f)),
                    ("action_index", _run.ActionIndex));
            }
            var p = new List<(string, object)>
            {
                ("action", a), ("action_index", _run.ActionIndex), ("move_cost", act.Kind == 'T' ? 0 : 1), ("moves_before", movesBefore),
                ("guided", 0), ("input_gap_ms", gap),
            };
            switch (act.Kind)
            {
                case 'D': p.Add(("column", act.A)); break;
                case 'T': p.Add(("row", act.A)); break;
                case 'A': p.Add(("from_cell", Cell(act.A, act.B))); break;
                case 'S': case 'M': p.Add(("from_cell", Cell(act.A, act.B))); p.Add(("to_cell", Cell(act.C, act.D))); break;
            }
            Telemetry.Board("move_executed", _run, p.ToArray());
            if (act.Kind == 'T') Telemetry.Board("tray_event", _run, ("stage", "fire"), ("tray_count", _st.TrayRockets), ("action_index", _run.ActionIndex), ("row", act.A));
            if (act.Kind == 'T' && LastChanceNow) Telemetry.Board("last_chance", _run, ("stage", "rocket"), ("tray_count", _st.TrayRockets), ("remaining_goals", GlassRules.Cost(_st)));
        }

        private bool LastChanceNow => _anLastShown;

        /// <summary>Tur yerleşince tek özet + özel taş toplamları.</summary>
        private void AnTurn(GlassAction act, GlassResult res, int colorBefore, bool gained)
        {
            if (_run == null) return;
            int frames = 0, crates = 0, ice = 0, stones = 0;
            int w = 0;
            foreach (var wave in res.Waves)
            {
                w++;
                frames += wave.Frames.Count;
                foreach (var h in wave.CrateHits) if (!GlassRules.IsCrate(h.after)) crates++;
                ice += wave.IceBroken.Count;
                stones += wave.Removed.Count;
                var made = new Dictionary<string, int>();
                foreach (var c in wave.Created) { string k = SpecialKind(c.kind); made[k] = made.TryGetValue(k, out var n) ? n + 1 : 1; }
                foreach (var kv in made)
                    Telemetry.Board("special_event", _run, ("action_index", _run.ActionIndex), ("wave", w), ("stage", "created"), ("kind", kv.Key),
                        ("count", kv.Value), ("affected_count", 0));
                if (act.Kind == 'M' && w == 1)
                {
                    Telemetry.Board("special_event", _run, ("action_index", _run.ActionIndex), ("wave", w), ("stage", "merged"),
                        ("kind", _anMergeKinds.Item1), ("partner", _anMergeKinds.Item2), ("count", 1), ("affected_count", wave.Removed.Count));
                }
                var fired = new Dictionary<string, (int n, int hit)>();
                foreach (var f in wave.Fired)
                {
                    string k = SpecialKind(f.kind);
                    fired.TryGetValue(k, out var t);
                    fired[k] = (t.n + 1, t.hit + f.zone.Count);
                }
                foreach (var kv in fired)
                    Telemetry.Board("special_event", _run, ("action_index", _run.ActionIndex), ("wave", w), ("stage", "fired"), ("kind", kv.Key),
                        ("count", kv.Value.n), ("affected_count", kv.Value.hit));
            }
            int quota = Mathf.Max(0, colorBefore - _st.ColorLeft);
            Telemetry.Board("turn_resolved", _run, ("action_index", _run.ActionIndex), ("frames_opened", frames), ("crates_broken", crates),
                ("ice_broken", ice), ("quota_hits", quota), ("waves", res.Waves.Count), ("stones_broken", stones), ("moves_left", _st.MovesLeft),
                ("remaining_goals", GlassRules.Cost(_st)), ("chain", _st.TrayChain), ("tray_count", _st.TrayRockets));
            if (gained) Telemetry.Board("tray_event", _run, ("stage", "earned"), ("tray_count", _st.TrayRockets), ("action_index", _run.ActionIndex));
        }

        private (string, string) _anMergeKinds = ("other", "other");

        private void AnNoteMerge(GlassAction act)
        {
            if (act.Kind != 'M') return;
            _anMergeKinds = (SpecialKind(_st.Board[GlassRules.Pos(act.A, act.B)]), SpecialKind(_st.Board[GlassRules.Pos(act.C, act.D)]));
        }

        /// <summary>Reddedilen işlenmiş jest: neden başına 2 sn'de bir, denemede en çok 5.</summary>
        private void AnInvalid(string action, string reason)
        {
            if (_run == null || _anInvalidCount >= 5) return;
            if (_anInvalidAt.TryGetValue(reason, out var t) && Time.unscaledTime - t < 2f) return;
            _anInvalidAt[reason] = Time.unscaledTime;
            _anInvalidCount++;
            Telemetry.Board("invalid_move", _run, ("action", action), ("reason", reason));
        }

        private void AnLesson(string key, string stage)
        {
            if (_run == null || key == null || !key.StartsWith("sb.lesson.") || !_anLessons.Add(key + stage)) return;
            Telemetry.Board("lesson_event", _run, ("lesson_id", key.Substring(3)), ("stage", stage));
        }

        private void AnLast(string stage)
        {
            if (_run == null) return;
            if (stage == "shown") { if (_anLastShown) return; _anLastShown = true; AnSurface("last_chance", "auto"); }
            Telemetry.Board("last_chance", _run, ("stage", stage), ("tray_count", _st.TrayRockets), ("remaining_goals", GlassRules.Cost(_st)));
        }

        private void AnLoss(string stage)
        {
            if (_run == null) return;
            if (stage == "shown") AnSurface("loss", "auto");
            Telemetry.Board("loss_offer", _run, ("stage", stage), ("moves_left", _st.MovesLeft), ("remaining_goals", GlassRules.Cost(_st)),
                ("undo_available", _undo.Count > 0 ? 1 : 0));
        }

        /// <summary>Tek terminal sonuç: win, loss, quit, restart.</summary>
        private void AnEnd(string outcome, int stars = 0)
        {
            if (_run == null || _run.Ended) return;
            _run.Ended = true;
            bool win = outcome == "win";
            float from = _run.ReadyAt >= 0f ? _run.ReadyAt : _run.StartedAt;
            Telemetry.Board("level_end", _run, ("level_name", _run.LevelId), ("success", win ? "true" : "false"), ("outcome", outcome),
                ("moves_left", _st.MovesLeft), ("moves_used", _st.MovesUsed), ("stars", win ? stars : 0),
                ("duration_ms", (long)((Time.unscaledTime - from) * 1000f)), ("aid_used", _anAidUsed ? 1 : 0),
                ("remaining_goals", GlassRules.Cost(_st)), ("actions", _run.ActionIndex));
            if (win) GameAnalytics.Property("glass_progress", ContiguousCleared().ToString());
        }

        private bool _anAidUsed, _anLossOpen;
        private readonly HashSet<string> _anLessons = new HashSet<string>();

        /// <summary>Çıkış (Deneme listesi): çözülmemiş deneme quit, kayıp kartından loss.</summary>
        private void ExitGame()
        {
            AnEnd(_anLossOpen ? "loss" : "quit");
            if (_anLossOpen) AnLoss("exit");
            Exit?.Invoke();
        }

        private void AnSurface(string screen, string origin)
        {
            if (_run != null) Telemetry.Board("surface_seen", _run, ("screen", screen), ("origin", origin));
            else Telemetry.App("surface_seen", "glass", ("screen", screen), ("origin", origin));
        }

        private float _anWinAt;

        private void AnWinShown(string variant)
        {
            if (_run == null) return;
            AnSurface("win", "auto");
            Telemetry.Board("win_screen_shown", _run, ("elapsed_ms", (long)((Time.unscaledTime - _anWinAt) * 1000f)), ("variant", variant));
        }

        private void AnContinue(string destination)
        {
            if (_run == null) return;
            Telemetry.Board("continue_clicked", _run, ("elapsed_ms", (long)((Time.unscaledTime - _anWinAt) * 1000f)), ("destination", destination),
                ("control", "primary"));
        }

        private void AnSeat(int slot, int piecesAfter, bool completes)
        {
            if (_run == null) return;
            Telemetry.Board("piece_seated", _run, ("slot", slot), ("pieces_after", piecesAfter), ("first_complete", completes ? 1 : 0));
            if (completes)
            {
                int best = 0, c0 = ChapterOf(_lv.Id) * ChapterSize;
                for (int i = c0 + 1; i <= c0 + ChapterSize && i <= LevelCount; i++) best += BestStars(i);
                Telemetry.Board("chapter_complete", _run, ("best_stars", best), ("art_id", ChapterOf(_lv.Id) == 1 ? "glasshouse" : "butterfly"));
                AnSurface("chapter_complete", "auto");
            }
        }
    }
}
