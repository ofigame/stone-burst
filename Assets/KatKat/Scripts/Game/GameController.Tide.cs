using KatKat.Levels;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-21 Home Tide prototipi (kullanıcı: "Çok beğendim ve hemen test etmek istiyorum birebir uygulamaya çalış. Efektleride
    /// uygula"; tasarım ChatGPT "Stone Burst — A new creative direction" + "HomeTide_Studio_01"). Test listesinin başında; oyun
    /// <see cref="TideStage"/> içinde <see cref="TideRules"/> ile oynanır, ana oyun ve oyuncu kaydı etkilenmez (yalnız Test listesi
    /// tamamlandı işareti).
    /// </summary>
    public sealed partial class GameController
    {
        public const int TideSlot = GlassSlot + GlassLevels;
        /// <summary>2026-12-21: Test listesindeki Home Tide yuvaları Kıyı Hazineleri (Home Tide 3.2, kaydırmalı üçlü) bölümlerini açar
        /// (kullanıcı: blok indirmeli Tide "oyun tarzı güzel değil"; 3.2 maketleri onaylandı, "Evet, başla"). Eski TideStage kodu duruyor.</summary>
        public const int TideLevels = 3;

        private CoastStage _tide;
        public CoastStage CoastStageForTest => _tide;

        private static string TideId(int n) => $"coast_{n:00}";

        private LevelData TideTrial(int i)
        {
            int n = i - TideSlot + 1;
            if (n < 1 || n > TideLevels) return null;
            var d = new LevelData { Id = TideId(n), TrialType = "tide" };
            d.Title = Loc.F("stack.slot", n, CoastStage.Title(n));
            return d;
        }

        private void StartTide(int i)
        {
            int n = i - TideSlot + 1;
            TideKill();
            GlassKill();
            PlatformKill();
            _trialIndex = i;
            _v1Slot = i;
            _menu.Hide();
            _music.Silence();
            _hud.HidePanel();
            _tide = CoastStage.Create((RectTransform)_hud.transform, n);
            _tide.Sound = (name, st, v) => { if (!_sound.PlayV18(name, st, v)) _sound.PlayV17(name, st, v); };
            _tide.Haptic = k => { if (k <= 0) Haptics.Light(); else if (k == 1) Haptics.Medium(); else Haptics.Strong(); };
            _tide.Won = (id, stars) =>
            {
                string key = TideId(id) + "#v1";
                if (!_save.Data.meta.trialDone.Contains(key)) { _save.Data.meta.trialDone.Add(key); _save.Save(); }
            };
            _tide.Exit = () => { TideKill(); ShowLevels(); ShowSet(); };
            Telemetry.SetMode("coast", "board");
        }

        private void TideKill()
        {
            if (_tide != null) { _tide.gameObject.SetActive(false); if (Application.isPlaying) Destroy(_tide.gameObject); else DestroyImmediate(_tide.gameObject); }
            _tide = null;
        }
    }
}
