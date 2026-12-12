using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Master V2 kaydırma modu bayrağı (DECISIONS D1: <c>newSwipeMode</c>, varsayılan kapalı). Kapalıyken oyun bugünkü blok
    /// indirme akışıyla birebir çalışır. Yalnız editörde ve geliştirme derlemesinde açılabilir; yayın derlemesinde her zaman
    /// kapalıdır (prototip görseller yalnız geliştirme sürümünde, D9).
    /// </summary>
    public static class SwipeMode
    {
        public const string PrefKey = "KatKat.newSwipeMode";

        /// <summary>Testler ve ekran yakalama için zorlama; null ise kayıtlı tercih.</summary>
        public static bool? Override;

#if KATKAT_TEST_GOLD
        // iOS test yapısı ("Sınırsız SB Gold", App Store'a gönderilmez; kullanıcı 2026-12-12: "iOS gönder test edeyim"): mod izinli
        // ve varsayılan açık. Mağaza yapısında bu blok derlenmez.
        public static bool Allowed => true;
        private const int Default = 1;
#else
        public static bool Allowed => Application.isEditor || Debug.isDebugBuild;
        private const int Default = 0;
#endif

        public static bool On => Allowed && (Override ?? PlayerPrefs.GetInt(PrefKey, Default) == 1);

        public static void Set(bool on)
        {
            PlayerPrefs.SetInt(PrefKey, on ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
