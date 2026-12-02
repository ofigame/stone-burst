using KatKat.Core;
using KatKat.Meta;
using KatKat.UI;
using KatKat.View;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-02 köprü (şerit) koşusu testi. Yalnız Test listesinin 12. maddesi: 21. bölümden sonraki köprüde koşu → 22–28. bölümler
    /// (ana veri) → sonraki köprü → 29–35 … Kullanıcının koşu tanımı (madde 7): kazanılan ek hamle ve roketler sonraki 7 bölüme
    /// dengeli dağılır (<see cref="RunRewardPlan"/>), plan kalıcı kaydedilir (ayrı anahtar), bölüm kazanılınca o bölümün payı
    /// kullanılmış olur (yeniden denemede pay yine verilir; kazanılmadan tükenmez). Ana ilerlemeye, yıldıza, sıralamaya yazılmaz:
    /// koşu yıldızları testte toplam yıldıza eklenmez.
    /// </summary>
    public sealed partial class GameController
    {
        public const int RunSlot = 11;
        /// <summary>Test listesinden ilk köprü: 21. bölümden sonra (koşu 22. bölüme açılır).</summary>
        public const int RunFirstIndex = 21;

        private bool _runTest, _runPending;
        private int _runBase = RunFirstIndex, _runStep, _runWorld;
        private RunRewardPlan _runPlan;
        private LaneRun _laneRun;

        public LaneRun LaneRunView => _laneRun;
        public bool InRunTest => _runTest;
        public int RunStep => _runStep;
        public RunRewardPlan RunPlan => _runPlan;

        /// <summary>
        /// Koşuyu başlatır; bitince ödüller planlanır, kaydedilir ve köprünün açtığı ilk bölüm başlar. world &lt; 0: önce gezegen
        /// seçici (2026-12-02 kullanıcı: "kaç çeşit dünyamız varsa hepsi için örnekler yap test edeyim"). Sonraki köprü sıradaki gezegende.
        /// </summary>
        public void RunStart(int firstIndex, int world = -1)
        {
            if (world < 0) { LaneRun.ShowWorldPicker(w => RunStart(firstIndex, w), null); return; }
            _runWorld = world;
            if (_laneRun != null) _laneRun.Close();
            _menu.Hide();
            _music.Leave();
            _hud.HidePanel();
            _runBase = firstIndex;
            _runStep = 0;
            LaneRun.SoundOn = _save.Data.sound;
            _laneRun = LaneRun.Begin(firstIndex + 1, world, (moves, rockets, stars) =>
            {
                _laneRun = null;
                _runPlan = RunRewardPlan.Make(firstIndex, moves, rockets, stars);
                _runPlan.Save();
                RunPlay(0);
            });
        }

        /// <summary>Köprüden sonraki step. bölüm (0..6).</summary>
        public void RunPlay(int step)
        {
            _runStep = step;
            int idx = _runBase + step;
            if (idx < 0 || idx >= _catalog.Count || _catalog.Levels[idx] == null) { ShowLevels(); ShowSet(); return; }
            if (_runPlan == null) _runPlan = RunRewardPlan.Load();
            _trialIndex = RunSlot;
            _v1Slot = RunSlot;
            _menu.Hide();
            _music.Leave();
            _hud.HidePanel();
            _levelIndex = idx;
            _nextKind = SessionKind.Custom;
            _v1Pending = true;
            _runPending = true;
            Begin(_catalog.Levels[idx], idx);
        }

        /// <summary>Begin başında (V1Prepare içinden).</summary>
        private void RunPrepare()
        {
            _runTest = _runPending;
            _runPending = false;
        }

        private bool RunPlanFor(int step) => _runPlan != null && _runPlan.baseIndex == _runBase && _runPlan.HasAny(step);

        /// <summary>Başlangıç durumuna bu bölümün payı (oturum oluşmadan; yeniden denemede de aynı).</summary>
        private void RunApply(LevelState s)
        {
            if (!_runTest || !RunPlanFor(_runStep)) return;
            s.MovesLeft += _runPlan.moves[_runStep];
            for (int i = 0; i < _runPlan.rockets[_runStep]; i++)
                if (s.Tray.Count < LevelState.TrayCapacity) s.Tray.Add(SpecialKind.RocketRow);
        }

        private void RunAfterBegin()
        {
            if (!_runTest || !RunPlanFor(_runStep)) return;
            _hud.ShowToast(Loc.F("run.levelbonus", _runPlan.Describe(_runStep)), 2.8f);
        }

        /// <summary>Kazanınca: pay kullanıldı; sıradaki bölüm ya da 7. bölümden sonra yeni köprü koşusu.</summary>
        private void RunWon()
        {
            if (_runPlan != null && _runPlan.baseIndex == _runBase) _runPlan.MarkUsed(_runStep);
            int next = _runStep + 1;
            bool bridge = next >= RunRewardPlan.Levels;
            int nextIdx = _runBase + next;
            NextLevelPreviewView.Data? preview = null;
            if (!bridge && nextIdx < _catalog.Count && _catalog.Levels[nextIdx] != null)
                preview = new NextLevelPreviewView.Data(_catalog.Levels[nextIdx], ThemeDefinition.ForLevel(nextIdx), nextIdx + 1, false);
            int step = _runStep;
            _hud.ShowVictory(Loc.T("win.title"), _session.State.Goals, preview, EarnedStars,
                new HudView.PanelButton(bridge ? Loc.T("run.nextbridge") : Loc.T("btn.continue"), UiIcon.Play, true, () =>
                {
                    if (bridge) RunStart(_runBase + RunRewardPlan.Levels, (_runWorld + 1) % LaneRun.WorldCount); else RunPlay(next);
                }),
                new HudView.PanelButton(Loc.T("btn.replay"), UiIcon.Restart, false, () => RunPlay(step)));
        }
    }
}
