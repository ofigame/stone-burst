using System;
using System.Collections.Generic;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-04 gerçek 3D tahta (yalnız test; kullanıcı: "taşların tepsiye olan gölgeleri su yansıması gibi. direkt gölge değil. taşın
    /// şeklinde su yansıması gibi"): tepsi iç zemininde düzlem yansıması. Tahta kamerası zemini çizerken (OnWillRenderObject) zemin
    /// düzleminde aynalanmış ikinci kamera yalnız taşları düşük çözünürlüklü dokuya çizer; zemin gölgelendiricisi (KatKat/Board3DFloor)
    /// dokuyu ekran koordinatıyla yumuşak ve soluk basar. Tepsi, zemin, yuvalar yansımada gizlenir.
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(MeshRenderer))]
    public sealed class FloorReflection3D : MonoBehaviour
    {
        public Camera Source;
        /// <summary>Yansımada gizlenecek çiziciler (tepsi, yuvalar, zemin gölgesi).</summary>
        public Func<IEnumerable<Renderer>> Hidden;
        public int CullingMask;
        /// <summary>Doku çözünürlüğü (kaynak doku boyunun oranı; düşük = daha yumuşak).</summary>
        public float Scale = 0.5f;
        /// <summary>Doluysa yansıma bu yerine koyma gölgelendiricisiyle çizilir (RenderType eşleşmesi): renk yerine zeminden yüksekliğe
        /// göre sönen koyuluk maskesi (2026-12-04 yansıma biçimli gölge).</summary>
        public Shader Replacement;
        public float FadeHeight = 0.9f;
        private static readonly int FloorYId = Shader.PropertyToID("_KatKatReflFloorY"), FadeId = Shader.PropertyToID("_KatKatReflFade");

        private Camera _cam;
        private RenderTexture _rt;
        private Renderer _self;
        private static bool _inside;
        private static readonly int ReflId = Shader.PropertyToID("_ReflTex");
        private readonly List<Renderer> _off = new List<Renderer>();

        private void OnWillRenderObject()
        {
            var cur = Camera.current;
            if (_inside || cur == null || cur != Source || !enabled) return;
            if (_self == null) _self = GetComponent<Renderer>();
            int w = Mathf.Max(16, Mathf.RoundToInt(cur.pixelWidth * Scale)), h = Mathf.Max(16, Mathf.RoundToInt(cur.pixelHeight * Scale));
            if (_rt == null || _rt.width != w || _rt.height != h)
            {
                if (_rt != null) { _rt.Release(); Kill(_rt); }
                _rt = new RenderTexture(w, h, 16, RenderTextureFormat.ARGB32) { name = "FloorReflection", filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
                _rt.Create();
            }
            if (_cam == null)
            {
                var go = new GameObject("ReflectionCamera") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                _cam = go.AddComponent<Camera>();
                _cam.enabled = false;
            }
            _inside = true;
            try
            {
                _cam.CopyFrom(cur);
                _cam.targetTexture = _rt;
                _cam.clearFlags = CameraClearFlags.SolidColor;
                _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                _cam.cullingMask = CullingMask;
                _cam.allowMSAA = false;
                // Zemin düzlemi (dünya): y = zemin.
                Vector3 pos = transform.position, normal = Vector3.up;
                float d = -Vector3.Dot(normal, pos);
                var plane = new Vector4(normal.x, normal.y, normal.z, d);
                _cam.worldToCameraMatrix = cur.worldToCameraMatrix * Reflection(plane);
                // Eğik yakın düzlem: zeminin altı (yansımada yukarısı) kırpılır.
                // Zemin dörtgeni de kırpılsın (düzlemin biraz üstünden).
                var cpos = _cam.worldToCameraMatrix.MultiplyPoint(pos + normal * 0.01f);
                var cnormal = _cam.worldToCameraMatrix.MultiplyVector(normal).normalized;
                var clip = new Vector4(cnormal.x, cnormal.y, cnormal.z, -Vector3.Dot(cpos, cnormal));
                _cam.projectionMatrix = cur.CalculateObliqueMatrix(clip);
                _off.Clear();
                if (Hidden != null)
                    foreach (var r in Hidden())
                        if (r != null && r.enabled) { r.enabled = false; _off.Add(r); }
                bool inv = GL.invertCulling;
                GL.invertCulling = !inv;
                if (Replacement != null)
                {
                    Shader.SetGlobalFloat(FloorYId, pos.y);
                    Shader.SetGlobalFloat(FadeId, Mathf.Max(0.01f, FadeHeight));
                    _cam.RenderWithShader(Replacement, "RenderType");
                }
                else _cam.Render();
                GL.invertCulling = inv;
            }
            finally
            {
                foreach (var r in _off) if (r != null) r.enabled = true;
                _inside = false;
            }
            _self.sharedMaterial.SetTexture(ReflId, _rt);
        }

        private static Matrix4x4 Reflection(Vector4 p)
        {
            var m = Matrix4x4.identity;
            m.m00 = 1f - 2f * p.x * p.x; m.m01 = -2f * p.x * p.y; m.m02 = -2f * p.x * p.z; m.m03 = -2f * p.w * p.x;
            m.m10 = -2f * p.y * p.x; m.m11 = 1f - 2f * p.y * p.y; m.m12 = -2f * p.y * p.z; m.m13 = -2f * p.w * p.y;
            m.m20 = -2f * p.z * p.x; m.m21 = -2f * p.z * p.y; m.m22 = 1f - 2f * p.z * p.z; m.m23 = -2f * p.w * p.z;
            return m;
        }

        private void OnDestroy()
        {
            if (_rt != null) { _rt.Release(); Kill(_rt); }
            if (_cam != null) Kill(_cam.gameObject);
        }

        private static void Kill(UnityEngine.Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
    }
}
