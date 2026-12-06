using System.Collections.Generic;
using KatKat.Core;
using KatKat.View;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-06 blok indirme tahta özel taşı (kullanıcı: "roket ve prizma oluştuğu noktada hücrede dursun. Botuları tam hücreye göre
    /// olacak. oldukları yerde büyüyüp küçülecekler altlarında bir ışıltı olacak hareketli ışıltı, ışıltı hücre karesi olacak. Büyüyüp
    /// küçülürken en büyük hali hücreyi taşmayacak"): taşsız hücrede roket/prizma simgesi nefes alır gibi büyüyüp küçülür (en büyük hâli
    /// hücre içinde); altında hücre karesi biçiminde, üzerinden çapraz ışık şeridi geçen parıltı.
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private sealed class SpecialView { public Transform Root; public MeshRenderer Glow; public MeshRenderer[] Icons; public SpecialKind Kind; public float T; }
        private readonly Dictionary<int, SpecialView> _specials = new Dictionary<int, SpecialView>();
        private static Texture2D[] _glowFrames;
        private const int GlowFrames = 16;
        private readonly Dictionary<Sprite, Mesh> _spriteMeshes = new Dictionary<Sprite, Mesh>();

        /// <summary>Tahtada duran (taşsız hücredeki) özel taşları modelle eşler.</summary>
        public void SyncSpecials(BoardState b)
        {
            if (_rows <= 0 || b == null || b.Width != _cols || b.Height != _rows) return;
            for (int r = 0; r < _rows; r++)
                for (int c = 0; c < _cols; c++)
                {
                    int i = r * _cols + c;
                    var cell = b[c, r];
                    var want = cell.Active && cell.Layers.Count == 0 ? cell.Special : SpecialKind.None;
                    _specials.TryGetValue(i, out var v);
                    if (v != null && v.Kind == want) continue;
                    if (v != null) { if (v.Root != null) Destroy(v.Root.gameObject); _specials.Remove(i); }
                    if (want == SpecialKind.None) continue;
                    // 2026-12-06 (kullanıcı: "Prizma ve roketin altında taş olmayacak taş yerine onlar olacak"): patlayan taş görünümde
                    // hücreden kalkmadan özel taş belirmez (taşın üstünde durmasın).
                    if (i < _cells.Length && _cells[i] != null && _cells[i].Count > 0) continue;
                    v = MakeSpecial(i, want);
                    if (v != null) _specials[i] = v;
                }
        }

        private SpecialView MakeSpecial(int i, SpecialKind kind)
        {
            var sprite = SpecialArt.For(kind);
            if (sprite == null) return null;
            var s = S;
            var root = new GameObject("Special").transform;
            root.SetParent(_cellRoots[i], false);
            var v = new SpecialView { Root = root, Kind = kind, T = Random.Range(0f, 1f) };
            // 2026-12-06 (kullanıcı: "Prizma ve roketin altında taş olmayacak taş yerine onlar olacak"): ışıltı taş kapağı gibi durmasın; hücre
            // zemininde ışıyan kare, simge taşın yerinde.
            v.Glow = Quad(root, "SpecialGlow", 0.012f, new Vector3(s.CellSizeX * 1.0f, 1f, s.CellSizeZ * 1.0f));
            Fade(v.Glow, 1f);
            int n = kind.IsDoubleRocket() ? 2 : 1;
            v.Icons = new MeshRenderer[n];
            var mesh = SpriteMesh(sprite);
            var mat = Mat(9200000 + (sprite.texture.name.GetHashCode() & 0xFFFF), sprite.texture, 3230);
            mat.SetFloat("_Premul", 0f); // sprite dokusu düz alfa: saydam kenar beyaz kare gibi görünmesin
            for (int k = 0; k < n; k++)
            {
                var q = Quad(root, "SpecialIcon", s.StoneHeight + 0.02f + k * 0.002f, Vector3.one);
                q.GetComponent<MeshFilter>().sharedMesh = mesh;
                q.sharedMaterial = mat;
                Fade(q, 1f);
                v.Icons[k] = q;
            }
            SpecialPose(v, 0f);
            return v;
        }

        /// <summary>Simgeyi hücreye sığdırır: en uzun kenar hücrenin <paramref name="k"/> katı; çift rokette iki simge alt alta.</summary>
        private void SpecialPose(SpecialView v, float pulse)
        {
            var s = S;
            var sprite = SpecialArt.For(v.Kind);
            float w = sprite.textureRect.width, h = sprite.textureRect.height, longest = Mathf.Max(w, h);
            bool twin = v.Icons.Length > 1;
            // Nefes: %80 → %94 (hücreyi taşmaz).
            float k = Mathf.Lerp(0.8f, 0.94f, pulse) * (twin ? 0.62f : 1f);
            float cell = Mathf.Min(s.CellSizeX, s.CellSizeZ);
            float sx = cell * k * w / longest, sz = cell * k * h / longest;
            // 2026-12-06 (kullanıcı: "Roketler belirgin olsun diye kalınlaştıralım"): roketin ince kenarı 1,7 kat (hücreyi taşmaz).
            if (v.Kind.IsRocket())
            {
                if (sx < sz) sx = Mathf.Min(sx * 1.7f, cell * k); else sz = Mathf.Min(sz * 1.7f, twin ? cell * 0.4f : cell * k);
            }
            for (int j = 0; j < v.Icons.Length; j++)
            {
                var t = v.Icons[j].transform;
                t.localScale = new Vector3(sx, 1f, sz);
                float off = twin ? (j == 0 ? 0.2f : -0.2f) * cell : 0f;
                t.localPosition = new Vector3(0f, s.StoneHeight + 0.02f + j * 0.002f, off);
            }
        }

        private void SpecialTick(float dt)
        {
            if (_specials.Count == 0) return;
            if (_glowFrames == null) BuildGlowFrames();
            foreach (var kv in _specials)
            {
                var v = kv.Value;
                if (v.Root == null) continue;
                v.T += dt;
                float pulse = 0.5f + 0.5f * Mathf.Sin(v.T * Mathf.PI * 2f / 1.1f);
                SpecialPose(v, pulse);
                // Parıltı: çapraz ışık şeridi kareden geçer (1,4 sn), arada yumuşak nabız.
                int f = Mathf.FloorToInt((v.T % 1.4f) / 1.4f * GlowFrames) % GlowFrames;
                v.Glow.sharedMaterial = Mat(9300000 + f, _glowFrames[f], 3025);
                Fade(v.Glow, 0.75f + 0.25f * pulse);
            }
        }

        private Mesh SpriteMesh(Sprite sp)
        {
            if (_spriteMeshes.TryGetValue(sp, out var m) && m != null) return m;
            var r = sp.textureRect;
            float tw = sp.texture.width, th = sp.texture.height;
            float u0 = r.xMin / tw, u1 = r.xMax / tw, v0 = r.yMin / th, v1 = r.yMax / th;
            m = new Mesh { name = "SpecialQuad", hideFlags = HideFlags.DontSave };
            m.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
            m.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return _spriteMeshes[sp] = m;
        }

        /// <summary>Hücre karesi parıltısı (önceden çarpılmış): yumuşak kenarlı altın-beyaz kare, içinden geçen çapraz ışık şeridi.</summary>
        private static void BuildGlowFrames()
        {
            const int n = 96;
            _glowFrames = new Texture2D[GlowFrames];
            for (int f = 0; f < GlowFrames; f++)
            {
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "SpecialGlow" + f, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                float band = Mathf.Lerp(-1.6f, 1.6f, f / (float)(GlowFrames - 1));
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                        // 2026-12-06 (kullanıcı: "altına halka şeklinde ışıltı yapmışsın ama hücrenin kendisi ışıltı olacak"): hücre karesinin
                        // tamamı ışıyan dolu kare; ortası sıcak beyaz, kenara doğru altın, yumuşak kenar; üstünden çapraz ışık şeridi geçer.
                        float qx = Mathf.Abs(u) - 0.8f, qy = Mathf.Abs(v) - 0.8f;
                        float box = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - 0.14f;
                        float inside = Mathf.Clamp01(-box * 30f);
                        float center = 1f - Mathf.Clamp01(Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)));
                        // Zeminde ışıyan hücre: kenarda parlak altın çerçeve ışığı, içe doğru yumuşak sönen sıcak ışık (taş kapağı gibi
                        // dolu ve opak değil).
                        float edge = Mathf.Clamp01(1f - Mathf.Abs(box + 0.05f) * 9f);
                        float fill = inside * (0.28f + 0.22f * (1f - center));
                        float sheen = Mathf.Exp(-Mathf.Pow((u + v) * 0.5f - band, 2f) / 0.025f) * inside;
                        float a = Mathf.Clamp01(fill + edge * 0.75f + sheen * 0.35f);
                        var c = Color.Lerp(new Color(1f, 0.62f, 0.15f), new Color(1f, 0.9f, 0.55f), Mathf.Clamp01(edge + center * 0.5f));
                        c = Color.Lerp(c, Color.white, Mathf.Clamp01(sheen * 0.9f));
                        px[y * n + x] = new Color(c.r * a, c.g * a, c.b * a, a);
                    }
                t.SetPixels32(px);
                t.Apply(false, true);
                _glowFrames[f] = t;
            }
        }

        private void SpecialClear()
        {
            foreach (var kv in _specials) if (kv.Value.Root != null) Destroy(kv.Value.Root.gameObject);
            _specials.Clear();
        }
    }
}
