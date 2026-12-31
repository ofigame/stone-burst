using KatKat.Meta;
using System;

namespace KatKat.UI
{
    /// <summary>Kurtarma Merkezi puanlaması: denemenin ölçümü ve zafer penceresinin yıldız/parça verisi.</summary>
    public sealed partial class TapeStage
    {
        /// <summary>Zafer penceresi (denetleyici Won içinde doldurur): denemenin yıldızı, haritada sıradaki proje (-1: hepsi kurulu) ve en son geçilen bölüm.</summary>
        public int WinStars, WinPiece = -1, WinLevel;
        /// <summary>Sıradaki yapı şimdi kurulabilir mi (ödül ve reklam sonrası yeniden sorulur).</summary>
        public Func<bool> BuildReady;
        /// <summary>Penceredeki KUR: ana sayfa onay kartı açık gelsin.</summary>
        public Action BuildPressed;

        /// <summary>Bu denemenin ölçümü. Süre: yalnız oyuncunun düşünme/sürükleme süresi (animasyon, pencere ve duraklatma hariç).</summary>
        public BurstScore.Run ScoreRun()
        {
            int min = _lv.Solution != null && _lv.Solution.Count > 0 ? _lv.Solution.Count : Math.Max(1, _st.Used);
            return new BurstScore.Run
            {
                Budget = _lv.Limited ? _lv.Moves : 0, Minimum = min, Used = _st.Used,
                ActiveMs = (long)(_logThink * 1000f), TargetMs = BurstScore.TargetMs(min),
                Assisted = _st.Heats > 0 || _st.Cuts > 0 || _st.ExtraMoves > 0 || _st.AdMoves > 0 || _st.GiftMoves > 0 && _st.Used > _lv.Moves || _logHints > 0 || _logUndos > 0,
            };
        }
    }
}
