using KatKat.Levels;
using KatKat.Meta;
using KatKat.UI;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Test listesi oturumu: ana ilerlemeye, yıldızlara, sıralamaya ve kalbe yazılmaz; öğretici, koç ve ipucu yok; "Devam" sıradaki
    /// teste. 2026-12-03: katmanlı yapı bölümleri (piramit, kalp, kale …; Resources/Test/test_NN, Editor/StackShapeLevels üretir),
    /// kalın taş görünümüyle (<see cref="KatKat.View.StackView.Thick"/>).
    /// </summary>
    public sealed partial class GameController
    {
        private bool _v1Test, _v1Pending;
        private int _v1Slot = -1;

        public bool InV1Test => _v1Test;

        /// <summary>
        /// 2026-12-04 (kullanıcı: "oyuna bağla. Ama 10 test bölümü oluştur. ana bölümlere dokunma"): eski 3D tahta bölümleri
        /// (Resources/Test3D/test3d_NN). Listede yok; dosyalar ve denetim testleri duruyor.
        /// </summary>
        public const int Board3DCount = 20;

        /// <summary>
        /// 2026-12-04 (kullanıcı: "test bölümlerinde 31 bölüm var hepsini sil. Bu blok indirmeden 10 test bölüm yap. Bölümler artan
        /// kolon sayısı ile ilerlesin. İlk bölümde 6 kolon, 10. bölümde 12 kolon olsun."): Test listesi yalnız blok indirme
        /// (Resources/Test3D/drop_NN, TrialType "drop3d", GameController.Drop). Eski katmanlı yapı, 3D tahta, eşleştirme ve kristal
        /// kazısı bölümleri listeden çıktı (dosyaları yerinde).
        /// </summary>
        /// <remarks>2026-12-06 (kullanıcı: "7 kolonlu kolay ... orta ... zor bölüm ... Bu mantığı diğer bölümlere de yay. Test bölüm
        /// sayısını bu mantığa göre kaç bölüm oluyorsa o kadar olsun"): 7–11 kolonun her birinde kolay, orta, zor (5 × 3 = 15).</remarks>
        /// <remarks>2026-12-13 (kullanıcı: "test alanında sadece bu yaptıklarımız olsun diğer 19 bölümü sil"): liste yalnız Drop, Match &amp;
        /// Move prototipi: A (anında eşleşme, özel taş, enerji) 2, B (tahtada işçi) 3, C (enerjiyle yılan) 3 bölüm. Eski 19 bölüm
        /// Resources/Test3D/eski klasöründe, listede yok; yalnız otomatik testler okur (<see cref="OldTestLevels"/>).</remarks>
        public static readonly string[] PilotFiles = { "drop_20", "drop_21", "drop_22", "drop_23", "drop_24", "drop_25", "drop_26", "drop_27" };

        public const int DropCount = 8;

        /// <summary>Eski blok indirme test bölümlerinin sayısı (Resources/Test3D/eski/drop_01–19).</summary>
        public const int OldDropCount = 19;

        /// <summary>Testler: StartV1 eski 19 bölümü açar (listede değiller).</summary>
        public static bool OldTestLevels;

        private static string V1Path(int i) => OldTestLevels ? $"Test3D/eski/drop_{i + 1:00}" : "Test3D/" + PilotFiles[i];

        private LevelData V1Level(int i)
        {
            var asset = KatKat.View.Res.Load<TextAsset>(V1Path(i));
            if (asset == null) return null;
            LevelData d;
            try { d = LevelParser.Parse(asset.text, asset.name); }
            catch (System.FormatException e) { Debug.LogError("[KatKat] Test bölümü okunamadı: " + e.Message); return null; }
            d.TrialType = "drop3d";
            d.Title = Loc.F("stack.slot", i + 1, Loc.T("board3d.title." + d.Title));
            return d;
        }

        /// <summary>Gerçek 3D tahta yalnız Test listesindeki 3D bölümlerde (ana bölümler 2B kalır).</summary>
        private bool Board3DActive => _level != null && (_level.TrialType == "drop3d" || _v1Test && (_level.TrialType == "board3d" || _level.TrialType == "line3d"));

        private bool Line3DActive => _v1Test && _level?.TrialType == "line3d";

        /// <summary>Test listesinden: i. test bölümü (0 tabanlı).</summary>
        public void StartV1(int i)
        {
            var d = Trial(i);
            if (d == null) { ShowContentError(Loc.T("err.notfound")); return; }
            _trialIndex = i;
            _v1Slot = i;
            _menu.Hide();
            // 2026-12-06 (kullanıcı: "oyun oynanırken ana müziğimi kullanmayalım"): blok indirme bölümünde müzik yok; sona doğru ritim çalar.
            if (d.Id != null && d.Id.StartsWith("drop_")) _music.Silence(); else _music.Leave();
            _hud.HidePanel();
            _levelIndex = i;
            _nextKind = SessionKind.Custom;
            _v1Pending = true;
            Begin(d, i);
        }

        /// <summary>Begin başında: test kipi bayrağı, kalın taş görünümü ve rakip yarışının sıfırlanması.</summary>
        private void V1Prepare()
        {
            _v1Test = _v1Pending;
            _v1Pending = false;
            RivalPrepare();
            StackView.Thick = _v1Test && (_level.TrialType == "stack" || _level.TrialType == "crystaldig"); // kalın taş görünümü yalnız katmanlı yapı test bölümlerinde
        }

        /// <summary>Kazanınca: ana ilerlemeye yazmadan zafer kartı; Devam sıradaki teste.</summary>
        private void V1Won()
        {
            if (!_save.Data.meta.trialDone.Contains(_level.Id + "#v1")) { _save.Data.meta.trialDone.Add(_level.Id + "#v1"); _save.Save(); }
            TourOnWon();
            if (_silentWin) return;
            _sound.SetPulse(0);
            if (!(Drop3DActive && _sound.PlayV18("win-jingle"))) _sound.PlayReward();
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
