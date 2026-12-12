using System;
using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;
using TMPro;

namespace KatKat.UI
{
    /// <summary>Kazanma panelinde gösterilecek ödül (ödeme GameController'da kayıtla yapılmıştır).</summary>
    public struct SwipeWinReward
    {
        public bool Has, FirstWin, Milestone, Chest;
        public int Gold, ChestGold, ChestHammer;
    }

    /// <summary>Kaydırma modu ekranına verilen bölüm görünümü (A1: statik).</summary>
    public sealed class SwipeScreenData
    {
        public int LevelNumber = 1;
        public int Moves = 12;
        /// <summary>Satır 0 üstte; renk kodları R, W, B, P, T.</summary>
        public char[,] Grid;
        public List<(char color, int count)> Goals = new List<(char, int)>();
        /// <summary>Yıldız ilerlemesi 0..1.</summary>
        public float Progress;
        /// <summary>Çekiç, bomba, prizma, swap (D4) adetleri; negatif = kilitli.</summary>
        public int[] Boosters = { 0, 0, 0, 0 };
        /// <summary>A2 kural motoru; null ise A1 statik görünüm.</summary>
        public KatKat.Core.Swipe.SwEngine Engine;
    }

    /// <summary>
    /// Master V2 A1 oyun ekranı (05_UI_ART, 13_SCREENS, DECISIONS D1/D4/D8/D9). Kendi tuvali: 1080×1920 referans, ölçek
    /// genişlik/yükseklik geometrik ortalaması (match 0,5). Yerleşim <see cref="SwipeLayout"/>'tan; orijinal beş taş ve
    /// beyaz karo <c>DropRef</c>'ten değiştirilmeden kullanılır. Diğer görseller <c>Resources/SwipeDev</c> geliştirme
    /// adaylarıdır (nihai değil) ve ekranın köşesinde "PROTOTİP" etiketi görünür. A1'de oyun kuralı yok; taşlar kaymaz.
    /// </summary>
    public sealed partial class SwipeScreen : MonoBehaviour
    {
        public const float RefW = 1080f, RefH = 1920f;
        private const string Dev = "SwipeDev/";

        public event Action ExitConfirmed;
        public Func<bool> GetSound = () => true, GetVibration = () => true;
        public Action<bool> SetSound, SetVibration;
        public Action<string> Sfx;
        /// <summary>Azaltılmış hareket (SaveData.reducedMotion): uçuşlar yerine kısa fade, sarsıntı ve final gücü yok.</summary>
        public Func<bool> GetReducedMotion;
        public bool ReducedMotion => GetReducedMotion != null && GetReducedMotion();

        /// <summary>Ekran yakalama: piksel boyutu ve dp yoğunluğu (null ise gerçek ekran).</summary>
        public static Vector2Int? CaptureSize;
        public static float? CaptureDensity;

        public Canvas Canvas { get; private set; }
        public SwipeLayout Layout { get; private set; }
        public bool GoalCardVisible => _goalCard != null;
        public bool PauseVisible => _pause != null;

        private RectTransform _root;
        private SwipeScreenData _data;
        private Vector2Int _builtFor;
        private RectTransform _goalCard, _pause, _confirm;
        private Coroutine _cardRoutine;

        public static SwipeScreen Create(Camera cam, Transform parent)
        {
            var go = new GameObject("SwipeScreen", typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<SwipeScreen>();
            s.Canvas = go.AddComponent<Canvas>();
            s.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            s.Canvas.worldCamera = cam;
            s.Canvas.planeDistance = 4f;
            s.Canvas.sortingOrder = 800;
            go.AddComponent<GraphicRaycaster>();
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule)).transform.SetParent(parent, false);
            go.SetActive(false);
            return s;
        }

        /// <summary>Tuval ölçeği: 1080×1920'ye göre genişlik ve yükseklik oranlarının geometrik ortalaması (match 0,5).</summary>
        public static float ScaleFor(int w, int h) => Mathf.Sqrt(w / RefW * (h / RefH));

        private Vector2Int PixelSize => CaptureSize ?? new Vector2Int(Screen.width, Screen.height);

        public void Show(SwipeScreenData data, bool goalCard = true)
        {
            _data = data;
            gameObject.SetActive(true);
            Rebuild();
            if (goalCard) ShowGoalCard();
        }

        public void Hide()
        {
            StopPlay();
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (_data != null && CaptureSize == null && PixelSize != _builtFor && !_busy) { bool p = PauseVisible; Rebuild(); if (p) OpenPause(); }
            if (_data != null && Application.isPlaying) { TickPlay(); TickModular(Time.deltaTime); EnTick(Time.deltaTime); WiTick(Time.deltaTime); MlTick(Time.deltaTime); SdTick(Time.deltaTime); DmTick(Time.deltaTime); MtTick(Time.deltaTime); CrTick(Time.deltaTime); LvTick(Time.deltaTime); PtTick(Time.deltaTime); BtTick(Time.deltaTime); FlowTick(Time.deltaTime); BlockTick(Time.deltaTime); IdleTick(Time.deltaTime); PipeTick(Time.deltaTime); PTick(Time.deltaTime); }
        }

