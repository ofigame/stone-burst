using System;
using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// Master V2 A2 oynanış sunumu: kaydırma girişi (eşik hücrenin %25'i, baskın eksen, eşitlikte yatay), özel taşa dokunma,
    /// tur olaylarının temel animasyonları (06_ANIMATION başlangıç süreleri), görev uçuşu, yıldız çubuğu, karıştırma, ipucu,
    /// kazanma ve kaybetme panelleri. Mantık <see cref="SwEngine"/>'de; burası yalnız olay listesini oynatır, sonunda tahtayı
    /// motorla eşitler. Girdi yalnız boştayken (01_CORE); duraklatınca animasyon durur.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        public event Action WinContinue;
        public event Action Retry;

        private SwEngine E => _data?.Engine;

        // Üst bölüm ve hedef referansları (Build* doldurur).
        private Text _movesText;
        private RectTransform _fill;
        private float _barK, _barTx0, _barTx1, _barY, _barH;
        private readonly Image[] _starImgs = new Image[3];
        private RectTransform[] _goalIcons = new RectTransform[0];
        private Text[] _goalCounts = new Text[0];
        private Image[] _goalChecks = new Image[0];
        private int[] _shownGoals = new int[0];

        // Tahta.
        private RectTransform _pieces, _fx, _input, _endPanel, _toast;
        private RectTransform[,] _views;
        private SwCell[,] _shown;
        private float _tk, _stoneSize, _crateSize, _tileH, _tileDy;
        private Sprite _tileSprite;

        private bool _busy, _dragging, _swiped, _hintOn;
        private SwPos _down;
        private Vector2 _downLocal;
        private float _idle;
        private int _anims, _flights;
        private Coroutine _hintRoutine;
        private readonly List<Coroutine> _running = new List<Coroutine>();

        public bool Busy => _busy;
        public bool EndVisible => _endPanel != null;

        public bool InputOpenForTest => InputOpen;
        private bool InputOpen => E != null && !_busy && E.Result == SwResult.Playing && _pause == null && _goalCard == null && _endPanel == null;

        // ---- kurulum (Rebuild çağırır) --------------------------------------------------------------------------------

        private void StopPlay()
        {
            StopAllCoroutines();
            _running.Clear();
            _cardRoutine = null; _hintRoutine = null;
            _busy = _dragging = _hintOn = false;
            _anims = _flights = 0;
            _endPanel = null;
        }

        private static Sprite _crateSprite;
        private static readonly Sprite[] _woodPieces = new Sprite[6];

        private static Sprite TexSprite(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            return tex == null ? null : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CrateSprite => _crateSprite != null ? _crateSprite : _crateSprite = TexSprite("DropHud/Crate/CrateWood");

        private static Sprite WoodPiece(int i) => _woodPieces[i] != null ? _woodPieces[i] : _woodPieces[i] = TexSprite("DropHud/Crate/WoodPiece" + i);

        private static readonly Dictionary<string, Sprite> _a3 = new Dictionary<string, Sprite>();
        /// <summary>A3 prototip görselleri (Master V2 assets/objects kopyası; yalnız geliştirme sürümü).</summary>
        private static Sprite A3(string name)
        {
            if (!_a3.TryGetValue(name, out var s) || s == null) _a3[name] = s = TexSprite("SwipeDev/a3_" + name);
            return s;
        }
        private static readonly Dictionary<string, Sprite> _a6 = new Dictionary<string, Sprite>();
        /// <summary>A6 geliştirme görselleri (Batch03/05/06 küçültülmüş; yalnız geliştirme sürümü, D9).</summary>
        private static Sprite A6(string name)
        {
            if (!_a6.TryGetValue(name, out var s) || s == null) _a6[name] = s = TexSprite("SwipeDev/a6_" + name);
            return s;
        }

        private static Sprite A7(string name) => A6Like("SwipeDev/a7_" + name);
        private static Sprite A6Like(string path)
        {
            if (!_a6.TryGetValue(path, out var s) || s == null) _a6[path] = s = TexSprite(path);
            return s;
        }

        private static Sprite _waterSprite, _sandSprite;
        private static Sprite WaterSprite => _waterSprite != null ? _waterSprite : _waterSprite = TexSprite("SwipeDev/a7_goal_water"); // paket Batch06 water_drop_final
        private static Sprite SandSprite => _sandSprite != null ? _sandSprite : _sandSprite = TexSprite("DropHud/Snake/food_sand");
        private static readonly Sprite[] _steelPieces = new Sprite[6];
        private static Sprite SteelPiece(int i) => _steelPieces[i] != null ? _steelPieces[i] : _steelPieces[i] = TexSprite("DropHud/Crate/SteelPiece" + i);

        /// <summary>Hedef simgesi: renk taşı ya da engel (k ahşap, s çelik, i buz, c buzlu kasa, g kafes, j hazine).</summary>
        public static Sprite GoalSprite(char c) => c switch
        {
            'k' => CrateSprite,
            's' => CrateSteelSprite,
            'i' => A3("ice_intact"),
            'c' => A3("ice_intact"),
            'g' => A3("chain_lock"),
            'j' => A3("chest_closed"),
            'v' => A6("barrel_intact"),
            'd' => A6("door_intact"),
            'n' => A6("energy_intact"),
            'z' => A3("chain_lock"),
            'q' => TexSprite("SwipeDev/b09_gear"),
            'w' => WaterSprite,
            'a' => SandSprite,
            'o' => A3("steel_cracked"), // Level Art L01: soğumuş kaya (nihai kaya simgesi eksik; kanaldaki kaya görseliyle aynı)
            _ => StoneSprite(c),
        };

/// <summary>
        /// Hedef simgesi büyütmesi: görselin saydam payını telafi eder (görünür alan ölçümü: hazine %57, varil %68, kapı %70,
        /// enerji %71, su %75, kum %53, kilit %89). Simgeler aynı görünür boyda durur (kullanıcı 2026-12-12).
        /// </summary>
        public static float GoalIconScale(char c) => c switch
        {
            'j' => 1.6f, 'v' => 1.4f, 'd' => 1.38f, 'n' => 1.36f, 'w' => 1.25f, 'a' => 1.6f, 'z' => 1.1f, 'g' => 1.1f, _ => 1f,
        };

        public static char GoalChar(SwGoal g) => g.Kind switch
        {
            SwGoalKind.Wood => 'k', SwGoalKind.Steel => 's', SwGoalKind.Ice => 'i', SwGoalKind.IceCrate => 'c',
            SwGoalKind.Cage => 'g', SwGoalKind.Chest => 'j', SwGoalKind.Water => 'w', SwGoalKind.Sand => 'a',
            SwGoalKind.Barrel => 'v', SwGoalKind.Door => 'd', SwGoalKind.Energy => 'n', SwGoalKind.Chain => 'z', SwGoalKind.Gear => 'q', SwGoalKind.Rock => 'o', SwGoalKind.Tank => 'w', _ => g.Color,
        };

        /// <summary>Taş ve engel görünümlerini kurar (A1 statik verisi ya da motor tahtası).</summary>
        private void BuildPieces(float tk, float stoneSize, float crateSize)
        {
            var L = Layout;
            _tk = tk; _stoneSize = stoneSize; _crateSize = crateSize;
            _pieces = UiFactory.Rect("Pieces", _root);
            Place(_pieces, L.Grid.CenterX, L.Grid.CenterY, L.Grid.W, L.Grid.H);
            var mask = _pieces.gameObject.AddComponent<RectMask2D>();
            float pad = L.Cell * 0.3f;
            mask.padding = new Vector4(-pad, -pad, -pad, 0f); // yalnız üst kenar keser: dolum tahtanın üstünden iner
            int rows = _data.Grid.GetLength(0), cols = _data.Grid.GetLength(1);
            _views = new RectTransform[rows, cols];
            _shown = new SwCell[rows, cols];
            _slotsOn = E != null && _scene == null;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    var cell = E != null ? E.Cells[r, c] : new SwCell { Color = _data.Grid[r, c] };
                    _shown[r, c] = cell;
                    if (KeyAt(r, c, cell) == null) continue;
                    _views[r, c] = MakePiece(cell, r, c);
                }
            BuildSlots();
        }

        private bool _slotsOn;

        /// <summary>Yuva (ve karo/kasa) boyu hücreye oranı. Blok indirme 0,932; kullanıcı 2026-12-12 "boşluğu azalt": 0,97.</summary>
        private const float SlotRatio = 0.97f;

        /// <summary>
        /// Sabit hücre yuvaları (kullanıcı 2026-12-12: "tüm hücrelerin blok indirme tahtalarındaki gibi hücre alanları olsun"):
        /// her oynanır hücrenin altında taşla hareket etmeyen yuva; boşluk, kanal ve konsept sahnesi hücrelerinde yok.
        /// </summary>
        private void BuildSlots()
        {
            if (!_slotsOn) return;
            var layer = UiFactory.Rect("Slots", _root);
            Place(layer, Layout.Grid.CenterX, Layout.Grid.CenterY, Layout.Grid.W, Layout.Grid.H);
            layer.SetSiblingIndex(_pieces.GetSiblingIndex());
            float size = Layout.Cell * SlotRatio;
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    if (E.IsVoid(r, c) || E.ChannelAt(r, c)) continue;
                    var p = Local(r, c) + new Vector2(0.5f * _tk, 0f);
                    var img = UiFactory.Image("Slot", layer, SlotSprite, new Color(0.40f, 0.29f, 0.60f, 1f), true);
                    img.raycastTarget = false;
                    Place(img.rectTransform, p.x, p.y, size, size);
                }
        }

        private static Sprite _tileFace;

        /// <summary>Beyaz karonun gölgesiz düz yüzü (164×172 görselden x 8–155, üstten y 5–155); karo görseli değişmez, kırpılır.</summary>
        private static Sprite TileFace
        {
            get
            {
                if (_tileFace != null) return _tileFace;
                var full = Resources.Load<Sprite>("DropRef/tile_empty");
                if (full == null) return null;
                var tr = full.textureRect;
                float k = tr.width / 164f;
                return _tileFace = Sprite.Create(full.texture, new Rect(tr.x + 8f * k, tr.y + 17f * k, 147f * k, 150f * k), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            }
        }

        private static string Key(SwCell c) => c.IsEmpty ? null : $"{c.Color}{(int)c.Special}{(int)c.Obstacle}{c.Hp}{(int)c.Overlay}{c.OverlayHp}{c.Key}";

        /// <summary>Hücre görünüm anahtarı; kafesin yalnız sol-üst hücresinin görünümü vardır (2×2 tek parça).</summary>
        private string KeyAt(int r, int c, SwCell cell)
        {
            if (cell.Obstacle == SwObstacle.Cage && E != null && E.InBounds(new SwPos(r, c)))
            {
                bool origin = (r == 0 || _shownGroup(r - 1, c) != cell.Group) && (c == 0 || _shownGroup(r, c - 1) != cell.Group);
                return origin ? Key(cell) : null;
            }
            return Key(cell);
        }

        private int _shownGroup(int r, int c) => E.Cells[r, c].Obstacle == SwObstacle.Cage ? E.Cells[r, c].Group : -1;

        private Vector2 Local(int r, int c)
        {
            var (x, y) = Layout.CellCenter(c, r);
            return new Vector2(x - Layout.Grid.X - 0.5f * _tk, y - Layout.Grid.Y);
        }

        /// <summary>Hücre merkezi kök (tuval) koordinatında.</summary>
        private Vector2 RootPos(int r, int c) => Local(r, c) + new Vector2(Layout.Grid.X, Layout.Grid.Y);

        private RectTransform MakePiece(SwCell cell, int r, int c, float rowOverride = float.NaN)
        {
            var rt = UiFactory.Rect($"P{r}_{c}", _pieces);
            var p = Local(r, c);
            if (!float.IsNaN(rowOverride)) p.y = LocalRowY(rowOverride);
            Place(rt, p.x, p.y, _stoneSize, _stoneSize);
            if (cell.Obstacle != SwObstacle.None)
            {
                BuildObstacle(rt, cell, r, c);
                return rt;
            }
            if (cell.Special != SwSpecial.None) { AddCellBg(rt); AddSpecialOverlay(rt, cell.Special); return rt; }
            if (cell.IsKey && ModularKeys) { AddCellBg(rt); KtKey(rt, cell.Key); return rt; }
            if (cell.IsKey && ModularRuins) { AddCellBg(rt); MtKey(rt); return rt; }
            if (cell.IsKey)
            {
                AddCellBg(rt);
                // Anahtar (A6): taş değil; karosuz, parıltılı; birden çok anahtarda numara.
                var glow = UiFactory.Image("Glow", rt, UiArt.Circle, new Color(1f, 0.9f, 0.45f, 0.45f));
                glow.raycastTarget = false; UiFactory.Stretch(glow.rectTransform, -_stoneSize * 0.08f, -_stoneSize * 0.08f, -_stoneSize * 0.08f, -_stoneSize * 0.08f);
                var key = UiFactory.Image("Key", rt, A6("key"), Color.white);
                float kp = _stoneSize * 0.12f;
                key.preserveAspect = true; key.raycastTarget = false; UiFactory.Stretch(key.rectTransform, -kp, -kp, -kp, -kp);
                if (cell.Key > 1) NumberBadge(rt, cell.Key);
                return rt;
            }
            if (_tileSprite != null)
            {
                // Karo kendi oranında; yüz merkezi taş merkezinde (hücre merkezi taşın 0,5 tk sağında).
                var tile = UiFactory.Image("Tile", rt, _tileSprite, Color.white);
                tile.raycastTarget = false;
                // Gölgesiz yüz (kullanıcı 2026-12-12: "karoların gölgesi olmasın"): yalnız düz yüz, taş merkezinde.
                Place(tile.rectTransform, _stoneSize * 0.5f, _stoneSize * 0.5f, 147f * _tk, 150f * _tk);
            }
            // Blok indirme taşı (kullanıcı 2026-12-13: "taşlar blok indirmedeki gibi hareketli olsun ... taşlar biraz küçülecek karo
            // içinde"): taş karo yüzünün %80'i (BoardRenderer3D.StoneOnTop), altında sağ-alta kaymış yumuşak gölge; taş yerinde yalpalar,
            // karo içinde küçük daire çizerek kayar ve süzülür (BoardRenderer3D.Sway).
            var shadow = UiFactory.Image("GemShadow", rt, KatKat.View.FxKit.Glow, new Color(0f, 0f, 0f, 0.42f));
            shadow.raycastTarget = false;
            UiFactory.Stretch(shadow.rectTransform);
            var st = UiFactory.Image("Stone", rt, StoneSprite(cell.Color), Color.white);
            st.preserveAspect = true;
            UiFactory.Stretch(st.rectTransform);
            st.rectTransform.localScale = Vector3.one * StoneInK;
            if (!ReducedMotion) SwGemSway.Attach(st.rectTransform, shadow.rectTransform, Layout.Cell, StoneInK);
            else { shadow.rectTransform.anchoredPosition = new Vector2(0.14f, -0.14f) * Layout.Cell; shadow.rectTransform.localScale = Vector3.one * StoneInK * 0.8f; }
            if (cell.Overlay == SwOverlay.Ice) AddIce(rt, cell.OverlayHp < (E?.Level.HpIce ?? 1));
            if (cell.Overlay == SwOverlay.Chain) AddChain(rt);
            return rt;
        }

/// <summary>
        /// Hücre zemini: blok indirme tepsisindeki yuvanın (BoardRenderer3D.SlotMesh) birebir 2B karşılığı. Karo kenarı hücre
        /// adımının 0,955/1,025'i, köşe yarıçapı karo kenarının 0,16/0,955'i, ince pah halkası (kenarda biraz açık), yüz yukarıdan
        /// aşağı hafif koyulaşır (sahne ışığı). Yalnız renk mor zemine uyarlandı (kullanıcı 2026-12-12: "blok indirmenin bire bir
        /// aynısını yap, sadece boyutunu ve rengini uyarla"). Karolu taş ve kasa dışındaki her şeyin altında; nesneyle birlikte hareket eder.
        /// </summary>
        private void AddCellBg(RectTransform rt)
        {
            if (_slotsOn) return; // sabit yuva zaten altında
            float size = Layout.Cell * SlotRatio;
            float cx = _stoneSize * 0.5f + 0.5f * _tk, cy = _stoneSize * 0.5f;
            var img = UiFactory.Image("CellBg", rt, SlotSprite, new Color(0.40f, 0.29f, 0.60f, 1f), true);
            img.raycastTarget = false;
            Place(img.rectTransform, cx, cy, size, size);
            img.rectTransform.SetAsFirstSibling();
        }

        private static Sprite _slotSprite;

        /// <summary>Yuva görseli (beyaz tonlu; renk Image.color ile verilir). 192 px, köşe 0,16/0,955, pah 0,006/0,955.</summary>
        private static Sprite SlotSprite
        {
            get
            {
                if (_slotSprite != null) return _slotSprite;
                const int n = 192;
                float rad = 0.16f / 0.955f, bevel = 0.006f / 0.955f * n + 1.2f;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var q = new Vector2((x + 0.5f) / n - 0.5f, (y + 0.5f) / n - 0.5f);
                    float sd = KatKat.View.ProceduralArt.RoundedBoxSdf(q, 0.5f - 0.5f / n, rad) * n; // piksel; içeride negatif
                    float a = Mathf.Clamp01(0.5f - sd);
                    float v = 0.9f + 0.1f * ((float)y / (n - 1));                                     // üst açık, alt koyu (y yukarı)
                    float rim = Mathf.Clamp01(1f - (-sd) / bevel);                                    // pah halkası
                    v = Mathf.Lerp(v, Mathf.Min(1f, v + 0.07f), rim);
                    byte b = (byte)Mathf.RoundToInt(v * 255f);
                    px[y * n + x] = new Color32(b, b, b, (byte)Mathf.RoundToInt(a * 255f));
                }
                tex.SetPixels32(px); tex.Apply(false, true);
                return _slotSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            }
        }

        /// <summary>Zincir örtüsü (A6): taş üstünde çapraz iki zincir bandı ve kilit; taş görünür kalır.</summary>
        private void AddChain(RectTransform rt)
        {
            float s = _stoneSize;
            for (int k = -1; k <= 1; k += 2)
            {
                var band = UiFactory.Image("Chain", rt, null, new Color(0.62f, 0.64f, 0.7f, 0.95f));
                band.raycastTarget = false;
                Place(band.rectTransform, s * 0.5f, s * 0.5f, s * 1.18f, s * 0.13f);
                band.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f * k);
                var inner = UiFactory.Image("Link", band.rectTransform, null, new Color(0.38f, 0.39f, 0.45f, 0.95f));
                inner.raycastTarget = false; UiFactory.Stretch(inner.rectTransform, s * 0.02f, s * 0.035f, s * 0.02f, s * 0.035f);
            }
            var lk = UiFactory.Image("Lock", rt, A3("chain_lock"), Color.white);
            lk.preserveAspect = true; lk.raycastTarget = false;
            Place(lk.rectTransform, s * 0.5f, s * 0.5f, s * 0.46f, s * 0.46f);
        }

        /// <summary>Küçük numara rozeti (anahtar ve kapı eşleşmesi).</summary>
        private void NumberBadge(RectTransform rt, int n)
        {
            float s = _stoneSize * 0.36f;
            var b = UiFactory.Image("Num", rt, UiArt.Circle, new Color(0.25f, 0.12f, 0.45f, 0.95f));
            b.raycastTarget = false;
            Place(b.rectTransform, _stoneSize * 0.82f, _stoneSize * 0.82f, s, s);
            var t = UiFactory.Text("N", b.rectTransform, n.ToString(), Mathf.RoundToInt(s * 0.7f), Color.white, TextAnchor.MiddleCenter);
            UiFactory.Stretch(t.rectTransform);
        }

        /// <summary>Engel görünümü; can aşaması görselle (03_OBSTACLES): ahşap çatlak, çelik → çatlak çelik → ahşap, buzlu kasa buz sonra ahşap.</summary>
        private void BuildObstacle(RectTransform rt, SwCell cell, int r, int c)
        {
            var lv = E?.Level;
            float e = (_crateSize - _stoneSize) * 0.5f;
            Image Full(string name, Sprite s, float a = 1f, float grow = 0f)
            {
                var img = UiFactory.Image(name, rt, s, new Color(1f, 1f, 1f, a));
                img.preserveAspect = true; img.raycastTarget = false;
                float g = e + grow;
                UiFactory.Stretch(img.rectTransform, -g, -g, -g, -g);
                return img;
            }
            // Görsel saydam payı: görünür alan hücrenin ~%86'sı olacak biçimde büyüt (hücre zemini çevresinde görünür kalır).
            float Grow(float visible, float target = 0.86f) => _crateSize * (target / visible - 1f) * 0.5f;
            bool crate = cell.Obstacle == SwObstacle.Wood || cell.Obstacle == SwObstacle.Steel || cell.Obstacle == SwObstacle.IceCrate || cell.Obstacle == SwObstacle.Cage;
            if (SceneObstacle(rt, cell, r, c)) return; // konsept sahnesi: engel konseptten kesitle
            if (!crate && !(E != null && E.IsVoid(r, c))) AddCellBg(rt); // boşluk mekanizması yuvasız (Level Art)
            switch (cell.Obstacle)
            {
                case SwObstacle.Wood:
                    if (ModularVolcano && LvStone(rt, cell)) break;
                    Full("Crate", CrateSprite); // blok indirme kasası (kullanıcı 2026-12-13)
                    break;
                case SwObstacle.Steel:
                    int max = lv?.HpSteel ?? 2;
                    if (ModularMine) { MnPlug(rt, cell.Hp < max); break; }
                    if (ModularSand) { SdPlug(rt, cell.Hp, max); break; }
                    Full("Crate", cell.Hp > 1 ? CrateSteelSprite : CrateSprite); // blok indirme: çelik kasa ilk vuruşta ahşaba döner
                    break;
                case SwObstacle.IceCrate:
                    int icy = (lv?.HpIceCrate ?? 2) / 2; // önce buz katmanları, sonra ahşap
                    int woodHp = Mathf.Min(cell.Hp, (lv?.HpIceCrate ?? 2) - icy);
                    Full("Crate", CrateSprite);
                    if (cell.Hp > (lv?.HpIceCrate ?? 2) - icy) AddIce(rt, cell.Hp < (lv?.HpIceCrate ?? 2));
                    break;
                case SwObstacle.Barrel:
                    Full("Barrel", A6("barrel_intact"), 1f, Grow(0.68f));
                    break;
                case SwObstacle.Door:
                    if (ModularKeys) { KtDoor(rt, cell.Key); break; }
                    if (ModularEnergy) { EnDoor(rt); break; }
                    if (ModularRuins) { MtDoor(rt); break; }
                    Full("Door", A6("door_intact"), 1f, Grow(0.70f));
                    if (HasTwoDoors()) NumberBadge(rt, cell.Key);
                    break;
                case SwObstacle.Energy:
                {
                    int maxE = lv?.HpEnergy ?? 3;
                    if (ModularEnergy) { EnTube(rt, cell.Hp, maxE); break; }
                    Full("Energy", A6(cell.Hp >= maxE ? "energy_intact" : cell.Hp == 1 ? "energy_critical" : "energy_damaged"), 1f, Grow(0.71f));
                    if (cell.Color != '\0')
                    {
                        var dot = UiFactory.Image("Want", rt, StoneSprite(cell.Color), Color.white);
                        dot.preserveAspect = true; dot.raycastTarget = false;
                        Place(dot.rectTransform, _stoneSize * 0.2f, _stoneSize * 0.8f, _stoneSize * 0.38f, _stoneSize * 0.38f);
                    }
                    var eh = UiFactory.Text("Hp", rt, cell.Hp.ToString(), Mathf.RoundToInt(_stoneSize * 0.3f), Color.white, TextAnchor.MiddleCenter);
                    Place(eh.rectTransform, _stoneSize * 0.8f, _stoneSize * 0.2f, _stoneSize * 0.4f, _stoneSize * 0.34f);
                    break;
                }
                case SwObstacle.Gear when E != null && E.IsVoid(r, c) && ModularMill:
                    MlLever(rt, cell, lv?.HpGear ?? 4);
                    break;
                case SwObstacle.Gear when E != null && E.IsVoid(r, c) && ModularMine:
                    MnGear(rt, cell, lv?.HpGear ?? 4);
                    break;
                case SwObstacle.Gear when E != null && E.IsVoid(r, c):
                    BuildVoidGear(rt, cell, r, c);
                    break;
                case SwObstacle.Gear:
                {
                    // Dişli (D6): her dönüş 90°; kalan dönüş sayısı ve eşleştiği kapı/vana numarası.
                    int maxG = lv?.HpGear ?? 4;
                    var gear = Full("Gear", TexSprite("SwipeDev/b09_gear"), 1f, Grow(0.94f, 0.84f));
                    gear.rectTransform.localRotation = Quaternion.Euler(0, 0, -90f * (maxG - cell.Hp));
                    var gh = UiFactory.Text("Hp", rt, cell.Hp.ToString(), Mathf.RoundToInt(_stoneSize * 0.3f), Color.white, TextAnchor.MiddleCenter);
                    Place(gh.rectTransform, _stoneSize * 0.5f, _stoneSize * 0.5f, _stoneSize * 0.4f, _stoneSize * 0.34f);
                    if (cell.Key > 1) NumberBadge(rt, cell.Key);
                    break;
                }
                case SwObstacle.Valve when ModularMine || ModularMill:
                    MnValve(rt);
                    break;
                case SwObstacle.Valve:
                    Full("Valve", A7("valve_closed"), 1f, Grow(0.96f, 0.86f));
                    if (cell.Key > 1) NumberBadge(rt, cell.Key);
                    break;
                case SwObstacle.Chest:
                    if (ModularChest) { TrChest(rt, cell.Hp, lv?.HpChest ?? 5); break; }
                    var ch = Full("Chest", A3("chest_closed"), 1f, Grow(0.57f));
                    if (cell.Hp < (lv?.HpChest ?? 2)) ch.color = new Color(0.85f, 0.8f, 0.75f);
                    break;
                case SwObstacle.Cage:
                {
                    // 2×2 tek parça: sol-üst hücre görünümü bloğun ortasına taşınır.
                    var (bh, bw) = CageDims(r, c, cell); // 2×2 ya da Level Art dikdörtgen kapı/kafes
                    var p1 = Local(r + bh - 1, c + bw - 1);
                    var p0 = Local(r, c);
                    rt.anchoredPosition = (p0 + p1) * 0.5f;
                    if (E != null && E.IsVoid(r, c)) rt.anchoredPosition = VoidCenter(r, c); // Level Art W04: boşluğun ortasında
                    float size = Mathf.Abs(p1.y - p0.y) + _crateSize;
                    rt.sizeDelta = new Vector2(Mathf.Abs(p1.x - p0.x) + _crateSize, size);
                    if (ModularIceCave) { IcCage(rt, cell.Hp, lv?.HpCage ?? 3); break; }
                    if (ModularEnergy) { EnCage(rt); break; }
                    if (ModularMine) { MnCage(rt); break; }
                    if (ModularDam) { DmCage(rt, cell.Hp, lv?.HpCage ?? 3); break; }
                    if (ModularVolcano) { LvCage(rt, cell.Hp, lv?.HpCage ?? 2); break; }
                    var bg = UiFactory.Image("CageBg", rt, null, new Color(0.12f, 0.08f, 0.25f, 0.82f));
                    bg.raycastTarget = false; UiFactory.Stretch(bg.rectTransform);
                    for (int i = 0; i < 5; i++)
                    {
                        var bar = UiFactory.Image("Bar", rt, null, new Color(0.72f, 0.74f, 0.82f));
                        bar.raycastTarget = false;
                        Place(bar.rectTransform, size * (0.14f + i * 0.18f), size * 0.5f, size * 0.05f, size * 0.86f);
                    }
                    var lockImg = UiFactory.Image("Lock", rt, A3("chain_lock"), Color.white);
                    lockImg.preserveAspect = true; lockImg.raycastTarget = false;
                    Place(lockImg.rectTransform, size * 0.5f, size * 0.42f, size * 0.46f, size * 0.46f);
                    var hp = UiFactory.Text("Hp", rt, cell.Hp.ToString(), Mathf.RoundToInt(size * 0.2f), Color.white, TextAnchor.MiddleCenter);
                    Place(hp.rectTransform, size * 0.5f, size * 0.84f, size * 0.4f, size * 0.26f);
                    break;
                }
            }
        }

        /// <summary>Buz örtüsü (taş ya da buzlu kasa üstünde); son katmanda çatlak görünüm.</summary>
        private void AddIce(RectTransform rt, bool cracked)
        {
            // Blok indirmenin buz kapağı (kullanıcı 2026-12-13): saydam, kırağılı, kabarcıklı; kalın kat çatlaklı.
            var ice = UiFactory.Image("Ice", rt, IceCapSprite(cracked ? 1 : 2), Color.white);
            ice.preserveAspect = true; ice.raycastTarget = false;
            float e = (_crateSize - _stoneSize) * 0.5f + _crateSize * 0.02f;
            UiFactory.Stretch(ice.rectTransform, -e, -e, -e, -e);
        }

        private float LocalRowY(float row)
        {
            // Satır aralığı sabit: 0. ve 1. satır merkezlerinden doğrusal (satır < 0 tahtanın üstü).
            float y0 = Local(0, 0).y, y1 = Layout.Grid.H > 0 && E != null && E.Rows > 1 ? Local(1, 0).y : y0 - Layout.Cell;
            return y0 + (y1 - y0) * row;
        }

        private void AddSpecialOverlay(RectTransform rt, SwSpecial k)
        {
            var spr = k switch
            {
                SwSpecial.Bomb => A3("bomb"),
                SwSpecial.Prism => A3("prism"),
                SwSpecial.RocketH => A3("rocket_horizontal"),
                SwSpecial.RocketV => A3("rocket_vertical"),
                SwSpecial.Hunter => A3("hunter"),
                SwSpecial.Lightning => A3("lightning"),
                SwSpecial.Vortex => A3("vortex"),
                _ => DevSprite("b09_rocket"),
            };
            // Özel taş renksiz: altında taş yok, görsel karo yüzünü tam kaplar (kullanıcı kararı 2026-12-11).
            foreach (var child in new[] { "Stone", "Tile" }) { var t = rt.Find(child); if (t != null) t.gameObject.SetActive(false); }
            var o = UiFactory.Image("Special", rt, spr, Color.white);
            o.preserveAspect = true; o.raycastTarget = false;
            float sz = _crateSize * 1.02f;
            Place(o.rectTransform, _stoneSize * 0.5f, _stoneSize * 0.5f, sz, sz);
        }

        /// <summary>Rebuild sonu: giriş yüzeyi ve efekt katmanı (motorlu bölümde).</summary>
        private void AfterRebuild()
        {
            if (E == null) return;
            var L = Layout;
            BuildFloor();
            BuildEnv();
            BuildPipe();
            var hit = UiFactory.Image("Input", _root, null, new Color(0, 0, 0, 0));
            Place(hit.rectTransform, L.Grid.CenterX, L.Grid.CenterY, L.Grid.W, L.Grid.H);
            hit.raycastTarget = true;
            hit.gameObject.AddComponent<SwipeInput>().Screen = this;
            _input = hit.rectTransform;
            _fx = UiFactory.Stretch(UiFactory.Rect("Fx", _root));
            _shownGoals = new int[E.Goals.Count];
            for (int i = 0; i < E.Goals.Count; i++) _shownGoals[i] = E.Goals[i].Remaining;
            for (int i = 0; i < _shownGoals.Length; i++) SetGoalCount(i, _shownGoals[i], false);
            SetProgress(E.Progress);
            _idle = 0f;
            if (E.Result == SwResult.Win) ReportWin();
            if (E.Result != SwResult.Playing) ShowEnd(E.Result == SwResult.Win);
        }

        // ---- üst bölüm güncellemeleri ---------------------------------------------------------------------------------

        private void SetMoves(int m) { if (_movesText != null) _movesText.text = m.ToString(); }

        private void SetProgress(float p)
        {
            p = Mathf.Clamp01(p);
            if (_fill != null)
            {
                float fw = Mathf.Max(50f * _barK, p * (_barTx1 - _barTx0));
                Place(_fill, _barTx0 + fw * 0.5f, _barY, fw, _barH);
            }
            for (int i = 0; i < 3; i++)
                if (_starImgs[i] != null) _starImgs[i].sprite = DevSprite(p >= (i + 1) / 3f ? "b09_star_full" : "b09_star_empty");
        }

        private void SetGoalCount(int i, int v, bool pulse)
        {
            if (i < 0 || i >= _goalCounts.Length || _goalCounts[i] == null) return;
            v = Mathf.Max(0, v);
            _goalCounts[i].text = v.ToString();
            _goalCounts[i].gameObject.SetActive(v > 0);
            if (_goalChecks[i] != null) _goalChecks[i].gameObject.SetActive(v == 0);
            if (pulse && _goalIcons[i] != null) Go(Pulse(_goalIcons[i], 1.18f, 0.12f));
        }

        // ---- giriş ----------------------------------------------------------------------------------------------------

        /// <summary>Tahta üstündeki saydam yüzeyin olay köprüsü.</summary>
        private sealed class SwipeInput : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
        {
            public SwipeScreen Screen;
            public void OnPointerDown(PointerEventData e) => Screen.OnDown(e);
            public void OnDrag(PointerEventData e) => Screen.OnDragged(e);
            public void OnPointerUp(PointerEventData e) => Screen.OnUp(e);
        }

        private bool ToLocal(PointerEventData e, out Vector2 lp) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_input, e.position, Canvas.worldCamera, out lp);

        private bool CellAt(Vector2 lp, out SwPos p)
        {
            p = default;
            float gx = lp.x + Layout.Grid.W * 0.5f + Layout.Grid.X, gy = lp.y + Layout.Grid.H * 0.5f + Layout.Grid.Y;
            int bc = -1, br = -1; float dc = float.MaxValue, dr = float.MaxValue;
            for (int c = 0; c < E.Cols; c++) { float d = Mathf.Abs(Layout.CellCenter(c, 0).x - gx); if (d < dc) { dc = d; bc = c; } }
            for (int r = 0; r < E.Rows; r++) { float d = Mathf.Abs(Layout.CellCenter(0, r).y - gy); if (d < dr) { dr = d; br = r; } }
            if (dc > Layout.Cell * 0.6f || dr > Layout.Cell * 0.6f) return false;
            p = new SwPos(br, bc);
            return true;
        }

        private void OnDown(PointerEventData e)
        {
            ClearHint();
            _idle = 0f;
            if (!InputOpen || !ToLocal(e, out var lp) || !CellAt(lp, out var p)) return;
            if (_armed != SwBooster.None && _armed != SwBooster.Swap) { Go(PlayBooster(_armed, p, p)); return; }
            if (_armed == SwBooster.Swap && _swapFirst.HasValue && _swapFirst.Value.Adjacent(p)) { var a0 = _swapFirst.Value; Go(PlayBooster(SwBooster.Swap, a0, p)); return; }
            _dragging = true; _swiped = false; _down = p; _downLocal = lp;
        }

        private void OnDragged(PointerEventData e)
        {
            if (!_dragging || _swiped || !InputOpen || !ToLocal(e, out var lp)) return;
            var d = lp - _downLocal;
            float th = Layout.Cell * 0.25f; // 01_CORE: hücre genişliğinin %25'i
            if (Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)) < th) return;
            _swiped = true;
            SwPos to = Mathf.Abs(d.x) >= Mathf.Abs(d.y)
                ? new SwPos(_down.R, _down.C + (d.x > 0 ? 1 : -1))
                : new SwPos(_down.R + (d.y > 0 ? -1 : 1), _down.C); // tuvalde y yukarı, satır 0 üstte
            if (!E.InBounds(to) || !E.At(_down).HasStone || !E.At(to).HasStone) { Sfx?.Invoke("ui-button"); return; }
            if (_armed == SwBooster.Swap) { Go(PlayBooster(SwBooster.Swap, _down, to)); return; }
            Go(PlaySwap(_down, to));
        }

        private void OnUp(PointerEventData e)
        {
            bool tap = _dragging && !_swiped;
            _dragging = false;
            if (!tap || !InputOpen) return;
            if (_armed == SwBooster.Swap) { SwapPick(_down); return; }
            if (E.At(_down).IsSpecial) Go(PlayTap(_down));
        }

        // ---- ipucu ----------------------------------------------------------------------------------------------------

        private float HintDelay => E != null && E.Level.Id == 1 && E.Turns == 0 ? 2f : 5f;

        private void TickPlay()
        {
            WaveLiquid();
            if (!InputOpen || _dragging || _hintOn) { if (!InputOpen) _idle = 0f; return; }
            _idle += Time.deltaTime;
            if (_idle < HintDelay || !E.FindHint(out var a, out var b)) return;
            _hintOn = true;
            _hintRoutine = StartCoroutine(Hint(a, b));
        }

        private IEnumerator Hint(SwPos a, SwPos b)
        {
            var va = _views[a.R, a.C]; var vb = _views[b.R, b.C];
            Vector2 dir = a == b ? Vector2.zero : (RootPos(b.R, b.C) - RootPos(a.R, a.C)).normalized;
            float amp = Layout.Cell * 0.09f;
            Vector2 pa = va != null ? va.anchoredPosition : default, pb = vb != null ? vb.anchoredPosition : default;
            for (float t = 0; _hintOn; t += Time.deltaTime)
            {
                float s = Mathf.Sin(t * 7f) * (Mathf.Repeat(t, 2.4f) < 1.2f ? 1f : 0f);
                if (a == b) { if (va != null) va.localScale = Vector3.one * (1f + 0.08f * Mathf.Abs(s)); }
                else
                {
                    if (va != null) va.anchoredPosition = pa + dir * amp * Mathf.Max(0, s);
                    if (vb != null) vb.anchoredPosition = pb - dir * amp * Mathf.Max(0, s);
                }
                yield return null;
            }
        }

        private void ClearHint()
        {
            if (!_hintOn) return;
            _hintOn = false;
            if (_hintRoutine != null) StopCoroutine(_hintRoutine);
            _hintRoutine = null;
            if (_views == null) return;
            for (int r = 0; r < _views.GetLength(0); r++)
                for (int c = 0; c < _views.GetLength(1); c++)
                {
                    var v = _views[r, c];
                    if (v == null) continue;
                    v.localScale = Vector3.one;
                    v.anchoredPosition = Local(r, c);
                }
        }

        // ---- zamanlama yardımcıları (duraklatınca durur) --------------------------------------------------------------

        private void Go(IEnumerator e) => StartCoroutine(Track(e));

        private IEnumerator Track(IEnumerator e) { _anims++; try { yield return e; } finally { _anims--; } }

        private IEnumerator Wait(float s) { for (float t = 0; t < s;) { if (_pause == null) t += Time.deltaTime * Pace; yield return null; } }

        private IEnumerator Tween(float dur, Action<float> step)
        {
            for (float t = 0; t < dur;) { if (_pause == null) t += Time.deltaTime * Pace; step(Mathf.Clamp01(t / dur)); yield return null; }
            step(1f);
        }

        private static float EaseOut(float t) => 1f - (1f - t) * (1f - t);

        private IEnumerator Pulse(RectTransform rt, float peak, float dur)
        {
            yield return Tween(dur, t => { if (rt != null) rt.localScale = Vector3.one * Mathf.Lerp(peak, 1f, t); });
        }

        private void HapticLevel(int level) { if (GetVibration()) KatKat.Game.Haptics.Level(level); }

        // ---- tur oynatma ----------------------------------------------------------------------------------------------

        private IEnumerator PlaySwap(SwPos a, SwPos b)
        {
            _busy = true;
            var va = _views[a.R, a.C]; var vb = _views[b.R, b.C];
            Vector2 pa = Local(a.R, a.C), pb = Local(b.R, b.C);
            var t = E.Swap(a, b);
            Sfx?.Invoke("stone-swap");
            yield return Tween(0.14f, x => { float k = EaseOut(x); if (va) va.anchoredPosition = Vector2.Lerp(pa, pb, k); if (vb) vb.anchoredPosition = Vector2.Lerp(pb, pa, k); });
            if (!t.Valid)
            {
                HapticLevel(2); // geçersiz: 140 ms dönüş, kısa 40 ms titreşim, hamle yok
                yield return Tween(0.14f, x => { float k = EaseOut(x); if (va) va.anchoredPosition = Vector2.Lerp(pb, pa, k); if (vb) vb.anchoredPosition = Vector2.Lerp(pa, pb, k); });
                _busy = false; _idle = 0f;
                yield break;
            }
            _views[a.R, a.C] = vb; _views[b.R, b.C] = va;
            (_shown[a.R, a.C], _shown[b.R, b.C]) = (_shown[b.R, b.C], _shown[a.R, a.C]);
            yield return PlayTurn(t);
        }

        private IEnumerator PlayTap(SwPos p)
        {
            _busy = true;
            var t = E.Tap(p);
            if (!t.Valid) { _busy = false; yield break; }
            yield return PlayTurn(t);
        }

        private IEnumerator PlayTurn(SwTurn t)
        {
            SetMoves(t.MovesLeft);
            HapticLevel(0);
            for (int i = 0; i <= t.Waves.Count; i++)
            {
                if (i == t.ConveyorAt) yield return PlayConveyor();
                if (i < t.Waves.Count) yield return PlayWave(t.Waves[i], i);
            }
            // Enerji/şarjla oluşan yıldırım ve girdap (tur sonu).
            foreach (var b in t.Created)
            {
                var v = _views[b.P.R, b.P.C];
                _shown[b.P.R, b.P.C].Special = b.Kind;
                if (v == null) continue;
                AddSpecialOverlay(v, b.Kind);
                Sfx?.Invoke("bomb-charge");
                yield return Pulse(v, 1.2f, 0.2f);
            }
            if (!t.PhaseChanged) SyncViews();   // aşama değiştiyse motor yeni tahtada: görünüm PlayPhase ile yeniden kurulur
            if (t.Pipe != null) yield return PlayPipe(t.Pipe);
            if (t.Env != null) yield return PlayEnv(t.Env);
            for (float w = 0; FxFlying && w < 1.6f; w += Time.deltaTime) yield return null;
            if (t.PhaseChanged) { yield return PlayPhase(); yield break; }
            // Depo hedefleri sayacı su animasyonuyla birlikte iner (SwipeScreen.Modular ApplyModular).
            for (int i = 0; i < E.Goals.Count; i++) if (_shownGoals[i] != E.Goals[i].Remaining && !(E.Goals[i].Kind == SwGoalKind.Tank && _tanks.Count > 0)) { _shownGoals[i] = E.Goals[i].Remaining; SetGoalCount(i, _shownGoals[i], false); }
            SetProgress(E.Progress);
            if (t.Shuffled) yield return PlayShuffle();
            if (t.SafetyRebuild) Debug.LogWarning("[SwipeA2] " + string.Join(" | ", E.Errors));
            if (E.Result != SwResult.Playing)
            {
                if (E.Result == SwResult.Win) ReportWin();          // kayıt önce (ödeme), animasyon sonra
                else if (!ReferenceEquals(_reportedFor, E)) { _reportedFor = E; Lost?.Invoke(E); }
                yield return Wait(0.2f);
                if (E.Result == SwResult.Win && E.MovesLeft > 0) yield return FinalPower();
                Sfx?.Invoke(E.Result == SwResult.Win ? "win-jingle" : "lose-jingle");
                HapticLevel(E.Result == SwResult.Win ? 2 : 1);
                ShowEnd(E.Result == SwResult.Win);
            }
            _busy = false;
            _idle = 0f;
        }

        /// <summary>Ateş merkezinden d hücre uzaktaki darbenin gecikmesi (s): roket 100 + 45/hücre (≤450), bomba 120 + halka, prizma 180 + 35 aralık.</summary>
        /// <summary>Özel taş yavaşlatması (kullanıcı 2026-12-12: "çok hızlı olmasın"; normal kırılış ve düşüş hızlı kalır).</summary>
        private const float SpK = 1.7f;

        private static float HitTime(SwSpecial k, int d) => SpK * HitTime0(k, d);

        private static float HitTime0(SwSpecial k, int d) => k switch
        {
            SwSpecial.RocketH or SwSpecial.RocketV => KatKat.View.BoosterFxConfig.Current.RocketArriveMs(d) / 1000f / SpK, // blok indirme roketi (DropStatics)
            SwSpecial.Bomb => 0.12f + d * 0.06f,
            SwSpecial.Prism => 0.18f + d * 0.035f,
            SwSpecial.Hunter or SwSpecial.Lightning => 0.3f + d * 0.03f,
            SwSpecial.Vortex => 0.22f + d * 0.05f,
            _ => 0f,
        };

        /// <summary>Ateş başına darbe gecikmesi: hedef seçen ateşler (avcı, yıldırım, birleşimleri) uçuş sonrası.</summary>
        private static float HitTime(SwFire f, int d)
        {
            if (f.Targets.Count == 0) return HitTime(f.Kind, d);
            if (!f.IsCombo && f.Kind == SwSpecial.Hunter) return SpK * 0.52f;                 // 120 kalkış + 400 kavis, sonra temas
            if (!f.IsCombo && f.Kind == SwSpecial.Lightning) return SpK * (0.12f + d * 0.035f); // dallanan enerji, hedefler sırayla
            return SpK * (0.3f + d * 0.03f);
        }

        private IEnumerator PlayWave(SwWave w, int waveIndex)
        {
            var start = new float[w.Fires.Count];
            for (int i = 0; i < w.Fires.Count; i++)
            {
                var f = w.Fires[i];
                start[i] = f.Parent < 0 ? 0f : start[f.Parent] + HitTime(w.Fires[f.Parent], f.ParentDelay);
            }
            float end = 0.27f;
            bool anyMatch = false;
            var dplan = DropPlan(w, start, waveIndex);
            Vector2 energySum = Vector2.zero; int energyN = 0;

            for (int i = 0; i < w.Fires.Count; i++) { Go(FireFx(w.Fires[i], start[i])); end = Mathf.Max(end, start[i] + SpK * (w.Fires[i].Kind == SwSpecial.Hunter ? 0.7f : 0.5f)); }

            // Prizma birleşimi: dönüşen taşlar özel görünüm alır (kendi ateşleri sonra kırar).
            var convKind = new Dictionary<SwPos, SwSpecial>();
            foreach (var f in w.Fires) if (f.Parent >= 0) convKind[f.P] = f.Kind;
            for (int i = 0; i < w.Fires.Count; i++)
                foreach (var q in w.Fires[i].Converted)
                {
                    var v = _views[q.R, q.C];
                    if (v != null && convKind.TryGetValue(q, out var ck)) Go(ConvertFx(v, ck, start[i] + HitTime(w.Fires[i], q.Distance(w.Fires[i].P))));
                }
            // Büyük grup → özel taş: grubun taşları doğum hücresine akar (kullanıcı 2026-12-12: "özel nesne gelişi animasyonlu").
            var mergeTo = MergeTargets(w);
            // Tapınak (M01): anahtar çıkışta → kapıya uçar (kullanıcı 2026-12-13).
            Vector2? doorAt = null;
            if (ModularRuins && !ReducedMotion) foreach (var h in w.Hits) if (h.What == SwGoalKind.Door) { doorAt = RootPos(h.P.R, h.P.C); break; }
            if (ModularRuins) { _mtDoorGrow = _mtKeyIn = true; } // anahtar uçuşu varsa MtKeyToDoor sıfırlar
            // Önce ateşlenen kaynak taşlar, sonra girdap çekimi, sonra diğer kırılışlar (motor sırası).
            var ordered = new List<SwClear>();
            foreach (var c in w.Clears) if (c.Source) ordered.Add(c);
            foreach (var c in w.Clears) if (!c.Source) ordered.Add(c);
            int sources = 0; foreach (var c in w.Clears) if (c.Source) sources++;
            int idx = 0;
            foreach (var c in ordered)
            {
                if (idx++ == sources)
                    for (int i = 0; i < w.Fires.Count; i++)
                        foreach (var m in w.Fires[i].Pulls)
                        {
                            var pv = _views[m.From.R, m.From.C];
                            _views[m.To.R, m.To.C] = pv; _shown[m.To.R, m.To.C] = _shown[m.From.R, m.From.C];
                            _views[m.From.R, m.From.C] = null; _shown[m.From.R, m.From.C] = default;
                            if (pv) Go(MoveFx(pv, Local(m.From.R, m.From.C), Local(m.To.R, m.To.C), start[i] + 0.05f, 0.15f));
                        }
                float at = 0f;
                if (c.Fire >= 0) { var f = w.Fires[c.Fire]; at = c.Source ? start[c.Fire] : start[c.Fire] + HitTime(f, c.Delay); }
                else anyMatch = true;
                end = Mathf.Max(end, at + 0.27f);
                var v = _views[c.P.R, c.P.C];
                _views[c.P.R, c.P.C] = null; _shown[c.P.R, c.P.C] = default;
                if (v == null) continue;
                bool merge = c.Fire < 0 && mergeTo.ContainsKey(c.P);
                if (c.Fire < 0 && mergeTo.TryGetValue(c.P, out var mt)) { Go(MergeFx(v, c, mt)); end = Mathf.Max(end, 0.34f); }
                else if (c.Color == 'K' && doorAt.HasValue) { Go(MtKeyToDoor(v, doorAt.Value)); end = Mathf.Max(end, 2.4f); }
                else if (dplan.TryGetValue(c, out var dp))
                {
                    // Blok indirme kırılışı (StoneBlast): taş yükselir, gerilir, kırılır; her taş hedefine uçar.
                    Go(DropClear(v, c, dp.Start, dp.Args));
                    end = Mathf.Max(end, dp.Start + dp.Args.BurstAt / 1000f + 0.04f);
                }
                else Go(ClearFx(v, c, at));
                if (c.Goal < 0 && !merge && !dplan.ContainsKey(c)) { energySum += RootPos(c.P.R, c.P.C); energyN++; }
            }
            if (sources == w.Clears.Count)
                for (int i = 0; i < w.Fires.Count; i++)
                    foreach (var m in w.Fires[i].Pulls)
                    {
                        var pv = _views[m.From.R, m.From.C];
                        _views[m.To.R, m.To.C] = pv; _shown[m.To.R, m.To.C] = _shown[m.From.R, m.From.C];
                        _views[m.From.R, m.From.C] = null; _shown[m.From.R, m.From.C] = default;
                        if (pv) Go(MoveFx(pv, Local(m.From.R, m.From.C), Local(m.To.R, m.To.C), start[i] + 0.05f, 0.15f));
                    }
            foreach (var h in w.Hits)
            {
                float at = h.Fire >= 0 ? start[h.Fire] + HitTime(w.Fires[h.Fire], h.Delay) : 0f;
                end = Mathf.Max(end, at + 0.3f);
                if (h.What == SwGoalKind.Rock) { Go(RockBreakFx(h.P, at)); continue; }
                var v = _views[h.P.R, h.P.C];
                var sh = _shown[h.P.R, h.P.C];
                RectTransform nv = null;
                if (h.HpAfter == 0 && h.What != SwGoalKind.Ice && h.What != SwGoalKind.Chain)
                {
                    _views[h.P.R, h.P.C] = null;
                    if (h.What == SwGoalKind.Cage)
                        foreach (var q in CageCells(h.P, sh.Group)) _shown[q.R, q.C] = default;
                    else _shown[h.P.R, h.P.C] = default;
                }
                else if (v == null || !sh.HasStone && sh.Obstacle == SwObstacle.None) { if (v != null) Go(HitFx(v, null, h, at, HitSource(w, h))); continue; }
                else
                {
                    if (h.What == SwGoalKind.Ice || h.What == SwGoalKind.Chain) { sh.OverlayHp = h.HpAfter; if (h.HpAfter == 0) sh.Overlay = SwOverlay.None; }
                    else if (h.What == SwGoalKind.Cage)
                        foreach (var q in CageCells(h.P, sh.Group)) _shown[q.R, q.C].Hp = h.HpAfter;
                    sh.Hp = h.What == SwGoalKind.Ice || h.What == SwGoalKind.Chain ? sh.Hp : h.HpAfter;
                    _shown[h.P.R, h.P.C] = sh;
                    nv = MakePiece(sh, h.P.R, h.P.C);
                    nv.gameObject.SetActive(false);
                    _views[h.P.R, h.P.C] = nv;
                }
                if (v != null) Go(HitFx(v, nv, h, at, HitSource(w, h)));
                else if (nv) nv.gameObject.SetActive(true);
            }
            foreach (var b in w.Born)
            {
                var cell = new SwCell { Color = b.Color, Special = b.Kind };
                var v = MakePiece(cell, b.P.R, b.P.C);
                v.localScale = Vector3.zero;
                _views[b.P.R, b.P.C] = v; _shown[b.P.R, b.P.C] = cell;
                Go(BornFx(v, 0.34f));
                end = Mathf.Max(end, 0.34f + 0.5f);
            }
            if (anyMatch) { Sfx?.Invoke("stone-break"); }
            if (energyN > 0) Go(EnergyFx(energySum / energyN, 0.18f, w.ScoreAfter));
            else SetProgressLater(w.ScoreAfter, end);

            yield return Wait(end);

            // Yer çekimi ve dolum: hücre başı 75 ms (≤320), dolum 25 ms aralık, inişte 60 ms ezilme.
            // İki geçiş: önce tüm kaynak görünümler alınır, sonra hedeflere yazılır (portal ve sütunlar arası taşımada sıra bağımsız).
            var spawnIdx = new Dictionary<int, int>();
            float fallEnd = 0f;
            var taken = new RectTransform[w.Falls.Count];
            var takenCell = new SwCell[w.Falls.Count];
            for (int i = 0; i < w.Falls.Count; i++)
            {
                var f = w.Falls[i];
                if (f.Spawned) continue;
                taken[i] = _views[f.FromR, f.FromC]; takenCell[i] = _shown[f.FromR, f.FromC];
                _views[f.FromR, f.FromC] = null; _shown[f.FromR, f.FromC] = default;
            }
            for (int i = 0; i < w.Falls.Count; i++)
            {
                var f = w.Falls[i];
                RectTransform v = taken[i];
                float delay = 0f;
                if (f.Spawned)
                {
                    spawnIdx.TryGetValue(f.FromC, out int k); spawnIdx[f.FromC] = k + 1;
                    delay = k * (f.FromR >= 0 ? 0.1f : 0.025f);
                    v = MakePiece(new SwCell { Color = f.Color, Special = f.Special }, f.ToR, f.FromC, f.FromR);
                }
                _views[f.ToR, f.C] = v; _shown[f.ToR, f.C] = f.Spawned ? new SwCell { Color = f.Color } : takenCell[i];
                if (v == null) continue;
                v.name = $"P{f.ToR}_{f.C}";
                if (f.Teleport)
                {
                    float d1 = Mathf.Min(0.32f, 0.075f * Mathf.Max(1, f.EntryR - f.FromR));
                    float d2 = Mathf.Min(0.32f, 0.075f * Mathf.Max(1, f.ToR - f.ExitR + 1));
                    fallEnd = Mathf.Max(fallEnd, delay + d1 + 0.24f + d2 + 0.06f);
                    Go(TeleportFx(v, f, delay, d1, d2));
                    continue;
                }
                float dur = Mathf.Min(0.32f, 0.075f * Mathf.Max(1, f.ToR - f.FromR));
                fallEnd = Mathf.Max(fallEnd, delay + dur + 0.06f);
                // Engel altındaki bölmede doğan taş engelin üstünden geçmez: kendi bölmesinde büyüyerek belirir.
                if (f.Spawned && f.FromR >= 0) { v.localScale = Vector3.zero; Go(GrowIn(v, delay, dur)); }
                if (f.FromC != f.C) v.anchoredPosition = new Vector2(Local(0, f.FromC).x, v.anchoredPosition.y);
                Go(FallFx(v, LocalRowY(f.FromR), Local(f.ToR, f.C).y, delay, dur, Local(0, f.C).x));
            }
            if (w.Falls.Count > 0) Sfx?.Invoke("block-land");
            yield return Wait(fallEnd);
        }

        private void SetProgressLater(int score, float delay) => Go(ProgressAt(score, delay));

        private IEnumerator ProgressAt(int score, float delay)
        {
            yield return Wait(delay);
            SetProgress(E.Level.Stars[2] <= 0 ? 0f : score / (float)E.Level.Stars[2]);
        }

        // ---- efektler -------------------------------------------------------------------------------------------------

        /// <summary>Taşı efekt katmanına taşır (maskesiz); konumu kök koordinatında korunur.</summary>
        private void ToFx(RectTransform v) => v.SetParent(_fx, true);

        private IEnumerator ClearFx(RectTransform v, SwClear c, float at)
        {
            if (at > 0f) yield return Wait(at);
            if (v == null) yield break;
            // 90 ms: 1 → 1,12 → 0,85
            // Kırılan taş karodan ayrılır: karo hızla söner, taş yükselip kırılır/uçar.
            var tileT = v.Find("Tile");
            if (tileT != null) { var ti = tileT.GetComponent<Image>(); tileT.SetParent(_fx, true); Go(FadeKill(ti, 0.12f)); }
            yield return Tween(0.09f, t => { if (v) v.localScale = Vector3.one * (t < 0.5f ? Mathf.Lerp(1f, 1.12f, t * 2f) : Mathf.Lerp(1.12f, 0.85f, t * 2f - 1f)); });
            if (v == null) yield break;
            bool whole = c.Color == 'R' || c.Color == 'W' || c.Color == 'K'; // kırmızı ve beyaz bütün uçar, diğerleri parçalanır (D5); anahtar çıkışta söner
            if (!whole && c.Special == SwSpecial.None) Shards(v, StoneSprite(c.Color), 6, 0.18f); // özel taş renksiz: taş parçası yok
            if (c.Goal >= 0 && c.Goal < _goalIcons.Length && _goalIcons[c.Goal] != null)
            {
                ToFx(v);
                if (!whole) v.localScale = Vector3.one * 0.6f;
                yield return Fly(v, c.Goal, 0.42f + 0.2f * Mathf.Clamp01(c.Delay / 6f));
                yield break;
            }
            yield return Tween(0.18f, t => { if (v) { v.localScale = Vector3.one * Mathf.Lerp(0.85f, 0.2f, t); SetAlpha(v, 1f - t); } });
            if (v) UiFactory.Kill(v.gameObject);
        }

        private IEnumerator FadeKill(Image img, float dur)
        {
            yield return Tween(dur, t => { if (img) { var c = img.color; c.a = 1f - t; img.color = c; } });
            if (img) UiFactory.Kill(img.gameObject);
        }

        private static void SetAlpha(RectTransform v, float a)
        {
            foreach (var g in v.GetComponentsInChildren<Graphic>()) { var col = g.color; col.a = a; g.color = col; }
        }

        private void Shards(RectTransform v, Sprite s, int n, float dur)
        {
            if (s == null || _fx == null) return;
            var origin = (Vector2)_fx.InverseTransformPoint(v.position);
            for (int i = 0; i < n; i++)
            {
                var img = UiFactory.Image("Shard", _fx, s, Color.white);
                img.raycastTarget = false;
                float size = _stoneSize * UnityEngine.Random.Range(0.18f, 0.28f);
                Place(img.rectTransform, origin.x, origin.y, size, size);
                float ang = (i / (float)n) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.3f, 0.3f);
                var to = origin + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * _stoneSize * UnityEngine.Random.Range(0.55f, 0.9f);
                var rt = img.rectTransform;
                float rot = UnityEngine.Random.Range(-180f, 180f);
                Go(ShardFx(rt, img, origin, to, rot, dur + 0.08f));
            }
        }

        private IEnumerator ShardFx(RectTransform rt, Image img, Vector2 from, Vector2 to, float rot, float dur)
        {
            yield return Tween(dur, t =>
            {
                if (!rt) return;
                rt.anchoredPosition = Vector2.Lerp(from, to, EaseOut(t));
                rt.localRotation = Quaternion.Euler(0, 0, rot * t);
                var c = img.color; c.a = 1f - t; img.color = c;
            });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        /// <summary>Görev uçuşu (420–620 ms bezier); varışta sayaç bir azalır ve simge nabız atar.</summary>
        private IEnumerator Fly(RectTransform v, int goal, float dur)
        {
            _flights++;
            try
            {
                if (ReducedMotion)
                {
                    yield return Tween(0.15f, t => { if (v) SetAlpha(v, 1f - t); });
                    if (v) UiFactory.Kill(v.gameObject);
                    if (goal < _shownGoals.Length) { _shownGoals[goal] = Mathf.Max(E.Goals[goal].Remaining, _shownGoals[goal] - 1); SetGoalCount(goal, _shownGoals[goal], false); Sfx?.Invoke("goal-collect"); }
                    yield break;
                }
                Vector2 from = v.anchoredPosition, to = _goalIcons[goal].anchoredPosition;
                Vector2 ctrl = new Vector2(Mathf.Lerp(from.x, to.x, 0.3f) + (from.x < to.x ? -1f : 1f) * Layout.Cell, Mathf.Max(from.y, to.y) + Layout.Cell * 0.6f);
                float s0 = v.localScale.x, s1 = Mathf.Min(1f, _goalIcons[goal].rect.width / Mathf.Max(1f, _stoneSize));
                yield return Tween(dur, t =>
                {
                    if (!v) return;
                    float k = t * t * (3f - 2f * t);
                    v.anchoredPosition = (1 - k) * (1 - k) * from + 2 * (1 - k) * k * ctrl + k * k * to;
                    v.localScale = Vector3.one * Mathf.Lerp(s0, s1, k);
                });
                if (v) UiFactory.Kill(v.gameObject);
                if (goal < _shownGoals.Length)
                {
                    _shownGoals[goal] = Mathf.Max(E.Goals[goal].Remaining, _shownGoals[goal] - 1);
                    SetGoalCount(goal, _shownGoals[goal], true);
                    Sfx?.Invoke("goal-collect");
                }
            }
            finally { _flights--; }
        }

        /// <summary>Hedef dışı kırılışların skor katkısı: yıldız çubuğuna tek, gruplanmış enerji (D5).</summary>
        private IEnumerator EnergyFx(Vector2 from, float delay, int scoreAfter)
        {
            yield return Wait(delay);
            var img = UiFactory.Image("Energy", _fx, UiArt.Circle, new Color(1f, 0.92f, 0.45f, 0.95f));
            img.raycastTarget = false;
            float s = _stoneSize * 0.34f;
            Place(img.rectTransform, from.x, from.y, s, s);
            var rt = img.rectTransform;
            float p = E.Level.Stars[2] <= 0 ? 0f : Mathf.Clamp01(scoreAfter / (float)E.Level.Stars[2]);
            Vector2 to = new Vector2(Mathf.Lerp(_barTx0, _barTx1, p), _barY);
            yield return Tween(0.42f, t => { if (rt) { float k = t * t; rt.anchoredPosition = Vector2.Lerp(from, to, k); rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.5f, k); } });
            if (rt) UiFactory.Kill(rt.gameObject);
            SetProgress(p);
            Sfx?.Invoke("star-gain");
        }

