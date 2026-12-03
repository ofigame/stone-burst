using KatKat.Levels;
using KatKat.Meta;
using KatKat.UI;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Test listesi oturumu: bölüm ana bölüm gibi oynar (öğretici, koç, ipucu) ama ana ilerlemeye, yıldızlara, sıralamaya ve
    /// kalbe yazılmaz; "Devam" sıradaki teste. 2026-12-03: eski testler silindi (<see cref="PilotCount"/> = 0); yeni bölümler
    /// Resources/Test/test_NN dosyalarından okunur.
    /// </summary>
    public sealed partial class GameController
    {
        private bool _v1Test, _v1Pending, _v1TourIgnore;
        private int _v1Slot = -1;

        public bool InV1Test => _v1Test;

        private static string V1Path(int i) => $"Test/test_{i + 1:00}";

        private LevelData V1Level(int i)
        {
            var asset = KatKat.View.Res.Load<TextAsset>(V1Path(i));
            if (asset == null) return null;
            LevelData d;
            try { d = LevelParser.Parse(asset.text, asset.name); }
            catch (System.FormatException e) { Debug.LogError("[KatKat] Test bölümü okunamadı: " + e.Message); return null; }
            d.TrialType = "v1";
            d.Title = Loc.F("v1.slot", i + 1);
            return d;
        }

        /// <summary>Test listesinden: i. test bölümü (0 tabanlı).</summary>
        public void StartV1(int i)
        {
            var d = Trial(i);
            if (d == null) { ShowContentError(Loc.T("err.notfound")); return; }
            _trialIndex = i;
            _v1Slot = i;
            _menu.Hide();
            _music.Leave();
            _hud.HidePanel();
            _levelIndex = i;
            _nextKind = SessionKind.Custom;
            _v1Pending = true;
            Begin(d, i);
        }

        /// <summary>Begin başında: test kipi bayrağı (öğretici her seferinde gösterilir) ve rakip yarışının sıfırlanması.</summary>
        private void V1Prepare()
        {
            _v1Test = _v1Pending;
            _v1Pending = false;
            RivalPrepare();
            if (_v1Test) { TourIgnoreSaved = true; _v1TourIgnore = true; }
            else if (_v1TourIgnore) { TourIgnoreSaved = false; _v1TourIgnore = false; }
        }

        /// <summary>Kazanınca: ana ilerlemeye yazmadan zafer kartı; Devam sıradaki teste.</summary>
        private void V1Won()
        {
            if (!_save.Data.meta.trialDone.Contains(_level.Id + "#v1")) { _save.Data.meta.trialDone.Add(_level.Id + "#v1"); _save.Save(); }
            TourOnWon();
            if (_silentWin) return;
            _sound.PlayReward();
            Haptics.Medium();
            int slot = _v1Slot;
            bool hasNext = slot + 1 < PilotCount;
            NextLevelPreviewView.Data? next = null;
            if (hasNext)
            {
                var nd = Trial(slot + 1);
                if (nd != null) next = new NextLevelPreviewView.Data(nd, ThemeDefinition.ForLevel(slot + 1), slot + 2, false);
            }
            float shown = Time.unscaledTime;
            _hud.ShowVictory(Loc.T("win.title"), _session.State.Goals, next, EarnedStars,
                new HudView.PanelButton(hasNext ? Loc.T("btn.continue") : Loc.T("trial.list"), UiIcon.Play, true, () =>
                {
                    AnalyticsContinue(shown);
                    if (hasNext) StartV1(slot + 1); else { ShowLevels(); ShowSet(); }
                }),
                new HudView.PanelButton(Loc.T("btn.replay"), UiIcon.Restart, false, () => StartV1(slot)));
            AnalyticsWinShown();
        }

        /// <summary>Koç: zorunlu özel taş kullanımı yalnız 4. bölümde.</summary>
        private bool CoachForce(int n) => EarlyHelp.CoachForceSpecial(n);

        /// <summary>Koç: kazanınca yalnız hatırlatma.</summary>
        private bool CoachNudge(int n) => EarlyHelp.CoachNudgeSpecial(n);
    }
}