        public void Rebuild()
        {
            StopPlay();
            var px = PixelSize;
            _builtFor = px;
            float scale = ScaleFor(px.x, px.y);
            Canvas.scaleFactor = scale;
            if (_root != null) UiFactory.Kill(_root.gameObject);
            _goalCard = _pause = _confirm = null;
            _root = UiFactory.Stretch(UiFactory.Rect("Root", transform));
            var cw = px.x / scale; var ch = px.y / scale;
            var n = SafeAreaFitter.CurrentNormalizedRaw();
            var safe = new LayoutRect(n.x * cw, n.y * ch, n.width * cw, n.height * ch);
            float density = CaptureDensity ?? (Screen.dpi > 0 ? Screen.dpi / 160f : 2.625f);
            int rows = _data.Grid.GetLength(0), cols = _data.Grid.GetLength(1);
            Layout = ModularTanks ? SwipeLayout.Compute(safe, cols, rows, density / scale, ModularExtraTop, ModularExtraBottom)
                : ModularKeys ? SwipeLayout.Compute(safe, cols, rows, density / scale, KtExtraTop, KtExtraBottom)
                : ModularBelt ? SwipeLayout.Compute(safe, cols, rows, density / scale, 0.1f, BtExtraBottom)
                : PipeMode ? SwipeLayout.Compute(safe, cols, rows, density / scale, PipeExtraTop, PipeExtraBottom, PipeExtraSide)
                : SwipeLayout.Compute(safe, cols, rows, density / scale);

            SwipeArt.BeginScreen();
            _scene = E != null && E.HasMask ? LoadScene(E.Level.Id) : null;
            BuildBackground(cw, ch);
            BuildTop();
            BuildGoals();
            BuildBoard();
            FlowReset();
            BuildModular();
            BuildKeyTowers();
            BuildGenerator();
            BuildIslands();
            BuildHourglass();
            BuildRuins();
            BuildCrystal();
            BuildVolcano();
            BuildPortalIslands();
            BuildBoosters();
            var proto = UiFactory.Text("Prototype", _root, Loc.T("swipe.proto"), 26, new Color(1f, 1f, 1f, 0.55f), TextAnchor.LowerRight);
            Place(proto.rectTransform, safe.XMax - 170f, safe.Y + 22f, 320f, 40f);
            AddDraftBadge(safe);
            AfterRebuild();
        }

        // ---- yardımcılar ------------------------------------------------------------------------------

        private static Sprite DevSprite(string name) => Resources.Load<Sprite>(Dev + name);

