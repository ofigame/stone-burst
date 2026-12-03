using System.Collections.Generic;
using KatKat.View;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-03 arazi ve su (teknik belge §6, §11). Arazi yolu dikkate alır: her noktanın yüksekliği en yakın yol noktasının
    /// yüksekliğinden başlar, yoldan uzaklaştıkça (smoothstep) gezegene özel katmanlı gürültüye geçer (düşük frekans: tepe ve
    /// vadi, orta: biçim, yüksek: yüzey ayrıntısı). Yol üst üste binen virajlarda bile gömülmez (yükseklik en yakın yola göre).
    /// Gezegen türleri: yumuşak tepe, kayalık, teras, mimari teras, bulut kümeleri, yönlü kumul, krater (çökük merkez, kabarık
    /// halka, yumuşak geçiş), ay kraterleri, teknolojik platform. Su: özel gölgelendiricili deniz, köprü altından akan nehir
    /// şeridi (kenarlarda köpük), eğrisel şelale (aşağı akan doku, köpük, sıçrama parçacıkları, sis).
    /// </summary>
    public sealed partial class LaneRun
    {
        private struct TerrProf { public float Hill, Scale, Mid, Det, Drop; public int Kind; }
        private struct Crat { public Vector2 C; public float R, D; }

        private readonly List<Vector2> _cl = new List<Vector2>();
        private readonly List<float> _clS = new List<float>();
        private readonly Dictionary<long, List<int>> _clGrid = new Dictionary<long, List<int>>();
        private readonly List<Crat> _craters = new List<Crat>();
        private TerrProf _tp;
        private const float ClCell = 6f;
        private static float RoadEdge => PathHalf + CurbW;

        private TerrProf ProfFor(int i)
        {
            switch (i)
            {
                case 1: return new TerrProf { Hill = 2.2f, Scale = 20f, Mid = 1.0f, Det = 0.22f, Drop = 1.0f, Kind = 1 };
                case 2: return new TerrProf { Hill = 2.4f, Scale = 30f, Mid = 0.4f, Det = 0.06f, Drop = 0.5f, Kind = 2 };
                case 3: return new TerrProf { Hill = 1.8f, Scale = 26f, Mid = 0.2f, Det = 0.03f, Drop = 0.4f, Kind = 3 };
                case 4: return new TerrProf { Hill = 2.0f, Scale = 16f, Mid = 0.9f, Det = 0.08f, Drop = 0.3f, Kind = 4 };
                case 5: return new TerrProf { Hill = 2.8f, Scale = 30f, Mid = 0.4f, Det = 0.06f, Drop = 0.6f, Kind = 5 };
                case 6: return new TerrProf { Hill = 1.3f, Scale = 30f, Mid = 0.6f, Det = 0.14f, Drop = 0.5f, Kind = 6 };
                case 7: return new TerrProf { Hill = 0.9f, Scale = 30f, Mid = 0.5f, Det = 0.1f, Drop = 0.4f, Kind = 7 };
                case 8: return new TerrProf { Hill = 1.5f, Scale = 24f, Mid = 0.3f, Det = 0.04f, Drop = 0.4f, Kind = 8 };
                default: return new TerrProf { Hill = 3.0f, Scale = 38f, Mid = 0.7f, Det = 0.12f, Drop = 0.6f, Kind = 0 };
            }
        }

        /// <summary>Yol merkez çizgisinin yatay örnekleri (1 m) ve ızgara dizini; kraterler.</summary>
        private void PrepareTerrain()
        {
            _tp = ProfFor(_w.Index);
            _cl.Clear(); _clS.Clear(); _clGrid.Clear(); _craters.Clear();
            for (float s = -40f; s <= _track.Length + 50f; s += 1f)
            {
                var c = _track.Center(s);
                int i = _cl.Count;
                _cl.Add(new Vector2(c.x, c.z));
                _clS.Add(s);
                long k = CellKey(Mathf.FloorToInt(c.x / ClCell), Mathf.FloorToInt(c.z / ClCell));
                if (!_clGrid.TryGetValue(k, out var l)) _clGrid[k] = l = new List<int>();
                l.Add(i);
            }
            if (_tp.Kind == 6 || _tp.Kind == 7)
            {
                var rng = new System.Random(_level * 13 + _w.Index * 101);
                for (int i = 0; i < 40; i++)
                {
                    float s = (float)rng.NextDouble() * _track.Length, side = rng.NextDouble() < 0.5 ? -1f : 1f;
                    float R = 3f + (float)rng.NextDouble() * (_tp.Kind == 7 ? 6f : 4f);
                    float x = side * (RoadEdge + R * 1.6f + 1.5f + (float)rng.NextDouble() * 10f);
                    var p = _track.Point(s, x, 0f);
                    if (Nearest(new Vector2(p.x, p.z), out _) < R * 1.6f + RoadEdge + 1f) continue;
                    _craters.Add(new Crat { C = new Vector2(p.x, p.z), R = R, D = 0.7f + (float)rng.NextDouble() * 1.1f });
                }
            }
        }

        private static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>Yatay uzaklık ve en yakın yol noktasının S değeri.</summary>
        private float Nearest(Vector2 p, out float s)
        {
            int cx = Mathf.FloorToInt(p.x / ClCell), cz = Mathf.FloorToInt(p.y / ClCell);
            float best = float.MaxValue; int bi = -1;
            for (int ring = 0; ring <= 8; ring++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                    for (int dz = -ring; dz <= ring; dz++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring) continue;
                        if (!_clGrid.TryGetValue(CellKey(cx + dx, cz + dz), out var l)) continue;
                        foreach (int i in l) { float d = (_cl[i] - p).sqrMagnitude; if (d < best) { best = d; bi = i; } }
                    }
                // Bulunan nokta bu halkadan daha yakınsa daha dış halkada daha yakını olamaz.
                if (bi >= 0 && Mathf.Sqrt(best) <= ring * ClCell) break;
            }
            if (bi < 0) { s = 0f; return 999f; }
            // Komşu örnek arasında ince ayar.
            float bs = _clS[bi], bd = Mathf.Sqrt(best);
            for (int j = -1; j <= 1; j += 2)
            {
                int k = bi + j; if (k < 0 || k >= _cl.Count) continue;
                var a = _cl[bi]; var b = _cl[k];
                var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
                float d = (a + ab * t - p).magnitude;
                if (d < bd) { bd = d; bs = Mathf.Lerp(_clS[bi], _clS[k], t); }
            }
            s = bs;
            return bd;
        }

        /// <summary>Gezegenin araziye özgü göreli yükseklik gürültüsü (yoldan bağımsız).</summary>
        private float TerrNoise(Vector2 p)
        {
            var tp = _tp;
            float o = _w.Index * 17.3f + 3.1f;
            float low = Mathf.PerlinNoise(p.x / tp.Scale + o, p.y / tp.Scale + o * 0.7f);
            float h;
            if (tp.Kind == 5)
            {
                // Yönlü kumul: rüzgâr yönünde asimetrik sırtlar.
                float d = (p.x * 0.8f + p.y * 0.6f) / 8f + low * 4f;
                float w = Mathf.Repeat(d / (Mathf.PI * 2f), 1f);
                float prof = w < 0.7f ? Smooth(0f, 0.7f, w) : 1f - Smooth(0.7f, 1f, w);
                h = tp.Hill * prof * (0.6f + 0.8f * low) - tp.Hill * 0.3f;
            }
            else if (tp.Kind == 4)
            {
                // Bulut kümeleri: yuvarlak tümsekler.
                float b = Mathf.PerlinNoise(p.x / 7f + o, p.y / 7f - o);
                h = (low - 0.4f) * tp.Hill * 1.6f + Mathf.Pow(b, 3f) * 2.2f;
            }
            else h = (low - 0.42f) * tp.Hill * 2f;
            h += (Mathf.PerlinNoise(p.x / 9f + o * 2f, p.y / 9f - o) - 0.5f) * tp.Mid * 2f;
            if (tp.Kind == 1) h += (1f - Mathf.Abs(2f * Mathf.PerlinNoise(p.x / 6f - o, p.y / 6f + o) - 1f)) * 1.1f; // kayalık sırtlar
            if (tp.Kind == 2 || tp.Kind == 3 || tp.Kind == 8)
            {
                float step = tp.Kind == 3 ? 0.9f : tp.Kind == 8 ? 1.4f : 1.2f;
                float k = Mathf.Floor(h / step), f = h / step - k;
                h = (k + Smooth(0.72f, 1f, f)) * step;
            }
            h += (Mathf.PerlinNoise(p.x / 2.6f, p.y / 2.6f + o) - 0.5f) * tp.Det * 2f;
            foreach (var c in _craters)
            {
                float r = (p - c.C).magnitude / c.R;
                if (r > 1.7f) continue;
                float bowl = r < 1f ? -c.D * (1f - r * r) : 0f;
                float rim = 0.42f * c.D * Mathf.Exp(-((r - 1f) / 0.26f) * ((r - 1f) / 0.26f));
                h += bowl + rim;
            }
            return h;
        }

        /// <summary>Dünya (yerel) noktasının arazi yüksekliği.</summary>
        private float TerrainHeight(Vector3 at)
        {
            var p = new Vector2(at.x, at.z);
            float d = Nearest(p, out float s);
            float e0 = RoadEdge, baseH = _track.H(s) + 0.06f;
            if (d <= e0) return baseH;
            float t = Smooth(e0, e0 + 5.5f, d);
            float drop = -_tp.Drop * Smooth(e0, TerrainW, d);
            float h = baseH + t * TerrNoise(p) + drop;
            return _course.Branches.Count > 0 ? BranchCut(p, s, h) : h;
        }

        /// <summary>Yol çerçevesinde (s, x) noktasında zeminin yola göre yüksekliği.</summary>
        private float GroundY(float s, float x)
        {
            if (Mathf.Abs(x) <= PathHalf) return 0f;
            if (Mathf.Abs(x) <= RoadEdge) return CurbH;
            return TerrainHeight(_track.Point(s, x, 0f)) - _track.H(s);
        }

        private static readonly float[] TerrCols = { 0f, 0.6f, 1.5f, 2.8f, 4.5f, 6.5f, 9f, 12f, 15.5f, 19f, 23f };

        /// <summary>a–b arası iki yan arazi: 40 m parçalar, sıklaşan sütunlar, yumuşak normaller, dünya düzleminde UV.</summary>
        private void TerrainChunks(float a, float b)
        {
            var mat = MatT(_pal.Land, _w.Ground, DefaultGloss(_w.Ground));
            int k = 0;
            for (float c = a; c < b - 0.01f; c += ChunkLen, k++)
            {
                var rows = RoadSamples(_track, c, Mathf.Min(b, c + ChunkLen));
                foreach (float side in new[] { -1f, 1f })
                {
                    var cols = new List<float>();
                    foreach (float o in TerrCols) cols.Add(RoadEdge + o);
                    cols.Add(TerrainW);
                    var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                    foreach (float s in rows)
                        foreach (float x in cols)
                        {
                            var p = _track.Point(s, side * x, 0f);
                            p.y = x <= RoadEdge + 0.01f ? _track.H(s) + 0.06f : TerrainHeight(p);
                            v.Add(p);
                            uv.Add(new Vector2(p.x, p.z) * 0.24f);
                        }
                    int w = cols.Count;
                    for (int i = 0; i < rows.Count - 1; i++)
                        for (int j = 0; j < w - 1; j++)
                        {
                            // Sol tarafta iç sütun sağda: "a" her zaman soldaki kenar olmalı (yukarı bakan yüz).
                            int i0 = i * w + j, i1 = i0 + 1, n0 = i0 + w, n1 = n0 + 1;
                            if (side > 0) { t.Add(i0); t.Add(n0); t.Add(i1); t.Add(i1); t.Add(n0); t.Add(n1); }
                            else { t.Add(i1); t.Add(n1); t.Add(i0); t.Add(i0); t.Add(n1); t.Add(n0); }
                        }
                    var mesh = new Mesh { name = "Terrain" + k, hideFlags = HideFlags.DontSave };
                    mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
                    mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                    _owned.Add(mesh);
                    var g = MeshObj("Terrain", mesh, new[] { mat }, null, Vector3.zero, Quaternion.identity, Vector3.one, false);
                    g.GetComponent<MeshRenderer>().receiveShadows = true;
                }
            }
        }

        // ---- Su ------------------------------------------------------------------------------------------

        private Material _river, _fallMat;

        private Material WaterShaderMat(Vector2 flow, bool fall)
        {
            var sh = Resources.Load<Shader>("LaneRun/RunWater");
            if (sh == null) sh = Shader.Find("KatKat/RunWater");
            if (sh == null) return MatT(Color.Lerp(_pal.Water, new Color(0.1f, 0.3f, 0.36f), 0.45f), Tx.Water, 0.95f, 0.1f, 260f);
            var m = new Material(sh) { hideFlags = HideFlags.DontSave };
            var w = _pal.Water;
            m.SetColor("_Shallow", Color.Lerp(w, new Color(0.55f, 0.92f, 0.9f), fall ? 0.55f : 0.35f));
            m.SetColor("_Deep", Color.Lerp(w, new Color(0.04f, 0.18f, 0.3f), 0.5f));
            m.SetColor("_Sky", Color.Lerp(_w.Haze, Color.white, 0.25f));
            m.SetTexture("_NormalTex", Nrm(Tx.Water));
            m.SetVector("_Flow", new Vector4(flow.x, flow.y, flow.x * 0.6f - flow.y * 0.4f, flow.y * 0.6f + flow.x * 0.4f));
            m.SetFloat("_Fall", fall ? 1f : 0f);
            m.SetFloat("_Alpha", fall ? 0.86f : 0.92f);
            m.SetFloat("_Wave", fall ? 0f : 0.05f);
            var sun = Quaternion.Euler(43f, 38f, 0f) * Vector3.back;
            m.SetVector("_SunDir", new Vector4(-sun.x, -sun.y, -sun.z, 0f));
            _owned.Add(m);
            return m;
        }

        private Material GlassMat(Color c)
        {
            var sh = Resources.Load<Shader>("LaneRun/RunGlass");
            if (sh == null) sh = Shader.Find("KatKat/RunGlass");
            if (sh == null) return MatG(c, 0.9f);
            string key = "glass" + ColorUtility.ToHtmlStringRGBA(c);
            if (_tmats.TryGetValue(key, out var m)) return m;
            m = new Material(sh) { hideFlags = HideFlags.DontSave };
            m.SetColor("_Color", c);
            m.SetColor("_Rim", new Color(1f, 1f, 1f, 0.75f));
            _tmats[key] = m;
            _owned.Add(m);
            return m;
        }

        /// <summary>Deniz düzlemi (uv.x 0,5: derin renk, köpük yok).</summary>
        private void Sea(Vector3 cen, float y)
        {
            const float R = 700f;
            var mesh = new Mesh { name = "Sea", hideFlags = HideFlags.DontSave };
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            const int n = 16;
            for (int j = 0; j <= n; j++)
                for (int i = 0; i <= n; i++)
                {
                    v.Add(new Vector3(cen.x - R + 2f * R * i / n, y, cen.z - R + 2f * R * j / n));
                    uv.Add(new Vector2(0.5f, j));
                }
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int a = j * (n + 1) + i;
                    t.Add(a); t.Add(a + n + 1); t.Add(a + 1); t.Add(a + 1); t.Add(a + n + 1); t.Add(a + n + 2);
                }
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            _owned.Add(mesh);
            _water = WaterShaderMat(new Vector2(0.012f, 0.008f), false);
            MeshObj("Water", mesh, new[] { _water }, null, Vector3.zero, Quaternion.identity, Vector3.one, false);
        }

        /// <summary>Köprü altından akan nehir: köprü ortasında yola dik, kıyılarda (uçurum dipleri) köpük; uzakta hafif kıvrılır.</summary>
        private void River(float a, float b, float waterY)
        {
            var tr = _track;
            float sm = (a + b) * 0.5f, half = (b - a) * 0.5f - 0.4f;
            var c = tr.Center(sm); c.y = waterY + 0.12f;
            var right = tr.Right(sm); var fwd = tr.Forward(sm);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            int rows = 0;
            for (float L = -170f; L <= 170.01f; L += 3f, rows++)
            {
                float far = Smooth(TerrainW + 4f, TerrainW + 40f, Mathf.Abs(L));
                float mean = Mathf.Sin(L / 26f) * 7f * far;
                float wd = half * (1f + 0.5f * far);
                var mid = c + right * L + fwd * mean;
                v.Add(mid - fwd * wd); uv.Add(new Vector2(0f, L / 6f));
                v.Add(mid + fwd * wd); uv.Add(new Vector2(1f, L / 6f));
            }
            for (int i = 0; i < rows - 1; i++)
            {
                int a0 = i * 2, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
                t.Add(a0); t.Add(a1); t.Add(b0); t.Add(b0); t.Add(a1); t.Add(b1);
            }
            var mesh = new Mesh { name = "River", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            _owned.Add(mesh);
            var flow = new Vector2(right.x, right.z) * 0.06f;
            _river = WaterShaderMat(flow, false);
            _river.SetFloat("_FoamW", 0.05f);
            MeshObj("River", mesh, new[] { _river }, null, Vector3.zero, Quaternion.identity, Vector3.one, false);
        }

        // ---- Şelale --------------------------------------------------------------------------------------

        private Vector3 _fallBase; private bool _hasFall; private float _fallSpawn; private Vector3 _fallRight, _fallOut;

        /// <summary>
        /// Şelale (belge §11): kaya yüzünden dudakla öne taşan, eğrisel düşey su yüzü (aşağı akan doku, beyaz çizgiler), dipte
        /// köpük kümeleri, sıçrama parçacıkları ve hafif sis. Kayanın üstü çimen, kenarında yosunlu kayalar.
        /// </summary>
        private void BuildWaterfall(RunItem it)
        {
            var tr = _track;
            var c = tr.Point(it.S, it.Param, 0f);
            float bottom = tr.MinY - 7f, top = c.y + 9f;
            var rot = Quaternion.Euler(0f, tr.Yaw(it.S) + 90f * Mathf.Sign(it.Param), 0f);
            var outDir = rot * Vector3.back; var rightDir = rot * Vector3.right;
            var rockC = Color.Lerp(_pal.Rock, Color.black, 0.08f);
            PrimQ(PrimitiveType.Cube, "FallCliff", new Vector3(c.x, (top + bottom) * 0.5f, c.z) + rot * new Vector3(0f, 0f, 2.4f), new Vector3(16f, top - bottom, 4f), rockC, null, rot);
            PrimQ(PrimitiveType.Cube, "FallTop", new Vector3(c.x, top + 0.1f, c.z) + rot * new Vector3(0f, 0f, 2.4f), new Vector3(16.4f, 0.5f, 4.4f), _pal.Land, null, rot);
            var rng = new System.Random(Mathf.RoundToInt(it.S));
            for (int i = 0; i < 7; i++)
            {
                float x = -7f + i * 2.3f; if (Mathf.Abs(x) < 3f) continue;
                PrimQ(PrimitiveType.Sphere, "Boulder", new Vector3(c.x, top + 0.2f, c.z) + rot * new Vector3(x, 0f, 0.6f), new Vector3(2f, 1.4f, 1.8f) * (0.8f + (float)rng.NextDouble() * 0.5f), rockC, null, rot);
            }
            // Eğrisel su yüzü.
            const int nu = 6, nt = 18;
            float w = 5f;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            var lip = new Vector3(c.x, top, c.z) + rot * new Vector3(0f, 0f, 0.2f);
            for (int j = 0; j <= nt; j++)
            {
                float tt = j / (float)nt;
                float o = 0.15f + 1.5f * (1f - Mathf.Pow(1f - tt, 3f));
                for (int i = 0; i <= nu; i++)
                {
                    float u = -w * 0.5f + w * i / nu;
                    float spread = 1f + 0.25f * tt;
                    v.Add(lip + rightDir * u * spread + Vector3.down * (top - bottom) * tt + outDir * o);
                    uv.Add(new Vector2(i / (float)nu, tt * (top - bottom) / 5f));
                }
            }
            for (int j = 0; j < nt; j++)
                for (int i = 0; i < nu; i++)
                {
                    int a = j * (nu + 1) + i;
                    t.Add(a); t.Add(a + 1); t.Add(a + nu + 1); t.Add(a + 1); t.Add(a + nu + 2); t.Add(a + nu + 1);
                }
            var mesh = new Mesh { name = "Fall", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            _owned.Add(mesh);
            _fallMat = WaterShaderMat(Vector2.zero, true);
            MeshObj("Fall", mesh, new[] { _fallMat }, null, Vector3.zero, Quaternion.identity, Vector3.one, false);
            // Dipte köpük ve sis.
            var baseP = new Vector3(c.x, bottom + 0.3f, c.z) + outDir * 1.8f;
            for (int i = 0; i < 6; i++)
                Prim(PrimitiveType.Sphere, "Foam", baseP + rightDir * ((i - 2.5f) * 1.1f) + outDir * ((i % 2) * 0.6f), new Vector3(2.2f, 0.9f, 1.8f), Color.white);
            foreach (float k in new[] { 1f, 2.2f })
            {
                var mist = FxSprite(FxKit.Glow, new Color(1f, 1f, 1f, 0.22f / k));
                mist.transform.localPosition = baseP + Vector3.up * (1.2f * k) + outDir * 0.8f;
                float mk = 7f * k / Mathf.Max(0.001f, FxKit.Glow.bounds.size.x);
                mist.transform.localScale = new Vector3(mk, mk * 0.6f, 1f);
                mist.transform.localRotation = rot * Quaternion.Euler(0f, 180f, 0f);
            }
            _fallBase = baseP; _fallRight = rightDir; _fallOut = outDir; _hasFall = true;
        }

        /// <summary>Şelale dibinde sıçrama parçacıkları (yalnız yakındayken).</summary>
        private void TickFall(float dt)
        {
            if (!_hasFall || _runner == null) return;
            if ((_runner.localPosition - _fallBase).sqrMagnitude > 110f * 110f) return;
            _fallSpawn += dt;
            int n = 0;
            while (_fallSpawn > 0.05f && n++ < 4)
            {
                _fallSpawn -= 0.05f;
                float r1 = Mathf.Repeat(_clock * 7.31f + n * 0.37f, 1f), r2 = Mathf.Repeat(_clock * 3.17f + n * 0.61f, 1f);
                var sp = FxSprite(FxKit.Glow, new Color(1f, 1f, 1f, 0.8f));
                sp.transform.localPosition = _fallBase + _fallRight * (r1 - 0.5f) * 4.5f;
                _fx.Add(new Fx { R = sp, V = Vector3.up * (3f + r2 * 3f) + _fallOut * (1f + r1 * 2f) + _fallRight * (r2 - 0.5f) * 2f, Life = 0.9f, Size = 0.7f + r2 * 0.6f, C = Color.white, G = 9f });
            }
        }
    }
}
