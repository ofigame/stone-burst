using System.Collections.Generic;
using KatKat.Core;
using KatKat.UI;

namespace KatKat.Game
{
    /// <summary>
    /// Master V2 kaydırma modu girişi (A1, 2026-12-11). <see cref="SwipeMode.On"/> kapalıyken hiçbir şey yapmaz; oyun bugünkü
    /// akışla açılır. Açıkken haritadan seçilen bölüm yeni oyun ekranında açılır. A1 statik ekrandır: kural, kalp, hamle ve
    /// kayıt değişmez; çıkışta harita döner.
    /// </summary>
    public sealed partial class GameController
    {
        private SwipeScreen _swipe;

        public SwipeScreen Swipe => _swipe;

        /// <summary>Bayrak açıksa bölümü yeni ekranda açar ve true döner.</summary>
        private bool SwipeTryOpen(int index)
        {
            if (!SwipeMode.On) return false;
            OpenSwipe(index);
            return true;
        }

        public void OpenSwipe(int index)
        {
            if (_swipe == null)
            {
                _swipe = SwipeScreen.Create(_cam, transform);
                _swipe.GetSound = () => _save.Data.sound;
                _swipe.GetVibration = () => _save.Data.vibration;
                _swipe.SetSound = v => { _save.Data.sound = v; _sound.Enabled = v; _music.Enabled = v; _save.Save(); };
                _swipe.SetVibration = v => { _save.Data.vibration = v; Haptics.Enabled = v; _save.Save(); };
                _swipe.Sfx = n => { if (!_sound.PlayV17(n)) KatKat.UI.Vr1Proto.Play(n); };
                _swipe.ExitConfirmed += () => { _swipe.Hide(); ShowLevels(); };
            }
            _menu.Hide();
            _music.Leave();
            _hud.HidePanel();
            _swipe.Show(SwipeA1Level(index + 1));
        }

        /// <summary>
        /// A1 görünüm verisi: FIRST30 1. bölüm (D8: 7 sütun × 6 satır, R ve T toplama 6+6, 12 hamle aday). Izgara tohumlu ve
        /// hazır eşleşmesiz; gerçek bölüm verisi ve kurallar A2'de. Güçlendiricilerde iki dolu, iki kilitli yuva gösterilir.
        /// </summary>
        public static SwipeScreenData SwipeA1Level(int levelNumber) => new SwipeScreenData
        {
            LevelNumber = levelNumber,
            Moves = 12,
            Grid = SwipeSeedBoard.Generate(7, 6, "RWBT", 20261211),
            Goals = new List<(char, int)> { ('R', 6), ('T', 6) },
            Progress = 0.4f,
            Boosters = new[] { 3, 1, -1, -1 },
        };
    }
}
