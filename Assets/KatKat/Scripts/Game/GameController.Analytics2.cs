using KatKat.Core;
using KatKat.Meta;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-02 tutma analizi olayları (danışman belgesi "Stone_Burst_Retention_Stratejisi", §6 "Kaydedilmesi gereken olaylar").
    /// Yalnız kayıt; oynanışı değiştirmez. first_open / session_start / app_remove Firebase'in kendi olaylarıdır; reklam
    /// gösterimleri ad_rewarded / ad_interstitial, ipucu auto_hint / hint_request olarak zaten kayıtlı.
    /// </summary>
    public sealed partial class GameController
    {
        private float _levelStartAt;
        private int _moveIndex;
        private bool _waterFlowLogged;
        private int _bigGroupBefore;

        private string AnalyticsLevelId => _level != null ? _level.Id : "";

        /// <summary>Uygulama açılış sayısı (cihazda; günlük bulmaca ve arka plana geçiş olaylarında).</summary>
        private static int SessionNumber
        {
            get => PlayerPrefs.GetInt("katkat.session_n", 0);
            set { PlayerPrefs.SetInt("katkat.session_n", value); PlayerPrefs.Save(); }
        }

        private static bool _sessionCounted;
        private float _appStartAt;

        private void AnalyticsSessionBegin()
        {
            if (_sessionCounted) return;
            _sessionCounted = true;
            SessionNumber = SessionNumber + 1;
            _appStartAt = Time.realtimeSinceStartup;
        }

        /// <summary>Begin sonunda: tahta hazır (yükleme süresi), sayaçlar sıfır.</summary>
        private void AnalyticsBoardReady(float beginAt)
        {
            _levelStartAt = Time.realtimeSinceStartup;
            _moveIndex = 0;
            _waterFlowLogged = false;
            _bigGroupBefore = _session != null ? BiggestGroup(_session.State.Board) : 0;
            GameAnalytics.Log("board_ready", ("level_id", AnalyticsLevelId), ("level_number", AnalyticsLevelNumber),
                ("loading_ms", Mathf.RoundToInt((Time.realtimeSinceStartup - beginAt) * 1000f)), ("variant", _v1Test ? "v1test" : "live"));
            if (_sessionKind == SessionKind.Daily) GameAnalytics.Log("daily_puzzle_start", ("session_number", SessionNumber));
        }

        private static int BiggestGroup(BoardState b)
        {
            int best = 0;
            foreach (var c in GroupFinder.AllComponents(b)) if (c.Count > best) best = c.Count;
            return best;
        }

        /// <summary>Kabul edilen her komut (TourOnAccepted'dan).</summary>
        private void AnalyticsMove(MoveResult r, bool guided)
        {
            if (r == null || _session == null) return;
            _moveIndex++;
            string id = AnalyticsLevelId;
            var cmd = r.Command.Type;
            if (cmd == CommandType.Tap)
                GameAnalytics.Log("move_executed", ("level_id", id), ("group_size", r.TappedGroup.Count), ("guided", guided ? 1 : 0), ("move_index", _moveIndex));
            if (guided) GameAnalytics.Log("tutorial_step_complete", ("step_id", _tourCursor), ("level_id", id),
                ("duration_ms", Mathf.RoundToInt((Time.realtimeSinceStartup - _tourStepAt) * 1000f)));
            if (r.SpecialCreated != SpecialKind.None)
                GameAnalytics.Log("special_earned", ("special_type", r.SpecialCreated.ToString()), ("group_size", r.TappedGroup.Count), ("level_id", id));
            if (cmd == CommandType.UseSpecial || cmd == CommandType.Bomb)
                GameAnalytics.Log("special_used", ("special_type", r.UsedSpecial.ToString()), ("affected_count", r.TotalPeeled), ("level_id", id));
            foreach (var w in r.Waves)
            {
                if (w.ComboWith != SpecialKind.None)
                    GameAnalytics.Log("special_combined", ("first_type", w.Fired.ToString()), ("second_type", w.ComboWith.ToString()), ("level_id", id));
                else if (w.MergedFrom.HasValue)
                    GameAnalytics.Log("special_combined", ("first_type", "Rocket"), ("second_type", "Rocket"), ("level_id", id));
            }
            if (WaterLevel && !_waterFlowLogged && r.WaterSent > 0)
            {
                _waterFlowLogged = true;
                GameAnalytics.Log("water_flow_started", ("level_id", id), ("move_index", _moveIndex));
            }
            // Katman soyulunca oluşan büyük grup (5+): hamleden önce yoktu, şimdi var.
            int big = BiggestGroup(_session.State.Board);
            if (big >= RulesEngine.RocketGroupSize && big > _bigGroupBefore)
                GameAnalytics.Log("group_created_by_peel", ("group_size", big), ("move_index", _moveIndex), ("level_id", id));
            _bigGroupBefore = big;
        }

        private void AnalyticsInvalid(RejectReason reason) =>
            GameAnalytics.Log("invalid_move", ("level_id", AnalyticsLevelId), ("reason", reason.ToString()));

        private float _tourStepAt;

        /// <summary>Yönlendirmeli adım gösterildi.</summary>
        private void AnalyticsTutorialStart(int step)
        {
            _tourStepAt = Time.realtimeSinceStartup;
            GameAnalytics.Log("tutorial_step_start", ("step_id", step), ("level_id", AnalyticsLevelId));
        }

        /// <summary>AnalyticsLevelEnd'den: danışmanın istediği ayrık olaylar.</summary>
        private void AnalyticsLevelResult(bool success, int stars)
        {
            int dur = Mathf.RoundToInt(Time.realtimeSinceStartup - _levelStartAt);
            if (success)
            {
                GameAnalytics.Log("level_complete", ("level_id", AnalyticsLevelId), ("level_number", AnalyticsLevelNumber), ("duration", dur),
                    ("moves_left", _session != null ? _session.State.MovesLeft : 0), ("stars", stars));
                if (WaterLevel) GameAnalytics.Log("water_goal_complete", ("level_id", AnalyticsLevelId), ("moves_used", _outcome != null ? _outcome.MovesUsed : 0));
            }
            else
            {
                int remaining = 0;
                if (_session != null) foreach (var g in _session.State.Goals) remaining += Mathf.Max(0, g.Amount - g.Progress);
                GameAnalytics.Log("level_fail", ("level_id", AnalyticsLevelId), ("level_number", AnalyticsLevelNumber), ("remaining_goals", remaining), ("duration", dur));
            }
        }

        private void AnalyticsWinShown() => GameAnalytics.Log("win_screen_shown", ("level_id", AnalyticsLevelId), ("level_number", AnalyticsLevelNumber));

        private void AnalyticsContinue(float shownAt) =>
            GameAnalytics.Log("continue_clicked", ("level_id", AnalyticsLevelId), ("elapsed_ms", Mathf.RoundToInt((Time.unscaledTime - shownAt) * 1000f)));

        private void AnalyticsBackgrounded()
        {
            string screen = _menu != null && _menu.IsOpen ? "menu" : _session != null && _session.State.Status == GameStatus.Idle ? "level" : "result";
            GameAnalytics.Log("app_backgrounded", ("level_id", AnalyticsLevelId), ("screen", screen),
                ("session_duration", Mathf.RoundToInt(Time.realtimeSinceStartup - _appStartAt)), ("session_number", SessionNumber));
        }
    }
}
