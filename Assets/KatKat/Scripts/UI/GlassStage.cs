using System;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-20 Cam Atlas oyun ekranı (Test listesi; ChatGPT tasarımı "Stone Burst Design v1", L01 maketi, "Gameplay Art Pack V1"
    /// docs/varliklar/tasarim_v1/sanat): 1080×1920 tuvalde üst kabuk (duraklat, görev, hamle, yıldız çubuğu), fırlatma rayı (sürüklenen
    /// dikey çift + sıradaki), 7×9 tahta (124 birim aralık, altın çerçeveler), alt tepsi (L1–5 öğretici yazı, L7–10 roket yuvaları).
    /// Görseller Resources/Glass/Art (ChatGPT'nin tek tek sprite'ları; 9 dilim kenarları manifest.json'dan). Kurallar
    /// <see cref="GlassRules"/>; ana oyun etkilenmez. Hareketler kendi saatimizle (<see cref="Tick"/>) yürür, yakalama araçları kare kare
    /// ilerletebilir.
    /// </summary>
    public sealed partial class GlassStage : MonoBehaviour
    {
        public const int LevelCount = 20;
        /// <summary>Her bölüm (10 bölüm) bir cam eser tamamlar: 1–10 Kelebek, 11–20 Sera (V1.2).</summary>
        public const int ChapterSize = 10;
        public static int ChapterOf(int id) => (id - 1) / ChapterSize;
        /// <summary>Hücre aralığı ve tahta kökeni (V1.1 P1.1: uzun ekranda p = 2·⌊min(1008/7, (1116+e)/9)/2⌋, tahta ortalanır).</summary>
        private static float P = 124f, OX = 106f, OY = 464f, E;
        /// <summary>Hücreye bağlı görsellerin ölçeği (p/124).</summary>
        private static float K => P / 124f;
        private const int W = GlassRules.W, H = GlassRules.H, N = GlassRules.N;

        public Action<string, float, float> Sound;
        public Action<int> Haptic;
        /// <summary>Kazanınca (bölüm no, yıldız).</summary>
        public Action<int, int> Won;
        public Action Exit;
        /// <summary>Sonraki bölüme geç (bölüm no 1 tabanlı).</summary>
        public Action<int> Next;

        private static List<GlassLevel> _levels;

        public static List<GlassLevel> Levels
        {
            get
            {
                if (_levels != null) return _levels;
                var t = Resources.Load<TextAsset>("Glass/levels_v1");
                _levels = t != null ? GlassLevel.Parse(t.text) : new List<GlassLevel>();
                return _levels;
            }
        }

        public static GlassLevel Level(int id) => id >= 1 && id <= Levels.Count ? Levels[id - 1] : null;

        /// <summary>Bölümün yerelleştirilmiş adı (yoksa tasarım dosyasındaki İngilizce ad).</summary>
        public static string Title(int id) => Loc.T("glass.name." + id, Level(id)?.Name ?? "");

        // ---- Kalıcı cam (Test listesi; oyuncu kaydına dokunmaz) ---------------------------------------------------------------
        public static string SavedInk(int id) => PlayerPrefs.GetString("glass_v1_ink_" + id, "");
        private static void SaveInk(int id, string s) { PlayerPrefs.SetString("glass_v1_ink_" + id, s); PlayerPrefs.Save(); }

        /// <summary>Parça no → cam renkleri (çerçeve sırasıyla).</summary>
        public static Dictionary<int, string> SavedMosaic(int chapter)
        {
            var d = new Dictionary<int, string>();
            for (int i = chapter * ChapterSize + 1; i <= (chapter + 1) * ChapterSize && i <= LevelCount; i++)
            {
                var s = SavedInk(i);
                var l = Level(i);
                if (!string.IsNullOrEmpty(s) && l != null) d[l.Piece] = s;
            }
            return d;
        }

        // ---- Görünüm --------------------------------------------------------------------------------------------------------
        private RectTransform _root, _col, _top, _bottom;
        private RectTransform _wellLayer, _frameUnder, _stoneLayer, _frameOver, _fx, _fly, _sheet;
        private GlassLevel _lv;
        private GlassState _st;
        private int _startCost;

        private sealed class StoneView
        {
            public RectTransform Rt, Body;
            public Image Shadow, Tile, Face, Icon, Halo;
            public char Kind, Origin;
        }

        private sealed class FrameView
        {
            public RectTransform Under, Over;
            public Image Closed, Strip, Glass, OpenRim, Check, Glint, Sep;
            public bool Open;
        }

        private readonly StoneView[] _sv = new StoneView[N];
        private readonly FrameView[] _fv = new FrameView[N];
        private readonly Image[] _ice = new Image[N];
        private readonly Image[] _wells = new Image[N];

        public static GlassStage Create(RectTransform hudRoot, int levelId)
        {
            var rt = UiFactory.Stretch(UiFactory.Rect("GlassStage", hudRoot));
            rt.SetAsLastSibling();
            var st = rt.gameObject.AddComponent<GlassStage>();
            st._root = rt;
            st.Build();
            st.Load(levelId);
            return st;
        }

        public int LevelId => _lv?.Id ?? 0;
        public GlassState StateForTest => _st;
        public GlassLevel LevelForTest => _lv;

        /// <summary>Sol üst köşe tabanlı tasarım koordinatıyla yer (x, y kutunun sol üstü).</summary>
        private static RectTransform Box(string name, Transform parent, float x, float y, float w, float h)
        {
            var rt = UiFactory.Rect(name, parent);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x + w * 0.5f, -(y + h * 0.5f));
            return rt;
        }

        /// <summary>Merkez tabanlı tasarım koordinatıyla yer.</summary>
        private static RectTransform At(string name, Transform parent, float cx, float cy, float w, float h) => Box(name, parent, cx - w * 0.5f, cy - h * 0.5f, w, h);

        /// <summary>Ebeveynin ortasına göre (yerel, y yukarı).</summary>
        private static RectTransform Mid(RectTransform rt, float x = 0f, float y = 0f, float w = -1f, float h = -1f)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            if (w >= 0f) rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, y);
            return rt;
        }

        private static void Place(RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(cx, -cy);
        }

        private static Vector2 CellPos(int i) => new Vector2(OX + (GlassRules.X(i) - 0.5f) * P, -(OY + (H - GlassRules.Y(i) + 0.5f) * P));
        private static float ColX(int col0) => OX + (col0 + 0.5f) * P;

        /// <summary>ChatGPT sanat paketinden görsel (Resources/Glass/Art).</summary>
        private static Image Art(string name, Transform parent, string sprite, Color? color = null)
        {
            var img = UiFactory.Image(name, parent, GlassArt.Sheet(sprite), color ?? Color.white);
            img.raycastTarget = false;
            if (GlassArt.Sliced(sprite)) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f; }
            return img;
        }

        private void Build()
        {
            var bg = UiFactory.Image("Bg", _root, GlassArt.Gradient(GlassArt.Hex(0xE8F7F3), GlassArt.Hex(0xD3EAE6)), Color.white);
            UiFactory.Stretch(bg.rectTransform);
            bg.raycastTarget = true; // alttaki HUD'a dokunuş geçmesin
            // Yumuşak ışık lekeleri (zemin düz durmasın; yavaş nefes alır).
            _glowA = GlassArt.Pic("GlowA", _root, GlassArt.Glow(), GlassArt.A(Color.white, 0.55f));
            Mid(_glowA.rectTransform, -260f, 520f, 1100f, 1100f);
            _glowB = GlassArt.Pic("GlowB", _root, GlassArt.Glow(), GlassArt.A(GlassArt.Hex(0xBFE8DF), 0.45f));
            Mid(_glowB.rectTransform, 320f, -380f, 1200f, 1200f);

            var safe = UiFactory.Stretch(UiFactory.Rect("Safe", _root));
            safe.gameObject.AddComponent<SafeAreaFitter>();
            _col = UiFactory.Rect("Column", safe);
            Mid(_col, 0f, 0f, 1080f, 1920f);
            _top = UiFactory.Rect("Top", _col);
            _top.anchorMin = _top.anchorMax = new Vector2(0.5f, 1f);
            _top.pivot = new Vector2(0.5f, 1f);
            _top.sizeDelta = new Vector2(1080f, 1920f);
            _top.anchoredPosition = Vector2.zero;
            _bottom = UiFactory.Rect("Bottom", _col);
            _bottom.anchorMin = _bottom.anchorMax = new Vector2(0.5f, 0f);
            _bottom.pivot = new Vector2(0.5f, 0f);
            _bottom.sizeDelta = new Vector2(1080f, 320f);
            _bottom.anchoredPosition = Vector2.zero;

            BuildBoard();
            BuildRail();
            BuildHud();
            BuildTray();
            _fly = UiFactory.Rect("Fly", _top);
            _fly.anchorMin = _fly.anchorMax = new Vector2(0f, 1f); _fly.pivot = new Vector2(0f, 1f); _fly.sizeDelta = new Vector2(1080f, 1920f); _fly.anchoredPosition = Vector2.zero;
            _sheet = UiFactory.Stretch(UiFactory.Rect("Sheet", _root));
            Relayout();
        }

        private Image _glowA, _glowB;
        private float _lastH = -1f;

        /// <summary>Uzun ekranda alt öğeler en çok 200 birim aşağı iner (e = clamp(H/s − 1920, 0, 200)); sahne ortalanır.</summary>
        private void Relayout()
        {
            var parent = (RectTransform)_col.parent;
            float h = parent.rect.height;
            if (h <= 0f || Mathf.Abs(h - _lastH) < 0.5f) return;
            _lastH = h;
            _col.sizeDelta = new Vector2(1080f, Mathf.Clamp(h, 1920f, 2120f));
            float e = Mathf.Clamp(h - 1920f, 0f, 200f);
            float p = 2f * Mathf.Floor(Mathf.Min(1008f / 7f, (1116f + e) / 9f) / 2f);
            E = e;
            if (Mathf.Approximately(p, P) && _wells[0] != null && Mathf.Approximately(OY, 464f + (1116f + e - 9f * p) / 2f)) return;
            P = p;
            OX = (1080f - 7f * p) / 2f;
            OY = 464f + (1116f + e - 9f * p) / 2f;
            LayoutBoard();
            if (_st != null) { PaintWells(); Rebuild(); }
        }

        /// <summary>Hücre aralığı değişince tahtaya bağlı sabit öğeleri yeniden yerleştirir.</summary>
        private void LayoutBoard()
        {
            if (_wells[0] == null) return;
            for (int i = 0; i < N; i++) _wells[i].rectTransform.anchoredPosition = CellPos(i);
            _boardHit.anchoredPosition = new Vector2(OX + W * P * 0.5f, -(OY + H * P * 0.5f));
            _boardHit.sizeDelta = new Vector2(W * P, H * P);
            _select.rectTransform.sizeDelta = new Vector2(P, P);
            _ghostA.sizeDelta = _ghostB.sizeDelta = Vector2.one * 102f * K;
        }

        // ---- Üst kabuk ------------------------------------------------------------------------------------------------------
        private Text _movesText, _movesLabel;
        private Image _movesBox;
        private RectTransform _goalRow;
        private readonly List<(RectTransform rt, Text num, char kind, Image icon)> _goals = new List<(RectTransform, Text, char, Image)>();
        private RectTransform _starMask;
        private readonly Image[] _stars = new Image[3];
        private Image _starGlint;

        private void BuildHud()
        {
            var shell = Box("HudShell", _top, 36f, 24f, 1008f, 280f);
            var sh = GlassArt.Shadow("Shadow", shell, GlassArt.A(GlassArt.Text, 0.16f), 48f);
            UiFactory.Stretch(sh.rectTransform, -16f, -16f, -8f, -24f); // tek temas gölgesi: %16 #12384A, (0,8), bulanıklık 16
            UiFactory.Stretch(Art("Shell", shell, "HUD_Shell").rectTransform);

            ArtButton("Pause", _top, 120f, 120f, 112f, 112f, "HUD_Pause", OpenPause, 152f);

            _goalRow = Box("Goals", _top, 0f, 0f, 1080f, 230f);

            _movesBox = Art("Moves", _top, "HUD_Moves");
            Place(_movesBox.rectTransform, 818f + 102f, 40f + 84f, 204f, 168f);
            _movesText = GlassArt.Label("Num", _top, "0", 90, Color.white);
            Place(_movesText.rectTransform, 920f, 103f, 180f, 94f);
            _movesLabel = GlassArt.Label("Label", _top, Loc.T("sb.hud.moves.label", "Hamle"), 30, Color.white);
            _movesLabel.fontStyle = FontStyles.Normal;
            Place(_movesLabel.rectTransform, 920f, 177f, 190f, 36f);

            // Yıldız çubuğu: dolgu kesilmeden maskelenir (uç kapakları küçülmez).
            UiFactory.Stretch(Art("Track", Box("StarTrack", _top, 86f, 236f, 872f, 32f), "Star_Track").rectTransform);
            _starMask = Box("StarMask", _top, 91f, 241f, 862f, 22f);
            _starMask.pivot = new Vector2(0f, 0.5f);
            _starMask.anchoredPosition = new Vector2(91f, -252f);
            _starMask.gameObject.AddComponent<RectMask2D>();
            var fill = Art("Fill", _starMask, "Star_Fill");
            fill.rectTransform.anchorMin = fill.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            fill.rectTransform.pivot = new Vector2(0f, 0.5f);
            fill.rectTransform.sizeDelta = new Vector2(862f, 22f);
            fill.rectTransform.anchoredPosition = Vector2.zero;
            _starGlint = GlassArt.Pic("Glint", _starMask, GlassArt.Sheet("FX_GoldGlint"), GlassArt.A(Color.white, 0.8f));
            _starGlint.rectTransform.anchorMin = _starGlint.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            _starGlint.rectTransform.sizeDelta = new Vector2(80f, 42f);
            float[] sx = { 377f, 667f, 958f };
            for (int k = 0; k < 3; k++)
            {
                _stars[k] = Art("Star" + k, _top, "Star_Empty");
                Place(_stars[k].rectTransform, sx[k], 252f, 62f, 62f);
            }
        }

        /// <summary>Basınca 0.955'e iner (65 ms O), bırakınca yaylanır (130 ms P).</summary>
        private RectTransform ArtButton(string name, Transform parent, float cx, float cy, float w, float h, string sprite, Action click, float hit = 0f)
        {
            var root = At(name, parent, cx, cy, Mathf.Max(w, hit), Mathf.Max(h, hit));
            var hitImg = root.gameObject.AddComponent<Image>();
            hitImg.color = new Color(0, 0, 0, 0);
            var vis = Mid(UiFactory.Rect("Visual", root), 0f, 0f, w, h);
            UiFactory.Stretch(Art("Face", vis, sprite).rectTransform);
            var press = root.gameObject.AddComponent<GlassPress>();
            press.Target = vis;
            press.Click = () => { if (click == null) return; Sound?.Invoke("ui-button", 0f, 1f); Haptic?.Invoke(0); click(); };
            return root;
        }

        private void SetMovesLook()
        {
            _movesText.text = _st.MovesLeft.ToString();
            var spr = GlassArt.Sheet(_st.MovesLeft <= 2 ? "HUD_MovesLow" : "HUD_Moves");
            if (_movesBox.sprite != spr) _movesBox.sprite = spr;
        }

        private void BuildGoals()
        {
            KillChildren(_goalRow);
            _goals.Clear();
            var kinds = new List<char>();
            // V1.2 sırası: çerçeve, destek, buz örtüsü, sembol.
            if (_lv.Frames.Count > 0) kinds.Add('F');
            bool crates = false;
            foreach (char c in _lv.Board) if (GlassRules.IsCrate(c)) crates = true;
            if (crates) kinds.Add('W');
            if (_lv.IceCells.Count > 0) kinds.Add('I');
            if (_lv.Color != '\0' && _lv.ColorCount > 0) kinds.Add('K');
            float[] xs = kinds.Count == 1 ? new[] { 504f } : kinds.Count == 2 ? new[] { 404f, 604f } : new[] { 304f, 504f, 704f };
            for (int k = 0; k < kinds.Count && k < xs.Length; k++)
            {
                var g = At("Goal" + kinds[k], _goalRow, xs[k], 132f, 140f, 190f);
                var icon = BuildGoalIcon(kinds[k], g);
                // ChatGPT: renk kotası özgün taş yüzüyle 82×82 (94'lük alan içinde), ek çerçeve yok.
                float isz = kinds[k] == 'K' ? 82f : 94f;
                Mid(icon.rectTransform, 0f, 95f - 52f, isz, isz);
                var pill = Art("Pill", g, "HUD_CountPill");
                Mid(pill.rectTransform, 0f, 95f - 135f, 136f, 64f);
                var num = GlassArt.Label("Num", pill.transform, "0", 48, GlassArt.Text);
                UiFactory.Stretch(num.rectTransform, 0f, 0f, -2f, 2f);
                var check = Art("Check", pill.transform, "HUD_GoalCheck");
                Mid(check.rectTransform, 0f, 0f, 50f, 43f);
                check.gameObject.SetActive(false);
                _goals.Add((g, num, kinds[k], icon));
            }
        }

        private Image BuildGoalIcon(char kind, RectTransform parent)
        {
            switch (kind)
            {
                case 'F': return Art("Icon", parent, "HUD_FrameGoal");
                case 'K': return GlassArt.Pic("Icon", parent, GlassArt.Stone(_lv.Color), Color.white);
                case 'I': return FrostIcon(parent, 94f);
                default: return BraceIcon(parent, 94f);
            }
        }

        /// <summary>Görev sayacı: sıfırda sayı yerine onay işareti.</summary>
        private void SetGoalCount((RectTransform rt, Text num, char kind, Image icon) g, int n)
        {
            g.num.text = n.ToString();
            bool done = n <= 0;
            g.num.gameObject.SetActive(!done);
            var pill = g.num.transform.parent;
            var check = pill.Find("Check");
            if (check == null) return;
            bool was = check.gameObject.activeSelf;
            check.gameObject.SetActive(done);
            // Tamamlanınca hap #08716F'ye döner, beyaz onay 180 ms'de belirir (V1.1 P1.2).
            // Çerçeve hedefi nötr grafit #343434, renk hedefi #08716F; geçiş 180 ms (V1.1.1 P1-01).
            var pi = pill.GetComponent<Image>();
            var target = done ? (g.kind == 'F' ? GlassArt.Hex(0x343434) : GlassArt.Hex(0x08716F)) : Color.white;
            var ci = check.GetComponent<Image>();
            ci.color = Color.white;
            if (done && !was)
            {
                var from = pi.color;
                T(0f, 0.18f, p => pi.color = Color.Lerp(from, target, GlassArt.ES(p)));
                Pop((RectTransform)check, 1.25f, 0.18f);
            }
            else pi.color = target;
        }

        // ---- Ray ------------------------------------------------------------------------------------------------------------
        private RectTransform _handle, _pairLo, _pairHi, _pod, _nextLo, _nextHi, _ghostA, _ghostB, _blocked;
        private int _handleCol = 3;
        private float _handleX = 540f;

        private Image _ghostFaceA, _ghostFaceB;
        private RectTransform _aimLine;
        private readonly List<Image> _aimMarks = new List<Image>();

        private void BuildRail()
        {
            var rail = Box("Rail", _top, 36f, 320f, 1008f, 128f);
            UiFactory.Stretch(Art("Base", rail, "Rail_Base").rectTransform);
            var hitImg = rail.gameObject.AddComponent<Image>();
            hitImg.color = new Color(0, 0, 0, 0);
            var ptr = rail.gameObject.AddComponent<GlassPointer>();
            ptr.Down = RailDown; ptr.Drag = RailDrag; ptr.Up = RailUp;

            // 2026-12-20 kullanıcı: "bir sonraki blok sağda durduğu için sanki önce o gelecekmiş gibi. onu sola alalım":
            // kutu solda; taşlar kutunun solunda, » oku sağda ortadaki bloğu gösterir (görselin oku silinip aynası sağa yazılır).
            _pod = Box("NextPod", _top, 56f, 326f, 184f, 116f);
            UiFactory.Stretch(Art("Bg", _pod, "Rail_Next").rectTransform);
            var podTex = Resources.Load<Texture2D>("Glass/Art/Rail_Next");
            if (podTex != null)
            {
                // Ok kutusu: u 0.130–0.384, v 0.305–0.707 (276×174 görsel); düz zemin aynı yükseklikte u 0.616–0.870.
                var cover = UiFactory.Rect("ArrowCover", _pod);
                Mid(cover, -44.7f, 0.6f, 46.7f, 46.7f);
                var cr = cover.gameObject.AddComponent<RawImage>();
                cr.texture = podTex; cr.uvRect = new Rect(0.616f, 0.305f, 0.254f, 0.402f); cr.raycastTarget = false;
                var arrow = UiFactory.Rect("Arrow", _pod);
                Mid(arrow, 44.7f, 0.6f, 46.7f, 46.7f);
                var ar = arrow.gameObject.AddComponent<RawImage>();
                ar.texture = podTex; ar.uvRect = new Rect(0.130f, 0.305f, 0.254f, 0.402f); ar.raycastTarget = false;
            }
            _nextHi = Mid(UiFactory.Rect("NextHi", _pod), -38f, 25f, 46f, 46f);
            _nextLo = Mid(UiFactory.Rect("NextLo", _pod), -38f, -25f, 46f, 46f);
            UiFactory.Stretch(GlassArt.Pic("Face", _nextHi, null, Color.white).rectTransform);
            UiFactory.Stretch(GlassArt.Pic("Face", _nextLo, null, Color.white).rectTransform);

            _ghostA = At("GhostA", _top, 0f, 0f, 102f, 102f);
            _ghostB = At("GhostB", _top, 0f, 0f, 102f, 102f);
            foreach (var g in new[] { _ghostA, _ghostB })
            {
                UiFactory.Stretch(Art("Dash", g, "Landing_Ghost", GlassArt.A(Color.white, 0.78f)).rectTransform);
                // Nişanda yuvaya gerçek taş yüzü (0.68p, %48) girer (V1.1 P0.1).
                var face = GlassArt.Pic("Face", g, null, GlassArt.A(Color.white, 0.48f));
                Mid(face.rectTransform, 0f, 0f, 0f, 0f);
                face.gameObject.SetActive(false);
                if (g == _ghostA) _ghostFaceA = face; else _ghostFaceB = face;
                g.gameObject.SetActive(false);
            }
            // Kola giden noktalı yeşim çizgi (4 birim, %46, 8 dolu / 10 boş).
            _aimLine = UiFactory.Rect("AimLine", _top);
            _aimLine.anchorMin = _aimLine.anchorMax = new Vector2(0f, 1f);
            _aimLine.pivot = new Vector2(0.5f, 1f);
            for (int k = 0; k < 80; k++)
            {
                var dot = UiFactory.Image("D" + k, _aimLine, null, GlassArt.A(GlassArt.Jade, 0.46f));
                dot.raycastTarget = false;
                var r = dot.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
                r.pivot = new Vector2(0.5f, 1f);
                r.sizeDelta = new Vector2(4f, 8f);
                r.anchoredPosition = new Vector2(0f, -k * 18f);
            }
            _aimLine.gameObject.SetActive(false);

            _handle = At("Handle", _top, 540f, 384f, 228f, 128f);
            UiFactory.Stretch(Art("Face", _handle, "Rail_Handle").rectTransform);
            _pairHi = Mid(UiFactory.Rect("PairHi", _handle), 0f, 30f, 56f, 56f);
            _pairLo = Mid(UiFactory.Rect("PairLo", _handle), 0f, -30f, 56f, 56f);
            UiFactory.Stretch(GlassArt.Pic("Face", _pairHi, null, Color.white).rectTransform);
            UiFactory.Stretch(GlassArt.Pic("Face", _pairLo, null, Color.white).rectTransform);
            _blocked = (RectTransform)Art("Blocked", _handle, "Aim_Blocked").transform;
            Mid(_blocked, 0f, 0f, 76f, 76f);
            _blocked.gameObject.SetActive(false);
        }

        private void RefreshRail()
        {
            bool has = _st.PairIndex < _lv.Pairs.Count;
            _handle.gameObject.SetActive(has);
            if (has)
            {
                string p = _lv.Pairs[_st.PairIndex];
                _pairLo.GetChild(0).GetComponent<Image>().sprite = GlassArt.Stone(p[0]);
                _pairHi.GetChild(0).GetComponent<Image>().sprite = GlassArt.Stone(p[1]);
                _pairLo.localScale = _pairHi.localScale = Vector3.one;
            }
            bool next = _st.PairIndex + 1 < _lv.Pairs.Count;
            _nextLo.gameObject.SetActive(next); _nextHi.gameObject.SetActive(next);
            if (next)
            {
                string p = _lv.Pairs[_st.PairIndex + 1];
                _nextLo.GetChild(0).GetComponent<Image>().sprite = GlassArt.Stone(p[0]);
                _nextHi.GetChild(0).GetComponent<Image>().sprite = GlassArt.Stone(p[1]);
            }
            SetHandle(_handleCol, true);
        }

        private void SetHandle(int col, bool snap)
        {
            _handleCol = Mathf.Clamp(col, 0, W - 1);
            if (snap) _handleX = ColX(_handleCol);
            PlaceHandle(-384f);
        }

        /// <summary>Kol kabuğu [150, 930] içinde kalır; taşlar gerçek sütun merkezini izler (V1.1 P1.1).</summary>
        private void PlaceHandle(float y)
        {
            SetPodHidden(_handle.gameObject.activeSelf && _handleX < ColX(2) - P * 0.5f); // kutu solda: kol 1–2. sütunda söner
            float shell = Mathf.Clamp(_handleX, 150f, 930f);
            _handle.anchoredPosition = new Vector2(shell, y);
            float dx = _handleX - shell;
            _pairHi.anchoredPosition = new Vector2(dx, 30f);
            _pairLo.anchoredPosition = new Vector2(dx, -30f);
        }

        private void ShowGhost(int col)
        {
            int land = col >= 0 ? GlassRules.DropLanding(_st.Board, col) : -1;
            bool aiming = col >= 0 && _st.PairIndex < _lv.Pairs.Count;
            bool on = land >= 0 && aiming;
            _blocked.gameObject.SetActive(aiming && land < 0);
            if (!aiming && ReadyOutlines()) { ShowAimPreview(-1, -1); ShowReady(); return; } // L01 hazır çizgileri kalır
            _ghostA.gameObject.SetActive(on); _ghostB.gameObject.SetActive(on);
            ShowAimPreview(on ? col : -1, land);
            // Nişan alırken kelebek silüeti 90 ms'de söner, üst kılavuzlar %12'ye çıkar.
            SetAimLook(aiming);
            if (!on) return;
            _ghostA.anchoredPosition = CellPos(land);
            _ghostB.anchoredPosition = CellPos(land + W);
            _ghostA.SetAsLastSibling(); _ghostB.SetAsLastSibling();
            _aimLine.SetAsLastSibling();
            _pod.SetAsLastSibling();
            _handle.SetAsLastSibling(); // ChatGPT: etkin kol her zaman sıradaki kutusunun üstünde
        }

        // ---- Tahta ----------------------------------------------------------------------------------------------------------
        private Image _watermark, _plinth, _select;
        private bool _watermarkArt = true;
        private RectTransform _boardHit;
        private bool _aimLook;

        private void BuildBoard()
        {
            _wellLayer = Layer("Wells");
            for (int i = 0; i < N; i++)
            {
                var w = Art("Well" + i, _wellLayer, "Cell_Well");
                w.rectTransform.anchorMin = w.rectTransform.anchorMax = new Vector2(0f, 1f);
                w.rectTransform.anchoredPosition = CellPos(i);
                _wells[i] = w;
            }
            _plinth = Art("Plinth", _top, "Board_Plinth");
            Place(_plinth.rectTransform, OX + W * P * 0.5f, 1580f + 6f, W * P, 12f);
            _watermark = Art("Butterfly", _top, "Butterfly_Watermark");
            Place(_watermark.rectTransform, 540f, 712f, 300f, 243.37f);
            _frameUnder = Layer("FramesUnder");
            _stoneLayer = Layer("Stones");
            _frameOver = Layer("FramesOver");
            _fx = Layer("Fx");
            _select = GlassArt.Box("Select", _top, GlassArt.Gold, 0.18f * P, 7f);
            _select.rectTransform.anchorMin = _select.rectTransform.anchorMax = new Vector2(0f, 1f);
            _select.rectTransform.sizeDelta = new Vector2(P, P);
            _select.gameObject.SetActive(false);
            _boardHit = Box("BoardHit", _top, OX, OY, W * P, H * P);
            var hit = _boardHit.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            var ptr = _boardHit.gameObject.AddComponent<GlassPointer>();
            ptr.Down = BoardDown; ptr.Drag = BoardDrag; ptr.Up = BoardUp;
        }

        private RectTransform Layer(string name)
        {
            var rt = UiFactory.Rect(name, _top);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f); rt.sizeDelta = new Vector2(1080f, 1920f); rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        /// <summary>L1–5: alttaki 5 satır kaideye oturur, üst satırlar yalnız %3 kılavuz + kelebek silüeti (tasarım F2, sanat README).</summary>
        private bool Grounded => _lv.Id <= 5;

        private void PaintWells()
        {
            for (int i = 0; i < N; i++)
            {
                bool guide = IsGuide(i);
                var w = _wells[i];
                w.sprite = GlassArt.Sheet(guide ? "Cell_Guide" : "Cell_Well");
                w.rectTransform.sizeDelta = Vector2.one * (guide ? 124f : 119.04f) * K;
                w.color = guide ? GlassArt.A(GlassArt.Jade, _aimLook ? 0.12f : 0.03f) * new Color(1f, 1f, 1f, 1f) : Color.white;
                if (guide) w.color = new Color(GlassArt.Jade.r, GlassArt.Jade.g, GlassArt.Jade.b, _aimLook ? 0.12f : 0.03f) * 6f; // kılavuz beyaz maske: yeşime boyanır
            }
            _plinth.gameObject.SetActive(Grounded);
            if (Grounded)
            {
                float y = OY + H * P; // alt kenar (1580)
                Place(_plinth.rectTransform, OX + W * P * 0.5f, y + 6f, W * P, 12f);
            }
            _watermark.gameObject.SetActive(Grounded && _watermarkArt);
            _watermark.color = new Color(GlassArt.Jade.r, GlassArt.Jade.g, GlassArt.Jade.b, 0.05f);
            Place(_watermark.rectTransform, 540f, OY + 2f * P, 300f * K, 243.37f * K);
        }

        /// <summary>L1–5 üst satırlarda boş ve işaretsiz hücre yalnız kılavuzdur; dolu ya da çerçeveli hücre gerçek kuyu alır.</summary>
        private bool IsGuide(int i) => Grounded && GlassRules.Y(i) > 5 && (_st == null || _st.Board[i] == '.' && !_st.Frame[i] && !_st.Ice[i]);

        private float _aimT;

        private void SetAimLook(bool aiming)
        {
            if (aiming == _aimLook) return;
            _aimLook = aiming;
            float from = _aimT, to = aiming ? 1f : 0f;
            T(0f, 0.09f, p =>
            {
                _aimT = Mathf.Lerp(from, to, p);
                _watermark.color = new Color(GlassArt.Jade.r, GlassArt.Jade.g, GlassArt.Jade.b, 0.05f * (1f - _aimT));
                for (int i = 0; i < N; i++)
                    if (IsGuide(i))
                        _wells[i].color = new Color(GlassArt.Jade.r, GlassArt.Jade.g, GlassArt.Jade.b, Mathf.Lerp(0.03f, 0.12f, _aimT) * 6f);
            }, null, "aim");
        }

        private StoneView MakeStone(int i, char kind, char origin)
        {
            var v = new StoneView { Kind = kind, Origin = origin };
            v.Rt = UiFactory.Rect("S" + i, _stoneLayer);
            v.Rt.anchorMin = v.Rt.anchorMax = new Vector2(0f, 1f);
            v.Rt.sizeDelta = new Vector2(P, P);
            v.Rt.anchoredPosition = CellPos(i);
            v.Body = Mid(UiFactory.Rect("Body", v.Rt), 0f, 0f, P, P);
            if (GlassRules.IsCrate(kind)) { v.Tile = MakeCrate(v.Body, kind, 0.96f * P); return v; }
            if (GlassRules.IsCrate(kind))
            {
                v.Tile = GlassArt.Box("Crate", v.Body, kind == 'W' ? GlassArt.Hex(0xC08A55) : GlassArt.Hex(0x8C9AA3), 0.14f * P);
                Mid(v.Tile.rectTransform, 0f, 0f, 0.94f * P, 0.94f * P);
                for (int k = -1; k <= 1; k++)
                {
                    var plank = GlassArt.Box("Plank", v.Tile.transform, GlassArt.A(Color.black, 0.12f), 3f);
                    Mid(plank.rectTransform, 0f, k * 30f, 0.8f * P, 5f);
                }
                return v;
            }
            // Asıl beyaz karo (DropRef/tile_empty) 0.96p, taş yüzü 0.82p (çerçeve altında 0.74p).
            v.Tile = GlassArt.Pic("Tile", v.Body, GlassArt.Tile(), Color.white);
            v.Tile.preserveAspect = false;
            Mid(v.Tile.rectTransform, 0f, -0.02f * P, 0.96f * P * (164f / 148f), 0.96f * P * (172f / 152f));
            char face = GlassRules.IsSpecial(kind) ? (origin != '\0' ? origin : _lv.Palette[0]) : kind;
            v.Face = GlassArt.Pic("Face", v.Body, GlassArt.Stone(face), Color.white);
            Mid(v.Face.rectTransform, 0f, 0f, 0.82f * P, 0.82f * P);
            if (GlassRules.IsSpecial(kind)) DecorateSpecial(v, kind);
            return v;
        }

        private void DecorateSpecial(StoneView v, char kind)
        {
            v.Halo = GlassArt.Pic("Halo", v.Body, GlassArt.Glow(), GlassArt.A(Color.white, 0.75f));
            Mid(v.Halo.rectTransform, 0f, 0f, 1.25f * P, 1.25f * P);
            v.Halo.transform.SetSiblingIndex(v.Face.transform.GetSiblingIndex());
            switch (kind)
            {
                case 'H':
                case 'V':
                    v.Icon = GlassArt.Pic("Icon", v.Body, GlassArt.Sheet("Tray_Rocket"), Color.white);
                    Mid(v.Icon.rectTransform, 0f, 0f, 0.76f * P, 0.53f * P);
                    Contour(v.Icon);
                    v.Icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, kind == 'H' ? 0f : 90f);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        var ar = GlassArt.Pic("Arrow", v.Body, GlassArt.Tooth(), GlassArt.A(Color.white, 0.95f));
                        ar.preserveAspect = false;
                        Mid(ar.rectTransform, 0f, 0f, 22f, 16f);
                        float ang = kind == 'H' ? (k < 0 ? -90f : 90f) : (k < 0 ? 0f : 180f);
                        ar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ang);
                        ar.rectTransform.anchoredPosition = kind == 'H' ? new Vector2(k * 0.45f * P, 0f) : new Vector2(0f, k * 0.45f * P);
                    }
                    break;
                case 'O':
                    v.Icon = GlassArt.Pic("Icon", v.Body, GlassArt.Sheet("Icon_Bomb"), Color.white);
                    v.Icon.preserveAspect = true;
                    Mid(v.Icon.rectTransform, 0f, -2f, 0.70f * P, 0.70f * P);
                    Contour(v.Icon);
                    break;
                default:
                    v.Icon = GlassArt.Pic("Icon", v.Body, GlassArt.HueRing(), Color.white);
                    Mid(v.Icon.rectTransform, 0f, 0f, 0.86f * P, 0.86f * P);
                    var core = GlassArt.Pic("Core", v.Body, GlassArt.Sheet("FX_GlassSparkle"), Color.white);
                    Mid(core.rectTransform, 0f, 0f, 0.36f * P, 0.5f * P);
                    break;
            }
        }

        /// <summary>Mor taş üstünde kaybolmasın: 3 birim #0B3544 %68 kontur (V1.1 P1.2).</summary>
        private static void Contour(Image img)
        {
            var o = img.gameObject.AddComponent<Outline>();
            o.effectColor = GlassArt.Hex(0x0B3544, 0.68f);
            o.effectDistance = new Vector2(3f, -3f);
            var o2 = img.gameObject.AddComponent<Outline>();
            o2.effectColor = GlassArt.Hex(0x0B3544, 0.68f);
            o2.effectDistance = new Vector2(-3f, 3f);
        }

        private void SizeStone(int i)
        {
            var v = _sv[i];
            if (v == null || v.Face == null) return;
            bool opened = Opened(i);
            bool framed = _st.Frame[i] || opened;
            v.Face.rectTransform.sizeDelta = Vector2.one * (framed ? 0.74f : 0.82f) * P;
            // Açılmış pencerede beyaz karo camı örtmez; taş yüzü cam üstünde durur (V1.1.1 P0-02).
            if (v.Tile) v.Tile.enabled = !opened;
        }

        /// <summary>Kırılarak açılmış ve camı kalıcı olarak boyanmış hücre.</summary>
        private bool Opened(int i) => _st.Inks.ContainsKey(i);

        /// <summary>Çerçeve ayrım halkası yalnız içinde taş varken görünür.</summary>
        private void SyncFrames()
        {
            for (int i = 0; i < N; i++)
            {
                var f = _fv[i];
                if (f == null || !f.Sep) continue;
                f.Sep.enabled = _sv[i] != null && (_st.Frame[i] || Opened(i));
            }
        }

        /// <summary>Açık pencereyi animasyonsuz son haliyle kurar (yeniden kurma, geri alma).</summary>
        private void SetOpenNow(FrameView f, char ink)
        {
            f.Open = true;
            f.Closed.gameObject.SetActive(false);
            f.Glint.gameObject.SetActive(false);
            f.OpenRim.color = Color.white;
            f.Strip.gameObject.SetActive(true);
            f.Strip.color = GlassArt.GlassTone(ink);
            f.Glass.gameObject.SetActive(true);
            f.Glass.color = Color.white;
            f.Check.gameObject.SetActive(true);
            f.Check.rectTransform.localScale = Vector3.one;
        }

        private FrameView MakeFrame(int i)
        {
            var f = new FrameView();
            f.Under = UiFactory.Rect("F" + i, _frameUnder);
            f.Under.anchorMin = f.Under.anchorMax = new Vector2(0f, 1f);
            f.Under.sizeDelta = new Vector2(P, P);
            f.Under.anchoredPosition = CellPos(i);
            f.Strip = GlassArt.Box("Strip", f.Under, Color.clear, 0.12f * P);
            Mid(f.Strip.rectTransform, 0f, 0f, 0.86f * P, 0.86f * P);
            f.Glass = Art("Glass", f.Under, "Frame_Glass", GlassArt.A(Color.white, 0f));
            Mid(f.Glass.rectTransform, 0f, 0f, 108f * K, 108f * K);
            f.Strip.gameObject.SetActive(false);
            f.Glass.gameObject.SetActive(false);

            f.Over = UiFactory.Rect("FO" + i, _frameOver);
            f.Over.anchorMin = f.Over.anchorMax = new Vector2(0f, 1f);
            f.Over.sizeDelta = new Vector2(P, P);
            f.Over.anchoredPosition = CellPos(i);
            f.OpenRim = Art("OpenRim", f.Over, "Frame_OpenRim", GlassArt.A(Color.white, 0f));
            Mid(f.OpenRim.rectTransform, 0f, 0f, 0.94f * P, 0.94f * P);
            // Taş yüzü (0.74p) ile çerçeve arasında 0.04p koyu deniz yeşili ayrım (sarı taş çerçeveyi gizlemesin).
            f.Sep = GlassArt.Box("Sep", f.Over, GlassArt.Hex(0x343434), 0.16f * P, 0.04f * P);
            Mid(f.Sep.rectTransform, 0f, 0f, 0.82f * P, 0.82f * P);
            f.Closed = Art("Closed", f.Over, "Frame_Closed");
            Mid(f.Closed.rectTransform, 0f, 0f, 0.94f * P, 0.94f * P);
            f.Glint = GlassArt.Pic("Glint", f.Over, GlassArt.Sheet("FX_GoldGlint"), GlassArt.A(Color.white, 0f));
            Mid(f.Glint.rectTransform, 0f, 0f, 80f * K, 42.5f * K);
            // Onay: 0.24p koyu yeşim disk üstünde 0.18p, sol üstten 0.136p (V1.1 P1.2).
            float off = -0.5f * P + 0.136f * P;
            f.Check = GlassArt.Pic("CheckDisc", f.Over, GlassArt.Disc(), GlassArt.Hex(0x343434));
            Mid(f.Check.rectTransform, off, -off, 0.24f * P, 0.24f * P);
            var ck = Art("Check", f.Check.transform, "HUD_GoalCheck");
            Mid(ck.rectTransform, 0f, 0f, 0.18f * P * 1.17f, 0.18f * P);
            f.Check.gameObject.SetActive(false);
            return f;
        }

        /// <summary>Durumdan bütün tahtayı yeniden kurar (başlangıç, geri alma).</summary>
        private void Rebuild()
        {
            KillChildren(_stoneLayer);
            KillChildren(_frameUnder);
            KillChildren(_frameOver);
            KillChildren(_fx);
            KillChildren(_fly);
            for (int i = 0; i < N; i++)
            {
                _sv[i] = null; _fv[i] = null; _ice[i] = null;
                if (_st.Frame[i] || Opened(i)) _fv[i] = MakeFrame(i);
                if (Opened(i)) SetOpenNow(_fv[i], _st.Inks[i]);
                char c = _st.Board[i];
                if (c != '.') _sv[i] = MakeStone(i, c, _st.Origin[i]);
                if (_st.Ice[i])
                {
                    _ice[i] = MakeFrost(_frameOver, "Ice" + i, 0.98f * P);
                    _ice[i].rectTransform.anchorMin = _ice[i].rectTransform.anchorMax = new Vector2(0f, 1f);
                    _ice[i].rectTransform.anchoredPosition = CellPos(i);
                }
                SizeStone(i);
            }
            SyncFrames();
            _select.gameObject.SetActive(false);
            _selected = -1;
            _aimLook = true; SetAimLook(false);
            RefreshRail();
            RefreshHud(false);
            RefreshTray();
            PaintWells();
            UpdateLesson();
            ShowReady();
        }

        private void RefreshHud(bool live)
        {
            SetMovesLook();
            if (!live) foreach (var g in _goals) SetGoalCount(g, GoalLeft(g.kind)); // canlıyken sayaçları uçan parçalar düşürür
            float to = PlayFill();
            if (live) { float from = _fill; T(0f, 0.22f, q => SetStarFill(Mathf.Lerp(from, to, GlassArt.EO(q))), null, "fill"); }
            else SetStarFill(to);
        }

        /// <summary>V1.1 P0.2: oyun sırasında dolgu = (V − R) / 3V; V = başlangıç çerçeveleri + istenen renk sayısı. Yıldız yanmaz.</summary>
        private float PlayFill()
        {
            int v = _lv.Frames.Count + (_lv.Color != '\0' ? _lv.ColorCount : 0);
            if (v <= 0) { Debug.LogWarning("[Glass] hedefsiz bölüm: " + _lv.Id); return 0f; }
            int r = 0;
            for (int i = 0; i < N; i++) if (_st.Frame[i]) r++;
            r = Mathf.Clamp(r + (_lv.Color != '\0' ? Mathf.Max(0, _st.ColorLeft) : 0), 0, v);
            return (v - r) / (3f * v);
        }

        /// <summary>Zaferde yıldız = 1 + [U ≤ M−1] + [U ≤ M−2]; U = harcanan hamle, M = bölümün hamle bütçesi.</summary>
        private int EarnedStars() => 1 + (_st.MovesUsed <= _lv.Moves - 1 ? 1 : 0) + (_st.MovesUsed <= _lv.Moves - 2 ? 1 : 0);

        private bool _starsLit;

        private int GoalLeft(char kind)
        {
            int n = 0;
            switch (kind)
            {
                case 'F': for (int i = 0; i < N; i++) if (_st.Frame[i]) n++; return n;
                case 'K': return _st.ColorLeft;
                case 'I': for (int i = 0; i < N; i++) if (_st.Ice[i]) n++; return n;
                default:
                    for (int i = 0; i < N; i++) { char c = _st.Board[i]; if (GlassRules.IsCrate(c)) n++; }
                    return n;
            }
        }

        private float Progress() => _startCost <= 0 ? 1f : 1f - GlassRules.Units(_st, _lv) / (float)_startCost;

        private float _fill;
        private void SetStarFill(float f)
        {
            _fill = Mathf.Clamp01(f);
            _starMask.sizeDelta = new Vector2(862f * _fill, 22f);
            float[] at = { (377f - 86f) / 872f, (667f - 86f) / 872f, 0.999f };
            for (int k = 0; k < 3; k++)
            {
                bool on = _starsLit && _fill >= at[k] - 0.002f;
                var spr = GlassArt.Sheet(on ? "Star_Filled" : "Star_Empty");
                if (_stars[k].sprite != spr)
                {
                    _stars[k].sprite = spr;
                    if (on) { Pop(_stars[k].rectTransform, 1.35f, 0.26f); Sound?.Invoke("star-gain", k * 2f, 0.8f); Sparkle(new Vector2(_stars[k].rectTransform.anchoredPosition.x, _stars[k].rectTransform.anchoredPosition.y), 4, _top); }
                }
            }
        }

        // ---- Tepsi ----------------------------------------------------------------------------------------------------------
        private RectTransform _trayTut, _trayNormal;
        private Text _cue, _cueRight;
        private readonly RectTransform[] _sockets = new RectTransform[2];
        private readonly Image[] _socketRockets = new Image[2];
        private readonly Image[] _lenses = new Image[3];
        private bool TrayOn => _lv.Id >= 7;

        private void BuildTray()
        {
            float y0 = 1600f - (1920f - 320f); // _bottom kutusu 1600..1920 (alt kenara yaslı)
            var tray = Box("Tray", _bottom, 36f, y0, 1008f, 296f);
            var sh = GlassArt.Shadow("Shadow", tray, GlassArt.A(GlassArt.Text, 0.16f), 50f);
            UiFactory.Stretch(sh.rectTransform, -16f, -16f, -8f, -24f);
            UiFactory.Stretch(Art("Case", tray, "Tray_Tutorial").rectTransform);

            _trayTut = UiFactory.Stretch(UiFactory.Rect("Tutorial", tray));
            _cue = GlassArt.Label("Cue", _trayTut, "", 44, GlassArt.Ivory);
            _cue.textWrappingMode = TextWrappingModes.Normal;
            Mid(_cue.rectTransform, 0f, 0f, 880f, 120f);

            _trayNormal = UiFactory.Stretch(UiFactory.Rect("Normal", tray));
            // Tepsi yereli: tasarım x − 36, y − 1600.
            for (int k = 0; k < 2; k++)
            {
                float cx = (k == 0 ? 142f : 318f) - 36f, cy = 1710f - 1600f;
                var s = Box("Socket" + k, _trayNormal, cx - 75f, cy - 75f, 150f, 150f);
                UiFactory.Stretch(Art("Socket", s, "Tray_Socket").rectTransform);
                _socketRockets[k] = Art("Rocket", s, "Tray_Rocket");
                Mid(_socketRockets[k].rectTransform, 0f, 0f, 112f, 78f);
                var hit = s.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0);
                int kk = k;
                var press = s.gameObject.AddComponent<GlassPress>();
                press.Target = (RectTransform)_socketRockets[k].transform;
                press.Click = () => TrayTap(kk);
                _sockets[k] = s;
            }
            for (int k = 0; k < 3; k++)
            {
                _lenses[k] = Art("Lens" + k, _trayNormal, "Chain_Off");
                Place(_lenses[k].rectTransform, 162f + k * 68f - 36f, 1838f - 1600f, 52f, 22f);
            }
            var div = Art("Divider", _trayNormal, "Tray_Divider");
            Place(div.rectTransform, 428f - 36f, 1646f - 1600f + 102f, 2f, 204f);
            _cueRight = GlassArt.Label("Lesson", _trayNormal, "", 36, GlassArt.Ivory);
            _cueRight.textWrappingMode = TextWrappingModes.Normal;
            Place(_cueRight.rectTransform, 452f + 278f - 36f, 1676f + 72f - 1600f, 556f, 144f);
        }

        private string Lesson(int id) => id switch
        {
            1 => Loc.T("sb.lesson.01"), 2 => Loc.T("sb.lesson.02"), 3 => Loc.T("sb.lesson.03"), 4 => Loc.T("sb.lesson.04"),
            5 => Loc.T("sb.lesson.05"), 7 => Loc.T("sb.lesson.07"), _ => "",
        };

        private void RefreshTray()
        {
            bool normal = TrayOn;
            _trayTut.gameObject.SetActive(!normal);
            _trayNormal.gameObject.SetActive(normal);
            for (int k = 0; k < 2; k++)
            {
                bool full = k < _st.TrayRockets;
                _socketRockets[k].gameObject.SetActive(full);
            }
            bool capped = _st.TrayRockets >= 2;
            for (int k = 0; k < 3; k++)
                _lenses[k].sprite = GlassArt.Sheet(!capped && k < _st.TrayChain ? "Chain_On" : "Chain_Off");
            RefreshRibbon(true);
        }

        // ---- Yükleme --------------------------------------------------------------------------------------------------------
        private void Load(int id)
        {
            _lv = Level(id) ?? Levels[0];
            GlassArt.Chapter = ChapterOf(_lv.Id);
            if (_watermark)
            {
                var wm = OptionalArt(ChapterOf(_lv.Id) == 1 ? "Glasshouse_Watermark" : "Butterfly_Watermark");
                _watermarkArt = wm != null;
                if (wm != null) _watermark.sprite = wm;
            }
            _st = GlassState.Start(_lv);
            _startCost = GlassRules.Units(_st, _lv);
            _safe = _st.Clone();
            _ribbonSlotShown = -1;
            _ribbonMissShown = false;
            _repairTip = null;
            _undo.Clear();
            _hist.Clear();
            _over = false;
            _busy = false;
            _handleCol = 3;
            _starsLit = false;
            ResetLessons();
            BuildGoals();
            PaintWells();
            Rebuild();
            _idle = 0f;
            _hintShown = 0;
            AnBegin(_anOrigin);
            _anOrigin = "retry";
            AnReady(0f);
        }

        /// <summary>Sonraki Load'un seçim kaynağı (liste satırı direct, Devam ile sonraki bölüm button, yeniden deneme retry).</summary>
        internal string _anOrigin = "direct";

        private void Update()
        {
            Tick(Time.unscaledDeltaTime);
        }
    }

    internal static class GlassExt
    {
        public static T Let<T>(this T o, Action<T> f) { f(o); return o; }
    }

    /// <summary>Basma/sürükleme olaylarını sahneye iletir.</summary>
    public sealed class GlassPointer : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public Action<PointerEventData> Down, Drag, Up;
        public void OnPointerDown(PointerEventData e) => Down?.Invoke(e);
        public void OnDrag(PointerEventData e) => Drag?.Invoke(e);
        public void OnPointerUp(PointerEventData e) => Up?.Invoke(e);
    }

    /// <summary>Tasarım F4 ortak basış: 0.955 ve 4 birim aşağı (65 ms O), bırakınca 130 ms P yayı.</summary>
    public sealed class GlassPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
    {
        public RectTransform Target;
        public Action Click;
        private bool _down;
        private float _t, _from = 1f, _k = 1f;
        private Vector2 _base;
        private bool _hasBase;

        public void OnPointerDown(PointerEventData e) { Set(true); }
        public void OnPointerUp(PointerEventData e) { Set(false); }
        public void OnPointerExit(PointerEventData e) { if (_down) Set(false); }
        public void OnPointerClick(PointerEventData e) { Click?.Invoke(); }

        private void Set(bool down)
        {
            if (!_hasBase && Target) { _base = Target.anchoredPosition; _hasBase = true; }
            _down = down; _t = 0f; _from = _k;
        }

        private void Update()
        {
            if (!Target || !_hasBase) return;
            _t += Time.unscaledDeltaTime;
            float d = _down ? 0.065f : 0.13f;
            float e = _down ? GlassArt.EO(_t / d) : GlassArt.EP(_t / d);
            float target = _down ? 0f : 1f;
            _k = Mathf.LerpUnclamped(_from, target, e);
            float s = Mathf.LerpUnclamped(0.955f, 1f, _k);
            Target.localScale = new Vector3(s, s, 1f);
            Target.anchoredPosition = _base + new Vector2(0f, -4f * (1f - _k));
        }
    }
}
