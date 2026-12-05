using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-05 blok indirme suyu çizimi (kullanıcı: "oyun tahtamızın üst border kısmı tıpkı bir şelale gibi su boşaltacak … Suyun üst
    /// kısmı dalgalı olacak iç kısmı ise çok az tazyikli ve baloncuklu olacak duru bir su istiyorum"; "Taşlar 3d olduğu için suda ona
    /// göre olmalı").
    /// <para>Tek dinamik ağ: dolu hücre parçaları (gövde; yüzey köşeleri gölgelendiricide dalgalanır), üst kenardan dökülen şelale
    /// örtüsü ve dökülen sütunlara inen akıntılar, akıntının suya vurduğu yerde köpük, dipten tahliye olan sütunun altında akıntı.
    /// Su gövdesi zeminin hemen üstünde, taşların altında çizilir ve komşu taşın hücresine bir parça taşar (kullanıcı: "taşların oval
    /// kenarlarından dolayı suyun taşla olan sınırı göze hoş gelmiyor" → "ikisi birlikte"): taşın yuvarlak kenarı suyun içinde durur,
    /// sınırda hafif köpük ışıltısı vardır. Akıntı, köpük ve boru taşların üstünde kalır.</para>
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private MeshRenderer _waterMr;
        private Mesh _waterMesh;
        private float[] _pourS = new float[0], _drainS = new float[0];
        private float _sheetS, _pipeReach;
        private readonly List<Vector3> _wv = new List<Vector3>();
        private readonly List<Vector4> _wuv = new List<Vector4>();
        private readonly List<Color> _wc = new List<Color>();
        private readonly List<int> _wt = new List<int>();
        private float _waterLast = -1f;

        /// <summary>Su yüzeyinin dalga genliği (hücre boyu oranı) ve gövdenin yatay dilim sayısı.</summary>
        public const float WaveAmp = 0.035f;

        public void ClearWater()
        {
            if (_waterMr != null) _waterMr.gameObject.SetActive(false);
            _sheetS = _pipeReach = 0f;
            System.Array.Clear(_pourS, 0, _pourS.Length);
            System.Array.Clear(_drainS, 0, _drainS.Length);
            _waterLast = -1f;
        }

        private void EnsureWater()
        {
            if (_waterMr != null) { if (_waterMr.transform.parent != GridRoot) _waterMr.transform.SetParent(GridRoot, false); return; }
            var sh = Resources.Load<Shader>("Shaders/KatKatWater");
            if (sh == null) return;
            var go = new GameObject("Water");
            go.layer = FloorLayer;
            go.transform.SetParent(GridRoot, false);
            _waterMesh = new Mesh { name = "Water", hideFlags = HideFlags.DontSave };
            _waterMesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = _waterMesh;
            _waterMr = go.AddComponent<MeshRenderer>();
            _waterMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _waterMr.receiveShadows = false;
            _waterMr.sharedMaterial = new Material(sh) { name = "Water", hideFlags = HideFlags.DontSave, renderQueue = 3030 };
        }

        /// <summary>Suyu çizer (her su adımında).</summary>
        public void SetWater(DropWater w)
        {
            if (w == null || GridRoot == null || _rows <= 0 || w.W != _cols || w.H != _rows) return;
            EnsureWater();
            if (_waterMr == null) return;
            _waterMr.gameObject.SetActive(true);
            float now = Time.time;
            float dt = _waterLast < 0f ? 0f : Mathf.Clamp(now - _waterLast, 0f, 0.1f);
            _waterLast = now;
            if (_pourS.Length != _cols) { _pourS = new float[_cols]; _drainS = new float[_cols]; }
            bool any = false;
            for (int x = 0; x < _cols; x++)
            {
                _pourS[x] = Mathf.MoveTowards(_pourS[x], w.PourCol[x] > 0f ? 1f : 0f, dt * (w.PourCol[x] > 0f ? 6f : 2.5f));
                _drainS[x] = Mathf.MoveTowards(_drainS[x], w.DrainCol[x] > 0f ? 1f : 0f, dt * (w.DrainCol[x] > 0f ? 6f : 2.5f));
                any |= w.PourCol[x] > 0f;
            }
            _sheetS = Mathf.MoveTowards(_sheetS, any ? 1f : 0f, dt * (any ? 4f : 1.2f));

            var s = S;
            float cx = s.CellSizeX, cz = s.CellSizeZ;
            float gridHalf = 0.5f * (_rows * cz - s.CellGap);
            float y0 = DropBlocks.Layers * s.LayerStep + 0.02f;
            _waterMr.sharedMaterial.SetFloat("_Cell", cx * Mathf.Abs(GridRoot.lossyScale.x));
            _wv.Clear(); _wuv.Clear(); _wc.Clear(); _wt.Clear();

            // Gövde: ince ağ suyu dokuya yazılır, tahta boyunca tek yüzey çizilir; gölgelendirici dokuyu yumuşak süzer (hücre sınırı
            // yok, yüzey kıvrılarak eğimlenir).
            FillWaterTex(w);
            float gx = _cols * cx * 0.5f, gz = _rows * cz * 0.5f;
            {
                int q = _wv.Count;
                var c = new Color(1f, 1f, 1f, 1f);
                const float yb = 0.03f; // zeminin hemen üstü: taşlar suyun üstünde
                _wv.Add(new Vector3(-gx, yb, -gz)); _wuv.Add(new Vector4(0f, 0f, 4f, 0f)); _wc.Add(c);
                _wv.Add(new Vector3(gx, yb, -gz)); _wuv.Add(new Vector4(1f, 0f, 4f, 0f)); _wc.Add(c);
                _wv.Add(new Vector3(-gx, yb, gz)); _wuv.Add(new Vector4(0f, 1f, 4f, 0f)); _wc.Add(c);
                _wv.Add(new Vector3(gx, yb, gz)); _wuv.Add(new Vector4(1f, 1f, 4f, 0f)); _wc.Add(c);
                _wt.Add(q); _wt.Add(q + 2); _wt.Add(q + 3);
                _wt.Add(q); _wt.Add(q + 3); _wt.Add(q + 1);
            }

            // Üst boru: tanktan gelen su borunun ortasından iki yana yayılır, alt dudağından açık sütunlara şelale olarak dökülür.
            float half = 0.5f * _cols * cx + 0.12f;
            bool feed = w.Started && (any || w.Tank > 0.01f);
            _pipeReach = Mathf.MoveTowards(_pipeReach, feed ? half : 0f, dt * half * (feed ? 1.6f : 0.5f));
            float pipeH = 0.30f * cz, pipeMid = gridHalf + WellPad + 0.03f * cz - pipeH * 0.5f;
            float pipeBot = pipeMid - pipeH * 0.5f;
            Pipe(-half, half, pipeMid + pipeH * 0.5f, pipeBot, y0 + 0.02f, cx, _pipeReach);
            if (_sheetS > 0.01f) Foam(0f, pipeMid + pipeH * 0.35f, 0.5f * cx, 0.22f * cz, y0 + 0.024f, _sheetS * 0.7f);

            // Dökülen sütunlara inen akıntılar ve suya vurduğu yerde köpük.
            for (int x = 0; x < _cols; x++)
            {
                if (_pourS[x] <= 0.01f) continue;
                float xc = (x - (_cols - 1) * 0.5f) * cx;
                float z1 = PourEnd(w, x, cz, gridHalf);
                float zTop = pipeBot + 0.04f * cz;
                float reach = Mathf.Clamp01((_pipeReach - Mathf.Abs(xc)) / (0.5f * cx));
                if (reach <= 0.01f) continue;
                if (zTop - z1 > 0.02f)
                {
                    float wt = 0.5f * cx * _pourS[x], wb = 0.36f * cx * _pourS[x];
                    Stream(xc - wt * 0.5f, xc + wt * 0.5f, xc - wb * 0.5f, xc + wb * 0.5f, zTop, z1 - 0.06f * cz, y0 + 0.012f, cz, _pourS[x] * reach * 0.9f, _pourS[x] * reach * 0.8f);
                }
                Foam(xc, z1, 0.72f * cx, 0.34f * cz, y0 + 0.014f, _pourS[x] * reach * 0.85f);
            }
            // Tahliye: sütunun dibinden aşağı akan su.
            for (int x = 0; x < _cols; x++)
            {
                if (_drainS[x] <= 0.01f) continue;
                float xc = (x - (_cols - 1) * 0.5f) * cx;
                float wt = 0.62f * cx * _drainS[x], wb = 0.4f * cx * _drainS[x];
                float zTop = -gridHalf + 0.05f * cz, zBot = -gridHalf - 0.6f * cz;
                Stream(xc - wt * 0.5f, xc + wt * 0.5f, xc - wb * 0.5f, xc + wb * 0.5f, zTop, zBot, y0 + 0.012f, cz, _drainS[x] * 0.9f, 0f);
            }

            _waterMesh.Clear();
            _waterMesh.SetVertices(_wv);
            _waterMesh.SetUVs(0, _wuv);
            _waterMesh.SetColors(_wc);
            _waterMesh.SetTriangles(_wt, 0);
            _waterMesh.bounds = new Bounds(Vector3.zero, new Vector3(_cols * cx + 4f, 4f, _rows * cz + 4f));
        }

        /// <summary>Dökülen akıntının bittiği yer: sütun ortasındaki ince sütunda ilk su yüzeyi, yoksa ilk kapalı parçanın üstü ya da
        /// tahtanın dibi.</summary>
        private float PourEnd(DropWater w, int x, float cz, float gridHalf)
        {
            int R = DropWater.R, fx = x * R + R / 2;
            float top = _rows * cz * 0.5f, step = cz / R;
            for (int fy = 0; fy < w.FH; fy++)
            {
                if (!w.Open[(fy / R) * _cols + x]) return top - fy * step;
                float v = w.Fine[fy * w.FW + fx];
                if (v > 0.4f) return top - fy * step - (1f - v) * step;
            }
            return -gridHalf;
        }

        private Texture2D _waterTex;
        private Color32[] _waterPx;

        /// <summary>Su dokusu: r = parça suyu, g = açık parça (yüzey çizgisi taş altında çıkmasın; taş sınırı köpüğü). Dokunun alt satırı
        /// tahtanın dibi. Kapalı (taşlı) parça, komşu açık parçaların en çok suyunu alır: su taşın altına bir parça (¼ hücre) uzanır,
        /// taşın yuvarlak köşesiyle arasında boşluk kalmaz.</summary>
        private void FillWaterTex(DropWater w)
        {
            if (_waterTex == null || _waterTex.width != w.FW || _waterTex.height != w.FH)
            {
                if (_waterTex != null) Destroy(_waterTex);
                _waterTex = new Texture2D(w.FW, w.FH, TextureFormat.RGBA32, false, true)
                    { name = "WaterField", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                _waterPx = new Color32[w.FW * w.FH];
            }
            int R = DropWater.R;
            for (int fy = 0; fy < w.FH; fy++)
            {
                int row = (w.FH - 1 - fy) * w.FW;
                for (int fx = 0; fx < w.FW; fx++)
                {
                    bool op = w.Open[(fy / R) * _cols + fx / R];
                    float v = w.Fine[fy * w.FW + fx];
                    if (!op)
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = fx + dx, ny = fy + dy;
                                if (nx < 0 || ny < 0 || nx >= w.FW || ny >= w.FH || !w.Open[(ny / R) * _cols + nx / R]) continue;
                                v = Mathf.Max(v, w.Fine[ny * w.FW + nx]);
                            }
                    _waterPx[row + fx] = new Color32((byte)(Mathf.Clamp01(v) * 255f + 0.5f), (byte)(op ? 255 : 0), 0, 255);
                }
            }
            _waterTex.SetPixels32(_waterPx);
            _waterTex.Apply(false, false);
            _waterMr.sharedMaterial.SetTexture("_Field", _waterTex);
        }

        /// <summary>Cam boru (xl–xr, zTop–zBot): uv.x enine 0–1, uv.y ortadan hücre biriminde x, uv.w su erişimi (hücre); renk.g yarım boy/16.</summary>
        private void Pipe(float xl, float xr, float zTop, float zBot, float y, float cx, float reach)
        {
            int b = _wv.Count;
            var c = new Color(1f, (xr - xl) * 0.5f / cx / 16f, 0f, 1f);
            float r = reach / cx, l = xl / cx, rr = xr / cx;
            _wv.Add(new Vector3(xl, y, zTop)); _wuv.Add(new Vector4(0f, l, 3f, r)); _wc.Add(c);
            _wv.Add(new Vector3(xr, y, zTop)); _wuv.Add(new Vector4(0f, rr, 3f, r)); _wc.Add(c);
            _wv.Add(new Vector3(xl, y, zBot)); _wuv.Add(new Vector4(1f, l, 3f, r)); _wc.Add(c);
            _wv.Add(new Vector3(xr, y, zBot)); _wuv.Add(new Vector4(1f, rr, 3f, r)); _wc.Add(c);
            _wt.Add(b); _wt.Add(b + 1); _wt.Add(b + 3);
            _wt.Add(b); _wt.Add(b + 3); _wt.Add(b + 2);
        }

        /// <summary>Akıntı dörtgeni (üstte xl0–xr0, altta xl1–xr1); boy konumu hücre biriminde aşağı artar.</summary>
        private void Stream(float xl0, float xr0, float xl1, float xr1, float zTop, float zBot, float y, float cz, float aTop, float aBot)
        {
            int b = _wv.Count;
            float len = (zTop - zBot) / cz;
            _wv.Add(new Vector3(xl0, y, zTop)); _wuv.Add(new Vector4(0f, 0f, 1f, 0f)); _wc.Add(new Color(1f, 1f, 1f, aTop));
            _wv.Add(new Vector3(xr0, y, zTop)); _wuv.Add(new Vector4(1f, 0f, 1f, 0f)); _wc.Add(new Color(1f, 1f, 1f, aTop));
            _wv.Add(new Vector3(xl1, y, zBot)); _wuv.Add(new Vector4(0f, len, 1f, 0f)); _wc.Add(new Color(1f, 1f, 1f, aBot));
            _wv.Add(new Vector3(xr1, y, zBot)); _wuv.Add(new Vector4(1f, len, 1f, 0f)); _wc.Add(new Color(1f, 1f, 1f, aBot));
            _wt.Add(b); _wt.Add(b + 1); _wt.Add(b + 3);
            _wt.Add(b); _wt.Add(b + 3); _wt.Add(b + 2);
        }

        private void Foam(float xc, float zc, float w, float h, float y, float a)
        {
            int b = _wv.Count;
            var c = new Color(1f, 1f, 1f, a);
            _wv.Add(new Vector3(xc - w * 0.5f, y, zc - h * 0.5f)); _wuv.Add(new Vector4(0f, 0f, 2f, 0f)); _wc.Add(c);
            _wv.Add(new Vector3(xc + w * 0.5f, y, zc - h * 0.5f)); _wuv.Add(new Vector4(1f, 0f, 2f, 0f)); _wc.Add(c);
            _wv.Add(new Vector3(xc - w * 0.5f, y, zc + h * 0.5f)); _wuv.Add(new Vector4(0f, 1f, 2f, 0f)); _wc.Add(c);
            _wv.Add(new Vector3(xc + w * 0.5f, y, zc + h * 0.5f)); _wuv.Add(new Vector4(1f, 1f, 2f, 0f)); _wc.Add(c);
            _wt.Add(b); _wt.Add(b + 1); _wt.Add(b + 3);
            _wt.Add(b); _wt.Add(b + 3); _wt.Add(b + 2);
        }
    }
}