        /// <summary>Tuval biriminde sol-alt kökenli merkez konumla yerleştirir.</summary>
        private static RectTransform Place(RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        private Image Img(string name, Transform parent, Sprite s, float cx, float cy, float w, float h, bool keepAspect = true)
        {
            var img = UiFactory.Image(name, parent, s, Color.white, s != null && s.border.sqrMagnitude > 0f && !keepAspect);
            img.preserveAspect = keepAspect;
            Place(img.rectTransform, cx, cy, w, h);
            return img;
        }

        public static Sprite StoneSprite(char c)
        {
            string key = c switch { 'R' => "stone_coral", 'W' => "stone_yellow", 'B' => "stone_navy", 'P' => "stone_purple", 'T' => "stone_blue", _ => null };
            return key == null ? null : Resources.Load<Sprite>("DropRef/stones/" + key);
        }

        private void Haptic() { if (GetVibration()) KatKat.Game.Haptics.Light(); }

        // ---- bölümler ---------------------------------------------------------------------------------

        private void BuildBackground(float cw, float ch)
        {
            // Level Art: bölüm teması bağlama tablosundan (bg.<tema>); tema yoksa eski görünüm.
            if (SceneMode) { BuildSceneBackground(cw, ch); return; }
            string theme = E != null && !string.IsNullOrEmpty(E.Level.Theme) ? E.Level.Theme : "forest";
            var bg = SwipeArt.Get(out _, "bg." + theme, "bg.forest") ?? DevSprite("bg_forest");
            var img = UiFactory.Image("Background", _root, bg, Color.white);
            float aspect = bg != null ? bg.rect.width / bg.rect.height : 9f / 16f;
            float w = Mathf.Max(cw, ch * aspect), h = w / aspect; // kapla (cover)
            Place(img.rectTransform, cw * 0.5f, ch * 0.5f, w, h);
            // Merkez düşük kontrast: hafif koyu örtü (05_UI_ART: gerekirse %20 scrim).
            var scrim = UiFactory.Image("Scrim", _root, null, new Color(0.08f, 0.04f, 0.16f, 0.2f));
            UiFactory.Stretch(scrim.rectTransform);
        }

        /// <summary>Teslim görsellerinde içeriğin kapladığı alan (0..1; x soldan, y üstten). Saydam kenarlar hesaba katılır.</summary>
        private static readonly Dictionary<string, Rect> ContentBox = new Dictionary<string, Rect>
        {
        };

        /// <summary>Görselin görünen içeriğini (cx, cy) merkezli w×h kutuya oranı bozmadan sığdırır; içerik boyutunu döner.</summary>
        private Image Fit(string name, Transform parent, string sprite, float cx, float cy, float w, float h, out Vector2 content)
        {
            var s = DevSprite(sprite);
            var img = UiFactory.Image(name, parent, s, Color.white);
            var box = ContentBox.TryGetValue(sprite, out var b) ? b : new Rect(0, 0, 1, 1);
            float pw = s != null ? s.rect.width : 1f, ph = s != null ? s.rect.height : 1f;
            float cwPx = box.width * pw, chPx = box.height * ph;
            float k = Mathf.Min(w / cwPx, h / chPx);
            content = new Vector2(cwPx * k, chPx * k);
            float fw = pw * k, fh = ph * k;
            float ox = (0.5f - (box.x + box.width * 0.5f)) * fw;
            float oy = -(0.5f - (box.y + box.height * 0.5f)) * fh; // y üstten ölçülür
            Place(img.rectTransform, cx + ox, cy + oy, fw, fh);
            return img;
        }

        private static readonly Color InkPurple = new Color(0.25f, 0.08f, 0.38f);

        /// <summary>Batch09 görseli: tuvalde sol-üst kökenli, piksel → tuval dönüşümü (k = tuval birimi / görsel pikseli).</summary>
        private readonly struct Art
        {
            public readonly float X0, YTop, K;
            public Art(float cx, float cy, float w, Sprite s) { K = w / (s != null ? s.rect.width : 1f); X0 = cx - w * 0.5f; YTop = cy + (s != null ? s.rect.height : 1f) * K * 0.5f; }
            public float X(float px) => X0 + px * K;
            public float Y(float py) => YTop - py * K;
        }

        private Image ArtImage(string name, Transform parent, string sprite, float cx, float cy, float w, out Art art)
        {
            var s = DevSprite(sprite);
            var img = UiFactory.Image(name, parent, s, Color.white);
            art = new Art(cx, cy, w, s);
            float h = s != null ? w * s.rect.height / s.rect.width : w;
            Place(img.rectTransform, cx, cy, w, h);
            return img;
        }

        private static Image Sliced(Image img, float displayPxPerSpritePx)
        {
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.0001f, displayPxPerSpritePx);
            return img;
        }

        private void BuildTop()
        {
            var L = Layout; var row = L.TopRow;
            float s = L.PauseSize;
            var pause = UiFactory.SpriteButton("Pause", _root, DevSprite("icon_pause"), new Vector2(s, s), () => { Sfx?.Invoke("ui-tap"); Haptic(); OpenPause(); });
            ((Image)pause.targetGraphic).preserveAspect = true;
            Place((RectTransform)pause.transform, row.X + UiSide + s * 0.5f, row.CenterY, s, s);

            // Hamle (sağ): Batch09 taş halka yuvası (iç oyuk x 45–160, y 35–150 px) + sayı.
            float m = Mathf.Min(row.H * 1.0f, 210f);
            float mcx = row.XMax - UiSide - m * 0.5f;
            ArtImage("Moves", _root, "b09_slot", mcx, row.CenterY, m, out var ma);
            var num = UiFactory.Title("MovesCount", _root, _data.Moves.ToString(), Mathf.RoundToInt(60f * ma.K), Color.white, InkPurple);
            Place(num.rectTransform, ma.X(102), ma.Y(80), 110f * ma.K, 64f * ma.K);
            _movesText = num;
            var lbl = UiFactory.Title("MovesLabel", _root, Loc.T("hud.moves"), Mathf.RoundToInt(22f * ma.K), Color.white, InkPurple);
            Place(lbl.rectTransform, ma.X(102), ma.Y(128), 110f * ma.K, 26f * ma.K);

            // Orta: bölüm etiketi + altında Batch09 yıldızlı ilerleme çubuğu.
            float side = UiSide + Mathf.Max(s, m) + 20f;
            float midW = row.W - 2f * side;
            float barH = Mathf.Min(64f, row.H * 0.34f), barGap = 10f;
            float headH = row.H - barH - barGap;
            Fit("LevelHeader", _root, "header_empty", row.CenterX, row.YMax - headH * 0.5f, midW, headH, out var hc);
            float headY = row.YMax - headH * 0.5f;
            var lt = UiFactory.Title("Level", _root, Loc.F("pause.level", _data.LevelNumber), Mathf.RoundToInt(hc.y * 0.2f), Color.white, InkPurple);
            Place(lt.rectTransform, row.CenterX, headY - hc.y * 0.2f, hc.x * 0.7f, hc.y * 0.3f);
            lt.enableAutoSizing = true; lt.fontSizeMax = Mathf.RoundToInt(hc.y * 0.2f); lt.fontSizeMin = 18;

            // Çubuk görseli 795×135: sol madalyon 160 px, sağ kapak 30 px; oluk arası uzar.
            float k = barH / 135f;
            float barW = Mathf.Min(row.W - 2f * UiSide - s - 20f, 620f), barX = row.CenterX, barY = row.Y + barH * 0.5f;
            var track = Sliced(UiFactory.Image("ProgressTrack", _root, DevSprite("b09_progress_track"), Color.white), k);
            Place(track.rectTransform, barX, barY, barW, barH);
            float tx0 = barX - barW * 0.5f + 160f * k, tx1 = barX + barW * 0.5f - 30f * k;
            float p = Mathf.Clamp01(_data.Progress);
            var fill = Sliced(UiFactory.Image("ProgressFill", _root, DevSprite("b09_progress_fill"), Color.white), k);
            float fw = Mathf.Max(50f * k, p * (tx1 - tx0));
            Place(fill.rectTransform, tx0 + fw * 0.5f, barY, fw, barH);
            _fill = fill.rectTransform; _barK = k; _barTx0 = tx0; _barTx1 = tx1; _barY = barY; _barH = barH;
            for (int i = 0; i < 3; i++)
            {
                float t = (i + 1) / 3f;
                var st = UiFactory.Image("Star" + i, _root, DevSprite(p >= t ? "b09_star_full" : "b09_star_empty"), Color.white);
                st.preserveAspect = true;
                float sx = Mathf.Lerp(tx0, tx1, t) - (i == 2 ? barH * 0.45f : 0f);
                Place(st.rectTransform, sx, barY, barH * 1.05f, barH * 1.05f);
                _starImgs[i] = st;
            }
        }

