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
    /// kazanmada iki kat daha SB Gold (günde 10), akvaryum ödülünü ikiye katlama (günde 10), kalp (+1, var olan). Günlük sayaç cihazda.
    /// Geçiş reklamı: ilk kez kazanılan 11. bölüm, sonra 5 bölümde bir, iki gösterim arası ≥180 sn (2026-12-31), ödüllüden sonra 240 sn yok.
    /// </summary>
    public sealed partial class GameController
    {
        public const string AdTapeMoves = "tape_moves", AdTapeTool = "tape_tool", AdTapeWinGold = "tape_win_gold", AdAquaDouble = "aqua_double";
        /// <summary>Ödüllü geçiş reklamı (2026-12-28 kullanıcı: "ödüllü geçiş reklamını ekle"): kazanma penceresinde 5 sn geri sayım,
        /// "Geç" ile vazgeçilir. 2026-12-31'den beri kapalı (TapeAutoRewarded).</summary>
        public const string AdTapeWinRi = "tape_win_ri";
        /// <summary>İlk kazanma temel ödülü; reklam iki katını ekler (toplam 3×). 2026-12-31 kullanıcı ("sb gold çok fazla veriyoruz … ölçülü yapalım"):
        /// ilk 10 bölümde 5 (ilk yapılar gecikmesin), sonra 2. Yapı bedelleri toplamı 1.055; hiç sandık/akvaryum almayan oyuncu da hepsini
        /// zamanında kurar (AdsTests.Gold_BuildsNeverWait).</summary>
        public const int TapeWinGoldFirst = 5, TapeWinGold = 2;
        public static int TapeGoldFor(int level) => KatKat.UI.TapeStage.IsBoss(level) ? TapeBossGold : level < TapeAdFirst ? TapeWinGoldFirst : TapeWinGold;
        /// <summary>Patron bölümü (her 25.) ilk kazanma ödülü (2026-12-31: 20 → 10; reklam +20, toplam 30).</summary>
        public const int TapeBossGold = 10;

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

        /// <summary>2026-12-31 kullanıcı ("çok reklam gelmesinden sıkıldım"): kendiliğinden başlayan ödüllü geçiş reklamı kapalı; 3× altın
        /// yalnız oyuncu düğmeye basarsa. Açılırsa geçiş reklamının bir sonraki bölümünde (12, 17, 22 …) gelir.</summary>
        public static bool TapeAutoRewarded = false;
        public static bool TapeRiAfter(int level) => TapeAutoRewarded && level > TapeAdFirst && (level - TapeAdFirst) % TapeAdEvery == 1;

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
