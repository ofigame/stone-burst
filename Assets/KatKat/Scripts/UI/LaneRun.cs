using System;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>Köprü koşusunda toplanan ek: sırayla sonraki bölümlere birer tane dağıtılır.</summary>
    public enum RunBonus { None = 0, Moves1 = 1, Moves2 = 2, Moves3 = 3, Rocket = 10 }

    /// <summary>
    /// 2026-12-02 köprü koşusu testi (kullanıcı: "karada başlayacak köprüden geçip karadan devam ederek bölüme girecek … bu koşuda
    /// toplanmayı bekleyen hamleler olsun. Roket olabilir. Bunlar ek olacak … kolay kolay alamayacak, bölüm seviyesine göre zorluğu
    /// artacak"; "kazanacağı ekler 7 bölüme yayılsın"). Üç şeritli kısa koşu: kara → köprü → kara → bölüm kapısı (~8–11 sn).
    /// Sağa-sola kaydırma şerit, yukarı kaydırma zıplama. Engele çarpınca yavaşlar, koşu bitmez; ek kaçar. En çok 7 ek, en çok 1 roket.
    /// Ana oyundan bağımsız: dünyadan uzakta (y −5000) kendi kamerası, ışığı ve tuvali; bitince her şeyi siler, sis ve ortam ışığını
    /// geri yükler. Karakter docs/3d/karakter (Resources/LaneRun, eski animasyon; klipler elle örneklenir).
    /// </summary>
    public sealed class LaneRun : MonoBehaviour
    {
        public const int Layer = 30;
        public const float LaneW = 1.45f;
        public const int MaxBonus = 7;
        private const float LandA = 34f, BridgeEnd = 100f, End = 140f; // 2026-12-02: yol ≈1,55 kat uzadı
        private const float JumpV = 8.6f, Gravity = 22f;

        /// <summary>Yakalama: zamanı dışarıdan ilerlet (<see cref="Step"/>).</summary>
        public static bool ManualTime;
        /// <summary>Otomatik oyuncu (yakalama ve test): engelden kaçar, ekleri dener.</summary>
        public bool Auto;
        public bool Finished { get; private set; }
        public readonly List<RunBonus> Collected = new List<RunBonus>();
        public Camera Cam => _cam;
        public Canvas Canvas => _canvas;
        public float Progress => Mathf.Clamp01(_z / End);
        public int Available => _picks.Count;

        private Action<List<RunBonus>> _done;
        private int _level;
        private Transform _world, _runner, _model, _hips;
        private Camera _cam;
        private Light _light;
        private AnimationClip _walk, _run, _victory, _wave;
        private Material _base;
        private readonly Dictionary<Color, Material> _mats = new Dictionary<Color, Material>();
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private float _z, _x, _y, _vy, _speed, _baseSpeed, _stumble, _animT, _stageT, _lean;
        private int _lane;
        private enum Stage { Intro, Run, Finish, Card }
        private Stage _stage;
        private SpriteRenderer _shadow;

        private sealed class Obs { public Transform T; public int Lane; public float Z; public bool Log, Hit; public float HitT; public Vector3 P0; }
        private sealed class Pick { public Transform T; public int Lane; public float Z, Y; public RunBonus Kind; public bool Taken; public float TakeT; public Vector3 P0; }
        private readonly List<Obs> _obs = new List<Obs>();
        private readonly List<Pick> _picks = new List<Pick>();

        private bool _fog0; private Color _fogC0, _amb0; private FogMode _fogM0; private float _fogS0, _fogE0; private UnityEngine.Rendering.AmbientMode _ambM0;

        private Canvas _canvas;
        private RectTransform _ui;
        private Text _title, _sub, _count;
        private Image[] _slots;
        private Image _flash;
        private GameObject _card, _skip;
        private Vector2 _touch0; private bool _touching, _swiped;

        private struct Pal { public Color Sky, Land, Side, Path, Water, Wood, Wood2, Leaf, Leaf2, Trunk, Rock; public string Kind; }

        // ---- Başlat / bitir ------------------------------------------------------------------------

        /// <param name="levelNumber">Koşunun açtığı ilk bölüm (1 tabanlı); zorluk buna göre.</param>
        /// <param name="themeId">coast / garden / desert: mekân rengi ve süsleri.</param>
        public static LaneRun Begin(int levelNumber, string themeId, Action<List<RunBonus>> done)
        {
            var go = new GameObject("LaneRun");
            go.transform.position = new Vector3(0f, -5000f, 0f);
            var r = go.AddComponent<LaneRun>();
            r._done = done;
            r._level = Mathf.Max(1, levelNumber);
            r.Build(themeId);
            return r;
        }

        private void Build(string themeId)
        {
            _world = transform;
            var pal = Palette(themeId);
            SaveRender();
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = pal.Sky;
            RenderSettings.fogStartDistance = 28f;
            RenderSettings.fogEndDistance = 95f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.52f, 0.58f);

            var camGo = new GameObject("RunCam");
            camGo.transform.SetParent(_world, false);
            _cam = camGo.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = pal.Sky;
            _cam.cullingMask = 1 << Layer;
            _cam.depth = 50f;
            _cam.nearClipPlane = 0.2f;
            _cam.farClipPlane = 260f;
            _cam.allowHDR = false;
            _cam.allowMSAA = true;

            var lightGo = new GameObject("RunSun");
            lightGo.transform.SetParent(_world, false);
            lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            _light = lightGo.AddComponent<Light>();
            _light.type = LightType.Directional;
            _light.intensity = 0.9f;
            _light.color = new Color(1f, 0.96f, 0.88f);
            _light.shadows = LightShadows.None;
            _light.cullingMask = 1 << Layer;

            BuildRunner();
            if (_base == null) _base = new Material(Shader.Find("Standard")) { hideFlags = HideFlags.DontSave };
            BuildWorld(pal);
            BuildCourse(pal);
            BuildUi();
            _stage = Stage.Intro;
            _stageT = 0f;
            Step(0f);
        }

        private void SaveRender()
        {
            _fog0 = RenderSettings.fog; _fogC0 = RenderSettings.fogColor; _fogM0 = RenderSettings.fogMode;
            _fogS0 = RenderSettings.fogStartDistance; _fogE0 = RenderSettings.fogEndDistance;
            _amb0 = RenderSettings.ambientLight; _ambM0 = RenderSettings.ambientMode;
        }

        private void RestoreRender()
        {
            RenderSettings.fog = _fog0; RenderSettings.fogColor = _fogC0; RenderSettings.fogMode = _fogM0;
            RenderSettings.fogStartDistance = _fogS0; RenderSettings.fogEndDistance = _fogE0;
            RenderSettings.ambientLight = _amb0; RenderSettings.ambientMode = _ambM0;
        }

        /// <summary>Koşuyu bitirir: sonuç bildirilir, sahne silinir.</summary>
        public void Close()
        {
            if (Finished) return;
            Finished = true;
            RestoreRender();
            var list = new List<RunBonus>(Collected);
            var done = _done;
            _done = null;
            foreach (var o in _owned) if (o != null) Kill(o);
            Kill(gameObject);
            done?.Invoke(list);
        }

        private void OnDestroy() { if (!Finished) RestoreRender(); }

        private static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ---- Mekân ---------------------------------------------------------------------------------

        private static Pal Palette(string id)
        {
            switch (id)
            {
                case "coast":
                    return new Pal { Kind = id, Sky = new Color(0.62f, 0.84f, 0.96f), Land = new Color(0.86f, 0.74f, 0.5f), Side = new Color(0.66f, 0.5f, 0.34f),
                        Path = new Color(0.66f, 0.5f, 0.34f), Water = new Color(0.18f, 0.62f, 0.78f), Wood = new Color(0.62f, 0.44f, 0.27f), Wood2 = new Color(0.52f, 0.36f, 0.21f),
                        Leaf = new Color(0.27f, 0.62f, 0.3f), Leaf2 = new Color(0.35f, 0.72f, 0.33f), Trunk = new Color(0.55f, 0.4f, 0.26f), Rock = new Color(0.66f, 0.64f, 0.6f) };
                case "desert":
                    return new Pal { Kind = id, Sky = new Color(0.98f, 0.84f, 0.64f), Land = new Color(0.86f, 0.64f, 0.4f), Side = new Color(0.66f, 0.44f, 0.26f),
                        Path = new Color(0.62f, 0.42f, 0.26f), Water = new Color(0.2f, 0.55f, 0.66f), Wood = new Color(0.8f, 0.68f, 0.52f), Wood2 = new Color(0.7f, 0.58f, 0.44f),
                        Leaf = new Color(0.36f, 0.6f, 0.3f), Leaf2 = new Color(0.44f, 0.68f, 0.34f), Trunk = new Color(0.55f, 0.4f, 0.26f), Rock = new Color(0.74f, 0.46f, 0.32f) };
                default:
                    return new Pal { Kind = "garden", Sky = new Color(0.7f, 0.88f, 0.98f), Land = new Color(0.45f, 0.72f, 0.33f), Side = new Color(0.52f, 0.36f, 0.22f),
                        Path = new Color(0.66f, 0.52f, 0.36f), Water = new Color(0.25f, 0.56f, 0.82f), Wood = new Color(0.6f, 0.4f, 0.24f), Wood2 = new Color(0.5f, 0.33f, 0.19f),
                        Leaf = new Color(0.25f, 0.58f, 0.26f), Leaf2 = new Color(0.36f, 0.7f, 0.3f), Trunk = new Color(0.45f, 0.31f, 0.2f), Rock = new Color(0.62f, 0.62f, 0.6f) };
            }
        }

        private Material Mat(Color c)
        {
            if (_mats.TryGetValue(c, out var m)) return m;
            m = new Material(_base) { hideFlags = HideFlags.DontSave };
            m.mainTexture = null;
            m.color = c;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.12f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            _mats[c] = m;
            _owned.Add(m);
            return m;
        }

        private Transform Prim(PrimitiveType type, string n, Vector3 pos, Vector3 size, Color c, Transform parent = null, Vector3? euler = null)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = n;
            g.layer = Layer;
            Kill(g.GetComponent<Collider>());
            g.transform.SetParent(parent != null ? parent : _world, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            if (euler.HasValue) g.transform.localRotation = Quaternion.Euler(euler.Value);
            var mr = g.GetComponent<MeshRenderer>();
            mr.sharedMaterial = Mat(c);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return g.transform;
        }

        private Transform Box(string n, Vector3 pos, Vector3 size, Color c, Transform parent = null) => Prim(PrimitiveType.Cube, n, pos, size, c, parent);

        private void BuildWorld(Pal p)
        {
            var rng = new System.Random(_level * 31 + 7);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            Box("Water", new Vector3(0f, -1.7f, 60f), new Vector3(420f, 0.2f, 420f), p.Water);
            // Suda yumuşak açık şeritler (dalga izi).
            for (int i = 0; i < 26; i++)
                Box("Wave", new Vector3(R(-30f, 30f), -1.58f, R(LandA + 2f, BridgeEnd - 2f)), new Vector3(R(1.5f, 4f), 0.02f, 0.18f), Color.Lerp(p.Water, Color.white, 0.35f));
            Land(-30f, LandA, p, true, rng);
            Land(BridgeEnd, End + 60f, p, false, rng);
            // Köprü: tahtalar, kirişler, direkler, korkuluk halatları, sudaki ayaklar.
            float w = LaneW * 3f + 1f;
            int k = 0;
            for (float z = LandA - 0.6f; z < BridgeEnd + 0.6f; z += 0.72f, k++)
                Box("Plank", new Vector3(R(-0.04f, 0.04f), -0.09f, z + 0.36f), new Vector3(w, 0.18f, 0.64f), k % 3 == 0 ? p.Wood2 : p.Wood);
            float len = BridgeEnd - LandA + 1.6f, mid = (LandA + BridgeEnd) * 0.5f;
            foreach (float s in new[] { -1f, 1f })
            {
                Box("Beam", new Vector3(s * (w * 0.5f - 0.1f), -0.32f, mid), new Vector3(0.28f, 0.32f, len), p.Wood2);
                Box("RailTop", new Vector3(s * (w * 0.5f + 0.05f), 1.05f, mid), new Vector3(0.09f, 0.09f, len - 1f), p.Trunk);
                Box("RailMid", new Vector3(s * (w * 0.5f + 0.05f), 0.55f, mid), new Vector3(0.06f, 0.06f, len - 1f), p.Trunk);
                for (float z = LandA; z <= BridgeEnd + 0.01f; z += 4f)
                    Prim(PrimitiveType.Cylinder, "Post", new Vector3(s * (w * 0.5f + 0.05f), 0.55f, z), new Vector3(0.22f, 0.68f, 0.22f), p.Wood2);
                for (float z = LandA + 6f; z < BridgeEnd - 2f; z += 10f)
                    Prim(PrimitiveType.Cylinder, "Pile", new Vector3(s * (w * 0.5f - 0.3f), -1.1f, z), new Vector3(0.36f, 1f, 0.36f), p.Wood2);
            }
            // Uzakta tepeler (sisle yumuşar).
            for (int i = 0; i < 14; i++)
            {
                float hx = R(-90f, 90f), hz = R(End + 50f, End + 120f), hs = R(18f, 40f);
                Prim(PrimitiveType.Sphere, "Hill", new Vector3(hx, -hs * 0.45f, hz), new Vector3(hs * 1.6f, hs, hs * 1.2f), Color.Lerp(p.Land, p.Sky, 0.25f));
            }
            // Bulutlar.
            for (int i = 0; i < 18; i++)
            {
                var c = new Vector3(R(-60f, 60f), R(16f, 30f), R(60f, End + 60f));
                float cs = R(4f, 9f);
                for (int j = 0; j < 3; j++)
                    Prim(PrimitiveType.Sphere, "Cloud", c + new Vector3((j - 1) * cs * 0.7f, j == 1 ? cs * 0.25f : 0f, 0f), new Vector3(cs * 1.3f, cs * 0.75f, cs), Color.Lerp(Color.white, p.Sky, 0.12f));
            }
            // Bölüm kapısı: iki sütun, üst kemer, ışıklı iç.
            float gz = End - 1f;
            foreach (float s in new[] { -1f, 1f })
                Box("GatePillar", new Vector3(s * (LaneW * 1.5f + 0.7f), 1.5f, gz), new Vector3(0.6f, 3f, 0.6f), p.Rock);
            Box("GateTop", new Vector3(0f, 3.15f, gz), new Vector3(LaneW * 3f + 2f, 0.5f, 0.7f), p.Rock);
            Box("GateGlow", new Vector3(0f, 1.45f, gz + 0.1f), new Vector3(LaneW * 3f + 0.8f, 2.9f, 0.05f), new Color(0.55f, 0.95f, 0.92f));
        }

        private void Land(float z0, float z1, Pal p, bool before, System.Random rng)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            float len = z1 - z0, mid = (z0 + z1) * 0.5f;
            Box("Ground", new Vector3(0f, -0.9f, mid), new Vector3(60f, 1.8f, len), p.Land);
            Box("Path", new Vector3(0f, 0.004f, mid), new Vector3(LaneW * 3f + 0.7f, 0.02f, len), p.Path);
            // Yol okunur olsun: kenar bordürü, şerit çizgileri, 2 birimde bir koyu taş bant (hız hissi).
            foreach (float s in new[] { -1f, 1f })
            {
                Box("Curb", new Vector3(s * (LaneW * 1.5f + 0.45f), 0.06f, mid), new Vector3(0.22f, 0.12f, len), p.Side);
                Box("LaneLine", new Vector3(s * LaneW * 0.5f, 0.012f, mid), new Vector3(0.07f, 0.01f, len), Color.Lerp(p.Path, p.Land, 0.6f));
            }
            for (float z = z0 + 0.5f; z < z1 - 0.5f; z += 2f)
                Box("PathBand", new Vector3(0f, 0.01f, z), new Vector3(LaneW * 3f + 0.7f, 0.01f, 0.9f), Color.Lerp(p.Path, Color.black, 0.1f));
            // Köprüye bakan yar (toprak yüz) ve kıyı çimeni.
            float edge = before ? z1 : z0;
            Box("Cliff", new Vector3(0f, -0.95f, edge + (before ? -0.25f : 0.25f)), new Vector3(60.2f, 1.7f, 0.6f), p.Side);
            // Süsler: yolun iki yanında.
            for (float z = z0 + 2f; z < z1 - 1.5f; z += R(2.2f, 3.6f))
            {
                foreach (float s in new[] { -1f, 1f })
                {
                    float x = s * R(LaneW * 1.5f + 1.6f, 13f);
                    float dz = z + R(-0.8f, 0.8f);
                    double roll = rng.NextDouble();
                    if (roll < 0.55) Decor(p, new Vector3(x, 0f, dz), R(0.8f, 1.3f), rng);
                    else if (roll < 0.8) Prim(PrimitiveType.Sphere, "Rock", new Vector3(x, 0.15f, dz), new Vector3(R(0.6f, 1.3f), R(0.4f, 0.8f), R(0.6f, 1.2f)), p.Rock);
                    else Prim(PrimitiveType.Sphere, "Bush", new Vector3(x, 0.25f, dz), new Vector3(R(0.8f, 1.4f), R(0.6f, 0.9f), R(0.8f, 1.3f)), p.Leaf2);
                }
            }
        }

        private void Decor(Pal p, Vector3 at, float s, System.Random rng)
        {
            var root = new GameObject("Decor").transform;
            root.SetParent(_world, false);
            root.localPosition = at;
            root.localScale = Vector3.one * s;
            root.gameObject.layer = Layer;
            switch (p.Kind)
            {
                case "coast": // palmiye
                {
                    float tilt = (float)rng.NextDouble() * 14f - 7f;
                    var trunk = Prim(PrimitiveType.Cylinder, "Palm", new Vector3(0f, 1.6f, 0f), new Vector3(0.22f, 1.6f, 0.22f), p.Trunk, root, new Vector3(0f, 0f, tilt));
                    var top = new Vector3(-Mathf.Sin(tilt * Mathf.Deg2Rad) * 3.2f, 3.2f, 0f);
                    for (int i = 0; i < 6; i++)
                        Prim(PrimitiveType.Cube, "Frond", top + Quaternion.Euler(0f, i * 60f, 0f) * new Vector3(0f, -0.15f, 0.75f), new Vector3(0.5f, 0.06f, 1.6f), i % 2 == 0 ? p.Leaf : p.Leaf2, root, new Vector3(18f, i * 60f, 0f));
                    break;
                }
                case "desert": // kaktüs
                    Prim(PrimitiveType.Capsule, "Cactus", new Vector3(0f, 1f, 0f), new Vector3(0.5f, 1f, 0.5f), p.Leaf, root);
                    Prim(PrimitiveType.Capsule, "Arm", new Vector3(0.42f, 1.2f, 0f), new Vector3(0.3f, 0.45f, 0.3f), p.Leaf2, root);
                    Prim(PrimitiveType.Capsule, "Arm", new Vector3(-0.4f, 0.9f, 0f), new Vector3(0.28f, 0.38f, 0.28f), p.Leaf2, root);
                    break;
                default: // ağaç
                    Prim(PrimitiveType.Cylinder, "Trunk", new Vector3(0f, 0.7f, 0f), new Vector3(0.28f, 0.7f, 0.28f), p.Trunk, root);
                    Prim(PrimitiveType.Sphere, "Crown", new Vector3(0f, 2f, 0f), new Vector3(1.7f, 1.5f, 1.7f), p.Leaf, root);
                    Prim(PrimitiveType.Sphere, "Crown2", new Vector3(0.35f, 2.5f, 0.2f), new Vector3(1.1f, 1f, 1.1f), p.Leaf2, root);
                    break;
            }
        }

        // ---- Koşucu --------------------------------------------------------------------------------

        private void BuildRunner()
        {
            _runner = new GameObject("Runner").transform;
            _runner.SetParent(_world, false);
            _runner.gameObject.layer = Layer;
            var prefab = Res.Load<GameObject>("LaneRun/karakter");
            if (prefab != null)
            {
                var inst = Instantiate(prefab, _runner, false);
                inst.name = "Model";
                _model = inst.transform;
                var anim = inst.GetComponent<Animation>();
                if (anim != null) anim.enabled = false; // klipler elle örneklenir
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                {
                    t.gameObject.layer = Layer;
                    if (_hips == null && t.name.EndsWith("Hips")) _hips = t;
                }
                var tex = Res.Load<Texture2D>("LaneRun/karakter_basecolor");
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    var src = r.sharedMaterial;
                    if (src != null && _base == null) _base = new Material(src) { hideFlags = HideFlags.DontSave };
                    var m = src != null ? new Material(src) { hideFlags = HideFlags.DontSave } : null;
                    if (m != null)
                    {
                        if (tex != null) m.mainTexture = tex;
                        m.color = Color.white;
                        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.2f);
                        r.sharedMaterial = m;
                        _owned.Add(m);
                    }
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
                }
                // Poz verilmiş boy ≈ 0,99 → 1,7 birim.
                _model.localScale = Vector3.one * 1.72f;
                _walk = Clip("Walk");
                _run = Clip("Run");
                _victory = Clip("Victory");
                _wave = Clip("Wave");
            }
            else
            {
                // Model yoksa (yükleme hatası): kapsül yer tutucu.
                var cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Kill(cap.GetComponent<Collider>());
                cap.layer = Layer;
                cap.transform.SetParent(_runner, false);
                cap.transform.localPosition = new Vector3(0f, 0.85f, 0f);
                cap.transform.localScale = new Vector3(0.6f, 0.85f, 0.6f);
                _model = cap.transform;
            }
            // Gölge lekesi.
            var sh = new GameObject("Shadow").AddComponent<SpriteRenderer>();
            sh.gameObject.layer = Layer;
            sh.transform.SetParent(_world, false);
            sh.sprite = FxKit.Glow;
            sh.color = new Color(0f, 0f, 0f, 0.45f);
            sh.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            float k = 1.1f / Mathf.Max(0.001f, FxKit.Glow.bounds.size.x);
            sh.transform.localScale = new Vector3(k, k * 0.8f, 1f);
            _shadow = sh;
        }

        private static AnimationClip Clip(string n)
        {
            var all = Resources.LoadAll<AnimationClip>("LaneRun/karakter@" + n);
            foreach (var c in all) if (!c.name.StartsWith("__preview__")) return c;
            return all.Length > 0 ? all[0] : null;
        }

        private void Pose(AnimationClip clip, float t)
        {
            if (clip == null || _model == null || _hips == null) return;
            clip.SampleAnimation(_model.gameObject, Mathf.Repeat(t, clip.length));
            var lp = _hips.localPosition;
            _hips.localPosition = new Vector3(lp.x * 0.4f, lp.y, 0f); // kök hareketi sabitlenir (yerinde koşu)
        }

        // ---- Parkur --------------------------------------------------------------------------------

        private sealed class Row { public float Z; public bool Log; public bool[] Blocked = new bool[3]; }

        private void BuildCourse(Pal p)
        {
            var rng = new System.Random(_level * 7919 + 17);
            float d = Mathf.Clamp01((_level - 22) / 280f);
            int bridgeNo = Mathf.Max(0, (_level - 22) / 7);
            bool logs = bridgeNo >= 1 || _level < 22;
            _baseSpeed = Mathf.Lerp(8.6f, 12.5f, d);
            float gap = Mathf.Lerp(7.2f, 4.8f, d);
            var rows = new List<Row>();
            for (float z = 13f; z < End - 9f; z += gap * (0.85f + 0.3f * (float)rng.NextDouble()))
            {
                var r = new Row { Z = z };
                if (logs && rng.NextDouble() < Mathf.Lerp(0.25f, 0.42f, d))
                {
                    r.Log = true;
                    bool all = rng.NextDouble() < Mathf.Lerp(0.45f, 0.85f, d);
                    int one = rng.Next(3);
                    for (int l = 0; l < 3; l++) r.Blocked[l] = all || l == one;
                }
                else
                {
                    int n = rng.NextDouble() < Mathf.Lerp(0.2f, 0.65f, d) ? 2 : 1;
                    int a = rng.Next(3);
                    r.Blocked[a] = true;
                    if (n == 2) r.Blocked[(a + 1 + rng.Next(2)) % 3] = true;
                }
                rows.Add(r);
            }
            // Engeller: taş kasası (oyunun taş renklerinde) ya da yatık kütük (zıpla).
            var stoneCols = new[] { new Color(0.93f, 0.35f, 0.42f), new Color(0.3f, 0.66f, 0.95f), new Color(0.98f, 0.78f, 0.25f), new Color(0.55f, 0.82f, 0.36f), new Color(0.68f, 0.45f, 0.9f) };
            foreach (var r in rows)
            {
                if (r.Log)
                {
                    int first = -1, last = -1;
                    for (int l = 0; l < 3; l++) if (r.Blocked[l]) { if (first < 0) first = l; last = l; }
                    float cx = ((first + last) * 0.5f - 1f) * LaneW, w = (last - first + 1) * LaneW - 0.15f;
                    var t = Prim(PrimitiveType.Cylinder, "Log", new Vector3(cx, 0.3f, r.Z), new Vector3(0.6f, w * 0.5f, 0.6f), p.Trunk, null, new Vector3(0f, 0f, 90f));
                    for (int l = first; l <= last; l++) _obs.Add(new Obs { T = t, Lane = l, Z = r.Z, Log = true, P0 = t.localPosition });
                }
                else
                {
                    for (int l = 0; l < 3; l++)
                    {
                        if (!r.Blocked[l]) continue;
                        var col = stoneCols[rng.Next(stoneCols.Length)];
                        var t = Box("Block", new Vector3((l - 1) * LaneW, 0.55f, r.Z), new Vector3(1.05f, 1.1f, 0.9f), col);
                        Box("Cap", new Vector3(0f, 0.52f, 0f), new Vector3(0.86f, 0.08f, 0.86f), Color.Lerp(col, Color.white, 0.45f), t);
                        _obs.Add(new Obs { T = t, Lane = l, Z = r.Z, P0 = t.localPosition });
                    }
                }
            }
            PlacePicks(rows, rng, d);
        }

        /// <summary>7 ek: kolaylar boş şeritte (+1), zorlar engelin hemen arkasında ya da kütüğün üstünde (+2), çok zor +3, bir roket.</summary>
        private void PlacePicks(List<Row> rows, System.Random rng, float d)
        {
            int easy = d < 0.3f ? 3 : d < 0.6f ? 2 : 1;
            bool three = d >= 0.25f;
            var kinds = new List<RunBonus>();
            for (int i = 0; i < easy; i++) kinds.Add(RunBonus.Moves1);
            kinds.Add(RunBonus.Rocket);
            if (three) kinds.Add(RunBonus.Moves3);
            while (kinds.Count < MaxBonus) kinds.Add(RunBonus.Moves2);
            // Dağıt: sırayı karıştır (kolaylar başa yakın kalsın).
            var order = new List<int>();
            for (int i = 0; i < rows.Count; i++) order.Add(i);
            int ki = 0;
            var used = new HashSet<int>();
            // Kolaylar: ilk satırlar arasında, iki satırın da boş bıraktığı şeritte (ya da herhangi boş şeritte).
            for (int i = 0; i < rows.Count - 1 && ki < kinds.Count && kinds[ki] == RunBonus.Moves1; i += 2)
            {
                var a = rows[i]; var b = rows[i + 1];
                int lane = -1;
                for (int l = 0; l < 3 && lane < 0; l++) if (!a.Blocked[l] && !b.Blocked[l]) lane = l;
                if (lane < 0) lane = FreeLane(b, rng);
                AddPick(kinds[ki++], lane, (a.Z + b.Z) * 0.5f, 0.85f);
                used.Add(i);
            }
            // Zorlar: kalan satırlarda, karışık sırayla.
            var rest = new List<int>();
            for (int i = 1; i < rows.Count; i++) if (!used.Contains(i)) rest.Add(i);
            for (int i = rest.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (rest[i], rest[j]) = (rest[j], rest[i]); }
            foreach (int ri in rest)
            {
                if (ki >= kinds.Count) break;
                var r = rows[ri];
                var kind = kinds[ki];
                if (r.Log)
                {
                    // Kütüğün üstünde: zıplarken alınır.
                    int lane = Blocked(r, rng);
                    AddPick(kind, lane, r.Z, 1.75f);
                }
                else
                {
                    // Engelin hemen arkası: son anda şerit değiştir.
                    int lane = Blocked(r, rng);
                    AddPick(kind, lane, r.Z + (kind == RunBonus.Moves3 ? 1.05f : 1.35f), 0.85f);
                }
                ki++;
            }
            // Satır yetmezse kalanlar boş şeritlere.
            for (int i = 0; ki < kinds.Count && i < rows.Count; i++) AddPick(kinds[ki++], FreeLane(rows[i], rng), rows[i].Z + 2.6f, 0.85f);
        }

        private static int FreeLane(Row r, System.Random rng)
        {
            int s = rng.Next(3);
            for (int k = 0; k < 3; k++) { int l = (s + k) % 3; if (!r.Blocked[l]) return l; }
            return 1;
        }

        private static int Blocked(Row r, System.Random rng)
        {
            int s = rng.Next(3);
            for (int k = 0; k < 3; k++) { int l = (s + k) % 3; if (r.Blocked[l]) return l; }
            return 1;
        }

        private void AddPick(RunBonus kind, int lane, float z, float y)
        {
            var root = new GameObject("Pick_" + kind).transform;
            root.SetParent(_world, false);
            root.gameObject.layer = Layer;
            root.localPosition = new Vector3((lane - 1) * LaneW, y, z);
            var glow = new GameObject("Glow").AddComponent<SpriteRenderer>();
            glow.gameObject.layer = Layer;
            glow.transform.SetParent(root, false);
            glow.sprite = FxKit.Glow;
            bool rocket = kind == RunBonus.Rocket;
            glow.color = rocket ? new Color(1f, 0.75f, 0.3f, 0.85f) : new Color(0.45f, 1f, 0.92f, 0.8f);
            float gk = 1.5f / Mathf.Max(0.001f, FxKit.Glow.bounds.size.x);
            glow.transform.localScale = Vector3.one * gk;
            FxKit.MakeAdditive(glow);
            if (rocket)
            {
                var sp = new GameObject("Rocket").AddComponent<SpriteRenderer>();
                sp.gameObject.layer = Layer;
                sp.transform.SetParent(root, false);
                sp.sprite = SpecialArt.For(SpecialKind.RocketRow);
                if (sp.sprite != null) sp.transform.localScale = Vector3.one * (0.95f / Mathf.Max(0.001f, sp.sprite.bounds.size.x));
                sp.sortingOrder = 2;
            }
            else
            {
                var coin = Prim(PrimitiveType.Cylinder, "Coin", Vector3.zero, new Vector3(0.78f, 0.06f, 0.78f), new Color(0.2f, 0.78f, 0.74f), root, new Vector3(90f, 0f, 0f));
                Prim(PrimitiveType.Cylinder, "Rim", new Vector3(0f, -0.2f, 0f), new Vector3(1.12f, 0.6f, 1.12f), new Color(0.98f, 0.86f, 0.4f), coin);
                var label = new GameObject("Label").AddComponent<TMPro.TextMeshPro>();
                label.gameObject.layer = Layer;
                label.transform.SetParent(root, false);
                label.transform.localPosition = new Vector3(0f, 0f, -0.08f);
                label.text = "+" + (int)kind;
                label.fontSize = 4.2f;
                label.fontStyle = TMPro.FontStyles.Bold;
                label.alignment = TMPro.TextAlignmentOptions.Center;
                label.color = Color.white;
                label.outlineWidth = 0.25f;
                label.outlineColor = new Color32(20, 70, 80, 255);
                label.rectTransform.sizeDelta = new Vector2(2f, 1f);
            }
            _picks.Add(new Pick { T = root, Lane = lane, Z = z, Y = y, Kind = kind, P0 = root.localPosition });
        }

        // ---- Arayüz --------------------------------------------------------------------------------

        private void BuildUi()
        {
            var go = new GameObject("RunUi", typeof(RectTransform));
            go.transform.SetParent(_world, false);
            go.layer = 5;
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceCamera;
            _canvas.worldCamera = _cam;
            _canvas.planeDistance = 1f;
            _canvas.sortingOrder = 960;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(HudView.RefWidth, HudView.RefHeight);
            scaler.matchWidthOrHeight = UiAspect.Match;
            go.AddComponent<GraphicRaycaster>();
            _cam.cullingMask |= 1 << 5;
            _ui = UiFactory.Stretch(UiFactory.Rect("Root", go.transform));
            // Alttaki oyun arayüzüne dokunuş geçmesin.
            var block = UiFactory.Image("Block", _ui, null, new Color(0f, 0f, 0f, 0f));
            UiFactory.Stretch(block.rectTransform);

            _flash = UiFactory.Image("Flash", _ui, null, new Color(1f, 0.3f, 0.3f, 0f));
            UiFactory.Stretch(_flash.rectTransform);
            _flash.raycastTarget = false;

            // Üstte 7 ek yuvası ve sayaç.
            _slots = new Image[MaxBonus];
            for (int i = 0; i < MaxBonus; i++)
            {
                var s = Ui1.Pill("Slot" + i, _ui, "button-secondary", 70f);
                s.color = new Color(1f, 1f, 1f, 0.35f);
                UiFactory.Place(s.rectTransform, new Vector2(0.5f, 1f), new Vector2((i - 3) * 96f, -150f), new Vector2(76f, 76f));
                s.raycastTarget = false;
                _slots[i] = s;
            }
            _count = Ui1.Label("Count", _ui, "", 40, Color.white);
            UiFactory.Place(_count.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -220f), new Vector2(900f, 60f));
            _count.outlineWidth = 0.22f; _count.outlineColor = new Color32(20, 50, 70, 255);

            _title = Ui1.Label("Title", _ui, Loc.T("run.title"), 92, Color.white);
            UiFactory.Place(_title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 330f), new Vector2(1000f, 130f));
            _title.outlineWidth = 0.25f; _title.outlineColor = new Color32(20, 50, 70, 255);
            _sub = Ui1.Label("Sub", _ui, Loc.T("run.help"), 44, Color.white);
            UiFactory.Place(_sub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 220f), new Vector2(960f, 140f));
            _sub.outlineWidth = 0.22f; _sub.outlineColor = new Color32(20, 50, 70, 255);
            _sub.textWrappingMode = TMPro.TextWrappingModes.Normal;

            _skip = Ui1.Button("Skip", _ui, Loc.T("run.skip"), false, new Vector2(1f, 0f), new Vector2(-170f, 150f), new Vector2(260f, 110f), Skip, null, 40).gameObject;
            UpdateCount();
        }

        private void UpdateCount()
        {
            int moves = 0, rockets = 0;
            foreach (var b in Collected) { if (b == RunBonus.Rocket) rockets++; else moves += (int)b; }
            for (int i = 0; i < _slots.Length; i++)
            {
                bool on = i < Collected.Count;
                _slots[i].color = on ? (Collected[i] == RunBonus.Rocket ? new Color(1f, 0.72f, 0.28f) : new Color(0.3f, 0.92f, 0.84f)) : new Color(1f, 1f, 1f, 0.35f);
            }
            _count.text = Collected.Count == 0 ? Loc.F("run.count", 0, MaxBonus) : Loc.F("run.count", Collected.Count, MaxBonus) + "   " + BonusText(moves, rockets);
        }

        private static string BonusText(int moves, int rockets)
        {
            var parts = new List<string>();
            if (moves > 0) parts.Add(Loc.F("run.bonus.moves", moves));
            if (rockets > 0) parts.Add(Loc.T("run.bonus.rocket"));
            return string.Join(" · ", parts);
        }

        public static string Describe(RunBonus b) => b == RunBonus.Rocket ? Loc.T("run.bonus.rocket") : Loc.F("run.bonus.moves", (int)b);

        private void ShowCard()
        {
            _stage = Stage.Card;
            _stageT = 0f;
            if (_skip != null) _skip.SetActive(false);
            _card = new GameObject("Card", typeof(RectTransform));
            _card.transform.SetParent(_ui, false);
            UiFactory.Stretch((RectTransform)_card.transform);
            var panel = Ui1.Card("Panel", _card.transform, new Vector2(0.5f, 0f), new Vector2(0f, 470f), new Vector2(900f, 760f));
            var t = Ui1.Label("Head", panel.transform, Loc.T("run.done"), 64, Ui1.Navy);
            UiFactory.Place(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(820f, 90f));
            var lines = new List<string>();
            for (int i = 0; i < Collected.Count; i++) lines.Add(Loc.F("run.slot", i + 1, Describe(Collected[i])));
            string body = Collected.Count == 0 ? Loc.T("run.none") : Loc.F("run.got", Collected.Count) + "\n" + string.Join("\n", lines);
            var b = Ui1.Label("Body", panel.transform, body, 38, Ui1.Navy, false);
            UiFactory.Place(b.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(800f, 460f));
            b.textWrappingMode = TMPro.TextWrappingModes.Normal;
            Ui1.Button("Enter", panel.transform, Loc.T("run.enter"), true, new Vector2(0.5f, 0f), new Vector2(0f, 100f), new Vector2(560f, 120f), Close);
        }

        private void Skip()
        {
            Collected.Clear();
            Close();
        }

        // ---- Akış ----------------------------------------------------------------------------------

        private void Update()
        {
            if (!ManualTime && !Finished) Step(Mathf.Min(0.05f, Time.unscaledDeltaTime));
        }

        /// <summary>Bir adım (sn). Yakalama ve testler doğrudan çağırır.</summary>
        public void Step(float dt)
        {
            if (Finished) return;
            _stageT += dt;
            switch (_stage)
            {
                case Stage.Intro:
                    _animT += dt;
                    Pose(_wave != null ? _wave : _walk, _animT);
                    _title.gameObject.SetActive(true);
                    _sub.gameObject.SetActive(true);
                    if (_stageT > 1.6f) { _title.text = Loc.T("run.go"); }
                    if (_stageT > 2.1f) { _stage = Stage.Run; _stageT = 0f; _title.gameObject.SetActive(false); _sub.gameObject.SetActive(false); _animT = 0f; }
                    break;
                case Stage.Run:
                    RunStep(dt);
                    break;
                case Stage.Finish:
                {
                    float k = Mathf.Clamp01(1f - _stageT / 0.6f);
                    _z += _baseSpeed * 0.5f * k * dt;
                    if (_stageT < 0.6f) { _animT += dt * k * 2f; Pose(_walk, _animT); }
                    else Pose(_victory != null ? _victory : _walk, _stageT - 0.6f);
                    if (_stageT > (Auto ? 1.2f : 1.5f)) ShowCard();
                    break;
                }
                case Stage.Card:
                    Pose(_victory != null ? _victory : _walk, _stageT + 0.9f);
                    if (Auto && _stageT > 0.6f) { Close(); return; }
                    break;
            }
            if (Finished) return;
            Place();
            TickPicks(dt);
            TickObs(dt);
            if (_flash != null) { var c = _flash.color; c.a = Mathf.Max(0f, c.a - dt * 1.6f); _flash.color = c; }
        }

        private void RunStep(float dt)
        {
            if (Auto) AutoSteer(); else ReadInput();
            _stumble = Mathf.Max(0f, _stumble - dt * 1.3f);
            _speed = _baseSpeed * (1f - 0.6f * _stumble) * Mathf.Clamp01(0.4f + _stageT * 1.5f);
            _z += _speed * dt;
            float tx = (_lane - 1) * LaneW;
            float prev = _x;
            _x = Mathf.MoveTowards(_x, tx, dt * 10f);
            _lean = Mathf.Lerp(_lean, (_x - prev) / Mathf.Max(0.0001f, dt) * -2.2f, 1f - Mathf.Exp(-dt * 12f));
            if (_y > 0f || _vy > 0f)
            {
                _vy -= Gravity * dt;
                _y += _vy * dt;
                if (_y <= 0f) { _y = 0f; _vy = 0f; }
            }
            var rc = _run != null ? _run : _walk;
            if (_y > 0.01f) Pose(rc, rc != null ? rc.length * 0.12f : 0f);
            else { _animT += dt * (_speed / (_run != null ? 7.5f : 4.4f)); Pose(rc, _animT); }
            // Çarpışma.
            foreach (var o in _obs)
            {
                if (o.Hit || Mathf.Abs(o.Z - _z) > 0.55f || Mathf.Abs((o.Lane - 1) * LaneW - _x) > 0.75f) continue;
                if (o.Log && _y > 0.55f) continue;
                o.Hit = true;
                foreach (var q in _obs) if (q.T == o.T) q.Hit = true; // kütük tek parça
                _stumble = 1f;
                if (_flash != null) _flash.color = new Color(1f, 0.3f, 0.3f, 0.35f);
                KatKat.Game.Haptics.Light();
            }
            foreach (var p in _picks)
            {
                if (p.Taken || Mathf.Abs(p.Z - _z) > 0.7f || Mathf.Abs((p.Lane - 1) * LaneW - _x) > 0.8f) continue;
                if (Mathf.Abs(_y + 0.9f - p.Y) > 0.95f) continue;
                if (Collected.Count >= MaxBonus) continue;
                if (p.Kind == RunBonus.Rocket && Collected.Contains(RunBonus.Rocket)) continue;
                p.Taken = true;
                p.TakeT = 0f;
                Collected.Add(p.Kind);
                UpdateCount();
                KatKat.Game.Haptics.Light();
            }
            if (_z >= End - 7f) { foreach (var o in _obs) if (o.T != null) o.T.gameObject.SetActive(false); foreach (var q in _picks) if (!q.Taken && q.T != null) q.T.gameObject.SetActive(false); _stage = Stage.Finish; _stageT = 0f; _y = 0f; _vy = 0f; }
        }

        private void ReadInput()
        {
            int dir = 0; bool jump = false;
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) dir = -1;
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) dir = 1;
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.Space)) jump = true;
            bool down = Input.touchCount > 0 || Input.GetMouseButton(0);
            Vector2 pos = Input.touchCount > 0 ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
            if (down && !_touching) { _touching = true; _swiped = false; _touch0 = pos; }
            else if (down && !_swiped)
            {
                var d = pos - _touch0;
                if (d.magnitude > Screen.height * 0.03f)
                {
                    // Kaydırma başına bir hareket (parmak kalkana dek yeni hareket yok).
                    _swiped = true;
                    if (Mathf.Abs(d.x) > Mathf.Abs(d.y)) dir = d.x > 0 ? 1 : -1; else if (d.y > 0) jump = true;
                }
            }
            else if (!down) _touching = false;
            if (dir != 0) _lane = Mathf.Clamp(_lane + dir, 0, 2);
            if (jump && _y <= 0.01f) _vy = JumpV;
        }

        /// <summary>Otomatik oyuncu: önündeki engelden kaçar, ulaşılabilir eki alır (yakalama ve testler).</summary>
        private void AutoSteer()
        {
            Obs ahead = null;
            foreach (var o in _obs) if (o.Z > _z && o.Z - _z < 4.2f && o.Lane == _lane && !o.Hit) { ahead = o; break; }
            if (ahead != null)
            {
                if (ahead.Log) { if (ahead.Z - _z < 2.2f && _y <= 0.01f) _vy = JumpV; }
                else
                {
                    for (int k = 1; k <= 2; k++)
                        foreach (int l in new[] { _lane - k, _lane + k })
                            if (l >= 0 && l <= 2 && !LaneBlocked(l, _z, ahead.Z + 0.6f) && Mathf.Abs(l - _lane) == 1) { _lane = l; return; }
                }
                return;
            }
            Pick best = null;
            foreach (var p in _picks) if (!p.Taken && p.Z > _z + 0.5f && p.Z - _z < 7f) { best = p; break; }
            if (best != null && best.Lane != _lane)
            {
                int l = _lane + Math.Sign(best.Lane - _lane);
                if (!LaneBlocked(l, _z - 0.5f, _z + 2f)) _lane = l;
            }
            if (best != null && best.Y > 1.3f && best.Lane == _lane && best.Z - _z < 2.3f && _y <= 0.01f) _vy = JumpV;
        }

        private bool LaneBlocked(int lane, float z0, float z1)
        {
            foreach (var o in _obs) if (o.Lane == lane && !o.Log && o.Z > z0 - 0.6f && o.Z < z1) return true;
            return false;
        }

        private void Place()
        {
            _runner.localPosition = new Vector3(_x, _y, _z);
            _runner.localRotation = Quaternion.Euler(0f, Mathf.Clamp(_lean, -24f, 24f), 0f);
            if (_shadow != null)
            {
                _shadow.transform.localPosition = new Vector3(_x, 0.03f, _z);
                float s = Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(_y / 2f));
                _shadow.color = new Color(0f, 0f, 0f, 0.42f * s);
            }
            // Kamera: arkadan ve yukarıdan, şeride yarı yarıya uyar; dar ekranda görüş açısı genişler.
            float aspect = Mathf.Max(0.3f, _cam.aspect);
            _cam.fieldOfView = Mathf.Clamp(2f * Mathf.Atan(0.38f / aspect) * Mathf.Rad2Deg, 48f, 80f);
            var camPos = new Vector3(_x * 0.55f, 4.2f + _y * 0.25f, _z - 5.4f);
            var look = new Vector3(_x * 0.55f, 0.5f, _z + 5f);
            if (_stage == Stage.Finish || _stage == Stage.Card)
            {
                // Bitiş: kamera yumuşakça öne döner, karakterin zafer pozu kartın üstünde görünür.
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_stage == Stage.Card ? 1f : _stageT / 1.2f)));
                var front = new Vector3(_x + 0.35f, 1.25f, _z + 3.3f);
                camPos = Vector3.Lerp(camPos, front, k);
                look = Vector3.Lerp(look, new Vector3(_x, 0.2f, _z - 1.2f), k);
            }
            _cam.transform.localPosition = camPos;
            _cam.transform.localRotation = Quaternion.LookRotation(look - camPos);
        }

        private void TickPicks(float dt)
        {
            foreach (var p in _picks)
            {
                if (p.T == null) continue;
                if (!p.Taken)
                {
                    float bob = Mathf.Sin((Time.realtimeSinceStartup + p.Z) * 3f) * 0.08f;
                    p.T.localPosition = p.P0 + new Vector3(0f, bob, 0f);
                    // Billboard: kameraya dön.
                    p.T.localRotation = Quaternion.LookRotation(p.T.localPosition - _cam.transform.localPosition);
                    continue;
                }
                p.TakeT += dt;
                float k = Mathf.Clamp01(p.TakeT / 0.35f);
                p.T.localPosition = Vector3.Lerp(p.P0, new Vector3(_x, _y + 3.2f, _z + 1.5f), k);
                p.T.localScale = Vector3.one * Mathf.Lerp(1.2f, 0.05f, k * k);
                if (k >= 1f) p.T.gameObject.SetActive(false);
            }
        }

        private void TickObs(float dt)
        {
            foreach (var o in _obs)
            {
                // Geçilen engel ön planı kapatmasın: koşucunun 0,9 birim gerisinde kaybolur.
                if (o.T != null && o.Z < _z - 0.9f && _stage == Stage.Run && o.T.gameObject.activeSelf) { o.T.gameObject.SetActive(false); continue; }
                if (!o.Hit || o.T == null || o.Log && o.HitT > 0.6f) continue;
                o.HitT += dt;
                if (o.Log) { o.T.localPosition = o.P0 + new Vector3(0f, -o.HitT * 0.9f, 0f); continue; }
                float side = o.Lane == 0 ? -1f : o.Lane == 2 ? 1f : (o.P0.x >= _x ? 1f : -1f);
                o.T.localPosition = o.P0 + new Vector3(side * o.HitT * 6f, Mathf.Sin(Mathf.Min(1f, o.HitT * 2f) * Mathf.PI) * 0.8f, o.HitT * 2f);
                o.T.localRotation = Quaternion.Euler(o.HitT * 300f, 0f, side * o.HitT * 200f);
            }
        }

        /// <summary>Yakalama: tuvali elle ölçekle (oynatma dışında CanvasScaler çalışmaz).</summary>
        public void ForceCanvas(int w, int h)
        {
            if (_canvas == null) return;
            float s = Mathf.Min(w / HudView.RefWidth, h / HudView.RefHeight);
            _canvas.scaleFactor = s;
            var rt = (RectTransform)_canvas.transform;
            rt.sizeDelta = new Vector2(w / s, h / s);
        }

        /// <summary>Yakalama: belirli ilerlemeye kadar otomatik koş.</summary>
        public void AdvanceTo(float progress, float dt = 1f / 30f)
        {
            int guard = 0;
            while (!Finished && (_stage == Stage.Intro || Progress < progress) && guard++ < 4000) Step(dt);
        }

        public bool InCard => _stage == Stage.Card;
    }
}