        private const float UiSide = 28f;

        private void BuildGoals()
        {
            var L = Layout; int n = Mathf.Min(_data.Goals.Count, SwipeLayout.MaxGoals);
            if (n == 0) return;
            // Hedef kartları üst bölümün altına iner; tahta alanının üstte kullanılmayan payını da kullanır (küçük kalmasın).
            // Tahtanın üstündeki mekanizma (kule, depo) payı kartın altında kalmalı: kart yalnız onun üstüne uzanır.
            float deco = (ModularKeys ? KtExtraTop : ModularTanks ? ModularExtraTop : ModularRuins ? 1.25f : PipeMode ? PipeExtraTop : 0f) * (L.Cell + SwipeLayout.CellGap); // tapınak alınlığı (kullanıcı 2026-12-13)
            float spare = Mathf.Max(0f, L.BoardArea.YMax - L.Frame.YMax - deco - 16f);
            float h = Mathf.Min(L.GoalRow.H + spare, L.GoalRow.H * 1.7f);
            const float aspect = 586f / 496f; // goal_panel_empty (kırpılmış)
            float gap = 14f;
            float w = Mathf.Min(h * aspect, (L.Column.W - 2f * UiSide - (n - 1) * gap) / n);
            h = w / aspect;
            float top = L.GoalRow.YMax, cy = top - h * 0.5f;
            float x0 = L.Column.CenterX - (n * w + (n - 1) * gap) * 0.5f + w * 0.5f;
            _goalIcons = new RectTransform[n]; _goalCounts = new Text[n]; _goalChecks = new Image[n];
            for (int i = 0; i < n; i++)
            {
                float x = x0 + i * (w + gap);
                var (color, count) = _data.Goals[i];
                var bg = UiFactory.Image("GoalPanel" + i, _root, DevSprite("goal_panel_empty"), Color.white);
                Place(bg.rectTransform, x, cy, w, h);
                // Krem gövde görselde y %47–%85, x %11–%89. Taş gövdenin solunda büyük, sayı sağında büyük (üstteki mor
                // yuvaya sığdırılan sayı okunmuyordu). Mor yuva süs olarak kalır.
                float bodyY = top - h * 0.655f, icon = h * 0.36f;
                var ic = UiFactory.Image("Goal" + i, _root, GoalSprite(color), Color.white);
                ic.preserveAspect = true;
                float gi = icon * GoalIconScale(color);
                Place(ic.rectTransform, x - w * 0.15f, bodyY, gi, gi);
                _goalIcons[i] = ic.rectTransform;
                var chk = UiFactory.Image("Check" + i, _root, DevSprite("icon_check"), Color.white);
                chk.preserveAspect = true;
                Place(chk.rectTransform, x + w * 0.17f, bodyY, h * 0.26f, h * 0.26f);
                chk.gameObject.SetActive(false);
                _goalChecks[i] = chk;
                var c = UiFactory.Title("Count" + i, _root, count.ToString(), Mathf.RoundToInt(h * 0.22f), InkPurple, Color.white);
                c.enableAutoSizing = true; c.fontSizeMax = Mathf.RoundToInt(h * 0.22f); c.fontSizeMin = 14;
                Place(c.rectTransform, x + w * 0.17f, bodyY, w * 0.34f, h * 0.3f);
                _goalCounts[i] = c;
            }
        }

