using System;
using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace KatKat.Board3D
{
    /// <summary>
    /// Gerçek 3D oyun tahtası çizicisi (2026-12-04, "Stone Burst – Gerçek 3D Katmanlı Oyun Tahtası Mimarisi"). Oyun mantığı 2B ızgara
    /// (satır, sütun, katman) kalır; görsel nesneler XZ düzleminde gerçek dünya koordinatında: sütun → X, satır → Z (satır 0 arkada),
    /// katman → Y. Taş ve tepsi gerçek 3D model, aynı dik izdüşümlü kamerayla çizilir; örtüşmeyi derinlik tamponu çözer (sıralama
    /// hilesi, katman kaydırması, billboard yok). Dokunma 3D ışınla, yalnız üst taş çarpıştırıcısına.
    /// <para>Hiyerarşi: BoardRoot (bu) → TrayModel, GridRoot → Cell_r_c → Stone_Layer_k, ObstaclesRoot, EffectsRoot; kardeş olarak
    /// BoardCamera ve Lighting (KeyLight, FillLight).</para>
    /// </summary>
    public sealed partial class BoardRenderer3D : MonoBehaviour
    {
        public BoardVisualSettings Settings;
        public Camera BoardCamera { get; private set; }
        public Transform GridRoot { get; private set; }
        public Transform EffectsRoot { get; private set; }
        public Transform ObstaclesRoot { get; private set; }
        public TrayView3D Tray { get; private set; }
        public bool OpenFloor { get; set; }
        /// <summary>2026-12-04 blok indirme testi (kullanıcı: "açı dik olacak"): kamera tahtaya tam tepeden bakar.</summary>
        public bool TopDown { get; set; }
        /// <summary>Oyun içi (Board3DBridge): kamera bir dokuya çizer, tahta dokunun tamamına sığar (ayarın ekran alanı yerine).</summary>
        public Rect? ViewportOverride;
        public int Rows => _rows;
        public int Columns => _cols;

        private int _rows, _cols;
        private List<StoneView3D>[] _cells = new List<StoneView3D>[0];
        private Transform[] _cellRoots = new Transform[0];
        private Light _key, _fill;
        private int _viewHash, _layoutHash;
        private Func<int, int, IReadOnlyList<LayerColor>> _layers;
        private bool[] _active = new bool[0];
        private readonly Dictionary<LayerColor, Stack<StoneView3D>> _pool = new Dictionary<LayerColor, Stack<StoneView3D>>();
        private readonly Dictionary<LayerColor, StoneView3D> _prefabs = new Dictionary<LayerColor, StoneView3D>();
        private Transform _poolRoot;

        private struct Anim { public StoneView3D Stone; public float T; public bool Pop; }
        private readonly List<Anim> _anims = new List<Anim>();

        public static string PrefabName(LayerColor c)
        {
            switch (c)
            {
                case LayerColor.Coral: return "kirmizi";
                case LayerColor.Blue: return "turkuaz";
                case LayerColor.Purple: return "mor";
                case LayerColor.Yellow: return "inci";
                case LayerColor.Navy: return "mavi";
                default: return "turkuaz"; // yeşilin modeli yok
            }
        }

        private BoardVisualSettings S => Settings != null ? Settings : (Settings = BoardVisualSettings.Default);

        /// <summary>
        /// Tahtayı kurar. <paramref name="active"/> etkin hücre (null: hepsi), <paramref name="layers"/> hücrenin alttan üste katmanları.
        /// </summary>
        public void Build(int rows, int cols, Func<int, int, bool> active, Func<int, int, IReadOnlyList<LayerColor>> layers)
        {
            EnsureRig();
            Clear();
            _rows = rows; _cols = cols; _layers = layers;
            _cells = new List<StoneView3D>[rows * cols];
            _cellRoots = new Transform[rows * cols];
            _active = new bool[rows * cols];
            if (!OpenFloor) BuildMarginSlots();
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int i = r * cols + c;
                _active[i] = active == null || active(r, c);
                var cell = new GameObject($"Cell_{r}_{c}").transform;
                cell.SetParent(GridRoot, false);
                _cellRoots[i] = cell;
                _cells[i] = new List<StoneView3D>(5);
                // 2026-12-04 (kullanıcı: "Hiç taş olmayan boş alanların hücrelerini kaldıralım"): açılışta taşı olmayan ya da etkin
                // olmayan hücreye karo yok; tepsi zemini görünür, şeklin dışı boş kalır.
                var ls = _active[i] ? layers(r, c) : null;
                if (ls == null || ls.Count == 0) continue;
                if (!OpenFloor) AddSlot(cell, false);
                if (S.ContactShadows || (S.SoftShadows && S.FloorReflection <= 0f)) AddContact(cell);
                for (int k = 0; k < ls.Count; k++) _cells[i].Add(Spawn(ls[k], cell));
            }
            Relayout();
            FitCamera();
        }

        /// <summary>Hücre köküne X/Z; taşlara yalnız Y (aynı kaydırma iki kez uygulanmaz).</summary>
        public void Relayout()
        {
            var s = S;
            float innerW = _cols * s.CellSizeX - s.CellGap + 2f * s.TrayPadding;
            float innerD = _rows * s.CellSizeZ - s.CellGap + 2f * s.TrayPadding + s.TrayBackPadding;
            Tray.Fit(innerW, innerD, s.TrayRimWidth, s.TrayBaseHeight, s.TrayRimHeight);
            Tray.SetShade(s.TrayShade, s.TraySmoothness);
            // Izgara kökü tepsinin iç tabanında.
            GridRoot.localPosition = new Vector3(0f, Tray.FloorY + s.BoardFloorOffset + s.SlotHeight, -s.TrayBackPadding * 0.5f);
            UpdateSlots();
            if (Tray != null) foreach (var r in Tray.GetComponentsInChildren<Renderer>()) r.enabled = s.ShowTray;
            if (_trayShadow != null) _trayShadow.enabled = s.ShowTray;
            LayoutTrayShadow();
            LayoutVignette(innerW, innerD);
            LayoutFloor(innerW, innerD);
            LayoutGround(innerW, innerD);
            LayoutWell();
            LayoutBorder();
            for (int r = 0; r < _rows; r++)
            for (int c = 0; c < _cols; c++)
            {
                int i = r * _cols + c;
                _cellRoots[i].localPosition = CellLocal(r, c);
                var st = _cells[i];
                for (int k = 0; k < st.Count; k++)
                {
                    st[k].ApplySize(s);
                    st[k].transform.localPosition = new Vector3(0f, k * s.LayerStep, 0f);
                    st[k].Place(r, c, k, st[k].Color);
                    st[k].SetTop(k == st.Count - 1, s.StoneLayer);
                    st[k].SetCrown(k == st.Count - 1);
                    st[k].SetShade(CellShade(k, st.Count), s);
                }
                UpdateContact(i);
            }
            _layoutHash = s.LayoutHash();
        }

        /// <summary>Katman yüksekliğine göre derinlik tonu: taban DepthShadeBottom, DepthShadeLayers-1. katmanda 1.</summary>
        /// <summary>
        /// 2026-12-04 blok indirme (kullanıcı: "tek kat olana gölge mi versek acaba katmanın algılanması için"; "uygun olan yöntemi
        /// yap"): dik kamerada üstü boş kat 1 taşı koyulaşır (aşağıda, gölgede durur gibi); kat 2 taşları tam parlak.
        /// </summary>
        public const float SingleLayerShade = 0.62f;

        /// <remarks>Blok indirme tek katlıyken (kullanıcı: "tek kat olunca taşın karanlık hali olmuş") koyulaşma yok.</remarks>
        private float CellShade(int layer, int count) => TopDown && KatKat.Core.DropBlocks.Layers > 1 && layer == 0 && count == 1 ? Shade(0) * SingleLayerShade : Shade(layer);

        public float Shade(int layer)
        {
            var s = S;
            return Mathf.Lerp(s.DepthShadeBottom, 1f, Mathf.Clamp01(layer / (float)Mathf.Max(1, s.DepthShadeLayers - 1)));
        }

        /// <summary>Izgara kökü uzayında hücre merkezi (X sütun, Z satır; satır 0 arkada).</summary>
        public Vector3 CellLocal(int row, int col)
        {
            var s = S;
            return new Vector3((col - (_cols - 1) * 0.5f) * s.CellSizeX, 0f, ((_rows - 1) * 0.5f - row) * s.CellSizeZ + ScrollZ);
        }

        /// <summary>Hücrenin en üst taşının üst yüz merkezi (dünya); taş yoksa taban.</summary>
        public Vector3 TopWorld(int row, int col)
        {
            int i = row * _cols + col;
            int n = _cells[i].Count;
            var s = S;
            float y = n == 0 ? 0f : (n - 1) * s.LayerStep + s.StoneHeight;
            return GridRoot.TransformPoint(CellLocal(row, col) + new Vector3(0f, y, 0f));
        }

        public int Height(int row, int col) => _cells[row * _cols + col].Count;
        public IReadOnlyList<StoneView3D> StonesAt(int row, int col) => _cells[row * _cols + col];

        /// <summary>Ekran noktasındaki hücre: 3D ışın, yalnız üst taş çarpıştırıcıları. Arayüz üstündeki dokunma tahtaya geçmez.</summary>
        public bool TryPick(Vector2 screen, out int row, out int col, bool ignoreUi = false)
        {
            row = col = -1;
            if (!ignoreUi && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return false;
            Physics.SyncTransforms();
            var ray = BoardCamera.ScreenPointToRay(screen);
            if (!Physics.Raycast(ray, out var hit, 200f, 1 << S.StoneLayer)) return false;
            var st = hit.collider.GetComponentInParent<StoneView3D>();
            if (st == null || !st.IsTopLayer) return false;
            row = st.Row; col = st.Column;
            return true;
        }

        /// <summary>
        /// Üst katmanı kaldırır: taş patlama animasyonuna girer (yerinde büyüyüp küçülür), alttaki taş zaten gerçek konumunda;
        /// yeniden konumlanmaz, yalnız çarpıştırıcısı açılır ve kısa bir sekme yapar.
        /// </summary>
        public bool RemoveTop(int row, int col)
        {
            int i = row * _cols + col;
            var st = _cells[i];
            if (st.Count == 0) return false;
            var top = st[st.Count - 1];
            st.RemoveAt(st.Count - 1);
            top.SetTop(false, S.StoneLayer);
            _anims.Add(new Anim { Stone = top, T = 0f, Pop = true });
            UpdateContact(i);
            if (st.Count > 0)
            {
                var below = st[st.Count - 1];
                below.SetTop(true, S.StoneLayer);
                below.SetCrown(true);
                if (st.Count == 1) below.SetShade(CellShade(0, 1), S);
                _anims.Add(new Anim { Stone = below, T = 0f, Pop = false });
            }
            return true;
        }

        /// <summary>
        /// 2026-12-04 uçan 3D taş katmanı: tahta kamerası dokuya çizer, uçan taşlar ise ekrana doğrudan çizen uçuş kamerasında
        /// (Board3DBridge) bu katmanda; tahta alanının dışına, hedef simgesine kadar görünür.
        /// </summary>
        public const int FlyLayer = 29;
        /// <summary>2026-12-04 tepsi, yuvalar, zemin, gölgeler: taşlardan ayrı katman (zemin yansıması yalnız taşları çizer).</summary>
        public const int FloorLayer = 28;
        public Transform FlyRoot { get; private set; }

        /// <summary>
        /// Üst taşı hücreden ayırıp uçuşa verir (patlama animasyonu yok; taşı çağıran yürütür). Alttaki taş taç olur ve kısa seker.
        /// Taş dünya konumunu korur, uçuş katmanına geçer, gölge almaz/vermez.
        /// </summary>
        public StoneView3D DetachForFlight(int row, int col)
        {
            int i = row * _cols + col;
            if (i < 0 || i >= _cells.Length) return null;
            var st = _cells[i];
            if (st.Count == 0) return null;
            var top = st[st.Count - 1];
            st.RemoveAt(st.Count - 1);
            top.SetTop(false, S.StoneLayer);
            UpdateContact(i);
            if (st.Count > 0)
            {
                var below = st[st.Count - 1];
                below.SetTop(true, S.StoneLayer);
                below.SetCrown(true);
                if (st.Count == 1) below.SetShade(CellShade(0, 1), S);
                _anims.Add(new Anim { Stone = below, T = 0f, Pop = false });
            }
            NaturalDetach(top);
            top.transform.SetParent(FlyRoot, true);
            SetLayer(top.gameObject, FlyLayer);
            var mr = top.Visual.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return top;
        }

        /// <summary>Uçuşu biten taşı havuza döndürür (katman, gölge ve ölçek geri).</summary>
        public void ReleaseFlight(StoneView3D st)
        {
            if (st == null) return;
            var mr = st.Visual.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
            SetLayer(st.gameObject, S.StoneLayer);
            st.gameObject.SetActive(true);
            Despawn(st);
        }

        /// <summary>Hücreyi verilen katmanlarla yeniden kurar (animasyonsuz; oyunda katman eklenince ya da renk değişince).</summary>
        public void SetCell(int row, int col, IReadOnlyList<LayerColor> layers)
        {
            int i = row * _cols + col;
            var st = _cells[i];
            foreach (var x in st) Despawn(x);
            st.Clear();
            for (int k = 0; k < layers.Count; k++) st.Add(Spawn(layers[k], _cellRoots[i]));
            var s = S;
            for (int k = 0; k < st.Count; k++)
            {
                st[k].ApplySize(s);
                st[k].transform.localPosition = new Vector3(0f, k * s.LayerStep, 0f);
                st[k].Place(row, col, k, st[k].Color);
                st[k].SetTop(k == st.Count - 1, s.StoneLayer);
                st[k].SetCrown(k == st.Count - 1);
                st[k].SetShade(CellShade(k, st.Count), s);
            }
            UpdateContact(i);
        }

        /// <summary>Kamera görüş alanı noktasındaki (0–1) hücre: 3D ışın, yalnız üst taş çarpıştırıcıları.</summary>
        public bool TryPickViewport(Vector2 viewport, out int row, out int col)
        {
            row = col = -1;
            Physics.SyncTransforms();
            var ray = BoardCamera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            // 2026-12-08 (kullanıcı: "Prizma taşa sürüklenmiyor ama taş prizmaya sürükleniyor"): özel taşın durduğu boş hücrede taş
            // çarpıştırıcısı yok; ışın taşa çarpmazsa hücre, taş yüksekliğindeki ızgara düzleminden bulunur.
            // Önce özel taş: düzlemde bulunan hücrede taşsız özel taş varsa o seçilir (ışın arkadaki taşın yanına çarpmasın).
            if (PickPlane(ray, out int pr, out int pc) && _cells[pr * _cols + pc].Count == 0 && HasSpecialView(pr * _cols + pc)) { row = pr; col = pc; return true; }
            if (!Physics.Raycast(ray, out var hit, 200f, 1 << S.StoneLayer)) return PickPlane(ray, out row, out col);
            var st = hit.collider.GetComponentInParent<StoneView3D>();
            if (st == null || !st.IsTopLayer) return false;
            row = st.Row; col = st.Column;
            return true;
        }

        private bool PickPlane(Ray ray, out int row, out int col)
        {
            row = col = -1;
            var s = S;
            var o = GridRoot.InverseTransformPoint(ray.origin);
            var d = GridRoot.InverseTransformDirection(ray.direction);
            if (Mathf.Abs(d.y) < 1e-5f) return false;
            float t = (s.StoneHeight * 0.5f - o.y) / d.y;
            if (t < 0f) return false;
            var q = o + d * t;
            col = Mathf.RoundToInt(q.x / s.CellSizeX + (_cols - 1) * 0.5f);
            row = Mathf.RoundToInt((_rows - 1) * 0.5f - (q.z - ScrollZ) / s.CellSizeZ);
            if (col < 0 || row < 0 || col >= _cols || row >= _rows) { row = col = -1; return false; }
            return true;
        }

        /// <summary>Izgara kökü uzayındaki hücre noktası (katman yüksekliği dahil) → kamera görüş alanı (0–1).</summary>
        public Vector2 Viewport(int row, int col, float height)
        {
            var w = GridRoot.TransformPoint(CellLocal(row, col) + new Vector3(0f, height, 0f));
            var v = BoardCamera.WorldToViewportPoint(w);
            return new Vector2(v.x, v.y);
        }

        // ---- Kuyu (blok indirme testi) -----------------------------------------------------------------------------
        // 2026-12-04 yeni tasarım (kullanıcı ham görseli): koyu mor opak zemin, ince mor hücre çizgileri, yuvarlak köşeli parlak turuncu-
        // pembe çerçeve (ham görselden ölçülen renk kesiti). Kırmızı taşma çizgisi yok. Yalnız TopDown.
        private MeshRenderer _well;
        private Texture2D _wellTex;
        // 2026-12-05 (kullanıcı: "tahtanın kenarları daha üstte olmalı taşlar içerisinde gibi olmalı"): çerçeve bandı ayrı katmanda taşların
        // üstüne çizilir (ZTest Always; su ve buzdan önce, musluk akıntısı çerçevenin önünde kalır).
        private MeshRenderer _wellRim;
        private Texture2D _wellRimTex;
        /// <summary>Kuyu payı (ızgara dışı; çerçeve bu payın içine çizilir).</summary>
        // 2026-12-07 (kullanıcı: "tahta çerçevesinden içe az boşluk verelim taşlar bordera kadar dayanmasın"): pay 0,15 → 0,24;
        // çerçeve bandı eski kalınlıkta (WellBand), aradaki ince şerit zemin rengi.
        // 2026-12-07 (kullanıcı: "dış çerçevede radius olmasın ve içe doğru boşluk vermesin"): pay = bant, köşeler keskin.
        // 2026-12-07 referans görünümü: pay, altın çerçevenin görünen kalınlığı kadar (RefPad); bant = pay − iç boşluk.
        private float WellPad => NaturalGems ? RefPad : 0.15f;
        private float WellBand => NaturalGems ? RefPad - RefGap : 0.15f;

        // Alt kenar (kullanıcı: "alttaki borderı kaldır. referanstaki taş zemini koy"): çizilmez; yalnız sığdırmada yer ayrılır, taş
        // zemini HUD kuyunun alt kenarına koyar.
        private float _bottomBorder;

        /// <summary>Alt kenar kalınlığı (ızgara yerel birimi; yalnız TopDown). Sığdırma kapsamına alttan eklenir, çizilmez.</summary>
        public float BottomBorder
        {
            get => _bottomBorder;
            set => _bottomBorder = Mathf.Max(0f, value);
        }

        private void LayoutBorder() { }

        /// <summary>Kuyunun üst ya da alt kenarının ortası → kamera görüş alanı (0–1).</summary>
        public Vector2 WellEdgeViewport(bool top) => WellEdgeViewport(top, 0f);

        /// <summary>Kuyunun üst/alt kenarında yatay konum (<paramref name="side"/> −1 sol köşe, 0 orta, 1 sağ köşe) → görüş alanı.</summary>
        public Vector2 WellEdgeViewport(bool top, float side)
        {
            var s = S;
            float gridHalf = 0.5f * (VisRows * s.CellSizeZ - s.CellGap);
            float halfW = 0.5f * (_cols * s.CellSizeX - s.CellGap) + WellPad;
            var w = GridRoot.TransformPoint(new Vector3(side * halfW, 0f, WindowZ(FixTop) + (top ? 1f : -1f) * (gridHalf + WellPad)));
            var v = BoardCamera.WorldToViewportPoint(w);
            return new Vector2(v.x, v.y);
        }

        // Çerçeve kesiti (dıştan içe; ham görsel x 129–146): mor ışıma, pembe, şeftali, parlak öz, pembe, koyu mor, zemin.
        private static readonly float[] FrameT = { 0f, 0.22f, 0.42f, 0.52f, 0.62f, 0.78f, 0.9f, 1f };
        private static readonly Color[] FrameC =
        {
            new Color32(150, 70, 140, 255), new Color32(189, 91, 130, 255), new Color32(243, 180, 144, 255), new Color32(255, 229, 170, 255),
            new Color32(244, 150, 119, 255), new Color32(201, 90, 113, 255), new Color32(106, 54, 95, 255),
            // 2026-12-07 (kullanıcı: "tahta içini açık temalı renklerle yap, platformları da ona uygun"): kuyu zemini açık lila (eski 28,15,56).
            new Color32(214, 205, 234, 255),
        };

        /// <summary>Kuyu zemini rengi (yılan kafesi aynı renkte).</summary>
        public static Color WellFloor => FrameC[FrameC.Length - 1];
        /// <summary>Çerçeve bandı rengi (0 dış kenar … 1 iç kenar).</summary>
        public static Color WellBandColor(float t) => FrameColor(t);

        private float _wellNotch, _wellNotchBuilt = -1f;
        /// <summary>
        /// 2026-12-06 yılan bölümü: kuyunun alt kenarının ortasında bu yarı genişlikte (hücre) çerçeve çizilmez; altındaki kafes tahtaya
        /// kenarsız bağlanır (kullanıcı: "kafes ile tahta arasında sınır border olmayacak sanki tahtanın parçası gibi olacak").
        /// </summary>
        public float WellNotchCells
        {
            get => _wellNotch;
            set { if (Mathf.Approximately(_wellNotch, value)) return; _wellNotch = Mathf.Max(0f, value); if (_rows > 0) LayoutWell(); }
        }

        // 2026-12-07 (kullanıcı: "tahtanın çerçevesini arkaplan rengine göre yapalım. Tahta arkaplanın içine gömülü gibi görünsün"):
        // gezegen rengi verilince bant dış kenarda arka planın rengiyle başlar (kenar arka plana karışır), ince aydınlık bir dudaktan
        // sonra içe doğru koyulaşan bir duvar gibi zemine iner: tahta arka plana oyulmuş bir çukur gibi görünür.
        private static Color? _rimTint;
        private static readonly float[] TintT = { 0f, 0.22f, 0.4f, 0.62f, 0.82f, 1f };
        private static readonly float[] TintV = { 1f, 1.12f, 0.78f, 0.5f, 0.3f, -1f };

        private Color? _builtTint;

        /// <summary>
        /// Kuyu çerçevesinin rengi (gezegenin arka plan rengi); null eski turuncu-pembe çerçeve. Tahta henüz kurulmadıysa da saklanır,
        /// kuyu ilk çizildiğinde bu renkle çizilir.
        /// </summary>
        public static Color? WellTint
        {
            get => _rimTint;
            set
            {
                _rimTint = value;
                var r = Board3DBridge.Instance != null ? Board3DBridge.Instance.Renderer : null;
                if (r != null && r._rows > 0 && r._well != null) r.LayoutWell();
            }
        }

        /// <summary>Kuyu duvarının iç gölgesi: duvardan d uzaklıkta (piksel), w genişliğinde, en çok a koyuluğunda yumuşak sönüm.</summary>
        private static float Wall(float d, float w, float a)
        {
            if (d < 0f || d >= w) return d < 0f ? a : 0f;
            float k = 1f - d / w;
            return a * k * k;
        }

        private static Color FrameColor(float t)
        {
            if (_rimTint.HasValue)
            {
                Color Tone(int i) => TintV[i] < 0f ? FrameC[FrameC.Length - 1] : new Color(Mathf.Clamp01(_rimTint.Value.r * TintV[i]), Mathf.Clamp01(_rimTint.Value.g * TintV[i]), Mathf.Clamp01(_rimTint.Value.b * TintV[i]), 1f);
                for (int i = 1; i < TintT.Length; i++)
                    if (t <= TintT[i]) return Color.Lerp(Tone(i - 1), Tone(i), (t - TintT[i - 1]) / (TintT[i] - TintT[i - 1]));
                return FrameC[FrameC.Length - 1];
            }
            for (int i = 1; i < FrameT.Length; i++)
                if (t <= FrameT[i]) return Color.Lerp(FrameC[i - 1], FrameC[i], (t - FrameT[i - 1]) / (FrameT[i] - FrameT[i - 1]));
            return FrameC[FrameC.Length - 1];
        }

        private void LayoutWell()
        {
            if (!TopDown || _rows <= 0)
            {
                if (_refFrame != null) _refFrame.gameObject.SetActive(false);
                if (_well != null) _well.gameObject.SetActive(false);
                if (_wellRim != null) _wellRim.gameObject.SetActive(false);
                return;
            }
            var s = S;
            const int px = 48;
            if (_well == null)
            {
                var sh = Resources.Load<Shader>("Shaders/KatKatBoard3D");
                if (sh == null) return;
                var go = new GameObject("Well");
                go.layer = FloorLayer;
                go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
                _well = go.AddComponent<MeshRenderer>();
                _well.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _well.receiveShadows = false;
                var mat = new Material(sh) { name = "Well", hideFlags = HideFlags.DontSave };
                mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
                mat.renderQueue = 2480;
                _well.sharedMaterial = mat;
            }
            if (_wellRim == null)
            {
                var go = new GameObject("WellRim");
                go.layer = FloorLayer;
                go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
                _wellRim = go.AddComponent<MeshRenderer>();
                _wellRim.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _wellRim.receiveShadows = false;
                var mat = new Material(_well.sharedMaterial.shader) { name = "WellRim", hideFlags = HideFlags.DontSave };
                mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
                mat.renderQueue = 3245; // maskeden (3240) sonra
                _wellRim.sharedMaterial = mat;
            }
            _well.transform.SetParent(GridRoot, false);
            _well.gameObject.SetActive(true);
            // Yan çerçeve yoksa zemin ekranın iki kenarını aşar (arka plan şeridi görünmez).
            float w = _cols * s.CellSizeX - s.CellGap + 2f * WellPad + (NoSideFrame ? 6f * s.CellSizeX : 0f), d = _rows * s.CellSizeZ - s.CellGap + 2f * WellPad;
            _well.transform.localPosition = new Vector3(0f, -0.0015f, 0f);
            _well.transform.localRotation = Quaternion.identity;
            _well.transform.localScale = new Vector3(w, 1f, d);
            _wellW = w; _wellD = d;
            if (Windowed || _wellMesh != null) ClipWell(WindowZ(FixTop));
            _wellRim.transform.SetParent(GridRoot, false);
            _wellRim.gameObject.SetActive(true);
            _wellRim.transform.localPosition = new Vector3(0f, -0.001f, 0f);
            _wellRim.transform.localRotation = Quaternion.identity;
            _wellRim.transform.localScale = new Vector3(w, 1f, d);
            if (NaturalGems)
            {
                // 2026-12-07 referans görünümü: mor hücreli zemin ve altın çerçeve (BoardRenderer3D.Natural).
                _wellRim.gameObject.SetActive(false);
                RefFloor(w, d);
                LayoutRefFrame();
                return;
            }
            if (_refFrame != null) _refFrame.gameObject.SetActive(false);
            int tw = Mathf.RoundToInt(w / s.CellSizeX * px), th = Mathf.RoundToInt(d / s.CellSizeZ * px);
            if (_wellTex == null || _wellTex.width != tw || _wellTex.height != th || _wellNotchBuilt != _wellNotch || _builtTint != _rimTint)
            {
                if (_wellTex != null) { if (Application.isPlaying) Destroy(_wellTex); else DestroyImmediate(_wellTex); }
                _wellTex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { name = "Well", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
                if (_wellRimTex != null) { if (Application.isPlaying) Destroy(_wellRimTex); else DestroyImmediate(_wellRimTex); }
                _wellRimTex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { name = "WellRim", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
                _wellNotchBuilt = _wellNotch;
                _builtTint = _rimTint;
                var p = new Color32[tw * th];
                var rp = new Color32[tw * th];
                float padPx = WellPad / s.CellSizeX * px, band = WellBand / s.CellSizeX * px * (NaturalGems ? 1f : 1.15f), radius = 0f; // doğal taşta bant ızgaraya taşmaz (platform kenarla bitişik)
                var bg = FrameC[FrameC.Length - 1];
                var line = new Color32(205, 196, 228, 255); // 2026-12-07 kullanıcı: "tahta çizgileri çok sönük olsun" (zemin 214,205,234)
                for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    // Yuvarlak köşeli dikdörtgene içten uzaklık (piksel).
                    float fx = x + 0.5f, fy = y + 0.5f;
                    float ex = Mathf.Min(fx, tw - fx), ey = Mathf.Min(fy, th - fy);
                    float inner = ex < radius && ey < radius
                        ? radius - Mathf.Sqrt((radius - ex) * (radius - ex) + (radius - ey) * (radius - ey))
                        : Mathf.Min(ex, ey); // 0 = dış kenar
                    // Yılan kafesi: alt kenarın ortası açık (çerçeve yok, zemin kafese akar).
                    if (_wellNotch > 0f && Mathf.Abs(fx - tw * 0.5f) < _wellNotch * px && fy < th * 0.5f) inner = Mathf.Min(ex, th - fy);
                    Color c; float a = 1f;
                    if (inner <= 0f) { p[y * tw + x] = default; continue; }
                    if (inner < band) { c = FrameColor(inner / band); a = Mathf.Clamp01(inner / 1.2f); }
                    else
                    {
                        c = bg;
                        float gx = (x - padPx) / px, gy = (y - padPx) / px;
                        // 2026-12-05 (kullanıcı: "hücre çizgilerini daha ince ve sönük yap"): ~1 px, yumuşak kenarlı, zemine yarı karışık.
                        // 2026-12-07 doğal taşlar (kullanıcı: "Tahtanın içine de hücre çizgileri koy"): çizgiler boş hücrelerde görünür.
                        if (gx > 0.02f && gy > 0.02f && gx < _cols - 0.02f && gy < _rows - 0.02f)
                        {
                            // 2026-12-06 (kullanıcı: "Tahta hücrelerinin çizgilerini biraz daha belirgin yap"): ~1,5 px, daha koyu karışım.
                            float lw = Mathf.Max(Mathf.Clamp01(0.8f - Mathf.Abs(gx - Mathf.Round(gx)) * px),
                                                 Mathf.Clamp01(0.8f - Mathf.Abs(gy - Mathf.Round(gy)) * px));
                            if (lw > 0f) c = Color.Lerp(bg, line, lw * 0.75f);
                        }
                    }
                    p[y * tw + x] = new Color32((byte)(c.r * a * 255f), (byte)(c.g * a * 255f), (byte)(c.b * a * 255f), (byte)(a * 255f));
                    if (inner >= band)
                    {
                        // 2026-12-07 (kullanıcı: "taşlar kasalar tahtanın içindeymiş gibi yani tahtaya iç derinlik verebilir miyiz"): kuyu
                        // duvarlarının iç gölgesi; ışık yukarıdan geldiği için üst duvar en geniş ve koyu gölgeyi, yanlar daha incesini,
                        // alt duvar en azını düşürür. Taşların ve kasaların üstüne çizilir: hepsi kutunun içinde görünür.
                        float dT = (th - fy) - band, dB = fy - band, dL = fx - band, dR = (tw - fx) - band;
                        float sa = Mathf.Max(Mathf.Max(Wall(dT, px * 0.55f, 0.62f), Wall(dB, px * 0.12f, 0.3f)),
                                             Mathf.Max(Wall(dL, px * 0.26f, 0.45f), Wall(dR, px * 0.26f, 0.45f)));
                        if (_wellNotch > 0f && Mathf.Abs(fx - tw * 0.5f) < _wellNotch * px && fy < th * 0.5f) sa = Mathf.Max(Wall(dL, px * 0.26f, 0.45f), Wall(dR, px * 0.26f, 0.45f));
                        // 2026-12-07 doğal taşlar (kullanıcı: "tahta çerçevesinin bitişiğinde platformlu taş yoksa iç gölde derinlik olsun
                        // fakat taş platform varsa direk kenar ile aynı seviye olsun"): gölge kuyu zeminine basılır; platform üstünü örter,
                        // yalnız boş hücrelerde görünür.
                        if (sa > 0.003f && NaturalGems)
                        {
                            float k = 1f - Mathf.Clamp01(sa);
                            p[y * tw + x] = new Color32((byte)(c.r * k * 255f), (byte)(c.g * k * 255f), (byte)(c.b * k * 255f), 255);
                        }
                        else if (sa > 0.003f) rp[y * tw + x] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01(sa) * 255f));
                    }
                    if (inner < band)
                    {
                        // Bandın iç kenarı zemine yumuşak geçer (üstte keskin çizgi olmaz).
                        float ra = a * Mathf.Clamp01((band - inner) / 1.5f);
                        rp[y * tw + x] = new Color32((byte)(c.r * ra * 255f), (byte)(c.g * ra * 255f), (byte)(c.b * ra * 255f), (byte)(ra * 255f));
                    }
                }
                _wellTex.SetPixels32(p);
                _wellTex.Apply(false, false);
                _well.sharedMaterial.mainTexture = _wellTex;
                _wellRimTex.SetPixels32(rp);
                _wellRimTex.Apply(false, false);
                _wellRim.sharedMaterial.mainTexture = _wellRimTex;
            }
        }

        // ---- İnen blok (blok indirme testi) ------------------------------------------------------------------------

        /// <summary>Tahtada olmayan, inen taş: satır ve kat kesirli (akıcı iniş; Layer 0 kat 1, 1 kat 2), Scale görünür boy (1 tam).</summary>
        public struct FallingStone
        {
            public float Row, Layer, Scale;
            public int Column;
            public LayerColor Color;
            /// <summary>Sürpriz taş (soru işaretli kapak).</summary>
            public bool Mystery;
            /// <summary>2026-12-08: blokta buzlu / kasalı taş (düşerken de buz kapağı / kasa görünür).</summary>
            public bool Ice, Crate;
        }

        private readonly List<StoneView3D> _falling = new List<StoneView3D>();

        /// <summary>İnen taşları gösterir (havuzdan); seçilemez (üst katman değil), tahta taşlarıyla aynı boy ve ışık.</summary>
        public void SetFalling(IReadOnlyList<FallingStone> stones)
        {
            if (GridRoot == null) return;
            var s = S;
            while (_falling.Count > stones.Count) { var last = _falling[_falling.Count - 1]; _falling.RemoveAt(_falling.Count - 1); if (last != null) Despawn(last); }
            for (int i = 0; i < stones.Count; i++)
            {
                var f = stones[i];
                if (i < _falling.Count && (_falling[i] == null || _falling[i].Color != f.Color)) { if (_falling[i] != null) Despawn(_falling[i]); _falling[i] = Spawn(f.Color, GridRoot); }
                else if (i >= _falling.Count) _falling.Add(Spawn(f.Color, GridRoot));
                var st = _falling[i];
                st.ApplySize(s);
                st.Place(-1, -1, Mathf.RoundToInt(f.Layer), f.Color);
                st.SetTop(false, s.StoneLayer);
                st.SetCrown(true);
                st.SetShade(CellShade(Mathf.RoundToInt(f.Layer), 1), s);
                st.transform.localPosition = new Vector3((f.Column - (_cols - 1) * 0.5f) * s.CellSizeX, f.Layer * s.LayerStep, ((_rows - 1) * 0.5f - f.Row) * s.CellSizeZ + ScrollZ);
                st.transform.localScale = Vector3.one * (f.Scale > 0f ? f.Scale : 1f);
                if (st.Mystery != f.Mystery) SetMysteryStone(st, f.Mystery);
                SetFallCover(st, f.Ice, f.Crate);
                _fallRow[st] = f.Row;
                bool vis = RowVisible(f.Row);
                if (st.gameObject.activeSelf != vis) st.gameObject.SetActive(vis);
            }
            NaturalFalling(stones);
        }

        /// <summary>Animasyonları anında bitirir (yakalama ve test).</summary>
        public void CompleteAnimations()
        {
            IceFinish();
            SwapFinish();
            foreach (var a in _anims)
            {
                if (a.Pop) Despawn(a.Stone);
                else a.Stone.Visual.localScale = new Vector3(S.StoneWidth, S.StoneHeight, S.StoneDepth);
            }
            _anims.Clear();
        }

        private void Update()
        {
            var s = S;
            IceTick(Time.deltaTime);
            SwapTick(Time.deltaTime);
            RevealTick(Time.deltaTime);
            CrateTick(Time.deltaTime);
            SpecialTick(Time.deltaTime);
            if (_rows > 0 && s.LayoutHash() != _layoutHash) { Relayout(); FitCamera(); }
            else if (_rows > 0 && s.ViewHash() != _viewHash) FitCamera();
            if (_anims.Count == 0) return;
            float dt = Time.deltaTime;
            for (int k = _anims.Count - 1; k >= 0; k--)
            {
                var a = _anims[k];
                a.T += dt;
                var baseScale = new Vector3(s.StoneWidth, s.StoneHeight, s.StoneDepth);
                if (a.Pop)
                {
                    const float D = 0.24f;
                    float u = Mathf.Clamp01(a.T / D);
                    float k1 = u < 0.35f ? Mathf.Lerp(1f, 1.18f, u / 0.35f) : Mathf.Lerp(1.18f, 0f, (u - 0.35f) / 0.65f);
                    a.Stone.Visual.localScale = baseScale * k1;
                    if (u >= 1f) { Despawn(a.Stone); _anims.RemoveAt(k); continue; }
                }
                else
                {
                    const float D = 0.2f;
                    float u = Mathf.Clamp01(a.T / D);
                    float b = 1f + 0.07f * Mathf.Sin(u * Mathf.PI);
                    a.Stone.Visual.localScale = new Vector3(baseScale.x * b, baseScale.y, baseScale.z * b);
                    if (u >= 1f) { a.Stone.Visual.localScale = baseScale; _anims.RemoveAt(k); continue; }
                }
                _anims[k] = a;
            }
        }

        // ---- Kamera ------------------------------------------------------------------------------------------------

        /// <summary>
        /// Kamera tahtanın tam önünde, yükselme açısı Settings.CameraElevation; konum hedefe göre hesaplanır. Dik izdüşüm boyutu tepsi
        /// ve taşların dünya sınır köşelerinin kamera uzayındaki kapsamından; tahta ekranın BoardViewport alanının ortasına kaydırılır.
        /// Taş patladıkça yeniden yakınlaşmaz (yalnız kurulumda ve ayar değişince).
        /// </summary>
        private float FitPadTopDown => 2f * WellPad;
        /// <summary>2026-12-07 (kullanıcı: "yanlarda border olmasın ve full ekran olsun tahta"): referans görünümünde yan çerçeve yok;
        /// yatay sığdırmada yalnız ızgara ile ekran kenarı arası ince pay.</summary>
        private bool NoSideFrame => TopDown && NaturalGems && !KatKat.View.DropTheme.ProtoOn; // 2026-12-13 prototip: dört yanı çerçeveli tahta (ChatGPT konsepti)
        private float FitPadX => NoSideFrame ? 2f * RefGap : FitPadTopDown;

        /// <summary>Dik kamerada kuyunun kenarsız derinliği (ızgara + pay; alt kalın kenar hariç).</summary>
        public float FitDepth { get { var s = S; return VisRows * s.CellSizeZ - s.CellGap + FitPadTopDown * s.CellSizeZ; } }

        /// <summary>Sığdırma kapsamının en/boy oranı (dik kamerada kuyu; Bridge alta yaslamak için kullanır).</summary>
        public float FitAspect
        {
            get
            {
                var s = S;
                float p = TopDown ? FitPadTopDown : 1f, pxw = TopDown ? FitPadX : 1f;
                return (_cols * s.CellSizeX - s.CellGap + pxw * s.CellSizeX) / Mathf.Max(0.01f, VisRows * s.CellSizeZ - s.CellGap + p * s.CellSizeZ + (TopDown ? _bottomBorder : 0f));
            }
        }

        public void FitCamera()
        {
            var s = S;
            var cam = BoardCamera;
            float elevation = TopDown ? 90f : OpenFloor ? 54f : s.CameraElevation;
            float el = elevation * Mathf.Deg2Rad;
            // 2026-12-04 (kullanıcı: "gölgeler hatalı"): kamera tahtaya yakın (dik izdüşümde görüntü değişmez); gölge mesafesi kısalır,
            // gölge haritası tahtaya yoğunlaşır (bulanık, kopuk lekeler yerine taşın dibinden başlayan tok gölge).
            const float distance = 12f;
            var bounds = WorldBounds();
            var target = bounds.center;
            var vpP = ViewportOverride ?? s.BoardViewport;
            if (s.Perspective)
            {
                FitPerspective(cam, bounds, el, vpP, s);
                ApplyLights();
                _viewHash = s.ViewHash();
                return;
            }
            cam.ResetProjectionMatrix();
            cam.transform.position = target + new Vector3(0f, Mathf.Sin(el) * distance, -Mathf.Cos(el) * distance);
            cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position, el > 1.5706f ? Vector3.forward : Vector3.up);
            cam.orthographic = true;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            // 2026-12-04 revizyon (§3): dik izdüşüm; tahta merkezinin önünden, sağa/sola dönmeden.
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var p = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var v = cam.transform.InverseTransformPoint(p);
                minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x); minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y);
            }
            var vp = ViewportOverride ?? s.BoardViewport;
            float aspect = cam.aspect;
            float reqH = (maxY - minY) / Mathf.Max(0.05f, vp.height);
            float reqW = (maxX - minX) / (aspect * Mathf.Max(0.05f, vp.width));
            float size = Mathf.Max(reqH, reqW) * 0.5f + s.CameraPadding;
            cam.orthographicSize = size;
            // Tahta merkezi (kamera uzayı) görünür alanın ortasına: ekran merkezinden kaydırma.
            float cx = (minX + maxX) * 0.5f, cy = (minY + maxY) * 0.5f;
            float wantX = (vp.center.x - 0.5f) * 2f * size * aspect, wantY = (vp.center.y - 0.5f) * 2f * size;
            // Alta yaslı: kapsamın alt kenarı görünür alanın alt kenarına (genişlik sınırlıysa üstte boşluk kalır).
            if (s.AnchorBottom) wantY = cy - minY + (vp.yMin * 2f - 1f) * size;
            cam.transform.position += cam.transform.right * (cx - wantX) + cam.transform.up * (cy - wantY);
            // Gölge mesafesi: kameradan tahtanın arkasına kadar (en küçük; gölge haritası tahtaya yoğunlaşır).
            QualitySettings.shadowDistance = distance + bounds.size.magnitude * 0.6f;
            ApplyLights();
            _viewHash = s.ViewHash();
            ViewFitted();
        }

        /// <summary>
        /// Perspektifli sığdırma: kamera hedefe yükselme açısıyla bakar; uzaklık, sınır köşelerinin ekran (NDC) kapsamı görünür alana
        /// sığana dek ikili aramayla bulunur. Tahta merkezi, izdüşüm matrisi kaydırılarak (kamera döndürülmeden) alanın ortasına alınır.
        /// </summary>
        private void FitPerspective(Camera cam, Bounds bounds, float el, Rect vp, BoardVisualSettings s)
        {
            cam.ResetProjectionMatrix();
            cam.orthographic = false;
            cam.fieldOfView = s.FieldOfView;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 200f;
            var target = bounds.center;
            var dir = new Vector3(0f, Mathf.Sin(el), -Mathf.Cos(el));
            float tanV = Mathf.Tan(s.FieldOfView * 0.5f * Mathf.Deg2Rad), aspect = cam.aspect;
            var corners = new Vector3[8];
            for (int i = 0; i < 8; i++) corners[i] = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            float minX = 0, maxX = 0, minY = 0, maxY = 0;
            void Measure(float d)
            {
                cam.transform.position = target + dir * d;
                cam.transform.rotation = Quaternion.LookRotation(-dir, dir.y > 0.999f ? Vector3.forward : Vector3.up);
                minX = minY = float.MaxValue; maxX = maxY = float.MinValue;
                foreach (var c in corners)
                {
                    var v = cam.transform.InverseTransformPoint(c);
                    float z = Mathf.Max(0.01f, v.z);
                    float x = v.x / (z * tanV * aspect), y = v.y / (z * tanV);
                    minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                }
            }
            // Görünür alan (NDC kapsamı 2 × oran), çok ince kenar payıyla.
            float padW = 2f * vp.width * 0.996f, padH = 2f * vp.height * 0.996f;
            float lo = 1f, hi = 400f;
            for (int it = 0; it < 40; it++)
            {
                float mid = (lo + hi) * 0.5f;
                Measure(mid);
                if (maxX - minX <= padW && maxY - minY <= padH) hi = mid; else lo = mid;
            }
            Measure(hi);
            // İzdüşüm kaydırma: kapsam merkezi → görünür alan merkezi.
            float cx = (minX + maxX) * 0.5f, cy = (minY + maxY) * 0.5f;
            float wantX = vp.center.x * 2f - 1f, wantY = vp.center.y * 2f - 1f;
            var p = cam.projectionMatrix;
            p.m02 += cx - wantX;
            // Alta yaslı: kapsamın alt kenarı (tepsinin ön alt köşeleri) görünür alanın alt kenarına.
            if (s.AnchorBottom) p.m12 += minY - (vp.yMin * 2f - 1f);
            else p.m12 += cy - wantY;
            cam.projectionMatrix = p;
            QualitySettings.shadowDistance = hi + bounds.size.magnitude * 0.75f;
        }

        /// <summary>Tepsi + en yüksek yığın yüksekliğine kadar taşların dünya sınırı.</summary>
        public Bounds WorldBounds()
        {
            var s = S;
            Bounds b;
            if (s.ShowTray) b = Tray.GetComponentInChildren<MeshRenderer>().bounds;
            else
            {
                // Tepsi yok: taş alanı (yarım hücre pay; gölge ve uçan taşlar için).
                // Blok indirme (dik kamera): yalnız kuyu çerçevesi kadar pay (ekranı kenarlara kadar doldurur).
                float px = TopDown ? FitPadX * s.CellSizeX : s.CellSizeX, pz = TopDown ? FitPadTopDown * s.CellSizeZ : s.CellSizeZ;
                float bb = TopDown ? _bottomBorder : 0f;
                float w = _cols * s.CellSizeX - s.CellGap + px, d = VisRows * s.CellSizeZ - s.CellGap + pz + bb;
                var c0 = GridRoot.position + GridRoot.TransformVector(new Vector3(0f, 0f, WindowZ(FixTop))); // kayan tahta: sabit pencere
                var sc = transform.lossyScale;
                b = new Bounds(new Vector3(c0.x, c0.y, c0.z - 0.5f * bb * sc.z), new Vector3(w * sc.x, 0.001f, d * sc.z));
            }
            // Tepsi zemin gölgesi sığdırmaya girmez (tepsi ekran kenarına kadar büyür; gölge kenarda kırpılabilir).
            int max = 0;
            foreach (var c in _cells) if (c != null) max = Mathf.Max(max, c.Count);
            if (_layers != null)
                for (int r = 0; r < _rows; r++) for (int c = 0; c < _cols; c++) if (_active[r * _cols + c]) max = Mathf.Max(max, _layers(r, c).Count);
            float top = GridRoot.position.y + (max > 0 ? (max - 1) * s.LayerStep + s.StoneHeight : 0f);
            b.Encapsulate(new Vector3(b.center.x, top, b.center.z));
            return b;
        }

        // ---- Sahne düzeni -------------------------------------------------------------------------------------------

        private void EnsureRig()
        {
            if (GridRoot != null) return;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            var trayPrefab = Resources.Load<TrayView3D>("Board3D/Tray");
            if (trayPrefab == null) throw new MissingReferenceException("Resources/Board3D/Tray yok (tools/unity.ps1 board3d-build).");
            Tray = Instantiate(trayPrefab, transform, false);
            Tray.name = "TrayModel";
            GridRoot = Child("GridRoot");
            ObstaclesRoot = Child("ObstaclesRoot");
            EffectsRoot = Child("EffectsRoot");
            _poolRoot = Child("Pool");
            _poolRoot.gameObject.SetActive(false);
            FlyRoot = Child("FlyRoot");
            var parent = transform.parent;
            var camGo = new GameObject("BoardCamera");
            camGo.transform.SetParent(parent, false);
            BoardCamera = camGo.AddComponent<Camera>();
            BoardCamera.clearFlags = CameraClearFlags.SolidColor;
            BoardCamera.backgroundColor = new Color(0.10f, 0.16f, 0.18f);
            BoardCamera.cullingMask = ~0;
            var lighting = new GameObject("Lighting").transform;
            lighting.SetParent(parent, false);
            _key = MakeLight(lighting, "KeyLight", true);
            _fill = MakeLight(lighting, "FillLight", false);
            ApplyEnvironment();
            SetLayer(Tray.gameObject, FloorLayer);
            // §7: tepsinin kendi gölgesi ikinci bir dörtgenle taklit edilmez (yalnız yumuşak-leke kipinde).
            if (S.SoftShadows) MakeTrayShadow();
        }

        // ---- Hücre yuvaları ---------------------------------------------------------------------------------------------
        // 2026-12-04 (kullanıcı, görselle: "tepside boş alanları ekteki boş alanlar gibi hücre alanı yap", "bire bir aynı yap"): her etkin
        // hücrenin altında tepsi tabanında hafif kabarık, yuvarlak köşeli, kenarı pahlı açık mavi-gri karo; karolar arası ince oluk tepsi
        // tabanı. Taş boşalınca hücre yuvası görünür. Taşlar karonun üstüne oturur.
        private static Mesh _slotMesh;
        private static int _slotMeshHash;
        private Material _slotMat;

        private Material _slotDimMat;
        private Transform _marginRoot;
        private readonly List<(Transform t, bool dim)> _slots = new List<(Transform, bool)>();
        private readonly List<Vector2Int> _marginCells = new List<Vector2Int>();

        /// <summary>
        /// Izgara dışındaki halka hücreleri (tepsi iç alanını sönük karoyla doldurur). İki halka kurulur; tepsiye sığmayan
        /// UpdateSlots'ta gizlenir.
        /// </summary>
        private void BuildMarginSlots()
        {
            if (_marginRoot != null) Kill(_marginRoot.gameObject);
            _slots.RemoveAll(x => x.t == null);
            _marginCells.Clear();
            _marginRoot = new GameObject("MarginSlots").transform;
            _marginRoot.SetParent(GridRoot, false);
            const int ring = 2;
            for (int r = -ring; r < _rows + ring; r++)
            for (int c = -ring; c < _cols + ring; c++)
            {
                if (r >= 0 && r < _rows && c >= 0 && c < _cols) continue;
                var cell = new GameObject($"Margin_{r}_{c}").transform;
                cell.SetParent(_marginRoot, false);
                _marginCells.Add(new Vector2Int(r, c));
                AddSlot(cell, true);
            }
        }

        private static void Kill(GameObject go)
        {
            go.transform.SetParent(null, false);
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
        }

        private void AddSlot(Transform cell, bool dim)
        {
            var go = new GameObject("Slot");
            _slots.Add((go.transform, dim));
            go.transform.SetParent(cell, false);
            go.layer = FloorLayer;
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        private void UpdateSlots()
        {
            var s = S;
            int hash = (s.SlotSize, s.SlotCorner, s.SlotBevel, s.SlotHeight, s.CellSizeX).GetHashCode();
            if (_slotMesh == null || _slotMeshHash != hash) { _slotMesh = SlotMesh(s.SlotSize * s.StoneWidth, s.SlotCorner, s.SlotBevel, s.SlotHeight); _slotMeshHash = hash; }
            if (_slotMat == null)
            {
                // Editor/Board3DBuild: mat, aynasal parlama ve yansıma kapalı Standard (Resources/Board3D/Slot).
                var baseMat = Resources.Load<Material>("Board3D/Slot");
                _slotMat = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Standard"));
                _slotMat.name = "Slot";
                _slotMat.hideFlags = HideFlags.DontSave;
            }
            _slotMat.color = s.SlotColor;
            if (_slotDimMat == null) _slotDimMat = new Material(_slotMat) { name = "SlotDim", hideFlags = HideFlags.DontSave };
            _slotDimMat.color = s.SlotDimColor;
            // Halka hücreleri: karo tepsi iç alanına tamamen sığıyorsa görünür (iç duvara en az CellGap pay).
            float halfW = (_cols * s.CellSizeX - s.CellGap) * 0.5f + s.TrayPadding, halfD = (_rows * s.CellSizeZ - s.CellGap) * 0.5f + s.TrayPadding;
            float half = s.SlotSize * s.StoneWidth * 0.5f;
            if (_marginRoot != null)
                for (int i = 0; i < _marginCells.Count && i < _marginRoot.childCount; i++)
                {
                    var mc = _marginCells[i];
                    var t = _marginRoot.GetChild(i);
                    var p = CellLocal(mc.x, mc.y);
                    t.localPosition = p;
                    t.gameObject.SetActive(Mathf.Abs(p.x) + half <= halfW - s.CellGap && Mathf.Abs(p.z) + half <= halfD - s.CellGap);
                }
            _slots.RemoveAll(x => x.t == null);
            foreach (var (slot, dim) in _slots)
            {
                slot.localPosition = Vector3.zero;
                slot.GetComponent<MeshFilter>().sharedMesh = _slotMesh;
                var smr = slot.GetComponent<MeshRenderer>();
                smr.sharedMaterial = dim ? _slotDimMat : _slotMat;
                smr.enabled = s.ShowTray;
            }
        }

        /// <summary>Yuvarlak köşeli karo: üst yüz y = 0, pah halkası, dikey kenar y = −height'a; kenar boyu size, köşe yarıçapı radius.</summary>
        private static Mesh SlotMesh(float size, float radius, float bevel, float height)
        {
            const int N = 6;
            float hs = size * 0.5f;
            Vector3[] Ring(float half, float r, float y)
            {
                r = Mathf.Clamp(r, 0.001f, half);
                float c = half - r;
                var centers = new[] { new Vector2(c, c), new Vector2(c, -c), new Vector2(-c, -c), new Vector2(-c, c) };
                var pts = new Vector3[4 * (N + 1)];
                int k = 0;
                for (int q = 0; q < 4; q++)
                    for (int j = 0; j <= N; j++)
                    {
                        float a = (90f - q * 90f - j * 90f / N) * Mathf.Deg2Rad;
                        pts[k++] = new Vector3(centers[q].x + r * Mathf.Cos(a), y, centers[q].y + r * Mathf.Sin(a));
                    }
                return pts;
            }
            var top = Ring(hs - bevel, radius - bevel, 0f);
            var mid = Ring(hs, radius, -bevel * 0.8f);
            var bot = Ring(hs, radius, -height);
            var v = new List<Vector3>();
            var t = new List<int>();
            // Üst yüz (merkezden yelpaze; ayrı köşeler: düz normal).
            int c0 = v.Count;
            v.Add(Vector3.zero);
            v.AddRange(top);
            for (int i = 0; i < top.Length; i++) { t.Add(c0); t.Add(c0 + 1 + i); t.Add(c0 + 1 + (i + 1) % top.Length); }
            void Band(Vector3[] a, Vector3[] b)
            {
                int o = v.Count;
                v.AddRange(a); v.AddRange(b);
                int n = a.Length;
                for (int i = 0; i < n; i++)
                {
                    int i1 = (i + 1) % n;
                    t.Add(o + i); t.Add(o + n + i); t.Add(o + i1);
                    t.Add(o + i1); t.Add(o + n + i); t.Add(o + n + i1);
                }
            }
            Band(top, mid);
            Band(mid, bot);
            var m = new Mesh { name = "Slot", hideFlags = HideFlags.DontSave };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            // 2026-12-04 (kullanıcı: "Hücrenin altına gölge verme havada gibi duruyor"): kenar bandı karanlık şerit gibi görünüyordu;
            // bütün normaller yukarı — karo zemine yapışık düz bir yüzey gibi tek tonda.
            var up = new Vector3[v.Count];
            for (int i = 0; i < up.Length; i++) up[i] = Vector3.up;
            m.normals = up;
            m.RecalculateBounds();
            return m;
        }

        // ---- Taş temas gölgesi -----------------------------------------------------------------------------------------
        // 2026-12-04 (kullanıcı: "taşların tepsiye temas ettiği anlaşılmıyor taşlar tepsiye alt yüzeyi tamamen eşit şekilde oturuyormuş
        // gibi durmalı"): taş dolu her hücrede, tabanın hemen çevresinde koyulaşan yumuşak gölge (ortam kapanması yerine). Taştan
        // biraz büyük; içi taşın altında kalır, görünen yalnız taban çevresindeki koyu halka.
        private static Mesh _contactMesh;
        private Material _contactMat;

        private void AddContact(Transform cell)
        {
            if (_contactMesh == null)
            {
                _contactMesh = new Mesh { name = "Contact", hideFlags = HideFlags.DontSave };
                _contactMesh.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
                _contactMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
                _contactMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                _contactMesh.RecalculateBounds();
            }
            if (_contactMat == null)
            {
                var sh = Resources.Load<Shader>("Shaders/KatKatBoard3D");
                _contactMat = new Material(sh != null ? sh : Shader.Find("Sprites/Default")) { name = "Contact", hideFlags = HideFlags.DontSave };
                _contactMat.mainTexture = ShadowTexture();
                _contactMat.color = new Color(1f, 1f, 1f, 0.48f);
                _contactMat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
                _contactMat.renderQueue = 2950;
            }
            var go = new GameObject("Contact");
            go.transform.SetParent(cell, false);
            go.layer = FloorLayer;
            go.transform.localPosition = new Vector3(0f, 0.002f, 0f);
            go.transform.localScale = new Vector3(S.StoneWidth * 1.19f, 1f, S.StoneDepth * 1.19f);
            go.AddComponent<MeshFilter>().sharedMesh = _contactMesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (S.SoftShadows && _blobMat == null)
            {
                var sh = Resources.Load<Shader>("Shaders/KatKatBoard3D");
                _blobMat = new Material(sh != null ? sh : Shader.Find("Sprites/Default")) { name = "Blob", hideFlags = HideFlags.DontSave };
                _blobMat.mainTexture = BlobTexture();
                _blobMat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
                _blobMat.renderQueue = 2950;
            }
            mr.sharedMaterial = S.SoftShadows ? _blobMat : _contactMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void UpdateContact(int i)
        {
            var root = _cellRoots[i];
            if (root == null) return;
            var c = root.Find("Contact");
            if (c == null) return;
            int h = _cells[i].Count;
            // 2026-12-07 referans görünümü: karonun kendi gölgesi var; eski temas gölgesi alt sıradaki karoları karartıyordu.
            c.gameObject.SetActive(h > 0 && !NaturalGems);
            if (!S.SoftShadows || h == 0) return;
            // Örnek görsel: yığının altından aşağıya (kameraya) ve hafif sağa taşan, komşularla birleşen yumuşak düz gölge; yükseldikçe
            // biraz büyür ve uzar (taşın şeklini almaz).
            var s = S;
            float w = s.StoneWidth;
            c.localScale = new Vector3(w * (s.BlobSize + 0.06f * h), 1f, w * (s.BlobSize + 0.1f * h));
            c.localPosition = new Vector3(w * s.BlobOffset.x * h, 0.002f, -w * (s.BlobOffset.y + 0.06f * h));
        }

        // ---- Tepsi zemin gölgesi -------------------------------------------------------------------------------------
        // 2026-12-04 (kullanıcı: "tepsi bir zemin gibi durmuyor arkaplan resim gibi duruyor … tepsi gerçekten taşları üstüne almış gibi
        // durmalı"): tepsinin altında, ışığın tersine hafif kaymış yumuşak koyu gölge; tahta dokusuna yarı saydam basılır, oyunun
        // arka plan resmine düşer (tepsi zemine oturur, arka plandan ayrışır).
        private MeshRenderer _trayShadow;
        private static Texture2D _shadowTex;

        private void MakeTrayShadow()
        {
            var go = new GameObject("TrayShadow");
            go.transform.SetParent(transform, false);
            go.layer = FloorLayer;
            var mf = go.AddComponent<MeshFilter>();
            var mesh = new Mesh { name = "TrayShadow", hideFlags = HideFlags.DontSave };
            mesh.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
            _trayShadow = go.AddComponent<MeshRenderer>();
            _trayShadow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trayShadow.receiveShadows = false;
            var sh = Resources.Load<Shader>("Shaders/KatKatBoard3D");
            var mat = new Material(sh != null ? sh : Shader.Find("Sprites/Default")) { name = "TrayShadow", hideFlags = HideFlags.DontSave };
            mat.mainTexture = ShadowTexture();
            mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            mat.renderQueue = 2900;
            _trayShadow.sharedMaterial = mat;
        }

        /// <summary>Yuvarlak köşeli dikdörtgen, kenara doğru yumuşak sönen gölge (önceden çarpılmış alfa: renk 0).</summary>
        private static Texture2D ShadowTexture()
        {
            if (_shadowTex != null) return _shadowTex;
            const int n = 128;
            _shadowTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "TrayShadow", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = Mathf.Abs((x + 0.5f) / n * 2f - 1f), v = Mathf.Abs((y + 0.5f) / n * 2f - 1f);
                // Kenardan uzaklık (iç bölge 0,62'ye kadar dolu, sonra yumuşak sönüm).
                float dx = Mathf.Max(0f, u - 0.62f) / 0.38f, dy = Mathf.Max(0f, v - 0.62f) / 0.38f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a) * 0.62f;
                px[y * n + x] = new Color32(0, 0, 0, (byte)(a * 255f));
            }
            _shadowTex.SetPixels32(px);
            _shadowTex.Apply(false, true);
            return _shadowTex;
        }

        private Material _blobMat;
        private static Texture2D _blobTex, _vigTex;

        /// <summary>Yumuşak gölge lekesi: merkezde koyu, kenara doğru uzun yumuşak sönüm (yuvarlak köşeli kare, gauss benzeri).</summary>
        private static Texture2D BlobTexture()
        {
            if (_blobTex != null) return _blobTex;
            const int n = 128;
            _blobTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Blob", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = Mathf.Abs((x + 0.5f) / n * 2f - 1f), v = Mathf.Abs((y + 0.5f) / n * 2f - 1f);
                float dx = Mathf.Max(0f, u - 0.3f) / 0.7f, dy = Mathf.Max(0f, v - 0.3f) / 0.7f;
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                float a = Mathf.Exp(-d * d * 3.2f) * (1f - d) * 0.5f;
                px[y * n + x] = new Color32(0, 0, 0, (byte)(a * 255f));
            }
            _blobTex.SetPixels32(px);
            _blobTex.Apply(false, true);
            return _blobTex;
        }

        // ---- Tepsi iç kenar koyuluğu (örnek görsel: zemin kenarlara doğru koyulaşır) ---------------------------------------------
        private MeshRenderer _vignette;

        private void LayoutVignette(float innerW, float innerD)
        {
            var s = S;
            if (s.FloorVignette <= 0f || !s.ShowTray) { if (_vignette != null) _vignette.gameObject.SetActive(false); return; }
            if (_vignette == null)
            {
                var go = new GameObject("FloorVignette");
                go.transform.SetParent(transform, false);
                go.layer = FloorLayer;
                go.AddComponent<MeshFilter>().sharedMesh = _contactMesh != null ? _contactMesh : QuadMesh();
                _vignette = go.AddComponent<MeshRenderer>();
                _vignette.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _vignette.receiveShadows = false;
                var sh = Resources.Load<Shader>("Shaders/KatKatBoard3D");
                var mat = new Material(sh != null ? sh : Shader.Find("Sprites/Default")) { name = "FloorVignette", hideFlags = HideFlags.DontSave };
                mat.mainTexture = VignetteTexture(s.FloorVignette);
                mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
                mat.renderQueue = 2940;
                _vignette.sharedMaterial = mat;
            }
            _vignette.gameObject.SetActive(true);
            var t = _vignette.transform;
            t.localPosition = new Vector3(0f, Tray.FloorY + 0.001f, 0f);
            t.localScale = new Vector3(innerW, 1f, innerD);
        }

        // ---- Düz zemin ve su yansıması -------------------------------------------------------------------------------------------
        // 2026-12-04 (kullanıcı: "tepsinin kendisine verdiğin gölgeler tepsiyi oval yapmış. düz olmalı zemini" ve "taşların tepsiye olan
        // gölgeleri su yansıması gibi"): tepsi iç tabanının üstünde ışıksız düz renkli dörtgen; FloorReflection3D taşların aynalı yansımasını basar.
        private MeshRenderer _floor;

        private void LayoutFloor(float innerW, float innerD)
        {
            var s = S;
            bool rs = s.ReflectionShadow > 0f;
            // Tepsi gerçek gölgeyi hep alır; gücü tepsi gölgelendiricisinde azaltılır (KatKat/Board3DTray _ShadowAmount).
            if (Tray != null) foreach (var r in Tray.GetComponentsInChildren<Renderer>()) r.receiveShadows = true;
            if ((s.FloorReflection <= 0f && !s.FlatFloor && !rs) || (!s.ShowTray && !rs)) { if (_floor != null) _floor.gameObject.SetActive(false); return; }
            if (_floor == null)
            {
                var go = new GameObject("Floor");
                go.transform.SetParent(transform, false);
                go.layer = FloorLayer;
                go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
                _floor = go.AddComponent<MeshRenderer>();
                _floor.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _floor.receiveShadows = false;
                // Paketlenmiş oyunda Shader.Find yerleşik gölgelendiriciyi bulamayabilir (2026-12-04 exe siyah ekran): Resources'tan yüklenir.
                var sh0 = Resources.Load<Shader>(rs ? "Shaders/KatKatBoardFloorShadow" : "Shaders/KatKatBoardFloor");
                if (sh0 == null) { go.SetActive(false); Debug.LogWarning("[Board3D] zemin gölgelendiricisi yok"); return; }
                _floor.sharedMaterial = new Material(sh0) { name = "Floor", hideFlags = HideFlags.DontSave };
                go.AddComponent<FloorReflection3D>();
            }
            _floor.gameObject.SetActive(true);
            var fr = _floor.GetComponent<FloorReflection3D>();
            fr.Source = BoardCamera;
            fr.CullingMask = 1 << s.StoneLayer;
            fr.enabled = s.FloorReflection > 0f || rs;
            fr.Replacement = rs ? Resources.Load<Shader>("Shaders/KatKatReflMask") : null;
            fr.FadeHeight = s.ReflectionShadowFade * transform.lossyScale.y; // tahta kökü dünyada ölçekli
            fr.Scale = rs ? 0.35f : 0.5f;
            var m = _floor.sharedMaterial;
            var want = Resources.Load<Shader>(rs ? "Shaders/KatKatBoardFloorShadow" : "Shaders/KatKatBoardFloor");
            if (want != null && m.shader != want) m.shader = want;
            m.SetColor("_Color", rs ? s.ReflectionShadowColor : s.FloorColor);
            m.SetFloat("_ReflStrength", rs ? s.ReflectionShadow : s.FloorReflection);
            var t = _floor.transform;
            t.localPosition = new Vector3(0f, Tray.FloorY + 0.002f, 0f);
            // İç duvar eğrisine taşmasın (Fit'teki bükülme payı kadar içeride).
            t.localScale = new Vector3(Mathf.Max(0.1f, innerW - 0.04f), 1f, Mathf.Max(0.1f, innerD - 0.04f));
        }

        // ---- Görünmez zemin (tepsi kapalı) ----------------------------------------------------------------------------------------
        // 2026-12-04 (kullanıcı: "tahtayı kaldırıp arkaplan görselinde zemine oturt taşları"): taşların tabanında, yalnız üstüne düşen
        // gerçek gölgeyi basan saydam dörtgen (KatKat/GroundShadow); arka plan resmi görünür, taşlar ona oturmuş gibi gölge düşürür.
        private MeshRenderer _ground;

        private void LayoutGround(float innerW, float innerD)
        {
            var s = S;
            if ((!OpenFloor && s.ShowTray) || s.GroundShadow <= 0f) { if (_ground != null) _ground.gameObject.SetActive(false); return; }
            if (_ground == null)
            {
                var sh = Resources.Load<Shader>("Shaders/KatKatGroundShadow");
                if (sh == null) { Debug.LogWarning("[Board3D] zemin gölgesi gölgelendiricisi yok"); return; }
                var go = new GameObject("GroundShadow");
                go.transform.SetParent(transform, false);
                go.layer = FloorLayer;
                go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
                _ground = go.AddComponent<MeshRenderer>();
                _ground.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _ground.receiveShadows = true;
                _ground.sharedMaterial = new Material(sh) { name = "GroundShadow", hideFlags = HideFlags.DontSave };
            }
            _ground.gameObject.SetActive(true);
            _ground.sharedMaterial.SetFloat("_ShadowAmount", OpenFloor ? s.GroundShadow * 0.65f : s.GroundShadow);
            _ground.sharedMaterial.SetColor("_Color", TopDown ? new Color(0f, 0.02f, 0.03f) : OpenFloor ? new Color(0.25f, 0.14f, 0.08f) : new Color(0.16f, 0.16f, 0.16f));
            var t = _ground.transform;
            // Taş tabanının hemen altında; gölge öne/yana taşabilsin diye taş alanından geniş.
            t.localPosition = new Vector3(0f, GridRoot.localPosition.y - 0.001f, GridRoot.localPosition.z);
            t.localScale = new Vector3(innerW + 3f * s.CellSizeX, 1f, innerD + 3f * s.CellSizeZ);
            // 2026-12-07 (kullanıcı: "tahta içersindekilerin gölgesi tahta dışına çıkmamalı"): blok indirmede gölge zemini kuyunun
            // içiyle sınırlı (çerçevenin iç kenarı); dışarıdaki arka plana gölge düşmez.
            if (TopDown && _cols > 0)
                t.localScale = new Vector3(_cols * s.CellSizeX - s.CellGap + 2f * (WellPad - WellBand), 1f, _rows * s.CellSizeZ - s.CellGap + 2f * (WellPad - WellBand));
        }

        private IEnumerable<Renderer> HiddenInReflection()
        {
            if (Tray != null) foreach (var r in Tray.GetComponentsInChildren<Renderer>()) yield return r;
            if (_trayShadow != null) yield return _trayShadow;
            if (_vignette != null) yield return _vignette;
            foreach (var (t, _) in _slots) if (t != null) { var r = t.GetComponent<Renderer>(); if (r != null) yield return r; }
        }

        private static Mesh QuadMesh()
        {
            var m = new Mesh { name = "Quad", hideFlags = HideFlags.DontSave };
            m.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Ortası saydam, kenarlara doğru yumuşakça koyulaşan doku (iç duvarın zemine düşen gölgesi).</summary>
        private static Texture2D VignetteTexture(float strength)
        {
            if (_vigTex != null) return _vigTex;
            const int n = 128;
            _vigTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Vignette", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = Mathf.Abs((x + 0.5f) / n * 2f - 1f), v = Mathf.Abs((y + 0.5f) / n * 2f - 1f);
                float e = Mathf.Max(u, v);
                float a = Mathf.Clamp01((e - 0.55f) / 0.45f);
                a = a * a * strength;
                px[y * n + x] = new Color32(0, 20, 25, (byte)(a * 255f));
            }
            _vigTex.SetPixels32(px);
            _vigTex.Apply(false, true);
            return _vigTex;
        }

        private void LayoutTrayShadow()
        {
            if (_trayShadow == null) return;
            var b = Tray.GetComponentInChildren<MeshRenderer>().bounds;
            var t = _trayShadow.transform;
            // Işık sol arkadan: gölge sağ öne kayar; tepsiden biraz büyük, alt yüzün hemen altında.
            t.position = new Vector3(b.center.x + 0.08f, b.min.y - 0.002f, b.center.z - 0.16f);
            t.rotation = Quaternion.identity;
            t.localScale = new Vector3(b.size.x * 1.09f, 1f, b.size.z * 1.12f);
        }

        /// <summary>3D nesneler kendi fizik/çizim katmanında: oyun kamerası ve 2B ışıklar bunları görmez, tahta ışıkları yalnız bunları aydınlatır.</summary>
        private static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayer(t.gameObject, layer);
        }

        private Transform Child(string n)
        {
            var t = new GameObject(n).transform;
            t.SetParent(transform, false);
            return t;
        }

        private static Light MakeLight(Transform parent, string n, bool shadows)
        {
            var l = new GameObject(n).AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.type = LightType.Directional;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowBias = 0.02f;
            l.shadowNormalBias = 0.3f;
            l.shadowStrength = 0.75f;
            return l;
        }

        private void ApplyLights()
        {
            var s = S;
            _key.cullingMask = _fill.cullingMask = (1 << s.StoneLayer) | (1 << FlyLayer) | (1 << FloorLayer);
            _key.intensity = s.KeyLightIntensity;
            _key.color = new Color(1f, 0.97f, 0.92f);
            _key.shadowResolution = s.ShadowQuality;
            _key.shadowStrength = s.ShadowStrength;
            // 2026-12-04 (kullanıcı: "taşların üstüne gölge atmışsın" + örnek kalp görseli): gerçek zamanlı gölge yok; zeminde yumuşak leke.
            _key.shadows = s.SoftShadows ? LightShadows.None : LightShadows.Soft;
            // 2026-12-07 (kullanıcı: iOS #100 "aşırı kasıyor"): blok indirmede taş, kasa ve gölgeler düz görsel; gerçek zamanlı gölge
            // her karede tam ekran derinlik dokusu ve gölge toplayıcı çizdiriyordu (görünür katkısı yok).
            if (TopDown && NaturalGems) _key.shadows = LightShadows.None;
            _key.shadowBias = s.ShadowBias;
            _key.shadowNormalBias = s.ShadowNormalBias;
            RenderSettings.ambientSkyColor = s.AmbientSky;
            RenderSettings.ambientEquatorColor = s.AmbientEquator;
            RenderSettings.ambientGroundColor = s.AmbientGround;
            RenderSettings.reflectionIntensity = s.ReflectionIntensity;
            _key.transform.rotation = Quaternion.Euler(TopDown ? 62f : OpenFloor ? 77f : s.KeyLightAngles.x, s.KeyLightAngles.y, 0f); // dik kamerada ışık tepeden yansımasın (üst yüz parlaması)
            _fill.intensity = s.FillLightIntensity;
            _fill.color = new Color(0.80f, 0.88f, 1f);
            _fill.transform.rotation = Quaternion.Euler(30f, s.KeyLightAngles.y + 180f, 0f);
            QualitySettings.shadows = UnityEngine.ShadowQuality.All;
            QualitySettings.shadowCascades = 1;
            QualitySettings.shadowProjection = ShadowProjection.StableFit;
        }

        /// <summary>Ortam ışığı (üç tonlu) ve yansıma: kodda üretilen yumuşak gök/ufuk küp dokusu (parlak üst yüz yansıması).</summary>
        private void ApplyEnvironment()
        {
            var s = S;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = s.AmbientSky;
            RenderSettings.ambientEquatorColor = s.AmbientEquator;
            RenderSettings.ambientGroundColor = s.AmbientGround;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = EnvCube();
            RenderSettings.reflectionIntensity = s.ReflectionIntensity;
        }

        private static Cubemap _env;
        private static Cubemap EnvCube()
        {
            if (_env != null) return _env;
            const int n = 64;
            _env = new Cubemap(n, TextureFormat.RGBA32, true) { name = "Board3DEnv", hideFlags = HideFlags.DontSave };
            // Cilalı taş yansıması (kullanıcı: "parlak ve yansıyan"): aydınlık gök, belirgin ufuk çizgisi, sol üstte keskin ışık kutusu.
            Color sky = new Color(1f, 1f, 1f), horizon = new Color(0.62f, 0.72f, 0.80f), ground = new Color(0.10f, 0.11f, 0.13f);
            var faces = new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ };
            var px = new Color[n * n];
            foreach (var f in faces)
            {
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    Vector3 d;
                    switch (f)
                    {
                        case CubemapFace.PositiveX: d = new Vector3(1f, -v, -u); break;
                        case CubemapFace.NegativeX: d = new Vector3(-1f, -v, u); break;
                        case CubemapFace.PositiveY: d = new Vector3(u, 1f, v); break;
                        case CubemapFace.NegativeY: d = new Vector3(u, -1f, -v); break;
                        case CubemapFace.PositiveZ: d = new Vector3(u, -v, 1f); break;
                        default: d = new Vector3(-u, -v, -1f); break;
                    }
                    d.Normalize();
                    Color c = d.y >= 0f ? Color.Lerp(horizon, sky, Mathf.Pow(d.y, 0.6f)) : Color.Lerp(horizon, ground, Mathf.Pow(-d.y, 0.5f));
                    // Üst-ön sol tarafta yumuşak "pencere" parlaması (üst yüzlerde kontrollü vurgu).
                    float spot = Mathf.Max(0f, Vector3.Dot(d, new Vector3(-0.35f, 0.8f, -0.48f).normalized));
                    c += Color.white * (Mathf.Pow(spot, 40f) * 1.5f + Mathf.Pow(spot, 6f) * 0.25f);
                    // Ufukta ince parlak bant (yan yüzlerde kenar yansıması).
                    c += Color.white * Mathf.Exp(-d.y * d.y * 300f) * 0.25f;
                    px[y * n + x] = c;
                }
                _env.SetPixels(px, f);
            }
            _env.Apply(true, false);
            return _env;
        }

        // ---- Havuz ---------------------------------------------------------------------------------------------------

        private StoneView3D Spawn(LayerColor c, Transform parent)
        {
            StoneView3D st;
            if (_pool.TryGetValue(c, out var stack) && stack.Count > 0) st = stack.Pop();
            else
            {
                if (!_prefabs.TryGetValue(c, out var prefab))
                {
                    prefab = Resources.Load<StoneView3D>("Board3D/Stone_" + PrefabName(c));
                    if (prefab == null) throw new MissingReferenceException("Resources/Board3D/Stone_" + PrefabName(c) + " yok.");
                    _prefabs[c] = prefab;
                }
                st = Instantiate(prefab);
            }
            st.transform.SetParent(parent, false);
            st.transform.localRotation = Quaternion.identity;
            st.transform.localScale = Vector3.one;
            st.Place(0, 0, 0, c);
            SetLayer(st.gameObject, S.StoneLayer);
            st.gameObject.SetActive(true);
            EnsureNatural(st, c);
            return st;
        }

        private void Despawn(StoneView3D st)
        {
            if (st.Mystery) SetMysteryStone(st, false);
            SetFallCover(st, false, false);
            st.Visual.localScale = new Vector3(S.StoneWidth, S.StoneHeight, S.StoneDepth);
            st.transform.SetParent(_poolRoot, false);
            if (!_pool.TryGetValue(st.Color, out var stack)) _pool[st.Color] = stack = new Stack<StoneView3D>();
            stack.Push(st);
        }

        private void Clear()
        {
            CompleteAnimations();
            foreach (var st in _falling) if (st != null) Despawn(st);
            _falling.Clear();
            foreach (var list in _cells)
                if (list != null) foreach (var st in list) Despawn(st);
            foreach (var t in _cellRoots)
                if (t != null) { if (Application.isPlaying) Destroy(t.gameObject); else DestroyImmediate(t.gameObject); }
            _cells = new List<StoneView3D>[0];
            _cellRoots = new Transform[0];
            IceClear();
            CrateClear();
            SpecialClear();
            ClearWater();
        }
    }
}
