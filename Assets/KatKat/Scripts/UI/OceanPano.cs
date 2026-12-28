using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Okyanus beş aşamalı kurtarma panosu (ChatGPT "StoneBurst_Okyanus_Pano" 2026-12-29; docs/varliklar/bant/okyanus_pano). Paketin
    /// KurtarmaPanosu bileşeninin proje uyarlaması: her yeni ilk zafer bir saten bandı çözer (sarı sağa, mor sola, turkuaz yukarı,
    /// pembe aşağı), dördüncüde kristal belirir, beşincide kırılır ve canlı kurtulur. Canlı paketteki fok dokusu yerine oyunun
    /// animasyonlu rig'i (TapeCritter, ChatGPT kararı 2026-12-29). Saat ana sayfadan sürülür (Tick). Kayıt, ödül, akvaryuma yazmaz.
    /// </summary>
    public sealed class OceanPano
    {
        public const string Dir = "Tape/Okyanus/pano/";
        public readonly RectTransform Root;
        public event Action<int> Gorunum, Bitti;
        public int Adim { get; private set; }
        public bool AzHareket;
        /// <summary>Bant çözülürken / kristal kırılırken (ses için): 1–4 bant, 5 kristal.</summary>
        public Action<int> Cue;

        private sealed class Kat
        {
            public RawImage Im;
            public Vector2 P, Boy;
            public int Min, Max;
            public void Poz(float a = 1f, float k = 1f, float dx = 0f, float dy = 0f, float r = 0f)
            {
                Im.color = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                var t = Im.rectTransform;
                t.anchoredPosition = P + new Vector2(dx, dy);
                t.localScale = new Vector3(k, k, 1f);
                t.localRotation = Quaternion.Euler(0f, 0f, r);
            }
        }

        private readonly Dictionary<string, Kat> _kat = new Dictionary<string, Kat>();
        private readonly Kat[] _fx = new Kat[16];
        private readonly Texture[] _inci = new Texture[2];
        private static readonly string[] Bant = { "sol", "sag", "ust", "alt" };
        private readonly RectTransform _tuval;

        // Canlı: paketin "fok" yuvası (311,725 458×404) bekleme, "mutlu" yuvası (205,491 670×683) kurtulma pozu.
        private TapeCritter _cr;
        private RectTransform _crHost;
        private float _crSize;
        private static readonly Vector2 Wait = new Vector2(540f - 540f, 940f - (725f + 404f * 0.5f));
        private static readonly Vector2 Happy = new Vector2(540f - 540f, 940f - (491f + 683f * 0.5f));
        private const float WaitSize = 420f, HappyK = 1.42f;

        // Geçiş (paketteki Gec coroutine'inin saatle sürülen karşılığı).
        private int _gec;          // 0: yok, 1–5 hedef
        private float _z, _sure, _cheer = -1f, _idle;
        private Kat _eski;

        public OceanPano(RectTransform parent)
        {
            Root = UiFactory.Rect("OceanPano", parent);
            _tuval = UiFactory.Rect("Pano900", Root);
            _tuval.anchorMin = _tuval.anchorMax = _tuval.pivot = new Vector2(0.5f, 0.5f);
            _tuval.sizeDelta = new Vector2(900f, 1000f);
            var src = Resources.Load<TextAsset>(Dir + "pano");
            if (src)
            {
                var rows = src.text.Trim().Split('\n');
                for (int j = 1; j < rows.Length; j++)
                {
                    var f = rows[j].Trim().Split(',');
                    if (f.Length < 16) continue;
                    string id = f[8];
                    if (id == "fok" || id == "mutlu")
                    {
                        // Canlı katmanı bu sırada (alt bandın önünde, üst bantların arkasında) durur.
                        if (id == "fok") { _crHost = UiFactory.Rect("Critter", _tuval); _crHost.anchorMin = _crHost.anchorMax = new Vector2(0.5f, 0.5f); _crHost.sizeDelta = Vector2.zero; }
                        continue;
                    }
                    var k = Ekle(id, f[0].Split('.')[0], int.Parse(f[1]), int.Parse(f[2]), int.Parse(f[3]), int.Parse(f[4]), int.Parse(f[14]), int.Parse(f[15]));
                    if (k != null) _kat[id] = k;
                }
            }
            for (int j = 0; j < 2; j++) _inci[j] = Resources.Load<Texture2D>(Dir + "inci" + j);
            for (int i = 0; i < _fx.Length; i++)
            {
                int b = i % 2 == 0 ? 78 : 50;
                _fx[i] = Ekle("efekt" + i, i % 2 == 0 ? "fx_star" : "crystal_shard_0", 540 - b / 2, 890 - b / 2, b, b, 5, 5);
            }
            if (!_crHost) { _crHost = UiFactory.Rect("Critter", _tuval); _crHost.anchorMin = _crHost.anchorMax = new Vector2(0.5f, 0.5f); }
            Ciz(0);
        }

        private Kat Ekle(string id, string ad, int x, int y, int w, int h, int min, int max)
        {
            var tex = Resources.Load<Texture2D>(Dir + ad);
            if (!tex) { Debug.LogWarning("[KatKat] Pano görseli yok: " + ad); return null; }
            var go = new GameObject(id, typeof(RectTransform), typeof(RawImage));
            var im = go.GetComponent<RawImage>();
            im.rectTransform.SetParent(_tuval, false);
            im.rectTransform.anchorMin = im.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            im.raycastTarget = false;
            im.texture = tex;
            var k = new Kat { Im = im, P = new Vector2(x + w * 0.5f - 540f, 940f - y - h * 0.5f), Boy = new Vector2(w, h), Min = min, Max = max };
            im.rectTransform.sizeDelta = k.Boy;
            k.Poz();
            return k;
        }

        /// <summary>Panoyu (900×1000 tasarım) verilen dikdörtgene iki eksende aynı katsayıyla sığdırır.</summary>
        public void Yerlestir(Vector2 center, float w, float h)
        {
            Root.anchorMin = Root.anchorMax = new Vector2(0f, 1f);
            Root.pivot = new Vector2(0.5f, 0.5f);
            Root.sizeDelta = new Vector2(w, h);
            Root.anchoredPosition = new Vector2(center.x, -center.y);
            _tuval.localScale = Vector3.one * Mathf.Min(w / 900f, h / 1000f);
        }

        /// <summary>Döngü canlısı (oyunun animasyonlu rig'i). Aynı tür tekrar verilirse yeniden kurulmaz.</summary>
        public void Canli(string kind)
        {
            if (_cr != null && _cr.Kind == kind) return;
            if (_cr != null && _cr.Root) UnityEngine.Object.Destroy(_cr.Root.gameObject);
            _cr = new TapeCritter(_crHost, string.IsNullOrEmpty(kind) ? "seal" : kind, true, 4242);
            var rt = _cr.Root;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            _crSize = WaitSize;
            CanliPoz(0f, 0f);
        }

        /// <summary>k: 0 bekleme yuvası, 1 kurtulma yuvası (büyük, yukarıda); hop: dikey sıçrama.</summary>
        private void CanliPoz(float k, float hop)
        {
            if (_cr == null || !_cr.Root) return;
            var rt = _cr.Root;
            float big = Mathf.Max(rt.sizeDelta.x, rt.sizeDelta.y);
            float s = _crSize / Mathf.Max(1f, big) * Mathf.Lerp(1f, HappyK, k);
            rt.localScale = new Vector3(s, s, 1f);
            rt.anchoredPosition = Vector2.Lerp(Wait, Happy, k) + new Vector2(0f, hop);
        }

        public static int Durum(int biten, int toplam, bool final)
        {
            if (biten <= 0) return 0;
            return biten % 5 == 0 && (final || biten == toplam) ? 5 : biten % 5;
        }

        private void Ciz(int s)
        {
            Adim = s;
            foreach (var k in _kat.Values)
            {
                k.Im.enabled = s >= k.Min && s <= k.Max;
                k.Poz();
            }
            for (int j = 0; j < 5; j++) if (_kat.TryGetValue("inci" + j, out var p)) p.Im.texture = _inci[j < s ? 1 : 0];
            for (int i = 0; i < _fx.Length; i++) if (_fx[i] != null) _fx[i].Im.enabled = false;
            if (_crHost)
            {
                if (s == 5) _crHost.SetAsLastSibling();
                else if (_kat.TryGetValue("ust", out var ust)) _crHost.SetSiblingIndex(ust.Im.transform.GetSiblingIndex());
            }
            CanliPoz(s == 5 ? 1f : 0f, 0f);
            if (s == 5 && !AzHareket) Patla(0.78f);
        }

        public void Goster(int s)
        {
            _gec = 0;
            Ciz(Mathf.Clamp(s, 0, 5));
            if (_cr != null) { if (Adim == 5) _cr.Hold("raised", "laugh"); else _cr.ResetNeutral(); }
            Gorunum?.Invoke(Adim);
        }

        public void Ilerle(int hedef)
        {
            if (hedef < 1 || hedef > 5) throw new ArgumentOutOfRangeException(nameof(hedef));
            if (Adim == hedef && _gec == 0) return;
            if (AzHareket || Adim != hedef - 1) { Goster(hedef); Bitti?.Invoke(hedef); return; }
            Ciz(hedef - 1);
            _gec = hedef; _z = 0f;
            _sure = hedef == 5 ? 0.92f : hedef == 4 ? 0.64f : 0.42f;
            _kat.TryGetValue(hedef == 5 ? "kristal" : Bant[hedef - 1], out _eski);
            Ciz(hedef);
            if (_eski != null) _eski.Im.enabled = true;
            Gorunum?.Invoke(hedef);
            Cue?.Invoke(hedef);
            if (_cr != null)
            {
                if (hedef == 5) { _cr.Rescue(); _cheer = -1f; }
                else { _cr.Hold("raised", "smile"); _cheer = 0.7f; }
            }
            Tick(0f);
        }

        private void Patla(float t)
        {
            for (int j = 0; j < _fx.Length; j++)
            {
                var k = _fx[j]; if (k == null) continue;
                float r = j * 2.4f, d = (320f + 46f * (j % 3)) * (1f - Mathf.Pow(1f - t, 3f));
                float a = j % 2 == 0 ? 1f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.52f, 0.97f, t));
                k.Im.enabled = a > 0f;
                k.Poz(a, Mathf.Sin(t * 2.35f), Mathf.Cos(r) * d, Mathf.Sin(r) * d * 0.84f - 48f * t * t, 145f * t + j * 31f);
            }
        }

        public void Tick(float dt)
        {
            _cr?.Tick(dt);
            if (_cheer > 0f && (_cheer -= dt) <= 0f && _cr != null && _gec == 0 && Adim < 5) _cr.ResetNeutral();
            // Kurtulmuş canlı: hafif süzülme ve aralıklı sevinç.
            if (_gec == 0 && Adim == 5 && !AzHareket)
            {
                _idle += dt;
                CanliPoz(1f, 10f * Mathf.Sin(_idle * 2.4f));
                if (_cr != null && _idle > 2.6f) { _idle = 0f; _cr.Rescue(); }
            }
            if (_gec == 0) return;
            _z += dt;
            int s = _gec;
            float z = _z;
            float t = Mathf.Clamp01(z / 0.42f), u = t * t * (3f - 2f * t);
            if (_eski != null)
            {
                if (s < 5)
                {
                    bool yatay = s <= 2;
                    float dir = s == 1 || s == 3 ? 1f : -1f;
                    float d = (yatay ? _eski.Boy.x : _eski.Boy.y) * 0.5f * u * dir;
                    _eski.Poz(1f - u * u, 1f, yatay ? d : 0f, yatay ? 0f : d, dir * 4f * Mathf.Sin(t * Mathf.PI));
                    _eski.Im.rectTransform.localScale = new Vector3(yatay ? 1f - u : 1f, yatay ? 1f : 1f - u, 1f);
                    if (s == 4 && _kat.TryGetValue("kristal", out var kr))
                    {
                        float b = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 0.64f, z));
                        kr.Poz(b, 0.75f + 0.25f * b + 0.09f * Mathf.Sin(Mathf.PI * b));
                    }
                }
                else
                {
                    float b = Mathf.Clamp01(z / 0.2f), q = Mathf.InverseLerp(0.10f, 0.92f, z);
                    _eski.Poz(1f - b * b, 1f + 0.14f * b);
                    CanliPoz(b, -122f * (1f - b) + 52f * Mathf.Sin(q * Mathf.PI));
                    if (_kat.TryGetValue("su", out var su)) su.Poz(b, 0.5f + 0.5f * b);
                    Patla(q * 0.78f);
                }
            }
            if (_kat.TryGetValue("inci" + (s - 1), out var inci)) inci.Poz(1f, 1f + 0.22f * Mathf.Sin(t * Mathf.PI));
            if (z >= _sure)
            {
                _gec = 0;
                Ciz(s);
                if (s == 5 && _cr != null) _cr.Hold("raised", "laugh");
                _idle = 0f;
                Bitti?.Invoke(s);
            }
        }

        /// <summary>Yakalama: geçişi belirli bir ana sar.</summary>
        public bool Animating => _gec != 0;
    }
}
