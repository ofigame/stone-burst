using System.Collections.Generic;
using KatKat.Meta;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-24 yapımcı: "500 bölümü oyunun ana bölümü yap … oyunda can sistemini aktif et. 5 can değil 3 can olacak. ilk reklam
    /// 8. bölümde gelecek 5 bölümde bir reklam çıkacak". Ana sayfa bant haritasıdır (menünün harita sayfası üst kabukla birlikte,
    /// altında Saten Denizler). Yeni oyuncu doğrudan Bant 1'e girer. Can: ilk <see cref="TapeHeartFree"/> bölüm öğretici (can
    /// harcamaz); sonrasında kayıp ya da hamle yapılmış bölümü bırakmak 1 can götürür; can yoksa bölüm açılmaz, kalp kartı gelir.
    /// Geçiş reklamı ilk kez kazanılan 11., 16., 21. … bölümden sonra, süre korumalarıyla (2026-12-31; Reklamsız oyna alınmışsa yok).
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Bant oyunu ana oyun (false: eski blok indirme haritası).</summary>
        public static bool TapeIsMain = true;

        /// <summary>Can harcamayan öğretici bölümler.</summary>
        public const int TapeHeartFree = 10; // 2027-01-01: 5 → 10 (reklamla birlikte 11. bölümde başlar)

        // 2026-12-31 (kullanıcı: "reklamlar 11. bölümde gelsin … reklam aralığını genişletelim … amacımız oyuncuyu kaçırmamak"):
        // 6/3 → 11/5; süre koruması InterstitialPolicy.TimeOk (ad_config.json).
        public const int TapeAdFirst = 11, TapeAdEvery = 5;

        private bool _tapeBuilding, _tapeAdDue;
        private SatinAquarium _aquarium;

        public static bool TapeAdAfter(int level) => level >= TapeAdFirst && (level - TapeAdFirst) % TapeAdEvery == 0;

        private static bool TapeUsesHeart(int level) => level > TapeHeartFree;

        /// <summary>ShowLevels sonunda: bant ana oyunsa harita sayfasının üstüne bant haritası kurulur.</summary>
        private void TapeHomeAfterLevels()
        {
            if (!TapeIsMain || _tapeBuilding || _menu == null) return;
            _menu.SatinSettings = true; // Saten pencereler (ayarlar, dil, hesap, ad, sıralama)
            _tapeBuilding = true;
            try { _tapeFromMap = true; ShowTapeMapAt(TapeCurrent()); }
            finally { _tapeBuilding = false; }
        }

        /// <summary>Yeni oyuncu: hiç bant bölümü geçilmediyse doğrudan Bant 1.</summary>
        private bool TapeFtueStart()
        {
            for (int k = 1; k <= TapeLevelCount; k++) if (_save.Data.meta.trialDone.Contains(TapeId(k) + "#v1")) return false;
            GameAnalytics.Log("ftue_direct_level", ("level_number", 1));
            _tapeFromMap = true;
            TapePlay(1);
            return true;
        }

        /// <summary>Haritadan ya da OYNA'dan bölüm açma: can kapısı.</summary>
        private void TapePlay(int k)
        {
            if (!OfflineGate(tape: true)) return; // internetsiz en çok OfflineLevelLimit bölüm
            if (TapeUsesHeart(k) && HeartCount <= 0)
            {
                GameAnalytics.Log("hearts_empty", ("level_number", k));
                ShowHeartsCard(() => TapePlay(k));
                AskNotifyOnce();
                return;
            }
            // Kurtarma Merkezi: sırası gelen geçiş reklamı ve puan isteği yeni bölüm başlarken (kutlamanın ortasında değil).
            TapeAfterWin(() =>
            {
                TapeMapKill();
                AquariumKill();
                _tapeFromMap = true;
                StartV1(TapeSlot + k - 1);
            });
        }

        /// <summary>StartTape içinden: can ve reklam kancaları.</summary>
        private void WireTapeMain(TapeStage tape)
        {
            tape.Lost = k => { TapeLossAdd(k); TapeLogEnd(k, false, false); TapeHeartSpend(k); };
            tape.Losses = TapeLosses;
            tape.Helped = (k, kind) => GameAnalytics.Log("loss_help", ("level_number", k), ("kind", kind), ("losses", TapeLosses(k)));
            tape.ComboMade = (k, n) => GameAnalytics.Log("combo", ("level_number", k), ("size", n));
            tape.SpecialUsed = (k, cross) => GameAnalytics.Log("special_used", ("level_number", k), ("kind", cross ? "cross" : "electric"));
            WireTapeAds(tape);
            // SB Gold ile araç satın alma (ChatGPT E01/E05, 2026-12-25).
            tape.GoldNow = () => Meta.ingots;
            tape.SpendGold = (cost, what) =>
            {
                if (cost <= 0 || Meta.ingots < cost) return false;
                Meta.ingots -= cost;
                _save.Save();
                GameAnalytics.Log("tool_buy", ("item", what), ("cost", cost), ("ingots_left", Meta.ingots));
                TopUpTestGold();
                return true;
            };
            tape.Abandon = k => TapeHeartSpend(k);
            tape.Gate = (k, go) => TapeAfterWin(() =>
            {
                if (TapeUsesHeart(k) && HeartCount <= 0)
                {
                    GameAnalytics.Log("hearts_empty", ("level_number", k));
                    TapeKill();
                    ShowLevels();
                    ShowHeartsCard(() => TapePlay(k));
                    AskNotifyOnce();
                    return;
                }
                go();
            });
        }

        /// <summary>
        /// 2026-12-25: bant ana oyunu level_start/level_end göndermiyordu; Google Ads "level5_win" dönüşümü (GA4: level_end +
        /// level_number=5 + success=1) bu yüzden hiç oluşmuyordu. Eski bloklu oyunla aynı ad ve parametreler; kind = "tape".
        /// </summary>
        private void TapeLogStart(int k)
        {
            GameAnalytics.Log("level_start", ("level_number", k), ("level_id", TapeId(k)), ("kind", "tape"), ("losses", TapeLosses(k)),
                ("first_attempt", _save.Data.meta.trialDone.Contains(TapeId(k) + "#v1") ? 0 : 1));
        }

        private void TapeLogEnd(int k, bool success, bool firstWin)
        {
            GameAnalytics.Log("level_end", ("level_number", k), ("level_id", TapeId(k)), ("kind", "tape"),
                ("success", success ? 1 : 0), ("first_win", firstWin ? 1 : 0), ("losses", Meta.tapeLossLevel == k ? Meta.tapeLossCount : 0));
            if (success && firstWin) GameAnalytics.Property("highest_level", k.ToString());
        }

        /// <summary>Henüz geçilmemiş bölümdeki kayıp sayısı (yalnız son kaybedilen bölüm tutulur; kazanınca sıfırlanır).</summary>
        private int TapeLosses(int k) => Meta.tapeLossLevel == k && !Meta.trialDone.Contains(TapeId(k) + "#v1") ? Meta.tapeLossCount : 0;

        private void TapeLossAdd(int k)
        {
            if (Meta.trialDone.Contains(TapeId(k) + "#v1")) return;
            Meta.tapeLossCount = TapeLosses(k) + 1;
            Meta.tapeLossLevel = k;
            _save.Save();
        }

        private void TapeHeartSpend(int k)
        {
            if (!TapeUsesHeart(k)) return;
            Hearts.Spend(_save.Data.meta, HeartNow);
            _save.Save();
        }

        /// <summary>İlk kez kazanılan bölüm reklam sırasındaysa sonraki geçişte geçiş reklamı.</summary>
        private void TapeMarkWin(int k, bool firstTime)
        {
            OfflineOnWin();
            // Geçiş reklamı: sırası gelmişse ya da internetsiz oynanmış bölümler varsa dönüşte bir kez.
            _tapeAdDue = ((firstTime && TapeAdAfter(k) && !_save.Data.meta.noAds) || (k >= TapeAdFirst && OfflineAdDueNow))
                && (_interstitial == null || _interstitial.TimeOk(Time.realtimeSinceStartup));
            // 2026-12-28 Okyanus kutlaması: ilk kazanmada temel SB Gold (kayda önce yazılır, pencere kesin toplamı gösterir);
            // reklam ödülü 3'e katlar (temelin iki katı eklenir), ilk 10 bölümde teklif yok.
            int baseGold = firstTime ? TapeGoldFor(k) : 0;
            if (baseGold > 0)
            {
                Meta.ingots += baseGold;
                _save.Save();
                GameAnalytics.Log("gold_gain", ("source", "tape_win"), ("amount", baseGold), ("ingots_left", Meta.ingots));
            }
            if (_tape != null) _tape.WinGoldBase = baseGold;
            if (_tape != null) _tape.WinGoldOffer = firstTime && k >= TapeAdFirst && AdAllowedToday(AdTapeWinGold) ? baseGold * 2 : 0;
            // Ödüllü geçiş reklamı: geçiş reklamı yokken, sırası gelmişse, süre korumaları uygunsa (reklamsız pakette yok).
            if (_tape != null) _tape.WinAutoAd = _tape.WinGoldOffer > 0 && !_tapeAdDue && TapeRiAfter(k) && !_save.Data.meta.noAds
                && AdAllowedToday(AdTapeWinRi) && (_interstitial == null || _interstitial.TimeOk(Time.realtimeSinceStartup));
            _tapeReviewDue = firstTime;
        }

        /// <summary>İlk kez kazanılan bölümden sonraki geçişte puan isteği adayı (reklam gösterilen geçişte sorulmaz).</summary>
        private bool _tapeReviewDue;

        private void TapeAfterWin(System.Action next)
        {
            bool review = _tapeReviewDue;
            _tapeReviewDue = false;
            if (!_tapeAdDue)
            {
                if (review) MaybeRequestTapeReview();
                next();
                return;
            }
            _tapeAdDue = false;
            GameAnalytics.Log("tape_interstitial");
            Ads.ShowInterstitial(AdPlacements.LevelComplete, shown =>
            {
                if (shown && _interstitial != null) _interstitial.Shown(Time.realtimeSinceStartup);
                if (shown) ClearOfflineAdDue();
                next();
            });
        }

        // ---- Akvaryum ---------------------------------------------------------------------------------------------------------------
        private Dictionary<string, int> TapeRescuedByKind()
        {
            var d = new Dictionary<string, int>();
            for (int k = 1; k <= TapeLevelCount; k++)
            {
                if (!_save.Data.meta.trialDone.Contains(TapeId(k) + "#v1")) continue;
                var lv = TapeStage.Levels[k - 1];
                for (int a = 0; a < lv.Animals.Count; a++)
                {
                    string kind = a < lv.Kinds.Count ? lv.Kinds[a] : "penguin";
                    d.TryGetValue(kind, out int n);
                    d[kind] = n + 1;
                }
            }
            return d;
        }

        private void ShowAquarium() => ShowAquarium(TapeRescuedByKind());

        private void ShowAquarium(IDictionary<string, int> counts) => ShowAquarium(counts, TapeStoneRescued());

        private void ShowAquarium(IDictionary<string, int> counts, bool stone)
        {
            AquariumKill();
            var page = _menu != null ? _menu.TapeOverlayHost() : null;
            var parent = page ? page : (RectTransform)_hud.transform; // kendi tam ekranı: üst kabuğun da üstünde
            SatinAquarium.GoldText = _save.Data.meta.ingots.ToString();
            SatinAquarium.HeartsNow = HeartCount;
            SatinAquarium.RewardPending = k => AquaPending(counts, k) * AquaGold;
            SatinAquarium.ClaimReward = k => AquaClaim(counts, k);
            WireAquariumAds();
            _aquarium = SatinAquarium.Create(parent, counts, stone);
            _aquarium.Close = AquariumKill;
            Telemetry.SetMode("tape", "aquarium");
        }

        public void ShowAquariumForTest(IDictionary<string, int> counts) => ShowAquarium(counts, true);
        public SatinAquarium AquariumForTest => _aquarium;

        /// <summary>Akvaryum kristali: taşlı bir bölüm tamamlandı mı.</summary>
        private bool TapeStoneRescued()
        {
            for (int k = 1; k <= TapeLevelCount; k++)
            {
                if (!_save.Data.meta.trialDone.Contains(TapeId(k) + "#v1")) continue;
                var st = TapeStage.Levels[k - 1].Stones;
                if (st != null && st.Count > 0) return true;
            }
            return false;
        }

        /// <summary>Akvaryum ödülü: bir türden her <see cref="AquaStep"/> kurtarmada <see cref="AquaGold"/> SB Gold (canlının üstünde, dokununca).</summary>
        private const int AquaStep = 10, AquaGold = 2; // 2026-12-31: 5 → 2

        private int AquaClaimed(string kind)
        {
            foreach (var e in _save.Data.meta.aquaClaims)
                if (e.StartsWith(kind + ":") && int.TryParse(e.Substring(kind.Length + 1), out int n)) return n;
            return 0;
        }

        private int AquaPending(IDictionary<string, int> counts, string kind)
        {
            int n = counts != null && counts.TryGetValue(kind, out int c) ? c : 0;
            return Mathf.Max(0, n / AquaStep - AquaClaimed(kind));
        }

        private int AquaClaim(IDictionary<string, int> counts, string kind)
        {
            int p = AquaPending(counts, kind);
            if (p <= 0) return 0;
            if (!RequireOnline()) return 0; // ödüller yalnız çevrimiçi
            var m = _save.Data.meta;
            int had = AquaClaimed(kind);
            m.aquaClaims.RemoveAll(e => e.StartsWith(kind + ":"));
            m.aquaClaims.Add(kind + ":" + (had + p));
            int gold = p * AquaGold;
            m.ingots += gold;
            _save.Save();
            _menu?.ShowToast(Loc.AutoF("+{0} SB Gold", gold.ToString()), 1.6f);
            return gold;
        }

        /// <summary>Akvaryumda alınmayı bekleyen toplam SB Gold (ana sayfa rozeti).</summary>
        private int AquaGoldWaiting()
        {
            var counts = TapeRescuedByKind();
            int g = 0;
            foreach (var k in SatinAquarium.Kinds) g += AquaPending(counts, k) * AquaGold;
            return g;
        }

        private void AquariumKill()
        {
            if (_aquarium && _tapeMap) _tapeMap.SetAquaGold(AquaGoldWaiting());
            if (_aquarium) { _aquarium.gameObject.SetActive(false); if (Application.isPlaying) Destroy(_aquarium.gameObject); else DestroyImmediate(_aquarium.gameObject); }
            _aquarium = null;
        }

        /// <summary>Yakalama: ana sayfa açılır pencereleri (kalp, kalp kapısı, ayarlar, bölgeler, paket).</summary>
        public void TapePopupForTest(string which)
        {
            var m = _save.Data.meta;
            switch (which)
            {
                case "izin": ShowTapeNotifyAsk(null, null); break;
                case "kalp": ShowHeartsCard(null); break;
                case "kalp_yok": m.heartsMissing = Hearts.Max; m.heartsStamp = HeartNow; ShowLevels(); _tapeMap?.Tick(0.4f); ShowHeartsCard(null); break;
                case "kalp_kapi": m.heartsMissing = Hearts.Max; m.heartsStamp = HeartNow; ShowLevels(); _tapeMap?.Tick(0.4f); TapePlay(TapeHeartFree + 3); break;
                case "ayarlar": ShowSettings(); break;
                case "bolgeler": ShowTapeRegions(); break;
                case "paket": ShowTapeLevels(0); break;
                case "magaza": ShowShop(); break;
                case "siralama": DevLeaderboardSample = true; CountryOverride = "TR"; _menu.NeedsSignIn = () => false; ShowRanking(); break;
                case "dil": ShowSettings(); _menu.LanguagePickerForTest(); break;
                case "hesap_sil": ShowSettings(); _menu.ShowDeleteAccountConfirm(); break;
                case "ad": _menu.ShowNameEditor("Oyuncu", true, _ => { }, () => { }); break;
            }
            // Yakalama oynatma dışında: Saten panellerinin açılış animasyonu elle tamamlanır.
            foreach (var sp in GetComponentsInChildren<SatinPanel>(true)) sp.Tick(0.5f);
            if (_menu) foreach (var sp in _menu.GetComponentsInChildren<SatinPanel>(true)) sp.Tick(0.5f);
        }
    }
}
