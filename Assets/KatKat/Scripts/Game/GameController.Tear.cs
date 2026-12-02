using System.Collections.Generic;
using KatKat.Core;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-02 yırtık hücre testi (Test listesinin 11. bölümü; kullanıcı görseli ve "evet aynen böyle", "boşluklar neredeyse
    /// bitişik"): her hücre krem kâğıt zemin; ortada oynanan üst taş, üstteki yırtıkta sıradaki taş. Üst taş patlayınca yırtıktaki
    /// taş balon gibi "cluk" diye fırlayıp ortaya oturur, yırtıkta bir alttaki görünür. Son katta yırtık yok; boş hücre düz zemin.
    /// Kurallar ve tahta animasyonları aynen; yalnız yığın gövdesi gizli (<see cref="StackView.HideBody"/>), bu katman her karede
    /// yığının görsel katmanlarını izler (soyulma anı = yığından üst katın ayrıldığı an).
    /// </summary>
    public sealed partial class GameController
    {
        public const int TearSlot = 10;
        private bool _tearOn;
        private Transform _tearRoot;

        private sealed class TearCell
        {
            public int X, Y;
            public SpriteRenderer Ground, Cavity, Peek, Top;
            public int Count = -1;
            public LayerColor TopColor, NextColor;
            public float Cluk = -1f, PeekIn = -1f;
            /// <summary>Soyulmadan sonra cluk'a kadar bekleme (patlayan taşın göreve uçan kopyası hücreden ayrılsın); &lt;0 yok.</summary>
            public float Wait = -1f;
            public float Phase;
        }

        private readonly List<TearCell> _tearCells = new List<TearCell>();
        private readonly List<(SpriteRenderer r, float t)> _tearBursts = new List<(SpriteRenderer, float)>();

        /// <summary>Cluk animasyonu süresi (sn). 2026-12-02 (kullanıcı: "çok hızlı … görünür yapalım ve yavaş olsun"): 0,42 → 0,85.</summary>
        public const float ClukTime = 0.85f;
        /// <summary>Soyulmadan sonra cluk başlamadan önceki bekleme (sn).</summary>
        public const float ClukDelay = 0.22f;
        /// <summary>Uçan taş kopyalarının da üstünde (çıkış görünür kalsın).</summary>
        private const int ClukOrder = 905;
        public int TearClukCount { get; private set; }

        private void TearPrepare()
        {
            _tearOn = _v1Test && _v1Slot == TearSlot;
            StackView.HideBody = _tearOn;
            if (!_tearOn) TearClear();
        }

        private void TearClear()
        {
            if (_tearRoot != null) { if (Application.isPlaying) Destroy(_tearRoot.gameObject); else DestroyImmediate(_tearRoot.gameObject); }
            _tearRoot = null;
            _tearCells.Clear();
            _tearBursts.Clear();
        }

        /// <summary>Hücre adımı (dünya): komşu hücre merkezleri arası — zeminler neredeyse bitişik olsun.</summary>
        private Vector2 TearPitch
        {
            get
            {
                var t = _board.transform;
                var o = t.TransformPoint(_board.CellCenter(0, 0));
                float px = (t.TransformPoint(_board.CellCenter(1, 0)) - o).magnitude;
                float py = (t.TransformPoint(_board.CellCenter(0, 1)) - o).magnitude;
                if (px <= 1e-4f) px = _board.WorldCell;
                if (py <= 1e-4f) py = px;
                return new Vector2(px, py);
            }
        }

        private float TearCell01 => Mathf.Min(TearPitch.x, TearPitch.y);

        /// <summary>Tahta kurulunca (ve yeniden başlatmada): hücre katmanını kurar.</summary>
        private void TearBegin()
        {
            TearClear();
            if (!_tearOn || _session == null) return;
            _tearRoot = new GameObject("TearLayer").transform;
            _tearRoot.SetParent(transform, false);
            var b = _session.State.Board;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    if (!b[x, y].Active) continue;
                    var c = new TearCell { X = x, Y = y, Phase = x * 1.37f + y * 2.11f };
                    c.Cavity = TearSprite("Cavity", TearArt.Cavity, 3);
                    c.Peek = TearSprite("Peek", null, 4);
                    c.Ground = TearSprite("Ground", TearArt.Ground(false), 5);
                    c.Top = TearSprite("Top", null, 10 + y * 4 + 1);
                    _tearCells.Add(c);
                }
            TearTick(0f, true);
        }

        private SpriteRenderer TearSprite(string name, Sprite s, int order)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(_tearRoot, false);
            sr.sprite = s;
            sr.sortingOrder = order;
            return sr;
        }

        private static void TearFit(SpriteRenderer r, Vector3 pos, float size, float scaleMul = 1f, float squashX = 1f, float squashY = 1f)
        {
            if (r.sprite == null) return;
            float w = r.sprite.bounds.size.x;
            float k = w > 0f ? size / w * scaleMul : 1f;
            r.transform.position = pos;
            r.transform.localScale = new Vector3(k * squashX, k * squashY, 1f);
        }

        /// <summary>Her kare: görsel katmanı izler, soyulmada cluk.</summary>
        private void TearTick(float dt, bool snap = false)
        {
            if (!_tearOn || _tearRoot == null || _session == null) return;
            var pitch = TearPitch;
            float cell = Mathf.Min(pitch.x, pitch.y);
            // 2026-12-02 (kullanıcı: "aktif taş daha büyük, yırtık daha küçük"): taş 0,66 → 0,8 hücre; delik TearArt'ta küçüldü.
            float topSize = cell * 0.8f, peekSize = cell * 0.36f;
            foreach (var c in _tearCells)
            {
                var st = _board.StackAt(c.X, c.Y);
                if (st == null) continue;
                var layers = st.Layers;
                int n = layers.Count;
                var topC = n > 0 ? layers[n - 1] : default;
                var nextC = n > 1 ? layers[n - 2] : default;
                bool changed = n != c.Count || (n > 0 && topC != c.TopColor) || (n > 1 && nextC != c.NextColor);
                if (changed)
                {
                    bool peel = !snap && c.Count > 0 && n == c.Count - 1 && (n == 0 || c.NextColor == topC);
                    c.Count = n; c.TopColor = topC; c.NextColor = nextC;
                    c.Cluk = -1f; c.PeekIn = -1f;
                    if (peel && n > 0)
                    {
                        // Patlayan taş gider; yırtıktaki taş (yeni üst) önce yerinde bekler, sonra fırlar.
                        c.Wait = 0f;
                        c.Top.sprite = null;
                        c.Peek.sprite = PremiumArt.Chip(topC);
                        c.Ground.sprite = TearArt.Ground(true);
                        c.Cavity.enabled = true;
                    }
                    else
                    {
                        c.Wait = -1f;
                        c.Top.sprite = n > 0 ? PremiumArt.Chip(topC) : null;
                        c.Peek.sprite = n > 1 ? PremiumArt.Chip(nextC) : null;
                        c.Ground.sprite = TearArt.Ground(n > 1);
                        c.Cavity.enabled = n > 1;
                    }
                }
                if (c.Wait >= 0f)
                {
                    c.Wait += dt;
                    if (c.Wait >= ClukDelay)
                    {
                        // Cluk başlar: yeni üst taş delikten çıkar; delikte bir alttaki belirir (yoksa yırtık kapanır).
                        c.Wait = -1f;
                        c.Cluk = 0f;
                        c.PeekIn = c.Count > 1 ? 0f : -1f;
                        c.Top.sprite = PremiumArt.Chip(c.TopColor);
                        c.Peek.sprite = c.Count > 1 ? PremiumArt.Chip(c.NextColor) : null;
                        c.Ground.sprite = TearArt.Ground(c.Count > 1);
                        c.Cavity.enabled = c.Count > 1;
                        TearClukCount++;
                        ClukSound();
                    }
                }
                var basePos = st.transform.position;
                var center = basePos + new Vector3(0f, -cell * 0.09f, -0.01f);
                var hole = basePos + new Vector3(0f, pitch.y * TearArt.HoleY, 0f);
                TearFit(c.Ground, basePos + new Vector3(0f, 0f, 0.02f), pitch.x * 0.995f, 1f, 1f, pitch.y / pitch.x);
                TearFit(c.Cavity, hole + new Vector3(0f, 0f, 0.015f), pitch.x * TearArt.HoleRx * 2.05f, 1f, 1f, pitch.y * TearArt.HoleRy / (pitch.x * TearArt.HoleRx) * 1.1f);
                // sıradaki taş: deliğin içinde, üst yarısı görünür
                var peekPos = hole + new Vector3(0f, -cell * 0.05f, 0.012f);
                float peekScale = 1f;
                if (c.PeekIn >= 0f)
                {
                    c.PeekIn += dt;
                    float u = Mathf.Clamp01((c.PeekIn - ClukTime * 0.45f) / 0.25f);
                    peekScale = Ease.OutBack(u);
                    peekPos += new Vector3(0f, -cell * 0.12f * (1f - u), 0f);
                    if (u >= 1f) c.PeekIn = -1f;
                }
                TearFit(c.Peek, peekPos, peekSize, peekScale);
                // üst taş: cluk — delikten fırlar, yay çizer, büyüyüp hafif ezilerek oturur
                if (c.Cluk >= 0f)
                {
                    c.Cluk += dt;
                    float t = Mathf.Clamp01(c.Cluk / ClukTime);
                    var from = hole + new Vector3(0f, -cell * 0.04f, 0f);
                    // 0–0,3: delikten yukarı uzayarak çıkar (balon); 0,3–0,75: yay çizip büyüyerek iner; 0,75–1: basılıp toparlanır.
                    float e = Ease.InOutSine(Mathf.Clamp01(t / 0.75f));
                    var p = Vector3.Lerp(from, center, e) + new Vector3(0f, Mathf.Sin(Mathf.Clamp01(t / 0.75f) * Mathf.PI) * cell * 0.14f, -0.02f);
                    float s = Mathf.Lerp(peekSize / topSize, 1f, Ease.OutBack(Mathf.Clamp01(t / 0.7f)));
                    float sx = 1f, sy = 1f;
                    if (t < 0.3f) { float k = Mathf.Sin(t / 0.3f * Mathf.PI) * 0.25f; sy = 1f + k; sx = 1f - k * 0.6f; }
                    else if (t >= 0.75f) { float k = Mathf.Sin((t - 0.75f) / 0.25f * Mathf.PI) * 0.14f; sx = 1f + k; sy = 1f - k; }
                    c.Top.sortingOrder = ClukOrder;
                    c.Top.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 2f) * 6f * (1f - t));
                    TearFit(c.Top, p, topSize, s, sx, sy);
                    if (t >= 1f) { c.Cluk = -1f; c.Top.sortingOrder = 10 + c.Y * 4 + 1; }
                }
                else
                {
                    // 2026-12-02 (kullanıcı: "üstteki aktif taşlar hafif sallansınlar"): alt kenar etrafında yavaş sallanma, hafif nefes.
                    float tt = Time.time * 1.7f + c.Phase;
                    float ang = Mathf.Sin(tt) * 2.6f;
                    float breathe = 1f + 0.018f * Mathf.Sin(tt * 1.3f + 0.7f);
                    var rot = Quaternion.Euler(0f, 0f, ang);
                    var pivot = center + new Vector3(0f, -topSize * 0.45f, 0f);
                    c.Top.transform.rotation = rot;
                    TearFit(c.Top, pivot + rot * new Vector3(0f, topSize * 0.45f, 0f), topSize, breathe);
                }
            }
            for (int i = _tearBursts.Count - 1; i >= 0; i--)
            {
                var (r, t0) = _tearBursts[i];
                float t = t0 + dt;
                if (r == null) { _tearBursts.RemoveAt(i); continue; }
                float u = Mathf.Clamp01(t / 0.2f);
                r.transform.localScale *= 1f + dt * 2.2f;
                var col = r.color; col.a = 1f - u; r.color = col;
                if (u >= 1f) { if (Application.isPlaying) Destroy(r.gameObject); else DestroyImmediate(r.gameObject); _tearBursts.RemoveAt(i); continue; }
                _tearBursts[i] = (r, t);
            }
        }

        /// <summary>"Cluk": kısa, tiz jöle sesi ve hafif titreşim (aynı karede birden çok hücre: tek ses).</summary>
        private float _clukSoundAt = -1f;
        private void ClukSound()
        {
            if (Time.unscaledTime - _clukSoundAt < 0.05f) return;
            _clukSoundAt = Time.unscaledTime;
            if (!_sound.PlayV17("jelly-pop", 7f, 0.9f)) _sound.Play(Sfx.Tap, 4);
            Haptics.Tick();
        }

        /// <summary>Yakalama: animasyonu belirli süre ilerletir (oynatma dışında Update yok).</summary>
        public void TearStepForTest(float seconds)
        {
            for (float t = 0f; t < seconds; t += 1f / 60f) TearTick(1f / 60f);
        }
    }
}
