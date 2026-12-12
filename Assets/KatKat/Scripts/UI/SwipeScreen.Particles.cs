using System.Collections;
using System.Collections.Generic;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Yumuşak kenarlı ışın/iz çizgisi (blok indirmedeki LineRenderer'ın arayüz karşılığı): nokta başına genişlik ve renk;
    /// enine Gauss sönümlü doku, eklemeli malzemeyle parlar.
    /// </summary>
    public sealed class UiLine : MaskableGraphic
    {
        public readonly List<Vector2> Pts = new List<Vector2>();
        public readonly List<float> W = new List<float>();
        public readonly List<Color> C = new List<Color>();

        private static Texture2D _tex;
        private static Texture2D Tex
        {
            get
            {
                if (_tex != null) return _tex;
                const int n = 32;
                _tex = new Texture2D(1, n, TextureFormat.RGBA32, false) { name = "UiLineSoft", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
                var px = new Color32[n];
                for (int y = 0; y < n; y++)
                {
                    float v = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Exp(-v * v * 3.2f) * Mathf.Clamp01((1f - Mathf.Abs(v)) * 4f);
                    px[y] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
                _tex.SetPixels32(px);
                _tex.Apply(false, true);
                return _tex;
            }
        }

        /// <summary>Sert kenar (düz renk şerit; boru gövdesi).</summary>
        public bool Hard;

        public override Texture mainTexture => Hard ? Texture2D.whiteTexture : Tex;

        public void Clear() { Pts.Clear(); W.Clear(); C.Clear(); }
        public void Add(Vector2 p, float w, Color c) { Pts.Add(p); W.Add(w); C.Add(c); }
        public void Refresh() => SetVerticesDirty();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            int n = Pts.Count;
            if (n < 2) return;
            for (int i = 0; i < n; i++)
            {
                var t = Pts[Mathf.Min(i + 1, n - 1)] - Pts[Mathf.Max(i - 1, 0)];
                var nrm = t.sqrMagnitude > 1e-6f ? new Vector2(-t.y, t.x).normalized : Vector2.up;
                float w = W[i] * 0.5f;
                vh.AddVert(Pts[i] + nrm * w, C[i], new Vector2(0.5f, 1f));
                vh.AddVert(Pts[i] - nrm * w, C[i], new Vector2(0.5f, 0f));
            }
            for (int i = 0; i < n - 1; i++)
            {
                int a = i * 2;
                vh.AddTriangle(a, a + 1, a + 3);
                vh.AddTriangle(a, a + 3, a + 2);
            }
        }
    }

    /// <summary>
    /// Kaydırma modu parçacıkları (kullanıcı 2026-12-13: "efektler hâlâ tatmin edici değil. Blok indirmedeki efektler güzeldi";
    /// "roket efekti, yıldırım efekti, bomba efekti"): blok indirmenin <see cref="FxParticles"/> sisteminin arayüz karşılığı.
    /// FxKit dokuları (ışık topu, yıldız, halka, puf, çizgi, nokta), eklemeli malzeme, hız, yerçekimi, sürtünme, boy ve renk
    /// eğrisi, dönüş, gecikme, hız yönünde uzama. Havuzlu Image; Update'te ilerler. Tarifler BoosterFx / BoardView'dan.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private struct UP
        {
            public Image Img;
            public Vector2 Pos, Vel, Box;
            public float Age, Life, Delay, S0, S1, Rot, RotVel, Drag, Grav, Stretch;
            public Color C0, C1;
            public bool Add;
        }

        private readonly List<UP> _parts = new List<UP>();
        private readonly Stack<Image> _pPoolAdd = new Stack<Image>(), _pPoolAlpha = new Stack<Image>();
        private RectTransform _pLayer;

        private float PCell => Layout.Cell;

        private RectTransform PLayer
        {
            get
            {
                if (_pLayer != null) return _pLayer;
                if (_fx == null) return null;
                _parts.Clear(); _pPoolAdd.Clear(); _pPoolAlpha.Clear();
                _pLayer = UiFactory.Stretch(UiFactory.Rect("Particles", _fx));
                return _pLayer;
            }
        }

        private static float R(float a, float b) => UnityEngine.Random.Range(a, b);

        /// <summary>Parçacık yayar; konum ve boylar _fx yerel biriminde (px).</summary>
        private void PEmit(Sprite sprite, bool additive, Vector2 pos, Vector2 vel, float life, float size0, float size1, Color c0, Color c1,
            float gravity = 0f, float drag = 0f, float delay = 0f, float rot = 0f, float rotVel = 0f, float stretch = 0f)
        {
            if (ReducedMotion || sprite == null) return;
            var layer = PLayer;
            if (layer == null) return;
            var pool = additive ? _pPoolAdd : _pPoolAlpha;
            Image img = null;
            while (pool.Count > 0 && img == null) img = pool.Pop();
            if (img == null)
            {
                img = UiFactory.Image(additive ? "PAdd" : "P", layer, sprite, Color.white);
                img.raycastTarget = false;
                if (additive && FxKit.Additive != null) img.material = FxKit.Additive;
            }
            img.sprite = sprite;
            img.gameObject.SetActive(delay <= 0f);
            img.rectTransform.SetAsLastSibling();
            var r = sprite.rect;
            float m = Mathf.Max(r.width, r.height);
            var p = new UP
            {
                Img = img, Pos = pos, Vel = vel, Box = new Vector2(r.width / m, r.height / m), Life = Mathf.Max(0.01f, life), Delay = delay,
                S0 = size0, S1 = size1, C0 = c0, C1 = c1, Grav = gravity, Drag = drag, Rot = rot, RotVel = rotVel, Stretch = stretch, Add = additive,
            };
            PApply(ref p, 0f);
            _parts.Add(p);
        }

        private void PTick(float dt)
        {
            if (_parts.Count == 0) return;
            if (_pLayer == null) { _parts.Clear(); return; }
            for (int i = _parts.Count - 1; i >= 0; i--)
            {
                var p = _parts[i];
                if (p.Img == null) { _parts.RemoveAt(i); continue; }
                if (p.Delay > 0f)
                {
                    p.Delay -= dt;
                    if (p.Delay > 0f) { _parts[i] = p; continue; }
                    p.Img.gameObject.SetActive(true);
                }
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    p.Img.gameObject.SetActive(false);
                    (p.Add ? _pPoolAdd : _pPoolAlpha).Push(p.Img);
                    _parts.RemoveAt(i);
                    continue;
                }
                p.Vel += Vector2.up * (p.Grav * dt);
                if (p.Drag > 0f) p.Vel *= Mathf.Exp(-p.Drag * dt);
                p.Pos += p.Vel * dt;
                p.Rot += p.RotVel * dt;
                PApply(ref p, p.Age / p.Life);
                _parts[i] = p;
            }
        }

        private static void PApply(ref UP p, float t)
        {
            var rt = p.Img.rectTransform;
            float s = Mathf.Lerp(p.S0, p.S1, t);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.anchoredPosition = p.Pos;
            if (p.Stretch > 0f && p.Vel.sqrMagnitude > 1e-4f)
            {
                float sp = p.Vel.magnitude;
                rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(p.Vel.y, p.Vel.x) * Mathf.Rad2Deg);
                rt.sizeDelta = new Vector2(s * (1f + sp * p.Stretch) * p.Box.x, s * p.Box.y);
            }
            else
            {
                rt.localRotation = Quaternion.Euler(0f, 0f, p.Rot);
                rt.sizeDelta = new Vector2(s * p.Box.x, s * p.Box.y);
            }
            var c = Color.Lerp(p.C0, p.C1, t);
            c.a *= Mathf.Clamp01(t / 0.08f);
            p.Img.color = c;
        }

        private UiLine PLine(bool additive)
        {
            var layer = PLayer;
            if (layer == null) return null;
            var go = new GameObject(additive ? "LineAdd" : "Line", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(layer, false);
            Place(rt, 0f, 0f, 0f, 0f);
            var l = go.AddComponent<UiLine>();
            l.raycastTarget = false;
            if (additive && FxKit.Additive != null) l.material = FxKit.Additive;
            return l;
        }

        // ---- ortak tarifler (BoosterFx) ------------------------------------------------------------------------------------

        private void PFlash(Vector2 pos, Color col, float sizeCells, float life, float alpha)
        {
            var c0 = Color.Lerp(col, Color.white, 0.55f); c0.a = alpha;
            var c1 = col; c1.a = 0f;
            PEmit(FxKit.Glow, true, pos, Vector2.zero, life, PCell * sizeCells * 0.4f, PCell * sizeCells, c0, c1);
        }

        private void PRing(Vector2 pos, Color col, float fromCells, float toCells, float life, float alpha, float delay = 0f)
        {
            var c0 = Color.Lerp(col, Color.white, 0.4f); c0.a = alpha;
            var c1 = col; c1.a = 0f;
            PEmit(FxKit.Ring, true, pos, Vector2.zero, life, PCell * fromCells, PCell * toCells, c0, c1, delay: delay);
        }

        /// <summary>Jöle/kristal parçacıkları + iki yıldız (BoosterFx.Jelly).</summary>
        private void PJelly(Vector2 pos, Color col, int min, int max, float size, Vector2 bias, float strength)
        {
            float Cell = PCell, s = Cell * size;
            var bright = Color.Lerp(col, Color.white, 0.3f);
            int n = UnityEngine.Random.Range(min, max + 1);
            for (int i = 0; i < n; i++)
            {
                float a = R(0f, Mathf.PI * 2f);
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                if (bias.sqrMagnitude > 0f) dir = (dir * 0.55f + bias * R(0.6f, 1.1f)).normalized;
                float sp = Cell * R(2.4f, 4.4f) * strength;
                PEmit(FxKit.Dot, false, pos + dir * Cell * 0.1f, dir * sp + Vector2.up * Cell * 0.8f, R(0.38f, 0.55f),
                    s * R(0.85f, 1.25f), s * 0.15f, new Color(bright.r, bright.g, bright.b, 1f), new Color(col.r, col.g, col.b, 0f), gravity: -Cell * 7f, drag: 3.2f);
            }
            for (int i = 0; i < 2; i++)
                PEmit(FxKit.Star, true, pos + new Vector2(R(-0.3f, 0.3f), R(-0.2f, 0.3f)) * Cell, (Vector2.up * 0.6f + bias * 0.8f) * Cell, R(0.3f, 0.45f),
                    Cell * 0.42f, Cell * 0.08f, new Color(1f, 1f, 0.92f, 0.95f), new Color(bright.r, bright.g, bright.b, 0f), delay: R(0f, 0.06f), rot: R(0f, 45f), rotVel: R(-140f, 140f));
        }

        // ---- bomba (BoardView.BombRipple + BombBlast) ----------------------------------------------------------------------

        private IEnumerator BombFx(Vector2 o)
        {
            float Cell = PCell, sz = Cell * 3.4f;
            Sfx?.Invoke("bomb-charge");
            // Dalgalanma: üç halka sırayla açılır, sıcak ışık; bomba titrer.
            float life = SpK * 0.22f;
            PEmit(FxKit.Ring, true, o, Vector2.zero, life * 1.3f, sz * 0.1f, sz * 1.25f, new Color(1f, 0.9f, 0.7f, 0.75f), new Color(1f, 0.6f, 0.3f, 0f));
            PEmit(FxKit.Ring, true, o, Vector2.zero, life * 1.5f, sz * 0.05f, sz * 0.95f, new Color(1f, 1f, 1f, 0.55f), new Color(1f, 0.8f, 0.5f, 0f), delay: 0.09f);
            PEmit(FxKit.Ring, true, o, Vector2.zero, life * 1.7f, sz * 0.05f, sz * 0.7f, new Color(1f, 0.85f, 0.55f, 0.45f), new Color(1f, 0.6f, 0.3f, 0f), delay: 0.18f);
            PEmit(FxKit.Glow, true, o, Vector2.zero, life * 1.2f, sz * 0.2f, sz * 0.9f, new Color(1f, 0.75f, 0.4f, 0.45f), new Color(1f, 0.5f, 0.2f, 0f));
            for (int i = 0; i < 8; i++)
            {
                float a = R(0f, Mathf.PI * 2f);
                PEmit(FxKit.Dot, true, o + new Vector2(0f, Cell * 0.4f), new Vector2(Mathf.Cos(a), Mathf.Sin(a) + 1f) * Cell * R(0.6f, 1.4f), R(0.2f, 0.35f),
                    Cell * 0.16f, Cell * 0.04f, new Color(1f, 0.95f, 0.6f, 1f), new Color(1f, 0.5f, 0.1f, 0f), drag: 2f, stretch: 0.002f);
            }
            yield return Wait(life);
            Sfx?.Invoke("bomb-blast");
            HapticLevel(2);
            if (ReducedMotion) yield break;
            PEmit(FxKit.Glow, true, o, Vector2.zero, 0.32f, sz * 0.4f, sz * 1.25f, new Color(1f, 0.95f, 0.8f, 1f), new Color(1f, 0.45f, 0.1f, 0f));
            PEmit(FxKit.Ring, true, o, Vector2.zero, 0.42f, sz * 0.15f, sz * 1.15f, new Color(1f, 0.85f, 0.45f, 1f), new Color(1f, 0.4f, 0.1f, 0f));
            PEmit(FxKit.Ring, true, o, Vector2.zero, 0.55f, sz * 0.08f, sz * 0.9f, new Color(1f, 1f, 1f, 0.8f), new Color(1f, 0.7f, 0.3f, 0f), delay: 0.08f);
            PEmit(FxKit.Ring, true, o, Vector2.zero, 0.7f, sz * 0.3f, sz * 2.2f, new Color(1f, 0.6f, 0.2f, 0.85f), new Color(1f, 0.3f, 0.05f, 0f), delay: 0.14f);
            for (int i = 0; i < 48; i++)
            {
                float a = i / 48f * Mathf.PI * 2f + R(-0.1f, 0.1f);
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                bool spark = i % 2 == 0;
                var c = spark ? new Color(1f, R(0.6f, 0.9f), 0.25f, 1f) : new Color(0.45f, 0.35f, 0.28f, 1f);
                PEmit(spark ? FxKit.Star : FxKit.Dot, spark, o, dir * sz * R(0.8f, 1.4f), R(0.45f, 0.75f),
                    Cell * (spark ? 0.45f : 0.22f), Cell * 0.06f, c, new Color(c.r, c.g, c.b, 0f), drag: 1.8f, rot: R(0f, 90f), rotVel: R(-200f, 200f));
            }
            for (int i = 0; i < 6; i++)
            {
                var dir = new Vector2(R(-1f, 1f), R(-0.4f, 1f)).normalized;
                PEmit(FxKit.Puff, false, o, dir * sz * 0.35f, R(0.6f, 0.9f), Cell * 0.8f, Cell * 1.6f,
                    new Color(0.95f, 0.88f, 0.8f, 0.55f), new Color(0.9f, 0.85f, 0.8f, 0f), drag: 2.2f, rot: R(0f, 360f), rotVel: R(-60f, 60f));
            }
            Go(ScreenFlash(new Color(1f, 0.85f, 0.6f, 0.22f), 0.2f, 0f));
            if (!_shaking) Go(ShakeFx(Cell * 0.12f, 0.35f));
            yield return Wait(SpK * 0.2f);
        }

        // ---- yıldırım (BoosterFx ışını) ------------------------------------------------------------------------------------

        private const int BoltSeg = 12, ForkSeg = 4;

        /// <summary>Yıldırım merkezi: titreşen ışık küresi, halka, kıvılcımlar, kısa ekran çakması.</summary>
        private void LightningCharge(Vector2 o)
        {
            if (_fx == null || ReducedMotion) return;
            var col = new Color(0.55f, 0.8f, 1f);
            for (int i = 0; i < 3; i++) PFlash(o, col, 1.6f + i * 0.5f, SpK * (0.25f + i * 0.08f), 0.9f - i * 0.2f);
            PRing(o, col, 0.3f, 2.6f, SpK * 0.3f, 1f);
            PRing(o, Color.white, 0.2f, 1.8f, SpK * 0.25f, 0.7f, 0.06f);
            for (int i = 0; i < 14; i++)
            {
                float a = R(0f, Mathf.PI * 2f);
                PEmit(FxKit.Dot, true, o, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * PCell * R(2f, 4f), R(0.2f, 0.35f), PCell * 0.14f, PCell * 0.03f,
                    new Color(0.9f, 0.97f, 1f, 1f), new Color(col.r, col.g, col.b, 0f), drag: 3f, stretch: 0.004f);
            }
            Go(ScreenFlash(new Color(0.75f, 0.9f, 1f, 0.28f), 0.22f, SpK * 0.1f));
            if (!_shaking) Go(ShakeFx(PCell * 0.05f, 0.2f));
        }

        /// <summary>Kaynaktan hedefe kırık ışın: baş uzanır, 45 ms'de bir yeniden kırılır, yan çatal, hedefte parlama ve halka.</summary>
        private void ZigBolt(Vector2 from, Vector2 to, float delay, int seed) => Go(BeamFx(from, to, new Color(0.5f, 0.78f, 1f), delay, 0.12f, 0.2f));

        private IEnumerator BeamFx(Vector2 from, Vector2 to, Color col, float delay, float travel, float hold)
        {
            if (ReducedMotion) yield break;
            if (delay > 0f) yield return Wait(delay);
            var core = PLine(true); var glow = PLine(true); var fork = PLine(true);
            if (core == null) yield break;
            glow.transform.SetSiblingIndex(core.transform.GetSiblingIndex());
            var pts = new Vector2[BoltSeg + 1]; var fpts = new Vector2[ForkSeg + 1];
            float flick = 1f; bool forkOn = false, arrived = false; int forkAt = 0, jit = -1;
            float Cell = PCell, width = Cell * 0.19f;
            void Rebolt()
            {
                var d = to - from; float len = d.magnitude;
                var n = len > 1e-3f ? new Vector2(-d.y, d.x) / len : Vector2.up;
                float amp = Mathf.Min(Cell * 0.42f, len * 0.13f);
                for (int i = 0; i <= BoltSeg; i++)
                {
                    float t = i / (float)BoltSeg; bool end = i == 0 || i == BoltSeg;
                    pts[i] = from + d * (t + (end ? 0f : R(-0.02f, 0.02f))) + n * (end ? 0f : R(-1f, 1f) * amp * Mathf.Sin(t * Mathf.PI));
                }
                flick = R(0.55f, 1f);
                forkOn = len > Cell * 1.5f && UnityEngine.Random.value < 0.6f;
                if (!forkOn) return;
                forkAt = UnityEngine.Random.Range(3, BoltSeg - 3);
                float ang = R(25f, 45f) * (UnityEngine.Random.value < 0.5f ? 1f : -1f) * Mathf.Deg2Rad;
                var dir = d / Mathf.Max(1e-3f, len);
                dir = new Vector2(dir.x * Mathf.Cos(ang) - dir.y * Mathf.Sin(ang), dir.x * Mathf.Sin(ang) + dir.y * Mathf.Cos(ang));
                float fl = len * R(0.18f, 0.3f);
                var fn = new Vector2(-dir.y, dir.x);
                for (int i = 0; i <= ForkSeg; i++) fpts[i] = pts[forkAt] + dir * fl * (i / (float)ForkSeg) + fn * (i == 0 ? 0f : R(-1f, 1f) * Cell * 0.16f);
            }
            float age = 0f;
            while (true)
            {
                age += Time.deltaTime;
                float head = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / travel), 3f);
                float tail = Mathf.Clamp01((age - travel - hold) / 0.11f);
                int j = Mathf.FloorToInt(age / 0.045f);
                if (j != jit) { jit = j; Rebolt(); }
                if (!arrived && age >= travel)
                {
                    arrived = true;
                    PFlash(to, col, 1.3f, 0.22f, 1f);
                    PRing(to, col, 0.2f, 1.2f, 0.22f, 0.7f);
                    PJelly(to, col, 3, 5, 0.18f, Vector2.zero, 0.8f);
                }
                if (tail >= 1f || core == null) break;
                float fh = head * BoltSeg;
                int full = Mathf.Min(BoltSeg, Mathf.FloorToInt(fh));
                var tip = full < BoltSeg ? Vector2.Lerp(pts[full], pts[full + 1], fh - full) : pts[BoltSeg];
                float fade = (1f - tail) * flick;
                var cc = Color.Lerp(col, Color.white, 0.7f); cc.a = fade;
                var gc = Color.Lerp(col, Color.white, 0.15f);
                core.Clear(); glow.Clear();
                for (int k = 0; k <= full; k++)
                {
                    core.Add(pts[k], width * 0.45f, cc);
                    float u = k / (float)BoltSeg;
                    glow.Add(pts[k], width * 2.2f * (0.8f + 0.4f * flick), new Color(gc.r, gc.g, gc.b, Mathf.Lerp(0.75f, 0.55f, u) * fade));
                }
                if (full < BoltSeg) { core.Add(tip, width * 0.45f, cc); glow.Add(tip, width * 2.2f, new Color(gc.r, gc.g, gc.b, 0.55f * fade)); }
                core.Refresh(); glow.Refresh();
                fork.Clear();
                if (forkOn && full > forkAt)
                    for (int k = 0; k <= ForkSeg; k++)
                    {
                        float u = k / (float)ForkSeg;
                        fork.Add(fpts[k], width * 0.5f * (1f - 0.6f * u), Color.Lerp(new Color(cc.r, cc.g, cc.b, 0.85f * fade), new Color(gc.r, gc.g, gc.b, 0f), u));
                    }
                fork.Refresh();
                if (UnityEngine.Random.value < Time.deltaTime * (arrived ? 30f : 60f))
                {
                    float a = R(0f, Mathf.PI * 2f);
                    PEmit(FxKit.Dot, true, tip, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Cell * R(1.5f, 3f), 0.2f, Cell * 0.12f, Cell * 0.03f,
                        Color.Lerp(col, Color.white, 0.6f), new Color(col.r, col.g, col.b, 0f), drag: 3f, stretch: 0.004f);
                }
                yield return null;
            }
            foreach (var l in new Graphic[] { core, glow, fork }) if (l) UiFactory.Kill(l.gameObject);
        }

        // ---- roket (BoosterFx.Rocket, yoğun alevli iz) ---------------------------------------------------------------------

        /// <summary>Roket: ateşleme (şişme, halka, motor kıvılcımı), alevli yoğun iz + alev dilleri + duman + kıvılcım + hız çizgisi;
        /// geçtiği her hücrede parlama; çıkışta parlama, iz hızla kısalır.</summary>
        private IEnumerator RocketFx(RectTransform rt, Vector2 from, Vector2 to, float dur)
        {
            float Cell = PCell;
            var dirN = (to - from).sqrMagnitude > 0.01f ? (to - from).normalized : Vector2.right;
            var nrm = new Vector2(-dirN.y, dirN.x);
            var light = new Color(1f, 0.95f, 0.7f); var flame = new Color(1f, 0.55f, 0.12f);
            var baseRot = rt.localEulerAngles.z;
            if (!ReducedMotion)
            {
                PRing(from, flame, 0.25f, 1.4f, 0.26f, 1f);
                PFlash(from, light, 1.2f, SpK * 0.1f + 0.06f, 0.7f);
                for (int s = -1; s <= 1; s += 2)
                    for (int i = 0; i < 4; i++)
                        PEmit(FxKit.Dot, true, from + dirN * s * Cell * 0.45f, (dirN * s * R(0.3f, 1.2f) + new Vector2(R(-0.6f, 0.6f), R(-0.6f, 0.6f))) * Cell, SpK * 0.1f + 0.05f,
                            Cell * 0.14f, Cell * 0.04f, light, new Color(flame.r, flame.g, flame.b, 0f), drag: 2f);
            }
            yield return Tween(SpK * 0.1f, t => { if (rt) { rt.localScale = Vector3.one * (1f + 0.15f * t); rt.localEulerAngles = new Vector3(0, 0, baseRot + Mathf.Sin(t * 40f) * 4f); } });
            if (!rt) yield break;
            rt.localEulerAngles = new Vector3(0, 0, baseRot);
            if (!ReducedMotion) { PFlash(from, light, 1.6f, 0.22f, 1f); PRing(from, flame, 0.3f, 1.5f, 0.24f, 0.85f); }
            var core = ReducedMotion ? null : PLine(true);
            var glow = ReducedMotion ? null : PLine(true);
            if (glow) { glow.transform.SetSiblingIndex(core.transform.GetSiblingIndex()); rt.SetAsLastSibling(); }
            var hist = new List<Vector2>();
            float age = 0f, flameAcc = 0f, smokeAcc = 0f, total = Mathf.Max(0.05f, dur), lastCell = 0f, outAge = -1f;
            float dist = (to - from).magnitude, maxLen = Cell * 3.3f, w = Cell * 0.5f;
            var basis = rt.localScale;
            while (true)
            {
                float dt = Time.deltaTime;
                age += dt;
                float t = Mathf.Clamp01(age / total);
                bool flying = outAge < 0f;
                var pos = Vector2.Lerp(from, to, t);
                if (flying && t >= 1f)
                {
                    outAge = 0f;
                    if (!ReducedMotion) PFlash(pos, light, 1.6f, 0.2f, 0.9f);
                    if (rt) UiFactory.Kill(rt.gameObject);
                }
                if (outAge >= 0f) outAge += dt;
                if (rt)
                {
                    rt.anchoredPosition = pos;
                    float st = 1f + 0.18f * Mathf.Sin(Mathf.Min(1f, t * 3f) * Mathf.PI * 0.5f);
                    rt.localScale = new Vector3(st, 1f / Mathf.Sqrt(st), 1f);
                }
                if (ReducedMotion) { if (outAge >= 0f) break; yield return null; continue; }
                // Geçilen hücrede parlama (taş kırılış anıyla aynı).
                float cellsDone = t * dist / Cell;
                while (flying && cellsDone - lastCell >= 1f)
                {
                    lastCell += 1f;
                    var hp = from + dirN * lastCell * Cell;
                    PFlash(hp, light, 0.9f, 0.18f, 0.7f);
                    PRing(hp, flame, 0.2f, 1f, 0.22f, 0.55f);
                }
                if (flying) hist.Insert(0, pos);
                float len = 0f; int keep = 1;
                for (; keep < hist.Count; keep++) { len += (hist[keep] - hist[keep - 1]).magnitude; if (len > maxLen) break; }
                if (hist.Count > keep + 1) hist.RemoveRange(keep + 1, hist.Count - keep - 1);
                if (!flying && hist.Count > 1) { int drop = Mathf.Max(2, hist.Count / 3); hist.RemoveRange(hist.Count - Mathf.Min(drop, hist.Count - 1), Mathf.Min(drop, hist.Count - 1)); }
                int n = hist.Count;
                core.Clear(); glow.Clear();
                for (int k = 0; k < n; k++)
                {
                    float u = n > 1 ? k / (float)(n - 1) : 0f;
                    var side = nrm * Mathf.Sin(k * 0.9f + age * 50f) * Cell * 0.03f * u;
                    float cw = u < 0.14f ? Mathf.Lerp(0.45f, 1f, u / 0.14f) : Mathf.Lerp(1f, 0.08f, (u - 0.14f) / 0.86f);
                    float gw = u < 0.3f ? Mathf.Lerp(0.3f, 1f, u / 0.3f) : u < 0.7f ? Mathf.Lerp(1f, 0.75f, (u - 0.3f) / 0.4f) : Mathf.Lerp(0.75f, 0.35f, (u - 0.7f) / 0.3f);
                    var cc = u < 0.3f ? Color.Lerp(new Color(1f, 0.97f, 0.8f, 1f), new Color(1f, 0.78f, 0.25f, 0.9f), u / 0.3f) : Color.Lerp(new Color(1f, 0.78f, 0.25f, 0.9f), new Color(1f, 0.45f, 0.08f, 0f), (u - 0.3f) / 0.7f);
                    var gc = u < 0.35f ? Color.Lerp(new Color(1f, 0.72f, 0.2f, 0.55f), new Color(1f, 0.36f, 0.05f, 0.85f), u / 0.35f) : Color.Lerp(new Color(1f, 0.36f, 0.05f, 0.85f), new Color(0.3f, 0.06f, 0.03f, 0f), (u - 0.35f) / 0.65f);
                    core.Add(hist[k] + side, w * 0.62f * cw, cc);
                    glow.Add(hist[k] - side, w * 1.25f * gw, gc);
                }
                core.Refresh(); glow.Refresh();
                if (flying)
                {
                    var back = -dirN;
                    flameAcc += dt * 140f;
                    for (; flameAcc >= 1f; flameAcc -= 1f)
                    {
                        var fp = pos + back * Cell * R(0.35f, 0.8f) + nrm * Cell * R(-0.1f, 0.1f);
                        float hot = UnityEngine.Random.value;
                        var fc = hot < 0.35f ? new Color(1f, 0.93f, 0.6f, 0.9f) : hot < 0.75f ? new Color(1f, 0.62f, 0.15f, 0.85f) : new Color(1f, 0.32f, 0.05f, 0.8f);
                        PEmit(FxKit.Glow, true, fp, (back * R(1.2f, 2.6f) + nrm * R(-0.7f, 0.7f)) * Cell, R(0.12f, 0.24f),
                            Cell * R(0.22f, 0.4f), Cell * R(0.45f, 0.75f), fc, new Color(0.85f, 0.12f, 0.02f, 0f), drag: 3.5f, rot: R(0f, 360f), rotVel: R(-300f, 300f));
                    }
                    smokeAcc += dt * 45f;
                    for (; smokeAcc >= 1f; smokeAcc -= 1f)
                    {
                        var sp = pos + back * Cell * R(1.0f, 1.8f) + nrm * Cell * R(-0.22f, 0.22f);
                        float g0 = R(0.3f, 0.48f);
                        PEmit(FxKit.Puff, false, sp, (back * R(0.05f, 0.3f) + nrm * R(-0.3f, 0.3f) + Vector2.up * R(0.25f, 0.6f)) * Cell, R(0.8f, 1.3f),
                            Cell * R(0.4f, 0.6f), Cell * R(1.1f, 1.6f), new Color(g0, g0, g0, 0.55f), new Color(g0 + 0.25f, g0 + 0.25f, g0 + 0.25f, 0f),
                            drag: 1.4f, rot: R(0f, 360f), rotVel: R(-60f, 60f));
                    }
                    if (UnityEngine.Random.value < dt * 90f)
                        PEmit(FxKit.Dot, true, pos + back * Cell * 0.3f, (back * R(1f, 2.5f) + new Vector2(R(-0.9f, 0.9f), R(-0.9f, 0.9f))) * Cell, R(0.18f, 0.32f),
                            Cell * R(0.08f, 0.14f), Cell * 0.02f, light, new Color(flame.r, flame.g, flame.b, 0f), drag: 3f, stretch: 0.12f / Mathf.Max(0.01f, Cell));
                    if (UnityEngine.Random.value < dt * 25f)
                        PEmit(FxKit.Streak, true, pos - dirN * Cell * 0.8f + nrm * R(-0.45f, 0.45f) * Cell, dirN * Cell * 4f, 0.14f, Cell * 0.5f, Cell * 0.2f,
                            new Color(1f, 1f, 1f, 0.7f), new Color(flame.r, flame.g, flame.b, 0f), stretch: 0.2f / Mathf.Max(0.01f, Cell));
                }
                if (!flying && (n <= 2 || outAge > 0.4f)) break;
                yield return null;
            }
            if (rt) UiFactory.Kill(rt.gameObject);
            if (core) UiFactory.Kill(core.gameObject);
            if (glow) UiFactory.Kill(glow.gameObject);
        }

        // ---- kasa ve buz (BoardRenderer3D.CrateBurst, buz kapağı) ----------------------------------------------------------

        private static Sprite _crateSteelSprite;
        private static Sprite CrateSteelSprite => _crateSteelSprite != null ? _crateSteelSprite : _crateSteelSprite = TexSprite("DropHud/Crate/CrateSteel");

        private static readonly Sprite[] _iceUi = new Sprite[4];
        /// <summary>Blok indirmenin buz kapağı dokusu (kat sayısına göre kalınlık, kırağı, kabarcık, çatlak).</summary>
        private static Sprite IceCapSprite(int hits)
        {
            hits = Mathf.Clamp(hits, 1, 3);
            if (_iceUi[hits] == null) _iceUi[hits] = KatKat.Board3D.BoardRenderer3D.IceUiSprite(hits);
            return _iceUi[hits];
        }

        /// <summary>Kasa kırılışı (blok indirme): parlama, çelikten çelik parçaları ve/veya ahşap parçaları yukarı saçılır,
        /// dönerek düşer ve söner; toz.</summary>
        private void DropCrateBurst(Vector2 origin, bool steel, bool wood, Vector2 dir)
        {
            if (ReducedMotion || _fx == null) return;
            float Cell = PCell;
            PFlash(origin, new Color(1f, 0.93f, 0.75f), wood ? 1.6f : 1.2f, 0.35f, 0.95f);
            PRing(origin, steel ? new Color(0.85f, 0.9f, 1f) : new Color(1f, 0.85f, 0.55f), 0.3f, wood ? 1.6f : 1.2f, 0.3f, 0.7f);
            var list = new List<Sprite>();
            if (steel) for (int i = 0; i < 6; i++) list.Add(SteelPiece(i));
            if (wood) for (int i = 0; i < 6; i++) list.Add(WoodPiece(i));
            for (int rep = 0; rep < 2; rep++)
                foreach (var sp in list)
                {
                    if (sp == null) continue;
                    float size = Cell * R(0.5f, 0.78f) * (rep == 0 ? 1f : 0.72f);
                    float a = R(0f, Mathf.PI * 2f);
                    var v = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.6f) * R(1.6f, 3.4f) * Cell + dir * Cell * 0.8f + Vector2.up * R(2.6f, 4.2f) * Cell;
                    float life = R(0.85f, 1.2f);
                    PEmit(sp, false, origin + new Vector2(R(-0.3f, 0.3f), R(-0.3f, 0.3f)) * Cell, v, life, size, size * 0.8f,
                        Color.white, new Color(1f, 1f, 1f, 0f), gravity: -Cell * 13f, drag: 0.4f, rot: R(0f, 360f), rotVel: R(-600f, 600f));
                }
            var dust = steel && !wood ? new Color(0.78f, 0.8f, 0.86f, 0.55f) : new Color(0.86f, 0.72f, 0.52f, 0.6f);
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f + R(-0.3f, 0.3f);
                PEmit(FxKit.Puff, false, origin, new Vector2(Mathf.Cos(a), Mathf.Sin(a) + 0.4f) * Cell * 1.2f, R(0.5f, 0.75f), Cell * 0.5f, Cell * 1.1f,
                    dust, new Color(dust.r, dust.g, dust.b, 0f), drag: 2.4f, rot: R(0f, 360f), rotVel: R(-80f, 80f));
            }
            if (steel)
                for (int i = 0; i < 10; i++)
                {
                    float a = R(0f, Mathf.PI * 2f);
                    PEmit(FxKit.Dot, true, origin, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Cell * R(2f, 4f), R(0.2f, 0.35f), Cell * 0.12f, Cell * 0.03f,
                        new Color(1f, 0.95f, 0.7f, 1f), new Color(1f, 0.6f, 0.2f, 0f), drag: 3f, gravity: -Cell * 4f, stretch: 0.004f);
                }
            if (!_shaking) Go(ShakeFx(Cell * (wood ? 0.05f : 0.035f), 0.16f));
        }

        /// <summary>Buz kırılışı: soğuk parlama, halka, buz kırıntıları (saydam mavi-beyaz) ve parıltı yıldızları.</summary>
        private void IceBreakFx(Vector2 origin, Vector2 dir, bool final)
        {
            if (ReducedMotion || _fx == null) return;
            float Cell = PCell;
            var ice = new Color(0.72f, 0.9f, 1f);
            PFlash(origin, ice, final ? 1.5f : 1.1f, 0.25f, 0.85f);
            PRing(origin, ice, 0.3f, final ? 1.5f : 1.1f, 0.28f, 0.8f);
            int n = final ? 16 : 9;
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f + R(-0.25f, 0.25f);
                var v = (new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R(1.6f, 3.2f) + dir * 0.6f + Vector2.up * R(1f, 2f)) * Cell;
                bool shard = (i & 1) == 0;
                PEmit(shard ? FxKit.Puff : FxKit.Dot, false, origin + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Cell * 0.2f, v, R(0.45f, 0.7f),
                    Cell * (shard ? R(0.22f, 0.34f) : R(0.12f, 0.2f)), Cell * 0.05f, new Color(0.92f, 0.98f, 1f, 0.95f), new Color(ice.r, ice.g, ice.b, 0f),
                    gravity: -Cell * 9f, drag: 1.5f, rot: R(0f, 360f), rotVel: R(-400f, 400f));
            }
            for (int i = 0; i < 3; i++)
                PEmit(FxKit.Star, true, origin + new Vector2(R(-0.35f, 0.35f), R(-0.3f, 0.35f)) * Cell, Vector2.up * Cell * 0.5f, R(0.3f, 0.45f),
                    Cell * 0.45f, Cell * 0.08f, new Color(1f, 1f, 1f, 0.95f), new Color(ice.r, ice.g, ice.b, 0f), delay: R(0f, 0.06f), rot: R(0f, 45f), rotVel: R(-140f, 140f));
        }
    }
}
