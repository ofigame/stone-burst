using System.Collections.Generic;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-03 yordamsal yol meshi (teknik belge §4): her örnek noktasında yolun kesiti (sol bordür, üç şerit ve şerit
    /// çizgileri, sağ bordür, yan yüzler, alt yüz; yol kalınlığı 0,35 m, bordürler pahlı). Uyarlanır örnekleme: düzde 2 m,
    /// virajda ve eğim değişiminde 0,25–0,6 m. UV ileri yönü gerçek 3B yol mesafesine (<see cref="RunTrack.Arc"/>) bağlı:
    /// yokuşta doku gerilmez. Yol en çok 40 m'lik parçalara (chunk) bölünür; her parça tek mesh, ayrı alt meshler (yol,
    /// bordür, çizgi, gövde) ayrı malzemeler. Normaller ve teğetler hesaplanır (normal haritası doğru ışıklanır).
    /// </summary>
    public sealed partial class LaneRun
    {
        public const float RoadThick = 0.35f, CurbW = 0.35f, CurbH = 0.09f;
        private const float ChunkLen = 40f;

        private struct ProfSeg { public Vector2 A, B; public int Sub; }

        /// <summary>Uyarlanır örnek noktaları: eğrilik ve eğim değişimine göre sıklaşır.</summary>
        public static List<float> RoadSamples(RunTrack tr, float a, float b)
        {
            var list = new List<float> { a };
            float s = a;
            for (int guard = 0; guard < 4000 && s < b - 0.001f; guard++)
            {
                float c = Mathf.Abs(tr.Curvature(s));
                float d2 = Mathf.Abs(tr.Slope(s + 0.5f) - tr.Slope(s - 0.5f));
                float step = Mathf.Clamp(2f / (1f + 60f * c + 40f * d2), 0.25f, 2f);
                s = Mathf.Min(b, s + step);
                list.Add(s);
            }
            return list;
        }

        /// <summary>Kara yolu kesiti (soldan sağa, saat yönünde kapalı: üst yüzler yukarı, yanlar dışa, alt aşağı bakar).</summary>
        private static List<ProfSeg> RoadProfile()
        {
            float h = PathHalf, cw = CurbW, ch = CurbH, bv = 0.03f, ry = 0.012f, xl = LaneW * 0.5f, lw = 0.03f, T = -RoadThick;
            const int Path = 0, Curb = 1, Line = 2, Body = 3;
            var pts = new (Vector2 p, int sub)[]
            {
                (new Vector2(-h - cw, T), Body), (new Vector2(-h - cw, 0f), Curb), (new Vector2(-h - cw, ch - bv), Curb), (new Vector2(-h - cw + bv, ch), Curb),
                (new Vector2(-h - bv, ch), Curb), (new Vector2(-h, ch - bv), Curb), (new Vector2(-h, ry), Path), (new Vector2(-xl - lw, ry), Line),
                (new Vector2(-xl + lw, ry), Path), (new Vector2(xl - lw, ry), Line), (new Vector2(xl + lw, ry), Path), (new Vector2(h, ry), Curb),
                (new Vector2(h, ch - bv), Curb), (new Vector2(h + bv, ch), Curb), (new Vector2(h + cw - bv, ch), Curb), (new Vector2(h + cw, ch - bv), Curb),
                (new Vector2(h + cw, 0f), Body), (new Vector2(h + cw, T), Body),
            };
            var segs = new List<ProfSeg>();
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Length];
                segs.Add(new ProfSeg { A = a.p, B = b.p, Sub = a.sub });
            }
            return segs;
        }

        /// <summary>a–b arası kara yolu: 40 m'lik parçalar.</summary>
        private void RoadChunks(float a, float b)
        {
            var p = _pal;
            var sideTx = _w.Ground == Tx.Cloud ? Tx.Cloud : _w.Style == Style.Space ? Tx.Rock : _w.Style == Style.City ? Tx.Stone : Tx.Soil;
            var mats = new[]
            {
                MatT(p.Path, Tx.Brick, 0.12f), MatT(_w.Curb, Tx.Stone, 0.45f), MatT(Color.Lerp(p.Path, Color.white, 0.25f), Tx.Stone, DefaultGloss(Tx.Stone)),
                MatT(Color.Lerp(p.Side, Color.black, 0.1f), sideTx, DefaultGloss(sideTx)),
            };
            var uvs = new[] { 0.42f, 0.8f, 0.34f, 0.3f };
            var prof = RoadProfile();
            int k = 0;
            for (float c = a; c < b - 0.01f; c += ChunkLen, k++)
                Sweep("Road" + k, RoadSamples(_track, c, Mathf.Min(b, c + ChunkLen)), prof, mats, uvs);
        }

        /// <summary>Kesiti örnek noktaları boyunca süpürür. Her kesit kenarı kendi şeridi (sert kenar), boyuna yumuşak normal.</summary>
        private Mesh Sweep(string name, List<float> samples, List<ProfSeg> prof, Material[] mats, float[] uvs)
        {
            var tr = _track;
            var verts = new List<Vector3>(samples.Count * prof.Count * 2);
            var uv = new List<Vector2>(verts.Capacity);
            var tris = new List<int>[mats.Length];
            for (int m = 0; m < mats.Length; m++) tris[m] = new List<int>();
            float u0 = 0f;
            foreach (var seg in prof)
            {
                float len = Vector2.Distance(seg.A, seg.B);
                if (len < 1e-4f) continue;
                float k = uvs[seg.Sub];
                int baseI = verts.Count;
                foreach (float s in samples)
                {
                    float v = tr.Arc(s) * k;
                    verts.Add(tr.Point(s, seg.A.x, seg.A.y)); uv.Add(new Vector2(u0 * k, v));
                    verts.Add(tr.Point(s, seg.B.x, seg.B.y)); uv.Add(new Vector2((u0 + len) * k, v));
                }
                var t = tris[seg.Sub];
                for (int i = 0; i < samples.Count - 1; i++)
                {
                    int a0 = baseI + i * 2, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
                    t.Add(a0); t.Add(a1); t.Add(b0);
                    t.Add(b0); t.Add(a1); t.Add(b1);
                }
                u0 += len;
            }
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uv);
            var used = new List<Material>();
            int sub = 0;
            mesh.subMeshCount = mats.Length;
            for (int m = 0; m < mats.Length; m++)
            {
                if (tris[m].Count == 0) continue;
                mesh.SetTriangles(tris[m], sub++);
                used.Add(mats[m]);
            }
            mesh.subMeshCount = sub;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            _owned.Add(mesh);
            var go = new GameObject(name);
            go.layer = Layer;
            go.transform.SetParent(_world, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = used.ToArray();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return mesh;
        }
    }
}
