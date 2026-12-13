using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-06 yılan bölümü HUD'u (kullanıcı: "kırmızı çerçeveye aldığım alanda bir kafes olacak. kafeste yılan olacak … kafes ile tahta
    /// arasında sınır border olmayacak sanki tahtanın parçası gibi olacak. Fakat kapısı olacak"). Kafes kuyunun alt kenarının ortasına
    /// kenarsız bağlanır (kuyunun alt çerçevesi orada kesilir: BoardRenderer3D.WellNotchCells); zemini ve çerçeve bandı kuyuyla aynı renkte.
    /// Üstte altın parmaklıklı kapı (açılınca yana kayar), gövdede parmaklık. Yılan, mamalar (yıldız) ve görev kutusu burada çizilir;
    /// konumlar tahta hücrelerinden (Board3DBridge.CellWorld) her kare hesaplanır.
    /// </summary>
    public sealed partial class HudView
    {
        /// <summary>Kafesin hücre biriminde genişliği ve yüksekliği.</summary>
        public const float CageW = 2.1f, CageH = 2.1f; // 2026-12-07 (kullanıcı: "kafesi daha geniş ve aşağıya doğru daha uzun yap")
        /// <summary>Kafes açıkken alttaki iki yuvanın yatay konumu (kafese yer açılır).</summary>
        private static readonly float[] DropSlotXsSnake = { -215f, 215f }; // geniş kafesin iki yanında

        private bool _snakeCage;
        private RectTransform _snakeRoot, _cage, _cageDoor, _cageBars, _snakeBody, _snakeFoodRoot;
        private Image _cageImg;
        private readonly List<Image> _snakeSegs = new List<Image>();
        private readonly List<Image> _snakeShadows = new List<Image>();
        private readonly List<Image> _foodImgs = new List<Image>();
        private Image _snakeHead, _eyeL, _eyeR, _pupilL, _pupilR, _tongue;
        private GoalChip _snakeChip;
        private Image _snakeHeart, _snakeHeartGone;
        private readonly List<Image> _shieldImgs = new List<Image>();
        private readonly List<Image> _shieldHalos = new List<Image>();
        private readonly List<Vector2Int> _snakeShieldCells = new List<Vector2Int>();
        private float _snakeBurn01 = -1f, _snakeShieldLeft;
        private bool _snakeGrace;
        private float _snakeParty01 = -1f;

        /// <summary>Görev tamamlanınca kutlama ilerlemesi (0–1; -1 yok): yılan şişip söner, sallanır, altın parlar.</summary>
        public void DropSnakeParty(float p01) => _snakeParty01 = p01;
        // 2026-12-07 (kullanıcı: "yılan kafeste beklerken kafes içerisinde hareket etsin"): kapı açılana dek kafeste dolaşır.
        private bool _snakeIdle;
        private float _snakeIdleW = 1f;

        // Son durum (her kare yeniden yerleşir).
        private readonly List<Vector2> _snakeCur = new List<Vector2>();
        private readonly List<Vector2Int> _snakeFoodCells = new List<Vector2Int>();
        private Vector2Int _snakeHeadDir = new Vector2Int(0, -1);
        private float _snakeDoor;
        private static Sprite _cageSprite;

        private static readonly Color SnakeGreen = new Color32(0x4C, 0xC2, 0x4A, 0xFF);
        private static readonly Color SnakeGreenDark = new Color32(0x2C, 0x8A, 0x34, 0xFF);
        private static readonly Color SnakeBelly = new Color32(0xB8, 0xEC, 0x6A, 0xFF);
        private static readonly Color CageGold = new Color32(0xF2, 0xC2, 0x5A, 0xFF);
        private static readonly Color CageGoldDark = new Color32(0x9A, 0x62, 0x1E, 0xFF);

        /// <summary>Yılan bölümü kafesini kurar ya da kaldırır (bölüm başında).</summary>
        public void DropSnakeShow(bool on, bool worker = false, bool noCage = false)
        {
            _snakeCage = on;
            _cageHidden = on && noCage;
            WorkerKill();
            _cageWorker = on && worker;
            if (_snakeChip != null) { UiFactory.Kill(_snakeChip.Root.gameObject); _snakeChip = null; }
            foreach (var c in _chips) if (c != null && c.Root != null) c.Root.gameObject.SetActive(true);
            Snake3DKill();
            if (_snakeRoot != null) { Destroy(_snakeRoot.gameObject); _snakeRoot = null; }
            _snakeSegs.Clear(); _snakeShadows.Clear(); _foodImgs.Clear(); _shieldImgs.Clear(); _shieldHalos.Clear();
            _snakeHead = null;
            if (_snakeHeart != null) UiFactory.Kill(_snakeHeart.transform.parent.gameObject); // eski bölümün kalbi üstte sönük kalmasın
            _snakeHeart = _snakeHeartGone = null;
            _snakeShieldCells.Clear(); _snakeBurn01 = -1f; _snakeShieldLeft = 0f; _snakeGrace = false;
            _snakeIdle = on && !noCage; _snakeIdleW = _snakeIdle ? 1f : 0f; // kafessizde (prototip) kıvrılı bekleyiş yok
            _snakeCur.Clear(); _snakeFoodCells.Clear();
            _snakeDoor = 0f;
            if (KatKat.Board3D.Board3DBridge.IsOn && KatKat.Board3D.Board3DBridge.Instance.Renderer != null)
                KatKat.Board3D.Board3DBridge.Instance.Renderer.WellNotchCells = on && !noCage ? CageW * 0.5f : 0f;
            LayoutDropTray();
            if (!on) return;

            _snakeRoot = UiFactory.Rect("SnakeRig", _dropHead != null ? _dropHead.parent : transform);
            _snakeRoot.anchorMin = _snakeRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _snakeRoot.sizeDelta = Vector2.zero;

            _cage = UiFactory.Rect("Cage", _snakeRoot);
            _cage.pivot = new Vector2(0.5f, 1f);
            _cageImg = UiFactory.Image("CageFloor", _cage, CageSprite(), Color.white);
            _cageImg.raycastTarget = false;
            Stretch(_cageImg.rectTransform);

            // Yılan (kafesin parmaklıklarının altında, tahtada taşların üstünde).
            _snakeBody = UiFactory.Rect("Snake", _snakeRoot);
            _snakeFoodRoot = UiFactory.Rect("SnakeFood", _snakeRoot);
            _snakeFoodRoot.SetSiblingIndex(_snakeBody.GetSiblingIndex()); // mamalar yılanın altında

            // Gövde parmaklıkları (kapı altındaki bölüm) ve kapı.
            _cageBars = UiFactory.Rect("CageBars", _cage);
            _cageDoor = UiFactory.Rect("CageDoor", _cage);
            for (int i = 0; i < 4; i++)
            {
                Bar(_cageBars, "Bar" + i, new Vector2((i + 1) / 5f, 0f), new Vector2((i + 1) / 5f, 1f), true);
                Bar(_cageDoor, "DoorBar" + i, new Vector2((i + 1) / 5f, 0f), new Vector2((i + 1) / 5f, 1f), true);
            }
            Bar(_cageDoor, "DoorRailTop", new Vector2(0.04f, 0.92f), new Vector2(0.96f, 0.92f), false);
            Bar(_cageDoor, "DoorRailBottom", new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.08f), false);
            Bar(_cageBars, "BarsRail", new Vector2(0.06f, 0.96f), new Vector2(0.94f, 0.96f), false);
            if (_cageHidden) _cage.gameObject.SetActive(false); // 2026-12-13 prototip B: işçi baştan tahtada, kafes yok
        }

        /// <summary>2026-12-13 prototip B: işçi kafessiz (yalnız işçi, hedef halkası ve kasa).</summary>
        private bool _cageHidden;

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        /// <summary>Altın parmaklık: dikeyde (a.x = b.x) ya da yatayda; koyu kenar + parlak öz.</summary>
        private static void Bar(RectTransform parent, string name, Vector2 a, Vector2 b, bool vertical)
        {
            var dark = UiFactory.Image(name, parent, UiArt.Circle, CageGoldDark, false);
            dark.raycastTarget = false;
            var rt = dark.rectTransform;
            rt.anchorMin = new Vector2(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y));
            rt.anchorMax = new Vector2(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            rt.sizeDelta = vertical ? new Vector2(9f, 0f) : new Vector2(0f, 9f);
            rt.anchoredPosition = Vector2.zero;
            dark.sprite = null;
            var core = UiFactory.Image(name + "Core", rt, null, CageGold, false);
            core.raycastTarget = false;
            var cr = core.rectTransform;
            cr.anchorMin = Vector2.zero; cr.anchorMax = Vector2.one;
            cr.offsetMin = vertical ? new Vector2(2f, 1f) : new Vector2(1f, 2f);
            cr.offsetMax = vertical ? new Vector2(-3f, -1f) : new Vector2(-1f, -3f);
        }

        /// <summary>Kafes zemini: kuyunun zemin rengi; sol, sağ ve altta kuyunun çerçeve bandı; üst kenar açık (tahtaya kenarsız bağlanır).</summary>
        private static Sprite CageSprite()
        {
            if (_cageSprite != null) return _cageSprite;
            const int pxPerCell = 96;
            int tw = Mathf.RoundToInt(CageW * pxPerCell), th = Mathf.RoundToInt(CageH * pxPerCell);
            var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { name = "Cage", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[tw * th];
            // Kuyuyla aynı ölçü: pay 0,15 hücre, bant payın 1,15 katı, köşe yarıçapı 0,42 hücre.
            float band = 0.15f * pxPerCell * 1.15f, radius = pxPerCell * 0.42f;
            var bg = KatKat.Board3D.BoardRenderer3D.WellFloor;
            for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    float fx = x + 0.5f, fy = y + 0.5f;           // fy: alttan
                    float ex = Mathf.Min(fx, tw - fx), ey = fy;     // üst kenar açık
                    float inner = ex < radius && ey < radius
                        ? radius - Mathf.Sqrt((radius - ex) * (radius - ex) + (radius - ey) * (radius - ey))
                        : Mathf.Min(ex, ey);
                    if (inner <= 0f) { px[y * tw + x] = default; continue; }
                    Color c = bg; float a = 1f;
                    if (inner < band) { c = KatKat.Board3D.BoardRenderer3D.WellBandColor(inner / band); a = Mathf.Clamp01(inner / 1.2f); }
                    else if (inner < band + pxPerCell * 0.14f)
                    {
                        // Çerçevenin iç gölgesi (kuyudaki gibi).
                        float sa = 0.5f * (1f - (inner - band) / (pxPerCell * 0.14f));
                        c = Color.Lerp(bg, Color.black, sa * sa * 2f);
                    }
                    px[y * tw + x] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            _cageSprite = Sprite.Create(tex, new Rect(0, 0, tw, th), new Vector2(0.5f, 1f), 100f);
            _cageSprite.name = "Cage";
            return _cageSprite;
        }

        /// <summary>Renk görevi bitti: görev kutuları yerine mama (yıldız) görevi.</summary>
        public void DropSnakeGoal(int target)
        {
            if (_dropGoals == null) return;
            foreach (var c in _chips) if (c != null && c.Root != null) c.Root.gameObject.SetActive(false);
            if (_snakeChip != null) UiFactory.Kill(_snakeChip.Root.gameObject);
            var g = new GoalState { Type = GoalType.CollectStars, Amount = target, Progress = 0 };
            _snakeChip = GoalChip.CreateDrop(_dropGoals, g, DropGoalSize);
            _snakeChip.Root.anchorMin = _snakeChip.Root.anchorMax = new Vector2(0.5f, 0.5f);
            _snakeChip.Root.pivot = new Vector2(0.5f, 0.5f);
            _snakeChip.Root.anchoredPosition = Vector2.zero;
            // Görev simgesi tahtadaki yemle aynı (dünyanın malzeme parçası).
            var chipIcon = _snakeChip.Icon != null ? _snakeChip.Icon.GetComponent<Image>() : null;
            if (chipIcon != null) { chipIcon.sprite = FoodSprite(); chipIcon.preserveAspect = true; chipIcon.rectTransform.localScale = Vector3.one * 1.45f; _snakeChip.IconBase = 1.45f; } // görselde ışıltı payı var
            // Yedek hak: görev kutusunun sağında kalp (yanınca söner).
            if (_snakeHeart != null) UiFactory.Kill(_snakeHeart.transform.parent.gameObject);
            var hr = UiFactory.Rect("SnakeLives", _dropGoals);
            hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0.5f);
            hr.sizeDelta = new Vector2(64f, 64f);
            hr.anchoredPosition = new Vector2(DropGoalSize * 0.5f + 58f, 0f);
            _snakeHeartGone = UiFactory.Image("HeartGone", hr, MenuView.HeartSprite(), new Color(0.25f, 0.18f, 0.32f, 0.9f));
            _snakeHeartGone.raycastTarget = false;
            Stretch(_snakeHeartGone.rectTransform);
            _snakeHeart = UiFactory.Image("Heart", hr, MenuView.HeartSprite(), Color.white);
            _snakeHeart.raycastTarget = false;
            Stretch(_snakeHeart.rectTransform);
        }

        /// <summary>Yılanın yedek hakkı (0: yok, kalp sönük).</summary>
        public void DropSnakeLives(int spare)
        {
            if (_snakeHeart == null) return;
            _snakeHeart.gameObject.SetActive(spare > 0);
        }

        /// <summary>Yılan mama yedi: görev kutusu sayar.</summary>
        public void DropSnakeEat(int eaten, Vector3 world)
        {
            if (_snakeChip != null) _snakeChip.Set(eaten, true);
        }

        /// <summary>
        /// Yılan durumu: gövde hücreleri (baş önce; satır dizini aşağı artar, tahtanın altı kafes), önceki adımın hücreleri ve aradaki
        /// ilerleme (0–1), baş yönü, mamalar ve kapının açıklığı (0–1).
        /// </summary>
        public void DropSnakeSet(IList<Vector2Int> body, IList<Vector2Int> prev, float u, Vector2Int dir, IList<Vector2Int> food, float door,
            float burn01 = -1f, float shieldLeft = 0f, IList<Vector2Int> shieldFood = null, bool grace = false, bool idle = false)
        {
            _snakeIdle = idle;
            _snakeBurn01 = burn01;
            _snakeShieldLeft = shieldLeft;
            _snakeGrace = grace;
            _snakeShieldCells.Clear();
            if (shieldFood != null) _snakeShieldCells.AddRange(shieldFood);
            _snakeCur.Clear();
            // 2026-12-07 yandan geçiş: konumlar kesintisiz (sarılmamış) tutulur; tahta dışına taşan kısım karşı kenarda da çizilir.
            int W = KatKat.Board3D.Board3DBridge.StateSource?.Invoke()?.Board?.Width ?? 0;
            for (int i = 0; i < body.Count; i++)
            {
                Vector2 a = i < prev.Count ? (Vector2)prev[i] : body[i];
                Vector2 c = body[i];
                if (W > 0) { if (a.x - c.x > 1.5f) a.x -= W; else if (c.x - a.x > 1.5f) a.x += W; }
                var p = Vector2.Lerp(a, c, u);
                if (W > 0 && i > 0)
                {
                    var q = _snakeCur[i - 1];
                    while (p.x - q.x > W * 0.5f) p.x -= W;
                    while (q.x - p.x > W * 0.5f) p.x += W;
                }
                _snakeCur.Add(p);
            }
            _snakeHeadDir = dir;
            _snakeFoodCells.Clear();
            _snakeFoodCells.AddRange(food);
            _snakeDoor = door;
        }

        /// <summary>Her kare (PlaceDropLedge'den): kafes kuyunun altına, yılan ve mamalar hücrelerine.</summary>
        private void LayoutSnake(KatKat.Board3D.Board3DBridge br, System.Func<Vector3, Vector2> local)
        {
            if (_snakeRoot == null) return;
            var b = KatKat.Board3D.Board3DBridge.StateSource?.Invoke()?.Board;
            if (b == null) { _snakeRoot.gameObject.SetActive(false); return; }
            _snakeRoot.gameObject.SetActive(true);
            var root = (RectTransform)transform;
            void Put(RectTransform rt, Vector2 p) => rt.position = root.TransformPoint(p);
            int w = b.Width, h = b.Height, cx = w / 2;
            Vector2 o = local(br.CellWorld(0, 0)), ex = local(br.CellWorld(1, 0)) - o, ey = local(br.CellWorld(0, 1)) - o;
            Vector2 Cell(Vector2 c) => o + ex * c.x + ey * c.y;
            float cs = ex.magnitude;
            var bottom = local(br.WellBottomWorld);
            var col = Cell(new Vector2(cx, h - 1));

            // Kafes: üst kenarı kuyunun alt kenarına (1 birim örtüşür, dikiş görünmez).
            _cage.sizeDelta = new Vector2(CageW * cs, CageH * cs);
            // Çerçeve bandı kadar yukarı: kafesin yan bantları tahtanın alt bandıyla aynı hizada birleşir.
            Put(_cage, new Vector2(col.x, bottom.y + 0.15f * 1.15f * cs + 1f));
            float doorH = 0.42f * cs;
            _cageDoor.anchorMin = new Vector2(0f, 1f); _cageDoor.anchorMax = new Vector2(1f, 1f);
            _cageDoor.pivot = new Vector2(0.5f, 1f);
            _cageDoor.sizeDelta = new Vector2(-0.16f * cs, doorH);
            // Kapı açılırken sola kayar ve söner.
            float d = Mathf.SmoothStep(0f, 1f, _snakeDoor);
            _cageDoor.anchoredPosition = new Vector2(-d * CageW * cs * 0.95f, -0.04f * cs);
            SetAlpha(_cageDoor, 1f - d);
            _cageBars.anchorMin = new Vector2(0f, 0f); _cageBars.anchorMax = new Vector2(1f, 1f);
            _cageBars.offsetMin = new Vector2(0.08f * cs, 0.17f * cs);
            _cageBars.offsetMax = new Vector2(-0.08f * cs, -doorH - 0.04f * cs);

            // Mamalar: dünyanın malzeme parçası, yerinde büyüyüp küçülür (kullanıcı: "yem durduğu yerde büyüyüp küçülsün").
            while (_foodImgs.Count < _snakeFoodCells.Count)
            {
                var f = UiFactory.Image("Food", _snakeFoodRoot, FoodSprite(), Color.white);
                f.raycastTarget = false;
                f.preserveAspect = true;
                _foodImgs.Add(f);
            }
            float t = Time.unscaledTime;
            var foodArt = FoodSprite();
            for (int i = 0; i < _foodImgs.Count; i++)
            {
                bool on = i < _snakeFoodCells.Count;
                if (_foodImgs[i].sprite != foodArt) _foodImgs[i].sprite = foodArt;
                _foodImgs[i].gameObject.SetActive(on);
                if (!on) continue;
                var rt = _foodImgs[i].rectTransform;
                float k = 1f + 0.15f * Mathf.Sin(t * 3.2f + i * 1.7f);
                rt.sizeDelta = Vector2.one * cs * 1.02f * k; // görselin çevresinde ışıltı payı var
                rt.localRotation = Quaternion.identity;
                Put(rt, Cell(_snakeFoodCells[i]));
            }

            // Dokunulmazlık yemi: mavi parlayan yıldız, arkasında nabız gibi büyüyen hale.
            while (_shieldImgs.Count < _snakeShieldCells.Count)
            {
                var halo = UiFactory.Image("ShieldHalo", _snakeFoodRoot, UiArt.Circle, new Color(0.45f, 0.85f, 1f, 0.35f));
                halo.raycastTarget = false;
                _shieldHalos.Add(halo);
                var f = UiFactory.Image("ShieldFood", _snakeFoodRoot, StarFoodSprite(), new Color(0.55f, 0.9f, 1f, 1f));
                f.raycastTarget = false;
                f.preserveAspect = true;
                _shieldImgs.Add(f);
            }
            for (int i = 0; i < _shieldImgs.Count; i++)
            {
                bool on = i < _snakeShieldCells.Count;
                _shieldImgs[i].gameObject.SetActive(on);
                _shieldHalos[i].gameObject.SetActive(on);
                if (!on) continue;
                var p = Cell(_snakeShieldCells[i]);
                float k = 1f + 0.12f * Mathf.Sin(t * 6f);
                var rt = _shieldImgs[i].rectTransform;
                rt.sizeDelta = Vector2.one * cs * 0.72f * k;
                rt.localRotation = Quaternion.Euler(0f, 0f, t * 90f);
                Put(rt, p);
                float hu = Mathf.Repeat(t * 1.2f, 1f);
                var hrt = _shieldHalos[i].rectTransform;
                hrt.sizeDelta = Vector2.one * cs * Mathf.Lerp(0.6f, 1.15f, hu);
                _shieldHalos[i].color = new Color(0.45f, 0.85f, 1f, 0.45f * (1f - hu));
                Put(hrt, p);
            }

            if (_cageWorker) LayoutWorker(Cell, cs, w, h, t);
            else LayoutSnakeBody(Cell, cs, w, h, t);
        }

        private static void SetAlpha(RectTransform rt, float a)
        {
            foreach (var g in rt.GetComponentsInChildren<Graphic>(true))
            {
                var c = g.color; c.a = a; g.color = c;
            }
        }

        /// <summary>Yanma (kor → kömür) ve dokunulmazlık (altın parıltı; bitmeye yakın yanıp söner) rengi.</summary>
        private Color SnakeTint(Color c, float t, int ring)
        {
            if (_snakeBurn01 >= 0f)
            {
                float b = _snakeBurn01;
                var ember = new Color(1f, 0.42f + 0.2f * Mathf.Sin(t * 30f + ring), 0.08f, 1f);
                var coal = new Color(0.16f, 0.1f, 0.08f, 1f);
                c = Color.Lerp(c, ember, Mathf.SmoothStep(0f, 1f, b / 0.3f));
                return Color.Lerp(c, coal, Mathf.SmoothStep(0f, 1f, (b - 0.3f) / 0.35f));
            }
            if (_snakeShieldLeft > 0f)
            {
                bool blink = _snakeShieldLeft < 1.5f && Mathf.Sin(t * 22f) < 0f;
                if (blink) return c;
                var gold = new Color(1f, 0.86f, 0.32f, 1f);
                return Color.Lerp(c, gold, 0.55f + 0.25f * Mathf.Sin(t * 10f - ring * 0.6f));
            }
            return c;
        }

        private static Sprite StarFoodSprite() =>
            KatKat.View.SpecialArt.V6("tripo/bottom-star") ?? KatKat.View.ProceduralArt.StarSprite;

        /// <summary>
        /// 2026-12-07 (kullanıcı: "yılan yem olarak büyütülmüş ve parlaklık katılmış dünyasına göre kum parçasını, lav parçasını, çakıl
        /// parçasını, su parçasını yem olarak yesin"): dünyanın akış malzemesinden parlayan bir parça (DropHud/Snake/food_*).
        /// </summary>
        private Sprite FoodSprite()
        {
            string m;
            switch (_dropWorld)
            {
                case "sehir": case "neon": case "ay": m = "gravel"; break;
                case "col": m = "sand"; break;
                case "bulut": m = "snow"; break;
                case "kizil": m = "lava"; break;
                default: m = "water"; break;
            }
            return DropArt("Snake/food_" + m) ?? StarFoodSprite();
        }

        // 2026-12-07 kullanıcının yılan görseli (docs/varliklar/gorseller/akis/yılan.png, 2x2): baş, iki gövde pulu, kuyruk.
        private static Sprite _sHead, _sBody, _sBody2, _sTail;
        private static bool _sLoaded;
        private static bool SnakeArt()
        {
            if (!_sLoaded)
            {
                _sLoaded = true;
                _sHead = Resources.Load<Sprite>("DropHud/Snake/head");
                _sBody = Resources.Load<Sprite>("DropHud/Snake/body");
                _sBody2 = Resources.Load<Sprite>("DropHud/Snake/body2");
                _sTail = Resources.Load<Sprite>("DropHud/Snake/tail");
            }
            return _sHead != null && _sBody != null && _sBody2 != null && _sTail != null;
        }

        /// <summary>
        /// Yılan: her gövde hücresi ve iki hücre arası ara halka (kesintisiz gövde), kuyruğa doğru incelir; baş iri, gözler yöne bakar,
        /// dil arada bir titrer. Kafesin altından taşan (yuvadaki) halkalar gizli.
        /// </summary>
        private void LayoutSnakeBody(System.Func<Vector2, Vector2> cell, float cs, int w, int h, float t)
        {
            var root = (RectTransform)transform;
            void Put(RectTransform rt, Vector2 p) => rt.position = root.TransformPoint(p);
            int n = _snakeCur.Count;
            int rings = n > 0 ? 2 * n - 1 : 0;
            while (_snakeSegs.Count < rings)
            {
                var sh = UiFactory.Image("SegShadow", _snakeBody, UiArt.Circle, new Color(0f, 0f, 0f, 0.28f));
                sh.raycastTarget = false;
                _snakeShadows.Add(sh);
                var s = UiFactory.Image("Seg", _snakeBody, UiArt.Circle, SnakeGreen);
                s.raycastTarget = false;
                _snakeSegs.Add(s);
            }
            if (_snakeHead == null && n > 0)
            {
                _snakeHead = UiFactory.Image("Head", _snakeBody, UiArt.Circle, SnakeGreenDark);
                _tongue = UiFactory.Image("Tongue", _snakeHead.rectTransform, null, new Color32(0xE8, 0x3A, 0x4E, 0xFF));
                _eyeL = UiFactory.Image("EyeL", _snakeHead.rectTransform, UiArt.Circle, Color.white);
                _eyeR = UiFactory.Image("EyeR", _snakeHead.rectTransform, UiArt.Circle, Color.white);
                _pupilL = UiFactory.Image("PupilL", _eyeL.rectTransform, UiArt.Circle, new Color32(0x14, 0x10, 0x1E, 0xFF));
                _pupilR = UiFactory.Image("PupilR", _eyeR.rectTransform, UiArt.Circle, new Color32(0x14, 0x10, 0x1E, 0xFF));
                foreach (var g in new Graphic[] { _snakeHead, _tongue, _eyeL, _eyeR, _pupilL, _pupilR }) g.raycastTarget = false;
            }
            // Kafesteki halkalar kıvrılarak sıkışır (yılan yuvasında kıvrılmış yatar); tabanın altındakiler gizli.
            float top = h - 0.5f;
            Vector2 Disp(Vector2 c)
            {
                if (c.y <= top) return c;
                float d = c.y - top;
                return new Vector2(c.x + 0.26f * Mathf.Sin(d * 2.6f), top + d * 0.36f);
            }
            float hideBelow = top + CageH - 0.3f;
            // Kafeste bekleyiş: halkalar kafesin içinde yavaşça dönen, kıvrılan bir yol üstünde; kapı açılınca çıkış konumuna süzülür.
            _snakeIdleW = Mathf.MoveTowards(_snakeIdleW, _snakeIdle ? 1f : 0f, Time.unscaledDeltaTime * 2.2f);
            float idleW = Mathf.SmoothStep(0f, 1f, _snakeIdleW);
            Vector2 IdlePos(int r)
            {
                float th = t * 1.15f - r * 0.95f;
                float wob = 1f + 0.12f * Mathf.Sin(th * 3f + t * 2.1f);
                return new Vector2(w / 2 + 0.56f * wob * Mathf.Sin(th), top + 1.02f + 0.4f * wob * Mathf.Cos(th));
            }
            Vector2 Ring(int r)
            {
                var c = Disp((r & 1) == 0 ? _snakeCur[r / 2] : Vector2.Lerp(_snakeCur[r / 2], _snakeCur[r / 2 + 1], 0.5f));
                return idleW > 0.001f ? Vector2.Lerp(c, IdlePos(r), idleW) : c;
            }
            bool art = SnakeArt();
            // Yanma: kızarır, kömürleşir, büzülüp söner.
            float burn = _snakeBurn01;
            float shrink = burn >= 0f ? 1f - 0.35f * burn : 1f;
            // Kutlama (2026-12-07): iki kez şişip söner (ikincisi daha büyük), sonra eski boyuna döner.
            float party = _snakeParty01;
            if (party >= 0f) shrink *= 1f + 0.55f * Mathf.Sin(Mathf.PI * party) * (0.6f + 0.4f * Mathf.Abs(Mathf.Sin(party * Mathf.PI * 3f)));
            var bodyGroup = _snakeBody.GetComponent<CanvasGroup>(); // Unity nesnesinde ?? sahte null'ı yakalamaz
            if (bodyGroup == null) bodyGroup = _snakeBody.gameObject.AddComponent<CanvasGroup>();
            bodyGroup.alpha = burn >= 0f ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, burn)) : 1f;
            // 3D tek parça yılan (model varsa): halkalar baştan kuyruğa, kafeste kıvrılmış konumlarıyla.
            {
                _s3Rings.Clear();
                for (int r = 0; r < rings; r++)
                    _s3Rings.Add(Ring(r));
                var shake = Vector2.zero;
                if (_snakeGrace) shake += new Vector2(Mathf.Sin(t * 70f), Mathf.Cos(t * 53f)) * cs * 0.04f;
                if (burn >= 0f) shake += new Vector2(Mathf.Sin(t * 47f), Mathf.Cos(t * 61f)) * cs * 0.03f * (1f - burn);
                if (party >= 0f) shake += new Vector2(Mathf.Sin(t * 18f), Mathf.Abs(Mathf.Sin(t * 9f))) * cs * 0.12f * Mathf.Sin(Mathf.PI * party); // başını sallayıp zıplar
                if (Snake3DLayout(cell, cs, w, h, _s3Rings, hideBelow, shrink, t, shake))
                {
                    foreach (var sg in _snakeSegs) sg.gameObject.SetActive(false);
                    foreach (var sd in _snakeShadows) sd.gameObject.SetActive(false);
                    if (_snakeHead != null) _snakeHead.gameObject.SetActive(false);
                    return;
                }
            }
            bodyGroup.blocksRaycasts = false;
            // Çizim sırası kuyruktan başa (baş en üstte).
            int sib = 0;
            for (int r = rings - 1; r >= 0; r--)
            {
                Vector2 c = Ring(r);
                float along = rings > 1 ? r / (float)(rings - 1) : 0f;   // 0 baş … 1 kuyruk
                float size = cs * Mathf.Lerp(0.6f, 0.36f, along * along) * (c.y > top ? 0.85f : 1f) * shrink;
                bool show = c.y < hideBelow;
                var seg = _snakeSegs[r];
                var sh = _snakeShadows[r];
                seg.gameObject.SetActive(show && r > 0);
                sh.gameObject.SetActive(show);
                if (!show) continue;
                var p = cell(c);
                sh.rectTransform.sizeDelta = Vector2.one * size * 1.06f;
                Put(sh.rectTransform, p + new Vector2(0.05f, -0.07f) * cs);
                sh.transform.SetSiblingIndex(sib++);
                if (r == 0) continue;
                if (art)
                {
                    // Görselli gövde: pul başa doğru bakar (görselde yukarı); son halka kuyruk.
                    var prev = cell(Ring(r - 1));
                    var dir = prev - p;
                    float ang = dir.sqrMagnitude > 1e-6f ? Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f : 0f;
                    bool tail = r == rings - 1;
                    seg.sprite = tail ? _sTail : (r & 1) == 0 ? _sBody : _sBody2;
                    seg.rectTransform.sizeDelta = Vector2.one * size * (tail ? 1.5f : 1.22f);
                    seg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ang);
                    seg.color = SnakeTint(Color.white, t, r);
                    sh.gameObject.SetActive(false);
                }
                else
                {
                seg.rectTransform.sizeDelta = Vector2.one * size;
                // Pullu desen: halkalar sırayla açık/koyu yeşil, karın tarafı açık.
                seg.color = SnakeTint((r % 4 == 1) ? SnakeBelly : (r % 2 == 0 ? SnakeGreen : Color.Lerp(SnakeGreen, SnakeGreenDark, 0.35f)), t, r);
                }
                Put(seg.rectTransform, p);
                seg.transform.SetSiblingIndex(sib++);
            }
            for (int r = rings; r < _snakeSegs.Count; r++) { _snakeSegs[r].gameObject.SetActive(false); _snakeShadows[r].gameObject.SetActive(false); }
            if (_snakeHead == null) return;
            var hc = n > 0 ? Ring(0) : Vector2.zero;
            bool headShow = n > 0 && hc.y < hideBelow;
            _snakeHead.gameObject.SetActive(headShow);
            if (!headShow) return;
            var hp = cell(hc);
            float hs = cs * (hc.y > top ? 0.62f : 0.72f) * shrink;
            _snakeHead.color = SnakeTint(art ? Color.white : SnakeGreenDark, t, 0);
            if (art) { _snakeHead.sprite = _sHead; hs *= 1.45f; }
            // Çarpmak üzere (bekleme payı): baş titrer.
            if (_snakeGrace) hp += new Vector2(Mathf.Sin(t * 70f), Mathf.Cos(t * 53f)) * cs * 0.04f;
            if (burn >= 0f) hp += new Vector2(Mathf.Sin(t * 47f), Mathf.Cos(t * 61f)) * cs * 0.03f * (1f - burn);
            var hr = _snakeHead.rectTransform;
            hr.sizeDelta = Vector2.one * hs;
            Put(hr, hp);
            hr.SetAsLastSibling();
            // Yön (ekran): satır dizini aşağı artar → ekranda y ters.
            var fwd = new Vector2(_snakeHeadDir.x, -_snakeHeadDir.y);
            if (fwd == Vector2.zero) fwd = Vector2.up;
            var side = new Vector2(-fwd.y, fwd.x);
            float eo = hs * 0.22f, ef = hs * 0.16f, es = hs * 0.3f;
            void Eye(Image eye, Image pupil, float s)
            {
                var er = eye.rectTransform;
                er.anchorMin = er.anchorMax = new Vector2(0.5f, 0.5f);
                er.sizeDelta = Vector2.one * es;
                er.anchoredPosition = side * eo * s + fwd * ef;
                var pr = pupil.rectTransform;
                pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 0.5f);
                pr.sizeDelta = Vector2.one * es * 0.55f;
                pr.anchoredPosition = fwd * es * 0.18f;
            }
            Eye(_eyeL, _pupilL, 1f);
            Eye(_eyeR, _pupilR, -1f);
            _eyeL.gameObject.SetActive(!art);
            _eyeR.gameObject.SetActive(!art);
            if (art) { _tongue.gameObject.SetActive(false); return; } // görselin kendi yüzü var
            // Dil: arada bir dışarı uzanır.
            float flick = Mathf.Clamp01(Mathf.Sin(t * 9f) * 2f - 1.2f) * (Mathf.Repeat(t, 2.2f) < 0.9f ? 1f : 0f);
            var tr = _tongue.rectTransform;
            tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0.5f);
            float tl = hs * (0.18f + 0.32f * flick);
            bool vert = Mathf.Abs(fwd.y) > 0.5f;
            tr.sizeDelta = vert ? new Vector2(hs * 0.08f, tl) : new Vector2(tl, hs * 0.08f);
            tr.anchoredPosition = fwd * (hs * 0.42f + tl * 0.5f - hs * 0.15f);
            _tongue.gameObject.SetActive(flick > 0.05f);
        }
    }
}
