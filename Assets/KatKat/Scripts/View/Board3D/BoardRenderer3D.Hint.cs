using System.Collections.Generic;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-08 blok indirme ipucu (kullanıcı: "oyuncu bir süre dokunmazsa en büyük grubun çevresini çizerek hatırlatsın"): verilen
    /// hücre kümesinin dış çevresi parlak altın çizgiyle çizilir (iç kenarlar çizilmez), altında yumuşak hale; nabız gibi atar.
    /// Taşların ve karoların üstünde, çerçeve ve üst maskenin altında.
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private MeshRenderer _hintLine, _hintGlow;
        private Mesh _hintLineMesh, _hintGlowMesh;
        private float _hintT = -1f;

        /// <summary>Çevresi çizilecek hücreler (satır × sütun dizini); boş ya da null: ipucu kalkar.</summary>
        public void ShowGroupHint(IList<int> cells)
        {
            if (cells == null || cells.Count == 0 || GridRoot == null || _cols <= 0) { HideGroupHint(); return; }
            if (_hintLine == null)
            {
                _hintGlow = HintPart("HintGlow", 3009, out _hintGlowMesh);
                _hintLine = HintPart("HintLine", 3010, out _hintLineMesh);
            }
            var set = new HashSet<int>(cells);
            BuildHintMesh(_hintLineMesh, set, 0.13f);
            BuildHintMesh(_hintGlowMesh, set, 0.34f);
            foreach (var r in new[] { _hintGlow, _hintLine })
            {
                r.transform.SetParent(GridRoot, false);
                r.transform.localPosition = new Vector3(0f, S.StoneHeight + 0.05f, 0f);
                r.transform.localRotation = Quaternion.identity;
                r.transform.localScale = Vector3.one;
                r.gameObject.SetActive(true);
            }
            _hintT = 0f;
            TickGroupHint(0f);
        }

        public void HideGroupHint()
        {
            _hintT = -1f;
            if (_hintLine != null) _hintLine.gameObject.SetActive(false);
            if (_hintGlow != null) _hintGlow.gameObject.SetActive(false);
        }

        /// <summary>İpucu görünüyor mu (testler).</summary>
        public bool GroupHintVisible => _hintT >= 0f && _hintLine != null && _hintLine.gameObject.activeSelf;

        /// <summary>Nabız: belirerek gelir, sonra parlaklığı salınır.</summary>
        public void TickGroupHint(float dt)
        {
            if (_hintT < 0f || _hintLine == null) return;
            _hintT += dt;
            float fade = Mathf.Clamp01(_hintT / 0.35f);
            float beat = 0.5f + 0.5f * Mathf.Sin(_hintT * 5.5f);
            _hintLine.sharedMaterial.color = new Color(1f, 0.72f, 0.08f, fade * (0.9f + 0.1f * beat));
            _hintGlow.sharedMaterial.color = new Color(1f, 0.85f, 0.3f, fade * (0.25f + 0.35f * beat));
        }

        private MeshRenderer HintPart(string name, int queue, out Mesh mesh)
        {
            var go = new GameObject(name);
            go.layer = FloorLayer;
            mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var m = new Material(Resources.Load<Shader>("Shaders/KatKatTile")) { name = name, hideFlags = HideFlags.DontSave, mainTexture = HintTex() };
            m.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            m.renderQueue = queue;
            r.sharedMaterial = m;
            return r;
        }

        private static Texture2D _hintTex;

        /// <summary>Çizgi dokusu: enine ortası dolu, kenarlara doğru yumuşak sönen şerit (u eksenine dik v boyunca).</summary>
        private static Texture2D HintTex()
        {
            if (_hintTex != null) return _hintTex;
            const int n = 32;
            _hintTex = new Texture2D(4, n, TextureFormat.RGBA32, false) { name = "HintLine", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            {
                float v = Mathf.Abs((y + 0.5f) / n * 2f - 1f);
                float a = Mathf.Clamp01((1f - v) / 0.45f);
                a = a * a * (3f - 2f * a);
                for (int x = 0; x < 4; x++) _hintTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            _hintTex.Apply(false, true);
            return _hintTex;
        }

        /// <summary>Kümenin dış kenarlarına (komşusu kümede olmayan hücre kenarları) şerit; köşelerde şeritler kalınlık kadar uzar.</summary>
        private void BuildHintMesh(Mesh mesh, HashSet<int> set, float thick)
        {
            var s = S;
            float hx = 0.5f * s.CellSizeX, hz = 0.5f * s.CellSizeZ, t = thick * s.CellSizeX, e = 0.5f * t;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            void Strip(Vector3 a, Vector3 b, Vector3 n)
            {
                int k = v.Count;
                var d = (b - a).normalized * e;
                a -= d; b += d;
                v.Add(a - n * e); v.Add(b - n * e); v.Add(b + n * e); v.Add(a + n * e);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(0f, 1f));
                tri.Add(k); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k); tri.Add(k + 3); tri.Add(k + 2);
            }
            bool In(int r, int c) => r >= 0 && c >= 0 && r < _rows && c < _cols && set.Contains(r * _cols + c);
            foreach (int i in set)
            {
                int r = i / _cols, c = i % _cols;
                var p = CellLocal(r, c);
                // Satır 0 arkada (+Z); satır arttıkça −Z.
                if (!In(r - 1, c)) Strip(p + new Vector3(-hx, 0f, hz), p + new Vector3(hx, 0f, hz), Vector3.forward);
                if (!In(r + 1, c)) Strip(p + new Vector3(-hx, 0f, -hz), p + new Vector3(hx, 0f, -hz), Vector3.forward);
                if (!In(r, c - 1)) Strip(p + new Vector3(-hx, 0f, -hz), p + new Vector3(-hx, 0f, hz), Vector3.right);
                if (!In(r, c + 1)) Strip(p + new Vector3(hx, 0f, -hz), p + new Vector3(hx, 0f, hz), Vector3.right);
            }
            mesh.Clear();
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
        }
    }
}
