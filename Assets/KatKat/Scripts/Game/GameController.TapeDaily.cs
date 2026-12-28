using System;
using System.Globalization;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-28 Okyanus günlük ödül sandığı (kullanıcı: "Evet, ekle"; görsel ve akış ChatGPT paketi). Ana sayfa her kurulduğunda
    /// günün sandığı alınmadıysa tam ekran açılır; ödül 7 günlük döngü, gün atlanırsa 1. güne dönülür. Kurallar: yalnız çevrimiçi
    /// (ödüller çevrimdışı verilmez), ilk <see cref="DailyMinLevels"/> bölüm bitmeden gösterilmez, cihaz saati geri alınmışsa açılmaz.
    /// Gün kimliği şimdilik yerel takvim (reklam günlük sınırlarıyla aynı); sunucu günü gelince yalnız <see cref="DailyToday"/> değişir.
    /// </summary>
    public partial class GameController
    {
        /// <summary>Geçici ödül tablosu (SB Gold, 1–7. gün); ChatGPT ekonomi onayına kadar.</summary>
        public static readonly int[] DailyGold = { 10, 15, 20, 25, 30, 40, 60 };
        private const int DailyMinLevels = 2;

        private SatinDaily _chest;
        public SatinDaily DailyForTest => _chest;
        /// <summary>Test: gün kimliği zorlanır (null: yerel takvim).</summary>
        public static Func<DateTime> DailyNowOverride;

        private static DateTime DailyNow => DailyNowOverride != null ? DailyNowOverride() : DateTime.Now;
        private static string DailyToday => DailyNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>Bugün alınacak sandığın günü (1–7) ve miktarı; alınmışsa ya da saat geri alınmışsa 0.</summary>
        public int DailyDue(out int gold)
        {
            gold = 0;
            var m = _save.Data.meta;
            string today = DailyToday;
            if (string.Equals(m.dailyChestLast, today, StringComparison.Ordinal)) return 0;
            if (!string.IsNullOrEmpty(m.dailyChestLast) && string.CompareOrdinal(m.dailyChestLast, today) > 0) return 0; // saat geri alınmış
            string yesterday = DailyNow.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            int streak = string.Equals(m.dailyChestLast, yesterday, StringComparison.Ordinal) ? m.dailyChestStreak : 0;
            int day = streak % DailyGold.Length + 1;
            gold = DailyGold[day - 1];
            return day;
        }

        private int TapeDoneCount()
        {
            int n = 0;
            for (int k = 1; k <= TapeLevelCount; k++) if (_save.Data.meta.trialDone.Contains(TapeId(k) + "#v1")) n++;
            return n;
        }

        /// <summary>Ana sayfa kurulunca çağrılır: koşullar uygunsa sandık açılır.</summary>
        private void TryDailyChest()
        {
            if (_chest || !TapeIsMain || _tapeMapAllResidents || _tape != null || _aquarium) return;
            if (!IsOnline || TapeDoneCount() < DailyMinLevels) return;
            int day = DailyDue(out int gold);
            if (day <= 0) return;
            ShowDailyChest(day, gold);
        }

        private void ShowDailyChest(int day, int gold)
        {
            DailyKill();
            var page = _menu != null ? _menu.TapeOverlayHost() : null;
            var parent = page ? page : (RectTransform)_hud.transform;
            _chest = SatinDaily.Create(parent, day, gold);
            _chest.Claim = DailyClaim;
            _chest.Closed = () => { _chest = null; if (_tapeMap) ShowTapeMapAt(TapeCurrent()); };
            Telemetry.SetMode("tape", "daily");
        }

        /// <summary>Al: hak yeniden doğrulanır (çift dokunuş ve gün değişimine karşı), SB Gold bakiyeye yazılır.</summary>
        private bool DailyClaim()
        {
            int day = DailyDue(out int gold);
            if (day <= 0) return true; // zaten alınmış: yeniden verilmez, katman kapanır
            if (!RequireOnline()) return false;
            var m = _save.Data.meta;
            m.ingots += gold;
            m.dailyChestStreak = day;
            m.dailyChestLast = DailyToday;
            _save.Save();
            Telemetry.App("daily_chest", "tape", ("day", day), ("gold", gold));
            return true;
        }

        private void DailyKill()
        {
            if (_chest) { _chest.gameObject.SetActive(false); if (Application.isPlaying) Destroy(_chest.gameObject); else DestroyImmediate(_chest.gameObject); }
            _chest = null;
        }

        /// <summary>Yakalama: sandık zorla açılır (gün, açık hâl).</summary>
        public void DailyForCapture(int day, bool open)
        {
            ShowDailyChest(day, DailyGold[Mathf.Clamp(day, 1, DailyGold.Length) - 1]);
            _chest.Claim = () => false;
            if (open) { _chest.Tap("lid"); _chest.Tick(2f); }
            else _chest.Tick(0.1f);
        }
    }
}
