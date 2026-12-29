#if KATKAT_ADMOB && (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
using System;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using KatKat.Meta;
using UnityEngine;

namespace KatKat.Game.Ads
{
    /// <summary>
    /// Gerçek reklam ağı: Google AdMob (kullanıcı, 2026-11-09: "reklamsız çıkmayalım"; ağ kararı docs/v12/PLAN.md:
    /// AdMob arabulucu). Açılışta önce UMP rıza akışı (AB/İngiltere'de rıza formu, iOS'ta ATT açıklaması AdMob
    /// konsolundaki IDFA mesajıyla), rıza alınabiliyorsa SDK başlatılır; ödüllü ve geçiş reklamı önceden yüklenir.
    /// Reklam yoksa ödüllü <see cref="AdOutcome.Failed"/> (oyun "reklam bulunamadı" bildirimini gösterir), geçiş atlanır.
    /// Kimlikler <see cref="AdUnits"/>. YALNIZ KATKAT_ADMOB tanımlıyken cihazda derlenir. CİHAZDA DENENMEDİ.
    /// </summary>
    public sealed class AdMobNetwork : IAdNetwork, IRewardedInterstitialAds
    {
        private RewardedAd _rewarded;
        private InterstitialAd _interstitial;
        private RewardedInterstitialAd _rewardedInter;
        private bool _started, _loadingRewarded, _loadingInterstitial, _rewardDiag, _interDiag, _loadingRi, _riDiag;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var net = new AdMobNetwork();
            GameController.AdNetwork = net;
            net.RequestConsentThenStart();
        }

        private void RequestConsentThenStart()
        {
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            var req = new ConsentRequestParameters();
            ConsentInformation.Update(req, updateError =>
            {
                RefreshAdConsent();
                if (updateError != null)
                {
                    Debug.LogWarning("[KatKat] UMP güncellenemedi: " + updateError.Message);
                    Diag("consent_error", updateError.Message);
                    StartIfConsentNotRequired("update_error");
                    return;
                }
                ConsentForm.LoadAndShowConsentFormIfRequired(formError =>
                {
                    if (formError != null) { Debug.LogWarning("[KatKat] Rıza formu: " + formError.Message); Diag("consent_form_error", formError.Message); }
                    RefreshAdConsent();
                    Diag("consent", ConsentInformation.ConsentStatus + (ConsentInformation.CanRequestAds() ? " ok" : " no"));
                    if (ConsentInformation.CanRequestAds()) TrackingThenStart();
                    else StartIfConsentNotRequired("form");
                });
            });
            RefreshAdConsent(); // önceki oturumda verilen seçim
            // Önceki oturumdan rıza varsa formu beklemeden başla.
            if (ConsentInformation.CanRequestAds()) TrackingThenStart();
            // 2026-12-25 (kullanıcı: "apple da reklam çıkmıyor"; AdMob iOS 7 günde 0 istek): rıza akışı hiç dönmez ya da
            // hata verirse SDK hiç başlamıyordu. Rıza zorunlu değilse (AB dışı) 10 sn sonra yine başlatılır.
            Delay.Run(10f, () => StartIfConsentNotRequired("timeout"));
        }

        /// <summary>Oyuncunun UMP seçimini (ve iOS'ta ATT iznini) reklam ölçümü iznine çevirir (bkz. <see cref="AdConsent"/>).</summary>
        private static void RefreshAdConsent()
        {
            try
            {
                AdConsent.Form form;
                switch (ConsentInformation.ConsentStatus)
                {
                    case ConsentStatus.NotRequired: form = AdConsent.Form.NotRequired; break;
                    case ConsentStatus.Required: form = AdConsent.Form.Required; break;
                    case ConsentStatus.Obtained: form = AdConsent.Form.Obtained; break;
                    default: form = AdConsent.Form.Unknown; break;
                }
                string purposes = null, vendors = null;
                if (form == AdConsent.Form.Obtained)
                {
                    purposes = ApplicationPreferences.GetString("IABTCF_PurposeConsents");
                    vendors = ApplicationPreferences.GetString("IABTCF_VendorConsents");
                }
#if UNITY_IOS
                AdConsent.Set(AdConsent.Decide(form, purposes, vendors, _att == 3));
#else
                AdConsent.Set(AdConsent.Decide(form, purposes, vendors));
#endif
            }
            catch (Exception e)
            {
                AdConsent.Set(default);
                Debug.LogWarning("[KatKat] Reklam ölçümü izni okunamadı: " + e.Message);
            }
        }

        private void StartIfConsentNotRequired(string why)
        {
            if (_started || _trackingAsked) return;
            if (ConsentInformation.ConsentStatus == ConsentStatus.Required) { Diag("consent_required", why); return; }
            Diag("consent_fallback", why);
            TrackingThenStart();
        }

