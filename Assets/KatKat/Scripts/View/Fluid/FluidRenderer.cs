using System.Collections.Generic;
using UnityEngine;

namespace KatKat.View.Fluid
{
    /// <summary>
    /// 2026-12-01 tank prototipi: kesintisiz su yüzeyi. Simülasyon hücreleri oyuncuya gösterilmez: kütle/hız/engel bir yarım-kesinlik
    /// dokuya aktarılır (satır 0 altta), KatKatFluidGrid ile ekran çözünürlüğünde yumuşatılmış yoğunluk dokusuna basılır (sıçrama
    /// damlaları da eklenir), KatKatFluid tek bir ekran katmanında yüzeyi çizer (eşik, normal, kırılma, akış çizgileri, köpük).
    /// Kare başına ayırma yok (diziler ve ağlar yeniden kullanılır).
    /// </summary>
    /// <summary>Tanktaki su kütlesi (aynı yüzeyle çizilir): dikdörtgen (sol, sağ, taban), yüzey y, delik, debi 0–1, dalga.</summary>
    public struct FluidTankBody
    {
        public float Left, Right, Bottom, Surface, HoleX, HoleW, Flow, Amp;
    }

    public sealed class FluidRenderer
    {
        private readonly Transform _parent;
        private readonly int _order;
        private Material _gridMat, _surfaceMat, _splatMat, _tankMat;
        private Texture2D _gridTex;
        private ushort[] _px;
        private RenderTexture _rt;
        private Mesh _quad, _gridQuad, _drops;
        private MeshRenderer _surface;
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Vector2> _uv = new List<Vector2>();
        private readonly List<int> _ix = new List<int>();
        private readonly System.Diagnostics.Stopwatch _sw = new System.Diagnostics.Stopwatch();

        /// <summary>0 normal, 1 engel maskesi, 2 akış yönü.</summary>
        public int DebugView;
        public float RenderMs { get; private set; }
        public bool Ready => _surfaceMat != null;

        public FluidRenderer(Transform parent, int sortingOrder)
        {
            _parent = parent;
            _order = sortingOrder;
            var g = Res.Load<Shader>("Shaders/KatKatFluidGrid");
            var s = Res.Load<Shader>("Shaders/KatKatFluid");
            var p = Res.Load<Shader>("Shaders/KatKatFluidSplat");
            var tk = Res.Load<Shader>("Shaders/KatKatFluidTank");
            if (tk != null) _tankMat = new Material(tk) { hideFlags = HideFlags.DontSave };
            if (g == null || s == null || p == null) { Debug.LogError("[KatKat] sıvı gölgelendiricileri yok"); return; }
            _gridMat = new Material(g) { hideFlags = HideFlags.DontSave };
            _surfaceMat = new Material(s) { hideFlags = HideFlags.DontSave };
            _splatMat = new Material(p) { hideFlags = HideFlags.DontSave };
        }

        public void SetActive(bool on) { if (_surface != null) _surface.gameObject.SetActive(on); }

        /// <summary>Kütle (R), hız (G, B: hücre/adım; B aşağı +) ve engel (A) dokusu.</summary>
        private void Upload(FluidWorld w)
        {
            int W = w.W, H = w.H;
            if (_gridTex == null || _gridTex.width != W || _gridTex.height != H)
            {
                if (_gridTex != null) Object.DestroyImmediate(_gridTex);
                _gridTex = new Texture2D(W, H, TextureFormat.RGBAHalf, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave, name = "fluid_grid" };
                _px = new ushort[W * H * 4];
            }
            var sim = w.Sim;
            ushort one = Mathf.FloatToHalf(1f), zero = Mathf.FloatToHalf(0f);
            for (int y = 0; y < H; y++)
            {
                int row = (H - 1 - y) * W;
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x, o = (row + x) * 4;
                    float m = sim.Mass[i];
                    _px[o] = m > 0f ? Mathf.FloatToHalf(m) : zero;
                    _px[o + 1] = m > 0.001f ? Mathf.FloatToHalf(sim.Vx[i]) : zero;
                    _px[o + 2] = m > 0.001f ? Mathf.FloatToHalf(sim.Vy[i]) : zero;
                    _px[o + 3] = sim.Solid[i] != 0 ? one : zero;
                }
            }
            _gridTex.SetPixelData(_px, 0);
            _gridTex.Apply(false, false);
        }

