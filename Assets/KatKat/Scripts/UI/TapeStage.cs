using System;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-22 "Bant Kurtarma" oyun ekranı. Kurallar <see cref="TapeRules"/> (ChatGPT Tasarım Belgesi V0.1); görünüm ChatGPT
    /// "Bölüm 24" paketi (docs/varliklar/bant/v1/CLAUDE_TR.md): su zemini, fildişi tepsi (merkez 540,1170), hücre (165+150x,1695−150y),
    /// parçalı saten bant (gövde 135×(150·uzunluk−15), kulakçık, kesişim gölgesi), çekip bırakma sarımı (kavrama 167 ms, 14 px gerilme
    /// %6 daralma, çekiş (6+2·uzunluk)/60 sn, kıvrım + rulo1–4, 18 px ileri 10 px geri kopuş, lif, kalıntı, toz) ve mimikli canlılar
    /// (<see cref="TapeCritter"/>: penguen, fok, su samuru, kaplumbağa). HUD: duraklat, başlık, hamle hapı, sayaç + portre, alt düğmeler.
    /// </summary>
    public sealed partial class TapeStage : MonoBehaviour
    {
        private const float DW = 1080f, DH = 2340f, F = 1f / 60f;
        /// <summary>2026-12-24 Tasarım R3 (ChatGPT stone_burst R3, yapımcı onaylı): hücre 160, bant 132 px tek parça uzunluk PNG'si.</summary>
        public static bool R3 = true;
        /// <summary>2026-12-24 yapımcı: bant ve arka plan bir önceki tasarımda (R3 yalnız tahta çerçevesi, üst panel, düğmeler).</summary>
        public static bool R3Tape = false;
        /// <summary>2026-12-24 A3.1 (ChatGPT şartnamesi, yapımcı onaylı): koyu su + cam üst panel, büyük tahta (944×1244 yerel, tek ölçek),
        /// ince cam çerçeve, alt araçlar (ısı tabancası / makas / ekstra). Geri al ve ipucu oyuncudan kalkar.</summary>
        public static bool A31 = true;
        /// <summary>Tahta kökü ölçeği ve tuvaldeki merkez Y'si (A3.1: s=min((W−24)/944,(H−650)/1244); A31-08 merkez 1090).</summary>
        private float BS = 1f, BCY = 1170f;
        private RectTransform _boardRoot;
        /// <summary>Tuval (sütun) noktasını ölçekli tahta/FX kökünün yerel tuval koordinatına çevirir.</summary>
        private Vector2 ColToBoard(Vector2 v) => new Vector2(540f + (v.x - 540f) / BS, 1170f + (v.y - BCY) / BS);
        private Vector2 HudPortraitFx => A31 ? ColToBoard(new Vector2(525f, 150f)) : HudPortrait;

        private RectTransform ScaledRoot(string name)
        {
            var rt = UiFactory.Rect(name, _col);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(DW, DH);
            rt.pivot = new Vector2(540f / DW, 1f - 1170f / DH);
            rt.anchoredPosition = new Vector2(540f, -BCY);
            rt.localScale = new Vector3(BS, BS, 1f);
            return rt;
        }
        public static bool R3Board = true; // 2026-12-24 yapımcı: R3 turkuaz çerçeve kalır (seçenek A)
        private static float P => R3Tape ? 160f : 150f;
        private static float BodyW => R3Tape ? 132f : 135f;
        private static float BodyH => R3Tape ? 132f : 150f;

        // F40: aynı kısa ses en az 75 ms arayla, 100 ms içinde en çok 4 ses; titreşimler en az 120 ms arayla.
        private Action<string, float, float> _soundOut;
        private Action<int> _hapticOut;
        private readonly Dictionary<string, float> _sfxLast = new Dictionary<string, float>();
        private readonly Queue<float> _sfxRecent = new Queue<float>();
        private float _hapLast = -10f;
        public Action<string, float, float> Sound
        {
            get => _soundOut == null ? null : (Action<string, float, float>)SoundGate;
            set => _soundOut = value;
        }
        public Action<int> Haptic
        {
            get => _hapticOut == null ? null : (Action<int>)HapticGate;
            set => _hapticOut = value;
        }
        /// <summary>Yakalama (tanıtım videosu): ses süzgecinin saati; batch'te Time.unscaledTime ilerlemez.</summary>
        public static Func<float> SoundClockForTest;
        private void SoundGate(string name, float st, float v)
        {
            float now = SoundClockForTest?.Invoke() ?? Time.unscaledTime;
            bool jingle = name.EndsWith("jingle");
            if (!jingle && _sfxLast.TryGetValue(name, out var l) && now - l < 0.075f) return;
            while (_sfxRecent.Count > 0 && now - _sfxRecent.Peek() > 0.1f) _sfxRecent.Dequeue();
            if (!jingle && _sfxRecent.Count >= 4) return;
            _sfxLast[name] = now;
            _sfxRecent.Enqueue(now);
            _soundOut?.Invoke(name, st, v);
        }
        private void HapticGate(int k)
        {
            float now = Time.unscaledTime;
            if (now - _hapLast < 0.12f) return;
            _hapLast = now;
            _hapticOut?.Invoke(k);
        }
        public Action<int> Won;
        public Action Exit;

        private RectTransform _rollLayer;
        private RectTransform _root, _bgCol, _col, _sheet, _board, _tapes, _over, _fx, _hit, _undoBtn, _hintBtn;
        private TapeLevel _lv;
        private TapeState _st;
        private int _index;
        private bool _busy, _tutorialDone, _clearTip;
        private float BX, BY;
        private readonly Stack<TapeState> _history = new Stack<TapeState>();
        private TapeView[] _view;
        private TapeCritter[] _peek;
        private readonly List<TapeCritter> _free = new List<TapeCritter>();
        private Text _movesText, _countText, _levelText, _tutorial, _tapeCountText, _stoneCountText;
        private bool _stoneTip;
        /// <summary>A3.1 taş görevi: gerekli bağımsız taş sayısı (HUD ikinci satırı).</summary>
        private int StoneGoal { get { int n = 0; foreach (var s in _lv.Stones) if (s.Animal < 0 && s.Required) n++; return n; } }
        private Image _portrait;

        // ---- Bölümler --------------------------------------------------------------------------------------------------------------
        private static List<TapeLevel> _levels;

        public static List<TapeLevel> Levels
        {
            get
            {
                if (_levels != null) return _levels;
                var ta = Resources.Load<TextAsset>("Tape/Levels");
                _levels = ta != null ? TapeRules.Parse(ta.text) : new List<TapeLevel>();
                return _levels;
            }
        }

        public TapeState StateForTest => _st;
        public TapeLevel LevelForTest => _lv;
        public bool BusyForTest => _busy;
        public bool SheetOpenForTest => _sheet != null && _sheet.childCount > 0;

        public static TapeStage Create(RectTransform hudRoot, int index)
        {
            var rt = UiFactory.Stretch(UiFactory.Rect("TapeStage", hudRoot));
            rt.SetAsLastSibling();
            var st = rt.gameObject.AddComponent<TapeStage>();
            st._root = rt;
            st.BuildShell();
            st.Load(index);
            return st;
        }

        // ---- Renkler / adlar ----------------------------------------------------------------------------------------------------------
        private static readonly Color HudCap = GlassArt.Hex(0x28535B), HudNum = GlassArt.Hex(0x063B46);
        private static readonly Color Ivory = GlassArt.Hex(0xFFF2D9), Petrol = GlassArt.Hex(0x06465A), Ink = GlassArt.Hex(0x033846),
            Gold = GlassArt.Hex(0xFFC329), Aqua = GlassArt.Hex(0x7FF3FF);

        public static Color TapeColor(string c) => c switch
        {
            "red" => GlassArt.Hex(0xFF536E), "yellow" => GlassArt.Hex(0xFFC311), "mint" => GlassArt.Hex(0x2BD9C4), "purple" => GlassArt.Hex(0xA359E7),
            _ => GlassArt.Hex(0xFF536E),
        };

        public static string KindName(string k) => k switch
        {
            "seal" => "Fok", "otter" => "Su samuru", "turtle" => "Kaplumbağa", "clownfish" => "Palyaço balığı", "puffin" => "Deniz papağanı",
            "seahorse" => "Denizatı", "whale" => "Yavru balina", "dolphin" => "Yunus", "pufferfish" => "Balon balığı", "axolotl" => "Aksolotl",
            "octopus" => "Ahtapot", "manta" => "Manta", _ => "Penguen",
        };

        private string Kind(int a) => a < _lv.Kinds.Count ? _lv.Kinds[a] : "penguin";

        // ---- Yerleşim ----------------------------------------------------------------------------------------------------------------
        private static RectTransform Put(RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(cx, -cy);
            return rt;
        }

        /// <summary>Merkezli yerel yerleşim (döndürülmüş bant grubunun içinde; y yukarı).</summary>
        private static RectTransform Local(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, y);
            return rt;
        }

        private RectTransform Layer(string name, Transform parent)
        {
            var rt = UiFactory.Rect(name, parent);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(DW, DH);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        /// <summary>Hücre merkezi (tuval, y aşağı). Izgara sol alttan sayılır.</summary>
        private Vector2 CellC(TCell c) => new Vector2(BX + (c.x + 0.5f) * P, BY + (_lv.Rows - 1 - c.y + 0.5f) * P);

        private static float DirAngle(TCell d) => d.x > 0 ? -90f : d.x < 0 ? 90f : d.y < 0 ? 180f : 0f;

        private Text Label(string name, Transform parent, string text, int size, Color c, float cx, float cy, float w, float h)
        {
            var t = GlassArt.Label(name, parent, text, size, c);
            Put(t.rectTransform, cx, cy, w, h);
            return t;
        }

        private static Image Art(string name, Transform parent, string path, bool sliced = false) => TapeArt.Img(name, parent, TapeArt.S(path), sliced);

        // ---- Kabuk ---------------------------------------------------------------------------------------------------------------------
        private float _lastW = -1f, _lastH = -1f;
        private Image _caustics, _hudCaustics;

        private void BuildShell()
        {
            var bg = UiFactory.Image("Bg", _root, null, GlassArt.Hex(0x06465A));
            UiFactory.Stretch(bg.rectTransform);
            bg.raycastTarget = true;
            _bgCol = UiFactory.Rect("BgColumn", _root);
            _bgCol.anchorMin = _bgCol.anchorMax = new Vector2(0.5f, 0.5f);
            _bgCol.sizeDelta = new Vector2(DW, DH);
            var water = Art("Water", _bgCol, A31 ? "A31/Hud/water_dark" : R3Tape ? "R3/Board/water" : "Board/water");
            UiFactory.Stretch(water.rectTransform);
            if (A31)
            {
                // water_caustics ışık katmanı alfa 0,12–0,22 yavaş salınır (Tick).
                _caustics = Art("Caustics", _bgCol, "A31/Hud/water_caustics");
                UiFactory.Stretch(_caustics.rectTransform);
                _caustics.color = new Color(1f, 1f, 1f, 0.17f);
            }
            var safe = UiFactory.Stretch(UiFactory.Rect("Safe", _root));
            safe.gameObject.AddComponent<SafeAreaFitter>();
            _col = UiFactory.Rect("Column", safe);
            _col.anchorMin = _col.anchorMax = new Vector2(0.5f, 0.5f);
            _col.sizeDelta = new Vector2(DW, DH);
            _sheet = UiFactory.Stretch(UiFactory.Rect("Sheet", _root));
        }

        private void Fit()
        {
            var safe = (RectTransform)_col.parent;
            float w = safe.rect.width, h = safe.rect.height;
            if (w <= 0f || h <= 0f) { w = DW; h = DH; }
            if (Mathf.Abs(w - _lastW) < 0.5f && Mathf.Abs(h - _lastH) < 0.5f) return;
            _lastW = w; _lastH = h;
            float s = Mathf.Min(1f, Mathf.Min(w / DW, h / DH));
            _col.localScale = new Vector3(s, s, 1f);
            var root = _root.rect;
            float cover = Mathf.Max(root.width / DW, root.height / DH, s);
            _bgCol.localScale = new Vector3(cover, cover, 1f);
            WidenHud();
        }

        /// <summary>2026-12-25 kullanıcı: "oyun sayfasında da üst alan sağdan sola full olsun". Sütun güvenli alan yüksekliğine
        /// göre küçüldüğünde üst cam panel (ve maske, gölge) ekran genişliğine uzar; HUD öğeleri yerinde kalır.</summary>
        private readonly System.Collections.Generic.List<RectTransform> _hudWide = new System.Collections.Generic.List<RectTransform>();
        private RectTransform _hudShadow;

        private void WidenHud()
        {
            if (_col == null) return;
            float s = _col.localScale.x;
            var root = _root ? _root.rect : default;
            float sw = _root ? SatinKit.ScreenWidthIn(_root) : 0f;
            float w = sw > 1f && s > 0.0001f ? Mathf.Max(DW, sw / s + 8f) : DW;
            foreach (var rt in _hudWide) if (rt) rt.sizeDelta = new Vector2(w, rt.sizeDelta.y);
            if (_hudShadow) _hudShadow.sizeDelta = new Vector2(w, _hudShadow.sizeDelta.y);
        }

        private void Load(int index)
        {
            if (_logOpen) LogEnd("terk");
            KillTweens();
            CloseSheet();
            _busy = false;
            _mech = null;
            _history.Clear();
            _ended = false;
            _index = Mathf.Clamp(index, 1, Mathf.Max(1, Levels.Count));
            _lv = Levels[_index - 1];
            _st = TapeRules.NewGame(_lv);
            FreezeReset();
            LogStart();
            _tutorialDone = false;
            _cutMode = false; _cutSel = -1; _cutCatch = null; ResetTools();
            _clearTip = false; _stoneTip = false; _stoneCountText = null;
            HelpReset();
            BuildScene();
            ApplyHelp();
        }

        private void BuildScene()
        {
            for (int i = _col.childCount - 1; i >= 0; i--) Kill(_col.GetChild(i).gameObject);
            _free.Clear();
            _pendingFly = 0; _flyGen++; _lastArrive = -10f; _lastRescueAt = -10f; _rescueBatch = 0; _pullDur.Clear();
            BX = 540f - _lv.Cols * P / 2f;
            BY = 1170f - _lv.Rows * P / 2f;
            float bw = _lv.Cols * P, bh = _lv.Rows * P;
            if (A31)
            {
                BS = Mathf.Min((DW - 24f) / 944f, (DH - 650f) / 1244f);
                BCY = Mathf.Clamp(DH * 1090f / 2340f, 330f + 622f * BS, DH - 320f - 622f * BS);
                _boardRoot = ScaledRoot("BoardRoot");
            }
            else { BS = 1f; BCY = 1170f; _boardRoot = null; }
            _board = Layer("Board", A31 ? _boardRoot : _col);
            // Bölüm 500 tepsisi (merkez 540,1170): yaygın dış gölge, iç zemin 990×1324, fildişi kenar 1048×1376, yuvarlak köşeli
            // açıklık maskesi 932×1232 (bantlar ve rulo kenara taşmaz), bantların üstünde ortam gölgesi.
            Image hole;
            if (A31)
            {
                // A3.1: gölge 1008×1308 Y+10, yatak 940×1240, iç gölge ve çerçeve 944×1244 (eş merkezli); çerçeve bantların üstünde.
                Put(Art("OuterShadow", _board, "A31/Hud/board_outer_shadow", true).rectTransform, 540f, 1180f, bw + 108f, bh + 108f);
                Put(Art("Bed", _board, "A31/Hud/board_bed_dark", true).rectTransform, 540f, 1170f, bw + 40f, bh + 40f);
                Put(Art("InnerShadow", _board, "A31/Hud/board_inner_shadow", true).rectTransform, 540f, 1170f, bw + 44f, bh + 44f);
                hole = Art("Aperture", _board, "Board/aperture", true);
                Put(hole.rectTransform, 540f, 1170f, bw + 24f, bh + 24f);
                // A31-10: iç yatak ~%7 aydınlık petrol tonu (üst #104552 → alt #073440), açıklık maskesinde.
                var lift = UiFactory.Image("BedLift", hole.rectTransform, null, GlassArt.A(GlassArt.Hex(0x2A7F8E), 0.10f));
                UiFactory.Stretch(lift.rectTransform);
                lift.raycastTarget = false;
            }
            else if (R3Board)
            {
                // R3 yerleşim: çerçeve 1052×1406 (Sliced 98) ızgaradan +46/+63; gölgesi arkada, yatak 8 px taşar; çerçeve bantların üstünde (65).
                // F69 (ChatGPT 2026-12-24): iç dudak ızgaraya oturur; çerçeve ızgara +76/+95, merkez +1 sağ, +2.5 aşağı; yatak +16.
                Put(Art("FrameShadow", _board, "R3/Board/shadow_board_frame").rectTransform, 541f, 1172.5f + 13f, bw + 76f + 100f, bh + 95f + 100f);
                Put(Art("Bed", _board, "R3/Board/board_bed").rectTransform, 540f, 1170f, bw + 16f, bh + 16f);
                hole = Art("Aperture", _board, "Board/aperture", true);
                Put(hole.rectTransform, 540f, 1170f, bw + 4f, bh + 4f);
            }
            else
            {
                var sh = GlassArt.Shadow("TrayShadow", _board, GlassArt.A(GlassArt.Hex(0x01212B), 0.35f), 70f);
                Put(sh.rectTransform, 540f, 1170f + 14f, bw + 148f + 40f, bh + 176f + 40f);
                Put(Art("Well", _board, UseCleanFloor ? "Board/floor_clean" : "Board/well", true).rectTransform, 540f, 1170f, bw + 90f, bh + 124f);
                Put(Art("Rim", _board, "Board/rim", true).rectTransform, 540f, 1170f, bw + 148f, bh + 176f);
                hole = Art("Aperture", _board, "Board/aperture", true);
                Put(hole.rectTransform, 540f, 1170f, bw + 32f, bh + 32f);
            }
            hole.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            if (_lv.Mask != null)
            {
                // Şartname V1.0 B3: kullanılmayan hücrelerde mevcut su zemini (tepsiye açılmış delik), iç kenarda yumuşak gölge.
                var holes = UiFactory.Rect("WaterCells", hole.rectTransform);
                holes.anchorMin = holes.anchorMax = new Vector2(0.5f, 0.5f);
                holes.pivot = new Vector2(0f, 1f);
                holes.sizeDelta = new Vector2(DW, DH);
                holes.anchoredPosition = new Vector2(-540f, 1170f);
                for (int y = 0; y < _lv.Rows; y++)
                for (int x = 0; x < _lv.Cols; x++)
                {
                    var c = new TCell(x, y);
                    if (_lv.CellOn(c)) continue;
                    var cc = CellC(c);
                    // Tasarım V3.1 §6.1 (2026-12-23 onaylı): boşlukta desenli su yok; tepsi yüzeyinin %12 koyu düz tonu,
                    // komşu boşluklar dikişsiz birleşir (yapımcı: "data gibi, görsel hata gibi duruyor").
                    var w = UiFactory.Image("Void", holes, null, GlassArt.Hex(0x06414A));
                    Put(w.rectTransform, cc.x, cc.y, P + 2f, P + 2f);
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        if (!_lv.CellOn(new TCell(x + dx, y + dy))) continue;
                        var e = GlassArt.Shadow("WaterEdge", holes, GlassArt.A(GlassArt.Hex(0x01212B), 0.30f), 10f);
                        bool hz = dx != 0;
                        Put(e.rectTransform, cc.x + dx * (P / 2f - 6f), cc.y - dy * (P / 2f - 6f), hz ? 14f : P, hz ? P : 14f);
                    }
                }
            }
            _tapes = UiFactory.Rect("Tapes", hole.rectTransform);
            _tapes.anchorMin = _tapes.anchorMax = new Vector2(0.5f, 0.5f);
            _tapes.pivot = new Vector2(0f, 1f);
            _tapes.sizeDelta = new Vector2(DW, DH);
            _tapes.anchoredPosition = new Vector2(-540f, 1170f);
            if (A31)
            {
                // A31-09: çerçeve daha az beyaz, turkuaz (#70B4BE) ağırlıklı, alfa ~0,72.
                var fr = Art("Frame", _board, "A31/Hud/board_frame_thin", true);
                Put(fr.rectTransform, 540f, 1170f, bw + 44f, bh + 44f);
                fr.color = new Color(0.80f, 0.93f, 0.95f, 0.86f);
            }
            else if (R3Board) Put(Art("Frame", _board, "R3/Board/board_frame", true).rectTransform, 541f, 1172.5f, bw + 76f, bh + 95f);
            else
            {
                var amb = Art("Ambient", hole.rectTransform, "Board/ambient", true);
                Put(amb.rectTransform, 540f, 1170f, bw + 32f, bh + 32f);
                amb.rectTransform.anchorMin = amb.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                amb.rectTransform.anchoredPosition = Vector2.zero;
            }
            _over = Layer("Over", _board);
            _rollLayer = Layer("Rolls", _board);
            BuildTapes();
            BuildCritters();
            BuildStones();
            BuildLocks();
            BuildMech();
            BuildHit();
            BuildHud();
            WidenHud();
            _fx = Layer("Fx", A31 ? ScaledRoot("FxRoot") : _col);
            RefreshHud(false);
            StartTutorial();
            _lastW = -1f;
            Fit();
        }

        /// <summary>ChatGPT H11: temiz zemini Bölüm 500 tepsisiyle karşılaştırma seçeneği (yakalama aracı açar).</summary>
        public static bool UseCleanFloor = true;

        // ---- Bantlar -----------------------------------------------------------------------------------------------------------------
        /// <summary>Bant görünümü: Wrap (bant merkezi) altında yansıyan gölge (+3,+8), temas gölgesi (+1,+3), tek parça yönlü gövde
        /// (kulakçık ve ok işli, döndürülmez); sarılma efektleri yöne döndürülmüş Rot grubunda (+Y sarılma yönü).</summary>
        private sealed class TapeView
        {
            public RectTransform Wrap, Rot, Body, Clip;
            public RectTransform FoldGrp; public Image FoldContact, FoldLight;
            public Image Perf; // Paket 4 delik çizgisi (birleşimde, iki parça da duruyorsa)
            public Image Cast, Contact, Flash, BodyImg, Dim;
            public float L, Angle;
            public Vector2 Dir; // Unity ekseni (y yukarı)
            public Vector2 Base;
            public int ClipOut; // F13: kenar satırı yatay bantta dış kenar kırpımı (+1 üst, −1 alt)
            public float TipCut, TailCut; // F13: tepsi kenarındaki örtülü uçlar (px)
            public Dictionary<RectTransform, Vector2> KidBase; // kırpma kayınca içerik yerinde kalır
            public float Press; // F24: 0 normal, 1 basılı (koyulaşma, gölge yaklaşır)
            public RectTransform IceClip, IceImg; // Paket 3 buz kaplaması (gövde maskesinde)
            public int IceN; public float IceShown; // başlangıç aşaması, görünen kalan (r, kesirli: çözülme animasyonu)
        }

        private void BuildTapes()
        {
            RestoreBidir();
            _spView.Clear(); _blueRoll.Clear(); _goldRoll.Clear();
            for (int i = _tapes.childCount - 1; i >= 0; i--) Kill(_tapes.GetChild(i).gameObject);
            _peeling.Clear();
            _view = new TapeView[_lv.Tapes.Count];
            var order = new List<int>();
            for (int i = 0; i < _lv.Tapes.Count; i++) order.Add(i);
            order.Sort((a, b) => _lv.Tapes[a].Layer != _lv.Tapes[b].Layer ? _lv.Tapes[a].Layer.CompareTo(_lv.Tapes[b].Layer) : a.CompareTo(b));
            foreach (int i in order)
            {
                if (!_st.Active[i]) continue;
                _view[i] = MakeTape(i);
            }
            // Delik çizgisi: iki parça da duruyorsa, sırada sonra çizilen parçanın üstünde birleşim merkezinde (48×135).
            for (int k = order.Count - 1; k >= 0; k--)
            {
                int i = order[k], j = TapeRules.SplitPartner(_lv, i);
                if (j < 0 || _view[i] == null || _view[j] == null || order.IndexOf(j) > k) continue;
                var v = _view[i];
                var perf = Art("Perf", v.Wrap, "Split/PerforationRim");
                var pr = perf.rectTransform;
                pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0.5f);
                pr.sizeDelta = new Vector2(48f, BodyW);
                pr.anchoredPosition = -v.Dir * (v.L / 2f + 7.5f);
                if (Mathf.Abs(v.Dir.x) < 0.5f) pr.localRotation = Quaternion.Euler(0f, 0f, 90f);
                v.Perf = perf;
                _view[j].Perf = perf;
            }
            BuildGlue();
        }

        // ---- Paket 5 çift yönlü bant ------------------------------------------------------------------------------------------------
        /// <summary>Kuyruk ucuna ters yönlü gövdenin ok ucu (son 92 px) gövde maskesinde çizilir: tek parça gövde, iki ok.</summary>
        private void BuildBackTip(TapeDef t, TapeView v, Vector2 tipPivot)
        {
            string opp = t.DirName switch { "up" => "down", "down" => "up", "left" => "right", _ => "left" };
            var tail = new Vector2(1f - tipPivot.x, 1f - tipPivot.y);
            if (Mathf.Abs(v.Dir.x) < 0.5f) tail.x = 0.5f; else tail.y = 0.5f;
            var clip = UiFactory.Rect("BackTip", v.Body);
            clip.anchorMin = clip.anchorMax = clip.pivot = tail;
            bool horiz = Mathf.Abs(v.Dir.x) > 0.5f;
            clip.sizeDelta = horiz ? new Vector2(92f, BodyH) : new Vector2(BodyW, 92f);
            clip.anchoredPosition = Vector2.zero;
            clip.gameObject.AddComponent<RectMask2D>();
            var img = Art("Tip", clip, "Tape/" + t.Color + "_" + opp, true);
            var r = img.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = tail;
            r.sizeDelta = horiz ? new Vector2(v.L, BodyH) : new Vector2(BodyW, v.L);
            r.anchoredPosition = Vector2.zero;
        }

        // ---- Paket 8 içe kıvrılmış bant ------------------------------------------------------------------------------------------------
        /// <summary>Giriş ucunda kendi üstüne katlanmış yüzey: Contact, Flap (gövde rengi), Highlight, Crease, UnfoldLight (kapalı).
        /// Merkez girişten 36,5 px içeride (135 px bant eninde); yerel +x ok yönü.</summary>
        private void BuildFold(TapeDef t, TapeView v, Vector2 tipPivot)
        {
            float k = BodyW / 135f;
            var tail = new Vector2(1f - tipPivot.x, 1f - tipPivot.y);
            if (Mathf.Abs(v.Dir.x) < 0.5f) tail.x = 0.5f; else tail.y = 0.5f;
            float ang = Mathf.Atan2(v.Dir.y, v.Dir.x) * Mathf.Rad2Deg;
            var c = Art("FoldContact", v.Body, "Fold/Contact").rectTransform;
            c.anchorMin = c.anchorMax = tail;
            c.pivot = new Vector2(0.5f, 0.5f);
            c.sizeDelta = new Vector2(104f, 158f) * k;
            c.anchoredPosition = v.Dir * 36.5f * k;
            c.localRotation = Quaternion.Euler(0f, 0f, ang);
            var g = UiFactory.Rect("Fold", v.Body);
            g.anchorMin = g.anchorMax = tail;
            g.pivot = new Vector2(0f, 0.5f);
            g.sizeDelta = new Vector2(80f, 135f) * k;
            g.anchoredPosition = v.Dir * (36.5f - 40f) * k;
            g.localRotation = Quaternion.Euler(0f, 0f, ang);
            Image Part(string n, string path)
            {
                var im = Art(n, g, path);
                var r = im.rectTransform;
                r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                return im;
            }
            Part("Flap", "Fold/Flap").color = TapeColor(t.Color);
            Part("Highlight", "Fold/Highlight").color = new Color(1f, 1f, 1f, 0.8f);
            Part("Crease", "Fold/Crease");
            var ul = Part("UnfoldLight", "Fold/UnfoldLight");
            ul.color = new Color(1f, 1f, 1f, 0f);
            v.FoldGrp = g; v.FoldContact = c.GetComponent<Image>(); v.FoldLight = ul;
        }

        /// <summary>Zincir kıvrık banda ulaşınca: kıvrım giriş kenarına sabit, 0/65/125 ms x ölçeği 1/0,68/0,04; ışık 0/0,6/0; gölge söner.</summary>
        private void UnfoldFx(int t, float delay)
        {
            var v = _view[t];
            if (v == null || !v.FoldGrp) return;
            // F37 4.6 (300 ms): açılma %0/12/68/105/100 → 0/70/160/235/300 ms; 160 ms'de 5 yıldız kıvılcımı, stone-swap 1,08.
            var c = CellC(_lv.Tapes[t].Start);
            After(delay + 0.16f, () =>
            {
                Sound?.Invoke("stone-swap", 12f * Mathf.Log(1.08f, 2f), 0.4f);
                for (int q = 0; q < 5; q++)
                {
                    float ang = (q / 5f) * Mathf.PI * 2f + 0.3f;
                    StarPop(c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 58f, 14f + 4f * (q % 2), 0.02f * q, 0.18f);
                }
            });
            T(delay, 0.30f, p =>
            {
                if (!v.FoldGrp) return;
                float ms = p * 300f;
                float o = ms < 70f ? Mathf.Lerp(0f, 0.12f, ms / 70f) : ms < 160f ? Mathf.Lerp(0.12f, 0.68f, GlassArt.ES((ms - 70f) / 90f)) : ms < 235f ? Mathf.Lerp(0.68f, 1.05f, GlassArt.EO((ms - 160f) / 75f)) : Mathf.Lerp(1.05f, 1f, (ms - 235f) / 65f);
                v.FoldGrp.localScale = new Vector3(Mathf.Max(0.02f, 1f - o), 1f, 1f);
                v.FoldLight.color = new Color(1f, 1f, 1f, 0.7f * Mathf.Sin(Mathf.Clamp01(o) * Mathf.PI));
                v.FoldContact.color = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01(o));
            }, () => { if (v.FoldGrp) { v.FoldGrp.gameObject.SetActive(false); v.FoldContact.enabled = false; } });
        }

        /// <summary>
        /// Paket 7 renk geçişi: giriş yarısı color, çıkış yarısı ve ok ucu color2. Sınır başlangıç boyunun ortasında sabit, 60 px yumuşak
        /// geçiş (gövde maskesinde); üstünde ince BoundaryLight.
        /// </summary>
        private void BuildColor2(TapeDef t, TapeView v, Vector2 tipPivot)
        {
            bool horiz = Mathf.Abs(v.Dir.x) > 0.5f;
            const float soft = 60f, over = 60f;
            var clip = UiFactory.Rect("Color2", v.Body);
            clip.anchorMin = clip.anchorMax = clip.pivot = tipPivot;
            float len = v.L / 2f + soft / 2f + over;
            clip.sizeDelta = horiz ? new Vector2(len, BodyH) : new Vector2(BodyW, len);
            clip.anchoredPosition = v.Dir * over;
            var rm = clip.gameObject.AddComponent<RectMask2D>();
            rm.softness = horiz ? new Vector2Int((int)soft, 0) : new Vector2Int(0, (int)soft);
            var img = Art("Body2", clip, "Tape/" + t.Color2 + "_" + t.DirName, true);
            var r = img.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = tipPivot;
            r.sizeDelta = horiz ? new Vector2(v.L, BodyH) : new Vector2(BodyW, v.L);
            r.anchoredPosition = -v.Dir * over;
            var bl = Art("Boundary", v.Body, "Transition/BoundaryLight");
            var br = bl.rectTransform;
            br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 0.5f);
            br.sizeDelta = new Vector2(BodyW, BodyW);
            br.anchoredPosition = Vector2.zero;
            br.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(v.Dir.y, v.Dir.x) * Mathf.Rad2Deg);
            bl.color = new Color(1f, 1f, 1f, 0.8f);
        }

        private static readonly Dictionary<TapeDef, (int x, int y, TCell dir, string name)> BidirOrig = new Dictionary<TapeDef, (int, int, TCell, string)>();

        /// <summary>Çift yönlü bandı ters çevirir (veri + görünüm); zincir ve sürükleme artık yeni yönle çalışır.</summary>
        private void FlipBidir(int t)
        {
            var d = _lv.Tapes[t];
            if (!BidirOrig.ContainsKey(d)) BidirOrig[d] = (d.X, d.Y, d.Dir, d.DirName);
            TapeRules.Flip(d);
            var old = _view[t];
            if (old == null || !old.Wrap) return;
            int sib = old.Wrap.GetSiblingIndex();
            var perf = old.Perf;
            Kill(old.Wrap.gameObject);
            var v = MakeTape(t);
            v.Wrap.SetSiblingIndex(sib);
            v.Perf = perf;
            _view[t] = v;
            // Yön ışığı: seçilen uca doğru 145 ms'de 96 px kayan ışık (alfa 0 → .36 → 0).
            var sw = Art("Sweep", v.Body, "Bidir/DirectionSweep");
            var sr = sw.rectTransform;
            sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(0.5f, 0.5f);
            sr.sizeDelta = new Vector2(96f, BodyW);
            sr.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(v.Dir.y, v.Dir.x) * Mathf.Rad2Deg);
            T(0f, 0.145f, p => { if (!sw) return; sr.anchoredPosition = v.Dir * (v.L / 2f - 140f + 96f * p); sw.color = new Color(1f, 1f, 1f, 0.36f * Mathf.Sin(p * Mathf.PI)); },
                () => { if (sw) Kill(sw.gameObject); });
        }

        /// <summary>Geri alma / yeniden başlatma: çift yönlü bantlar tanımlı yönlerine döner.</summary>
        private void RestoreBidir()
        {
            foreach (var d in _lv.Tapes)
                if (BidirOrig.TryGetValue(d, out var o)) /* A3.1: ters çevrilen her tanım (özel bant dahil) geri döner */ { d.X = o.x; d.Y = o.y; d.Dir = o.dir; d.DirName = o.name; }
        }

        // ---- Paket 6 yapışkan kenar (P06 Unity_TR) -------------------------------------------------------------------------------
        private sealed class GlueView { public int Src, Tgt; public readonly List<(Image bridge, Image lip, Image gleam, Vector2 c, bool horiz)> Groups = new List<(Image, Image, Image, Vector2, bool)>(); }
        private readonly List<GlueView> _glue = new List<GlueView>();

        /// <summary>Kaynak ile hedefin ortak uzun kenarı boyunca 150 px başına en çok bir, toplam en çok üç grup: iplik köprüsü + kaynak
        /// renginde dudak (3 px içeride) + beyaz parıltı (.60). Grup, iki bandın sonra çizileninin hemen üstündedir.</summary>
        private void BuildGlue()
        {
            _glue.Clear();
            for (int i = 0; i < _lv.Tapes.Count; i++)
            {
                var f = _lv.Tapes[i];
                if (f.Glue == null || !_st.Active[i]) continue;
                int g = TapeRules.IndexOf(_lv, f.Glue);
                if (g < 0 || !_st.Active[g] || _view[i] == null || _view[g] == null) continue;
                var tg = _lv.Tapes[g];
                bool horiz = f.Dir.x != 0;
                // ortak eksen aralığı (hücre)
                var shared = new List<TCell>();
                for (int k = 0; k < f.Len; k++)
                {
                    var c = f.Cell(k);
                    var n = horiz ? new TCell(c.x, c.y + (tg.Y > f.Y ? 1 : -1)) : new TCell(c.x + (tg.X > f.X ? 1 : -1), c.y);
                    if (TapeRules.Covers(tg, n)) shared.Add(c);
                }
                if (shared.Count == 0) continue;
                shared.Sort((a, b) => horiz ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
                int groups = Mathf.Clamp(shared.Count / 2 + (shared.Count == 1 ? 1 : 0), 1, 3);
                var gv = new GlueView { Src = i, Tgt = g };
                int after = Mathf.Max(_view[i].Wrap.GetSiblingIndex(), _view[g].Wrap.GetSiblingIndex());
                var col = TapeColor(f.Color);
                for (int q = 0; q < groups; q++)
                {
                    // grupları ortak aralığa eşit dağıt
                    float u = (q + 0.5f) / groups * shared.Count - 0.5f;
                    int k0 = Mathf.Clamp(Mathf.FloorToInt(u), 0, shared.Count - 1), k1 = Mathf.Min(k0 + 1, shared.Count - 1);
                    var c = Vector2.Lerp(CellC(shared[k0]), CellC(shared[k1]), u - Mathf.Floor(u));
                    // kenar: kaynak hücre merkezinden hedefe doğru yarım hücre
                    Vector2 toT = horiz ? new Vector2(0f, tg.Y > f.Y ? -1f : 1f) : new Vector2(tg.X > f.X ? 1f : -1f, 0f); // tuval (y aşağı)
                    var edge = c + toT * (P / 2f);
                    float w = shared.Count == 1 ? 100f : 140f;
                    var br = Art("GlueBridge", _tapes, "Glue/Bridge");
                    Put(br.rectTransform, edge.x, edge.y, w, 19f);
                    var lip = Art("GlueLip", _tapes, "Glue/Lip");
                    lip.color = col;
                    var lc = edge - toT * ((P - BodyW) / 2f + 3f); // kaynak kenarından 3 px içeri
                    Put(lip.rectTransform, lc.x, lc.y, w, 30f);
                    var gl = Art("GlueGleam", _tapes, "Glue/Gleam");
                    gl.color = new Color(1f, 1f, 1f, 0.6f);
                    Put(gl.rectTransform, lc.x, lc.y, w, 30f);
                    // yön: Lip/Bridge görselinde +y kaynaktan hedefe (görüntüde aşağı)
                    float ang = horiz ? (toT.y > 0f ? 0f : 180f) : (toT.x > 0f ? 90f : -90f);
                    foreach (var im in new[] { br, lip, gl }) im.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ang);
                    br.transform.SetSiblingIndex(++after);
                    lip.transform.SetSiblingIndex(++after);
                    gl.transform.SetSiblingIndex(++after);
                    gv.Groups.Add((br, lip, gl, edge, horiz));
                }
                _glue.Add(gv);
            }
        }

        /// <summary>Hedef sökülürken: iplikler 70 ms gerilir (22 → 42 px), 85 ms'de kopup çekilir, dudak son 60 ms söner, 2–3 damla dağılır.</summary>
        private void BreakGlue(int tgt, float delay)
        {
            for (int n = _glue.Count - 1; n >= 0; n--)
            {
                var gv = _glue[n];
                if (gv.Tgt != tgt) continue;
                _glue.RemoveAt(n);
                foreach (var gr in gv.Groups)
                {
                    var g = gr;
                    // F37 4.2 (420 ms): bağ 0–160 ms gerilir (1,35× uzar, %45'e incelir), 160 ms'de kopar, damlalar 260 ms.
                    float w0 = g.bridge ? g.bridge.rectTransform.sizeDelta.x : 0f;
                    T(delay, 0.16f, p => { if (g.bridge) g.bridge.rectTransform.sizeDelta = new Vector2(Mathf.Lerp(w0, w0 * 0.45f, GlassArt.EI(p)), Mathf.Lerp(19f, 19f * 1.35f + 16f, GlassArt.EO(p))); },
                        () =>
                        {
                            Sound?.Invoke("stone-swap", 12f * Mathf.Log(0.72f, 2f), 0.4f);
                            if (g.bridge) { g.bridge.sprite = TapeArt.S("Glue/Break"); g.bridge.rectTransform.sizeDelta = new Vector2(w0, 30f); }
                            T(0f, 0.18f, p =>
                            {
                                if (g.bridge) g.bridge.color = new Color(1f, 1f, 1f, 1f - p);
                                float la = p < 0.3f ? 1f : 1f - (p - 0.3f) / 0.7f;
                                if (g.lip) g.lip.color = GlassArt.A(g.lip.color, la);
                                if (g.gleam) g.gleam.color = new Color(1f, 1f, 1f, 0.6f * la);
                            }, () => { foreach (var im in new[] { g.bridge, g.lip, g.gleam }) if (im) Kill(im.gameObject); });
                            int beads = 4;
                            for (int b = 0; b < beads; b++)
                            {
                                var bd = Art("GlueBead", _fx, "Glue/Bead");
                                bd.color = g.lip ? GlassArt.A(g.lip.color, 1f) : Color.white;
                                float sz = 8f + 6f * (float)_rng.NextDouble();
                                var rt = Put(bd.rectTransform, g.c.x, g.c.y, sz, sz * 1.2f);
                                var dir = new Vector2((float)_rng.NextDouble() * 2f - 1f, (float)_rng.NextDouble() * 2f - 1f).normalized;
                                T(0.018f * b, 0.26f, p => { if (!rt) return; var q = g.c + dir * 34f * GlassArt.EO(p) + new Vector2(0f, 18f * p * p); rt.anchoredPosition = new Vector2(q.x, -q.y); bd.color = GlassArt.A(bd.color, p < 0.5f ? 1f : 2f - 2f * p); },
                                    () => { if (rt) Kill(rt.gameObject); });
                            }
                        });
                }
            }
        }

        /// <summary>Bir parça sarılmaya başlayınca birleşimdeki delik çizgisi kısa sürede söner.</summary>
        private void HidePerf(int t)
        {
            var v = _view != null && t < _view.Length ? _view[t] : null;
            var pf = v?.Perf;
            if (!pf) return;
            int j = TapeRules.SplitPartner(_lv, t);
            if (j >= 0 && _view[j] != null) _view[j].Perf = null;
            v.Perf = null;
            T(0f, 0.08f, p => { if (pf) pf.color = new Color(1f, 1f, 1f, 1f - p); }, () => { if (pf) Kill(pf.gameObject); });
        }

        // ---- Paket 3 buz (P03 Unity_TR) -----------------------------------------------------------------------------------------------
        /// <summary>
        /// Gövde boyunca Ice_N (N başlangıç aşaması, hep aynı doku), kulakçığın son 70 px'i dışarıda. Kalan r için yalnız
        /// (N−r)/N ≤ u ≤ 1 kısmı görünür (başlangıç ucundan çözülür); UV yeniden ölçeklenmez, kırpma dikdörtgeni daralır.
        /// </summary>
        private void BuildIce(int i, TapeView v, int n, int r)
        {
            n = Mathf.Clamp(n, 1, 3);
            v.IceN = n;
            v.IceClip = UiFactory.Rect("IceClip", v.Body);
            v.IceClip.anchorMin = v.IceClip.anchorMax = v.IceClip.pivot = new Vector2(0.5f, 0.5f);
            v.IceClip.gameObject.AddComponent<RectMask2D>();
            var img = Art("Ice", v.IceClip, "Ice/Ice_" + n);
            v.IceImg = img.rectTransform;
            v.IceImg.anchorMin = v.IceImg.anchorMax = v.IceImg.pivot = new Vector2(0.5f, 0.5f);
            SetIce(v, r);
        }

        private void SetIce(TapeView v, float r)
        {
            if (v == null || !v.IceClip) return;
            v.IceShown = r;
            float lice = Mathf.Max(10f, v.L - 70f);
            float s0 = lice * Mathf.Clamp01((v.IceN - r) / v.IceN);
            var a = v.Dir;
            bool horiz = Mathf.Abs(a.x) > 0.5f;
            float len = Mathf.Max(0f, lice - s0);
            var c = -a * (v.L / 2f) + a * ((s0 + lice) / 2f);
            v.IceClip.anchoredPosition = c;
            v.IceClip.sizeDelta = horiz ? new Vector2(len, BodyW) : new Vector2(BodyW, len);
            v.IceClip.gameObject.SetActive(len > 0.5f);
            var ic = -a * (v.L / 2f) + a * (lice / 2f);
            v.IceImg.anchoredPosition = ic - c;
            v.IceImg.sizeDelta = new Vector2(lice, BodyW);
            v.IceImg.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(a.y, a.x) * Mathf.Rad2Deg);
        }

        /// <summary>Buz bir aşama çözülür: 120 ms çatlak, 240 ms'de bölüm geri çekilir, sınırdan 4–6 kırıntı (8–22 px, 24–62 px, 180–260 ms).</summary>
        private void ThawFx(int i, int rAfter, int seq)
        {
            var v = _view != null && i < _view.Length ? _view[i] : null;
            if (v == null || !v.IceClip) return;
            float r0 = v.IceShown;
            float lice = Mathf.Max(10f, v.L - 70f);
            var a = v.Dir;
            float sB = lice * (v.IceN - rAfter) / (float)v.IceN, sA = lice * (v.IceN - r0) / (float)v.IceN;
            var segC = -a * (v.L / 2f) + a * ((sA + sB) / 2f);
            var crack = Art("Crack", v.Body, "Ice/Crack_" + (seq % 3 + 1));
            var cr = crack.rectTransform;
            cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(0.5f, 0.5f);
            cr.anchoredPosition = segC;
            float segL = Mathf.Max(60f, sB - sA);
            cr.sizeDelta = new Vector2(Mathf.Min(segL, 270f), BodyW);
            cr.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(a.y, a.x) * Mathf.Rad2Deg);
            crack.color = new Color(1f, 1f, 1f, 0f);
            // F37 4.1: aşama azalması 440 ms (parlama 0–90, çatlak 90–190, katman geçişi 150–320, kırıntı 190–440);
            // tam çözülme 720 ms (ışık 0–140, çatlak 140–280, kırılma 240–440, kırıntı 300–650, bant kabarır 360–720).
            bool full = rAfter <= 0;
            float crA = full ? 0.14f : 0.09f, crD = full ? 0.14f : 0.10f, trA = full ? 0.24f : 0.15f, trD = full ? 0.20f : 0.17f, shA = full ? 0.30f : 0.19f;
            {
                var gw = Art("IceGlow", v.Body, "FX/aqua");
                var gr = gw.rectTransform;
                gr.anchorMin = gr.anchorMax = gr.pivot = new Vector2(0.5f, 0.5f);
                gr.anchoredPosition = segC;
                gr.sizeDelta = new Vector2(Mathf.Min(segL, 270f) + 80f, BodyW + 80f);
                gr.localRotation = cr.localRotation;
                gw.color = new Color(0.85f, 0.95f, 1f, 0f);
                float ga = full ? 0.38f : 0.3f;
                T(0f, crA + crD + 0.1f, p => { if (gw) gw.color = new Color(0.85f, 0.95f, 1f, ga * Mathf.Sin(p * Mathf.PI)); }, () => { if (gr) Kill(gr.gameObject); });
            }
            T(crA, crD, p => { if (crack) crack.color = new Color(1f, 1f, 1f, Mathf.Clamp01(p * 1.6f)); });
            T(trA, trD, p => { if (v.IceClip) SetIce(v, Mathf.Lerp(r0, rAfter, GlassArt.EO(p))); if (crack) crack.color = new Color(1f, 1f, 1f, 1f - p); },
                () => { if (crack) Kill(crack.gameObject); SetIce(v, rAfter); });
            if (full)
            {
                After(0.25f, () => { Sound?.Invoke("crystal-chime", 12f * Mathf.Log(1.22f, 2f), 0.5f); Haptic?.Invoke(0); });
                var w = v.Wrap;
                T(0.36f, 0.36f, p => { if (w) w.localScale = Vector3.one * (1f + 0.07f * Mathf.Sin(p * Mathf.PI)); }, () => { if (w) w.localScale = Vector3.one; });
            }
            else
            {
                After(0.1f, () => Sound?.Invoke("crystal-chime", 12f * Mathf.Log(0.86f, 2f), 0.35f));
                var w = v.Wrap; var b0 = v.Base; var side = new Vector2(-a.y, a.x);
                T(0.09f, 0.1f, p => { if (w) w.anchoredPosition = b0 + side * 2f * Mathf.Sin(p * Mathf.PI * 4f); }, () => { if (w) w.anchoredPosition = b0; });
            }
            // Kırıntılar: çözülen sınırın tuval konumundan
            var world = v.Body.TransformPoint(segC + a * ((sB - sA) / 2f));
            var lp = (Vector2)_fx.InverseTransformPoint(world);
            var cc = new Vector2(lp.x, -lp.y);
            int k = full ? 12 + _rng.Next(5) : 5 + _rng.Next(3);
            for (int q = 0; q < k; q++)
            {
                var sh = Art("Shard", _fx, "Ice/Shard_" + (1 + _rng.Next(6)));
                float sz = full ? 12f + 18f * (float)_rng.NextDouble() : 8f + 10f * (float)_rng.NextDouble();
                var rt = Put(sh.rectTransform, cc.x, cc.y, sz, sz);
                float ang = (float)_rng.NextDouble() * Mathf.PI * 2f;
                float dist = full ? 45f + 65f * (float)_rng.NextDouble() : 24f + 38f * (float)_rng.NextDouble();
                float life = full ? 0.30f + 0.05f * (float)_rng.NextDouble() : 0.22f + 0.03f * (float)_rng.NextDouble();
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float spin = ((float)_rng.NextDouble() - 0.5f) * 360f;
                T(shA + 0.01f * q, life, p =>
                {
                    if (!rt) return;
                    var pos = cc + dir * dist * GlassArt.EO(p) + new Vector2(0f, 40f * p * p);
                    rt.anchoredPosition = new Vector2(pos.x, -pos.y);
                    rt.localRotation = Quaternion.Euler(0f, 0f, spin * p);
                    sh.color = new Color(1f, 1f, 1f, p < 0.6f ? 1f : 1f - (p - 0.6f) / 0.4f);
                }, () => { if (rt) Kill(rt.gameObject); });
            }
        }

        /// <summary>Ekran (Unity) vektörünü bant grubunun yerel eksenine çevirir.</summary>
        private static Vector2 ScreenToLocal(float angle, Vector2 v) => Quaternion.Euler(0f, 0f, -angle) * v;

        /// <summary>V4.0 MONO: bütün bantlar aynı renk.</summary>
        private bool Mono()
        {
            if (_lv == null || _lv.Tapes.Count == 0) return false;
            string c0 = _lv.Tapes[0].Color;
            foreach (var t in _lv.Tapes) if (t.Color != c0) return false;
            return true;
        }

        private TapeView MakeTape(int i)
        {
            var t = _lv.Tapes[i];
            var v = new TapeView { L = R3Tape ? t.Len * P + 6f : t.Len * P - 15f, Angle = DirAngle(t.Dir), Dir = new Vector2(t.Dir.x, t.Dir.y) };
            Vector2 c = (CellC(t.Start) + CellC(t.End)) / 2f;
            v.Wrap = Put(UiFactory.Rect("Tape_" + t.Id, _tapes), c.x, c.y, 1f, 1f);
            v.Base = v.Wrap.anchoredPosition;
            ComputeCuts(i, v);
            v.Cast = Art("Cast", v.Wrap, "Tape/cast", true);
            v.Contact = Art("Contact", v.Wrap, "Tape/contact", true);
            if (Mono() && v.Contact) { var cc = v.Contact.color; cc.a = Mathf.Min(1f, cc.a * 1.12f); v.Contact.color = cc; }
            v.Clip = UiFactory.Rect("Clip", v.Wrap);
            v.Clip.gameObject.AddComponent<RectMask2D>();
            var tipPivot = new Vector2(t.Dir.x > 0 ? 1f : t.Dir.x < 0 ? 0f : 0.5f, t.Dir.y > 0 ? 1f : t.Dir.y < 0 ? 0f : 0.5f);
            var cross = Crossings(i);
            bool horiz = t.Dir.x != 0;
            // V2.2 sırası: kesişim gölgesi (alttaki şeride, +2,+7) → gövde → mikro doku → köprü ışığı; hepsi kalan gövde maskesinde.
            foreach (var q in cross)
            {
                // R3: yatay üst geçişte contact_h, dikeyde contact_v 196×196 alfa .95, döndürülmez.
                var sh = R3Tape ? Art("Overlap", v.Clip, horiz ? "R3/FX/contact_h" : "R3/FX/contact_v") : Art("Overlap", v.Clip, "FX/TapeOverlapShadow");
                sh.color = new Color(1f, 1f, 1f, R3Tape ? 0.95f : A31 ? (Mono() ? 0.48f : 0.42f) : Mono() ? 0.78f : 0.7f); // A31-13: temas gölgesi .32–.40 // V4.0 2.3: tek renk tahtada temas gölgesi ~%12 güçlü
                var rt = sh.rectTransform;
                rt.anchorMin = rt.anchorMax = tipPivot;
                rt.sizeDelta = R3Tape ? new Vector2(196f, 196f) : new Vector2(183f, 183f);
                rt.anchoredPosition = q - v.Dir * (v.L / 2f) + (R3Tape ? Vector2.zero : new Vector2(2f, -7f));
                if (horiz && !R3Tape) rt.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            // Paket 2 çift kat (P02 Unity_TR): alt bandın rengi üst gövdenin uzun kenarından 12 px taşan şerit (yatayda alt, dikeyde sağ
            // kenar), iki ucu 8 px içeride; gövdenin arkasında, kırpma alanında olduğu için üst bantla birlikte sarılır. Birleşimde LayerSeam.
            int under = TapeRules.UnderOf(_lv, i);
            bool hasUnder = under >= 0 && _st.Active[under];
            if (hasUnder)
            {
                var edge = Art("UnderEdge", v.Clip, "Double/UnderEdge");
                edge.color = TapeColor(_lv.Tapes[under].Color);
                var er = edge.rectTransform;
                er.anchorMin = er.anchorMax = tipPivot; er.pivot = new Vector2(0.5f, 0.5f);
                er.sizeDelta = new Vector2(v.L - 16f, 24f);
                er.anchoredPosition = -v.Dir * (v.L / 2f) + (horiz ? new Vector2(0f, -BodyW / 2f) : new Vector2(BodyW / 2f, 0f));
                if (!horiz) er.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            v.BodyImg = R3Tape ? Art("Body", v.Clip, "R3/Tape/" + t.Color + "_" + Mathf.Clamp(t.Len, 2, 8) + "_" + t.DirName) : Art("Body", v.Clip, "Tape/" + t.Color + "_" + t.DirName, true);
            v.Body = v.BodyImg.rectTransform;
            v.Body.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var grainSp = R3Tape ? null : TapeArt.S("Tape/TapeMicroGrain_Tile");
            if (grainSp)
            {
                grainSp.texture.wrapMode = TextureWrapMode.Repeat;
                var g = new GameObject("Grain", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                g.transform.SetParent(v.Body, false);
                g.texture = grainSp.texture;
                g.raycastTarget = false;
                g.color = new Color(1f, 1f, 1f, 0.115f);
                UiFactory.Stretch(g.rectTransform);
                Vector2 bs = horiz ? new Vector2(v.L, BodyH) : new Vector2(BodyW, v.L);
                g.uvRect = new Rect(i * 0.371f % 1f, i * 0.619f % 1f, bs.x / 104f, bs.y / 104f);
            }
            // R3: her dik kesişimde tek kıvrım (bridge_h 202×146 / bridge_v 146×202, alfa .92), merkez hücre merkezinde, döndürülmez.
            if (R3Tape)
                foreach (var q in cross)
                {
                    var br = Art("Bridge", v.Clip, "R3/Tape/" + t.Color + (horiz ? "_bridge_h" : "_bridge_v"));
                    br.color = new Color(1f, 1f, 1f, 0.92f);
                    var rt = br.rectTransform;
                    rt.anchorMin = rt.anchorMax = tipPivot;
                    rt.sizeDelta = horiz ? new Vector2(202f, 146f) : new Vector2(146f, 202f);
                    rt.anchoredPosition = q - v.Dir * (v.L / 2f) + (horiz ? new Vector2(0f, 4f) : new Vector2(0f, 0f));
                }
            // V2.3 yumuşak köprü ışığı: ardışık kesişimler birleşir, yalnız ilk ve son dış kenar görünür.
            for (int g0 = 0; g0 < cross.Count && !R3Tape;)
            {
                int g1 = g0;
                while (g1 + 1 < cross.Count && (cross[g1 + 1] - cross[g1]).magnitude < 151f) g1++;
                var mid = (cross[g0] + cross[g1]) / 2f;
                var hl = Art("Bridge", v.Clip, "FX/TapeBridgeSoft_v3", true);
                var rt = hl.rectTransform;
                rt.anchorMin = rt.anchorMax = tipPivot;
                rt.sizeDelta = new Vector2(135f, 207f + 150f * (g1 - g0));
                rt.anchoredPosition = mid - v.Dir * (v.L / 2f);
                if (horiz) rt.localRotation = Quaternion.Euler(0f, 0f, 90f);
                g0 = g1 + 1;
            }
            // V2.3 tek yumuşak yüzey yansıması: sabit uçtan uzakta, gövde alfasına kırpılı.
            var sheen = Art("Sheen", v.Body, "FX/TapeSurfaceSheen");
            if (R3Tape) sheen.enabled = false;
            var shr = sheen.rectTransform;
            shr.anchorMin = shr.anchorMax = shr.pivot = new Vector2(0.5f, 0.5f);
            shr.sizeDelta = new Vector2(135f, 256f);
            Vector2 tipLocal = v.Dir * (v.L / 2f), tailSpot = v.L > 320f ? -v.Dir * (v.L / 2f - 150f) : Vector2.zero;
            shr.anchoredPosition = (Vector2)v.Body.InverseTransformPoint(v.Wrap.TransformPoint(tailSpot)) - v.Body.rect.center;
            if (horiz) shr.localRotation = Quaternion.Euler(0f, 0f, -90f);
            if (hasUnder)
            {
                var seam = Art("LayerSeam", v.Body, "Double/LayerSeam");
                var sr = seam.rectTransform;
                seam.color = new Color(1f, 1f, 1f, 0.28f);
                sr.anchorMin = sr.anchorMax = horiz ? new Vector2(0.5f, 0f) : new Vector2(1f, 0.5f); sr.pivot = new Vector2(0.5f, 0.5f);
                sr.sizeDelta = new Vector2(v.L - 16f, 12f);
                if (horiz) sr.anchoredPosition = new Vector2(0f, 6f + (BodyH - BodyW) / 2f);
                else { sr.localRotation = Quaternion.Euler(0f, 0f, 90f); sr.anchoredPosition = new Vector2(-6f, 0f); }
            }
            if (t.Bidir) BuildBackTip(t, v, tipPivot);
            if (t.Color2 != null) BuildColor2(t, v, tipPivot);
            if (t.Folded) BuildFold(t, v, tipPivot);
            if (_st.Ice != null && _st.Ice[i] > 0) BuildIce(i, v, t.Ice, _st.Ice[i]);
            v.Flash = TapeArt.Img("Flash", v.Body, v.BodyImg.sprite, true);
            v.Flash.color = new Color(1f, 1f, 1f, 0f);
            UiFactory.Stretch(v.Flash.rectTransform);
            v.Rot = Local(UiFactory.Rect("Rot", v.Wrap), 0f, 0f, BodyW, v.L);
            v.Rot.localRotation = Quaternion.Euler(0f, 0f, v.Angle);
            SetRemain(v, v.L, 0f);
            if (_st.IsSpecial(i)) SpecialLook(i, v); // A3.1 özel bant kaplaması
            return v;
        }

        /// <summary>
        /// F13: tepsi kenarındaki örtülü bant (etkin üst bantlara göre) dış kenarda 67 px'te, kenardaki örtülü uçta 10 px kırpılır.
        /// Üst bant kalkınca yeniden hesaplanır; açığa çıkan bant özgün geometrisine döner.
        /// </summary>
        private bool ComputeCuts(int i, TapeView v)
        {
            var t = _lv.Tapes[i];
            bool Cov(TCell cell)
            {
                for (int o = 0; o < _lv.Tapes.Count; o++)
                    if (o != i && _st.Active[o] && _lv.Tapes[o].Layer > t.Layer && TapeRules.Covers(_lv.Tapes[o], cell)) return true;
                return false;
            }
            bool OnEdge(TCell cell, TCell dir) { var n = cell + dir; return n.x < 0 || n.y < 0 || n.x >= _lv.Cols || n.y >= _lv.Rows; }
            int clipOut = 0;
            float tip = 0f, tail = 0f;
            if (EdgeTrim)
            {
                bool hzT = t.Dir.x != 0;
                int lineIdx = hzT ? t.Start.y : t.Start.x, lineMax = hzT ? _lv.Rows - 1 : _lv.Cols - 1;
                if (lineIdx == 0 || lineIdx == lineMax)
                {
                    bool covered = false;
                    for (int q = 0; q < t.Len && !covered; q++) covered = Cov(t.Cell(q));
                    if (covered) clipOut = lineIdx == 0 ? -1 : 1;
                }
                if (OnEdge(t.End, t.Dir) && Cov(t.End)) tip = 10f;
                if (OnEdge(t.Start, t.Dir * -1) && Cov(t.Start)) tail = 10f;
            }
            bool changed = clipOut != v.ClipOut || tip != v.TipCut || tail != v.TailCut;
            v.ClipOut = clipOut; v.TipCut = tip; v.TailCut = tail;
            return changed;
        }

        private readonly HashSet<int> _peeling = new HashSet<int>();

        private void RefreshCuts()
        {
            if (_view == null) return;
            for (int i = 0; i < _view.Length; i++)
            {
                var v = _view[i];
                if (v == null || _peeling.Contains(i) || !_st.Active[i]) continue;
                if (ComputeCuts(i, v)) SetRemain(v, v.L, 0f);
            }
        }

        /// <summary>Bandın alttaki dik bantların üzerinden geçtiği hücreler (bant merkezine göre Unity yereli).</summary>
        private List<Vector2> Crossings(int i)
        {
            var t = _lv.Tapes[i];
            var res = new List<Vector2>();
            Vector2 c = (CellC(t.Start) + CellC(t.End)) / 2f;
            for (int q = 0; q < t.Len; q++)
            {
                var cell = t.Cell(q);
                for (int j = 0; j < _lv.Tapes.Count; j++)
                {
                    var o = _lv.Tapes[j];
                    if (j == i || !_st.Active[j] || o.Layer >= t.Layer || (o.Dir.x != 0) == (t.Dir.x != 0) || !TapeRules.Covers(o, cell)) continue;
                    var p = CellC(cell);
                    res.Add(new Vector2(p.x - c.x, -(p.y - c.y)));
                    break;
                }
            }
            return res;
        }

        /// <summary>Kalan düz gövde (son uçtan sabit): gövde, temas ve yansıyan gölge birlikte kısalır; gölge ofsetleri ekran ekseninde.</summary>
        private static void SetRemain(TapeView v, float remain, float narrow)
        {
            bool vert = v.Dir.x == 0f;
            remain = Mathf.Max(0.01f, remain);
            var tipC = v.Dir * (v.L / 2f - remain / 2f);
            // Gövde tam boyda kalır, son uçtan sabit kırpma maskesi kısalır (uç ve doku sıkışmaz).
            var tipPivot = new Vector2(v.Dir.x > 0 ? 1f : v.Dir.x < 0 ? 0f : 0.5f, v.Dir.y > 0 ? 1f : v.Dir.y < 0 ? 0f : 0.5f);
            Vector2 cs = Vector2.zero;
            if (v.Clip)
            {
                v.Clip.anchorMin = v.Clip.anchorMax = new Vector2(0.5f, 0.5f);
                v.Clip.pivot = tipPivot;
                v.Clip.anchoredPosition = v.Dir * (v.L / 2f);
                // F13: örtülü kenar bandı dış kenarda 67 px'te kırpılır (146 px kulakçık taşmaz; düz gövde 135 px etkilenmez).
                float acr = vert ? BodyW + 70f : 210f;
                float cut = v.ClipOut != 0 ? acr / 2f + 67f : acr;
                float along = remain;
                if (v.TipCut > 0f) { along -= v.TipCut; v.Clip.anchoredPosition -= v.Dir * v.TipCut; }
                if (v.TailCut > 0f && remain >= v.L - 0.5f) along -= v.TailCut;
                along = Mathf.Max(0.01f, along);
                v.Clip.sizeDelta = vert ? new Vector2(cut, along) : new Vector2(along, cut);
                if (v.ClipOut != 0)
                {
                    float sh = (acr / 2f - 67f) / 2f * v.ClipOut;
                    v.Clip.anchoredPosition += vert ? new Vector2(-sh, 0f) : new Vector2(0f, -sh);
                }
                // Kırpma alanı kaydıysa içerik (gövde, gölge, köprü) yerinde kalsın.
                cs = v.Clip.anchoredPosition - v.Dir * (v.L / 2f);
                if (v.KidBase == null)
                {
                    v.KidBase = new Dictionary<RectTransform, Vector2>();
                    foreach (RectTransform k in v.Clip) if (k != v.Body) v.KidBase[k] = k.anchoredPosition;
                }
                foreach (var kv in v.KidBase) if (kv.Key) kv.Key.anchoredPosition = kv.Value - cs;
                v.Clip.localScale = vert ? new Vector3(1f - narrow, 1f, 1f) : new Vector3(1f, 1f - narrow, 1f);
            }
            if (v.Body)
            {
                v.Body.anchorMin = v.Body.anchorMax = v.Body.pivot = tipPivot;
                v.Body.anchoredPosition = -cs;
                v.Body.sizeDelta = vert ? new Vector2(BodyW, v.L) : new Vector2(v.L, BodyH);
            }
            // F13: kenardaki örtülü uçta gölge de kısalır (üstteki bandın kenarından taşmaz).
            float tc = v.TipCut, lc = v.TailCut > 0f && remain >= v.L - 0.5f ? v.TailCut : 0f;
            float shAlong = remain + 48f - (tc > 0f ? tc + 24f : 0f) - (lc > 0f ? lc + 24f : 0f);
            tipC += v.Dir * ((lc > 0f ? lc + 24f : 0f) - (tc > 0f ? tc + 24f : 0f)) / 2f;
            Vector2 sz = vert ? new Vector2(BodyW + 48f, shAlong) : new Vector2(shAlong, BodyW + 48f);
            float pk = Mathf.Clamp01(v.Press), shK = 1f - 0.6f * pk;
            if (v.Cast) { var r = v.Cast.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f); r.sizeDelta = sz * Mathf.Lerp(1f, 0.97f, pk); r.anchoredPosition = tipC + new Vector2(3f, -8f) * shK; v.Cast.color = new Color(1f, 1f, 1f, 1f - 0.2f * pk); }
            if (v.Contact) { var r = v.Contact.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f); r.sizeDelta = sz; r.anchoredPosition = tipC + new Vector2(1f, -3f) * shK; }
            if (v.BodyImg) { float b = 1f - 0.12f * pk; v.BodyImg.color = new Color(b, b, b, 1f); }
        }

        private void Flash(int i, float delay, float dur, float peak, int times = 1)
        {
            var f = _view != null && i >= 0 && i < _view.Length && _view[i] != null ? _view[i].Flash : null;
            if (!f) return;
            T(delay, dur, p => { if (f) f.color = new Color(1f, 1f, 1f, peak * Mathf.Abs(Mathf.Sin(p * Mathf.PI * times))); });
        }

        // ---- Canlılar --------------------------------------------------------------------------------------------------------------
        /// <summary>Bant aralığından bakan canlı: başın düz tabanı hücrenin ön kenarı (merkez +22), 144 px genişlik, ışın almaz.</summary>
        private void BuildCritters()
        {
            for (int i = _over.childCount - 1; i >= 0; i--) Kill(_over.GetChild(i).gameObject);
            _peek = new TapeCritter[_lv.Animals.Count];
            for (int a = 0; a < _lv.Animals.Count; a++)
            {
                if (_st.Rescued[a]) continue;
                var c = CellC(_lv.Animals[a]);
                var cr = new TapeCritter(_over, Kind(a), false, 7919 * (a + 1) + _lv.Id);
                cr.Root.anchoredPosition = new Vector2(c.x, -(c.y + 22f));
                cr.Root.localScale = Vector3.one * (PeekW() / 512f);
                int top0 = TapeRules.Top(_lv, _st, _lv.Animals[a]);
                cr.AddOpening(top0 >= 0 ? _lv.Tapes[top0].Color : null, top0 >= 0 && _lv.Tapes[top0].Dir.x != 0);
                _peek[a] = cr;
                Pocket(a, _st.Active);
            }
            KeyLips(_st.Active, false);
        }

        /// <summary>Kurtarma grubu (su maskesi, temas gölgesi, canlı) — F18 çizim sırası için.</summary>
        private readonly Dictionary<int, RectTransform[]> _rescueGroup = new Dictionary<int, RectTransform[]>();

        private void ToFront(RectTransform[] grp)
        {
            foreach (var g in grp) if (g && g.parent != _fx) g.SetParent(_fx, false);
            foreach (var g in grp) if (g) g.SetAsLastSibling();
        }

        /// <summary>Kıvrım geçti, canlı kurtulmadı: 140 ms'de açıklıktan yeniden çıkar (yeni üst bandın dudağıyla).</summary>
        private void Emerge(int a)
        {
            var cr = _peek != null && a < _peek.Length ? _peek[a] : null;
            if (cr == null) return;
            float h0 = cr.DuckHead, f0 = cr.Fade;
            T(0f, 0.14f, p =>
            {
                if (!cr.Root) return;
                float e = GlassArt.EO(p);
                cr.Duck(h0 * (1f - e), h0 * (1f - e));
                cr.Fade = Mathf.Lerp(f0, 1f, Mathf.Clamp01(p * 2f));
            });
        }

        /// <summary>R16: tek canlı 168, iki 158, üç 150, dört ve üstü 144 px.</summary>
        private float PeekW() => _lv.Animals.Count <= 1 ? 168f : _lv.Animals.Count == 2 ? 158f : 150f;

        /// <summary>Canlı hücresinin bant ekseni üzerindeki konumu (Rot yereli, sarılma kenarı -L/2 → +L/2).</summary>
        private float Along(int t, TCell cell)
        {
            var d = _lv.Tapes[t];
            Vector2 c = (CellC(d.Start) + CellC(d.End)) / 2f, q = CellC(cell);
            return Vector2.Dot(new Vector2(q.x - c.x, -(q.y - c.y)), new Vector2(d.Dir.x, d.Dir.y));
        }

        /// <summary>Canlının hücresindeki en üst bandın rengi (ön dudak); örtü yoksa null.</summary>
        private string TopColor(int a)
        {
            int t = TapeRules.Top(_lv, _st, _lv.Animals[a]);
            return t >= 0 ? _lv.Tapes[t].Color : null;
        }

        /// <summary>A3.1: özel bandın cep dudağı elektrik mavisi.</summary>
        private string LipColor(int t) => _st.IsCross(t) ? "yellow" : _st.IsSpecial(t) ? "special" : _lv.Tapes[t].Color;

        private void RefreshLips()
        {
            if (_peek == null) return;
            for (int a = 0; a < _peek.Length; a++)
            {
                int t = TapeRules.Top(_lv, _st, _lv.Animals[a]);
                _peek[a]?.SetLip(t >= 0 ? LipColor(t) : null, t >= 0 && _lv.Tapes[t].Dir.x != 0);
                Pocket(a, _st.Active);
            }
        }

        /// <summary>
        /// F23: canlı hücresini örten etkin bantlar alttan üste sıralanır; 1/2/3 katmanda canlı ölçeği 1/.98/.96, 0/5/9 px aşağı.
        /// </summary>
        private void Pocket(int a, bool[] active)
        {
            var cr = _peek != null && a < _peek.Length ? _peek[a] : null;
            if (cr == null || _st.Rescued[a]) return;
            var cell = _lv.Animals[a];
            var list = new List<int>();
            for (int i = 0; i < _lv.Tapes.Count; i++) if (active[i] && TapeRules.Covers(_lv.Tapes[i], cell)) list.Add(i);
            list.Sort((x, y) => _lv.Tapes[x].Layer.CompareTo(_lv.Tapes[y].Layer));
            int n = Mathf.Clamp(list.Count, 1, 3);
            float sc = n == 1 ? 1f : n == 2 ? 0.98f : 0.96f, down = n == 1 ? 0f : n == 2 ? 5f : 9f;
            var c = CellC(cell);
            cr.Root.localScale = Vector3.one * (PeekW() / 512f) * sc;
            cr.Root.anchoredPosition = new Vector2(c.x, -(c.y + 22f + down));
            var cols = new List<string>();
            foreach (int i in list) cols.Add(_lv.Tapes[i].Color);
            // Üç katmandan fazlası varsa en alttaki kurtarma bandı ve üstteki iki engel gösterilir.
            if (cols.Count > 3) cols = new List<string> { cols[0], cols[cols.Count - 2], cols[cols.Count - 1] };
            cr.SetPocket(cols);
        }

        /// <summary>Canlının göz hizası (tuval): kök ön kenarın ~40 px üstü.</summary>
        private Vector2 EyeC(int a) => CellC(_lv.Animals[a]) + new Vector2(0f, -18f);

        private void LookAll(Vector2 target, bool hold)
        {
            if (_peek == null) return;
            var near = new List<int>();
            for (int a = 0; a < _peek.Length; a++) if (_peek[a] != null) near.Add(a);
            near.Sort((x, y) => (EyeC(x) - target).sqrMagnitude.CompareTo((EyeC(y) - target).sqrMagnitude));
            for (int n = 0; n < near.Count; n++)
            {
                var cr = _peek[near[n]];
                cr.Amplitude = near.Count >= 4 && n >= 2 ? 0.4f : 1f;
                cr.LookAt(target - EyeC(near[n]), hold);
            }
        }

        private void ReleaseLookAll()
        {
            if (_peek == null) return;
            foreach (var cr in _peek) cr?.ReleaseLook();
        }

        // ---- Dokunma -----------------------------------------------------------------------------------------------------------------
        private void BuildHit()
        {
            var hit = UiFactory.Image("Hit", _boardRoot ? _boardRoot : _col, null, new Color(0f, 0f, 0f, 0f));
            hit.raycastTarget = true;
            _hit = Put(hit.rectTransform, 540f, BY + _lv.Rows * P / 2f, _lv.Cols * P, _lv.Rows * P);
            var ptr = hit.gameObject.AddComponent<GlassPointer>();
            ptr.Down = e =>
            {
                if (_spHand) HideSpoolHand();
                if (_cutMode && _drag == null) { CutDown(e); return; }
                if (_heatMode && _drag == null) { HeatDown(e); return; }
                if (_drag != null || !CellAt(e, out var cell)) return;
                if (!_busy && !SheetOpenForTest) LookAll(CellC(cell), true);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_hit, e.position, e.pressEventCamera, out var lp);
                if (_mech == null && (_lv.Zippers.Count > 0 || _lv.Spools.Count > 0) && MechDown(cell, lp, e.pointerId)) return;
                int t = TapeAt(cell);
                if (t < 0) return;
                _dragId = e.pointerId;
                BeginDrag(t, lp);
            };
            ptr.Drag = e =>
            {
                if (_mech != null && e.pointerId == _mech.Id && RectTransformUtility.ScreenPointToLocalPointInRectangle(_hit, e.position, e.pressEventCamera, out var mp)) { MechMove(mp); return; }
                if (_pendBidir >= 0 && e.pointerId == _dragId &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_hit, e.position, e.pressEventCamera, out var bp))
                {
                    int bt = _pendBidir;
                    var bv = _view[bt];
                    float proj = bv != null ? Vector2.Dot(bp - _pendDown, bv.Dir) : 0f;
                    if (Mathf.Abs(proj) < 12f) return;
                    if (proj < 0f) FlipBidir(bt);
                    BeginDrag(bt, _pendDown);
                }
                if (_drag == null || e.pointerId != _dragId) return;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_hit, e.position, e.pressEventCamera, out var lp)) DragTo(lp);
            };
            ptr.Up = e =>
            {
                if (_spPrev >= 0) { int sp = _spPrev; _spPrev = -1; if (_st.Active[sp]) SpecialPreview(sp, false); }
                if (_mech != null && e.pointerId == _mech.Id) { ReleaseLookAll(); MechUp(); return; }
                if (_pendBidir >= 0 && e.pointerId == _dragId) { _pendBidir = -1; _pressed = -1; ReleaseLookAll(); return; }
                if (_drag == null || e.pointerId != _dragId) return;
                ReleaseLookAll();
                EndDrag();
            };
        }

        private int _pressed = -1, _dragId;
        private bool _cutMode;
        private int _cutSel = -1;
        private RectTransform _cutBtn, _cutCatch;
        private Image _cutBadge;
        private Text _cutCount, _cutTip;
        private float _tutAlpha;

        // ---- Sürükleyerek soyma ----------------------------------------------------------------------------------------------------
        /// <summary>Parmakla sürüklenen soyma: rulo parmağı izler, engelde durur; <see cref="DragCommit"/> oranını geçip bırakılırsa tamamlanır, yoksa geri yapışır.</summary>
        private sealed class PeelHandle
        {
            public int T;
            public float L, Pulled, Lift, Max = float.MaxValue, Gain = 1f, Dur;
            public float Target, Avail, Over, PulseT0 = -1f, ContactT0 = -1f, LastWarn = -10f, CommitT0 = -1f, Peak;
            public bool Armed = true;
            public Vector2 StopCell;
            public Vector2 Down, Dir;
            public bool Cancelled, Committed, Warned, Half, Visual;
            public Action<float> Set;
            public Action<List<(float at, Action fn)>, int, bool> Finish;
            public Action Cancel;
        }

        /// <summary>Bırakınca bandın kendiliğinden söküldüğü oran (2027-01-01 yapımcı: %50 → %35).</summary>
        public const float DragCommit = 0.35f;

        private PeelHandle _drag;

        private int _pendBidir = -1, _spPrev = -1;
        private Vector2 _pendDown;

        private void BeginDrag(int t, Vector2 down)
        {
            var v = _view[t];
            if (v == null) return;
            if (_lv.Tapes[t].Folded) { Blocked(t); return; }   // P08: kıvrık bant yalnız zincirle
            // P05: çift yönlü bantta yön, sürüklemenin ilk 12 px'iyle seçilir; o ana dek yalnız basılma.
            if ((_lv.Tapes[t].Bidir || _st.IsSpecial(t)) && _pendBidir != t && _drag == null && TapeRules.CanPeel(_lv, _st, t))
            {
                if (_st.IsSpecial(t)) { SpecialPreview(t, true); _spPrev = t; }
                _pendBidir = t;
                _pendDown = down;
                _pressed = t;
                HideHand();
                PressAnim(v);
                return;
            }
            _pendBidir = -1;
            _pressed = t;
            var h = new PeelHandle { T = t, L = v.L, Down = down, Dir = v.Dir };
            // Parmağın gidebileceği yol (ekran kenarına kadar) bandın boyundan kısaysa rulo parmaktan hızlı ilerler.
            bool hz = v.Dir.x != 0f;
            float half = hz ? 540f : 1170f;
            float avail = half - Vector2.Dot(down, v.Dir) - 40f;
            h.Gain = Mathf.Clamp(v.L / Mathf.Max(1f, avail), 1f, 4f);
            h.Avail = Mathf.Max(40f, avail);
            // Engel: rulonun önündeki ilk örtülü hücre.
            var td = _lv.Tapes[t];
            float stop = float.MaxValue;
            for (int q = 0; q < td.Len; q++)
            {
                var c = td.Cell(q);
                for (int o = 0; o < _lv.Tapes.Count; o++)
                    if (o != t && _st.Active[o] && _lv.Tapes[o].Layer > td.Layer && TapeRules.Covers(_lv.Tapes[o], c))
                    { float sa = Along(t, c) - 75f; if (sa < stop) { stop = sa; h.StopCell = CellC(c); } break; }
            }
            _drag = h;
            HideHand();
            PressAnim(v);
            PeelTape(t, 0.105f, true, 0, 1, false, null, DragCov(t), h, stop);
        }

        private List<(int a, float sa, Vector2 from)> DragCov(int t)
        {
            var td = _lv.Tapes[t];
            var cov = new List<(int a, float sa, Vector2 from)>();
            for (int a = 0; a < _lv.Animals.Count; a++)
            {
                if (_st.Rescued[a] || !TapeRules.Covers(td, _lv.Animals[a])) continue;
                cov.Add((a, Along(t, _lv.Animals[a]), new Vector2(-td.Dir.x, td.Dir.y) * 120f));
            }
            return cov;
        }

        /// <summary>
        /// F27: kazanç sürükleme boyunca sabit eğri — ilk hareket bire bir, ekran kenarına doğru hafif hızlanır (kenarda tam boy).
        /// F30: engelde rulo durur; fazla itme 40 px'e kadar gerilim olur; 24 px geri çekilip 300 ms geçince uyarı yeniden kurulur.
        /// </summary>
        private void DragTo(Vector2 lp)
        {
            var h = _drag;
            if (h == null || h.Cancelled || h.Committed) return;
            float d = Mathf.Max(0f, Vector2.Dot(lp - h.Down, h.Dir));
            float want = h.Avail >= h.L ? d : d + (h.L - h.Avail) * Mathf.Pow(Mathf.Clamp01(d / h.Avail), 2f);
            want = Mathf.Min(want, h.L + 60f);
            h.Over = Mathf.Max(0f, want - h.Max);
            if (want >= h.Max && h.Max < h.L)
            {
                if (!h.Warned && _now - h.LastWarn >= 0.3f) { h.Warned = true; h.LastWarn = _now; h.ContactT0 = _now; WarnBlocked(h.T); TutorialSay("Önce parlayan bandı kaldır!"); }
            }
            else if (want < h.Max - 24f) h.Warned = false;
            h.Target = Mathf.Clamp(want, 0f, Mathf.Min(h.Max, h.L));
            if (!h.Visual) h.Pulled = h.Target;
        }

        /// <summary>F27: rulo parmağı 16 ms gecikmeyle izler, en çok 14 px geride kalır.</summary>
        private void DragFollow(float dt)
        {
            var h = _drag;
            if (h == null || !h.Visual || h.Cancelled || h.Committed) return;
            float cur = h.Pulled, tg = h.Target;
            cur += (tg - cur) * (1f - Mathf.Exp(-dt / 0.016f));
            if (Mathf.Abs(tg - cur) > 14f) cur = tg - Mathf.Sign(tg - cur) * 14f;
            if (Mathf.Abs(tg - cur) < 0.05f) cur = tg;
            // F28: eşik geçişi bir kez (yeniden kurma 6 puan altında).
            bool open = h.Max >= h.L;
            if (open && h.Armed && cur >= h.L * DragCommit) { h.Armed = false; h.PulseT0 = _now; Sound?.Invoke("ui-stone-tap", 6f, 0.55f); Haptic?.Invoke(0); TutorialSay("Şimdi bırak!"); }
            else if (!h.Armed && cur < h.L * (DragCommit - 0.06f)) h.Armed = true;
            if (cur >= h.L * 0.15f && h.Peak < 0.15f) TutorialSay("Biraz daha sürükle!");
            h.Peak = Mathf.Max(h.Peak, cur / h.L);
            h.Set?.Invoke(cur);
        }

        private void EndDrag()
        {
            var h = _drag;
            _drag = null;
            _pressed = -1;
            if (h == null) return;
            if (h.Visual && h.Pulled >= h.L * DragCommit && h.Max >= h.L && TapeRules.CanPeel(_lv, _st, h.T)) { CommitDrag(h); return; }
            h.Cancelled = true;
            if (h.Visual && h.Pulled > 20f && h.Max >= h.L) TutorialSay("Biraz daha sürükle!");
            h.Cancel?.Invoke();
            var v = _view[h.T];
            if (!h.Visual && v != null) T(0f, 0.09f, p => { if (v.Body) { v.Press = Mathf.Lerp(v.Press, 0f, p); SetRemain(v, v.L, 0f); } });
        }

        private void CommitDrag(PeelHandle h)
        {
            int t = h.T;
            var before = _st.Clone();
            var turn = TapeRules.Tap(_lv, _st, t);
            if (turn == null) { h.Cancelled = true; h.Cancel?.Invoke(); return; }
            h.Committed = true;
            h.CommitT0 = _now;
            KillHand();
            _history.Push(before);
            LogAct(_lv.Tapes[t].Id);
            TutorialStep(t);
            Sound?.Invoke("ui-stone-tap", 0f, 1f);
            RefreshMoves(true);
            PlayTurn(turn, before, h);
        }

        /// <summary>F24: 0–65 ms belirgin sıkışma (kalınlık 0,90, 4 px aşağı, parlaklık 0,88, gölge yaklaşır), 65–105 ms esneyerek geri gelir.</summary>
        private void PressAnim(TapeView v)
        {
            T(0f, 0.065f, p =>
            {
                if (!v.Body) return;
                float e = GlassArt.EO(p);
                v.Press = e;
                v.Wrap.anchoredPosition = v.Base + new Vector2(0f, -4f * e);
                SetRemain(v, v.L, 0.10f * e);
            }, () =>
            {
                T(0f, 0.04f, p =>
                {
                    if (!v.Body) return;
                    float k = p < 0.6f ? Mathf.Lerp(1f, -0.25f, GlassArt.EO(p / 0.6f)) : Mathf.Lerp(-0.25f, 0f, (p - 0.6f) / 0.4f);
                    v.Press = Mathf.Max(0f, k);
                    v.Wrap.anchoredPosition = v.Base + new Vector2(0f, -4f * Mathf.Max(0f, k));
                    SetRemain(v, v.L, 0.10f * k);
                }, () => { if (v.Wrap) { v.Press = 0f; v.Wrap.anchoredPosition = v.Base; } });
            });
        }

        /// <summary>Engele dayanma: yanal ±4 px titreşim (130 ms), engel bantları parlar, haptik.</summary>
        private void WarnBlocked(int t)
        {
            Sound?.Invoke("tape-deny", 0f, 0.7f); // 2026-12-23 yapımcı: çözülmeyen banda "dıdıt" uyarısı
            Haptic?.Invoke(1);
            var v = _view[t];
            if (v != null && v.Wrap)
            {
                // F39 6.1: ileri 10 px dayanır (65 ms), 4 px geri esner (145 ms), 230 ms'de yerine oturur.
                var fw = v.Dir;
                T(0f, 0.23f, p =>
                {
                    if (!v.Wrap) return;
                    float ms = p * 230f;
                    float d = ms < 65f ? 10f * GlassArt.EO(ms / 65f) : ms < 145f ? Mathf.Lerp(10f, -4f, GlassArt.ES((ms - 65f) / 80f)) : Mathf.Lerp(-4f, 0f, GlassArt.ES((ms - 145f) / 85f));
                    v.Wrap.anchoredPosition = v.Base + fw * d;
                    float sq = ms < 65f ? Mathf.Lerp(1f, 1.07f, ms / 65f) : ms < 145f ? Mathf.Lerp(1.07f, 0.98f, (ms - 65f) / 80f) : Mathf.Lerp(0.98f, 1f, (ms - 145f) / 85f);
                    v.Wrap.localScale = Vector3.one * sq;
                }, () => { if (v.Wrap) { v.Wrap.anchoredPosition = v.Base; v.Wrap.localScale = Vector3.one; } });
            }
            // Engel bant 520 ms boyunca iki kez parlar.
            foreach (int b in TapeRules.Blockers(_lv, _st, t)) Flash(b, 0.065f, 0.26f, 0.52f, 2);
        }

        private bool CellAt(PointerEventData e, out TCell cell)
        {
            cell = default;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_hit, e.position, e.pressEventCamera, out var lp)) return false;
            float x = lp.x + _lv.Cols * P / 2f, y = _lv.Rows * P / 2f - lp.y;
            int cx = Mathf.FloorToInt(x / P), row = Mathf.FloorToInt(y / P);
            if (cx < 0 || row < 0 || cx >= _lv.Cols || row >= _lv.Rows) return false;
            cell = new TCell(cx, _lv.Rows - 1 - row);
            return true;
        }

        private int TapeAt(TCell cell) => _busy || SheetOpenForTest ? -1 : TapeRules.Top(_lv, _st, cell);

        /// <summary>Banda dokunuş: serbestse sarılır (zinciriyle), değilse gerilip geri yapışır ve engelleri gösterir (hamle harcamaz).</summary>
        public bool TapTape(int t)
        {
            if (_busy || SheetOpenForTest || t < 0 || !_st.Active[t]) return false;
            if (!TapeRules.CanPeel(_lv, _st, t) || _lv.Tapes[t].Folded) { Blocked(t); return false; }
            var before = _st.Clone();
            var turn = TapeRules.Tap(_lv, _st, t);
            if (turn == null) return false;
            _history.Push(before);
            LogAct(_lv.Tapes[t].Id);
            TutorialStep(t);
            Sound?.Invoke("ui-stone-tap", 0f, 1f);
            RefreshMoves(true); // H21: sayaç manuel hamle kabul edilince düşer, zincir ikinci kez düşürmez.
            PlayTurn(turn, before);
            return true;
        }

        /// <summary>Engelli çekiş: kavra (3 kare), 12 px geril ve %4 daral (7), geri yapış (10), otur (13).</summary>
        private float _denyAt = -10f;

        private void Blocked(int t)
        {
            _logDenied++;
            if (_lv.Locks.Count > 0) LockShake(TapeRules.LockedBy(_lv, _st, t));
            MechHeld(t);
            // 2026-12-23 yapımcı: çözülmeyen banda "dıdıt" uyarısı; V3.2 H: soyma sesinin %55'i, tek hafif haptik, 350 ms tekrar koruması.
            if (_now - _denyAt >= 0.35f)
            {
                _denyAt = _now;
                Sound?.Invoke("tape-deny", 0f, 0.55f);
                Haptic?.Invoke(0);
            }
            var v = _view[t];
            if (v != null)
            {
                T(0f, 13 * F, p =>
                {
                    if (!v.Wrap) return;
                    float f = p * 13f, pull;
                    if (f < 3f) pull = 0f;
                    else if (f < 7f) pull = GlassArt.EO((f - 3f) / 4f);
                    else if (f < 10f) pull = Mathf.Lerp(1f, -0.25f, GlassArt.EI((f - 7f) / 3f));
                    else pull = Mathf.Lerp(-0.25f, 0f, (f - 10f) / 3f);
                    v.Wrap.anchoredPosition = v.Base + v.Dir * (12f * pull);
                    SetRemain(v, v.L, 0.04f * Mathf.Max(0f, pull));
                }, () => { if (v.Wrap) { v.Wrap.anchoredPosition = v.Base; SetRemain(v, v.L, 0f); } });
            }
            // F30: engel bandı çift ışık (70/150/225/330 ms; alfa .48/.38) + temas hücresinde 140 px fildişi ışık (alfa .24).
            foreach (int b in TapeRules.Blockers(_lv, _st, t))
            {
                var f = _view[b] != null ? _view[b].Flash : null;
                if (!f) continue;
                T(0f, 0.33f, p =>
                {
                    if (!f) return;
                    float ms = p * 330f;
                    float a = ms < 70f ? 0.32f * ms / 70f : ms < 150f ? 0.32f * (1f - (ms - 70f) / 80f) : ms < 225f ? 0.26f * (ms - 150f) / 75f : 0.26f * (1f - (ms - 225f) / 95f); // V3.2 H: 320 ms, alfa .32
                    f.color = new Color(1f, 1f, 1f, a);
                });
            }
            if (_drag != null && _drag.T == t && _drag.Max < _drag.L)
            {
                var sc = _drag.StopCell;
                var g = Art("BlockGlow", _fx, "FX/TapeBlockContactGlow");
                var gr = Put(g.rectTransform, sc.x, sc.y, 140f, 140f);
                g.color = new Color(1f, 1f, 1f, 0f);
                var dh = _drag;
                T(0f, 0.33f, p =>
                {
                    if (!g) return;
                    float ms = p * 330f;
                    float a = ms < 70f ? 0.24f * ms / 70f : ms < 150f ? 0.24f * (1f - (ms - 70f) / 80f) : ms < 225f ? 0.19f * (ms - 150f) / 75f : 0.19f * (1f - (ms - 225f) / 105f);
                    g.color = new Color(1f, 1f, 1f, a);
                }, () =>
                {
                    // F37: itmeye devam ettikçe düşük seviyeli vurgu (temas ışığı .14, kenar ışığı .18); bırakınca 120 ms'de söner.
                    float sus = 0f;
                    var blk = TapeRules.Blockers(_lv, _st, t);
                    T(0f, 30f, q =>
                    {
                        if (!g) return;
                        bool push = _drag == dh && dh != null && !dh.Cancelled && dh.Over > 0.5f;
                        sus = Mathf.MoveTowards(sus, push ? 1f : 0f, 1f / (0.12f * 60f));
                        if (g) g.color = new Color(1f, 1f, 1f, 0.14f * sus);
                        foreach (int b in blk) { var f = _view[b] != null ? _view[b].Flash : null; if (f) f.color = new Color(1f, 1f, 1f, 0.18f * sus); }
                        if (!push && sus <= 0f && g) { Kill(g.gameObject); }
                    }, () => { if (gr) Kill(gr.gameObject); });
                });
            }
        }

        // ---- Sarılma ---------------------------------------------------------------------------------------------------------------
        // Premium His V1 (F34/F35): elle sarım 2→8 hücre 340→580 ms; zincirle 300→480 ms (bütçe gerekirse 240 ms'ye iner).
        private static float PullSec(int len) => 0.26f + 0.04f * len;
        private static float AutoPullSec(int len) => Mathf.Lerp(0.30f, 0.48f, Mathf.InverseLerp(2f, 8f, len));
        private readonly Dictionary<int, float> _pullDur = new Dictionary<int, float>();

        /// <summary>F34 sarım eğrisi: (0,0) (.15,.09) (.40,.34) (.70,.76) (.90,.96) (1,1) — monoton kübik; ortada hızlanır, sonda ağır oturur.</summary>
        private static readonly float[] SarX = { 0f, 0.15f, 0.40f, 0.70f, 0.90f, 1f }, SarY = { 0f, 0.09f, 0.34f, 0.76f, 0.96f, 1f };
        private static float[] _sarM;
        private static float Sarim(float t)
        {
            t = Mathf.Clamp01(t);
            int n = SarX.Length;
            if (_sarM == null)
            {
                var d = new float[n - 1];
                for (int i = 0; i < n - 1; i++) d[i] = (SarY[i + 1] - SarY[i]) / (SarX[i + 1] - SarX[i]);
                _sarM = new float[n];
                _sarM[0] = d[0]; _sarM[n - 1] = d[n - 2];
                for (int i = 1; i < n - 1; i++) _sarM[i] = d[i - 1] * d[i] <= 0f ? 0f : 2f / (1f / d[i - 1] + 1f / d[i]);
            }
            int k = 0;
            while (k < n - 2 && t > SarX[k + 1]) k++;
            float h = SarX[k + 1] - SarX[k], u = (t - SarX[k]) / h, u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * SarY[k] + (u3 - 2f * u2 + u) * h * _sarM[k] + (-2f * u3 + 3f * u2) * SarY[k + 1] + (u3 - u2) * h * _sarM[k + 1];
        }

        /// <summary>F35 2.4: zincirin son sarımı için üst sınır (s).</summary>
        private static float ChainBudget(int n) => n <= 1 ? 0.58f : n == 2 ? 1.2f : n == 3 ? 1.75f : n == 4 ? 2.25f : n == 5 ? 2.75f : n == 6 ? 3.15f : n == 7 ? 3.6f : 4.2f;

        /// <summary>Yakalama doğrulaması (F17): son kare soyulma geometrisi.</summary>
        public static bool DebugPeel;
        /// <summary>F13 kenar kırpımı: alttaki üçüncü katmanı açığa çıkardığı için kapalı (karar bekliyor).</summary>
        public static bool EdgeTrim = true;
        public static string PeelDebug = "";

        private void PlayTurn(TapeTurn turn, TapeState before, PeelHandle drag = null)
        {
            _busy = true;
            if (turn.Combo >= 3) ComboMade?.Invoke(_index, turn.Combo);
            if (turn.Peeled.Count > 0 && before.IsSpecial(turn.Peeled[0])) SpecialUsed?.Invoke(_index, before.IsCross(turn.Peeled[0]));
            var active = (bool[])before.Active.Clone();
            var nearDone = new HashSet<int>();
            var iceNow = before.Ice != null ? (int[])before.Ice.Clone() : null;
            for (int k = 0; k < turn.Peeled.Count && k < turn.Reversed.Count; k++)
                if (turn.Reversed[k] && !(k == 0 && drag != null)) FlipBidir(turn.Peeled[k]);
            int thawSeq = 0;
            // F35 zaman çizelgesi: halkalar arası 180 ms ışık aktarımı (3. halkadan itibaren bütçe gerekirse 110 ms),
            // zincirle sarım 300–480 ms (gerekirse 240 ms'ye kadar). Elle: kıvrım 95→180 ms, gerilim, sarım.
            int nP = turn.Peeled.Count;
            var pulls = new float[nP];
            var gaps = new float[nP];
            for (int k = 0; k < nP; k++)
            {
                int tk = turn.Peeled[k];
                bool man = k == 0, drg = man && drag != null;
                if (drg)
                {
                    // F34 1.4: %50'de 0,26+0,04×hücre s, %100'e doğru doğrusal kısalır (eğim 0,08×hücre); %100'de bekleme yok.
                    float f = drag.L > 1f ? Mathf.Clamp01(drag.Pulled / drag.L) : 1f;
                    int ln = _lv.Tapes[tk].Len;
                    drag.Dur = drag.L - drag.Pulled < 1f ? 0.016f : Mathf.Max(0.18f, PullSec(ln) - 0.08f * ln * (f - 0.5f));
                    pulls[k] = drag.Dur;
                }
                else pulls[k] = man ? PullSec(_lv.Tapes[tk].Len) : AutoPullSec(_lv.Tapes[tk].Len);
                gaps[k] = k == 0 ? 0f : 0.18f;
            }
            // Kıvrık bant zincirde 300 ms'de açılır; açılış bitmeden sarılmaz.
            var extra = new float[nP];
            for (int k = 1; k < nP; k++) if (_lv.Tapes[turn.Peeled[k]].Folded) extra[k] = 0.22f;
            float Total()
            {
                float tt = 0f;
                for (int k = 0; k < nP; k++) tt += gaps[k] + extra[k] + (k == 0 ? (drag != null ? 0f : 0.23f) : 0.04f) + pulls[k];
                return tt;
            }
            if (turn.Blast) for (int k = 1; k < nP; k++) pulls[k] = 0.27f;
            float budget = turn.Blast ? float.MaxValue : ChainBudget(nP);
            if (Total() > budget) for (int k = 2; k < nP; k++) gaps[k] = 0.11f;
            if (Total() > budget)
            {
                float over = Total() - budget, room = 0f;
                for (int k = 2; k < nP; k++) room += pulls[k] - 0.24f;
                if (room > 0f) for (int k = 2; k < nP; k++) pulls[k] -= (pulls[k] - 0.24f) * Mathf.Min(1f, over / room);
            }
            float at = 0f, prevEnd = 0f;
            if (turn.Blast) { BlastFx(turn); foreach (int sp in turn.Triggered) (turn.Cross ? _goldRoll : _blueRoll).Add(sp); }
            // V3.1 M01: bu turda açılan kilitlerin bitiş anı (bant → s); zincir kilitli banda ulaştıysa sarım açılışı bekler (§6.4).
            var lockDone = new Dictionary<int, float>();
            float unlockEnd = 0f, unlockLast = -1f;
            var hpNow = _lv.Stones.Count > 0 ? (int[])before.StoneHp.Clone() : null;
            for (int k = 0; k < turn.Peeled.Count; k++)
            {
                int t = turn.Peeled[k];
                int link = k;
                bool manual = k == 0;
                bool dragged = manual && drag != null;
                float pullAt = dragged ? 0f : manual ? 0.23f : 0.10f;
                float pull = pulls[k];
                _pullDur[t] = pull;
                float start = k == 0 ? 0f : turn.Blast ? BlastStart(turn, t) : prevEnd + gaps[k] - 0.06f + extra[k]; // P12: dalga dalga
                if (lockDone.TryGetValue(t, out var ldone) && start < ldone) { prevEnd += ldone - start; start = ldone; }
                if (k > 0 && !turn.Blast) ChainLink(turn.Peeled[k - 1], t, k, nP, prevEnd, gaps[k], turn.Reversed.Count > k - 1 && turn.Reversed[k - 1]);
                if (!turn.Blast && !turn.Heat && nP > 1) ComboStep(t, k + 1, start + pullAt);
                var rescued = turn.Rescued[k];
                // Canlı tepkileri: komşu bant sarılırken şaşkınlık (zincir başına bir kez), üstünde tek bant kalınca heyecan.
                var nearNow = new List<(int a, Vector2 dir)>();
                var lastNow = new List<int>();
                var td = _lv.Tapes[t];
                for (int a = 0; a < _lv.Animals.Count; a++)
                {
                    if (before.Rescued[a] || rescued.Contains(a)) continue;
                    var ac = _lv.Animals[a];
                    int cnt0 = Count(active, ac);
                    if (!TapeRules.Covers(td, ac) && !nearDone.Contains(a))
                        for (int q = 0; q < td.Len; q++)
                        {
                            var d = td.Cell(q) - ac;
                            if (Math.Abs(d.x) + Math.Abs(d.y) != 1) continue;
                            nearNow.Add((a, CellC(td.Cell(q)) - CellC(ac)));
                            nearDone.Add(a);
                            break;
                        }
                    active[t] = false;
                    if (cnt0 >= 2 && Count(active, ac) == 1) lastNow.Add(a);
                    active[t] = true;
                }
                active[t] = false;
                if (iceNow != null && k < turn.Thawed.Count)
                    foreach (int ti in turn.Thawed[k])
                    {
                        int tti = ti, ra = --iceNow[ti], sq = thawSeq++;
                        // Mantık anında; görsel, aynı renk bant sarılmaya başlarken (zinciri geciktirmez).
                        After(start + pullAt + 0.04f, () => ThawFx(tti, ra, sq));
                    }
                int tt0 = t;
                if (k > 0 && _lv.Tapes[t].Folded) UnfoldFx(t, Mathf.Max(0f, start - extra[k] + 0.02f));
                BreakGlue(t, start + pullAt);
                After(start + pullAt, () => { HidePerf(tt0); foreach (var n in nearNow) _peek?[n.a]?.LookAt(n.dir, false); });
                After(start + pullAt + pull, () => { foreach (int a in lastNow) _peek?[a]?.LastTape(); });
                var activeAfter = (bool[])active.Clone();
                var trig = new List<(float at, Action fn)>();
                var cov = new List<(int a, float sa, Vector2 from)>();
                for (int a = 0; a < _lv.Animals.Count; a++)
                {
                    if (before.Rescued[a] || !TapeRules.Covers(td, _lv.Animals[a])) continue;
                    int aa = a;
                    float sa = Along(t, _lv.Animals[a]);
                    var from = new Vector2(-td.Dir.x, td.Dir.y) * 120f;
                    cov.Add((a, sa, from));
                    if (rescued.Contains(a)) trig.Add((sa - 8f, () => Rescue(aa)));
                    else trig.Add((sa - 8f, () =>
                    {
                        int top = -1;
                        for (int i = 0; i < _lv.Tapes.Count; i++)
                            if (activeAfter[i] && TapeRules.Covers(_lv.Tapes[i], _lv.Animals[aa]) && (top < 0 || _lv.Tapes[i].Layer > _lv.Tapes[top].Layer)) top = i;
                        _peek?[aa]?.SetLip(top >= 0 ? LipColor(top) : null, top >= 0 && _lv.Tapes[top].Dir.x != 0);
                        Pocket(aa, activeAfter);
                        Emerge(aa);
                    }));
                }
                foreach (var lk in _lv.Locks)
                    if (TapeRules.Covers(td, lk.Key)) { trig.Add((Along(t, lk.Key) - 8f, () => KeyLips(activeAfter, true))); break; }
                foreach (var spl in _lv.Spools)
                    if (TapeRules.Covers(td, spl.Dock)) { trig.Add((Along(t, spl.Dock) - 8f, () => SpoolCaps(activeAfter, true))); break; }
                trig.Sort((x, y) => x.at.CompareTo(y.at));
                if (dragged) drag.Finish(trig, turn.Peeled.Count, rescued.Count > 0);
                else PeelTape(t, start, manual, link, turn.Peeled.Count, rescued.Count > 0, trig, cov);
                StoneStep(turn, k, hpNow, start + pullAt + pull * 0.55f, rescued);
                prevEnd = turn.Blast ? Mathf.Max(prevEnd, start + pullAt + pull) : start + pullAt + pull;
                at = prevEnd + 3 * F;
                if (k < turn.Unlocked.Count)
                    foreach (int u in turn.Unlocked[k])
                    {
                        // Anahtar, rulo hücresinden geçerken kurtulur; iki anahtar aynı hamlede: ikincisi 240 ms sonra.
                        float u0 = Mathf.Max(start + pullAt + pull * 0.7f, unlockLast + 0.24f);
                        unlockLast = u0;
                        UnlockFx(u, u0);
                        float done = u0 + LockOpenSec;
                        lockDone[_lv.Locks[u].Tape] = done - 0.25f;
                        unlockEnd = Mathf.Max(unlockEnd, done);
                    }
            }
            at = Mathf.Max(at, unlockEnd);
            if (turn.Blast) foreach (int ih in turn.IceHit) { var fl = _view[ih] != null ? _view[ih].Flash : null; if (fl) fl.color = new Color(1f, 1f, 1f, 0f); }
            at += ComboFx(turn, at);
            After(at + 6 * F, () =>
            {
                RefreshHud(true);
                if (turn.Won) Victory();
                else if (turn.Lost) LoseFlow();
                else _busy = false;
            });
        }

        /// <summary>F26: kıvrımın üzerinden geçmeyeceği canlılar hareket eden ruloya bakar (450 px gözler/baş, 180 px şaşırma).</summary>
        private void LookRoll(int t, List<(int a, float sa, Vector2 from)> cov, float rollAt)
        {
            if (_peek == null) return;
            var td = _lv.Tapes[t];
            Vector2 c = (CellC(td.Start) + CellC(td.End)) / 2f;
            var rc = new Vector2(c.x + td.Dir.x * rollAt, c.y - td.Dir.y * rollAt);
            for (int a = 0; a < _peek.Length; a++)
            {
                var cr = _peek[a];
                if (cr == null || _st.Rescued[a]) continue;
                bool onPath = false;
                if (cov != null) foreach (var cv in cov) if (cv.a == a) { onPath = true; break; }
                if (onPath) continue;
                var dv = rc - CellC(_lv.Animals[a]);
                float dist = dv.magnitude;
                if (dist > 450f) continue;
                if (dist < 180f) cr.NearPeel(dv); else cr.LookAt(dv, false);
            }
        }

        private int Count(bool[] active, TCell c)
        {
            int n = 0;
            for (int i = 0; i < _lv.Tapes.Count; i++) if (active[i] && TapeRules.Covers(_lv.Tapes[i], c)) n++;
            return n;
        }

        /// <summary>
        /// Çekip bırakma (Bölüm 500 Revizyon 02): kavrama → kıvrım kalkar, lifler gerilir → çekiş (Bezier .32,.02,.22,1): gövde sarılan
        /// kenardan maskeyle kırpılır; rulo maskenin dışında ve canlıların önünde ayrı katmanda, çapı 32 px'ten uzunluğa göre 74–108 px'e,
        /// genişliği 174 px'ten 204–218 px'e büyür (sarılan malzemeyle, e^0.6); kademeler arası 6 px geçiş. Rulo bir canlının hücresine
        /// gelince tetikler çalışır (bakış, dudak rengi, kurtarma). Uçta 18 px ileri, 10 px geri, söner.
        /// </summary>
        private void PeelTape(int t, float start, bool manual, int link, int chainLen, bool rescues, List<(float at, Action fn)> trig, List<(int a, float sa, Vector2 from)> cov = null, PeelHandle h = null, float stopAlong = float.MaxValue)
        {
            var v = _view[t];
            int fired = 0;
            void Fire(float edge)
            {
                while (trig != null && fired < trig.Count && edge >= trig[fired].at) trig[fired++].fn();
            }
            if (v == null) { After(start, () => Fire(float.MaxValue)); return; }
            _peeling.Add(t);
            if (_cutSplit.Remove(t)) { SplitTape(t, start, Fire); return; }
            int sib0 = v.Wrap.GetSiblingIndex();
            var d = _lv.Tapes[t];
            float L = v.L, pull = _pullDur.TryGetValue(t, out var pdur) ? pdur : manual ? PullSec(d.Len) : AutoPullSec(d.Len);
            // F34 1.1: kıvrım 95 ms'de kalkmaya başlar, 180 ms'de tam; F35 2.2: zincirde kalkış 100 ms.
            float liftAt = manual ? 0.095f : 0f, tenseAt = manual ? 0.18f : 0f, pullAt = manual ? 0.23f : 0.10f;
            if (h != null) liftAt = 0f;
            // V2.2 RollSize: çap √lerp(32², max², ilerleme), max 68→108 (2→8 hücre); genişlik 174/194/204/218 eğrisi.
            float maxD = Mathf.Lerp(68f, 108f, Mathf.InverseLerp(2f, 8f, d.Len));
            float Dia(float e) => Mathf.Sqrt(Mathf.Lerp(1024f, maxD * maxD, Mathf.Clamp01(e)));
            float Wid(float dd) => dd <= 64f ? Mathf.Lerp(174f, 194f, Mathf.InverseLerp(32f, 64f, dd)) : dd <= 82f ? Mathf.Lerp(194f, 204f, Mathf.InverseLerp(64f, 82f, dd)) : Mathf.Lerp(204f, 218f, Mathf.InverseLerp(82f, 108f, dd));
            float[] th = { 48f, 73f, 95f };
            bool hz = d.Dir.x != 0;
            string sfx = d.DirName == "up" ? "" : "_" + d.DirName;
            string rc = _blueRoll.Contains(t) ? "special" : _goldRoll.Contains(t) ? "yellow" : d.Color; // A3.1: özel bandın rulosu ve kalkan ucu elektrik mavisi
            var u = v.Dir;
            // Eksen boyunca konum ve boy: yatay bantta (genişlik=eksen, yükseklik=karşı eksen).
            void Ax(RectTransform rt, float along, Vector2 off, float alongSize, float acrossSize)
            {
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = u * along + off;
                rt.sizeDelta = hz ? new Vector2(alongSize, acrossSize) : new Vector2(acrossSize, alongSize);
            }
            var rot = v.Rot;
            RectTransform rr = null;
            Image curl = null, rollSh = null, rollContact = null, residue = null, roll = null, arrow = null, glow = null;
            TaperMesh taper = null;
            RectTransform liftClip = null;
            var rollSp = new Sprite[4];
            int stage = -1;
            // V05: rulo tepsi açıklığında kalır (yarı boy + 6 px); kenar sütunda genişlik sınırlanır, çap korunur.
            Vector2 wc = v.Base; // Wrap'ın tepsi merkezine göre konumu (Unity)
            wc = new Vector2(wc.x - 540f, wc.y + 1170f);
            float halfAlong = (hz ? _lv.Cols * P : _lv.Rows * P) / 2f + 16f, halfCross = (hz ? _lv.Rows * P : _lv.Cols * P) / 2f + 16f;
            float cross = Mathf.Abs(hz ? wc.y : wc.x), alongBase = Vector2.Dot(wc, u);
            float maxWid = Mathf.Max(150f, 2f * (halfCross - cross - 6f));
            float ClampAt(float at, float dd) => Mathf.Clamp(alongBase + at, -halfAlong + dd / 2f + 6f, halfAlong - dd / 2f - 6f) - alongBase;
            // F03: kıvrımın geniş kenarı rulonun arkasında (yukarı 21 px, diğer yönler 15 px örtüşme).
            float ov = d.DirName == "up" ? 21f : 15f;
            // Y10: kıvrımın dar ucu sabit kulakçığın iç sınırında kırpılır (uç kapağı sağlam kalır).
            float tabIn = L / 2f - 70f;
            // Kıvrım ön sınırı (canlıya yaklaşan kenar), çekilen boy / ilerleme / kalkışa göre.
            float Front(float pulled, float e, float lift)
            {
                float dd = Dia(e) * Mathf.Lerp(0.7f, 1f, lift);
                float ra = ClampAt(-L / 2f + pulled - 4f, dd);
                return Mathf.Min(ra + dd / 2f - ov + 191f * Mathf.Lerp(0.55f, 1f, lift), tabIn + 3f);
            }
            float liftDur = manual ? 0.085f : 0.10f;
            if (h != null)
            {
                // Engel: kıvrımın ön sınırı engel hücresinin kenarını geçmez. Kalkışta bile geçiyorsa bant hiç kalkmaz (yalnız uyarı).
                if (stopAlong < float.MaxValue)
                {
                    if (Front(0f, 0f, 1f) > stopAlong) { _peeling.Remove(t); h.Max = 0f; h.Visual = false; return; }
                    float lo = 0f, hi = L;
                    for (int it = 0; it < 24; it++) { float mid = (lo + hi) / 2f; if (Front(mid, mid / L, 1f) <= stopAlong) lo = mid; else hi = mid; }
                    h.Max = lo;
                }
                else h.Max = L;
                h.Visual = true;
            }
            float FrontAt(float tr)
            {
                if (tr < liftAt) return float.MinValue;
                if (tr < liftAt + liftDur) return Front(0f, 0f, GlassArt.EO((tr - liftAt) / liftDur));
                if (manual && tr < pullAt) return Front(14f * Mathf.Clamp01((tr - tenseAt) / (3 * F)), 0.02f * Mathf.Clamp01((tr - tenseAt) / (3 * F)), 1f);
                float pp = Mathf.Clamp01((tr - pullAt) / pull), ee = Sarim(pp);
                return Front(Mathf.Lerp(manual ? 14f : 0f, L, ee), ee, 1f);
            }
            // F02: canlı başına kıvrımın varış anı (başın yakın kenarı = hücre merkezi − 60 px), 1 ms adımla.
            int nc = cov != null ? cov.Count : 0;
            var arrive = new float[nc];
            var stepDone = new int[nc];
            var frontDone = new int[nc];
            for (int c = 0; c < nc; c++)
            {
                arrive[c] = float.MaxValue;
                if (h == null)
                    for (float tr = 0f; tr <= pullAt + pull; tr += 0.001f)
                        if (FrontAt(tr) >= cov[c].sa - 60f) { arrive[c] = tr; break; }
            }
            void Hide(float tr, float frontNow)
            {
                for (int c = 0; c < nc; c++)
                {
                    var cr = _peek != null ? _peek[cov[c].a] : null;
                    if (cr == null || stepDone[c] >= 9) continue;
                    // Sürüklemede varış süresi mesafeden (2 px/ms); onaydan önce geri çekilince canlı yeniden çıkar.
                    float tta = h != null ? (cov[c].sa - 60f - frontNow) / 2f : (arrive[c] - tr) * 1000f;
                    if (tta > 160f) { if (h != null && !h.Committed && stepDone[c] > 0) { cr.Duck(0f, 0f); cr.Fade = 1f; } continue; }
                    if (stepDone[c] < 1) { stepDone[c] = 1; cr.LookAt(cov[c].from, false); }
                    if (tta <= 120f && stepDone[c] < 2) { stepDone[c] = 2; cr.NearPeel(cov[c].from); }
                    float paw = Mathf.Clamp01((90f - tta) / 80f), head = Mathf.Clamp01((75f - tta) / 65f);
                    cr.Duck(head * head, paw * paw);
                    float fa = Mathf.Clamp01((tta - 10f) / 25f);
                    cr.Fade = h != null && !h.Committed ? fa : Mathf.Min(cr.Fade, fa);
                    if (tta <= 10f && (h == null || h.Committed)) stepDone[c] = 9;
                }
            }
            // F08: yapışkan lifler rulonun arka teğetinden zemindeki tutunma noktasına (bant genişliğinde dört nokta).
            float[] laneX = { -48f, -22f, 14f, 43f };
            var strands = new Image[4];
            var glue = new float[4];
            var brk = new float[4];
            var lane = new float[4];
            var shOff = new Vector2(4f, -12f);
            var ctOff = new Vector2(1f, -3f);
            Color shCol = GlassArt.Hex(0x142535), ctCol = GlassArt.Hex(0x281322);
            After(start, () =>
            {
                if (!rot || (h != null && h.Cancelled)) return;
                v.Wrap.SetAsLastSibling();
                residue = Art("Residue", rot, "FX/residue");
                residue.color = new Color(1f, 1f, 1f, 0f);
                rr = UiFactory.Rect("Roll_" + d.Id, _rollLayer);
                rr.anchorMin = rr.anchorMax = rr.pivot = new Vector2(0.5f, 0.5f);
                rr.sizeDelta = rot.sizeDelta;
                rr.position = v.Wrap.position;
                rr.localRotation = Quaternion.identity;
                rr.localScale = Vector3.one;
                // V2.3: oksuz kıvrım + ayrı büyük ok ve ışığı. Sıra: kıvrım, ışık, ok, gölgeler, lifler, rulo.
                liftClip = UiFactory.Rect("LiftClip", rr);
                liftClip.gameObject.AddComponent<RectMask2D>();
                rollSh = Art("RollShadow", rr, "FX/RollShadow_" + d.DirName);
                rollSh.color = new Color(1f, 1f, 1f, 0f);
                rollContact = Art("RollContact", rr, "FX/RollShadow_" + d.DirName);
                rollContact.color = new Color(1f, 1f, 1f, 0f);
                curl = Art("Lift", liftClip, "Tape/" + rc + "_lift_" + d.DirName);
                curl.color = new Color(1f, 1f, 1f, 0f);
                taper = curl.gameObject.AddComponent<TaperMesh>();
                glow = Art("ArrowGlow", liftClip, "FX/ArrowGlow");
                glow.color = new Color(1f, 1f, 1f, 0f);
                arrow = Art("ActiveArrow", liftClip, "FX/ActiveArrow");
                arrow.color = new Color(1f, 1f, 1f, 0f);
                float z = d.DirName == "right" ? -90f : d.DirName == "down" ? 180f : d.DirName == "left" ? 90f : 0f;
                arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, z);
                for (int q = 0; q < 4; q++)
                {
                    var st = UiFactory.Rect("Strand", rr).gameObject.AddComponent<Image>();
                    st.raycastTarget = false;
                    st.color = new Color(1f, 1f, 1f, 0f);
                    strands[q] = st;
                    glue[q] = float.NaN;
                    brk[q] = 12f + 20f * (float)_rng.NextDouble();
                    lane[q] = laneX[q] + ((float)_rng.NextDouble() * 8f - 4f);
                }
                for (int r = 0; r < 4; r++) rollSp[r] = TapeArt.S("Tape/" + rc + "_roll" + (r + 1) + sfx);
                roll = Art("Roll", rr, "Tape/" + rc + "_roll1" + sfx);
                roll.color = new Color(1f, 1f, 1f, 0f);
                if (h != null) Sound?.Invoke("stone-swap", 2f, 0.5f);
                else if (link == 0) Sound?.Invoke("stone-swap", 2f, 0.8f);
                else Sound?.Invoke("crystal-chime", LinkSemi(link), Mathf.Lerp(0.45f, 0.65f, Mathf.Clamp01((link - 1) / 5f)));
            });

            void Shadows(float at, float dia, float wid, float a)
            {
                // F05: yükseklik gölgesi (+4,+12; geniş, %25–30) + temas gölgesi (+1,+3; dar, %22).
                if (rollSh) { rollSh.color = GlassArt.A(shCol, 0.62f * a); Ax(rollSh.rectTransform, at, shOff, dia + 48f, wid + 46f); }
                if (rollContact) { rollContact.color = GlassArt.A(ctCol, 0.5f * a); Ax(rollContact.rectTransform, at, ctOff, dia + 12f, wid + 8f); }
            }

            void Place(float tr, float pulled, float e, float lift, float narrow)
            {
                if (!rot || !rr) return;
                float edge = -L / 2f + pulled;
                float dia = Dia(e) * Mathf.Lerp(0.7f, 1f, lift), wid0 = Wid(dia);
                float rollAt = ClampAt(edge - 4f, dia);
                float wid = Mathf.Min(wid0, maxWid);
                float wide = rollAt + dia / 2f - ov;
                float liftLen = 191f * Mathf.Lerp(0.55f, 1f, lift);
                // F19: kulakçığa 3 px biner; yer kalmayınca kıvrım kırpılmaz, boyca kısalır (dar uç 135 px kalır).
                liftLen = Mathf.Min(liftLen, Mathf.Max(0f, tabIn + 3f - wide));
                float far = wide + liftLen;
                float shown = Mathf.Max(0f, far - wide);
                // F17: sabit gövde kıvrımın altında 24 px uzanır; kıvrımın dar ucu bu boyda opaklaşır.
                float remain = Mathf.Max(0f, L / 2f - (far - 24f));
                SetRemain(v, remain, narrow);
                Hide(tr, Mathf.Min(wide + liftLen, tabIn + 3f));
                float free = Mathf.Max(0f, (L / 2f - 70f) - (rollAt + dia / 2f));
                if (DebugPeel) PeelDebug = $"edge={edge:0} rollAt={rollAt:0} dia={dia:0} far={far:0} base={alongBase:0} L={L:0}";
                // F28/F30/F31 sürükleme vurguları (yalnız görsel; mantıksal sarım değişmez).
                float arK = 1f, glA = 0.48f, slide = 0f, rAlong = 1f, rAcross = 1f, recoil = 0f, curlK = 1f, arA = 1f;
                if (h != null)
                {
                    bool open = h.Max >= L;
                    float rd = open ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp((DragCommit - 0.05f) * L, DragCommit * L, pulled)) : 0f;
                    arK = Mathf.Lerp(1f, 1.06f, rd); glA = Mathf.Lerp(0.48f, 0.62f, rd); slide = 5f * rd;
                    if (open && pulled >= L * DragCommit) { arK = 1.08f; glA = 0.72f; }
                    float pt = (_now - h.PulseT0) * 1000f;
                    if (h.PulseT0 >= 0f && pt < 200f)
                    {
                        arK = pt < 65f ? Mathf.Lerp(1.06f, 1.19f, pt / 65f) : pt < 130f ? Mathf.Lerp(1.19f, 0.98f, (pt - 65f) / 65f) : Mathf.Lerp(0.98f, 1.08f, (pt - 130f) / 70f);
                        glA = pt < 65f ? Mathf.Lerp(0.62f, 0.9f, pt / 65f) : pt < 130f ? Mathf.Lerp(0.9f, 0.68f, (pt - 65f) / 65f) : Mathf.Lerp(0.68f, 0.72f, (pt - 130f) / 70f);
                        if (pt < 120f) dia *= 1f + 0.03f * (1f - pt / 120f);
                    }
                    float ct = (_now - h.ContactT0) * 1000f;
                    if (h.ContactT0 >= 0f && ct < 155f)
                    {
                        recoil = ct < 45f ? 7f * ct / 45f : ct < 95f ? Mathf.Lerp(7f, 3f, (ct - 45f) / 50f) : Mathf.Lerp(3f, 0f, (ct - 95f) / 60f);
                        rAlong = ct < 45f ? Mathf.Lerp(1f, 0.88f, ct / 45f) : ct < 95f ? Mathf.Lerp(0.88f, 1.025f, (ct - 45f) / 50f) : Mathf.Lerp(1.025f, 1f, (ct - 95f) / 60f);
                        rAcross = ct < 45f ? Mathf.Lerp(1f, 1.035f, ct / 45f) : ct < 95f ? Mathf.Lerp(1.035f, 0.99f, (ct - 45f) / 50f) : Mathf.Lerp(0.99f, 1f, (ct - 95f) / 60f);
                    }
                    if (!h.Committed && h.Max < L)
                    {
                        float ten = Mathf.Clamp01(h.Over / 40f);
                        rAlong *= 1f - 0.07f * ten; curlK = 1f - 0.06f * ten;
                    }
                    float mt = (_now - h.CommitT0) * 1000f;
                    if (h.Committed && h.CommitT0 >= 0f)
                    {
                        arK *= mt < 70f ? 1f + 0.18f * mt / 70f : 1.18f;
                        arA = mt < 70f ? 1f : Mathf.Clamp01(1f - (mt - 70f) / 80f);
                        if (mt < 110f) dia *= 1f + 0.04f * Mathf.Sin(mt / 110f * Mathf.PI);
                    }
                }
                if (roll)
                {
                    // V03: tek opak görsel; kademe (32/64/82/108 çap) değişince yalnız sprite değişir, boy sürekli.
                    int st = dia < th[0] ? 0 : dia < th[1] ? 1 : dia < th[2] ? 2 : 3;
                    if (st != stage && rollSp[st]) { stage = st; roll.sprite = rollSp[st]; }
                    roll.color = new Color(1f, 1f, 1f, Mathf.Clamp01(lift * 3f));
                    Ax(roll.rectTransform, rollAt - recoil, Vector2.zero, dia * rAlong, wid * rAcross);
                }
                if (liftClip)
                {
                    float clipMid = wide + shown / 2f;
                    // Işık kıvrımın dışına en çok 3 px taşar.
                    Ax(liftClip, clipMid, Vector2.zero, Mathf.Max(0.01f, shown), 179f * Mathf.Min(1f, wid / wid0));
                    float a1 = shown > 3f ? Mathf.Clamp01(lift * 3f) * Mathf.Clamp01((shown - 3f) / 20f) : 0f;
                    if (curl)
                    {
                        curl.color = new Color(1f, 1f, 1f, a1);
                        var cr = curl.rectTransform;
                        cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(0.5f, 0.5f);
                        cr.anchoredPosition = u * (wide + liftLen / 2f - clipMid);
                        // F04: banda bağlanan dar uç 135 px sabit; yalnız ruloya yakın uç rulo ile aynı oranda daralır.
                        cr.sizeDelta = hz ? new Vector2(liftLen, 196f * curlK) : new Vector2(196f * curlK, liftLen);
                        if (taper) taper.Set(u, Mathf.Min(1f, wid / wid0));
                    }
                    float aa = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(115f, 185f, free)) * a1 * arA;
                    Vector2 ap = u * (rollAt + dia / 2f + 44f + slide - clipMid);
                    if (arrow) { arrow.color = new Color(1f, 1f, 1f, aa); var ar = arrow.rectTransform; ar.anchorMin = ar.anchorMax = ar.pivot = new Vector2(0.5f, 0.5f); ar.anchoredPosition = ap; ar.sizeDelta = new Vector2(72f, 100f) * arK; }
                    if (glow) { glow.color = new Color(1f, 1f, 1f, glA * aa); var gr = glow.rectTransform; gr.anchorMin = gr.anchorMax = gr.pivot = new Vector2(0.5f, 0.5f); gr.anchoredPosition = ap; gr.sizeDelta = new Vector2(152f, 164f) * arK; }
                }
                Shadows(rollAt - recoil, dia, wid, lift);
                LookRoll(t, cov, rollAt);
                if (residue)
                {
                    float len = Mathf.Min(55f, pulled);
                    residue.color = new Color(1f, 1f, 1f, 0.085f * Mathf.Clamp01(pulled / 20f));
                    Local(residue.rectTransform, 0f, edge - 20f - len / 2f, BodyW - 10f, Mathf.Max(0.01f, len));
                }
                float rear = rollAt - dia / 2f + 5f;
                for (int q = 0; q < 4; q++)
                {
                    var st = strands[q];
                    if (!st) continue;
                    if (float.IsNaN(glue[q]) && pulled > q * 9f) glue[q] = rear - 1f;
                    if (float.IsNaN(glue[q])) continue;
                    float len = rear - glue[q];
                    if (len < 0f) { glue[q] = rear - 1f; len = 1f; }
                    if (len > brk[q] + 14f && remain > 40f)
                    {
                        glue[q] = rear - 1f - (float)_rng.NextDouble() * 3f;
                        brk[q] = 12f + 20f * (float)_rng.NextDouble();
                        lane[q] = laneX[q] + ((float)_rng.NextDouble() * 8f - 4f);
                        len = rear - glue[q];
                    }
                    float k = Mathf.Clamp01(len / brk[q]);
                    float over = Mathf.Max(0f, len - brk[q]);
                    float shownLen = Mathf.Max(0f, len - over * 2f);
                    Vector2 across = hz ? new Vector2(0f, lane[q]) : new Vector2(lane[q], 0f);
                    Ax(st.rectTransform, glue[q] + shownLen / 2f, across, Mathf.Max(0.01f, shownLen), Mathf.Lerp(2.6f, 0.6f, k));
                    st.color = GlassArt.A(GlassArt.Hex(0xFFF2D9), 0.46f * Mathf.Clamp01(len / 5f) * Mathf.Clamp01(1f - over / 14f) * (remain > 0f ? 1f : 0f) * lift);
                }
                Fire(edge);
                for (int c = 0; c < nc; c++)
                {
                    if (frontDone[c] >= 2 || !_rescueGroup.TryGetValue(cov[c].a, out var grp)) continue;
                    if (frontDone[c] == 0)
                    {
                        frontDone[c] = 1;
                        int at = rr.GetSiblingIndex();
                        foreach (var g in grp) if (g) { g.SetParent(_rollLayer, false); g.SetSiblingIndex(at++); }
                    }
                    float head = cov[c].sa + (d.DirName == "up" ? 48f : d.DirName == "down" ? 30f : 66f);
                    if (rollAt - dia / 2f > head + 8f) { frontDone[c] = 2; ToFront(grp); }
                }
            }

            if (h != null)
            {
                T(start, liftDur, p =>
                {
                    if (h.Cancelled || h.Committed) return;
                    h.Lift = GlassArt.EO(p);
                    Place(0f, h.Pulled, h.Pulled / L, h.Lift, 0.04f * h.Lift);
                });
                h.Set = px =>
                {
                    h.Pulled = px;
                    if (!h.Committed && !h.Cancelled) Place(0f, px, px / L, h.Lift, 0.04f * h.Lift);
                };
                h.Finish = (tg, cl, rs) =>
                {
                    trig = tg; fired = 0; chainLen = cl; rescues = rs;
                    float from = h.Pulled, l0 = h.Lift;
                    if (h.Dur > 0.05f) ReleaseFx(h, v, u);
                    T(0f, h.Dur, p =>
                    {
                        float e = Sarim(p);
                        float pulled = Mathf.Lerp(from, L, e);
                        Place(0f, pulled, pulled / L, Mathf.Lerp(l0, 1f, e), 0.04f * (1f - e));
                    }, Complete);
                };
                h.Cancel = () =>
                {
                    float from = h.Pulled, l0 = h.Lift;
                    // F29: geri yapışma 80 px → 113 ms, 650 px → 204 ms (EaseInOutCubic); sonra 75 ms oturma (kalınlık 1,035).
                    float back = 0.1f + 0.00016f * from;
                    T(0f, back, p =>
                    {
                        float e = p < 0.5f ? 4f * p * p * p : 1f - Mathf.Pow(-2f * p + 2f, 3f) / 2f;
                        float pulled = Mathf.Lerp(from, 0f, e);
                        Place(0f, pulled, pulled / L, Mathf.Lerp(l0, 0f, e), 0.04f * (1f - e));
                    }, () =>
                    {
                        if (from > 20f) Sound?.Invoke("stone-swap", -4f, 0.35f);
                        T(0f, 0.075f, q => { if (v.Body) SetRemain(v, v.L, -0.035f * (1f - q)); });
                        if (rr) Kill(rr.gameObject);
                        if (residue) Kill(residue.gameObject);
                        _peeling.Remove(t);
                        v.Press = 0f;
                        if (v.Wrap) { v.Wrap.anchoredPosition = v.Base; v.Wrap.SetSiblingIndex(sib0); }
                        if (v.Body) SetRemain(v, v.L, 0f);
                        for (int c = 0; c < nc; c++) if (stepDone[c] > 0) Emerge(cov[c].a);
                    });
                };
                return;
            }
            T(start + liftAt, liftDur, p => Place(liftAt + p * liftDur, 0f, 0f, GlassArt.EO(p), 0f));
            if (manual) T(start + tenseAt, pullAt - tenseAt, p => Place(tenseAt + p * (pullAt - tenseAt), 14f * p, 0.02f * p, 1f, 0.06f * p));
            T(start + pullAt, pull, p =>
            {
                float e = Sarim(p);
                float pulled = Mathf.Lerp(manual ? 14f : 0f, L, e);
                Place(pullAt + p * pull, pulled, e, 1f, Mathf.Lerp(manual ? 0.06f : 0.03f, 0f, Mathf.Clamp01(p * 5f)));
            }, Complete);

            void Complete()
            {
                // Kopuş: 18 px ileri (2 kare), 10 px geri (4), söner (6). Kurtarmada rulo %3 daha büyür.
                Fire(float.MaxValue);
                for (int c = 0; c < nc; c++) if (_rescueGroup.TryGetValue(cov[c].a, out var grp)) ToFront(grp);
                if (!rot) return;
                if (v.Body) v.Body.gameObject.SetActive(false);
                if (v.Cast) v.Cast.gameObject.SetActive(false);
                if (v.Contact) v.Contact.gameObject.SetActive(false);
                if (liftClip) liftClip.gameObject.SetActive(false);
                bool last = link == chainLen - 1;
                Sound?.Invoke("block-land", link * 1f, 0.5f);
                if (last) Haptic?.Invoke(chainLen > 1 ? 1 : 0);
                foreach (var st in strands) if (st) st.gameObject.SetActive(false);
                float dEnd = Dia(1f), wEnd = Mathf.Min(Wid(dEnd), maxWid);
                Image top = roll;
                if (top) top.color = Color.white;
                Dust(v, L / 2f, d.Color);
                var res = residue;
                T(0f, 0.12f, p => { if (res) res.color = new Color(1f, 1f, 1f, 0.08f * (1f - p)); });
                var rrr = rr;
                // F31: kopuşta rulo ekranın yukarısına sıçrar (65/125/190 ms: 14/19/22 px, ölçek 1,07/,93/,72, alfa 1/,85/0),
                // dört (kurtarmada iki, zincir arasında iki) küçük parıltı ve kopuş ışığı.
                float atEnd = ClampAt(L / 2f - 4f, dEnd);
                bool fullBreak = last || chainLen <= 1;
                int sparks = 5;
                {
                    var world = rr ? rr.TransformPoint((Vector3)(u * atEnd)) : Vector3.zero;
                    var lp = (Vector2)_fx.InverseTransformPoint(world);
                    var bc = new Vector2(lp.x, -lp.y);
                    for (int sp = 0; sp < sparks; sp++)
                    {
                        float ang = (sp / (float)sparks + 0.12f * (float)_rng.NextDouble()) * Mathf.PI * 2f, dist = 28f + 30f * (float)_rng.NextDouble();
                        StarPop(bc + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist, 9f + 9f * (float)_rng.NextDouble(), 0.03f * sp, 0.18f + 0.12f * (float)_rng.NextDouble());
                    }
                    // V4.0 2.3: beş ve daha uzun zincirin son kopuşunda iki ek büyük yıldız ve geniş su halkası (yazılı övgü yok).
                    if (last && chainLen >= 5)
                    {
                        StarPop(bc + new Vector2(-46f, -38f), 30f, 0.06f, 0.42f);
                        StarPop(bc + new Vector2(50f, -30f), 26f, 0.14f, 0.40f);
                        RingFx(bc, 360f, 1, GlassArt.Hex(0xFFF1C4));
                    }
                    // F34 kopuş: 160×130 px FX/aqua, en çok 0,24 alfa.
                    {
                        var bg = Art("BreakGlow", _fx, "FX/aqua");
                        var bgr = Put(bg.rectTransform, bc.x, bc.y, 160f, 130f);
                        float ga = fullBreak ? 0.24f : 0.18f;
                        T(0f, 0.34f, q => { if (bg) bg.color = new Color(1f, 0.98f, 0.9f, ga * Mathf.Sin(q * Mathf.PI)); }, () => { if (bgr) Kill(bgr.gameObject); });
                    }
                }
                // F34 kopuş: 0/75/155/240/300 ms → ileri 0/18/29/34/36 px, ölçek 1/1,10/,96/,76/,60, alfa 1/1/,90/,35/0.
                T(0f, 0.30f, p =>
                {
                    float ms = p * 300f;
                    float hy = Key5(ms, 0f, 18f, 29f, 34f, 36f);
                    float k = Key5(ms, 1f, 1.10f, 0.96f, 0.76f, 0.60f);
                    float a = Key5(ms, 1f, 1f, 0.90f, 0.35f, 0f);
                    var upOff = (Vector2)(rr ? rr.InverseTransformVector(Vector3.up) : Vector3.up);
                    upOff = upOff.sqrMagnitude > 0f ? upOff.normalized * hy : Vector2.zero;
                    if (top) { Ax(top.rectTransform, atEnd, upOff, dEnd * k, wEnd * k); top.color = new Color(1f, 1f, 1f, a); }
                    Shadows(atEnd, dEnd, wEnd, a * (1f - hy / 30f));
                }, () =>
                {
                    if (v.Wrap) Kill(v.Wrap.gameObject);
                    if (rrr) Kill(rrr.gameObject);
                    _view[t] = null;
                    _peeling.Remove(t);
                    RefreshCuts();
                });
            }
        }

        private static float Key5(float ms, float a, float b, float c, float d, float e)
        {
            float k = ms < 75f ? GlassArt.EO(ms / 75f) : ms < 155f ? (ms - 75f) / 80f : ms < 240f ? (ms - 155f) / 85f : (ms - 240f) / 60f;
            return ms < 75f ? Mathf.Lerp(a, b, k) : ms < 155f ? Mathf.Lerp(b, c, k) : ms < 240f ? Mathf.Lerp(c, d, k) : Mathf.Lerp(d, e, Mathf.Clamp01(k));
        }

        /// <summary>F40: halka perdesi 1,00/1,08/1,16/1,23/1,31/1,39/1,47 (yarım ton cinsinden).</summary>
        private static float LinkSemi(int link)
        {
            float[] r = { 1f, 1.08f, 1.16f, 1.23f, 1.31f, 1.39f, 1.47f };
            return 12f * Mathf.Log(r[Mathf.Clamp(link, 0, 6)], 2f);
        }

        /// <summary>
        /// F35 2.1–2.3: önceki bandın çıkışından sonrakinin girişine ışık aktarımı (çekirdek 28 px #FFF9DF, dış ışık 88 px bant
        /// renginde .65, 6 noktalı iz, varışta kıvılcımlar), sonraki bandın kabarması ve halkaya göre artan coşku.
        /// </summary>
        private void ChainLink(int prev, int next, int k, int total, float t0, float gap, bool prevRev)
        {
            var pd = _lv.Tapes[prev];
            var dirV = prevRev ? new TCell(-pd.Dir.x, -pd.Dir.y) : pd.Dir;
            var exitCell = prevRev ? pd.Start : pd.End;
            var entryCell = exitCell + dirV;
            var sd = new Vector2(dirV.x, -dirV.y);
            Vector2 a = CellC(exitCell) + sd * (P * 0.5f), b = CellC(entryCell);
            Color col = TapeColor(pd.OutColor);
            int ring = k + 1;   // elle açılan bant 1. halka
            float boost = ring >= 5 ? 1.2f : 1f;
            float travel = Mathf.Max(0.08f, gap - 0.04f);
            // Işık: 0–60 ms çıkışta yoğunlaşır, 40 ms'den itibaren sonraki girişe ilerler.
            var outer = Art("LinkGlow", _fx, "FX/aqua");
            var core = Art("LinkCore", _fx, "FX/glint");
            var ort = Put(outer.rectTransform, a.x, a.y, 88f * boost, 88f * boost);
            var crt = Put(core.rectTransform, a.x, a.y, 28f * boost, 28f * boost);
            outer.color = GlassArt.A(col, 0f); core.color = GlassArt.A(GlassArt.Hex(0xFFF9DF), 0f);
            var trail = new List<(RectTransform rt, Image im)>();
            for (int q = 0; q < 6; q++)
            {
                var im = Art("LinkTrail", _fx, "FX/glint");
                im.color = new Color(1f, 1f, 1f, 0f);
                trail.Add((Put(im.rectTransform, a.x, a.y, 18f - 2f * q, 18f - 2f * q), im));
            }
            Vector2 PosAt(float tt) => Vector2.Lerp(a, b, GlassArt.ES(Mathf.Clamp01((tt - 0.04f) / travel)));
            float life = 0.04f + travel + 0.18f;
            T(t0, life, p =>
            {
                if (!ort) return;
                float tt = p * life;
                var c = PosAt(tt);
                float grow = Mathf.Clamp01(tt / 0.06f), fade = tt > 0.04f + travel ? 1f - (tt - 0.04f - travel) / 0.18f : 1f;
                ort.anchoredPosition = new Vector2(c.x, -c.y); crt.anchoredPosition = ort.anchoredPosition;
                outer.color = GlassArt.A(col, 0.65f * grow * fade);
                core.color = GlassArt.A(GlassArt.Hex(0xFFF9DF), grow * fade);
                float sc = 0.7f + 0.3f * grow + 0.15f * Mathf.Sin(tt * 40f) * fade;
                ort.localScale = crt.localScale = Vector3.one * sc;
                for (int q = 0; q < trail.Count; q++)
                {
                    var tp = PosAt(tt - 0.012f * (q + 1));
                    trail[q].rt.anchoredPosition = new Vector2(tp.x, -tp.y);
                    bool moving = tt > 0.04f + 0.012f * (q + 1);
                    trail[q].im.color = GlassArt.A(Color.Lerp(Color.white, col, 0.4f), moving ? 0.55f * (1f - q / 6f) * fade : 0f);
                }
            }, () => { if (ort) Kill(ort.gameObject); if (crt) Kill(crt.gameObject); foreach (var tr in trail) if (tr.rt) Kill(tr.rt.gameObject); });
            // Varışta kıvılcımlar ve kabarma (kalınlık 1→1,065→1, parlaklık 1,22).
            float arrive = t0 + 0.04f + travel;
            int sparks = ring >= 7 ? 16 : ring >= 5 ? 12 : ring >= 3 ? 9 : ring == 2 ? 6 : 5;
            int stars = ring >= 7 ? 5 : ring >= 5 ? 3 : ring >= 3 ? 2 : 0;
            After(arrive, () =>
            {
                Burst(b, "FX/glint", sparks, 13f, 60f + 6f * ring, 0.34f, Color.Lerp(Color.white, col, 0.35f), false);
                for (int q = 0; q < stars; q++)
                {
                    float ang = (q / (float)stars + 0.1f) * Mathf.PI * 2f;
                    StarPop(b + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (70f + 10f * q), 16f + 4f * q, 0.03f * q, 0.3f);
                }
                if (ring >= 3) RingFx(b, ring >= 7 ? 320f : ring >= 5 ? 240f : 180f, ring >= 5 ? 2 : 1, col);
                if (ring >= 3) FrameGlow(col, ring >= 7 ? 0.18f : ring >= 5 ? 0.13f : 0.08f, ring >= 7 ? 0.65f : ring >= 5 ? 0.5f : 0.38f);
                if (ring == 3) Haptic?.Invoke(0); else if (ring == 5 || ring >= 7) Haptic?.Invoke(1);
            });
            var nv = _view[next];
            if (nv != null && nv.Wrap)
            {
                var w = nv.Wrap;
                T(arrive - 0.06f, 0.11f, p => { if (w) w.localScale = Vector3.one * (1f + 0.065f * Mathf.Sin(p * Mathf.PI)); }, () => { if (w) w.localScale = Vector3.one; });
                Flash(next, arrive - 0.06f, 0.11f, 0.32f);
            }
        }

        /// <summary>Genişleyen su halkası (FX/ring); count=2'de ikinci halka 95 ms gecikmeli.</summary>
        private void RingFx(Vector2 c, float dia, int count, Color col)
        {
            for (int q = 0; q < count; q++)
            {
                var im = Art("Ring", _fx, "FX/ring");
                var rt = Put(im.rectTransform, c.x, c.y, 40f, 40f);
                var cc = Color.Lerp(GlassArt.Hex(0xA8F5F7), col, 0.3f);
                im.color = GlassArt.A(cc, 0f);
                T(0.095f * q, 0.38f, p =>
                {
                    if (!rt) return;
                    float d0 = Mathf.Lerp(40f, dia, GlassArt.EO(p));
                    rt.sizeDelta = new Vector2(d0, d0 * 0.9f);
                    im.color = GlassArt.A(cc, 0.6f * (p < 0.2f ? p / 0.2f : 1f - (p - 0.2f) / 0.8f));
                }, () => { if (rt) Kill(rt.gameObject); });
            }
        }

        /// <summary>Tahta çerçevesinde renkli ışık (zincir eşikleri, kazanma).</summary>
        private void FrameGlow(Color col, float alpha, float dur)
        {
            var im = Art("FrameGlow", _fx, "FX/aqua");
            var rt = Put(im.rectTransform, BX + _lv.Cols * P / 2f, BY + _lv.Rows * P / 2f, _lv.Cols * P * 1.35f, _lv.Rows * P * 1.3f);
            im.color = GlassArt.A(col, 0f);
            T(0f, dur, p => { if (im) im.color = GlassArt.A(col, alpha * Mathf.Sin(p * Mathf.PI)); }, () => { if (rt) Kill(rt.gameObject); });
        }

        /// <summary>F34 bırakma: ok 1,10→1,28 (100 ms) sonra söner; rulo boyunca 240 ms ışık geçişi (.32); stone-swap .82.</summary>
        private void ReleaseFx(PeelHandle h, TapeView v, Vector2 u)
        {
            Sound?.Invoke("stone-swap", 12f * Mathf.Log(0.82f, 2f), 0.45f);
            if (_now - h.PulseT0 > 0.12f) Haptic?.Invoke(0);
            if (v == null || !v.Wrap) return;
            var sw = Art("ReleaseSweep", v.Wrap, "FX/ArrowGlow");
            var rt = sw.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            bool hz = Mathf.Abs(u.x) > 0.5f;
            rt.sizeDelta = hz ? new Vector2(42f, BodyW * 1.1f) : new Vector2(BodyW * 1.1f, 42f);
            sw.color = new Color(1f, 1f, 1f, 0f);
            float L = v.L;
            T(0f, 0.24f, p =>
            {
                if (!rt) return;
                rt.anchoredPosition = u * Mathf.Lerp(-L / 2f, L / 2f, p);
                sw.color = new Color(1f, 0.98f, 0.9f, 0.32f * Mathf.Sin(p * Mathf.PI));
            }, () => { if (rt) Kill(rt.gameObject); });
        }

        private void Dust(TapeView v, float yLocal, string color)
        {
            if (!v.Rot) return;
            var world = v.Rot.TransformPoint(new Vector3(0f, yLocal, 0f));
            var lp = (Vector2)_fx.InverseTransformPoint(world);
            var c = new Vector2(lp.x, -lp.y);
            for (int k = 0; k < 3; k++)
            {
                var img = Art("Dust", _fx, "FX/dust");
                var rt = Put(img.rectTransform, c.x, c.y, 24f, 24f);
                float ang = (k / 5f + 0.1f * (float)_rng.NextDouble()) * Mathf.PI * 2f;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float dist = 26f + 26f * (float)_rng.NextDouble();
                var col = Color.Lerp(Color.white, TapeColor(color), 0.35f);
                T(0f, 0.16f, p =>
                {
                    if (!rt) return;
                    var q = c + dir * dist * GlassArt.EO(p);
                    rt.anchoredPosition = new Vector2(q.x, -q.y);
                    img.color = GlassArt.A(col, 1f - p);
                    rt.localScale = Vector3.one * (1f + 0.6f * p);
                }, () => { if (rt) Kill(rt.gameObject); });
            }
        }

        // ---- Kurtarma ------------------------------------------------------------------------------------------------------------------
        /// <summary>
        /// Son örtü kalkınca peek 70 ms'de söner, aynı merkezde tam gövde (150 px) açılır: turkuaz ışık + beyaz parıltı, iki altın yıldız,
        /// 2–3 buz parçası. Penguen 400 ms 65 px sıçrar, fok 433 ms iki sekme (+kabarcık), samur 467 ms ±6° sallanma (+pembe parıltı),
        /// kaplumbağa 500 ms yana 12 yukarı 80 px süzülme (+halka). Mimik: açık göz → kapalı gülüş → açık; son 90 ms söner.
        /// </summary>
        private void Rescue(int a)
        {
            // F36 1.c: aynı anda kurtarılanlar en az 150 ms aralıkla başlar.
            float wait = Mathf.Max(0f, _lastRescueAt + (A31 ? 0.22f : 0.15f) - _now); // A3.1: çoklu kurtarma 220 ms aralık
            _lastRescueAt = _now + wait;
            _pendingFly++;
            int gen = _flyGen;
            if (wait > 0.001f) { After(wait, () => { if (gen == _flyGen) RescueNow(a, gen); }); return; }
            RescueNow(a, gen);
        }

        private float _lastRescueAt = -10f, _lastArrive = -10f;
        private int _pendingFly, _flyGen, _rescueBatch;

        private void RescueBurst(int a, int gen)
        {
            string kind = Kind(a);
            Sound?.Invoke("crystal-chime", 12f * Mathf.Log(1.12f, 2f), 0.40f);
            Haptic?.Invoke(0);
            var pk = _peek != null ? _peek[a] : null;
            if (pk != null)
            {
                if (pk.Root) Kill(pk.Root.gameObject);
                _peek[a] = null;
            }
            bool crowd = _rescueBatch++ >= 2;   // üçüncü ve sonraki eş zamanlı kurtarmada parçacık %35 az
            After(0.6f, () => _rescueBatch = Mathf.Max(0, _rescueBatch - 1));
            float pk2 = crowd ? 0.65f : 1f;
            var c = CellC(_lv.Animals[a]);
            // Hücre ışığı 190×210, 1.200 ms, en çok .32.
            var aqua = Art("Aqua", _fx, "FX/aqua");
            var art = Put(aqua.rectTransform, c.x, c.y + 10f, 190f * 1.6f, 210f * 1.6f);
            aqua.color = new Color(1f, 1f, 1f, 0f);
            T(0f, 1.2f, p =>
            {
                if (!aqua) return;
                float ms = p * 1200f;
                float al = ms < 120f ? ms / 120f : ms < 520f ? 1f : 1f - (ms - 520f) / 680f;
                aqua.color = new Color(1f, 1f, 1f, 0.32f * al * 1.6f);
                art.localScale = Vector3.one * Mathf.Lerp(0.75f, 1.08f, GlassArt.EO(Mathf.Clamp01(ms / 400f)));
            }, () => { if (art) Kill(art.gameObject); });
            var hole = Put(UiFactory.Rect("WaterMask", _fx), c.x, c.y, 135f, 135f);
            hole.gameObject.AddComponent<RectMask2D>();
            var foot = Art("Contact", _fx, "FX/RescueContactShadow");
            var footRt = Put(foot.rectTransform, c.x, c.y + 78f, 120f, 24f);
            var free = new TapeCritter(_fx, kind, true, 104729 + a);
            free.Root.anchoredPosition = new Vector2(c.x, -c.y);
            float s0 = 192f / 512f;
            free.Root.localScale = Vector3.one * s0 * 0.72f;
            free.Rescue();
            _free.Add(free);
            const float total = 1.5f;
            var root = free.Root;
            // F36 3.2: ölçek / yükselme / alfa anahtarları.
            float[] kt = { 0f, 0.12f, 0.29f, 0.43f, 0.58f, 0.76f, 1.05f, 1.22f, 1.40f, 1.50f };
            float[] ks = { 0.72f, 0.94f, 1.12f, 0.98f, 1.045f, 1f, 1.025f, 1f, 0.97f, 0.89f };
            float[] ky = { 0f, 28f, 76f, 43f, 56f, 48f, 54f, 52f, 72f, 90f };
            float[] ka = { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 0.65f, 0f };
            float Key(float[] v, float tt)
            {
                for (int k = 1; k < kt.Length; k++) if (tt <= kt[k]) return Mathf.Lerp(v[k - 1], v[k], GlassArt.ES((tt - kt[k - 1]) / (kt[k] - kt[k - 1])));
                return v[v.Length - 1];
            }
            bool looked = false;
            T(0f, total, p =>
            {
                if (!root) return;
                float tt = p * total;
                free.RescuePhase(Mathf.Clamp01(tt / 1.05f));
                if (!looked && tt >= 1.05f) { looked = true; free.Gaze(new Vector2(0.8f, 0.6f)); }
                // Türe özgü sevinç hareketi 300–1.050 ms arasında (iki dalga: ilki ±14°, ikincisi ±8° karşılığı).
                float q = Mathf.Clamp01((tt - 0.30f) / 0.75f), env = Mathf.Sin(q * Mathf.PI);
                float x = 0f, y = 0f, rotZ = 0f;
                switch (kind)
                {
                    case "seal": y = Mathf.Abs(Mathf.Sin(q * Mathf.PI * 2f)) * 16f * env; break;
                    case "otter": rotZ = Mathf.Sin(q * Mathf.PI * 3f) * 6f * env; break;
                    case "clownfish": case "pufferfish": rotZ = Mathf.Sin(q * Mathf.PI * 4f) * 5f * env; x = Mathf.Sin(q * Mathf.PI * 2f) * 10f * env; break;
                    case "puffin": y = Mathf.Abs(Mathf.Sin(q * Mathf.PI * 2f)) * 20f * env; rotZ = Mathf.Sin(q * Mathf.PI * 2f) * 4f * env; break;
                    case "turtle": x = Mathf.Sin(q * Mathf.PI) * 12f * env; break;
                    default: rotZ = Mathf.Sin(q * Mathf.PI * 2f) * 4f * env; y = Mathf.Abs(Mathf.Sin(q * Mathf.PI * 2f)) * 10f * env; break;
                }
                y += Key(ky, tt);
                root.anchoredPosition = new Vector2(c.x + x, -(c.y - y));
                root.localRotation = Quaternion.Euler(0f, 0f, rotZ);
                root.localScale = Vector3.one * s0 * Key(ks, tt);
                free.Fade = Key(ka, tt);
                if (foot)
                {
                    float hk = Mathf.Clamp01(y / 80f);
                    footRt.localScale = new Vector3(Mathf.Lerp(1f, 0.6f, hk), 1f, 1f);
                    foot.color = new Color(1f, 1f, 1f, Mathf.Lerp(1f, 0.4f, hk) * free.Fade);
                }
            }, () => { _free.Remove(free); _rescueGroup.Remove(a); if (root) Kill(root.gameObject); if (footRt) Kill(footRt.gameObject); if (hole) Kill(hole.gameObject); });
            _rescueGroup[a] = new[] { hole, footRt, root };
            // F36 3.3: 3 büyük yıldız (34–44 px, 850–1.100 ms), 4 küçük (16–25 px), yüzün dışında; 180–520 ms arasında açılır.
            var starAt = new[] { new Vector2(-112f, -48f), new Vector2(118f, -28f), new Vector2(32f, -150f), new Vector2(-70f, -140f), new Vector2(150f, -110f), new Vector2(-150f, -120f), new Vector2(95f, 40f) };
            int nStar = crowd ? 4 : 7;
            for (int k = 0; k < nStar; k++)
            {
                bool big = k < 3;
                var off = starAt[k] + new Vector2((float)_rng.NextDouble() * 24f - 12f, (float)_rng.NextDouble() * 24f - 12f);
                float size = big ? 34f + 10f * (float)_rng.NextDouble() : 16f + 9f * (float)_rng.NextDouble();
                float rr0 = size / 2f + 10f, faceTop = -(48f + 38f + 20f) - 65f - rr0, faceBot = -(48f + 20f) + 65f + rr0, faceX = 70f + rr0;
                if (Mathf.Abs(off.x) < faceX && off.y > faceTop && off.y < faceBot)
                {
                    float dx = faceX - Mathf.Abs(off.x), dy = off.y - faceTop;
                    if (dx <= dy) off.x = (off.x >= 0f ? 1f : -1f) * (faceX + 1f); else off.y = faceTop - 1f;
                }
                float at0 = 0.18f + k * 0.045f;
                StarPop(c + off, size, at0, (big ? 0.85f + 0.25f * (float)_rng.NextDouble() : 0.7f + 0.25f * (float)_rng.NextDouble()) - 0.12f);
            }
            int nGl = Mathf.RoundToInt(10 * pk2);
            for (int k = 0, made = 0; k < 40 && made < nGl; k++)
            {
                float ang = (float)_rng.NextDouble() * Mathf.PI * 2f, rad = 75f + 85f * (float)_rng.NextDouble();
                var off = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                if (Mathf.Abs(off.x) < 70f + 8f && off.y > -65f - 8f - 20f && off.y < 65f + 8f - 20f) continue;
                made++;
                var pos = c + off;
                After(0.18f + made * 0.04f, () => Burst(pos, "FX/glint", 1, 8f + 9f * (float)_rng.NextDouble(), 22f, 0.45f + 0.4f * (float)_rng.NextDouble(), Color.white, false));
            }
            // İki su halkası 50 → 156 px, 850 ms, ikincisi 160 ms gecikmeli; alfa 0 → .65 → 0.
            var waveCol = GlassArt.Hex(0xA8F5F7);
            for (int w = 0; w < 2; w++)
            {
                var wave = Art("Ring", hole, "FX/ring");
                var wrt = wave.rectTransform;
                wrt.anchorMin = wrt.anchorMax = wrt.pivot = new Vector2(0.5f, 0.5f);
                wrt.anchoredPosition = new Vector2(0f, -44f);
                wave.color = GlassArt.A(waveCol, 0f);
                T(0.18f + 0.16f * w, 0.85f, p =>
                {
                    if (!wave) return;
                    float d0 = Mathf.Lerp(50f, 156f, GlassArt.EO(p));
                    wrt.sizeDelta = new Vector2(d0, d0 * 0.28f);
                    wave.color = GlassArt.A(waveCol, 0.65f * (p < 0.25f ? p / 0.25f : 1f - (p - 0.25f) / 0.75f));
                }, () => { if (wave) Kill(wave.gameObject); });
            }
            // Su damlaları 6 adet, 8–19 px, 420–680 ms.
            int ice = Mathf.RoundToInt(6 * pk2);
            for (int k = 0; k < ice; k++)
            {
                var img = Art("Drop", hole, k % 2 == 0 ? "FX/ice3" : (_rng.Next(2) == 0 ? "FX/shard" : "FX/ice2"));
                var drt = img.rectTransform;
                drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 0.5f);
                float sz = 8f + 11f * (float)_rng.NextDouble(), life = 0.42f + 0.26f * (float)_rng.NextDouble();
                drt.sizeDelta = new Vector2(sz, sz);
                var p0 = new Vector2((k - (ice - 1) / 2f) * 18f, -(22f + 8f + 6f * (float)_rng.NextDouble()));
                var vel = new Vector2((k - (ice - 1) / 2f) * 50f + ((float)_rng.NextDouble() - 0.5f) * 40f, 260f + 90f * (float)_rng.NextDouble());
                T(0.18f + 0.03f * k, life, q =>
                {
                    if (!drt) return;
                    float tt = q * life;
                    drt.anchoredPosition = p0 + vel * tt + new Vector2(0f, -1100f * tt * tt);
                    float al = tt > life - 0.12f ? (life - tt) / 0.12f : 1f;
                    img.color = new Color(1f, 1f, 1f, 0.8f * Mathf.Clamp01(al));
                }, () => { if (drt) Kill(drt.gameObject); });
            }
            switch (kind)
            {
                case "seal": case "clownfish": Burst(c, "FX/bubble", 4, 34f, 110f, 0.9f, Color.white, true); break;
                case "puffin": Burst(c, "FX/glint", 4, 22f, 90f, 0.8f, GlassArt.Hex(0xFFD27A), false); break;
                case "otter": Burst(c, "FX/glint", 4, 22f, 90f, 0.8f, GlassArt.Hex(0xFFB3D1), false); break;
            }
            FlyToHud(c + new Vector2(0f, -60f), gen);
        }

        /// <summary>
        /// F36 3.4–3.5: canlının göğsünden çıkan kurtarma ışığı (FX/star 42 px + FX/aqua 104 px .70, 10 iz) ikinci derece Bezier ile
        /// HUD portresine 500 ms'de uçar; varışta sayaç artar, rozet 1,13 / sayaç 1,24 tepkisi, 6 altın parıltı, star-gain.
        /// HUD varışları en az 180 ms aralıklı.
        /// </summary>
        private void FlyToHud(Vector2 from, int gen)
        {
            var to = HudPortraitFx;
            float arriveAt = Mathf.Max(_now + 1.55f, _lastArrive + 0.18f);
            _lastArrive = arriveAt;
            float startIn = arriveAt - 0.5f - _now;
            var mid = (from + to) / 2f;
            var ctrl = new Vector2(Mathf.Clamp(mid.x + (540f - mid.x > 0 ? 65f : -65f), 80f, 1000f), Mathf.Max(120f, mid.y - 140f));
            Vector2 Bz(float t) => (1 - t) * (1 - t) * from + 2 * (1 - t) * t * ctrl + t * t * to;
            T(startIn - 0.15f, 0.15f, null, () =>
            {
                if (gen != _flyGen) return;
                var glow = Art("FlyGlow", _fx, "FX/aqua");
                var star = Art("FlyStar", _fx, "FX/star");
                var grt = Put(glow.rectTransform, from.x, from.y, 104f, 104f);
                var srt = Put(star.rectTransform, from.x, from.y, 42f, 42f);
                glow.color = new Color(1f, 1f, 1f, 0f); star.color = new Color(1f, 1f, 1f, 0f);
                // 900–1.100 ms: ışık oluşur.
                T(0f, 0.15f, p => { if (glow) { glow.color = new Color(1f, 1f, 1f, 0.7f * p); star.color = new Color(1f, 1f, 1f, p); srt.localScale = Vector3.one * Mathf.Lerp(0.3f, 0.85f, p); } });
                float lastTrail = -1f;
                T(0.15f, 0.5f, p =>
                {
                    if (!srt) return;
                    float e = p < 0.5f ? 2f * p * p : 1f - Mathf.Pow(-2f * p + 2f, 2f) / 2f;
                    var q = Bz(e);
                    srt.anchoredPosition = grt.anchoredPosition = new Vector2(q.x, -q.y);
                    srt.localScale = Vector3.one * (p < 0.5f ? Mathf.Lerp(0.85f, 1.15f, p * 2f) : Mathf.Lerp(1.15f, 0.70f, (p - 0.5f) * 2f));
                    srt.localRotation = Quaternion.Euler(0f, 0f, -135f * p);
                    if (p - lastTrail >= 0.1f)
                    {
                        lastTrail = p;
                        var tr = Art("FlyTrail", _fx, "FX/glint");
                        var trt = Put(tr.rectTransform, q.x, q.y, 18f, 18f);
                        T(0f, 0.28f, pp => { if (tr) { tr.color = new Color(1f, 0.95f, 0.8f, 0.7f * (1f - pp)); trt.localScale = Vector3.one * (1f - 0.6f * pp); } }, () => { if (trt) Kill(trt.gameObject); });
                    }
                }, () =>
                {
                    if (grt) Kill(grt.gameObject);
                    if (srt) Kill(srt.gameObject);
                    if (gen != _flyGen) return;
                    _pendingFly = Mathf.Max(0, _pendingFly - 1);
                    HudArrive();
                });
            });
        }

        /// <summary>F36 3.5: rozet 1→1,13→,97→1,035→1; sayaç 1→1,24→,96→1,06→1 (85/180/310/420 ms); 6 altın parıltı; star-gain 1,05.</summary>
        private void HudArrive()
        {
            RefreshHud(true);
            Sound?.Invoke("star-gain", 12f * Mathf.Log(1.05f, 2f), 0.65f);
            Haptic?.Invoke(0);
            var c = _counter;
            var ct = _countText ? _countText.rectTransform : null;
            float K(float ms, float a, float b, float cc, float d)
            {
                return ms < 85f ? Mathf.Lerp(1f, a, GlassArt.EO(ms / 85f)) : ms < 180f ? Mathf.Lerp(a, b, (ms - 85f) / 95f) : ms < 310f ? Mathf.Lerp(b, cc, (ms - 180f) / 130f) : Mathf.Lerp(cc, d, Mathf.Clamp01((ms - 310f) / 110f));
            }
            T(0f, 0.42f, p =>
            {
                float ms = p * 420f;
                if (c) c.localScale = Vector3.one * K(ms, 1.13f, 0.97f, 1.035f, 1f);
                if (ct) ct.localScale = Vector3.one * K(ms, 1.24f, 0.96f, 1.06f, 1f);
            });
            Burst(HudPortraitFx, "FX/glint", 6, 14f, 70f, 0.45f, GlassArt.Hex(0xFFD98A), false);
            bool all = true;
            for (int a = 0; a < _st.Rescued.Length; a++) if (!_st.Rescued[a]) all = false;
            if (all && _pendingFly == 0)
            {
                var g = Art("GoalGlow", _fx, "FX/aqua");
                var gp = A31 ? ColToBoard(new Vector2(780f, 140f)) : new Vector2(896f, 214f);
                var grt = Put(g.rectTransform, gp.x, gp.y, 360f, 200f);
                T(0f, 0.55f, p => { if (g) g.color = new Color(1f, 0.97f, 0.88f, 0.55f * Mathf.Sin(p * Mathf.PI)); }, () => { if (grt) Kill(grt.gameObject); });
            }
        }

        /// <summary>F10: kurtarma yıldızı yerinde açılır; koyu turkuaz gölge (%15), 3 px beyaz ışıma, fildişi-altın yıldız.</summary>
        private void StarPop(Vector2 pos, float size, float delay, float hold, RectTransform layer = null)
        {
            var lay = layer ? layer : _fx;
            var sh = Art("StarShadow", lay, "FX/star");
            var gl = Art("StarGlow", lay, "FX/glint");
            var st = Art("Star", lay, "FX/star");
            var shr = Put(sh.rectTransform, pos.x, pos.y + 3f, size + 4f, size + 4f);
            var glr = Put(gl.rectTransform, pos.x, pos.y, size + 12f, size + 12f);
            var str = Put(st.rectTransform, pos.x, pos.y, size, size);
            Color shC = GlassArt.Hex(0x0A4652), stC = Color.Lerp(GlassArt.Hex(0xFFFDE8), Color.white, 0.4f);
            foreach (var r in new[] { shr, glr, str }) r.localScale = Vector3.zero;
            sh.color = gl.color = st.color = new Color(1f, 1f, 1f, 0f);
            T(delay, hold + 0.12f, p =>
            {
                if (!str) return;
                float tt = p * (hold + 0.12f);
                float sc = tt < 0.14f ? GlassArt.EP(tt / 0.14f) : 1f;
                float a = tt < hold ? 1f : 1f - (tt - hold) / 0.12f;
                foreach (var r in new[] { shr, glr, str }) r.localScale = Vector3.one * sc;
                str.localRotation = Quaternion.Euler(0f, 0f, 12f * (1f - sc));
                sh.color = GlassArt.A(shC, 0.15f * a);
                gl.color = new Color(1f, 1f, 1f, 0.5f * a);
                st.color = GlassArt.A(stC, a);
            }, () => { if (shr) Kill(shr.gameObject); if (glr) Kill(glr.gameObject); if (str) Kill(str.gameObject); });
        }

        private static float AquaCurve(float t)
        {
            float[] ts = { 0f, 0.08f, 0.18f, 0.30f, 0.45f, 0.55f, 0.70f }, vs = { 0f, 0.40f, 0.68f, 0.60f, 0.40f, 0.25f, 0f };
            for (int k = 1; k < ts.Length; k++) if (t <= ts[k]) return Mathf.Lerp(vs[k - 1], vs[k], (t - ts[k - 1]) / (ts[k] - ts[k - 1]));
            return 0f;
        }

        private readonly System.Random _rng = new System.Random(20261222);

        /// <summary>Parçacık patlaması: up=true yukarı doğru, fall=true aşağı düşer.</summary>
        private void Burst(Vector2 c, string path, int n, float size, float dist, float dur, Color tint, bool up, bool fall = false, RectTransform layer = null)
        {
            var lay = layer ? layer : _fx;
            for (int k = 0; k < n; k++)
            {
                var img = Art("P", lay, path);
                img.color = tint;
                float s = size * (0.8f + 0.4f * (float)_rng.NextDouble());
                var rt = Put(img.rectTransform, c.x, c.y, s, s * (img.sprite ? img.sprite.rect.height / img.sprite.rect.width : 1f));
                float ang = up ? Mathf.Lerp(-150f, -30f, n == 1 ? 0.5f : k / (float)(n - 1)) * Mathf.Deg2Rad : fall ? Mathf.Lerp(20f, 160f, (float)_rng.NextDouble()) * Mathf.Deg2Rad
                    : (k / (float)n + 0.2f * (float)_rng.NextDouble()) * Mathf.PI * 2f;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float dd = dist * (0.7f + 0.5f * (float)_rng.NextDouble());
                float spin = (float)(_rng.NextDouble() * 2 - 1) * 180f;
                T(0.02f * k, dur, p =>
                {
                    if (!rt) return;
                    var q = c + dir * dd * GlassArt.EO(p) + (fall ? new Vector2(0f, 60f * p * p) : Vector2.zero);
                    rt.anchoredPosition = new Vector2(q.x, -q.y);
                    img.color = GlassArt.A(tint, p < 0.6f ? 1f : 1f - (p - 0.6f) / 0.4f);
                    rt.localScale = Vector3.one * (up ? Mathf.Lerp(0.5f, 1.1f, GlassArt.EP(Mathf.Clamp01(p * 2f))) : 1f - 0.3f * p);
                    if (!up) rt.localRotation = Quaternion.Euler(0f, 0f, spin * p);
                }, () => { if (rt) Kill(rt.gameObject); });
            }
        }

        // ---- HUD ----------------------------------------------------------------------------------------------------------------------
        private RectTransform _movesBox, _counter;
        private const float HudY = 220f, PanelX = 535f, PanelW = 620f;
        /// <summary>Kurtarılan canlının uçtuğu portre merkezi (tuval).</summary>
        private static Vector2 HudPortrait => R3 ? new Vector2(363f, 256f) : new Vector2(PanelX - PanelW / 2f + 170f - 150f + 62f, HudY);

        private void BuildHud()
        {
            if (A31) { BuildHudA31(); return; }
            if (R3) { BuildHudR3(); return; }
            var hud = Layer("Hud", _col);
            // 2026-12-23 Tasarım V3.2 E + yapımcı: "hamle ve görev çubuğunu durdurma butonunun yanına, bölüm yazısının yerine al;
            // bölümü de sadece sayı olarak sağa al". Üst sıra: duraklat | görev + hamle krem paneli | bölüm numarası.
            ArtButton(hud, "Pause", 122f, HudY, 120f, "HUD/pause", ShowPause);
            var panel = Put(UiFactory.Rect("TaskPanel", hud), PanelX, HudY, PanelW, 150f);
            var psh = GlassArt.Shadow("PanelShadow", panel, GlassArt.A(GlassArt.Hex(0x01212B), 0.28f), 26f);
            Put(psh.rectTransform, PanelW / 2f, 75f + 7f, PanelW - 10f, 146f);
            UiFactory.Stretch(Art("Pill", panel, "HUD/counter", true).rectTransform);
            _counter = Put(UiFactory.Rect("Counter", panel), 170f, 75f, 300f, 150f);
            Put(Art("Socket", _counter, "HUD/socket").rectTransform, 62f, 75f, 106f, 106f);
            _portrait = Art("Portrait", _counter, "Animal/" + Kind(0) + "_portrait");
            Put(_portrait.rectTransform, 62f, 75f, 102f, 102f);
            if (_lv.Clear)
            {
                // V3.2 F2 Tam Temizlik: sol alan iki satır — canlı 0/6 ve küçük saten rulo 0/28.
                // F41.2: satırlar arası 54 px; canlı 45 px, bant 41 px; gerçek saten rulo 48×31, −12°.
                _countText = Label("N", _counter, "", 45, HudNum, 205f, 48f, 190f, 56f);
                // F43.3: kalın rulo (mint_roll3), yalnız spiral uçlu sağ 48 px görünür (Filled), görünür 48×28, −8°, gölge Y+2 alfa .22.
                var rsh = GlassArt.Shadow("RollShadow", _counter, GlassArt.A(GlassArt.Hex(0x01212B), 0.22f), 6f);
                Put(rsh.rectTransform, 150f, 104f, 46f, 22f);
                var roll = Art("Roll", _counter, "Tape/mint_roll3");
                roll.type = Image.Type.Filled;
                roll.fillMethod = Image.FillMethod.Horizontal;
                roll.fillOrigin = (int)Image.OriginHorizontal.Right;
                roll.fillAmount = 48f / 71f;
                var rr = Put(roll.rectTransform, 150f, 102f, 71f, 28f);
                rr.pivot = new Vector2(1f - 24f / 71f, 0.5f);
                rr.localRotation = Quaternion.Euler(0f, 0f, 8f);
                _tapeCountText = Label("T", _counter, "", 41, HudNum, 232f, 102f, 140f, 50f);
            }
            else
            {
                Label("SavedLbl", _counter, "Kurtarılan", 33, HudCap, 205f, 44f, 200f, 42f);
                _countText = Label("N", _counter, "", 56, HudNum, 205f, 100f, 190f, 70f);
            }
            var div = UiFactory.Image("Divider", panel, null, GlassArt.Hex(0xC5B69D, 0.75f));
            Put(div.rectTransform, 362f, 75f, 2f, 86f);
            _movesBox = Put(UiFactory.Rect("Moves", panel), 497f, 75f, 230f, 150f);
            _movesLbl = Label("MovesLbl", _movesBox, _lv.Freeze ? "Süre" : "Hamle", 33, HudCap, 115f, 44f, 220f, 42f);
            _movesText = Label("N", _movesBox, "", 57, HudNum, 115f, 100f, 220f, 70f);
            // F35 P2: bölüm numarası 58 px #FFF9EA; dört basamakta taşmasın (genişlik 190, otomatik küçülme).
            _levelText = Label("Title", hud, _lv.Id.ToString(), 58, GlassArt.Hex(0xFFF9EA), 970f, HudY, 190f, 90f);
            UiTypography.StyleTitle(_levelText, Petrol);
            _levelText.enableAutoSizing = true; _levelText.fontSizeMin = 40f; _levelText.fontSizeMax = 58f;
            _tutorial = Label("Tutorial", hud, TutorialText(), 40, GlassArt.Hex(0xFFFDF5), 540f, 378f, 940f, 60f);
            UiTypography.StyleTitle(_tutorial, Petrol);
            _tutorial.alpha = string.IsNullOrEmpty(_tutorial.text) ? 0f : 1f;
            _tutorial.enabled = true;
            _undoBtn = ArtButton(hud, "Undo", 260f, 2050f, 193f, "HUD/undo", DoUndo);
            _hintBtn = ArtButton(hud, "Hint", 540f, 2050f, 193f, "HUD/hint", DoHint);
            ArtButton(hud, "Restart", 820f, 2050f, 193f, "HUD/restart", () => Go(_index));
        }

        /// <summary>A3.1 öğretici satırı: cam panel altı (240) ile tahta üstü arası.</summary>
        private float TutY => (240f + (BCY - 622f * BS)) / 2f;

        /// <summary>
        /// A3.1 üst panel (layout_tr.md): hud_glass tam genişlik, 240 + güvenli üst (yukarı taşar), alt gölge 72; ayraçlar x 420/812;
        /// duraklat (92,130); BÖLÜM (282,75/150), KURTARILAN (615,71) + canlı (525,150) + sayı (687,151), HAMLE/SÜRE (943,75/150).
        /// Alt araçlar x 190/540/890, y=H−250 (tahtanın en az 134 altı): ısı tabancası, makas, ekstra; yeşil stok rozeti (+65,−65).
        /// </summary>
        private void BuildHudA31()
        {
            var hud = Layer("Hud", _col);
            var head = GlassArt.Hex(0xF1EBD7);
            var sh = GlassArt.Hex(0x153B43);
            _hudShadow = Put(Art("HudShadow", hud, "A31/Hud/hud_bottom_shadow").rectTransform, 540f, 246f, 1080f, 72f);
            var glass = Art("HudGlass", hud, "A31/Hud/hud_glass", true);
            Put(glass.rectTransform, 540f, 120f - 200f, 1080f, 240f + 400f);
            // A31-05: panelde düşük yoğunluklu su yansıması (maskeli, ölçek 1,35, alfa ~0,075) ve 2,5 px alt kenar ışığı.
            var pm = Put(UiFactory.Rect("HudGlassMask", hud), 540f, 120f - 200f, 1080f, 640f);
            _hudWide.Clear();
            _hudWide.Add(glass.rectTransform); _hudWide.Add(pm);
            pm.gameObject.AddComponent<RectMask2D>();
            _hudCaustics = Art("HudCaustics", pm, "A31/Hud/water_caustics");
            _hudCaustics.rectTransform.anchorMin = _hudCaustics.rectTransform.anchorMax = new Vector2(0f, 1f);
            _hudCaustics.rectTransform.sizeDelta = new Vector2(1080f * 1.35f, 2340f * 1.35f);
            _hudCaustics.rectTransform.anchoredPosition = new Vector2(540f, -1170f * 1.35f + 600f);
            _hudCaustics.color = new Color(1f, 1f, 1f, 0.075f);
            var edge = UiFactory.Image("HudEdge", hud, null, GlassArt.A(GlassArt.Hex(0x9DDBE5), 0.48f));
            Put(edge.rectTransform, 540f, 238.5f, 1080f - 84f, 2.5f);
            edge.raycastTarget = false;
            Put(Art("Div1", hud, "A31/Hud/hud_divider").rectTransform, 420f, 125f, 3f, 118f);
            Put(Art("Div2", hud, "A31/Hud/hud_divider").rectTransform, 812f, 125f, 3f, 118f);
            var pause = ArtButton(hud, "Pause", 92f, 130f, 124f, "A31/Hud/hud_pause", ShowPause);
            var pf = pause.Find("Vis/Face") as RectTransform;
            if (pf) { pf.anchorMin = pf.anchorMax = new Vector2(0.5f, 0.5f); pf.sizeDelta = new Vector2(58f, 68f); pf.anchoredPosition = Vector2.zero; }
            // A31-01–04: başlık 38/35/38 (harf aralığı 4/2,5/4 px), sayılar 112/88/112, dolgun krem degrade, ince kontur.
            Text Head(string n, string t, float x, float y, int size, float spacingPx)
            {
                var l = Label(n, hud, t, size, head, x, y, 330f, 50f);
                l.characterSpacing = spacingPx / size * 100f;
                A31Style(l, false);
                return l;
            }
            Text Num(string n, Transform par, float x, float y, int size, float w)
            {
                var l = Label(n, par, "", size, Color.white, x, y, w, size * 1.15f);
                A31Style(l, true);
                l.enableAutoSizing = true; l.fontSizeMax = size; l.fontSizeMin = size * 0.6f;
                return l;
            }
            Head("LevelLbl", "BÖLÜM", 282f, 72f, 38, 4f);
            _levelText = Num("Title", hud, 282f, 151f, _lv.Id >= 1000 ? 88 : 112, 250f);
            _levelText.text = _lv.Id.ToString();
            string kind = Kind(0);
            _counter = Put(UiFactory.Rect("Counter", hud), 615f, 125f, 360f, 200f);
            if (_lv.Clear || StoneGoal > 0)
            {
                // İki satırlı görev: canlı 76×66 / 48 px; alt satır rulo 66×42 ya da taş 60×60 / 44 px; satır arası 62.
                Head("SavedLbl", "GÖREV", 615f, 70f, 35, 2.5f);
                _portrait = Art("Portrait", hud, "Animal/" + kind + "_portrait");
                _portrait.preserveAspect = true;
                Put(_portrait.rectTransform, 540f, 118f, 76f, 66f);
                _countText = Num("N", hud, 670f, 118f, 48, 200f);
                if (_lv.Clear)
                {
                    _tapeCountText = Num("T", hud, 670f, 180f, 44, 200f);
                    Put(Art("TapeIcon", hud, "Tape/red_right").rectTransform, 540f, 180f, 66f, 42f);
                }
                else
                {
                    _stoneCountText = Num("S", hud, 670f, 180f, 44, 200f);
                    string sk = "aqua"; foreach (var sn in _lv.Stones) if (sn.Animal < 0 && sn.Required) { sk = sn.Kind; break; }
                    var si = Art("StoneIcon", hud, "A31/Stones/" + sk + "_body");
                    si.preserveAspect = true;
                    Put(si.rectTransform, 540f, 180f, 60f, 60f);
                }
            }
            else
            {
                Head("SavedLbl", "KURTARILAN", 615f, 70f, 35, 2.5f);
                _portrait = Art("Portrait", hud, "Animal/" + kind + "_portrait");
                _portrait.preserveAspect = true;
                Put(_portrait.rectTransform, 522f, 149f, 148f, 126f); // A31-06
                _countText = Num("N", hud, 694f, 150f, 88, 210f);
            }
            _movesBox = Put(UiFactory.Rect("Moves", hud), 943f, 125f, 250f, 210f);
            _movesLbl = Label("MovesLbl", _movesBox, _lv.Freeze ? "SÜRE" : "HAMLE", 38, head, 125f, 72f - 20f, 250f, 50f);
            _movesLbl.characterSpacing = 4f / 38f * 100f;
            A31Style(_movesLbl, false);
            _movesText = Num("N", _movesBox, 125f, 151f - 20f, _lv.Freeze ? 86 : 112, 250f);
            _tutorial = Label("Tutorial", hud, TutorialText(), 40, GlassArt.Hex(0xFFFDF5), 540f, TutY, 940f, 56f);
            UiTypography.StyleTitle(_tutorial, sh);
            _tutorial.alpha = string.IsNullOrEmpty(_tutorial.text) ? 0f : 1f;
            _tutorial.enabled = true;
            // Alt araçlar (A31-18): çap 196, dokunma 218, merkez Y 2040 (tahtanın en az 134 altı); rozet 62 (+67,−67), sayı 40.
            float ty = Mathf.Max(DH - 300f, BCY + 622f * BS + 134f);
            _undoBtn = null; _hintBtn = null;
            _heatBtn = ToolButton(hud, "Heat", 190f, ty, "A31/Tools/heat_normal", ToggleHeat);
            _cutBtn = ToolButton(hud, "Scissors", 540f, ty, "A31/Tools/scissors_normal", ToggleCut);
            _extraBtn = ToolButton(hud, "Extra", 890f, ty, "A31/Tools/extra_normal", ExtraTap);
            _cutBadge = _cutBtn.Find("Stock")?.GetComponent<Image>();
            _cutCount = _cutBtn.Find("Stock/N")?.GetComponent<Text>();
            RefreshCut(); RefreshTools();
        }

        /// <summary>
        /// A31-02 yazı yüzeyi: başlık #F1EBD7; sayı dikey degrade #FFF9E8 → #E9D6AE (Black görünümü için hafif genişletme),
        /// kontur #31545A ~1,2 px alfa .55, alt gölge #153B43 Y+4 alfa .60 yumuşak.
        /// </summary>
        private static void A31Style(Text l, bool number)
        {
            UiTypography.StyleTitle(l, GlassArt.Hex(0x31545A));
            var m = l.fontMaterial;
            m.SetFloat(TMPro.ShaderUtilities.ID_FaceDilate, number ? 0.2f : 0.1f);
            m.SetColor(TMPro.ShaderUtilities.ID_OutlineColor, GlassArt.A(GlassArt.Hex(0x31545A), 0.55f));
            m.SetFloat(TMPro.ShaderUtilities.ID_OutlineWidth, 0.07f);
            m.SetColor(TMPro.ShaderUtilities.ID_UnderlayColor, GlassArt.A(GlassArt.Hex(0x153B43), 0.60f));
            m.SetFloat(TMPro.ShaderUtilities.ID_UnderlayOffsetY, -0.45f);
            m.SetFloat(TMPro.ShaderUtilities.ID_UnderlaySoftness, 0.35f);
            if (!number) return;
            l.enableVertexGradient = true;
            var top = GlassArt.Hex(0xFFF9E8); var bot = GlassArt.Hex(0xE9D6AE);
            l.colorGradient = new TMPro.VertexGradient(top, top, bot, bot);
            l.color = Color.white;
        }

        private RectTransform _heatBtn, _extraBtn;

        /// <summary>A3.1 araç düğmesi: 190 px görsel, 210 px dokunma, Y+8 gölge, yeşil stok rozeti 60 px (+65,−65) ve 38 px beyaz sayı.</summary>
        private RectTransform ToolButton(RectTransform hud, string name, float x, float y, string art, Action click)
        {
            var sh = GlassArt.Shadow(name + "Shadow", hud, GlassArt.A(GlassArt.Hex(0x01212B), 0.30f), 16f);
            Put(sh.rectTransform, x, y + 8f, 186f, 186f);
            var b = ArtButton(hud, name, x, y, 218f, art, click);
            var face = b.Find("Vis/Face") as RectTransform;
            if (face) { face.anchorMin = face.anchorMax = new Vector2(0.5f, 0.5f); face.sizeDelta = new Vector2(196f, 196f); face.anchoredPosition = Vector2.zero; }
            var st = Art("Stock", b, "A31/Tools/stock");
            st.raycastTarget = false;
            Put(st.rectTransform, 109f + 67f, 109f - 67f, 62f, 62f);
            var n = Label("N", st.rectTransform, "3", 40, Color.white, 31f, 29f, 62f, 50f);
            UiTypography.StyleTitle(n, GlassArt.Hex(0x0E5A43));
            return b;
        }

        private void ToolSoon(string msg)
        {
            Sound?.Invoke("tape-deny", 0f, 0.5f);
            Haptic?.Invoke(0);
            FlashTip(msg, 1.4f);
        }

        /// <summary>
        /// R3 üst panel (docs layout_tr.md, 1080 tuval): gölge + hud_base 1052×310 (540,253), şerit 642×135 (540,94) üstünde yalnız
        /// bölüm sayısı 81 px #FFF9EC; duraklat 150 (152,253); portre 181 (363,256); Kurtarılan/Hamle başlıkları 44 px (590/865, 203),
        /// sayılar 89 px (y 291); alt sıra geri al / makas / ipucu 233 px (252/540/828, 2058), ortak gölge.
        /// </summary>
        private void BuildHudR3()
        {
            var hud = Layer("Hud", _col);
            var ink = GlassArt.Hex(0x053E49);
            Put(Art("HudShadow", hud, "R3/HUD/shadow_hud_base").rectTransform, 540f, 266f, 1052f + 119f, 310f + 120f);
            Put(Art("HudBase", hud, "R3/HUD/hud_base").rectTransform, 540f, 253f, 1052f, 310f);
            Put(Art("RibbonShadow", hud, "R3/HUD/shadow_hud_ribbon").rectTransform, 540f, 107f, 642f + 119f, 135f + 119f);
            Put(Art("Ribbon", hud, "R3/HUD/hud_ribbon").rectTransform, 540f, 94f, 642f, 135f);
            _levelText = Label("Title", hud, _lv.Id.ToString(), 81, GlassArt.Hex(0xFFF9EC), 540f, 89f, 420f, 110f);
            UiTypography.StyleTitle(_levelText, GlassArt.Hex(0x00434B));
            // F70.2: bölüm numarası konturu inceltildi (~1.5–2 px).
            _levelText.fontMaterial.SetFloat(TMPro.ShaderUtilities.ID_OutlineWidth, 0.1f);
            _levelText.enableAutoSizing = true; _levelText.fontSizeMin = 56f; _levelText.fontSizeMax = _lv.Id >= 1000 ? 70f : 81f;
            Put(Art("PauseShadow", hud, "R3/HUD/shadow_pause").rectTransform, 152f, 266f, 269f, 269f);
            ArtButton(hud, "Pause", 152f, 253f, 150f, "R3/HUD/pause", ShowPause);
            string kind = Kind(0);
            // F70.1: penguen dışındaki portrelerde turkuaz halka + inci kenar yuvası (174, halka 5, inci 3).
            bool ringed = kind == "penguin";
            if (!ringed)
            {
                Put(UiFactory.Image("PortraitRing", hud, UiArt.Circle, GlassArt.Hex(0x2FB3AA)).rectTransform, 363f, 256f, 174f, 174f);
                Put(UiFactory.Image("PortraitPearl", hud, UiArt.Circle, GlassArt.Hex(0xFFF9EC)).rectTransform, 363f, 256f, 164f, 164f);
                Put(UiFactory.Image("PortraitBed", hud, UiArt.Circle, GlassArt.Hex(0xE2F8F3)).rectTransform, 363f, 256f, 158f, 158f);
            }
            _portrait = Art("Portrait", hud, Resources.Load<Texture2D>("Tape/Art/R3/HUD/portrait_" + kind) ? "R3/HUD/portrait_" + kind : "Animal/" + kind + "_portrait");
            Put(_portrait.rectTransform, 363f, 256f, ringed ? 181f : 160f, ringed ? 181f : 160f);
            _counter = Put(UiFactory.Rect("Counter", hud), 590f, 247f, 250f, 190f);
            if (_lv.Clear)
            {
                Label("SavedLbl", _counter, "Görev", 36, ink, 125f, 40f, 250f, 46f);
                _countText = Label("N", _counter, "", 48, ink, 125f, 96f, 250f, 60f);
                _tapeCountText = Label("T", _counter, "", 48, ink, 125f, 170f, 250f, 60f);
            }
            else
            {
                Label("SavedLbl", _counter, "Kurtarılan", 44, ink, 125f, 95f - 44f, 250f, 56f);
                _countText = Label("N", _counter, "", 89, ink, 125f, 95f + 44f, 250f, 100f);
            }
            _movesBox = Put(UiFactory.Rect("Moves", hud), 865f, 247f, 240f, 190f);
            _movesLbl = Label("MovesLbl", _movesBox, _lv.Freeze ? "Süre" : "Hamle", 44, ink, 120f, 95f - 44f, 240f, 56f);
            _movesText = Label("N", _movesBox, "", _lv.Freeze ? 66 : 89, ink, 120f, 95f + 44f, 240f, 100f);
            _tutorial = Label("Tutorial", hud, TutorialText(), 40, GlassArt.Hex(0xFFFDF5), 540f, 465f, 940f, 56f); // F67: panel altı ile çerçeve üstü arası ortada
            UiTypography.StyleTitle(_tutorial, Petrol);
            _tutorial.alpha = string.IsNullOrEmpty(_tutorial.text) ? 0f : 1f;
            _tutorial.enabled = true;
            foreach (float x in new[] { 252f, 540f, 828f })
                Put(Art("BtnShadow", hud, "R3/HUD/shadow_undo_normal").rectTransform, x, 2071f, 353f, 353f);
            _undoBtn = ArtButton(hud, "Undo", 252f, 2058f, 233f, "R3/HUD/undo_normal", DoUndo);
            // Makas (rules_tr.md): stok ekonomisi bağlanana dek pasif görünüm.
            _cutBtn = ArtButton(hud, "Scissors", 540f, 2058f, 233f, "R3/HUD/scissors_normal", ToggleCut);
            _cutBadge = Art("CutBadge", _cutBtn, "R3/HUD/count_badge");
            Put(_cutBadge.rectTransform, 196f, 40f, 78f, 78f);
            _cutBadge.raycastTarget = false;
            _cutCount = Label("CutN", _cutBadge.rectTransform, "", 40, GlassArt.Hex(0xFFF9EC), 39f, 37f, 70f, 56f);
            UiTypography.StyleTitle(_cutCount, GlassArt.Hex(0x00434B));
            RefreshCut();
            _hintBtn = ArtButton(hud, "Hint", 828f, 2058f, 233f, "R3/HUD/hint_normal", DoHint);
        }

        /// <summary>Kabartmalı fildişi düğme (paket görseli): basışta 3–4 px aşağı ve %96.</summary>
        private RectTransform ArtButton(RectTransform parent, string name, float cx, float cy, float size, string art, Action click)
        {
            var root = Put(UiFactory.Rect(name, parent), cx, cy, size, size);
            var vis = UiFactory.Stretch(UiFactory.Rect("Vis", root));
            UiFactory.Stretch(Art("Face", vis, art).rectTransform);
            var hit = UiFactory.Image("Hit", root, null, new Color(0, 0, 0, 0));
            UiFactory.Stretch(hit.rectTransform);
            hit.raycastTarget = true;
            var press = hit.gameObject.AddComponent<GlassPress>();
            press.Target = vis;
            press.Click = () => { if (_busy) return; Sound?.Invoke("ui-button", 0f, 1f); Haptic?.Invoke(0); click(); };
            return root;
        }

        private void RefreshHud(bool pulse)
        {
            int saved = 0, next = -1;
            for (int a = 0; a < _st.Rescued.Length; a++)
            {
                if (_st.Rescued[a]) saved++;
                else if (next < 0) next = a;
            }
            if (_countText) _countText.text = Mathf.Max(0, saved - _pendingFly) + "/" + _lv.Animals.Count;
            if (_tapeCountText)
            {
                int gone = 0;
                foreach (var a in _st.Active) if (!a) gone++;
                _tapeCountText.text = gone + "/" + _st.Active.Length;
                // F41.2: son canlı kurtulup bant kaldıysa kısa yönlendirme (bölümde bir kez).
                if (saved == _lv.Animals.Count && gone < _st.Active.Length && !_clearTip) { _clearTip = true; FlashTip("Harika! Şimdi kalan bantları kaldır!", 2.2f); }
            }
            if (_stoneCountText)
            {
                int goal = 0, broke = 0;
                for (int k = 0; k < _lv.Stones.Count; k++)
                    if (_lv.Stones[k].Animal < 0 && _lv.Stones[k].Required) { goal++; if (_st.StoneHp[k] <= 0) broke++; }
                _stoneCountText.text = broke + "/" + goal;
                if (saved == _lv.Animals.Count && broke < goal && !_stoneTip) { _stoneTip = true; FlashTip("Harika! Şimdi kalan taşları kır!", 2.2f); }
            }
            if (_portrait)
            {
                var sp = TapeArt.S("Animal/" + Kind(next < 0 ? 0 : next) + "_portrait");
                if (sp && _portrait.sprite && sp != _portrait.sprite && pulse)
                {
                    var pt = _portrait;
                    var prt = pt.rectTransform;
                    T(0f, 0.07f, p => { if (prt) prt.localScale = Vector3.one * Mathf.Lerp(1f, 0.82f, p); }, () =>
                    {
                        if (!pt) return;
                        pt.sprite = sp;
                        T(0f, 0.07f, p => { if (prt) prt.localScale = Vector3.one * (p < 0.6f ? Mathf.Lerp(0.82f, 1.06f, p / 0.6f) : Mathf.Lerp(1.06f, 1f, (p - 0.6f) / 0.4f)); });
                    });
                }
                else if (sp) _portrait.sprite = sp;
            }
            RefreshMoves(pulse);
        }

        private void RefreshMoves(bool pulse)
        {
            RefreshCut(); RefreshTools();
            if (_undoBtn)
            {
                var face = _undoBtn.Find("Vis/Face")?.GetComponent<Image>();
                var sp2 = TapeArt.S(R3 ? (_history.Count > 0 ? "R3/HUD/undo_normal" : "R3/HUD/undo_disabled") : _history.Count > 0 ? "HUD/undo" : "HUD/UndoDisabled");
                if (face && sp2) face.sprite = sp2;
            }
            if (_lv.Freeze) { FreezeHud(); return; }
            if (_movesText)
            {
                int left = _lv.Limited ? Mathf.Max(0, TapeRules.MoveCap(_lv, _st) - _st.Used) : -1;
                // V3.2 E3: 3 sıcak turuncu, 2 mercan, 1 mercan nabız, 0 koyu kırmızı.
                _movesText.text = left < 0 ? "∞" : left.ToString();
                _movesText.color = A31
                    ? (left < 0 || left >= 4 ? Color.white : left == 3 ? GlassArt.Hex(0xFFD078) : left == 2 ? GlassArt.Hex(0xFF9D69) : left == 1 ? GlassArt.Hex(0xFF776B) : GlassArt.Hex(0xF06561))
                    : left < 0 || left >= 4 ? Ink : left == 3 ? GlassArt.Hex(0xC76A19) : left >= 1 ? GlassArt.Hex(0xCE493E) : GlassArt.Hex(0x9E2A22);
                if (pulse && left >= 0 && _movesBox)
                {
                    var mb = _movesBox;
                    T(0f, 0.22f, p => { if (mb) mb.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(p * Mathf.PI)); });
                }
            }
        }

        private void PulseCounter()
        {
            var c = _counter;
            T(0f, 0.3f, p => { if (c) c.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(p * Mathf.PI)); });
        }

        // ---- Öğretici --------------------------------------------------------------------------------------------------------------
        private string TutorialText() => _lv.Id switch
        {
            1 => "Bandı ok yönünde sürükle!", _ => _lv.Tip ?? "", // V4.0 (2026-12-23): öğretici metinler paket CSV'sinin "ogretici_metin" sütunundan
        };

        private string FirstColor()
        {
            if (_lv.Solution == null || _lv.Solution.Count == 0) return "";
            string c = _lv.Tapes[TapeRules.IndexOf(_lv, _lv.Solution[0])].Color;
            return c switch { "red" => "Kırmızı", "yellow" => "Sarı", "mint" => "Turkuaz", "purple" => "Mor", _ => "" };
        }

        private float _idle;

        private void StartTutorial() { _idle = 0f; _hinted = false; _tutStep = 0; _handShown = 0; }

        private int _tutStep, _handShown;
        private RectTransform _hand;

        /// <summary>
        /// F32 eğitim eli: 0–150 ms belirir, 150–280 basar, 280–400 temas halkası (72 px, #B8FFF5) genişler, 400–1250 ok yönünde
        /// sürükler (bant boyunun %60'ı, en çok 420 px), 1250–1430 bekler, 1430–1600 kalkarak kaybolur. Oyun durumunu değiştirmez.
        /// </summary>
        private void ShowHand(int t)
        {
            if (t < 0 || _view == null || _view[t] == null || _hand) return;
            _handShown++;
            var td = _lv.Tapes[t];
            var a = CellC(td.Start);
            var dirC = new Vector2(td.Dir.x, -td.Dir.y);
            float dist = Mathf.Min(0.6f * _view[t].L, 420f);
            var handSp = TapeArt.S("Tutorial/TutorialHand_Drag");
            if (!handSp) return;
            var root = UiFactory.Rect("TutorialHand", _fx);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.sizeDelta = Vector2.zero;
            root.SetAsLastSibling();
            _hand = root;
            var ring = Art("Ring", root, "Tutorial/TutorialTouchRing");
            var rrt = ring.rectTransform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(0.5f, 0.5f);
            ring.color = new Color(1f, 1f, 1f, 0f);
            var sp = handSp;
            // D6: turkuazın sol yarısından başlar.
            a += dirC * 40f;
            var sh = UiFactory.Image("HandShadow", root, sp, new Color(0f, 0.1f, 0.15f, 0f));
            var hd = UiFactory.Image("Hand", root, sp, new Color(1f, 1f, 1f, 0f));
            foreach (var im in new[] { sh, hd })
            {
                im.raycastTarget = false;
                var r = im.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
                r.pivot = new Vector2(0.305f, 0.922f);
                r.sizeDelta = new Vector2(120f, 150f);
            }
            T(0f, 1.6f, p =>
            {
                if (!root) return;
                float ms = p * 1600f;
                float alpha = ms < 150f ? ms / 150f : ms < 1430f ? 1f : 1f - (ms - 1430f) / 170f;
                float press = ms < 150f ? 0f : ms < 280f ? (ms - 150f) / 130f : ms < 1250f ? 1f : ms < 1430f ? 1f : 1f - (ms - 1430f) / 170f;
                float mv = ms < 400f ? 0f : ms < 1250f ? GlassArt.ES((ms - 400f) / 850f) : 1f;
                var pos = a + dirC * (dist * mv) + new Vector2(0f, -10f * (1f - press)) + new Vector2(0f, ms > 1430f ? -20f * (ms - 1430f) / 170f : 0f);
                float k = Mathf.Lerp(1.04f, 0.94f, press);
                hd.rectTransform.anchoredPosition = new Vector2(pos.x, -pos.y);
                hd.rectTransform.localScale = Vector3.one * k;
                hd.color = new Color(1f, 1f, 1f, 0.94f * Mathf.Clamp01(alpha));
                sh.rectTransform.anchoredPosition = new Vector2(pos.x + 4f, -(pos.y + 8f));
                sh.rectTransform.localScale = Vector3.one * k;
                sh.color = new Color(0f, 0.1f, 0.15f, 0.22f * Mathf.Clamp01(alpha));
                float rp = ms < 280f ? 0f : Mathf.Clamp01((ms - 280f) / 120f);
                rrt.anchoredPosition = new Vector2(a.x, -a.y);
                rrt.sizeDelta = Vector2.one * Mathf.Lerp(56f, 84f, rp);
                ring.color = new Color(1f, 1f, 1f, ms < 280f ? 0f : ms < 700f ? (ms < 400f ? 1f : 1f - (ms - 400f) / 300f) : 0f);
            }, () => { if (root) Kill(root.gameObject); _hand = null; });
        }

        private void KillHand()
        {
            if (_hand) Kill(_hand.gameObject);
            _hand = null;
            _idle = 0f;
        }

        private void HideHand()
        {
            var h = _hand;
            if (!h) return;
            _hand = null;
            var imgs = h.GetComponentsInChildren<Image>();
            T(0f, 0.06f, p => { foreach (var im in imgs) if (im) { var c = im.color; c.a *= 1f - p; im.color = c; } }, () => { if (h) Kill(h.gameObject); });
        }

        /// <summary>F32: L01 sürükleme metinleri (100 ms yumuşak geçiş); öğretici bitince susar.</summary>
        private void TutorialSay(string msg)
        {
            if (_lv.Id != 1 || _tutorialDone || !_tutorial || _tutorial.text == msg) return;
            var tu = _tutorial;
            tu.enabled = true;
            float a0 = tu.alpha;
            T(0f, 0.05f, p => { if (tu) tu.alpha = a0 * (1f - p); }, () =>
            {
                if (!tu) return;
                Loc.Set(tu, Loc.Auto(msg));
                var rt = tu.rectTransform;
                T(0f, 0.07f, p => { if (tu) { tu.alpha = p; rt.localScale = Vector3.one * Mathf.Lerp(0.94f, 1.06f, p); } },
                    () => T(0f, 0.08f, p => { if (rt) rt.localScale = Vector3.one * Mathf.Lerp(1.06f, 1f, p); }, () => { if (tu) tu.alpha = 1f; }));
            });
        }

        /// <summary>
        /// Hamle kabul edildi: öğretici metin 110 ms'de söner. F25 L01 iki adım: ilk doğru bant sökülünce, sarım bitiminden
        /// 180 ms sonra ikinci adım metni açılır ve vurgu ikinci banda geçer.
        /// </summary>
        private void TutorialStep(int t)
        {
            bool next = _lv.Id == 1 && _tutStep == 0 && _lv.Solution != null && _lv.Solution.Count > 1 && _lv.Tapes[t].Id == _lv.Solution[0];
            if (next) { _tutStep = 1; _idle = 0f; _hinted = false; }
            else _tutorialDone = true;
            HelpEnd();
            if (!_tutorial) return;
            var tu = _tutorial; float a0 = tu.alpha;
            T(0f, 0.11f, p => { if (tu) tu.alpha = a0 * (1f - p); }, () =>
            {
                if (!tu) return;
                tu.alpha = 0f;
                if (!next) { tu.enabled = false; return; }
                Loc.Set(tu, Loc.AutoF("Şimdi {0} bandı sürükle!", Loc.Auto(ColorName(_lv.Solution[1])).ToLower(Loc.Culture)));
                After(PullSec(_lv.Tapes[t].Len) + 0.18f, () => { if (tu && !_tutorialDone) T(0f, 0.16f, p => { if (tu) tu.alpha = p; }); });
            });
        }

        private string ColorName(string id)
        {
            int i = TapeRules.IndexOf(_lv, id);
            string c = i >= 0 ? _lv.Tapes[i].Color : "";
            return c switch { "red" => "Kırmızı", "yellow" => "Sarı", "mint" => "Turkuaz", "purple" => "Mor", _ => "" };
        }

        /// <summary>İlk hamleye dek öğretici vurgu (L01 tek bant, L02 üst bant, L04 b ve c sırayla, L06 hamle sayacı); 1.6 sn'de bir.</summary>
        private void IdleTutorial(float dt)
        {
            if (_tutorialDone || _busy || SheetOpenForTest) return;
            _idle += dt;
            // L01: 800 ms dokunulmazsa serbest bant iki kez %12 parlar (850 ms); sonra 2,4 sn'de bir.
            if (_helpHint)
            {
                if (_idle < (_hinted ? 3.2f : 0.9f)) return;
                _idle = 0f; _hinted = true;
                HelpShow();
                return;
            }
            float wait = _lv.Id == 1 && !_hinted ? 0.8f : _lv.Id == 1 ? (_handShown < 2 ? 2.3f : 4f) : 2.4f;
            if (_idle < wait) return;
            _idle = 0f;
            _hinted = true;
            int first = _lv.Solution != null && _lv.Solution.Count > _tutStep ? TapeRules.IndexOf(_lv, _lv.Solution[_tutStep]) : -1;
            switch (_lv.Id)
            {
                case 1:
                    ShowHand(first);
                    Flash(first, 0.4f, 0.75f, 0.10f, 2);
                    var hv = first >= 0 ? _view[first] : null;
                    if (hv != null && hv.Wrap) { var hw = hv.Wrap; T(0f, 0.75f, p => { if (hw && !_busy) hw.localScale = Vector3.one * (1f + 0.012f * Mathf.Abs(Mathf.Sin(p * Mathf.PI * 2f))); else if (hw) hw.localScale = Vector3.one; }, () => { if (hw) hw.localScale = Vector3.one; }); }
                    break;
                case 2: case 4: Flash(first, 0f, 0.85f, 0.24f, 2); break;
            }
        }

        private bool _hinted;

        // ---- Makas (R3 rules_tr.md) ---------------------------------------------------------------------------------------------------
        // Stokla çalışan isteğe bağlı yardımcı: açma ücretsiz, uygun bantlar ışıldar; banda dokun, aynı banda ikinci dokunuşla onayla.
        // Başka geçerli hedef seçimi değiştirir; boş alan, makas veya geri düğmesi iptal eder; yanlış hedefte dıdıt (stok değişmez).
        // Onayda: hamle harcanmaz, zincir başlamaz, 1 stok düşer; tek geri alma kaydı tahtayı, sayaçları ve stoku birlikte geri yükler.
        private const string CutKey = "tape_scissors_stock";
        /// <summary>Makas stoku (ekonomiye bağlanana dek yeni oyuncuya 3).</summary>
        public static int CutStock
        {
            get => PlayerPrefs.GetInt(CutKey, 3);
            set { PlayerPrefs.SetInt(CutKey, Mathf.Max(0, value)); PlayerPrefs.Save(); }
        }

        /// <summary>Stok yoksa, eğitim kilidinde (L1 öğreticisi), süreli modda, panel veya animasyon açıkken pasif.</summary>
        private bool CutUsable => _lv != null && !_lv.Freeze && !(_lv.Id == 1 && !_tutorialDone) && CutStock > 0 && !TapeRules.Over(_lv, _st);
        public bool CutModeForTest => _cutMode;
        /// <summary>Yakalama/test: makas modunu açar; select ile ilk uygun bandı seçer, confirm ile keser. Seçilen bant (yoksa −1).</summary>
        public int CutForTest(bool select, bool confirm)
        {
            if (!_cutMode) ToggleCut();
            if (!_cutMode || !select) return -1;
            for (int t = 0; t < _lv.Tapes.Count; t++)
                if (_st.Active[t] && TapeRules.CanCut(_lv, _st, t)) { CutTap(t); if (confirm) CutTap(t); return t; }
            return -1;
        }

        private void RefreshCut()
        {
            if (!_cutBtn) return;
            var face = _cutBtn.Find("Vis/Face")?.GetComponent<Image>();
            string pre = A31 ? "A31/Tools/scissors_" : "R3/HUD/scissors_";
            var sp = TapeArt.S(pre + (_cutMode ? "pressed" : CutUsable || CutRule && SpendGold != null ? "normal" : "disabled"));
            if (face && sp) face.sprite = sp;
            int n = CutStock;
            if (_cutCount) _cutCount.text = n > 99 ? "99+" : n.ToString();
            if (A31) { if (_cutBadge) _cutBadge.color = n > 0 ? Color.white : new Color(0.55f, 0.6f, 0.6f, 1f); }
            else if (_cutBadge) _cutBadge.enabled = _cutCount && (_cutCount.enabled = n > 0);
        }

        private void ToggleCut()
        {
            if (_cutMode) { ExitCut(); return; }
            if (_heatMode) ExitHeat();
            DisarmExtra();
            if (!CutUsable && TryOfferBuy("scissors")) return;
            if (_busy || SheetOpenForTest || !CutUsable) { Sound?.Invoke("tape-deny", 0f, 0.55f); Haptic?.Invoke(0); ShakeCut(); return; }
            CloseSheet();
            KillHand();
            _cutMode = true;
            _cutSel = -1;
            // Tahta dışındaki boş alan iptal eder (üst panel ve düğmeler bunun üstünde kalır).
            var c = UiFactory.Image("CutCatch", _hit.parent, null, new Color(0f, 0f, 0f, 0f));
            c.raycastTarget = true;
            _cutCatch = UiFactory.Stretch(c.rectTransform);
            _cutCatch.SetSiblingIndex(_hit.GetSiblingIndex());
            c.gameObject.AddComponent<GlassPointer>().Down = _ => ExitCut();
            ToolModeOn(_cutBtn, CutCol);
            CutSay(A31 ? "Makas seçili: kesmek istediğin banda dokun" : "Kesmek istediğin banda dokun");
            RefreshCut();
        }

        private void ExitCut()
        {
            if (!_cutMode) return;
            _cutMode = false;
            ToolModeOff();
            if (_cutSel >= 0 && _view[_cutSel] != null && _view[_cutSel].Wrap) _view[_cutSel].Wrap.localScale = Vector3.one;
            _cutSel = -1;
            if (_cutCatch) Kill(_cutCatch.gameObject);
            _cutCatch = null;
            if (_cutTip) Kill(_cutTip.gameObject);
            _cutTip = null;
            if (_tutorial) _tutorial.alpha = _tutAlpha;
            for (int i = 0; i < _view.Length; i++) { if (_view[i] != null && _view[i].Flash) _view[i].Flash.color = new Color(1f, 1f, 1f, 0f); ToolDim(i, false); }
            RefreshCut();
        }

        private void CutDown(PointerEventData e)
        {
            if (_busy || SheetOpenForTest || !CellAt(e, out var cell)) { ExitCut(); return; }
            int t = TapeRules.Top(_lv, _st, cell);
            if (t < 0) { ExitCut(); return; }
            CutTap(t);
        }

        /// <summary>Makas modunda banda dokunuş (test ve dokunma ortak yolu).</summary>
        public bool CutTap(int t)
        {
            if (!_cutMode || _busy) return false;
            if (!TapeRules.CanCut(_lv, _st, t)) { CutDeny(t); return false; }
            if (_cutSel != t)
            {
                if (_cutSel >= 0 && _view[_cutSel] != null && _view[_cutSel].Wrap) _view[_cutSel].Wrap.localScale = Vector3.one;
                _cutSel = t;
                Sound?.Invoke("ui-button", 0f, 0.8f);
                Haptic?.Invoke(0);
                CutSay(A31 ? "Kesmek için aynı banda tekrar dokun" : "Kesmek için tekrar dokun");
                return false;
            }
            return CutConfirm(t);
        }

        /// <summary>Makas modunda öğretici satırın yerinde kısa yönerge (öğretici metin geçici gizlenir).</summary>
        private void CutSay(string msg)
        {
            if (!_cutTip)
            {
                if (_tutorial) { _tutAlpha = _tutorial.alpha; _tutorial.alpha = 0f; }
                _cutTip = Label("CutTip", _col, msg, 40, GlassArt.Hex(0xFFFDF5), 540f, A31 ? TutY : R3 ? 465f : 378f, 940f, 56f);
                UiTypography.StyleTitle(_cutTip, Petrol);
                _cutTip.raycastTarget = false;
            }
            Loc.Set(_cutTip, Loc.Auto(msg));
            var rt = _cutTip.rectTransform;
            T(0f, 0.15f, p => { if (rt) rt.localScale = Vector3.one * Mathf.Lerp(1.06f, 1f, GlassArt.EO(p)); });
        }

        private void CutDeny(int t)
        {
            if (_now - _denyAt >= 0.35f) { _denyAt = _now; Sound?.Invoke("tape-deny", 0f, 0.55f); Haptic?.Invoke(0); }
            var v = _view[t];
            if (v == null || !v.Wrap) return;
            T(0f, 0.2f, p => { if (v.Wrap) v.Wrap.anchoredPosition = v.Base + new Vector2(6f * Mathf.Sin(p * Mathf.PI * 4f) * (1f - p), 0f); },
                () => { if (v.Wrap) v.Wrap.anchoredPosition = v.Base; });
        }

        private bool CutConfirm(int t)
        {
            // Onayda durum tekrar doğrulanır.
            if (CutStock <= 0 || !TapeRules.CanCut(_lv, _st, t)) { CutDeny(t); return false; }
            var before = _st.Clone();
            var turn = TapeRules.Cut(_lv, _st, t);
            if (turn == null) { CutDeny(t); return false; }
            ExitCut();
            CutStock--;
            RefreshCut();
            _history.Push(before);
            LogAct("CUT:" + _lv.Tapes[t].Id);
            _tutorialDone = true;
            if (_tutorial) _tutorial.alpha = 0f;
            Haptic?.Invoke(1);
            Sound?.Invoke("ui-stone-tap", 0f, 1.15f);
            _busy = true;
            // A3.1: makas iner ve kapanır, bant iki parçaya ayrılır (rulo yok); eski görünümde 140 ms kapanış + söküm.
            float snip = A31 ? ScissorsFx(t) : 0.14f;
            if (!A31) SnipFx(t);
            After(snip, () => { PlayTurn(turn, before); RefreshMoves(false); });
            return true;
        }

        private void SnipFx(int t)
        {
            var d = _lv.Tapes[t];
            var c = (CellC(d.Start) + CellC(d.End)) / 2f;
            bool horiz = d.Dir.x != 0;
            var sh = Art("SnipShine", _fx, "FX/TapeReleaseShine");
            var sr = Put(sh.rectTransform, c.x, c.y, 40f, 190f);
            if (!horiz) sr.localRotation = Quaternion.Euler(0f, 0f, 90f);
            var sc = Art("Snip", _fx, A31 ? "A31/Tools/scissors_normal" : "R3/HUD/scissors_normal");
            var rr = Put(sc.rectTransform, c.x, c.y, 150f, 150f);
            sc.raycastTarget = false; sh.raycastTarget = false;
            T(0f, 0.46f, p =>
            {
                if (!sc || !sh) return;
                float ms = p * 460f;
                // 0–80 ms açılır (×0.6 → ×1.06), 80–140 ms kapanır (×0.88), sonra 320 ms'de söner.
                float k = ms < 80f ? Mathf.Lerp(0.6f, 1.06f, GlassArt.EO(ms / 80f)) : ms < 140f ? Mathf.Lerp(1.06f, 0.88f, (ms - 80f) / 60f) : Mathf.Lerp(0.88f, 1.1f, (ms - 140f) / 320f);
                rr.localScale = Vector3.one * k;
                sc.color = new Color(1f, 1f, 1f, ms < 140f ? 1f : 1f - (ms - 140f) / 320f);
                sh.color = new Color(1f, 1f, 1f, ms < 140f ? 0f : 0.9f * (1f - (ms - 140f) / 320f));
            }, () => { if (sc) Kill(sc.gameObject); if (sh) Kill(sh.gameObject); });
        }

        private void ShakeCut()
        {
            var b = _cutBtn;
            if (b) T(0f, 0.25f, p => { if (b) b.localRotation = Quaternion.Euler(0f, 0f, 8f * Mathf.Sin(p * Mathf.PI * 4f) * (1f - p)); }, () => { if (b) b.localRotation = Quaternion.identity; });
        }

        /// <summary>Uygun bantlar hafif ışıldar; seçili bant güçlü ışık ve %3 kabarma.</summary>
        private void CutTick()
        {
            if (_view == null) return;
            float w = 0.5f + 0.5f * Mathf.Sin(_now * Mathf.PI * 2f / 1.2f);
            for (int i = 0; i < _view.Length; i++)
            {
                var v = _view[i];
                if (v == null || !v.Flash) continue;
                bool ok = _st.Active[i] && TapeRules.CanCut(_lv, _st, i);
                float a = !ok ? 0f : i == _cutSel ? 0.30f + 0.12f * w : 0.06f + 0.10f * w;
                v.Flash.color = new Color(1f, 1f, 1f, a);
                ToolDim(i, _st.Active[i] && !ok);
                if (v.Wrap && i == _cutSel) v.Wrap.localScale = Vector3.one * (1.02f + 0.01f * w);
            }
            if (A31) ToolModeTick(_cutSel >= 0 && _st.Active[_cutSel] ? TapeCenter(_cutSel) : (Vector2?)null, false, _cutSel >= 0 && _lv.Tapes[_cutSel].Dir.x != 0);
        }

        // ---- Geri al / İpucu ------------------------------------------------------------------------------------------------------
        private void DoUndo()
        {
            if (_cutMode) { ExitCut(); return; } // R3 Makas: geri düğmesi seçimi iptal eder
            if (_busy || _history.Count == 0) return;
            _logUndos++;
            LogAct("UNDO");
            CloseSheet();
            int cutsNow = _st.Cuts;
            _st = _history.Pop();
            if (cutsNow > _st.Cuts) CutStock += cutsNow - _st.Cuts; // tek geri alma kaydı stoku da iade eder
            for (int i = _fx.childCount - 1; i >= 0; i--) Kill(_fx.GetChild(i).gameObject);
            _free.Clear();
            _pendingFly = 0; _flyGen++; _lastArrive = -10f; _lastRescueAt = -10f; _rescueBatch = 0; _pullDur.Clear();
            BuildTapes();
            BuildCritters();
            BuildStones();
            BuildLocks();
            BuildMech();
            RefreshHud(false);
        }

        private void DoHint()
        {
            if (_busy || TapeRules.Over(_lv, _st)) return;
            _logHints++;
            var path = TapeRules.Solve(_lv, _st);
            if (path == null || path.Count == 0 || _lv.Limited && path.Count > TapeRules.MoveCap(_lv, _st) - _st.Used)
            {
                var u = _undoBtn;
                if (u) T(0f, 0.6f, p => { if (u) u.localScale = Vector3.one * (1f + 0.14f * Mathf.Abs(Mathf.Sin(p * Mathf.PI * 2f))); });
                return;
            }
            if (path[0] >= 10000) { HintMech(path[0]); return; }
            int t = path[0] < 0 ? ~path[0] : path[0];
            Flash(t, 0f, 0.9f, 0.6f, 3);
            var v = _view[t];
            if (v != null) LookAll(CellC(_lv.Tapes[t].End), false);
        }

        // ---- Sonuç ------------------------------------------------------------------------------------------------------------------
        /// <summary>
        /// F38 5.1: son canlının sevinci ve HUD'a uçan ışığı tamamlanır; HUD varışından 100 ms sonra çerçevede altın-turkuaz ışık,
        /// varıştan 650 ms sonra panel. win-jingle panelden 100 ms önce.
        /// </summary>
        private void Victory()
        {
            LogEnd("kazandi");
            _ended = true;
            Won?.Invoke(_index);
            float arr = Mathf.Max(_lastArrive, _now + 0.2f);
            float tPanel = Mathf.Max(0.6f, arr - _now + 0.65f);
            After(tPanel - 0.55f, () =>
            {
                FrameGlow(GlassArt.Hex(0xFFE7A8), 0.22f, 0.4f);
                FrameGlow(GlassArt.Hex(0x7FF0E8), 0.14f, 0.55f);
                for (int a = 0; a < _lv.Animals.Count; a++)
                {
                    var c = CellC(_lv.Animals[a]);
                    After(0.06f * a, () => Burst(c, "FX/star", 3, 44f, 130f, 0.8f, Color.white, true));
                }
            });
            After(tPanel - 0.1f, () => Sound?.Invoke("win-jingle", 0f, 0.8f));
            After(tPanel, ShowWin);
        }

        /// <summary>F39 6.3: hamle sayacı mercan kırmızısıyla büyür, bekleyen canlılar üzülür, 550 ms'de lose-jingle, 850 ms'de panel.</summary>
        private void LoseFlow()
        {
            _ended = true;
            // 2026-12-28: hamle bittiyse önce reklamla +5 hamle teklifi; kayıp (kalp) oyuncu vazgeçince yazılır.
            _lossPending = true;
            if (!CanAdRevive) CommitLoss();
            Haptic?.Invoke(0);
            var mb = _movesBox;
            if (_movesText) _movesText.color = GlassArt.Hex(0xE0533F);
            T(0f, 0.25f, p => { if (mb) mb.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(p * Mathf.PI)); });
            After(0.2f, () => { if (_peek != null) foreach (var pc in _peek) pc?.Hold("furrow", "worry"); });
            After(0.55f, () => Sound?.Invoke("lose-jingle", 0f, 0.65f));
            After(0.85f, ShowLost);
        }

        private string RescuedLine() => _lv.Animals.Count == 1
            ? Loc.AutoF("{0} kurtarıldı", Loc.Auto(KindName(Kind(0)))) + " · " + Loc.Auto(_st.Used + " hamle")
            : _lv.Animals.Count + " dost kurtarıldı · " + _st.Used + " hamle";

        /// <summary>Sonuç paneli iskeleti (ek paket 2.1): %68 karartma, fildişi panel, yumuşak gölge, 0,94 → 1 açılış.</summary>
        private RectTransform ResultPanel(float h, bool win = false)
        {
            CloseSheet();
            _busy = false;
            var dim = UiFactory.Image("Dim", _sheet, null, GlassArt.A(GlassArt.Hex(0x001A26), 0f));
            UiFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            T(0f, 0.4f, p => { if (dim) dim.color = GlassArt.A(GlassArt.Hex(0x001A26), 0.65f * GlassArt.ES(p)); });
            var holder = UiFactory.Rect("Holder", _sheet);
            holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.5f);
            holder.sizeDelta = new Vector2(DW, DH);
            holder.localScale = _col.localScale;
            var card = Layer("Result", holder);
            var sh = GlassArt.Shadow("Shadow", card, GlassArt.A(GlassArt.Hex(0x0A1824), 0.29f), 42f);
            Put(sh.rectTransform, 540f, 1170f + 22f, 900f, h + 30f);
            Put(Art("Panel", card, "Dialog/LosePanel", true).rectTransform, 540f, 1170f, 870f, h);
            // F38 5.2 / F39 6.3: kazanma 0,76→1,045→,985→1 ve −60→+10→−3→0 px (180/300/450 ms); kaybetme ,88→1,015→1, 32 px yükselir.
            var cg = card.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            var basePos = card.anchoredPosition;
            T(0f, win ? 0.45f : 0.45f, p =>
            {
                if (!card) return;
                float ms = p * 450f, sc, dy;
                if (win)
                {
                    sc = ms < 180f ? Mathf.Lerp(0.76f, 1.045f, GlassArt.EO(ms / 180f)) : ms < 300f ? Mathf.Lerp(1.045f, 0.985f, (ms - 180f) / 120f) : Mathf.Lerp(0.985f, 1f, (ms - 300f) / 150f);
                    dy = ms < 180f ? Mathf.Lerp(-60f, 10f, GlassArt.EO(ms / 180f)) : ms < 300f ? Mathf.Lerp(10f, -3f, (ms - 180f) / 120f) : Mathf.Lerp(-3f, 0f, (ms - 300f) / 150f);
                }
                else
                {
                    sc = ms < 260f ? Mathf.Lerp(0.88f, 1.015f, GlassArt.EO(ms / 260f)) : Mathf.Lerp(1.015f, 1f, (ms - 260f) / 190f);
                    dy = Mathf.Lerp(-32f, 0f, GlassArt.EO(Mathf.Clamp01(ms / 300f)));
                }
                card.localScale = Vector3.one * sc;
                card.anchoredPosition = basePos + new Vector2(0f, dy);
                cg.alpha = Mathf.Clamp01(ms / 180f);
            }, () => { if (win) Haptic?.Invoke(1); });
            return card;
        }

        /// <summary>Canlı + altında 120×24 %18 oval temas gölgesi.</summary>
        private TapeCritter PanelCritter(RectTransform card, string kind, float cy, float size, float footY)
        {
            Put(Art("Contact", card, "FX/RescueContactShadow").rectTransform, 540f, footY, 120f, 24f);
            var cr = new TapeCritter(card, kind, true, 31337);
            cr.Root.anchoredPosition = new Vector2(540f, -cy);
            cr.Root.localScale = Vector3.one * (size / 512f);
            _free.Add(cr);
            return cr;
        }

        /// <summary>Kazanma paneli (Revizyon 02 R05): 870×710, tam gövde sevinçli canlı 228 px, "Hepsini kurtardın!".</summary>
        private void ShowWin()
        {
            if (UseSatinPopups && WinGoldBase > 0) { OceanWin(); return; } // 2026-12-28 Okyanus kutlaması (ödüllü ilk kazanma)
            if (UseSatinPopups) { SatinWin(); return; } // 2026-12-25 Saten paket
            var card = ResultPanel(820f, true);
            int last = Mathf.Max(0, _lv.Animals.Count - 1);
            var glow = Art("Glow", card, "FX/aqua");
            glow.color = new Color(1f, 1f, 1f, 0.22f);
            Put(glow.rectTransform, 540f, 818f, 280f, 220f);
            var cr = PanelCritter(card, Kind(last), 813f, 228f, 923f);
            cr.Hold("raised", "laugh");
            var crt = cr.Root;
            float s0 = 228f / 512f;
            // F38 5.2: panel canlısı 110 ms sonra 0,72 → 1,12 → 1,00 (520 ms).
            crt.localScale = Vector3.one * s0 * 0.72f;
            T(0.11f, 0.52f, p => { if (crt) crt.localScale = Vector3.one * s0 * (p < 0.45f ? Mathf.Lerp(0.72f, 1.12f, GlassArt.EO(p / 0.45f)) : Mathf.Lerp(1.12f, 1f, GlassArt.ES((p - 0.45f) / 0.55f))); });
            // F38 5.3: üç yıldız sırayla (sol 76, orta 98, sağ 76 px); 0,20→1,25→,94→1 (140/260/380 ms), 5 parıltı, star-gain.
            var starPos = new[] { new Vector2(318f, 668f), new Vector2(540f, 600f), new Vector2(762f, 668f) };
            float[] starSz = { 76f, 98f, 76f }, starPitch = { 1f, 1.15f, 1.3f };
            for (int q = 0; q < 3; q++)
            {
                var gl0 = Art("StarGlow", card, "FX/aqua");
                var st = Art("Star", card, "FX/star");
                var grt0 = Put(gl0.rectTransform, starPos[q].x, starPos[q].y, starSz[q] * 2.2f, starSz[q] * 2.2f);
                var srt = Put(st.rectTransform, starPos[q].x, starPos[q].y, starSz[q], starSz[q]);
                srt.localScale = Vector3.zero; gl0.color = new Color(1f, 0.9f, 0.6f, 0f);
                float d0 = 0.5f + 0.22f * q; int qq = q; var sp = starPos[q];
                T(d0, 0.38f, p =>
                {
                    if (!srt) return;
                    float ms = p * 380f;
                    float sc = ms < 140f ? Mathf.Lerp(0.2f, 1.25f, GlassArt.EO(ms / 140f)) : ms < 260f ? Mathf.Lerp(1.25f, 0.94f, (ms - 140f) / 120f) : Mathf.Lerp(0.94f, 1f, (ms - 260f) / 120f);
                    srt.localScale = Vector3.one * sc;
                    srt.localRotation = Quaternion.Euler(0f, 0f, 25f * (1f - Mathf.Clamp01(ms / 260f)));
                    gl0.color = new Color(1f, 0.9f, 0.6f, 0.45f * Mathf.Sin(Mathf.Clamp01(ms / 380f) * Mathf.PI * 0.8f + 0.2f));
                });
                After(d0, () =>
                {
                    Sound?.Invoke("star-gain", 12f * Mathf.Log(starPitch[qq], 2f), 0.4f);
                    Burst(sp, "FX/glint", 5, 14f, 70f, 0.45f, GlassArt.Hex(0xFFE6A0), false, false, card);
                });
            }
            // Paket finalleri (ChatGPT P8/P10): L800 ve L1000 özel başlık.
            int lid = _lv.Id;
            string ttl = lid == 1000 ? "1000 Bölüm Tamamlandı!" : lid == 800 ? "800 bölümü tamamladın!" : "Hepsini kurtardın!";
            string subt = lid == 1000 ? "İlk penguenden son mantaya kadar bütün dostlarını kurtardın!" : lid == 800 ? "Bütün bantların sırrını çözdün!" : RescuedLine();
            if (lid == 1000)
            {
                // Büyük Kurtarma (ChatGPT P10 5.3): penguen, fok, balina, ahtapot manta'nın iki yanında; yıldızlar yayılır.
                var kinds = new[] { "penguin", "seal", "whale", "octopus" };
                float[] xs = { 175f, 330f, 750f, 905f };
                var extra = new List<TapeCritter>();
                for (int q = 0; q < 4; q++)
                {
                    var c2 = PanelCritter(card, kinds[q], 860f, 140f, 940f);
                    c2.Root.anchoredPosition += new Vector2(xs[q] - 540f, 0f);
                    c2.Hold("raised", "laugh");
                    var r2 = c2.Root; float s2 = 140f / 512f, d2 = 0.15f + 0.1f * q;
                    r2.localScale = Vector3.zero;
                    T(d2, 0.3f, pp => { if (r2) r2.localScale = Vector3.one * s2 * GlassArt.EP(pp); });
                    extra.Add(c2);
                }
                for (int q = 0; q < 12; q++)
                {
                    var st = Art("Star", card, "FX/star");
                    float ang = q * 30f * Mathf.Deg2Rad, rad = 300f + 40f * (q % 3);
                    var srt = Put(st.rectTransform, 540f, 820f, 36f, 36f);
                    var from = srt.anchoredPosition; var to = from + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                    T(0.5f + 0.03f * q, 0.6f, pp => { if (srt) { srt.anchoredPosition = Vector2.Lerp(from, to, GlassArt.EO(pp)); st.color = new Color(1f, 1f, 1f, 1f - pp * pp); } });
                }
            }
            Put(GlassArt.Label("Title", card, ttl, lid == 1000 || lid == 800 ? 62 : 72, GlassArt.Hex(0x004556)).rectTransform, 540f, 985f, 860f, 96f);
            var sub = GlassArt.Label("Sub", card, subt, 38, GlassArt.Hex(0x004556));
            sub.font = UiTypography.Body;
            Put(sub.rectTransform, 540f, 1052f, 780f, 56f);
            // F38 5.4: kalan hamle sayımı (yalnız sınırlı bölümlerde).
            if (_lv.Limited)
            {
                int left = Mathf.Max(0, TapeRules.MoveCap(_lv, _st) - _st.Used);
                var ml = GlassArt.Label("MovesLeft", card, "Kalan hamle: " + left, 40, GlassArt.Hex(0x0B6E78));
                ml.font = UiTypography.Body;
                var mrt = Put(ml.rectTransform, 540f, 1120f, 780f, 56f);
                ml.alpha = 0f;
                T(1.0f, 0.2f, p => { if (ml) ml.alpha = p; });
                float step = left <= 3 ? 0.2f : left <= 6 ? 0.15f : left <= 10 ? 0.11f : 1.2f / Mathf.Max(1, left);
                float t0 = 1.15f;
                for (int q = 1; q <= left; q++)
                {
                    int qq = q;
                    After(t0 + step * q, () =>
                    {
                        if (!ml) return;
                        Loc.Set(ml, Loc.Auto("Kalan hamle: " + (left - qq)));
                        T(0f, 0.14f, p => { if (mrt) mrt.localScale = Vector3.one * (1f + 0.14f * Mathf.Sin(p * Mathf.PI)); });
                        Sound?.Invoke("crystal-chime", 12f * Mathf.Log(Mathf.Lerp(1f, 1.45f, qq / (float)Mathf.Max(1, left)), 2f), 0.4f);
                        for (int z = 0; z < 2; z++) StarPop(new Vector2(540f + (z == 0 ? -170f : 170f), 1110f), 16f, 0.02f * z, 0.2f, card);
                    });
                }
                After(t0 + step * left + 0.25f, () =>
                {
                    if (!ml) return;
                    Loc.Set(ml, Loc.Auto(left > 0 ? left + " hamle artırdın!" : "Tam zamanında kurtardın!"));
                    T(0f, 0.2f, p => { if (mrt) mrt.localScale = Vector3.one * (1f + 0.16f * Mathf.Sin(p * Mathf.PI)); });
                    Burst(new Vector2(540f, 1120f), "FX/glint", 8, 14f, 120f, 0.5f, GlassArt.Hex(0xFFE6A0), false, false, card);
                    Haptic?.Invoke(0);
                });
            }
            bool more = _index < Levels.Count;
            if (lid == 1000)
            {
                DialogButton(card, "Dialog/Undo", "Kutlayalım!", 1250f, 128f, GlassArt.Hex(0xFFF9ED), () =>
                {
                    Sound?.Invoke("win-jingle", 0f, 1f);
                    T(0f, 0.34f, p => { if (crt) crt.localScale = Vector3.one * s0 * (p < 0.6f ? Mathf.Lerp(1f, 1.12f, GlassArt.EO(p / 0.6f)) : Mathf.Lerp(1.12f, 1f, (p - 0.6f) / 0.4f)); });
                });
                more = true;
            }
            else if (more) DialogButton(card, "Dialog/Undo", "Sonraki bölüm", 1250f, 128f, GlassArt.Hex(0xFFF9ED), () => Go(_index + 1));
            DialogButton(card, "Dialog/Levels", "Bölümlere dön", more ? 1395f : 1250f, 112f, GlassArt.Hex(0x004556), () => Leave());
        }

        /// <summary>Kaybetme paneli (ek paket 2.1): endişeli ama umutlu canlı (kalkık kaş + endişeli ağız), üç kabartmalı düğme.</summary>
        private void ShowLost()
        {
            if (UseSatinPopups) { SatinLost(); return; }
            var card = ResultPanel(780f);
            int who = 0;
            for (int a = 0; a < _st.Rescued.Length; a++) if (!_st.Rescued[a]) { who = a; break; }
            var cr = PanelCritter(card, Kind(who), 797f, 200f, 893f);
            cr.Hold("raised", "worry");
            cr.ArmBiasL = 16f; cr.ArmBiasR = -20f; cr.Breath = 2.4f;
            cr.Gaze(new Vector2(0f, 0.35f));
            cr.SetBlush(0.45f);
            cr.Root.localRotation = Quaternion.Euler(0f, 0f, -4f);
            // P08: hamle varken elle soyulacak bant kalmadıysa (kalanlar kıvrık/buzlu/yapışık) ayrı başlık.
            bool stuck = !(_lv.Limited && _st.Used >= TapeRules.MoveCap(_lv, _st));
            var title = GlassArt.Label("Title", card, stuck ? "Bantlar kilitlendi!" : "Hamlen bitti!", 72, GlassArt.Hex(0x004556));
            Put(title.rectTransform, 540f, 950f, 780f, 96f);
            bool canUndo = false; // A3.1: geri alma yok; kalp harcandıktan sonra geri alıp sürdürmek de olmamalı
            var sub = GlassArt.Label("Sub", card, stuck && canUndo ? "Geri alıp farklı bir yol deneyebilirsin." : canUndo ? "Geri alarak dostlarını kurtarabilirsin." : "Bir kez daha dene.", 36, GlassArt.Hex(0x004556));
            sub.font = UiTypography.Body;
            Put(sub.rectTransform, 540f, 1030f, 780f, 56f);
            if (canUndo)
            {
                DialogButton(card, "Dialog/Undo", "Geri al", 1148f, 128f, GlassArt.Hex(0xFFF9ED), DoUndo);
                DialogButton(card, "Dialog/Retry", "Tekrar dene", 1290f, 112f, GlassArt.Hex(0x004556), () => Go(_index));
                DialogButton(card, "Dialog/Levels", "Bölümlere dön", 1424f, 112f, GlassArt.Hex(0x004556), () => Leave());
            }
            else
            {
                DialogButton(card, "Dialog/Retry", "Tekrar dene", 1195f, 112f, GlassArt.Hex(0x004556), () => Go(_index));
                DialogButton(card, "Dialog/Levels", "Bölümlere dön", 1329f, 112f, GlassArt.Hex(0x004556), () => Leave());
            }
        }

        private void DialogButton(RectTransform parent, string art, string label, float cy, float h, Color text, Action click)
        {
            var root = Put(UiFactory.Rect(label, parent), 540f, cy, 680f, h);
            Put(GlassArt.Shadow("Sh", root, GlassArt.A(GlassArt.Hex(0x0A1824), 0.15f), 10f).rectTransform, 340f, h / 2f + 6f, 660f, h - 12f);
            var vis = UiFactory.Stretch(UiFactory.Rect("Vis", root));
            UiFactory.Stretch(Art("Face", vis, art, true).rectTransform);
            var l = GlassArt.Label("L", vis, label, 44, text);
            UiFactory.Stretch(l.rectTransform, 0f, 0f, 3f, -3f);
            var hit = UiFactory.Image("Hit", root, null, new Color(0, 0, 0, 0));
            UiFactory.Stretch(hit.rectTransform);
            hit.raycastTarget = true;
            var press = hit.gameObject.AddComponent<GlassPress>();
            press.Target = vis;
            press.Click = () => { Sound?.Invoke("ui-button", 0f, 1f); Haptic?.Invoke(0); click(); };
        }

        private void ShowPause()
        {
            if (_cutMode) ExitCut(); if (_heatMode) ExitHeat(); DisarmExtra();
            if (UseSatinPopups) { SatinPause(); return; }
            var card = OpenSheet("Duraklatıldı", "Bölüm " + _lv.Id, 720f); // son düğme kart kenarına değmesin
            SheetButton(card, "Devam et", 300f, true, CloseSheet);
            SheetButton(card, "Yeniden başla", 440f, false, () => Go(_index));
            SheetButton(card, "Bölümlere dön", 580f, false, () => Leave());
        }

        /// <summary>Saten pencereleri (kullanıcı 2026-12-25); false: eski fildişi kartlar.</summary>
        public static bool UseSatinPopups = true;

        private void CloseSheet()
        {
            _satin = null;
            if (_sheet == null) return;
            for (int i = _sheet.childCount - 1; i >= 0; i--) Kill(_sheet.GetChild(i).gameObject);
        }

        private RectTransform OpenSheet(string title, string sub, float height)
        {
            CloseSheet();
            var dim = UiFactory.Image("Dim", _sheet, null, GlassArt.A(GlassArt.Hex(0x021E27), 0f));
            UiFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            T(0f, 0.25f, p => { if (dim) dim.color = GlassArt.A(GlassArt.Hex(0x021E27), 0.6f * p); });
            var holder = UiFactory.Rect("Holder", _sheet);
            holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.5f);
            holder.sizeDelta = new Vector2(DW, DH);
            holder.localScale = _col.localScale;
            var card = UiFactory.Rect("Card", holder);
            Put(card, 540f, 1170f, 870f, height);
            UiFactory.Stretch(GlassArt.Shadow("Shadow", card, GlassArt.A(GlassArt.Hex(0x011820), 0.45f), 70f).rectTransform, -30f, -30f, -20f, -50f);
            UiFactory.Stretch(GlassArt.Box("Face", card, Ivory, 60f).rectTransform);
            UiFactory.Stretch(GlassArt.Box("Edge", card, GlassArt.Hex(0xE8D3AE), 60f, 5f).rectTransform);
            Put(Art("Socket", card, "HUD/socket").rectTransform, 430f, -10f, 190f, 190f);
            Put(Art("Portrait", card, "Animal/" + Kind(0) + "_portrait").rectTransform, 430f, -10f, 170f, 170f);
            var t = GlassArt.Label("Title", card, title, 72, Ink);
            Put(t.rectTransform, 430f, 140f, 780f, 100f);
            if (!string.IsNullOrEmpty(sub))
            {
                var s = GlassArt.Label("Sub", card, sub, 38, GlassArt.Hex(0x3B6570));
                s.font = UiTypography.Body;
                Put(s.rectTransform, 430f, 215f, 780f, 60f);
            }
            card.localScale = Vector3.one * 0.9f;
            T(0f, 0.3f, p => { if (card) card.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, GlassArt.EP(p)); });
            return card;
        }

        private void SheetButton(RectTransform card, string label, float cy, bool primary, Action click)
        {
            var root = UiFactory.Rect("Btn", card);
            Put(root, 430f, cy, 640f, 120f);
            var vis = UiFactory.Stretch(UiFactory.Rect("Vis", root));
            UiFactory.Stretch(GlassArt.Box("Face", vis, primary ? Petrol : GlassArt.Hex(0xF6E8CC), 50f).rectTransform);
            if (!primary) UiFactory.Stretch(GlassArt.Box("Edge", vis, GlassArt.Hex(0xD8BE8F), 50f, 3f).rectTransform);
            var l = GlassArt.Label("L", vis, label, 44, primary ? Ivory : Ink);
            UiFactory.Stretch(l.rectTransform);
            var hit = UiFactory.Image("Hit", root, null, new Color(0, 0, 0, 0));
            UiFactory.Stretch(hit.rectTransform);
            hit.raycastTarget = true;
            var press = hit.gameObject.AddComponent<GlassPress>();
            press.Target = vis;
            press.Click = () => { Sound?.Invoke("ui-button", 0f, 1f); Haptic?.Invoke(0); click(); };
        }

        // ---- Saat ---------------------------------------------------------------------------------------------------------------------
        private sealed class Tw
        {
            public float Start, Dur;
            public Action<float> F;
            public Action Done;
        }

        private readonly List<Tw> _tw = new List<Tw>(), _twAdd = new List<Tw>();
        private float _now;

        private void T(float delay, float dur, Action<float> f, Action done = null) =>
            _twAdd.Add(new Tw { Start = _now + delay, Dur = Mathf.Max(0.0001f, dur), F = f, Done = done });

        private void After(float delay, Action a) => T(delay, 0f, null, a);

        private void KillTweens() { _tw.Clear(); _twAdd.Clear(); }

        public void Tick(float dt)
        {
            Fit();
            _now += dt;
            if (_satin) _satin.Tick(dt);
            OceanWinTick(dt);
            FreezeTick(dt);
            LogTick(dt);
            DragFollow(dt);
            if (_cutMode) CutTick();
            if (_heatMode) HeatTick();
            SpecialTick();
            if (_caustics)
            {
                // A31 P2: alfa 0,10–0,18, 18 sn salınım, 12 px yatay kayma; panel içi yansıma 24 sn, alfa ~0,075.
                float ph = _now * Mathf.PI * 2f / 18f;
                _caustics.color = new Color(1f, 1f, 1f, 0.14f + 0.04f * Mathf.Sin(ph));
                _caustics.rectTransform.anchoredPosition = new Vector2(12f * Mathf.Sin(ph * 0.5f), 0f);
                if (_hudCaustics) _hudCaustics.rectTransform.anchoredPosition = new Vector2(540f + 30f * Mathf.Sin(_now * Mathf.PI * 2f / 24f), -1170f * 1.35f + 600f);
            }
            if (_zipView.Length > 0) ZipIdle();
            if (_lockView.Length > 0) KeyIdle();
            if (_spoolView.Length > 0) { SpoolIntroPulse(); SpoolIdle(); SpoolHandTick(); }
            // V3.2 E3: son hamlede sayı 1,8 sn'de bir 1 → 1,08 → 1 nabız atar.
            if (_movesText && _lv != null && _lv.Limited && TapeRules.MoveCap(_lv, _st) - _st.Used == 1)
            {
                float ph = _now % 1.8f;
                _movesText.rectTransform.localScale = Vector3.one * (ph < 0.4f ? 1f + 0.08f * Mathf.Sin(ph / 0.4f * Mathf.PI) : 1f);
            }
            if (_twAdd.Count > 0) { _tw.AddRange(_twAdd); _twAdd.Clear(); }
            for (int k = 0; k < _tw.Count; k++)
            {
                var t = _tw[k];
                if (_now < t.Start) continue;
                float p = Mathf.Clamp01((_now - t.Start) / t.Dur);
                bool dead = false;
                try { t.F?.Invoke(p); }
                catch (MissingReferenceException) { dead = true; }
                catch (NullReferenceException) { dead = true; }
                if (p >= 1f || dead)
                {
                    _tw.RemoveAt(k--);
                    if (!dead)
                    {
                        try { t.Done?.Invoke(); }
                        catch (MissingReferenceException) { }
                        catch (NullReferenceException) { }
                    }
                }
                if (_tw.Count == 0 && _twAdd.Count == 0) break;
            }
            TickCritters(dt);
            IdleTutorial(dt);
        }

        private void TickCritters(float dt)
        {
            if (_peek != null)
            {
                int left = _lv.Limited ? TapeRules.MoveCap(_lv, _st) - _st.Used : -1;
                bool low = left >= 1 && left <= 2 && !_busy;
                foreach (var cr in _peek)
                {
                    if (cr == null || !cr.Root) continue;
                    cr.LowMoves(low);
                    cr.Tick(dt);
                }
            }
            for (int i = _free.Count - 1; i >= 0; i--)
            {
                if (_free[i] == null || !_free[i].Root) { _free.RemoveAt(i); continue; }
                _free[i].Tick(dt);
            }
        }

        private void Update() => Tick(Time.unscaledDeltaTime);

        public void FastForward()
        {
            for (int i = 0; i < 6000 && (_tw.Count > 0 || _twAdd.Count > 0); i++) Tick(1f / 30f);
        }

        /// <summary>Yakalama: saati belirli süre ilerletir (ara kareler için).</summary>
        public void Advance(float sec)
        {
            for (float t = 0f; t < sec - 1e-4f; t += 1f / 60f) Tick(1f / 60f);
        }

        // ---- Test / yakalama ---------------------------------------------------------------------------------------------------------
        public bool TapForTest(string id)
        {
            if (id.StartsWith("ZIP:")) return DoUnzip(_lv.Zippers.FindIndex(z => z.Id == id.Substring(4)));
            if (id.StartsWith("SPOOL:")) return DoWind(_lv.Spools.FindIndex(z => z.Id == id.Substring(6)));
            int t = TapeRules.IndexOf(_lv, id);
            if (id.EndsWith("<") && t >= 0 && _lv.Tapes[t].Bidir) FlipBidir(t);
            return TapTape(t);
        }
        /// <summary>Yakalama: bandın kuyruk hücresinden sürüklemeye başlar.</summary>
        public void DragBeginForTest(string id)
        {
            int t = TapeRules.IndexOf(_lv, id);
            var c = CellC(_lv.Tapes[t].Start);
            float cy = BY + _lv.Rows * P / 2f;
            BeginDrag(t, new Vector2(c.x - 540f, cy - c.y));
        }
        /// <summary>Yakalama: rulo bandın boyunun bu oranına gelecek kadar sürükler.</summary>
        public void DragToForTest(float frac) { if (_drag != null) DragTo(_drag.Down + _drag.Dir * (frac * _drag.L / _drag.Gain)); }
        public void DragEndForTest() => EndDrag();

        // ---- Tanıtım videosu (2026-12-25): sahne parmağı; öğretici el kapalı ----------------------------------------------------
        private RectTransform _tFinger;
        private Image _tfHand, _tfShadow, _tfRing;
        /// <summary>Tanıtım kaydı: öğretici el ve ipucu parlaması gösterilmez.</summary>
        public void TrailerModeForTest() { _tutorialDone = true; HideHand(); }
        /// <summary>Bandın tutma noktası (Fx katmanı, y aşağı).</summary>
        public Vector2 GrabForTest(string id)
        {
            int t = TapeRules.IndexOf(_lv, id.TrimEnd('<'));
            return t < 0 ? new Vector2(540f, BY + _lv.Rows * P / 2f) : CellC(_lv.Tapes[t].Start);
        }
        /// <summary>Sürüklenen bant için parmağın konumu (boyun <paramref name="frac"/> oranı); sürükleme yoksa null.</summary>
        public Vector2? DragFingerForTest(float frac)
        {
            if (_drag == null) return null;
            var p = _drag.Down + _drag.Dir * (frac * _drag.L / _drag.Gain);
            return new Vector2(p.x + 540f, BY + _lv.Rows * P / 2f - p.y);
        }
        /// <summary>Tanıtım parmağı: konum (Fx, y aşağı), basma 0–1, görünürlük 0–1, dokunma halkası 0–1.</summary>
        public void TrailerFingerForTest(Vector2 pos, float press, float alpha, float ring)
        {
            if (!_tFinger)
            {
                var sp = TapeArt.S("Tutorial/TutorialHand_Drag");
                _tFinger = UiFactory.Rect("TrailerFinger", _fx);
                _tFinger.anchorMin = _tFinger.anchorMax = new Vector2(0f, 1f);
                _tFinger.sizeDelta = Vector2.zero;
                _tfRing = Art("Ring", _tFinger, "Tutorial/TutorialTouchRing");
                _tfRing.raycastTarget = false;
                _tfRing.rectTransform.anchorMin = _tfRing.rectTransform.anchorMax = new Vector2(0f, 1f);
                _tfRing.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                _tfShadow = UiFactory.Image("HandShadow", _tFinger, sp, new Color(0f, 0.1f, 0.15f, 0f));
                _tfHand = UiFactory.Image("Hand", _tFinger, sp, Color.white);
                foreach (var im in new[] { _tfShadow, _tfHand })
                {
                    im.raycastTarget = false;
                    var r = im.rectTransform;
                    r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
                    r.pivot = new Vector2(0.305f, 0.922f);
                    r.sizeDelta = new Vector2(150f, 188f);
                }
            }
            _tFinger.SetAsLastSibling();
            float k = Mathf.Lerp(1.06f, 0.92f, press);
            var lift = new Vector2(0f, -14f * (1f - press));
            _tfHand.rectTransform.anchoredPosition = new Vector2(pos.x + lift.x, -(pos.y + lift.y));
            _tfHand.rectTransform.localScale = Vector3.one * k;
            _tfHand.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
            _tfShadow.rectTransform.anchoredPosition = new Vector2(pos.x + 6f, -(pos.y + 12f));
            _tfShadow.rectTransform.localScale = Vector3.one * k;
            _tfShadow.color = new Color(0f, 0.1f, 0.15f, 0.25f * Mathf.Clamp01(alpha) * (0.6f + 0.4f * press));
            _tfRing.rectTransform.anchoredPosition = new Vector2(pos.x, -pos.y);
            _tfRing.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(60f, 130f, ring);
            _tfRing.color = new Color(1f, 1f, 1f, ring > 0f ? 0.85f * (1f - ring) * Mathf.Clamp01(alpha) : 0f);
        }
        public void LoadForTest(int index) => Load(index);
        public void UndoForTest() => DoUndo();
        public void HintForTest() => DoHint();
        public void PauseForTest() => ShowPause();

        private static void Kill(GameObject go)
        {
            if (!go) return;
            go.SetActive(false);
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
    }
}