        /// <summary>Teşhis: Firebase'de "ad_sdk" olayı (adım + ayrıntı). iOS'ta reklam isteği gelmemesinin nedeni buradan görülür.</summary>
        private static void Diag(string step, string detail = null)
        {
            string d = detail ?? "";
            if (d.Length > 90) d = d.Substring(0, 90);
            GameAnalytics.Log("ad_sdk", ("step", step), ("detail", d),
#if UNITY_IOS
                ("os", "ios"));
#else
                ("os", "android"));
#endif
        }

        private void Start()
        {
            if (_started) return;
            _started = true;
            Diag("init_start");
            MobileAds.Initialize(_ => { Diag("init_done"); LoadRewarded(); LoadInterstitial(); LoadRewardedInterstitial(); });
        }

        // ---- App Tracking Transparency (iOS; 2026-11-09) ----------------------------------------------------------
        // Info.plist'te NSUserTrackingUsageDescription var (AdMob eklentisi ekler); Apple bu durumda izin penceresinin
        // gösterilmesini ister (App Store Connect gizlilik sayfası uyarısı). Pencere reklam SDK'sı başlamadan önce
        // istenir; cevap ne olursa olsun reklamlar başlar (reddedilirse kişiselleştirilmemiş reklam).
        private static AdMobNetwork _trackingOwner;
#if UNITY_IOS
        private static int _att;
#endif
        private bool _trackingAsked;
        private int _trackingTries;

        private void TrackingThenStart()
        {
#if UNITY_IOS
            if (_started || _trackingAsked) return;
            _trackingAsked = true;
            _trackingOwner = this;
            KatKat_RequestTracking(OnTracking);
            // ATT geri çağrısı gelmezse reklam yine başlar (rıza yanıtı yalnız kişiselleştirmeyi etkiler).
            Delay.Run(12f, () => { if (!_started) { Diag("att_timeout"); Start(); } });
#else
            Start();
#endif
        }

#if UNITY_IOS
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern void KatKat_RequestTracking(TrackingCallback cb);

        private delegate void TrackingCallback(int status);

        [AOT.MonoPInvokeCallback(typeof(TrackingCallback))]
        private static void OnTracking(int status)
        {
            var net = _trackingOwner;
            if (net == null) return;
            // 0 = belirlenmedi: uygulama henüz etkin değilken istenirse sistem pencere göstermeden döner; bir kez daha dene.
            if (status == 0 && net._trackingTries++ < 1)
            {
                Delay.Run(1.0f, () => KatKat_RequestTracking(OnTracking));
                return;
            }
            Debug.Log("[KatKat] ATT durumu: " + status);
            Diag("att", status.ToString());
            _att = status;
            RefreshAdConsent();
            net.Start();
        }
