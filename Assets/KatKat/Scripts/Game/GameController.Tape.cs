using System.Collections.Generic;
using KatKat.Levels;
using KatKat.UI;
using KatKat.Meta;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-22 "Bant Kurtarma" prototipi (kullanıcı: "chatgpt de "bant çöz" sohbetine eriş ... görev dağılımı yap o tasarımcı analist
    /// sen yazılımcısın. Sonra 10 bölüm oluştur test menüsüne koy"). Kurallar ve L01–L10 ChatGPT Tasarım Belgesi V0.1'den birebir
    /// (Resources/Tape/Levels.json). Yalnız Test listesinde; ana oyun ve oyuncu kaydı etkilenmez (yalnız tamamlandı işareti).
    /// </summary>
    public sealed partial class GameController
    {
        public const int TapeSlot = PlatformSlot + PlatformLevels; // 2026-12-25: Cam/Gelgit/Soyma/Yapı 56 kaldırıldı
        public const int TapeCount = 500;
        public const int TapePack = 100;

        /// <summary>ChatGPT yol haritası V2 (2026-12-23 onaylı): paket adı, yeni canlı ve ana mekanik.</summary>
        public static readonly string[] TapePackTitles =
        {
            "İlk Kurtarmalar", "Renkli Katmanlar", "Donmuş Şeritler", "Kesik Şeritler", "İki Yön",
            "Yapışkan Dalgalar", "Renk Zincirleri", "Gizli Kıvrımlar", "Derin Katmanlar", "Büyük Kurtarma",
        };

        public static readonly string[] TapePackIntros =
        {
            "Temel soyma ve zincir · penguen, fok",
            "Çift katlı bant · palyaço balığı",
            "Buzlu bant · deniz papağanı",
            "Delikli bant · denizatı",
            "Çift yönlü bant · yavru balina",
            "Yapışkan kenar · yunus",
            "Renk geçişli bant · balon balığı",
            "İçe kıvrılmış bant · aksolotl",
            "Birleşik bant özellikleri · ahtapot",
            "Ustalık bulmacaları · manta",
        };

        private int TapeLevelCount => Mathf.Min(TapeCount, TapeStage.Levels.Count);

        private void ShowTapePacks()
        {
            var items = new List<MenuView.TrialItem>();
            int have = TapeLevelCount;
            for (int p = 0; p < TapeCount / TapePack; p++)
            {
                int a = p * TapePack + 1, b = (p + 1) * TapePack;
                int done = 0, made = 0;
                for (int k = a; k <= b; k++)
                {
                    if (k > have) break;
                    made++;
                    if (_save.Data.meta.trialDone.Contains(TapeId(k) + "#v1")) done++;
                }
                items.Add(new MenuView.TrialItem
                {
                    Index = -(p + 1), Num = "", Title = $"{TapePackTitles[p]} · {a}–{b}",
                    Intro = made == 0 ? "Hazırlanıyor" : TapePackIntros[p] + $" · {done}/{made}",
                    Rules = new List<string>(), Done = made > 0 && done == made, Boss = p == TapeCount / TapePack - 1,
                });
            }
            _menu.CloseTrials();
            _menu.TapeListTitle = "Bölgeler";
            _menu.TapeListSub = $"{TapeCount} bölüm · {TapeCount / TapePack} bölge. Bir bölgeye dokun, bölümünü seç.";
            _menu.ShowTrials(items, idx => { if (idx < 0) ShowTapePack(-idx - 1); });
        }

        private void ShowTapePack(int p)
        {
            var items = new List<MenuView.TrialItem>
            {
                new MenuView.TrialItem { Index = -1000, Num = "", Title = "‹ Bölgeler", Intro = $"{TapePackTitles[p]} · {p * TapePack + 1}–{(p + 1) * TapePack}", Rules = new List<string>() },
            };
            int have = TapeLevelCount;
            for (int k = p * TapePack + 1; k <= (p + 1) * TapePack && k <= have; k++)
            {
                var lv = TapeStage.Levels[k - 1];
                items.Add(new MenuView.TrialItem
                {
                    Index = TapeSlot + k - 1, Num = k.ToString(), Title = "Bölüm " + k,
                    Intro = $"{lv.Tapes.Count} bant · {lv.Animals.Count} canlı" + (lv.Limited ? $" · {lv.Moves} hamle" : ""),
                    Rules = new List<string>(), Done = _save.Data.meta.trialDone.Contains(TapeId(k) + "#v1"), Boss = k % TapePack == 0,
                });
            }
            _menu.CloseTrials();
            _menu.TapeListTitle = TapePackTitles[p];
            _menu.TapeListSub = "Geçtiğin bölümleri yeniden oynayabilirsin.";
            _menu.ShowTrials(items, idx => { if (idx == -1000) ShowTapePacks(); else if (idx >= 0) StartV1(idx); });
        }

        // ---- Ana sayfa: Saten Denizler haritası (MAP-01, 2026-12-24) --------------------------------------------------------------
        private TapeHomeBase _tapeMap; // 2026-12-31 Kurtarma Merkezi (RescueHome); öncesi 2026-12-25 Kurtarma Panosu (ChatGPT, yapımcı onayı)
        private bool _tapeFromMap;

        /// <summary>İlk bitirilmemiş bölüm (hepsi bitmişse son bölüm).</summary>
        private int TapeCurrent()
        {
            int have = TapeLevelCount;
            for (int k = 1; k <= have; k++) if (!_save.Data.meta.trialDone.Contains(TapeId(k) + "#v1")) return k;
            return Mathf.Max(1, have);
        }

        private void ShowTapeMap()
        {
            if (TapeIsMain) { ShowLevels(); return; } // ShowLevels bant haritasını kurar
            if (_menu != null && !_menu.IsMapShown) ShowLevels(); // üst kabuk menünün harita sayfasından gelir
            ShowTapeMapAt(TapeCurrent());
        }

        /// <summary>
        /// 2026-12-25 ana sayfa "Saten" (ChatGPT paketi, SatinHome): menünün harita sayfası gizlenir (küre, sekmeler, ip menüler),
        /// üstüne tam ekran saten bant panosu kurulur. Kalp, SB Gold kayıttan; OYNA güncel bölüm; tamamlanan bölüme dokunuş tekrar.
        /// </summary>
        /// <summary>Okyanus panosunda ana sayfa açılınca oynanacak son zafer (N); oturumluk, kayda yazılmaz.</summary>
        private int _panoPending = -1;

        /// <summary>Ardışık ilk geçilmiş bölüm sayısı.</summary>
        private int TapeStreak()
        {
            int have = TapeLevelCount, k = 0;
            while (k < have && _save.Data.meta.trialDone.Contains(TapeId(k + 1) + "#v1")) k++;
            return k;
        }

        private void ShowTapeMapAt(int current)
        {
            TapeMapKill();
            RectTransform host = null;
            if (_menu != null && _menu.TapeHomeHost(SatinHome.RegionNames[0], "") != null) host = _menu.TapeOverlayHost();
            if (RescueHomeOn)
            {
                _panoPending = -1;
                ShowRescueAt(host ? host : (RectTransform)_hud.transform, current);
                Telemetry.SetMode("tape", "map");
                if (!_chest && !((RescueHome)_tapeMap).AskOpen) TryDailyChest(); // KUR ile gelindiyse sandık kurulumdan sonra
                return;
            }
            var m = _save.Data.meta; long now = HeartNow;
            var pano = SatinPanoHome.Create(host ? host : (RectTransform)_hud.transform, new SatinHome.Info
            {
                Current = current, Total = TapeLevelCount, Gold = m.ingots,
                Hearts = Hearts.Count(m, now), HeartsMax = Hearts.Max, HeartSeconds = (int)Hearts.SecondsToNext(m, now),
                UnlimitedSeconds = (int)Hearts.UnlimitedSeconds(m, now),
                IsDone = k => _save.Data.meta.trialDone.Contains(TapeId(k) + "#v1"),
                Rescued = _tapeMapAllResidents ? null : TapeRescuedByKind(),
                AquaGold = _tapeMapAllResidents ? _tapeMapAquaGoldForTest : AquaGoldWaiting(),
                PanoAnimate = _tapeMapAllResidents ? _panoTestAnim : _panoPending == TapeStreak() ? _panoPending : 0,
            });
            _panoPending = -1; // bir kez tüketilir; eşleşmeyen bekleyen atılır
            _tapeMap = pano;
            pano.Sfx = name => { if (!_sound.PlayV18(name, 0f, 0.8f)) _sound.PlayV17(name, 0f, 0.8f); };
            pano.Play = TapePlay;
            pano.Aquarium = ShowAquarium;
            pano.Regions = () => { TapeMapKill(); _tapeFromMap = false; ShowTapeRegions(); };
            pano.Shop = ShowShop;
            pano.Settings = ShowSettings;
            pano.HeartsPressed = () => ShowHeartsCard(null);
            Telemetry.SetMode("tape", "map");
            if (!_chest) TryDailyChest();
        }

        /// <summary>Yakalama: güncel bölüm zorlanmış harita.</summary>
        public void ShowTapeMapForTest(int current) { _tapeMapAllResidents = true; _mapTest = Mathf.Max(0, current - 1); ShowLevels(); ShowTapeMapAt(current); }
        private bool _tapeMapAllResidents; // yakalama: bölge canlısı kurtarılmış sayılır
        private int _panoTestAnim;
        /// <summary>Yakalama: panoyu güncel bölümle kur; animate ise son zafer (current-1) oynatılır.</summary>
        public void ShowTapeMapPanoForTest(int current, bool animate) { _panoTestAnim = animate ? current - 1 : 0; ShowTapeMapForTest(current); _panoTestAnim = 0; }
        private int _tapeMapAquaGoldForTest = 15; // yakalama: akvaryum rozeti görünsün
        public TapeHomeBase TapeMapForTest => _tapeMap;

        private void TapeMapKill()
        {
            if (_tapeMap) { _tapeMap.gameObject.SetActive(false); if (Application.isPlaying) Destroy(_tapeMap.gameObject); else DestroyImmediate(_tapeMap.gameObject); }
            _tapeMap = null;
            if (_menu != null) _menu.TapeHomeClear();
        }

        private TapeStage _tape;
        public TapeStage TapeStageForTest => _tape;

        private static string TapeId(int n) => $"tape_{n:00}";

        /// <summary>Oyun içinden çıkınca oynanan bölümün paketine dönülür.</summary>
        private int _tapePackBack = -1;

        private LevelData TapeTrial(int i)
        {
            int k = i - TapeSlot + 1;
            if (k < 1 || k > TapeCount) return null;
            return new LevelData { Id = TapeId(k), TrialType = "tape", Title = "Bant Kurtarma · Bölüm " + k };
        }

        private void StartTape(int i)
        {
            PlatformKill();
            TapeKill();
            _trialIndex = i;
            _v1Slot = i;
            _menu.Hide();
            _music.Silence();
            _hud.HidePanel();
            _tape = TapeStage.Create((RectTransform)_hud.transform, i - TapeSlot + 1);
            _tape.Sound = (name, st, v) => { if (!_sound.PlayV18(name, st, v)) _sound.PlayV17(name, st, v); };
            _tape.Haptic = k => { if (k <= 0) Haptics.Light(); else if (k == 1) Haptics.Medium(); else Haptics.Strong(); };
            _tape.Won = id =>
            {
                string key = TapeId(id) + "#v1";
                bool first = !_save.Data.meta.trialDone.Contains(key);
                int before = TapeStreak();
                int runStars = RescueScore(id, _tape.ScoreRun(), first);
                if (first) { _save.Data.meta.trialDone.Add(key); }
                _save.Save();
                // Okyanus panosu: yalnız ilerlemeyi tam bir artıran yeni ilk zafer kutlanır (tekrar, kayıp, reklam, dönüş değil).
                int after = TapeStreak();
                bool step = first && after == before + 1;
                // 1–4. adım kutlama penceresindeki küçük panoda oynar; ana sayfaya yalnız 5. zaferin büyük kurtarması taşınır.
                if (step && !RescueHomeOn) { _panoPending = after % 5 == 0 ? after : -1; _tape.RescueNext = after % 5 == 0; }
                if (!RescueHomeOn) { _tape.PanoN = after; _tape.PanoNew = step; }
                TapeLogEnd(id, true, first);
                if (_save.Data.meta.tapeLossLevel == id) _save.Data.meta.tapeLossLevel = _save.Data.meta.tapeLossCount = 0;
                TapeMarkWin(id, first);
                RescueWinInfo(_tape, runStars, first);
            };
            WireTapeMain(_tape);
            _tape.ApplyHelp();
            TapeLogStart(i - TapeSlot + 1);
            _tapePackBack = (i - TapeSlot) / TapePack;
            _tape.Exit = () =>
            {
                void Go() { TapeKill(); ShowLevels(); if (TapeIsMain) return; if (_tapeFromMap) ShowTapeMap(); else if (_tapePackBack >= 0) ShowTapePack(_tapePackBack); else ShowSet(); }
                if (_mapConfirm) Go(); else TapeAfterWin(Go); // KUR ile çıkıldıysa sırası gelen reklam OYNA'ya kalır, kurulumu bölmez
            };
            Telemetry.SetMode("tape", "board");
        }

        private void TapeKill()
        {
            if (_tape != null) { _tape.gameObject.SetActive(false); if (Application.isPlaying) Destroy(_tape.gameObject); else DestroyImmediate(_tape.gameObject); }
            _tape = null;
        }
    }
}