        private void BuildBoard()
        {
            var L = Layout;
            // Batch09 taş-altın çerçeve (345×350, köşe dilimi 100 px; kristaller kenardan 90 px içeri taşar, oyuk 55 px'te).
            float inset = L.Frame.X < L.Grid.X ? L.Grid.X - L.Frame.X : 30f;
            float fs = inset / 90f;
            if (ScenePlate) { } // konsept sahnesinde tahta zemini ve çerçeve sahneden
            else if (E != null && (E.HasMask || ModularKeys || ModularBelt)) { BuildMaskBoard(); BuildSceneFront(); } // Level Art: maskeden otomatik çerçeve, boşlukta zemin yok
            else
            {
                var well = UiFactory.Image("Well", _root, UiArt.Box, new Color(0.16f, 0.08f, 0.28f, 0.9f), true);
                Place(well.rectTransform, L.Grid.CenterX, L.Grid.CenterY, L.Grid.W + inset * 1.0f, L.Grid.H + inset * 1.0f);
                var frame = Sliced(UiFactory.Image("Frame", _root, DevSprite("b09_board_frame"), Color.white), fs);
                Place(frame.rectTransform, L.Grid.CenterX, L.Grid.CenterY, L.Grid.W + inset * 2f, L.Grid.H + inset * 2f);
            }
            _tileSprite = TileFace;
            int rows = _data.Grid.GetLength(0), cols = _data.Grid.GetLength(1);
            // Beyaz karo 164×172 (alt kenarda 3B dudak). Karo kendi oranında çizilir; düz yüzü (x 8–154, y 5–155 px,
            // merkez 81,5/80) hücre merkezine oturur. Taş, yüzün içinde dört kenardan eşit boşlukla durur.
            // Karo yüzü (147 px) hücreyi doldurur; görselin saydam payı komşuya taşar, karolar arası görünür boşluk yalnız
            // hücre aralığı kadar (kullanıcı 2026-12-12: "karolar arası boşluk çok fazla"; önceki tk = Cell/164).
            // Blok indirme ölçüsü (kullanıcı 2026-12-12: "hücreler arası boşluk blok indirmedeki gibi olsun, karoları ona göre ayarla"):
            // yuva = hücre adımının 0,955/1,025'i; karo yüzü yuvayla aynı boyda, kasa da yuva boyunda.
            float slot = L.Cell * SlotRatio;
            float tk = slot / 147f;
            float tileH = 172f * tk, tileDy = (80f - 86f) * tk;           // yüz merkezi karo merkezinin 6 px üstünde
            float faceW = 147f * tk, faceH = 151f * tk;
            float margin = 10f * tk;                                       // dört kenarda eşit boşluk
            float stoneVisible = Mathf.Min(faceW, faceH) - 2f * margin;
            float stoneSize = stoneVisible * 256f / 248f;                  // taş görselinde her kenarda 4 px saydam pay
            float crateSize = slot; // kasa karo genişliğinde (kullanıcı 2026-12-12: "kasa çok küçük"; eski faceW×1,02)
            // Beyaz karo taşın parçası: taşla birlikte durur, düşer ve kırılınca kalkar; özel güç ve engelin altında karo yok
            // (kullanıcı kararı 2026-12-11).
            _tileH = tileH; _tileDy = tileDy;
            BuildPieces(tk, stoneSize, crateSize);
        }

        /// <summary>Güçlendirici karoları (Batch09, 122×135). Çekiç Batch09'da yok: boş karo + mevcut çekiç simgesi.</summary>
        private static readonly string[] BoosterTiles = { "b09_tile_empty", "b09_bomb", "b09_prism", "b09_swap" };

