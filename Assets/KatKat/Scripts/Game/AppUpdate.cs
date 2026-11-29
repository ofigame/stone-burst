using System;
using System.Collections;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace KatKat.Game
{
    /// <summary>
    /// Açılışta mağazada yeni sürüm var mı (kullanıcı 2026-11-29: "oyunu güncel tutabilmek için açılışta güncelleme var ise
    /// yeni güncelleme var deyip mağazaya yönlendirsek"). Varsa haritada "Yeni güncelleme var" penceresi, "Güncelle" mağaza
    /// sayfasını açar.
    /// - Google Play: Play In-App Updates (com.google.android.play:app-update, Editor/PlayReviewDependencies.xml)
    ///   AppUpdateManager.getAppUpdateInfo → updateAvailability == UPDATE_AVAILABLE (2). Yalnız Play'den kurulmuş
    ///   uygulamada yanıt verir; yerel APK'da "yok" döner.
    /// - iOS: App Store arama API'si (itunes.apple.com/lookup?bundleId=…&amp;country=…) sürümü, bu sürümden büyükse.
    /// - AppGallery ve editör: denetim yok.
    /// Hata ya da zaman aşımında sessizce geçilir; oturum başına bir kez.
    /// </summary>
    public static class AppUpdate
    {
        public static bool Supported =>
#if UNITY_EDITOR || KATKAT_APPGALLERY
            false;
#elif UNITY_ANDROID || UNITY_IOS
            true;
#else
            false;
#endif

        /// <summary>Testler: denetim sonucunu taklit eder (null değilse gerçek denetim yapılmaz; "" = güncelleme yok).</summary>
        public static string FakeStoreUrl;

        /// <summary>Yeni sürüm varsa <paramref name="found"/> mağaza adresiyle çağrılır (ana iş parçacığında).</summary>
        public static IEnumerator Check(Action<string> found, float timeout = 12f)
        {
            if (FakeStoreUrl != null)
            {
                if (FakeStoreUrl.Length > 0) found(FakeStoreUrl);
                yield break;
            }
#if UNITY_ANDROID && !UNITY_EDITOR && !KATKAT_APPGALLERY
            int state = 0; // 0 bekliyor, 1 var, 2 yok
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                var factory = new AndroidJavaClass("com.google.android.play.core.appupdate.AppUpdateManagerFactory");
                var manager = factory.CallStatic<AndroidJavaObject>("create", activity);
                var task = manager.Call<AndroidJavaObject>("getAppUpdateInfo");
                task.Call<AndroidJavaObject>("addOnCompleteListener", new Listener(t =>
                {
                    if (!t.Call<bool>("isSuccessful")) { state = 2; return; }
                    var info = t.Call<AndroidJavaObject>("getResult");
                    state = info.Call<int>("updateAvailability") == 2 ? 1 : 2;
                }));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[KatKat] Güncelleme denetimi başarısız: " + e.Message);
                yield break;
            }
            float end = Time.realtimeSinceStartup + timeout;
            while (state == 0 && Time.realtimeSinceStartup < end) yield return null;
            if (state == 1) found("market://details?id=" + Application.identifier);
#elif UNITY_IOS && !UNITY_EDITOR
            string country = "us";
            try { country = System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName.ToLowerInvariant(); } catch { }
            string url = "https://itunes.apple.com/lookup?bundleId=" + Application.identifier + "&country=" + country + "&t=" + DateTime.UtcNow.Ticks;
            using var req = UnityWebRequest.Get(url);
            req.timeout = Mathf.CeilToInt(timeout);
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) yield break;
            if (ParseLookup(req.downloadHandler.text, out var storeVer, out var storeUrl) && IsNewer(storeVer, Application.version))
                found(storeUrl);
#else
            yield break;
#endif
        }

        /// <summary>App Store arama yanıtından ilk sonucun sürümü ve sayfası.</summary>
        public static bool ParseLookup(string json, out string version, out string url)
        {
            version = url = null;
            if (string.IsNullOrEmpty(json)) return false;
            var v = Regex.Match(json, "\"version\"\\s*:\\s*\"([^\"]+)\"");
            var u = Regex.Match(json, "\"trackViewUrl\"\\s*:\\s*\"([^\"]+)\"");
            if (!v.Success || !u.Success) return false;
            version = v.Groups[1].Value;
            url = u.Groups[1].Value.Replace("\\/", "/");
            return true;
        }

        /// <summary>"1.0.26" &gt; "1.0.25"; sayı olmayan parçalar 0 sayılır.</summary>
        public static bool IsNewer(string store, string current)
        {
            if (string.IsNullOrEmpty(store) || string.IsNullOrEmpty(current)) return false;
            var a = store.Split('.');
            var b = current.Split('.');
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                int x = i < a.Length && int.TryParse(a[i], out var p) ? p : 0;
                int y = i < b.Length && int.TryParse(b[i], out var q) ? q : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        /// <summary>Mağaza sayfasını açar (Play: market:// açılmazsa web adresi).</summary>
        public static void OpenStore(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (url.StartsWith("market://"))
            {
                try
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    using var uri = new AndroidJavaClass("android.net.Uri");
                    var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW", uri.CallStatic<AndroidJavaObject>("parse", url));
                    intent.Call<AndroidJavaObject>("setPackage", "com.android.vending");
                    activity.Call("startActivity", intent);
                    return;
                }
                catch (Exception)
                {
                    url = "https://play.google.com/store/apps/details?id=" + Application.identifier;
                }
            }
#endif
            Application.OpenURL(url);
        }

#if UNITY_ANDROID && !UNITY_EDITOR && !KATKAT_APPGALLERY
        private sealed class Listener : AndroidJavaProxy
        {
            private readonly Action<AndroidJavaObject> _done;
            public Listener(Action<AndroidJavaObject> done) : base("com.google.android.gms.tasks.OnCompleteListener") { _done = done; }

            public void onComplete(AndroidJavaObject task)
            {
                try { _done(task); }
                catch (Exception e) { Debug.LogWarning("[KatKat] Güncelleme denetimi hata: " + e.Message); }
            }
        }
#endif
    }
}
