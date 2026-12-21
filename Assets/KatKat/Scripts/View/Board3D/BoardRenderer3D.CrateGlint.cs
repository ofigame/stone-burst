using KatKat.Core;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-13 (kullanıcı: "bunlara ışıltı animasyonuda ekle kırılıp içindeki kristaller gözükünce uygun ışıltıları animasyonları ekle"):
    /// Kristal Kaya açılıp kristaller göründüğünde kristallerin üstünde sırayla yanıp sönen dört köşeli ışıltılar; Katmanlı Kayanın mavi
    /// damarı ve altın çekirdeğinde de daha seyrek ışıltı. Her vuruşta hücreden yukarı süzülen ışıltı serpintisi.
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private static Texture2D _glintTex;

        // Görseldeki kristal tepelerinin yeri (karo içinde u sağa, v aşağı 0–1): aşama 1 üç, aşama 2 iki, aşama 3 tek kristal.
        private static readonly Vector2[][] GeodeGlintAt =
        {
            new Vector2[0],
            new[] { new Vector2(0.5f, 0.3f), new Vector2(0.34f, 0.5f), new Vector2(0.66f, 0.5f), new Vector2(0.56f, 0.62f) },
            new[] { new Vector2(0.4f, 0.46f), new Vector2(0.6f, 0.52f), new Vector2(0.47f, 0.66f) },
            new[] { new Vector2(0.52f, 0.46f), new Vector2(0.44f, 0.64f) },
        };
        private static readonly Vector2[] LayerBlueAt = { new Vector2(0.4f, 0.55f), new Vector2(0.66f, 0.42f), new Vector2(0.55f, 0.7f) };
        private static readonly Vector2[] LayerGoldAt = { new Vector2(0.3f, 0.3f), new Vector2(0.68f, 0.58f), new Vector2(0.42f, 0.72f) };

        /// <summary>Kasanın kalıcı ışıltılarını aşamasına göre yeniden kurar.</summary>
        private void CrateGlints(CrateView v, int i)
        {
            if (v.Glints != null) foreach (var g in v.Glints) if (g != null) Destroy(g.gameObject);
            v.Glints = null;
            v.GlintPh = null;
            if (v.Root == null || v.Top == null || v.Hits <= 0) return;
            Vector2[] at = null;
            if (v.Kind == CellState.CrateKindCrystal) at = GeodeGlintAt[Mathf.Clamp(4 - v.Hits, 0, 3)];
            else if (v.Kind == CellState.CrateKindLayer) at = v.Hits == 2 ? LayerBlueAt : v.Hits == 1 ? LayerGoldAt : null;
            if (at == null || at.Length == 0) return;
            var s = S;
            var top = v.Top.transform;
            float w = top.localScale.x, d = top.localScale.z;
            v.Glints = new MeshRenderer[at.Length];
            v.GlintPh = new float[at.Length];
            var mat = Mat(9000060, GlintTex(), 3030);
            for (int k = 0; k < at.Length; k++)
            {
                float y = top.localPosition.y + 0.004f + k * 0.0005f;
                var q = Quad(v.Root, "CrateGlint", y, Vector3.one * s.CellSizeX * 0.42f);
                q.transform.localPosition = top.localPosition + new Vector3((at[k].x - 0.5f) * w, 0.004f + k * 0.0005f, (0.5f - at[k].y) * d);
                q.sharedMaterial = mat;
                Fade(q, 0f);
                v.Glints[k] = q;
                // Işıltılar aynı anda değil sırayla yanar (hücreye göre de kayık).
                v.GlintPh[k] = k * 0.55f + (i * 0.37f) % 1.7f;
            }
        }

        /// <summary>Kalıcı ışıltılar: her biri ~1,7 sn'de bir kısa parlayıp söner, parlarken döner.</summary>
        private void GlintTick(float dt)
        {
            foreach (var kv in _crates)
            {
                var v = kv.Value;
                if (v.Glints == null) continue;
                float cell = S.CellSizeX;
                for (int k = 0; k < v.Glints.Length; k++)
                {
                    var g = v.Glints[k];
                    if (g == null) continue;
                    v.GlintPh[k] += dt;
                    const float Period = 1.7f, On = 0.55f;
                    float t = Mathf.Repeat(v.GlintPh[k], Period);
                    float a = t < On ? Mathf.Sin(t / On * Mathf.PI) : 0f;
                    g.transform.localScale = Vector3.one * cell * (0.18f + 0.34f * a);
                    g.transform.localRotation = Quaternion.Euler(0f, t * 70f, 0f);
                    Fade(g, a);
                }
            }
        }

        /// <summary>Vuruş anında hücreden yukarı süzülen ışıltı serpintisi (<paramref name="n"/> adet).</summary>
        private void CrateSparkleBurst(int i, int n)
        {
            if (i < 0 || i >= _cellRoots.Length || _cellRoots[i] == null) return;
            var s = S;
            var root = _cellRoots[i];
            float cell = s.CellSizeX;
            var mat = Mat(9000061, GlintTex(), 3205);
            for (int k = 0; k < n; k++)
            {
                float size = cell * Random.Range(0.28f, 0.5f);
                float y = s.StoneHeight * 2.3f + k * 0.002f;
                var q = Quad(root.parent, "CrateSparkle", y, Vector3.one * size);
                q.transform.localPosition = root.localPosition + new Vector3(Random.Range(-0.38f, 0.38f) * cell, y, Random.Range(-0.32f, 0.38f) * cell);
                q.sharedMaterial = mat;
                Fade(q, 0f);
                // Ekranda yukarı (+z) süzülür, hafif yana savrulur; sırayla doğar.
                var vel = new Vector3(Random.Range(-0.5f, 0.5f), 0f, Random.Range(0.6f, 1.4f)) * cell;
                _shards.Add(new Shard { T = q.transform, R = q, V = vel, Spin = Random.Range(-120f, 120f), Life = Random.Range(0.55f, 0.95f), Size = size, Float = true, Age = -k * 0.04f });
            }
        }

        /// <summary>Dört köşeli ışıltı (önceden çarpılmış): ince yatay-dikey ışınlar, açık camgöbeği hale, beyaz çekirdek.</summary>
        private static Texture2D GlintTex()
        {
            if (_glintTex != null) return _glintTex;
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "CrateGlint", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float au = Mathf.Abs(u), av = Mathf.Abs(v);
                    float rays = Mathf.Exp(-av * 26f) * (1f - au) + Mathf.Exp(-au * 26f) * (1f - av);
                    float diag = (Mathf.Exp(-Mathf.Abs(u - v) * 30f) + Mathf.Exp(-Mathf.Abs(u + v) * 30f)) * Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v) * 2.2f) * 0.5f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float halo = Mathf.Exp(-r * r * 18f) * 0.8f;
                    float a = Mathf.Clamp01(rays + diag + halo);
                    var c = Color.Lerp(new Color(0.55f, 0.95f, 1f), Color.white, Mathf.Clamp01(1.2f - r * 3f));
                    px[y * n + x] = new Color(c.r * a, c.g * a, c.b * a, a);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return _glintTex = t;
        }
    }
}
