using System.Collections.Generic;
using KatKat.Core;
using KatKat.View;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-04 gerçek 3D tahtanın oyuna bağlanması (kullanıcı: "oyuna bağla. Ama 10 test bölümü oluştur. ana bölümlere dokunma"):
    /// yalnız Test listesindeki 3D bölümlerde (TrialType "board3d") açık; ana bölümler 2B tahtada kalır.
    /// <para>Oyun mantığı, hamle akışı, soyulma zaman çizelgesi ve efektler <see cref="BoardView"/>'da değişmeden çalışır. Taşları ve
    /// tepsiyi <see cref="BoardRenderer3D"/> çizer: sahnenin uzağında, kendi katmanında (30), kendi dik izdüşümlü kamerası ve ışıklarıyla;
    /// kamera bir dokuya çizer, doku 2B tahtanın alanına (2B tahta zemininin üstü, taş efektlerinin altı) basılır. Böylece efektler,
    /// uçan taşlar ve ipuçları 3D tahtanın üstünde kalır.</para>
    /// <para>2B taş gövdeleri ve tahta zemini çizilmez (<see cref="StackView.Hidden3D"/>, zemin çizicileri forceRenderingOff). Hücre merkezi
    /// 3D hücrenin 1. katman üst yüzünün izdüşümü, katman adımı 3D katman adımının izdüşümü (efektler gerçek üst yüzden çıkar). Dokunma
    /// 3D ışınla, yalnız üst taşa. Her karede 2B yığın katmanları 3D'ye aynalanır: üstten eksilen katman 3D'de patlar (alttaki yerinde
    /// kalır), başka değişiklikte hücre yeniden kurulur.</para>
    /// </summary>
    public sealed class Board3DBridge : MonoBehaviour, StoneBlast.IStone3D
    {
        private static Board3DBridge _instance;
        public static bool IsOn => _instance != null && _instance._on;
        public static Board3DBridge Instance => _instance;

        private const int SortingOrder = 9; // 2B zemin (≤ 9) üstü, yığınlar (≥ 10) ve efektler altı
        private BoardRenderer3D _renderer;
        private BoardView _board;
        private Camera _mainCam;
        private LevelState _state;
        private bool _on;
        private Rect _rect;
        private RenderTexture _rt;
        private MeshRenderer _quad;
        private MeshFilter _quadFilter;
        private Material _quadMat;
        private readonly List<Renderer> _hidden = new List<Renderer>();
        private readonly List<LayerColor> _tmp = new List<LayerColor>();

        public BoardRenderer3D Renderer => _renderer;
        public RenderTexture Texture => _rt;
        public Rect QuadRect => _rect;

        /// <summary>3D tahtayı açar; ardından <see cref="BoardView.Build"/> çağrılır (düzen 3D izdüşümünü kullanır).</summary>
        /// <summary>Bölüme özel görünüm ayarı (platform prototipi: dar aralık, gölgesiz karo); null: varsayılan.</summary>
        public static BoardVisualSettings SettingsOverride;

        public static void Enter(BoardView board, Camera mainCam, LevelState state)
        {
            if (_instance == null)
            {
                var go = new GameObject("Board3D");
                go.transform.position = new Vector3(0f, -5000f, 0f); // oyun kamerasının çok uzağında
                _instance = go.AddComponent<Board3DBridge>();
            }
            _instance.Begin(board, mainCam, state);
        }

        /// <summary>3D tahtayı kapatır (2B bölüm açılırken).</summary>
        public static void Exit()
        {
            if (_instance != null) _instance.End();
        }

        private void Begin(BoardView board, Camera mainCam, LevelState state)
        {
            if (_board != null && _board != board) Unhook();
            _board = board;
            _mainCam = mainCam;
            _state = state;
            _on = true;
            gameObject.SetActive(true);
            if (_renderer == null)
            {
                var root = new GameObject("BoardRoot");
                root.transform.SetParent(transform, false);
                _renderer = root.AddComponent<BoardRenderer3D>();
            }
            _renderer.Settings = SettingsOverride != null ? SettingsOverride : BoardVisualSettings.Default;
            var b = state.Board;
            _renderer.OpenFloor = state.MatchTopLines || state.DropMode;
            _renderer.TopDown = state.DropMode;
            _renderer.Build(b.Height, b.Width, (r, c) => b[c, r].Active, (r, c) => b[c, r].Layers);
            foreach (var surface in _renderer.Tray.GetComponentsInChildren<MeshRenderer>()) surface.forceRenderingOff = _renderer.OpenFloor;
            var cam = _renderer.BoardCamera;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = (1 << _renderer.Settings.StoneLayer) | (1 << BoardRenderer3D.FloorLayer);
            cam.allowMSAA = true;
            // 2026-12-07 (iOS #100 kasma): HDR ara tamponu (RGBA16F, dokunun 2 katı bellek) gereksiz; doku zaten 8 bit.
            cam.allowHDR = false;
            if (_mainCam != null) _mainCam.allowHDR = false;
            // Yumuşak parçacık her kamerada tam ekran derinlik dokusu ister (üst kalite seviyelerinde açık).
            QualitySettings.softParticles = false;
            cam.enabled = true;
            _renderer.ViewportOverride = new Rect(0f, 0f, 1f, 1f);
            StackView.Thick = false;
            StackView.Hidden3D = true;
            StackView.HideIce3D = state.DropMode;
            board.CellCenterOverride = CellCenter;
            board.PickOverride = Pick;
            board.BeforeLayout -= OnBeforeLayout; board.BeforeLayout += OnBeforeLayout;
            board.LaidOut -= OnLaidOut; board.LaidOut += OnLaidOut;
            StoneBlast.Stone3D = this;
            _rect = default;
            BoosterFx.OverLayer = OverLayer;
            mainCam.cullingMask &= ~(1 << OverLayer);
        }

        /// <summary>Roket gibi taşların üstünde görünmesi gereken 2B efektlerin katmanı (<see cref="_overCam"/> çizer).</summary>
        public const int OverLayer = 27;

        private Camera _overCam;

        /// <summary>
        /// 2026-12-05 (kullanıcı: "Roketler ... taşların üstünden görünür şekilde fırlasınlar"): ana kameranın kopyası, yalnız
        /// <see cref="OverLayer"/>, uçan 3D taş kamerasından da sonra (derinlik temizlenir).
        /// </summary>
        private void SyncOverCam()
        {
            if (_mainCam == null) return;
            if (_overCam == null)
            {
                var go = new GameObject("Board3DOverCamera");
                go.transform.SetParent(transform, false);
                _overCam = go.AddComponent<Camera>();
            }
            _overCam.CopyFrom(_mainCam);
            _overCam.clearFlags = CameraClearFlags.Depth;
            _overCam.cullingMask = 1 << OverLayer;
            _overCam.depth = _mainCam.depth + 2f;
            _overCam.enabled = true;
        }

        private void End()
        {
            if (!_on) return;
            _on = false;
            if (ReferenceEquals(StoneBlast.Stone3D, this)) StoneBlast.Stone3D = null;
            foreach (var f in new List<Fly3D>(_flying)) End(f);
            if (_flyCam != null) _flyCam.enabled = false;
            if (_overCam != null) _overCam.enabled = false;
            BoosterFx.OverLayer = 0;
            if (_mainCam != null) _mainCam.cullingMask |= 1 << OverLayer;
            Unhook();
            if (_renderer != null && _renderer.BoardCamera != null) _renderer.BoardCamera.enabled = false;
            if (_quad != null) _quad.gameObject.SetActive(false);
            gameObject.SetActive(false);
        }

        private void Unhook()
        {
            StackView.Hidden3D = false;
            StackView.HideIce3D = false;
            StackView.LayerStepOverride = 0f;
            foreach (var r in _hidden) if (r != null) r.forceRenderingOff = false;
            _hidden.Clear();
            if (_board == null) return;
            _board.CellCenterOverride = null;
            _board.PickOverride = null;
            _board.BeforeLayout -= OnBeforeLayout;
            _board.LaidOut -= OnLaidOut;
            // Yığın gövdeleri yeniden çizilsin (Hidden3D kalktı).
            for (int y = 0; y < _board.Height; y++)
                for (int x = 0; x < _board.Width; x++)
                {
                    var st = _board.StackAt(x, y);
                    if (st != null) st.SetLayers(new List<LayerColor>(st.Layers));
                }
        }

        // ---- Düzen ---------------------------------------------------------------------------------------------------

        /// <summary>Tahta alanı (tahta yerel) → dokunun basıldığı dörtgen; 3D kamera dokunun tamamına sığar.</summary>
        private Rect _area;
        private Vector2Int _px;

        private void OnBeforeLayout(Rect area)
        {
            _area = area;
            Refit(false);
        }

        /// <summary>
        /// Dörtgeni ekran pikseline hizalar (köşeler tam piksel: doku 1:1 basılır, yeniden örnekleme bulanıklığı olmaz) ve dokuyu
        /// dörtgenin piksel boyunda kurar. Pencere/ekran boyu değişince de çağrılır (kullanıcı 2026-12-04: "çözünürlüğü kötü" —
        /// doku açılıştaki küçük pencere boyunda kalıyordu).
        /// </summary>
        /// <summary>Kayan tahta: pencere boyu değişince doku ve kamera yeniden sığdırılır.</summary>
        public void RefitNow() { if (_area.width > 0f) Refit(true); else _renderer?.FitCamera(); }

        private void Refit(bool force)
        {
            var area = _area;
            // 2026-12-04 (kullanıcı: "Taşlar çok küçük olmuş tahta yanlardan ve üstten sınırları doğrultusunda tam ekran olsun"): doku
            // tahta alanının tamamı (2B kenar ve üst payları yok), yatayda ekranın iki kenarına kadar.
            var raw = area;
            var t = _board.transform;
            var p0 = _mainCam.WorldToScreenPoint(t.TransformPoint(new Vector3(raw.xMin, raw.yMin, 0f)));
            var p1 = _mainCam.WorldToScreenPoint(t.TransformPoint(new Vector3(raw.xMax, raw.yMax, 0f)));
            // 2026-12-04 (kullanıcı: "alt kısmı da ekranın en altına kadar fulle"): doku alttan ekranın güvenli alan sınırına kadar iner.
            // Sonra (kullanıcı: "güçlendirici alanını yeniden açalım"): doku tahta alanının altında biter, alt şerit HUD'a kalır.
            float x0 = 0f, y0 = Mathf.Round(Mathf.Min(p0.y, p1.y));
            float x1 = _mainCam.pixelWidth, y1 = Mathf.Round(Mathf.Max(p0.y, p1.y));
            // 2026-12-04 blok indirme (kullanıcı: "ızgara zemin yani oyun alanımız kırmızı çerçeveye aldığım alan olsun"): kuyu alttan
            // güçlendirici çubuğunun üstüne kadar iner.
            // Sonra (kullanıcı: "alt kısımdaki güçlendiriciyi kaldır. Ekranın altına fulle. ekranın yanlarındanda fulle boşluk olmasın"):
            // kuyu ekranın altına ve iki yanına dayanır.
            if (_renderer.TopDown) y0 = 0f;
            int w = Mathf.Clamp((int)(x1 - x0), 16, 4096), h = Mathf.Clamp((int)(y1 - y0), 16, 4096);
            var px = new Vector2Int(w, h);
            var q0 = t.InverseTransformPoint(_mainCam.ScreenToWorldPoint(new Vector3(x0, y0, p0.z)));
            var q1 = t.InverseTransformPoint(_mainCam.ScreenToWorldPoint(new Vector3(x0 + w, y0 + h, p0.z)));
            var rect = Rect.MinMaxRect(q0.x, q0.y, q1.x, q1.y);
            _pix = new Rect(x0, y0, w, h);
            _screenZ = p0.z;
            if (!force && rect == _rect && px == _px && _rt != null) return;
            _rect = rect;
            _px = px;
            // 2026-12-07 (iOS #100 "aşırı kasıyor"): telefonda 2 kat süper örnekleme (1170×2532 ekranda 2340×5064 doku + MSAA) dolum
            // hızını boğuyordu; blok indirme düz görsellerden oluştuğu için ekran çözünürlüğü + 4x MSAA yeterli.
            int supersample = _renderer.OpenFloor && !_renderer.TopDown && !Application.isMobilePlatform && Mathf.Max(w, h) <= SystemInfo.maxTextureSize / 2 ? 2 : 1;
            int renderWidth = w * supersample, renderHeight = h * supersample;
            if (_rt == null || _rt.width != renderWidth || _rt.height != renderHeight)
            {
                if (_rt != null) { _renderer.BoardCamera.targetTexture = null; _rt.Release(); Kill(_rt); }
                int aa = supersample > 1 ? 2 : Application.isMobilePlatform ? 4 : 8;
                _rt = new RenderTexture(renderWidth, renderHeight, 24, RenderTextureFormat.ARGB32)
                {
                    name = "Board3D",
                    antiAliasing = aa,
                    filterMode = _renderer.OpenFloor ? FilterMode.Bilinear : FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _rt.Create();
            }
            _renderer.BoardCamera.targetTexture = _rt;
            _renderer.BoardCamera.aspect = w / (float)h;
            // 2026-12-04 (kullanıcı: "tahtayı ekranın altında sıfırlamayalım biraz yukarı alalım ... alt köşeler sağdan ve soldan ekrana
            // full olsun ama tam sıfır olmasın"): yanlarda ve altta ekran boyuna göre ince pay.
            var vs = _renderer.Settings;
            float mx = Mathf.Clamp(vs.ScreenSideMargin, 0f, 0.2f), my = Mathf.Clamp01(vs.ScreenBottomLift * Screen.height / Mathf.Max(1f, h));
            if (_renderer.TopDown) { mx = SettingsOverride != null ? mx : 0f; my = 0f; } // platform prototipi: yanlarda pay, tahta küçük
            // 2026-12-04 blok indirme (kullanıcı: "roket ve prizma alanını koru"): uzun kuyu üstteki özel taş tepsisini örtmesin.
            // Sonra (kullanıcı: "O alanı roket ve prizma alanı yapalım"): tepsi hedef kartının yerinde; tahta alanından pay gerekmez.
            float top = 0f;
            // 2026-12-05 (kullanıcı: "Tahta ekranda kısalıp uzamayacak sabit olsun görünüm. Yani roket prizma alanı ile görev taşları
            // arasında hep aynı uzunlukta olacak. Prizma roket alanı alt zemin ile tahta arasında tam ortalı olacak"): blok indirmede
            // kuyunun altında her ekranda aynı HUD payı (yuva sırası + taş zemin; HudView.DropBottomReserve, tuval birimi). Kuyu bu payın
            // üstüne alttan yaslanır; genişlik sınırlıysa artan yükseklik en üstte (görev şeridi ve kapsül kuyuyla birlikte iner).
            if (_renderer.TopDown)
            {
                _renderer.BottomBorder = 0f;
                float pxPerRef = KatKat.UI.HudView.WorldPerRef * _mainCam.pixelHeight / Mathf.Max(1e-4f, 2f * _mainCam.orthographicSize);
                my = Mathf.Clamp(KatKat.UI.HudView.DropBottomReserve * pxPerRef / h, 0f, 0.5f);
                float vh = 1f - my - top, need = (1f - 2f * mx) * w / Mathf.Max(0.05f, _renderer.FitAspect) / h;
                if (need < vh) top = 1f - my - need;
            }
            _renderer.ViewportOverride = new Rect(mx, my, 1f - 2f * mx, 1f - my - top);
            _renderer.FitCamera();
            EnsureQuad();
            // Katman adımının izdüşümü (tahta yerel).
            var s = _renderer.Settings;
            var a = ToLocal(_renderer.Viewport(0, 0, s.StoneHeight));
            var bTop = ToLocal(_renderer.Viewport(0, 0, s.StoneHeight + s.LayerStep));
            StackView.LayerStepOverride = Mathf.Max(1e-4f, bTop.y - a.y);
        }

        private void OnLaidOut()
        {
            // 2B tahta zemini (tepsi, çerçeve, zemin karoları, gölge; sıralama 0–9) çizilmez; 3D tepsi yerini alır.
            foreach (var r in _board.GetComponentsInChildren<Renderer>(true))
            {
                if (r == _quad || r.forceRenderingOff) continue;
                if (r.sortingOrder < 0 || r.sortingOrder > SortingOrder) continue;
                if (r.GetComponentInParent<StackView>() != null) continue;
                r.forceRenderingOff = true;
                _hidden.Add(r);
            }
        }

        private void EnsureQuad()
        {
            if (_quad == null)
            {
                var go = new GameObject("Board3DQuad");
                _quadFilter = go.AddComponent<MeshFilter>();
                _quad = go.AddComponent<MeshRenderer>();
                var sh = Res.Load<Shader>("Shaders/KatKatBoard3D");
                _quadMat = new Material(sh != null ? sh : Shader.Find("Sprites/Default")) { name = "Board3DQuad", hideFlags = HideFlags.DontSave };
                _quad.sharedMaterial = _quadMat;
                _quad.sortingOrder = SortingOrder;
                _quadFilter.sharedMesh = new Mesh { name = "Board3DQuad", hideFlags = HideFlags.DontSave };
            }
            _quad.transform.SetParent(_board.transform, false);
            _quad.transform.localPosition = Vector3.zero;
            _quad.transform.localRotation = Quaternion.identity;
            _quad.transform.localScale = Vector3.one;
            _quad.gameObject.layer = _board.gameObject.layer;
            _quad.gameObject.SetActive(true);
            _quadMat.mainTexture = _rt;
            var m = _quadFilter.sharedMesh;
            m.Clear();
            m.vertices = new[] { new Vector3(_rect.xMin, _rect.yMin, 0f), new Vector3(_rect.xMax, _rect.yMin, 0f), new Vector3(_rect.xMax, _rect.yMax, 0f), new Vector3(_rect.xMin, _rect.yMax, 0f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
        }

        private Vector3 ToLocal(Vector2 viewport) => new Vector3(_rect.xMin + viewport.x * _rect.width, _rect.yMin + viewport.y * _rect.height, 0f);

        /// <summary>Hücre (x sütun, y satır) → 3D 1. katman üst yüz merkezinin izdüşümü (tahta yerel).</summary>
        private Vector3 CellCenter(int x, int y)
        {
            if (_renderer == null || _rt == null) return Vector3.zero;
            return ToLocal(_renderer.Viewport(y, x, _renderer.Settings.StoneHeight));
        }

        /// <summary>Hücrenin 1. kat üst yüz merkezi (ana kamera dünya noktası; testler ve dokunuş sondası).</summary>
        public Vector3 CellWorld(int x, int y) => _board.transform.TransformPoint(CellCenter(x, y));



        /// <summary>Dik kamerada kuyu var mı (blok indirme).</summary>
        public bool HasWell => _board != null && _renderer != null && _renderer.TopDown && _rt != null;

        /// <summary>Kuyunun alt kenarının ortası (ana kamera dünya noktası; HUD taş zemini buraya oturur).</summary>
        public Vector3 WellBottomWorld => _board.transform.TransformPoint(ToLocal(_renderer.WellEdgeViewport(false)));

        /// <summary>Kuyunun üst kenarının ortası (HUD kapsülü buraya iner).</summary>
        public Vector3 WellTopWorld => _board.transform.TransformPoint(ToLocal(_renderer.WellEdgeViewport(true)));

        /// <summary>Çerçevenin üst dış kenarının ortası (görev şeridi bununla yıldız çubuğu arasında ortalanır).</summary>
        public Vector3 FrameTopWorld => _board.transform.TransformPoint(ToLocal(_renderer.FrameTopViewport()));

        /// <summary>Ekrandaki en üst satırın merkezi (kayan tahtada pencerenin üst satırı; kayma payı yok).</summary>
        public Vector3 TopRowWorld => _board.transform.TransformPoint(ToLocal(_renderer.TopRowViewport()));

        /// <summary>Kuyunun üst/alt kenarında yatay konum (−1 sol köşe … 1 sağ köşe; su boruları ve gider buna oturur).</summary>
        public Vector3 WellEdgeWorld(bool top, float side) => _board.transform.TransformPoint(ToLocal(_renderer.WellEdgeViewport(top, side)));

        private bool Pick(Vector2 world, out int x, out int y)
        {
            x = y = -1;
            if (_rt == null) return false;
            var local = _board.transform.InverseTransformPoint(world);
            var vp = new Vector2((local.x - _rect.xMin) / _rect.width, (local.y - _rect.yMin) / _rect.height);
            if (vp.x < 0f || vp.y < 0f || vp.x > 1f || vp.y > 1f) return false;
            if (_renderer.OpenFloor)
            {
                var board = _state.Board;
                float radius = Mathf.Abs(CellCenter(1, 0).x - CellCenter(0, 0).x) * 0.35f;
                for (int i = 0; i < board.Count; i++)
                {
                    if (!board[i].HasSpecial) continue;
                    var stack = _board.StackAt(board.X(i), board.Y(i));
                    var p = stack.transform.TransformPoint(stack.TopFaceLocal);
                    if (Vector2.Distance(p, world) > radius * Mathf.Abs(_board.transform.lossyScale.x)) continue;
                    x = board.X(i);
                    y = board.Y(i);
                    return true;
                }
            }
            if (!_renderer.TryPickViewport(vp, out int r, out int c)) return false;
            x = c; y = r;
            return true;
        }

        // ---- Aynalama ------------------------------------------------------------------------------------------------

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Bazen kasa şeklini seçiyorum kasa görsel olarak giydirilmiyor"): yeniden başlatma oturumun durumunu
        /// yenisiyle değiştirir; köprü güncel durumu buradan alır (eski durumda kalıp kasaları/özel taşları eski tahtadan çizmesin).
        /// </summary>
        public static System.Func<LevelState> StateSource;

        private void LateUpdate()
        {
            if (StateSource != null) { var ns = StateSource(); if (ns != null) _state = ns; }
            if (!_on || _board == null || _renderer == null) return;
            bool visible = _board.isActiveAndEnabled;
            _renderer.BoardCamera.enabled = visible;
            if (!visible) return;
            if (_area.width > 0f) Refit(false); // ekran boyu değiştiyse doku yeni piksel boyunda
            SyncOverCam();
            if (_flyCam != null)
            {
                _flyCam.enabled = _flying.Count > 0;
                if (_flyCam.enabled) SyncFlyCam();
            }
            int w = _board.Width, h = _board.Height;
            if (w != _renderer.Columns || h != _renderer.Rows) return;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var sv = _board.StackAt(x, y);
                    if (sv == null) continue;
                    Mirror(y, x, sv.Layers);
                }
            if (_state != null && _state.DropMode) { _renderer.SyncCrates(_state.Board); _renderer.SyncSpecials(_state.Board); }
        }

        public void SyncCell(int x, int y, StackView stack) => Mirror(y, x, stack.Layers);

        private readonly HashSet<int> _quiet = new HashSet<int>();

        /// <summary>Hücredeki taşlar patlamadan değil yerinden ayrılıyor (blok indirme serbest taşı): bir sonraki aynalamada animasyonsuz kalkar.</summary>
        public void QuietCell(int x, int y) => _quiet.Add(y * 4096 + x);

        private void Mirror(int row, int col, IReadOnlyList<LayerColor> want)
        {
            var have = _renderer.StonesAt(row, col);
            int n = have.Count, m = want.Count;
            bool prefix = m <= n;
            for (int k = 0; k < Mathf.Min(n, m) && prefix; k++) if (have[k].Color != want[k]) prefix = false;
            if (prefix && n == m) return;
            if (prefix && !_quiet.Remove(row * 4096 + col))
            {
                for (int k = n; k > m; k--) _renderer.RemoveTop(row, col);
                return;
            }
            _tmp.Clear();
            for (int k = 0; k < m; k++) _tmp.Add(want[k]);
            _renderer.SetCell(row, col, _tmp);
        }

        // ---- Uçan 3D taşlar ------------------------------------------------------------------------------------------

        /// <summary>Doku dörtgeninin ekran pikseli (sol alt köşe, boyut) ve tahta düzleminin ana kamera derinliği.</summary>
        private Rect _pix;
        private float _screenZ;
        private Camera _flyCam;
        private readonly List<Fly3D> _flying = new List<Fly3D>();

        private sealed class Fly3D
        {
            public StoneView3D Stone;
            public Vector3 Rest;
            public float D0, TopH, Sign;
        }

        /// <summary>Kalkış yüksekliği (dünya; taş kalınlığının ~1,5 katı): komşuların üstüne çıkar.</summary>
        private const float LiftH = 0.62f;

        object StoneBlast.IStone3D.Begin(StackView stack) => Begin3D(stack);

        private object Begin3D(StackView stack)
        {
            if (!_on || _renderer == null || _board == null || _rt == null) return null;
            int w = _board.Width, h = _board.Height;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (_board.StackAt(x, y) != stack) continue;
                    var st = _renderer.DetachForFlight(y, x);
                    if (st == null) return null;
                    var cam = _renderer.BoardCamera.transform;
                    var f = new Fly3D { Stone = st, Rest = st.transform.position, Sign = ((x + y) & 1) == 0 ? 1f : -1f };
                    f.TopH = _renderer.Settings.StoneHeight * Mathf.Abs(st.transform.lossyScale.y);
                    f.D0 = Mathf.Max(0.5f, Vector3.Dot(f.Rest + Vector3.up * f.TopH - cam.position, cam.forward));
                    _flying.Add(f);
                    EnsureFlyCam();
                    return f;
                }
            return null;
        }

        /// <summary>
        /// Kalkış: yerinden dikey yükselir (geri yaylanan yumuşama), yükselirken öne hafif eğilip doğrulur (dalga hissi). Uçuşu
        /// olmayan taş tepede ölçekle büyüyüp küçülür.
        /// </summary>
        public Vector3 Rise(object h, float lift, float scale, bool visible)
        {
            if (!(h is Fly3D f) || f.Stone == null) return Vector3.zero;
            var t = f.Stone.transform;
            f.Stone.gameObject.SetActive(visible);
            float k = Mathf.Max(0.01f, scale);
            var rot = Quaternion.AngleAxis(-14f * Mathf.Sin(Mathf.Clamp01(lift) * Mathf.PI), Vector3.right);
            var pos = f.Rest + Vector3.up * (LiftH * lift);
            t.SetPositionAndRotation(pos, rot);
            t.localScale = Vector3.one * k;
            return To2D(pos + rot * (Vector3.up * f.TopH * k));
        }

        /// <summary>
        /// Uçuş: 2B yolun ekran noktası 3D'de aynı ekran noktasına, kameraya biraz yaklaşan derinlikte; boy 2B yoldaki boya eşit
        /// görünür (derinlikle düzeltilmiş ölçek). Yolda kendi ekseninde yarım tur döner ve öne eğilir (3D olduğu okunur).
        /// </summary>
        public void Fly(object h, Vector3 world2D, float scale, float rotZ, float u)
        {
            if (!(h is Fly3D f) || f.Stone == null || _renderer == null) return;
            var cam = _renderer.BoardCamera;
            var sp = _mainCam.WorldToScreenPoint(world2D);
            var vp = new Vector3((sp.x - _pix.x) / Mathf.Max(1f, _pix.width), (sp.y - _pix.y) / Mathf.Max(1f, _pix.height), 0f);
            var ray = cam.ViewportPointToRay(vp);
            var fwd = cam.transform.forward;
            float bump = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
            float d = f.D0 * (1f - 0.22f * bump);
            float along = d / Mathf.Max(0.05f, Vector3.Dot(ray.direction, fwd));
            var top = ray.origin + ray.direction * along;
            float k = Mathf.Max(0.01f, scale) * (d / f.D0);
            var rot = Quaternion.AngleAxis(-rotZ, fwd)
                      * Quaternion.AngleAxis(f.Sign * 180f * u * u, Vector3.up)
                      * Quaternion.AngleAxis(-24f * bump, Vector3.right);
            var t = f.Stone.transform;
            f.Stone.gameObject.SetActive(true);
            t.SetPositionAndRotation(top - rot * (Vector3.up * f.TopH * k), rot);
            t.localScale = Vector3.one * k;
        }

        void StoneBlast.IStone3D.End(object h) => End(h as Fly3D);

        private void End(Fly3D f)
        {
            if (f == null) return;
            _flying.Remove(f);
            if (f.Stone != null && _renderer != null) _renderer.ReleaseFlight(f.Stone);
            f.Stone = null;
        }

        /// <summary>3D dünya noktası → ana kameranın 2B dünya noktası (tahta düzleminde).</summary>
        private Vector3 To2D(Vector3 world)
        {
            var v = _renderer.BoardCamera.WorldToViewportPoint(world);
            var s = new Vector3(_pix.x + v.x * _pix.width, _pix.y + v.y * _pix.height, _screenZ);
            var p = _mainCam.ScreenToWorldPoint(s);
            p.z = _board.transform.position.z;
            return p;
        }

        /// <summary>
        /// Uçuş kamerası: tahta kamerasıyla aynı konum ve izdüşüm, ama ekranın tamamına çizer (dokunun ekran dörtgeni, tam ekran
        /// NDC'sine ölçeklenir); yalnız uçan taş katmanı, derinlik temizlenir, ana sahnenin üstünde.
        /// </summary>
        private void EnsureFlyCam()
        {
            if (_flyCam == null)
            {
                var go = new GameObject("Board3DFlyCamera");
                go.transform.SetParent(transform, false);
                _flyCam = go.AddComponent<Camera>();
                _flyCam.clearFlags = CameraClearFlags.Depth;
                _flyCam.cullingMask = 1 << BoardRenderer3D.FlyLayer;
                _flyCam.allowMSAA = true;
                _flyCam.allowHDR = false;
            }
            _flyCam.enabled = true;
            SyncFlyCam();
        }

        private void SyncFlyCam()
        {
            if (_flyCam == null || _mainCam == null || _renderer == null) return;
            var bc = _renderer.BoardCamera;
            _flyCam.depth = _mainCam.depth + 1f;
            _flyCam.targetTexture = _mainCam.targetTexture; // oyunda ekran; yakalamada ana kameranın dokusu
            _flyCam.pixelRect = _mainCam.pixelRect;
            _flyCam.nearClipPlane = bc.nearClipPlane;
            _flyCam.farClipPlane = bc.farClipPlane;
            _flyCam.transform.SetPositionAndRotation(bc.transform.position, bc.transform.rotation);
            float W = Mathf.Max(1f, _mainCam.pixelWidth), H = Mathf.Max(1f, _mainCam.pixelHeight);
            var sm = Matrix4x4.identity;
            sm.m00 = _pix.width / W; sm.m03 = (2f * (_pix.x - _mainCam.pixelRect.x) + _pix.width) / W - 1f;
            sm.m11 = _pix.height / H; sm.m13 = (2f * (_pix.y - _mainCam.pixelRect.y) + _pix.height) / H - 1f;
            _flyCam.projectionMatrix = sm * bc.projectionMatrix;
        }

        /// <summary>Test: animasyonları bitir ve aynala.</summary>
        public void SettleForTest()
        {
            LateUpdate();
            _renderer.CompleteAnimations();
        }

        private void OnDestroy()
        {
            if (_rt != null) { _rt.Release(); Kill(_rt); }
            if (_instance == this) _instance = null;
        }

        private static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        /// <summary>Yakalama: ana kamera çizildikten sonra uçan taşlar (oynatma dışında kamera kendiliğinden çizmez).</summary>
        public static void RenderFlyForCapture()
        {
            if (!IsOn || _instance._flyCam == null || _instance._flying.Count == 0) return;
            _instance.SyncFlyCam();
            _instance._flyCam.Render();
        }

        /// <summary>Kare yakalama: aynala ve tahta kamerasını çiz (animasyonlar bitirilmez).</summary>
        public static void RenderLiveForCapture()
        {
            if (!IsOn) return;
            _instance.LateUpdate();
            if (_instance._rt != null) _instance._renderer.BoardCamera.Render();
        }

        /// <summary>Yakalama (düzenleyici, oynatma dışı): aynala, animasyonları bitir, tahta kamerasını hemen çiz.</summary>
        public static void RenderForCapture()
        {
            if (!IsOn) return;
            _instance.SettleForTest();
            if (_instance._rt != null) _instance._renderer.BoardCamera.Render();
        }
    }
}
