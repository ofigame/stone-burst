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
    public sealed class BoardRenderer3D : MonoBehaviour
    {
        public BoardVisualSettings Settings;
        public Camera BoardCamera { get; private set; }
        public Transform GridRoot { get; private set; }
        public Transform EffectsRoot { get; private set; }
        public Transform ObstaclesRoot { get; private set; }
        public TrayView3D Tray { get; private set; }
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
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int i = r * cols + c;
                _active[i] = active == null || active(r, c);
                var cell = new GameObject($"Cell_{r}_{c}").transform;
                cell.SetParent(GridRoot, false);
                _cellRoots[i] = cell;
                _cells[i] = new List<StoneView3D>(5);
                if (!_active[i]) continue;
                var ls = layers(r, c);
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
            float innerD = _rows * s.CellSizeZ - s.CellGap + 2f * s.TrayPadding;
            Tray.Fit(innerW, innerD, s.TrayRimWidth, s.TrayBaseHeight, s.TrayRimHeight);
            Tray.SetShade(s.TrayShade);
            // Izgara kökü tepsinin iç tabanında.
            GridRoot.localPosition = new Vector3(0f, Tray.FloorY + s.BoardFloorOffset, 0f);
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
                    st[k].SetShade(Shade(k));
                }
            }
            _layoutHash = s.LayoutHash();
        }

        /// <summary>Katman yüksekliğine göre derinlik tonu: taban DepthShadeBottom, DepthShadeLayers-1. katmanda 1.</summary>
        public float Shade(int layer)
        {
            var s = S;
            return Mathf.Lerp(s.DepthShadeBottom, 1f, Mathf.Clamp01(layer / (float)Mathf.Max(1, s.DepthShadeLayers - 1)));
        }

        /// <summary>Izgara kökü uzayında hücre merkezi (X sütun, Z satır; satır 0 arkada).</summary>
        public Vector3 CellLocal(int row, int col)
        {
            var s = S;
            return new Vector3((col - (_cols - 1) * 0.5f) * s.CellSizeX, 0f, ((_rows - 1) * 0.5f - row) * s.CellSizeZ);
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
            if (st.Count > 0)
            {
                var below = st[st.Count - 1];
                below.SetTop(true, S.StoneLayer);
                _anims.Add(new Anim { Stone = below, T = 0f, Pop = false });
            }
            return true;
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
                st[k].SetShade(Shade(k));
            }
        }

        /// <summary>Kamera görüş alanı noktasındaki (0–1) hücre: 3D ışın, yalnız üst taş çarpıştırıcıları.</summary>
        public bool TryPickViewport(Vector2 viewport, out int row, out int col)
        {
            row = col = -1;
            Physics.SyncTransforms();
            var ray = BoardCamera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            if (!Physics.Raycast(ray, out var hit, 200f, 1 << S.StoneLayer)) return false;
            var st = hit.collider.GetComponentInParent<StoneView3D>();
            if (st == null || !st.IsTopLayer) return false;
            row = st.Row; col = st.Column;
            return true;
        }

        /// <summary>Izgara kökü uzayındaki hücre noktası (katman yüksekliği dahil) → kamera görüş alanı (0–1).</summary>
        public Vector2 Viewport(int row, int col, float height)
        {
            var w = GridRoot.TransformPoint(CellLocal(row, col) + new Vector3(0f, height, 0f));
            var v = BoardCamera.WorldToViewportPoint(w);
            return new Vector2(v.x, v.y);
        }

        /// <summary>Animasyonları anında bitirir (yakalama ve test).</summary>
        public void CompleteAnimations()
        {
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
        public void FitCamera()
        {
            var s = S;
            var cam = BoardCamera;
            float el = s.CameraElevation * Mathf.Deg2Rad;
            const float distance = 30f;
            var bounds = WorldBounds();
            var target = bounds.center;
            cam.transform.position = target + new Vector3(0f, Mathf.Sin(el) * distance, -Mathf.Cos(el) * distance);
            cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position, Vector3.up);
            cam.orthographic = true;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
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
            cam.transform.position += cam.transform.right * (cx - wantX) + cam.transform.up * (cy - wantY);
            // Gölge mesafesi kameradan tahtanın arkasına kadar.
            QualitySettings.shadowDistance = distance + bounds.size.magnitude;
            ApplyLights();
            _viewHash = s.ViewHash();
        }

        /// <summary>Tepsi + en yüksek yığın yüksekliğine kadar taşların dünya sınırı.</summary>
        public Bounds WorldBounds()
        {
            var mr = Tray.GetComponentInChildren<MeshRenderer>();
            var b = mr.bounds;
            int max = 0;
            foreach (var c in _cells) if (c != null) max = Mathf.Max(max, c.Count);
            if (_layers != null)
                for (int r = 0; r < _rows; r++) for (int c = 0; c < _cols; c++) if (_active[r * _cols + c]) max = Mathf.Max(max, _layers(r, c).Count);
            var s = S;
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
            SetLayer(Tray.gameObject, S.StoneLayer);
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
            _key.cullingMask = _fill.cullingMask = 1 << s.StoneLayer;
            _key.intensity = s.KeyLightIntensity;
            _key.color = new Color(1f, 0.97f, 0.92f);
            _key.shadowResolution = s.ShadowQuality;
            _key.shadowStrength = s.ShadowStrength;
            RenderSettings.ambientSkyColor = s.AmbientSky;
            RenderSettings.ambientEquatorColor = s.AmbientEquator;
            RenderSettings.ambientGroundColor = s.AmbientGround;
            RenderSettings.reflectionIntensity = s.ReflectionIntensity;
            _key.transform.rotation = Quaternion.Euler(s.KeyLightAngles.x, s.KeyLightAngles.y, 0f);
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
            const int n = 32;
            _env = new Cubemap(n, TextureFormat.RGBA32, true) { name = "Board3DEnv", hideFlags = HideFlags.DontSave };
            Color sky = new Color(0.95f, 0.97f, 1f), horizon = new Color(0.55f, 0.66f, 0.72f), ground = new Color(0.12f, 0.14f, 0.16f);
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
                    c += Color.white * Mathf.Pow(spot, 24f) * 1.2f;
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
            return st;
        }

        private void Despawn(StoneView3D st)
        {
            st.Visual.localScale = new Vector3(S.StoneWidth, S.StoneHeight, S.StoneDepth);
            st.transform.SetParent(_poolRoot, false);
            if (!_pool.TryGetValue(st.Color, out var stack)) _pool[st.Color] = stack = new Stack<StoneView3D>();
            stack.Push(st);
        }

        private void Clear()
        {
            CompleteAnimations();
            foreach (var list in _cells)
                if (list != null) foreach (var st in list) Despawn(st);
            foreach (var t in _cellRoots)
                if (t != null) { if (Application.isPlaying) Destroy(t.gameObject); else DestroyImmediate(t.gameObject); }
            _cells = new List<StoneView3D>[0];
            _cellRoots = new Transform[0];
        }
    }
}
