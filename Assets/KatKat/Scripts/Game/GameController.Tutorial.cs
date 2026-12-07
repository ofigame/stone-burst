using System;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Levels;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Öğretici turlar (kullanıcı: "tur şeklinde olsun, ilk bölümlerde oyuncuyu direkt yönlendirerek oynatsın; bölümler
    /// ilerledikçe yeni bir özellik gelmişse ona da öğretici koyalım; odak yer açık, diğer taraflar karartılmış").
    ///   • Bölüm 1–3 (v14): kayıtlı çözüm adım adım gösterilir; oyuncu yalnızca gösterilen gruba dokunabilir.
    ///   • Bölüm 1: dokun-soy ve katlar; ilk hamleden sonra hedef kartı ve hamle sayacı tanıtılır.
    ///   • Bölüm 2: roket doğar → tepsi → kullanım iki adımda. Bölüm 3: Altın Rulo. Bölüm 8: biriktirme.
    ///   • Her mekaniğin ilk çıktığı bölüm (v14 vitrini: 3–5): o mekanikli ilk hücre açık, kısa açıklama.
    /// Bilgi adımı ekrana dokununca geçer. Tur bölüm kazanılınca bir daha gösterilmez (PlayerPrefs).
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Toplu kipte (testler, yakalamalar) tur kapalı; yakalama aracı açabilir.</summary>
        public static bool? ToursOverride;

        /// <summary>Yakalama aracı: "gösterildi" kaydını yok say.</summary>
        public static bool TourIgnoreSaved;

        private sealed class TourInfo
        {
            public string Key;
            public Func<Rect?> Hole;
        }

        private TutorialOverlay _tourOverlay;
        private readonly List<TourInfo> _tourQueue = new List<TourInfo>();
        private readonly Dictionary<int, string> _guideText = new Dictionary<int, string>();
        private int _tourCursor, _guideUntil;
        private int _tourStepLogged = -1; // 2026-12-02 tutorial_step_start bir kez
        private bool _tourOn, _tourInfoShowing, _tourRetry;
        /// <summary>Süreli (su/torba) bölümde yönlendirme: bitince "sıra sende" uyarısı bir kez.</summary>
        private bool _guideTimed, _guideEndShown;

        /// <summary>Süreli bölümde sayaç durur: yönlendirme, bilgi adımı ya da zorunlu özel taş kullanımı sürerken.</summary>
        private bool TourHoldsTimer => _tourOn && (Guiding || _tourInfoShowing || _coachUse != null || _featureSendShowing);

        /// <summary>2026-12-02 (kullanıcı: "sonradan gelen yenilikler öğreticiyle tek seferlik öğretsin tüm bölümü oynatmasın. örneğin
        /// su bölümünde direkt sulu taşı öğretsin kovayı göndermeyi öğretsin. torba bölümündede aynı şekilde"): ilk su/torba bölümünde
        /// başta bilgi adımı, kova/torba ilk dolunca yalnız gönderim yönlendirilir; sonra oyun oyuncuda.</summary>
        private bool _featureSendPending, _featureSendShowing;

        private bool FeatureSendDue
        {
            get
            {
                if (!_featureSendPending || _session == null) return false;
                var s = _session.State;
                if (WaterLevel) return s.WaterCap > 0 && s.WaterHave >= s.WaterCap;
                if (BucketLevel) return s.Bucket != null && s.Bucket.Active && s.Bucket.Need > 0 && s.Bucket.Have >= s.Bucket.Need;
                return false;
            }
        }

        /// <summary>Bu bölüm katalogdaki ilk su (water) / ilk torba (bag) bölümü mü.</summary>
        private bool FirstFeatureLevel(int index, bool water)
        {
            if (_catalog == null || index < 0 || index >= _catalog.Count) return false;
            for (int i = 0; i < index; i++)
            {
                var d = _catalog.Levels[i];
                bool has = water ? d.Goals.Exists(g => g.Type == "fillWater") : d.Buckets.Count > 0;
                if (has) return false;
            }
            return true;
        }

        private Coord? FirstWaterCell()
        {
            var b = _session.State.Board;
            for (int y = b.Height - 1; y >= 0; y--)
            for (int x = 0; x < b.Width; x++)
                if (b[x, y].Active && b[x, y].Water > 0) return new Coord(x, y);
            return null;
        }

        /// <summary>Her kare: tur gösterilemediyse (pencere/menü açıktı) engel kalkınca yeniden dener.</summary>
        private void TourRetryTick()
        {
            if (!_tourRetry) return;
            if (!_tourOn || _session == null) { _tourRetry = false; return; }
            if (CurrentPhase != Phase.Idle || _hud.PanelOpen) return;
            TourShowCurrent();
        }
        private float _tourInfoSince;
        private int _tourSpecialSeen;

        private const string TourPrefPrefix = "katkat.tour.";

        public bool TourActive => _tourOn;
        /// <summary>Test: tur katmanı (yönlendirme halkası/bilgi) ekranda mı.</summary>
        public bool TourOverlayVisible => _tourOverlay != null && _tourOverlay.Visible;
        public bool TourInfoShowing => _tourOn && _tourInfoShowing;

        /// <summary>Yakalama aracı: bilgi adımına dokunmuş gibi geç.</summary>
        public void TourTapForCapture()
        {
            if (!_tourOn || !_tourInfoShowing || _tourQueue.Count == 0) return;
            _tourQueue.RemoveAt(0);
            _tourInfoShowing = false;
            TourShowCurrent();
        }

        public void ShowSettingsForCapture() => ShowSettings();
        public void ShowLostForCapture() { SetPhase(Phase.Ended); ShowLost(GameStatus.LostOutOfMoves); }
        public void ShowLostForCapture(GameStatus status) { SetPhase(Phase.Ended); ShowLost(status); }
        private bool Guiding => _tourOn && _level != null && _tourCursor < _guideUntil && _tourCursor < _level.Solution.Count;

        private TutorialOverlay TourOverlay
        {
            get
            {
                if (_tourOverlay == null) _tourOverlay = TutorialOverlay.Create((RectTransform)_hud.transform);
                return _tourOverlay;
            }
        }

        private void TourBegin(int index)
        {
            _tourQueue.Clear();
            _guideText.Clear();
            _tourCursor = 0;
            _tourStepLogged = -1;
            _guideUntil = 0;
            _tourSpecialSeen = 0;
            _tourInfoShowing = false;
            _guideTimed = false;
            _guideEndShown = false;
            _featureSendPending = _featureSendShowing = false;
            CoachReset();
            bool enabled = ToursOverride ?? !Application.isBatchMode;
            _tourOn = enabled && _level != null && (TourIgnoreSaved || PlayerPrefs.GetInt(TourPrefPrefix + _level.Id, 0) == 0) && Configure(index);
            if (!_tourOn) { HideTour(); return; }
            // Yalnız bilgi adımı olan tanıtımlar (mekanik, biriktirme) bir kez gösterilir: kaybedip yeniden
            // başlayınca tekrar çıkmaz. Yönlendirmeli bölümler (1, 2, 6, 9) kazanılınca kapanır.
            if (_guideUntil == 0 && !TourIgnoreSaved) { PlayerPrefs.SetInt(TourPrefPrefix + _level.Id, 1); PlayerPrefs.Save(); }
            _hintActive = false;
            RefreshHint();
        }

        /// <summary>Bölüme göre tur içeriği; tur yoksa false.</summary>
        private bool Configure(int index)
        {
            bool tour = true;
            switch (index)
            {
                // v14 (2026-11-16, docs/v14/PLAN.md "Ekran ve metin": "Öğretici turlar yeni bölümlere göre: 1 dokunuş; 2 roket ve
                // tepsi; 3 Altın Rulo"). Zincir dersi (eski 2. bölüm, tut.l2.domino) kaldırıldı. Turlar kayıtlı çözümü adım adım
                // yürütür: 2. bölümün çözümü ilk dokunuşta roket doğurup hemen tepsiden kullanır, 3. bölümünki Altın Rulo ile.
                // 2026-11-20 (kullanıcı: "Öğretici ilk 3 bölüm fazla geliyor sanki. İlk bölümde öğretsin sonra … 2 katmanlı
                // sınırlı renkte taşlarla başlayalım" → "uygulayalım"): yalnız 1. bölüm yönlendirmeli. Roket ve Altın Rulo
                // ayrı bölümde anlatılmaz; ilk oluştukları anda kısa bilgi (TourOnAccepted, oyuncu başına bir kez).
                // 2026-12-02 (danışman belgesi; Test listesinde denendi, kullanıcı: "gerçek oyuna uygula"): yalnız ilk hamle
                // yönlendirmeli; morlar soyulunca alttaki turkuazlar 6'lı grup olur, oyuncu bulup roketi kendisi kazanır.
                // 2026-12-02 (kullanıcı: "öğretici ilk bölümde 2 hamle göstersin"): ilk iki hamle yönlendirmeli.
                case 0: _guideUntil = 2; _guideText[0] = "tut.l1.tap"; _guideText[1] = "tut.next"; break;
                case 7: _tourQueue.Add(new TourInfo { Key = "tut.save", Hole = () => _hud.TrayRect() }); break; // biriktirme (ilk iki katlı gerçek bölüm)
                default: tour = false; break;
            }
            // 2026-12-01 (kullanıcı: "2inci bölümde takılanlar var ve anlamadıkları için bölümü geçemiyorlar. ilk 3 bölümü öğretici
            // yapalım. 1 ve ikinci bölüm şimdikiler olsun. 3. bölüm torba bölümü olsun"): 2 (su) ve 3 (torba) yönlendirmeli. Kayıtlı
            // çözüm ilk gönderime kadar (gönderim dahil) adım adım gösterilir; bu sırada süre durur, sonra oyun oyuncuya kalır.
            // 2026-12-02: yerine ilk su / ilk torba bölümünde tek seferlik özellik öğretimi (bölüm oynatılmaz; _featureSendPending).
            if (_level != null && _session != null && (WaterLevel || BucketLevel) && FirstFeatureLevel(index, WaterLevel))
            {
                if (WaterLevel)
                {
                    var at = FirstWaterCell();
                    _tourQueue.Add(new TourInfo { Key = "tut.water.tap", Hole = at.HasValue ? () => CellsRect(new[] { at.Value }) : (Func<Rect?>)null });
                }
                else _tourQueue.Add(new TourInfo { Key = "tut.bag.tap", Hole = () => _hud.BucketRect() });
                _featureSendPending = true;
                tour = true;
            }
            // Yeni mekanikler: katalogda ilk kez bu bölümde görünenlerin hepsi (v14 vitrini 3–5. bölümlerde birden çok
            // mekanik gösterir). Yönlendirmeli turda bilgi adımları yönlendirmeden önce gelir.
            foreach (var cap in NewCapabilities(index))
            {
                var at = FirstMechanicCell(cap);
                if (cap == "paint") _tourQueue.Add(new TourInfo { Key = "tut.mech.paint", Hole = () => _hud.PaintRect() });
                else _tourQueue.Add(new TourInfo { Key = "tut.mech." + cap, Hole = at.HasValue ? () => CellsRect(new[] { at.Value }) : (Func<Rect?>)null });
                tour = true;
            }
            return tour;
        }

        private static readonly string[] Mechanics = { "clip", "star", "ice", "colorLock", "envelope", "rotor", "sponge", "linkedClip", "gate", "paint", "gravel" };

        /// <summary>v14 vitrini (1–5. bölüm) bütün mekanikleri bir kez gösterir; takvimdeki gerçek tanıtım (ataç 21, yıldız 41…)
        /// vitrinden sonraki ilk bölümde yeniden çıkar ("vitrinden sonra gerçek tanıtım", docs/v14/PLAN.md).</summary>
        private const int ShowcaseLevels = 1; // 2026-11-20: vitrin yalnız 1. bölüm

        private List<string> NewCapabilities(int index)
        {
            var list = new List<string>();
            if (_catalog == null || index < 0 || index >= _catalog.Count || _catalog.Levels[index] != _level) return list;
            int from = index >= ShowcaseLevels ? ShowcaseLevels : 0;
            foreach (var cap in Mechanics)
            {
                if (!_level.Capabilities.Contains(cap)) continue;
                bool earlier = false;
                for (int i = from; i < index && !earlier; i++) earlier = _catalog.Levels[i].Capabilities.Contains(cap);
                if (!earlier) list.Add(cap);
            }
            return list;
        }

        private Coord? FirstMechanicCell(string cap)
        {
            var b = _session.State.Board;
            for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++)
            {
                var c = b[x, y];
                bool hit = cap switch
                {
                    "clip" => c.ClipHitsRemaining > 0 && c.LinkHits == 0,
                    "linkedClip" => c.LinkHits > 0,
                    "star" => c.HasBottomStar,
                    "ice" => c.IceHitsRemaining > 0,
                    "colorLock" => c.LockRemaining > 0,
                    "envelope" => c.HasEnvelope,
                    "rotor" => c.HasRotor,
                    "sponge" => c.SpongeNeed != 0,
                    "gate" => c.GateId > 0 || c.ButtonGate > 0,
                    "gravel" => c.Gravel,
                    _ => false,
                };
                if (hit) return new Coord(x, y);
            }
            return null;
        }

        // ---- Gösterim -----------------------------------------------------------------------------------

        /// <summary>Kararlı duruma her dönüşte (Idle) çağrılır: sıradaki bilgi ya da yönlendirme adımı.</summary>
        private void TourShowCurrent()
        {
            if (!_tourOn || _session == null || CurrentPhase != Phase.Idle || _hud.PanelOpen)
            {
                if (_tourOverlay != null && !_tourOn) HideTour();
                // 2026-12-01 (kullanıcı: "ilk bölümde öğretici yok"): yeni oyuncu açılışta doğrudan 1. bölüme girince bölüm hazır
                // olduğu karede açılış katmanı/pencere açıktı; tur bir daha denenmiyordu. Engel kalkınca Update yeniden dener.
                _tourRetry = _tourOn;
                return;
            }
            _tourRetry = false;
            if (_tourQueue.Count > 0)
            {
                var info = _tourQueue[0];
                _tourInfoShowing = true;
                _tourInfoSince = Time.unscaledTime;
                TourOverlay.Show(info.Hole?.Invoke(), Loc.T(info.Key), false, Loc.T("tut.continue"));
                TourOverlay.Root.GetComponent<CanvasGroup>().blocksRaycasts = true;
                EnsureBlocker();
                return;
            }
            _tourInfoShowing = false;
            if (_tourOverlay != null) _tourOverlay.Root.GetComponent<CanvasGroup>().blocksRaycasts = false;
            if (!Guiding)
            {
                if (_coachUse != null) { CoachShowUse(); return; } // 4–10: kazanılan roket/Prizma hemen kullandırılır
                if (FeatureSendDue)
                {
                    // Kova/torba ilk kez doldu: yalnız gönderim (süre durur, tahta kapalı).
                    _featureSendShowing = true;
                    TourOverlay.Show(WaterLevel ? _hud.WaterSendRect() : _hud.BucketRect(), Loc.T(WaterLevel ? "tut.water.send" : "tut.bag.send"), true, null);
                    return;
                }
                HideTour();
                if ((_guideTimed || _guideUntil <= 2) && !_guideEndShown && _guideUntil > 0 && _tourCursor >= _guideUntil)
                {
                    _guideEndShown = true;
                    _hud.ShowToast(Loc.T(_guideTimed ? "tut.yourturn" : "tut.v1.yourturn"), 3f);
                }
                if (_tourQueue.Count == 0 && _tourCursor >= Math.Min(_guideUntil, _level.Solution.Count)) _tourOn = _tourSpecialPending || _coachUse != null || _featureSendPending;
                return;
            }
            var step = _level.Solution[_tourCursor];
            if (_tourStepLogged != _tourCursor) { _tourStepLogged = _tourCursor; AnalyticsTutorialStart(_tourCursor); } // 2026-12-02
            string text = _guideText.TryGetValue(_tourCursor, out var k) ? Loc.T(k) : Loc.T("tut.next");
            switch (step.Type)
            {
                case "tap":
                {
                    var group = GroupFinder.Component(_session.State.Board, step.X, step.Y);
                    var cells = new List<Coord>();
                    foreach (var i in group) cells.Add(new Coord(_session.State.Board.X(i), _session.State.Board.Y(i)));
                    if (cells.Count == 0) cells.Add(new Coord(step.X, step.Y));
                    // Kutu içinde kalan grup dışı hücreler ayrıca karartılır (L/T şekilli gruplar).
                    int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
                    foreach (var c in cells) { x0 = Math.Min(x0, c.X); y0 = Math.Min(y0, c.Y); x1 = Math.Max(x1, c.X); y1 = Math.Max(y1, c.Y); }
                    var dims = new List<Rect>();
                    for (int yy = y0; yy <= y1; yy++)
                    for (int xx = x0; xx <= x1; xx++)
                    {
                        if (cells.Contains(new Coord(xx, yy))) continue;
                        var r = CellsRect(new[] { new Coord(xx, yy) });
                        if (r.HasValue) dims.Add(r.Value);
                    }
                    TourOverlay.Show(CellsRect(cells), text, true, null, dims);
                    break;
                }
                case "use":
                    if (_traySlot != step.Row)
                        TourOverlay.Show(_hud.TraySlotRect(step.Row), Loc.T("tut.use.slot"), true, null);
                    else
                        TourOverlay.Show(CellsRect(new[] { new Coord(step.X, step.Y) }), Loc.T("tut.use.cell"), true, null);
                    break;
                case "rotate":
                    TourOverlay.Show(CellsRect(new[] { new Coord(step.X, step.Y) }), Loc.T("tut.mech.rotor"), true, null);
                    break;
                case "send":
                    // Su kovasının "Gönder" düğmesi ya da torba (arayüz düğmesi; katman dokunuşu geçirir).
                    TourOverlay.Show(WaterLevel ? _hud.WaterSendRect() : _hud.BucketRect(), Loc.T(WaterLevel ? "tut.water.send" : "tut.bag.send"), true, null);
                    break;
                default:
                    // Rulo / boya adımları yönlendirilmez: tur burada serbest oyuna bırakır.
                    _guideUntil = _tourCursor;
                    HideTour();
                    break;
            }
        }

        // Bilgi adımında arayüz düğmeleri (duraklat, geri al, tepsi) çalışmasın: görünmez tam ekran engel.
        private void EnsureBlocker()
        {
            var root = TourOverlay.Root;
            if (root.Find("Blocker") != null) return;
            var img = UiFactory.Image("Blocker", root, null, Color.clear);
            UiFactory.Stretch(img.rectTransform);
            img.raycastTarget = true;
            img.transform.SetAsFirstSibling();
        }

        private void HideTour()
        {
            if (_tourOverlay != null) _tourOverlay.Hide();
            _tourInfoShowing = false;
        }

        // ---- Girdi kapısı -------------------------------------------------------------------------------

        /// <summary>Bilgi adımı açıkken herhangi bir dokunuş adımı geçer (UI üstü dahil). true: dokunuş tüketildi.</summary>
        private bool TourConsumesPress()
        {
            if (!_tourOn || !_tourInfoShowing) return false;
            bool pressed = Input.GetMouseButtonDown(0) || (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began);
            if (!pressed) return true; // bilgi açıkken başka girdi yok
            if (Time.unscaledTime - _tourInfoSince < 0.35f) return true; // yanlışlıkla hemen geçmesin
            _tourQueue.RemoveAt(0);
            _tourInfoShowing = false;
            _sound.Play(Sfx.Tap);
            TourShowCurrent();
            return true;
        }

        /// <summary>Su kovası / torba gönderimi: yönlendirmede yalnız sıradaki adım "send" ise.</summary>
        private bool TourAllowsSend()
        {
            if (!_tourOn) return true;
            if (_tourInfoShowing) return false;
            bool ok = Guiding ? _level.Solution[_tourCursor].Type == "send" : _coachUse == null; // özellik öğretiminde gönderim hep serbest
            if (!ok) NudgeTour();
            return ok;
        }

        private bool TourAllowsCell(int x, int y)
        {
            if (!_tourOn) return true;
            if (_tourInfoShowing) return false;
            if (!Guiding && _coachUse != null) return CoachAllowsCell(x, y);
            if (_featureSendShowing) { NudgeTour(); return false; } // önce gönder
            if (!Guiding) return true;
            var step = _level.Solution[_tourCursor];
            bool ok;
            if (step.Type == "tap")
            {
                var b = _session.State.Board;
                ok = b.InBounds(x, y) && GroupFinder.Component(b, step.X, step.Y).Contains(b.Index(x, y));
            }
            else if (step.Type == "use") ok = _traySlot == step.Row && x == step.X && y == step.Y;
            else ok = false;
            if (!ok) NudgeTour();
            return ok;
        }

        private bool TourAllowsSlot(int slot)
        {
            if (!_tourOn) return true;
            if (_tourInfoShowing) return false;
            if (!Guiding && _coachUse != null)
            {
                bool cok = slot == _coachUse.Value.slot && _traySlot != slot;
                if (!cok) NudgeTour();
                return cok;
            }
            if (_featureSendShowing) { NudgeTour(); return false; }
            if (!Guiding) return true;
            var step = _level.Solution[_tourCursor];
            bool ok = step.Type == "use" && slot == step.Row && _traySlot != slot;
            if (!ok) NudgeTour();
            return ok;
        }

        private bool TourAllowsRotor(int x, int y)
        {
            if (!_tourOn) return true;
            if (_tourInfoShowing) return false;
            if (!Guiding) return true;
            var step = _level.Solution[_tourCursor];
            bool ok = step.Type == "rotate" && step.X == x && step.Y == y;
            if (!ok) NudgeTour();
            return ok;
        }

        private bool TourBlocksUndo => _tourOn && (Guiding || _tourInfoShowing || _coachUse != null || _featureSendShowing);

        private void NudgeTour()
        {
            _sound.Play(Sfx.Invalid);
            Haptics.Light();
            if (_tourOverlay != null && _tourOverlay.Visible) TourShowCurrent(); // halka/ok yeniden canlanır
        }

        /// <summary>Komut kabul edildi (oynatma başlamadan): yönlendirme bir adım ilerler, katman gizlenir.</summary>
        private void TourOnAccepted(MoveResult r)
        {
            AnalyticsMove(r, Guiding); // 2026-12-02 tutma olayları (yönlendirme sayacından önce)
            LayerComboOnAccepted(r); // 2026-12-02 katman kombosu
            SpecialJustInTime(r);
            CoachOnAccepted(r);
            if (!_tourOn) return;
            if (Guiding) _tourCursor++;
            if (_featureSendPending && r != null && r.Command.Type == CommandType.SendBucket)
            {
                _featureSendPending = _featureSendShowing = false;
                _hud.ShowToast(Loc.T("tut.v1.yourturn.feature"), 2.6f);
            }
            HideTour();
        }

        private const string JitPrefix = "katkat.jit.";

        /// <summary>
        /// 2026-11-20: roket ve Altın Rulo ilk kez tepsiye geldiğinde (hangi bölümde olursa) kısa bilgi: tepsi yuvası
        /// aydınlık, "Devam" ile kapanır. Oyuncu başına türü başına bir kez (PlayerPrefs). Günlük ve deneme bölümlerinde de.
        /// </summary>
        private void SpecialJustInTime(MoveResult r)
        {
            if (r == null || r.SpecialCreated == SpecialKind.None || _level == null) return;
            if (!(ToursOverride ?? !Application.isBatchMode)) return;
            bool rain = r.SpecialCreated == SpecialKind.Rainbow;
            string pref = JitPrefix + (rain ? "rainbow" : "rocket");
            if (PlayerPrefs.GetInt(pref, 0) == 1) return;
            PlayerPrefs.SetInt(pref, 1);
            PlayerPrefs.Save();
            _tourOn = true;
            _tourSpecialSeen++;
            _tourQueue.Add(new TourInfo { Key = rain ? "tut.rainbow" : "tut.tray", Hole = () => _hud.TraySlotRect(Mathf.Max(0, _session.State.Tray.Count - 1)) });
        }

        /// <summary>Testler: anında bilgi kayıtlarını siler.</summary>
        public static void ClearJitForTest()
        {
            PlayerPrefs.DeleteKey(JitPrefix + "rocket");
            PlayerPrefs.DeleteKey(JitPrefix + "rainbow");
        }

        private bool _tourSpecialPending => _tourQueue.Count > 0;

        private void TourOnRestart()
        {
            if (_level == null) return;
            // 2026-12-07: blok indirmede eski öğretici (tepsi/çözüm adımları) yok; yeniden başlatma da kurmaz.
            if (Drop3DActive || _v1Test || _sessionKind == KatKat.Meta.SessionKind.Daily) { _tourOn = false; HideTour(); return; }
            TourBegin(_levelIndex);
        }

        private void TourOnWon()
        {
            if (_level != null) PlayerPrefs.SetInt(TourPrefPrefix + _level.Id, 1);
            PlayerPrefs.Save();
            _tourOn = false;
            HideTour();
        }

        // ---- Koordinatlar --------------------------------------------------------------------------------

        /// <summary>Hücrelerin kapsayan dikdörtgeni (HUD tuvali yerel koordinatı).</summary>
        private Rect? CellsRect(IEnumerable<Coord> cells)
        {
            Canvas.ForceUpdateCanvases(); // tuval kök ölçeği güncel olsun (ilk karede eski kalabiliyor)
            float half = _board.Pitch * 0.5f;
            bool any = false;
            Vector2 min = default, max = default;
            var canvas = (RectTransform)_hud.transform;
            foreach (var c in cells)
            {
                var center = _board.transform.TransformPoint(_board.CellCenter(c.X, c.Y));
                foreach (var corner in new[] { new Vector3(-half, -half), new Vector3(half, half) })
                {
                    var w = center + _board.transform.TransformVector(corner);
                    // Dünya → ekran pikseli → tuval birimi (kök merkezli; ölçek = tuval scaleFactor). Kök dönüşümüne
                    // dayanmaz (editör yakalamasında ve ilk karede güncel olmayabiliyor).
                    var sp = _cam.WorldToScreenPoint(w);
                    float sf = Mathf.Max(0.0001f, _hud.Canvas.scaleFactor);
                    Vector2 p = new Vector2((sp.x - _cam.pixelWidth * 0.5f) / sf, (sp.y - _cam.pixelHeight * 0.5f) / sf);
                    if (!any) { min = max = p; any = true; }
                    else { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
                }
            }
            if (!any) return null;
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
