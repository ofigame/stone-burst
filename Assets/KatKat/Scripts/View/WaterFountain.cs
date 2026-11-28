using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// Sulu taşın oyuk havuzundaki fıskiye, kuşbakışı (2026-11-28, kullanıcı: "3 boyutlu ortasından yükselen fişkiye" → "taşma
    /// serbest olsun" → "tam ortasından dikey yükselen olsun" → çizimle: "bu perspektifte sarı ve kırmızı alandaki gibi dikey").
    /// Fıskiye havuzun ortasından bakana doğru dik yükselir: yukarıdan bakınca tepesi ortada parlak, küre gibi gölgeli bir göz
    /// (kırmızı alan), çevresinde her yöne açılıp havuza dökülen yarı saydam su şemsiyesi (sarı alan; dışa akan ışınlar, kenarında
    /// kalın saçaklı halka). Damlalar ortadan dört bir yana fırlar; yüksekteyken (bakana yakın) büyük, inerken küçülür; sağ alta düşen
    /// gölgeleri yükseklikle açılır; suya düştükleri yerde halka yayılır. Taşın dışına taşabilir.
    /// Kök, StackView'in yerelinde taş yüzünün ortası; birim = taş yüzü (Size).
    /// </summary>
    public sealed class WaterFountain : MonoBehaviour
    {
        private const int Drops = 18, Rings = 5, SheetFrames = 8;
        private const float Height = 0.5f, Gravity = 6f, UpSpeed = 0.9f;
        private static Sprite[] _sheet;
        private static Sprite _head, _shadow, _ring;

        private sealed class Drop { public SpriteRenderer R, S; public Vector3 P, V; }
        private sealed class Ring { public SpriteRenderer R; public float Age = 99f, X, Y; }

        private SpriteRenderer _sheetR, _headR, _foamR;
        private readonly Drop[] _drops = new Drop[Drops];
        private readonly Ring[] _rings = new Ring[Rings];
        private float _size = 1f, _clock, _power = 1f, _target = 1f, _baseY;
        private int _order, _ringNext;
        private System.Random _rng;
        private static int _seed;

        /// <summary>Kurulum: taş yüzü boyu, sıralama tabanı (taşın gövdesi), havuz ortasının y'si (yüz birimi).</summary>
        public void Setup(float size, int order, float baseY)
        {
            _size = size; _order = order; _baseY = baseY;
            if (_headR == null) Build();
            ApplyOrder();
        }

        /// <summary>Güç 0–1 (boşalırken söner). Anında: ön ısıtma (yakalama için damlalar havada).</summary>
        public void SetPower(float p, bool instant)
        {
            _target = Mathf.Clamp01(p);
            if (instant) { _power = _target; for (int i = 0; i < 60; i++) Tick(1f / 60f); }
        }

        private void Build()
        {
            _rng = new System.Random(++_seed * 7919);
            _foamR = Layer("Foam", RingSprite);
            _sheetR = Layer("Sheet", SheetSprite(0));
            _headR = Layer("Head", Head);
            for (int i = 0; i < Drops; i++)
            {
                _drops[i] = new Drop { R = Layer("Drop", Head), S = Layer("DropShadow", Shadow) };
                Respawn(_drops[i]);
                float skip = (float)_rng.NextDouble() * 0.5f;
                for (float t = 0f; t < skip; t += 0.02f) StepDrop(_drops[i], 0.02f, false);
            }
            for (int i = 0; i < Rings; i++) _rings[i] = new Ring { R = Layer("Ring", RingSprite) };
        }

        private SpriteRenderer Layer(string name, Sprite sp)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            return sr;
        }

        private void ApplyOrder()
        {
            _foamR.sortingOrder = _order + 4;
            foreach (var r in _rings) r.R.sortingOrder = _order + 4;
            foreach (var d in _drops) d.S.sortingOrder = _order + 4;
            _sheetR.sortingOrder = _order + 5;
            _headR.sortingOrder = _order + 7;
        }

        private float R01() => (float)_rng.NextDouble();

        /// <summary>Damla tepeden (ortadan) fırlar: yön rastgele, yatay hız havuzun içine düşecek kadar.</summary>
        private void Respawn(Drop d)
        {
            float a = R01() * Mathf.PI * 2f, sp = Mathf.Lerp(0.14f, 0.34f, R01());
            float r0 = Mathf.Lerp(0.07f, 0.11f, R01());
            d.P = new Vector3(Mathf.Cos(a) * r0, Mathf.Sin(a) * r0, Height * _power); // şemsiyenin içinden çıkar, tepeyi örtmez
            d.V = new Vector3(Mathf.Cos(a) * sp, Mathf.Sin(a) * sp, UpSpeed * Mathf.Lerp(0.3f, 0.8f, R01()));
        }

        private void StepDrop(Drop d, float dt, bool land)
        {
            d.V.z -= Gravity * dt;
            d.P += d.V * dt;
            if (d.P.z <= 0f)
            {
                if (land) Splash(d.P.x, d.P.y);
                Respawn(d);
            }
        }

        private void Splash(float x, float y)
        {
            var r = _rings[_ringNext];
            _ringNext = (_ringNext + 1) % Rings;
            r.Age = 0f; r.X = x; r.Y = y;
        }

        private void LateUpdate()
        {
            if (KatKat.UI.Motion.Reduced) return;
            Tick(Mathf.Min(0.05f, Time.unscaledDeltaTime));
        }

        private Vector3 At(float x, float y) => new Vector3(x, _baseY + y, 0f) * _size;

        private void Scale(SpriteRenderer r, float w, float h) =>
            r.transform.localScale = new Vector3(w, h, 1f) * _size / Mathf.Max(0.01f, r.sprite.bounds.size.x);

        public void Tick(float dt)
        {
            if (_headR == null) return;
            _clock += dt;
            _power = Mathf.MoveTowards(_power, _target, dt * 3f);
            bool on = _power > 0.02f;
            _headR.enabled = _sheetR.enabled = _foamR.enabled = on;
            float pulse = 1f + 0.08f * Mathf.Sin(_clock * 9f) + 0.04f * Mathf.Sin(_clock * 23f);
            // Şemsiye (sarı alan): her yöne açılan su perdesi; ışınlar dışa akar.
            _sheetR.sprite = SheetSprite(Mathf.FloorToInt(_clock * 16f));
            _sheetR.transform.localPosition = At(0f, 0f);
            float sw = 0.46f * _power * (1f + 0.04f * Mathf.Sin(_clock * 7f));
            Scale(_sheetR, sw, sw);
            _sheetR.transform.localRotation = Quaternion.Euler(0f, 0f, _clock * 20f);
            // Tepe (kırmızı alan): bakana en yakın nokta; nabız gibi büyüyüp küçülür.
            _headR.transform.localPosition = At(0f, 0f);
            float hw = 0.17f * _power * pulse;
            Scale(_headR, hw, hw);
            // Dipte köpük halkası.
            _foamR.transform.localPosition = At(0f, 0f);
            float fu = Mathf.Repeat(_clock * 1.6f, 1f);
            Scale(_foamR, 0.2f + 0.14f * fu, 0.2f + 0.14f * fu);
            _foamR.color = new Color(1f, 1f, 1f, 0.7f * (1f - fu) * _power);
            foreach (var d in _drops)
            {
                if (on) StepDrop(d, dt, true);
                d.R.enabled = d.S.enabled = on;
                if (!on) continue;
                float hk = Mathf.Clamp01(d.P.z / Height);
                // Yüksekteki damla bakana yakın: büyük ve biraz dışa kaymış (perspektif).
                float par = 1f + 0.35f * hk;
                d.R.transform.localPosition = At(d.P.x * par, d.P.y * par);
                float ds = 0.03f + 0.03f * hk;
                d.R.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.V.y, d.V.x) * Mathf.Rad2Deg);
                Scale(d.R, ds * 1.15f, ds);
                d.R.sortingOrder = _order + 6; // tepe gözünün (7) altında
                // Gölge: suyun üstünde sağ altta; yükseldikçe açılır ve soluklaşır.
                d.S.transform.localPosition = At(d.P.x + d.P.z * 0.1f, d.P.y - d.P.z * 0.16f);
                float ss = 0.035f + 0.02f * (1f - hk);
                Scale(d.S, ss, ss);
                d.S.color = new Color(1f, 1f, 1f, 0.5f * (1f - 0.6f * hk));
            }
            foreach (var r in _rings)
            {
                r.Age += dt;
                float u = r.Age / 0.45f;
                bool vis = u < 1f && on;
                r.R.enabled = vis;
                if (!vis) continue;
                r.R.transform.localPosition = At(r.X, r.Y);
                float rw = 0.03f + 0.09f * u;
                Scale(r.R, rw, rw);
                r.R.color = new Color(1f, 1f, 1f, 0.9f * (1f - u));
            }
        }

        // ---- Dokular ---------------------------------------------------------------------------------

        /// <summary>Su şemsiyesi: ortası saydam (tepe göze yer), dışa doğru açık camgöbeği perde; dışa akan ışınlar, kenarda saçaklı
        /// parlak halka (perdenin suya kıvrıldığı yer).</summary>
        private static Sprite SheetSprite(int frame)
        {
            if (_sheet == null) _sheet = new Sprite[SheetFrames];
            frame = ((frame % SheetFrames) + SheetFrames) % SheetFrames;
            if (_sheet[frame]) return _sheet[frame];
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "FountainSheet" };
            var px = new Color[N * N];
            float ph = frame / (float)SheetFrames * Mathf.PI * 2f;
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v), ang = Mathf.Atan2(v, u);
                float edgeR = 0.88f + 0.05f * Mathf.Sin(ang * 13f + ph) + 0.03f * Mathf.Sin(ang * 7f - ph);
                if (r > edgeR + 0.04f) { px[y * N + x] = new Color(0, 0, 0, 0); continue; }
                float ray = 0.5f + 0.5f * Mathf.Sin(ang * 18f + Mathf.Sin(r * 5f) * 0.8f);
                float flow = 0.5f + 0.5f * Mathf.Sin(r * 22f - ph * 2f);
                float body = Mathf.Clamp01((r - 0.18f) / 0.25f) * 0.42f + ray * 0.12f + flow * 0.08f * r;
                float rim = Mathf.Clamp01(1f - Mathf.Abs(r - edgeR) / 0.07f);
                float lit = Mathf.Clamp01(0.5f + 0.5f * (-u + v) * 0.8f); // sol üst ışıklı
                var c = Color.Lerp(new Color(0.40f, 0.82f, 1f), new Color(0.92f, 1f, 1f), Mathf.Clamp01(ray * 0.5f + flow * 0.2f + lit * 0.3f));
                c = Color.Lerp(c, Color.white, rim * 0.85f);
                float outer = Mathf.Clamp01((edgeR + 0.04f - r) / 0.03f);
                c.a = Mathf.Clamp01(Mathf.Max(body, rim * 0.95f)) * outer;
                px[y * N + x] = c;
            }
            t.SetPixels(px);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.Apply(false, true);
            return _sheet[frame] = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }

        /// <summary>Tepe gözü: yukarıdan bakılan su sütununun ucu; küre gibi gölgeli (sol üstte parıltı), kenarı derin mavi.</summary>
        private static Sprite Head
        {
            get
            {
                if (_head) return _head;
                const int N = 64;
                var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "FountainHead" };
                var px = new Color[N * N];
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01((1f - r) * N * 0.5f);
                    if (a <= 0f) { px[y * N + x] = new Color(0, 0, 0, 0); continue; }
                    float nz = Mathf.Sqrt(Mathf.Max(0f, 1f - r * r));
                    float diff = Mathf.Clamp01(-u * 0.45f + v * 0.45f + nz * 0.75f);
                    var c = Color.Lerp(new Color(0.05f, 0.42f, 0.95f), new Color(0.80f, 0.97f, 1f), diff);
                    float hx = (u + 0.32f) / 0.22f, hy = (v - 0.32f) / 0.16f;
                    c = Color.Lerp(c, Color.white, Mathf.Clamp01(1.3f * (1f - hx * hx - hy * hy)));
                    float rim = Mathf.Clamp01((r - 0.82f) / 0.18f);
                    c = Color.Lerp(c, new Color(0.9f, 1f, 1f), rim * 0.6f);
                    c.a = a;
                    px[y * N + x] = c;
                }
                t.SetPixels(px);
                t.wrapMode = TextureWrapMode.Clamp;
                t.Apply(false, true);
                return _head = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
            }
        }

        private static Sprite Shadow
        {
            get
            {
                if (_shadow) return _shadow;
                const int N = 32;
                var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "FountainShadow" };
                var px = new Color[N * N];
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float a = Mathf.Clamp01(1f - (u * u + v * v));
                    px[y * N + x] = new Color(0.01f, 0.10f, 0.32f, a * a);
                }
                t.SetPixels(px);
                t.Apply(false, true);
                return _shadow = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
            }
        }

        private static Sprite RingSprite
        {
            get
            {
                if (_ring) return _ring;
                const int N = 64;
                var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "FountainRing" };
                var px = new Color[N * N];
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    px[y * N + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) / 0.1f));
                }
                t.SetPixels(px);
                t.Apply(false, true);
                return _ring = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
            }
        }
    }
}
