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

        public static bool Allowed => Application.isEditor || Debug.isDebugBuild;

        public static bool On => Allowed && (Override ?? PlayerPrefs.GetInt(PrefKey, 0) == 1);

        public static void Set(bool on)
        {
            PlayerPrefs.SetInt(PrefKey, on ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
