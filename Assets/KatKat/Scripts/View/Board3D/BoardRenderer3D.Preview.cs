using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-13 "Drop, Match &amp; Move" prototipi A (kullanıcı: "prototipi yapmaya başla"; ChatGPT tasarımı: blok kaydırılırken
    /// oluşacak eşleşme önceden görünsün): inen bloğun oturacağı hücrelerde yarı saydam taş gölgesi (%35), oturunca kırılacak
    /// taşların çevresinde yeşil ışıklı çizgi, oluşacak özel taşın silüeti. Yalnız Test listesindeki prototip bölümlerinde.
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private MeshRenderer _pvLine, _pvGlow, _pvGhost, _pvSpecial;
        private Mesh _pvLineMesh, _pvGlowMesh, _pvGhostMesh, _pvSpecialMesh;
        private float _pvT = -1f;
        private readonly Dictionary<Texture, Material> _pvGhostMats = new Dictionary<Texture, Material>();

        /// <summary>Önizleme: <paramref name="ghost"/> hücre → renk (gölge taş), <paramref name="match"/> kırılacak hücreler,
        /// <paramref name="special"/> oluşacak özel taş (None: yok) ve yeri.</summary>
        public void ShowDropPreview(IList<KeyValuePair<int, LayerColor>> ghost, ICollection<int> match, SpecialKind special, int specialCell)
        {
            if (GridRoot == null || _cols <= 0 || ghost == null || ghost.Count == 0) { HideDropPreview(); return; }
            if (_pvLine == null)
            {
                _pvGlow = HintPart("PreviewGlow", 3007, out _pvGlowMesh);
                _pvLine = HintPart("PreviewLine", 3008, out _pvLineMesh);
                _pvGhost = PreviewQuadPart("PreviewGhost", 3006, out _pvGhostMesh);
                _pvSpecial = PreviewQuadPart("PreviewSpecial", 3011, out _pvSpecialMesh);
            }
            var set = new HashSet<int>(match ?? new int[0]);
            BuildHintMesh(_pvLineMesh, set, 0.12f);
            BuildHintMesh(_pvGlowMesh, set, 0.36f);
            // Gölge taşlar: aynı renk dokusu tek malzemede olmadığından her renk ayrı alt örgü.
            var byTex = new Dictionary<Texture, List<int>>();
            var sprites = new Dictionary<Texture, Sprite>();
            foreach (var kv in ghost)
            {
                var sp = KatKat.View.UiStoneArt.DropChip(kv.Value) ?? KatKat.View.UiStoneArt.Chip(kv.Value);
                if (sp == null) continue;
                if (!byTex.TryGetValue(sp.texture, out var l)) { byTex[sp.texture] = l = new List<int>(); sprites[sp.texture] = sp; }
                l.Add(kv.Key);
            }
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var mats = new List<Material>();
            _pvGhostMesh.Clear();
            var subs = new List<List<int>>();
            float h = 0.42f * S.CellSizeX;
            foreach (var kv in byTex)
            {
                var tri = new List<int>();
                foreach (int i in kv.Value) Quad(verts, uvs, tri, CellLocal(i / _cols, i % _cols), h, sprites[kv.Key]);
                subs.Add(tri);
                mats.Add(GhostMat(kv.Key));
            }
            _pvGhostMesh.SetVertices(verts); _pvGhostMesh.SetUVs(0, uvs);
            _pvGhostMesh.subMeshCount = subs.Count;
            for (int k = 0; k < subs.Count; k++) _pvGhostMesh.SetTriangles(subs[k], k);
            _pvGhostMesh.RecalculateBounds();
            _pvGhost.sharedMaterials = mats.ToArray();
            // Özel taş silüeti: oluşacağı hücrenin üstünde, hafif büyük.
            var ss = special != SpecialKind.None ? KatKat.View.SpecialArt.For(special) : null;
            _pvSpecialMesh.Clear();
            if (ss != null && specialCell >= 0)
            {
                var v2 = new List<Vector3>(); var u2 = new List<Vector2>(); var t2 = new List<int>();
                Quad(v2, u2, t2, CellLocal(specialCell / _cols, specialCell % _cols), 0.5f * S.CellSizeX, ss);
                _pvSpecialMesh.SetVertices(v2); _pvSpecialMesh.SetUVs(0, u2); _pvSpecialMesh.SetTriangles(t2, 0);
                _pvSpecialMesh.RecalculateBounds();
                _pvSpecial.sharedMaterial.mainTexture = ss.texture;
            }
            foreach (var r in new[] { _pvGhost, _pvGlow, _pvLine, _pvSpecial })
            {
                r.transform.SetParent(GridRoot, false);
                r.transform.localPosition = new Vector3(0f, S.StoneHeight + 0.06f, 0f);
                r.transform.localRotation = Quaternion.identity;
                r.transform.localScale = Vector3.one;
                r.gameObject.SetActive(true);
            }
            _pvLine.gameObject.SetActive(set.Count > 0);
            _pvGlow.gameObject.SetActive(set.Count > 0);
            _pvSpecial.gameObject.SetActive(ss != null && specialCell >= 0);
            if (_pvT < 0f) _pvT = 0f;
            TickDropPreview(0f);
        }

        public void HideDropPreview()
        {
            _pvT = -1f;
            foreach (var r in new[] { _pvGhost, _pvGlow, _pvLine, _pvSpecial }) if (r != null) r.gameObject.SetActive(false);
        }

        /// <summary>Önizleme görünüyor mu ve kaç hücre kırılacak (testler).</summary>
        public bool DropPreviewVisible => _pvT >= 0f && _pvGhost != null && _pvGhost.gameObject.activeSelf;

        public void TickDropPreview(float dt)
        {
            if (_pvT < 0f || _pvLine == null) return;
            _pvT += dt;
            float fade = Mathf.Clamp01(_pvT / 0.25f);
            float beat = 0.5f + 0.5f * Mathf.Sin(_pvT * 6.5f);
            _pvLine.sharedMaterial.color = new Color(0.35f, 1f, 0.45f, fade * (0.85f + 0.15f * beat));
            _pvGlow.sharedMaterial.color = new Color(0.5f, 1f, 0.55f, fade * (0.25f + 0.35f * beat));
            foreach (var m in _pvGhost.sharedMaterials) if (m != null) m.color = new Color(1f, 1f, 1f, fade * 0.38f);
            _pvSpecial.sharedMaterial.color = new Color(1f, 1f, 1f, fade * (0.55f + 0.3f * beat));
        }

        private MeshRenderer PreviewQuadPart(string name, int queue, out Mesh mesh)
        {
            var r = HintPart(name, queue, out mesh);
            r.sharedMaterial.mainTexture = Texture2D.whiteTexture;
            return r;
        }

        private Material GhostMat(Texture tex)
        {
            if (_pvGhostMats.TryGetValue(tex, out var m) && m != null) return m;
            m = new Material(Resources.Load<Shader>("Shaders/KatKatTile")) { name = "PreviewGhost " + tex.name, hideFlags = HideFlags.DontSave, mainTexture = tex };
            m.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            m.renderQueue = 3006;
            return _pvGhostMats[tex] = m;
        }

        private static void Quad(List<Vector3> v, List<Vector2> uv, List<int> tri, Vector3 c, float h, Sprite sp)
        {
            int k = v.Count;
            v.Add(c + new Vector3(-h, 0f, -h)); v.Add(c + new Vector3(h, 0f, -h)); v.Add(c + new Vector3(h, 0f, h)); v.Add(c + new Vector3(-h, 0f, h));
            var t = sp.texture; var r = sp.textureRect;
            float u0 = r.xMin / t.width, u1 = r.xMax / t.width, v0 = r.yMin / t.height, v1 = r.yMax / t.height;
            uv.Add(new Vector2(u0, v0)); uv.Add(new Vector2(u1, v0)); uv.Add(new Vector2(u1, v1)); uv.Add(new Vector2(u0, v1));
            tri.Add(k); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k); tri.Add(k + 3); tri.Add(k + 2);
        }
    }
}
