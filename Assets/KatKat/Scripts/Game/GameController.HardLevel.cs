using KatKat.UI;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-02 (kullanıcı: "Zor bölümlerde bölümün zor olduğunu belirtelim ve daha büyük ödül alacağını bilsin"): üretimdeki usta
    /// bölümleri (trialType "boss"; 20'den itibaren her 10. bölüm) "Zor Bölüm". Haritada bitmemiş zor bölümün altında kırmızı "ZOR"
    /// şeridi; bölüm başında "Zor Bölüm!" övgüsü ve ödül duyurusu; ilk kazanımda fazladan SB Gold.
    /// </summary>
    public sealed partial class GameController
    {
        public const int HardLevelBonus = 30;

        public static bool IsHard(KatKat.Levels.LevelData d) => d != null && d.TrialType == "boss";

        /// <summary>Begin sonunda (normal oturum): zor bölüm duyurusu.</summary>
        private void HardLevelBegin()
        {
            if (_sessionKind != KatKat.Meta.SessionKind.Normal || !IsHard(_level)) return;
            _hud.ShowPraise(Loc.T("level.boss"), 3);
            bool first = !_save.Data.IsCompleted(_level.Id);
            if (first) _hud.ShowToast(Loc.F("hard.start", HardLevelBonus), 3.2f);
        }

        /// <summary>OnLevelWon'dan: ilk kazanımda zor bölüm ödülü.</summary>
        private void HardLevelOnWon(bool completedBefore)
        {
            if (completedBefore || _sessionKind != KatKat.Meta.SessionKind.Normal || !IsHard(_level)) return;
            _save.Data.meta.ingots += HardLevelBonus;
            _save.Save();
            if (!_silentWin) _hud.ShowToast(Loc.F("hard.won", HardLevelBonus), 3f);
            GameAnalytics.Log("hard_level_bonus", ("level_id", _level.Id), ("ingots", HardLevelBonus));
        }
    }
}
