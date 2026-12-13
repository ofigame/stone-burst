using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-08 işçi bölümü HUD'u (kullanıcı: "kafeste bekleyen işçimiz olsun. Daha önce verdiğim bir 3d model karakter vardı onu
    /// kullanırız. Bu karakter kafesten çıkacak. ve kasa itme oyunu oynayacak"). Kafes yılanınkiyle aynı (DropSnakeShow(true, true)).
    /// Karakter (Resources/Models/Worker; docs/3d/karakter) yılan gibi ayrı katmanda kendi kamerasıyla RenderTexture'a çizilir; ayakta,
    /// kameraya doğru eğik durur, gittiği yöne döner. Animasyonlar elle örneklenir (kalça yerinde tutulur, model kaymaz): bekleme
    /// (bakınma), yürüme, itme, el sallama (kasa hedefe oturunca), zafer. Hedefler parlayan halkalar; kasa üstündeyse yeşil yanar.
    /// </summary>
    public sealed partial class HudView
    {
        private const int WorkerLayer = 25;
        private static readonly Vector3 WorkerRigOrigin = new Vector3(0f, -1400f, 0f);
        private const float WorkerHeight = 2.0f;    // hücre biriminde boy (kullanıcı: "işçi çok küçük")
        private const float WorkerTilt = 75f;       // dikten kameraya eğim; kullanıcı: "işçiye tepeden bakacağız"

        private bool _cageWorker;
        private GameObject _w3Rig;
        private Camera _w3Cam;
        private RenderTexture _w3Rt;
        private RawImage _w3View;
        private Transform _w3Root, _w3Model, _w3Hips, _w3FootL, _w3FootR, _w3ToeL, _w3ToeR;
        private Vector3 _w3Hips0;
        private Material _w3Mat;
        private Light[] _w3Lights;
        private bool _w3Failed;
        private readonly Dictionary<string, AnimationClip> _w3Clips = new Dictionary<string, AnimationClip>();
        private string _w3Clip;
        private float _w3ClipT;
        private static GameObject _w3Prefab;
        private static Sprite _wCrateSprite;

        // Son durum.
        private Vector2 _wPos;
        private Vector2Int _wDir = new Vector2Int(0, 1);
        private int _wAnim;
        private float _wExit;
        private bool _wIdle;
        private readonly List<Vector2Int> _wTargets = new List<Vector2Int>();
        private readonly List<Vector2Int> _wCrates = new List<Vector2Int>();
        private readonly List<Image> _wTargetImgs = new List<Image>();
        private readonly List<Image> _wTargetCores = new List<Image>();
        private Button _wUndo, _wRestart;

        /// <summary>Geri al ve baştan dene düğmeleri (GameController bağlar).</summary>
        public System.Action WorkerUndo, WorkerRestart;

        /// <summary>İşçi durumu: konum (hücre, ara konum dahil), yön, animasyon (0 bakınma, 1 yürüme, 2 itme, 3 el sallama, 4 zafer), kapı,
        /// kafesten çıkış ilerlemesi (0–1), hedefler, kasalar, kafeste bekliyor mu.</summary>
        public void DropWorkerSet(Vector2 pos, Vector2Int dir, int anim, float door, float exit, IList<Vector2Int> targets, IList<Vector2Int> crates, bool idle)
        {
            _wPos = pos;
            _wDir = dir;
            _wAnim = anim;
            _snakeDoor = door;
            _wExit = exit;
            _wIdle = idle;
            _wTargets.Clear(); if (targets != null) _wTargets.AddRange(targets);
            _wCrates.Clear(); if (crates != null) _wCrates.AddRange(crates);
        }

        /// <summary>Kasa itme görevi: renk görevlerinin yerinde kasa simgeli sayaç (hedefteki kasa / toplam).</summary>
        public void DropWorkerGoal(int total, int placed)
        {
            if (_dropGoals == null) return;
            if (_snakeChip == null || _snakeChip.Goal == null || _snakeChip.Goal.Amount != total)
            {
                foreach (var c in _chips) if (c != null && c.Root != null) c.Root.gameObject.SetActive(false);
                if (_snakeChip != null) UiFactory.Kill(_snakeChip.Root.gameObject);
                var g = new GoalState { Type = GoalType.CollectStars, Amount = total, Progress = 0 };
                _snakeChip = GoalChip.CreateDrop(_dropGoals, g, DropGoalSize);
                _snakeChip.Root.anchorMin = _snakeChip.Root.anchorMax = new Vector2(0.5f, 0.5f);
                _snakeChip.Root.pivot = new Vector2(0.5f, 0.5f);
                _snakeChip.Root.anchoredPosition = Vector2.zero;
                var icon = _snakeChip.Icon != null ? _snakeChip.Icon.GetComponent<Image>() : null;
                if (_wCrateSprite == null)
                {
                    var tex = Resources.Load<Texture2D>("DropHud/Crate/CrateWood");
                    if (tex != null) _wCrateSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                }
                if (icon != null && _wCrateSprite != null) { icon.sprite = _wCrateSprite; icon.preserveAspect = true; }
            }
            _snakeChip.Set(placed, true);
        }

        /// <summary>Geri al ve baştan dene düğmeleri görev kutusunun iki yanında.</summary>
        public void DropWorkerButtons(bool on)
        {
            if (!on || _dropGoals == null)
            {
                if (_wUndo != null) UiFactory.Kill(_wUndo.gameObject);
                if (_wRestart != null) UiFactory.Kill(_wRestart.gameObject);
                _wUndo = _wRestart = null;
                return;
            }
            if (_wUndo != null) return;
            const float size = 88f;
            _wRestart = UiFactory.CircleButton("WorkerRestart", _dropGoals, false, UiIcon.Restart, size, () => WorkerRestart?.Invoke());
            _wUndo = UiFactory.CircleButton("WorkerUndo", _dropGoals, true, UiIcon.Undo, size, () => WorkerUndo?.Invoke());
            foreach (var (bt, sx) in new[] { (_wRestart, -1f), (_wUndo, 1f) })
            {
                var rt = (RectTransform)bt.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = new Vector2(sx * (DropGoalSize * 0.5f + 34f + size * 0.5f), 0f);
            }
        }

        /// <summary>Kafes kalkınca (bölüm değişimi) işçinin her şeyi kaldırılır.</summary>
        private void WorkerKill()
        {
            DropWorkerButtons(false);
            Worker3DKill();
            _wTargetImgs.Clear(); _wTargetCores.Clear();
            _wTargets.Clear(); _wCrates.Clear();
            _wGuide.Clear();
            foreach (var g in _wGuideImgs) if (g != null) Destroy(g.gameObject);
            _wGuideImgs.Clear();
        }

        // 2026-12-08 (kullanıcı: "ilk 2 kasa itme görevinde kasanın yolunu okla göstersin yanıp sönen okla"): kasanın hedefe yolu.
        private readonly List<Vector2Int> _wGuide = new List<Vector2Int>();
        private readonly List<Image> _wGuideImgs = new List<Image>();
        private static Sprite _wArrowSprite;

        public void DropWorkerGuide(IList<Vector2Int> trail)
        {
            _wGuide.Clear();
            if (trail != null) _wGuide.AddRange(trail);
        }

        /// <summary>Sağa bakan kalın ok başı (kodla çizilir, yumuşak kenarlı).</summary>
        private static Sprite WorkerArrowSprite()
        {
            if (_wArrowSprite != null) return _wArrowSprite;
            const int S = 64;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "WorkerArrow" };
            var px = new Color32[S * S];
            // Ok başı (chevron): iki kalın kol, uç sağda.
            Vector2 tip = new Vector2(0.80f, 0.5f), a = new Vector2(0.38f, 0.90f), c = new Vector2(0.38f, 0.10f);
            float half = 0.11f;
            float Seg(Vector2 p, Vector2 s0, Vector2 s1)
            {
                var d = s1 - s0; float t = Mathf.Clamp01(Vector2.Dot(p - s0, d) / d.sqrMagnitude);
                return (p - (s0 + d * t)).magnitude;
            }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    var p = new Vector2((x + 0.5f) / S, (y + 0.5f) / S);
                    float dist = Mathf.Min(Seg(p, a, tip), Seg(p, c, tip));
                    float al = Mathf.Clamp01((half - dist) * S * 0.7f + 0.5f);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(al * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply();
            _wArrowSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            return _wArrowSprite;
        }

        private void LayoutWorkerGuide(System.Func<Vector2, Vector2> cell, float cs, float t)
        {
            var root = (RectTransform)transform;
            int n = Mathf.Max(0, _wGuide.Count - 1);
            while (_wGuideImgs.Count < n)
            {
                var im = UiFactory.Image("GuideArrow", _snakeFoodRoot, WorkerArrowSprite(), Color.white);
                im.raycastTarget = false;
                _wGuideImgs.Add(im);
            }
            for (int i = 0; i < _wGuideImgs.Count; i++)
            {
                bool on = i < n;
                _wGuideImgs[i].gameObject.SetActive(on);
                if (!on) continue;
                Vector2 p0 = cell(_wGuide[i]), p1 = cell(_wGuide[i + 1]);
                var rt = _wGuideImgs[i].rectTransform;
                rt.sizeDelta = Vector2.one * cs * 0.62f;
                rt.position = root.TransformPoint(p1);
                var d = p1 - p0;
                rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                // Yanıp sönme kasadan hedefe doğru akar.
                float wave = 0.5f + 0.5f * Mathf.Sin(t * 6f - i * 0.9f);
                _wGuideImgs[i].color = new Color(1f, 0.86f, 0.2f, 0.25f + 0.75f * wave);
                rt.SetAsLastSibling();
            }
        }

        /// <summary>Her kare (LayoutSnake'ten): hedefler ve işçi.</summary>
        private void LayoutWorker(System.Func<Vector2, Vector2> cell, float cs, int w, int h, float t)
        {
            var root = (RectTransform)transform;
            void Put(RectTransform rt, Vector2 p) => rt.position = root.TransformPoint(p);
            // Hedefler: parlayan halka; kasa üstündeyse yeşil.
            while (_wTargetImgs.Count < _wTargets.Count)
            {
                var ring = UiFactory.Image("Target", _snakeFoodRoot, UiArt.Circle, Color.white);
                ring.raycastTarget = false;
                var core = UiFactory.Image("TargetCore", ring.rectTransform, UiArt.Circle, Color.white);
                core.raycastTarget = false;
                _wTargetImgs.Add(ring);
                _wTargetCores.Add(core);
            }
            for (int i = 0; i < _wTargetImgs.Count; i++)
            {
                bool on = i < _wTargets.Count;
                _wTargetImgs[i].gameObject.SetActive(on);
                if (!on) continue;
                bool full = _wCrates.Contains(_wTargets[i]);
                float k = 1f + 0.08f * Mathf.Sin(t * 4f + i);
                var rt = _wTargetImgs[i].rectTransform;
                rt.sizeDelta = Vector2.one * cs * (full ? 0.98f : 0.78f) * k;
                _wTargetImgs[i].color = full ? new Color(0.35f, 1f, 0.45f, 0.14f + 0.06f * Mathf.Sin(t * 6f)) : new Color(1f, 0.82f, 0.25f, 0.85f);
                var tgt = _cageHidden && KatKat.View.DropTheme.ProtoOn ? PArt("target") : null; // prototip: ChatGPT'nin turkuaz halkası
                if (tgt != null)
                {
                    _wTargetImgs[i].sprite = tgt;
                    _wTargetImgs[i].color = Color.white;
                    rt.sizeDelta = Vector2.one * cs * 0.98f * k;
                    _wTargetCores[i].gameObject.SetActive(false);
                    Put(rt, cell(_wTargets[i]));
                    continue;
                }
                var cr = _wTargetCores[i].rectTransform;
                cr.anchorMin = cr.anchorMax = new Vector2(0.5f, 0.5f);
                cr.sizeDelta = rt.sizeDelta * 0.72f;
                cr.anchoredPosition = Vector2.zero;
                _wTargetCores[i].color = full ? new Color(0.35f, 1f, 0.45f, 0f) : new Color(0.45f, 0.18f, 0.02f, 0.75f);
                Put(rt, cell(_wTargets[i]));
            }
            LayoutWorkerGuide(cell, cs, t);
            // 2026-12-13 (kullanıcı: "İşçi chatgptnin verdiği tasarımda çocuktu"): prototipte baretli çocuk (2D, yön ve itiş kareleri).
            if (_cageHidden && KatKat.View.DropTheme.ProtoOn && KidLayout(cell, cs, t)) Worker3DKill();
            else Worker3DLayout(cell, cs, w, h, t);
        }

        private Image _wKid;
        private float _wKidFlip = 1f;

        /// <summary>Prototip işçisi: kid1 ön, kid3/4 arka, kid5 sol, kid7/8 sağ (sol itiş aynalanır), kid9 sevinç.</summary>
        private bool KidLayout(System.Func<Vector2, Vector2> cell, float cs, float t)
        {
            var root = (RectTransform)transform;
            if (PArt("kid1") == null) return false;
            if (_wKid == null)
            {
                _wKid = UiFactory.Image("Kid", _snakeRoot, PArt("kid1"), Color.white);
                _wKid.raycastTarget = false;
                _wKid.preserveAspect = true;
            }
            bool moving = _wAnim == 1 || _wAnim == 2, joy = _wAnim == 3 || _wAnim == 4;
            bool step = moving && Mathf.Repeat(t * 7f, 1f) < 0.5f;
            string n; float flip = 1f;
            if (joy) n = "kid9";
            else if (_wDir.y < 0) n = moving ? "kid4" : "kid3";              // yukarı (ekranda): arkası dönük
            else if (_wDir.x > 0) n = moving ? (step || _wAnim == 2 ? "kid8" : "kid6") : "kid7";
            else if (_wDir.x < 0) { n = moving ? "kid8" : "kid5"; if (moving) flip = -1f; }
            else n = _wAnim == 2 ? "kid2" : "kid1";                          // aşağı: yüzü bize dönük
            var sp = PArt(n);
            if (sp != null && _wKid.sprite != sp) _wKid.sprite = sp;
            var rt = _wKid.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.06f);
            rt.sizeDelta = new Vector2(cs * 1.36f * 240f / 360f, cs * 1.36f);
            _wKidFlip = flip;
            float bob = moving ? Mathf.Abs(Mathf.Sin(t * 14f)) * 0.06f * cs : joy ? Mathf.Abs(Mathf.Sin(t * 6f)) * 0.18f * cs : Mathf.Sin(t * 2.4f) * 0.012f * cs;
            rt.localScale = new Vector3(flip, 1f + (moving ? 0f : Mathf.Sin(t * 2.4f) * 0.012f), 1f);
            rt.localRotation = Quaternion.identity;
            rt.position = root.TransformPoint(cell(_wPos) + new Vector2(0f, -0.42f * cs + bob));
            rt.SetAsLastSibling();
            return true;
        }

        private bool Worker3DReady()
        {
            if (_w3Failed) return false;
            if (_w3Rig != null && _w3View != null) return true;
            if (_w3Prefab == null) _w3Prefab = Resources.Load<GameObject>("Models/Worker/worker");
            if (_w3Prefab == null || _snakeBody == null) { _w3Failed = true; return false; }
            Worker3DKill();
            var rig = new GameObject("WorkerRig");
            if (transform.parent != null) rig.transform.SetParent(transform.parent, false);
            rig.transform.position = WorkerRigOrigin;
            rig.transform.rotation = Quaternion.identity;
            rig.transform.localScale = Vector3.one;
            _w3Rig = rig;

            _w3Cam = new GameObject("WorkerCam").AddComponent<Camera>();
            _w3Cam.transform.SetParent(rig.transform, false);
            _w3Cam.transform.localPosition = new Vector3(0f, 0f, -10f);
            _w3Cam.transform.localRotation = Quaternion.identity;
            _w3Cam.orthographic = true;
            _w3Cam.nearClipPlane = 0.1f;
            _w3Cam.farClipPlane = 20f;
            _w3Cam.clearFlags = CameraClearFlags.SolidColor;
            _w3Cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _w3Cam.cullingMask = 1 << WorkerLayer;
            _w3Cam.depth = -49f;

            var key = WorkerLight("Key", rig.transform, 1.05f, new Vector3(0.35f, -0.6f, 1f), new Color(1f, 0.97f, 0.9f));
            var fill = WorkerLight("Fill", rig.transform, 0.45f, new Vector3(-0.6f, 0.3f, 0.8f), new Color(0.8f, 0.86f, 1f));
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.transform.parent != rig.transform) l.cullingMask &= ~(1 << WorkerLayer);
            _w3Lights = new[] { key, fill };
            key.enabled = fill.enabled = false;
            Camera.onPreCull -= Worker3DLightsOn; Camera.onPreCull += Worker3DLightsOn;
            Camera.onPostRender -= Worker3DLightsOff; Camera.onPostRender += Worker3DLightsOff;

            _w3Root = new GameObject("Worker").transform;
            _w3Root.SetParent(rig.transform, false);
            var model = Instantiate(_w3Prefab, _w3Root, false);
            _w3Model = model.transform;
            var anim = model.GetComponent<Animation>();
            if (anim != null) Destroy(anim); // elle örneklenir
            var tex = Resources.Load<Texture2D>("Models/Worker/worker_color");
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (_w3Mat == null)
                {
                    _w3Mat = new Material(r.sharedMaterial) { name = "WorkerMat" };
                    if (tex != null) _w3Mat.mainTexture = tex;
                    _w3Mat.color = Color.white;
                    if (_w3Mat.HasProperty("_Glossiness")) _w3Mat.SetFloat("_Glossiness", 0.22f);
                    if (_w3Mat.HasProperty("_Metallic")) _w3Mat.SetFloat("_Metallic", 0f);
                }
                r.sharedMaterial = _w3Mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
            foreach (var tr in model.GetComponentsInChildren<Transform>(true))
            {
                tr.gameObject.layer = WorkerLayer;
                if (_w3Hips == null && tr.name.EndsWith("Hips")) _w3Hips = tr;
                if (_w3FootL == null && tr.name.EndsWith("LeftFoot")) _w3FootL = tr;
                if (_w3FootR == null && tr.name.EndsWith("RightFoot")) _w3FootR = tr;
                if (_w3ToeL == null && tr.name.EndsWith("LeftToeBase")) _w3ToeL = tr;
                if (_w3ToeR == null && tr.name.EndsWith("RightToeBase")) _w3ToeR = tr;
            }
            if (_w3Hips != null) _w3Hips0 = _w3Hips.localPosition;
            // Boy: modelin yüksekliği WorkerHeight hücre olsun; ayaklar tutamakta.
            var bb = new Bounds(); bool first = true;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) { if (first) { bb = r.bounds; first = false; } else bb.Encapsulate(r.bounds); }
            float hgt = Mathf.Max(0.01f, bb.size.y);
            _w3Model.localScale = Vector3.one * (WorkerHeight / hgt);
            _w3Model.localPosition = new Vector3(0f, -(bb.min.y - _w3Root.position.y) * (WorkerHeight / hgt), 0f);

            _w3Clips.Clear();
            foreach (var n in new[] { "idle", "walk", "push", "happy", "victory" })
                foreach (var c in Resources.LoadAll<AnimationClip>("Models/Worker/worker@" + n))
                    if (c != null && !c.name.StartsWith("__preview__")) { _w3Clips[n] = c; break; }

            _w3View = UiFactory.Rect("Worker3D", _snakeBody).gameObject.AddComponent<RawImage>();
            _w3View.raycastTarget = false;
            return true;
        }

        private static Light WorkerLight(string name, Transform parent, float intensity, Vector3 dir, Color color)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.type = LightType.Directional;
            l.intensity = intensity;
            l.color = color;
            l.cullingMask = 1 << WorkerLayer;
            l.shadows = LightShadows.None;
            l.transform.rotation = Quaternion.LookRotation(dir.normalized);
            return l;
        }

        private void Worker3DLightsOn(Camera c) { if (c == _w3Cam && _w3Lights != null) foreach (var l in _w3Lights) if (l != null) l.enabled = true; }
        private void Worker3DLightsOff(Camera c) { if (c == _w3Cam && _w3Lights != null) foreach (var l in _w3Lights) if (l != null) l.enabled = false; }

        private void Worker3DKill()
        {
            Camera.onPreCull -= Worker3DLightsOn;
            Camera.onPostRender -= Worker3DLightsOff;
            _w3Lights = null;
            if (_w3Rig != null) Destroy(_w3Rig);
            _w3Rig = null; _w3Cam = null; _w3Root = null; _w3Model = null; _w3Hips = null; _w3FootL = null; _w3FootR = null; _w3ToeL = null; _w3ToeR = null;
            if (_w3Mat != null) Destroy(_w3Mat);
            _w3Mat = null;
            if (_w3Rt != null) { _w3Rt.Release(); Destroy(_w3Rt); }
            _w3Rt = null;
            if (_w3View != null) Destroy(_w3View.gameObject);
            _w3View = null;
            _w3Clip = null;
        }

        private void Worker3DLayout(System.Func<Vector2, Vector2> cell, float cs, int w, int h, float t)
        {
            if (!Worker3DReady()) return;
            var root = (RectTransform)transform;
            Vector2 a = cell(new Vector2(-0.6f, -1.2f)), b = cell(new Vector2(w - 0.4f, h + CageH + 0.2f));
            Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b), size = max - min, mid = (min + max) * 0.5f;
            var vr = _w3View.rectTransform;
            vr.anchorMin = vr.anchorMax = new Vector2(0.5f, 0.5f);
            vr.pivot = new Vector2(0.5f, 0.5f);
            vr.localRotation = Quaternion.identity;
            vr.sizeDelta = size;
            vr.position = root.TransformPoint(mid);
            vr.SetAsLastSibling();
            float ppu = 1.25f * Mathf.Max(PixelsPerCanvasUnit(root), 1f);
            int pw = Mathf.Clamp(Mathf.CeilToInt(size.x * ppu), 16, 2048), ph = Mathf.Clamp(Mathf.CeilToInt(size.y * ppu), 16, 2048);
            if (_w3Rt == null || Mathf.Abs(_w3Rt.width - pw) > 2 || Mathf.Abs(_w3Rt.height - ph) > 2)
            {
                if (_w3Rt != null) { _w3Cam.targetTexture = null; _w3Rt.Release(); Destroy(_w3Rt); }
                _w3Rt = new RenderTexture(pw, ph, 24, RenderTextureFormat.ARGB32)
                {
                    antiAliasing = 4, useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "WorkerRT",
                };
                _w3Cam.targetTexture = _w3Rt;
                _w3View.texture = _w3Rt;
            }
            _w3Cam.orthographicSize = size.y / cs * 0.5f;
            _w3Cam.aspect = size.x / size.y;

            // Konum: kafeste bekleyiş → çıkış hücresine yürüyüş → tahta.
            int cx = w / 2;
            var cage = new Vector2(cx, h + 0.55f);
            Vector2 c;
            Vector2Int dir = _wDir;
            int animKind = _wAnim;
            if (_wIdle) { c = cage; dir = new Vector2Int(0, 1); }
            else if (_wExit < 1f) { c = Vector2.Lerp(cage, _wPos, Mathf.SmoothStep(0f, 1f, _wExit)); dir = new Vector2Int(0, -1); animKind = _snakeDoor < 1f ? 0 : 1; if (_snakeDoor < 1f) dir = new Vector2Int(0, 1); }
            else c = _wPos;
            var p = (cell(c) - mid) / cs;
            // 2026-12-08 (kullanıcı: "işçinin hücre hücre ilerlemesini sağla ve işçi kasaların üstüne çıkmasın kasanın sınırını geçmesin"):
            // Sonra (kullanıcı: "İşçi hücrenin tam ortasında duracak ilerletildiğinde ise yine geçeceği hücrenin ortasına gidecek. Ayaklar
            // hücrenin ortasında olacak üst beden kafa ortalamasada olur"): kök = iki ayağın ortası = hücre merkezi.
            _w3Root.localPosition = new Vector3(p.x, p.y, -0.2f);
            float tilt = WorkerTilt * Mathf.Deg2Rad;
            var up = new Vector3(0f, Mathf.Cos(tilt), -Mathf.Sin(tilt));
            // Ekranda yukarı = satır dizini azalır.
            var f2 = new Vector2(dir.x, -dir.y);
            Vector3 fwd = new Vector3(f2.x, f2.y * Mathf.Sin(tilt), f2.y * Mathf.Cos(tilt));
            if (fwd.sqrMagnitude < 0.01f) fwd = new Vector3(0f, -Mathf.Sin(tilt), -Mathf.Cos(tilt));
            var want = Quaternion.LookRotation(fwd.normalized, up);
            _w3Root.localRotation = Quaternion.Slerp(_w3Root.localRotation, want, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 18f));

            // Animasyon: elle örnekle, kalçanın yatay kaymasını sil (yerinde oynar).
            string clip = animKind == 1 ? "walk" : animKind == 2 ? "push" : animKind == 3 ? "happy" : animKind == 4 ? "victory" : "idle";
            if (!_w3Clips.ContainsKey(clip)) clip = "idle";
            if (clip != _w3Clip) { _w3Clip = clip; _w3ClipT = 0f; }
            _w3ClipT += Time.unscaledDeltaTime * (clip == "walk" ? 1.25f : 1f);
            if (_w3Clips.TryGetValue(clip, out var ac) && ac != null && _w3Model != null)
            {
                float len = Mathf.Max(0.01f, ac.length);
                ac.SampleAnimation(_w3Model.gameObject, Mathf.Repeat(_w3ClipT, len));
                if (_w3Hips != null) { var hp = _w3Hips.localPosition; _w3Hips.localPosition = new Vector3(_w3Hips0.x, hp.y, _w3Hips0.z); }
                // İki ayağın ortası kökün tam üstünde (modelin merkezi ayaklarda olmasa da işçi hücresinin ortasında durur).
                if (_w3FootL != null && _w3FootR != null)
                {
                    var fl = _w3Root.InverseTransformPoint(0.5f * (_w3FootL.position + _w3FootR.position));
                    var mp = _w3Model.localPosition;
                    _w3Model.localPosition = new Vector3(mp.x - fl.x, mp.y, mp.z - fl.z);
                    // 2026-12-08 (kullanıcı: "İşçinin ayakları hem yatayda hem dikeyde hücrenin tam ortasında olsun"): eğik bakışta bilek
                    // yüksekliği ve ayak boyu ayakları ekranda hücre merkezinden kaydırıyordu; ayakların (bilek + parmak) ekrandaki ortası
                    // hücre merkezine oturtulur (işçi kamerası dik izdüşüm, kafes uzayında x/y = ekran).
                    var feet = 0.5f * (_w3FootL.position + _w3FootR.position);
                    if (_w3ToeL != null && _w3ToeR != null) feet = 0.5f * (feet + 0.5f * (_w3ToeL.position + _w3ToeR.position));
                    var fr = _w3Rig.transform.InverseTransformPoint(feet);
                    var rp = _w3Root.localPosition;
                    _w3Root.localPosition = new Vector3(rp.x + (p.x - fr.x), rp.y + (p.y - fr.y), rp.z);
                }
            }
        }
    }
}