        private void BuildBoosters()
        {
            var L = Layout;
            float h = Mathf.Min(L.SlotSize, L.Bottom.H * 0.86f), w = h * 122f / 135f;
            BoosterReset();
            for (int i = 0; i < SwipeLayout.BoosterSlots; i++)
            {
                var (x, y) = L.SlotCenter(i);
                int count = _data.Boosters != null && i < _data.Boosters.Length ? _data.Boosters[i] : 0;
                bool locked = count < 0;
                var tile = UiFactory.Image("Booster" + i, _root, DevSprite(BoosterTiles[i]), Color.white);
                tile.preserveAspect = true;
                Place(tile.rectTransform, x, y, w, h);
                Image icon = tile;
                if (i == 0)
                {
                    icon = UiFactory.Image("BoosterIcon0", _root, DevSprite("icon_hammer"), Color.white);
                    icon.preserveAspect = true;
                    Place(icon.rectTransform, x, y + h * 0.02f, w * 0.74f, w * 0.74f);
                }
                float bd = w * 0.36f, bx = x + w * 0.44f, by = y + h * 0.42f;
                if (locked)
                {
                    tile.color = new Color(0.62f, 0.6f, 0.68f, 1f);
                    if (icon != tile) icon.color = new Color(0.55f, 0.55f, 0.6f, 0.9f);
                    var lb = UiFactory.Image("LockBadge" + i, _root, UiArt.Circle, new Color(0.2f, 0.12f, 0.3f, 1f));
                    Place(lb.rectTransform, bx, by, bd, bd);
                    var lk = UiFactory.Image("Lock" + i, lb.transform, UiArt.Icon(UiIcon.Lock), Color.white);
                    Place(lk.rectTransform, bd * 0.5f, bd * 0.52f, bd * 0.56f, bd * 0.56f);
                    continue;
                }
                var ring = UiFactory.Image("BadgeRing" + i, _root, UiArt.Circle, Color.white);
                Place(ring.rectTransform, bx, by, bd + 6f, bd + 6f);
                var badge = UiFactory.Image("Badge" + i, _root, UiArt.Circle, new Color(0.13f, 0.7f, 0.72f));
                Place(badge.rectTransform, bx, by, bd, bd);
                var t = UiFactory.Title("Count", badge.transform, count.ToString(), Mathf.RoundToInt(bd * 0.58f), Color.white, new Color(0.02f, 0.3f, 0.34f));
                UiFactory.Stretch(t.rectTransform);
                _bstTile[i] = tile.rectTransform; _bstIcon[i] = icon.rectTransform; _bstCount[i] = t;
                var hit = UiFactory.Image("Hit" + i, _root, null, new Color(0, 0, 0, 0));
                Place(hit.rectTransform, x, y, w, h);
                hit.raycastTarget = true;
                var btn = hit.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                int slot = i;
                btn.onClick.AddListener(() => { Sfx?.Invoke("ui-tap"); Haptic(); BoosterPressed(slot); });
            }
        }

        // ---- bölüm başı hedef kartı (800 ms, dokununca atlanır) -----------------------------------------

        /// <summary>
        /// 9-dilimli krem panel (goal_card_empty kırpılmış 496 px). Genişlik görselin kendi oranında ölçeklenir, yalnız boy uzar;
        /// alttaki kristal süsü bozulmaz. İçerik alanı (krem gövde, kristalin üstü) döner.
        /// </summary>
        private LayoutRect CardPanel(Transform parent, float cx, float cy, float w, float h)
        {
            const float px = 496f, top = 84f, bottom = 136f, side = 84f;
            var img = UiFactory.Image("Panel", parent, DevSprite("goal_card_empty"), Color.white);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = px / w;
            Place(img.rectTransform, cx, cy, w, h);
            img.raycastTarget = true;
            float k = w / px;
            // Krem gövde kenardan ~34 px içeride başlar; kristal alt dilimin üst ~%10 unda yükselir.
            float x0 = cx - w * 0.5f + 40f * k, x1 = cx + w * 0.5f - 40f * k;
            float y1 = cy + h * 0.5f - 40f * k, y0 = cy - h * 0.5f + (bottom + 10f) * k;
            return new LayoutRect(x0, y0, x1 - x0, y1 - y0);
        }

        private static readonly Color PanelInk = new Color(0.36f, 0.16f, 0.52f);

        public void ShowGoalCard()
        {
            var L = Layout;
            _goalCard = UiFactory.Stretch(UiFactory.Rect("GoalCard", _root));
            var dim = UiFactory.Image("Dim", _goalCard, null, new Color(0.05f, 0.02f, 0.1f, 0.5f));
            UiFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            var skip = dim.gameObject.AddComponent<Button>();
            skip.transition = Selectable.Transition.None;
            skip.onClick.AddListener(SkipGoalCard);
            float w = Mathf.Min(L.Column.W * 0.8f, 760f), h = w * 0.96f;
            var c = CardPanel(_goalCard, L.Column.CenterX, L.BoardArea.CenterY, w, h);
            var title = UiFactory.Title("Title", _goalCard, Loc.F("pause.level", _data.LevelNumber), Mathf.RoundToInt(w * 0.085f), PanelInk, Color.white);
            Place(title.rectTransform, c.CenterX, c.YMax - c.H * 0.12f, c.W, c.H * 0.2f);
            var sub = UiFactory.Text("Goals", _goalCard, Loc.T("swipe.goals"), Mathf.RoundToInt(w * 0.058f), new Color(0.42f, 0.3f, 0.5f));
            Place(sub.rectTransform, c.CenterX, c.YMax - c.H * 0.3f, c.W, c.H * 0.14f);
            int n = Mathf.Min(_data.Goals.Count, SwipeLayout.MaxGoals);
            float item = Mathf.Min(c.W * 0.27f, c.W / (n * 1.25f));
            for (int i = 0; i < n; i++)
            {
                float x = c.CenterX + (i - (n - 1) * 0.5f) * item * 1.3f;
                var ic = UiFactory.Image("Goal" + i, _goalCard, GoalSprite(_data.Goals[i].color), Color.white);
                ic.preserveAspect = true;
                float gi = item * GoalIconScale(_data.Goals[i].color);
                Place(ic.rectTransform, x, c.Y + c.H * 0.46f, gi, gi);
                var t = UiFactory.Title("Count" + i, _goalCard, _data.Goals[i].count.ToString(), Mathf.RoundToInt(item * 0.46f), PanelInk, Color.white);
                Place(t.rectTransform, x, c.Y + c.H * 0.46f - item * 0.8f, item * 1.2f, item * 0.55f);
            }
            if (Application.isPlaying) _cardRoutine = StartCoroutine(CardTimer());
        }

