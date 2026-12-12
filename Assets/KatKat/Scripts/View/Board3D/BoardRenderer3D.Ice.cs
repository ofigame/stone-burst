using System.Collections.Generic;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-05 blok indirme buz makinesi (kullanıcı: "alttan 3 satırı buz makinası çıkacak ve donduracak. Üstleri buz kaplanacak";
    /// "buz seviyeye göre kalın olur"; "Taşların üzeri buz kaplı olsun aralarıda kar gibi buz olsun daha yoğun ... taşları ayıran çizgi
    /// gibi görünecek"; "Buzun bittiği noktadaki köşesi keskin olmasın, daha oval olsun. Taşların arasına dolan buz daha alçakta olsun").
    /// <para>Her buzlu hücrede üç katman: taşın üst yüzünde saydam buz kapağı (kalınlıkla bulutlanır, çatlar), donma sırasında taşı
    /// örten kar örtüsü ve taşın yarı yüksekliğinde komşu hücrelere taşan kar yatağı (yalnız taş aralarında ve alanın kenarında
    /// görünür). Kat kırılınca sarsılır, son kat kırılınca küçülüp kaybolur.</para>
    /// <para>2026-12-05 (kullanıcı: "kar süzülerek hücrelere düşsün ve bloklar inerken kar kademe kademe buzlansın"; "hücreye henüz taş
    /// gelmediyse orası kar olsun taş gelince animasyonla kar taşın oturmasıyla havalansın ve taşın üstünü kaplasın sonra aşama aşama
    /// buzlansın"): <see cref="SnowCover"/> taşı önce karla örter, sonra buz kat kat belirir, kar erir; boş hücrede
    /// <see cref="SetSnowPile"/> zeminde kar yığını bırakır, taş oturunca <see cref="PuffSnowPile"/> yığını kaldırır.</para>
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private sealed class IceCap
        {
            public Transform Root;
            public MeshRenderer Top, Bed, Frost;
            public int Hits, Sides = -1, Shown;
            public float T, Delay, Freeze = -1f;
            public bool Leaving, Fresh;
        }

        private sealed class SnowPile
        {
            public MeshRenderer R;
            public float T, Delay;
            public int Mode; // 0 belirme/duruş, 1 taşla havalanma, 2 erime
        }

        private IceCap[] _ice = new IceCap[0];
        private readonly Dictionary<int, SnowPile> _piles = new Dictionary<int, SnowPile>();
        private bool _iceShapeDirty;
        private static readonly Texture2D[] IceTex = new Texture2D[4];
        private static readonly Dictionary<int, Texture2D> SnowTex = new Dictionary<int, Texture2D>();
        private static Texture2D _frostTex, _pileTex;
        private static MaterialPropertyBlock _fadeBlock;
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private readonly Dictionary<int, Material> _iceMats = new Dictionary<int, Material>();

        /// <summary>Kar yatağının yüksekliği (taş boyunun oranı) ve hücreden taşma payı.</summary>
        private const float SnowBedHeight = 1f, SnowBedSpread = 1.5f;
        /// <summary>Taş arası kar oluğunun hücre kenarından içe genişliği ve taş yüzündeki buz kapağının hücreye oranı.</summary>
        private const float SnowGroove = 0.075f, CapSize = 0.9f;
        /// <summary>Donma: kar örtüsünün oturması (sn), sonra her buz kademesi (sn) ve kademe sayısı.</summary>
        public const float FreezeCover = 0.3f, FreezeStep = 0.42f;
        public const int FreezeSteps = 3;
        public static float FreezeDuration => FreezeCover + FreezeStep * FreezeSteps;

        /// <summary>Hücrenin buz kalınlığı (0 yok). <paramref name="delay"/>: yeni kapağın belirme gecikmesi (sn).</summary>
        public void SetIce(int row, int col, int hits, float delay = 0f)
        {
            int i = IceIndex(row, col);
            if (i < 0) return;
            var cap = _ice[i];
            hits = Mathf.Clamp(hits, 0, 3);
            if (hits == 0)
            {
                if (cap != null && !cap.Leaving) { EndFreeze(cap); cap.Leaving = true; cap.T = 0f; cap.Delay = 0f; _iceShapeDirty = true; }
                return;
            }
            if (cap == null || cap.Root == null)
            {
                cap = _ice[i] = MakeCap(i);
                cap.Hits = cap.Shown = hits; cap.Delay = delay; cap.Fresh = true;
                cap.Top.sharedMaterial = IceMaterial(hits);
                cap.Root.localScale = new Vector3(0f, 1f, 0f);
                _iceShapeDirty = true;
                return;
            }
            if (cap.Leaving) { cap.Leaving = false; cap.T = 0f; _iceShapeDirty = true; }
            if (cap.Hits != hits)
            {
                EndFreeze(cap);
                cap.Hits = cap.Shown = hits;
                cap.Top.sharedMaterial = IceMaterial(hits);
                cap.T = 0f; // sarsıntı yeniden
                cap.Delay = 0f;
            }
        }

        /// <summary>Taşı karla örter, sonra buz <see cref="FreezeSteps"/> kademede kalınlaşır, kar erir (kalınlık hemen <paramref name="hits"/> sayılır).</summary>
        public void SnowCover(int row, int col, int hits, float delay = 0f)
        {
            int i = IceIndex(row, col);
            if (i < 0) return;
            hits = Mathf.Clamp(hits, 1, 3);
            var cap = _ice[i];
            if (cap != null && cap.Root != null && !cap.Leaving) { SetIce(row, col, hits); return; }
            if (cap != null && cap.Root != null) KillIce(cap.Root.gameObject);
            cap = _ice[i] = MakeCap(i);
            cap.Hits = hits; cap.Shown = 1; cap.Delay = delay; cap.Freeze = 0f;
            cap.Top.sharedMaterial = IceMaterial(1);
            cap.Frost.sharedMaterial = Mat(500, FrostTexture(), 3055);
            cap.Frost.enabled = true;
            Fade(cap.Top, 0f); Fade(cap.Frost, 0f); Fade(cap.Bed, 0f);
            _iceShapeDirty = true;
        }

        /// <summary>Boş hücrenin zemininde kar yığını (taş gelince <see cref="PuffSnowPile"/>); kapatınca erir.</summary>
        public void SetSnowPile(int row, int col, bool on, float delay = 0f)
        {
            int i = IceIndex(row, col);
            if (i < 0) return;
            _piles.TryGetValue(i, out var p);
            if (!on)
            {
                if (p != null && p.Mode == 0) { p.Mode = 2; p.T = 0f; p.Delay = 0f; }
                return;
            }
            if (p != null && p.R != null) return;
            var s = S;
            var r = Quad(_cellRoots[i], "SnowPile", 0.035f, new Vector3(s.CellSizeX * 0.98f, 1f, s.CellSizeZ * 0.98f));
            r.sharedMaterial = Mat(501, PileTexture(), 3035);
            r.transform.localRotation = Quaternion.Euler(0f, Hash(row, col, 31) * 360f, 0f);
            Fade(r, 0f);
            _piles[i] = new SnowPile { R = r, Delay = delay };
        }

        public bool HasSnowPile(int row, int col)
        {
            int i = row * _cols + col;
            return _piles.TryGetValue(i, out var p) && p.R != null && p.Mode == 0;
        }

        /// <summary>Taş kar yığınına oturdu: kar havalanıp taşın üstüne savrulur ve kaybolur (örtüyü <see cref="SnowCover"/> çizer).</summary>
        public void PuffSnowPile(int row, int col)
        {
            int i = row * _cols + col;
            if (!_piles.TryGetValue(i, out var p) || p.R == null) return;
            p.Mode = 1; p.T = 0f; p.Delay = 0f;
        }

        private int IceIndex(int row, int col)
        {
            if (_cellRoots == null || _rows <= 0 || row < 0 || col < 0 || row >= _rows || col >= _cols) return -1;
            int i = row * _cols + col;
            if (i >= _cellRoots.Length || _cellRoots[i] == null) return -1;
            if (_ice.Length != _cellRoots.Length) { IceClear(); _ice = new IceCap[_cellRoots.Length]; }
            return i;
        }

        public int IceAt(int row, int col)
        {
            int i = row * _cols + col;
            return i >= 0 && i < _ice.Length && _ice[i] != null && !_ice[i].Leaving ? _ice[i].Hits : 0;
        }

        private IceCap MakeCap(int i)
        {
            var s = S;
            var root = new GameObject("Ice").transform;
            root.SetParent(_cellRoots[i], false);
            var cap = new IceCap { Root = root };
            cap.Top = Quad(root, "IceTop", s.StoneHeight + 0.03f, new Vector3(s.CellSizeX * CapSize, 1f, s.CellSizeZ * CapSize));
            cap.Bed = Quad(root, "Snow", s.StoneHeight * SnowBedHeight + 0.015f, new Vector3(s.CellSizeX * SnowBedSpread, 1f, s.CellSizeZ * SnowBedSpread));
            cap.Frost = Quad(root, "Frost", s.StoneHeight + 0.045f, new Vector3(s.CellSizeX * 1.02f, 1f, s.CellSizeZ * 1.02f));
            cap.Frost.enabled = false;
            Fade(cap.Top, 1f); Fade(cap.Bed, 1f);
            return cap;
        }

        private static MeshRenderer Quad(Transform parent, string name, float y, Vector3 scale)
        {
            var go = new GameObject(name);
            go.layer = FloorLayer;
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            go.transform.localScale = scale;
            return r;
        }

        private static void Fade(Renderer r, float a)
        {
            if (r == null) return;
            if (_fadeBlock == null) _fadeBlock = new MaterialPropertyBlock();
            _fadeBlock.SetFloat(FadeId, Mathf.Clamp01(a));
            r.SetPropertyBlock(_fadeBlock);
        }

        private void EndFreeze(IceCap c)
        {
            if (c.Freeze < 0f) return;
            c.Freeze = -1f;
            c.Shown = c.Hits;
            c.Top.sharedMaterial = IceMaterial(c.Hits);
            c.Frost.enabled = false;
            Fade(c.Top, 1f); Fade(c.Bed, 1f);
        }

        private bool IceOn(int r, int c)
        {
            if (r < 0 || c < 0 || r >= _rows || c >= _cols) return false;
            var cap = _ice[r * _cols + c];
            return cap != null && cap.Root != null && !cap.Leaving;
        }

        /// <summary>Kar yatağının dışa bakan kenarları (bit: 1 üst, 2 sağ, 4 alt, 8 sol = komşu buzsuz) değişince doku seçilir.</summary>
        private void IceShapes()
        {
            _iceShapeDirty = false;
            for (int r = 0; r < _rows; r++)
                for (int c = 0; c < _cols; c++)
                {
                    var cap = _ice[r * _cols + c];
                    if (cap == null || cap.Root == null) continue;
                    int sides = (IceOn(r - 1, c) ? 0 : 1) | (IceOn(r, c + 1) ? 0 : 2) | (IceOn(r + 1, c) ? 0 : 4) | (IceOn(r, c - 1) ? 0 : 8);
                    if (sides == cap.Sides) continue;
                    cap.Sides = sides;
                    cap.Bed.sharedMaterial = SnowMaterial(sides, c, r);
                }
        }

        private void IceTick(float dt)
        {
            if (_piles.Count > 0) PileTick(dt);
            if (_ice.Length == 0) return;
            if (_iceShapeDirty) IceShapes();
            for (int i = 0; i < _ice.Length; i++)
            {
                var c = _ice[i];
                if (c == null || c.Root == null) continue;
                if (c.Delay > 0f) { c.Delay -= dt; continue; }
                if (c.Freeze >= 0f && !c.Leaving) { FreezeTick(c, dt); continue; }
                c.T += dt;
                float k;
                if (c.Leaving)
                {
                    // Son kat: kısa şişme, sonra küçülüp kaybolur.
                    float u = Mathf.Clamp01(c.T / 0.28f);
                    k = u < 0.3f ? 1f + 0.12f * (u / 0.3f) : 1.12f * (1f - (u - 0.3f) / 0.7f);
                    if (u >= 1f) { KillIce(c.Root.gameObject); _ice[i] = null; _iceShapeDirty = true; continue; }
                }
                else
                {
                    float u = Mathf.Clamp01(c.T / 0.32f);
                    if (c.Fresh)
                    {
                        // Belirme: sıfırdan biraz taşarak oturur.
                        float b = u - 1f;
                        k = 1f + 2.4f * b * b * b + 1.4f * b * b;
                        if (u >= 1f) c.Fresh = false;
                    }
                    else k = u >= 1f ? 1f : 1f - Mathf.Sin(u * Mathf.PI * 2.5f) * 0.12f * (1f - u); // kat kırılması: sarsıntı
                    k = Mathf.Max(0f, k);
                }
                c.Root.localScale = new Vector3(k, 1f, k);
            }
        }

        /// <summary>
        /// Donma kademeleri: kar örtüsü taşın üstüne savrulup oturur (taşma ile), sonra her kademede buz biraz daha belirir ve kalınlaşır,
        /// kar o oranda erir; kademe başında küçük bir titreme (çıtırtı). Bitince kapak sıradan buz olur.
        /// </summary>
        private void FreezeTick(IceCap c, float dt)
        {
            c.Freeze += dt;
            float t = c.Freeze;
            if (t < FreezeCover)
            {
                float u = t / FreezeCover, b = u - 1f;
                float k = Mathf.Max(0f, 1f + 2.2f * b * b * b + 1.2f * b * b);
                c.Frost.transform.localScale = new Vector3(S.CellSizeX * 1.02f * (0.55f + 0.45f * k), 1f, S.CellSizeZ * 1.02f * (0.55f + 0.45f * k));
                Fade(c.Frost, Mathf.Clamp01(u * 2.2f));
                Fade(c.Bed, u);
                c.Root.localScale = Vector3.one;
                return;
            }
            Fade(c.Bed, 1f);
            c.Frost.transform.localScale = new Vector3(S.CellSizeX * 1.02f, 1f, S.CellSizeZ * 1.02f);
            float st = (t - FreezeCover) / FreezeStep;
            if (st >= FreezeSteps) { EndFreeze(c); c.Root.localScale = Vector3.one; return; }
            int step = Mathf.FloorToInt(st);
            float within = st - step;
            // Kademe: adımın ilk %45'inde geçiş, sonra bekleme (kademe kademe).
            float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(within / 0.45f));
            float level = (step + e) / FreezeSteps;
            int shown = Mathf.Clamp(Mathf.CeilToInt((step + 1) * c.Hits / (float)FreezeSteps), 1, c.Hits);
            if (shown != c.Shown) { c.Shown = shown; c.Top.sharedMaterial = IceMaterial(shown); }
            Fade(c.Top, Mathf.Clamp01(0.25f + 0.75f * level));
            Fade(c.Frost, Mathf.Clamp01(1f - level * 1.05f));
            float shake = within < 0.3f ? Mathf.Sin(within / 0.3f * Mathf.PI) * 0.04f : 0f;
            c.Root.localScale = new Vector3(1f + shake, 1f, 1f + shake);
        }

        private void PileTick(float dt)
        {
            List<int> dead = null;
            foreach (var kv in _piles)
            {
                var p = kv.Value;
                if (p.R == null) { (dead ??= new List<int>()).Add(kv.Key); continue; }
                if (p.Delay > 0f) { p.Delay -= dt; continue; }
                p.T += dt;
                var tr = p.R.transform;
                var s = S;
                if (p.Mode == 0)
                {
                    float u = Mathf.Clamp01(p.T / 0.35f), b = u - 1f;
                    float k = Mathf.Max(0f, 1f + 2.2f * b * b * b + 1.2f * b * b);
                    tr.localScale = new Vector3(s.CellSizeX * 0.98f * k, 1f, s.CellSizeZ * 0.98f * k);
                    Fade(p.R, Mathf.Clamp01(u * 2f));
                }
                else if (p.Mode == 1)
                {
                    // Taş oturdu: kar havalanır, taşın üstüne savrulur, dağılır.
                    float u = Mathf.Clamp01(p.T / 0.3f);
                    tr.localPosition = new Vector3(0f, Mathf.Lerp(0.035f, s.StoneHeight + 0.08f, Mathf.Sqrt(u)), 0f);
                    float k = 1f + 0.25f * u;
                    tr.localScale = new Vector3(s.CellSizeX * 0.98f * k, 1f, s.CellSizeZ * 0.98f * k);
                    Fade(p.R, 1f - u * u);
                    if (u >= 1f) { KillIce(p.R.gameObject); (dead ??= new List<int>()).Add(kv.Key); }
                }
                else
                {
                    float u = Mathf.Clamp01(p.T / 0.45f);
                    Fade(p.R, 1f - u);
                    tr.localScale = new Vector3(s.CellSizeX * 0.98f * (1f - 0.2f * u), 1f, s.CellSizeZ * 0.98f * (1f - 0.2f * u));
                    if (u >= 1f) { KillIce(p.R.gameObject); (dead ??= new List<int>()).Add(kv.Key); }
                }
            }
            if (dead != null) foreach (int k in dead) _piles.Remove(k);
        }

        /// <summary>Buz kapağı animasyonlarını anında bitirir (yakalama ve test).</summary>
        private void IceFinish()
        {
            for (int i = 0; i < _ice.Length; i++)
            {
                var c = _ice[i];
                if (c == null || c.Root == null) continue;
                if (c.Leaving) { KillIce(c.Root.gameObject); _ice[i] = null; continue; }
                EndFreeze(c);
                c.Delay = 0f; c.Fresh = false; c.T = 1f;
                c.Root.localScale = Vector3.one;
            }
            var dead = new List<int>();
            foreach (var kv in _piles)
            {
                var p = kv.Value;
                if (p.R == null || p.Mode != 0) { if (p.R != null) KillIce(p.R.gameObject); dead.Add(kv.Key); continue; }
                p.Delay = 0f; p.T = 1f;
                p.R.transform.localScale = new Vector3(S.CellSizeX * 0.98f, 1f, S.CellSizeZ * 0.98f);
                Fade(p.R, 1f);
            }
            foreach (int k in dead) _piles.Remove(k);
            if (_ice.Length > 0) IceShapes();
        }

        private void IceClear()
        {
            foreach (var c in _ice) if (c != null && c.Root != null) KillIce(c.Root.gameObject);
            _ice = new IceCap[0];
            foreach (var p in _piles.Values) if (p.R != null) KillIce(p.R.gameObject);
            _piles.Clear();
        }

        private static void KillIce(GameObject go)
        {
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
        }

        private Material IceMaterial(int hits) => Mat(hits, IceTexture(hits), 3050);

        private Material SnowMaterial(int sides, int col, int row) => Mat(1000 + (row * 64 + col) * 16 + sides, SnowTexture(sides, col, row), 3040);

        private Material Mat(int key, Texture2D tex, int queue)
        {
            if (_iceMats.TryGetValue(key, out var m) && m != null) return m;
            var sh = Resources.Load<Shader>("Shaders/KatKatBoard3D");
            m = new Material(sh) { name = "Ice" + key, hideFlags = HideFlags.DontSave };
            m.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            m.renderQueue = queue;
            m.mainTexture = tex;
            _iceMats[key] = m;
            return m;
        }

        /// <summary>
        /// Taş yüzündeki buz kapağı (önceden çarpılmış alfa). 2026-12-05 (kullanıcı: "Daha gerçekçi ve doğal yapalım"): ortası saydam
        /// (taşın rengi solmaz), kalınlık kenarda kırılan ışık bandı ve parlak kenar çizgisiyle görünür; içinde donmuş hava kabarcıkları,
        /// çapraz parlama şeritleri, kenarda ince topaklı kırağı. Kat arttıkça buz bulutlanır, kenar bandı kalınlaşır, çatlaklar çıkar.
        /// </summary>
        /// <summary>Kaydırma modu (2026-12-13, kullanıcı: "buz kütlesi blok indirmedeki gibi olsa daha iyi"): aynı buz kapağı
        /// dokusu, arayüz için ön çarpımsız kopya (Image normal karışımla çizer). Blok indirmenin kendi dokusu değişmez.</summary>
        public static Sprite IceUiSprite(int hits)
        {
            var src = IceTexture(hits);
            var px = src.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i];
                if (p.a == 0) continue;
                float k = 255f / p.a;
                px[i] = new Color32((byte)Mathf.Min(255f, p.r * k), (byte)Mathf.Min(255f, p.g * k), (byte)Mathf.Min(255f, p.b * k), p.a);
            }
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false) { name = "IceUi" + hits, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels32(px);
            t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Texture2D IceTexture(int hits)
        {
            if (IceTex[hits] != null) return IceTex[hits];
            const int n = 160;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Ice" + hits, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float clear = hits == 1 ? 0.3f : hits == 2 ? 0.38f : 0.46f;
            float cloud = hits == 1 ? 0.14f : hits == 2 ? 0.26f : 0.4f;
            var tint = new Color(0.7f, 0.89f, 1f);
            var band = new Color(0.55f, 0.82f, 0.98f);
            float radius = n * 0.2f, bandW = n * (0.06f + 0.025f * hits), rim = n * 0.035f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float ex = Mathf.Min(fx, n - fx), ey = Mathf.Min(fy, n - fy);
                float inner = ex < radius && ey < radius
                    ? radius - Mathf.Sqrt((radius - ex) * (radius - ex) + (radius - ey) * (radius - ey))
                    : Mathf.Min(ex, ey);
                if (inner <= 0f) { px[y * n + x] = default; continue; }
                float edgeA = Mathf.Clamp01(inner / 1.5f);
                float u = fx / n, v = fy / n;
                var c = tint;
                float a = clear;
                // Bulutlanma (donmuş sis): iki ölçekli gürültü, kalınlıkla artar.
                float fog = Noise(u * 5f, v * 5f, 40 + hits) * 0.65f + Noise(u * 13f, v * 13f, 50 + hits) * 0.35f;
                float fogA = cloud * Mathf.Clamp01((fog - 0.3f) / 0.6f);
                c = Color.Lerp(c, new Color(0.94f, 0.98f, 1f), fogA * 1.6f);
                a += fogA;
                // Kalınlık bandı: kenarda ışık kırılır (mavimsi), içe doğru söner.
                if (inner < bandW)
                {
                    float r = 1f - inner / bandW;
                    c = Color.Lerp(c, band, 0.55f * r);
                    a = Mathf.Lerp(a, 0.62f + 0.1f * hits, r);
                }
                // Parlak kenar çizgisi ve ince topaklı kırağı.
                float clump = Noise(fx / 5f, fy / 5f, 60 + hits);
                float fr = rim * (0.5f + 0.9f * clump);
                if (inner < fr)
                {
                    float r = 1f - inner / fr;
                    float grain = Hash(x, y, hits);
                    float f = Mathf.Clamp01(r * 1.3f + (grain - 0.5f) * 0.35f);
                    c = Color.Lerp(c, new Color(0.97f, 0.99f, 1f), 0.9f * f);
                    a = Mathf.Lerp(a, 0.95f, f);
                }
                // Donmuş hava kabarcıkları (beyaz halka, ortası saydam).
                int gx = Mathf.FloorToInt(u * 7f), gy = Mathf.FloorToInt(v * 7f);
                if (Hash(gx, gy, 70 + hits) > 0.55f)
                {
                    float bx = (gx + 0.2f + 0.6f * Hash(gx, gy, 71)) / 7f, by = (gy + 0.2f + 0.6f * Hash(gx, gy, 72)) / 7f;
                    float br = 0.008f + 0.016f * Hash(gx, gy, 73);
                    float d = Mathf.Sqrt((u - bx) * (u - bx) + (v - by) * (v - by));
                    if (d < br)
                    {
                        float ring = Mathf.Clamp01(1f - Mathf.Abs(d - br * 0.8f) / (br * 0.35f));
                        c = Color.Lerp(c, Color.white, 0.8f * ring);
                        a = Mathf.Max(a, 0.6f * ring);
                        if (d < br * 0.35f && d < br * 0.5f) { c = Color.Lerp(c, Color.white, 0.6f); a = Mathf.Max(a, 0.5f); }
                    }
                }
                // Çapraz parlama şeritleri (sol üstten) ve köşe parlaması.
                float diag = u + (1f - v);
                float s1 = Mathf.Clamp01(1f - Mathf.Abs(diag - 0.62f) / 0.07f), s2 = Mathf.Clamp01(1f - Mathf.Abs(diag - 0.8f) / 0.025f);
                float streak = Mathf.Max(s1 * 0.55f, s2 * 0.7f) * Mathf.Clamp01(1.3f - diag);
                if (streak > 0f) { c = Color.Lerp(c, Color.white, streak); a = Mathf.Lerp(a, 0.75f, streak * 0.8f); }
                float hx = u - 0.22f, hy = (1f - v) - 0.2f;
                float hl = Mathf.Clamp01(1f - Mathf.Sqrt(hx * hx * 3f + hy * hy * 6f) / 0.14f);
                if (hl > 0f) { c = Color.Lerp(c, Color.white, 0.85f * hl); a = Mathf.Lerp(a, 0.9f, hl); }
                if (Hash(x * 3 + 7, y * 5 + 1, hits) > 0.985f) { c = Color.white; a = Mathf.Max(a, 0.75f); }
                if (hits >= 2 && Crack(u, v, hits)) { c = Color.Lerp(c, Color.white, 0.8f); a = Mathf.Max(a, 0.7f); }
                a *= edgeA;
                px[y * n + x] = new Color32((byte)(c.r * a * 255f), (byte)(c.g * a * 255f), (byte)(c.b * a * 255f), (byte)(a * 255f));
            }
            t.SetPixels32(px);
            t.Apply(true, false);
            IceTex[hits] = t;
            return t;
        }

        /// <summary>Donma başındaki kar örtüsü: taşı örten yoğun, topaklı kar (mavi gölgeli çukurlar, parıltı), kenarı düzensiz.</summary>
        private static Texture2D FrostTexture()
        {
            if (_frostTex != null) return _frostTex;
            return _frostTex = SnowPatch("Frost", 160, 0.06f, 0.95f, 7);
        }

        /// <summary>Boş hücre zeminindeki kar yığını: ortası kabarık (aydınlık), kenarı gölgeli ve düzensiz.</summary>
        private static Texture2D PileTexture()
        {
            if (_pileTex != null) return _pileTex;
            return _pileTex = SnowMound("Pile", 160, 13);
        }

        /// <summary>Yuvarlak kar tepeciği: kenarı hafif dalgalı daire, ortası kabarık ve aydınlık, sağ altı gölgeli, topaklı.</summary>
        private static Texture2D SnowMound(string name, int n, int seed)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = name, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n - 0.5f, v = (y + 0.5f) / n - 0.5f;
                float r = Mathf.Sqrt(u * u + v * v), ang = Mathf.Atan2(v, u);
                float edge = 0.38f + 0.012f * Mathf.Sin(ang * 3f + seed) + 0.008f * Mathf.Sin(ang * 7f + 2f * seed) + 0.03f * (Noise(u * 6f + 3f, v * 6f + 3f, seed) - 0.5f);
                float m = (edge - r) / 0.025f;
                if (m <= 0f) { px[y * n + x] = default; continue; }
                float a = 0.96f * Mathf.Clamp01(m);
                float h = Mathf.Clamp01(1f - r / edge);
                // Kabarıklık ışığı: sol üstten; tepecik eğimi gölge verir.
                float lit = Mathf.Clamp01(0.55f + 0.6f * h - (u - v) * 1.1f * (1f - h));
                float lump = Noise(u * 12f + 5f, v * 12f + 5f, seed + 2) - Noise(u * 12f + 5.06f, v * 12f + 4.94f, seed + 2);
                lit = Mathf.Clamp01(lit + lump * 2f);
                var c = Color.Lerp(new Color(0.62f, 0.76f, 0.94f), new Color(1f, 1f, 1f), lit);
                if (Hash(x, y, seed + 3) > 0.975f) c = Color.white;
                px[y * n + x] = new Color32((byte)(c.r * a * 255f), (byte)(c.g * a * 255f), (byte)(c.b * a * 255f), (byte)(a * 255f));
            }
            t.SetPixels32(px);
            t.Apply(true, false);
            return t;
        }

        private static Texture2D SnowPatch(string name, int n, float edge, float alpha, int seed)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = name, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                float ex = Mathf.Min(u, 1f - u), ey = Mathf.Min(v, 1f - v);
                const float cr = 0.26f;
                float inner = ex < cr && ey < cr ? cr - Mathf.Sqrt((cr - ex) * (cr - ex) + (cr - ey) * (cr - ey)) : Mathf.Min(ex, ey);
                float wob = edge * (0.35f + 0.9f * Noise(u * 9f, v * 9f, seed)) + 0.02f * Noise(u * 30f, v * 30f, seed + 1);
                float m = (inner - wob) / 0.03f;
                if (m <= 0f) { px[y * n + x] = default; continue; }
                float a = alpha * Mathf.Clamp01(m);
                // Kabarıklık: merkeze doğru aydınlanır; topaklar sağ altta mavi gölge.
                float dome = Mathf.Clamp01((inner - wob) / 0.3f);
                float lump = Noise(u * 11f, v * 11f, seed + 2), lump2 = Noise(u * 11f + 0.08f, v * 11f - 0.08f, seed + 2);
                float shade = Mathf.Clamp01(0.55f + 0.45f * dome + (lump - lump2) * 2.2f);
                var c = Color.Lerp(new Color(0.66f, 0.79f, 0.95f), new Color(0.99f, 1f, 1f), shade);
                if (Hash(x, y, seed + 3) > 0.975f) c = Color.white;
                px[y * n + x] = new Color32((byte)(c.r * a * 255f), (byte)(c.g * a * 255f), (byte)(c.b * a * 255f), (byte)(a * 255f));
            }
            t.SetPixels32(px);
            t.Apply(true, false);
            return t;
        }

        /// <summary>
        /// Kar yatağı: taş aralarındaki olukta yoğun, topaklı kar (taşa yakın kenarı gölgeli). Buzlu alanın dışa bakan kenarında kar
        /// doğal biçimde taşar (kullanıcı: "Kar bitişindeki alana kısmen doğal olarak taşsın. Görünüm ve dağılımı doğal olsun"):
        /// kenar boyunca düzensiz genişlikte yığıntı, yer yer dil gibi uzanan topaklar, ötede seyrek kar taneleri; iki kenarı da dışa
        /// bakan köşe oval. Desen tahta koordinatıyla örneklenir: komşu hücrelerin taşması kesintisiz sürer, tekrar eden görüntü olmaz.
        /// </summary>
        private static Texture2D SnowTexture(int sides, int col, int row)
        {
            int key = (row * 64 + col) * 16 + sides;
            if (SnowTex.TryGetValue(key, out var cached) && cached != null) return cached;
            const int n = 192;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Snow" + key, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            
            // Doku v=1 dünya +z (ekranın üstü, satır -1).
            bool up = (sides & 1) != 0, right = (sides & 2) != 0, down = (sides & 4) != 0, left = (sides & 8) != 0;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float u = (fx / n - 0.5f) * SnowBedSpread + 0.5f, v = (fy / n - 0.5f) * SnowBedSpread + 0.5f;
                float gx = col + u, gy = v - row; // tahta koordinatı (üst satırın altı = bu satırın üstü)
                bool outX = u < 0f || u > 1f, outY = v < 0f || v > 1f;
                bool hC = u < 0.5f ? left : right, vC = v < 0.5f ? down : up;
                // Komşu buzlu hücreye doğru taşan kısım o hücrenin; çapraz taşma yalnız dışa bakan (oval) köşede.
                if ((outX && !hC) || (outY && !vC)) { px[y * n + x] = default; continue; }
                float el = left ? u : 1e5f, er = right ? 1f - u : 1e5f, eb = down ? v : 1e5f, et = up ? 1f - v : 1e5f;
                float ex = Mathf.Min(el, er), ey = Mathf.Min(eb, et);
                // Dışa bakan sınıra işaretli uzaklık (içeride +); oval köşe dışarıda da daire olarak sürer.
                const float or = 0.24f;
                float outer = hC && vC && ex < or && ey < or ? or - Mathf.Sqrt((or - ex) * (or - ex) + (or - ey) * (or - ey)) : Mathf.Min(ex, ey);
                // Taşma: kenar boyunca değişen genişlik (yığıntı + dil gibi uzanan topaklar).
                // Uzun dalga: kenarın bir kısmında kalın yığıntı, bir kısmında yok denecek kadar ince; kısa dalga: dil gibi uzanan topaklar.
                float n1 = Noise(gx * 1.4f + 3.1f, gy * 1.4f + 5.7f, 21), n2 = Noise(gx * 4.5f, gy * 4.5f, 22);
                float drift = Mathf.Clamp01((n1 - 0.32f) / 0.55f);
                float spill = Mathf.Min(0.21f, 0.008f + 0.15f * drift * drift + 0.06f * Mathf.Max(0f, n2 - 0.5f) * 2f * (0.3f + drift));
                float a, depth;
                Color c;
                float grain = Hash(x + col * 977, y + row * 613, 11);
                float shade = Noise(gx * 32f, gy * 32f, 12);
                var snow = Color.Lerp(new Color(0.8f, 0.9f, 1f), new Color(0.98f, 0.99f, 1f), Mathf.Clamp01(shade * 1.2f + (grain - 0.5f) * 0.25f));
                if (outer < 0f)
                {
                    // Alanın dışı: taşan kar; uca doğru incelir, ötede seyrek kar taneleri.
                    float o = -outer;
                    if (o < spill)
                    {
                        float tip = Mathf.Clamp01((spill - o) / 0.03f);
                        a = 0.95f * tip;
                        c = Color.Lerp(snow, new Color(0.72f, 0.84f, 1f), (1f - tip) * 0.5f);
                    }
                    else
                    {
                        float fleck = Noise(gx * 26f, gy * 26f, 23);
                        float reach = Mathf.Clamp01(1f - (o - spill) / 0.06f) * Mathf.Clamp01((0.24f - o) / 0.02f);
                        if (fleck < 0.74f || reach <= 0f) { px[y * n + x] = default; continue; }
                        a = Mathf.Clamp01((fleck - 0.74f) / 0.06f) * reach * 0.9f;
                        c = snow;
                    }
                    if (grain > 0.97f) c = Color.white;
                    px[y * n + x] = new Color32((byte)(c.r * a * 255f), (byte)(c.g * a * 255f), (byte)(c.b * a * 255f), (byte)(a * 255f));
                    continue;
                }
                // 2026-12-05 (kullanıcı: "Taşların arasına dolan buz daha alçakta olsun"): içeride kar yalnız taş aralarındaki olukta
                // (hücre kenarından içe SnowGroove, taş köşesi kadar yuvarlak); taşa yakın kenarı gölgeli (taş duvarının gölgesi).
                float cx = Mathf.Min(u, 1f - u), cy = Mathf.Min(v, 1f - v);
                const float cr = 0.2f;
                float d = cx < cr && cy < cr && cx > 0f && cy > 0f ? cr - Mathf.Sqrt((cr - cx) * (cr - cx) + (cr - cy) * (cr - cy)) : Mathf.Min(cx, cy);
                // Dışa bakan kenarda oluk biraz daha geniş (taşma ile birleşir).
                float groove = SnowGroove * (0.8f + 0.45f * Noise(gx * 27f, gy * 27f, 6)) + (outer < 0.1f ? 0.03f * (1f - outer / 0.1f) : 0f);
                if (d >= groove) { px[y * n + x] = default; continue; }
                depth = Mathf.Clamp01(d / groove);
                a = 0.97f * Mathf.Clamp01((groove - d) / (groove * 0.18f));
                c = Color.Lerp(snow, new Color(0.5f, 0.64f, 0.86f), depth * depth * 0.75f);
                if (grain > 0.975f && depth < 0.6f) c = Color.white;
                px[y * n + x] = new Color32((byte)(c.r * a * 255f), (byte)(c.g * a * 255f), (byte)(c.b * a * 255f), (byte)(a * 255f));
            }
            t.SetPixels32(px);
            t.Apply(true, false);
            SnowTex[key] = t;
            return t;
        }

        /// <summary>Yumuşak değer gürültüsü (0–1).</summary>
        private static float Noise(float x, float y, int k)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix, iy, k), b = Hash(ix + 1, iy, k), c = Hash(ix, iy + 1, k), d = Hash(ix + 1, iy + 1, k);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Hash(int x, int y, int k)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + k * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        private static bool Crack(float u, float v, int hits)
        {
            // Merkeze yakın bir noktadan çıkan kırık çizgiler (2 kat: 3 kol, 3 kat: 5 kol).
            float cx = 0.58f, cy = 0.42f;
            float dx = u - cx, dy = v - cy, r = Mathf.Sqrt(dx * dx + dy * dy);
            if (r < 0.04f || r > 0.4f) return false;
            float ang = Mathf.Atan2(dy, dx);
            int arms = hits == 2 ? 3 : 5;
            for (int k = 0; k < arms; k++)
            {
                float a0 = k * Mathf.PI * 2f / arms + 0.4f + 0.18f * Mathf.Sin(r * 22f + k);
                float da = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, a0 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                if (Mathf.Abs(da) * r < 0.011f) return true;
            }
            return false;
        }
    }
}
