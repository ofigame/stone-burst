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
        private sealed class SpecialView { public Transform Root; public MeshRenderer Glow; public MeshRenderer[] Icons; public SpecialKind Kind; public float T; public Vector3 MoveTo, MoveFrom; public float MoveT = -1f, MoveDur; public System.Action MoveDone;
            /// <summary>Çarpışma: yükselme/yaklaşma süresi, hedef (yerel), büyüme; ve prizma kıvılcımı için büyüme sayacı.</summary>
            public float HitT = -1f, HitDur; public Vector3 HitTo; public System.Action HitDone; public float Boost = 1f; public int Peaks = -1; }

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Prizma durduğu yerde bitişiğindeki taşlara elektrik versin ara ara, art arda değil … Elektriği büyüdüğü
        /// anda verecek. Her büyüdüğünde değil ikinci büyümelerde"): prizma nefesinin her ikinci tepe noktasında (satır, sütun) bildirilir;
        /// oyun bitişik taşlara zararsız kıvılcım çizer.
        /// </summary>
        public System.Action<int, int> PrismSpark;

        /// <summary>Nefes periyodu (sn); simge her periyotta bir kez en büyük hâline varır.</summary>
        public const float BreathPeriod = 1.1f;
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
            v.Glow = Quad(root, "SpecialGlow", s.StoneHeight * 0.2f, new Vector3(s.CellSizeX * 1.0f, 1f, s.CellSizeZ * 1.0f));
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
            float k = Mathf.Lerp(0.8f, 0.94f, pulse) * (twin ? 0.62f : 1f) * v.Boost;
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

        /// <summary>
        /// 2026-12-06 sürükleme: hücredeki özel taşı (simge ve parıltı) komşu hücreye kaydırır; varınca <paramref name="done"/>.
        /// Hücrede çizilen özel taş yoksa false (çağıran hemen işler).
        /// </summary>
        public bool MoveSpecial(int index, int toCol, int toRow, float dur, System.Action done)
        {
            if (!_specials.TryGetValue(index, out var v) || v.Root == null || v.MoveT >= 0f) return false;
            int j = toRow * _cols + toCol;
            if (j < 0 || j >= _cellRoots.Length || _cellRoots[j] == null) return false;
            v.MoveTo = v.Root.parent.InverseTransformPoint(_cellRoots[j].position);
            v.MoveFrom = v.Root.localPosition;
            v.MoveT = 0f;
            v.MoveDur = Mathf.Max(0.01f, dur);
            v.MoveDone = done;
            return true;
        }

        /// <summary>
        /// Özel taşın görünümünü başka hücreye aktarır (model taşındı): görünüm yerinden kayarak yeni hücreye iner. 2026-12-06 (kullanıcı:
        /// "prizma oluştuğu yerde altı boş olsa bile aşağı inmiyor"; "sürüklediğimde sürüklediğim yerde kalsın").
        /// </summary>
        public void ShiftSpecial(int from, int to, float dur) => ShiftSpecial(from, to, dur, null);

        /// <summary><see cref="ShiftSpecial(int,int,float)"/>; kayış bitince <paramref name="done"/>.</summary>
        public void ShiftSpecial(int from, int to, float dur, System.Action done)
        {
            if (from == to || !_specials.TryGetValue(from, out var v) || v.Root == null) return;
            if (to < 0 || to >= _cellRoots.Length || _cellRoots[to] == null) return;
            if (_specials.TryGetValue(to, out var old) && old != null && old != v && old.Root != null) Destroy(old.Root.gameObject);
            _specials.Remove(from);
            _specials[to] = v;
            v.Root.SetParent(_cellRoots[to], true);
            v.MoveDone = dur > 0f ? done : null;
            v.MoveFrom = v.Root.localPosition;
            v.MoveTo = Vector3.zero;
            v.MoveDur = Mathf.Max(0.01f, dur);
            v.MoveT = dur > 0f ? 0f : -1f;
            if (dur <= 0f) { v.Root.localPosition = Vector3.zero; done?.Invoke(); }
        }

        /// <summary>Hücrede çizilen özel taş var mı.</summary>
        public bool HasSpecialView(int index) => _specials.TryGetValue(index, out var v) && v != null && v.Root != null;

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Oyuncu onları birbirine sürüklediğinde ikisi de yükselsin ve çarpışsın"): iki özel taş büyüyerek
        /// yükselir, sonra aradaki sınırda çarpışır; varınca <paramref name="done"/> (bir kez). Çizilmiyorsa false.
        /// </summary>
        public bool CollideSpecials(int a, int b, float dur, System.Action done)
        {
            if (!_specials.TryGetValue(a, out var va) || va.Root == null || !_specials.TryGetValue(b, out var vb) || vb.Root == null) return false;
            if (va.HitT >= 0f || vb.HitT >= 0f || va.MoveT >= 0f || vb.MoveT >= 0f) return false;
            var pa = _cellRoots[a].position;
            var pb = _cellRoots[b].position;
            var mid = (pa + pb) * 0.5f;
            va.HitTo = va.Root.parent.InverseTransformPoint(Vector3.Lerp(pa, mid, 0.7f));
            vb.HitTo = vb.Root.parent.InverseTransformPoint(Vector3.Lerp(pb, mid, 0.7f));
            va.HitT = vb.HitT = 0f;
            va.HitDur = vb.HitDur = Mathf.Max(0.05f, dur);
            va.HitDone = done;
            vb.HitDone = null;
            return true;
        }

        private void SpecialTick(float dt)
        {
            if (_specials.Count == 0) return;
            if (_glowFrames == null) BuildGlowFrames();
            System.Action fire = null;
            foreach (var kv in _specials)
            {
                var v = kv.Value;
                if (v.Root == null) continue;
                if (v.MoveT >= 0f)
                {
                    v.MoveT += dt;
                    float u = Mathf.Clamp01(v.MoveT / v.MoveDur);
                    u = u * u * (3f - 2f * u);
                    var p = Vector3.LerpUnclamped(v.MoveFrom, v.MoveTo, u);
                    v.Root.localPosition = new Vector3(p.x, 0f, p.z);
                    if (v.MoveT >= v.MoveDur && v.MoveDone != null) { fire += v.MoveDone; v.MoveDone = null; }
                }
                if (v.HitT >= 0f)
                {
                    // Önce büyüyerek yükselir (%45), sonra aradaki sınıra hızlanarak çarpar.
                    v.HitT += dt;
                    float u = Mathf.Clamp01(v.HitT / v.HitDur);
                    float rise = Mathf.Clamp01(u / 0.45f);
                    rise = rise * rise * (3f - 2f * rise);
                    float go = Mathf.Clamp01((u - 0.45f) / 0.55f);
                    go = go * go;
                    v.Boost = 1f + 0.4f * rise;
                    var hp = v.HitTo * go;
                    v.Root.localPosition = new Vector3(hp.x, S.StoneHeight * 0.9f * rise, hp.z);
                    if (u >= 1f && v.HitDone != null) { fire += v.HitDone; v.HitDone = null; }
                }
                v.T += dt;
                float pulse = 0.5f + 0.5f * Mathf.Sin(v.T * Mathf.PI * 2f / BreathPeriod);
                if (v.Kind == SpecialKind.Rainbow && v.HitT < 0f && v.MoveT < 0f && PrismSpark != null)
                {
                    // Tepe noktası: sin = 1 → T ≡ çeyrek periyot.
                    int peaks = Mathf.FloorToInt((v.T - BreathPeriod * 0.25f) / BreathPeriod);
                    if (v.Peaks < 0) v.Peaks = peaks;
                    else if (peaks > v.Peaks)
                    {
                        v.Peaks = peaks;
                        if ((peaks & 1) == 0) { int key = kv.Key; var spark = PrismSpark; fire += () => spark(key / _cols, key % _cols); }
                    }
                }
                SpecialPose(v, pulse);
                // Parıltı: çapraz ışık şeridi kareden geçer (1,4 sn), arada yumuşak nabız.
                int f = Mathf.FloorToInt((v.T % 1.4f) / 1.4f * GlowFrames) % GlowFrames;
                v.Glow.sharedMaterial = Mat(9300000 + f, _glowFrames[f], 3025);
                Fade(v.Glow, 0.75f + 0.25f * pulse);
            }
            fire?.Invoke();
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
                        // 2026-12-06 (kullanıcı: "Prizmanın hücresini ışıltılı yaparken kare çizgide yapmışsın onu yapma border olmayacak"):
                        // çerçeve çizgisi yok; hücre karesi ortadan kenara yumuşakça sönen sıcak ışık, üstünden çapraz ışık şeridi geçer.
                        float m = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
                        float inside = 1f - Edge(0.55f, 1f, m);
                        float center = 1f - Mathf.Clamp01(m);
                        float sheen = Mathf.Exp(-Mathf.Pow((u + v) * 0.5f - band, 2f) / 0.025f) * inside;
                        float a = Mathf.Clamp01(inside * (0.62f + 0.33f * center) + sheen * 0.4f);
                        var c = Color.Lerp(new Color(1f, 0.62f, 0.15f), new Color(1f, 0.92f, 0.6f), Mathf.Clamp01(center * 1.3f));
                        c = Color.Lerp(c, Color.white, Mathf.Clamp01(sheen * 0.9f));
                        px[y * n + x] = new Color(c.r * a, c.g * a, c.b * a, a);
                    }
                t.SetPixels32(px);
                t.Apply(false, true);
                _glowFrames[f] = t;
            }
        }

        /// <summary>GLSL smoothstep: x, e0 → e1 aralığında 0 → 1 yumuşak geçiş.</summary>
        private static float Edge(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private void SpecialClear()
        {
            foreach (var kv in _specials) if (kv.Value.Root != null) Destroy(kv.Value.Root.gameObject);
            _specials.Clear();
        }
    }
}