        private IEnumerator CardTimer()
        {
            yield return new WaitForSecondsRealtime(0.8f);
            var cg = _goalCard != null ? _goalCard.gameObject.AddComponent<CanvasGroup>() : null;
            for (float t = 0; cg != null && t < 0.2f; t += Time.unscaledDeltaTime) { cg.alpha = 1f - t / 0.2f; yield return null; }
            SkipGoalCard();
        }

        public void SkipGoalCard()
        {
            if (_cardRoutine != null) StopCoroutine(_cardRoutine);
            _cardRoutine = null;
            if (_goalCard != null) UiFactory.Kill(_goalCard.gameObject);
            _goalCard = null;
        }

        // ---- duraklat: devam, ses, titreşim, çıkış onayı (13_SCREENS) -----------------------------------

        public void OpenPause()
        {
            if (_pause != null) return;
            SkipGoalCard();
            var L = Layout;
            _pause = UiFactory.Stretch(UiFactory.Rect("Pause", _root));
            var dim = UiFactory.Image("Dim", _pause, null, new Color(0.05f, 0.02f, 0.1f, 0.6f));
            UiFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            // Batch09 duraklat paneli (365×495; gömülü yazı ve düğmeler silindi). Konsept karakterin üstüne bizim maskot.
            float w = Mathf.Min(L.Column.W * 0.84f, 760f);
            float cy = L.Safe.CenterY - 20f;
            var panel = ArtImage("Panel", _pause, "b09_pause_panel", L.Column.CenterX, cy, w, out var a);
            panel.raycastTarget = true;
            var mascot = UiFactory.Image("Mascot", _pause, Resources.Load<Sprite>("PremiumV6/rank/mascot"), Color.white);
            mascot.preserveAspect = true;
            float mw = 158f * a.K, mh = mw * 916f / 1049f;
            Place(mascot.rectTransform, a.X(206), a.Y(116) + mh * 0.5f, mw, mh);
            // Başlık şeridi (yazı alanı x 82–290, y 124–170).
            var title = UiFactory.Title("Title", _pause, Loc.T("pause.title"), Mathf.RoundToInt(30f * a.K), Color.white, InkPurple);
            Place(title.rectTransform, a.X(186), a.Y(147), 196f * a.K, 40f * a.K);
            title.enableAutoSizing = true; title.fontSizeMax = Mathf.RoundToInt(30f * a.K); title.fontSizeMin = 16;
            // Kırmızı kapat düğmesi görselde: üstüne dokunma alanı.
            var close = UiFactory.Image("Close", _pause, null, new Color(0, 0, 0, 0));
            Place(close.rectTransform, a.X(325), a.Y(113), 64f * a.K, 64f * a.K);
            close.raycastTarget = true;
            var cb = close.gameObject.AddComponent<Button>();
            cb.transition = Selectable.Transition.None;
            cb.onClick.AddListener(() => { Sfx?.Invoke("ui-tap"); Haptic(); ClosePause(); });
            // İçerik alanı: krem gövde x 48–316, y 200–462.
            float cx = a.X(182), bw = 236f * a.K, bh = 64f * a.K, rh = 50f * a.K, gap = 12f * a.K;
            float y = a.Y(204) - bh * 0.5f;
            PanelButton(_pause, "Resume", Loc.T("btn.continue"), true, cx, y, bw, bh, ClosePause);
            y -= bh * 0.5f + gap + rh * 0.5f;
            Toggle("Sound", Loc.T("ui.sound"), UiIcon.SoundOn, UiIcon.SoundOff, GetSound, v => SetSound?.Invoke(v), cx, y, bw, rh);
            y -= rh + gap;
            Toggle("Vibration", Loc.T("ui.vibration"), UiIcon.VibrateOn, UiIcon.VibrateOff, GetVibration, v => SetVibration?.Invoke(v), cx, y, bw, rh);
            y -= rh * 0.5f + gap + bh * 0.5f;
            PanelButton(_pause, "Exit", Loc.T("daily.leave"), false, cx, y, bw, bh, OpenConfirm);
        }

        public void ClosePause()
        {
            if (_confirm != null) UiFactory.Kill(_confirm.gameObject);
            if (_pause != null) UiFactory.Kill(_pause.gameObject);
            _pause = _confirm = null;
        }

