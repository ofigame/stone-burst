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
    /// 2026-12-21 Home Tide oyun ekranı (Test listesi; ChatGPT maketleri docs/varliklar/tasarim_v1/home_tide/maket, sanat paketi
    /// "HomeTide_Studio_01" → Resources/Tide). 1080 genişlikte tuval, yükseklik ekranla 1920–2400: üstte gökyüzü/kıyı/su yüzeyi
    /// katmanları ve anne samur, Cam Atlas kabuğu (duraklat, yavru sayacı, hamle, yıldız çubuğu), ray (sıradaki çift, sürüklenen
    /// çift, dört yük göstergesi), 7×10 cam hücreli tahta, altta hava ceplerinde yavrular ve mesaj şeridi. Kurallar
    /// <see cref="TideRules"/>; ana oyun ve oyuncu kaydı etkilenmez.
    /// </summary>
    public sealed partial class TideStage : MonoBehaviour
    {
        private const int W = TideRules.W, H = TideRules.H, N = TideRules.N;

        /// <summary>Hücre, tahta kökeni, su çizgisi, ray ve cep satırı (tasarım birimi, y aşağı).</summary>
        private static float P = 120f, OX = 120f, BT = 690f, PY = 1900f, Hc = 2340f;
        private const float WaterY = 500f, RailY = 636f;
        /// <summary>Anne samurun merkezi: patiler (görselin %95'i) su çizgisinin 35 birim altında.</summary>
        private const float ParentY = WaterY + 35f - 340f * 365f / 384f + 170f, ParentSize = 340f;

        public Action<string, float, float> Sound;
        public Action<int> Haptic;
        /// <summary>Kazanınca (bölüm no, yıldız).</summary>
        public Action<int, int> Won;
        public Action Exit;

        private RectTransform _root, _col, _top, _world, _cellLayer, _glowLayer, _stoneLayer, _shineLayer, _linkLayer, _fx, _fly, _sheet;
        private TideLevel _lv;
        private TideState _st;

        private sealed class StoneView
        {
            public RectTransform Rt, Body;
            public Image Tile, Face, Glow;
            public char Kind;
        }

        private readonly StoneView[] _sv = new StoneView[N];

        public static TideStage Create(RectTransform hudRoot, int levelId)
        {
            var rt = UiFactory.Stretch(UiFactory.Rect("TideStage", hudRoot));
            rt.SetAsLastSibling();
            var st = rt.gameObject.AddComponent<TideStage>();
            st._root = rt;
            st._lv = Array.Find(TideLevel.All, l => l.Id == levelId) ?? TideLevel.L01;
            st.BuildShell();
            st.Load();
            return st;
        }

        public static string Title(int id) => Loc.T("tide.name." + id, Array.Find(TideLevel.All, l => l.Id == id)?.Name ?? "");

        public TideState StateForTest => _st;
        public TideLevel LevelForTest => _lv;

        // ---- Yerleşim yardımcıları -----------------------------------------------------------------------------------------
        private static Sprite S(string name) => GlassArt.Res("Tide/" + name);

        /// <summary>Merkez tabanlı tasarım koordinatıyla yer (y aşağı, sol üst köşeye bağlı).</summary>
        private static RectTransform Put(RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(cx, -cy);
            return rt;
        }

        private static RectTransform At(string name, Transform parent, float cx, float cy, float w, float h) => Put(UiFactory.Rect(name, parent), cx, cy, w, h);

        private static Image Pic(string name, Transform parent, Sprite s, float cx, float cy, float w, float h, Color? c = null)
        {
            var img = GlassArt.Pic(name, parent, s, c ?? Color.white);
            img.raycastTarget = false;
            Put(img.rectTransform, cx, cy, w, h);
            return img;
        }

        private static Image Ui(string name, Transform parent, string sheet, float cx, float cy, float w, float h)
        {
            var img = UiFactory.Image(name, parent, GlassArt.Sheet(sheet), Color.white);
            img.raycastTarget = false;
            if (GlassArt.Sliced(sheet)) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f; }
            Put(img.rectTransform, cx, cy, w, h);
            return img;
        }

        /// <summary>Ebeveynin ortasına göre (yerel, y yukarı).</summary>
        private static RectTransform Mid(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, y);
            return rt;
        }

        private static float ColX(int c) => OX + (c + 0.5f) * P;
        private static float RowY(int y) => BT + (H - 1 - y + 0.5f) * P;
        private static Vector2 CellPos(int i) => new Vector2(ColX(TideRules.X(i)), -RowY(TideRules.Y(i)));
        private static Vector2 D2(float x, float y) => new Vector2(x, -y);

        // ---- Kurulum ---------------------------------------------------------------------------------------------------------
        private float _lastH = -1f;

        private void BuildShell()
        {
            var bg = UiFactory.Image("Bg", _root, null, GlassArt.Hex(0x5FD3D0));
            UiFactory.Stretch(bg.rectTransform);
            bg.raycastTarget = true; // alttaki HUD'a dokunuş geçmesin
            var safe = UiFactory.Stretch(UiFactory.Rect("Safe", _root));
            safe.gameObject.AddComponent<SafeAreaFitter>();
            _col = UiFactory.Rect("Column", safe);
            _col.anchorMin = _col.anchorMax = new Vector2(0.5f, 0.5f);
            _col.pivot = new Vector2(0.5f, 0.5f);
            _col.sizeDelta = new Vector2(1080f, 1920f);
            _sheet = UiFactory.Stretch(UiFactory.Rect("Sheet", _root));
            Relayout(true);
        }

        /// <summary>Ekran yüksekliği değişince her şey yeniden kurulur (hücre boyu tahtayı ekrana sığdırır).</summary>
        private void Relayout(bool force = false)
        {
            var parent = (RectTransform)_col.parent;
            float h = parent.rect.height;
            if (h <= 0f) h = 1920f;
            if (!force && (Mathf.Abs(h - _lastH) < 0.5f || _busy)) return;
            _lastH = h;
            Hc = Mathf.Clamp(h, 1920f, 2400f);
            _col.sizeDelta = new Vector2(1080f, Hc);
            BT = RailY + 86f;
            P = Mathf.Floor(Mathf.Min(140f, (Hc - 168f - BT) / 11.32f));
            OX = (1080f - W * P) / 2f;
            PY = BT + H * P + 0.66f * P;
            for (int i = _col.childCount - 1; i >= 0; i--) Kill(_col.GetChild(i).gameObject);
            Array.Clear(_sv, 0, N);
            _top = UiFactory.Rect("Top", _col);
            _top.anchorMin = _top.anchorMax = new Vector2(0.5f, 1f);
            _top.pivot = new Vector2(0.5f, 1f);
            _top.sizeDelta = new Vector2(1080f, Hc);
            _top.anchoredPosition = Vector2.zero;
            BuildWorld();
            BuildBoard();
            BuildPups();
            BuildRail();
            BuildHud();
            BuildBanner();
            _fx = Layer("Fx");
            _fly = Layer("Fly");
            if (_st != null) { Rebuild(); SyncCharge(false); RefreshAll(false); }
        }

        private RectTransform Layer(string name)
        {
            var rt = UiFactory.Rect(name, _top);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(1080f, Hc);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        // ---- Dünya: gökyüzü, kıyı, su altı, anne, su yüzeyi ---------------------------------------------------------------------
        private Image _sky, _coast, _deep, _surface, _surface2, _parent;
        private Image[] _paws;
        private RectTransform _parentRt;

        private void BuildWorld()
        {
            _world = Layer("World");
            // Gökyüzü ekranın üstüne taşar (uzun ekranda boşluk kalmasın).
            _sky = Pic("Sky", _world, S("World/Sky"), 540f, (WaterY + 40f - 700f) / 2f, 1200f, WaterY + 40f + 700f);
            _sky.preserveAspect = false;
            _coast = Pic("Coast", _world, S("World/Coast"), 540f, WaterY - 290f + 196f, 1180f, 393f);
            float deepTop = WaterY - 30f, deepBottom = Hc + 400f;
            _deep = Pic("Deep", _world, S("World/Deep"), 540f, (deepTop + deepBottom) / 2f, 1180f, deepBottom - deepTop);
            _deep.preserveAspect = false;
            _surface = Pic("Surface", _world, S("World/Surface"), 540f, WaterY - 177f + 196f, 1180f, 393f);
            // İkinci, hafif saydam su yüzeyi kayarak dalga hareketi verir.
            _surface2 = Pic("Surface2", _world, S("World/Surface"), 540f, WaterY - 170f + 196f, 1180f, 393f, GlassArt.A(Color.white, 0.35f));
            _surface2.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            // Anne patileri suyun üstünde; önünde köpük halkası.
            _parent = Pic("Parent", _world, S("Otters/ParentIdle"), 540f, ParentY, ParentSize, ParentSize);
            _parentRt = _parent.rectTransform;
            _paws = new Image[2];
            for (int k = 0; k < 2; k++)
            {
                _paws[k] = Pic("PawFoam" + k, _world, S("Fx/Foam"), 540f + (k == 0 ? -92f : 92f), WaterY + 36f, 230f, 150f, GlassArt.A(Color.white, 0.8f));
                _paws[k].preserveAspect = false;
                if (k == 1) _paws[k].rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            }
        }

        // ---- Tahta -----------------------------------------------------------------------------------------------------------
        private RectTransform _board, _hit;
        private readonly Image[] _cells = new Image[N];

        private void BuildBoard()
        {
            _board = Layer("Board");
            // Vuruşta tahta kendi ortasından büyüsün.
            float cy = BT + H * P * 0.5f;
            _board.pivot = new Vector2(0.5f, 1f - cy / Hc);
            _board.anchoredPosition = new Vector2(540f, -cy);
            _cellLayer = UiFactory.Rect("Cells", _board);
            Fill(_cellLayer);
            _glowLayer = UiFactory.Rect("Glows", _board);
            Fill(_glowLayer);
            _stoneLayer = UiFactory.Rect("Stones", _board);
            Fill(_stoneLayer);
            _shineLayer = UiFactory.Rect("Shine", _board);
            Fill(_shineLayer);
            _linkLayer = UiFactory.Rect("Links", _board);
            Fill(_linkLayer);
            for (int i = 0; i < N; i++)
            {
                var c = GlassArt.Box("Cell" + i, _cellLayer, GlassArt.Hex(0xC9F6F0, 0.30f), 0.17f * P);
                c.raycastTarget = false;
                Put(c.rectTransform, CellPos(i).x, -CellPos(i).y, 0.94f * P, 0.94f * P);
                var rim = GlassArt.Box("Rim", c.transform, GlassArt.Hex(0xF2FFFD, 0.62f), 0.17f * P, Mathf.Max(2f, 0.025f * P));
                rim.raycastTarget = false;
                UiFactory.Stretch(rim.rectTransform);
                var hi = GlassArt.Box("Hi", c.transform, GlassArt.A(Color.white, 0.10f), 0.12f * P);
                hi.raycastTarget = false;
                Mid(hi.rectTransform, 0f, 0.26f * P, 0.78f * P, 0.26f * P);
                _cells[i] = c;
            }
            BuildAim();
        }

        private static void Fill(RectTransform rt)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(1080f, Hc);
            rt.anchoredPosition = Vector2.zero;
        }

        private StoneView MakeStone(int i, char kind)
        {
            var v = new StoneView { Kind = kind };
            v.Rt = UiFactory.Rect("S" + i, _stoneLayer);
            v.Rt.anchorMin = v.Rt.anchorMax = new Vector2(0f, 1f);
            v.Rt.sizeDelta = new Vector2(P, P);
            v.Rt.anchoredPosition = CellPos(i);
            v.Body = Mid(UiFactory.Rect("Body", v.Rt), 0f, 0f, P, P);
            if (TideRules.IsCrate(kind))
            {
                v.Face = GlassArt.Pic("Crate", v.Body, GlassArt.Res(kind == 'W' ? "DropHud/Crate/CrateWood" : "DropHud/Crate/CrateSteel"), kind == 'D' ? GlassArt.Hex(0xC9C9C9) : Color.white);
                v.Face.preserveAspect = true;
                Mid(v.Face.rectTransform, 0f, 0f, 0.98f * P, 0.98f * P);
                if (kind == 'D') v.Face.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -4f);
                return v;
            }
            v.Tile = GlassArt.Pic("Tile", v.Body, GlassArt.Tile(), Color.white);
            v.Tile.preserveAspect = false;
            Mid(v.Tile.rectTransform, 0f, -0.02f * P, 0.98f * P * (164f / 148f), 0.98f * P * (172f / 152f));
            v.Face = GlassArt.Pic("Face", v.Body, GlassArt.Stone(kind), Color.white);
            Mid(v.Face.rectTransform, 0f, 0f, 0.84f * P, 0.84f * P);
            return v;
        }

        /// <summary>Taş görünümlerini durumdan baştan kurar.</summary>
        private void Rebuild()
        {
            for (int i = 0; i < N; i++) { if (_sv[i] != null) Kill(_sv[i].Rt.gameObject); _sv[i] = null; }
            KillChildren(_glowLayer);
            for (int i = 0; i < N; i++)
            {
                char k = _st.Board[i];
                if (k == '.') continue;
                _sv[i] = MakeStone(i, k);
            }
        }

        // ---- Yavrular ---------------------------------------------------------------------------------------------------------
        private sealed class PupView
        {
            public RectTransform Rt;
            public Image Img;
            public int Col;
            public float Phase;
            public bool Looking, Gone;
        }

        private readonly List<PupView> _pups = new List<PupView>();

        private void BuildPups()
        {
            _pups.Clear();
            var layer = Layer("Pups");
            foreach (int c in _lv.Pups)
            {
                var v = new PupView { Col = c, Phase = c * 0.83f };
                v.Rt = At("Pup" + c, layer, ColX(c), PY, 1.46f * P, 1.46f * P);
                v.Img = GlassArt.Pic("Img", v.Rt, S("Otters/PupIdle"), Color.white);
                v.Img.raycastTarget = false;
                v.Img.preserveAspect = true;
                UiFactory.Stretch(v.Img.rectTransform);
                if (_st != null && !_st.Pup[c]) { v.Gone = true; v.Rt.gameObject.SetActive(false); }
                _pups.Add(v);
            }
        }

        // ---- Ray ---------------------------------------------------------------------------------------------------------------
        private RectTransform _handle, _nextBox;
        private Image _handleLow, _handleHigh, _nextLow, _nextHigh;
        private readonly Image[] _orbs = new Image[4], _orbRims = new Image[4], _orbGlow = new Image[4];
        private int _handleCol = 3;

        private void BuildRail()
        {
            var rail = Layer("Rail");
            Ui("Base", rail, "Rail_Base", 540f, RailY, 1008f, 118f);
            _nextBox = At("Next", rail, 142f, RailY, 176f, 100f);
            var nb = UiFactory.Image("Box", _nextBox, GlassArt.Sheet("Rail_Next"), Color.white);
            nb.raycastTarget = false;
            nb.preserveAspect = false;
            UiFactory.Stretch(nb.rectTransform);
            _nextHigh = GlassArt.Pic("High", _nextBox, GlassArt.Stone('C'), Color.white);
            Mid(_nextHigh.rectTransform, 40f, 18f, 38f, 38f);
            _nextLow = GlassArt.Pic("Low", _nextBox, GlassArt.Stone('C'), Color.white);
            Mid(_nextLow.rectTransform, 40f, -20f, 38f, 38f);
            for (int k = 0; k < 4; k++)
            {
                float x = 744f + k * 80f;
                _orbGlow[k] = Pic("Glow" + k, rail, GlassArt.Glow(), x, RailY, 110f, 110f, GlassArt.Hex(0x9FF6FF, 0f));
                var socket = GlassArt.Box("Socket" + k, rail, GlassArt.Hex(0xBFF1EE, 0.55f), 32f);
                socket.raycastTarget = false;
                Put(socket.rectTransform, x, RailY, 64f, 64f);
                _orbRims[k] = GlassArt.Box("Rim", socket.transform, GlassArt.Hex(0x7FCFCB, 0.9f), 32f, 3f);
                _orbRims[k].raycastTarget = false;
                UiFactory.Stretch(_orbRims[k].rectTransform);
                _orbs[k] = Pic("Orb" + k, rail, S("Fx/Bubble"), x, RailY, 72f, 72f, GlassArt.A(Color.white, 0f));
                var core = GlassArt.Pic("Core", _orbs[k].transform, GlassArt.Disc(), GlassArt.Hex(0x48C9E6, 0.85f));
                core.raycastTarget = false;
                Mid(core.rectTransform, 0f, 0f, 46f, 46f);
                core.transform.SetAsFirstSibling();
            }
            _handle = At("Handle", rail, ColX(_handleCol), RailY, 214f, 118f);
            var hb = UiFactory.Image("Face", _handle, GlassArt.Sheet("Rail_Handle"), Color.white);
            hb.raycastTarget = false;
            hb.preserveAspect = false;
            UiFactory.Stretch(hb.rectTransform);
            _handleHigh = GlassArt.Pic("High", _handle, GlassArt.Stone('C'), Color.white);
            Mid(_handleHigh.rectTransform, 0f, 24f, 50f, 50f);
            _handleLow = GlassArt.Pic("Low", _handle, GlassArt.Stone('C'), Color.white);
            Mid(_handleLow.rectTransform, 0f, -26f, 50f, 50f);
            // Dokunma yüzeyi: raydan tahtanın altına dek.
            _hit = At("Hit", rail, 540f, (RailY - 70f + PY) / 2f, 1080f, PY - RailY + 70f);
            var hi = _hit.gameObject.AddComponent<Image>();
            hi.color = new Color(0, 0, 0, 0);
            var ptr = _hit.gameObject.AddComponent<GlassPointer>();
            ptr.Down = PointerDown;
            ptr.Drag = PointerDrag;
            ptr.Up = PointerUp;
            _hit.SetAsFirstSibling();
        }

        // ---- Üst kabuk ---------------------------------------------------------------------------------------------------------
        private Text _movesText, _countText;
        private Image _movesBox, _countIcon;
        private RectTransform _starMask, _countPill;
        private readonly Image[] _stars = new Image[3];

        private void BuildHud()
        {
            var hud = Layer("Hud");
            var shell = At("Shell", hud, 540f, 164f, 1008f, 280f);
            var sh = GlassArt.Shadow("Shadow", shell, GlassArt.A(GlassArt.Text, 0.16f), 48f);
            UiFactory.Stretch(sh.rectTransform, -16f, -16f, -8f, -24f);
            var sface = UiFactory.Image("Face", shell, GlassArt.Sheet("HUD_Shell"), Color.white);
            sface.type = Image.Type.Sliced; sface.pixelsPerUnitMultiplier = 1f; sface.raycastTarget = false;
            UiFactory.Stretch(sface.rectTransform);

            var pause = At("Pause", hud, 120f, 120f, 152f, 152f);
            var ph = pause.gameObject.AddComponent<Image>();
            ph.color = new Color(0, 0, 0, 0);
            var pv = Mid(UiFactory.Rect("Visual", pause), 0f, 0f, 112f, 112f);
            var pf = UiFactory.Image("Face", pv, GlassArt.Sheet("HUD_Pause"), Color.white);
            pf.raycastTarget = false;
            UiFactory.Stretch(pf.rectTransform);
            var press = pause.gameObject.AddComponent<GlassPress>();
            press.Target = pv;
            press.Click = () => { Sound?.Invoke("ui-button", 0f, 1f); Haptic?.Invoke(0); OpenPause(); };

            _countPill = At("Count", hud, 548f, 116f, 300f, 92f);
            var pill = UiFactory.Image("Pill", _countPill, GlassArt.Sheet("HUD_CountPill"), Color.white);
            pill.type = Image.Type.Sliced; pill.pixelsPerUnitMultiplier = 1f; pill.raycastTarget = false;
            Mid(pill.rectTransform, 40f, 0f, 220f, 76f);
            _countIcon = GlassArt.Pic("Otter", _countPill, S("Otters/Kit_Open"), Color.white);
            _countIcon.preserveAspect = true;
            Mid(_countIcon.rectTransform, -86f, 4f, 150f, 128f);
            _countText = GlassArt.Label("N", _countPill, "0/3", 52, GlassArt.Text);
            Mid(_countText.rectTransform, 64f, 0f, 160f, 70f);

            _movesBox = Ui("Moves", hud, "HUD_Moves", 920f, 124f, 204f, 168f);
            _movesText = GlassArt.Label("Num", hud, "0", 90, Color.white);
            Put(_movesText.rectTransform, 920f, 103f, 180f, 94f);
            var ml = GlassArt.Label("Label", hud, Loc.T("sb.hud.moves.label", "Hamle"), 30, Color.white);
            ml.fontStyle = FontStyles.Normal;
            Put(ml.rectTransform, 920f, 177f, 190f, 36f);

            Ui("Track", hud, "Star_Track", 522f, 252f, 872f, 32f);
            _starMask = UiFactory.Rect("StarMask", hud);
            _starMask.anchorMin = _starMask.anchorMax = new Vector2(0f, 1f);
            _starMask.pivot = new Vector2(0f, 0.5f);
            _starMask.sizeDelta = new Vector2(0f, 22f);
            _starMask.anchoredPosition = new Vector2(91f, -252f);
            _starMask.gameObject.AddComponent<RectMask2D>();
            var fill = UiFactory.Image("Fill", _starMask, GlassArt.Sheet("Star_Fill"), Color.white);
            fill.type = Image.Type.Sliced; fill.pixelsPerUnitMultiplier = 1f; fill.raycastTarget = false;
            fill.rectTransform.anchorMin = fill.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            fill.rectTransform.pivot = new Vector2(0f, 0.5f);
            fill.rectTransform.sizeDelta = new Vector2(862f, 22f);
            fill.rectTransform.anchoredPosition = Vector2.zero;
            float[] sx = { 377f, 667f, 958f };
            for (int k = 0; k < 3; k++) _stars[k] = Ui("Star" + k, hud, "Star_Empty", sx[k], 252f, 62f, 62f);
        }

        // ---- Mesaj şeridi --------------------------------------------------------------------------------------------------------
        private RectTransform _banner;
        private Text _bannerMain, _bannerSub;
        private string _bannerKey;

        private void BuildBanner()
        {
            var layer = Layer("Banner");
            float cy = Hc - 98f;
            _banner = At("Strip", layer, 540f, cy, 1008f, 124f);
            var b = UiFactory.Image("Face", _banner, GlassArt.Sheet("Win_Continue"), Color.white);
            b.type = Image.Type.Sliced; b.pixelsPerUnitMultiplier = 1f; b.raycastTarget = false;
            UiFactory.Stretch(b.rectTransform);
            var rim = GlassArt.Box("Gold", _banner, GlassArt.A(GlassArt.GoldDeep, 0.95f), 58f, 5f);
            rim.raycastTarget = false;
            UiFactory.Stretch(rim.rectTransform, -3f, -3f, -3f, -3f);
            _bannerMain = GlassArt.Label("Main", _banner, "", 56, Color.white);
            Mid(_bannerMain.rectTransform, 0f, 0f, 940f, 70f);
            _bannerMain.enableAutoSizing = true; _bannerMain.fontSizeMin = 34; _bannerMain.fontSizeMax = 56;
            _bannerSub = GlassArt.Label("Sub", _banner, "", 34, GlassArt.Hex(0xE6FFF9));
            _bannerSub.fontStyle = FontStyles.Normal;
            Mid(_bannerSub.rectTransform, 0f, -30f, 940f, 44f);
            _bannerKey = null;
        }

        /// <summary>Şerit metni; değişince hafifçe yaylanır.</summary>
        private void SetBanner(string key, string main, string sub = null)
        {
            if (_bannerMain == null || _bannerKey == key) return;
            _bannerKey = key;
            _bannerMain.text = main;
            _bannerSub.text = sub ?? "";
            Mid(_bannerMain.rectTransform, 0f, string.IsNullOrEmpty(sub) ? 0f : 16f, 940f, 70f);
            var rt = _banner;
            T(0f, 0.26f, p => { float s = Mathf.LerpUnclamped(0.94f, 1f, GlassArt.EP(p)); rt.localScale = new Vector3(s, s, 1f); }, null, "banner");
        }

        // ---- Durum ---------------------------------------------------------------------------------------------------------------
        private bool _busy, _over;

        private void Load()
        {
            KillTweens();
            CloseCard();
            ClearChargeFx();
            KillChildren(_fx);
            KillChildren(_fly);
            _parentBusy = false;
            _rescuing = null;
            if (_parent != null) { _parent.enabled = true; _parent.sprite = S("Otters/ParentIdle"); _parentRt.sizeDelta = new Vector2(ParentSize, ParentSize); }
            if (_board != null) _board.localScale = Vector3.one;
            if (_top != null) _top.anchoredPosition = Vector2.zero;
            _flipped = false;
            _st = TideState.Start(_lv);
            _over = false;
            _busy = false;
            _handleCol = 3;
            _rescueShown = 0;
            foreach (var p in _pups) { p.Gone = false; p.Looking = false; p.Rt.gameObject.SetActive(true); p.Img.sprite = S("Otters/PupIdle"); p.Img.color = Color.white; p.Rt.localScale = Vector3.one; }
            Rebuild();
            SyncCharge(false);
            RefreshAll(false);
            SetBanner("intro", Title(_lv.Id), Loc.T("tide.goal", "Üç yavruyu kurtar"));
        }

        public void Restart() => Load();

        private void RefreshAll(bool animate)
        {
            RefreshHud();
            RefreshRail(animate);
            RefreshCharge(animate);
            ShowAim();
        }

        private void RefreshHud()
        {
            if (_movesText == null) return;
            int left = _lv.Moves - _st.Next;
            _movesText.text = left.ToString();
            var spr = GlassArt.Sheet(left <= 3 ? "HUD_MovesLow" : "HUD_Moves");
            if (_movesBox.sprite != spr) _movesBox.sprite = spr;
            // Sayaç yavru anneye ulaşınca artar (kurallar önden çözülür).
            _countText.text = _rescueShown + "/" + _lv.Pups.Length;
            float f = _lv.Pups.Length == 0 ? 0f : _rescueShown / (float)_lv.Pups.Length;
            _starMask.sizeDelta = new Vector2(862f * f, 22f);
            float[] at = { 0.333f, 0.666f, 0.999f };
            for (int k = 0; k < 3; k++)
            {
                var s = GlassArt.Sheet(f >= at[k] ? "Star_Filled" : "Star_Empty");
                if (_stars[k].sprite != s) _stars[k].sprite = s;
            }
        }

        private void RefreshRail(bool animate)
        {
            if (_handle == null) return;
            bool has = _st.Next < _lv.Queue.Length && !_over;
            _handle.gameObject.SetActive(has);
            if (has)
            {
                string pair = _lv.Queue[_st.Next];
                char low = _flipped ? pair[1] : pair[0], high = _flipped ? pair[0] : pair[1];
                _handleLow.sprite = GlassArt.Stone(low);
                _handleHigh.sprite = GlassArt.Stone(high);
                _handle.anchoredPosition = D2(ColX(_handleCol), RailY);
                if (animate)
                {
                    var h = _handle;
                    T(0f, 0.22f, p => { float s = Mathf.LerpUnclamped(0.6f, 1f, GlassArt.EP(p)); h.localScale = new Vector3(s, s, 1f); }, null, "handle");
                }
            }
            bool hasNext = _st.Next + 1 < _lv.Queue.Length && !_over;
            _nextLow.enabled = _nextHigh.enabled = hasNext;
            if (hasNext)
            {
                string pair = _lv.Queue[_st.Next + 1];
                _nextLow.sprite = GlassArt.Stone(pair[0]);
                _nextHigh.sprite = GlassArt.Stone(pair[1]);
            }
        }

        /// <summary>Yük göstergeleri: döngüde kaç çift bırakıldı; dördüncüsü bağlantı varsa parlar.</summary>
        private void RefreshCharge(bool animate)
        {
            if (_orbs[0] == null) return;
            int filled = _st.Next % 4;
            for (int k = 0; k < 4; k++)
            {
                bool on = k < filled;
                var orb = _orbs[k];
                float target = on ? 1f : 0f;
                if (animate && on && orb.color.a < 0.5f)
                {
                    var rt = orb.rectTransform;
                    T(0f, 0.28f, p =>
                    {
                        orb.color = GlassArt.A(Color.white, p);
                        foreach (Transform c in rt) c.GetComponent<Image>().color = GlassArt.Hex(0x48C9E6, 0.85f * p);
                        float s = Mathf.LerpUnclamped(0.4f, 1f, GlassArt.EP(p));
                        rt.localScale = new Vector3(s, s, 1f);
                    });
                    Sound?.Invoke("water-drop", k * 2f, 0.7f);
                }
                else
                {
                    orb.color = GlassArt.A(Color.white, target);
                    foreach (Transform c in orb.rectTransform) c.GetComponent<Image>().color = GlassArt.Hex(0x48C9E6, 0.85f * target);
                    orb.rectTransform.localScale = Vector3.one;
                }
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

        private static void Kill(Component c) { if (c) Kill(c.gameObject); }

        private static void KillChildren(Transform t)
        {
            if (!t) return;
            for (int i = t.childCount - 1; i >= 0; i--) Kill(t.GetChild(i).gameObject);
        }
    }
}
