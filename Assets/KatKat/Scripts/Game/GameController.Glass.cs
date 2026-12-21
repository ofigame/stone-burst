using KatKat.Levels;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-20 Cam Atlas prototipi (kullanıcı: "ilk 10 bölümü test listesine yap … ilk 10 bölümde yeni tasarımı da istiyorum"; tasarım
    /// ChatGPT "Stone Burst Design v1"). Test listesinin sonunda 10 bölüm; oyun <see cref="GlassStage"/> içinde kendi kurallarıyla
    /// (<see cref="GlassRules"/>) oynanır, ana oyun ve oyuncu kaydı etkilenmez (yalnız Test listesi tamamlandı işareti).
    /// </summary>
    public sealed partial class GameController
    {
        public const int GlassSlot = PlatformSlot + PlatformLevels;
        public const int GlassLevels = GlassStage.LevelCount;

        private GlassStage _glass;
        public GlassStage GlassStageForTest => _glass;

        private static string GlassId(int n) => $"glass_{n:00}";

        private LevelData GlassTrial(int i)
        {
            int n = i - GlassSlot + 1;
            if (GlassStage.Level(n) == null) return null;
            var d = new LevelData { Id = GlassId(n), TrialType = "glass" };
            d.Title = Loc.F("stack.slot", n, GlassStage.Title(n));
            return d;
        }

        private void StartGlass(int i)
        {
            int n = i - GlassSlot + 1;
            TideKill();
            GlassKill();
            PlatformKill();
            _trialIndex = i;
            _v1Slot = i;
            _menu.Hide();
            _music.Silence();
            _hud.HidePanel();
            _glass = GlassStage.Create((RectTransform)_hud.transform, n);
            _glass.Sound = (name, st, v) => { if (!_sound.PlayV18(name, st, v)) _sound.PlayV17(name, st, v); };
            _glass.Haptic = k => { if (k <= 0) Haptics.Light(); else if (k == 1) Haptics.Medium(); else Haptics.Strong(); };
            _glass.Won = (id, stars) =>
            {
                string key = GlassId(id) + "#v1";
                if (!_save.Data.meta.trialDone.Contains(key)) { _save.Data.meta.trialDone.Add(key); _save.Save(); }
            };
            _glass.Exit = () => { GlassKill(); ShowLevels(); ShowSet(); Telemetry.SetMode("meta", "test_list"); Telemetry.App("surface_seen", "meta", ("screen", "test_list"), ("origin", "back")); };
            _glass.Next = id => { if (id <= GlassLevels) StartV1(GlassSlot + id - 1); else _glass.Exit(); };
        }

        private void GlassKill()
        {
            if (_glass != null) { _glass.gameObject.SetActive(false); if (Application.isPlaying) Destroy(_glass.gameObject); else DestroyImmediate(_glass.gameObject); }
            _glass = null;
        }
    }
}
