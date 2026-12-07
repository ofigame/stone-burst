using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-07 (kullanıcı: "yılanı 3d oluşturayım. ve tek parça görünümü olsun"): yılan ayrı katmanda kendi kamerasıyla
    /// RenderTexture'a çizilir (StoneShowcase yöntemi), tuvalde eski halkaların yerinde durur. Gövde yol boyunca kıvrılan tek parça
    /// bir borudur (kullanıcının pul dokusu, karın şeridi üstte), kuyruğa doğru incelir; başta kullanıcının 3D baş modeli (yüzü oyuncuya
    /// dönük, ağzı gittiği yöne, gözleri gövde tarafında). Model ya da malzeme yoksa 2D görsele düşülür.
    /// </summary>
    public sealed partial class HudView
    {
        // 2026-12-07: 26 (30 tahta taşlarının katmanı, BoardVisualSettings.StoneLayer; ışıkları ondan ayırınca taşlar kararıyordu).
        private const int SnakeLayer = 26;
        private static readonly Vector3 SnakeRigOrigin = new Vector3(0f, -800f, 0f);
        private const float SnakeR = 0.19f;        // gövde yarıçapı (hücre); 2026-12-07 kullanıcı: "yılan daha ince olsun" (0.27→0.19)
        private const float SnakeHeadScale = 3.5f; // baş genişliği / gövde yarıçapı
        private const float SnakeHeadTilt = 28f;   // yüz, gittiği yöne bu kadar eğilir

        private GameObject _s3Rig;
        private Camera _s3Cam;
        private RenderTexture _s3Rt;
        private RawImage _s3View;
        private Mesh _s3Mesh;
        private Transform _s3Head;
        // Yandan geçişte karşı kenarda çizilen kopya (aynı boru ağı, ikinci baş).
        private Transform _s3TubeGhost, _s3HeadGhost;
        private Material _s3BodyMat, _s3HeadMat;
        private bool _s3Failed;
        private static GameObject _s3HeadPrefab;
        private static Material _s3BodySrc, _s3HeadSrc;

        private readonly List<Vector2> _s3Rings = new List<Vector2>();
        private readonly List<Vector2> _s3Pts = new List<Vector2>();
        private readonly List<Vector2> _s3Tmp = new List<Vector2>();
        private readonly List<Vector3> _s3V = new List<Vector3>();
        private readonly List<Vector3> _s3N = new List<Vector3>();
        private readonly List<Vector2> _s3Uv = new List<Vector2>();
        private readonly List<int> _s3Tri = new List<int>();

        private bool Snake3DReady()
        {
            if (_s3Failed) return false;
            if (_s3Rig != null && _s3View != null) return true;
            if (_s3HeadPrefab == null) _s3HeadPrefab = Resources.Load<GameObject>("Models/Snake/head");
            if (_s3BodySrc == null) _s3BodySrc = Resources.Load<Material>("Models/Snake/body");
            if (_s3HeadSrc == null) _s3HeadSrc = Resources.Load<Material>("Models/Snake/head");
            if (_s3HeadPrefab == null || _s3BodySrc == null || _s3HeadSrc == null || _snakeBody == null) { _s3Failed = true; return false; }
            Snake3DKill();

            var rig = new GameObject("SnakeRig");
            if (transform.parent != null) rig.transform.SetParent(transform.parent, false);
            rig.transform.position = SnakeRigOrigin;
            rig.transform.rotation = Quaternion.identity;
            rig.transform.localScale = Vector3.one;
            _s3Rig = rig;

            _s3Cam = new GameObject("SnakeCam").AddComponent<Camera>();
            _s3Cam.transform.SetParent(rig.transform, false);
            _s3Cam.transform.localPosition = new Vector3(0f, 0f, -10f);
            _s3Cam.transform.localRotation = Quaternion.identity;
            _s3Cam.orthographic = true;
            _s3Cam.nearClipPlane = 0.1f;
            _s3Cam.farClipPlane = 20f;
            _s3Cam.clearFlags = CameraClearFlags.SolidColor;
            _s3Cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _s3Cam.cullingMask = 1 << SnakeLayer;
            // Kendisi çizer (oyun kamerasından önce); arayüz yerleşimi sırasında elle Render çağrısı editörü çökertebiliyor.
            _s3Cam.depth = -50f;
            _s3Cam.enabled = true;

            var key = SnakeLight("Key", rig.transform, 0.72f, new Vector3(0.45f, -0.55f, 1f));
            var fill = SnakeLight("Fill", rig.transform, 0.25f, new Vector3(-0.6f, 0.4f, 1f));
            key.color = new Color(1f, 0.97f, 0.9f);
            // Sahnenin (tahta) ışıkları yılan katmanını aydınlatmasın: renk solup beyazlaşıyordu (2026-12-07 "şerit beyaz parlaklığı azaltalım").
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.transform.parent != rig.transform) l.cullingMask &= ~(1 << SnakeLayer);
            fill.color = new Color(0.8f, 0.85f, 1f);
            // 2026-12-07 (kullanıcı: "Yılan bölümünde blok indirirken tüm tahtadaki taşların ışığı sönmüş gibi karanlıktalar"): yılan
            // ışıkları sahnede açık kalınca tahtanın ana yönlü ışığı onlardan biri seçiliyor, taşlar kararıyordu. Işıklar yalnız yılan
            // kamerası çizerken açılır.
            _s3Lights = new[] { key, fill };
            key.enabled = fill.enabled = false;
            Camera.onPreCull -= Snake3DLightsOn; Camera.onPreCull += Snake3DLightsOn;
            Camera.onPostRender -= Snake3DLightsOff; Camera.onPostRender += Snake3DLightsOff;

            _s3BodyMat = new Material(_s3BodySrc);
            _s3HeadMat = new Material(_s3HeadSrc);

            var tube = new GameObject("SnakeTube");
            tube.transform.SetParent(rig.transform, false);
            tube.layer = SnakeLayer;
            _s3Mesh = new Mesh { name = "SnakeTube" };
            _s3Mesh.MarkDynamic();
            tube.AddComponent<MeshFilter>().sharedMesh = _s3Mesh;
            var tr = tube.AddComponent<MeshRenderer>();
            tr.sharedMaterial = _s3BodyMat;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;

            _s3Head = SnakeHeadObj("SnakeHead", rig.transform);
            _s3HeadGhost = SnakeHeadObj("SnakeHeadGhost", rig.transform);
            _s3HeadGhost.gameObject.SetActive(false);
            var ghost = new GameObject("SnakeTubeGhost");
            ghost.transform.SetParent(rig.transform, false);
            ghost.layer = SnakeLayer;
            ghost.AddComponent<MeshFilter>().sharedMesh = _s3Mesh;
            var gr = ghost.AddComponent<MeshRenderer>();
            gr.sharedMaterial = _s3BodyMat;
            gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gr.receiveShadows = false;
            _s3TubeGhost = ghost.transform;
            ghost.SetActive(false);

            _s3View = UiFactory.Rect("Snake3D", _snakeBody).gameObject.AddComponent<RawImage>();
            _s3View.raycastTarget = false;
            return true;
        }

        private Light[] _s3Lights;

        private Transform SnakeHeadObj(string name, Transform parent)
        {
            var head = new GameObject(name).transform;
            head.SetParent(parent, false);
            var model = Instantiate(_s3HeadPrefab, head, false);
            model.transform.localPosition = new Vector3(0f, -0.49f, 0f); // modelin ortası (taban y=0, boy ~0,98) tutamağa
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterial = _s3HeadMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = SnakeLayer;
            return head;
        }

        private void Snake3DLightsOn(Camera c) { if (c == _s3Cam && _s3Lights != null) foreach (var l in _s3Lights) if (l != null) l.enabled = true; }

        private void Snake3DLightsOff(Camera c) { if (c == _s3Cam && _s3Lights != null) foreach (var l in _s3Lights) if (l != null) l.enabled = false; }

        private static Light SnakeLight(string name, Transform parent, float intensity, Vector3 dir)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.type = LightType.Directional;
            l.intensity = intensity;
            l.cullingMask = 1 << SnakeLayer;
            l.shadows = LightShadows.None;
            l.transform.rotation = Quaternion.LookRotation(dir.normalized);
            return l;
        }

        private void Snake3DKill()
        {
            Camera.onPreCull -= Snake3DLightsOn;
            Camera.onPostRender -= Snake3DLightsOff;
            _s3Lights = null;
            if (_s3Rig != null) Destroy(_s3Rig);
            _s3Rig = null; _s3Cam = null; _s3Head = null; _s3TubeGhost = null; _s3HeadGhost = null;
            if (_s3Mesh != null) Destroy(_s3Mesh);
            _s3Mesh = null;
            if (_s3BodyMat != null) Destroy(_s3BodyMat);
            if (_s3HeadMat != null) Destroy(_s3HeadMat);
            _s3BodyMat = _s3HeadMat = null;
            if (_s3Rt != null) { _s3Rt.Release(); Destroy(_s3Rt); }
            _s3Rt = null;
            if (_s3View != null) Destroy(_s3View.gameObject);
            _s3View = null;
        }

        /// <summary>
        /// 3D yılanı çizer; çizildiyse true (2D halkalar gizlenir). pts: baştan kuyruğa halka merkezleri (hücre biriminde, kafeste
        /// kıvrılmış); hideBelow altındakiler kafes tabanının altında, çizilmez.
        /// </summary>
        private bool Snake3DLayout(System.Func<Vector2, Vector2> cell, float cs, int w, int h, IList<Vector2> rings, float hideBelow,
            float shrink, float t, Vector2 headShake)
        {
            if (!Snake3DReady()) return false;
            var root = (RectTransform)transform;

            // Görüntü alanı: tahta + kafes (tuval biriminde). Yanlarda tam tahta kenarı: yandan geçen yılan kenarda kesilir, karşı
            // kenardaki kopyası görünür.
            Vector2 a = cell(new Vector2(-0.5f, -0.8f)), b = cell(new Vector2(w - 0.5f, h + CageH + 0.2f));
            Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b), size = max - min, mid = (min + max) * 0.5f;
            var vr = _s3View.rectTransform;
            vr.anchorMin = vr.anchorMax = new Vector2(0.5f, 0.5f);
            vr.pivot = new Vector2(0.5f, 0.5f);
            vr.localRotation = Quaternion.identity;
            vr.sizeDelta = size;
            vr.position = root.TransformPoint(mid);
            vr.SetAsLastSibling();

            // 2026-12-07 (kullanıcı: "yılanın görüntüsü kaliteli değil bozuk gibi duruyor net yüksek çözünürlüklü olsun"): görüntü
            // alanı ekrandaki pikselin (en az tuval birimi kadar; küçük editör penceresinde de net) 1,25 katı çizilir, ekrana mip ile
            // (yumuşak, tırtıksız) küçültülür.
            float ppu = 1.25f * Mathf.Max(PixelsPerCanvasUnit(root), 1f);
            int pw = Mathf.Clamp(Mathf.CeilToInt(size.x * ppu), 16, 2048), ph = Mathf.Clamp(Mathf.CeilToInt(size.y * ppu), 16, 2048);
            if (_s3Rt == null || Mathf.Abs(_s3Rt.width - pw) > 2 || Mathf.Abs(_s3Rt.height - ph) > 2)
            {
                if (_s3Rt != null) { _s3Cam.targetTexture = null; _s3Rt.Release(); Destroy(_s3Rt); }
                _s3Rt = new RenderTexture(pw, ph, 24, RenderTextureFormat.ARGB32)
                {
                    antiAliasing = 4, useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "SnakeRT",
                };
                _s3Cam.targetTexture = _s3Rt;
                _s3View.texture = _s3Rt;
            }
            _s3Cam.orthographicSize = size.y / cs * 0.5f;
            _s3Cam.aspect = size.x / size.y;

            // Yol: görünen halkalar (kafes tabanında kesilir), köşeler yumuşatılır, eşit aralıkla örneklenir.
            _s3Pts.Clear();
            bool cut = false;
            for (int i = 0; i < rings.Count; i++)
            {
                if (rings[i].y >= hideBelow) { cut = true; break; }
                _s3Pts.Add((cell(rings[i]) - mid) / cs);
            }
            bool any = _s3Pts.Count > 0;
            _s3Head.gameObject.SetActive(any);
            if (!any) { _s3Mesh.Clear(); _s3TubeGhost.gameObject.SetActive(false); _s3HeadGhost.gameObject.SetActive(false); return true; }
            // Kenardan taşan kısım varsa karşı kenarda kopya.
            float minX = float.MaxValue, maxX = float.MinValue;
            for (int i = 0; i < rings.Count && rings[i].y < hideBelow; i++) { minX = Mathf.Min(minX, rings[i].x); maxX = Mathf.Max(maxX, rings[i].x); }
            float wrapSign = minX < -0.3f ? 1f : maxX > w - 0.7f ? -1f : 0f;
            Vector2 wrapOff = wrapSign * (cell(new Vector2(w, 0f)) - cell(Vector2.zero)) / cs;
            if (_s3Pts.Count == 1) _s3Pts.Add(_s3Pts[0] + new Vector2(0f, -0.01f));
            for (int it = 0; it < 2; it++) Chaikin(_s3Pts, _s3Tmp);
            Resample(_s3Pts, _s3Tmp, 0.07f);

            float R = SnakeR * shrink;
            BuildTube(_s3Pts, R, !cut);

            // Baş: yüz oyuncuya dönük, gittiği yöne eğik; ağız önde, gözler gövde tarafında.
            Vector2 fwd = _s3Pts.Count > 1 ? (_s3Pts[0] - _s3Pts[1]).normalized : Vector2.up;
            float tilt = SnakeHeadTilt * Mathf.Deg2Rad;
            var face = (new Vector3(0f, 0f, -1f) * Mathf.Cos(tilt) + new Vector3(fwd.x, fwd.y, 0f) * Mathf.Sin(tilt)).normalized;
            // 2026-12-07 (kullanıcı: "ağız kısmı gövdesine bakıyor. gözler gövde tarafında olmalı"): ağız gittiği yöne, alın gövdeye.
            _s3Head.localRotation = Quaternion.LookRotation(face, -new Vector3(fwd.x, fwd.y, 0f));
            var hp = _s3Pts[0] + fwd * R * 0.35f + headShake / cs;
            _s3Head.localPosition = new Vector3(hp.x, hp.y, -R * 0.4f);
            _s3Head.localScale = Vector3.one * R * SnakeHeadScale; // 2026-12-07 kullanıcı: "kafasınıda küçült gövdesine uygun yap"
            bool ghostOn = wrapSign != 0f;
            _s3TubeGhost.gameObject.SetActive(ghostOn);
            _s3HeadGhost.gameObject.SetActive(ghostOn);
            if (ghostOn)
            {
                _s3TubeGhost.localPosition = new Vector3(wrapOff.x, wrapOff.y, 0f);
                _s3HeadGhost.localRotation = _s3Head.localRotation;
                _s3HeadGhost.localPosition = _s3Head.localPosition + new Vector3(wrapOff.x, wrapOff.y, 0f);
                _s3HeadGhost.localScale = _s3Head.localScale;
            }

            var tint = SnakeTint(Color.white, t, 0);
            if (_snakeParty01 >= 0f) // kutlamada altın parıltı
                tint = Color.Lerp(tint, new Color(1f, 0.86f, 0.35f), 0.55f * Mathf.Sin(Mathf.PI * _snakeParty01) * (0.5f + 0.5f * Mathf.Sin(t * 14f)));
            _s3BodyMat.color = tint;
            _s3HeadMat.color = tint;
            return true;
        }

        /// <summary>Tuval biriminin ekrandaki piksel karşılığı (tuval kamerası ve ölçekleyici dahil).</summary>
        private float PixelsPerCanvasUnit(RectTransform root)
        {
            var cam = _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, root.TransformPoint(Vector3.zero));
            Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, root.TransformPoint(new Vector3(0f, 100f, 0f)));
            float d = Vector2.Distance(a, b) / 100f;
            if (d > 0.01f) return d;
            return root.rect.height > 1f ? Screen.height / root.rect.height : 1f;
        }

        private static void Chaikin(List<Vector2> p, List<Vector2> tmp)
        {
            if (p.Count < 3) return;
            tmp.Clear();
            tmp.Add(p[0]);
            for (int i = 0; i + 1 < p.Count; i++)
            {
                tmp.Add(Vector2.Lerp(p[i], p[i + 1], 0.25f));
                tmp.Add(Vector2.Lerp(p[i], p[i + 1], 0.75f));
            }
            tmp.Add(p[p.Count - 1]);
            p.Clear();
            p.AddRange(tmp);
        }

        private static void Resample(List<Vector2> p, List<Vector2> tmp, float step)
        {
            tmp.Clear();
            tmp.Add(p[0]);
            float carry = 0f;
            for (int i = 0; i + 1 < p.Count; i++)
            {
                Vector2 a = p[i], b = p[i + 1];
                float len = Vector2.Distance(a, b);
                if (len < 1e-5f) continue;
                float s = step - carry;
                while (s <= len) { tmp.Add(Vector2.Lerp(a, b, s / len)); s += step; }
                carry = len - (s - step);
            }
            if (Vector2.Distance(tmp[tmp.Count - 1], p[p.Count - 1]) > step * 0.3f) tmp.Add(p[p.Count - 1]);
            p.Clear();
            p.AddRange(tmp);
        }

        /// <summary>Boru: halka başına M köşe; karın şeridi (dokunun ortası) kameraya bakar; kuyruk görünüyorsa sivrilir.</summary>
        private void BuildTube(List<Vector2> p, float R, bool tailTip)
        {
            const int M = 16;
            int n = p.Count;
            _s3V.Clear(); _s3N.Clear(); _s3Uv.Clear(); _s3Tri.Clear();
            float total = 0f;
            for (int i = 1; i < n; i++) total += Vector2.Distance(p[i - 1], p[i]);
            float taper = tailTip ? Mathf.Clamp(total * 0.4f, 0.35f, 1.4f) : 0.25f;
            float tipR = tailTip ? 0f : 0.55f;
            float vScale = 1f / (0.27f * 5.5f); // pul boyu inceltmeden önceki gibi
            var up = new Vector3(0f, 0f, -1f);
            float s = 0f;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) s += Vector2.Distance(p[i - 1], p[i]);
                Vector2 tg = i == 0 ? p[1] - p[0] : i == n - 1 ? p[n - 1] - p[n - 2] : p[i + 1] - p[i - 1];
                tg = tg.sqrMagnitude > 1e-8f ? tg.normalized : Vector2.down;
                var side = new Vector3(-tg.y, tg.x, 0f);
                float k = Mathf.Clamp01((total - s) / taper);
                float r = R * Mathf.Lerp(tipR, 1f, Mathf.Sqrt(k));
                // Kuyruk ucu: en son halka tam sivri.
                if (tailTip && i == n - 1) r = 0f;
                var c = new Vector3(p[i].x, p[i].y, 0f);
                for (int j = 0; j <= M; j++)
                {
                    float th = j / (float)M * Mathf.PI * 2f;
                    var d = side * Mathf.Cos(th) + up * Mathf.Sin(th);
                    _s3V.Add(c + d * r);
                    _s3N.Add(d);
                    // Görünen üst yarı, ekrandaki genişliğe göre dokunun tüm genişliği: karın şeridi ortada üçte bir, pullar yanlarda.
                    _s3Uv.Add(new Vector2(0.5f - Mathf.Cos(th) * 0.375f, s * vScale)); // pullar iri: dama deseni (moiré) oluşmaz
                }
            }
            for (int i = 0; i + 1 < n; i++)
                for (int j = 0; j < M; j++)
                {
                    int a = i * (M + 1) + j, b = a + 1, c2 = a + M + 1, d2 = c2 + 1;
                    _s3Tri.Add(a); _s3Tri.Add(c2); _s3Tri.Add(b);
                    _s3Tri.Add(b); _s3Tri.Add(c2); _s3Tri.Add(d2);
                }
            _s3Mesh.Clear();
            _s3Mesh.SetVertices(_s3V);
            _s3Mesh.SetNormals(_s3N);
            _s3Mesh.SetUVs(0, _s3Uv);
            _s3Mesh.SetTriangles(_s3Tri, 0);
            _s3Mesh.RecalculateBounds();
        }
    }
}
