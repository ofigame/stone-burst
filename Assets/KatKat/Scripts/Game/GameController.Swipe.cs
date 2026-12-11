using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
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
        private int _swipeIndex = -1, _swipeAttempt;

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
                _swipe.Sfx = n => { if (!_sound.PlayV18(n) && !_sound.PlayV17(n)) KatKat.UI.Vr1Proto.Play(n); };
                _swipe.ExitConfirmed += () => { _swipe.Hide(); ShowLevels(); };
                // A2: kayıt, kalp ve ödül değişmez (ödül/kayıt A5). Kazanınca harita; kaybedince aynı bölüm yeni denemeyle.
                _swipe.WinContinue += () => { _swipe.Hide(); ShowLevels(); };
                _swipe.Retry += () => { _swipeAttempt++; OpenSwipeAttempt(_swipeIndex); };
            }
            _swipeAttempt = index == _swipeIndex ? _swipeAttempt + 1 : 0;
            _swipeIndex = index;
            _menu.Hide();
            _music.Leave();
            _hud.HidePanel();
            OpenSwipeAttempt(index);
        }

        private void OpenSwipeAttempt(int index)
        {
            var lv = LoadSwipeLevel(index + 1);
            _swipe.Show(lv != null ? SwipeData(lv, _swipeAttempt) : SwipeA1Level(index + 1));
        }

        /// <summary>A4 fizik prototipleri (su, su rotası, kum, lav, portal, iki aşama); geliştirme sürümünde 11–16.</summary>
        public static readonly string[] SwipeProtos = { "proto_water", "proto_route", "proto_sand", "proto_lava", "proto_portal", "proto_phase" };

        /// <summary>Kaydırma modu bölüm dosyası (Resources/SwipeLevels/level_NNN.txt); yoksa null (A2'de 1–3 var).</summary>
        public static SwLevel LoadSwipeLevel(int levelNumber)
        {
            var ta = Resources.Load<TextAsset>($"SwipeLevels/level_{levelNumber:000}");
            // A4 fizik prototipleri: yalnız geliştirme sürümünde 11–16. sıraya bağlanır (nihai 11–30 bölümleri A6).
            if (ta == null && (Debug.isDebugBuild || Application.isEditor) && levelNumber >= 11 && levelNumber < 11 + SwipeProtos.Length)
                ta = Resources.Load<TextAsset>("SwipeLevels/" + SwipeProtos[levelNumber - 11]);
            if (ta == null) return null;
            try { return SwLevelParser.Parse(ta.text); }
            catch (System.Exception e) { Debug.LogError($"[SwipeA2] Bölüm {levelNumber} okunamadı: {e.Message}"); return null; }
        }

        /// <summary>Motorlu ekran verisi. Hedeflerde 'k' = ahşap kasa.</summary>
        public static SwipeScreenData SwipeData(SwLevel lv, int attempt)
        {
            var e = new SwEngine(lv, attempt);
            var grid = new char[e.Rows, e.Cols];
            for (int r = 0; r < e.Rows; r++)
                for (int c = 0; c < e.Cols; c++)
                    grid[r, c] = e.Cells[r, c].HasStone ? e.Cells[r, c].Color : '.';
            var goals = new List<(char, int)>();
            foreach (var g in e.Goals) goals.Add((KatKat.UI.SwipeScreen.GoalChar(g), g.Target));
            return new SwipeScreenData
            {
                LevelNumber = lv.Id,
                Moves = lv.Moves,
                Grid = grid,
                Goals = goals,
                Progress = 0f,
                Boosters = new[] { 3, 1, -1, -1 },
                Engine = e,
            };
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
