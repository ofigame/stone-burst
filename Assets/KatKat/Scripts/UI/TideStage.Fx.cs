using System;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Home Tide efektleri (ChatGPT "Timing_60Hz.csv", "Rescue_beats.csv"): yüklü grup ışıması, bağlantı ışığı ve rayına su izi,
    /// dikişten sütuna koşan kıvılcım, patlama halkası (8 kare), sütun akıntısı (10 kare döngü, alttan üste açılır), alt
    /// kıvrımlar, yüzeyde sıçrama tacı, köpük ve damlalar, taş ve kasa kırılışı.
    /// </summary>
    public sealed partial class TideStage
    {
        // ---- Yüklü gruplar ve bağlantılar --------------------------------------------------------------------------------------
        private readonly List<(Image img, int cell, char kind)> _glows = new List<(Image, int, char)>();
        private readonly List<(Image img, Vector2 at, bool vertical)> _links = new List<(Image, Vector2, bool)>();
        private readonly List<Image> _trail = new List<Image>();
        private readonly List<(Image img, int cell)> _shines = new List<(Image, int)>();
        private bool _linked, _anyCharged;
        private int _chargedCount;
        private Vector2 _trailFrom;

        private static Color GlowTint(char k) => k switch
        {
            'C' => GlassArt.Hex(0xFF9A80),
            'P' => GlassArt.Hex(0xD9A0FF),
            'Q' => GlassArt.Hex(0x9BFFF6),
            _ => Color.white,
        };

        private static string GlowSprite(char k) => k == 'B' || k == 'P' || k == 'Q' ? "Fx/GlowBlue" : "Fx/GlowAmber";

        private void ClearChargeFx()
        {
            foreach (var g in _glows) Kill(g.img);
            _glows.Clear();
            foreach (var s in _shines) Kill(s.img);
            _shines.Clear();
            foreach (var l in _links) Kill(l.img);
            _links.Clear();
            foreach (var t in _trail) Kill(t);
            _trail.Clear();
            for (int k = 0; k < 4; k++) if (_orbGlow[k]) _orbGlow[k].color = GlassArt.Hex(0x9FF6FF, 0f);
        }

        /// <summary>Durumdan yüklü grupları ve bağlantıları yeniden çizer.</summary>
        private void SyncCharge(bool animate)
        {
            var old = new HashSet<int>();
            foreach (var g in _glows) old.Add(g.cell);
            ClearChargeFx();
            var groups = TideRules.Groups(_st.Board);
            var seams = TideRules.Seams(_st.Board, groups);
            _anyCharged = groups.Count > 0;
            _linked = seams.Count > 0;
            _chargedCount = 0;
            foreach (var g in groups)
                foreach (int c in g)
                {
                    _chargedCount++;
                    char k = _st.Board[c];
                    var img = GlassArt.Pic("Glow", _glowLayer, S(GlowSprite(k)), GlassArt.A(GlowTint(k), 0.9f));
                    img.raycastTarget = false;
                    img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0f, 1f);
                    img.rectTransform.sizeDelta = Vector2.one * 1.8f * P;
                    img.rectTransform.anchoredPosition = CellPos(c);
                    _glows.Add((img, c, k));
                    // Taşın üstünde yumuşak parıltı (yüklü taş içten aydınlanır).
                    var sh = GlassArt.Pic("Shine", _shineLayer, GlassArt.Glow(), GlassArt.A(Color.Lerp(GlowTint(k), Color.white, 0.6f), 0.2f));
                    sh.raycastTarget = false;
                    sh.rectTransform.anchorMin = sh.rectTransform.anchorMax = new Vector2(0f, 1f);
                    sh.rectTransform.sizeDelta = Vector2.one * 1.05f * P;
                    sh.rectTransform.anchoredPosition = CellPos(c);
                    _shines.Add((sh, c));
                    if (animate && !old.Contains(c))
                    {
                        var rt = img.rectTransform;
                        T(0f, 0.3f, p => { float s = Mathf.LerpUnclamped(0.5f, 1f, GlassArt.EP(p)); rt.localScale = new Vector3(s, s, 1f); });
                        Sparkle(CellPos(c));
                    }
                }
            float topY = float.MaxValue;
            foreach (var (a, b) in seams)
            {
                bool vertical = TideRules.X(a) == TideRules.X(b); // üst-alt komşu: dikiş yatay çizgi
                var at = (CellPos(a) + CellPos(b)) * 0.5f;
                var img = GlassArt.Pic("Link", _linkLayer, S("Fx/Link"), Color.white);
                img.raycastTarget = false;
                img.preserveAspect = false;
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0f, 1f);
                img.rectTransform.sizeDelta = new Vector2(1.4f * P, 1.0f * P);
                img.rectTransform.anchoredPosition = at;
                img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, vertical ? 0f : 90f);
                _links.Add((img, at, vertical));
                float y = -at.y;
                if (y < topY) { topY = y; _trailFrom = at; }
            }
            if (_linked)
            {
                // Bağlı grupların en üst noktası (dikişin üstündeki grup tepesi).
                float minRow = float.MaxValue;
                foreach (var g in groups)
                    foreach (int c in g)
                    {
                        bool touches = false;
                        foreach (var (a, b) in seams) if (a == c || b == c) touches = true;
                        if (!touches) continue;
                    }
                foreach (var g in groups)
                {
                    bool inLink = false;
                    foreach (var (a, b) in seams) if (g.Contains(a) || g.Contains(b)) inLink = true;
                    if (!inLink) continue;
                    foreach (int c in g)
                    {
                        float ry = RowY(TideRules.Y(c));
                        if (ry < minRow) { minRow = ry; _trailFrom = new Vector2(ColX(TideRules.X(c)), -(ry - 0.5f * P)); }
                    }
                }
                for (int k = 0; k < 34; k++)
                {
                    var d = GlassArt.Pic("Trail", _fx, S("Fx/Bubble"), GlassArt.A(Color.white, 0.9f));
                    d.raycastTarget = false;
                    d.rectTransform.anchorMin = d.rectTransform.anchorMax = new Vector2(0f, 1f);
                    float s = 14f + (k % 4) * 4f;
                    d.rectTransform.sizeDelta = new Vector2(s, s);
                    _trail.Add(d);
                }
            }
        }

        /// <summary>Yük ışıkları nefes alır (1 s), bağlantı ışığı dikiş boyunca kayar (533 ms), su izi rayına akar.</summary>
        private void AmbientCharge(float t)
        {
            foreach (var (img, cell, k) in _glows)
            {
                if (!img) continue;
                float a = 0.62f + 0.3f * Mathf.Sin(t * Mathf.PI * 2f + cell * 0.4f);
                img.color = GlassArt.A(GlowTint(k), a);
                var v = _sv[cell];
                if (v != null && v.Body && !_busy) v.Body.localScale = Vector3.one * (1f + 0.025f * Mathf.Sin(t * Mathf.PI * 2f + cell * 0.4f));
            }
            foreach (var (img, cell) in _shines)
            {
                if (!img) continue;
                var c = img.color;
                c.a = 0.16f + 0.14f * Mathf.Sin(t * Mathf.PI * 2f + cell * 0.4f);
                img.color = c;
            }
            for (int n = 0; n < _links.Count; n++)
            {
                var (img, at, vertical) = _links[n];
                if (!img) continue;
                float ph = Mathf.Repeat(t / 0.533f + n * 0.3f, 1f);
                float off = (ph - 0.5f) * 0.5f * P;
                img.rectTransform.anchoredPosition = at + (vertical ? new Vector2(off, 0f) : new Vector2(0f, off));
                img.color = GlassArt.A(Color.white, 0.55f + 0.45f * Mathf.Sin(ph * Mathf.PI));
            }
            bool trailOn = _linked && !_busy && !_over && _handle != null && _handle.gameObject.activeSelf;
            if (_trail.Count > 0)
            {
                var a = _trailFrom;
                var b = new Vector2(_handle ? _handle.anchoredPosition.x : 540f, -(RailY + 54f));
                for (int k = 0; k < _trail.Count; k++)
                {
                    var d = _trail[k];
                    if (!d) continue;
                    d.enabled = trailOn;
                    if (!trailOn) continue;
                    float u = Mathf.Repeat(k / (float)_trail.Count + t * 0.45f, 1f);
                    var pos = Vector2.Lerp(a, b, u);
                    pos.x += Mathf.Sin(u * Mathf.PI * 3f + t * 2.2f) * 0.22f * P * Mathf.Sin(u * Mathf.PI);
                    d.rectTransform.anchoredPosition = pos;
                    d.color = GlassArt.A(Color.white, 0.85f * Mathf.Sin(u * Mathf.PI));
                }
            }
            // Dördüncü bırakış sırası: son göstergenin ışığı açılır.
            if (_orbGlow[3] != null)
            {
                bool open = _st != null && TideRules.IsFourth(_st) && !_busy && !_over;
                float ga = open ? (_linked ? 0.75f : 0.4f) + 0.25f * Mathf.Sin(t * 5f) : 0f;
                _orbGlow[3].color = GlassArt.Hex(0x9FF6FF, ga);
                _orbRims[3].color = open ? GlassArt.Hex(0xE9FFFF, 1f) : GlassArt.Hex(0x7FCFCB, 0.9f);
            }
            if (_anyCharged && !_busy && _rng.Next(18) == 0 && _glows.Count > 0)
            {
                var g = _glows[_rng.Next(_glows.Count)];
                if (g.img) Sparkle(CellPos(g.cell) + new Vector2((R01() - 0.5f) * P, (R01() - 0.2f) * P));
            }
        }

        // ---- Kırılış ---------------------------------------------------------------------------------------------------------------
        private void Shatter(int cell, char was)
        {
            var v = _sv[cell];
            _sv[cell] = null;
            if (v == null) return;
            if (TideRules.IsCrate(v.Kind)) { CrateBreak(v); return; }
            var rt = v.Rt;
            rt.SetParent(_fx, true);
            var cg = rt.gameObject.AddComponent<CanvasGroup>();
            var body = v.Body;
            var y0 = rt.anchoredPosition;
            T(0f, 0.076f, p =>
            {
                float s = Mathf.Lerp(1f, 1.12f, GlassArt.EO(p));
                body.localScale = new Vector3(s, s, 1f);
                rt.anchoredPosition = y0 + new Vector2(0f, 8f * GlassArt.EO(p));
            }, () => T(0f, 0.06f, p =>
            {
                float s = Mathf.Lerp(1.12f, 0.2f, GlassArt.EI(p));
                body.localScale = new Vector3(s, s, 1f);
                cg.alpha = 1f - p;
            }, () => Kill(rt)));
            var col = GlassArt.Ink(was);
            Flash(y0, col, 1.5f * P, 0.22f);
            // Dört taş parçası (ChatGPT: kırılan taş başına 4 parça) + iki su damlası.
            for (int k = 0; k < 4; k++)
            {
                var chip = GlassArt.Pic("Shard", _fx, GlassArt.Sheet("FX_StoneShard"), Color.Lerp(col, Color.white, 0.12f));
                chip.raycastTarget = false;
                var c = chip.rectTransform;
                c.anchorMin = c.anchorMax = new Vector2(0f, 1f);
                float size = Mathf.Lerp(0.1f, 0.2f, R01()) * P;
                c.sizeDelta = new Vector2(size * 0.88f, size);
                c.anchoredPosition = y0;
                c.localScale = Vector3.zero;
                float ang = (k / 4f + R01() * 0.2f) * Mathf.PI * 2f;
                float dist = Mathf.Lerp(0.35f, 0.75f, R01()) * P;
                float spin = (R01() - 0.5f) * 600f;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                T(0.07f, 0.34f, p =>
                {
                    float e = GlassArt.EO(p);
                    c.anchoredPosition = y0 + dir * dist * e + new Vector2(0f, -0.35f * P * p * p);
                    c.localScale = Vector3.one;
                    c.localRotation = Quaternion.Euler(0, 0, spin * p);
                    chip.color = GlassArt.A(chip.color, 1f - p * p);
                }, () => Kill(chip));
            }
            Drops(y0, 2, 0.5f);
        }

        private void CrateHit(int cell, char was, char now)
        {
            var v = _sv[cell];
            if (v == null) return;
            Sound?.Invoke("stone-break", -4f, 0.9f);
            if (now == '.') { Shatter(cell, was); return; }
            // Çelik ezilir.
            v.Kind = now;
            v.Face.color = GlassArt.Hex(0xC9C9C9);
            var body = v.Body;
            T(0f, 0.2f, p => body.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(p * Mathf.PI * 3f) * 8f * (1f - p) - 4f * p));
            Splinters(v.Rt.anchoredPosition, GlassArt.Hex(0x9AA6AD), 4);
        }

        private void CrateBreak(StoneView v)
        {
            var rt = v.Rt;
            rt.SetParent(_fx, true);
            var cg = rt.gameObject.AddComponent<CanvasGroup>();
            var at = rt.anchoredPosition;
            T(0f, 0.18f, p =>
            {
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 1.25f, p);
                rt.localRotation = Quaternion.Euler(0f, 0f, 12f * p);
                cg.alpha = 1f - p;
            }, () => Kill(rt));
            Splinters(at, v.Kind == 'W' ? GlassArt.Hex(0xC08A55) : GlassArt.Hex(0x9AA6AD), 8);
            Flash(at, GlassArt.Hex(0xFFE2B0), 1.4f * P, 0.2f);
        }

        /// <summary>Tahta kıymıkları: dışa savrulur, döner, düşer.</summary>
        private void Splinters(Vector2 at, Color col, int n)
        {
            for (int k = 0; k < n; k++)
            {
                var s = GlassArt.Box("Splinter", _fx, col, 3f);
                s.raycastTarget = false;
                var c = s.rectTransform;
                c.anchorMin = c.anchorMax = new Vector2(0f, 1f);
                c.sizeDelta = new Vector2(Mathf.Lerp(0.18f, 0.36f, R01()) * P, Mathf.Lerp(0.05f, 0.09f, R01()) * P);
                c.anchoredPosition = at;
                float ang = (k / (float)n + R01() * 0.15f) * Mathf.PI * 2f;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) + 0.6f);
                float dist = Mathf.Lerp(0.5f, 1.1f, R01()) * P;
                float spin = (R01() - 0.5f) * 900f;
                T(0f, 0.48f, p =>
                {
                    c.anchoredPosition = at + dir * dist * GlassArt.EO(p) + new Vector2(0f, -1.1f * P * p * p);
                    c.localRotation = Quaternion.Euler(0f, 0f, spin * p);
                    s.color = GlassArt.A(col, 1f - p * p);
                }, () => Kill(s));
            }
        }

        // ---- Akıntı --------------------------------------------------------------------------------------------------------------
        private sealed class CurrentView
        {
            public RectTransform Mask;
            public CanvasGroup Cg;
            public string Tag;
            public readonly List<Image> Strips = new List<Image>();
        }

        private int _currentSeq;

        private void KillCurrent(CurrentView cv)
        {
            if (cv == null) return;
            KillTweens(cv.Tag);
            if (cv.Mask) Kill(cv.Mask.gameObject);
        }

        private CurrentView BuildCurrent(int col, float alpha, bool revealed)
        {
            var cv = new CurrentView { Tag = "current" + (++_currentSeq) };
            float bottom = PY + 0.25f * P, top = WaterY - 8f;
            float len = bottom - top;
            float w = 1.36f * P, fh = w * 10f;
            cv.Mask = UiFactory.Rect("Current", _fx);
            cv.Mask.anchorMin = cv.Mask.anchorMax = new Vector2(0f, 1f);
            cv.Mask.pivot = new Vector2(0.5f, 0f);
            cv.Mask.anchoredPosition = new Vector2(ColX(col), -bottom);
            cv.Mask.sizeDelta = new Vector2(w, revealed ? len : 0f);
            cv.Mask.gameObject.AddComponent<RectMask2D>();
            cv.Cg = cv.Mask.gameObject.AddComponent<CanvasGroup>();
            cv.Cg.alpha = alpha;
            for (float y = 0f; y < len + fh; y += fh - 2f)
            {
                var img = GlassArt.Pic("Strip", cv.Mask, S("Water/Current_00"), Color.white);
                img.raycastTarget = false;
                img.preserveAspect = false;
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                img.rectTransform.pivot = new Vector2(0.5f, 0f);
                img.rectTransform.sizeDelta = new Vector2(w, fh);
                img.rectTransform.anchoredPosition = new Vector2(0f, y);
                cv.Strips.Add(img);
            }
            float t0 = _now;
            // 10 kare, 50 ms, döngü (yaşadığı sürece).
            T(0f, 60f, p =>
            {
                int f = (int)((_now - t0) / 0.05f) % 10;
                var spr = S("Water/Current_0" + f);
                foreach (var s in cv.Strips) if (s && s.sprite != spr) s.sprite = spr;
            }, null, cv.Tag);
            return cv;
        }

        /// <summary>Kurtarma yüzüşünde hafif akan su yolu.</summary>
        private CurrentView CurrentStrip(int col, float alpha)
        {
            var cv = BuildCurrent(col, 0f, true);
            var cg = cv.Cg;
            T(0f, 0.15f, p => { if (cg) cg.alpha = alpha * p; });
            return cv;
        }

        /// <summary>Rescue_beats: 14–28 alttan yüzeye açılır, 14–44 döngü, 16–35 / 19–38 kıvrımlar, 28–52 taç sıçrama, köpük, 12 damla,
        /// 44–50 söner. Akıntının geçtiği taş ve kasalar açılış çizgisi ulaşınca kırılır.</summary>
        private void Current(int col, TideWave w0, List<(int cell, char was, char now)> crates)
        {
            var cv = BuildCurrent(col, 1f, false);
            float bottom = PY + 0.25f * P, top = WaterY - 8f, len = bottom - top;
            float reveal = 14 * Tk;
            T(Tk, reveal, p => { if (cv.Mask) cv.Mask.sizeDelta = new Vector2(cv.Mask.sizeDelta.x, len * GlassArt.ES(p)); });
            Sound?.Invoke("water-splash", -3f, 1f);
            Sound?.Invoke("rocket-sweep", -4f, 0.7f);
            Haptic?.Invoke(2);
            foreach (int cell in w0.Current)
            {
                float dist = bottom - RowY(TideRules.Y(cell));
                int c = cell;
                char was = KindOf(w0, cell);
                After(Tk + reveal * Mathf.Clamp01(dist / len), () => Shatter(c, was));
            }
            foreach (var cr in crates)
            {
                float dist = bottom - RowY(TideRules.Y(cr.cell));
                var cc = cr;
                After(Tk + reveal * Mathf.Clamp01(dist / len), () => CrateHit(cc.cell, cc.was, cc.now));
            }
            // Alt kıvrımlar (sol, sağ).
            var baseAt = new Vector2(ColX(col), -(BT + H * P + 0.1f * P));
            for (int s = 0; s < 2; s++)
            {
                var curl = GlassArt.Pic("Curl", _fx, S("Fx/Curl"), Color.white);
                curl.raycastTarget = false;
                var rt = curl.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                float size = (s == 0 ? 0.62f : 0.72f) * P * 2.2f;
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = baseAt + new Vector2((s == 0 ? -0.55f : 0.55f) * P, 0.1f * P);
                rt.localScale = new Vector3(s == 0 ? 1f : -1f, 1f, 1f);
                curl.color = GlassArt.A(Color.white, 0f);
                float d0 = (s == 0 ? 3 : 6) * Tk;
                T(d0, 19 * Tk, p =>
                {
                    rt.localRotation = Quaternion.Euler(0f, 0f, (s == 0 ? 40f : -40f) * p);
                    float k = Mathf.Lerp(0.7f, 1.15f, GlassArt.EO(p));
                    rt.localScale = new Vector3(s == 0 ? k : -k, k, 1f);
                    curl.color = GlassArt.A(Color.white, Mathf.Sin(p * Mathf.PI));
                }, () => Kill(curl));
            }
            // Yüzeyde taç sıçrama, köpük, damlalar.
            var crown = new Vector2(ColX(col), -(WaterY + 24f));
            After(15 * Tk, () =>
            {
                Flipbook("Water/Splash_", new[] { 2, 2, 2, 3, 3, 3, 4, 5 }, crown, new Vector2(2.9f, 2.9f) * P, 0f, _fx, true);
                Foam(crown, 5, 1f);
                Drops(crown, 12, 1.2f);
                Sound?.Invoke("water-splash", 2f, 0.8f);
            });
            T(31 * Tk, 8 * Tk, p => { if (cv.Cg) cv.Cg.alpha = 1f - p; }, () => KillCurrent(cv));
        }

        // ---- Parçacıklar ------------------------------------------------------------------------------------------------------------
        /// <summary>Kare dizisi (kare süreleri 60 Hz tik). Taban pivotlu ise y konumu tabandır.</summary>
        private void Flipbook(string prefix, int[] holds, Vector2 at, Vector2 size, float delay, RectTransform layer, bool pivotBase = false)
        {
            var img = GlassArt.Pic("Flip", layer, S(prefix + "00"), Color.white);
            img.raycastTarget = false;
            img.preserveAspect = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, pivotBase ? 0.12f : 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = at;
            img.enabled = delay <= 0f;
            int total = 0;
            foreach (int h in holds) total += h;
            T(delay, total * Tk, p =>
            {
                img.enabled = true;
                int tick = (int)(p * total);
                int f = 0, acc = 0;
                for (; f < holds.Length - 1; f++) { acc += holds[f]; if (tick < acc) break; }
                var s = S(prefix + "0" + f);
                if (img.sprite != s) img.sprite = s;
                if (p > 0.85f) img.color = GlassArt.A(Color.white, (1f - p) / 0.15f);
            }, () => Kill(img));
        }

        private void Bubble(Vector2 at, float rise, float size, float dur, RectTransform layer)
        {
            var b = GlassArt.Pic("Bubble", layer, S("Fx/Bubble"), GlassArt.A(Color.white, 0f));
            b.raycastTarget = false;
            var rt = b.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = at;
            float wob = R01() * 6f;
            T(0f, dur, p =>
            {
                rt.anchoredPosition = at + new Vector2(Mathf.Sin(p * 9f + wob) * 0.06f * P, rise * GlassArt.EO(p));
                b.color = GlassArt.A(Color.white, p < 0.15f ? p / 0.15f : 1f - (p - 0.15f) / 0.85f);
            }, () => Kill(b));
        }

        private void Foam(Vector2 at, int n, float scale)
        {
            for (int k = 0; k < n; k++)
            {
                var f = GlassArt.Pic("Foam", _fx, S("Fx/Foam"), Color.white);
                f.raycastTarget = false;
                var rt = f.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                float size = Mathf.Lerp(0.29f, 0.6f, R01()) * P * 1.8f * scale;
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = at;
                var dir = new Vector2((R01() - 0.5f) * 2f, R01() * 0.6f);
                float spread = 0.65f * P * scale;
                T(0f, 22 * Tk, p =>
                {
                    rt.anchoredPosition = at + dir * spread * GlassArt.EO(p);
                    rt.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.1f, p);
                    f.color = GlassArt.A(Color.white, 1f - p);
                }, () => Kill(f));
            }
        }

        /// <summary>Damlalar: balistik yay (0.65p), 22 tik.</summary>
        private void Drops(Vector2 at, int n, float scale)
        {
            for (int k = 0; k < n; k++)
            {
                var d = GlassArt.Pic("Drop", _fx, S("Fx/Drop"), Color.white);
                d.raycastTarget = false;
                var rt = d.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                float size = Mathf.Lerp(0.08f, 0.18f, R01()) * P * 1.7f;
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = at;
                float vx = (R01() - 0.5f) * 2.2f * P * scale, vy = Mathf.Lerp(0.9f, 1.8f, R01()) * P * scale;
                T(0f, 22 * Tk, p =>
                {
                    rt.anchoredPosition = at + new Vector2(vx * p, vy * p - 2.2f * P * scale * p * p);
                    rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(vy - 4.4f * P * scale * p, vx) * Mathf.Rad2Deg - 90f);
                    d.color = GlassArt.A(Color.white, 1f - p * p);
                }, () => Kill(d));
            }
        }

        private void Sparkle(Vector2 at)
        {
            var sp = GlassArt.Pic("Sparkle", _fx, GlassArt.Sheet("FX_GlassSparkle"), GlassArt.Hex(0xFFF1B8));
            sp.raycastTarget = false;
            var rt = sp.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.anchoredPosition = at;
            float size = 26f + R01() * 18f;
            rt.sizeDelta = new Vector2(size * 0.7f, size);
            rt.localScale = Vector3.zero;
            T(R01() * 0.08f, 0.32f, p =>
            {
                float s = p < 0.3f ? Mathf.Lerp(0.4f, 1f, p / 0.3f) : Mathf.Lerp(1f, 0f, (p - 0.3f) / 0.7f);
                rt.localScale = new Vector3(s, s, 1f);
            }, () => Kill(sp));
        }

        private void SparkRun(Vector2 from, Vector2 to, float delay, float dur)
        {
            var sp = GlassArt.Pic("Spark", _fx, S("Fx/Spark"), Color.white);
            sp.raycastTarget = false;
            var rt = sp.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.sizeDelta = Vector2.one * 0.9f * P;
            rt.anchoredPosition = from;
            sp.enabled = false;
            T(delay, dur, p =>
            {
                sp.enabled = true;
                rt.anchoredPosition = Vector2.Lerp(from, to, GlassArt.ES(p));
                rt.localRotation = Quaternion.Euler(0f, 0f, p * 90f);
                float s = 0.7f + 0.5f * Mathf.Sin(p * Mathf.PI);
                rt.localScale = new Vector3(s, s, 1f);
            }, () => Kill(sp));
        }

        private void Flash(Vector2 at, Color col, float size, float dur)
        {
            var g = GlassArt.Pic("Flash", _fx, GlassArt.Glow(), GlassArt.A(Color.Lerp(col, Color.white, 0.5f), 0.9f));
            g.raycastTarget = false;
            var rt = g.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(size, size);
            T(0f, dur, p =>
            {
                float s = Mathf.Lerp(0.6f, 1.2f, GlassArt.EO(p));
                rt.localScale = new Vector3(s, s, 1f);
                g.color = GlassArt.A(g.color, 0.9f * (1f - p));
            }, () => Kill(g));
        }

        /// <summary>Tahta ölçeği 1 → tepe → 1 (220 ms).</summary>
        private void Punch(float dur, float peak)
        {
            var b = _board;
            T(0f, dur, p => { float s = 1f + (peak - 1f) * Mathf.Sin(p * Mathf.PI); b.localScale = new Vector3(s, s, 1f); }, () => b.localScale = Vector3.one);
        }

        private void Shake(RectTransform target, float amp, float dur)
        {
            if (!target) return;
            var basePos = target.anchoredPosition;
            T(0f, dur, p => target.anchoredPosition = basePos + new Vector2(Mathf.Sin(p * 60f), Mathf.Cos(p * 47f)) * amp * (1f - p),
                () => target.anchoredPosition = basePos, "shake");
        }
    }
}