/// <summary>Darbe kaynağı (kök koordinat): özel ateşin merkezi; eşleşme darbesinde null (parçalar yukarı saçılır).</summary>
        private Vector2? HitSource(SwWave w, SwHit h) => h.Fire >= 0 && h.Fire < w.Fires.Count ? RootPos(w.Fires[h.Fire].P.R, w.Fires[h.Fire].P.C) : (Vector2?)null;

        /// <summary>
        /// Malzeme tepkisi (14_ACTION): ahşap 280 ms 8 kıymık darbe yönünde; metal 320 ms bant bükülmesi + 6 kıvılcım; buz 100 ms
        /// çatlak + 300 ms 10 saydam parça; zincir (kafes) 240 ms iki yana kopma. Hedef sayacı yalnız gerçek hedef olayıyla
        /// (h.Goal) değişir. Azaltılmış harekette parça yerine kısa fade.
        /// </summary>
        private IEnumerator HitFx(RectTransform v, RectTransform nv, SwHit h, float at, Vector2? src = null)
        {
            if (at > 0f) yield return Wait(at);
            if (v == null) { if (nv) nv.gameObject.SetActive(true); yield break; }
            var origin = (Vector2)_fx.InverseTransformPoint(v.position);
            var dir = src.HasValue && (origin - src.Value).sqrMagnitude > 1f ? (origin - src.Value).normalized : Vector2.up;
            bool iceLayer = h.What == SwGoalKind.Ice || (h.What == SwGoalKind.IceCrate && E != null && h.HpAfter >= E.Level.HpIceCrate - E.Level.HpIceCrate / 2);
            bool metal = h.What == SwGoalKind.Steel, chain = h.What == SwGoalKind.Cage;
            if (h.HpAfter > 0 || h.What == SwGoalKind.Ice)
            {
                // Katman kaybı.
                Sfx?.Invoke(iceLayer ? "stone-break" : "crate-armor");
                if (!ReducedMotion)
                {
                    if (iceLayer) IceBreakFx(origin, dir, h.HpAfter <= 0);
                    else if (h.What == SwGoalKind.Chest && ModularChest) TrHitSpark(origin);
                    else if (metal) DropCrateBurst(origin, true, false, dir); // çelik → ahşap: çelik parçalar
                    else if (chain) ChainSnap(origin);
                    else Splinters(origin, dir, 4);
                    yield return Tween(0.14f, t => { if (v) v.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * Mathf.PI * 4f) * 8f * (1f - t)); });
                }
                else yield return Tween(0.1f, t => { if (v) SetAlpha(v, 1f - t); });
                if (v) UiFactory.Kill(v.gameObject);
                if (nv) nv.gameObject.SetActive(true);
                if (h.Goal >= 0 && h.Goal < _goalIcons.Length && _goalIcons[h.Goal] != null && nv)
                {
                    var g = UiFactory.Image("GoalFly", _fx, GoalSprite('i'), Color.white);
                    g.raycastTarget = false; g.preserveAspect = true;
                    var o = (Vector2)_fx.InverseTransformPoint(nv.position);
                    Place(g.rectTransform, o.x, o.y, _stoneSize, _stoneSize);
                    g.rectTransform.localScale = Vector3.one * 0.7f;
                    yield return Fly(g.rectTransform, h.Goal, 0.5f);
                }
                yield break;
            }
            // Son kırılış.
            if (h.What == SwGoalKind.Door && ModularKeys && !ReducedMotion) yield return KtDoorOpen(v);
            if (h.What == SwGoalKind.Chest && ModularChest && !ReducedMotion) yield return TrChestOpen(v);
            if (h.What == SwGoalKind.Door && ModularEnergy && !ReducedMotion) yield return EnDoorOpen(v);
            if (h.What == SwGoalKind.Door && ModularRuins && !ReducedMotion) yield return MtDoorOpen(v);
            Sfx?.Invoke("crate-break");
            HapticLevel(1);
            bool burst = !ReducedMotion && (h.What == SwGoalKind.Wood || h.What == SwGoalKind.Steel || h.What == SwGoalKind.IceCrate || h.What == SwGoalKind.Barrel);
            bool dropCrate = burst && h.What != SwGoalKind.Barrel; // blok indirme kasa kırılışı her ailede (kullanıcı 2026-12-13)
            if (dropCrate) { DropCrateBurst(origin, false, true, dir); if (v) v.gameObject.SetActive(false); }
            else if (burst) { CrateBurst(v, origin, dir, metal); if (v) v.gameObject.SetActive(false); }
            if (!ReducedMotion && !dropCrate)
            {
                if (metal)
                {
                    // Bant bükülür (60 ms), sonra kopar: iki bant parçası + 6 kıvılcım, toplam 320 ms.
                    yield return Tween(0.06f, t => { if (v) v.localScale = new Vector3(1f + 0.1f * t, 1f - 0.12f * t, 1f); });
                    for (int i = 0; i < 6; i++)
                    {
                        var sp = SteelPiece(i);
                        if (sp == null) continue;
                        var img = UiFactory.Image("Steel", _fx, sp, Color.white);
                        img.raycastTarget = false;
                        Place(img.rectTransform, origin.x, origin.y, _crateSize * 0.42f, _crateSize * 0.42f);
                        float ang = Mathf.Atan2(dir.y, dir.x) + (i - 2.5f) * 0.45f;
                        Go(ShardFx(img.rectTransform, img, origin, origin + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * _crateSize * 0.95f, UnityEngine.Random.Range(-160f, 160f), 0.26f));
                    }
                    Sparks(origin, dir, 6);
                }
                else if (chain) { ChainSnap(origin); Splinters(origin, dir, 6, true); }
                else Splinters(origin, dir, burst ? 12 : 8);
            }
            if (burst)
            {
                if (v) UiFactory.Kill(v.gameObject);
                if (h.Goal >= 0 && h.Goal < _goalIcons.Length && _goalIcons[h.Goal] != null) yield return FlyGoalIcon(h.Goal, origin);
                yield break;
            }
            if (h.Goal >= 0 && h.Goal < _goalIcons.Length && _goalIcons[h.Goal] != null)
            {
                ToFx(v);
                v.localScale = Vector3.one * 0.7f;
                yield return Fly(v, h.Goal, 0.5f);
                yield break;
            }
            if (ReducedMotion) yield return Tween(0.12f, t => { if (v) SetAlpha(v, 1f - t); });
            if (v) UiFactory.Kill(v.gameObject);
        }

        /// <summary>Ahşap: lifli kıymıklar darbe yönünde koni içinde saçılır (280 ms).</summary>
        private void Splinters(Vector2 origin, Vector2 dir, int n, bool steelPieces = false)
        {
            float baseAng = Mathf.Atan2(dir.y, dir.x);
            for (int i = 0; i < n; i++)
            {
                // CAGES17 boyalı parçalar (yalnız kaydırma modu taslak görseli); yoksa blok indirme parçaları.
                var sp = (steelPieces ? FxSprite("steel/piece_" + (i % 4)) : FxSprite("wood/piece_" + (i % 6))) ?? (steelPieces ? SteelPiece(i) : WoodPiece(i % 6));
                if (sp == null) continue;
                var img = UiFactory.Image("Splinter", _fx, sp, Color.white);
                img.raycastTarget = false;
                float size = _crateSize * UnityEngine.Random.Range(0.32f, 0.5f);
                Place(img.rectTransform, origin.x, origin.y, size, size * 0.55f);
                float ang = baseAng + (i / (float)Mathf.Max(1, n - 1) - 0.5f) * 2.2f + UnityEngine.Random.Range(-0.15f, 0.15f);
                var to = origin + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * _crateSize * UnityEngine.Random.Range(0.7f, 1.15f) + new Vector2(0f, -_crateSize * 0.25f);
                Go(ShardFx(img.rectTransform, img, origin, to, UnityEngine.Random.Range(-320f, 320f), 0.5f));
            }
        }

        /// <summary>Metal kıvılcımları: küçük sıcak noktalar darbe yönünde hızla saçılır.</summary>
        private void Sparks(Vector2 origin, Vector2 dir, int n)
        {
            float baseAng = Mathf.Atan2(dir.y, dir.x);
            for (int i = 0; i < n; i++)
            {
                float ang = baseAng + UnityEngine.Random.Range(-1.1f, 1.1f);
                var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * _crateSize * UnityEngine.Random.Range(0.6f, 1.1f);
                Puff(origin, new Color(1f, 0.85f, 0.4f, 1f), _stoneSize * 0.12f, 0.25f, d);
            }
        }

        /// <summary>Buz çatlağı: 100 ms beyaz parlama halkası.</summary>
        private void IceCrack(Vector2 origin) => Puff(origin, new Color(0.9f, 0.97f, 1f, 0.85f), _crateSize * 0.9f, 0.1f, Vector2.zero);

        /// <summary>Buz kırığı: 10 saydam parça (300 ms).</summary>
        private void IceShards(Vector2 origin, Vector2 dir)
        {
            var sp = A3("ice_debris");
            for (int i = 0; i < 10; i++)
            {
                var img = UiFactory.Image("Ice", _fx, sp, new Color(1f, 1f, 1f, 0.75f));
                img.raycastTarget = false; img.preserveAspect = true;
                float size = _stoneSize * UnityEngine.Random.Range(0.14f, 0.26f);
                Place(img.rectTransform, origin.x, origin.y, size, size);
                float ang = i / 10f * Mathf.PI * 2f + UnityEngine.Random.Range(-0.25f, 0.25f);
                var to = origin + (new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 0.8f + dir * 0.35f) * _stoneSize * UnityEngine.Random.Range(0.6f, 1f);
                Go(ShardFx(img.rectTransform, img, origin, to, UnityEngine.Random.Range(-200f, 200f), 0.3f));
            }
        }

        /// <summary>Zincir: kilit iki yana kopar (240 ms).</summary>
        private void ChainSnap(Vector2 origin)
        {
            var sp = A3("chain_lock");
            for (int s2 = -1; s2 <= 1; s2 += 2)
            {
                var img = UiFactory.Image("Chain", _fx, sp, Color.white);
                img.raycastTarget = false; img.preserveAspect = true;
                Place(img.rectTransform, origin.x, origin.y, _stoneSize * 0.5f, _stoneSize * 0.5f);
                Go(ShardFx(img.rectTransform, img, origin, origin + new Vector2(s2 * _crateSize * 0.9f, -_crateSize * 0.2f), s2 * 90f, 0.24f));
            }
        }

                private IEnumerator BornFx(RectTransform v, float at)
        {
            yield return Wait(at);
            Sfx?.Invoke("bomb-charge");
            if (v && !ReducedMotion) SpecialBornBurst((Vector2)_fx.InverseTransformPoint(v.position));
            yield return Tween(0.45f, t =>
            {
                if (!v) return;
                float s = t < 0.45f ? Mathf.Lerp(0f, 1.35f, EaseOut(t / 0.45f)) : Mathf.Lerp(1.35f, 1f, (t - 0.45f) / 0.55f);
                v.localScale = Vector3.one * s;
                v.localRotation = Quaternion.Euler(0, 0, (1f - t) * (1f - t) * 360f);
            });
            if (v) v.localRotation = Quaternion.identity;
        }

        private IEnumerator FallFx(RectTransform v, float fromY, float toY, float delay, float dur, float toX = float.NaN)
        {
            var p = v.anchoredPosition; p.y = fromY; v.anchoredPosition = p;
            float fromX = p.x; if (float.IsNaN(toX)) toX = fromX;
            if (delay > 0f) yield return Wait(delay);
            yield return Tween(dur, t => { if (v) v.anchoredPosition = new Vector2(Mathf.Lerp(fromX, toX, t), Mathf.Lerp(fromY, toY, t * t)); });
            yield return Tween(0.06f, t => { if (v) v.localScale = new Vector3(1f + 0.08f * Mathf.Sin(t * Mathf.PI), 1f - 0.1f * Mathf.Sin(t * Mathf.PI), 1f); });
        }

        private IEnumerator FireFx(SwFire f, float at)
        {
            if (at > 0f) yield return Wait(at);
            HapticLevel(1);
            var o = RootPos(f.P.R, f.P.C);
            if (f.IsCombo)
            {
                // Birleşim: merkez parlaması ve alan boyunca sıralı kıvılcım.
                Sfx?.Invoke("bomb-blast");
                HapticLevel(2);
                var flash = UiFactory.Image("Combo", _fx, UiArt.Circle, new Color(1f, 0.95f, 0.7f, 0.9f));
                flash.raycastTarget = false;
                Place(flash.rectTransform, o.x, o.y, Layout.Cell * 1.4f, Layout.Cell * 1.4f);
                Go(SparkFx(flash, 0f));
                for (int i = 0; i < f.Area.Count; i++)
                {
                    var q = RootPos(f.Area[i].R, f.Area[i].C);
                    var spark = UiFactory.Image("Spark", _fx, UiArt.Circle, new Color(0.9f, 0.95f, 1f, 0.9f));
                    spark.raycastTarget = false;
                    Place(spark.rectTransform, q.x, q.y, _stoneSize * 0.5f, _stoneSize * 0.5f);
                    Go(SparkFx(spark, HitTime(f, f.Area[i].Distance(f.P))));
                }
            }
            if (f.Targets.Count > 0 && f.Kind != SwSpecial.Hunter && f.Kind != SwSpecial.Lightning)
            {
                if (!ReducedMotion && DFx != null)
                    for (int i = 0; i < f.Targets.Count; i++)
                        DFx.Bolt(WorldOf(o), WorldOf(RootPos(f.Targets[i].R, f.Targets[i].C)), new Color(0.6f, 0.85f, 1f), Mathf.Max(80f, HitTime(f, f.Targets[i].Distance(f.P)) * 1000f), 1000 + i * 7919);
                else for (int i = 0; i < f.Targets.Count; i++) Bolt(o, RootPos(f.Targets[i].R, f.Targets[i].C), i * 0.03f);
            }
            if (f.Converted.Count > 0) Sfx?.Invoke("booster-recolor");
            switch (f.Kind)
            {
                case SwSpecial.RocketH:
                case SwSpecial.RocketV:
                {
                    if (!f.IsCombo && !ReducedMotion && DFx != null) { DropRocket(f); break; }
                    Sfx?.Invoke("rocket-sweep");
                    bool h = f.Kind == SwSpecial.RocketH;
                    int n = h ? E.Cols : E.Rows;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        int cells = h ? (s < 0 ? f.P.C : E.Cols - 1 - f.P.C) : (s < 0 ? E.Rows - 1 - f.P.R : f.P.R);
                        // Zeminsiz roket (kullanıcı 2026-12-12: "roketin altında çapraz kare olmasın"); görsel sağa bakar.
                        var img = UiFactory.Image("Rocket", _fx, A3("rocket_horizontal"), Color.white);
                        img.raycastTarget = false; img.preserveAspect = true;
                        Place(img.rectTransform, o.x, o.y, _stoneSize * 0.95f, _stoneSize * 0.95f);
                        img.rectTransform.localRotation = Quaternion.Euler(0, 0, h ? (s > 0 ? 0f : 180f) : (s > 0 ? 90f : -90f));
                        var dir = h ? new Vector2(s, 0) : new Vector2(0, s);
                        float dist = (cells + 1.5f) * Layout.Cell;
                        float dur = SpK * Mathf.Min((cells + 1.5f) * 0.045f, 0.35f);
                        // K5: kırılmaz bariyerde (kapı) durur; boşluk üstünde uçuş sürer (tahta sonuna dek).
                        int stop = h ? (s < 0 ? f.StopLo : f.StopHi) : (s < 0 ? f.StopHi : f.StopLo);
                        if (stop >= 0)
                        {
                            float reach = Mathf.Abs(stop - (h ? f.P.C : f.P.R)) - 0.5f;
                            dist = reach * Layout.Cell;
                            dur = SpK * Mathf.Min(reach * 0.045f, 0.35f);
                        }
                        Go(RocketFx(img.rectTransform, o, o + dir * dist, dur));
                    }
                    break;
                }
                case SwSpecial.Bomb:
                {
                    if (!ReducedMotion && DFx != null) { yield return DropBomb(o); break; }
                    yield return BombFx(o);
                    break;
                }
                case SwSpecial.Hunter:
                {
                    Sfx?.Invoke("rocket-sweep");
                    foreach (var t in f.Targets)
                    {
                        var drone = HunterDrone(o, _stoneSize * 0.9f);
                        Go(f.IsCombo ? TrailFx(drone, o, RootPos(t.R, t.C), SpK * 0.3f) : HunterFx(drone, o, RootPos(t.R, t.C)));
                    }
                    break;
                }
                case SwSpecial.Lightning:
                {
                    Sfx?.Invoke("booster-recolor");
                    if (!ReducedMotion && DFx != null) { var ff = f; DropLightning(f, tp => HitTime(ff, tp.Distance(ff.P))); break; }
                    LightningCharge(o);
                    for (int i = 0; i < f.Targets.Count; i++)
                    {
                        var tp = f.Targets[i];
                        float hit = HitTime(f, tp.Distance(f.P));
                        ZigBolt(o, RootPos(tp.R, tp.C), Mathf.Max(0f, hit - 0.16f), i);
                    }
                    break;
                }
                case SwSpecial.Vortex:
                {
                    Sfx?.Invoke("bomb-charge");
                    var img = UiFactory.Image("Vortex", _fx, A3("vortex"), Color.white);
                    img.raycastTarget = false; img.preserveAspect = true;
                    Place(img.rectTransform, o.x, o.y, Layout.Cell, Layout.Cell);
                    var rt = img.rectTransform;
                    Go(VortexSwirl(o));
                    yield return Tween(SpK * 0.3f, t => { if (rt) { rt.localRotation = Quaternion.Euler(0, 0, -540f * t); rt.localScale = Vector3.one * Mathf.Lerp(2.2f, 0.9f, EaseOut(t)); } });
                    yield return Tween(SpK * 0.18f, t => { if (rt) { rt.localRotation = Quaternion.Euler(0, 0, -540f - 360f * t); rt.localScale = Vector3.one * Mathf.Lerp(0.9f, 2.6f, t); img.color = new Color(1f, 1f, 1f, 1f - t); } });
                    if (rt) UiFactory.Kill(rt.gameObject);
                    break;
                }
                case SwSpecial.Prism:
                {
                    Sfx?.Invoke("booster-recolor");
                    if (!ReducedMotion) Go(PrismBurst(o));
                    for (int i = 0; i < f.Area.Count && !ReducedMotion; i++) Bolt(o, RootPos(f.Area[i].R, f.Area[i].C), SpK * i * 0.035f, Color.HSVToRGB((i * 0.13f) % 1f, 0.45f, 1f));
                    for (int i = 0; i < f.Area.Count; i++)
                    {
                        var q = RootPos(f.Area[i].R, f.Area[i].C);
                        var spark = UiFactory.Image("Spark", _fx, UiArt.Circle, new Color(0.9f, 0.95f, 1f, 0.9f));
                        spark.raycastTarget = false;
                        Place(spark.rectTransform, q.x, q.y, _stoneSize * 0.5f, _stoneSize * 0.5f);
                        Go(SparkFx(spark, HitTime(SwSpecial.Prism, 0) + SpK * i * 0.035f));
                    }
                    break;
                }
            }
        }

        /// <summary>Yıldırım/hedef şimşeği: merkezden hedefe ince ışık çizgisi (200 ms).</summary>
        private void Bolt(Vector2 from, Vector2 to, float delay) => Bolt(from, to, delay, new Color(0.7f, 0.9f, 1f));

        private void Bolt(Vector2 from, Vector2 to, float delay, Color col)
        {
            var img = UiFactory.Image("Bolt", _fx, null, col);
            img.raycastTarget = false;
            var d = to - from;
            Place(img.rectTransform, (from.x + to.x) * 0.5f, (from.y + to.y) * 0.5f, d.magnitude, Mathf.Max(4f, _tk * 7f));
            img.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            img.color = new Color(col.r, col.g, col.b, 0f);
            Go(BoltFx(img, delay, col, 0.2f));
        }

        private IEnumerator BoltFx(Image img, float delay, Color col, float dur)
        {
            yield return Wait(delay);
            yield return Tween(dur, t => { if (img) img.color = new Color(col.r, col.g, col.b, 0.95f * (1f - t)); });
            if (img) UiFactory.Kill(img.gameObject);
        }

        private IEnumerator GrowIn(RectTransform v, float delay, float dur)
        {
            if (delay > 0f) yield return Wait(delay);
            yield return Tween(Mathf.Max(0.12f, dur), t => { if (v) v.localScale = Vector3.one * EaseOut(t); });
        }

        /// <summary>Portal: girişe düş, küçülerek kaybol (120 ms), çıkışta büyüyerek belir (120 ms), son konuma düş.</summary>
        private IEnumerator TeleportFx(RectTransform v, SwFall f, float delay, float d1, float d2)
        {
            float x0 = Local(0, f.EntryC).x;
            v.anchoredPosition = new Vector2(x0, LocalRowY(f.FromR));
            if (delay > 0f) yield return Wait(delay);
            float y0 = LocalRowY(f.FromR), y1 = LocalRowY(f.EntryR);
            yield return Tween(d1, t => { if (v) v.anchoredPosition = new Vector2(x0, Mathf.Lerp(y0, y1, t * t)); });
            Sfx?.Invoke("booster-recolor");
            yield return Tween(0.12f, t => { if (v) v.localScale = Vector3.one * (1f - t); });
            if (!v) yield break;
            float x1 = Local(0, f.C).x, y2 = LocalRowY(f.ExitR), y3 = Local(f.ToR, f.C).y;
            v.anchoredPosition = new Vector2(x1, y2);
            yield return Tween(0.12f, t => { if (v) v.localScale = Vector3.one * t; });
            yield return Tween(d2, t => { if (v) v.anchoredPosition = new Vector2(x1, Mathf.Lerp(y2, y3, t * t)); });
        }

        private IEnumerator MoveFx(RectTransform v, Vector2 from, Vector2 to, float delay, float dur)
        {
            if (delay > 0f) yield return Wait(delay);
            yield return Tween(dur, t => { if (v) v.anchoredPosition = Vector2.Lerp(from, to, EaseOut(t)); });
        }

        private IEnumerator ConvertFx(RectTransform v, SwSpecial k, float at)
        {
            yield return Wait(at);
            if (!v) yield break;
            AddSpecialOverlay(v, k);
            yield return Pulse(v, 1.15f, 0.12f);
        }

        /// <summary>Avcı (14_ACTION): 120 ms kalkış, 400 ms kavis, 120 ms temas.</summary>
        private IEnumerator HunterFx(RectTransform rt, Vector2 from, Vector2 to)
        {
            yield return Tween(SpK * 0.12f, t => { if (rt) { rt.anchoredPosition = from + new Vector2(0f, Layout.Cell * 0.4f * t); rt.localScale = Vector3.one * (1f + 0.2f * t); } });
            var a = from + new Vector2(0f, Layout.Cell * 0.4f);
            var ctrl = (a + to) * 0.5f + new Vector2((to.x >= a.x ? -1f : 1f) * Layout.Cell * 1.2f, Layout.Cell * 1.8f);
            float lastSpark = 0f;
            yield return Tween(SpK * 0.4f, t =>
            {
                if (!rt) return;
                if (t - lastSpark > 0.07f && !ReducedMotion) { lastSpark = t; Puff(rt.anchoredPosition, new Color(1f, 0.9f, 0.5f, 0.8f), _stoneSize * 0.3f, 0.35f, Vector2.zero); }
                float k = t * t * (3f - 2f * t);
                var p = (1 - k) * (1 - k) * a + 2 * (1 - k) * k * ctrl + k * k * to;
                var d = p - rt.anchoredPosition;
                rt.anchoredPosition = p;
                // Dik uçar, yan dönmez (kullanıcı 2026-12-12); yalnız gidiş yönüne hafif yatış.
                if (d.sqrMagnitude > 0.01f) rt.localRotation = Quaternion.Euler(0, 0, Mathf.Clamp(-d.x * 0.6f, -12f, 12f));
            });
            if (!rt) yield break;
            Puff(to, new Color(1f, 0.95f, 0.75f, 0.95f), _stoneSize * 0.9f, 0.12f, Vector2.zero);
            yield return Tween(0.12f, t => { if (rt) rt.localScale = Vector3.one * Mathf.Lerp(1.2f, 0.2f, t); });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        /// <summary>Kısa genişleyen-sönen yuvarlak (kıvılcım, köpük, buhar, toz); drift yönünde kayar.</summary>
        private void Puff(Vector2 at, Color col, float size, float dur, Vector2 drift)
        {
            if (_fx == null) return;
            var img = UiFactory.Image("Puff", _fx, UiArt.Circle, col);
            img.raycastTarget = false;
            Place(img.rectTransform, at.x, at.y, size, size);
            Go(PuffFx(img, at, drift, dur, col));
        }

        private IEnumerator PuffFx(Image img, Vector2 at, Vector2 drift, float dur, Color col)
        {
            var rt = img.rectTransform;
            yield return Tween(dur, t => { if (rt) { rt.anchoredPosition = at + drift * EaseOut(t); rt.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.3f, t); img.color = new Color(col.r, col.g, col.b, col.a * (1f - t)); } });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        private IEnumerator TrailFx(RectTransform rt, Vector2 from, Vector2 to, float dur)
        {
            yield return Tween(dur, t => { if (rt) rt.anchoredPosition = Vector2.Lerp(from, to, t); });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        private IEnumerator SparkFx(Image img, float delay)
        {
            var rt = img.rectTransform;
            rt.localScale = Vector3.zero;
            yield return Wait(delay);
            yield return Tween(0.2f, t => { if (rt) { rt.localScale = Vector3.one * Mathf.Lerp(0.3f, 1.4f, t); img.color = new Color(0.9f, 0.95f, 1f, 0.9f * (1f - t)); } });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        private Vector2 ViewPos(int r, int c, SwCell cell)
        {
            if (cell.Obstacle != SwObstacle.Cage) return Local(r, c);
            var (h, w) = CageDims(r, c, cell);
            int r1 = Mathf.Min(E.Rows - 1, r + h - 1), c1 = Mathf.Min(E.Cols - 1, c + w - 1);
            return (Local(r, c) + Local(r1, c1)) * 0.5f;
        }

        /// <summary>Kafes bloğunun boyu (satır, sütun): 2×2 kafes ya da Level Art dikdörtgen 'G' (1×2 kapı, 3×3 kafes).</summary>
        private (int h, int w) CageDims(int r, int c, SwCell cell)
        {
            if (E != null && E.InBounds(new SwPos(r, c)) && E.Cells[r, c].Obstacle == SwObstacle.Cage && E.Cells[r, c].Group == cell.Group)
                return E.CageSize(E.CageOrigin(new SwPos(r, c)));
            return cell.Key == 9 ? (2, 1) : (2, 2);
        }

        /// <summary>Kafes bloğunun görünüm hücreleri (yalnız aynı grup).</summary>
        private IEnumerable<SwPos> CageCells(SwPos o, int group)
        {
            for (int dr = 0; dr < 4; dr++)
                for (int dc = 0; dc < 4; dc++)
                {
                    int rr = o.R + dr, cc = o.C + dc;
                    if (rr >= E.Rows || cc >= E.Cols) continue;
                    var s = _shown[rr, cc];
                    if (s.Obstacle == SwObstacle.Cage && s.Group == group) yield return new SwPos(rr, cc);
                }
        }

        /// <summary>Tur sonunda görünümü motor tahtasıyla eşitler (yalnız farklı hücreleri yeniden kurar).</summary>
        private void SyncViews()
        {
            int fixedCount = 0;
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    var cell = E.Cells[r, c];
                    string k = KeyAt(r, c, cell);
                    var v = _views[r, c];
                    bool ok = k == null ? v == null : v != null && KeyAt(r, c, _shown[r, c]) == k;
                    if (ok) { if (v) { v.anchoredPosition = ViewPos(r, c, cell); v.localScale = Vector3.one; v.localRotation = Quaternion.identity; } continue; }
                    fixedCount++;
                    if (v) UiFactory.Kill(v.gameObject);
                    _views[r, c] = k == null ? null : MakePiece(cell, r, c);
                    _shown[r, c] = cell;
                }
            LastSyncFixes = fixedCount;
            if (fixedCount > 0) Debug.Log($"[SwipeA2] Tur sonu eşitleme: {fixedCount} hücre yeniden kuruldu.");
        }

        private IEnumerator PlayShuffle()
        {
            Toast(Loc.T("swipe.shuffle"));
            Sfx?.Invoke("booster-recolor");
            var all = new List<RectTransform>();
            foreach (var v in _views) if (v != null) all.Add(v);
            yield return Tween(0.18f, t => { foreach (var v in all) if (v) v.localScale = Vector3.one * (1f - t); });
            foreach (var v in all) if (v) UiFactory.Kill(v.gameObject);
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    var cell = E.Cells[r, c];
                    _views[r, c] = KeyAt(r, c, cell) == null ? null : MakePiece(cell, r, c);
                    _shown[r, c] = cell;
                    if (_views[r, c]) _views[r, c].localScale = Vector3.zero;
                }
            yield return Tween(0.18f, t => { foreach (var v in _views) if (v) v.localScale = Vector3.one * EaseOut(t); });
        }

        private void Toast(string text)
        {
            if (_toast != null) UiFactory.Kill(_toast.gameObject);
            var L = Layout;
            var bg = UiFactory.Image("Toast", _root, UiArt.Box, new Color(0.18f, 0.08f, 0.3f, 0.92f), true);
            Place(bg.rectTransform, L.Grid.CenterX, L.Grid.CenterY, Mathf.Min(L.Grid.W * 0.8f, 640f), 96f);
            var t = UiFactory.Title("Text", bg.transform, text, 40, Color.white, InkPurple);
            UiFactory.Stretch(t.rectTransform);
            _toast = bg.rectTransform;
            Go(KillLater(_toast, 1.1f));
        }

        private IEnumerator KillLater(RectTransform rt, float s) { yield return Wait(s); if (rt) UiFactory.Kill(rt.gameObject); }

        // ---- bölüm sonu -----------------------------------------------------------------------------------------------

        /// <summary>Kazanma: yıldızlar ve Devam. Kaybetme: hamle bitti, Tekrar dene ve Bölümler. Ödül/kayıt A5'te.</summary>
        public void ShowEnd(bool win)
        {
            if (_endPanel != null) return;
            ClearHint();
            var L = Layout;
            _endPanel = UiFactory.Stretch(UiFactory.Rect("End", _root));
            var dim = UiFactory.Image("Dim", _endPanel, null, new Color(0.05f, 0.02f, 0.1f, 0.6f));
            UiFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            float w = Mathf.Min(L.Column.W * 0.8f, 760f), h = w * (win ? (_reward.Has ? 1.22f : 0.92f) : 0.86f);
            var c = CardPanel(_endPanel, L.Column.CenterX, L.Safe.CenterY, w, h);
            var title = UiFactory.Title("Title", _endPanel, Loc.T(win ? "win.title" : "lose.moves.title"), Mathf.RoundToInt(w * 0.085f), PanelInk, Color.white);
            Place(title.rectTransform, c.CenterX, c.YMax - c.H * 0.13f, c.W, c.H * 0.2f);
            title.enableAutoSizing = true; title.fontSizeMax = Mathf.RoundToInt(w * 0.085f); title.fontSizeMin = 20;
            float bw = c.W * 0.62f, bh = bw * 125f / 235f * 0.62f;
            if (win)
            {
                int stars = E != null ? E.Stars : 3;
                bool rw = _reward.Has;
                float s = c.W * (rw ? 0.19f : 0.22f);
                for (int i = 0; i < 3; i++)
                {
                    var st = UiFactory.Image("Star" + i, _endPanel, DevSprite(i < stars ? "b09_star_full" : "b09_star_empty"), Color.white);
                    st.preserveAspect = true;
                    float x = c.CenterX + (i - 1) * s * 1.1f, y = c.Y + c.H * (rw ? 0.6f : 0.55f) + (i == 1 ? s * 0.18f : 0f);
                    Place(st.rectTransform, x, y, i == 1 ? s * 1.15f : s, i == 1 ? s * 1.15f : s);
                    if (Application.isPlaying) { st.rectTransform.localScale = Vector3.zero; Go(StarIn(st.rectTransform, 0.25f + i * 0.15f, i < stars)); }
                }
                BuildRewardLine(c, w);
                PanelButton(_endPanel, "Continue", Loc.T("btn.continue"), true, c.CenterX, c.Y + bh * (rw ? 0.5f : 0.75f), bw, bh, () => WinContinue?.Invoke());
            }
            else
            {
                var body = UiFactory.Text("Body", _endPanel, Loc.T("lose.moves.body"), Mathf.RoundToInt(w * 0.05f), new Color(0.42f, 0.3f, 0.5f));
                Place(body.rectTransform, c.CenterX, c.Y + c.H * 0.62f, c.W * 0.9f, c.H * 0.16f);
                PanelButton(_endPanel, "Retry", Loc.T("btn.retry"), true, c.CenterX, c.Y + c.H * 0.36f, bw, bh, () => Retry?.Invoke());
                PanelButton(_endPanel, "Levels", Loc.T("btn.levels"), false, c.CenterX, c.Y + c.H * 0.36f - bh * 1.2f, bw, bh, () => ExitConfirmed?.Invoke());
            }
        }

        // ---- A5 ödül (07_REWARDS): kazanım kaydı GameController'da; ekran yalnız sonucu gösterir -------------------------

        /// <summary>Kazanma bildirimi: ödül hizmeti bir kez çağrılır (aynı motor için tekrar çağrı yok).</summary>
        public Func<SwEngine, SwipeWinReward> Won;
        /// <summary>A6 oyuncu hunisi: bölüm kaybedildi (hamle bitti); deneme başına bir kez.</summary>
        public Action<SwEngine> Lost;
        public SwEngine Engine => E;
        private SwipeWinReward _reward;
        private SwEngine _reportedFor;

        private void ReportWin()
        {
            if (E == null || ReferenceEquals(_reportedFor, E)) return;
            _reportedFor = E;
            _reward = Won != null ? Won(E) : default;
        }

        private void BuildRewardLine(LayoutRect c, float w)
        {
            if (!_reward.Has) return;
            float y = c.Y + c.H * 0.42f, fs = w * 0.06f;
            string text = _reward.Gold > 0 ? "+" + _reward.Gold : Loc.T("swipe.reward.replay");
            var row = UiFactory.Rect("Reward", _endPanel);
            Place(row, c.CenterX, y, c.W * 0.8f, fs * 1.6f);
            if (_reward.Gold > 0)
            {
                var ic = UiFactory.Image("Gold", row, KatKat.UI.MenuView.ShopArt("ingot"), Color.white);
                ic.preserveAspect = true;
                Place(ic.rectTransform, c.W * 0.4f - fs * 1.6f, fs * 0.8f, fs * 1.5f, fs * 1.5f);
            }
            var tx = UiFactory.Text("Text", row, text, Mathf.RoundToInt(_reward.Gold > 0 ? fs * 1.15f : fs * 0.8f), PanelInk, TextAnchor.MiddleCenter);
            Place(tx.rectTransform, c.W * 0.4f + (_reward.Gold > 0 ? fs * 0.6f : 0f), fs * 0.8f, c.W * 0.6f, fs * 1.6f);
            string extra = _reward.Chest ? Loc.F("swipe.reward.chest", _reward.ChestGold, _reward.ChestHammer)
                : _reward.Milestone ? Loc.T("swipe.reward.milestone") : null;
            if (extra != null)
            {
                var ex = UiFactory.Text("Extra", _endPanel, extra, Mathf.RoundToInt(fs * 0.7f), new Color(0.42f, 0.3f, 0.5f), TextAnchor.MiddleCenter);
                Place(ex.rectTransform, c.CenterX, y - fs * 1.25f, c.W * 0.9f, fs * 1.1f);
            }
            if (Application.isPlaying) { row.localScale = Vector3.zero; Go(StarIn(row, 0.25f + 3 * 0.15f, false)); }
        }

        /// <summary>
        /// Zafer final gücü (06_ANIMATION): kalan hamlelerden en çok 3 görsel roket rastgele taşlara uçar; puan ve ekonomi
        /// etkisi yok, en fazla 900 ms. Azaltılmış harekette atlanır.
        /// </summary>
        private IEnumerator FinalPower()
        {
            if (ReducedMotion || _fx == null || _movesText == null) yield break;
            int n = Mathf.Min(3, E.MovesLeft);
            var rng = new System.Random(E.Turns * 31 + 7);
            var from = RootPosOf(_movesText.rectTransform);
            for (int i = 0; i < n; i++)
            {
                var targets = new List<SwPos>();
                for (int r = 0; r < E.Rows; r++) for (int c = 0; c < E.Cols; c++) if (_views[r, c] != null && E.Cells[r, c].HasStone && !E.Cells[r, c].IsSpecial) targets.Add(new SwPos(r, c));
                if (targets.Count == 0) break;
                var p = targets[rng.Next(targets.Count)];
                var rk = UiFactory.Image("FinalRocket", _fx, A3(i % 2 == 0 ? "rocket_horizontal" : "rocket_vertical"), Color.white);
                rk.raycastTarget = false; rk.preserveAspect = true;
                Place(rk.rectTransform, from.x, from.y, _stoneSize * 0.7f, _stoneSize * 0.7f);
                Go(FinalRocketFx(rk.rectTransform, from, RootPos(p.R, p.C), p, i * 0.12f));
            }
            yield return Wait(n > 0 ? 0.12f * (n - 1) + 0.55f : 0f);
        }

        private IEnumerator FinalRocketFx(RectTransform rk, Vector2 from, Vector2 to, SwPos p, float delay)
        {
            if (delay > 0f) yield return Wait(delay);
            Sfx?.Invoke("bomb-charge");
            var ctrl = (from + to) * 0.5f + new Vector2(0f, Layout.Cell * 2f);
            yield return Tween(0.4f, t =>
            {
                if (!rk) return;
                float u = EaseOut(t);
                var a = Vector2.Lerp(from, ctrl, u); var b = Vector2.Lerp(ctrl, to, u);
                rk.anchoredPosition = Vector2.Lerp(a, b, u);
                rk.localEulerAngles = new Vector3(0, 0, 360f * u);
            });
            if (rk) UiFactory.Kill(rk.gameObject);
            var v = _views[p.R, p.C];
            if (v != null) { Sfx?.Invoke("block-land"); Go(Pulse(v, 1.25f, 0.15f)); if (_fx != null) Shards(v, A3("ice_debris"), 6, 0.25f); }
        }

        private Vector2 RootPosOf(RectTransform rt)
        {
            var w = rt.TransformPoint(rt.rect.center);
            var l = (Vector2)_root.InverseTransformPoint(w);
            return l + _root.rect.size * 0.5f;
        }

        private IEnumerator StarIn(RectTransform rt, float delay, bool earned)
        {
            yield return Wait(delay);
            if (earned) Sfx?.Invoke("star-gain");
            yield return Tween(0.15f, t => { if (rt) rt.localScale = Vector3.one * (t < 0.7f ? Mathf.Lerp(0f, 1.2f, t / 0.7f) : Mathf.Lerp(1.2f, 1f, (t - 0.7f) / 0.3f)); });
        }

        /// <summary>Son tur sonunda görünüm ile motor arasında düzeltilen hücre sayısı (0 beklenir).</summary>
        public int LastSyncFixes { get; private set; }

        public SwEngine EngineForTest => E;
        public void ContinueForTest() => WinContinue?.Invoke();
        public SwipeWinReward RewardForTest => _reward;

        /// <summary>PlayMode testi: hamleyi gerçek animasyonlarla oynatır ve tur bitene dek bekler.</summary>
        public IEnumerator PlayForTest(SwPos a, SwPos b)
        {
            yield return a == b ? PlayTap(a) : PlaySwap(a, b);
            while (_anims > 0 || FxFlying) yield return null;
        }

        // ---- ekran yakalama -------------------------------------------------------------------------------------------

        /// <summary>Yakalama: hamleyi animasyonsuz uygular ve ekranı yeniden kurar.</summary>
        public SwTurn ApplyForCapture(SwPos a, SwPos b)
        {
            var t = a == b ? E.Tap(a) : E.Swap(a, b);
            _data.Moves = E.MovesLeft;
            if (t.PhaseChanged)
            {
                var goals = new List<(char, int)>();
                foreach (var g in E.Goals) goals.Add((GoalChar(g), g.Target));
                _data.Goals = goals;
            }
            Rebuild();
            return t;
        }

        /// <summary>Yakalama: açgözlü n hamle (ya da koşul sağlanınca durur), animasyonsuz.</summary>
        public void GreedyForCapture(int n, System.Func<SwEngine, bool> stop = null)
        {
            for (int i = 0; i < n && E.Result == SwResult.Playing && (stop == null || !stop(E)); i++)
            {
                if (SwBot.ValidMoves(E).Count == 0) break;
                var best = CaptureMove(E);
                ApplyForCapture(best.A, best.Tap ? best.A : best.B);
            }
        }

        /// <summary>Yakalama/video hamle politikası: hedef ilerlemesi önce, sonra puan (arama kopyası gelecek dolumu görmez).</summary>
        public static SwBot.Move CaptureMove(SwEngine e)
        {
            var moves = SwBot.ValidMoves(e);
            SwBot.Move best = moves[0]; int bestV = int.MinValue;
            for (int k = 0; k < moves.Count; k++)
            {
                var p = e.CloneForSearch(k + 1);
                int g0 = 0; foreach (var g in p.Goals) g0 += g.Remaining;
                int s0 = p.Score; var ph = p.Phase;
                SwBot.Apply(p, moves[k]);
                int g1 = 0; foreach (var g in p.Goals) g1 += g.Remaining;
                int v = (p.Phase > ph ? 50000 : (g0 - g1) * 1000) + p.Score - s0;
                if (v > bestV) { bestV = v; best = moves[k]; }
            }
            return best;
        }

        /// <summary>
        /// Level Art teslim kaydı (K2): yakalama politikasıyla bütçe içinde kazanan ilk deneme; tercihen bir roketin (ya da
        /// roket birleşiminin) boşluğun iki yanındaki hücreleri aynı ateşte vurduğu deneme. Yoksa -1.
        /// </summary>
        public static int WinningAttempt(SwLevel lv, int tries, out bool crossing, out int used)
        {
            int fallback = -1, fbUsed = 0;
            for (int a = 0; a < tries; a++)
            {
                var e = new SwEngine(lv, a);
                bool cross = false;
                for (int guard = 0; e.Result == SwResult.Playing && guard < 80; guard++)
                {
                    if (SwBot.ValidMoves(e).Count == 0) break;
                    var t = SwBot.Apply(e, CaptureMove(e));
                    if (e.HasMask) foreach (var w in t.Waves) foreach (var f in w.Fires) if (CrossesVoid(e, f)) cross = true;
                }
                if (e.Result != SwResult.Win) continue;
                if (cross) { crossing = true; used = lv.Moves - e.MovesLeft; return a; }
                if (fallback < 0) { fallback = a; fbUsed = lv.Moves - e.MovesLeft; }
            }
            crossing = false; used = fbUsed;
            return fallback;
        }

        /// <summary>Roket ateşi aynı satır/sütunda boşluğun iki yanındaki hücreleri vurdu mu (K5 gösterimi).</summary>
        public static bool CrossesVoid(SwEngine e, SwFire f)
        {
            bool rocket = f.Kind == SwSpecial.RocketH || f.Kind == SwSpecial.RocketV || f.Kind2 == SwSpecial.RocketH || f.Kind2 == SwSpecial.RocketV;
            if (!rocket) return false;
            foreach (var a in f.Area)
                foreach (var b in f.Area)
                {
                    if (a.R == b.R && b.C > a.C + 1) { for (int c = a.C + 1; c < b.C; c++) if (e.IsVoid(a.R, c)) return true; }
                    else if (a.C == b.C && b.R > a.R + 1) { for (int r = a.R + 1; r < b.R; r++) if (e.IsVoid(r, a.C)) return true; }
                }
            return false;
        }
    
        // ---- A4 çevre katmanı (prototip görünüm; nihai akış/yüzey/köpük VFX A5) -----------------------------------------

        private RectTransform _env;
        private Image[,] _liquid, _rockImg, _pipeR, _pipeD;
        private static readonly Color PipeEmpty = new Color(0.12f, 0.1f, 0.25f, 0.55f);
        private Text[] _srcText;

        private static Color MatColor(char m) => m switch
        {
            'w' => new Color(0.25f, 0.62f, 1f, 0.62f),
            's' => new Color(0.93f, 0.78f, 0.45f, 0.9f),
            'l' => new Color(1f, 0.42f, 0.12f, 0.85f),
            _ => new Color(0, 0, 0, 0),
        };

        private void BuildEnv()
        {
            _env = null; _liquid = null; _rockImg = null; _srcText = null; _pipeR = null; _pipeD = null;
            _envUnder = null; _fallImg = null; _tankImg = null; _tankCap = null; _meters.Clear(); _gates.Clear();
            bool scene = ScenePlate;
            MnReset(); WiReset(); MlReset(); PtReset();
            if (E == null || (!E.HasEnv && E.Portals.Count == 0)) return;
            _env = UiFactory.Rect("Env", _root);
            Place(_env, Layout.Grid.CenterX, Layout.Grid.CenterY, Layout.Grid.W, Layout.Grid.H);
            float cell = Layout.Cell;
            if (E.HasEnv)
            {
                _liquid = new Image[E.Rows, E.Cols];
                _pipeR = new Image[E.Rows, E.Cols]; _pipeD = new Image[E.Rows, E.Cols];
                _rockImg = new Image[E.Rows, E.Cols];
                for (int r = 0; r < E.Rows; r++)
                    for (int c = 0; c < E.Cols; c++)
                    {
                        if (!E.ChannelAt(r, c)) continue;
                        // Konsept sahnesi: boşluktaki boru, hazne ve tahliye sahnede çizili; karo altı kanal isteğe bağlı.
                        if (scene && (E.IsVoid(r, c) || !_scene.KeepChannel)) continue;
                        var p = Local(r, c) + new Vector2(0.5f * _tk, 0f);
                        // Kanal (paket Batch05 channel_*): taşların üstünde ince boru (altında taşlar tamamen örtüyordu); komşu kanal hücrelerine, kaynağa (yukarı)
                        // ve tahliyeye (aşağı) göre düz/köşe/T/artı parça seçilir ve döndürülür (kullanıcı 2026-12-12: "paketteki görselleri bağla").
                        bool up = (r > 0 && E.ChannelAt(r - 1, c)) || IsSourceCell(r, c), dn = (r + 1 < E.Rows && E.ChannelAt(r + 1, c)) || E.OutletAt(r, c);
                        bool lf = c > 0 && E.ChannelAt(r, c - 1), rt = c + 1 < E.Cols && E.ChannelAt(r, c + 1);
                        var (pieceName, rot) = PipePiece(up, dn, lf, rt);
                        // Level Art (K3, 2026-12-12): maskeli tahtada ince boru yok. Oynanabilir hücrede kanal karo ALTINDA (taş
                        // aralarından ve boşalan hücrede görünür); boşlukta tam boy boru ve dikey akışta şelale.
                        bool art = LevelArtEnv, inVoid = art && E.IsVoid(r, c);
                        var liq = UiFactory.Image("Pipe", art && !inVoid ? EnvUnder : _env, A7("channel_" + pieceName), Color.white);
                        liq.raycastTarget = false;
                        if (ModularStoneChannel) WiPipe(liq, pieceName, ModularIslands && inVoid && up && dn && !lf && !rt); else if (ModularChannel) IcPipe(liq, pieceName);
                        // Düz parça boyuna uzatılıp ince tutulur (taş görünür kalır); köşe/T/artı kare çizilir.
                        if (art) Place(liq.rectTransform, p.x, p.y, cell * (inVoid ? 0.62f : 1.02f), cell * 1.04f);
                        else if (pieceName == "straight") Place(liq.rectTransform, p.x, p.y, cell * 0.5f, cell * 1.04f);
                        else Place(liq.rectTransform, p.x, p.y, cell * 1.02f, cell * 1.02f);
                        if (art && inVoid && pieceName != "straight") liq.rectTransform.sizeDelta = new Vector2(cell * 1.02f, cell * 1.02f);
                        if (art && inVoid && up && dn && !ModularStoneChannel) AddFall(r, c, p, cell);
                        liq.rectTransform.localRotation = Quaternion.Euler(0, 0, rot);
                        if (ModularStoneChannel) WiPipeFrame(liq); else if (ModularChannel) IcPipeFrame(liq);
                        _liquid[r, c] = liq;
                        SetLiquid(r, c, E.AmountAt(r, c), E.MatAt(r, c));
                        if (E.OutletAt(r, c) && ModularChannel) IcMouth(_env, p, cell, false);
                        else if (E.OutletAt(r, c))
                        {
                            // Tahliye (paket Batch05 channel_sink): hücrenin alt kenarında, taşların üstünde.
                            var o = UiFactory.Image("Outlet", _env, A7("channel_sink"), Color.white);
                            o.raycastTarget = false; o.preserveAspect = true;
                            Place(o.rectTransform, p.x, p.y - cell * 0.5f, cell * 0.62f, cell * 0.62f);
                        }
                        var rock = UiFactory.Image("Rock", _env, A3("steel_cracked"), new Color(0.45f, 0.3f, 0.25f, 0.95f));
                        rock.raycastTarget = false; rock.preserveAspect = true;
                        Place(rock.rectTransform, p.x, p.y, cell * 0.9f, cell * 0.9f);
                        rock.gameObject.SetActive(E.RockAt(r, c));
                        _rockImg[r, c] = rock;
                    }
                BuildFlow();
                _srcText = new Text[E.SourceCount];
                for (int i = 0; i < E.SourceCount; i++)
                {
                    var sp = E.SourcePos(i);
                    if (scene) continue; // hazne sahnede, doluluk su kesitiyle
                    var p = Local(sp.R, sp.C) + new Vector2(0.5f * _tk, 0f);
                    // Kaynak (paket Batch05 channel_source): hücrenin üst kenarında; kalan miktar rozeti üstünde.
                    if (ModularChannel) IcMouth(_env, p, cell, true);
                    else if (LevelArtEnv && E.IsVoid(sp.R, sp.C)) AddTank(i, p, cell);
                    else
                    {
                        var src = UiFactory.Image("Source", _env, A7("channel_source"), MaterialTint(E.SourceMat(i), 1f));
                        src.raycastTarget = false; src.preserveAspect = true;
                        Place(src.rectTransform, p.x, p.y + cell * 0.5f, cell * 0.66f, cell * 0.66f);
                    }
                    var b = UiFactory.Image("SourceBadge", _env, UiArt.Circle, new Color(0.2f, 0.45f, 0.95f, 1f));
                    b.raycastTarget = false;
                    Place(b.rectTransform, p.x + cell * 0.3f, p.y + cell * 0.72f, cell * 0.34f, cell * 0.34f);
                    var tx = UiFactory.Text("Left", b.rectTransform, E.SourceLeft(i).ToString(), Mathf.RoundToInt(cell * 0.2f), Color.white, TextAnchor.MiddleCenter);
                    UiFactory.Stretch(tx.rectTransform);
                    _srcText[i] = tx;
                }
                if (LevelArtEnv && !scene) BuildWaterMechs(cell);
                if (ModularMill) MlBuild(cell);
            }
            for (int i = 0; i < E.Portals.Count; i++)
            {
                var (en, ex) = E.Portals[i];
                if (ModularPortal) { PtPair(_env, Local(en.R, en.C) + new Vector2(0.5f * _tk, 0f), Local(ex.R, ex.C) + new Vector2(0.5f * _tk, 0f), cell); continue; }
                foreach (var (q, isEntry) in new[] { (en, true), (ex, false) })
                {
                    var p = Local(q.R, q.C) + new Vector2(0.5f * _tk, 0f);
                    var ring = UiFactory.Image(isEntry ? "PortalIn" : "PortalOut", _env, UiArt.Circle, isEntry ? new Color(0.7f, 0.3f, 1f, 0.75f) : new Color(0.3f, 0.9f, 1f, 0.75f));
                    ring.raycastTarget = false;
                    Place(ring.rectTransform, p.x, p.y + (isEntry ? -1f : 1f) * cell * 0.47f, cell * 0.8f, cell * 0.16f);
                    var n = UiFactory.Text("N", _env, (i + 1).ToString(), Mathf.RoundToInt(cell * 0.2f), Color.white, TextAnchor.MiddleCenter);
                    Place(n.rectTransform, p.x - cell * 0.38f, p.y + (isEntry ? -1f : 1f) * cell * 0.38f, cell * 0.3f, cell * 0.3f);
                }
            }
        }

        private void SetLiquid(int r, int c, float amt, char m)
        {
            var img = _liquid?[r, c];
            if (img == null) return;
            if (OnFlowPath(r, c)) { amt = Mathf.Max(amt, SwEngine.CellCapacity * 0.6f); if (m == '\0') m = _flowPathMat; } // açık yol: sürekli akış
            float k = m == '\0' ? 0f : Mathf.Clamp01(amt / SwEngine.CellCapacity);
            FlowNote(r, c, k, m);
            if (IcLiquidTint(img, k)) return;
            img.color = MaterialTint(m, k);
        }

        /// <summary>Kanal görselinde su hep çizili: boşken sönük mor, doldukça tam renk; kum ve lav sıcak tona çeker.</summary>
        private static Color MaterialTint(char m, float k)
        {
            var empty = new Color(0.5f, 0.45f, 0.68f, 1f);
            var full = m == 's' ? new Color(1f, 0.86f, 0.55f, 1f) : m == 'l' ? new Color(1f, 0.62f, 0.4f, 1f) : Color.white;
            return Color.Lerp(empty, full, k <= 0f ? 0f : 0.55f + 0.45f * k);
        }

        private bool IsSourceCell(int r, int c)
        {
            for (int i = 0; i < E.SourceCount; i++) { var sp = E.SourcePos(i); if (sp.R == r && sp.C == c) return true; }
            return false;
        }

        /// <summary>Bağlantılara göre parça ve dönüş (görseller: düz dikey, köşe aşağı+sağ, T sol+sağ+aşağı; UI dönüşü saat yönü tersine).</summary>
        private static (string name, float rot) PipePiece(bool u, bool d, bool l, bool r)
        {
            int n = (u ? 1 : 0) + (d ? 1 : 0) + (l ? 1 : 0) + (r ? 1 : 0);
            if (n == 4) return ("cross", 0f);
            if (n == 3) return ("t", !u ? 0f : !l ? 90f : !d ? 180f : 270f);
            if (n == 2)
            {
                if (u && d) return ("straight", 0f);
                if (l && r) return ("straight", 90f);
                if (d && r) return ("corner", 0f);
                if (u && r) return ("corner", 90f);
                if (u && l) return ("corner", 180f);
                return ("corner", 270f);
            }
            if (n == 1) return ("straight", u || d ? 0f : 90f);
            return ("end", 90f);
        }

        /// <summary>Çevre adımı: seviyeler 350 ms'de yeni hacme akar; çıkışa ulaşan birimler hedef simgesine uçar.</summary>
/// <summary>Konveyör adımı (A6): tüm bant hücrelerinin içeriği eşzamanlı bir hücre kayar (220 ms); bant okları akar.</summary>
        private IEnumerator PlayConveyor()
        {
            if (E == null || !E.HasConveyor) yield break;
            int rows = E.Rows, cols = E.Cols;
            var nv = (RectTransform[,])_views.Clone();
            var ns = (SwCell[,])_shown.Clone();
            var moves = new List<(RectTransform v, Vector2 from, Vector2 to)>();
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    char ch = E.ConveyorAt(r, c);
                    if (ch == '.') continue;
                    var to = SwLevelParser.ConveyorNext(r, c, ch);
                    nv[to.R, to.C] = _views[r, c]; ns[to.R, to.C] = _shown[r, c];
                    if (_views[r, c] != null) moves.Add((_views[r, c], Local(r, c), Local(to.R, to.C)));
                }
            _views = nv; _shown = ns;
            Sfx?.Invoke("block-land");
            _convPhase += 1f;
            yield return Tween(0.22f, t =>
            {
                float k = EaseOut(t);
                foreach (var m in moves) if (m.v) m.v.anchoredPosition = Vector2.Lerp(m.from, m.to, k);
                SetConveyorFlow(_convPhase - 1f + k);
            });
        }

        private float _convPhase;
        private readonly List<(RectTransform arrow, Vector2 basePos, Vector2 dir)> _convArrows = new List<(RectTransform, Vector2, Vector2)>();

        private void SetConveyorFlow(float phase)
        {
            if (ModularBelt) BtFlow(phase);
            float f = phase - Mathf.Floor(phase);
            foreach (var a in _convArrows) if (a.arrow) a.arrow.anchoredPosition = a.basePos + a.dir * (f - 0.5f) * Layout.Cell * 0.12f;
        }

        /// <summary>Zemin katmanı (taşların altında): konveyör bantları ve anahtar çıkışları.</summary>
        private void BuildFloor()
        {
            _convArrows.Clear();
            if (E == null || _pieces == null || (!E.HasConveyor && E.Level.Exits.Count == 0)) return;
            var floor = UiFactory.Rect("Floor", _root);
            Place(floor, Layout.Grid.CenterX, Layout.Grid.CenterY, Layout.Grid.W, Layout.Grid.H);
            floor.SetSiblingIndex(_pieces.GetSiblingIndex());
            var top = UiFactory.Rect("FloorTop", _root); // taşların üstü (oklar, çıkış)
            Place(top, Layout.Grid.CenterX, Layout.Grid.CenterY, Layout.Grid.W, Layout.Grid.H);
            float cell = Layout.Cell;
            if (ModularBelt) BtBuild(floor, top);
            else if (E.HasConveyor)
                for (int r = 0; r < E.Rows; r++)
                    for (int c = 0; c < E.Cols; c++)
                    {
                        char ch = E.ConveyorAt(r, c);
                        if (ch == '.') continue;
                        var p = Local(r, c) + new Vector2(0.5f * _tk, 0f);
                        var belt = UiFactory.Image("Belt", floor, A6("conveyor_straight"), Color.white);
                        belt.raycastTarget = false; belt.preserveAspect = false;
                        Place(belt.rectTransform, p.x, p.y, cell * 1.02f, cell * 1.02f);
                        // Görsel aşağı akar: v 0°, ^ 180°, > 90°, < -90°.
                        float rot = ch == 'v' ? 0f : ch == '^' ? 180f : ch == '>' ? 90f : -90f;
                        belt.rectTransform.localRotation = Quaternion.Euler(0, 0, rot);
                        var dir = ch == 'v' ? Vector2.down : ch == '^' ? Vector2.up : ch == '>' ? Vector2.right : Vector2.left;
                        // Akış oku taşların üstünde, hücreden sonrakine geçiş kenarında (bant taşın altında kalır).
                        var ap = p + dir * cell * 0.5f;
                        var glow = UiFactory.Image("FlowGlow", top, UiArt.Circle, new Color(0.1f, 0.25f, 0.45f, 0.8f));
                        glow.raycastTarget = false;
                        Place(glow.rectTransform, ap.x, ap.y, cell * 0.5f, cell * 0.5f);
                        var ar = UiFactory.Image("Flow", top, A6("conveyor_arrow"), new Color(1f, 1f, 1f, 1f));
                        ar.raycastTarget = false; ar.preserveAspect = true;
                        Place(ar.rectTransform, ap.x, ap.y, cell * 0.4f, cell * 0.25f);
                        ar.rectTransform.localRotation = Quaternion.Euler(0, 0, rot);
                        _convArrows.Add((ar.rectTransform, ap, dir));
                    }
            // Anahtarsız tahtada (ör. 1115 ikinci aşama) çıkış işareti yok: motor aşamalar boyu çıkış listesini tutar.
            bool keyOn = false;
            for (int r = 0; r < E.Rows && !keyOn; r++) for (int c = 0; c < E.Cols; c++) if (E.Cells[r, c].IsKey) { keyOn = true; break; }
            if (!keyOn) { SetConveyorFlow(_convPhase); return; }
            for (int xi = 0; ModularKeys && xi < E.Level.Exits.Count; xi++) KtExit(top, E.Level.Exits[xi], xi);
            for (int xi = 0; ModularRuins && xi < E.Level.Exits.Count; xi++) MtExit(top, E.Level.Exits[xi]);
            foreach (var x in E.Level.Exits)
            {
                if (ModularKeys || ModularRuins) break;
                var p = Local(x.R, x.C) + new Vector2(0.5f * _tk, 0f);
                var ring = UiFactory.Image("Exit", floor, UiArt.Circle, new Color(1f, 0.85f, 0.3f, 0.55f));
                ring.raycastTarget = false;
                Place(ring.rectTransform, p.x, p.y, cell * 1.05f, cell * 1.05f);
                // Çıkış işareti taşların üstünde: hücrenin alt kenarında altın aşağı ok (anahtar buradan çıkar).
                var arrow = UiFactory.Image("ExitArrow", top, A6("conveyor_arrow"), new Color(1f, 0.8f, 0.25f, 1f));
                arrow.raycastTarget = false; arrow.preserveAspect = true;
                Place(arrow.rectTransform, p.x, p.y - cell * 0.5f, cell * 0.55f, cell * 0.34f);
                var tag = UiFactory.Image("ExitKey", top, A6("key"), Color.white);
                tag.raycastTarget = false; tag.preserveAspect = true;
                Place(tag.rectTransform, p.x + cell * 0.36f, p.y - cell * 0.4f, cell * 0.34f, cell * 0.34f);
            }
            SetConveyorFlow(_convPhase);
        }

        private bool HasTwoDoors()
        {
            if (E == null) return false;
            for (int r = 0; r < E.Rows; r++) for (int c = 0; c < E.Cols; c++) if (E.Cells[r, c].Obstacle == SwObstacle.Door && E.Cells[r, c].Key > 1) return true;
            return false;
        }

        private IEnumerator PlayEnv(SwEnvStep st)
        {
            if (_liquid == null) yield break;
            int rows = st.Before.GetLength(0), cols = st.Before.GetLength(1);
            bool any = false;
            for (int r = 0; r < rows && !any; r++) for (int c = 0; c < cols; c++) if (st.Before[r, c] != st.After[r, c]) { any = true; break; }
            if (any) Sfx?.Invoke("booster-recolor");
            // Akış (14_ACTION, D6): hücre boyama değil; kazanan hücreye kaybeden komşusundan (üst, yan, kumda çapraz üst) damla/tane
            // akar (su 120–250 ms, kum 180–350 ms). En çok 24 görsel.
            if (!ReducedMotion)
            {
                int drops = 0;
                for (int r = rows - 1; r >= 0 && drops < 24; r--)
                    for (int c = 0; c < cols && drops < 24; c++)
                    {
                        if (st.After[r, c] <= st.Before[r, c] || _liquid[r, c] == null) continue;
                        char m = st.MatAfter[r, c];
                        foreach (var (pr, pc) in new[] { (r - 1, c), (r, c - 1), (r, c + 1), (r - 1, c - 1), (r - 1, c + 1) })
                        {
                            if (pr < 0 || pc < 0 || pc >= cols || st.Before[pr, pc] <= st.After[pr, pc] || st.MatBefore[pr, pc] != m) continue;
                            bool sand = m == 's';
                            if (!sand && pr != r && pc != c) continue; // su çapraz akmaz
                            float dur = sand ? UnityEngine.Random.Range(0.18f, 0.35f) : UnityEngine.Random.Range(0.12f, 0.25f);
                            Droplet(RootPos(pr, pc), RootPos(r, c), m, dur, drops * 0.02f);
                            drops++;
                            break;
                        }
                    }
                // Çıkış köpüğü ve lav-su buharı (450 ms).
                foreach (var col in st.Collected)
                {
                    var o = RootPos(col.Outlet.R, col.Outlet.C) + new Vector2(0f, -Layout.Cell * 0.3f);
                    for (int k = 0; k < Mathf.Min(4, col.Units); k++)
                        Puff(o, col.Mat == 's' ? new Color(0.95f, 0.85f, 0.6f, 0.8f) : new Color(1f, 1f, 1f, 0.85f), _stoneSize * 0.28f, 0.35f,
                            new Vector2(UnityEngine.Random.Range(-0.4f, 0.4f), UnityEngine.Random.Range(0.1f, 0.4f)) * Layout.Cell);
                }
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < cols; c++)
                        if (st.RockAfter[r, c] && _rockImg[r, c] != null && !_rockImg[r, c].gameObject.activeSelf)
                        {
                            Sfx?.Invoke("crate-armor");
                            for (int k = 0; k < 5; k++)
                                Puff(RootPos(r, c), new Color(0.92f, 0.92f, 0.95f, 0.75f), _stoneSize * 0.35f, 0.45f, new Vector2(UnityEngine.Random.Range(-0.3f, 0.3f), 0.8f) * Layout.Cell);
                        }
            }
            yield return Tween(0.3f, t =>
            {
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < cols; c++)
                    {
                        if (_liquid[r, c] == null) continue;
                        char m = st.MatAfter[r, c] != '\0' ? st.MatAfter[r, c] : st.MatBefore[r, c];
                        SetLiquid(r, c, Mathf.Lerp(st.Before[r, c], st.After[r, c], EaseOut(t)), m);
                    }
            });
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    if (_rockImg[r, c] != null) _rockImg[r, c].gameObject.SetActive(st.RockAfter[r, c]);
            for (int i = 0; i < _srcText.Length; i++) if (_srcText[i] != null) _srcText[i].text = st.SourceLeft[i].ToString();
            RefreshWaterMechs(st);
            RefreshScene(st);
            int flights = 0;
            foreach (var col in st.Collected)
            {
                if (col.Goal < 0 || col.Goal >= _goalIcons.Length || _goalIcons[col.Goal] == null) continue;
                for (int u = 0; u < col.Units && flights < 8; u++, flights++)
                {
                    var g = UiFactory.Image("Drop", _fx, GoalSprite(col.Mat == 's' ? 'a' : 'w'), Color.white);
                    g.raycastTarget = false; g.preserveAspect = true;
                    var o = RootPos(col.Outlet.R, col.Outlet.C);
                    Place(g.rectTransform, o.x, o.y, _stoneSize * 0.6f, _stoneSize * 0.6f);
                    Go(FlyLater(g.rectTransform, col.Goal, u * 0.06f));
                }
            }
            for (int i = 0; i < st.GoalsAfter.Length && i < _shownGoals.Length; i++)
                if (flights == 0 && _shownGoals[i] != st.GoalsAfter[i]) { _shownGoals[i] = st.GoalsAfter[i]; SetGoalCount(i, _shownGoals[i], true); }
        }

        /// <summary>Tek damla/kum tanesi: kaynaktan hedef hücreye hafif yay; kumda küçük ve çok parçalı.</summary>
        private void Droplet(Vector2 from, Vector2 to, char m, float dur, float delay)
        {
            if (_fx == null) return;
            var col = MatColor(m); col.a = 1f;
            int n = m == 's' ? 3 : 1;
            for (int k = 0; k < n; k++)
            {
                var img = UiFactory.Image("Drop", _fx, UiArt.Circle, col);
                img.raycastTarget = false;
                float size = Layout.Cell * (m == 's' ? 0.1f : 0.2f);
                Place(img.rectTransform, from.x, from.y, size, size * (m == 's' ? 1f : 1.25f));
                Go(DropletFx(img.rectTransform, from + new Vector2((k - 1) * size * 0.8f, 0f), to, dur, delay + k * 0.04f));
            }
        }

        private IEnumerator DropletFx(RectTransform rt, Vector2 from, Vector2 to, float dur, float delay)
        {
            if (delay > 0f) yield return Wait(delay);
            var ctrl = (from + to) * 0.5f + new Vector2(0f, Layout.Cell * 0.15f);
            yield return Tween(dur, t =>
            {
                if (!rt) return;
                var a = Vector2.Lerp(from, ctrl, t); var b = Vector2.Lerp(ctrl, to, t);
                rt.anchoredPosition = Vector2.Lerp(a, b, t);
                rt.localScale = Vector3.one * (1f - 0.4f * t);
            });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        /// <summary>Yüzey dalgası: dolu düğümler sürekli küçük dalgalanır (hücre boyama değil; azaltılmış harekette yok).</summary>
        private void WaveLiquid()
        {
            if (_liquid == null || E == null || !E.HasEnv || ReducedMotion) return;
            float time = Time.time;
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    var img = _liquid[r, c];
                    if (img == null) continue;
                    int a = E.AmountAt(r, c);
                    if (a <= 0) continue;
                    float k = a / (float)SwEngine.CellCapacity;
                    // Kanal görseli ölçeklenmez: dolu kanal hafifçe parıldar.
                    float w = 0.5f + 0.5f * Mathf.Sin(time * 3f + c * 0.9f + r * 0.6f);
                    var baseCol = MaterialTint(E.MatAt(r, c), k);
                    img.color = Color.Lerp(baseCol, baseCol * 1.12f, w * k);
                }
        }

        private IEnumerator FlyLater(RectTransform rt, int goal, float delay)
        {
            if (delay > 0f) yield return Wait(delay);
            yield return Fly(rt, goal, 0.45f);
        }

        private IEnumerator RockBreakFx(SwPos p, float at)
        {
            if (at > 0f) yield return Wait(at);
            var img = _rockImg?[p.R, p.C];
            if (img == null) yield break;
            Sfx?.Invoke("crate-break");
            if (_fx != null) Shards(img.rectTransform, A3("steel_cracked"), 5, 0.22f);
            img.gameObject.SetActive(false);
        }

        /// <summary>Aşama geçişi: giriş kilitli; taşlar söner, "Aşama N" bildirimi, yeni tahta ve hedef kartı.</summary>
        private IEnumerator PlayPhase()
        {
            Sfx?.Invoke("star-gain");
            Toast(Loc.F("swipe.phase", E.Phase + 1));
            var all = new List<RectTransform>();
            foreach (var v in _views) if (v != null) all.Add(v);
            yield return Tween(0.35f, t => { foreach (var v in all) if (v) { v.localScale = Vector3.one * (1f - 0.6f * t); SetAlpha(v, 1f - t); } });
            yield return Wait(0.5f);
            var goals = new List<(char, int)>();
            foreach (var g in E.Goals) goals.Add((GoalChar(g), g.Target));
            _data.Goals = goals;
            _data.Moves = E.MovesLeft;
            _busy = false;
            Show(_data, true); // Rebuild bu eşyordamı da durdurur: son adım
        }
    }
}
