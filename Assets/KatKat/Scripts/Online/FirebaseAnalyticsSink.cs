#if KATKAT_ONLINE && (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
using System.Collections.Generic;
using Firebase.Analytics;
using KatKat.Game.Ads;

namespace KatKat.Game.Online
{
    /// <summary>
    /// Firebase Analytics hedefi (kullanıcı, 2026-11-09). analytics_storage açık (olay sayımı);
    /// ad_storage, ad_user_data, ad_personalization oyuncunun onayına bağlı (2026-12-29, <see cref="AdConsent"/>). CİHAZDA DENENMEDİ.
    /// </summary>
    internal sealed class FirebaseAnalyticsSink : IAnalyticsSink
    {
        public FirebaseAnalyticsSink()
        {
            Apply(AdConsent.Current);
            AdConsent.Changed += Apply;
            FirebaseAnalytics.SetAnalyticsCollectionEnabled(true);
        }

        private static void Apply(AdConsent.State s) =>
            FirebaseAnalytics.SetConsent(new Dictionary<ConsentType, ConsentStatus>
            {
                { ConsentType.AnalyticsStorage, ConsentStatus.Granted },
                { ConsentType.AdStorage, Of(s.Storage) },
                { ConsentType.AdUserData, Of(s.UserData) },
                { ConsentType.AdPersonalization, Of(s.Personalization) },
            });

        private static ConsentStatus Of(bool granted) => granted ? ConsentStatus.Granted : ConsentStatus.Denied;

        public void Event(string name, IReadOnlyList<KeyValuePair<string, object>> parameters)
        {
            var list = new List<Parameter>(parameters.Count);
            foreach (var kv in parameters)
            {
                switch (kv.Value)
                {
                    case int i: list.Add(new Parameter(kv.Key, i)); break;
                    case long l: list.Add(new Parameter(kv.Key, l)); break;
                    case double d: list.Add(new Parameter(kv.Key, d)); break;
                    case float f: list.Add(new Parameter(kv.Key, f)); break;
                    case bool b: list.Add(new Parameter(kv.Key, b ? 1L : 0L)); break;
                    default: list.Add(new Parameter(kv.Key, kv.Value?.ToString() ?? "")); break;
                }
            }
            FirebaseAnalytics.LogEvent(name, list.ToArray());
        }

        public void UserProperty(string name, string value) => FirebaseAnalytics.SetUserProperty(name, value);

        public void UserId(string id) => FirebaseAnalytics.SetUserId(id);
    }
}
#endif
