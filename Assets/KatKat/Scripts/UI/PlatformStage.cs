using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-13 platform + eşleştirme hibrit prototipi, P01 Böcek Sürüsü (kullanıcı: "oyunu platform oyununa dönüştüreceğiz. Hybrit
    /// olacak ... dikey yaparız"; GDD: Logs/oyun_yazarligi/platform_hibrit_gdd_ozet.md). Yalnız Test listesinde.
    /// <para>Dünya yandan görünüm, birim = 1080 px genişlikli maketin pikseli, y yukarı, yürüme çizgisi y = 0. Görseller
    /// Resources/Platform/P01 (ChatGPT, çıpalar docs/varliklar/platform/parca/CIPALAR.md). Platform kipinde sahne tam ekran; bulmaca
    /// kipinde tahtanın altındaki kartta geniş açılı canlı önizleme (silah hayaleti bulmaca ilerledikçe dolar).</para>
    /// <para>Akış: işçi soldan yürür, böcekler sağdan gelir, işçi durur → silah yuvasına dokun → bulmaca → çözülünce sahne geri
    /// büyür, silah kurulur, 14/22/30 atış (5 isabet garanti, kan yok; vurulan böcek duman çıkarıp kaçar) → işçi sevinir, yürüyüp
    /// çıkar → bitti.</para>
    /// </summary>
    public sealed partial class PlatformStage : MonoBehaviour, IPointerClickHandler
    {
        private const string Dir = "Platform/P01/";
        private const int WorkerLayer = 23;
        private static readonly Vector3 RigOrigin = new Vector3(0f, -3200f, 0f);

        // Dünya yerleşimi (maket 1080 × 2340: yürüme çizgisi 1650, silah yuvası 900, böcekler sağda).
        private const float C = 1400f;               // silah yuvasının x'i; tam ekran kamera merkezi
        private const float WorkerStop = C - 340f;
        private const float WorkerStart = C - 820f;
        private const float WorkerH = 300f;          // işçinin dünya boyu
        private const float SocketY = 720f;          // yuva üst yüzü
        private const float LedgeW = 520f;
        private const float BaseW = 220f;
        private const float BugW = 150f;
        private const float GroundTileW = 1100f;
        private const float GroundWalk = 0.262f;     // zemin dokusunda yürüme çizgisi (üstten)
        private const float FullGround = 0.295f;     // tam ekranda yürüme çizgisinin alttan oranı
        private const float StripBandLo = -170f, StripBandHi = 900f;
        private const float StripWalk = 200f, StripZoom = 0.66f; // bulmacada sahne biraz uzak: yuvadaki silah bilgi şeridinin altında kalmaz

        public System.Action<string, float, float> Sound;
        public System.Action Haptic;
        public System.Func<float> Progress;
        public System.Action PuzzleOpened;
        /// <summary>Bulmaca kipinde sahnenin oturduğu kutu (HUD kökü yerel koordinatı) ve sıra çapası (sahne bunun hemen üstünde).</summary>
        public System.Func<Rect?> StripRect;
        public System.Func<RectTransform> SiblingAnchor;

        private enum Mode { Intro, WaitTap, ToPuzzle, Puzzle, ToPlatform, Assemble, Fire, Cheer, Exit, Done }
        private Mode _mode;
        private float _t;           // kipteki süre
        private float _time;        // genel süre
        private System.Action _onDone;
        private int _shotTotal;

        private RectTransform _parent, _view, _world, _bgLayer;
        private Image _block;
        private float _blend;       // 0 tam ekran, 1 bulmaca kartı
        private float _camX = C;

        private RectTransform _ledge, _ghost, _base, _barrel, _glow, _tap;
        private Image _ghostBase, _ghostBarrel, _glowImg, _muzzle;
        private TMPro.TextMeshProUGUI _tapText;
        private float _dt;
        private float _barrelAngle, _recoil;

        private sealed class Bug
        {
            public RectTransform Root, Body, Wing;
            public Image BodyImg, WingImg;
            public Vector2 Home, Pos, From;
            public float Phase, Hit = -1f, Flash;
            public bool Gone;
        }
        private readonly List<Bug> _bugs = new List<Bug>();

        private sealed class Shot { public RectTransform Rt; public Vector2 P, V; public Bug Target; public float Life; }
        private readonly List<Shot> _shots = new List<Shot>();
        private readonly List<(RectTransform rt, Image img, float t, Vector2 v)> _puffs = new List<(RectTransform, Image, float, Vector2)>();
        private List<int> _plan;    // atış planı: -1 ıska, i: i. böceğe isabet
        private int _planAt;
        private float _shotT;
        private readonly System.Random _rng = new System.Random();

        private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();

        // İşçi (3D model RenderTexture'a; HudView.DropWorker ile aynı yöntem, yandan görünüş).
        private GameObject _rig;
        private Camera _wCam;
        private RenderTexture _wRt;
        private RawImage _wView;
        private Transform _wRoot, _wModel, _wHips;
        private readonly List<Transform> _wFeet = new List<Transform>();
        private Vector3 _wHips0;
        private Material _wMat;
        private readonly Dictionary<string, AnimationClip> _clips = new Dictionary<string, AnimationClip>();
        private string _clip;
        private float _clipT;
        private float _workerX = WorkerStart;
        private string _workerAnim = "walk";

        // ---- Kurulum ---------------------------------------------------------------------------------------------------

        /// <summary>Sahneyi kurar (HUD kökünün altında, tam ekran) ve giriş sahnesini başlatır.</summary>
        public static PlatformStage Create(RectTransform hudRoot)
        {
            var rt = UiFactory.Rect("PlatformStage", hudRoot);
            var st = rt.gameObject.AddComponent<PlatformStage>();
            st.Build(hudRoot, rt);
            return st;
        }

        private Sprite Spr(string name)
        {
            if (_sprites.TryGetValue(name, out var s)) return s;
            var tex = Resources.Load<Texture2D>(name.Contains("/") ? "Platform/" + name : Dir + name);
            if (tex != null) tex.wrapMode = TextureWrapMode.Clamp; // tekrar kipinde üst kenar alt satırı örnekler (zeminde ince çizgi)
            s = tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
            _sprites[name] = s;
            return s;
        }

        private RectTransform Pic(string name, RectTransform parent, string sprite, float w, Vector2 pivot, out Image img)
        {
            var s = Spr(sprite);
            img = UiFactory.Image(name, parent, s, Color.white);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = pivot;
            float h = s != null ? w * s.rect.height / s.rect.width : w;
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        private RectTransform Pic(string name, RectTransform parent, string sprite, float w, Vector2 pivot) => Pic(name, parent, sprite, w, pivot, out _);

        private void Build(RectTransform parent, RectTransform view)
        {
            _parent = parent;
            _view = view;
            _bridge = Obstacle == "bridge";
            _escape = Obstacle == "escape";
            _pieceCount = Mathf.Max(1, BridgePieces);
            view.anchorMin = view.anchorMax = new Vector2(0.5f, 0.5f);
            view.pivot = new Vector2(0.5f, 0.5f);
            _block = view.gameObject.AddComponent<Image>();
            _block.color = new Color(0.07f, 0.06f, 0.13f, 1f); // zemin altı boşluk rengi; dokunuşu tutar (tahtaya geçmez)
            view.gameObject.AddComponent<RectMask2D>();

            _world = UiFactory.Rect("World", view);
            _world.anchorMin = _world.anchorMax = new Vector2(0.5f, 0.5f);
            _world.pivot = Vector2.zero;
            _world.sizeDelta = Vector2.zero;

            // Modüler kit sahnesi (PlatformStage.Kit) verildiyse arka plan ve zemin ondan kurulur.
            _bgLayer = UiFactory.Rect("Bg", _world);
            _bgLayer.anchorMin = _bgLayer.anchorMax = Vector2.zero; _bgLayer.pivot = Vector2.zero; _bgLayer.sizeDelta = Vector2.zero;
            if (Scene != null) BuildKit(Scene);
            else if (_escape) BuildEscape();
            else {
            // Arka plan: yan yana, bir düz bir aynalı (kenarlar birleşir); yavaş kayar (parallaks).
            var bgs = Spr("bg");
            float bgH = 2650f, bgW = bgs != null ? bgH * bgs.rect.width / bgs.rect.height : 1000f;
            for (int i = -4; i <= 4; i++)
            {
                var b = Pic("BgTile", _bgLayer, "bg", bgW, new Vector2(0.5f, 0f));
                b.anchoredPosition = new Vector2(C + i * (bgW - 2f), -800f);
                if ((i & 1) != 0) b.localScale = new Vector3(-1f, 1f, 1f);
            }

            // Zemin: döşenir (kenarı kesintisiz); altında koyu boşluk.
            var gs = Spr("ground");
            float gH = gs != null ? GroundTileW * gs.rect.height / gs.rect.width : 590f;
            var under = UiFactory.Image("Under", _world, null, new Color(0.09f, 0.07f, 0.15f, 1f));
            under.raycastTarget = false;
            var urt = under.rectTransform;
            urt.anchorMin = urt.anchorMax = Vector2.zero; urt.pivot = new Vector2(0.5f, 1f);
            urt.sizeDelta = new Vector2(9000f, 3000f);
            urt.anchoredPosition = new Vector2(C, -(1f - GroundWalk) * gH + 20f);
            for (int i = -5; i <= 6; i++)
            {
                var g = Pic("Ground", _world, "ground", GroundTileW + 1f, new Vector2(0f, 1f - GroundWalk));
                g.anchoredPosition = new Vector2(C - 3000f + i * GroundTileW * 0.999f + 2700f, 0f);
            }
            }

            // Silah çıkıntısı; yuvanın üst merkezi (0.49, 0.18) → (C, SocketY).
            _ledge = Pic("Ledge", _world, "ledge", LedgeW, new Vector2(0.49f, 0.82f));
            _ledge.anchoredPosition = new Vector2(C, SocketY);

            // Yuva ışığı (bulmaca ilerledikçe güçlenir).
            _glowImg = UiFactory.Image("Glow", _world, UiArt.Circle, new Color(0.3f, 1f, 1f, 0f));
            _glowImg.raycastTarget = false;
            _glow = _glowImg.rectTransform;
            _glow.anchorMin = _glow.anchorMax = Vector2.zero; _glow.pivot = new Vector2(0.5f, 0.5f);
            _glow.anchoredPosition = new Vector2(C, SocketY + 40f);
            _glow.sizeDelta = new Vector2(260f, 120f);
            if (_bridge || _escape)
            {
                _ledge.gameObject.SetActive(false);
                _glow.gameObject.SetActive(false); // sağlam güverteyi soldurmasın; köprü hayaleti yeterli
            }

            // Silah: kaide + namlu (çıpalar CIPALAR.md). Önce hayalet, kurulunca gerçek.
            _ghost = UiFactory.Rect("Ghost", _world);
            _ghost.anchorMin = _ghost.anchorMax = Vector2.zero; _ghost.pivot = Vector2.zero; _ghost.sizeDelta = Vector2.zero;
            BuildGun(_ghost, out var gb, out var gbr, out _ghostBase, out _ghostBarrel);
            _base = UiFactory.Rect("Gun", _world);
            _base.anchorMin = _base.anchorMax = Vector2.zero; _base.pivot = Vector2.zero; _base.sizeDelta = Vector2.zero;
            BuildGun(_base, out var rb, out _barrel, out _, out _);
            _muzzle = UiFactory.Image("Muzzle", _barrel, Spr("muzzle"), Color.white);
            _muzzle.raycastTarget = false;
            var mrt = _muzzle.rectTransform;
            mrt.anchorMin = mrt.anchorMax = new Vector2(0.95f, 0.6f);
            mrt.pivot = new Vector2(0.12f, 0.5f);
            var ms = Spr("muzzle");
            mrt.sizeDelta = new Vector2(130f, ms != null ? 130f * ms.rect.height / ms.rect.width : 110f);
            mrt.anchoredPosition = Vector2.zero;
            _muzzle.enabled = false;
            _base.gameObject.SetActive(false);
            if (_bridge || _escape) _ghost.gameObject.SetActive(false);

            // Böcekler: beşi, yuvanın sağ altında.
            var homes = new[] { new Vector2(C + 250f, 600f), new Vector2(C + 420f, 660f), new Vector2(C + 470f, 470f), new Vector2(C + 300f, 400f), new Vector2(C + 430f, 290f) };
            for (int i = 0; i < (_bridge || _escape ? 0 : homes.Length); i++)
            {
                var bug = new Bug { Home = homes[i], Phase = i * 1.37f };
                bug.Root = UiFactory.Rect("Bug", _world);
                bug.Root.anchorMin = bug.Root.anchorMax = Vector2.zero; bug.Root.pivot = Vector2.zero; bug.Root.sizeDelta = Vector2.zero;
                bug.Body = Pic("Body", bug.Root, "bug_body", BugW, new Vector2(0.5f, 0.5f), out bug.BodyImg);
                bug.Body.anchoredPosition = Vector2.zero;
                // Kanat kökü (0.06, 0.78) gövde mafsalına (0.58, 0.11): gövde merkezine göre (+12, +43); aynı pafta ölçeği.
                var ws = Spr("bug_wing"); var bs = Spr("bug_body");
                float wingW = bs != null && ws != null ? BugW * (627f / 837f) : 112f;
                bug.Wing = Pic("Wing", bug.Root, "bug_wing", wingW, new Vector2(0.06f, 0.22f), out bug.WingImg);
                bug.Wing.anchoredPosition = new Vector2((0.58f - 0.5f) * BugW, (0.5f - 0.11f) * bug.Body.sizeDelta.y);
                bug.From = new Vector2(C + 900f + i * 140f, bug.Home.y + 200f);
                bug.Pos = bug.From;
                _bugs.Add(bug);
            }

            // İşçi.
            _wView = UiFactory.Rect("Worker", _world).gameObject.AddComponent<RawImage>();
            _wView.raycastTarget = false;
            var wv = _wView.rectTransform;
            wv.anchorMin = wv.anchorMax = Vector2.zero;
            wv.pivot = new Vector2(0.5f, 0.1f);
            wv.sizeDelta = new Vector2(340f, 420f);

            // Dokun yazısı.
            _tap = UiFactory.Rect("Tap", _world);
            _tap.anchorMin = _tap.anchorMax = Vector2.zero; _tap.pivot = new Vector2(0.5f, 0.5f);
            _tap.sizeDelta = new Vector2(_bridge || _escape ? 1000f : 760f, 120f);
            _tap.anchoredPosition = new Vector2(C, SocketY + 330f);
            _tapText = UiFactory.Title("TapText", _tap, Loc.T(_bridge ? "platform.tap.bridge" : _escape ? "platform.tap.escape" : "platform.tap"), 58, Color.white, new Color(0.02f, 0.25f, 0.3f, 1f));
            _tapText.raycastTarget = false;
            _tapText.alignment = TMPro.TextAlignmentOptions.Center;
            UiFactory.Stretch(_tapText.rectTransform);
            _tap.gameObject.SetActive(false);

            _mode = Mode.Intro;
            _t = 0f;
            Apply();
        }

        /// <summary>Kaide + namlu; kaidenin tabanı yuvada, namlu göbeği kaide mafsalında (namlu %80 ölçek).</summary>
        private void BuildGun(RectTransform root, out RectTransform baseRt, out RectTransform barrel, out Image baseImg, out Image barrelImg)
        {
            baseRt = Pic("Base", root, "gun_base", BaseW, new Vector2(0.5f, 0.02f), out baseImg);
            baseRt.anchoredPosition = new Vector2(C, SocketY - 10f);
            float k = BaseW / 646f;
            barrel = Pic("Barrel", root, "gun_barrel", 860f * k * 0.8f, new Vector2(0.10f, 0.55f), out barrelImg);
            float bh = baseRt.sizeDelta.y;
            barrel.anchoredPosition = new Vector2(C + (0.53f - 0.5f) * BaseW, SocketY - 10f + (0.86f - 0.02f) * bh);
        }

        private Vector2 Hub => _barrel != null ? _barrel.anchoredPosition : new Vector2(C, SocketY + 140f);

        private Vector2 MuzzlePoint
        {
            get
            {
                var sz = _barrel.sizeDelta;
                var local = new Vector2((0.95f - 0.10f) * sz.x, (0.6f - 0.55f) * sz.y);
                float a = _barrelAngle * Mathf.Deg2Rad;
                return Hub + new Vector2(local.x * Mathf.Cos(a) - local.y * Mathf.Sin(a), local.x * Mathf.Sin(a) + local.y * Mathf.Cos(a));
            }
        }

        // ---- Dışarıdan ------------------------------------------------------------------------------------------------

        public bool InPuzzle => _mode == Mode.Puzzle || _mode == Mode.ToPuzzle;

        /// <summary>Bulmaca çözüldü: sahne büyür, silah kurulur, atış, sevinç, çıkış; sonra onDone.</summary>
        public void Win(int shots, System.Action onDone)
        {
            _shotTotal = Mathf.Max(5, shots);
            _onDone = onDone;
            SetMode(Mode.ToPlatform);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (_mode == Mode.WaitTap || (_mode == Mode.Intro && _t > 1.2f)) OpenPuzzle();
        }

        /// <summary>Yakalama: doğrudan bulmaca kipine.</summary>
        public void OpenPuzzle()
        {
            if (_mode == Mode.Puzzle || _mode == Mode.ToPuzzle) return;
            _workerX = StopX;
            foreach (var b in _bugs) b.Pos = b.Home;
            _tap.gameObject.SetActive(false);
            Sound?.Invoke("crystal-chime", 4f, 0.5f);
            SetMode(Mode.ToPuzzle);
        }

        /// <summary>Yakalama: zamanı ileri sar.</summary>
        public void Advance(float seconds)
        {
            for (float s = 0f; s < seconds; s += 1f / 30f) { Step(1f / 30f); Tick?.Invoke(); FlyStep(1f / 30f); }
            if (_wCam != null) _wCam.Render();
        }

        private void SetMode(Mode m) { _mode = m; _t = 0f; }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Step(dt);
            Tick?.Invoke();
            FlyStep(dt);
        }

        // ---- Kasadan çıkan silah parçaları ----------------------------------------------------------------------------

        /// <summary>Her karede (denetleyici: kasa parçası simgeleri ve kırılan kasalar).</summary>
        public System.Action Tick;

        /// <summary>Yuvaya uçmakta olan parça var mı (son parça varmadan silah kurulmaz).</summary>
        public bool PartsFlying => _flights.Count > 0;

        /// <summary>Gelen parça sayısı (yuva ışığı ve hayalet silah bununla dolar).</summary>
        public int PartsArrived { get; private set; }

        private sealed class Flight { public RectTransform Rt; public Vector2 From; public float Size, T; public int Slot; }
        private readonly List<Flight> _flights = new List<Flight>();
        private float _arrivePulse;

        /// <summary>Kırılan kasadan çıkan parça: HUD kökü yerel noktasından yaylı yoldan sahnedeki yuvaya uçar.</summary>
        public void PartFly(Sprite sp, Vector2 fromRoot, float size)
        {
            if (sp == null) { PartsArrived++; return; }
            var img = UiFactory.Image("Part", _parent, sp, Color.white);
            img.raycastTarget = false;
            img.preserveAspect = true;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.one * size;
            rt.SetAsLastSibling();
            var f = new Flight { Rt = rt, From = fromRoot - _parent.rect.center, Size = size, Slot = PartsArrived + _flights.Count };
            _flights.Add(f);
            Sound?.Invoke("crystal-chime", 4f, 0.35f);
            FlyStep(0f);
        }

        private Vector2 SocketRoot()
        {
            var w = _world.TransformPoint(new Vector3(C, SocketY + 70f, 0f));
            return (Vector2)_parent.InverseTransformPoint(w) - _parent.rect.center;
        }

        private void FlyStep(float dt)
        {
            if (_arrivePulse > 0f) _arrivePulse = Mathf.Max(0f, _arrivePulse - dt * 2.2f);
            for (int i = _flights.Count - 1; i >= 0; i--)
            {
                var f = _flights[i];
                f.T += dt / 0.75f;
                float k = Mathf.Clamp01(f.T);
                var to = _bridge ? BridgeRoot(f.Slot) : SocketRoot();
                // Önce yukarı fırlar (kasadan çıkış), sonra yuvaya süzülür.
                var ctrl = new Vector2(Mathf.Lerp(f.From.x, to.x, 0.3f), Mathf.Max(f.From.y, to.y) + 260f);
                float e = k * k * (3f - 2f * k);
                var p = (1f - e) * (1f - e) * f.From + 2f * (1f - e) * e * ctrl + e * e * to;
                f.Rt.anchoredPosition = p;
                float pop = k < 0.15f ? 1f + 0.5f * Mathf.Sin(k / 0.15f * Mathf.PI) : 1f;
                f.Rt.localScale = Vector3.one * pop * Mathf.Lerp(1.25f, 0.55f, e);
                f.Rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(k * Mathf.PI) * 25f);
                if (k >= 1f)
                {
                    Destroy(f.Rt.gameObject);
                    _flights.RemoveAt(i);
                    PartsArrived++;
                    _arrivePulse = 1f;
                    Sound?.Invoke("crate-armor", 5f, 0.5f);
                    Haptic?.Invoke();
                    if (_bridge) BridgeArrive(f.Slot); else Puff(new Vector2(C, SocketY + 60f), 0.8f);
                }
            }
        }

        // ---- Akış ------------------------------------------------------------------------------------------------------

        private void Step(float dt)
        {
            if (_view == null) return;
            _dt = dt;
            _t += dt;
            _time += dt;
            switch (_mode)
            {
                case Mode.Intro:
                {
                    _workerAnim = "walk";
                    _workerX = Mathf.MoveTowards(_workerX, StopX, 260f * dt);
                    foreach (var b in _bugs)
                    {
                        float k = Mathf.Clamp01((_t - 0.4f - b.Phase * 0.15f) / 1.4f);
                        b.Pos = Vector2.Lerp(b.From, b.Home, 1f - (1f - k) * (1f - k));
                    }
                    if (_workerX >= StopX - 0.5f && _t > 2.2f) { SetMode(Mode.WaitTap); _tap.gameObject.SetActive(true); Sound?.Invoke("crystal-chime", 0f, 0.35f); }
                    break;
                }
                case Mode.WaitTap:
                    _workerAnim = "idle";
                    break;
                case Mode.ToPuzzle:
                    _workerAnim = "idle";
                    _blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_t / 0.55f));
                    if (_t >= 0.55f) { SetMode(Mode.Puzzle); _blend = 1f; PuzzleOpened?.Invoke(); }
                    break;
                case Mode.Puzzle:
                    _workerAnim = "idle";
                    break;
                case Mode.ToPlatform:
                    _workerAnim = "idle";
                    _blend = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_t / 0.45f));
                    if (_t >= 0.6f) { _blend = 0f; if (_escape) { EscapeComplete(); SetMode(Mode.Assemble); } else if (_bridge) { BridgeComplete(); SetMode(Mode.Assemble); } else { SetMode(Mode.Assemble); _base.gameObject.SetActive(true); _ghost.gameObject.SetActive(false); } }
                    break;
                case Mode.Assemble:
                    if (_escape) { _workerAnim = "idle"; if (EscapeOpenStep(dt)) SetMode(Mode.Cheer); }
                    else if (_bridge) { _workerAnim = "idle"; if (BridgeBuildStep(dt)) SetMode(Mode.Cheer); }
                    else TickAssemble();
                    break;
                case Mode.Fire:
                    TickFire(dt);
                    break;
                case Mode.Cheer:
                    _workerAnim = "happy";
                    if (_t > 1.5f) SetMode(Mode.Exit);
                    break;
                case Mode.Exit:
                    _workerAnim = "walk";
                    _workerX += 300f * dt;
                    _camX = Mathf.Lerp(C, C + 500f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_t / 2f)));
                    if (_t > 1.9f) { SetMode(Mode.Done); var d = _onDone; _onDone = null; d?.Invoke(); }
                    break;
                case Mode.Done:
                    _workerAnim = "idle";
                    break;
            }
            TickBugs(dt);
            TickShots(dt);
            TickPuffs(dt);
            PoisonStep(dt);
            Apply();
        }

        private void TickAssemble()
        {
            // Kaide yukarıdan iner (sekme), 0.3 sn sonra namlu oturur.
            float a = Mathf.Clamp01(_t / 0.38f);
            float drop = (1f - EaseOutBounce(a)) * 420f;
            var baseRt = (RectTransform)_base.GetChild(0);
            baseRt.anchoredPosition = new Vector2(C, SocketY - 10f + drop);
            float b = Mathf.Clamp01((_t - 0.3f) / 0.3f);
            float bd = (1f - EaseOutBounce(b)) * 300f;
            _barrel.anchoredPosition = new Vector2(C + (0.53f - 0.5f) * BaseW, SocketY - 10f + (0.86f - 0.02f) * baseRt.sizeDelta.y + drop + bd);
            _barrel.gameObject.SetActive(_t > 0.3f);
            if (_t - _dt < 0.38f && _t >= 0.38f) { Sound?.Invoke("crate-armor", 0f, 0.8f); Haptic?.Invoke(); }
            if (_t - _dt < 0.6f && _t >= 0.6f) { Sound?.Invoke("block-land", 2f, 0.9f); Haptic?.Invoke(); }
            if (_t > 0.95f) { BuildPlan(); SetMode(Mode.Fire); }
        }

        private static float EaseOutBounce(float x)
        {
            const float n = 7.5625f, d = 2.75f;
            if (x < 1f / d) return n * x * x;
            if (x < 2f / d) { x -= 1.5f / d; return n * x * x + 0.75f; }
            if (x < 2.5f / d) { x -= 2.25f / d; return n * x * x + 0.9375f; }
            x -= 2.625f / d; return n * x * x + 0.984375f;
        }

        /// <summary>Atış planı: 5 isabet (her böceğe bir), kalanı ıska; isabetler sıraya rastgele dağılır, son atış isabet değil.</summary>
        private void BuildPlan()
        {
            _plan = new List<int>();
            for (int i = 0; i < _shotTotal; i++) _plan.Add(-1);
            var order = new List<int> { 0, 1, 2, 3, 4 };
            for (int i = order.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            int span = Mathf.Max(5, _shotTotal - 3);
            var slots = new List<int>();
            for (int i = 1; i < span; i++) slots.Add(i);
            for (int i = slots.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); (slots[i], slots[j]) = (slots[j], slots[i]); }
            var pick = slots.GetRange(0, Mathf.Min(5, slots.Count));
            pick.Sort();
            for (int i = 0; i < pick.Count; i++) _plan[pick[i]] = order[i];
            _planAt = 0;
            _shotT = 0f;
        }

        private void TickFire(float dt)
        {
            _workerAnim = "idle";
            _shotT -= dt;
            if (_planAt < _plan.Count && _shotT <= 0f)
            {
                _shotT = 0.085f;
                int ti = _plan[_planAt++];
                Bug target = ti >= 0 ? _bugs[ti] : null;
                Vector2 aim;
                if (target != null) aim = target.Pos;
                else
                {
                    // Iska: canlı bir böceğin yanından geçer.
                    var live = _bugs.FindAll(b => b.Hit < 0f);
                    var near = live.Count > 0 ? live[_rng.Next(live.Count)].Pos : new Vector2(C + 300f, 350f);
                    float ang = (float)_rng.NextDouble() * Mathf.PI * 2f;
                    aim = near + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (90f + 60f * (float)_rng.NextDouble());
                }
                var dir = aim - Hub;
                _barrelAngle = Mathf.Clamp(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, -60f, 35f);
                _recoil = 1f;
                var mp = MuzzlePoint;
                var v = (aim - mp).normalized * 2600f;
                var rt = Pic("Shot", _world, "bullet", 120f, new Vector2(0.62f, 0.5f));
                rt.anchoredPosition = mp;
                rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
                _shots.Add(new Shot { Rt = rt, P = mp, V = v, Target = target, Life = target != null ? (aim - mp).magnitude / 2600f : 1.2f });
                Sound?.Invoke("laser-zap", (float)(_rng.NextDouble() * 2.0 - 1.0), 0.55f);
                _muzzle.enabled = true;
                _muzzle.rectTransform.localScale = Vector3.one * (0.85f + 0.3f * (float)_rng.NextDouble());
            }
            _recoil = Mathf.Max(0f, _recoil - dt * 12f);
            if (_recoil < 0.4f) _muzzle.enabled = false;
            bool allGone = _bugs.TrueForAll(b => b.Hit >= 0f);
            if (_planAt >= _plan.Count && _shots.Count == 0 && allGone && _t > 0.5f)
            {
                _muzzle.enabled = false;
                SetMode(Mode.Cheer);
            }
        }

        private void TickShots(float dt)
        {
            for (int i = _shots.Count - 1; i >= 0; i--)
            {
                var s = _shots[i];
                s.P += s.V * dt;
                s.Life -= dt;
                s.Rt.anchoredPosition = s.P;
                if (s.Life > 0f && (s.Target != null || s.P.y > 12f)) continue; // ıskalayan mermi zemine girmez
                if (s.Target != null && s.Target.Hit < 0f) HitBug(s.Target);
                UiFactory.Kill(s.Rt.gameObject);
                _shots.RemoveAt(i);
            }
        }

        private void HitBug(Bug b)
        {
            b.Hit = 0f;
            b.Flash = 1f;
            b.From = b.Pos;
            Puff(b.Pos, 1f);
            Sound?.Invoke("bug-poof", (float)(_rng.NextDouble() * 3.0), 0.8f);
            Haptic?.Invoke();
        }

        // ---- Zehir ve işçinin canı (kullanıcı 2026-12-13: "böcekler silah kurulana kadar işçiye zehir atsınlar. işçinin de canı
        // azalsın üzerinde can göstergesi olsun. Can yavaş yavaş azalsın sembolik gibi olsun ama oyuncu da çok uzun süre çözemezse can
        // bittiğinde yansın") ------------------------------------------------------------------------------------------------------

        /// <summary>Bulmaca bu kadar saniyede çözülmezse can biter (yalnız bulmaca kipinde ve pencere kapalıyken sayılır).</summary>
        public const float HpSeconds = 150f;
        /// <summary>Zehir atış aralığı (saniye); her isabet canı HpSeconds'a göre eşit azaltır.</summary>
        private const float PoisonEvery = 5f;

        /// <summary>Bulmaca duraklatıldı mı (menü, pencere, kural kartı): zehir ve can sayacı durur.</summary>
        public System.Func<bool> Paused;
        /// <summary>Can bitti, işçi yandı (denetleyici bölümü kaybettirir).</summary>
        public System.Action WorkerDown;
        public float WorkerHp => _hp;
        /// <summary>Yakalama: canı verilen değere indirir.</summary>
        public void HpForTest(float hp) { _hp = _hpShown = Mathf.Clamp01(hp); }

        private float _hp = 1f, _hpShown = 1f, _poisonT, _hurt, _burnT = -1f;
        private RectTransform _hpBar, _hpFill;
        private Image _hpFillImg;
        private float _hpFillW;
        private sealed class Poison { public RectTransform Rt; public Vector2 From, To; public float T; }
        private readonly List<Poison> _poisons = new List<Poison>();

        private Vector2 WorkerChest => new Vector2(_workerX + HpBarDx, 200f);
        /// <summary>İşçi görüntüsünün gövdesi RawImage merkezinden bu kadar sağda (yandan görünüş).</summary>
        private const float HpBarDx = 140f;

        private void BuildHp()
        {
            const float w = 230f;
            var frame = Spr("hp_frame");
            if (frame != null)
            {
                _hpBar = Pic("Hp", _world, "hp_frame", w, new Vector2(0.5f, 0.5f));
                var fill = Pic("Fill", _hpBar, "hp_fill", w * 0.74f, new Vector2(0f, 0.5f), out _hpFillImg);
                // İç oyuk: kalbin sağından sağ kenara (çerçeve görselinde ölçüldü, HpInner).
                fill.anchorMin = fill.anchorMax = new Vector2(HpInnerX0, 0.5f);
                fill.anchoredPosition = Vector2.zero;
                fill.sizeDelta = new Vector2(w * (HpInnerX1 - HpInnerX0), _hpBar.sizeDelta.y * HpInnerH);
                fill.SetAsFirstSibling();
                _hpFill = fill;
                _hpFillW = fill.sizeDelta.x;
                _hpFillImg.type = Image.Type.Simple;
            }
            else
            {
                var bg = UiFactory.Image("Hp", _world, UiArt.Box, new Color(0.06f, 0.07f, 0.18f, 0.9f));
                bg.raycastTarget = false;
                _hpBar = bg.rectTransform;
                _hpBar.anchorMin = _hpBar.anchorMax = Vector2.zero;
                _hpBar.pivot = new Vector2(0.5f, 0.5f);
                _hpBar.sizeDelta = new Vector2(w, 34f);
                _hpFillImg = UiFactory.Image("Fill", _hpBar, UiArt.Box, new Color(0.35f, 0.95f, 0.35f, 1f));
                _hpFillImg.raycastTarget = false;
                _hpFill = _hpFillImg.rectTransform;
                _hpFill.anchorMin = _hpFill.anchorMax = new Vector2(0f, 0.5f);
                _hpFill.pivot = new Vector2(0f, 0.5f);
                _hpFill.anchoredPosition = new Vector2(5f, 0f);
                _hpFillW = w - 10f;
                _hpFill.sizeDelta = new Vector2(_hpFillW, 24f);
            }
            _hpBar.gameObject.SetActive(false);
        }

        // Çerçeve görselinin iç oyuğu (görsel genişliğine/yüksekliğine oran; hp_frame geldikçe ölçülüp yazılır).
        private const float HpInnerX0 = 0.30f, HpInnerX1 = 0.962f, HpInnerH = 0.50f; // hp_frame ölçümü (iç oyuk x 0,300–0,961, y 0,255–0,737)

        private void PoisonStep(float dt)
        {
            if (_hpBar == null) BuildHp();
            bool fight = _mode == Mode.WaitTap || _mode == Mode.ToPuzzle || _mode == Mode.Puzzle;
            _hpBar.gameObject.SetActive((fight || _burnT >= 0f) && !_escape); // kaçış: süreyi yaklaşan duvar gösterir
            _hpBar.anchoredPosition = new Vector2(_workerX + HpBarDx, 335f);
            bool live = _mode == Mode.Puzzle && _burnT < 0f && !(Paused?.Invoke() ?? false);
            if (live)
            {
                _poisonT += dt;
                float every = _escape ? EscStep : PoisonEvery;
                if (_poisonT >= every) { _poisonT -= every; if (_bridge) CrabStrike(); else if (_escape) EscapeRatchet(); else ThrowPoison(); } // Kırık İskele: yengeç vurur; Kaçış: duvar adım atar
            }
            for (int i = _poisons.Count - 1; i >= 0; i--)
            {
                var p = _poisons[i];
                p.T += dt / 0.85f;
                float k = Mathf.Clamp01(p.T);
                var ctrl = (p.From + p.To) * 0.5f + new Vector2(0f, 220f);
                var pos = (1f - k) * (1f - k) * p.From + 2f * (1f - k) * k * ctrl + k * k * p.To;
                var vel = 2f * (1f - k) * (ctrl - p.From) + 2f * k * (p.To - ctrl);
                p.Rt.anchoredPosition = pos;
                p.Rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg); // görsel sağa uçar
                if (k < 1f) continue;
                UiFactory.Kill(p.Rt.gameObject);
                _poisons.RemoveAt(i);
                if (_mode > Mode.Puzzle) continue; // silah kurulurken gelen zehir zarar vermez
                Splash(p.To);
                _hp = Mathf.Max(0f, _hp - PoisonEvery / HpSeconds);
                _hurt = 1f;
                Sound?.Invoke("bug-poof", -5f, 0.45f);
                Haptic?.Invoke();
                if (_hp <= 0f && _burnT < 0f) _burnT = 0f;
            }
            // Can çubuğu yumuşak iner; yeşil → sarı → kırmızı.
            _hpShown = Mathf.MoveTowards(_hpShown, _hp, dt * 0.25f);
            if (_hpFill != null)
            {
                _hpFill.sizeDelta = new Vector2(_hpFillW * _hpShown, _hpFill.sizeDelta.y);
                // Can azaldıkça (yüzde 30 altı) dolgu kırmızıya çalarak yanıp söner.
                var c = Color.white;
                if (_hpShown < 0.3f) c = Color.Lerp(Color.white, new Color(1f, 0.35f, 0.3f, 1f), 0.5f + 0.5f * Mathf.Sin(_time * 8f));
                if (Spr("hp_frame") == null) c *= new Color(0.4f, 0.95f, 0.4f, 1f);
                _hpFillImg.color = c;
            }
            float shake = _hurt > 0f ? Mathf.Sin(_time * 70f) * 6f * _hurt : 0f;
            _hpBar.anchoredPosition += new Vector2(shake, 0f);
            _hurt = Mathf.Max(0f, _hurt - dt * 2.5f);
            // İşçi: isabette yeşile çalar; can bitince kararıp yanar (duman), sonra bölüm kaybedilir.
            var tint = _bridge || _escape ? Color.white : Color.Lerp(Color.white, new Color(0.55f, 1f, 0.45f, 1f), _hurt);
            if (_burnT >= 0f && (_bridge || _escape))
            {
                // Kırık İskele: yanma yok; iskele çöker, işçi suya düşer (BridgeApply), sonra bölüm kaybı.
                _burnT += dt;
                if (_burnT > 2.2f && WorkerDown != null) { var d = WorkerDown; WorkerDown = null; d(); }
            }
            else if (_burnT >= 0f)
            {
                _burnT += dt;
                float b = Mathf.Clamp01(_burnT / 1.2f);
                tint = Color.Lerp(new Color(1f, 0.55f, 0.3f), new Color(0.15f, 0.12f, 0.12f), b);
                if (Mathf.Repeat(_burnT, 0.18f) < dt) Puff(new Vector2(_workerX + HpBarDx + Random.Range(-60f, 60f), Random.Range(80f, 300f)), 0.7f, new Color(0.32f, 0.27f, 0.27f, 1f));
                if (_burnT > 1.8f && WorkerDown != null) { var d = WorkerDown; WorkerDown = null; Sound?.Invoke("crate-armor", -8f, 0.5f); d(); }
            }
            if (_wView != null) _wView.color = new Color(tint.r, tint.g, tint.b, _wView.color.a);
        }

        private void ThrowPoison()
        {
            var live = _bugs.FindAll(b => !b.Gone && b.Hit < 0f);
            if (live.Count == 0) return;
            var bug = live[_rng.Next(live.Count)];
            bool art = Spr("poison") != null;
            var rt = Pic("Poison", _world, art ? "poison" : "bullet", art ? 90f : 70f, new Vector2(0.5f, 0.5f), out var img);
            if (!art) img.color = new Color(0.55f, 1f, 0.35f, 1f);
            var from = bug.Root.anchoredPosition + new Vector2(-50f, -10f);
            _poisons.Add(new Poison { Rt = rt, From = from, To = WorkerChest + new Vector2(Random.Range(-20f, 20f), Random.Range(-30f, 40f)) });
            bug.Flash = 0.6f;
            Sound?.Invoke("laser-zap", -9f, 0.2f);
        }

        private void Splash(Vector2 p)
        {
            bool art = Spr("poison_splash") != null;
            var rt = Pic("Splash", _world, art ? "poison_splash" : "smoke", 150f, new Vector2(0.5f, 0.5f), out var img);
            rt.anchoredPosition = p;
            if (!art) img.color = new Color(0.55f, 1f, 0.4f, 1f);
            _puffs.Add((rt, img, 0f, new Vector2(0f, 30f)));
        }

        private void Puff(Vector2 p, float size, Color? tint = null)
        {
            var rt = Pic("Puff", _world, "smoke", 170f * size, new Vector2(0.5f, 0.5f), out var img);
            if (tint.HasValue) img.color = tint.Value;
            rt.anchoredPosition = p;
            _puffs.Add((rt, img, 0f, new Vector2(20f, 60f)));
        }

        private void TickPuffs(float dt)
        {
            for (int i = _puffs.Count - 1; i >= 0; i--)
            {
                var (rt, img, t, v) = _puffs[i];
                t += dt;
                float k = t / 0.7f;
                if (k >= 1f) { UiFactory.Kill(rt.gameObject); _puffs.RemoveAt(i); continue; }
                rt.anchoredPosition += v * dt;
                rt.localScale = Vector3.one * (0.5f + 0.8f * Mathf.Sqrt(k));
                var pc = img.color; // zehir sıçraması yeşil kalır
                img.color = new Color(pc.r, pc.g, pc.b, k < 0.5f ? 1f : 1f - (k - 0.5f) * 2f);
                _puffs[i] = (rt, img, t, v);
            }
        }

        private void TickBugs(float dt)
        {
            foreach (var b in _bugs)
            {
                if (b.Gone) continue;
                Vector2 p;
                float rot;
                float flip = 1f;
                if (b.Hit >= 0f)
                {
                    // Vuruldu: yerinde sarsılır, sonra sağ üste dönerek kaçar ve söner.
                    b.Hit += dt;
                    float k = Mathf.Max(0f, b.Hit - 0.12f);
                    p = b.From + new Vector2(520f * k + 120f * k * k, 380f * k + 260f * k * k);
                    if (b.Hit < 0.12f) p += new Vector2(Mathf.Sin(b.Hit * 120f) * 8f, 0f);
                    rot = -540f * k;
                    flip = -1f;
                    float a = Mathf.Clamp01(1f - (b.Hit - 0.5f) / 0.5f);
                    b.BodyImg.color = Color.Lerp(Color.white, new Color(1f, 0.6f, 0.6f, 1f), b.Flash) * new Color(1f, 1f, 1f, a);
                    b.WingImg.color = new Color(1f, 1f, 1f, a);
                    b.Root.localScale = Vector3.one * (1f - 0.35f * Mathf.Clamp01(k));
                    if (b.Hit > 1.05f) { b.Gone = true; b.Root.gameObject.SetActive(false); }
                }
                else
                {
                    p = b.Pos + new Vector2(Mathf.Sin(_time * 1.3f + b.Phase) * 14f, Mathf.Sin(_time * 3.1f + b.Phase * 2f) * 16f);
                    rot = Mathf.Sin(_time * 2.2f + b.Phase) * 6f;
                }
                b.Flash = Mathf.Max(0f, b.Flash - dt * 4f);
                b.Root.anchoredPosition = p;
                b.Root.localRotation = Quaternion.Euler(0f, 0f, rot);
                var sc = b.Root.localScale; b.Root.localScale = new Vector3(Mathf.Abs(sc.x) * flip, Mathf.Abs(sc.y), 1f);
                // Kanat çırpma: kök çevresinde dönme + boy kısalması (hızlı).
                float f = Mathf.Sin(_time * 38f + b.Phase * 3f);
                b.Wing.localRotation = Quaternion.Euler(0f, 0f, 10f * f);
                b.Wing.localScale = new Vector3(1f, 0.6f + 0.4f * Mathf.Abs(f), 1f);
            }
        }

        // ---- Görünüm --------------------------------------------------------------------------------------------------

        private void Apply()
        {
            // Görünüm kutusu: tam ekran (HUD kökü) ↔ bulmaca kartı.
            var full = _parent.rect;
            Rect card = full;
            var target = SiblingAnchor?.Invoke();
            var band = StripRect?.Invoke();
            if (band.HasValue && band.Value.height > 40f) card = band.Value;
            else card = Rect.MinMaxRect(full.xMin + 20f, full.yMin + 20f, full.xMax - 20f, full.yMin + 220f);
            var r = Rect.MinMaxRect(Mathf.Lerp(full.xMin, card.xMin, _blend), Mathf.Lerp(full.yMin, card.yMin, _blend),
                Mathf.Lerp(full.xMax, card.xMax, _blend), Mathf.Lerp(full.yMax, card.yMax, _blend));
            _view.sizeDelta = r.size;
            _view.anchoredPosition = r.center - full.center;
            // Bulmaca kipinde kart altta ve panellerin altında; tam ekranda en üstte.
            if (_blend < 0.5f) { if (_view.GetSiblingIndex() != _parent.childCount - 1) _view.SetAsLastSibling(); }
            else if (target != null) { int want = CardSibling(target); if (_view.GetSiblingIndex() != want) _view.SetSiblingIndex(want); }
            _block.raycastTarget = _blend < 0.99f;

            // Kamera: tam ekranda genişlik 1080 birim, yürüme çizgisi alttan %29.5; kartta -170..900 bandı.
            float vw = Mathf.Max(1f, r.width), vh = Mathf.Max(1f, r.height);
            float sFull = vw / 1080f, sStrip = vh / (StripBandHi - StripBandLo);
            float s = Mathf.Lerp(sFull, sStrip, _blend);
            sStrip = vw / 1080f * StripZoom; // maket bulmaca_ekran_v1: sahne tam genişlik, yürüme çizgisi tahtanın StripWalk birim üstünde
            float cyFull = (0.5f - FullGround) * vh / sFull, cyStrip = (vh * 0.5f - (_bridge ? StripWalkBridge : _escape ? StripWalkEscape : StripWalk)) / sStrip;
            float cy = Mathf.Lerp(cyFull, cyStrip, _blend);
            float cx = Mathf.Lerp(_camX, C, _blend);
            _world.localScale = Vector3.one * s;
            _world.anchoredPosition = new Vector2(-cx * s, -cy * s);
            _bgLayer.anchoredPosition = new Vector2((cx - C) * 0.5f, 0f);
            KitCamera(cx);
            BridgeApply();
            EscapeApply();

            // Hayalet silah ve yuva ışığı: bulmaca ilerlemesi.
            float prog = Mathf.Clamp01(Progress?.Invoke() ?? 0f);
            bool ghost = _mode <= Mode.ToPlatform;
            float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 4f);
            float ga = ghost ? (_mode == Mode.Puzzle || _mode == Mode.ToPlatform ? 0.25f + 0.6f * prog : 0.18f + 0.22f * pulse) : 0f;
            var gc = new Color(0.55f, 1f, 1f, ga);
            _ghostBase.color = gc; _ghostBarrel.color = gc;
            float glow = ghost ? 0.25f + 0.35f * pulse * (0.4f + prog) : Mathf.Max(0f, 0.6f - _t);
            _glowImg.color = new Color(0.3f, 1f, 1f, glow * 0.6f);
            _glow.localScale = Vector3.one * (1f + 0.15f * pulse + 0.4f * prog + 0.5f * _arrivePulse);
            if (_arrivePulse > 0f) _glowImg.color = new Color(0.3f, 1f, 1f, Mathf.Max(_glowImg.color.a, 0.8f * _arrivePulse));
            if (_tap.gameObject.activeSelf)
            {
                _tap.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(_time * 5f));
                _tapText.alpha = 0.75f + 0.25f * pulse;
            }
            if (_barrel != null && _base.gameObject.activeSelf)
            {
                _barrel.localRotation = Quaternion.Euler(0f, 0f, _barrelAngle);
                var dir = new Vector2(Mathf.Cos(_barrelAngle * Mathf.Deg2Rad), Mathf.Sin(_barrelAngle * Mathf.Deg2Rad));
                if (_mode == Mode.Fire || _mode == Mode.Cheer) _barrel.anchoredPosition = new Vector2(C + (0.53f - 0.5f) * BaseW, SocketY - 10f + (0.86f - 0.02f) * ((RectTransform)_base.GetChild(0)).sizeDelta.y) - dir * 14f * _recoil;
            }
            WorkerApply(s);
        }

        /// <summary>Bulmaca kipinde: kartın HUD kökündeki atasının hemen üstü (paneller ve üst bilgi sahnenin üstünde kalır).</summary>
        private int CardSibling(RectTransform target)
        {
            Transform t = target;
            while (t != null && t.parent != _parent) t = t.parent;
            if (t == null) return 1;
            int i = t.GetSiblingIndex();
            return _view.GetSiblingIndex() > i ? i : i - 1; // sahne üst bilginin hemen altında
        }

        // ---- İşçi ------------------------------------------------------------------------------------------------------

        private bool WorkerReady()
        {
            if (_rig != null) return true;
            var prefab = Resources.Load<GameObject>("Models/Worker/worker");
            if (prefab == null) return false;
            _rig = new GameObject("PlatformWorkerRig");
            _rig.transform.position = RigOrigin;
            _wCam = new GameObject("Cam").AddComponent<Camera>();
            _wCam.transform.SetParent(_rig.transform, false);
            _wCam.orthographic = true;
            _wCam.nearClipPlane = 0.1f; _wCam.farClipPlane = 30f;
            _wCam.clearFlags = CameraClearFlags.SolidColor;
            _wCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _wCam.cullingMask = 1 << WorkerLayer;
            _wCam.depth = -48f;
            // Işık: sol üstten (maketle aynı).
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) l.cullingMask &= ~(1 << WorkerLayer);
            AddLight("Key", 1.1f, new Vector3(0.5f, -0.6f, 0.8f), new Color(1f, 0.97f, 0.9f));
            AddLight("Fill", 0.5f, new Vector3(-0.6f, 0.2f, 0.7f), new Color(0.75f, 0.85f, 1f));

            _wRoot = new GameObject("Worker").transform;
            _wRoot.SetParent(_rig.transform, false);
            var model = Instantiate(prefab, _wRoot, false);
            _wModel = model.transform;
            var anim = model.GetComponent<Animation>();
            if (anim != null) Destroy(anim);
            var tex = Resources.Load<Texture2D>("Models/Worker/worker_color");
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (_wMat == null)
                {
                    _wMat = new Material(r.sharedMaterial) { name = "PlatformWorkerMat" };
                    if (tex != null) _wMat.mainTexture = tex;
                    _wMat.color = Color.white;
                    if (_wMat.HasProperty("_Glossiness")) _wMat.SetFloat("_Glossiness", 0.22f);
                    if (_wMat.HasProperty("_Metallic")) _wMat.SetFloat("_Metallic", 0f);
                }
                r.sharedMaterial = _wMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
            foreach (var tr in model.GetComponentsInChildren<Transform>(true))
            {
                tr.gameObject.layer = WorkerLayer;
                if (_wHips == null && tr.name.EndsWith("Hips")) _wHips = tr;
                if (tr.name.EndsWith("Foot") || tr.name.EndsWith("ToeBase") || tr.name.EndsWith("Toe_End")) _wFeet.Add(tr);
            }
            if (_wHips != null) _wHips0 = _wHips.localPosition;
            var bb = new Bounds(); bool first = true;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) { if (first) { bb = r.bounds; first = false; } else bb.Encapsulate(r.bounds); }
            float hgt = Mathf.Max(0.01f, bb.size.y);
            _wModel.localScale = Vector3.one * (2f / hgt);
            _wModel.localPosition = new Vector3(0f, -(bb.min.y - _wRoot.position.y) * (2f / hgt), 0f);
            // Yandan, sağa yürür; yüzü biraz kameraya dönük (3/4).
            _wRoot.localRotation = Quaternion.Euler(0f, 108f, 0f);
            foreach (var n in new[] { "idle", "walk", "happy", "victory" })
                foreach (var c in Resources.LoadAll<AnimationClip>("Models/Worker/worker@" + n))
                    if (c != null && !c.name.StartsWith("__preview__")) { _clips[n] = c; break; }
            // Görünüm 340 × 420 birim; model boyu 2 birim = 300 birim → görünüm boyu 2.8 birim, ayaklar alttan %10'da.
            _wCam.orthographicSize = 1.4f;
            _wCam.aspect = 340f / 420f;
            _wCam.transform.localPosition = new Vector3(0f, 1.4f - 0.28f, -10f);
            _wRt = new RenderTexture(408, 504, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "PlatformWorkerRT" };
            _wCam.targetTexture = _wRt;
            _wView.texture = _wRt;
            return true;
        }

        private void AddLight(string name, float intensity, Vector3 dir, Color color)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(_rig.transform, false);
            l.type = LightType.Directional;
            l.intensity = intensity;
            l.color = color;
            l.cullingMask = 1 << WorkerLayer;
            l.shadows = LightShadows.None;
            l.transform.rotation = Quaternion.LookRotation(dir.normalized);
        }

        private void WorkerApply(float s)
        {
            _wView.rectTransform.anchoredPosition = new Vector2(_workerX + _nervX, -6f + _workerY);
            if (!WorkerReady()) return;
            string clip = _clips.ContainsKey(_workerAnim) ? _workerAnim : "idle";
            if (clip != _clip) { _clip = clip; _clipT = 0f; }
            _clipT += _dt * (clip == "walk" ? 1.1f : 1f);
            if (_clips.TryGetValue(clip, out var ac) && ac != null)
            {
                ac.SampleAnimation(_wModel.gameObject, Mathf.Repeat(_clipT, Mathf.Max(0.01f, ac.length)));
                if (_wHips != null) { var hp = _wHips.localPosition; _wHips.localPosition = new Vector3(_wHips0.x, hp.y, _wHips0.z); }
            }
            // Ayaklar zeminde: en alttaki ayak/parmak kemiği kök yüksekliğine (taban kalınlığı ~0.06 birim).
            if (_wFeet.Count > 0)
            {
                float lo = float.MaxValue;
                foreach (var f in _wFeet) lo = Mathf.Min(lo, _wRoot.InverseTransformPoint(f.position).y);
                var mp = _wModel.localPosition;
                _wModel.localPosition = new Vector3(mp.x, mp.y - (lo - 0.06f), mp.z);
            }
        }

        private void OnDestroy()
        {
            if (_rig != null) Destroy(_rig);
            if (_wRt != null) { _wRt.Release(); Destroy(_wRt); }
            if (_wMat != null) Destroy(_wMat);
            foreach (var s in _sprites.Values) if (s != null) Destroy(s);
        }
    }
}
