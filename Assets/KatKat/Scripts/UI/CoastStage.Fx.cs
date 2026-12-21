using System;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// Kıyı Hazineleri efektleri. Yormayan ama etkili: normal üçlüde taş başına 4 parça + 2 damla, tam ekran flaş yok; güçlü ışık yalnız
    /// özel güçte ve kurtarmada. Görev ikonları hücreden panele uçar; yavru kabarcıkla anneye yükselir; zaferde kalan hamleler dalgaya döner.
    /// </summary>
    public sealed partial class CoastStage
    {
        // ---- Parçacıklar -------------------------------------------------------------------------------------------------------------
        private void Shards(Vector2 at, int color, int n, int drops)
        {
            char c = CoastRules.Colors[Mathf.Clamp(color, 0, 4)];
            for (int k = 0; k < n; k++)
            {
                var img = UiFactory.Image("Shard", _fx, S("FX/" + c + "_Shard_" + (1 + (k % 3))), Color.white);
                img.raycastTarget = false;
                img.preserveAspect = true;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                float sz = P * (0.34f + 0.12f * R01());
                rt.sizeDelta = new Vector2(sz, sz);
                rt.anchoredPosition = at;
                float ang = (k + 0.5f) / n * Mathf.PI * 2f + (R01() - 0.5f) * 0.9f;
                var v = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) * 0.8f + 0.55f) * P * (1.5f + R01() * 0.9f);
                float spin = (R01() - 0.5f) * 540f, dur = 0.42f + R01() * 0.12f;
                T(0f, dur, p =>
                {
                    if (!rt) return;
                    float tt = p * dur;
                    rt.anchoredPosition = at + v * tt + new Vector2(0f, -0.5f * 9f * P * tt * tt);
                    rt.localRotation = Quaternion.Euler(0f, 0f, spin * tt);
                    float s = 1f - 0.5f * p;
                    rt.localScale = new Vector3(s, s, 1f);
                    img.color = GlassArt.A(Color.white, p < 0.6f ? 1f : 1f - (p - 0.6f) / 0.4f);
                }, () => Kill(rt.gameObject));
            }
            for (int k = 0; k < drops; k++)
            {
                var img = UiFactory.Image("Drop", _fx, S("FX/Drop"), GlassArt.A(Color.white, 0.9f));
                img.raycastTarget = false;
                img.preserveAspect = true;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                float sz = P * 0.24f;
                rt.sizeDelta = new Vector2(sz, sz);
                rt.anchoredPosition = at;
                var v = new Vector2((R01() - 0.5f) * 2.4f, 1.4f + R01()) * P;
                T(0f, 0.5f, p =>
                {
                    if (!rt) return;
                    float tt = p * 0.5f;
                    rt.anchoredPosition = at + v * tt + new Vector2(0f, -0.5f * 10f * P * tt * tt);
                    img.color = GlassArt.A(Color.white, 0.9f * (1f - p));
                }, () => Kill(rt.gameObject));
            }
        }

        private Image FxPic(string art, Vector2 at, float size, Color c, RectTransform layer = null)
        {
            var img = UiFactory.Image("Fx", layer ?? _fx, S(art), c);
            img.raycastTarget = false;
            img.preserveAspect = true;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = at;
            return img;
        }

        private void Flash(Vector2 at, Color c, float size, float dur)
        {
            var img = FxPic("FX/Light", at, size, GlassArt.A(c, 0f));
            var rt = img.rectTransform;
            T(0f, dur, p => { if (rt) { img.color = GlassArt.A(c, 0.85f * Mathf.Sin(p * Mathf.PI)); float s = 0.7f + 0.5f * p; rt.localScale = new Vector3(s, s, 1f); } }, () => Kill(rt.gameObject));
        }

        private void Sparkle(Vector2 at, float size = 0f, float delay = 0f)
        {
            float sz = size > 0f ? size : P * 0.6f;
            var img = FxPic("FX/Spark", at, sz, GlassArt.A(Color.white, 0f));
            var rt = img.rectTransform;
            T(delay, 0.45f, p => { if (rt) { img.color = GlassArt.A(Color.white, Mathf.Sin(p * Mathf.PI)); rt.localRotation = Quaternion.Euler(0f, 0f, p * 90f); float s = 0.5f + 0.7f * p; rt.localScale = new Vector3(s, s, 1f); } }, () => Kill(rt.gameObject));
        }

        private void FoamPuff(Vector2 at, float size)
        {
            var img = FxPic("FX/Foam", at, size, GlassArt.A(Color.white, 0f));
            var rt = img.rectTransform;
            T(0f, 0.45f, p => { if (rt) { img.color = GlassArt.A(Color.white, 0.85f * Mathf.Sin(p * Mathf.PI)); float s = 0.6f + 0.6f * p; rt.localScale = new Vector3(s, s, 1f); } }, () => Kill(rt.gameObject));
        }

        // ---- Özel güçler ------------------------------------------------------------------------------------------------------------------
        private void Blast(CoastRules.Blast b)
        {
            var at = Pos(b.Cell);
            string combo = b.Combo;
            if (combo == "inci_ucus" || (b.Spec == CoastRules.Pearl && b.Target >= 0))
            {
                if (b.Target >= 0) PearlFlight(at, Pos(b.Target));
                if (b.Spec == CoastRules.Pearl) Ring(at, 1.6f * P);
                return;
            }
            if (combo == "girdap2" || combo == "dev_girdap2" || combo == "buyuk_gelgit2")
            {
                foreach (int c in b.Cells) FoamPuff(Pos(c), 1.1f * P);
                Sound?.Invoke("water-splash", 3f, 0.55f);
                return;
            }
            if (combo == "cekic")
            {
                var h = FxPic("Helpers/Hammer", at + new Vector2(0.4f * P, 0.6f * P), 1.1f * P, Color.white);
                var hrt = h.rectTransform;
                T(0f, 0.22f, p => { if (hrt) hrt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(40f, -30f, GlassArt.EI(p))); }, () => { Kill(hrt.gameObject); FoamPuff(at, 1.4f * P); });
                Sound?.Invoke("crate-armor", 0f, 0.9f);
                Haptic?.Invoke(1);
                return;
            }
            int spec = b.Spec;
            if (spec == CoastRules.WaveH || combo == "dalga" || (combo != null && combo.StartsWith("iz_suren"))) { WaveSweep(at, true, b.Cells); return; }
            if (spec == CoastRules.WaveV) { WaveSweep(at, false, b.Cells); return; }
            if (combo == "capraz_akinti") { WaveSweep(at, true, b.Cells); WaveSweep(at, false, b.Cells); return; }
            if (combo == "firtina") { foreach (var dy in new[] { -1f, 0f, 1f }) WaveSweep(at + new Vector2(0f, dy * P), true, null); WhirlFx(at, 2.4f); return; }
            if (spec == CoastRules.Whirl || combo == "girdap" || combo == "derin_dalis") { WhirlFx(at, 1.8f); return; }
            if (combo == "dev_girdap") { WhirlFx(at, 3.2f); Haptic?.Invoke(2); return; }
            if (spec == CoastRules.Tide || combo == "buyuk_gelgit") { TideFx(at, b.Cells); return; }
            if (combo == "inci_yagmuru") { Ring(at, 2.2f * P); return; }
            // Bilinmeyen alan: hücrelerde hafif ışık.
            if (b.Cells != null) foreach (int c in b.Cells) Flash(Pos(c), GlassArt.Hex(0xBFF8FF), 1.2f * P, 0.25f);
        }

        private void WaveSweep(Vector2 at, bool horizontal, List<int> cells)
        {
            Sound?.Invoke("rocket-sweep", 0f, 0.8f);
            Haptic?.Invoke(1);
            float span = horizontal ? _st.W * P : _st.H * P;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                var img = FxPic(horizontal ? "Powers/Dalga_H" : "Powers/Dalga_V", at, 1.1f * P, Color.white);
                var rt = img.rectTransform;
                if (horizontal && dir < 0) rt.localScale = new Vector3(-1f, 1f, 1f);
                if (!horizontal && dir > 0) rt.localScale = new Vector3(1f, -1f, 1f);
                var to = at + (horizontal ? new Vector2(dir * span, 0f) : new Vector2(0f, dir * span));
                var sc = rt.localScale;
                T(0f, 0.34f, p =>
                {
                    if (!rt) return;
                    rt.anchoredPosition = Vector2.Lerp(at, to, GlassArt.EI(p));
                    img.color = GlassArt.A(Color.white, p < 0.75f ? 1f : (1f - p) / 0.25f);
                }, () => Kill(rt.gameObject));
            }
            // Izgarada ince ışık şeridi.
            var band = UiFactory.Image("Band", _fx, S("FX/Light"), GlassArt.A(GlassArt.Hex(0xBFF8FF), 0f));
            band.raycastTarget = false;
            band.preserveAspect = false;
            var brt = band.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(0f, 1f);
            brt.anchoredPosition = horizontal ? new Vector2(BX + _st.W * P / 2f, at.y) : new Vector2(at.x, -(BY + _st.H * P / 2f));
            brt.sizeDelta = horizontal ? new Vector2(_st.W * P, 0.9f * P) : new Vector2(0.9f * P, _st.H * P);
            T(0f, 0.36f, p => { if (band) band.color = GlassArt.A(GlassArt.Hex(0xBFF8FF), 0.55f * Mathf.Sin(p * Mathf.PI)); }, () => Kill(brt.gameObject));
        }

        private void WhirlFx(Vector2 at, float scale)
        {
            Sound?.Invoke("bomb-blast", 0f, 0.75f);
            Haptic?.Invoke(1);
            var img = FxPic("Powers/Girdap", at, P, Color.white);
            var rt = img.rectTransform;
            T(0f, 0.42f, p =>
            {
                if (!rt) return;
                float s = Mathf.Lerp(1f, scale, GlassArt.EO(p));
                rt.localScale = new Vector3(s, s, 1f);
                rt.localRotation = Quaternion.Euler(0f, 0f, -p * 540f);
                img.color = GlassArt.A(Color.white, p < 0.6f ? 0.95f : 0.95f * (1f - p) / 0.4f);
            }, () => Kill(rt.gameObject));
            Ring(at, scale * P * 1.2f);
        }

        private void Ring(Vector2 at, float size)
        {
            var img = FxPic("FX/Bubble", at, size * 0.4f, GlassArt.A(Color.white, 0f));
            var rt = img.rectTransform;
            T(0f, 0.4f, p => { if (rt) { float s = Mathf.Lerp(0.4f, 2.5f, GlassArt.EO(p)); rt.localScale = new Vector3(s, s, 1f); img.color = GlassArt.A(Color.white, 0.8f * (1f - p)); } }, () => Kill(rt.gameObject));
        }

        private void PearlFlight(Vector2 from, Vector2 to)
        {
            Sound?.Invoke("piece-fly", 0f, 0.8f);
            var img = FxPic("Powers/Inci", from, 0.9f * P, Color.white);
            var rt = img.rectTransform;
            var mid = (from + to) / 2f + new Vector2(0f, 1.6f * P);
            T(0f, 0.32f, p =>
            {
                if (!rt) return;
                float k = GlassArt.ES(p);
                var a = Vector2.Lerp(from, mid, k);
                var b = Vector2.Lerp(mid, to, k);
                rt.anchoredPosition = Vector2.Lerp(a, b, k);
                rt.localRotation = Quaternion.Euler(0f, 0f, p * 360f);
            }, () => { Kill(rt.gameObject); Flash(to, Color.white, 1.4f * P, 0.25f); Sparkle(to); });
        }

        private void TideFx(Vector2 at, List<int> cells)
        {
            Sound?.Invoke("laser-zap", 0f, 0.85f);
            Haptic?.Invoke(2);
            var core = FxPic("Powers/Gelgit", at, 1.1f * P, Color.white);
            var crt = core.rectTransform;
            T(0f, 0.55f, p => { if (crt) { float s = 1f + 0.4f * Mathf.Sin(p * Mathf.PI); crt.localScale = new Vector3(s, s, 1f); crt.localRotation = Quaternion.Euler(0f, 0f, p * 180f); core.color = GlassArt.A(Color.white, p < 0.8f ? 1f : (1f - p) / 0.2f); } }, () => Kill(crt.gameObject));
            if (cells == null) return;
            int k = 0;
            foreach (int c in cells)
            {
                var to = Pos(c);
                float d = 0.04f + 0.015f * (k++ % 20);
                var beam = UiFactory.Image("Beam", _fx, GlassArt.Beam(), GlassArt.A(GlassArt.Hex(0xBFF8FF), 0f));
                beam.raycastTarget = false;
                var brt = beam.rectTransform;
                brt.anchorMin = brt.anchorMax = new Vector2(0f, 1f);
                brt.pivot = new Vector2(0f, 0.5f);
                brt.anchoredPosition = at;
                float len = (to - at).magnitude;
                brt.sizeDelta = new Vector2(len, 0.22f * P);
                brt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(to.y - at.y, to.x - at.x) * Mathf.Rad2Deg);
                T(d, 0.3f, p => { if (beam) beam.color = GlassArt.A(GlassArt.Hex(0xBFF8FF), 0.8f * Mathf.Sin(p * Mathf.PI)); }, () => Kill(brt.gameObject));
                After(d + 0.12f, () => Sparkle(to, 0.5f * P));
            }
        }

        // ---- Engeller -----------------------------------------------------------------------------------------------------------------------
        private void HitFx(CoastHit h)
        {
            var at = Pos(h.Cell);
            int cell = h.Cell;
            if (h.Kind == 'M')
            {
                After(ClearDur * 0.5f, () =>
                {
                    if (_floorViews.TryGetValue(cell, out var fimg) && fimg && h.After <= 0)
                    {
                        var frt = fimg.rectTransform;
                        _floorViews.Remove(cell);
                        T(0f, 0.25f, p => { if (frt) { float s = 1f - 0.5f * p; frt.localScale = new Vector3(s, s, 1f); fimg.color = GlassArt.A(Color.white, 1f - p); } }, () => Kill(frt.gameObject));
                        for (int k = 0; k < 3; k++) Sparkle(at + new Vector2((R01() - 0.5f) * P * 0.6f, (R01() - 0.5f) * P * 0.6f), 0.4f * P, k * 0.05f);
                    }
                });
                return;
            }
            _blockViews.TryGetValue(cell, out var img);
            if (!img) return;
            var rt = img.rectTransform;
            Sound?.Invoke(h.Kind == 'S' ? "crate-armor" : h.Kind == 'D' ? "water-drop" : "crate-armor", 0f, 0.55f);
            if (h.After > 0)
            {
                // Katman iner: sarsılır, görsel bir alt aşamaya döner.
                img.sprite = S(BlockArt(h.Kind, h.After));
                T(0f, 0.2f, p => { if (rt) { float s = 1f + 0.1f * Mathf.Sin(p * Mathf.PI); rt.localScale = new Vector3(s, s, 1f); rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(p * Mathf.PI * 3f) * 5f * (1f - p)); } });
                Chips(at, h.Kind, 3);
                return;
            }
            _blockViews.Remove(cell);
            rt.SetAsLastSibling();
            T(0f, 0.24f, p =>
            {
                if (!rt) return;
                float s = p < 0.3f ? 1f + 0.12f * (p / 0.3f) : Mathf.Lerp(1.12f, 0.3f, (p - 0.3f) / 0.7f);
                rt.localScale = new Vector3(s, s, 1f);
                img.color = GlassArt.A(Color.white, p < 0.3f ? 1f : 1f - (p - 0.3f) / 0.7f);
            }, () => Kill(rt.gameObject));
            Chips(at, h.Kind, 6);
            if (h.Kind == 'N' || h.Kind == 'I' || h.Kind == 'D') FoamPuff(at, 1.2f * P);
            // Kapalı köprü hücresi ağ kalkınca görünür.
            if (_st.Gate[cell] || h.Kind == 'N') After(0.2f, () => RefreshFloor(cell));
        }

        private void Chips(Vector2 at, char kind, int n)
        {
            Color c = kind switch
            {
                'W' => GlassArt.Hex(0xC98A4B), 'S' => GlassArt.Hex(0xB8C4CC), 'N' => GlassArt.Hex(0xD9B77A), 'D' => GlassArt.Hex(0xF2D48A),
                'O' => GlassArt.Hex(0xF7B3A8), 'K' => GlassArt.Hex(0xE7C15A), 'I' => GlassArt.Hex(0xBFF1FF), _ => Color.white,
            };
            for (int k = 0; k < n; k++)
            {
                var img = UiFactory.Image("Chip", _fx, GlassArt.Disc(), c);
                img.raycastTarget = false;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                float sz = P * (0.1f + 0.08f * R01());
                rt.sizeDelta = new Vector2(sz, sz * 0.7f);
                rt.anchoredPosition = at;
                float ang = R01() * Mathf.PI * 2f;
                var v = new Vector2(Mathf.Cos(ang), Mathf.Abs(Mathf.Sin(ang)) + 0.4f) * P * (1.2f + R01());
                T(0f, 0.45f, p =>
                {
                    if (!rt) return;
                    float tt = p * 0.45f;
                    rt.anchoredPosition = at + v * tt + new Vector2(0f, -0.5f * 10f * P * tt * tt);
                    rt.localRotation = Quaternion.Euler(0f, 0f, p * 300f);
                    img.color = GlassArt.A(c, 1f - p);
                }, () => Kill(rt.gameObject));
            }
        }

        private void OpenBridge(CoastWave w)
        {
            Sound?.Invoke("collection-reveal", 0f, 0.9f);
            Haptic?.Invoke(1);
            foreach (int c in w.Gates)
            {
                int cell = c;
                RefreshFloor(cell);
                if (_floorViews.TryGetValue(cell, out var img) && img)
                {
                    var rt = img.rectTransform;
                    rt.localScale = new Vector3(1f, 0.2f, 1f);
                    T(0.03f * Cy(cell), 0.3f, p => { if (rt) rt.localScale = new Vector3(1f, Mathf.LerpUnclamped(0.2f, 1f, GlassArt.EP(p)), 1f); });
                }
                Sparkle(Pos(cell), 0.8f * P, 0.05f * Cy(cell));
            }
            RefreshInlets();
        }

        // ---- Görev uçuşları -----------------------------------------------------------------------------------------------------------------
        private void GoalFlights(CoastWave w)
        {
            // Hücre kaynakları: kırılan taşlar (renk görevleri) ve son katmanı inen engeller.
            var sources = new Dictionary<string, List<Vector2>>();
            void Add(string kind, Vector2 at)
            {
                if (!sources.TryGetValue(kind, out var l)) sources[kind] = l = new List<Vector2>();
                l.Add(at);
            }
            foreach (var r in w.Removed) if (r.Color >= 0) Add(CoastRules.GoalName(CoastRules.Colors[r.Color]), Pos(r.Cell));
            foreach (var h in w.Hits) if (h.After <= 0) Add(CoastRules.GoalName(h.Kind), Pos(h.Cell));
            foreach (var g in w.Goals)
            {
                if (g.kind == "pup" || g.kind == "gate") continue;
                int slot = _goalSlots.FindIndex(s => s.kind == g.kind);
                if (slot < 0) continue;
                for (int k = 0; k < g.n; k++)
                {
                    Vector2 from;
                    if (g.from >= 0) from = Pos(g.from);
                    else if (sources.TryGetValue(g.kind, out var l) && l.Count > 0) { from = l[0]; l.RemoveAt(0); }
                    else from = new Vector2(540f, -(BY + _st.H * P / 2f));
                    FlyToGoal(g.kind, slot, from, ClearDur * 0.4f + k * 0.035f);
                }
            }
        }

        private void FlyToGoal(string kind, int slot, Vector2 from, float delay)
        {
            var s = _goalSlots[slot];
            var target = (Vector2)_fly.InverseTransformPoint(s.icon.rectTransform.position);
            var to = new Vector2(target.x, target.y);
            var img = FxPic(GoalArt(kind), from, kind == "pearl" ? 0.8f * P : 0.7f * P, Color.white, _fly);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            // _fly katmanı sol üst kökenli; InverseTransformPoint pivot (0,1) kökenine göre verir.
            to = new Vector2(target.x, target.y);
            var mid = new Vector2(Mathf.Lerp(from.x, to.x, 0.3f) + (R01() - 0.5f) * 160f, Mathf.Max(from.y, to.y) + 120f);
            rt.localScale = Vector3.zero;
            T(delay, 0.55f, p =>
            {
                if (!rt) return;
                float k = GlassArt.ES(p);
                var a = Vector2.Lerp(from, mid, k);
                var b = Vector2.Lerp(mid, to, k);
                rt.anchoredPosition = Vector2.Lerp(a, b, k);
                float sc = p < 0.15f ? p / 0.15f * 1.1f : Mathf.Lerp(1.1f, 0.75f, (p - 0.15f) / 0.85f);
                rt.localScale = new Vector3(sc, sc, 1f);
            }, () =>
            {
                Kill(rt.gameObject);
                if (_shown.TryGetValue(kind, out int v)) _shown[kind] = Mathf.Max(_st.GoalLeft(kind), v - 1);
                RefreshHud();
                var irt = s.icon.rectTransform;
                T(0f, 0.18f, q => { if (irt) { float sc = 1f + 0.18f * Mathf.Sin(q * Mathf.PI); irt.localScale = new Vector3(sc, sc, 1f); } });
                Sound?.Invoke("goal-tick", 0f, 0.5f);
            });
        }

        // ---- Anne ve yavru --------------------------------------------------------------------------------------------------------------------
        private bool _motherBusy, _pupBusy;
        private int _pupShown;

        private void MotherCheer(float peak)
        {
            if (_mother == null || _motherBusy) return;
            var rt = _mother.rectTransform;
            T(0f, 0.36f, p => { if (rt) { float s = 1f + (peak - 1f) * Mathf.Sin(p * Mathf.PI); rt.localScale = new Vector3(s, s, 1f); } }, () => { if (rt) rt.localScale = Vector3.one; }, "mother");
        }

        /// <summary>Kurtarma: kabarcık yavruyla birlikte sütun ekseninde anneye yükselir, patlar, ikisi sarılır.</summary>
        private void Rescue(int p)
        {
            _pupBusy = true;
            var pup = _lv.Pups[p];
            float ax = pup.Column >= 0 ? BX + (pup.Column + 0.5f) * P : 540f;
            var from = _pupRt.anchoredPosition;
            var mid = D2(ax, (PupY + MotherY) / 2f);
            var to = D2(540f, MotherY + 40f);
            Sound?.Invoke("water-splash", 0f, 0.8f);
            Haptic?.Invoke(2);
            _pupRt.SetParent(_fly, true);
            var rt = _pupRt;
            T(0f, 0.85f, q =>
            {
                if (!rt) return;
                float k = GlassArt.ES(q);
                var a = Vector2.Lerp(from, mid, k);
                var b = Vector2.Lerp(mid, to, k);
                rt.anchoredPosition = Vector2.Lerp(a, b, k);
                float s = Mathf.Lerp(1f, 0.7f, q);
                rt.localScale = new Vector3(s, s, 1f);
                if (q > 0.1f && (int)(q * 20f) != (int)((q - 0.02f) * 20f)) Bubble(rt.anchoredPosition + new Vector2((R01() - 0.5f) * 80f, -60f));
            }, () =>
            {
                Ring(to, 300f);
                for (int k = 0; k < 8; k++) Sparkle(to + new Vector2((R01() - 0.5f) * 260f, (R01() - 0.5f) * 200f), 60f, k * 0.04f);
                Sound?.Invoke("star-gain", 0f, 0.9f);
                MotherHug();
                rt.localScale = Vector3.zero;
                _pupShown++;
                _shown["pup"] = Mathf.Max(0, (_shown.TryGetValue("pup", out int v) ? v : 1) - 1);
                RefreshHud();
                int slot = _goalSlots.FindIndex(s => s.kind == "pup");
                if (slot >= 0) { var irt = _goalSlots[slot].icon.rectTransform; T(0f, 0.25f, q => { if (irt) { float sc = 1f + 0.25f * Mathf.Sin(q * Mathf.PI); irt.localScale = new Vector3(sc, sc, 1f); } }); }
                // Sırada yavru varsa kabarcık yuvası yeniden dolar.
                bool more = _pupShown < _lv.Pups.Length;
                var layer = (RectTransform)_col.Find("Pup");
                if (layer != null) rt.SetParent(layer, false);
                rt.anchoredPosition = D2(540f, PupY);
                if (more) T(0.2f, 0.4f, q => { if (rt) { float s = Mathf.LerpUnclamped(0f, 1f, GlassArt.EP(q)); rt.localScale = new Vector3(s, s, 1f); } }, () => _pupBusy = false);
                else { rt.gameObject.SetActive(false); _pupBusy = false; }
            });
        }

        private void MotherHug()
        {
            _motherBusy = true;
            var rt = _mother.rectTransform;
            T(0f, 0.5f, p => { if (rt) { float s = 1f + 0.16f * Mathf.Sin(p * Mathf.PI); rt.localScale = new Vector3(s, s, 1f); rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(p * Mathf.PI * 2f) * 6f); } }, () => _motherBusy = false);
        }

        private void Bubble(Vector2 at)
        {
            var img = FxPic("FX/Bubble", at, 40f + R01() * 30f, GlassArt.A(Color.white, 0.8f), _fly);
            var rt = img.rectTransform;
            T(0f, 0.6f, p => { if (rt) { rt.anchoredPosition = at + new Vector2(Mathf.Sin(p * 6f) * 10f, p * 90f); img.color = GlassArt.A(Color.white, 0.8f * (1f - p)); } }, () => Kill(rt.gameObject));
        }

        // ---- Açılış ve bitiş --------------------------------------------------------------------------------------------------------------------
        private void Intro()
        {
            // Taşlar üstten sırayla yerine iner (maket başlangıcı korunur).
            foreach (var v in _gv.Values)
            {
                var rt = v.Rt;
                var home = Pos(v.Cell);
                float d = 0.02f * Cy(v.Cell) + 0.01f * Cx(v.Cell);
                rt.anchoredPosition = home + new Vector2(0f, 0.6f * P);
                v.Img.color = GlassArt.A(Color.white, 0f);
                var img = v.Img;
                T(d, 0.3f, p => { if (rt) { rt.anchoredPosition = Vector2.Lerp(home + new Vector2(0f, 0.6f * P), home, GlassArt.EO(p)); img.color = GlassArt.A(Color.white, p); } });
            }
        }

        private int EarnedStars()
        {
            float left = _st.Moves / (float)Mathf.Max(1, _lv.Moves);
            return 1 + (left >= 0.15f ? 1 : 0) + (left >= 0.30f ? 1 : 0);
        }

        private void Finish(bool win)
        {
            _over = true;
            Select(-1);
            if (win)
            {
                int stars = EarnedStars();
                Won?.Invoke(_index, stars);
                Sound?.Invoke("win-jingle", 0f, 1f);
                float bonus = MovesBonus();
                After(bonus + 0.3f, () => WinCard(stars));
            }
            else
            {
                Sound?.Invoke("lose-jingle", 0f, 0.9f);
                After(0.4f, LoseCard);
            }
        }

        /// <summary>Zafer: kalan her hamle (en çok 10) bir dalgaya dönüşüp rastgele bir taşı kırar (yalnız görsel).</summary>
        private float MovesBonus()
        {
            int n = Mathf.Min(10, _st.Moves);
            var cells = new List<GemView>(_gv.Values);
            for (int k = 0; k < n && cells.Count > 0; k++)
            {
                int pick = _rng.Next(cells.Count);
                var v = cells[pick];
                cells.RemoveAt(pick);
                int kk = k;
                After(0.25f + k * 0.16f, () =>
                {
                    if (v.Rt == null) return;
                    var at = v.Rt.anchoredPosition;
                    _movesText.text = Mathf.Max(0, n - kk - 1).ToString();
                    var fly = FxPic("Powers/Dalga_H", D2(934f, PanelY), 0.8f * P, Color.white, _fly);
                    var frt = fly.rectTransform;
                    var from = frt.anchoredPosition;
                    T(0f, 0.22f, p => { if (frt) frt.anchoredPosition = Vector2.Lerp(from, at, GlassArt.ES(p)); }, () =>
                    {
                        Kill(frt.gameObject);
                        if (v.Rt == null) return;
                        Kill(v.Rt.gameObject);
                        Shards(at, v.Color, 4, 2);
                        Flash(at, Color.white, 1.4f * P, 0.25f);
                        Sound?.Invoke("rocket-sweep", kk * 0.5f, 0.5f);
                    });
                });
            }
            return n > 0 ? 0.25f + n * 0.16f + 0.4f : 0.2f;
        }
    }
}
