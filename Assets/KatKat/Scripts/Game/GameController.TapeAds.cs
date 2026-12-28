using System;
using System.Globalization;
using KatKat.Meta;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-28 reklam stratejisi (kullanıcı: "daha çok reklam izlemeliyiz ama bıktırmadan … önerdiğin gibi"). Ödüllü reklam
    /// yalnız oyuncunun seçtiği yerlerde: hamle bitince +5 hamle (denemede bir), stok 0 araçta 1 ücretsiz araç (günde 3), ilk
    /// kazanmada +10 SB Gold (günde 10), akvaryum ödülünü ikiye katlama (günde 10), kalp (+1, var olan). Günlük sayaç cihazda.
    /// Geçiş reklamı: 6. bölümden sonra ilk kez kazanılan her 3 bölümde bir, iki gösterim arası ≥90 sn (2026-12-28), ödüllüden sonra 180 sn yok.
    /// </summary>
    public sealed partial class GameController
    {
        public const string AdTapeMoves = "tape_moves", AdTapeTool = "tape_tool", AdTapeWinGold = "tape_win_gold", AdAquaDouble = "aqua_double";
        /// <summary>Ödüllü geçiş reklamı (2026-12-28 kullanıcı: "ödüllü geçiş reklamını ekle"): kazanma penceresinde 5 sn geri sayım,
        /// "Geç" ile vazgeçilir. Geçiş reklamı sırası gelmeyen turlarda, 6. bölümden sonra 3 bölümde bir (geçişten bir sonraki bölüm).</summary>
        public const string AdTapeWinRi = "tape_win_ri";
        /// <summary>2026-12-28 Okyanus kutlaması: ilk kazanma temel ödülü; reklam iki katını ekler (toplam 3×). Geçici, ChatGPT ekonomi onayı bekliyor.</summary>
        public const int TapeWinGold = 5, TapeWinAdGold = TapeWinGold * 2, TapeWinAdFrom = 7;
        /// <summary>Patron bölümü (her 25.) ilk kazanma ödülü (ChatGPT paket örneği 20; reklam +40, toplam 60).</summary>
        public const int TapeBossGold = 20;

        /// <summary>Yerleşim başına günlük üst sınır (0 = sınırsız).</summary>
        public static int AdDailyCap(string placement) =>
            placement == AdTapeTool ? 3 : placement == AdTapeWinGold ? 10 : placement == AdAquaDouble ? 10 : placement == AdTapeWinRi ? 8 : 0;

        private static string AdDayKey(string placement) => "sb.ad." + placement + "." + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        public static int AdUsedToday(string placement) => PlayerPrefs.GetInt(AdDayKey(placement), 0);

        public static bool AdAllowedToday(string placement)
        {
            int cap = AdDailyCap(placement);
            return cap <= 0 || AdUsedToday(placement) < cap;
        }

        /// <summary>Ödüllü reklam: ödül hak edilirse günlük sayaç artar, true döner.</summary>
        private void TapeRewarded(string placement, Action<bool> done)
        {
            Ads.Show(placement, (o, token) =>
            {
                bool ok = o == AdOutcome.Rewarded;
                if (ok) { PlayerPrefs.SetInt(AdDayKey(placement), AdUsedToday(placement) + 1); PlayerPrefs.Save(); }
                done?.Invoke(ok);
            });
        }

        /// <summary>Ödüllü geçiş reklamı: ödül hak edilirse günlük sayaç artar, true döner.</summary>
        private void TapeRewardedInterstitial(string placement, Action<bool> done)
        {
            Ads.ShowRewardedInterstitial(placement, (o, token) =>
            {
                bool ok = o == AdOutcome.Rewarded;
                if (o != AdOutcome.Failed) { PlayerPrefs.SetInt(AdDayKey(placement), AdUsedToday(placement) + 1); PlayerPrefs.Save(); }
                done?.Invoke(ok);
            });
        }

        /// <summary>Bu kazanmada ödüllü geçiş reklamı sırası: geçiş reklamının bir sonraki bölümü (7, 10, 13 …).</summary>
        public static bool TapeRiAfter(int level) => level > TapeAdFirst && (level - TapeAdFirst) % TapeAdEvery == 1;

        private void TapeGrantGold(int gold, string why)
        {
            if (gold <= 0) return;
            Meta.ingots += gold;
            _save.Save();
            GameAnalytics.Log("gold_gain", ("source", why), ("amount", gold), ("ingots_left", Meta.ingots));
            _menu?.ShowToast(Loc.AutoF("+{0} SB Gold", gold.ToString()), 1.6f);
        }

        /// <summary>StartTape içinden: ödüllü reklam kancaları.</summary>
        private void WireTapeAds(TapeStage tape)
        {
            tape.Rewarded = TapeRewarded;
            tape.RewardedInterstitial = TapeRewardedInterstitial;
            tape.AdAllowed = AdAllowedToday;
            tape.GrantGold = TapeGrantGold;
        }

        /// <summary>Akvaryum ödülünü ikiye katlama kancaları (ShowAquarium içinden).</summary>
        private void WireAquariumAds()
        {
            SatinAquarium.AdDoubleAllowed = () => AdAllowedToday(AdAquaDouble);
            SatinAquarium.AdDouble = (gold, done) => TapeRewarded(AdAquaDouble, ok =>
            {
                if (ok) TapeGrantGold(gold, AdAquaDouble);
                else _menu?.ShowToast(Loc.Auto("Reklam şu an hazır değil. Biraz sonra dene."), 1.6f);
                done?.Invoke(ok);
            });
        }
    }
}
