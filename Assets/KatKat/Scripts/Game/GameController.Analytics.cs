using KatKat.Meta;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Oyun olaylarının bağlandığı yerler (<see cref="GameAnalytics"/>; kullanıcı, 2026-11-09) ve uygulama içi puan
    /// isteği (kullanıcı, 2026-11-09: "kurallar çerçevesinde uygulama puanı da isteyelim").
    /// </summary>
    public sealed partial class GameController
    {
        private int AnalyticsLevelNumber => _sessionKind == SessionKind.Normal ? _levelIndex + 1 : 0;

        private static string KindName(SessionKind k) => k.ToString().ToLowerInvariant();

        private void AnalyticsLevelStart()
        {
            var o = _outcome;
            if (o == null) return;
            GameAnalytics.Log("level_start",
                ("level_number", AnalyticsLevelNumber), ("level_id", o.LevelId), ("kind", KindName(o.Kind)),
                ("attempt", o.AttemptNumber), ("first_attempt", o.FirstAttempt ? 1 : 0));
        }

        private void AnalyticsLevelEnd(bool success)
        {
            var o = _outcome;
            if (o == null) return;
            int stars = success && _session != null ? EarnedStars : 0;
            GameAnalytics.Log("level_end",
                ("level_number", AnalyticsLevelNumber), ("level_id", o.LevelId), ("kind", KindName(o.Kind)),
                ("attempt", o.AttemptNumber), ("first_attempt", o.FirstAttempt ? 1 : 0), ("success", success ? 1 : 0),
                ("moves_used", o.MovesUsed), ("move_limit", o.MoveLimit), ("stars", stars), ("assists", (int)o.Assists));
            AnalyticsLevelResult(success, stars); // 2026-12-02 level_complete / level_fail
            if (success && o.Kind == SessionKind.Normal)
                GameAnalytics.Property("highest_level", (_save.Data.highestUnlocked + 1).ToString());
        }

        // ---- Üyelik işareti (kullanıcı 2026-12-01: panelde "üye olanlar / üye olmayanlar") ------------------------------

        /// <summary>Cihazda Firebase Auth uid'i (Online kurulumu atar; yoksa null).</summary>
        public static System.Func<string> FirebaseUid;
        private string _reportedAccount;
        private IAnalyticsSink _reportedSink;

        /// <summary>Hesap türü: playgames, gamecenter, anon (AppGallery), test; giriş yoksa none.</summary>
        internal static string AccountKind(IAccountService a)
        {
            if (a == null || a.State != AccountState.SignedIn) return "none";
            switch (a.GetType().Name)
            {
                case "PlayGamesAccountService": return "playgames";
                case "GameCenterAccountService": return "gamecenter";
                case "RestAccountService": return "anon";
                default: return "test";
            }
        }

        /// <summary>
        /// Hesap durumu ya da analitik hedefi değişince "account" ve "highest_level" kullanıcı özellikleri ile kullanıcı
        /// kimliği (üyede Firebase uid) yeniden bildirilir. Hedef açılışta geç bağlandığı için her karede ucuz denetim.
        /// </summary>
        private void AnalyticsAccountTick()
        {
            var sink = GameAnalytics.Sink;
            if (sink == null || _save == null) return;
            string kind = AccountKind(Account);
            string uid = null;
            if (kind != "none")
            {
                try { uid = FirebaseUid?.Invoke(); } catch (System.Exception) { uid = null; }
                if (uid == null && kind == "anon") uid = Account.PlayerId; // REST hesabında PlayerId = Firebase uid
            }
            string key = kind + "|" + uid;
            if (ReferenceEquals(sink, _reportedSink) && key == _reportedAccount) return;
            bool firstForSink = !ReferenceEquals(sink, _reportedSink);
            _reportedSink = sink;
            _reportedAccount = key;
            GameAnalytics.Property("account", kind);
            GameAnalytics.UserId(uid);
            if (firstForSink) GameAnalytics.Property("highest_level", (_save.Data.highestUnlocked + 1).ToString());
            if (firstForSink)
            {
                // 2026-12-20 analitik 2.0: ilk ön plan olayı ve kurulum özellikleri hedef bağlanınca.
                if (!Telemetry.Started) Telemetry.Foreground(_save.Data.highestUnlocked > 0);
                GameAnalytics.Property("drop_progress", _save.Data.highestUnlocked.ToString());
            }
        }

        // ---- Uygulama içi puan isteği ----------------------------------------------------------------------------

        /// <summary>Sistem puan penceresi istendiğinde (cihazda iOS StoreKit; testlerde sayılır).</summary>
        public static System.Action ReviewRequester;
        public static int ReviewRequestsForTest;
        /// <summary>Test: sabit saat (Unix sn).</summary>
        public static System.Func<long> ReviewClock;

        /// <summary>
        /// Normal bölüm kazanılınca (zafer kartından Devam'a basınca): kurallar <see cref="ReviewRules"/>. Apple yalnız
        /// sistem penceresine izin verir; yılda en çok 3 kez gösterir ve göstermemeye de karar verebilir.
        /// </summary>
        private void MaybeRequestReview()
        {
            if (_sessionKind != SessionKind.Normal || _outcome == null || !_outcome.Success) return;
            // Pencere gösterilemeyen derlemede (editör, AppGallery…) hak harcanmaz (2026-11-14: Android'de pencere yokken
            // sayaç artıyordu; 3 hakkın bir kısmı boşa gidiyordu).
            if (ReviewRequester == null && !StoreReviewSupported) return;
            long now = ReviewClock?.Invoke() ?? System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var m = _save.Data.meta;
            if (!ReviewRules.ShouldAsk(_save.Data.completed.Count, EarnedStars, _outcome.Assisted, m.reviewAsks, m.reviewLast, now)) return;
            m.reviewAsks++;
            m.reviewLast = now;
            _save.Save();
            GameAnalytics.Log("review_prompt", ("level_number", AnalyticsLevelNumber), ("ask", m.reviewAsks));
            ReviewRequestsForTest++;
            if (ReviewRequester != null) ReviewRequester();
            else RequestStoreReview();
        }

        /// <summary>
        /// Bant ana oyunu (2026-12-25, kullanıcı: "puan istemeyi aktif edelim"): ilk kez kazanılan bölümden sonra, o geçişte
        /// geçiş reklamı yoksa. Aynı <see cref="ReviewRules"/>: 20. bant bölümünden itibaren (kullanıcı 2026-12-25), 120 gün arayla, en çok 3 kez.
        /// Bant oyununda yıldız/yardım yok; her ilk kazanım "mutlu an" sayılır.
        /// </summary>
        private void MaybeRequestTapeReview()
        {
            if (ReviewRequester == null && !StoreReviewSupported) return;
            long now = ReviewClock?.Invoke() ?? System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var m = _save.Data.meta;
            int won = 0;
            foreach (var key in m.trialDone)
                if (key != null && key.StartsWith("tape_") && key.EndsWith("#v1")) won++;
            if (!ReviewRules.ShouldAsk(won, 3, false, m.reviewAsks, m.reviewLast, now)) return;
            m.reviewAsks++;
            m.reviewLast = now;
            _save.Save();
            GameAnalytics.Log("review_prompt", ("level_number", won), ("ask", m.reviewAsks));
            ReviewRequestsForTest++;
            if (ReviewRequester != null) ReviewRequester();
            else RequestStoreReview();
        }

        /// <summary>Sistem puan penceresi bu derlemede var mı: iOS (SKStoreReviewController) ve Google Play (In-App Review).</summary>
        private static bool StoreReviewSupported =>
#if UNITY_IOS && !UNITY_EDITOR
            true;
#else
            PlayReview.Supported;
#endif

        private static void RequestStoreReview()
        {
#if UNITY_IOS && !UNITY_EDITOR
            UnityEngine.iOS.Device.RequestStoreReview();
#else
            // Android (kullanıcı 2026-11-14: "android için de ekle"): Google Play uygulama içi puan penceresi.
            PlayReview.Request();
#endif
        }
    }
}
