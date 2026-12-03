using System;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;
using K = KatKat.UI.RunItemKind;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>Koşuda toplanan nadir ödül.</summary>
    public enum RunBonus { None = 0, Moves1 = 1, Moves2 = 2, Moves3 = 3, Rocket = 10 }

    /// <summary>
    /// 2026-12-02 bölümler arası 3D şerit koşusu (yalnız Test listesi; kullanıcının ayrıntılı koşu tanımı). Spline yol üzerinde üç
    /// şerit: virajlar, yokuş-iniş, köprü, hendek, rampa ve vadi sıçraması. Sağa-sola kaydır şerit, yukarı zıpla, aşağı kay (havada
    /// aşağı: hızlı iniş). Ana toplanan yıldız; nadir ödül +1 hamle ve roket (sonraki 7 bölüme dağılır, <see cref="RunRewardPlan"/>).
    /// Çarpınca kısa sendeleme ve yavaşlama; suya düşünce ileriden güvenli noktadan devam; toplananlar silinmez; koşu atlanabilir.
    /// Ana oyundan bağımsız: dünyadan uzakta (y −5000) kendi kamerası, ışığı, sesi ve tuvali; bitince her şeyi siler.
    /// </summary>
    public sealed partial class LaneRun : MonoBehaviour
    {
        public const int Layer = 30;
        public const float LaneW = 1.45f;
        public const int MaxBonus = 7;
        private const float Gravity = LaneRunCourses.Gravity, JumpV = LaneRunCourses.JumpV;
        private const float SlideTime = 0.75f, StandTop = 1.65f, SlideTop = 0.85f;
        private const float TerrainW = 26f, Deep = -14f;
        private static float PathHalf => LaneW * 1.5f + 0.35f;

        /// <summary>Yakalama: zamanı dışarıdan ilerlet (<see cref="Step"/>).</summary>
        public static bool ManualTime;
        /// <summary>Oyunun ses ayarı (GameController verir).</summary>
        public static bool SoundOn = true;
        /// <summary>Otomatik oyuncu (yakalama ve test).</summary>
        public bool Auto;
        public bool Finished { get; private set; }
        public readonly List<RunBonus> Collected = new List<RunBonus>();
        public int Stars { get; private set; }
        public int StarsAvailable { get; private set; }
        public int Hits { get; private set; }
        public int Falls { get; private set; }
        public Camera Cam => _cam;
        public Canvas Canvas => _canvas;
        public float Progress => _track == null ? 0f : Mathf.Clamp01(_s / _track.Length);
        public int Available => _picks.FindAll(p => !p.IsStar).Count;
        public float Elapsed { get; private set; }
        public int MovesGot { get { int n = 0; foreach (var b in Collected) if (b != RunBonus.Rocket) n += (int)b; return n; } }
        public int RocketsGot { get { int n = 0; foreach (var b in Collected) if (b == RunBonus.Rocket) n++; return n; } }

        /// <summary>Bitince: (ek hamle, roket, yıldız).</summary>
        private Action<int, int, int> _done;
        private int _level;
        private RunCourse _course;
        private RunTrack _track;
        private Transform _world, _runner, _model, _hips;
        private Renderer[] _runnerRenderers;
        private Camera _cam;
        private Light _light;
        private AudioSource _audio;
        private AnimationClip _walk, _run, _victory, _wave;
        private Material _base, _starMat;
        private Mesh _starMesh;
        private readonly Dictionary<Color, Material> _mats = new Dictionary<Color, Material>();
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private Pal _pal;

        // Koşucu durumu (yolun yerel koordinatında).
        private float _s, _x, _Y, _vy, _speed, _stumble, _animT, _stageT, _lean, _slideT, _inv, _fallT = -1f, _clock, _starComboT;
        private int _lane, _starCombo;
        private bool _air, _bigAir, _queuedSlide;
        private float _xv, _jumpBuf, _coyote, _sq, _sqV, _landT, _gravK = 1f, _airControl = 1f;
        private bool _launch;
        private RunItem? _onRamp;
        private enum Stage { Intro, Run, Finish, Card }
        private Stage _stage;
        private SpriteRenderer _shadow;
        // Kamera.
        private Vector3 _camPos; private Quaternion _camRot; private bool _camInit;
        private float _camYs, _dip, _dipV, _pull, _prep, _camX, _fov;
        private bool _fovInit;

        private sealed class Obs
        {
            public RunItem It; public Transform T, Door; public float X, Y0, Y1, Half = 0.45f;
            public bool Hit, Low, High, Moving; public float HitT; public Vector3 P0; public Quaternion R0;
        }
        private sealed class Pick { public RunItem It; public Transform T; public Vector3 P0; public bool Taken, IsStar; public float TakeT; public RunBonus Kind; public float Spin; }
        private sealed class Fx { public SpriteRenderer R; public Vector3 V; public float Life, T; public float Size; public Color C; public float G; }
        private sealed class UiFly { public RectTransform R; public Vector2 A, B; public float T; public Action Arrive; }
        private readonly List<Obs> _obs = new List<Obs>();
        private readonly List<Pick> _picks = new List<Pick>();
        private readonly List<RunItem> _ramps = new List<RunItem>();
        private readonly List<RunItem> _holes = new List<RunItem>();
        private readonly List<Fx> _fx = new List<Fx>();
        private readonly List<UiFly> _fly = new List<UiFly>();

        private bool _fog0; private Color _fogC0, _amb0; private FogMode _fogM0; private float _fogS0, _fogE0; private UnityEngine.Rendering.AmbientMode _ambM0;

        private Canvas _canvas;
        private RectTransform _ui, _starIcon, _barFill;
        private Text _title, _sub, _starText;
        private Image[] _slots;
        private Text[] _slotText;
        private Image[] _slotRocket;
        private Image _flash;
        private GameObject _card, _skip;
        private Vector2 _touch0; private bool _touching, _swiped;
        private Sprite _starSprite;

        private struct Pal { public Color Sky, Land, Side, Path, Water, Wood, Wood2, Leaf, Leaf2, Trunk, Rock; public string Kind; }

        // ---- Başlat / bitir ------------------------------------------------------------------------

        /// <param name="levelNumber">Koşunun açtığı ilk bölüm (1 tabanlı); zorluk buna göre.</param>
        /// <param name="world">Gezegen 0–8 (<see cref="WorldCount"/>): zemin, gök, süs, köprü ve engel görünümü.</param>
        /// <param name="done">(ek hamle, roket, yıldız)</param>
        public static LaneRun Begin(int levelNumber, int world, Action<int, int, int> done)
        {
            var go = new GameObject("LaneRun");
            go.transform.position = new Vector3(0f, -5000f, 0f);
            var r = go.AddComponent<LaneRun>();
            r._done = done;
            r._level = Mathf.Max(1, levelNumber);
            r.Build(world);
            return r;
        }

        private void Build(int world)
        {
            _world = transform;
            _w = MakeWorld(world);
            _pal = PalFor(_w);
            _course = CourseFor(world);
            _track = new RunTrack(_course.Segs);
            SaveRender();
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = _pal.Sky;
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 150f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.52f, 0.58f);

            var camGo = new GameObject("RunCam");
            camGo.transform.SetParent(_world, false);
            _cam = camGo.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = _pal.Sky;
            _cam.cullingMask = 1 << Layer;
            _cam.depth = 50f;
            _cam.nearClipPlane = 0.2f;
            _cam.farClipPlane = 320f;
            _cam.allowHDR = false;
            _cam.allowMSAA = true;
            _audio = camGo.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;

            var lightGo = new GameObject("RunSun");
            lightGo.transform.SetParent(_world, false);
            lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            _light = lightGo.AddComponent<Light>();
            _light.type = LightType.Directional;
            _light.intensity = 0.92f;
            _light.color = new Color(1f, 0.96f, 0.88f);
            _light.shadows = LightShadows.None;
            _light.cullingMask = 1 << Layer;

            _starSprite = Res.Load<Sprite>("PremiumV4/icons/star");
            if (_starSprite == null) _starSprite = FxKit.Star;

            BuildRunner();
            if (_base == null) _base = new Material(Shader.Find("Standard")) { hideFlags = HideFlags.DontSave };
            SetupLook();
            CollectHoles();
            PrepareTerrain();
            BuildWorld();
            BuildBranches();
            BakeReflection();
            BuildItems();
            BuildUi();
            _speed = _course.Speed;
            _Y = _track.H(0f);
            _lane = 1;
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
            RestoreLook();
        }

        /// <summary>Koşuyu bitirir: sonuç bildirilir, sahne silinir.</summary>
        public void Close()
        {
            if (Finished) return;
            Finished = true;
            RestoreRender();
            int m = MovesGot, r = RocketsGot, st = Stars;
            var done = _done;
            _done = null;
            foreach (var o in _owned) if (o != null) Kill(o);
            Kill(gameObject);
            done?.Invoke(m, r, st);
        }

        private void OnDestroy() { if (!Finished) RestoreRender(); }

        private static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ---- Renk ve ilkel nesneler ----------------------------------------------------------------

        private static Pal Palette(string id)
        {
            switch (id)
            {
                case "coast":
                    return new Pal { Kind = id, Sky = new Color(0.62f, 0.84f, 0.96f), Land = new Color(0.45f, 0.65f, 0.36f), Side = new Color(0.66f, 0.5f, 0.34f),
                        Path = new Color(0.72f, 0.6f, 0.44f), Water = new Color(0.18f, 0.62f, 0.78f), Wood = new Color(0.62f, 0.44f, 0.27f), Wood2 = new Color(0.52f, 0.36f, 0.21f),
                        Leaf = new Color(0.27f, 0.62f, 0.3f), Leaf2 = new Color(0.35f, 0.72f, 0.33f), Trunk = new Color(0.55f, 0.4f, 0.26f), Rock = new Color(0.66f, 0.64f, 0.6f) };
                case "desert":
                    return new Pal { Kind = id, Sky = new Color(0.98f, 0.84f, 0.64f), Land = new Color(0.86f, 0.64f, 0.4f), Side = new Color(0.66f, 0.44f, 0.26f),
                        Path = new Color(0.62f, 0.42f, 0.26f), Water = new Color(0.2f, 0.55f, 0.66f), Wood = new Color(0.8f, 0.68f, 0.52f), Wood2 = new Color(0.7f, 0.58f, 0.44f),
                        Leaf = new Color(0.36f, 0.6f, 0.3f), Leaf2 = new Color(0.44f, 0.68f, 0.34f), Trunk = new Color(0.55f, 0.4f, 0.26f), Rock = new Color(0.74f, 0.46f, 0.32f) };
                default:
                    return new Pal { Kind = "garden", Sky = new Color(0.7f, 0.88f, 0.98f), Land = new Color(0.4f, 0.62f, 0.29f), Side = new Color(0.52f, 0.36f, 0.22f),
                        Path = new Color(0.68f, 0.56f, 0.4f), Water = new Color(0.25f, 0.56f, 0.82f), Wood = new Color(0.6f, 0.4f, 0.24f), Wood2 = new Color(0.5f, 0.33f, 0.19f),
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
            => PrimQ(type, n, pos, size, c, parent, euler.HasValue ? Quaternion.Euler(euler.Value) : Quaternion.identity);

        /// <summary>Ölçüsü meshe işlenmiş (ölçek 1) nesnelerin mantıksal boyutu: çocukları eski birim uzayına göre konumlanır.</summary>
        private readonly Dictionary<Transform, Vector3> _baked = new Dictionary<Transform, Vector3>();

        /// <summary>
        /// 2026-12-03: temel Unity küp/küre/silindiri yerine yordamsal modeller (belge §10, <see cref="RunMeshKit"/>): kutu → gerçek
        /// ölçüde pahlı kutu, silindir → pahlı silindir ya da ada göre gövde, kütük, sütun; kapsül → oluklu kaktüs; küre → ikosfer,
        /// kaya, yumuşak küme. Çağıran kodun ölçü ve konumları aynen geçerli.
        /// </summary>
        private Transform PrimQ(PrimitiveType type, string n, Vector3 pos, Vector3 size, Color c, Transform parent, Quaternion rot)
        {
            if (parent != null && _baked.TryGetValue(parent, out var ps)) { pos = Vector3.Scale(pos, ps); size = Vector3.Scale(size, ps); }
            var mesh = KitMesh(type, n, size, pos, out bool baked);
            GameObject g;
            if (mesh != null)
            {
                g = new GameObject(n);
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                g.AddComponent<MeshRenderer>();
            }
            else
            {
                g = GameObject.CreatePrimitive(type);
                g.name = n;
                Kill(g.GetComponent<Collider>());
            }
            g.layer = Layer;
            g.transform.SetParent(parent != null ? parent : _world, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = rot;
            g.transform.localScale = baked ? Vector3.one : size;
            if (baked) _baked[g.transform] = size;
            var mr = g.GetComponent<MeshRenderer>();
            if (mesh != null && mesh.subMeshCount > 1) mr.sharedMaterials = SubMats(n, c);
            else mr.sharedMaterial = SurfMat(n, c);
            mr.shadowCastingMode = CastsShadow(n) ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = n != "Cloud" && n != "Glow";
            return g.transform;
        }

        private Transform Box(string n, Vector3 pos, Vector3 size, Color c, Transform parent = null) => Prim(PrimitiveType.Cube, n, pos, size, c, parent);

        /// <summary>Boş kök: yol çerçevesinde (s, x) noktasında, yolun yönüne dönük.</summary>
        private Transform Root(string n, float s, float x, float y = 0f)
        {
            var t = new GameObject(n).transform;
            t.SetParent(_world, false);
            t.gameObject.layer = Layer;
            t.localPosition = _track.Point(s, x, y);
            t.localRotation = Quaternion.Euler(0f, _track.Yaw(s), 0f);
            return t;
        }

        // ---- Şerit (ribbon) ağları ----------------------------------------------------------------------

        /// <summary>u0→u1 boyunca a(u)–b(u) kenarlı şerit ağ. Üst yüzde a sol, b sağ (ileri yönde) olmalı. bandLen &gt; 0: iki renkli bantlar.</summary>
        private void Ribbon(string n, float u0, float u1, float du, Func<float, Vector3> a, Func<float, Vector3> b, Color c, bool twoSided = false, float bandLen = 0f, Color band = default,
            Tx tex = Tx.None, float uvs = 0.3f, float gloss = -1f)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt((u1 - u0) / du));
            var verts = new List<Vector3>();
            var uvl = new List<Vector2>();
            var tri0 = new List<int>();
            var tri1 = new List<int>();
            for (int i = 0; i <= steps; i++)
            {
                float u = Mathf.Lerp(u0, u1, i / (float)steps);
                var pa = a(u); var pb = b(u);
                verts.Add(pa); verts.Add(pb);
                uvl.Add(new Vector2(0f, u * uvs)); uvl.Add(new Vector2(Vector3.Distance(pa, pb) * uvs, u * uvs));
            }
            for (int i = 0; i < steps; i++)
            {
                int a0 = i * 2, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
                float um = Mathf.Lerp(u0, u1, (i + 0.5f) / steps);
                var list = bandLen > 0f && Mathf.FloorToInt(um / bandLen) % 2 == 1 ? tri1 : tri0;
                list.Add(a0); list.Add(a1); list.Add(b0);
                list.Add(b0); list.Add(a1); list.Add(b1);
            }
            if (twoSided)
            {
                int off = verts.Count;
                for (int i = 0; i < off; i++) { verts.Add(verts[i]); uvl.Add(uvl[i]); }
                var back = new List<int>();
                for (int i = 0; i < tri0.Count; i += 3) { back.Add(tri0[i] + off); back.Add(tri0[i + 2] + off); back.Add(tri0[i + 1] + off); }
                tri0.AddRange(back);
            }
            var mesh = new Mesh { name = n, hideFlags = HideFlags.DontSave };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvl);
            bool banded = tri1.Count > 0;
            mesh.subMeshCount = banded ? 2 : 1;
            mesh.SetTriangles(tri0, 0);
            if (banded) mesh.SetTriangles(tri1, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            _owned.Add(mesh);
            var go = new GameObject(n);
            go.layer = Layer;
            go.transform.SetParent(_world, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            Material M(Color col) => tex == Tx.None ? (gloss >= 0f ? MatG(col, gloss) : Mat(col)) : MatT(col, tex, gloss >= 0f ? gloss : DefaultGloss(tex));
            mr.sharedMaterials = banded ? new[] { M(c), M(band) } : new[] { M(c) };
            mr.shadowCastingMode = n.StartsWith("Ramp") ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        private static float DefaultGloss(Tx t) => t == Tx.Water ? 0.9f : t == Tx.Metal ? 0.7f : t == Tx.Stone ? 0.24f : t == Tx.Wood ? 0.16f : 0.08f;


        // ---- Dünya ---------------------------------------------------------------------------------

        private void BuildWorld()
        {
            var p = _pal;
            var rng = new System.Random(_level * 31 + 7);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var tr = _track;
            float L = tr.Length;
            var cen = tr.Centroid;
            float waterY = tr.MinY - 7f;
            BuildBelow(cen, waterY, rng);

            // Yüzey koşuları: aynı türden ardışık bölgeler.
            var runs = new List<(float a, float b, RunSurf k)>();
            {
                float a = -30f; RunSurf k = RunSurf.Ground;
                for (float s = 0f; s <= L + 0.01f; s += RunTrack.Ds)
                {
                    var ks = tr.Surf(s);
                    if (ks != k) { runs.Add((a, s, k)); a = s; k = ks; }
                }
                runs.Add((a, L + 40f, k));
            }
            foreach (var r in runs)
            {
                if (r.k == RunSurf.Ground) GroundRun(r.a, r.b, r.a > -29f, r.b < L + 39f);
                else if (r.k == RunSurf.Bridge) { BridgeRun(r.a, r.b); if (_w.Below == Below.Water) River(r.a, r.b, waterY); }
            }

            // Uzak tepeler ve dağlar (yolun çevresinde halka).
            BuildHills(waterY);
            // Bulutlar: yüksekte, seyrek, yumuşak kümeler (uzayda yok).
            for (int i = 0; i < (_w.Sky == SkyKind.Space ? 0 : 14); i++)
            {
                float s = R(0f, L + 60f);
                var c = tr.Point(s, R(-90f, 90f), R(38f, 60f));
                float cs = R(7f, 13f);
                for (int j = 0; j < 4; j++)
                    Prim(PrimitiveType.Sphere, "Cloud", c + new Vector3((j - 1.5f) * cs * 0.6f, (j == 1 || j == 2) ? cs * 0.22f : 0f, R(-1f, 1f) * cs * 0.3f),
                        new Vector3(cs * 1.3f, cs * 0.6f, cs), new Color(0.97f, 0.98f, 1f));
            }
            // Yol kenarı süsleri (yolun başka bir kısmına yakın olanlar atlanır).
            for (float s = -20f; s < L + 30f; s += R(2.6f, 4.2f))
            {
                if (tr.Surf(s) != RunSurf.Ground) continue;
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = side * R(PathHalf + 2.2f, TerrainW - 4f);
                    var at = tr.Point(s, x, GroundY(s, x));
                    if (NearRoad(at, s, PathHalf + 1.6f)) continue;
                    PlaceDec(PickDec(rng), at, R(0.85f, 1.35f), rng);
                }
            }
            Roadside();
            // Bitiş kapısı.
            float gz = L - 6f;
            var gate = Root("FinishGate", gz, 0f);
            foreach (float s in new[] { -1f, 1f })
                Box("Pillar", new Vector3(s * (PathHalf + 0.4f), 1.7f, 0f), new Vector3(0.7f, 3.4f, 0.7f), p.Rock, gate);
            Box("Top", new Vector3(0f, 3.55f, 0f), new Vector3(PathHalf * 2f + 1.6f, 0.55f, 0.8f), p.Rock, gate);
            Box("Glow", new Vector3(0f, 1.6f, 0.05f), new Vector3(PathHalf * 2f + 0.2f, 3.2f, 0.05f), new Color(0.55f, 0.95f, 0.92f), gate);
        }

        private bool NearRoad(Vector3 at, float sNear, float min)
        {
            var tr = _track;
            if (_course.Branches.Count > 0 && NearBranch(at, min)) return true;
            for (float s = Mathf.Max(0f, sNear - 60f); s < Mathf.Min(tr.Length, sNear + 60f); s += 2f)
            {
                if (Mathf.Abs(s - sNear) < 1.5f) continue;
                var c = tr.Center(s);
                float dx = at.x - c.x, dz = at.z - c.z;
                if (dx * dx + dz * dz < min * min) return true;
            }
            return false;
        }

        private void GroundRun(float a, float b, bool capStart, bool capEnd)
        {
            var p = _pal; var tr = _track;
            float h = PathHalf, ds = RunTrack.Ds;
            // Yol: kalın, pahlı bordürlü, parçalı yordamsal mesh (LaneRunRoad).
            RoadChunks(a, b);
            TerrainChunks(a, b);
            var sideTx = _w.Ground == Tx.Cloud ? Tx.Cloud : _w.Style == Style.Space ? Tx.Rock : _w.Style == Style.City ? Tx.Stone : Tx.Soil;
            foreach (float side in new[] { -1f, 1f })
            {
                // Çimen yamaç ve dış etek.
                float xb = side * TerrainW;
                Ribbon("Skirt", a, b, ds * 2f, s => tr.Point(s, xb, GroundY(s, xb)), s => tr.Point(s, xb, Deep), p.Side, true, tex: sideTx, uvs: 0.16f);
            }
            // Uçurum yüzleri (köprü, hendek ve vadi kenarı).
            if (capStart) Cap(a + 0.01f, false);
            if (capEnd) Cap(b - 0.01f, true);
        }

        /// <param name="forward">true: yüz ileri bakar (boşluğun başı); false: geriye, gelen koşucuya (boşluğun sonu).</param>
        private void Cap(float s, bool forward)
        {
            var tr = _track;
            Func<float, Vector3> top = x => tr.Point(s, x, Mathf.Abs(x) <= PathHalf ? 0.012f : GroundY(s, x));
            Func<float, Vector3> bottom = x => tr.Point(s, x, Deep);
            var cliffTx = _w.Ground == Tx.Cloud ? Tx.Cloud : _w.Style == Style.Space ? Tx.Rock : _w.Style == Style.City ? Tx.Stone : Tx.Soil;
            if (forward) Ribbon("Cliff", -TerrainW, TerrainW, 1f, bottom, top, _pal.Side, tex: cliffTx, uvs: 0.16f);
            else Ribbon("Cliff", -TerrainW, TerrainW, 1f, top, bottom, _pal.Side, tex: cliffTx, uvs: 0.16f);
        }

        private bool HoleAt(int lane, float s)
        {
            foreach (var h in _holes) if (h.Lane == lane && s >= h.S && s <= h.S + h.Len) return true;
            return false;
        }

        private void BridgeRun(float a, float b)
        {
            var p = _pal; var tr = _track;
            float edge = LaneW * 1.5f;
            int k = 0;
            for (float z = a - 0.3f; z < b + 0.3f; z += 0.72f, k++)
            {
                float zc = z + 0.32f;
                var rot = Quaternion.Euler(0f, tr.Yaw(zc), 0f);
                for (int l = 0; l < 3; l++)
                {
                    if (HoleAt(l, zc)) continue;
                    int tone = (k * 7 + l * 3) % 5;
                    var col = tone == 0 ? p.Wood2 : tone == 3 ? Color.Lerp(p.Wood, p.Wood2, 0.5f) : tone == 4 ? Color.Lerp(p.Wood, Color.white, 0.08f) : p.Wood;
                    PrimQ(PrimitiveType.Cube, "Plank", tr.Point(zc, (l - 1) * LaneW, -0.09f), new Vector3(LaneW + 0.02f, 0.18f, 0.64f), col, null, rot);
                }
                foreach (float side in new[] { -1f, 1f })
                    PrimQ(PrimitiveType.Cube, "Edge", tr.Point(zc, side * (edge + 0.3f), -0.08f), new Vector3(0.6f, 0.2f, 0.7f), p.Wood2, null, rot);
            }
            // Kırık tahta uçları: eksik bölgenin iki ucunda sivri kırıklar.
            foreach (var hl in _holes)
            {
                if (hl.S < a || hl.S > b) continue;
                foreach (float e in new[] { hl.S, hl.S + hl.Len })
                    PrimQ(PrimitiveType.Cube, "Splinter", tr.Point(e, (hl.Lane - 1) * LaneW, -0.05f), new Vector3(LaneW * 0.9f, 0.12f, 0.25f), p.Wood2, null, Quaternion.Euler(12f, tr.Yaw(e), 4f));
            }
            // Direkler, korkuluk, kirişler, sudaki ayaklar.
            float px = edge + 0.62f;
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3? prevTop = null, prevMid = null, prevBeam = null;
                for (float z = a; z <= b + 0.01f; z += 4f)
                {
                    var top = tr.Point(z, side * px, 1.05f);
                    var mid = tr.Point(z, side * px, 0.55f);
                    var beam = tr.Point(z, side * (edge + 0.2f), -0.34f);
                    PrimQ(PrimitiveType.Cylinder, "Post", tr.Point(z, side * px, 0.5f), new Vector3(0.22f, 0.66f, 0.22f), p.Wood2, null, Quaternion.identity);
                    if (prevTop.HasValue)
                    {
                        // Ahşap köprüde halat korkuluk (sarkık), metal köprüde kiriş.
                        if (_w.Bridge == Tx.Metal) { Bar("Rail", prevTop.Value, top, 0.09f, p.Trunk); Bar("Rail", prevMid.Value, mid, 0.06f, p.Trunk); }
                        else { Rope(prevTop.Value, top, 0.14f, 0.045f, Color.Lerp(p.Trunk, new Color(0.85f, 0.72f, 0.5f), 0.55f)); Rope(prevMid.Value, mid, 0.1f, 0.035f, Color.Lerp(p.Trunk, new Color(0.85f, 0.72f, 0.5f), 0.55f)); }
                        Bar("Beam", prevBeam.Value, beam, 0.3f, p.Wood2);
                    }
                    prevTop = top; prevMid = mid; prevBeam = beam;
                }
                for (float z = a + 5f; z < b - 2f; z += 10f)
                {
                    var top = tr.Point(z, side * (edge - 0.1f), -0.3f);
                    float depth = top.y - (tr.MinY - 7f);
                    PrimQ(PrimitiveType.Cylinder, "Pile", top - Vector3.up * depth * 0.5f, new Vector3(0.4f, depth * 0.5f, 0.4f), p.Wood2, null, Quaternion.identity);
                    if (_w.Below == Below.Water) Prim(PrimitiveType.Sphere, "Foam", new Vector3(top.x, tr.MinY - 7f + 0.1f, top.z), new Vector3(1.3f, 0.25f, 1.3f), Color.white);
                }
            }
        }

        private void Bar(string n, Vector3 a, Vector3 b, float thick, Color c)
        {
            var d = b - a;
            if (d.sqrMagnitude < 0.0001f) return;
            PrimQ(PrimitiveType.Cube, n, (a + b) * 0.5f, new Vector3(thick, thick, d.magnitude + thick), c, null, Quaternion.LookRotation(d));
        }

        private void Decor(Vector3 at, float s, System.Random rng)
        {
            var p = _pal;
            var root = new GameObject("Decor").transform;
            root.SetParent(_world, false);
            root.localPosition = at;
            root.localScale = Vector3.one * s;
            root.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
            root.gameObject.layer = Layer;
            switch (p.Kind)
            {
                case "coast":
                {
                    float tilt = (float)rng.NextDouble() * 14f - 7f;
                    Prim(PrimitiveType.Cylinder, "Palm", new Vector3(0f, 1.6f, 0f), new Vector3(0.22f, 1.6f, 0.22f), p.Trunk, root, new Vector3(0f, 0f, tilt));
                    var top = new Vector3(-Mathf.Sin(tilt * Mathf.Deg2Rad) * 3.2f, 3.2f, 0f);
                    for (int i = 0; i < 6; i++)
                        Prim(PrimitiveType.Cube, "Frond", top + Quaternion.Euler(0f, i * 60f, 0f) * new Vector3(0f, -0.15f, 0.75f), new Vector3(0.5f, 0.06f, 1.6f), i % 2 == 0 ? p.Leaf : p.Leaf2, root, new Vector3(18f, i * 60f, 0f));
                    break;
                }
                case "desert":
                    Prim(PrimitiveType.Capsule, "Cactus", new Vector3(0f, 1f, 0f), new Vector3(0.5f, 1f, 0.5f), p.Leaf, root);
                    Prim(PrimitiveType.Capsule, "Arm", new Vector3(0.42f, 1.2f, 0f), new Vector3(0.3f, 0.45f, 0.3f), p.Leaf2, root);
                    Prim(PrimitiveType.Capsule, "Arm", new Vector3(-0.4f, 0.9f, 0f), new Vector3(0.28f, 0.38f, 0.28f), p.Leaf2, root);
                    break;
                default:
                    Tree(root, Vector3.zero, 1f);
                    break;
            }
        }

        // ---- Koşucu --------------------------------------------------------------------------------

        private void BuildRunner()
        {
            _runner = new GameObject("Runner").transform;
            _runner.SetParent(_world, false);
            _runner.gameObject.layer = CharLayer;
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
                    t.gameObject.layer = CharLayer;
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
                        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.4f);
                        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
                        r.sharedMaterial = m;
                        _owned.Add(m);
                    }
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    r.receiveShadows = false;
                    if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
                }
                _model.localScale = Vector3.one * 1.72f;
                _walk = Clip("Walk");
                _run = Clip("Run");
                _victory = Clip("Victory");
                _wave = Clip("Wave");
            }
            else
            {
                var cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Kill(cap.GetComponent<Collider>());
                cap.layer = CharLayer;
                cap.transform.SetParent(_runner, false);
                cap.transform.localPosition = new Vector3(0f, 0.85f, 0f);
                cap.transform.localScale = new Vector3(0.6f, 0.85f, 0.6f);
                _model = cap.transform;
            }
            _runnerRenderers = _runner.GetComponentsInChildren<Renderer>(true);
            var sh = new GameObject("Shadow").AddComponent<SpriteRenderer>();
            sh.gameObject.layer = Layer;
            sh.transform.SetParent(_world, false);
            sh.sprite = FxKit.Glow;
            sh.color = new Color(0f, 0f, 0f, 0.3f);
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
            _hips.localPosition = new Vector3(lp.x * 0.4f, lp.y, 0f); // kök hareketi sabit (yerinde koşu)
        }

        // ---- Parkur öğeleri ------------------------------------------------------------------------

        private static readonly Color[] StoneCols =
        {
            new Color(0.93f, 0.35f, 0.42f), new Color(0.3f, 0.66f, 0.95f), new Color(0.98f, 0.78f, 0.25f), new Color(0.55f, 0.82f, 0.36f), new Color(0.68f, 0.45f, 0.9f),
        };

        private static float LX(int lane) => (lane - 1) * LaneW;

        private void BuildItems()
        {
            // Önce eksik tahtalar ve rampalar (köprü ve yüzey bunlara bakar).
            foreach (var it in _course.Items)
            {
                if (it.Kind == K.Ramp || it.Kind == K.BigRamp) _ramps.Add(it);
            }
            var rng = new System.Random(_level * 7919 + 17);
            int ci = 0;
            foreach (var it in _course.Items)
            {
                switch (it.Kind)
                {
                    case K.Star: case K.Moves: case K.Rocket: AddPick(it); break;
                    case K.Ramp: case K.BigRamp: BuildRamp(it); break;
                    case K.Hole: break;
                    case K.Tree:
                    {
                        PlaceDec(_w.Landmark, _track.Point(it.S, it.Param, GroundY(it.S, it.Param)), 1.35f, rng);
                        break;
                    }
                    case K.BigRock:
                    {
                        var r = Root("BigRock", it.S, it.Param, GroundY(it.S, it.Param));
                        Prim(PrimitiveType.Sphere, "Rock", new Vector3(0f, 1.2f, 0f), new Vector3(6f, 4.6f, 7f), _pal.Rock, r);
                        Prim(PrimitiveType.Sphere, "Rock2", new Vector3(1.6f, 0.6f, 2.4f), new Vector3(3.4f, 2.6f, 3.2f), Color.Lerp(_pal.Rock, Color.black, 0.12f), r);
                        if (_w.Style == Style.Nature) Prim(PrimitiveType.Sphere, "Moss", new Vector3(-0.6f, 3.1f, 0.2f), new Vector3(3f, 1.1f, 3.4f), _pal.Leaf2, r);
                        else Crystals(r, new Vector3(-0.4f, 2.9f, 0.2f), 1.6f, rng, false);
                        break;
                    }
                    case K.Waterfall: if (_w.Below == Below.Water) BuildWaterfall(it); break;
                    default: AddObstacle(it, StoneCols[(ci++ + rng.Next(5)) % StoneCols.Length]); break;
                }
            }
            foreach (var p in _picks) if (p.IsStar) StarsAvailable++;
        }

        /// <summary>Eksik tahtalar köprü kurulmadan önce bilinmeli: Build sırası BuildItems'tan önce delikleri toplar.</summary>
        private void CollectHoles()
        {
            _holes.Clear();
            foreach (var it in _course.Items) if (it.Kind == K.Hole) _holes.Add(it);
        }

        private void AddObstacle(RunItem it, Color col)
        {
            var p = _pal;
            int l0 = it.Lane, l1 = it.Lane2;
            float cx = _course.ItemX(it, LaneW), w = (l1 - l0 + 1) * LaneW - 0.12f;
            var o = new Obs { It = it, X = cx, Y0 = 0f, Y1 = LaneRunCourses.BlockTop };
            var r = Root(it.Kind.ToString(), it.S, cx, _course.ItemBase(it));
            o.T = r;
            switch (it.Kind)
            {
                case K.Block: // üst üste Stone Burst taşları
                    for (int i = 0; i < 2; i++)
                    {
                        var c = StoneCols[(Array.IndexOf(StoneCols, col) + i * 2) % StoneCols.Length];
                        var t = Box("Stone", new Vector3(0f, 0.46f + i * 0.92f, 0f), new Vector3(1.05f, 0.88f, 0.9f), c, r);
                        Box("Cap", new Vector3(0f, 0.52f, 0f), new Vector3(0.86f, 0.08f, 0.86f), Color.Lerp(c, Color.white, 0.45f), t);
                    }
                    break;
                case K.Crate when _w.Style == Style.Space:
                    for (int i = 0; i < 2; i++)
                    {
                        var t = Box("Container", new Vector3(0f, 0.55f + i * 1.06f, 0f), new Vector3(1.1f, 1.02f, 1f), i == 0 ? _w.Wood : Color.Lerp(_w.Wood, _w.Accent, 0.35f), r);
                        Box("Neon", new Vector3(0f, 0.3f, -0.51f), new Vector3(0.9f, 0.06f, 0.02f), _w.Accent, t);
                        for (int k = 0; k < 5; k++)
                            foreach (float z in new[] { -0.51f, 0.51f })
                                Box("Rib", new Vector3(-0.4f + k * 0.2f, -0.05f, z), new Vector3(0.05f, 0.82f, 0.03f), Color.Lerp(_w.Wood, Color.black, 0.15f), t);
                        foreach (float sx in new[] { -0.52f, 0.52f })
                            foreach (float sz in new[] { -0.48f, 0.48f })
                                Box("Rib", new Vector3(sx, 0f, sz), new Vector3(0.07f, 1.02f, 0.07f), Color.Lerp(_w.Wood, Color.white, 0.15f), t);
                    }
                    break;
                case K.Crate:
                    for (int i = 0; i < 2; i++)
                    {
                        var t = Box("Crate", new Vector3(i == 1 ? 0.06f : 0f, 0.55f + i * 1.06f, 0f), new Vector3(1.08f, 1.02f, 1f), p.Wood, r);
                        t.localRotation = Quaternion.Euler(0f, i * 8f, 0f);
                        Box("Band", new Vector3(0f, 0f, 0f), new Vector3(1.04f, 0.16f, 1.04f), p.Wood2, t);
                        Box("BandV", new Vector3(0f, 0f, 0f), new Vector3(0.16f, 1.04f, 1.04f), p.Wood2, t);
                    }
                    break;
                case K.Rock:
                    Prim(PrimitiveType.Sphere, "Boulder", new Vector3(0f, 0.95f, 0f), new Vector3(1.35f, 1.9f, 1.2f), p.Rock, r);
                    Prim(PrimitiveType.Sphere, "Boulder2", new Vector3(0.3f, 0.4f, 0.2f), new Vector3(0.9f, 0.8f, 0.9f), Color.Lerp(p.Rock, Color.black, 0.15f), r);
                    break;
                case K.Column:
                    Prim(PrimitiveType.Cylinder, "Column", new Vector3(0f, 1.3f, 0f), new Vector3(0.85f, 1.3f, 0.85f), Color.Lerp(p.Rock, Color.white, 0.25f), r);
                    Box("Base", new Vector3(0f, 0.12f, 0f), new Vector3(1.15f, 0.24f, 1.15f), p.Rock, r);
                    Box("Capital", new Vector3(0f, 2.62f, 0f), new Vector3(1.15f, 0.26f, 1.15f), p.Rock, r);
                    Prim(PrimitiveType.Sphere, "Vine", new Vector3(0.3f, 1.5f, -0.3f), new Vector3(0.5f, 1.6f, 0.4f), p.Leaf, r);
                    break;
                case K.Mushroom when _w.Style != Style.Nature || _w.Ground != Tx.Grass:
                    if (_w.Style == Style.Space || _w.Style == Style.Cloud) Crystals(r, Vector3.zero, 1.35f, new System.Random(Mathf.RoundToInt(it.S * 10f)), true);
                    else if (_w.Style == Style.City) PlaceDecAt(Dec.Hedge, r, 0.9f, it);
                    else if (_w.Ground == Tx.Sand && _w.Index == 5) PlaceDecAt(Dec.Cactus, r, 1.15f, it);
                    else PlaceDecAt(Dec.Rock, r, 1.4f, it);
                    break;
                case K.Mushroom:
                    Prim(PrimitiveType.Cylinder, "Stem", new Vector3(0f, 0.7f, 0f), new Vector3(0.55f, 0.7f, 0.55f), new Color(0.97f, 0.93f, 0.85f), r);
                    Prim(PrimitiveType.Sphere, "Cap", new Vector3(0f, 1.6f, 0f), new Vector3(1.4f, 0.9f, 1.4f), new Color(0.92f, 0.3f, 0.32f), r);
                    for (int i = 0; i < 5; i++)
                        Prim(PrimitiveType.Sphere, "Dot", new Vector3(Mathf.Cos(i * 1.3f) * 0.45f, 1.92f, Mathf.Sin(i * 1.3f) * 0.45f - 0.1f), Vector3.one * 0.22f, Color.white, r);
                    break;
                case K.Ice:
                    Box("Ice", new Vector3(0f, 0.95f, 0f), new Vector3(1.1f, 1.9f, 0.95f), _w.Index == 0 ? new Color(0.7f, 0.92f, 1f) : Color.Lerp(_w.Accent, Color.white, 0.45f), r);
                    Box("IceCap", new Vector3(0f, 1.92f, 0f), new Vector3(0.9f, 0.1f, 0.8f), Color.white, r);
                    Box("IceCrack", new Vector3(0.1f, 1f, -0.48f), new Vector3(0.06f, 1.2f, 0.02f), Color.white, r).localRotation = Quaternion.Euler(0f, 0f, 20f);
                    break;
                case K.LowWall:
                    o.Y1 = 0.6f; o.Low = true;
                    Box("Wall", new Vector3(0f, 0.27f, 0f), new Vector3(w, 0.55f, 0.5f), Color.Lerp(p.Rock, Color.white, 0.1f), r);
                    for (int i = 0; i < Mathf.RoundToInt(w / 0.7f); i++)
                        Box("Brick", new Vector3(-w * 0.5f + 0.35f + i * 0.7f, 0.57f, 0f), new Vector3(0.6f, 0.08f, 0.54f), Color.Lerp(p.Rock, Color.black, 0.08f), r);
                    break;
                case K.Log when _w.Style != Style.Nature:
                    o.Y1 = 0.6f; o.Low = true;
                    if (_w.Style == Style.Space)
                    {
                        Prim(PrimitiveType.Cylinder, "Pipe", new Vector3(0f, 0.3f, 0f), new Vector3(0.58f, w * 0.5f, 0.58f), _w.Wood, r, new Vector3(0f, 0f, 90f));
                        for (int i = -1; i <= 1; i++) Prim(PrimitiveType.Cylinder, "Neon", new Vector3(i * w * 0.32f, 0.3f, 0f), new Vector3(0.62f, 0.06f, 0.62f), _w.Accent, r, new Vector3(0f, 0f, 90f));
                    }
                    else if (_w.Style == Style.City) Box("Wall", new Vector3(0f, 0.3f, 0f), new Vector3(w, 0.6f, 0.55f), Color.Lerp(_w.Rock, Color.white, 0.2f), r);
                    else Prim(PrimitiveType.Sphere, "Puff", new Vector3(0f, 0.32f, 0f), new Vector3(w, 0.65f, 0.75f), _w.Leaf, r);
                    break;
                case K.Log:
                    o.Y1 = 0.6f; o.Low = true;
                    Prim(PrimitiveType.Cylinder, "Log", new Vector3(0f, 0.3f, 0f), new Vector3(0.6f, w * 0.5f, 0.6f), p.Trunk, r, new Vector3(0f, 0f, 90f));
                    break;
                case K.Arch:
                {
                    o.Y0 = 1.0f; o.Y1 = 3.2f; o.High = true;
                    var stone = Color.Lerp(p.Rock, Color.white, 0.15f);
                    foreach (float s in new[] { -1f, 1f })
                    {
                        Box("ArchPost", new Vector3(s * (w * 0.5f + 0.3f), 1.1f, 0f), new Vector3(0.5f, 2.2f, 0.66f), stone, r);
                        Box("ArchPost", new Vector3(s * (w * 0.5f + 0.3f), 0.12f, 0f), new Vector3(0.66f, 0.24f, 0.8f), Color.Lerp(stone, Color.black, 0.1f), r);
                    }
                    // Eğilerek geçilen kemer: düz alt kiriş (alt açıklık 1,0 m, çarpışma kutusuyla aynı), üstü basık taş kemer.
                    StoneArch(r, w + 0.6f, 0.8f, 1.28f, 0.5f, stone, true, 7);
                    Box("ArchStripe", new Vector3(0f, 1.12f, -0.33f), new Vector3(w + 0.2f, 0.12f, 0.02f), new Color(1f, 0.82f, 0.3f), r);
                    break;
                }
                case K.Branch when _w.Style != Style.Nature:
                {
                    o.Y0 = 1.0f; o.Y1 = 3.2f; o.High = true;
                    float side = cx >= 0f ? 1f : -1f;
                    var c0 = _w.Style == Style.Space ? _w.Wood : _w.Style == Style.City ? Color.Lerp(_w.Rock, Color.white, 0.2f) : _w.Leaf;
                    string nm = _w.Style == Style.Space ? "Pipe" : _w.Style == Style.City ? "GatePost" : "Puff";
                    Box(nm, new Vector3(side * 1.05f, 1.0f, 0f), new Vector3(0.4f, 2.0f, 0.4f), c0, r);
                    if (_w.Style == Style.Cloud) Prim(PrimitiveType.Sphere, "Puff", new Vector3(0f, 1.45f, 0f), new Vector3(2.4f, 0.7f, 1f), c0, r);
                    else Box(nm, new Vector3(side * 0.2f, 1.45f, 0f), new Vector3(1.9f, 0.32f, 0.45f), c0, r);
                    if (_w.Style == Style.Space) Box("Neon", new Vector3(side * 0.2f, 1.28f, -0.23f), new Vector3(1.7f, 0.05f, 0.02f), _w.Accent, r);
                    break;
                }
                case K.Branch:
                    o.Y0 = 1.0f; o.Y1 = 3.2f; o.High = true;
                    Prim(PrimitiveType.Cylinder, "Branch", new Vector3(0.6f, 1.28f, 0f), new Vector3(0.28f, 1.3f, 0.28f), p.Trunk, r, new Vector3(0f, 0f, 84f));
                    Prim(PrimitiveType.Sphere, "Leaves", new Vector3(-0.3f, 1.35f, 0f), new Vector3(1.3f, 0.55f, 0.9f), p.Leaf, r);
                    Prim(PrimitiveType.Sphere, "Leaves2", new Vector3(0.5f, 1.45f, 0.1f), new Vector3(1f, 0.45f, 0.8f), p.Leaf2, r);
                    Tree(Root("BranchTree", it.S, cx + 2.6f, GroundY(it.S, cx + 2.6f)), Vector3.zero, 1.6f);
                    break;
                case K.Mover:
                {
                    o.Moving = true;
                    var t = Box("MoverStone", new Vector3(0f, 0.9f, 0f), new Vector3(1.1f, 1.8f, 0.95f), new Color(1f, 0.55f, 0.2f), r);
                    for (int i = 0; i < 3; i++) Box("Stripe", new Vector3(0f, -0.3f + i * 0.3f, -0.49f), new Vector3(1.0f, 0.1f, 0.02f), new Color(0.25f, 0.2f, 0.2f), t);
                    // Zeminde gidiş yolu (davranışı önceden anlaşılsın).
                    float xa = LX(l0), xb = LX(l1), s0 = it.S;
                    Ribbon("MoverTrack", s0 - 0.55f, s0 + 0.55f, 0.55f, s => _track.Point(s, xa - 0.6f, 0.025f), s => _track.Point(s, xb + 0.6f, 0.025f), new Color(0.98f, 0.72f, 0.35f));
                    r.localPosition = _track.Point(it.S, xa, 0f);
                    break;
                }
                case K.Gate:
                {
                    o.Moving = true;
                    var stone = Color.Lerp(p.Rock, Color.white, 0.1f);
                    var frame = Root("GateFrame", it.S, cx);
                    foreach (float s in new[] { -1f, 1f }) Box("GatePost", new Vector3(s * (LaneW * 0.5f + 0.15f), 1.6f, 0f), new Vector3(0.3f, 3.2f, 0.5f), stone, frame);
                    Box("GateTop", new Vector3(0f, 3.3f, 0f), new Vector3(LaneW + 0.7f, 0.4f, 0.55f), stone, frame);
                    o.Door = Box("Door", new Vector3(0f, 1.15f, 0f), new Vector3(LaneW - 0.1f, 2.3f, 0.3f), new Color(0.55f, 0.42f, 0.36f), r);
                    Box("DoorBand", new Vector3(0f, 0.15f, -0.52f), new Vector3(1.02f, 0.06f, 0.1f), new Color(1f, 0.82f, 0.3f), o.Door);
                    break;
                }
            }
            o.P0 = r.localPosition;
            o.R0 = r.localRotation;
            _obs.Add(o);
            // Zamanlama engellerinde (kapı, hareketli) zeminde uyarı şeridi (belge §12, §15): engelden önce sarı-koyu bantlar.
            if (it.Kind == K.Gate || it.Kind == K.Mover) WarnStripes(it);
        }

        private void WarnStripes(RunItem it)
        {
            float sw = 2.6f;
            var warn = Root("Warn", it.S - sw, _course.ItemX(it, LaneW), _course.ItemBase(it) + 0.012f);
            float w = (it.Lane2 - it.Lane + 1) * LaneW - 0.2f;
            for (int i = 0; i < 6; i++)
            {
                var c = i % 2 == 0 ? new Color(1f, 0.82f, 0.22f) : new Color(0.18f, 0.17f, 0.2f);
                var t = Box("Stripe", new Vector3(0f, 0f, -0.75f + i * 0.3f), new Vector3(w, 0.02f, 0.3f), c, warn);
                t.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void AddPick(RunItem it)
        {
            var root = Root("Pick_" + it.Kind, it.S, _course.ItemX(it, LaneW), it.Y + _course.ItemBase(it));
            var pk = new Pick { It = it, T = root, P0 = root.localPosition, IsStar = it.Kind == K.Star, Spin = it.S * 37f };
            if (it.Kind == K.Star)
            {
                var g = new GameObject("Star");
                g.layer = Layer;
                g.transform.SetParent(root, false);
                g.AddComponent<MeshFilter>().sharedMesh = StarMesh();
                var mr = g.AddComponent<MeshRenderer>();
                mr.sharedMaterial = StarMat();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                g.transform.localScale = Vector3.one * 1.15f;
            }
            else
            {
                bool rocket = it.Kind == K.Rocket;
                // Hamle ödülü: Param = hamle sayısı (0/1 → +1; belge §16: +2 ve +3 nadir, riskli yerlerde).
                int mv = Mathf.Clamp(Mathf.RoundToInt(it.Param), 1, 3);
                pk.Kind = rocket ? RunBonus.Rocket : (RunBonus)mv;
                var glow = new GameObject("Glow").AddComponent<SpriteRenderer>();
                glow.gameObject.layer = Layer;
                glow.transform.SetParent(root, false);
                glow.sprite = FxKit.Glow;
                glow.color = rocket ? new Color(1f, 0.75f, 0.3f, 0.9f) : new Color(0.45f, 1f, 0.92f, 0.85f);
                float gk = 1.7f / Mathf.Max(0.001f, FxKit.Glow.bounds.size.x);
                glow.transform.localScale = Vector3.one * gk;
                FxKit.MakeAdditive(glow);
                // Uzaktan görünen ışık sütunu.
                var beam = new GameObject("Beam").AddComponent<SpriteRenderer>();
                beam.gameObject.layer = Layer;
                beam.transform.SetParent(root, false);
                beam.sprite = FxKit.Glow;
                beam.color = rocket ? new Color(1f, 0.7f, 0.25f, 0.35f) : new Color(0.4f, 1f, 0.9f, 0.3f);
                beam.transform.localPosition = new Vector3(0f, 2.6f, 0.05f);
                beam.transform.localScale = new Vector3(gk * 0.35f, gk * 4.2f, 1f);
                FxKit.MakeAdditive(beam);
                if (rocket)
                {
                    var sp = new GameObject("Rocket").AddComponent<SpriteRenderer>();
                    sp.gameObject.layer = Layer;
                    sp.transform.SetParent(root, false);
                    sp.sprite = SpecialArt.For(SpecialKind.RocketRow);
                    if (sp.sprite != null) sp.transform.localScale = Vector3.one * (1.05f / Mathf.Max(0.001f, sp.sprite.bounds.size.x));
                    sp.sortingOrder = 2;
                }
                else
                {
                    var coinC = mv == 3 ? new Color(0.62f, 0.36f, 0.86f) : mv == 2 ? new Color(0.95f, 0.55f, 0.2f) : new Color(0.2f, 0.78f, 0.74f);
                    float cs = mv == 3 ? 1.12f : mv == 2 ? 1f : 0.82f;
                    var coin = Prim(PrimitiveType.Cylinder, "Coin", Vector3.zero, new Vector3(cs, 0.06f, cs), coinC, root, new Vector3(90f, 0f, 0f));
                    Prim(PrimitiveType.Cylinder, "Rim", new Vector3(0f, -0.2f, 0f), new Vector3(1.12f, 0.6f, 1.12f), new Color(0.98f, 0.86f, 0.4f), coin);
                    var label = new GameObject("Label").AddComponent<TMPro.TextMeshPro>();
                    label.gameObject.layer = Layer;
                    label.transform.SetParent(root, false);
                    label.transform.localPosition = new Vector3(0f, 0f, -0.08f);
                    label.text = "+" + mv;
                    label.fontSize = 4.4f * cs / 0.82f;
                    label.fontStyle = TMPro.FontStyles.Bold;
                    label.alignment = TMPro.TextAlignmentOptions.Center;
                    label.color = Color.white;
                    label.outlineWidth = 0.25f;
                    label.outlineColor = new Color32(20, 70, 80, 255);
                    label.rectTransform.sizeDelta = new Vector2(2f, 1f);
                }
            }
            _picks.Add(pk);
        }

        private Material StarMat()
        {
            if (_starMat != null) return _starMat;
            _starMat = new Material(_base) { hideFlags = HideFlags.DontSave };
            _starMat.mainTexture = null;
            _starMat.color = new Color(1f, 0.82f, 0.22f);
            if (_starMat.HasProperty("_Glossiness")) _starMat.SetFloat("_Glossiness", 0.55f);
            if (_starMat.HasProperty("_Metallic")) _starMat.SetFloat("_Metallic", 0.2f);
            _starMat.EnableKeyword("_EMISSION");
            if (_starMat.HasProperty("_EmissionColor")) _starMat.SetColor("_EmissionColor", new Color(0.45f, 0.32f, 0.05f));
            _owned.Add(_starMat);
            return _starMat;
        }

        /// <summary>Beş kollu kalın yıldız (ön, arka, yanlar).</summary>
        private Mesh StarMesh()
        {
            if (_starMesh != null) return _starMesh;
            const int pts = 5;
            const float ro = 0.34f, ri = 0.15f, th = 0.07f;
            var v = new List<Vector3>();
            var t = new List<int>();
            var ring = new Vector3[pts * 2];
            for (int i = 0; i < pts * 2; i++)
            {
                float a = Mathf.PI * 0.5f + i * Mathf.PI / pts;
                float r = i % 2 == 0 ? ro : ri;
                ring[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
            }
            foreach (float side in new[] { -1f, 1f })
            {
                int c = v.Count;
                v.Add(new Vector3(0f, 0f, side * th * 1.6f)); // ortası kabarık
                for (int i = 0; i < ring.Length; i++) v.Add(ring[i] + new Vector3(0f, 0f, side * th * 0.4f));
                for (int i = 0; i < ring.Length; i++)
                {
                    int a = c + 1 + i, b = c + 1 + (i + 1) % ring.Length;
                    if (side < 0) { t.Add(c); t.Add(a); t.Add(b); } else { t.Add(c); t.Add(b); t.Add(a); }
                }
            }
            for (int i = 0; i < ring.Length; i++)
            {
                int c = v.Count;
                var a = ring[i]; var b = ring[(i + 1) % ring.Length];
                v.Add(a + Vector3.forward * -th * 0.4f); v.Add(b + Vector3.forward * -th * 0.4f);
                v.Add(a + Vector3.forward * th * 0.4f); v.Add(b + Vector3.forward * th * 0.4f);
                t.Add(c); t.Add(c + 2); t.Add(c + 1); t.Add(c + 1); t.Add(c + 2); t.Add(c + 3);
            }
            _starMesh = new Mesh { name = "RunStar", hideFlags = HideFlags.DontSave };
            _starMesh.SetVertices(v);
            _starMesh.SetTriangles(t, 0);
            _starMesh.RecalculateNormals();
            _owned.Add(_starMesh);
            return _starMesh;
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
            var block = UiFactory.Image("Block", _ui, null, new Color(0f, 0f, 0f, 0f));
            UiFactory.Stretch(block.rectTransform);

            _flash = UiFactory.Image("Flash", _ui, null, new Color(1f, 0.3f, 0.3f, 0f));
            UiFactory.Stretch(_flash.rectTransform);
            _flash.raycastTarget = false;

            // İlerleme çubuğu.
            var bar = Ui1.Pill("Bar", _ui, "button-secondary", 34f);
            bar.color = new Color(0.1f, 0.2f, 0.28f, 0.45f);
            UiFactory.Place(bar.rectTransform, new Vector2(0.5f, 1f), new Vector2(110f, -118f), new Vector2(540f, 30f));
            bar.raycastTarget = false;
            var fill = UiFactory.Image("Fill", bar.transform, null, new Color(0.35f, 0.95f, 0.85f));
            fill.raycastTarget = false;
            _barFill = fill.rectTransform;
            _barFill.anchorMin = new Vector2(0f, 0f); _barFill.anchorMax = new Vector2(0f, 1f); _barFill.pivot = new Vector2(0f, 0.5f);
            _barFill.offsetMin = new Vector2(6f, 7f); _barFill.offsetMax = new Vector2(6f, -7f);

            // Yıldız sayacı (solda).
            var si = UiFactory.Image("StarIcon", _ui, _starSprite, Color.white);
            si.preserveAspect = true;
            si.raycastTarget = false;
            UiFactory.Place(si.rectTransform, new Vector2(0f, 1f), new Vector2(90f, -118f), new Vector2(78f, 78f));
            _starIcon = si.rectTransform;
            _starText = Ui1.Label("Stars", _ui, "0", 52, Color.white);
            _starText.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
            UiFactory.Place(_starText.rectTransform, new Vector2(0f, 1f), new Vector2(200f, -118f), new Vector2(130f, 70f));
            _starText.outlineWidth = 0.22f; _starText.outlineColor = new Color32(20, 50, 70, 255);

            // 7 nadir ödül yuvası.
            _slots = new Image[MaxBonus];
            _slotText = new Text[MaxBonus];
            _slotRocket = new Image[MaxBonus];
            for (int i = 0; i < MaxBonus; i++)
            {
                var s = Ui1.Pill("Slot" + i, _ui, "button-secondary", 60f);
                s.color = new Color(1f, 1f, 1f, 0.3f);
                UiFactory.Place(s.rectTransform, new Vector2(0.5f, 1f), new Vector2((i - 3) * 84f, -196f), new Vector2(66f, 66f));
                s.raycastTarget = false;
                _slots[i] = s;
                var t = Ui1.Label("T", s.transform, "", 30, Color.white);
                UiFactory.Stretch(t.rectTransform);
                t.outlineWidth = 0.2f; t.outlineColor = new Color32(20, 50, 70, 255);
                _slotText[i] = t;
                var ri = UiFactory.Image("R", s.transform, SpecialArt.For(SpecialKind.RocketRow), Color.white);
                ri.preserveAspect = true; ri.raycastTarget = false;
                UiFactory.Place(ri.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(52f, 52f));
                ri.gameObject.SetActive(false);
                _slotRocket[i] = ri;
            }

            _title = Ui1.Label("Title", _ui, Loc.T("run.title"), 92, Color.white);
            UiFactory.Place(_title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 330f), new Vector2(1000f, 130f));
            _title.outlineWidth = 0.25f; _title.outlineColor = new Color32(20, 50, 70, 255);
            _sub = Ui1.Label("Sub", _ui, Loc.T("run.help"), 42, Color.white);
            UiFactory.Place(_sub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 190f), new Vector2(960f, 200f));
            _sub.outlineWidth = 0.22f; _sub.outlineColor = new Color32(20, 50, 70, 255);
            _sub.textWrappingMode = TMPro.TextWrappingModes.Normal;

            _skip = Ui1.Button("Skip", _ui, Loc.T("run.skip"), false, new Vector2(1f, 0f), new Vector2(-170f, 150f), new Vector2(260f, 110f), Skip, null, 40).gameObject;
            UpdateHud();
        }

        private void UpdateHud()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                bool on = i < Collected.Count;
                bool rocket = on && Collected[i] == RunBonus.Rocket;
                _slots[i].color = on ? (rocket ? new Color(1f, 0.72f, 0.28f) : new Color(0.3f, 0.92f, 0.84f)) : new Color(1f, 1f, 1f, 0.3f);
                _slotText[i].text = on && !rocket ? "+1" : "";
                _slotRocket[i].gameObject.SetActive(rocket);
            }
            _starText.text = Stars.ToString();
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
            var panel = Ui1.Card("Panel", _card.transform, new Vector2(0.5f, 0f), new Vector2(0f, 500f), new Vector2(960f, 820f));
            var t = Ui1.Label("Head", panel.transform, Loc.T("run.done"), 62, Ui1.Navy);
            UiFactory.Place(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(880f, 90f));
            // Özet: yıldız, ek hamle, roket.
            int m = MovesGot, r = RocketsGot;
            var sum = Ui1.Label("Sum", panel.transform, Loc.F("run.result.stars", Stars) + "    " + Loc.F("run.bonus.moves", m) + "    " + Loc.F("run.result.rockets", r), 40, Ui1.Navy);
            UiFactory.Place(sum.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(900f, 60f));
            var note = Ui1.Label("Note", panel.transform, Loc.T("run.result.teststars"), 28, new Color(0.35f, 0.42f, 0.5f), false);
            UiFactory.Place(note.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -222f), new Vector2(900f, 44f));
            // Sonraki 7 bölüm: hangi bölümde ne var.
            var plan = RunRewardPlan.Make(0, m, r);
            var head = Ui1.Label("PlanHead", panel.transform, Loc.T("run.result.plan"), 34, Ui1.Navy);
            UiFactory.Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -292f), new Vector2(900f, 50f));
            for (int i = 0; i < RunRewardPlan.Levels; i++)
            {
                bool any = plan.moves[i] > 0 || plan.rockets[i] > 0;
                var cell = Ui1.Pill("Lv" + i, panel.transform, any ? "button-primary" : "button-secondary", 120f);
                if (!any) cell.color = new Color(1f, 1f, 1f, 0.55f);
                UiFactory.Place(cell.rectTransform, new Vector2(0.5f, 1f), new Vector2((i - 3) * 124f, -400f), new Vector2(112f, 150f));
                var num = Ui1.Label("N", cell.transform, (_level + i).ToString(), 34, any ? Color.white : Ui1.Navy);
                UiFactory.Place(num.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -32f), new Vector2(110f, 44f));
                var ic = Ui1.Label("I", cell.transform, plan.moves[i] > 0 ? "+" + plan.moves[i] : plan.rockets[i] > 0 ? "" : "–", 36, any ? Color.white : new Color(0.5f, 0.55f, 0.6f));
                UiFactory.Place(ic.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, plan.rockets[i] > 0 ? 84f : 52f), new Vector2(110f, 50f));
                if (plan.rockets[i] > 0)
                {
                    var ri = UiFactory.Image("R", cell.transform, SpecialArt.For(SpecialKind.RocketRow), Color.white);
                    ri.preserveAspect = true; ri.raycastTarget = false;
                    UiFactory.Place(ri.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, plan.moves[i] > 0 ? 38f : 56f), new Vector2(56f, 56f));
                }
            }
            Ui1.Button("Enter", panel.transform, Loc.T("run.enter"), true, new Vector2(0.5f, 0f), new Vector2(0f, 100f), new Vector2(560f, 120f), Close);
        }

        private void Skip()
        {
            Collected.Clear();
            Stars = 0;
            Close();
        }

        // ---- Ses ve dokunuş --------------------------------------------------------------------------

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();

        private void Sfx(string path, float vol = 0.7f, float pitch = 1f)
        {
            if (!SoundOn || _audio == null || !Application.isPlaying) return;
            if (!_clips.TryGetValue(path, out var c)) { c = Resources.Load<AudioClip>(path); _clips[path] = c; }
            if (c == null) return;
            _audio.pitch = pitch;
            _audio.PlayOneShot(c, vol);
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
            _clock += dt;
            switch (_stage)
            {
                case Stage.Intro:
                    _animT += dt;
                    Pose(_wave != null ? _wave : _walk, _animT);
                    if (_stageT > 1.6f) _title.text = Loc.T("run.go");
                    if (_stageT > 2.3f) { _stage = Stage.Run; _stageT = 0f; _title.gameObject.SetActive(false); _sub.gameObject.SetActive(false); _animT = 0f; }
                    break;
                case Stage.Run:
                    Elapsed += dt;
                    RunStep(dt);
                    break;
                case Stage.Finish:
                {
                    float k = Mathf.Clamp01(1f - _stageT / 0.9f);
                    _s += _speed * k * dt;
                    _Y = _track.H(_s);
                    if (_stageT < 0.9f) { _animT += dt * k * 2f; Pose(_run != null ? _run : _walk, _animT); }
                    else Pose(_victory != null ? _victory : _walk, _stageT - 0.9f);
                    if (_stageT > (Auto ? 1.4f : 1.8f)) ShowCard();
                    break;
                }
                case Stage.Card:
                    Pose(_victory != null ? _victory : _walk, _stageT + 0.9f);
                    if (Auto && _stageT > 0.6f) { Close(); return; }
                    break;
            }
            if (Finished) return;
            Place(dt);
            TickPicks(dt);
            TickObs(dt);
            TickFx(dt);
            TickFall(dt);
            TickFly(dt);
            TickLook();
            if (_flash != null) { var c = _flash.color; c.a = Mathf.Max(0f, c.a - dt * 1.6f); _flash.color = c; }
            if (_barFill != null) _barFill.sizeDelta = new Vector2(Mathf.Lerp(0f, 528f, Progress), _barFill.sizeDelta.y);
        }

        /// <summary>Yüzey yüksekliği (rampa dahil) ve sağlam mı (boşluk, eksik tahta).</summary>
        private float Surface(float s, float x, out bool solid, out RunItem? ramp)
        {
            ramp = null;
            // Alternatif güzergâhta: kendi yüzeyi (boşluk, eksik tahta, rampa yok).
            if (_br != null && s >= _br.S0 && s < _br.S1) { solid = true; return _track.H(s) + _br.Rise(s); }
            int lane = Mathf.Clamp(Mathf.RoundToInt(x / LaneW) + 1, 0, 2);
            solid = s > _track.Length || _track.Surf(s) != RunSurf.Gap;
            if (solid && HoleAt(lane, s)) solid = false;
            float h = _track.H(s);
            foreach (var r in _ramps)
            {
                if (lane < r.Lane || lane > r.Lane2 || s < r.S || s > r.S + r.Len) continue;
                h += r.Y * (s - r.S) / r.Len;
                solid = true;
                ramp = r;
            }
            return h;
        }

        private void RunStep(float dt)
        {
            if (_fallT >= 0f) { FallStep(dt); return; }
            if (Auto) AutoSteer(); else ReadInput();
            _stumble = Mathf.Max(0f, _stumble - dt * 1.7f);
            _jumpBuf = Mathf.Max(0f, _jumpBuf - dt);
            _coyote = _air ? Mathf.Max(0f, _coyote - dt) : 0.12f;
            _inv = Mathf.Max(0f, _inv - dt);
            _landT = Mathf.Max(0f, _landT - dt);
            bool wasSliding = _slideT > 0f;
            _slideT = Mathf.Max(0f, _slideT - dt);
            // Belge §7: üst engelin altındayken kayma bitmez (çarpışma yüksekliği eski hâline dönmez).
            if (wasSliding && _slideT <= 0f && !_air && UnderOverhead(_s, _x)) _slideT = OverheadHold;
            float start = Mathf.Clamp01(0.4f + _stageT * 1.2f);
            if (!_air)
            {
                float slope = _track.Slope(_s);
                float target = _course.Speed * Mathf.Lerp(0.95f, 1.07f, Progress) * (1f + Mathf.Clamp(-slope * 0.9f, -0.12f, 0.22f)) * (1f - 0.3f * _stumble) * start;
                _speed = Mathf.MoveTowards(_speed, target, dt * 7f);
            }
            float prevS = _s;
            // Belge §3: hız yüzey boyunca m/sn; yerde eğim (rampa dahil) yatay ilerlemeyi kısaltır, havada yatay hız korunur.
            _s += _speed * dt * (_air ? 1f : RunTrack.HorizK(_track.Slope(_s) + (_onRamp.HasValue ? _onRamp.Value.Y / _onRamp.Value.Len : 0f)));
            // Alternatif güzergâh (belge §21): çatalda o şeritteyse girer, birleşmede ana yola döner.
            if (_br == null) { foreach (var b in _course.Branches) if (prevS < b.S0 && _s >= b.S0 && _lane == b.Lane && !_air) { _br = b; break; } }
            else if (_s >= _br.S1) _br = null;
            if (_br != null && _br.Split(_s)) _lane = _br.Lane;
            float tx = LX(_lane) + (_br != null ? _br.Off(_s) : 0f);
            float prevX = _x;
            // Havada kontrol çarpanı (büyük rampa uçuşunda şerit geçişi biraz daha yavaş).
            if (dt > 0f) _x = Mathf.SmoothDamp(_x, tx, ref _xv, LaneTime / (_air ? _airControl : 1f), 24f, dt);
            if (Mathf.Abs(_x - tx) < 0.004f) { _x = tx; _xv = 0f; }
            _lean = Mathf.Lerp(_lean, (_x - prevX) / Mathf.Max(0.0001f, dt) * -2.2f, 1f - Mathf.Exp(-dt * 12f));

            float surf = Surface(_s, _x, out bool solid, out var ramp);
            if (!_air)
            {
                if (_onRamp.HasValue && ramp == null && prevS <= _onRamp.Value.S + _onRamp.Value.Len + 0.01f && _s > _onRamp.Value.S + _onRamp.Value.Len - 0.01f)
                {
                    // Rampa ucu: fırlat.
                    var r = _onRamp.Value;
                    _air = true; _vy = r.Param; _bigAir = r.Kind == K.BigRamp; _coyote = 0f; _sqV = 3.5f;
                    _launch = true; _gravK = RunRamp.GravityScale(r); _airControl = RunRamp.AirControl(r);
                    if (_bigAir) _speed = Mathf.Max(_speed, Mathf.Max(9.9f, _course.Speed * 1.05f));
                    _Y = _track.H(r.S + r.Len) + r.Y;
                    _slideT = 0f;
                    Sfx("Audio/V17/booster-moves", 0.45f, _bigAir ? 0.8f : 1f);
                }
                else if (!solid) { _air = true; _vy = Mathf.Max(0f, _track.Slope(_s) * _speed); _launch = false; _gravK = 1f; _airControl = 1f; }
                else _Y = surf;
                _onRamp = ramp;
            }
            if (_air)
            {
                _vy -= Gravity * _gravK * dt;
                _Y += _vy * dt;
                if (_vy <= 0f && solid && _Y <= surf && _Y >= surf - 0.7f)
                {
                    bool big = _bigAir || _vy < -11f;
                    _Y = surf; _air = false; _bigAir = false; _onRamp = ramp;
                    _launch = false; _gravK = 1f; _airControl = 1f; _landT = 0.15f;
                    Dust(big ? 14 : 7, big ? 1.4f : 0.9f);
                    _dipV = big ? -2.6f : -1.1f;
                    if (big) KatKat.Game.Haptics.Light();
                    _sqV = big ? -6f : -4f;
                    if (_queuedSlide) { _queuedSlide = false; _slideT = SlideTime; }
                    else if (_jumpBuf > 0f) { _jumpBuf = 0f; Act(0, true, false); }
                }
                else if (_Y < BaseH(_s) - 2.4f) BeginFall();
            }

            // Görünüm.
            var clip = _run != null ? _run : _walk;
            if (_air) Pose(clip, clip != null ? clip.length * (_vy > 0f ? 0.12f : 0.62f) : 0f);
            else { _animT += dt * (_speed / (_run != null ? 7.5f : 4.4f)); Pose(clip, _animT); }

            Collide();
            CollectPicks();
            if (_s >= _track.Length - 14f && !_air)
            {
                foreach (var o in _obs) if (o.T != null && o.It.S > _s) o.T.gameObject.SetActive(false);
                foreach (var p in _picks) if (!p.Taken && p.T != null) p.T.gameObject.SetActive(false);
                _stage = Stage.Finish; _stageT = 0f; _slideT = 0f;
            }
        }

        /// <summary>
        /// 2026-12-03 gezegen parkuru: Yeşil Tepe (1. gezegen) editörde doğrulanıp kaydedilen tohumlu senaryo (varlık yoksa
        /// doğrulanmış yedek tohum); diğer gezegenler, Yeşil Tepe onaylanana kadar (belge §28) eski Yeşil Vadi parkuru.
        /// </summary>
        private RunCourse CourseFor(int world)
        {
            if (world == 0)
            {
                var a = RunCourseAsset.Load("yesil_tepe");
                return a != null ? a.ToCourse(_w.Mirror) : LaneRunScenario.GreenHill(LaneRunScenario.GreenHillSeed, 1, _w.Mirror);
            }
            return LaneRunCourses.GreenValley(_level, _w.Mirror);
        }

        public RunCourse Course => _course;
        /// <summary>Ekran yakalama için: şeridi doğrudan ayarlar (alternatif güzergâha girmek).</summary>
        public void DebugLane(int lane) { _lane = Mathf.Clamp(lane, 0, 2); }
        public int OnTrack => CurTrack;
        public string DebugState => $"s={_s:0.0} x={_x:0.00} şerit={_lane} yol={CurTrack} Y-H={_Y - _track.H(_s):0.00} hava={_air}";

        private float Rel => _Y - BaseH(_s);
        /// <summary>Koşucunun bulunduğu yolun yüksekliği (alternatif güzergâh yükselmesi dahil).</summary>
        private float BaseH(float s) => _track.H(s) + (_br != null ? _br.Rise(s) : 0f);
        /// <summary>Koşucunun bulunduğu yol: 0 ana yol, yoksa güzergâh kimliği.</summary>
        private int CurTrack => _br != null ? _br.Id : 0;
        private RunBranch _br;
        private bool Sliding => _slideT > 0f && !_air;

        /// <summary>Kayma süresi bitince üst engelin altında kalınırsa kaymanın uzatıldığı süre (doğrulayıcı da kullanır).</summary>
        public const float OverheadHold = 0.05f;
        /// <summary>Şerit değiştirme yumuşatma süresi (SmoothDamp; geçiş ≈0,15–0,2 sn).</summary>
        public const float LaneTime = 0.075f;

        /// <summary>Ayakta durulduğunda çarpılacak bir üst engelin (kemer, dal) altında mı (yoldaki konumda).</summary>
        private bool UnderOverhead(float s, float x)
        {
            float rel = Rel;
            foreach (var o in _obs)
            {
                if (!o.High || o.Hit || o.It.Track != CurTrack || Mathf.Abs(o.It.S - s) > o.Half + 0.25f) continue;
                float halfW = o.It.Lane2 > o.It.Lane ? (o.It.Lane2 - o.It.Lane + 1) * LaneW * 0.5f : 0.55f;
                if (Mathf.Abs(o.X - x) > halfW + 0.22f) continue;
                if (rel + StandTop > o.Y0 + 0.02f && rel < o.Y1 - 0.02f) return true;
            }
            return false;
        }

        /// <summary>Hareket durumu (belge §7 durum makinesi): fizik bayraklarından tek, çelişkisiz bir durum.</summary>
        public RunState State
        {
            get
            {
                if (Finished || _stage == Stage.Finish || _stage == Stage.Card) return RunState.Finished;
                if (_fallT >= 0f) return RunState.Falling;
                if (_air) return _vy > 0f ? (_launch ? RunState.RampLaunch : RunState.Jumping) : RunState.Airborne;
                if (_landT > 0f) return RunState.Landing;
                if (Sliding) return RunState.Sliding;
                if (_stumble > 0.55f) return RunState.Stumbling;
                if (_inv > 0f) return RunState.Recovering;
                return RunState.Running;
            }
        }

        private void Collide()
        {
            if (_inv > 0f) return;
            float rel = Rel, top = rel + (Sliding ? SlideTop : StandTop);
            foreach (var o in _obs)
            {
                if (o.Hit || o.It.Track != CurTrack || Mathf.Abs(o.It.S - _s) > o.Half + 0.25f) continue;
                float ox = o.X, y0 = o.Y0, y1 = o.Y1;
                if (o.It.Kind == K.Mover) ox = MoverX(o);
                if (o.It.Kind == K.Gate) { y0 = GateLift(o) * 2.35f; y1 = y0 + 2.3f; }
                float halfW = o.It.Lane2 > o.It.Lane && o.It.Kind != K.Mover ? (o.It.Lane2 - o.It.Lane + 1) * LaneW * 0.5f : 0.55f;
                if (Mathf.Abs(ox - _x) > halfW + 0.22f) continue;
                if (top <= y0 + 0.02f || rel >= y1 - 0.02f) continue;
                Hit(o);
                return;
            }
        }

        private void Hit(Obs o)
        {
            o.Hit = !o.Moving;
            o.HitT = 0f;
            Hits++;
            _stumble = 1f;
            _inv = 0.9f;
            if (_flash != null) _flash.color = new Color(1f, 0.3f, 0.3f, 0.35f);
            KatKat.Game.Haptics.Light();
            Sfx("Audio/Vr1/ice-crack", 0.55f, 0.9f);
            _starCombo = 0;
        }

        private void BeginFall()
        {
            _fallT = 0f;
            Falls++;
            Sfx("Audio/V17/water-splash", 0.7f);
            KatKat.Game.Haptics.Light();
        }

        /// <summary>Düşüş: kısa an, sonra ileride ilk güvenli noktadan devam (toplananlar kalır).</summary>
        private void FallStep(float dt)
        {
            _fallT += dt;
            _vy -= Gravity * dt;
            _Y += _vy * dt;
            _s += _speed * 0.3f * dt;
            if (_fallT < 0.55f) return;
            float s = _s;
            int lane = _lane;
            for (int guard = 0; guard < 400; guard++, s += 0.5f)
            {
                if (_track.Surf(s) == RunSurf.Gap) continue;
                if (!HoleAt(lane, s)) break;
                if (!HoleAt(1, s)) { lane = 1; break; }
            }
            _s = s + 1.5f; _lane = lane; _x = LX(lane); _br = null;
            _Y = _track.H(_s); _vy = 0f; _air = false; _bigAir = false; _onRamp = null;
            _launch = false; _gravK = 1f; _airControl = 1f; _slideT = 0f;
            _speed = _course.Speed * 0.7f;
            _inv = 1.4f;
            _fallT = -1f;
            if (_flash != null) _flash.color = new Color(1f, 1f, 1f, 0.6f);
        }

        private float MoverX(Obs o)
        {
            float ph = Mathf.Repeat(_clock / Mathf.Max(0.5f, o.It.Param) + o.It.Phase, 1f);
            float w = 0.5f - 0.5f * Mathf.Cos(ph * Mathf.PI * 2f);
            return Mathf.Lerp(LX(o.It.Lane), LX(o.It.Lane2), w);
        }

        private float GateLift(Obs o)
        {
            float ph = Mathf.Repeat(_clock / Mathf.Max(0.5f, o.It.Param) + o.It.Phase, 1f);
            return Mathf.Clamp01(Mathf.Min((ph - 0.25f) / 0.12f, (0.95f - ph) / 0.12f));
        }

        private void CollectPicks()
        {
            float center = Rel + (Sliding ? 0.45f : 0.9f);
            foreach (var p in _picks)
            {
                if (p.Taken) continue;
                var it = p.It;
                if (it.Track != CurTrack || Mathf.Abs(it.S - _s) > 0.75f || Mathf.Abs(_course.ItemX(it, LaneW) - _x) > 0.75f) continue;
                if (Mathf.Abs(center - it.Y) > (p.IsStar ? 0.8f : 0.7f)) continue;
                if (!p.IsStar && Collected.Count >= MaxBonus) continue;
                p.Taken = true;
                p.TakeT = 0f;
                p.P0 = p.T.localPosition;
                if (p.IsStar)
                {
                    _starCombo = _clock - _starComboT < 0.7f ? _starCombo + 1 : 0;
                    _starComboT = _clock;
                    Sfx("Audio/V17/star-gain", 0.42f, 1f + Mathf.Min(0.6f, _starCombo * 0.05f));
                    FlyStar(p.T.position);
                }
                else
                {
                    Collected.Add(p.Kind);
                    UpdateHud();
                    KatKat.Game.Haptics.Light();
                    Sfx(p.Kind == RunBonus.Rocket ? "Audio/V17/rocket-sweep" : "Audio/V17/booster-moves", 0.8f);
                    Burst(p.T.localPosition, p.Kind == RunBonus.Rocket ? new Color(1f, 0.7f, 0.3f) : new Color(0.4f, 1f, 0.9f));
                }
            }
        }

        private void ReadInput()
        {
            int dir = 0; bool jump = false, down = false;
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) dir = -1;
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) dir = 1;
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.Space)) jump = true;
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) down = true;
            bool held = Input.touchCount > 0 || Input.GetMouseButton(0);
            Vector2 pos = Input.touchCount > 0 ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
            if (held && !_touching) { _touching = true; _swiped = false; _touch0 = pos; }
            else if (held && !_swiped)
            {
                var d = pos - _touch0;
                if (d.magnitude > Screen.height * 0.028f)
                {
                    _swiped = true;
                    if (Mathf.Abs(d.x) > Mathf.Abs(d.y)) dir = d.x > 0 ? 1 : -1; else if (d.y > 0) jump = true; else down = true;
                }
            }
            else if (!held) _touching = false;
            Act(dir, jump, down);
        }

        private void Act(int dir, bool jump, bool down)
        {
            // Ayrılmış alternatif güzergâhta şerit değiştirilemez (iki yol arasında geçiş yok).
            if (dir != 0 && !(_br != null && _br.Split(_s))) _lane = Mathf.Clamp(_lane + dir, 0, 2);
            if (jump && (!_air || (_coyote > 0f && _vy <= 0.5f)))
            {
                _air = true; _vy = JumpV; _slideT = 0f; _onRamp = null; _coyote = 0f; _jumpBuf = 0f; _sqV = 4f;
                _launch = false; _gravK = 1f; _airControl = 1f;
                Sfx("Audio/V17/ui-button", 0.35f, 1.3f);
            }
            else if (jump) _jumpBuf = 0.16f;
            if (down)
            {
                if (_air) { _vy = Mathf.Min(_vy, -14f); _queuedSlide = true; }
                else { _slideT = SlideTime; Sfx("Audio/V17/ui-button", 0.3f, 0.8f); }
            }
        }

        // ---- Otomatik oyuncu ------------------------------------------------------------------------

        private enum Haz { None, Block, Low, High }

        /// <summary>Şeritte s0'dan sonra ilk engel (eksik tahta ve boşluk dahil).</summary>
        private Haz NextHazard(int lane, float from, float range, out float at)
        {
            at = float.MaxValue; var kind = Haz.None;
            foreach (var o in _obs)
            {
                if (o.Hit || o.It.Track != CurTrack || o.It.S < from || o.It.S > from + range || o.It.S >= at) continue;
                bool inLane = o.It.Kind == K.Mover ? lane >= o.It.Lane && lane <= o.It.Lane2 : lane >= o.It.Lane && lane <= o.It.Lane2;
                if (!inLane) continue;
                at = o.It.S;
                kind = o.Low ? Haz.Low : o.High ? Haz.High : Haz.Block;
            }
            if (_br != null) return kind;
            foreach (var h in _holes)
                if (h.Lane == lane && h.S + h.Len > from && h.S < from + range && h.S < at) { at = Mathf.Max(from, h.S); kind = Haz.Block; }
            for (float s = from; s < from + range && s < at; s += 0.5f)
                if (_track.Surf(s) == RunSurf.Gap && !RampBefore(lane, s)) { at = s; kind = Haz.Low; break; }
            return kind;
        }

        private bool RampBefore(int lane, float s)
        {
            foreach (var r in _ramps) if (lane >= r.Lane && lane <= r.Lane2 && s >= r.S && s - (r.S + r.Len) < 3f) return true;
            return false;
        }

        private bool LaneClear(int lane, float from, float to)
        {
            var k = NextHazard(lane, from, to - from, out _);
            return k != Haz.Block;
        }

        private void AutoSteer()
        {
            float v = Mathf.Max(5f, _speed);
            if (_air)
            {
                // Havada: ulaşılabilir ödüle kay.
                foreach (var p in _picks)
                {
                    if (p.Taken || p.It.S < _s || p.It.S - _s > v * 0.7f) continue;
                    if (p.IsStar && p.It.Lane == _lane) break;
                    if (p.It.Lane != _lane && Mathf.Abs(p.It.Lane - _lane) == 1 && p.It.Y > 1.6f) { _lane = p.It.Lane; break; }
                }
                return;
            }
            var hz = NextHazard(_lane, _s + 0.1f, 16f, out float at);
            float dist = at - _s;
            if (hz == Haz.Block && dist < v * 0.55f + 0.6f)
            {
                int best = -1; float bestFree = -1f;
                foreach (int l in new[] { _lane - 1, _lane + 1 })
                {
                    if (l < 0 || l > 2) continue;
                    if (!LaneClear(l, _s - 0.8f, _s + 1.2f)) continue;
                    var k2 = NextHazard(l, _s - 0.8f, 18f, out float at2);
                    float free = k2 == Haz.Block ? at2 - _s : 99f;
                    if (WantPick(l, 14f)) free += 3f;
                    if (free > bestFree) { bestFree = free; best = l; }
                }
                if (best >= 0) { Act(best - _lane, false, false); return; }
            }
            if (hz == Haz.Low && dist < v * 0.2f + 0.7f && dist > 0.2f) { Act(0, true, false); return; }
            if (hz == Haz.High && dist < v * 0.18f + 0.6f && _slideT <= 0f) { Act(0, false, true); return; }
            // Ödül: ilerideki nadir ödül ya da yıldız şeridine geç (yol açıksa).
            Pick target = null;
            foreach (var p in _picks)
            {
                if (p.Taken || p.It.S < _s + 0.5f || p.It.S - _s > (p.IsStar ? 9f : 26f)) continue;
                if (target == null || (!p.IsStar && target.IsStar) || (p.IsStar == target.IsStar && p.It.S < target.It.S)) target = p;
            }
            if (target != null)
            {
                int l = target.It.Lane;
                if (l != _lane)
                {
                    int step = _lane + Math.Sign(l - _lane);
                    if (LaneClear(step, _s - 0.8f, Mathf.Min(target.It.S, _s + 6f)) && (hz != Haz.Block || dist > 4f)) Act(step - _lane, false, false);
                }
                else if (target.It.Y > 1.7f && !RampBefore(l, target.It.S) && _track.Surf(target.It.S) != RunSurf.Gap)
                {
                    float apex = JumpV / Gravity * v;
                    if (Mathf.Abs(target.It.S - _s - apex) < v * dt0) Act(0, true, false);
                }
            }
        }

        private const float dt0 = 1f / 30f;

        private bool WantPick(int lane, float range)
        {
            foreach (var p in _picks) if (!p.Taken && !p.IsStar && p.It.Lane == lane && p.It.S > _s && p.It.S - _s < range) return true;
            return false;
        }

        // ---- Görüntü -------------------------------------------------------------------------------

        private void Place(float dt)
        {
            var tr = _track;
            float rel = Rel;
            _runner.localPosition = tr.Point(_s, _x, 0f) + Vector3.up * (_Y - tr.H(_s));
            float pitch = _air ? 0f : -Mathf.Atan(tr.Slope(_s)) * Mathf.Rad2Deg * 0.5f;
            _runner.localRotation = Quaternion.Euler(pitch, tr.Yaw(_s) + Mathf.Clamp(_lean, -24f, 24f), 0f);
            // Kayma: geriye yaslanarak alçalır.
            if (_model != null)
            {
                float k = Sliding ? Mathf.Clamp01((SlideTime - _slideT) / 0.08f) * Mathf.Clamp01(_slideT / 0.1f) : 0f;
                float tilt = _air ? Mathf.Clamp(_vy * 1.1f, -9f, 11f) : 0f;
                _sqV += (-_sq * 140f - _sqV * 11f) * dt;
                _sq += _sqV * dt;
                float sq = Mathf.Clamp(_sq * 0.06f, -0.14f, 0.14f);
                _model.localRotation = Quaternion.Euler(-62f * k + tilt, 0f, 0f);
                _model.localPosition = new Vector3(0f, 0.18f * k, -0.25f * k);
                if (_hips != null) _model.localScale = Vector3.one * 1.72f + new Vector3(-sq * 0.6f, sq, -sq * 0.6f) * 1.72f;
            }
            // Dokunulmazlık: yanıp söner.
            bool vis = _inv <= 0f || _fallT >= 0f || Mathf.Repeat(_inv * 10f, 1f) > 0.35f;
            if (_runnerRenderers != null) foreach (var r in _runnerRenderers) if (r != null) r.enabled = vis;
            if (_shadow != null)
            {
                float sh = Surface(_s, _x, out bool solid, out _);
                _shadow.enabled = solid && _fallT < 0f;
                _shadow.transform.localPosition = tr.Point(_s, _x, 0f) + Vector3.up * (sh - tr.H(_s) + 0.04f);
                _shadow.transform.localRotation = Quaternion.Euler(90f, tr.Yaw(_s), 0f);
                float s = Mathf.Lerp(1f, 0.5f, Mathf.Clamp01((_Y - sh) / 3f));
                _shadow.color = new Color(0f, 0f, 0f, 0.26f * s);
            }

            // Kamera (belge §16): yolun yönünde arkadan; ilerideki yol birden çok noktada örneklenir (viraj ve eğim önceden
            // sezilir); yanal hareket azaltılmış ve yumuşatılmış; yokuş aşağı zemine yaklaşmaz; rampaya yaklaşırken sıçrama ve
            // iniş alanını gösterecek kadar geri ve yukarı çekilir; havada tahmini iniş noktasına bakar; inişte küçük çökme.
            _pull = Mathf.MoveTowards(_pull, _bigAir ? 1f : 0f, dt * (_bigAir ? 2.2f : 1.2f));
            _prep = Mathf.MoveTowards(_prep, RampPrep(), dt * 1.6f);
            _dipV += (-_dip * 60f - _dipV * 9f) * dt;
            _dip += _dipV * dt;
            // Alternatif güzergâhta kamera kaymayı tam izler (Pose yanal konumun yarısını alır: x + kayma → şerit/2 + kayma).
            float camSrc = _x + (_br != null ? _br.Off(_s) : 0f);
            _camX = _camInit && dt > 0f ? Mathf.Lerp(_camX, camSrc, 1f - Mathf.Exp(-dt * 5f)) : camSrc;
            float ySrc = _fallT >= 0f ? Mathf.Max(_Y, tr.H(_s) - 1.5f) : _Y;
            _camYs = _camInit ? Mathf.Lerp(_camYs, ySrc, 1f - Mathf.Exp(-dt * (_air ? 3.5f : 9f))) : ySrc;
            var cp = RunCamera.Pose(tr, _s, _camX, _camYs, _speed, _pull, _prep);
            var camPos = cp.Pos + Vector3.up * (_dip * 0.12f);
            var look = cp.Look;
            if (_air && _fallT < 0f && PredictLanding(out float sLand, out float yLand))
            {
                // Havada: iniş alanı görünür kalsın.
                var land = tr.Point(sLand, _camX * 0.45f, 0f);
                land.y = yLand + 0.6f;
                look = Vector3.Lerp(look, land, Mathf.Clamp01((_bigAir ? 0.45f : 0.25f)));
            }
            if (_stage == Stage.Finish || _stage == Stage.Card)
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_stage == Stage.Card ? 1f : _stageT / 1.4f));
                var front = tr.Point(_s + 3.3f, _x + 0.35f, 0f) + Vector3.up * 1.25f;
                var fl = tr.Point(_s - 1.2f, _x, 0f) + Vector3.up * 0.2f;
                camPos = Vector3.Lerp(camPos, front, k);
                look = Vector3.Lerp(look, fl, k);
            }
            var rot = Quaternion.LookRotation(look - camPos) * Quaternion.Euler(0f, 0f, Mathf.Clamp(-_xv * 0.35f, -2.5f, 2.5f));
            if (!_camInit || dt <= 0f) { _camPos = camPos; _camRot = rot; _camInit = true; }
            else
            {
                float a = 1f - Mathf.Exp(-dt * 10f);
                _camPos = Vector3.Lerp(_camPos, camPos, a);
                _camRot = Quaternion.Slerp(_camRot, rot, 1f - Mathf.Exp(-dt * 7f));
            }
            _cam.transform.localPosition = _camPos;
            _cam.transform.localRotation = _camRot;
            float aspect = Mathf.Max(0.3f, _cam.aspect);
            // Dikey ekranda düşey FOV; yatay görüş ≈ 44° (belgedeki 55–65° yatay ekran değeri). Değişim yumuşatılır (sürekli FOV oynaması yok).
            float fov = Mathf.Clamp(2f * Mathf.Atan(0.4f / aspect) * Mathf.Rad2Deg, 50f, 82f) + _pull * 6f + _prep * 2f + Mathf.Clamp(_speed - _course.Speed, -2f, 2f) * 0.6f;
            _fov = _fovInit && dt > 0f ? Mathf.MoveTowards(_fov, fov, dt * 12f) : fov;
            _fovInit = true;
            _cam.fieldOfView = _fov;
        }

        /// <summary>Yaklaşan rampa hazırlığı 0–1 (büyük rampada tam, küçük rampada yarım; yalnız bulunulan şeridi kapsayan rampa).</summary>
        private float RampPrep()
        {
            if (_stage != Stage.Run) return 0f;
            if (_air) return _prep;
            float best = 0f;
            foreach (var r in _ramps)
            {
                float d = r.S - _s;
                if (d < -r.Len || d > 24f) continue;
                if (r.Kind != K.BigRamp && (_lane < r.Lane || _lane > r.Lane2)) continue;
                float k = d <= 4f ? 1f : Mathf.SmoothStep(1f, 0f, (d - 4f) / 20f);
                best = Mathf.Max(best, k * (r.Kind == K.BigRamp ? 1f : 0.5f));
            }
            return best;
        }

        /// <summary>Havadaki koşucunun iniş noktası tahmini (gerçek yüzey yüksekliğiyle, 0,04 sn adım).</summary>
        private bool PredictLanding(out float sLand, out float yLand)
        {
            float s = _s, y = _Y, vy = _vy, v = _speed;
            for (int i = 0; i < 90; i++)
            {
                vy -= Gravity * 0.04f;
                s += v * 0.04f;
                y += vy * 0.04f;
                float surf = Surface(s, _x, out bool solid, out _);
                if (vy <= 0f && solid && y <= surf) { sLand = s; yLand = surf; return true; }
                if (y < _track.H(s) - 3f) break;
            }
            sLand = s; yLand = _track.H(s);
            return false;
        }

        private void TickPicks(float dt)
        {
            var camLocal = _cam.transform.localPosition;
            foreach (var p in _picks)
            {
                if (p.T == null || !p.T.gameObject.activeSelf) continue;
                if (!p.Taken)
                {
                    if (p.It.S < _s - 4f) { p.T.gameObject.SetActive(false); continue; }
                    if (p.It.S > _s + 110f) continue;
                    float bob = Mathf.Sin((_clock + p.It.S) * 3f) * 0.08f;
                    p.T.localPosition = p.P0 + new Vector3(0f, bob, 0f);
                    if (p.IsStar) p.T.localRotation = Quaternion.Euler(0f, _track.Yaw(p.It.S) + p.Spin + _clock * 160f, 0f);
                    else p.T.localRotation = Quaternion.LookRotation(p.T.localPosition - camLocal);
                    continue;
                }
                p.TakeT += dt;
                float k = Mathf.Clamp01(p.TakeT / (p.IsStar ? 0.12f : 0.35f));
                if (p.IsStar) { p.T.localScale = Vector3.one * Mathf.Lerp(1f, 0f, k); }
                else
                {
                    p.T.localPosition = Vector3.Lerp(p.P0, _runner.localPosition + Vector3.up * 3.2f, k);
                    p.T.localScale = Vector3.one * Mathf.Lerp(1.2f, 0.05f, k * k);
                }
                if (k >= 1f) p.T.gameObject.SetActive(false);
            }
        }

        private void TickObs(float dt)
        {
            foreach (var o in _obs)
            {
                if (o.T == null || !o.T.gameObject.activeSelf) continue;
                // Geçilen engel ön planı kapatmasın.
                if (o.It.S < _s - 1.2f && _stage == Stage.Run) { o.T.gameObject.SetActive(false); continue; }
                if (o.It.Kind == K.Mover) o.T.localPosition = _track.Point(o.It.S, MoverX(o), 0f);
                if (o.It.Kind == K.Gate && o.Door != null) o.Door.localPosition = new Vector3(0f, 1.15f + GateLift(o) * 2.35f, 0f);
                if (!o.Hit || o.HitT > 0.8f) continue;
                o.HitT += dt;
                if (o.Low) { o.T.localPosition = o.P0 + Vector3.down * o.HitT * 0.9f; continue; }
                if (o.High) continue;
                float side = o.It.Lane == 0 ? -1f : o.It.Lane == 2 ? 1f : (o.X >= _x ? 1f : -1f);
                var right = _track.Right(o.It.S);
                o.T.localPosition = o.P0 + right * side * o.HitT * 6f + Vector3.up * Mathf.Sin(Mathf.Min(1f, o.HitT * 2f) * Mathf.PI) * 0.8f + _track.Forward(o.It.S) * o.HitT * 2f;
                o.T.localRotation = o.R0 * Quaternion.Euler(o.HitT * 300f, 0f, side * o.HitT * 200f);
            }
        }

        // ---- Efektler ------------------------------------------------------------------------------

        private SpriteRenderer FxSprite(Sprite s, Color c)
        {
            var r = new GameObject("Fx").AddComponent<SpriteRenderer>();
            r.gameObject.layer = Layer;
            r.transform.SetParent(_world, false);
            r.sprite = s;
            r.color = c;
            return r;
        }

        private void Dust(int n, float size)
        {
            var at = _runner.localPosition + Vector3.up * 0.1f;
            // Gezegene ve yüzeye göre iniş tozu: köprüde talaş, bulutta beyaz kabarcık, uzayda ışıltılı toz.
            var c = _track.Surf(_s) == RunSurf.Bridge ? Color.Lerp(_pal.Wood, Color.white, 0.3f)
                : _w.Ground == Tx.Cloud ? Color.white
                : _w.Style == Style.Space ? Color.Lerp(_w.Accent, Color.white, 0.55f)
                : Color.Lerp(_pal.Path, Color.white, 0.45f);
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                var v = new Vector3(Mathf.Cos(a), 0.25f, Mathf.Sin(a)) * (1.6f + (i % 3) * 0.5f) * size;
                var r = FxSprite(FxKit.Glow, c);
                r.transform.localPosition = at;
                _fx.Add(new Fx { R = r, V = v, Life = 0.45f + (i % 2) * 0.15f, Size = 0.55f * size, C = c });
            }
        }

        private void Burst(Vector3 at, Color c)
        {
            for (int i = 0; i < 14; i++)
            {
                float a = i / 14f * Mathf.PI * 2f;
                var v = new Vector3(Mathf.Cos(a), Mathf.Sin(a) * 0.8f + 0.6f, Mathf.Sin(a * 1.7f)) * 3.4f;
                var r = FxSprite(FxKit.Star, c);
                FxKit.MakeAdditive(r);
                r.transform.localPosition = at;
                _fx.Add(new Fx { R = r, V = v, Life = 0.6f, Size = 0.6f, C = c });
            }
        }

        private void TickFx(float dt)
        {
            var camRot = _cam.transform.localRotation;
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                var f = _fx[i];
                f.T += dt;
                if (f.R == null || f.T >= f.Life) { if (f.R != null) Kill(f.R.gameObject); _fx.RemoveAt(i); continue; }
                float k = f.T / f.Life;
                f.R.transform.localPosition += f.V * dt;
                f.V *= Mathf.Exp(-dt * (f.G > 0f ? 0.6f : 3f));
                f.V += Vector3.down * f.G * dt;
                f.R.transform.localRotation = camRot;
                float s = f.Size * (1f + k * 1.4f) / Mathf.Max(0.001f, f.R.sprite.bounds.size.x);
                f.R.transform.localScale = Vector3.one * s;
                var c = f.C; c.a = (1f - k) * 0.8f; f.R.color = c;
            }
        }

        /// <summary>Toplanan yıldız ekrandaki sayaca uçar.</summary>
        private void FlyStar(Vector3 world)
        {
            if (_canvas == null || _starIcon == null) { Stars++; UpdateHud(); return; }
            var sp = _cam.WorldToScreenPoint(world);
            if (sp.z < 0f || !RectTransformUtility.ScreenPointToLocalPointInRectangle(_ui, sp, _cam, out var local)) { Stars++; UpdateHud(); return; }
            var img = UiFactory.Image("FlyStar", _ui, _starSprite, Color.white);
            img.raycastTarget = false;
            img.preserveAspect = true;
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            img.rectTransform.sizeDelta = new Vector2(64f, 64f);
            img.rectTransform.anchoredPosition = local;
            Vector2 target = _ui.InverseTransformPoint(_starIcon.position);
            _fly.Add(new UiFly { R = img.rectTransform, A = local, B = target, Arrive = () => { Stars++; UpdateHud(); } });
        }

        private void TickFly(float dt)
        {
            for (int i = _fly.Count - 1; i >= 0; i--)
            {
                var f = _fly[i];
                f.T += dt / 0.42f;
                if (f.R == null) { _fly.RemoveAt(i); continue; }
                float k = Mathf.Clamp01(f.T);
                float e = k * k * (3f - 2f * k);
                var mid = (f.A + f.B) * 0.5f + new Vector2(-120f, 80f);
                var p = Vector2.Lerp(Vector2.Lerp(f.A, mid, e), Vector2.Lerp(mid, f.B, e), e);
                f.R.anchoredPosition = p;
                f.R.localScale = Vector3.one * Mathf.Lerp(1.2f, 0.7f, e);
                if (k >= 1f)
                {
                    f.Arrive?.Invoke();
                    if (_starIcon != null) _starIcon.localScale = Vector3.one * 1.25f;
                    Kill(f.R.gameObject);
                    _fly.RemoveAt(i);
                }
            }
            if (_starIcon != null) _starIcon.localScale = Vector3.Lerp(_starIcon.localScale, Vector3.one, 1f - Mathf.Exp(-dt * 10f));
        }

        // ---- Yakalama yardımcıları -----------------------------------------------------------------

        /// <summary>Yakalama: tuvali elle ölçekle (oynatma dışında CanvasScaler çalışmaz).</summary>
        public void ForceCanvas(int w, int h)
        {
            if (_canvas == null) return;
            float s = Mathf.Min(w / HudView.RefWidth, h / HudView.RefHeight);
            _canvas.scaleFactor = s;
            var rt = (RectTransform)_canvas.transform;
            rt.sizeDelta = new Vector2(w / s, h / s);
        }

        /// <summary>Yakalama: belirli yol metresine kadar otomatik koş.</summary>
        public void AdvanceToS(float s, float dt = 1f / 30f)
        {
            int guard = 0;
            while (!Finished && (_stage == Stage.Intro || _s < s && _stage == Stage.Run) && guard++ < 6000) Step(dt);
        }

        public void AdvanceTo(float progress, float dt = 1f / 30f) => AdvanceToS(progress * (_track != null ? _track.Length : 0f), dt);

        public bool InCard => _stage == Stage.Card;
        public float S => _s;
        public bool InAir => _air;
        public float CourseLength => _track.Length;
    }
}
