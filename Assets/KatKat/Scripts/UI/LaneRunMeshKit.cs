using System;
using System.Collections.Generic;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-03 koşu için yordamsal model takımı (teknik belge §10: "Standart Cube, Sphere ve Cylinder nesnelerinin
    /// değiştirilmeden kullanıldığı prototip görünümünü kabul etmiyorum"). Pahlı kutu (gerçek ölçüde, köşeler yuvarlak, yumuşak
    /// normaller), pahlı silindir, ikosfer küre, gürültüyle şekillenen kaya (altı düz, isteğe bağlı üstte yosun alt meshi),
    /// yaprak kümelerinin birleşik hacmi (ayrı küreler değil; üst yüz açık, alt yüz koyu alt mesh), eğri boyunca çekilmiş gövde
    /// (aşağıda geniş, kökte genişleyen, hafif kıvrık), oluklu kaktüs, kabuklu kütük (kesik uçlar ayrı alt mesh), 5–7 kenarlı
    /// kristal, eğri boyunca boru/halat. Meshler önbellekte tutulur (aynı ölçü bir kez üretilir).
    /// </summary>
    public static class RunMeshKit
    {
        private static readonly Dictionary<string, Mesh> s_cache = new Dictionary<string, Mesh>();

        private static Mesh Cached(string key, Func<Mesh> make)
        {
            if (s_cache.TryGetValue(key, out var m) && m != null) return m;
            m = make();
            m.name = "Run_" + key;
            m.hideFlags = HideFlags.DontSave;
            s_cache[key] = m;
            return m;
        }

        public static int CacheCount => s_cache.Count;

        // ---- Pahlı kutu --------------------------------------------------------------------------------

        /// <summary>Gerçek ölçülerde (m) köşeleri yuvarlatılmış kutu; merkez orijin. UV metre başına bir tekrar.</summary>
        public static Mesh RoundBox(Vector3 size, float r)
        {
            size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            float min = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            r = Mathf.Clamp(r, 0f, min * 0.45f);
            string key = $"rb{size.x:0.000}_{size.y:0.000}_{size.z:0.000}_{r:0.000}";
            return Cached(key, () => BuildRoundBox(size, r));
        }

        private static Mesh BuildRoundBox(Vector3 size, float r)
        {
            var h = size * 0.5f;
            var inner = new Vector3(h.x - r, h.y - r, h.z - r);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int axis = 0; axis < 3; axis++)
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    int ua = (axis + 1) % 3, va = (axis + 2) % 3;
                    float[] us = Coords(h[ua], r), vs = Coords(h[va], r);
                    int b = v.Count;
                    for (int j = 0; j < vs.Length; j++)
                        for (int i = 0; i < us.Length; i++)
                        {
                            var q = Vector3.zero;
                            q[axis] = sgn * h[axis]; q[ua] = us[i]; q[va] = vs[j];
                            var c = new Vector3(Mathf.Clamp(q.x, -inner.x, inner.x), Mathf.Clamp(q.y, -inner.y, inner.y), Mathf.Clamp(q.z, -inner.z, inner.z));
                            var d = q - c;
                            Vector3 nn = d.sqrMagnitude > 1e-10f ? d.normalized : Axis(axis) * sgn;
                            v.Add(r > 0f ? c + nn * r : q);
                            n.Add(nn);
                            uv.Add(new Vector2(q[ua], q[va]));
                        }
                    int w = us.Length;
                    // Yüz normali ile sargı yönü uyumlu (Unity: saat yönü ön yüz).
                    var du = Vector3.zero; du[ua] = 1f; var dv = Vector3.zero; dv[va] = 1f;
                    bool flip = Vector3.Dot(Vector3.Cross(dv, du), Axis(axis) * sgn) < 0f;
                    for (int j = 0; j < vs.Length - 1; j++)
                        for (int i = 0; i < w - 1; i++)
                        {
                            int a0 = b + j * w + i, a1 = a0 + 1, c0 = a0 + w, c1 = c0 + 1;
                            if (!flip) { t.Add(a0); t.Add(c0); t.Add(a1); t.Add(a1); t.Add(c0); t.Add(c1); }
                            else { t.Add(a0); t.Add(a1); t.Add(c0); t.Add(a1); t.Add(c1); t.Add(c0); }
                        }
                }
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        private static Vector3 Axis(int a) => a == 0 ? Vector3.right : a == 1 ? Vector3.up : Vector3.forward;

        private static float[] Coords(float h, float r)
        {
            if (r <= 0f) return new[] { -h, h };
            return new[] { -h, -h + r * 0.5f, -h + r, h - r, h - r * 0.5f, h };
        }

        // ---- Pahlı silindir -----------------------------------------------------------------------------

        /// <summary>Gerçek ölçülerde pahlı silindir: çaplar (dx, dz), yükseklik hgt; Y ekseni boyunca, merkez orijin.</summary>
        public static Mesh BevelCylinder(float dx, float hgt, float dz, float bevel, int sides = 20)
        {
            string key = $"bc{dx:0.000}_{hgt:0.000}_{dz:0.000}_{bevel:0.000}_{sides}";
            return Cached(key, () =>
            {
                float rx = dx * 0.5f, rz = dz * 0.5f, hh = hgt * 0.5f;
                float b = Mathf.Clamp(bevel, 0f, Mathf.Min(Mathf.Min(rx, rz) * 0.4f, hh * 0.4f));
                // Kesit: (yarıçap katsayısı, y, normal yatay, normal y) — kapaklar ve yan yüz sert kenarlı, pah yumuşak.
                var prof = new List<(float k, float y, float nr, float ny, bool cut)>
                {
                    (0f, -hh, 0f, -1f, false), (1f - b / Mathf.Max(rx, 0.001f), -hh, 0f, -1f, true),
                    (1f - b / Mathf.Max(rx, 0.001f), -hh, 0f, -1f, false), (1f - b * 0.3f / Mathf.Max(rx, 0.001f), -hh + b * 0.3f, 0.7f, -0.7f, false),
                    (1f, -hh + b, 1f, 0f, true), (1f, -hh + b, 1f, 0f, false), (1f, hh - b, 1f, 0f, true),
                    (1f, hh - b, 1f, 0f, false), (1f - b * 0.3f / Mathf.Max(rx, 0.001f), hh - b * 0.3f, 0.7f, 0.7f, false), (1f - b / Mathf.Max(rx, 0.001f), hh, 0f, 1f, true),
                    (1f - b / Mathf.Max(rx, 0.001f), hh, 0f, 1f, false), (0f, hh, 0f, 1f, false),
                };
                return Lathe(prof, rx, rz, sides);
            });
        }

        /// <summary>Kesiti Y ekseni etrafında döndürür. cut: bu noktadan sonraki şerit atlanır (sert kenar için çift nokta).</summary>
        private static Mesh Lathe(List<(float k, float y, float nr, float ny, bool cut)> prof, float rx, float rz, int sides)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            float circ = Mathf.PI * (rx + rz);
            for (int p = 0; p < prof.Count; p++)
                for (int i = 0; i <= sides; i++)
                {
                    float a = i / (float)sides * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    var e = prof[p];
                    v.Add(new Vector3(ca * rx * e.k, e.y, sa * rz * e.k));
                    n.Add(new Vector3(ca * e.nr, e.ny, sa * e.nr).normalized);
                    uv.Add(e.ny > 0.9f || e.ny < -0.9f ? new Vector2(ca * rx * e.k, sa * rz * e.k) : new Vector2(i / (float)sides * circ, e.y));
                }
            int row = sides + 1;
            for (int p = 0; p < prof.Count - 1; p++)
            {
                if (prof[p].cut) continue;
                for (int i = 0; i < sides; i++)
                {
                    int a0 = p * row + i, a1 = a0 + 1, b0 = a0 + row, b1 = b0 + 1;
                    t.Add(a0); t.Add(b0); t.Add(a1); t.Add(a1); t.Add(b0); t.Add(b1);
                }
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            FixWinding(m);
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Üçgenlerin sargısını verilen normallerle uyumlu yapar (dışa bakan yüz görünür).</summary>
        private static void FixWinding(Mesh m)
        {
            var v = m.vertices; var n = m.normals;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var t = m.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    var fn = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (fn.sqrMagnitude < 1e-14f) continue;
                    if (Vector3.Dot(fn, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) < 0f) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
                }
                m.SetTriangles(t, s);
            }
        }

        // ---- İkosfer, kaya, yaprak hacmi ---------------------------------------------------------------

        /// <summary>Birim ikosfer (yarıçap 0,5), yumuşak normaller.</summary>
        public static Mesh IcoSphere(int sub = 2) => Cached("ico" + sub, () =>
        {
            Ico(sub, out var v, out var t);
            for (int i = 0; i < v.Count; i++) v[i] = v[i] * 0.5f;
            return Finish(v, t, SphereUv(v), true);
        });

        private static void Ico(int sub, out List<Vector3> v, out List<int> t)
        {
            float p = (1f + Mathf.Sqrt(5f)) * 0.5f;
            v = new List<Vector3>
            {
                new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0),
                new Vector3(0, -1, p), new Vector3(0, 1, p), new Vector3(0, -1, -p), new Vector3(0, 1, -p),
                new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            t = new List<int> { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
            for (int s = 0; s < sub; s++)
            {
                var mid = new Dictionary<long, int>();
                var nt = new List<int>(t.Count * 4);
                var vv = v;
                int Mid(int a, int b)
                {
                    long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (mid.TryGetValue(k, out int i)) return i;
                    vv.Add(((vv[a] + vv[b]) * 0.5f).normalized);
                    return mid[k] = vv.Count - 1;
                }
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                t = nt;
            }
        }

        private static List<Vector2> SphereUv(List<Vector3> v)
        {
            var uv = new List<Vector2>(v.Count);
            foreach (var p in v) { var d = p.normalized; uv.Add(new Vector2(0.5f + Mathf.Atan2(d.z, d.x) / (2f * Mathf.PI), 0.5f + Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) / Mathf.PI) * 2f); }
            return uv;
        }

        private static Mesh Finish(List<Vector3> v, List<int> t, List<Vector2> uv, bool fixWinding)
        {
            var m = new Mesh();
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals();
            if (fixWinding)
            {
                // İkosfer üçgenleri dışa doğru olmalı: merkezden dışa normal ile karşılaştır.
                var tt = m.triangles;
                for (int i = 0; i < tt.Length; i += 3)
                {
                    var fn = Vector3.Cross(v[tt[i + 1]] - v[tt[i]], v[tt[i + 2]] - v[tt[i]]);
                    var c = v[tt[i]] + v[tt[i + 1]] + v[tt[i + 2]];
                    if (Vector3.Dot(fn, c) < 0f) { int x = tt[i + 1]; tt[i + 1] = tt[i + 2]; tt[i + 2] = x; }
                }
                m.triangles = tt;
                m.RecalculateNormals();
            }
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        private static float N3(Vector3 p, float seed)
            => (Mathf.PerlinNoise(p.x + 3.1f + seed, p.y + 7.7f) + Mathf.PerlinNoise(p.y + 1.3f, p.z + 5.2f + seed) + Mathf.PerlinNoise(p.z + 9.4f + seed * 0.7f, p.x + 2.6f)) / 3f;

        /// <summary>
        /// Kaya (belge §10): ikosfer, farklı eksenlerde ölçek, kontrollü gürültü, düz alt; moss: yukarı bakan yüzler ikinci alt mesh
        /// (Yeşil Tepe yosunu); layered: yatay katman basamakları (çöl kayası); angular: daha köşeli (Kızıl Gezegen).
        /// </summary>
        public static Mesh Rock(int variant, bool moss, bool layered = false, bool angular = false) => Cached($"rock{variant}{moss}{layered}{angular}", () =>
        {
            Ico(angular ? 2 : 3, out var v, out var t);
            var rng = new System.Random(variant * 7919 + 13);
            float sx = 0.85f + (float)rng.NextDouble() * 0.3f, sz = 0.85f + (float)rng.NextDouble() * 0.3f, seed = variant * 3.7f;
            for (int i = 0; i < v.Count; i++)
            {
                var p = v[i];
                float n1 = N3(p * 2.2f, seed), n2 = N3(p * 6.5f + Vector3.one * 4f, seed);
                float k = 0.72f + 0.5f * n1 + 0.12f * n2;
                p = p * 0.5f * k;
                p.x *= sx; p.z *= sz;
                if (layered) { float y = p.y + 0.5f; float st = Mathf.Floor(y / 0.14f) * 0.14f; p.y = Mathf.Lerp(p.y, st - 0.5f + 0.07f, 0.35f); }
                if (p.y < -0.28f) p.y = -0.28f - (p.y + 0.28f) * 0.15f;
                v[i] = p;
            }
            if (angular)
            {
                // Düz yüzler: köşeler paylaşılmaz.
                var fv = new List<Vector3>(); var ft = new List<int>();
                for (int i = 0; i < t.Count; i++) { fv.Add(v[t[i]]); ft.Add(i); }
                v = fv; t = ft;
            }
            var mesh = Finish(v, t, SphereUv(v), true);
            if (moss) SplitByUp(mesh, 0.55f);
            return mesh;
        });

        /// <summary>Yukarı bakan (normal.y &gt; eşik) üçgenleri ikinci alt meshe ayırır.</summary>
        private static void SplitByUp(Mesh m, float th)
        {
            var v = m.vertices; var tt = m.triangles;
            var a = new List<int>(); var b = new List<int>();
            for (int i = 0; i < tt.Length; i += 3)
            {
                var fn = Vector3.Cross(v[tt[i + 1]] - v[tt[i]], v[tt[i + 2]] - v[tt[i]]).normalized;
                var l = fn.y > th ? b : a;
                l.Add(tt[i]); l.Add(tt[i + 1]); l.Add(tt[i + 2]);
            }
            m.subMeshCount = 2;
            m.SetTriangles(a, 0);
            m.SetTriangles(b, 1);
        }

        /// <summary>Yumuşak küme (bulut, çalı, köpük): ikosfer + yumuşak gürültü.</summary>
        public static Mesh Blob(int variant = 0) => Cached("blob" + variant, () =>
        {
            Ico(3, out var v, out var t);
            float seed = variant * 2.3f;
            for (int i = 0; i < v.Count; i++)
            {
                var p = v[i];
                float k = 0.82f + 0.32f * N3(p * 3.2f, seed) + 0.08f * N3(p * 7f + Vector3.one * 4f, seed);
                v[i] = p * 0.5f * k;
            }
            return Finish(v, t, SphereUv(v), true);
        });

        /// <summary>
        /// Ağaç tacı (belge §10: "Yaprak kütleleri birbirine uyumlu organik hacimlerden"): 5–7 kümenin birleşimi tek kabuk olarak
        /// (merkezden her yöndeki ışın, kümelerin en dış çıkışına kadar uzar), hafif gürültü. Alt mesh 0 gölgeli alt, 1 açık üst.
        /// Yarıçap ≈1.
        /// </summary>
        public static Mesh Canopy(int variant) => Cached("canopy" + variant, () =>
        {
            var rng = new System.Random(variant * 104729 + 7);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            int cnt = 5 + rng.Next(3);
            var cs = new List<(Vector3 c, float r)> { (new Vector3(0f, 0.1f, 0f), R(0.62f, 0.72f)) };
            for (int i = 1; i < cnt; i++)
            {
                float a = R(0f, Mathf.PI * 2f), d = R(0.35f, 0.55f);
                cs.Add((new Vector3(Mathf.Cos(a) * d, R(-0.15f, 0.35f), Mathf.Sin(a) * d), R(0.38f, 0.52f)));
            }
            Ico(3, out var v, out var t);
            for (int i = 0; i < v.Count; i++)
            {
                var d = v[i];
                float best = 0.25f;
                foreach (var (c, r) in cs)
                {
                    float b = Vector3.Dot(d, c), disc = b * b - (c.sqrMagnitude - r * r);
                    if (disc < 0f) continue;
                    best = Mathf.Max(best, b + Mathf.Sqrt(disc));
                }
                var p = d * best * (0.94f + 0.12f * N3(d * 4f, variant));
                if (p.y < -0.38f) p.y = -0.38f + (p.y + 0.38f) * 0.4f;
                v[i] = p;
            }
            // Birleşim kabuğundaki kıvrımlar yumuşasın: komşu ortalaması (iki tur).
            var nb = new List<HashSet<int>>(v.Count);
            for (int i = 0; i < v.Count; i++) nb.Add(new HashSet<int>());
            for (int i = 0; i < t.Count; i += 3)
            {
                int a = t[i], b = t[i + 1], c = t[i + 2];
                nb[a].Add(b); nb[a].Add(c); nb[b].Add(a); nb[b].Add(c); nb[c].Add(a); nb[c].Add(b);
            }
            for (int it = 0; it < 2; it++)
            {
                var nv = new List<Vector3>(v);
                for (int i = 0; i < v.Count; i++) { var s = Vector3.zero; foreach (int j in nb[i]) s += v[j]; nv[i] = Vector3.Lerp(v[i], s / nb[i].Count, 0.5f); }
                v = nv;
            }
            var mesh = Finish(v, t, SphereUv(v), true);
            SplitByUp(mesh, 0.35f);
            return mesh;
        });

        // ---- Eğri boyunca çekilen gövdeler ---------------------------------------------------------------

        /// <summary>
        /// Ağaç gövdesi (belge §10: "spline extrusion; aşağıda geniş, yukarıda daralan, hafif kıvrımlı, yuvarlatılmış"):
        /// Unity silindiri ile aynı birim (yarıçap 0,5, y −1…1); kökte genişleme, üstte kapak.
        /// </summary>
        public static Mesh Trunk(int variant) => Cached("trunk" + variant, () =>
        {
            var rng = new System.Random(variant * 31 + 5);
            float bend = 0.08f + (float)rng.NextDouble() * 0.12f, dir = (float)rng.NextDouble() * Mathf.PI * 2f;
            const int rings = 12, sides = 12;
            var pts = new List<Vector3>(); var rad = new List<float>();
            for (int i = 0; i <= rings; i++)
            {
                float u = i / (float)rings;
                float off = Mathf.Sin(u * Mathf.PI * 0.85f) * bend;
                pts.Add(new Vector3(Mathf.Cos(dir) * off, -1f + 2f * u, Mathf.Sin(dir) * off));
                rad.Add(0.5f * (1f - 0.38f * u) + 0.22f * Mathf.Pow(1f - u, 5f));
            }
            return TubeMesh(pts, rad, sides, true, 0.3f);
        });

        /// <summary>Eğri boyunca boru/halat (ölçüler gerçek; yarıçap sabit). Önbelleğe alınmaz.</summary>
        public static Mesh Tube(IList<Vector3> pts, float r, int sides = 8)
        {
            var rad = new List<float>();
            for (int i = 0; i < pts.Count; i++) rad.Add(r);
            var m = TubeMesh(pts, rad, sides, false, 1f);
            m.name = "Run_tube"; m.hideFlags = HideFlags.DontSave;
            return m;
        }

        private static Mesh TubeMesh(IList<Vector3> pts, IList<float> rad, int sides, bool capTop, float vScale)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector3 prevN = Vector3.zero;
            float len = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                var fwd = (pts[Mathf.Min(pts.Count - 1, i + 1)] - pts[Mathf.Max(0, i - 1)]).normalized;
                // Paralel taşıma: önceki halka normali ileri yöne dik izdüşürülür (burulma yok).
                var nrm = i == 0 ? Vector3.Cross(fwd, Mathf.Abs(fwd.y) < 0.9f ? Vector3.up : Vector3.right).normalized : Vector3.ProjectOnPlane(prevN, fwd).normalized;
                prevN = nrm;
                var bin = Vector3.Cross(fwd, nrm);
                if (i > 0) len += Vector3.Distance(pts[i], pts[i - 1]);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    v.Add(pts[i] + (nrm * Mathf.Cos(a) + bin * Mathf.Sin(a)) * rad[i]);
                    uv.Add(new Vector2(s / (float)sides * 2f, len * vScale));
                }
            }
            int row = sides + 1;
            for (int i = 0; i < pts.Count - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a0 = i * row + s, a1 = a0 + 1, b0 = a0 + row, b1 = b0 + 1;
                    t.Add(a0); t.Add(b0); t.Add(a1); t.Add(a1); t.Add(b0); t.Add(b1);
                }
            if (capTop)
            {
                int c = v.Count;
                v.Add(pts[pts.Count - 1] + (pts[pts.Count - 1] - pts[pts.Count - 2]).normalized * rad[rad.Count - 1] * 0.3f);
                uv.Add(new Vector2(0.5f, len * vScale));
                int last = (pts.Count - 1) * row;
                for (int s = 0; s < sides; s++) { t.Add(last + s); t.Add(c); t.Add(last + s + 1); }
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals();
            // Sargı: normaller eksenden dışa.
            var nn = m.normals; var tt = m.triangles;
            int flips = 0;
            for (int i = 0; i < Mathf.Min(tt.Length, 60); i += 3)
            {
                int k = tt[i] / row; if (k >= pts.Count) continue;
                if (Vector3.Dot(nn[tt[i]], v[tt[i]] - pts[k]) < 0f) flips++;
            }
            if (flips > 5)
            {
                for (int i = 0; i < tt.Length; i += 3) { int x = tt[i + 1]; tt[i + 1] = tt[i + 2]; tt[i + 2] = x; }
                m.triangles = tt;
                m.RecalculateNormals();
            }
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Oluklu kaktüs gövdesi (Unity kapsülü birimi: yarıçap 0,5, y −1…1): yuvarlak uçlar, ince dikey oluklar.</summary>
        public static Mesh Cactus() => Cached("cactus", () =>
        {
            const int sides = 32, rings = 18;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int j = 0; j <= rings; j++)
            {
                float u = j / (float)rings; // 0 alt uç … 1 üst uç
                float y, r;
                if (u < 0.2f) { float a = (1f - u / 0.2f) * Mathf.PI * 0.5f; y = -0.5f - Mathf.Sin(a) * 0.5f; r = Mathf.Cos(a); }
                else if (u > 0.8f) { float a = (u - 0.8f) / 0.2f * Mathf.PI * 0.5f; y = 0.5f + Mathf.Sin(a) * 0.5f; r = Mathf.Cos(a); }
                else { y = -0.5f + (u - 0.2f) / 0.6f; r = 1f; }
                for (int i = 0; i <= sides; i++)
                {
                    float a = i / (float)sides * Mathf.PI * 2f;
                    float groove = 1f - 0.07f * Mathf.Pow(0.5f + 0.5f * Mathf.Cos(a * 8f), 3f);
                    v.Add(new Vector3(Mathf.Cos(a) * 0.5f * r * groove, y, Mathf.Sin(a) * 0.5f * r * groove));
                    uv.Add(new Vector2(i / (float)sides * 2f, u * 3f));
                }
            }
            int row = sides + 1;
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < sides; i++)
                {
                    int a0 = j * row + i, a1 = a0 + 1, b0 = a0 + row, b1 = b0 + 1;
                    t.Add(a0); t.Add(b0); t.Add(a1); t.Add(a1); t.Add(b0); t.Add(b1);
                }
            var m = new Mesh();
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals();
            OutwardFromAxis(m);
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        });

        /// <summary>Kabuklu kütük (Unity silindiri birimi): yanda kabuk girintileri, iki ucu ayrı alt mesh (açık renkli kesik yüz).</summary>
        public static Mesh Log() => Cached("log", () =>
        {
            const int sides = 20, rings = 8;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var side = new List<int>(); var ends = new List<int>();
            for (int j = 0; j <= rings; j++)
            {
                float y = -1f + 2f * j / rings;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i / (float)sides * Mathf.PI * 2f;
                    float r = 0.5f * (1f - 0.05f * Mathf.Abs(Mathf.Sin(a * 5f + j * 0.7f)) - (j == 0 || j == rings ? 0.03f : 0f));
                    v.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                    uv.Add(new Vector2(i / (float)sides * 2f, y));
                }
            }
            int row = sides + 1;
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < sides; i++)
                {
                    int a0 = j * row + i, a1 = a0 + 1, b0 = a0 + row, b1 = b0 + 1;
                    side.Add(a0); side.Add(b0); side.Add(a1); side.Add(a1); side.Add(b0); side.Add(b1);
                }
            foreach (float y in new[] { -1f, 1f })
            {
                int c = v.Count;
                v.Add(new Vector3(0f, y, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i <= sides; i++)
                {
                    float a = i / (float)sides * Mathf.PI * 2f;
                    v.Add(new Vector3(Mathf.Cos(a) * 0.47f, y, Mathf.Sin(a) * 0.47f));
                    uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
                }
                for (int i = 0; i < sides; i++)
                {
                    if (y > 0f) { ends.Add(c); ends.Add(c + 1 + i + 1); ends.Add(c + 1 + i); }
                    else { ends.Add(c); ends.Add(c + 1 + i); ends.Add(c + 1 + i + 1); }
                }
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetUVs(0, uv);
            m.subMeshCount = 2;
            m.SetTriangles(side, 0); m.SetTriangles(ends, 1);
            m.RecalculateNormals();
            OutwardFromAxis(m);
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        });

        /// <summary>Oluklu sütun (Unity silindiri birimi): 12 dikey oluk.</summary>
        public static Mesh Column() => Cached("column", () =>
        {
            var prof = new List<(float k, float y, float nr, float ny, bool cut)>
            {
                (0f, -1f, 0f, -1f, false), (1f, -1f, 0f, -1f, true), (1f, -1f, 1f, 0f, false), (1f, 1f, 1f, 0f, true), (1f, 1f, 0f, 1f, false), (0f, 1f, 0f, 1f, false),
            };
            var m = Lathe(prof, 0.5f, 0.5f, 48);
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                var xz = new Vector2(v[i].x, v[i].z);
                if (xz.magnitude < 0.45f) continue;
                float a = Mathf.Atan2(xz.y, xz.x);
                float k = 1f - 0.06f * Mathf.Pow(0.5f + 0.5f * Mathf.Cos(a * 12f), 2f);
                v[i] = new Vector3(v[i].x * k, v[i].y, v[i].z * k);
            }
            m.vertices = v;
            m.RecalculateNormals();
            m.RecalculateTangents();
            return m;
        });

        private static void OutwardFromAxis(Mesh m)
        {
            var v = m.vertices; var n = m.normals;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var t = m.GetTriangles(s);
                int bad = 0, total = 0;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var c = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                    var fn = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    var outDir = Mathf.Abs(c.y) > 0.99f && new Vector2(c.x, c.z).magnitude < 0.3f ? new Vector3(0f, Mathf.Sign(c.y), 0f) : new Vector3(c.x, 0f, c.z);
                    total++;
                    if (Vector3.Dot(fn, outDir) < 0f) bad++;
                }
                if (bad * 2 > total)
                {
                    for (int i = 0; i < t.Length; i += 3) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
                    m.SetTriangles(t, s);
                }
            }
            m.RecalculateNormals();
        }

        // ---- Kristal ------------------------------------------------------------------------------------

        /// <summary>5–7 kenarlı prizma, sivrilen uç (uç hafif kaçık), sert yüzler. Birim: taban yarıçapı 0,5, yükseklik 1.</summary>
        public static Mesh Crystal(int sides, int variant = 0) => Cached($"crystal{sides}_{variant}", () =>
        {
            sides = Mathf.Clamp(sides, 5, 7);
            var rng = new System.Random(sides * 17 + variant);
            var tip = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.18f, 1f, ((float)rng.NextDouble() - 0.5f) * 0.18f);
            float shoulder = 0.62f + (float)rng.NextDouble() * 0.16f;
            var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                float r0 = 0.5f * (0.9f + 0.2f * (float)rng.NextDouble());
                var b0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * 0.5f; var b1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * 0.5f;
                var u0 = b0 * 0.92f + Vector3.up * shoulder; var u1 = b1 * 0.92f + Vector3.up * shoulder;
                int c = v.Count;
                v.Add(b0); v.Add(b1); v.Add(u0); v.Add(u1);
                t.Add(c); t.Add(c + 2); t.Add(c + 1); t.Add(c + 1); t.Add(c + 2); t.Add(c + 3);
                c = v.Count;
                v.Add(u0); v.Add(u1); v.Add(tip);
                t.Add(c); t.Add(c + 2); t.Add(c + 1);
                _ = r0;
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetTriangles(t, 0);
            m.RecalculateNormals();
            // Dışa bakan yüzler.
            var tt = m.triangles;
            for (int i = 0; i < tt.Length; i += 3)
            {
                var fn = Vector3.Cross(v[tt[i + 1]] - v[tt[i]], v[tt[i + 2]] - v[tt[i]]);
                var cc = (v[tt[i]] + v[tt[i + 1]] + v[tt[i + 2]]) / 3f;
                if (Vector3.Dot(fn, new Vector3(cc.x, 0f, cc.z) + Vector3.up * Mathf.Max(0f, cc.y - shoulder)) < 0f) { int x = tt[i + 1]; tt[i + 1] = tt[i + 2]; tt[i + 2] = x; }
            }
            m.triangles = tt;
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        });
    }
}