        private static Mesh MakeQuad(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(new List<Vector3> { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) });
            m.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            m.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
            return m;
        }

        public void Render(FluidWorld w, Camera cam, FluidSplashFX fx, string kind, float z, FluidTankBody? tank = null)
        {
            if (!Ready || w == null || cam == null) return;
            _sw.Restart();
            var P = w.Profile;
            Upload(w);
            int rw = Mathf.Max(64, Mathf.RoundToInt(cam.pixelWidth * P.RenderScale)), rh = Mathf.Max(64, Mathf.RoundToInt(cam.pixelHeight * P.RenderScale));
            if (_rt == null || _rt.width != rw || _rt.height != rh)
            {
                if (_rt != null) _rt.Release();
                _rt = new RenderTexture(rw, rh, 0, RenderTextureFormat.ARGBHalf) { name = "fluid_density", hideFlags = HideFlags.DontSave };
                _rt.Create();
            }
            if (_quad == null) _quad = MakeQuad("fluid_quad");
            if (_gridQuad == null) _gridQuad = MakeQuad("fluid_grid_quad");
            var r = w.WorldRect;
            // Yoğunluk dokusu: ızgara dörtgeni (yumuşatılmış kütle + hız), sonra sıçrama damlaları.
            _gridMat.SetTexture("_GridTex", _gridTex);
            _gridMat.SetVector("_GridTexel", new Vector4(1f / w.W, 1f / w.H, 0f, 0f));
            _gridMat.SetFloat("_Smooth", P.SurfaceSmoothing);
            _gridMat.SetFloat("_Gain", P.DensityGain);
            var prev = RenderTexture.active;
            RenderTexture.active = _rt;
            GL.Clear(true, true, Color.clear);
            GL.PushMatrix();
            GL.LoadProjectionMatrix(GL.GetGPUProjectionMatrix(cam.projectionMatrix, true));
            GL.modelview = cam.worldToCameraMatrix;
            _gridMat.SetPass(0);
            Graphics.DrawMeshNow(_gridQuad, Matrix4x4.TRS(new Vector3(r.center.x, r.center.y, 0f), Quaternion.identity, new Vector3(r.width, r.height, 1f)));
            if (tank is FluidTankBody tb && _tankMat != null && tb.Surface > tb.Bottom)
            {
                // Tank suyu: aynı yoğunluk dokusuna (akan suyla tek yüzey; delikte dikiş yok).
                float top = tb.Surface + tb.Amp * 3f;
                _tankMat.SetFloat("_Surface", tb.Surface); _tankMat.SetFloat("_HoleX", tb.HoleX); _tankMat.SetFloat("_HoleW", tb.HoleW);
                _tankMat.SetFloat("_Flow", tb.Flow); _tankMat.SetFloat("_Amp", tb.Amp); _tankMat.SetFloat("_Gain", P.DensityGain * 1.15f);
                _tankMat.SetFloat("_Soft", w.Sy * 0.8f);
                _tankMat.SetPass(0);
                Graphics.DrawMeshNow(_gridQuad, Matrix4x4.TRS(new Vector3((tb.Left + tb.Right) * 0.5f, (tb.Bottom + top) * 0.5f, 0f), Quaternion.identity, new Vector3(tb.Right - tb.Left, top - tb.Bottom, 1f)));
            }
            if (fx != null && fx.Count > 0)
            {
                if (_drops == null) { _drops = new Mesh { name = "fluid_drops" }; _drops.MarkDynamic(); }
                _v.Clear(); _uv.Clear(); _ix.Clear();
                float rad = w.Sx * 1.6f;
                for (int i = 0; i < fx.Count; i++)
                {
                    var p = fx.Pos[i];
                    int k = _v.Count;
                    _v.Add(new Vector3(p.x - rad, p.y - rad)); _v.Add(new Vector3(p.x + rad, p.y - rad)); _v.Add(new Vector3(p.x + rad, p.y + rad)); _v.Add(new Vector3(p.x - rad, p.y + rad));
                    _uv.Add(new Vector2(0, 0)); _uv.Add(new Vector2(1, 0)); _uv.Add(new Vector2(1, 1)); _uv.Add(new Vector2(0, 1));
                    _ix.Add(k); _ix.Add(k + 2); _ix.Add(k + 1); _ix.Add(k); _ix.Add(k + 3); _ix.Add(k + 2);
                }
                _drops.Clear();
                _drops.SetVertices(_v); _drops.SetUVs(0, _uv); _drops.SetTriangles(_ix, 0);
                _splatMat.SetPass(0);
                Graphics.DrawMeshNow(_drops, Matrix4x4.identity);
            }
            GL.PopMatrix();
            RenderTexture.active = prev;

            // Yüzey katmanı (kameranın tamamı).
            if (_surface == null)
            {
                var go = new GameObject("FluidSurface");
                go.transform.SetParent(_parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = _quad;
                _surface = go.AddComponent<MeshRenderer>();
                _surface.sharedMaterial = _surfaceMat;
                _surface.sortingOrder = _order;
            }
            float ch = cam.orthographicSize, cw = ch * cam.aspect;
            var cp = cam.transform.position;
            _surface.transform.position = new Vector3(cp.x, cp.y, z);
            _surface.transform.localScale = new Vector3(cw * 2f, ch * 2f, 1f);
            var m = _surfaceMat;
            m.SetTexture("_FluidTex", _rt);
            m.SetTexture("_GridTex", _gridTex);
            m.SetVector("_GridRect", new Vector4(r.xMin, r.yMin, r.width, r.height));
            m.SetVector("_CamRect", new Vector4(cp.x - cw, cp.y - ch, cw * 2f, ch * 2f));
            m.SetVector("_Texel", new Vector4(1.5f / rw, 1.5f / rh, 0f, 0f));
            m.SetFloat("_FlipY", SystemInfo.graphicsUVStartsAtTop ? 1f : 0f);
            m.SetFloat("_CellSize", w.Sx);
            float k2 = kind == "gravel" ? 1f : kind == "sand" ? 2f : 0f;
            m.SetFloat("_Kind", k2);
            if (k2 == 0f) { m.SetColor("_Shallow", P.WaterColor); m.SetColor("_Deep", P.WaterDepthColor); }
            else if (k2 == 1f) { m.SetColor("_Shallow", new Color(0.66f, 0.64f, 0.6f, 1f)); m.SetColor("_Deep", new Color(0.4f, 0.38f, 0.35f, 1f)); }
            else { m.SetColor("_Shallow", new Color(0.96f, 0.82f, 0.52f, 1f)); m.SetColor("_Deep", new Color(0.82f, 0.62f, 0.32f, 1f)); }
            m.SetFloat("_Transparency", P.WaterTransparency);
            m.SetFloat("_Threshold", P.SurfaceThreshold);
            m.SetFloat("_Tension", P.SurfaceTension);
            m.SetFloat("_Highlight", P.SurfaceHighlight);
            m.SetFloat("_WaveAmp", P.WaveAmplitude);
            m.SetFloat("_WaveFreq", P.WaveFrequency);
            m.SetFloat("_FlowSpeed", P.FlowTextureSpeed);
            m.SetFloat("_Refract", P.RefractionIntensity);
            m.SetFloat("_Foam", P.FoamThreshold);
            m.SetFloat("_Bubble", P.BubbleDensity);
            m.SetFloat("_DebugView", DebugView);
            _sw.Stop();
            RenderMs = (float)_sw.Elapsed.TotalMilliseconds;
        }
    }
}