        /// <summary>Batch09 hap düğme (235×125, oynat üçgeni silindi; yan kapak 62 px 9-dilim). Yeşil = ana, mor = ikincil.</summary>
        private Button PanelButton(Transform parent, string name, string label, bool primary, float cx, float cy, float w, float h, Action onClick)
        {
            var sprite = DevSprite(primary ? "b09_btn_normal" : "b09_btn_purple");
            var b = UiFactory.SpriteButton(name, parent, sprite, new Vector2(w, h), () => { Sfx?.Invoke("ui-tap"); Haptic(); onClick(); }, DevSprite(primary ? "b09_btn_pressed" : null));
            var img = Sliced((Image)b.targetGraphic, h / 125f);
            img.preserveAspect = false;
            Place((RectTransform)b.transform, cx, cy, w, h);
            var t = UiFactory.Title("Label", b.transform, label, Mathf.RoundToInt(h * 0.4f), Color.white, primary ? new Color(0.1f, 0.32f, 0.02f) : new Color(0.3f, 0.1f, 0.45f));
            UiFactory.Stretch(t.rectTransform, h * 0.3f, h * 0.3f, h * 0.14f, h * 0.2f);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.enableAutoSizing = true; t.fontSizeMax = Mathf.RoundToInt(h * 0.4f); t.fontSizeMin = 12;
            return b;
        }

        private static readonly Color RowBg = new Color(0.86f, 0.74f, 0.66f, 1f);

        private void Toggle(string name, string label, UiIcon on, UiIcon off, Func<bool> get, Action<bool> set, float cx, float cy, float w, float h)
        {
            var parent = _pause;
            var row = UiFactory.Image(name, parent, UiArt.Box, RowBg, true);
            Place(row.rectTransform, cx, cy, w, h);
            row.raycastTarget = true;
            var icon = UiFactory.Image("Icon", row.transform, UiArt.Icon(get() ? on : off), InkPurple);
            Place(icon.rectTransform, h * 0.62f, h * 0.5f, h * 0.52f, h * 0.52f);
            var t = UiFactory.Text("Label", row.transform, label, Mathf.RoundToInt(h * 0.4f), InkPurple, TextAnchor.MiddleLeft);
            Place(t.rectTransform, h * 1.2f + (w - h * 3f) * 0.5f, h * 0.5f, w - h * 3f, h);
            Color onC = new Color(0.16f, 0.55f, 0.1f), offC = new Color(0.75f, 0.2f, 0.25f);
            var state = UiFactory.Text("State", row.transform, Loc.T(get() ? "swipe.on" : "swipe.off"), Mathf.RoundToInt(h * 0.36f), get() ? onC : offC, TextAnchor.MiddleRight);
            Place(state.rectTransform, w - h * 1.1f, h * 0.5f, h * 1.8f, h);
            var b = row.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() =>
            {
                bool v = !get();
                set(v);
                icon.sprite = UiArt.Icon(v ? on : off);
                state.text = Loc.T(v ? "swipe.on" : "swipe.off");
                state.color = v ? onC : offC;
                Sfx?.Invoke("ui-tap");
                Haptic();
            });
        }

        /// <summary>Çıkış onayı (Batch09 paneli 296×335; soru ve ✗/✓ silindi). Duraklat paneli gizlenir; "Hayır" geri getirir.</summary>
        private void OpenConfirm()
        {
            if (_pause == null || _confirm != null) return;
            var L = Layout;
            _pause.gameObject.SetActive(false);
            _confirm = UiFactory.Stretch(UiFactory.Rect("Confirm", _root));
            var dim = UiFactory.Image("Dim", _confirm, null, new Color(0.05f, 0.02f, 0.1f, 0.6f));
            UiFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            float w = Mathf.Min(L.Column.W * 0.8f, 720f);
            var panel = ArtImage("Panel", _confirm, "b09_exit_panel", L.Column.CenterX, L.Safe.CenterY, w, out var a);
            panel.raycastTarget = true;
            var q = UiFactory.Text("Ask", _confirm, Loc.T("swipe.exit.ask"), Mathf.RoundToInt(22f * a.K), new Color(0.36f, 0.12f, 0.2f));
            Place(q.rectTransform, a.X(146), a.Y(170), 200f * a.K, 100f * a.K);
            float bw = 106f * a.K, bh = 54f * a.K;
            PanelButton(_confirm, "No", Loc.T("swipe.no"), true, a.X(92), a.Y(255), bw, bh, () =>
            {
                if (_confirm != null) UiFactory.Kill(_confirm.gameObject);
                _confirm = null;
                if (_pause != null) _pause.gameObject.SetActive(true);
            });
            PanelButton(_confirm, "Yes", Loc.T("swipe.yes"), false, a.X(200), a.Y(255), bw, bh, () => { ClosePause(); ExitConfirmed?.Invoke(); });
        }

        /// <summary>Ekran yakalama: onay penceresini aç.</summary>
        public void OpenConfirmForCapture() { OpenPause(); OpenConfirm(); }
    }
}
