using System.Collections;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>Açılışta güncelleme denetimi (2026-11-29): yeni sürüm varsa haritada, başka pencere yokken bir kez sorulur.</summary>
    public sealed partial class GameController
    {
        private static bool _updateChecked;

        /// <summary>Testler: süreç başına bir kez kuralını sıfırlar.</summary>
        public static void ResetUpdateCheckForTest() => _updateChecked = false;

        private IEnumerator UpdateCheckFlow()
        {
            if (_updateChecked || (!AppUpdate.Supported && AppUpdate.FakeStoreUrl == null)) yield break;
            _updateChecked = true;
            string url = null;
            yield return AppUpdate.Check(u => url = u);
            if (string.IsNullOrEmpty(url)) yield break;
            // Haritada ve başka pencere açık değilken (bölüm sırasında araya girmez).
            while (_menu == null || !_menu.IsMapShown || !_menu.NoModalShown)
                yield return new WaitForSecondsRealtime(0.5f);
            _menu.ShowUpdatePrompt(() => AppUpdate.OpenStore(url));
        }
    }
}
