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
        private string _swipeAttemptId = "";

        // ---- A5 ödül ve harita (07_REWARDS) --------------------------------------------------------------------------------

        /// <summary>Kaydırma modunda açılmış en yüksek bölüm indeksi (0 tabanlı).</summary>
        private int SwipeHighest => Mathf.Max(0, _save.Data.meta.swipe.NextLevel - 1);
        private bool SwipeDone(int index) => _save.Data.meta.swipe.IsDone(index + 1);

        /// <summary>
        /// Kazanım: ödül hesaplanır ve tek seferde yazılır, kayıt hemen diske gider (kayıt önce, animasyon sonra). Aynı deneme
        /// ikinci kez bildirilirse ödeme yok. Hazine hedefi nesne başına altın (yalnız ilk kazanma).
        /// </summary>
        private SwipeWinReward SwipeWon(SwEngine e)
        {
            if (_swipeTest) return new SwipeWinReward(); // aile testi: ödül, yıldız ve kayıt yok (K2)
            SwipeEnd(e, true, false);
            int level = _swipeIndex + 1;
            int treasures = 0;
            foreach (var g in e.Level.Goals) if (g.Kind == SwGoalKind.Chest) treasures += g.Target;
            foreach (var ph in e.Level.Phases) foreach (var g in ph.Goals) if (g.Kind == SwGoalKind.Chest) treasures += g.Target;
            var r = KatKat.Meta.SwipeRewards.Grant(_save.Data.meta, level, e.Stars, treasures, _swipeAttemptId);
            if (r.Applied) _save.Save();
            return new SwipeWinReward { Has = r.Applied, FirstWin = r.FirstWin, Milestone = r.Milestone, Chest = r.Chest, Gold = r.Gold, ChestGold = r.ChestGold, ChestHammer = r.ChestHammer };
        }

        /// <summary>Haritada bekleyen kazanım sunumlarını sırayla oynatır; her biri bitince kayıttan düşülür.</summary>
        private void SwipeAfterMap()
        {
            if (!SwipeMode.On || _menu == null) return;
            var pend = _save.Data.meta.swipe.pending;
            if (pend.Count == 0) return;
            var p = pend[0];
            int later = 0; // sonraki bekleyen sunumların altını: sayaç bu sunumun payına kadar sayar
            for (int i = 1; i < pend.Count; i++) later += pend[i].gold + pend[i].chestGold;
            _menu.PlaySwipeReward(p.level - 1, p.stars, p.starsBefore, p.gold + p.chestGold, p.firstWin, _save.Data.meta.ingots - later, _save.Data.reducedMotion, () =>
            {
                KatKat.Meta.SwipeRewards.Presented(_save.Data.meta, p.key);
                _save.Save();
                SwipeAfterMap();
            });
        }

        public SwipeScreen Swipe => _swipe;

        /// <summary>Bayrak açıksa bölümü yeni ekranda açar ve true döner.</summary>
        private bool SwipeTryOpen(int index)
        {
            if (!SwipeMode.On) return false;
            _swipeTest = false;
            OpenSwipe(index);
            return true;
        }

        // ---- Level Art aile test bölümleri (K2, kullanıcı 2026-12-12) --------------------------------------------------------

        /// <summary>15 aile 1101–1115 (paket sırası). Yalnız Test listesinden açılır; dünya haritası ilerlemesi, yıldız, ödül,
        /// deneme sayacı ve oyuncu hunisi olayları yazılmaz. Onaydan sonra katalog bantlarına dağıtılır.</summary>
        public const int FamilyBase = 1101;
        public static readonly string[] FamilyCodes = { "C01", "W01", "W02", "W03", "W04", "I01", "L01", "S01", "G01", "E01", "K01", "T01", "P01", "B01", "M01" };

        private bool _swipeTest;

        /// <summary>Açık kaydırma bölümü aile testi mi (kayda yazılmaz).</summary>
        public bool InSwipeTest => _swipeTest;

        /// <summary>Test listesinden aile bölümü (levelNumber 1101–1115).</summary>
        public void OpenSwipeTest(int levelNumber)
        {
            _swipeTest = true;
            OpenSwipe(levelNumber - 1);
        }

        /// <summary>Var olan aile bölümleri (dosyası olanlar): (bölüm no, kod, başlık).</summary>
        public static List<(int Level, string Code, string Title)> SwipeFamilies()
        {
            var list = new List<(int, string, string)>();
            for (int i = 0; i < FamilyCodes.Length; i++)
            {
                var lv = LoadSwipeLevel(FamilyBase + i);
                if (lv != null) list.Add((FamilyBase + i, FamilyCodes[i], lv.Title));
            }
            return list;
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
                _swipe.ExitConfirmed += () => { SwipeQuit(); _swipe.Hide(); ShowLevels(); if (_swipeTest) ShowPilots(); };
                _swipe.Lost = SwipeLost;
                // A2: kayıt, kalp ve ödül değişmez (ödül/kayıt A5). Kazanınca harita; kaybedince aynı bölüm yeni denemeyle.
                _swipe.WinContinue += () => { _swipe.Hide(); ShowLevels(); if (_swipeTest) ShowPilots(); };
                _swipe.Retry += () => { _swipeAttempt++; OpenSwipeAttempt(_swipeIndex); };
                _swipe.Won = SwipeWon;
                _swipe.GetReducedMotion = () => _save.Data.reducedMotion;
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
            _swipeAttemptId = System.Guid.NewGuid().ToString("N").Substring(0, 12); // kazanım işlem kimliği (deneme başına)
            var lv = LoadSwipeLevel(index + 1);
            _swipe.Show(lv != null ? SwipeData(lv, _swipeAttempt) : SwipeA1Level(index + 1));
            if (lv == null || _swipeTest) return; // aile testi: deneme sayacı, kayıt ve huni olayı yok
            var sw = _save.Data.meta.swipe;
            int tries = sw.CountTry(index + 1);
            _save.Save();
            GameAnalytics.Log("swipe_level_start", ("level_number", index + 1), ("attempt", tries),
                ("first_attempt", tries == 1 && !sw.IsDone(index + 1) ? 1 : 0), ("move_limit", lv.Moves));
        }

        // ---- A6 oyuncu hunisi (17_ACCEPTANCE): başlangıç → kazanma / kaybetme / çıkış; kişisel veri yok ---------------------

        private void SwipeEnd(SwEngine e, bool success, bool quit)
        {
            int left = 0; foreach (var g in e.Goals) left += g.Remaining;
            GameAnalytics.Log(quit ? "swipe_level_quit" : "swipe_level_end", ("level_number", e.Level.Id), ("success", success ? 1 : 0),
                ("attempt", _save.Data.meta.swipe.TriesFor(e.Level.Id)), ("moves_used", e.Level.Moves - e.MovesLeft), ("move_limit", e.Level.Moves),
                ("stars", success ? e.Stars : 0), ("goals_left", left), ("phase", e.Phase));
        }

        private void SwipeLost(SwEngine e) { if (!_swipeTest) SwipeEnd(e, false, false); }

        private void SwipeQuit()
        {
            if (_swipeTest) return;
            var e = _swipe?.Engine;
            if (e != null && e.Result == SwResult.Playing && e.Turns > 0) SwipeEnd(e, false, true);
        }

        /// <summary>A4 fizik prototipleri (su, su rotası, kum, lav, portal, iki aşama); geliştirme sürümünde 1001–1006 (1–1000 kaydırma bölümleri).</summary>
        public static readonly string[] SwipeProtos = { "proto_water", "proto_route", "proto_sand", "proto_lava", "proto_portal", "proto_phase" };

        /// <summary>Kaydırma modu bölüm dosyası (Resources/SwipeLevels/level_NNN.txt); yoksa null (A2'de 1–3 var).</summary>
        public static SwLevel LoadSwipeLevel(int levelNumber)
        {
            var ta = Resources.Load<TextAsset>($"SwipeLevels/level_{levelNumber:000}");
            // A4 fizik prototipleri: yalnız geliştirme sürümünde 1001–1006. sıraya bağlanır (1–1000 bölüm dosyaları A6/A7).
            if (ta == null && (Debug.isDebugBuild || Application.isEditor) && levelNumber >= 1001 && levelNumber < 1001 + SwipeProtos.Length)
                ta = Resources.Load<TextAsset>("SwipeLevels/" + SwipeProtos[levelNumber - 1001]);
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
                Boosters = new[] { 3, 2, 2, 2 }, // kullanıcı 2026-12-13: dördü de işlevsel (prizma ve swap açık)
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
