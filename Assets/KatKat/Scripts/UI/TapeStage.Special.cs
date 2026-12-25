using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// A3.1 combo ve elektrik mavisi özel bant görünümü (docs/varliklar/bant/A3_1_sartname_ozet.md §4, timing.csv).
    /// Kaplama bant gövdesinin maskesinde (gövdeyle birlikte sarılır), kenar ışığı bandın dışında. Renkler #079CEB / #5FEAFF / #A7FAFF.
    /// Bekleme: 2200 ms ışık akışı, 2600 ms nabız. Dönüşüm 1160 ms, kullanım 1320 ms.
    /// </summary>
    public sealed partial class TapeStage
    {
        private sealed class SpecialView
        {
            public RectTransform Root, Sheen, Glow;
            public Image GlowImg, SheenImg, Skin;
            public readonly List<Image> Stars = new List<Image>();
            public float Born;
        }

        private readonly Dictionary<int, SpecialView> _spView = new Dictionary<int, SpecialView>();
        private readonly HashSet<int> _blueRoll = new HashSet<int>();

        /// <summary>Özel bandın kaplaması (MakeTape sonunda, durum özel ise). reveal=false: dönüşüm animasyonu alfa 0'dan açar.</summary>
        private SpecialView SpecialLook(int t, TapeView v, bool reveal = true)
        {
            if (v == null || !v.Body) return null;
            if (_spView.TryGetValue(t, out var old) && old.Root) Kill(old.Root.gameObject);
            var sv = new SpecialView { Born = _now };
            bool horiz = _lv.Tapes[t].Dir.x != 0;
            sv.Root = UiFactory.Rect("Special", v.Body);
            sv.Root.anchorMin = sv.Root.anchorMax = sv.Root.pivot = new Vector2(0.5f, 0.5f);
            if (!horiz) sv.Root.localRotation = Quaternion.Euler(0f, 0f, 90f);
            sv.Skin = Art("Skin", sv.Root, "A31/Special/special", true);
            UiFactory.Stretch(sv.Skin.rectTransform);
            sv.SheenImg = Art("Sheen", sv.Root, "A31/Special/special_sheen");
            sv.Sheen = sv.SheenImg.rectTransform;
            sv.Sheen.anchorMin = sv.Sheen.anchorMax = sv.Sheen.pivot = new Vector2(0.5f, 0.5f);
            sv.Sheen.sizeDelta = new Vector2(352f, 135f);
            for (int k = 0; k < 3; k++)
            {
                var s = Art("Star", sv.Root, "A31/Special/star");
                s.rectTransform.anchorMin = s.rectTransform.anchorMax = s.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                s.rectTransform.sizeDelta = new Vector2(34f, 34f);
                sv.Stars.Add(s);
            }
            // Kenar ışığı: bandın dışında (gövde maskesinin dışında), sarmada söner.
            sv.GlowImg = Art("SpecialGlow", v.Wrap, "A31/Special/special_edge_glow", true);
            sv.Glow = sv.GlowImg.rectTransform;
            sv.Glow.SetSiblingIndex(0);
            sv.Glow.anchorMin = sv.Glow.anchorMax = sv.Glow.pivot = new Vector2(0.5f, 0.5f);
            sv.Glow.sizeDelta = new Vector2(v.L + 40f, 175f);
            if (!horiz) sv.Glow.localRotation = Quaternion.Euler(0f, 0f, 90f);
            sv.Glow.anchoredPosition = Vector2.zero;
            if (!reveal) SpecialAlpha(sv, 0f);
            else HideBase(v, true);
            _spView[t] = sv;
            SpecialFit(t, sv);
            return sv;
        }

        /// <summary>Eski renk gövde çizilmez (maske kalır, kaplamayı bant biçiminde kırpar); ok ve renk izi görünmez.</summary>
        private static void HideBase(TapeView v, bool hide)
        {
            var m = v.Body ? v.Body.GetComponent<Mask>() : null;
            if (m) m.showMaskGraphic = !hide;
        }

        private static void SpecialAlpha(SpecialView sv, float a)
        {
            if (sv.Skin) sv.Skin.color = new Color(1f, 1f, 1f, a);
            if (sv.SheenImg) sv.SheenImg.color = new Color(1f, 1f, 1f, 0.5f * a);
            if (sv.GlowImg) sv.GlowImg.color = new Color(1f, 1f, 1f, 0.6f * a);
            foreach (var s in sv.Stars) if (s) s.color = new Color(1f, 1f, 1f, a);
        }

        /// <summary>Kaplama gövdenin o anki boyutunu izler (soyulurken gövde kısalır).</summary>
        private void SpecialFit(int t, SpecialView sv)
        {
            var v = _view != null && t < _view.Length ? _view[t] : null;
            if (v == null || !v.Body || !sv.Root) return;
            var r = v.Body.rect;
            bool horiz = _lv.Tapes[t].Dir.x != 0;
            float len = horiz ? r.width : r.height;
            sv.Root.sizeDelta = new Vector2(len, horiz ? r.height : r.width); // gövdenin tam kalınlığı: eski renk kenarda görünmesin
            sv.Root.anchoredPosition = Vector2.zero; // çapa gövde merkezinde
        }

        /// <summary>Bekleme animasyonu: 2200 ms ışık akışı, 2600 ms nabız, yıldız pırıltısı (Tick).</summary>
        private void SpecialTick()
        {
            if (_spView.Count == 0) return;
            List<int> dead = null;
            foreach (var kv in _spView)
            {
                var sv = kv.Value;
                if (!sv.Root || _st == null || !_st.IsSpecial(kv.Key)) { (dead ??= new List<int>()).Add(kv.Key); if (sv.Glow && (_st == null || !_st.Active[kv.Key])) Kill(sv.Glow.gameObject); continue; }
                SpecialFit(kv.Key, sv);
                if (!sv.Skin || sv.Skin.color.a < 0.99f) continue; // dönüşüm sürüyor
                float len = sv.Root.sizeDelta.x;
                float f = (_now - sv.Born) % 2.2f / 2.2f;
                sv.Sheen.anchoredPosition = new Vector2(Mathf.Lerp(-len / 2f - 180f, len / 2f + 180f, f), 0f);
                float pulse = 0.5f + 0.5f * Mathf.Sin((_now - sv.Born) * Mathf.PI * 2f / 2.6f);
                if (sv.GlowImg) sv.GlowImg.color = new Color(1f, 1f, 1f, 0.42f + 0.3f * pulse);
                for (int k = 0; k < sv.Stars.Count; k++)
                {
                    var s = sv.Stars[k];
                    if (!s) continue;
                    float ph = ((_now - sv.Born) * 0.55f + k * 0.37f) % 1f;
                    s.rectTransform.anchoredPosition = new Vector2((-0.36f + 0.36f * k) * len + 18f * Mathf.Sin(ph * 6.28f), (k % 2 == 0 ? 22f : -24f));
                    float a = Mathf.Sin(ph * Mathf.PI);
                    s.color = new Color(1f, 1f, 1f, a);
                    s.rectTransform.localScale = Vector3.one * (0.6f + 0.5f * a);
                }
            }
            if (dead != null) foreach (int d in dead) _spView.Remove(d);
        }

        private Vector2 TapeCenter(int t) => (CellC(_lv.Tapes[t].Start) + CellC(_lv.Tapes[t].End)) / 2f;

        /// <summary>
        /// A3.1 combo dönüşümü (timing.csv): şarj ışığı 0–180, son zincir bandından hedefe ışık izi 180–520, kaplama 520–790 ms'de açılır,
        /// yıldızlar 790–1000, oturma 1000–1160. Boşa giden ödülde yalnız kutlama. Dönüş: toplam süre (s).
        /// </summary>
        private float ComboFx(TapeTurn turn, float at)
        {
            if (turn.Combo < 3) return 0f;
            int last = turn.Peeled[turn.Peeled.Count - 1];
            var from = TapeCenter(last);
            ComboBanner(at, turn.Combo);
            // Bölümü bitiren combo ödül üretmez (kural); yerine zincir boyunca büyük yıldız kutlaması.
            if (turn.Won) for (int k = 0; k < turn.Peeled.Count; k++) StarBurst(TapeCenter(turn.Peeled[k]), at + 0.06f * k, 6);
            Sound?.Invoke("star-gain", 0f, 0.9f);
            Haptic?.Invoke(1);
            var ch = Art("ComboCharge", _fx, "A31/Special/combo_charge");
            var chr = Put(ch.rectTransform, from.x, from.y, 248f, 248f);
            ch.color = new Color(1f, 1f, 1f, 0f);
            T(at, 0.36f, p => { if (!ch) return; ch.color = new Color(1f, 1f, 1f, Mathf.Sin(p * Mathf.PI)); chr.localScale = Vector3.one * (0.6f + 0.6f * p); }, () => { if (ch) Kill(ch.gameObject); });
            for (int k = 0; k < turn.Converted.Count; k++)
            {
                int c = turn.Converted[k];
                float d0 = at + 0.18f + 0.12f * k;
                var to = TapeCenter(c);
                var tr = Art("ComboTrail", _fx, "A31/Special/combo_trail");
                var trr = Put(tr.rectTransform, from.x, from.y, 352f, 135f);
                var dv = to - from;
                trr.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dv.y, dv.x) * Mathf.Rad2Deg);
                tr.color = new Color(1f, 1f, 1f, 0f);
                T(d0, 0.34f, p =>
                {
                    if (!tr) return;
                    var pos = Vector2.Lerp(from, to, GlassArt.EO(p));
                    Put(trr, pos.x, pos.y, 352f * (1f - 0.4f * p), 135f);
                    tr.color = new Color(1f, 1f, 1f, p < 0.8f ? 1f : (1f - p) / 0.2f);
                }, () => { if (tr) Kill(tr.gameObject); });
                int cc = c;
                After(d0 + 0.34f, () =>
                {
                    var v = _view[cc];
                    if (v == null) return;
                    var sv = SpecialLook(cc, v, false);
                    if (sv == null) return;
                    Sound?.Invoke("crystal-chime", 7f, 0.8f);
                    T(0f, 0.27f, p => { if (sv.Root) { SpecialAlpha(sv, GlassArt.EO(p)); sv.Root.localScale = new Vector3(1f, 1f + 0.12f * Mathf.Sin(p * Mathf.PI), 1f); } },
                        () => { if (sv.Root) { SpecialAlpha(sv, 1f); sv.Root.localScale = Vector3.one; sv.Born = _now; HideBase(v, true); RefreshLips(); } });
                    StarBurst(TapeCenter(cc), 0.27f, 6);
                });
            }
            return 1.16f;
        }

        private void ComboBanner(float at, int n)
        {
            var l = Label("Combo", _tutorial ? _tutorial.transform.parent : _col, n >= 7 ? "SÜPER COMBO!" : "COMBO!", n >= 7 ? 96 : 84, Color.white, 540f, TutY + 40f, 900f, 120f);
            A31Style(l, true);
            l.alpha = 0f;
            var rt = l.rectTransform;
            T(at, 1.1f, p =>
            {
                if (!l) return;
                float s = p < 0.18f ? Mathf.Lerp(0.6f, 1.12f, p / 0.18f) : p < 0.3f ? Mathf.Lerp(1.12f, 1f, (p - 0.18f) / 0.12f) : 1f;
                rt.localScale = Vector3.one * s;
                l.alpha = p < 0.12f ? p / 0.12f : p > 0.75f ? (1f - p) / 0.25f : 1f;
            }, () => { if (l) Kill(l.gameObject); });
        }

        private void StarBurst(Vector2 c, float at, int n)
        {
            for (int k = 0; k < n; k++)
            {
                var s = Art("Star", _fx, "A31/Special/star");
                var sr = Put(s.rectTransform, c.x, c.y, 54f, 54f);
                s.color = new Color(1f, 1f, 1f, 0f);
                float ang = k * Mathf.PI * 2f / n + 0.4f;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                T(at, 0.42f, p =>
                {
                    if (!s) return;
                    var pos = c + dir * (40f + 120f * GlassArt.EO(p));
                    Put(sr, pos.x, pos.y, 54f * (1f - 0.5f * p), 54f * (1f - 0.5f * p));
                    s.color = new Color(1f, 1f, 1f, 1f - p);
                }, () => { if (s) Kill(s.gameObject); });
            }
        }

        /// <summary>
        /// A3.1 özel bant kullanımı (timing.csv): nabız 0–220, rulo 220–620, dalga 360–760, komşular 520 ms'den soyulur, söner 900–1320.
        /// Her tetiklenen özel bant için dalga ve komşulara elektrik izi.
        /// </summary>
        private void BlastFx(TapeTurn turn)
        {
            Sound?.Invoke("crystal-chime", 12f, 0.9f);
            Haptic?.Invoke(1);
            for (int i = 0; i < turn.Triggered.Count; i++)
            {
                int s = turn.Triggered[i];
                float d0 = 0.22f + 0.18f * i;
                var c = TapeCenter(s);
                var w = Art("ComboWave", _fx, "A31/Special/combo_wave");
                var wr = Put(w.rectTransform, c.x, c.y, 400f, 400f);
                w.color = new Color(1f, 1f, 1f, 0f);
                float span = (_lv.Tapes[s].Len + 2) * P;
                T(d0 + 0.14f, 0.4f, p => { if (!w) return; Put(wr, c.x, c.y, Mathf.Lerp(200f, span, GlassArt.EO(p)), Mathf.Lerp(200f, span, GlassArt.EO(p))); w.color = new Color(1f, 1f, 1f, 1f - p); }, () => { if (w) Kill(w.gameObject); });
                var b = Art("ComboBurst", _fx, "A31/Special/combo_burst");
                var br = Put(b.rectTransform, c.x, c.y, 360f, 360f);
                b.color = new Color(1f, 1f, 1f, 0f);
                T(d0, 0.3f, p => { if (!b) return; br.localScale = Vector3.one * (0.5f + 0.7f * p); b.color = new Color(1f, 1f, 1f, Mathf.Sin(p * Mathf.PI)); }, () => { if (b) Kill(b.gameObject); });
                StarBurst(c, d0 + 0.1f, 7);
            }
            // Komşulara elektrik izi: patlamanın merkezinden söken her banda.
            var c0 = TapeCenter(turn.Triggered[0]);
            for (int k = turn.Triggered.Count; k < turn.Peeled.Count; k++)
            {
                var to = TapeCenter(turn.Peeled[k]);
                Zap(c0, to, 0.36f + 0.03f * (k - turn.Triggered.Count));
            }
            foreach (int ice in turn.IceHit) Zap(c0, TapeCenter(ice), 0.4f);
        }

        private void Zap(Vector2 from, Vector2 to, float at)
        {
            var tr = Art("Zap", _fx, "A31/Special/combo_trail");
            var dv = to - from;
            var mid = (from + to) / 2f;
            var rt = Put(tr.rectTransform, mid.x, mid.y, Mathf.Max(120f, dv.magnitude), 90f);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dv.y, dv.x) * Mathf.Rad2Deg);
            tr.color = new Color(1f, 1f, 1f, 0f);
            T(at, 0.26f, p => { if (tr) tr.color = new Color(1f, 1f, 1f, p < 0.3f ? p / 0.3f : (1f - p) / 0.7f); }, () => { if (tr) Kill(tr.gameObject); });
        }

        /// <summary>Önizleme: basılı özel bandın etkileyeceği komşular aydınlanır (100 ms), bırakınca 160 ms'de söner.</summary>
        private void SpecialPreview(int t, bool on)
        {
            if (!_st.IsSpecial(t)) return;
            var (rm, ice, trig) = TapeRules.BlastTargets(_lv, _st, new List<int> { t }, true);
            var all = new List<int>(rm); all.AddRange(ice); all.AddRange(trig);
            foreach (int j in all)
            {
                var f = _view[j] != null ? _view[j].Flash : null;
                if (!f) continue;
                float a0 = f.color.a, a1 = on ? 0.34f : 0f;
                T(0f, on ? 0.1f : 0.16f, p => { if (f) f.color = new Color(1f, 1f, 1f, Mathf.Lerp(a0, a1, p)); });
            }
        }
    }
}