#endif

        /// <summary>Kısa gecikme (MonoBehaviour gerektirmeyen yardımcı). <paramref name="until"/> verilirse koşul
        /// sağlanınca süre dolmadan çalışır.</summary>
        private sealed class Delay : MonoBehaviour
        {
            public static void Run(float seconds, Action act, Func<bool> until = null)
            {
                var go = new GameObject("KatKatDelay");
                DontDestroyOnLoad(go);
                go.AddComponent<Delay>().StartCoroutine(Wait(go, seconds, act, until));
            }

            private static System.Collections.IEnumerator Wait(GameObject go, float s, Action act, Func<bool> until)
            {
                float end = Time.realtimeSinceStartup + s;
                while (Time.realtimeSinceStartup < end && (until == null || !until())) yield return null;
                act?.Invoke();
                Destroy(go);
            }
        }

        /// <summary>Ayarlar → "Gizlilik seçenekleri" (AB'de zorunlu düğme). Gerekmiyorsa false.</summary>
        public static bool PrivacyOptionsRequired =>
            ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;

        public static void ShowPrivacyOptions() => ConsentForm.ShowPrivacyOptionsForm(_ => RefreshAdConsent());

        private void LoadRewarded()
        {
            if (!_started || _loadingRewarded || (_rewarded != null && _rewarded.CanShowAd())) return;
            _loadingRewarded = true;
            RewardedAd.Load(AdUnits.Rewarded, new AdRequest(), (ad, error) =>
            {
                _loadingRewarded = false;
                if (error != null || ad == null) { Debug.LogWarning("[KatKat] Ödüllü reklam yüklenemedi: " + error?.GetMessage()); if (!_rewardDiag) { _rewardDiag = true; Diag("rewarded_fail", error?.GetCode() + " " + error?.GetMessage()); } return; }
                _rewarded = ad;
            });
        }

        private void LoadInterstitial()
        {
            if (!_started || _loadingInterstitial || (_interstitial != null && _interstitial.CanShowAd())) return;
            _loadingInterstitial = true;
            InterstitialAd.Load(AdUnits.Interstitial, new AdRequest(), (ad, error) =>
            {
                _loadingInterstitial = false;
                if (error != null || ad == null) { Debug.LogWarning("[KatKat] Geçiş reklamı yüklenemedi: " + error?.GetMessage()); if (!_interDiag) { _interDiag = true; Diag("interstitial_fail", error?.GetCode() + " " + error?.GetMessage()); } return; }
                _interstitial = ad;
            });
        }

        private void LoadRewardedInterstitial()
        {
            if (!_started || _loadingRi || string.IsNullOrEmpty(AdUnits.RewardedInterstitial) || (_rewardedInter != null && _rewardedInter.CanShowAd())) return;
            _loadingRi = true;
            RewardedInterstitialAd.Load(AdUnits.RewardedInterstitial, new AdRequest(), (ad, error) =>
            {
                _loadingRi = false;
                if (error != null || ad == null) { Debug.LogWarning("[KatKat] Ödüllü geçiş reklamı yüklenemedi: " + error?.GetMessage()); if (!_riDiag) { _riDiag = true; Diag("rewarded_inter_fail", error?.GetCode() + " " + error?.GetMessage()); } return; }
                _rewardedInter = ad;
            });
        }

        /// <summary>Ödüllü geçiş reklamı (2026-12-28). Ödül geri çağrısı ödüllüdeki gibi kapanıştan sonra gelebilir: en çok 2 sn beklenir.</summary>
        public void ShowRewardedInterstitial(string placement, Action<AdOutcome, string> done)
        {
            var ad = _rewardedInter;
            if (ad == null || !ad.CanShowAd()) { LoadRewardedInterstitial(); done?.Invoke(AdOutcome.Failed, null); return; }
            _rewardedInter = null;
            bool finished = false;
            int earned = 0;
            string token = placement + "-" + Guid.NewGuid().ToString("N");
            void Finish(AdOutcome o)
            {
                if (finished) return;
                finished = true;
                ad.Destroy();
                LoadRewardedInterstitial();
                done?.Invoke(o, token);
            }
            ad.OnAdFullScreenContentClosed += () => Delay.Run(2f,
                () => Finish(System.Threading.Volatile.Read(ref earned) == 1 ? AdOutcome.Rewarded : AdOutcome.Cancelled),
                () => System.Threading.Volatile.Read(ref earned) == 1);
            ad.OnAdFullScreenContentFailed += _ => Finish(AdOutcome.Failed);
            ad.Show(_ => System.Threading.Volatile.Write(ref earned, 1));
        }

        public void Show(string placement, Action<AdOutcome, string> done)
        {
            var ad = _rewarded;
            if (ad == null || !ad.CanShowAd()) { LoadRewarded(); done?.Invoke(AdOutcome.Failed, null); return; }
            _rewarded = null;
            bool finished = false;
            int earned = 0; // ödül geri çağrısı ana iş parçacığı dışında gelebilir: yalnız bayrak yazar
            const float RewardGrace = 2f;
            string token = placement + "-" + Guid.NewGuid().ToString("N");
            void Finish(AdOutcome o)
            {
                if (finished) return;
                finished = true;
                ad.Destroy();
                LoadRewarded();
                done?.Invoke(o, token);
            }
            // 2026-11-30 (kullanıcı, gerçek sürüm Android: "reklamı izledim fakat can vermedi", günlük bulmacaya da
            // girmedi): Android'de (Unity Ads arabulucu) ödül geri çağrısı kapanma olayından SONRA gelebiliyor;
            // kapanınca hemen karar verilirse ödül "iptal" sayılıyordu. Kapanınca ödül en çok 2 sn beklenir.
            ad.OnAdFullScreenContentClosed += () =>
            {
                Debug.Log("[KatKat] Ödüllü reklam kapandı (" + placement + "), ödül " + (System.Threading.Volatile.Read(ref earned) == 1 ? "geldi" : "bekleniyor"));
                Delay.Run(RewardGrace, () =>
                {
                    bool got = System.Threading.Volatile.Read(ref earned) == 1;
                    Debug.Log("[KatKat] Ödüllü reklam sonucu (" + placement + "): " + (got ? "ödül" : "iptal"));
                    Finish(got ? AdOutcome.Rewarded : AdOutcome.Cancelled);
                }, () => System.Threading.Volatile.Read(ref earned) == 1);
            };
            ad.OnAdFullScreenContentFailed += _ => Finish(AdOutcome.Failed);
            ad.Show(_ => System.Threading.Volatile.Write(ref earned, 1));
        }

        public void ShowInterstitial(string placement, Action<bool> done)
        {
            var ad = _interstitial;
            if (ad == null || !ad.CanShowAd()) { LoadInterstitial(); done?.Invoke(false); return; }
            _interstitial = null;
            bool finished = false;
            void Finish(bool shown)
            {
                if (finished) return;
                finished = true;
                ad.Destroy();
                LoadInterstitial();
                done?.Invoke(shown);
            }
            ad.OnAdFullScreenContentClosed += () => Finish(true);
            ad.OnAdFullScreenContentFailed += _ => Finish(false);
            ad.Show();
        }
    }
}
#endif
