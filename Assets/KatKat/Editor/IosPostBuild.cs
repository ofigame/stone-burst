#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace KatKat.EditorTools
{
    /// <summary>
    /// iOS Xcode projesi son ayarları (kullanıcı, 2026-11-09: iOS ilk yayın; derleme GitHub Actions'ta).
    /// - Info.plist: şifreleme beyanı (yalnız HTTPS → muaf), dil listesi (9 dil), Game Center gereksinimi yok.
    /// - Yetenek: Game Center (giriş ve sıralama kimliği).
    /// - SKAdNetwork: Google listesine ek olarak Unity Ads kimlikleri (AddSkan).
    /// </summary>
    public static class IosPostBuild
    {
        private static readonly string[] Languages = { "tr", "en", "es", "ar", "de", "it", "fr", "ja", "ko" };

        /// <summary>
        /// Unity Ads (AdMob arabuluculuğu) SKAdNetwork kimlikleri (Unity panosu "Missing SKAdNetwork IDs", 2026-12-28). Google
        /// eklentisi kendi listesini yazar; buradakiler eksikse eklenir. Pano listesi aylık değişebilir.
        /// </summary>
        private static readonly string[] UnitySkan =
        {
            "vhf287vqwu", "v9wttpbfk9", "x44k69ngh6", "238da6jt44", "4w7y6s5ca2", "5lm9lj6jb7",
            "2fnua5tdw4", "5a6flpkh64", "tl55sbb4fm", "e5fvkxwrpn", "g6gcrrvk4p", "wg4vff78zm",
            "6yxyv74ff7", "4fzdc2evr5", "7ug5zh24hu", "klf5c3l5u5", "a8cz6cu7e5", "k674qkevps",
            "hs6bdukanm", "mp6xlyr22a", "22mmun2rn5", "f73kdq92p3", "488r3q3dtq", "av6w8kgt66",
            "w9q455wk68", "44jx6755aq", "f38h382jlk", "f7s53z58qe", "3rd42ekr43", "v79kvwwj4g",
            "9rd848q2bz", "kbd757ywx3", "4dzt52r2t5", "yclnxrl5pm", "feyaarzu9v", "5tjdwbrq8w",
            "97r2b46745", "3sh42y64q3", "v72qych5uu", "mj797d8u6f", "5f5u5tfb26", "lr83yxwka7",
            "n9x2a789qt", "294l99pt4k", "77y3x8wds4", "m8dbw4sv7c", "zmvfpc5aq8", "mqn7fxpca7",
            "p78axxw29g", "c6k4g5qg8m", "pwa73g5rt2", "uw77j35x4d", "prcb7njmu6", "4468km3ulz",
            "wzmmz9fp6w", "glqzh8vgby", "zq492l623r", "32z4fx6l9h", "t38b2kh725", "mlmmfzh3r3",
            "5l3tpt7t6e", "3qy4746246", "xga6mpmplv", "9nlqeag3gk", "ppxm28t8ap", "k6y4y55b64",
            "cstr6suwn9", "4pfyvq9l8r", "s39g8k73mm", "424m5254lk", "578prtvx9j", "8s468mfl3y",
            "ydx93a7ass", "a2p9lx4jpn", "2u9pt9hc89", "9t245vhmpl",
        };

        [PostProcessBuild(100)]
        public static void OnPostBuild(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS) return;

            string plistPath = Path.Combine(path, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            var root = plist.root;
            root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
            var langs = root.CreateArray("CFBundleLocalizations");
            foreach (var l in Languages) langs.AddString(l);
            root.SetString("CFBundleDisplayName", "Stone Burst");
            // Oyun kategorisi: iOS "Oyun Modu"nu bu bilgiyle açar (kullanıcı, 2026-11-09: "candy crush'a giriyorum
            // oyun modu açık diyor ama bizimkinde demiyor").
            root.SetString("LSApplicationCategoryType", "public.app-category.puzzle-games");
            root.SetBoolean("GCSupportsGameMode", true);
            AddSkan(root);
            plist.WriteToFile(plistPath);

            string projPath = PBXProject.GetPBXProjectPath(path);
            var proj = new PBXProject();
            proj.ReadFromFile(projPath);
            string main = proj.GetUnityMainTargetGuid();
            // ATT (2026-11-09): KatKatNative.mm izin penceresini ister; çerçeve UnityFramework hedefine zayıf bağlanır.
            proj.AddFrameworkToProject(proj.GetUnityFrameworkTargetGuid(), "AppTrackingTransparency.framework", true);
            proj.WriteToFile(projPath);
            var caps = new ProjectCapabilityManager(projPath, "StoneBurst.entitlements", null, main);
            caps.AddGameCenter();
            caps.WriteToFile();
            UnityEngine.Debug.Log("[KatKat] iOS son ayarları uygulandı (Info.plist + Game Center)");
        }

        /// <summary>SKAdNetworkItems dizisine eksik Unity kimliklerini ekler (var olanlar tekrarlanmaz).</summary>
        private static void AddSkan(PlistElementDict root)
        {
            var arr = root["SKAdNetworkItems"] as PlistElementArray ?? root.CreateArray("SKAdNetworkItems");
            var have = new System.Collections.Generic.HashSet<string>();
            foreach (var e in arr.values)
                if (e is PlistElementDict d && d["SKAdNetworkIdentifier"] is PlistElementString v) have.Add(v.value.ToLowerInvariant());
            int added = 0;
            foreach (var id in UnitySkan)
            {
                string full = id + ".skadnetwork";
                if (!have.Add(full)) continue;
                arr.AddDict().SetString("SKAdNetworkIdentifier", full);
                added++;
            }
            UnityEngine.Debug.Log("[KatKat] SKAdNetwork: " + added + " Unity kimliği eklendi, toplam " + arr.values.Count);
        }
    }
}
#endif
