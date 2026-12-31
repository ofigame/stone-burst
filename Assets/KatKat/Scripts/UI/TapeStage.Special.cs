using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// Combo kutlamaları ve özel bantlar (ChatGPT P10, 2026-12-31; docs/varliklar/bant/combo_p10, timing.csv). 2'li: turkuaz köpük.
    /// 3'lü: Elektrik Bandı (iki dalgada komşulara sıçrar). 4'lü: altın Çapraz Bant (oklu ucunun satırını ve sütununu katman katman
    /// tarar). 5+: ikisi birden. P12 (docs/varliklar/bant/combo_p12, timing.csv): tahta boyu dalgalar ve kenarlardan konfeti. Kaplama bandın gövde maskesindedir, birlikte sarılır; ok kaplamanın üstünde kalır. Kutlama oyuncuyu bekletmez.
    /// </summary>
    public sealed partial class TapeStage
    {
        private sealed class SpecialView
        {
            public RectTransform Root;
            public Image Skin, Rim, Gleam, Mark, Arrow;
            public float Born, Len;
        }

        private readonly Dictionary<int, SpecialView> _spView = new Dictionary<int, SpecialView>();
        private readonly HashSet<int> _blueRoll = new HashSet<int>(), _goldRoll = new HashSet<int>();

        private static bool ComboCalm => SatinPanel.ReducedMotion || Motion.Reduced;

        /// <summary>Özel bandın kaplaması (MakeTape sonunda, durum özel ise). reveal=false: dönüşüm animasyonu alfa 0'dan açar.</summary>
        private SpecialView SpecialLook(int t, TapeView v, bool reveal = true)
        {
            if (v == null || !v.Body) return null;
            if (_spView.TryGetValue(t, out var old) && old.Root) Kill(old.Root.gameObject);
            var sv = new SpecialView { Born = _now, Len = v.L };
            var d = _lv.Tapes[t].Dir;
            bool vert = d.x == 0, flip = d.x < 0 || d.y < 0;
            string x = _st.IsCross(t) ? "P10/x4_" : "P10/x3_";
            // Yerel +X oka bakar; sol ve aşağıda aynalanır ki kabartmanın ışığı üstte kalsın.
            sv.Root = UiFactory.Rect("Special", v.Body);
            sv.Root.anchorMin = sv.Root.anchorMax = sv.Root.pivot = new Vector2(0.5f, 0.5f);
            sv.Root.localRotation = Quaternion.Euler(0f, 0f, vert ? 90f : 0f);
            sv.Root.localScale = new Vector3(flip ? -1f : 1f, 1f, 1f);
            sv.Skin = Art("Skin", sv.Root, x + "skin", true); UiFactory.Stretch(sv.Skin.rectTransform);
            var win = UiFactory.Rect("GleamArea", sv.Root); UiFactory.Stretch(win, 0f, 100f, 0f, 0f); // son 100 birim (ok kulakçığı) parlamaz
            win.gameObject.AddComponent<RectMask2D>();
            sv.Gleam = Art("Gleam", win, x + "gleam");
            Local(sv.Gleam.rectTransform, 0f, 0f, 110f, 131f);
            sv.Rim = Art("Rim", sv.Root, x + "rim", true); UiFactory.Stretch(sv.Rim.rectTransform);
            sv.Mark = Art("Mark", sv.Root, x + "mark");
            var mr = Local(sv.Mark.rectTransform, MarkAt(t, v.L), 0f, 104f, 104f);
            mr.localRotation = Quaternion.Euler(0f, 0f, vert ? (flip ? 90f : -90f) : 0f);
            mr.localScale = sv.Root.localScale;
            sv.Arrow = Art("Arrow", sv.Root, "P10/chevron");
            sv.Arrow.rectTransform.anchorMin = sv.Arrow.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            sv.Arrow.rectTransform.sizeDelta = new Vector2(62f, 62f);
            sv.Arrow.rectTransform.anchoredPosition = new Vector2(-46f, 0f);
            if (!reveal) SpecialAlpha(sv, 0f);
            else { SpecialAlpha(sv, 1f); HideBase(v, true); }
            _spView[t] = sv;
            SpecialFit(t, sv);
            return sv;
        }

        /// <summary>Simgenin yeri: bandın ortasına en yakın, üstünde canlı durmayan hücre (uç hücreler yalnız başka yer yoksa).</summary>
        private float MarkAt(int t, float len)
        {
            var d = _lv.Tapes[t];
            float best = 0f, score = float.MaxValue;
            for (int k = 0; k < d.Len; k++)
            {
                var c = d.Cell(k);
                float x = (k + 0.5f) * P - d.Len * P / 2f, sc = Mathf.Abs(x);
                if (k == d.Len - 1) sc += 2000f;
                for (int a = 0; a < _lv.Animals.Count; a++) if (!_st.Rescued[a] && _lv.Animals[a].Equals(c)) sc += 1000f;
                if (sc < score) { score = sc; best = x; }
            }
            return best;
        }

        /// <summary>Eski renk gövde çizilmez (maske kalır, kaplamayı bant biçiminde kırpar); ok ve renk izi görünmez.</summary>
        private static void HideBase(TapeView v, bool hide)
        {
            var m = v.Body ? v.Body.GetComponent<Mask>() : null;
            if (m) m.showMaskGraphic = !hide;
        }

        private static void SpecialAlpha(SpecialView sv, float a)
        {
            foreach (var g in new[] { sv.Skin, sv.Mark, sv.Arrow }) if (g) g.color = new Color(1f, 1f, 1f, a);
            if (sv.Rim) sv.Rim.color = new Color(1f, 1f, 1f, 0.65f * a);
            if (sv.Gleam) sv.Gleam.color = new Color(1f, 1f, 1f, 0f);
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

        /// <summary>Bekleme: 2600 ms'de bir 450 ms ışık geçişi, simge hafif nefes alır (Tick).</summary>
        private void SpecialTick()
        {
            if (_spView.Count == 0) return;
            List<int> dead = null;
            foreach (var kv in _spView)
            {
                var sv = kv.Value;
                if (!sv.Root || _st == null || !_st.IsSpecial(kv.Key)) { (dead ??= new List<int>()).Add(kv.Key); continue; }
                SpecialFit(kv.Key, sv);
                if (ComboCalm || !sv.Skin || sv.Skin.color.a < 0.99f) continue; // dönüşüm sürüyor
                float age = _now - sv.Born, p = age % 2.6f / 0.45f, half = sv.Len / 2f + 60f;
                sv.Gleam.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-half, half, p), 0f);
                sv.Gleam.color = new Color(1f, 1f, 1f, p < 1f ? 0.24f : 0f);
                float b = 1f + 0.05f * Mathf.Sin(age * Mathf.PI * 2f / 1.3f);
                var mr = sv.Mark.rectTransform; mr.localScale = new Vector3(Mathf.Sign(mr.localScale.x) * b, b, 1f);
            }
            if (dead != null) foreach (int d in dead) _spView.Remove(d);
        }

        private Vector2 TapeCenter(int t) => (CellC(_lv.Tapes[t].Start) + CellC(_lv.Tapes[t].End)) / 2f;

        // ---- Kutlama ----------------------------------------------------------------------------------------------------------------
        private readonly struct Tier
        {
            public readonly string Art; public readonly float Badge, Radius, Dur; public readonly int Sparks;
            public Tier(string art, float badge, float radius, float dur, int sparks) { Art = art; Badge = badge; Radius = radius; Dur = dur; Sparks = sparks; }
        }

        private static readonly Tier[] Tiers =
        {
            new Tier("P10/x2_", 96f, 180f, 0.42f, 6), new Tier("P10/x3_", 112f, 290f, 0.67f, 8),
            new Tier("P10/x4_", 126f, 390f, 0.80f, 8), new Tier("P10/x4_", 134f, 420f, 1.03f, 8),
        };

        private static Tier TierOf(int n) => Tiers[Mathf.Clamp(n, 2, 5) - 2];

        private RectTransform _badge;
        private Image _badgeImg;
        private Text _badgeText;
        private float _badgeOut, _badgeTut;

        /// <summary>Zincirin k. sökümü: ilkinde yalnız küçük ışık, sonrakilerde tek sayaç (×2, ×3 …) büyüyerek vurur.</summary>
        private void ComboStep(int t, int n, float at)
        {
            var c = TapeCenter(t);
            if (n < 2)
            {
                if (!ComboCalm) Fx("P10/x2_birth", c, at, 0.09f, 0.6f, 40f, 64f);
                return;
            }
            var tier = TierOf(n);
            After(at, () =>
            {
                if (!_badge)
                {
                    _badge = UiFactory.Rect("ComboBadge", _tutorial ? _tutorial.transform.parent : _col);
                    _badgeImg = Art("Plate", _badge, tier.Art + "badge"); UiFactory.Stretch(_badgeImg.rectTransform);
                    _badgeText = Label("N", _badge, "", 80, GlassArt.Hex(0xFFF7E4), 0f, 0f, 100f, 100f);
                    UiFactory.Stretch(_badgeText.rectTransform);
                    _badgeText.alignment = TMPro.TextAlignmentOptions.Center;
                    A31Style(_badgeText, true);
                    _badgeTut = _tutorial ? _tutorial.alpha : 0f;
                }
                if (_tutorial) _tutorial.alpha = 0f;
                float gap = BCY - 622f * BS - 240f, h = Mathf.Min(tier.Badge, gap * 0.92f);
                Put(_badge, 540f, TutY, h * 448f / 156f, h);
                _badgeImg.sprite = TapeArt.S(tier.Art + "badge");
                _badgeText.fontSize = h * 0.74f;
                _badgeText.text = "×" + n;
                _badge.gameObject.SetActive(true);
                Alpha(1f);
                _badgeOut = _now;
                Sound?.Invoke(n == 2 ? "combo-bubble" : n == 3 ? "combo-snap" : "combo-thump", n > 4 ? n - 4 : 0f, 0.85f);
                if (ComboCalm) { _badge.localScale = Vector3.one; return; }
                Haptic?.Invoke(n >= 4 ? 1 : 0);
                T(0f, 0.145f, p => { if (_badge) _badge.localScale = Vector3.one * (p < 0.59f ? Mathf.Lerp(0.78f, 1.16f, p / 0.59f) : Mathf.Lerp(1.16f, 1f, (p - 0.59f) / 0.41f)); });
            });
        }

        private void Alpha(float a) { if (!_badge) return; _badgeImg.color = new Color(1f, 1f, 1f, a); _badgeText.alpha = a; }

        private void HideBadge(float at)
        {
            After(at, () =>
            {
                float mine = _badgeOut = _now;
                T(0f, 0.17f, p => { if (_badgeOut == mine) Alpha(1f - p); }, () =>
                {
                    if (_badgeOut != mine || !_badge) return;
                    _badge.gameObject.SetActive(false);
                    if (_tutorial) _tutorial.alpha = _badgeTut;
                });
            });
        }

        /// <summary>Tek ışık: boy EaseOut, alfa 0 → tepe (%22) → 0.</summary>
        private void Fx(string art, Vector2 c, float at, float dur, float peak, float s0, float s1, float angle = 0f, Vector2? to = null, bool board = false)
        {
            var g = Art("Fx", board ? BoardFx() : _fx, art);
            var r = Put(g.rectTransform, c.x, c.y, s0, s0);
            if (angle != 0f) r.localRotation = Quaternion.Euler(0f, 0f, angle);
            g.color = new Color(1f, 1f, 1f, 0f);
            T(at, dur, p =>
            {
                if (!g) return;
                float e = GlassArt.EO(p), z = Mathf.Lerp(s0, s1, e);
                var q = to.HasValue ? Vector2.Lerp(c, to.Value, e) : c;
                Put(r, q.x, q.y, z, z);
                g.color = new Color(1f, 1f, 1f, peak * (p < 0.22f ? p / 0.22f : (1f - p) / 0.78f));
            }, () => { if (g) Kill(g.gameObject); });
        }

        private RectTransform _fxBoard;

        /// <summary>Tahtaya kırpılan efekt katmanı (dalga ve ışınlar HUD'a taşmaz); koordinatlar _fx ile aynı.</summary>
        private RectTransform BoardFx()
        {
            if (_fxBoard) return _fxBoard;
            float w = _lv.Cols * P + 24f, h = _lv.Rows * P + 24f;
            var clip = Put(UiFactory.Rect("BoardFx", _fx), BX - 12f + w / 2f, BY - 12f + h / 2f, w, h);
            clip.SetAsFirstSibling();
            clip.gameObject.AddComponent<RectMask2D>();
            _fxBoard = UiFactory.Rect("At", clip);
            _fxBoard.anchorMin = _fxBoard.anchorMax = _fxBoard.pivot = new Vector2(0f, 1f);
            _fxBoard.sizeDelta = Vector2.zero;
            _fxBoard.anchoredPosition = new Vector2(12f - BX, BY - 12f);
            return _fxBoard;
        }

        /// <summary>timing.csv satırı: ms, 170 birimlik hücreye göre çap; tahtaya kırpılır.</summary>
        private void Ev(string art, Vector2 c, float at, float ms0, float ms1, float s0, float s1, float peak) =>
            Fx(art, c, at + ms0 / 1000f, (ms1 - ms0) / 1000f, peak, s0 * P / 170f, s1 * P / 170f, 0f, null, true);

        /// <summary>Işın (şimşek ya da altın ray): kaynaktan uzar, sonra söner.</summary>
        private void Beam(string art, Vector2 from, Vector2 to, float at, float ms0, float ms1, float grow, float thick, float peak)
        {
            var dv = to - from;
            float len = dv.magnitude;
            if (len < P * 0.4f) return;
            var g = Art("Beam", BoardFx(), art);
            var r = g.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 0.5f);
            r.anchoredPosition = new Vector2(from.x, -from.y);
            r.localRotation = Quaternion.Euler(0f, 0f, Angle(dv));
            g.color = new Color(1f, 1f, 1f, 0f);
            float dur = (ms1 - ms0) / 1000f, gp = grow / (ms1 - ms0);
            T(at + ms0 / 1000f, dur, p =>
            {
                if (!g) return;
                r.sizeDelta = new Vector2(len * GlassArt.EO(Mathf.Clamp01(p / gp)), thick * P / 170f);
                g.color = new Color(1f, 1f, 1f, peak * (p < gp ? 1f : 1f - (p - gp) / (1f - gp)));
            }, () => { if (g) Kill(g.gameObject); });
        }

        private static readonly string[] ConfettiHue = { "mint", "gold", "pink", "blue" }, ConfettiForm = { "ribbon", "square", "disc", "star" };
        private readonly List<Image> _confetti = new List<Image>();
        private readonly System.Random _confettiRng = new System.Random(20261231);

        /// <summary>Ufak konfeti: tahtanın iki kenarından içeri ve yukarı fışkırır, yerçekimiyle döner düşer. Dokunmayı kesmez, en çok 32 parça.</summary>
        private void Confetti(int combo, float at)
        {
            if (ComboCalm) return;
            int k = Mathf.Clamp(combo, 2, 5) - 2, n = 8 + 8 * k;
            float end = new[] { 0.64f, 0.83f, 1.01f, 1.18f }[k], z1 = new[] { 45f, 50f, 55f, 58f }[k], z0 = 30f + Mathf.Min(6f, 4f * k), u = P / 170f;
            float R(float a, float b) => Mathf.Lerp(a, b, (float)_confettiRng.NextDouble());
            _confetti.RemoveAll(c => !c);
            for (int i = 0; i < n; i++)
            {
                while (_confetti.Count >= 32) { if (_confetti[0]) Kill(_confetti[0].gameObject); _confetti.RemoveAt(0); }
                bool left = i % 2 == 0;
                float born = R(0f, k == 0 ? 0.04f : 0.08f) + (k == 3 && i >= n / 2 ? 0.16f : 0f), life = end - born;
                float x0 = BX + (left ? 0.035f : 0.965f) * _lv.Cols * P, y0 = BY + 0.57f * _lv.Rows * P;
                float vx = R(235f, 720f) * u * (left ? 1f : -1f), vy = R(-1160f, -480f) * u, spin = R(240f, 650f) * (_confettiRng.Next(2) == 0 ? 1f : -1f), z = R(z0, z1) * u;
                var g = Art("Confetti", _fx, "P12/" + ConfettiHue[i / 2 % 4] + "_" + ConfettiForm[(i / 2 + i / 8) % 4]);
                g.color = new Color(1f, 1f, 1f, 0f);
                _confetti.Add(g);
                T(at + born, life, p =>
                {
                    if (!g) return;
                    float s = p * life;
                    Put(g.rectTransform, x0 + vx * s, y0 + vy * s + 1035f * u * s * s, z, z).localRotation = Quaternion.Euler(0f, 0f, spin * s);
                    g.color = new Color(1f, 1f, 1f, p < 0.75f ? 1f : (1f - p) / 0.25f);
                }, () => { if (g) { _confetti.Remove(g); Kill(g.gameObject); } });
            }
        }

        private static float Angle(Vector2 v) => Mathf.Atan2(-v.y, v.x) * Mathf.Rad2Deg;

        private void Sparks(string art, Vector2 c, float at, float dur, float radius, int n)
        {
            for (int k = 0; k < n; k++)
            {
                float a = (k + 0.5f * (k % 2)) * Mathf.PI * 2f / n + 0.3f, far = radius * (0.65f + 0.5f * (k * 0.618f % 1f)), z = 12f + 34f * (k * 0.382f % 1f);
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Fx(art, c + d * 20f, at + 0.06f, dur - 0.06f, 1f, z * 0.6f, z, 0f, c + d * far);
            }
        }

        /// <summary>
        /// Son sökümden sonra (timing.csv): iz son rulodan hedefe akar, hedefte doğum ışığı, dalga, patlama ve kıvılcımlar; bant 140 ms'de
        /// yeni kaplamasını alır. Dönüş: oyuncunun bekleyeceği süre (s) — bölüm bittiyse kutlama görünsün, yoksa bekleme yok.
        /// </summary>
        private float ComboFx(TapeTurn turn, float at)
        {
            if (turn.Combo < 2) return 0f;
            var tier = TierOf(turn.Combo);
            int last = turn.Peeled[turn.Peeled.Count - 1];
            bool rev = turn.Reversed.Count > 0 && turn.Reversed[turn.Reversed.Count - 1];
            var ld = _lv.Tapes[last];
            var from = CellC(rev ? ld.Start : ld.End);
            var dir = new Vector2(ld.Dir.x, -ld.Dir.y) * (rev ? -1f : 1f);
            var c = turn.Converted.Count > 0 ? TapeCenter(turn.Converted[0]) : from;
            HideBadge(at + (ComboCalm ? 0.14f : tier.Dur - 0.17f));
            if (turn.Combo >= 3) Sound?.Invoke(turn.Combo == 3 ? "crystal-chime" : "combo-brass", 0f, 0.8f);
            for (int k = 0; k < turn.Converted.Count; k++)
            {
                int cc = turn.Converted[k];
                After(ComboCalm ? at : at + (turn.Combo < 5 ? 0.085f : k == 0 ? 0.23f : 0.07f), () =>
                {
                    var v = _view[cc];
                    if (v == null) return;
                    if (ComboCalm) { SpecialLook(cc, v); RefreshLips(); return; }
                    var sv = SpecialLook(cc, v, false);
                    if (sv == null) return;
                    var s1 = sv.Root.localScale;
                    T(0f, 0.14f, p => { if (sv.Root) { SpecialAlpha(sv, p); sv.Root.localScale = new Vector3(s1.x * Mathf.Lerp(0.85f, 1f, p), Mathf.Lerp(0.85f, 1f, p), 1f); } },
                        () => { if (sv.Root) { SpecialAlpha(sv, 1f); sv.Root.localScale = s1; sv.Born = _now; HideBase(v, true); RefreshLips(); } });
                });
            }
            if (ComboCalm) return turn.Won ? 0.14f : 0f;
            float r = tier.Radius, dur = tier.Dur;
            bool move = (c - from).sqrMagnitude > 1f;
            Fx(tier.Art + "trail", from, at, dur * 0.5f, 0.9f, 40f, r * 1.5f, Angle(move ? c - from : dir), move ? c : from + dir * 60f);
            Sparks(tier.Art + "spark", c, at, dur, r, tier.Sparks);
            Confetti(turn.Combo, at);
            if (turn.Combo == 2)
            {
                Ev("P10/x2_wave", c, at, 0f, 390f, 150f, 590f, 0.97f);
                Ev("P10/x2_burst", c, at, 20f, 270f, 75f, 370f, 0.88f);
            }
            else if (turn.Combo == 3)
            {
                Ev("P10/x3_wave", c, at, 0f, 550f, 120f, 940f, 0.95f);
                Ev("P12/plasma", c, at, 25f, 400f, 80f, 585f, 0.88f);
            }
            else if (turn.Combo == 4)
            {
                Ev("P10/x4_wave", c, at, 0f, 640f, 125f, 1080f, 1f);
                Ev("P10/x4_burst", c, at, 35f, 490f, 90f, 785f, 0.92f);
                Ev("P12/glintGold", c, at, 75f, 405f, 95f, 448f, 1f);
            }
            else
            {
                var b = turn.Converted.Count > 1 ? TapeCenter(turn.Converted[1]) : from;
                Ev("P10/x3_wave", b, at, 0f, 565f, 120f, 900f, 0.9f);
                Ev("P12/plasma", b, at, 0f, 515f, 60f, 525f, 0.86f);
                Ev("P10/x4_wave", c, at, 160f, 950f, 125f, 1230f, 1f);
                Ev("P10/x4_burst", c, at, 195f, 650f, 90f, 842f, 0.92f);
                Ev("P12/glintGold", c, at, 240f, 620f, 95f, 486f, 1f);
                After(at + 0.16f, () => { Sound?.Invoke("combo-chime", 0f, 0.8f); Haptic?.Invoke(1); });
            }
            // Bölümü bitiren zincir ödül üretmez (kural); kutlama zincir boyunca yıldız saçar ve zafer penceresi onu bekler.
            if (!turn.Won) return 0f;
            for (int k = 0; k < turn.Peeled.Count; k++) Sparks(tier.Art + "spark", TapeCenter(turn.Peeled[k]), at + 0.05f * k, 0.5f, 130f, 5);
            return dur * 0.8f;
        }

        /// <summary>P12: etkilenen bandın kalkmaya başladığı an (s): dalga başı + 100 ms, Çapraz'da uçtan uzaklaştıkça 18 ms/hücre.</summary>
        private float BlastHit(TapeTurn turn, int i)
        {
            int w = turn.Plan.Wave[i];
            if (!turn.Cross) return w == 0 ? 0.165f : 0.385f;
            var tip = _lv.Tapes[turn.Triggered[0]].End;
            var c = turn.Plan.At[i];
            return (w == 0 ? 0.165f : w == 1 ? 0.415f : 0.6f) + 0.018f * (Mathf.Abs(c.x - tip.x) + Mathf.Abs(c.y - tip.y));
        }

        private float BlastStart(TapeTurn turn, int tape)
        {
            int i = turn.Plan.Tapes.IndexOf(tape);
            return i < 0 ? 0f : BlastHit(turn, i) - 0.08f;
        }

        /// <summary>Özel bant kullanımı (P12): Elektrik yakındaki iki dalgaya şimşekle sıçrar; Çapraz ucundan dört kola altın ışınla tarar.</summary>
        private void BlastFx(TapeTurn turn)
        {
            int s0 = turn.Triggered[0];
            var plan = turn.Plan;
            Sound?.Invoke(turn.Cross ? "combo-brass" : "combo-snap", turn.Cross ? 3f : 0f, 0.9f);
            Sound?.Invoke("crystal-chime", 12f, 0.6f);
            for (int i = 0; i < plan.Count; i++) Flash(plan.Tapes[i], BlastHit(turn, i) - 0.05f, 0.2f, 0.75f);
            for (int w = 1; w < 3; w++)
                if (plan.Wave.Contains(w)) { float d = turn.Cross ? (w == 1 ? 0.4f : 0.58f) : 0.37f; int st = 4 * w; After(d, () => { Sound?.Invoke(turn.Cross ? "combo-thump" : "combo-snap", st, 0.8f); if (!ComboCalm) Haptic?.Invoke(0); }); }
            if (ComboCalm) return;
            Haptic?.Invoke(1);
            if (turn.Cross) { CrossFx(turn, s0); return; }
            var c0 = TapeCenter(s0);
            Ev("P12/plasma", c0, 0f, 0f, 315f, 70f, 470f, 0.9f);
            for (int i = 0; i < plan.Count; i++)
            {
                bool two = plan.Wave[i] == 1;
                var at = CellC(plan.At[i]);
                var from = c0;
                if (two)
                {
                    float best = float.MaxValue;
                    for (int k = 0; k < i; k++)
                        if (plan.Wave[k] == 0 && (CellC(plan.At[k]) - at).sqrMagnitude < best) { from = CellC(plan.At[k]); best = (from - at).sqrMagnitude; }
                }
                Beam("P12/arc", from, at, 0f, two ? 285f : 65f, two ? 590f : 365f, 90f, 192f, 1f);
                Ev("P12/plasma", at, 0f, two ? 370f : 150f, two ? 680f : 445f, 96f, two ? 340f : 310f, 0.9f);
                Sparks("P10/x3_spark", at, two ? 0.37f : 0.15f, 0.4f, 170f, 4);
            }
            Ev("P10/x3_wave", c0, 0f, 390f, 740f, 240f, 1040f, 0.57f);
        }

        private void CrossFx(TapeTurn turn, int s)
        {
            var d = _lv.Tapes[s];
            var tip = CellC(d.End);
            var plan = turn.Plan;
            var ms = new[] { (65f, 465f, 0.95f), (315f, 650f, 0.78f), (500f, 800f, 0.62f) };
            var dir = new[] { TCell.Right, TCell.Left, TCell.Up, TCell.Down };
            for (int p = 0; p < plan.Arms.Count && p < 3; p++)
                for (int a = 0; a < 4; a++)
                {
                    int len = plan.Arms[p][a];
                    if (len <= 0) continue;
                    var v = (CellC(d.End + dir[a]) - tip).normalized;
                    Beam("P12/rail", tip, tip + v * ((len + 0.5f) * P), 0f, ms[p].Item1, ms[p].Item2, 130f, 230f, ms[p].Item3);
                }
            Ev("P12/glintGold", tip, 0f, 0f, 365f, 60f, 440f, 1f);
            for (int i = 0; i < plan.Count; i++)
            {
                float h = BlastHit(turn, i) * 1000f;
                Ev("P12/glintGold", CellC(plan.At[i]), 0f, h, h + 320f, 65f, 230f, 0.93f);
            }
            Ev("P10/x4_wave", tip, 0f, 540f, 980f, 280f, 1320f, 0.6f);
            Sparks("P10/x4_spark", tip, 0.1f, 0.6f, 330f, 8);
        }

        /// <summary>Önizleme: basılı özel bandın etkileyeceği komşular aydınlanır (100 ms), bırakınca 160 ms'de söner.</summary>
        private void SpecialPreview(int t, bool on)
        {
            if (!_st.IsSpecial(t)) return;
            // İlk dalga parlak, sonraki dalgalar soluk (P12).
            var plan = TapeRules.PlanOf(_lv, _st, t, _st.IsCross(t));
            for (int i = 0; i < plan.Count; i++)
            {
                int j = plan.Tapes[i];
                var f = _view[j] != null ? _view[j].Flash : null;
                if (!f) continue;
                float a0 = f.color.a, a1 = on ? (plan.Wave[i] == 0 ? 0.46f : 0.26f) : 0f;
                T(0f, on ? 0.1f : 0.16f, p => { if (f) f.color = new Color(1f, 1f, 1f, Mathf.Lerp(a0, a1, p)); });
            }
        }
    }
}
