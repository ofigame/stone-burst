using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-11 buzlu cam kafes (kullanıcı: "oyun tahtasının ortasında cam kafeste buz tutmuş cam kafeste kurtarılmayı bekleyen işçi
    /// olsun"; kırma: "Yanında kırılışla çatlar"). Tahtanın kafes hücrelerinin üstünde: koyu buz zemin, içinde donmuş işçi (kendi kamerasıyla
    /// RenderTexture'a çizilir, buz rengine boyalı), önünde buz katmanı ve cam çerçeve, vuruş aldıkça büyüyen çatlaklar, üstte kalan vuruş
    /// rozeti. Vuruşta sarsılır, beyaz parlar, buz kırıntıları saçar; kırılınca cam parçalanır, işçi çözülüp sevinir. Kural GameController.DropCage'de.
    /// </summary>
    public sealed class CageView : MonoBehaviour
    {
        private const int CageLayer = 24;
        private static readonly Vector3 RigOrigin = new Vector3(0f, -2200f, 0f);

        private RectTransform _root, _body, _shake, _badge;
        private RawImage _view, _frost, _cracks;
        private Image _flash, _ice;
        private readonly List<RectTransform> _bolts = new List<RectTransform>();
        /// <summary>Buz çerçevenin kalınlığı (tuval birimi).</summary>
        private const float Inset = 15f;
        private Text _count;
        private Canvas _canvas;
        private Rect _screen;
        private readonly List<(RectTransform rt, Vector2 v, float spin, float age, float life)> _shards = new List<(RectTransform, Vector2, float, float, float)>();
        private float _shakeT, _flashT, _breakT = -1f, _badgePop = 1f;
        private int _hp, _hp0 = 1;

        /// <summary>Kurtarma ilerlemesi (0 donuk – 1 çözüldü ve seviniyor).</summary>
        public float Rescue;

        // İşçi düzeneği.
        private GameObject _rig;
        private Camera _cam;
        private RenderTexture _rt;
        private Transform _wRoot, _wModel, _wHips;
        private Vector3 _hips0;
        private Material _mat;
        private Light[] _lights;
        private readonly Dictionary<string, AnimationClip> _clips = new Dictionary<string, AnimationClip>();
        private float _clipT;
        private static GameObject _prefab;
        private static Texture2D _frostTex, _crackTex, _shardTex;

        public static CageView Create(Canvas canvas, int hp)
        {
            var rt = UiFactory.Rect("IceCage", canvas.transform);
            var v = rt.gameObject.AddComponent<CageView>();
            v._canvas = canvas;
            v._root = rt;
            v._hp = v._hp0 = Mathf.Max(1, hp);
            v.Build();
            return v;
        }

        public void Kill()
        {
            Camera.onPreCull -= LightsOn;
            Camera.onPostRender -= LightsOff;
            if (_rig != null) Destroy(_rig);
            if (_mat != null) Destroy(_mat);
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
            Destroy(gameObject);
        }

        private void Build()
        {
            _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0.5f);
            _root.pivot = new Vector2(0.5f, 0.5f);
            _root.SetAsFirstSibling(); // HUD kartlarının ve panellerin altında, tahtanın üstünde
            _shake = UiFactory.Stretch(UiFactory.Rect("Shake", _root));
            _body = UiFactory.Stretch(UiFactory.Rect("Body", _shake));
            // Gölge ve koyu buz zemin.
            var shadow = UiFactory.Image("Shadow", _body, Ui3.Rounded(26f, new Color(0f, 0f, 0f, 0.35f), new Color(0f, 0f, 0f, 0.35f)), Color.white, true);
            UiFactory.Stretch(shadow.rectTransform, -4f, -10f, 4f, -2f);
            // Buz çerçeve: üstte parlak, altta koyu buz mavisi (kabartma); içi koyu derin buz.
            var rim = UiFactory.Image("Rim", _body, Ui3.Rounded(24f, new Color(0.97f, 1f, 1f), new Color(0.36f, 0.62f, 0.96f)), Color.white, true);
            UiFactory.Stretch(rim.rectTransform);
            var back = UiFactory.Image("Back", _body, Ui3.Rounded(18f, new Color(0.22f, 0.5f, 0.8f), new Color(0.07f, 0.2f, 0.46f)), Color.white, true);
            UiFactory.Stretch(back.rectTransform, Inset, Inset, Inset, Inset);
            // Donmuş işçi.
            _view = UiFactory.Rect("Worker", _body).gameObject.AddComponent<RawImage>();
            _view.raycastTarget = false;
            UiFactory.Stretch(_view.rectTransform, Inset, Inset + 2f, Inset, Inset);
            // Buz katmanı: yarı saydam buz rengi, kırağı dokusu, çatlaklar.
            _ice = UiFactory.Image("Ice", _body, Ui3.Rounded(18f, new Color(0.85f, 0.96f, 1f, 0.16f), new Color(0.55f, 0.82f, 1f, 0.06f)), Color.white, true);
            UiFactory.Stretch(_ice.rectTransform, Inset, Inset, Inset, Inset);
            _frost = Raw("Frost", _body, FrostTex);
            UiFactory.Stretch(_frost.rectTransform, Inset, Inset, Inset, Inset);
            _cracks = Raw("Cracks", _body, CrackTex);
            UiFactory.Stretch(_cracks.rectTransform, Inset, Inset, Inset, Inset);
            _cracks.color = new Color(1f, 1f, 1f, 0f);
            // Cam parıltısı (sol üstten çapraz iki şerit).
            for (int i = 0; i < 2; i++)
            {
                var st = UiFactory.Image("Shine" + i, _body, null, new Color(1f, 1f, 1f, i == 0 ? 0.42f : 0.25f)).rectTransform;
                st.anchorMin = st.anchorMax = new Vector2(i == 0 ? 0.26f : 0.4f, 0.66f);
                st.sizeDelta = new Vector2(i == 0 ? 16f : 8f, 0f);
                st.localRotation = Quaternion.Euler(0f, 0f, -35f);
                _shineRts[i] = st;
            }
            // Cam çerçeve: kalın açık mavi kenar ve köşelerde altın perçin.
            foreach (var a in new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) })
            {
                var bolt = UiFactory.Image("Bolt", _body, UiArt.Circle, new Color(1f, 0.78f, 0.26f)).rectTransform;
                bolt.anchorMin = bolt.anchorMax = a;
                _bolts.Add(bolt);
                var hi = UiFactory.Image("Hi", bolt, UiArt.Circle, new Color(1f, 0.95f, 0.7f)).rectTransform;
                hi.anchorMin = hi.anchorMax = new Vector2(0.38f, 0.62f);
                hi.anchorMin = new Vector2(0.22f, 0.45f); hi.anchorMax = new Vector2(0.55f, 0.78f); hi.offsetMin = hi.offsetMax = Vector2.zero;
            }
            _flash = UiFactory.Image("Flash", _body, Ui3.Rounded(22f, Color.white, Color.white), new Color(1f, 1f, 1f, 0f), true);
            UiFactory.Stretch(_flash.rectTransform, Inset, Inset, Inset, Inset);
            // Kalan vuruş rozeti (üst kenarın ortasında).
            _badge = UiFactory.Rect("Badge", _root);
            _badge.anchorMin = _badge.anchorMax = new Vector2(0.5f, 1f);
            _badge.sizeDelta = new Vector2(64f, 64f);
            _badge.anchoredPosition = new Vector2(0f, -2f);
            var ring = UiFactory.Image("Ring", _badge, UiArt.Circle, new Color(1f, 0.8f, 0.3f));
            UiFactory.Stretch(ring.rectTransform);
            var disc = UiFactory.Image("Disc", _badge, UiArt.Circle, new Color(0.36f, 0.14f, 0.6f));
            UiFactory.Stretch(disc.rectTransform, 5f, 5f, 5f, 5f);
            _count = UiFactory.Text("Count", _badge, _hp.ToString(), 34, Color.white);
            UiFactory.Stretch(_count.rectTransform);
            _count.outlineWidth = 0.2f;
        }

        private readonly RectTransform[] _shineRts = new RectTransform[2];

        private static RawImage Raw(string name, Transform parent, Texture tex)
        {
            var r = UiFactory.Rect(name, parent).gameObject.AddComponent<RawImage>();
            r.texture = tex;
            r.raycastTarget = false;
            return r;
        }

        /// <summary>Kafesin ekran pikseli dörtgeni (kafes hücrelerinin dış kenarları).</summary>
        public void SetScreenRect(Rect r)
        {
            if (r == _screen) return;
            _screen = r;
            var parent = (RectTransform)_root.parent;
            var cam = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, r.min, cam, out var a);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, r.max, cam, out var b);
            _root.anchoredPosition = (a + b) * 0.5f;
            _root.sizeDelta = new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
            float s = Mathf.Clamp(_root.sizeDelta.x / 4.2f, 44f, 90f);
            _badge.sizeDelta = new Vector2(s, s);
            _badge.anchoredPosition = new Vector2(0f, s * 0.1f);
            _count.fontSize = s * 0.52f;
            float bs = Mathf.Clamp(_root.sizeDelta.x * 0.085f, 14f, 30f);
            foreach (var bt in _bolts)
            {
                bt.sizeDelta = new Vector2(bs, bs);
                bt.anchoredPosition = new Vector2(bt.anchorMin.x < 0.5f ? bs * 0.55f : -bs * 0.55f, bt.anchorMin.y < 0.5f ? bs * 0.55f : -bs * 0.55f);
            }
        }

        /// <summary>Bir vuruş: kalan sayı, sarsıntı, parlama, kırıntılar.</summary>
        public void Hit(int hp)
        {
            _hp = Mathf.Max(0, hp);
            _count.text = _hp.ToString();
            _shakeT = 0.32f;
            _flashT = 0.22f;
            _badgePop = 1.35f;
            Burst(7, 0.6f);
        }

        /// <summary>Kafes kırıldı: cam ve buz parçalanır, işçi çözülür.</summary>
        public void Break()
        {
            _hp = 0;
            _breakT = 0f;
            _flashT = 0.35f;
            _shakeT = 0.2f;
            Burst(22, 1.25f);
        }

        private void Burst(int n, float power)
        {
            var size = _root.sizeDelta;
            for (int i = 0; i < n; i++)
            {
                var img = Raw("Shard", _root, ShardTex);
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                float sz = Random.Range(10f, 26f) * power;
                rt.sizeDelta = new Vector2(sz, sz * Random.Range(0.6f, 1.2f));
                rt.anchoredPosition = new Vector2(Random.Range(-0.45f, 0.45f) * size.x, Random.Range(-0.45f, 0.45f) * size.y);
                var dir = (rt.anchoredPosition + Random.insideUnitCircle * 10f).normalized;
                if (dir.sqrMagnitude < 0.01f) dir = Random.insideUnitCircle.normalized;
                var v = dir * Random.Range(260f, 560f) * power + new Vector2(0f, 220f * power);
                rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                img.color = new Color(0.86f, 0.97f, 1f, 0.95f);
                _shards.Add((rt, v, Random.Range(-540f, 540f), 0f, Random.Range(0.55f, 0.9f) * (power > 1f ? 1.4f : 1f)));
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime, t = Time.time;
            // Sarsıntı ve parlama.
            if (_shakeT > 0f)
            {
                _shakeT -= dt;
                float k = Mathf.Clamp01(_shakeT / 0.32f) * 7f;
                _shake.anchoredPosition = new Vector2(Mathf.Sin(t * 90f) * k, Mathf.Cos(t * 70f) * k * 0.5f);
            }
            else _shake.anchoredPosition = Vector2.zero;
            if (_flashT > 0f) _flashT -= dt;
            _flash.color = new Color(1f, 1f, 1f, Mathf.Clamp01(_flashT / 0.22f) * 0.6f);
            _badgePop = Mathf.MoveTowards(_badgePop, 1f, dt * 2.5f);
            _badge.localScale = Vector3.one * _badgePop;
            // Çatlaklar vuruş oranıyla belirginleşir; buz hafifçe nefes alır.
            float dmg = 1f - _hp / (float)_hp0;
            _cracks.color = new Color(1f, 1f, 1f, Mathf.MoveTowards(_cracks.color.a, Mathf.Clamp01(dmg * 1.1f), dt * 2f));
            _cracks.uvRect = new Rect(0f, 0f, 1f, 1f);
            _frost.color = new Color(1f, 1f, 1f, 0.5f + 0.08f * Mathf.Sin(t * 1.4f));
            // Parıltı şeritleri boyu.
            float h = _root.sizeDelta.y;
            for (int i = 0; i < 2; i++) if (_shineRts[i] != null) _shineRts[i].sizeDelta = new Vector2(_shineRts[i].sizeDelta.x, h * (i == 0 ? 0.55f : 0.4f));
            // Kırılış: buz ve cam söner, rozet kaybolur, işçi rengine döner.
            if (_breakT >= 0f)
            {
                _breakT += dt;
                float f = Mathf.Clamp01(1f - _breakT / 0.45f);
                foreach (var g in _body.GetComponentsInChildren<Graphic>()) if (g != _view && g != _flash) { var c = g.color; c.a = Mathf.Min(c.a, f * (g == _cracks ? 1f : c.a)); g.color = c; }
                _badge.localScale = Vector3.one * f;
                _badge.gameObject.SetActive(f > 0.01f);
            }
            for (int i = _shards.Count - 1; i >= 0; i--)
            {
                var (rt, v, spin, age, life) = _shards[i];
                age += dt;
                if (rt == null || age > life) { if (rt != null) Destroy(rt.gameObject); _shards.RemoveAt(i); continue; }
                v += new Vector2(0f, -1500f) * dt;
                rt.anchoredPosition += v * dt;
                rt.localRotation *= Quaternion.Euler(0f, 0f, spin * dt);
                var img = rt.GetComponent<RawImage>();
                img.color = new Color(0.86f, 0.97f, 1f, 0.95f * Mathf.Clamp01((life - age) / 0.25f));
                _shards[i] = (rt, v, spin, age, life);
            }
            // İşçi: donukken buz mavisi ve kıpırtısız; çözülünce rengine döner ve sevinir.
            float thaw = _breakT < 0f ? 0f : Mathf.Clamp01(_breakT / 0.8f);
            _view.color = Color.Lerp(new Color(0.72f, 0.88f, 1f), Color.white, thaw);
            WorkerTick(dt, thaw);
        }

        // ---- İşçi -----------------------------------------------------------------------------------------------

        private bool Ready()
        {
            if (_rig != null) return true;
            if (_prefab == null) _prefab = Resources.Load<GameObject>("Models/Worker/worker");
            if (_prefab == null) return false;
            _rig = new GameObject("CageWorkerRig");
            _rig.transform.position = RigOrigin;
            _cam = new GameObject("CageWorkerCam").AddComponent<Camera>();
            _cam.transform.SetParent(_rig.transform, false);
            _cam.orthographic = true;
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 30f;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _cam.cullingMask = 1 << CageLayer;
            _cam.depth = -48f;
            _lights = new[]
            {
                MakeLight("Key", 1.1f, new Vector3(0.35f, -0.5f, 1f), new Color(1f, 0.97f, 0.9f)),
                MakeLight("Fill", 0.55f, new Vector3(-0.6f, 0.2f, 0.8f), new Color(0.8f, 0.88f, 1f)),
            };
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.transform.parent != _rig.transform) l.cullingMask &= ~(1 << CageLayer);
            foreach (var l in _lights) l.enabled = false;
            Camera.onPreCull -= LightsOn; Camera.onPreCull += LightsOn;
            Camera.onPostRender -= LightsOff; Camera.onPostRender += LightsOff;

            _wRoot = new GameObject("Worker").transform;
            _wRoot.SetParent(_rig.transform, false);
            var model = Instantiate(_prefab, _wRoot, false);
            _wModel = model.transform;
            var anim = model.GetComponent<Animation>();
            if (anim != null) Destroy(anim);
            var tex = Resources.Load<Texture2D>("Models/Worker/worker_color");
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (_mat == null)
                {
                    _mat = new Material(r.sharedMaterial) { name = "CageWorkerMat" };
                    if (tex != null) _mat.mainTexture = tex;
                    _mat.color = Color.white;
                    if (_mat.HasProperty("_Glossiness")) _mat.SetFloat("_Glossiness", 0.3f);
                    if (_mat.HasProperty("_Metallic")) _mat.SetFloat("_Metallic", 0f);
                }
                r.sharedMaterial = _mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
            foreach (var tr in model.GetComponentsInChildren<Transform>(true))
            {
                tr.gameObject.layer = CageLayer;
                if (_wHips == null && tr.name.EndsWith("Hips")) _wHips = tr;
            }
            if (_wHips != null) _hips0 = _wHips.localPosition;
            var bb = new Bounds(); bool first = true;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) { if (first) { bb = r.bounds; first = false; } else bb.Encapsulate(r.bounds); }
            float hgt = Mathf.Max(0.01f, bb.size.y);
            _wModel.localScale = Vector3.one * (2f / hgt);
            _wModel.localPosition = new Vector3(0f, -(bb.min.y - _wRoot.position.y) * (2f / hgt), 0f);
            _wRoot.localRotation = Quaternion.Euler(8f, 160f, 0f); // oyuncuya dönük (modelin önü +X; 160° hafif yandan)
            var cb = new Bounds(); first = true;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) { if (first) { cb = r.bounds; first = false; } else cb.Encapsulate(r.bounds); }
            var shift = _wRoot.InverseTransformVector(new Vector3(cb.center.x - _wRoot.position.x, 0f, cb.center.z - _wRoot.position.z));
            _wModel.localPosition -= shift;
            foreach (var n in new[] { "idle", "victory", "happy" })
                foreach (var c in Resources.LoadAll<AnimationClip>("Models/Worker/worker@" + n))
                    if (c != null && !c.name.StartsWith("__preview__")) { _clips[n] = c; break; }
            return true;
        }

        private Light MakeLight(string name, float intensity, Vector3 dir, Color color)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(_rig.transform, false);
            l.type = LightType.Directional;
            l.intensity = intensity;
            l.color = color;
            l.cullingMask = 1 << CageLayer;
            l.shadows = LightShadows.None;
            l.transform.rotation = Quaternion.LookRotation(dir.normalized);
            return l;
        }

        private void LightsOn(Camera c) { if (c == _cam && _lights != null) foreach (var l in _lights) if (l != null) l.enabled = true; }
        private void LightsOff(Camera c) { if (c == _cam && _lights != null) foreach (var l in _lights) if (l != null) l.enabled = false; }

        private void WorkerTick(float dt, float thaw)
        {
            if (!Ready()) return;
            var vr = _view.rectTransform.rect;
            int pw = Mathf.Clamp(Mathf.RoundToInt(vr.width * 1.5f), 16, 1024), ph = Mathf.Clamp(Mathf.RoundToInt(vr.height * 1.5f), 16, 1024);
            if (_rt == null || _rt.width != pw || _rt.height != ph)
            {
                if (_rt != null) { _cam.targetTexture = null; _rt.Release(); Destroy(_rt); }
                _rt = new RenderTexture(pw, ph, 24, RenderTextureFormat.ARGB32) { name = "CageWorker", antiAliasing = 4 };
                _rt.Create();
                _cam.targetTexture = _rt;
                _view.texture = _rt;
            }
            // Kamera: işçi (2 birim) kafesin iç yüksekliğinin ~%86'sı, ayaklar dipte.
            float viewH = 2f / 0.97f;
            _cam.orthographicSize = viewH * 0.5f;
            _cam.aspect = pw / (float)ph;
            _cam.transform.localPosition = new Vector3(0f, viewH * 0.5f + 0.02f, -12f);
            // Donuk: idle'ın ilk karesinde, hafif titreme (üşüyor). Çözülünce sevinç.
            string clip = thaw > 0.3f ? "victory" : "idle";
            _clipT = thaw > 0.3f ? _clipT + dt : 0.12f;
            if (_clips.TryGetValue(clip, out var ac) && ac != null)
            {
                ac.SampleAnimation(_wModel.gameObject, Mathf.Repeat(_clipT, Mathf.Max(0.05f, ac.length)));
                if (_wHips != null) _wHips.localPosition = new Vector3(_hips0.x, _wHips.localPosition.y, _hips0.z);
            }
            float shiver = thaw > 0f ? 0f : Mathf.Sin(Time.time * 38f) * 0.012f;
            float jump = thaw > 0.3f ? Mathf.Abs(Mathf.Sin(Time.time * 7f)) * 0.12f * Rescue : 0f;
            _wRoot.localPosition = new Vector3(shiver, jump, 0f);
        }

        private void OnDestroy()
        {
            Camera.onPreCull -= LightsOn;
            Camera.onPostRender -= LightsOff;
            if (_rig != null) Destroy(_rig);
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
        }

        // ---- Dokular (bir kez üretilir) -----------------------------------------------------------------------

        /// <summary>Kırağı: kenarlarda yoğun beyaz buz tozu, ortada seyrek.</summary>
        private static Texture2D FrostTex
        {
            get
            {
                if (_frostTex != null) return _frostTex;
                const int n = 128;
                var t = NewTex("CageFrost", n);
                var rnd = new System.Random(7);
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float ex = Mathf.Min(x, n - 1 - x) / (n * 0.5f), ey = Mathf.Min(y, n - 1 - y) / (n * 0.5f);
                    float edge = 1f - Mathf.Clamp01(Mathf.Min(ex, ey) * 2.4f); // kenara yakın 1
                    float noise = (float)rnd.NextDouble();
                    float speck = noise > 0.93f ? 0.6f : 0f;
                    float a = Mathf.Clamp01(edge * edge * (0.55f + 0.45f * noise) + speck * (0.25f + edge));
                    px[y * n + x] = new Color(1f, 1f, 1f, a * 0.85f);
                }
                t.SetPixels(px);
                t.Apply(false, true);
                return _frostTex = t;
            }
        }

        /// <summary>Çatlaklar: iki merkezden dallanan beyaz ince çizgiler.</summary>
        private static Texture2D CrackTex
        {
            get
            {
                if (_crackTex != null) return _crackTex;
                const int n = 256;
                var t = NewTex("CageCracks", n);
                var px = new Color[n * n];
                var rnd = new System.Random(11);
                void Line(float x0, float y0, float ang, float len, float w, int depth)
                {
                    float x = x0, y = y0;
                    int steps = Mathf.CeilToInt(len);
                    for (int s = 0; s < steps; s++)
                    {
                        ang += ((float)rnd.NextDouble() - 0.5f) * 0.5f;
                        x += Mathf.Cos(ang); y += Mathf.Sin(ang);
                        for (int oy = -2; oy <= 2; oy++)
                        for (int ox = -2; ox <= 2; ox++)
                        {
                            int px0 = Mathf.RoundToInt(x) + ox, py0 = Mathf.RoundToInt(y) + oy;
                            if (px0 < 0 || py0 < 0 || px0 >= n || py0 >= n) continue;
                            float d = Mathf.Sqrt(ox * ox + oy * oy);
                            float a = Mathf.Clamp01(w - d + 0.5f);
                            var c = px[py0 * n + px0];
                            if (a > c.a) px[py0 * n + px0] = new Color(1f, 1f, 1f, a);
                        }
                        if (depth > 0 && rnd.NextDouble() < 0.035)
                            Line(x, y, ang + (rnd.NextDouble() < 0.5 ? -1f : 1f) * (0.6f + (float)rnd.NextDouble() * 0.6f), len * 0.45f, Mathf.Max(0.8f, w * 0.7f), depth - 1);
                    }
                }
                foreach (var c in new[] { new Vector2(0.35f, 0.6f), new Vector2(0.68f, 0.38f) })
                    for (int k = 0; k < 6; k++)
                        Line(c.x * n, c.y * n, k * Mathf.PI / 3f + (float)rnd.NextDouble() * 0.6f, n * (0.22f + (float)rnd.NextDouble() * 0.25f), 1.6f, 2);
                t.SetPixels(px);
                t.Apply(false, true);
                return _crackTex = t;
            }
        }

        /// <summary>Buz kırıntısı: parlak kenarlı eşkenar dörtgen.</summary>
        private static Texture2D ShardTex
        {
            get
            {
                if (_shardTex != null) return _shardTex;
                const int n = 32;
                var t = NewTex("CageShard", n);
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - n * 0.5f) / (n * 0.5f), dy = Mathf.Abs(y + 0.5f - n * 0.5f) / (n * 0.5f);
                    float d = dx * 0.8f + dy; // yatıkça dörtgen
                    float a = Mathf.Clamp01((1f - d) * 8f);
                    float rim = Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) * 10f);
                    px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Max(a * 0.55f, rim));
                }
                t.SetPixels(px);
                t.Apply(false, true);
                return _shardTex = t;
            }
        }

        private static Texture2D NewTex(string name, int n)
            => new Texture2D(n, n, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
    }
}
