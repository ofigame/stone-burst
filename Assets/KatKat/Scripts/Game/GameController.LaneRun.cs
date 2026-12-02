using System.Collections.Generic;
using KatKat.Core;
using KatKat.Meta;
using KatKat.UI;
using KatKat.View;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-02 köprü koşusu testi (kullanıcı: "haritamızda köprüleri birbirine bağlayan bölümlerin arasına mı koysak"; "her kara
    /// parçasında 7 bölüm var"; "bu koşuda toplanmayı bekleyen hamleler olsun. Roket olabilir. Bunlar ek olacak … bölüm seviyesine göre
    /// zorluğu artacak"; "kazanacağı ekler 7 bölüme yayılsın. 1 tane kazanırsa sonraki ilk bölüme tek verir"; "hemen test amaçlı yap").
    /// Yalnız Test listesinin 12. maddesi: 21. bölümden sonraki köprü → koşu → 22–28. bölümler (ana veri) → sonraki köprü → 29–35 …
    /// Toplanan ekler sırayla birer birer bölümlere: +N hamle başlangıç hamlesine, roket tepsiye. Ek bölüm kazanılana dek kalır
    /// (yeniden denemede tekrar verilir; GameSession.Restart başlangıç durumuna döner). Ana ilerlemeye, yıldıza, sıralamaya yazılmaz.
    /// </summary>
    public sealed partial class GameController
    {
        public const int RunSlot = 11;
        /// <summary>Test listesinden ilk köprü: 21. bölümden sonra (koşu 22. bölüme açılır).</summary>
        public const int RunFirstIndex = 21;

        private bool _runTest, _runPending;
        private int _runBase = RunFirstIndex, _runStep;
        private readonly RunBonus[] _runBonus = new RunBonus[LaneRun.MaxBonus];
        private LaneRun _laneRun;

        public LaneRun LaneRunView => _laneRun;
        public bool InRunTest => _runTest;
        public int RunStep => _runStep;
        public RunBonus RunBonusAt(int step) => step >= 0 && step < _runBonus.Length ? _runBonus[step] : RunBonus.None;

        /// <summary>Toplanan ekler sırayla 7 bölüme: i. ek i. bölüme (1 ek → yalnız ilk bölüm).</summary>
        public static void Distribute(IList<RunBonus> got, RunBonus[] slots)
        {
            for (int i = 0; i < slots.Length; i++) slots[i] = got != null && i < got.Count ? got[i] : RunBonus.None;
        }

        /// <summary>Köprü koşusunu başlatır; bitince ekler dağıtılır ve köprünün açtığı ilk bölüm başlar.</summary>
        public void RunStart(int firstIndex)
        {
            if (_laneRun != null) _laneRun.Close();
            _menu.Hide();
            _music.Leave();
            _hud.HidePanel();
            _runBase = firstIndex;
            _runStep = 0;
            var theme = ThemeDefinition.ForLevel(firstIndex);
            _laneRun = LaneRun.Begin(firstIndex + 1, theme.Id, got =>
            {
                _laneRun = null;
                Distribute(got, _runBonus);
                RunPlay(0);
            });
        }

        /// <summary>Köprüden sonraki step. bölüm (0..6).</summary>
        public void RunPlay(int step)
        {
            _runStep = step;
            int idx = _runBase + step;
            if (idx < 0 || idx >= _catalog.Count || _catalog.Levels[idx] == null) { ShowLevels(); ShowSet(); return; }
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

        /// <summary>Başlangıç durumuna bu bölümün eki (oturum oluşmadan; yeniden denemede de aynı).</summary>
        private void RunApply(LevelState s)
        {
            if (!_runTest) return;
            var b = RunBonusAt(_runStep);
            if (b == RunBonus.Rocket) { if (s.Tray.Count < LevelState.TrayCapacity) s.Tray.Add(SpecialKind.RocketRow); }
            else if (b != RunBonus.None) s.MovesLeft += (int)b;
        }

        private void RunAfterBegin()
        {
            if (!_runTest) return;
            var b = RunBonusAt(_runStep);
            if (b != RunBonus.None) _hud.ShowToast(Loc.F("run.levelbonus", LaneRun.Describe(b)), 2.6f);
        }

        /// <summary>Kazanınca: sıradaki bölüm ya da 7. bölümden sonra yeni köprü koşusu.</summary>
        private void RunWon()
        {
            int next = _runStep + 1;
            bool bridge = next >= LaneRun.MaxBonus;
            int nextIdx = _runBase + next;
            NextLevelPreviewView.Data? preview = null;
            if (!bridge && nextIdx < _catalog.Count && _catalog.Levels[nextIdx] != null)
                preview = new NextLevelPreviewView.Data(_catalog.Levels[nextIdx], ThemeDefinition.ForLevel(nextIdx), nextIdx + 1, false);
            int step = _runStep;
            _hud.ShowVictory(Loc.T("win.title"), _session.State.Goals, preview, EarnedStars,
                new HudView.PanelButton(bridge ? Loc.T("run.nextbridge") : Loc.T("btn.continue"), UiIcon.Play, true, () =>
                {
                    if (bridge) RunStart(_runBase + LaneRun.MaxBonus); else RunPlay(next);
                }),
                new HudView.PanelButton(Loc.T("btn.replay"), UiIcon.Restart, false, () => RunPlay(step)));
        }
    }
}
