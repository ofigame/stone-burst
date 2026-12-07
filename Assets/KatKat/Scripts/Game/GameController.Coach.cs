using System;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Meta;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 4–20. bölüm koçluğu (kullanıcı, 2026-12-01: "3. bölümden sonra doğru hamle hatırlatmaları yapalım. roket veya prizma
    /// kazanıldığında hemen kullanabilmesi için yönlendirelim. 20inci bölüme kadar bir şekilde oyunu öğrenmesini sağlayalım ama
    /// tamamen öğreticiyle oynatmayalım … ilk birkaç hamleyi hatırlatıcı olarak gösterelim. 10uncu bölümden sonra bunları daha çok
    /// oyuncunun kontrolünde yaptıralım"). Kurallar <see cref="EarlyHelp"/>'te:
    /// <list type="bullet">
    /// <item>İlk hamleler: 4–10'da ilk 3, 11–15'te ilk 1 hamlede planlayıcının grubu hemen (~1 sn) parlar; dokunmak serbest.</item>
    /// <item>4–10: roket/Prizma kazanılınca tepsi yuvası ve en iyi hedef taş gösterilir, oyuncu onu kullanana kadar başka girdi yok
    ///   (süre de durur).</item>
    /// <item>11–20: kazanınca yalnız kısa uyarı ve tepsi nabzı; yuva seçilince en iyi hedef parlar; hamle azalınca tepside güç
    ///   kaldıysa hatırlatma.</item>
    /// </list>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Testler/yakalama kapatabilir.</summary>
        public static bool CoachEnabled = true;

        private (int slot, int x, int y)? _coachUse;
        private int _coachMoves;
        private bool _coachLeadToast, _coachSoftPending, _coachLowWarned, _coachTargetShown;
        private float _coachSlotSec;

        /// <summary>Testler: zorunlu kullanım bekliyor mu ve hedefi.</summary>
        public bool CoachUsePending => _coachUse != null;
        public Coord? CoachTarget => _coachUse is { } u ? new Coord(u.x, u.y) : (Coord?)null;

        private int CoachLevel => _levelIndex + 1;
        private bool CoachOn => CoachEnabled && (ToursOverride ?? !Application.isBatchMode) && MainLevel && !Drop3DActive;

        private void CoachReset()
        {
            _coachUse = null;
            _coachMoves = 0;
            _coachLeadToast = _coachSoftPending = _coachLowWarned = false;
            CoachHideTarget();
        }

        /// <summary>İlk hamle hatırlatması bu hamlede hemen mi gösterilir.</summary>
        private bool CoachLeadDue => CoachOn && _coachMoves < EarlyHelp.CoachLeadMoves(CoachLevel);

        /// <summary>Komut kabul edildi (TourOnAccepted'dan): sayaç, zorunlu kullanım bitti mi, yeni özel taş.</summary>
        private void CoachOnAccepted(MoveResult r)
        {
            if (r == null || _session == null) return;
            _coachMoves++;
            // Zorunlu kullanımda girdiler yalnız o yuva/hedefe izinli: kabul edilen komut odur.
            if (_coachUse != null) _coachUse = null;
            var kind = r.SpecialCreated;
            if (kind == SpecialKind.None || kind == SpecialKind.Shovel || !CoachOn || _session.State.IsTerminal) return;
            int n = CoachLevel;
            var tray = _session.State.Tray;
            int slot = tray.Count - 1;
            if (slot < 0 || tray[slot] != kind) return;
            if (CoachForce(n))
            {
                var target = CoachBestTarget(slot);
                if (target == null) return;
                _coachUse = (slot, target.Value.X, target.Value.Y);
                _tourOn = true; // tur makinesi gösterir ve girdiyi kapılar (TourShowCurrent → CoachShowUse)
                GameAnalytics.Log("coach_special", ("level_number", n), ("kind", kind.ToString()));
            }
            else if (CoachNudge(n)) _coachSoftPending = true;
        }

        /// <summary>Tur katmanında: önce tepsi yuvası, yuva seçilince hedef taş.</summary>
        private void CoachShowUse()
        {
            var u = _coachUse.Value;
            var tray = _session.State.Tray;
            if (u.slot >= tray.Count)
            {
                _coachUse = null;
                HideTour();
                _tourOn = _tourSpecialPending;
                return;
            }
            if (_traySlot != u.slot)
                TourOverlay.Show(_hud.TraySlotRect(u.slot), Loc.T(tray[u.slot] == SpecialKind.Rainbow ? "coach.use.prism" : "coach.use.rocket"), true, null);
            else
                TourOverlay.Show(CellsRect(new[] { new Coord(u.x, u.y) }), Loc.T("tut.use.cell"), true, null);
        }

        private bool CoachAllowsCell(int x, int y)
        {
            var u = _coachUse.Value;
            bool ok = _traySlot == u.slot && x == u.x && y == u.y;
            if (!ok) NudgeTour();
            return ok;
        }

        /// <summary>
        /// Tepsideki gücün en iyi hedefi: her etkin hücre tahta kopyasında denenir; kazanç, görev ilerlemesi (ağır) ve soyulan
        /// katman sayısına göre seçilir. Etkisiz hedefler (reddedilen) atlanır.
        /// </summary>
        private Coord? CoachBestTarget(int slot)
        {
            var s0 = _session.State;
            var b = s0.Board;
            double best = double.MinValue;
            Coord? pick = null;
            for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++)
            {
                if (!b[x, y].Active) continue;
                var s = s0.Clone();
                var r = RulesEngine.TryApply(s, Command.UseSpecial(slot, x, y));
                if (!r.Accepted) continue;
                double score = r.TotalPeeled;
                for (int i = 0; i < s.Goals.Count && i < s0.Goals.Count; i++)
                    score += 6 * (Math.Min(s.Goals[i].Progress, s.Goals[i].Amount) - Math.Min(s0.Goals[i].Progress, s0.Goals[i].Amount));
                if (s.Status == GameStatus.Won) score += 1000;
                if (score > best) { best = score; pick = new Coord(x, y); }
            }
            return pick;
        }

        /// <summary>Her kare (Update): 11–20 uyarıları ve hamle azalınca tepsi hatırlatması.</summary>
        private void CoachTick()
        {
            if (_session == null || !CoachOn || CurrentPhase != Phase.Idle || _board.IsPlaying || _hud.PanelOpen || _menu.IsOpen || _tourOn) return;
            if (_session.State.Status != GameStatus.Idle) return;
            int n = CoachLevel;
            if (!EarlyHelp.InCoachRange(n)) return;
            if (_coachSoftPending)
            {
                _coachSoftPending = false;
                var tray = _session.State.Tray;
                bool rain = tray.Count > 0 && tray[tray.Count - 1] == SpecialKind.Rainbow;
                _hud.ShowToast(Loc.T(rain ? "coach.ready.prism" : "coach.ready.rocket"), 2.4f);
                _hud.PulseTray();
                return;
            }
            if (!_coachLowWarned && _session.State.MovesLeft <= EarlyHelp.CoachLowMoves && _session.State.MovesLeft > 0)
            {
                bool power = false;
                foreach (var k in _session.State.Tray) if (k != SpecialKind.Shovel) power = true;
                if (!power) return;
                _coachLowWarned = true;
                _hud.ShowToast(Loc.T("coach.tray.remind"), 2.6f);
                _hud.PulseTray();
            }
        }

        /// <summary>
        /// IdleHintStep'ten: 4–20'de oyuncu bir tepsi yuvası seçtiyse (zorunlu kullanım dışında) en iyi hedef kısa süre sonra parlar.
        /// true: kare bu adımda işlendi (boşta ipucu bekler).
        /// </summary>
        private bool CoachSlotHintStep(float dt)
        {
            bool active = _traySlot >= 0 && CoachOn && !_tourOn && EarlyHelp.InCoachRange(CoachLevel) && CurrentPhase == Phase.Idle
                && !_board.IsPlaying && !_hud.PanelOpen && _session.State.Status == GameStatus.Idle;
            if (!active) { CoachHideTarget(); return false; }
            if (_coachTargetShown) return true;
            _coachSlotSec += dt;
            if (_coachSlotSec < 0.45f) return true;
            var t = CoachBestTarget(_traySlot);
            if (t == null) return true;
            _coachTargetShown = true;
            _board.ShowIdleHint(new List<Coord> { t.Value }, glow: true);
            return true;
        }

        private void CoachHideTarget()
        {
            _coachSlotSec = 0f;
            if (!_coachTargetShown) return;
            _coachTargetShown = false;
            if (!_idleShown && _board != null) _board.HideIdleHint();
        }
    }
}
