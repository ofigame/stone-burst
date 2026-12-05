using System;
using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// 2026-12-05 blok indirme buzu (kullanıcı: "Buzlanma bloklar inerken en alt sağ ve sol dipteki hücrede olan kar püskürtme
    /// roketinden çıksın kar püskürtsün o kar süzülerek hücrelere düşsün"): geçici çizimler (kullanıcı modelleri sonra verecek).
    /// <para><see cref="SnowMachine"/>: köşe hücresinde beliren, namlusu tahtanın ortasına dönük kar topu; her atışta geri teper ve
    /// ağzından kar tozu çıkar. <see cref="SnowFlake"/>: namludan yay çizerek yükselen, tepede yavaşlayıp sallanarak hedef hücreye
    /// süzülen kar tanesi. <see cref="Puff"/>: taş kara oturunca havalanan kar tozu.</para>
    /// <para>Modeller gelince: Resources/Ice/SnowMachine ve Resources/Ice/SnowFlake önyapıları varsa çizim yerine onlar kullanılır.</para>
    /// </summary>
    public static class SnowFx
    {
        public const int Order = 62;
        private static Sprite _flake, _machine, _soft;

        public static Sprite Flake => _flake != null ? _flake : (_flake = MakeFlake());
        public static Sprite MachineSprite => _machine != null ? _machine : (_machine = MakeMachine());
        public static Sprite Soft => _soft != null ? _soft : (_soft = MakeSoft());

        /// <summary>Taş kar yığınına oturdu: yukarı savrulan, sönen kar tozu.</summary>
        public static void Puff(Vector3 at, float cell, int count = 10)
        {
            var go = new GameObject("SnowPuff");
            go.transform.position = at;
            go.AddComponent<SnowPuff>().Init(cell, count);
        }

        internal static SpriteRenderer Sprite(Transform parent, Sprite sp, Color c, int order, float size)
        {
            var go = new GameObject("s");
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.color = c;
            sr.sortingOrder = order;
            float w = sp != null ? sp.bounds.size.x : 1f;
            go.transform.localScale = Vector3.one * (size / Mathf.Max(1e-4f, w));
            return sr;
        }

        internal static GameObject Model(string name, Transform parent, float size)
        {
            var pf = Resources.Load<GameObject>("Ice/" + name);
            if (pf == null) return null;
            var go = UnityEngine.Object.Instantiate(pf, parent, false);
            go.transform.localScale = Vector3.one * size;
            return go;
        }

        private static Sprite MakeFlake()
        {
            const int n = 64;
            return Make("snow_flake", n, (u, v) =>
            {
                float x = u * 2f - 1f, y = v * 2f - 1f, r = Mathf.Sqrt(x * x + y * y);
                if (r > 1f) return new Color(1f, 1f, 1f, 0f);
                float ang = Mathf.Atan2(y, x);
                // Altı kollu kar kristali: kollar + kollarda küçük dallar + yumuşak hale.
                float arm = Mathf.Abs(Mathf.Sin(ang * 3f));
                float a = Mathf.Clamp01(1f - arm * r * 14f) * Mathf.Clamp01((0.95f - r) / 0.1f);
                float br = Mathf.Abs(Mathf.Sin((ang + 0.5236f) * 3f));
                if (r > 0.45f && r < 0.7f) a = Mathf.Max(a, Mathf.Clamp01(1f - br * 8f) * Mathf.Clamp01(1f - Mathf.Abs(r - 0.58f) / 0.1f) * 0.9f);
                a = Mathf.Max(a, Mathf.Clamp01(1f - r / 0.22f));
                a = Mathf.Max(a, 0.25f * Mathf.Clamp01(1f - r));
                return new Color(1f, 1f, 1f, a);
            });
        }

        private static Sprite MakeSoft()
        {
            return Make("snow_soft", 48, (u, v) =>
            {
                float x = u * 2f - 1f, y = v * 2f - 1f, r = Mathf.Sqrt(x * x + y * y);
                float a = Mathf.Clamp01(1f - r);
                return new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
            });
        }

        /// <summary>Geçici kar topu: buz mavisi gövde (kar tanesi amblemi), yukarı bakan namlu, ağızda halka, altta koyu ayak.</summary>
        private static Sprite MakeMachine()
        {
            const int n = 128;
            return Make("snow_machine", n, (u, v) =>
            {
                float x = u * 2f - 1f, y = v * 2f - 1f;
                var col = new Color(0f, 0f, 0f, 0f);
                // Ayak (koyu, geniş, yuvarlak köşe).
                float fx = Mathf.Abs(x) - 0.62f, fy = Mathf.Abs(y + 0.72f) - 0.16f;
                float foot = Mathf.Max(fx, fy);
                if (foot < 0f) col = Over(col, new Color(0.22f, 0.3f, 0.48f), Mathf.Clamp01(-foot / 0.03f));
                // Namlu (yukarı): gövdenin arkasından çıkar.
                float nx = Mathf.Abs(x) - 0.2f, ny = Mathf.Abs(y - 0.28f) - 0.52f;
                float noz = Mathf.Max(nx, ny);
                if (noz < 0f)
                {
                    float s = 0.5f + 0.5f * Mathf.Cos(x / 0.2f * 1.4f);
                    var c = Color.Lerp(new Color(0.45f, 0.62f, 0.85f), new Color(0.9f, 0.96f, 1f), s);
                    if (noz > -0.035f) c = new Color(0.2f, 0.3f, 0.5f);
                    col = Over(col, c, 1f);
                }
                // Namlu ağzı halkası.
                float rx = Mathf.Abs(x) - 0.27f, ry = Mathf.Abs(y - 0.78f) - 0.09f;
                float ring = Mathf.Max(rx, ry);
                if (ring < 0f) col = Over(col, ring > -0.035f ? new Color(0.2f, 0.3f, 0.5f) : new Color(0.75f, 0.88f, 1f), 1f);
                // Gövde (yuvarlak tambur).
                float bx = x, by = y + 0.3f, r = Mathf.Sqrt(bx * bx + by * by);
                if (r < 0.5f)
                {
                    float lit = Mathf.Clamp01(0.6f - (bx * 0.6f - by * 0.8f) * 0.9f);
                    var c = Color.Lerp(new Color(0.4f, 0.6f, 0.9f), new Color(0.88f, 0.96f, 1f), lit);
                    if (r > 0.45f) c = new Color(0.2f, 0.3f, 0.5f);
                    // Kar tanesi amblemi.
                    float ang = Mathf.Atan2(by, bx);
                    if (r < 0.3f && Mathf.Abs(Mathf.Sin(ang * 3f)) * r < 0.025f) c = Color.white;
                    if (r < 0.06f) c = Color.white;
                    col = Over(col, c, Mathf.Clamp01((0.5f - r) / 0.02f));
                }
                return col;
            });
        }

        private static Color Over(Color under, Color c, float a)
        {
            float oa = a + under.a * (1f - a);
            if (oa <= 0f) return under;
            var rgb = (c * a + under * under.a * (1f - a)) / oa;
            return new Color(rgb.r, rgb.g, rgb.b, oa);
        }

        private static Sprite Make(string name, int n, Func<float, float, Color> f)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            var p = new Color32[n * n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    p[j * n + i] = f((i + 0.5f) / n, (j + 0.5f) / n);
            t.SetPixels32(p);
            t.Apply(false, true);
            return UnityEngine.Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        }
    }

    /// <summary>Köşe hücresindeki geçici kar topu: belirir, atışta geri teper ve ağzından toz çıkar, işi bitince küçülerek gider.</summary>
    public sealed class SnowMachine : MonoBehaviour
    {
        private Transform _body;
        private float _t, _kick, _leaveT = -1f, _size, _tilt;
        private SpriteRenderer _muzzle;

        public static SnowMachine Spawn(Vector3 at, float cell, float tiltDeg)
        {
            var go = new GameObject("SnowMachine");
            go.transform.position = at;
            var m = go.AddComponent<SnowMachine>();
            m._size = cell;
            m._tilt = tiltDeg;
            m._body = new GameObject("body").transform;
            m._body.SetParent(go.transform, false);
            if (SnowFx.Model("SnowMachine", m._body, cell) == null)
                SnowFx.Sprite(m._body, SnowFx.MachineSprite, Color.white, SnowFx.Order - 4, cell * 1.05f);
            m._muzzle = SnowFx.Sprite(go.transform, SnowFx.Soft, new Color(1f, 1f, 1f, 0f), SnowFx.Order - 3, cell * 0.8f);
            go.transform.localScale = Vector3.zero;
            return m;
        }

        /// <summary>Namlu ağzının dünya konumu.</summary>
        public Vector3 Muzzle => transform.position + Quaternion.Euler(0f, 0f, _tilt) * new Vector3(0f, _size * 0.42f, 0f);

        public void Shoot() => _kick = 1f;

        public void Leave() { if (_leaveT < 0f) _leaveT = 0f; }

        private void Update()
        {
            float dt = Time.deltaTime;
            _t += dt;
            float s;
            if (_leaveT >= 0f)
            {
                _leaveT += dt;
                float u = Mathf.Clamp01(_leaveT / 0.35f);
                s = u < 0.25f ? 1f + 0.1f * u / 0.25f : 1.1f * (1f - (u - 0.25f) / 0.75f);
                if (u >= 1f) { Destroy(gameObject); return; }
            }
            else
            {
                float u = Mathf.Clamp01(_t / 0.35f), b = u - 1f;
                s = Mathf.Max(0f, 1f + 2.4f * b * b * b + 1.4f * b * b);
            }
            transform.localScale = Vector3.one * s;
            _kick = Mathf.MoveTowards(_kick, 0f, dt * 6f);
            float bob = Mathf.Sin(_t * 9f) * 0.015f * _size;
            // Geri tepme: namlu ekseninde geri, hafif basılma.
            var axis = Quaternion.Euler(0f, 0f, _tilt) * Vector3.up;
            _body.localPosition = -axis * (_kick * _kick * 0.12f * _size) + new Vector3(0f, bob, 0f);
            _body.localRotation = Quaternion.Euler(0f, 0f, _tilt + Mathf.Sin(_t * 23f) * 1.5f * _kick);
            _body.localScale = new Vector3(1f + 0.06f * _kick, 1f - 0.08f * _kick, 1f);
            _muzzle.transform.position = Muzzle;
            _muzzle.color = new Color(1f, 1f, 1f, 0.8f * _kick);
            _muzzle.transform.localScale = Vector3.one * (_size * (0.5f + 0.6f * (1f - _kick)) / Mathf.Max(1e-4f, _muzzle.sprite.bounds.size.x));
        }
    }

    /// <summary>
    /// Kar tanesi: namludan yay çizerek hedefin üstüne yükselir, tepede yavaşlar ve sallanarak süzülür, hedef hücreye konar
    /// (geri çağrı), sonra kısa sürede söner. <paramref name="land"/> null ise süs tanesidir.
    /// </summary>
    public sealed class SnowFlake : MonoBehaviour
    {
        private Vector3 _from, _to, _apex;
        private float _t, _dur, _size, _spin, _phase, _end = -1f;
        private Action _land;
        private SpriteRenderer _sr, _glow;
        private GameObject _model;

        public static void Launch(Vector3 from, Vector3 to, float size, float dur, Action land, int seed)
        {
            var go = new GameObject("SnowFlake");
            var f = go.AddComponent<SnowFlake>();
            var rnd = new System.Random(seed);
            f._from = from; f._to = to; f._size = size; f._dur = Mathf.Max(0.3f, dur); f._land = land;
            float side = (float)(rnd.NextDouble() * 2.0 - 1.0);
            f._apex = new Vector3(Mathf.Lerp(from.x, to.x, 0.6f) + side * size * 1.2f, Mathf.Max(from.y, to.y) + size * (3.5f + 2.5f * (float)rnd.NextDouble()), to.z);
            f._spin = (float)(rnd.NextDouble() * 2.0 - 1.0) * 220f;
            f._phase = (float)rnd.NextDouble() * 6.28f;
            go.transform.position = from;
            f._model = SnowFx.Model("SnowFlake", go.transform, size);
            if (f._model == null) f._sr = SnowFx.Sprite(go.transform, SnowFx.Flake, Color.white, SnowFx.Order + 1, size);
            f._glow = SnowFx.Sprite(go.transform, SnowFx.Soft, new Color(0.75f, 0.9f, 1f, 0.45f), SnowFx.Order, size * 1.6f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _t += dt;
            if (_end >= 0f)
            {
                _end += dt;
                float k = 1f - Mathf.Clamp01(_end / 0.25f);
                if (_sr != null) _sr.color = new Color(1f, 1f, 1f, k);
                _glow.color = new Color(0.75f, 0.9f, 1f, 0.45f * k);
                transform.localScale = Vector3.one * (1f + 0.5f * (1f - k));
                if (k <= 0f) Destroy(gameObject);
                return;
            }
            float u = Mathf.Clamp01(_t / _dur);
            const float up = 0.38f; // yükselme payı
            Vector3 p;
            if (u < up)
            {
                // Namludan tepeye: hızlı çıkış, tepede yavaşlama.
                float e = 1f - (1f - u / up) * (1f - u / up);
                var mid = new Vector3(_from.x, _apex.y, _apex.z);
                p = Vector3.Lerp(Vector3.Lerp(_from, mid, e), Vector3.Lerp(mid, _apex, e), e);
            }
            else
            {
                // Süzülme: hedefe doğru yavaş iniş, sağa sola sallanma (sona doğru söner).
                float w = (u - up) / (1f - up);
                float e = w * w * (3f - 2f * w);
                p = Vector3.Lerp(_apex, _to, e);
                p.x += Mathf.Sin(_phase + w * 9f) * _size * 0.45f * (1f - w);
            }
            transform.position = p;
            transform.localRotation = Quaternion.Euler(0f, 0f, _t * _spin);
            if (u < 1f) return;
            var cb = _land;
            _land = null;
            cb?.Invoke();
            _end = 0f;
        }
    }

    /// <summary>Kar tozu patlaması: küçük taneler yukarı ve yana savrulur, yavaşlar, söner.</summary>
    internal sealed class SnowPuff : MonoBehaviour
    {
        private SpriteRenderer[] _p;
        private Vector3[] _v;
        private float _t, _cell;

        public void Init(float cell, int count)
        {
            _cell = cell;
            _p = new SpriteRenderer[count];
            _v = new Vector3[count];
            var rnd = new System.Random(UnityEngine.Random.Range(0, int.MaxValue));
            for (int i = 0; i < count; i++)
            {
                float a = (float)(i / (double)count * Math.PI * 2.0 + rnd.NextDouble() * 0.5);
                float sp = cell * (1.2f + 1.6f * (float)rnd.NextDouble());
                _v[i] = new Vector3(Mathf.Cos(a) * sp, Mathf.Abs(Mathf.Sin(a)) * sp * 0.8f + cell * 0.8f, 0f);
                _p[i] = SnowFx.Sprite(transform, i % 3 == 0 ? SnowFx.Flake : SnowFx.Soft, Color.white, SnowFx.Order + 2, cell * (0.18f + 0.18f * (float)rnd.NextDouble()));
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _t += dt;
            float k = 1f - Mathf.Clamp01(_t / 0.5f);
            for (int i = 0; i < _p.Length; i++)
            {
                _v[i] *= Mathf.Exp(-dt * 5f);
                _v[i].y -= _cell * 2.2f * dt;
                _p[i].transform.localPosition += _v[i] * dt;
                _p[i].color = new Color(1f, 1f, 1f, k);
            }
            if (k <= 0f) Destroy(gameObject);
        }
    }
}
