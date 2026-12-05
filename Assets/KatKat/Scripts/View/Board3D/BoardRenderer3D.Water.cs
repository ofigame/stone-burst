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

            // Şelale (2026-12-05, kullanıcının referans görseli): boru ve vana arayüzde (HudView.DropWater); su vananın ağzından tek ve
            // geniş bir akıntı olarak, dökülen sütunların ağırlıklı ortasına iner, suya vurduğu yerde köpürür.
            float sum = 0f, z1 = float.MinValue, zShallow = float.MinValue;
            int zx = -1;
            for (int x = 0; x < _cols; x++)
            {
                if (_pourS[x] <= 0.01f) continue;
                sum += _pourS[x];
                float e = PourEnd(w, x, cz, gridHalf);
                if (z1 == float.MinValue || e < z1) { z1 = e; zx = x; }
                zShallow = Mathf.Max(zShallow, e);
            }
            float fallA = Mathf.Clamp01(sum);
            if (fallA > 0.01f)
            {
                // 2026-12-05 (kullanıcı: "su akışı sadece musluktan olacak"): akıntı hep musluğun tam altından (tahta ortası) iner,
                // dökülen sütunların ortasına kaymaz.
                float xc = 0f;
                float zTop = gridHalf + WellPad;
                float wt = 0.36f * cx * fallA;
                float xl = xc - wt * 0.5f, xr = xc + wt * 0.5f;
                // Vana iki sütunun sınırında (kullanıcı, işaretli görsel: "suyun akışında taşın üstüne hatalı geliyor"): bir yanın suyu daha
                // yukarıda bitiyorsa (taş ya da dolu), akıntı ve dalış köpüğü derine inen sütunun içinde kalır, yandaki taşın üstüne binmez.
                float colL = float.MinValue, colR = float.MaxValue;
                if (zx >= 0 && zShallow - z1 > 0.1f * cz)
                {
                    float cc = (zx - (_cols - 1) * 0.5f) * cx;
                    colL = cc - 0.5f * cx + 0.5f * S.CellGap;
                    colR = cc + 0.5f * cx - 0.5f * S.CellGap;
                    xl = Mathf.Max(xl, colL); xr = Mathf.Min(xr, colR);
                    if (xr - xl < 0.12f * cx) { if (xl <= colL + 0.001f) xr = xl + 0.12f * cx; else xl = xr - 0.12f * cx; }
                    xc = (xl + xr) * 0.5f;
                }
                if (zTop - z1 > 0.02f)
                {
                    // 2026-12-05 (kullanıcı: "musluk yuvarlağının içinden gür şekilde akmalı"): akıntı vananın ağzından gür ve tam opak çıkar;
                    // ışık hüzmesi gibi açılmadan, dik ve aynı kalınlıkta iner (kullanıcı: "direkt doğru olarak aşağı inmeli").
                    Stream(xl, xr, xl, xr, zTop, z1 - 0.06f * cz, y0 + 0.012f, cz, fallA, fallA * 0.92f);
                }
                // Dalış (kullanıcı: "suyun değdiği yerde yuvarlak halka oluşturuyor … hata gibi duruyor. Akan su temas ettiği birikmiş
                // suyun içine hücum edip o alanı tazyikli yapacak"): halka yok; akıntı birikmiş suya dalar, altında aşağı itilen ve
                // genişleyerek sönen köpüklü, kaynayan bir sütun; yüzeyde düzensiz çalkantı (shader mod 2). Sütun altta taş ya da dipte biter.
                float depth = Mathf.Min(1.6f * cz, PlungeDepth(w, zx, cz));
                if (depth > 0.05f * cz) Foam(xc, Mathf.Max(colL, xc - 0.58f * cx), Mathf.Min(colR, xc + 0.58f * cx), 0.58f * cx, z1 + 0.1f * cz, depth + 0.1f * cz, y0 + 0.014f, fallA);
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

        /// <summary>Akıntının çarptığı yüzeyin altında, sütunun ortasında kesintisiz birikmiş su derinliği (dünya birimi).</summary>
        private float PlungeDepth(DropWater w, int x, float cz)
        {
            if (x < 0) return 0f;
            int R = DropWater.R, fx = x * R + R / 2, n = 0;
            bool inWater = false;
            for (int fy = 0; fy < w.FH; fy++)
            {
                bool open = w.Open[(fy / R) * _cols + x];
                bool wet = open && w.Fine[fy * w.FW + fx] > 0.4f;
                if (!inWater) { if (!open) return 0f; if (wet) inWater = true; else continue; }
                if (!wet) break;
                n++;
            }
            return n * cz / R;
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

        /// <summary>Dalış köpüğü dörtgeni: <paramref name="xl"/>–<paramref name="xr"/> arası (sütun sınırında kırpılmış), desen
        /// <paramref name="xc"/> merkezli ve <paramref name="halfW"/> yarı genişlikte; üst kenarı <paramref name="zTop"/>, <paramref name="h"/>
        /// kadar aşağı iner (uv.y 1 üstte).</summary>
        private void Foam(float xc, float xl, float xr, float halfW, float zTop, float h, float y, float a)
        {
            if (xr <= xl) return;
            int b = _wv.Count;
            var c = new Color(1f, 1f, 1f, a);
            float ul = 0.5f + (xl - xc) / (2f * halfW), ur = 0.5f + (xr - xc) / (2f * halfW);
            _wv.Add(new Vector3(xl, y, zTop - h)); _wuv.Add(new Vector4(ul, 0f, 2f, 0f)); _wc.Add(c);
            _wv.Add(new Vector3(xr, y, zTop - h)); _wuv.Add(new Vector4(ur, 0f, 2f, 0f)); _wc.Add(c);
            _wv.Add(new Vector3(xl, y, zTop)); _wuv.Add(new Vector4(ul, 1f, 2f, 0f)); _wc.Add(c);
            _wv.Add(new Vector3(xr, y, zTop)); _wuv.Add(new Vector4(ur, 1f, 2f, 0f)); _wc.Add(c);
            _wt.Add(b); _wt.Add(b + 1); _wt.Add(b + 3);
            _wt.Add(b); _wt.Add(b + 3); _wt.Add(b + 2);
        }
    }
}
