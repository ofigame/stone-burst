using KatKat.Levels;
using KatKat.Meta;
using KatKat.UI;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-02 "İlk sürüm paketi" denemesi (kullanıcı: "ilk sürüm paketine başla ama test bölümleri yap oyunun geneline dokunma";
    /// "oyunumuzun içinde 10'lu test alanı var, oraya kur"). Haritadaki Test listesi (Resources/Lab yerine bu set):
    /// <list type="bullet">
    /// <item>1. test: yeni 1. bölüm (Lab/lab_01) — yalnız ilk hamle yönlendirmeli; morlar soyulunca alttaki turkuazlar 6'lı grup
    /// olur, oyuncu bulup roketi kendisi kazanır; Prizma yok.</item>
    /// <item>2–10. test: ana 2–10. bölümler (veri aynı), yeni kurallarla: zorunlu özel taş kullanımı yalnız 4. bölümde (5–10 yalnız
    /// hatırlatma), otomatik ipucu 7 sn sonra, kısa kutlama (kalan hamleler tek patlama), "Devam" sıradaki teste.</item>
    /// </list>
    /// Oturum ana bölüm gibi oynar (öğretici, koç, ipucu, bedava hamle) ama ana ilerlemeye, yıldızlara, sıralamaya ve kalbe yazılmaz.
    /// </summary>
    public sealed partial class GameController
    {
        private bool _v1Test, _v1Pending, _v1TourIgnore;
        private int _v1Slot = -1;


        public bool InV1Test => _v1Test;

        /// <summary>Test setinin i. bölümü: 0 → Lab/lab_01, diğerleri ana bölüm verisi (kimlik aynı: torba dizisi kimliğe bağlı).</summary>
        private static string V1Path(int i) => i == 0 ? "Lab/lab_01" : i == TearSlot ? "Lab/tear_test" : i == RunSlot ? $"Levels/level_{RunFirstIndex + 1:000}" : i == RivalSlot ? $"Levels/level_{RivalFirstIndex + 1:000}" : $"Levels/level_{i + 1:000}";

        private LevelData V1Level(int i)
        {
            var asset = KatKat.View.Res.Load<TextAsset>(V1Path(i));
            if (asset == null) return null;
            LevelData d;
            try { d = LevelParser.Parse(asset.text, asset.name); }
            catch (System.FormatException e) { Debug.LogError("[KatKat] Test bölümü okunamadı: " + e.Message); return null; }
            if (i == RunSlot) { d.TrialType = "run"; d.Title = Loc.T("run.title"); } // 2026-12-02 köprü koşusu
            else if (i == RivalSlot) { d.TrialType = "rival"; d.Title = Loc.T("rival.title"); } // 2026-12-03 rakip yarışı
            else if (i == TearSlot) { d.TrialType = "tear"; d.Title = Loc.T("tear.title"); } // 2026-12-02 yırtık hücre testi (5×6 tahta: büyük taşlar)
            else if (i > 0) { d.TrialType = "v1"; d.Title = Loc.F("v1.slot", i + 1); }
            return d;
        }

        /// <summary>Test listesinden: i. test bölümü (0 tabanlı = bölüm numarası − 1).</summary>
        public void StartV1(int i)
        {
            if (i == RunSlot) { _trialIndex = i; RunStart(RunFirstIndex); return; } // 2026-12-02 köprü koşusu
            if (i == RivalSlot) { RivalPlay(RivalFirstIndex); return; } // 2026-12-03 rakip yarışı
            var d = _pilots[i] ?? (_pilots[i] = V1Level(i));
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

        /// <summary>Begin başında: test kipi bayrağı (öğretici her seferinde gösterilir).</summary>
        private void V1Prepare()
        {
            _v1Test = _v1Pending;
            _v1Pending = false;
            RunPrepare();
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
            if (_rivalOn) { RivalWon(); return; } // 2026-12-03 rakip yarışı
            if (_runTest) { RunWon(); return; } // köprü koşusu: sıradaki bölüm ya da yeni köprü
            int slot = _v1Slot;
            bool hasNext = slot + 1 < PilotCount;
            NextLevelPreviewView.Data? next = null;
            if (hasNext)
            {
                var nd = _pilots[slot + 1] ?? (_pilots[slot + 1] = V1Level(slot + 1));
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

        /// <summary>Koç: zorunlu kullanım test kipinde yalnız 4. bölümde.</summary>
        private bool CoachForce(int n) => EarlyHelp.CoachForceSpecial(n); // 2026-12-02: ana oyunda da yalnız 4. bölüm

        /// <summary>Koç: kazanınca yalnız hatırlatma (test kipinde 5–20).</summary>
        private bool CoachNudge(int n) => EarlyHelp.CoachNudgeSpecial(n);
    }
}
