using System;
using System.IO;
using UnityEditor.Android;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// Meta (Facebook) Android SDK'sı — yalnız Google Play paketi (kullanıcı, 2026-12-09: "En çok yükleyecek kişiyi hedefleyelim").
    /// Meta "Uygulama tanıtımı" kampanyası yüklemeleri ancak oyundaki SDK bildirirse görür. facebook-core kendiliğinden başlar,
    /// yükleme (install referrer) ve uygulama açılışlarını otomatik gönderir; oyun kodunda çağrı gerekmez.
    /// Client Token depoya girmez: KATKAT_META_CLIENT_TOKEN_FILE (varsayılan E:\OFIGAME\OYUNLAR\keys\meta-client-token.txt).
    /// Dosya yoksa SDK hiç eklenmez (derleme eskisi gibi). AppGallery paketine eklenmez.
    /// </summary>
    public sealed class MetaSdkGradle : IPostGenerateGradleAndroidProject
    {
        public const string AppId = "1136557632301448";
        public const string Dependency = "com.facebook.android:facebook-core:19.0.1";

        public int callbackOrder => 900;

        public static string TokenFile
        {
            get
            {
                var f = Environment.GetEnvironmentVariable("KATKAT_META_CLIENT_TOKEN_FILE");
                return string.IsNullOrEmpty(f) ? @"E:\OFIGAME\OYUNLAR\keys\meta-client-token.txt" : f;
            }
        }

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            if (AppGalleryBuild.Active) return;
            string token = File.Exists(TokenFile) ? File.ReadAllText(TokenFile).Trim() : "";
            if (token.Length < 16)
            {
                Debug.LogWarning("[KatKat] Meta SDK eklenmedi: Client Token dosyası yok ya da boş (" + TokenFile + ")");
                return;
            }

            var gradle = Path.Combine(path, "build.gradle");
            var g = File.ReadAllText(gradle);
            if (!g.Contains(Dependency))
            {
                int i = g.IndexOf("dependencies {", StringComparison.Ordinal);
                if (i < 0) throw new Exception("[KatKat] Meta SDK: unityLibrary/build.gradle içinde dependencies bloğu yok");
                i += "dependencies {".Length;
                g = g.Insert(i, "\n    implementation '" + Dependency + "' // Meta SDK (MetaSdkGradle.cs)");
                File.WriteAllText(gradle, g);
            }

            var manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            var m = File.ReadAllText(manifest);
            if (!m.Contains("com.facebook.sdk.ApplicationId"))
            {
                int a = m.IndexOf("<application", StringComparison.Ordinal);
                int end = a < 0 ? -1 : m.IndexOf('>', a);
                if (end < 0) throw new Exception("[KatKat] Meta SDK: AndroidManifest.xml içinde <application> yok");
                // "fb" öneki zorunlu: düz sayı manifestte tamsayı okunur ve SDK reddeder.
                string meta =
                    "\n    <meta-data android:name=\"com.facebook.sdk.ApplicationId\" android:value=\"fb" + AppId + "\" />" +
                    "\n    <meta-data android:name=\"com.facebook.sdk.ClientToken\" android:value=\"" + token + "\" />" +
                    "\n    <meta-data android:name=\"com.facebook.sdk.AutoInitEnabled\" android:value=\"true\" />" +
                    "\n    <meta-data android:name=\"com.facebook.sdk.AutoLogAppEventsEnabled\" android:value=\"true\" />" +
                    "\n    <meta-data android:name=\"com.facebook.sdk.AdvertiserIDCollectionEnabled\" android:value=\"true\" />";
                m = m.Insert(end + 1, meta);
                File.WriteAllText(manifest, m);
            }
            Debug.Log("[KatKat] Meta SDK eklendi (" + Dependency + ", uygulama " + AppId + ")");
        }
    }
}
