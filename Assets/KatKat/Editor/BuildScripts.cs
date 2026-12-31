using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// Kat Kat build girişleri. Crate Boss betikleriyle ilgisi yoktur.
    /// Android: Unity -batchmode -quit -projectPath . -buildTarget Android -executeMethod KatKat.EditorTools.BuildScripts.BuildAndroid
    /// </summary>
    public static class BuildScripts
    {
        /// <summary>Yalnız editörde/testte kullanılan sahneler; oyuncu derlemesine konmaz.</summary>
        public static readonly string[] DevOnlyScenes = { ProjectSetup.PeelLabScene };

        /// <summary>
        /// Yerel deneme APK'sı. Kullanıcı 2026-11-14: "gerçek reklam geldi. Test reklamları olsun apk derlerken" → yerel APK'lar
        /// KATKAT_TEST_ADS ile Google'ın test reklam birimlerini kullanır (<see cref="KatKat.Game.Ads.AdUnits"/>). Mağaza AAB'si almaz.
        /// </summary>
        [MenuItem("Kat Kat/Build/Android APK")]
        public static void BuildAndroid()
        {
            _extraDefines = new[] { TestAdsDefine };
            try { Build(BuildTarget.Android, "Builds/Android/StoneBurst.apk"); }
            finally { _extraDefines = null; }
        }

        /// <summary>
        /// Bütün bölümleri açık deneme APK'sı (kullanıcı 2026-11-15: "tüm bölümleri açıp apk derler misin"): KATKAT_UNLOCK_ALL →
        /// haritada her bölüm numaralı, bulutsuz ve dokunulabilir; kayıt değişmez. Test reklamlı, hata ayıklama imzalı; mağazaya gitmez.
        /// </summary>
        [MenuItem("Kat Kat/Build/Android APK (tüm bölümler açık)")]
        public static void BuildAndroidUnlockAll()
        {
            _extraDefines = new[] { "KATKAT_UNLOCK_ALL", TestAdsDefine };
            try { Build(BuildTarget.Android, "Builds/Android/StoneBurst-acik.apk"); }
            finally { _extraDefines = null; }
        }

        /// <summary>Yerel APK'larda test reklam birimleri.</summary>
        public const string TestAdsDefine = "KATKAT_TEST_ADS";

        /// <summary>
        /// Bildirim cihaz denemesi (2026-11-13): KATKAT_NOTIFY_TEST ile arka plana geçince 1 dk sonra deneme bildirimi.
        /// Hata ayıklama imzalı yerel APK (Play Games girişi bu imzayla çalışmaz); mağazaya gitmez.
        /// </summary>
        [MenuItem("Kat Kat/Build/Android APK (bildirim denemesi)")]
        public static void BuildAndroidNotifyTest()
        {
            _extraDefines = new[] { "KATKAT_NOTIFY_TEST", TestAdsDefine };
            try { Build(BuildTarget.Android, "Builds/Android/StoneBurst-notifytest.apk"); }
            finally { _extraDefines = null; }
        }

        /// <summary>
        /// vr1 P1 cihaz deneme APK'sı (kullanıcı, 2026-11-11: "Evet, hazırla"): KATKAT_VR1PROTO tanımıyla prototip varsayılan
        /// açık; Ayarlar'da sürüm yazısına dokununca açılıp kapanır. Hata ayıklama imzalı yerel APK; mağazaya gitmez.
        /// </summary>
        [MenuItem("Kat Kat/Build/Android APK (vr1 prototipi)")]
        public static void BuildAndroidVr1()
        {
            _extraDefines = new[] { "KATKAT_VR1PROTO", TestAdsDefine };
            try { Build(BuildTarget.Android, "Builds/Android/StoneBurst-vr1.apk"); }
            finally { _extraDefines = null; }
        }

        /// <summary>
        /// Play Console test sürümü (kullanıcı 2026-11-15: "play console için test reklamlı versiyon çıkartalım"): mağaza AAB'siyle
        /// aynı imza ve sürüm kodu kuralı, ama KATKAT_TEST_ADS → Google'ın test reklam birimleri (test kanalındaki oyuncular
        /// gerçek reklama tıklamaz). Bölüm kilidi normal (KATKAT_UNLOCK_ALL yok). Üretim kanalına bu paket yüklenmemeli.
        /// </summary>
        [MenuItem("Kat Kat/Build/Android Play Store (AAB, test reklamlı)")]
        public static void BuildAndroidStoreTestAds()
        {
            _extraDefines = new[] { TestAdsDefine };
            _storeSuffix = "-testreklam";
            try { BuildAndroidStore(); }
            finally { _extraDefines = null; _storeSuffix = ""; }
        }

        private static string _storeSuffix = "";

        /// <summary>
        /// Play Store paketi (kullanıcı, 2026-11-10: "play store hazırlığımızı da yapalım"): imzalı AAB.
        /// Yükleme anahtarı depoda değil: KATKAT_ANDROID_KEYSTORE (varsayılan E:\OFIGAME\OYUNLAR\keys\stoneburst-upload.jks),
        /// şifre dosyası KATKAT_ANDROID_KEYPASS_FILE (varsayılan aynı klasörde stoneburst-upload-sifre.txt), takma ad
        /// "stoneburst". Sürüm kodu KATKAT_ANDROID_VERSION_CODE (her yüklemede artmalı; varsayılan 1).
        /// Derlemeden sonra imza ve AAB ayarları geri alınır (ProjectSettings'e yerel yol yazılmasın).
        /// </summary>
        [MenuItem("Kat Kat/Build/Android Play Store (AAB)")]
        public static void BuildAndroidStore()
        {
            string ks = Environment.GetEnvironmentVariable("KATKAT_ANDROID_KEYSTORE");
            if (string.IsNullOrEmpty(ks)) ks = @"E:\OFIGAME\OYUNLAR\keys\stoneburst-upload.jks";
            string pf = Environment.GetEnvironmentVariable("KATKAT_ANDROID_KEYPASS_FILE");
            if (string.IsNullOrEmpty(pf)) pf = Path.Combine(Path.GetDirectoryName(ks), "stoneburst-upload-sifre.txt");
            if (!File.Exists(ks) || !File.Exists(pf))
            {
                Debug.LogError("[KatKat] Play derlemesi: yükleme anahtarı ya da şifre dosyası yok (" + ks + ")");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            int code = int.TryParse(Environment.GetEnvironmentVariable("KATKAT_ANDROID_VERSION_CODE"), out var c) && c > 0 ? c : 1;
            // Sürüm adı KATKAT_ANDROID_VERSION_NAME (2026-11-18, Play 1.0.2; yalnız bu paket, boşsa projedeki).
            string verName = Environment.GetEnvironmentVariable("KATKAT_ANDROID_VERSION_NAME");
            if (string.IsNullOrEmpty(verName)) verName = PlayerSettings.bundleVersion;
            string verBefore = PlayerSettings.bundleVersion;
            string pass = File.ReadAllText(pf).Trim();
            _beforeBuild = () =>
            {
                PlayerSettings.bundleVersion = verName;
                PlayerSettings.Android.bundleVersionCode = code;
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = ks;
                PlayerSettings.Android.keystorePass = pass;
                PlayerSettings.Android.keyaliasName = "stoneburst";
                PlayerSettings.Android.keyaliasPass = pass;
                EditorUserBuildSettings.buildAppBundle = true;
            };
            // AAB veri paketi LZ4HC ile (2026-11-10 ilk denemede sıkıştırmasız veri 236 MB tutuyordu; APK 130 MB).
            _deferExit = true;
            _extraOptions = BuildOptions.CompressWithLz4HC;
            try { Build(BuildTarget.Android, "Builds/Android/StoneBurst-" + verName + "-" + code + _storeSuffix + ".aab"); }
            finally
            {
                PlayerSettings.bundleVersion = verBefore;
                _beforeBuild = null;
                _deferExit = false;
                _extraOptions = BuildOptions.None;
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.Android.keystoreName = "";
                PlayerSettings.Android.keystorePass = "";
                PlayerSettings.Android.keyaliasName = "";
                PlayerSettings.Android.keyaliasPass = "";
                EditorUserBuildSettings.buildAppBundle = false;
                PlayerSettings.Android.bundleVersionCode = 1;
                AssetDatabase.SaveAssets();
            }
            if (Application.isBatchMode) EditorApplication.Exit(_lastOk ? 0 : 1);
        }

        /// <summary>
        /// Huawei AppGallery paketi (kullanıcı, 2026-11-11): Google servisleri olmadan, Huawei Ads ile, imzalı APK
        /// (Play ile aynı yükleme anahtarı). Ayrıntı <see cref="AppGalleryBuild"/>. Sürüm kodu KATKAT_ANDROID_VERSION_CODE.
        /// </summary>
        [MenuItem("Kat Kat/Build/Android AppGallery (APK)")]
        public static void BuildAndroidAppGallery()
        {
            string ks = Environment.GetEnvironmentVariable("KATKAT_ANDROID_KEYSTORE");
            if (string.IsNullOrEmpty(ks)) ks = @"E:\OFIGAME\OYUNLAR\keys\stoneburst-upload.jks";
            string pf = Environment.GetEnvironmentVariable("KATKAT_ANDROID_KEYPASS_FILE");
            if (string.IsNullOrEmpty(pf)) pf = Path.Combine(Path.GetDirectoryName(ks), "stoneburst-upload-sifre.txt");
            if (!File.Exists(ks) || !File.Exists(pf))
            {
                Debug.LogError("[KatKat] AppGallery derlemesi: yükleme anahtarı ya da şifre dosyası yok (" + ks + ")");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            int code = int.TryParse(Environment.GetEnvironmentVariable("KATKAT_ANDROID_VERSION_CODE"), out var c) && c > 0 ? c : 1;
            // Sürüm adı KATKAT_ANDROID_VERSION_NAME (yalnız bu paket; boşsa projedeki). AppGallery 1.0.0 onaylandı (2026-11-16), sonraki sürüm 1.0.1.
            string verName = Environment.GetEnvironmentVariable("KATKAT_ANDROID_VERSION_NAME");
            if (string.IsNullOrEmpty(verName)) verName = PlayerSettings.bundleVersion;
            string verBefore = PlayerSettings.bundleVersion;
            string pass = File.ReadAllText(pf).Trim();
            _beforeBuild = () =>
            {
                AppGalleryBuild.Begin(); // AdMobSetup.Apply'dan sonra: Google tanımlarını kaldırır
                PlayerSettings.bundleVersion = verName;
                PlayerSettings.Android.bundleVersionCode = code;
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = ks;
                PlayerSettings.Android.keystorePass = pass;
                PlayerSettings.Android.keyaliasName = "stoneburst";
                PlayerSettings.Android.keyaliasPass = pass;
                EditorUserBuildSettings.buildAppBundle = false;
            };
            // 2026-11-23 (kullanıcı: "tablete kurduğunda testler açık değil"): KATKAT_DEVICE_TEST=1 ile cihaz deneme paketi; haritada
            // Test Bölümleri görünür (KATKAT_VR1PROTO). Mağazaya gönderilecek paket bu değişkenle derlenmez.
            if (Environment.GetEnvironmentVariable("KATKAT_DEVICE_TEST") == "1") _extraDefines = new[] { "KATKAT_VR1PROTO" };
            _deferExit = true;
            try { Build(BuildTarget.Android, "Builds/Android/StoneBurst-AppGallery-" + verName + "-" + code + ".apk"); }
            finally
            {
                _beforeBuild = null;
                _deferExit = false;
                _extraDefines = null;
                AppGalleryBuild.End();
                PlayerSettings.bundleVersion = verBefore;
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.Android.keystoreName = "";
                PlayerSettings.Android.keystorePass = "";
                PlayerSettings.Android.keyaliasName = "";
                PlayerSettings.Android.keyaliasPass = "";
                PlayerSettings.Android.bundleVersionCode = 1;
                AssetDatabase.SaveAssets();
            }
            if (Application.isBatchMode) EditorApplication.Exit(_lastOk ? 0 : 1);
        }

        private static Action _beforeBuild;

        [MenuItem("Kat Kat/Build/Windows (önizleme)")]
        public static void BuildWindows()
        {
            // 2026-12-02 (kullanıcı: "test butonu görünmüyor"): Windows exe yalnız yerel deneme; Test Bölümleri görünsün.
            _extraDefines = new[] { "KATKAT_VR1PROTO" };
            try { Build(BuildTarget.StandaloneWindows64, "Builds/Windows/StoneBurst.exe"); }
            finally { _extraDefines = null; }
        }

        /// <summary>
        /// iOS Xcode projesi (kullanıcı, 2026-11-09: "githuba bağlayacağız orada derlenecek"). Windows'ta da çalışır;
        /// IPA'yı GitHub Actions'taki macOS adımı Xcode ile derleyip imzalar (.github/workflows/ios.yml).
        /// Çıkış klasörü KATKAT_IOS_OUT ile değişir (CI), yoksa Builds/iOS.
        /// </summary>
        [MenuItem("Kat Kat/Build/iOS Xcode projesi")]
        public static void BuildIOS()
        {
            // GameCI (unity-builder) ortam değişkenlerini Unity kapsayıcısına aktarmıyor; çıkış yolunu -customBuildPath ile
            // veriyor (2026-11-09 ilk CI denemesi: proje Builds/iOS'a yazılmış, Mac adımı bulamamıştı).
            string output = CommandLineArg("-customBuildPath") ?? Environment.GetEnvironmentVariable("KATKAT_IOS_OUT");
            // 2026-11-20 test yapısı (kullanıcı: "ios a test yolla ve sınırsız külçem olsun"): iş akışı "-katkatTestGold 1" verirse SB Gold
            // bitmez (KATKAT_TEST_GOLD). GameCI ortam değişkeni aktarmadığı için komut satırı parametresi.
            var defs = new System.Collections.Generic.List<string>();
            if (CommandLineArg("-katkatTestGold") == "1") defs.Add("KATKAT_TEST_GOLD");
            // 2026-12-07 (kullanıcı: "ios yolla ve tüm bölümler açık olsun"): haritadaki bütün bölümler açık deneme yapısı.
            if (CommandLineArg("-katkatUnlockAll") == "1") defs.Add("KATKAT_UNLOCK_ALL");
            if (defs.Count > 0) _extraDefines = defs.ToArray();
            try { Build(BuildTarget.iOS, string.IsNullOrEmpty(output) ? "Builds/iOS" : output); }
            finally { _extraDefines = null; }
        }

        private static string CommandLineArg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        public const string IconPath = "Assets/KatKat/Art/app-icon.png";

        /// <summary>Uygulama ikonu (kullanıcı 2026-11-17: "yeni uygulama iconumuz bu"): docs/varliklar/gorseller/arayuz/uygulama-ikonu-v4.png (v3 ortadan kırpılıp büyütülmüş, 2026-11-18) (maskot + 3 taş, turkuaz zemin; 1024'e küçültüldü).
        /// Önceki ikonlar arşivde: KatKat_Arsiv_2026-11-06/ikon_1.0_2026-11-10 ve ikon_1.0.1_2026-11-17.
        /// Android uyarlanabilir: app-icon-bg = ortada %68 orijinal görsel birebir (ışınlar dahil, kullanıcı: "orjinalini bozma"); dışı görselin kenar pikselleri uzatılıp hafif bulanıklaştırılarak doldurulur. app-icon-fg = saydam.</summary>
        private static Texture2D IconTex(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) { Debug.LogWarning("[KatKat] ikon yok: " + path); return null; }
            if (imp.textureType != TextureImporterType.Default || imp.mipmapEnabled || imp.textureCompression != TextureImporterCompression.Uncompressed || !imp.alphaIsTransparency)
            {
                imp.textureType = TextureImporterType.Default;
                imp.mipmapEnabled = false;
                imp.alphaIsTransparency = true;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.maxTextureSize = 1024;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// Uygulama ikonu. Masaüstü: kullanıcının görseli (app-icon). Android (kullanıcı, Redmi: "logo büyük çıktı,
        /// taşıyor, önünde Unity logosu var"): uyarlanabilir ikon katmanları verilmezse Android 8+ Unity'nin
        /// varsayılan ön katmanını gösteriyor ve kare ikonu kırpıyordu. Uyarlanabilir: zemin (app-icon-bg) + güvenli
        /// bölgede maskot (app-icon-fg); yuvarlak ve eski yuvalar paylı birleşik görsel (app-icon-legacy).
        /// </summary>
        public static void ApplyIcon()
        {
            var main = IconTex(IconPath);
            if (main == null) return;
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { main }, IconKind.Any);
            var bg = IconTex("Assets/KatKat/Art/app-icon-bg.png");
            var fg = IconTex("Assets/KatKat/Art/app-icon-fg.png");
            var legacy = IconTex("Assets/KatKat/Art/app-icon-legacy.png") ?? main;
            var android = UnityEditor.Build.NamedBuildTarget.Android;
            int n = 0;
            // Unity 6.6: Android'de yalnızca uyarlanabilir ikon var (yuvarlak/eski türler kaldırıldı).
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(android))
            {
                var icons = PlayerSettings.GetPlatformIcons(android, kind);
                bool adaptive = kind.ToString().Contains("Adaptive");
                foreach (var icon in icons)
                {
                    if (adaptive && bg != null && fg != null) icon.SetTextures(bg, fg);
                    else icon.SetTexture(legacy);
                    n++;
                }
                PlayerSettings.SetPlatformIcons(android, kind, icons);
            }
            // iOS (kullanıcı 2026-11-23: "iosta bildirim ekranında uygulamanın eski iconu görünüyor hala"): iOS yuvaları boştu ve
            // varsayılandan ölçekleniyordu; uygulama, bildirim, ayarlar, Spotlight ve App Store yuvalarının hepsi açıkça yeni ikona
            // bağlanır (Xcode AppIcon kümesinde eski/eksik boyut kalmasın).
            int m = 0;
            try
            {
                var ios = UnityEditor.Build.NamedBuildTarget.iOS;
                foreach (var kind in PlayerSettings.GetSupportedIconKinds(ios))
                {
                    var icons = PlayerSettings.GetPlatformIcons(ios, kind);
                    foreach (var icon in icons) { icon.SetTexture(main); m++; }
                    PlayerSettings.SetPlatformIcons(ios, kind, icons);
                }
            }
            catch (Exception e) { Debug.LogWarning("[KatKat] iOS ikon yuvaları ayarlanamadı (iOS modülü yok?): " + e.Message); }
            Debug.Log("[KatKat] Uygulama ikonu uygulandı (" + n + " Android, " + m + " iOS yuvası)");
        }

        /// <summary>
        /// Android doku bütçesi (kullanıcı: "oyun boyutu büyük, kaliteyi bozmadan küçültelim"). Resources dokuları
        /// ham RGBA paketleniyordu (harita parçası 7,8 MB). Android için ASTC: tam ekran resimler (arka plan, harita
        /// şeridi, >1024) 5×5, diğerleri (arayüz, taş, simge) 4×4 — gözle fark edilmeyen en keskin ayarlar.
        /// Kodun piksel okuduğu dokular (isReadable: tiles/face-neutral, tiles/symbol-*) dokunulmaz.
        /// Masaüstü (exe) ayarları değişmez.
        /// </summary>
        [MenuItem("Kat Kat/Build/Android doku bütçesini uygula")]
        public static void ApplyTextureBudget()
        {
            int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/KatKat/Resources" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                // V6 dokularını CPU okumaz (yalnızca sprite/shader); okunabilirlik bellekte kopya tutar.
                if (path.Contains("/PremiumV6/") && imp.isReadable) { imp.isReadable = false; }
                if (imp.isReadable) continue;
                // v10: kendi içe aktarma kuralı Android ASTC ayarını veren klasörler (ShellAssetImporter,
                // CollectionArtImporter, StoneModelImporter) burada yeniden ayarlanmaz (her derlemede çekişme olmasın).
                if (path.Contains("/PremiumV6/shell/") || path.Contains("/PremiumV6/collection/") || path.Contains("/PremiumV6/game/") || path.Contains("/PremiumV6/skills/") || path.Contains("/PremiumV6/rank/") || path.Contains("/Resources/Rescue/") || path.Contains("/Resources/UI1/")
                    || path.Contains("/Collection/stones") || path.Contains("/Models/Stones/")) continue;
                imp.GetSourceTextureWidthAndHeight(out int w, out int h);
                bool big = Mathf.Max(w, h) > 1024 || path.Contains("/backgrounds/") || path.Contains("/map/");
                var want = big ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_4x4;
                // 2027-01-01 (kullanıcı: "boyutu tekrar gözden geçirelim"): yumuşak boyalı pencere görselleri büyükte 6×6, küçükte 5×5;
                // bant ve tahta parçaları 5×5. Işık haleleri 6×6'da bantlanabildiği için 5×5 kalır.
                string file = Path.GetFileNameWithoutExtension(path);
                bool glow = file.Contains("hale") || file.Contains("glow") || file.Contains("light") || file.Contains("isik");
                if (path.Contains("/Tape/Okyanus/")) want = big && !glow ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_5x5;
                else if (path.Contains("/Tape/Art/")) want = TextureImporterFormat.ASTC_5x5;
                else if (path.Contains("/PremiumV4/ui/") || path.Contains("/PremiumV6/") || path.Contains("/UI3/") || path.Contains("/Shop/") || path.Contains("/Branding/")) want = TextureImporterFormat.ASTC_5x5;
                // Unity 6.6: 2'nin kuvveti olmayan (NPOT) dokuda mipmap açıkken ASTC uygulanmıyor, doku ham RGBA kalıyordu
                // (harita parçası 10,4 MB). Bu dokular ekranda ~kendi boyutunda çizilir; mipmap kapatılır.
                // 2'nin kuvveti olanlar (taş atlası 1024) mipmap'i korur: küçültülen taşlar keskin kalır.
                bool pot = Mathf.IsPowerOfTwo(w) && Mathf.IsPowerOfTwo(h);
                bool mipChanged = false;
                if (!pot && imp.mipmapEnabled) { imp.mipmapEnabled = false; mipChanged = true; }
                var s = imp.GetPlatformTextureSettings("Android");
                if (!mipChanged && s.overridden && s.format == want && s.maxTextureSize >= 2048) { if (EditorUtility.IsDirty(imp)) imp.SaveAndReimport(); continue; }
                s.overridden = true;
                s.format = want;
                s.maxTextureSize = 2048;
                s.compressionQuality = 100;
                imp.SetPlatformTextureSettings(s);
                imp.SaveAndReimport();
                changed++;
            }
            Debug.Log("[KatKat] Android doku bütçesi: " + changed + " doku güncellendi");
        }

        /// <summary>
        /// iOS doku bütçesi: Android'de ASTC'ye ayarlanmış her dokunun iOS ayarı aynı biçim ve boyutla eşlenir
        /// (iPhone 6s+ ASTC destekler; iOS 15 hedefi bunu garanti eder). Ayarsız iOS dokuları ham RGBA paketlenirdi.
        /// </summary>
        [MenuItem("Kat Kat/Build/iOS doku bütçesini uygula")]
        public static void ApplyIosTextureBudget()
        {
            int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/KatKat" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                var a = imp.GetPlatformTextureSettings("Android");
                if (!a.overridden) continue;
                var i = imp.GetPlatformTextureSettings("iPhone");
                if (i.overridden && i.format == a.format && i.maxTextureSize == a.maxTextureSize) continue;
                i.overridden = true;
                i.format = a.format;
                i.maxTextureSize = a.maxTextureSize;
                i.compressionQuality = a.compressionQuality;
                imp.SetPlatformTextureSettings(i);
                imp.SaveAndReimport();
                changed++;
            }
            Debug.Log("[KatKat] iOS doku bütçesi: " + changed + " doku güncellendi");
        }

        /// <summary>Mağaza derlemesi: toplu modda çıkışı çağıran yapar (önce imza ayarlarını geri alır).</summary>
        private static bool _deferExit;
        private static BuildOptions _extraOptions = BuildOptions.None;
        private static string[] _extraDefines;
        private static bool _lastOk;

        private static void Build(BuildTarget target, string output)
        {
            ProjectSetup.ApplyPlayerSettings();
            // Unity 6'da Android "Fullscreen Mode" ortak fullScreenMode'dan okunuyor: masaüstü önizlemesinin
            // "pencereli" ayarı Android'de sanal tuşları açık bırakıyordu. Hedefe göre ayrılır.
            PlayerSettings.fullScreenMode = target == BuildTarget.Android ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (target == BuildTarget.iOS) PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            // 2026-11-28 (kullanıcı: "uygulamanın boyutunu küçültelim oyunu bozmadan, kalitesinide bozmadan"): IL2CPP yerel kodu boyut
            // için üretilir (genel türler paylaşılır). Görsel ve davranış aynı; yerel kütüphane küçülür. Dokular zaten ASTC + ölçülmüş bütçe.
            if (target == BuildTarget.iOS || target == BuildTarget.Android)
                PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(target)),
                    UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
            if (target == BuildTarget.iOS || target == BuildTarget.Android) { AdMobSetup.Apply(target); NotificationSetup.Apply(); }
            // Google Play derlemesi: Huawei köprüsü Android'e girmez (AppGallery derlemesi kendi açar).
            if (target == BuildTarget.Android && !AppGalleryBuild.Active) AppGalleryBuild.EnsureBridgeOffForGoogle();
            ApplyIcon();
            ApplyTextureBudget();
            if (target == BuildTarget.iOS) ApplyIosTextureBudget();
            _beforeBuild?.Invoke(); // Play mağaza derlemesi: sürüm kodu, imza, AAB
            Directory.CreateDirectory(target == BuildTarget.iOS ? output : Path.GetDirectoryName(output));
            // Geliştirici sahneleri (PeelLab soyulma laboratuvarı) oyuncu derlemesine girmez; editör listesinde PlayMode testleri için kalır
            // (2026-11-13, App Store 4.3 reddi sonrası yayın derlemesi temizliği).
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled && !DevOnlyScenes.Contains(s.path)).Select(s => s.path).ToArray();
            if (scenes.Length == 0) throw new InvalidOperationException("Build sahnesi yok; önce ProjectSetup.RunAll çalıştır.");

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                options = BuildOptions.None | _extraOptions,
                extraScriptingDefines = _extraDefines,
            });
            var s = report.summary;
            Debug.Log($"[KatKat] Build {target}: {s.result}, {s.totalSize} bayt, {s.totalTime}, hata={s.totalErrors} → {output}");
            _lastOk = s.result == BuildResult.Succeeded;
            if (Application.isBatchMode && !_deferExit) EditorApplication.Exit(_lastOk ? 0 : 1);
        }
    }
}
