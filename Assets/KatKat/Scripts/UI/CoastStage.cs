using System;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-21 Home Tide 3.2 "Kıyı Hazineleri" oyun ekranı (Test listesi; ChatGPT maketleri docs/varliklar/tasarim_v1/home_tide/v32,
    /// üretim paketi v32u → Resources/Coast). Tasarım tuvali 1080×2340 (maket ölçüleri birebir; kısa ekranda tüm sütun küçülür).
    /// Üstte bölüm adı, görev paneli (duraklat, hedefler, hamle), yıldız çubuğu ve anne samur; ortada şekilli tahta; altta kabarcıkta
    /// yavru ve dört yardımcı. Kurallar <see cref="CoastRules"/>; ana oyun ve oyuncu kaydı etkilenmez.
    /// </summary>
    public sealed partial class CoastStage : MonoBehaviour
    {
        private const float DW = 1080f, DH = 2340f;
        private const float TitleY = 78f, PanelY = 240f, StarY = 384f, MotherY = 598f, PupY = 1924f, TrayY = 2168f;

        public Action<string, float, float> Sound;
        public Action<int> Haptic;
        /// <summary>Kazanınca (bölüm sırası 1…, yıldız).</summary>
        public Action<int, int> Won;
        public Action Exit;

        private RectTransform _root, _bgCol, _col, _boardRt, _floor, _blocks, _locks, _gems, _fx, _fly, _sheet, _hud;
        private CoastLevel _lv;
        private int _index;
        private CoastState _st;
        private float P, BX, BY;

        public static List<CoastLevel> Levels
        {
            get
            {
                if (_levels != null) return _levels;
                var ta = Resources.Load<TextAsset>("Coast/Levels");
                _levels = ta != null ? CoastLevels.Parse(ta.text) : new List<CoastLevel>();
                return _levels;
            }
        }

        private static List<CoastLevel> _levels;

        public static string Title(int index) => index >= 1 && index <= Levels.Count ? Levels[index - 1].Name : "";

        public CoastState StateForTest => _st;
        public CoastLevel LevelForTest => _lv;

        public static CoastStage Create(RectTransform hudRoot, int index)
        {
            var rt = UiFactory.Stretch(UiFactory.Rect("CoastStage", hudRoot));
            rt.SetAsLastSibling();
            var st = rt.gameObject.AddComponent<CoastStage>();
            st._root = rt;
            st._index = Mathf.Clamp(index, 1, Levels.Count);
            st._lv = Levels[st._index - 1];
            st.BuildShell();
            st.Load();
            return st;
        }

        // ---- Sanat ----------------------------------------------------------------------------------------------------------------
        /// <summary>9 dilimli parçalar (Manifest.json borderLTRB → Unity L,B,R,T).</summary>
        private static readonly Dictionary<string, Vector4> Borders = new Dictionary<string, Vector4>
        {
            ["HUD/Title"] = new Vector4(43, 51, 43, 43), ["HUD/Goals"] = new Vector4(66, 74, 66, 66), ["HUD/Moves"] = new Vector4(49, 57, 49, 49),
            ["HUD/Tray"] = new Vector4(73, 81, 73, 73), ["HUD/Badge"] = new Vector4(30, 30, 30, 30), ["HUD/Track"] = new Vector4(21, 21, 21, 21),
            ["HUD/Fill"] = new Vector4(15, 15, 15, 15), ["Board/Pass_Shadow"] = new Vector4(60, 60, 60, 60), ["Board/Pass_Lip"] = new Vector4(60, 60, 60, 60),
            ["Board/Pass_Rim"] = new Vector4(60, 60, 60, 60), ["Board/Pass_Bed"] = new Vector4(60, 60, 60, 60),
        };

        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        private static Sprite S(string path)
        {
            if (Cache.TryGetValue(path, out var s) && s) return s;
            var t = Resources.Load<Texture2D>("Coast/Art/" + path);
            if (t == null) { Debug.LogWarning("[Coast] görsel yok: " + path); return Cache[path] = null; }
            t.wrapMode = TextureWrapMode.Clamp;
            Borders.TryGetValue(path, out var b);
            s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, b);
            return Cache[path] = s;
        }

        private static bool Sliced(string path) => Borders.ContainsKey(path);

        private static string StoneArt(int color) => "Stones/" + CoastRules.Colors[Mathf.Clamp(color, 0, 4)];

        private static string SpecArt(int spec) => spec switch
        {
            CoastRules.WaveH => "Powers/Dalga_H", CoastRules.WaveV => "Powers/Dalga_V", CoastRules.Pearl => "Powers/Inci",
            CoastRules.Whirl => "Powers/Girdap", _ => "Powers/Gelgit",
        };

        private static string BlockArt(char k, int hp) => k switch
        {
            'W' => "Obstacles/Wood_1", 'S' => hp >= 2 ? "Obstacles/Steel_2" : "Obstacles/Steel_1", 'N' => "Obstacles/Net_1",
            'D' => hp >= 2 ? "Obstacles/Sand_2" : "Obstacles/Sand_1", 'O' => hp >= 2 ? "Obstacles/Oyster_2" : "Obstacles/Oyster_1",
            'K' => hp >= 2 ? "Obstacles/Chest_2" : "Obstacles/Chest_1", 'I' => "Obstacles/Ice_1", _ => "Obstacles/Wood_1",
        };

        private static string GoalArt(string kind) => kind switch
        {
            "wood" => "Obstacles/Wood_1", "steel" => "Obstacles/Steel_2", "net" => "Obstacles/Net_1", "ice" => "Obstacles/Ice_1",
            "moss" => "Obstacles/Moss_1", "sand" => "Obstacles/Sand_2", "pearl" => "Obstacles/Pearl", "pup" => "HUD/Pup",
            "oyster" => "Obstacles/Oyster_2", "chest" => "Obstacles/Chest_2",
            "starfish" => "Stones/C", "blue" => "Stones/B", "scallop" => "Stones/Y", "spiral" => "Stones/P", "fish" => "Stones/G",
            _ => "Obstacles/Pearl",
        };

        /// <summary>Kırılış parçalarının rengi (taş harfi).</summary>
        private static Color Tint(int color) => color switch
        {
            0 => GlassArt.Hex(0xFF6B4A), 1 => GlassArt.Hex(0x3FA9FF), 2 => GlassArt.Hex(0xFFC93C), 3 => GlassArt.Hex(0x37D67A), 4 => GlassArt.Hex(0xB35CFF),
            _ => Color.white,
        };

        // ---- Yerleşim ---------------------------------------------------------------------------------------------------------------
        private static RectTransform Put(RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(cx, -cy);
            return rt;
        }

        private static RectTransform At(string name, Transform parent, float cx, float cy, float w, float h) => Put(UiFactory.Rect(name, parent), cx, cy, w, h);

        private static Image Pic(string name, Transform parent, string art, float cx, float cy, float w, float h, Color? c = null)
        {
            var img = UiFactory.Image(name, parent, S(art), c ?? Color.white);
            img.raycastTarget = false;
            if (Sliced(art)) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f; img.preserveAspect = false; }
            else img.preserveAspect = true;
            Put(img.rectTransform, cx, cy, w, h);
            return img;
        }

        private static Image PicIn(string name, Transform parent, string art, float x, float y, float w, float h)
        {
            var img = UiFactory.Image(name, parent, S(art), Color.white);
            img.raycastTarget = false;
            if (Sliced(art)) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f; }
            else img.preserveAspect = true;
            Mid(img.rectTransform, x, y, w, h);
            return img;
        }

        private static RectTransform Mid(RectTransform rt, float x, float y, float w, float h)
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

        private int Cx(int i) => i % _st.W;
        private int Cy(int i) => i / _st.W;
        private float CellX(int i) => BX + (Cx(i) + 0.5f) * P;
        private float CellY(int i) => BY + (Cy(i) + 0.5f) * P;
        private Vector2 Pos(int i) => new Vector2(CellX(i), -CellY(i));
        private static Vector2 D2(float x, float y) => new Vector2(x, -y);

        // ---- Kabuk --------------------------------------------------------------------------------------------------------------------
        private float _lastW = -1f, _lastH = -1f;

        private void BuildShell()
        {
            var bg = UiFactory.Image("Bg", _root, null, GlassArt.Hex(0x0E5C6E));
            UiFactory.Stretch(bg.rectTransform);
            bg.raycastTarget = true; // alttaki HUD'a dokunuş geçmesin
            _bgCol = UiFactory.Rect("BgColumn", _root);
            _bgCol.anchorMin = _bgCol.anchorMax = new Vector2(0.5f, 0.5f);
            _bgCol.pivot = new Vector2(0.5f, 0.5f);
            _bgCol.sizeDelta = new Vector2(DW, DH);
            var safe = UiFactory.Stretch(UiFactory.Rect("Safe", _root));
            safe.gameObject.AddComponent<SafeAreaFitter>();
            _col = UiFactory.Rect("Column", safe);
            _col.anchorMin = _col.anchorMax = new Vector2(0.5f, 0.5f);
            _col.pivot = new Vector2(0.5f, 0.5f);
            _col.sizeDelta = new Vector2(DW, DH);
            _sheet = UiFactory.Stretch(UiFactory.Rect("Sheet", _root));
        }

        /// <summary>Tuval sığdırma: sütun ekrana sığacak kadar küçülür, arka plan ekranı kaplar.</summary>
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
        }

        private void BuildScene()
        {
            for (int i = _col.childCount - 1; i >= 0; i--) Kill(_col.GetChild(i).gameObject);
            for (int i = _bgCol.childCount - 1; i >= 0; i--) Kill(_bgCol.GetChild(i).gameObject);
            string bgKey = "L" + _lv.Number.ToString("00");
            if (S("Backgrounds/" + bgKey + "_Top") == null) bgKey = "L01";
            var bgl = Layer("Bg", _bgCol);
            var top = Pic("Top", bgl, "Backgrounds/" + bgKey + "_Top", 540f, 585f, DW, 1170f);
            top.preserveAspect = false;
            var bot = Pic("Bottom", bgl, "Backgrounds/" + bgKey + "_Bottom", 540f, 1755f, DW, 1170f);
            bot.preserveAspect = false;
            // Uzun ekranda üst/alt taşma: kenar renkleriyle uzatılmış şeritler.
            var upper = UiFactory.Image("Above", bgl, S("Backgrounds/" + bgKey + "_Top"), Color.white);
            upper.raycastTarget = false;
            Put(upper.rectTransform, 540f, -400f, DW, 800f);
            upper.rectTransform.localScale = new Vector3(1f, -1f, 1f);
            var lower = UiFactory.Image("Below", bgl, S("Backgrounds/" + bgKey + "_Bottom"), Color.white);
            lower.raycastTarget = false;
            Put(lower.rectTransform, 540f, DH + 400f, DW, 800f);
            lower.rectTransform.localScale = new Vector3(1f, -1f, 1f);

            P = _lv.Pitch;
            BX = _lv.BoardX;
            BY = _lv.BoardY;
            BuildMother();
            BuildBoard();
            BuildPup();
            BuildTray();
            BuildHud();
            _fx = Layer("Fx", _col);
            _fly = Layer("Fly", _col);
        }

        // ---- Anne samur --------------------------------------------------------------------------------------------------------------
        private Image _mother;

        private void BuildMother()
        {
            var l = Layer("Mother", _col);
            _mother = Pic("Mother", l, "HUD/Mother", 540f, MotherY, 270f, 268f);
        }

        // ---- Tahta -------------------------------------------------------------------------------------------------------------------
        private readonly Dictionary<int, Image> _blockViews = new Dictionary<int, Image>();
        private readonly Dictionary<int, Image> _floorViews = new Dictionary<int, Image>();
        private readonly Dictionary<int, Image> _inlets = new Dictionary<int, Image>();
        private RectTransform _hit;

        private void BuildBoard()
        {
            _boardRt = Layer("Board", _col);
            var frame = Layer("Frame", _boardRt);
            string[] passes = { "Board/Pass_Shadow", "Board/Pass_Lip", "Board/Pass_Rim", "Board/Pass_Bed" };
            foreach (var pass in passes)
                for (int i = 0; i < _st.N; i++)
                {
                    if (!_st.Act[i]) continue;
                    float dy = pass == "Board/Pass_Shadow" ? 14f : 0f;
                    Pic(pass.Substring(6) + i, frame, pass, CellX(i), CellY(i) + dy, P + 30f, P + 30f);
                }
            for (int i = 0; i < _st.N; i++)
            {
                if (!_st.Act[i]) continue;
                var well = Pic("Well" + i, frame, (Cx(i) + Cy(i)) % 2 == 0 ? "Board/well" : "Board/well2", CellX(i), CellY(i), P, P);
                well.preserveAspect = false;
            }
            foreach (int e in _lv.Spawns)
                _inlets[e] = Pic("Inlet" + e, frame, "Board/Inlet", CellX(e), CellY(e) - P * 0.5f - 15f, 60f * P / 100f, 34f * P / 100f);
            _floor = Layer("Floor", _boardRt);
            _blocks = Layer("Blocks", _boardRt);
            // Taş katmanı tahtanın kutusuyla kırpılır: girişten doğan taşlar üstten süzülür.
            int minX = _st.W, maxX = 0, minY = _st.H, maxY = 0;
            for (int i = 0; i < _st.N; i++)
                if (_st.Act[i]) { minX = Mathf.Min(minX, Cx(i)); maxX = Mathf.Max(maxX, Cx(i)); minY = Mathf.Min(minY, Cy(i)); maxY = Mathf.Max(maxY, Cy(i)); }
            var clip = UiFactory.Rect("Clip", _boardRt);
            clip.anchorMin = clip.anchorMax = new Vector2(0f, 1f);
            clip.pivot = new Vector2(0f, 1f);
            clip.anchoredPosition = new Vector2(BX + minX * P - 20f, -(BY + minY * P));
            clip.sizeDelta = new Vector2((maxX - minX + 1) * P + 40f, (maxY - minY + 1) * P + 30f);
            clip.gameObject.AddComponent<RectMask2D>();
            _gems = UiFactory.Rect("Gems", clip);
            _gems.anchorMin = _gems.anchorMax = new Vector2(0f, 1f);
            _gems.pivot = new Vector2(0f, 1f);
            _gems.sizeDelta = new Vector2(DW, DH);
            _gems.anchoredPosition = -clip.anchoredPosition;
            _locks = Layer("Locks", _boardRt);
            _hint = Layer("Hint", _boardRt);
            // Dokunma yüzeyi: tahtanın tamamı.
            _hit = At("Hit", _boardRt, BX + _st.W * P / 2f, BY + _st.H * P / 2f, _st.W * P + 40f, _st.H * P + 40f);
            var hi = _hit.gameObject.AddComponent<Image>();
            hi.color = new Color(0, 0, 0, 0);
            var ptr = _hit.gameObject.AddComponent<GlassPointer>();
            ptr.Down = PointerDown;
            ptr.Drag = PointerDrag;
            ptr.Up = PointerUp;
        }

        // ---- Yavru kabarcığı ------------------------------------------------------------------------------------------------------------
        private RectTransform _pupRt;
        private Image _pup;

        private void BuildPup()
        {
            var l = Layer("Pup", _col);
            _pup = Pic("Pup", l, "HUD/Pup", 540f, PupY, 250f, 250f);
            _pupRt = _pup.rectTransform;
        }

        // ---- Yardımcılar ---------------------------------------------------------------------------------------------------------------
        private static readonly string[] HelperArt = { "Helpers/Hammer", "Helpers/Swap", "Helpers/Dalga", "Helpers/Girdap" };
        private static readonly int[] HelperStart = { 3, 2, 2, 1 };
        private readonly int[] _helperLeft = new int[4];
        private readonly RectTransform[] _helperRt = new RectTransform[4];
        private readonly Text[] _helperText = new Text[4];
        private readonly Image[] _helperGlow = new Image[4];
        private int _helperArmed = -1;

        private void BuildTray()
        {
            var l = Layer("Tray", _col);
            Pic("Tray", l, "HUD/Tray", 540f, TrayY, 980f, 221f);
            for (int k = 0; k < 4; k++)
            {
                float x = 540f + (k - 1.5f) * 228f;
                _helperGlow[k] = Pic("Glow" + k, l, "FX/Light", x, TrayY - 4f, 230f, 230f, GlassArt.A(Color.white, 0f));
                var root = At("Helper" + k, l, x, TrayY - 4f, 170f, 170f);
                var hit = root.gameObject.AddComponent<Image>();
                hit.color = new Color(0, 0, 0, 0);
                var vis = Mid(UiFactory.Rect("Visual", root), 0f, 0f, 158f, 158f);
                PicIn("Socket", vis, "HUD/Socket", 0f, 0f, 158f, 158f);
                PicIn("Icon", vis, HelperArt[k], 0f, 4f, 118f, 118f);
                var badge = PicIn("Badge", vis, "HUD/Badge", 52f, -56f, 76f, 46f);
                _helperText[k] = GlassArt.Label("N", badge.transform, "0", 34, Color.white);
                UiFactory.Stretch(_helperText[k].rectTransform, 0f, 0f, -2f, 2f);
                int kk = k;
                var press = root.gameObject.AddComponent<GlassPress>();
                press.Target = vis;
                press.Click = () => ArmHelper(kk);
                _helperRt[k] = root;
            }
        }

        // ---- Görev paneli ----------------------------------------------------------------------------------------------------------------
        private Text _movesText, _titleText;
        private RectTransform _fillMask;
        private readonly Image[] _stars = new Image[3];
        private readonly List<(string kind, RectTransform slot, Text count, Image check, Image icon)> _goalSlots = new List<(string, RectTransform, Text, Image, Image)>();
        private readonly Dictionary<string, int> _shown = new Dictionary<string, int>();

        private void BuildHud()
        {
            _hud = Layer("Hud", _col);
            var title = Pic("Title", _hud, "HUD/Title", 540f, TitleY, 594f, 92f);
            _titleText = GlassArt.Label("T", title.transform, Loc.F("coast.title", _lv.Number, _lv.Name), 40, Color.white);
            UiFactory.Stretch(_titleText.rectTransform, 30f, 30f, -4f, 4f);
            _titleText.enableAutoSizing = true; _titleText.fontSizeMin = 28; _titleText.fontSizeMax = 40;
            Pic("Panel", _hud, "HUD/Goals", 540f, PanelY, 1026f, 239f);
            var label = GlassArt.Label("Goals", _hud, Loc.T("coast.goals", "Hedefler"), 30, GlassArt.Hex(0x1B5A66));
            Put(label.rectTransform, 540f, PanelY - 82f, 300f, 40f);

            var pause = At("Pause", _hud, 112f, PanelY, 130f, 138f);
            var ph = pause.gameObject.AddComponent<Image>();
            ph.color = new Color(0, 0, 0, 0);
            var pv = Mid(UiFactory.Rect("Visual", pause), 0f, 0f, 112f, 119f);
            PicIn("Face", pv, "HUD/Pause", 0f, 0f, 112f, 119f);
            var press = pause.gameObject.AddComponent<GlassPress>();
            press.Target = pv;
            press.Click = () => { Sound?.Invoke("ui-button", 0f, 1f); Haptic?.Invoke(0); OpenPause(); };

            Pic("Moves", _hud, "HUD/Moves", 934f, PanelY, 200f, 177f);
            _movesText = GlassArt.Label("Num", _hud, "0", 76, Color.white);
            Put(_movesText.rectTransform, 934f, PanelY - 18f, 180f, 86f);
            var ml = GlassArt.Label("Label", _hud, Loc.T("sb.hud.moves.label", "Hamle"), 30, Color.white);
            ml.fontStyle = FontStyles.Normal;
            Put(ml.rectTransform, 934f, PanelY + 46f, 180f, 36f);

            _goalSlots.Clear();
            int n = _lv.Goals.Length;
            float left = 250f, right = 790f;
            for (int k = 0; k < n; k++)
            {
                var g = _lv.Goals[k];
                float x = n == 1 ? (left + right) / 2f : Mathf.Lerp(left, right, k / (float)(n - 1));
                var slot = At("Goal" + k, _hud, x, PanelY + 10f, 130f, 150f);
                var icon = PicIn("Icon", slot, GoalArt(g.Kind), 0f, 14f, g.Kind == "pup" ? 116f : 96f, g.Kind == "pup" ? 116f : 96f);
                var badge = PicIn("Count", slot, "HUD/Badge", 0f, -50f, 92f, 50f);
                var count = GlassArt.Label("N", badge.transform, g.Count.ToString(), 36, Color.white);
                UiFactory.Stretch(count.rectTransform, 0f, 0f, -2f, 2f);
                var check = GlassArt.Pic("Check", badge.transform, GlassArt.Check(), GlassArt.Hex(0x7CFFB2));
                Mid(check.rectTransform, 0f, 0f, 44f, 44f);
                check.enabled = false;
                _goalSlots.Add((g.Kind, slot, count, check, icon));
            }

            Pic("Track", _hud, "HUD/Track", 540f, StarY, 834f, 42f);
            _fillMask = UiFactory.Rect("FillMask", _hud);
            _fillMask.anchorMin = _fillMask.anchorMax = new Vector2(0f, 1f);
            _fillMask.pivot = new Vector2(0f, 0.5f);
            _fillMask.sizeDelta = new Vector2(0f, 31f);
            _fillMask.anchoredPosition = new Vector2(540f - 411f, -StarY);
            _fillMask.gameObject.AddComponent<RectMask2D>();
            var fill = UiFactory.Image("Fill", _fillMask, S("HUD/Fill"), Color.white);
            fill.type = Image.Type.Sliced; fill.pixelsPerUnitMultiplier = 1f; fill.raycastTarget = false;
            fill.rectTransform.anchorMin = fill.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            fill.rectTransform.pivot = new Vector2(0f, 0.5f);
            fill.rectTransform.sizeDelta = new Vector2(822f, 31f);
            fill.rectTransform.anchoredPosition = Vector2.zero;
            float[] sx = { 540f - 411f + 822f * 0.40f, 540f - 411f + 822f * 0.70f, 540f + 400f };
            for (int k = 0; k < 3; k++) _stars[k] = Pic("Star" + k, _hud, "HUD/Star_Empty", sx[k], StarY, 72f, 72f);
        }

        // ---- Durum ----------------------------------------------------------------------------------------------------------------------
        private bool _busy, _over;

        private void Load()
        {
            KillTweens();
            CloseCard();
            _st = CoastRules.Start(_lv);
            _over = false;
            _busy = false;
            _helperArmed = -1;
            _pupShown = 0;
            _sel = -1;
            _idle = 0f;
            for (int k = 0; k < 4; k++) _helperLeft[k] = HelperStart[k];
            _lastW = _lastH = -1f;
            BuildScene();
            _shown.Clear();
            foreach (var g in _lv.Goals) _shown[g.Kind] = g.Count;
            RebuildViews();
            RefreshHud();
            RefreshHelpers();
            Intro();
        }

        public void Restart() => Load();

        private void RefreshHud()
        {
            if (_movesText == null) return;
            _movesText.text = Mathf.Max(0, _st.Moves).ToString();
            _movesText.color = _st.Moves <= 3 ? GlassArt.Hex(0xFFD37A) : Color.white;
            int total = 0, done = 0;
            foreach (var g in _lv.Goals)
            {
                total += g.Count;
                done += g.Count - (_shown.TryGetValue(g.Kind, out int v) ? v : 0);
            }
            foreach (var s in _goalSlots)
            {
                int left = _shown.TryGetValue(s.kind, out int v) ? v : 0;
                s.count.text = left.ToString();
                s.count.enabled = left > 0;
                s.check.enabled = left <= 0;
            }
            float f = total == 0 ? 1f : done / (float)total;
            _fillMask.sizeDelta = new Vector2(822f * f, 31f);
            float[] at = { 0.40f, 0.70f, 0.999f };
            for (int k = 0; k < 3; k++)
            {
                var want = S(f >= at[k] ? "HUD/Star_Full" : "HUD/Star_Empty");
                if (_stars[k].sprite != want) _stars[k].sprite = want;
            }
        }

        private void RefreshHelpers()
        {
            for (int k = 0; k < 4; k++)
            {
                if (_helperText[k] == null) continue;
                _helperText[k].text = _helperLeft[k].ToString();
                var cg = _helperRt[k].GetComponent<CanvasGroup>();
                if (!cg) cg = _helperRt[k].gameObject.AddComponent<CanvasGroup>();
                cg.alpha = _helperLeft[k] > 0 ? 1f : 0.45f;
                _helperGlow[k].color = GlassArt.A(Color.white, _helperArmed == k ? 0.85f : 0f);
            }
        }

        private void Update() => Tick(Time.unscaledDeltaTime);

        private static void Kill(GameObject go)
        {
            if (!go) return;
            go.SetActive(false);
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        private static void KillChildren(Transform t)
        {
            if (!t) return;
            for (int i = t.childCount - 1; i >= 0; i--) Kill(t.GetChild(i).gameObject);
        }
    }
}
