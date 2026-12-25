using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// A3.1 araç hissi (yapımcı geri bildirimi 2026-12-24: "seçtiğim anlaşılmıyor; makas makas gibi, ateş tabancası ateş gibi").
    /// Seçim: düğme büyür + renkli ışık halkası nabız atar, tahtanın çevresinde araç renginde çerçeve yanar, seçilen bandın üstünde
    /// aracın kendisi durur (açık makas / nişan alan tabanca). Makas: açık makas iner, ağız kapanır, kesik ışıltısı + lif kırıntısı,
    /// bant iki parçaya ayrılıp düşer (rulo yok). Isı: tabanca nişan alır, namludan alev akışı, bant kızarır, kıvılcım ve duman.
    /// </summary>
    public partial class TapeStage
    {
        private static readonly Color CutCol = new Color(0.35f, 0.95f, 0.88f, 1f);
        private static readonly Color HeatCol = new Color(1f, 0.55f, 0.15f, 1f);
        private Image _toolRing;
        private RectTransform _toolRingBtn;
        private readonly List<Image> _toolFrame = new List<Image>();
        private RectTransform _toolCursor;
        private Image _cursorA, _cursorB, _cursorGun;
        private readonly HashSet<int> _cutSplit = new HashSet<int>();

        // ---- Seçim göstergeleri --------------------------------------------------------------------------------------------------
        private void ToolModeOn(RectTransform btn, Color col)
        {
            ToolModeOff();
            if (!A31 || !btn) return;
            _toolRingBtn = btn;
            _toolRing = Art("ToolRing", btn, "A31/Tools/heat_glow");
            _toolRing.raycastTarget = false;
            var rr = _toolRing.rectTransform;
            rr.anchorMin = rr.anchorMax = rr.pivot = new Vector2(0.5f, 0.5f);
            rr.anchoredPosition = Vector2.zero;
            rr.sizeDelta = new Vector2(330f, 330f);
            rr.SetAsFirstSibling();
            _toolRing.color = new Color(col.r, col.g, col.b, 0f);
            // Tahta çevresi: dört yuvarlak çubuk.
            float x0 = BX - 22f, x1 = BX + _lv.Cols * P + 22f, y0 = BY - 22f, y1 = BY + _lv.Rows * P + 22f;
            void Bar(float cx, float cy, float w, float h)
            {
                var b = UiFactory.Image("ToolFrame", _fx, UiArt.Box, new Color(col.r, col.g, col.b, 0f));
                b.type = Image.Type.Sliced; b.raycastTarget = false;
                Put(b.rectTransform, cx, cy, w, h);
                _toolFrame.Add(b);
            }
            Bar((x0 + x1) / 2f, y0, x1 - x0 + 26f, 26f);
            Bar((x0 + x1) / 2f, y1, x1 - x0 + 26f, 26f);
            Bar(x0, (y0 + y1) / 2f, 26f, y1 - y0 + 26f);
            Bar(x1, (y0 + y1) / 2f, 26f, y1 - y0 + 26f);
            var vis = btn.Find("Vis");
            T(0f, 0.18f, p => { if (vis) vis.localScale = Vector3.one * Mathf.Lerp(1f, 1.14f, GlassArt.EO(p)); });
        }

        private void ToolModeOff()
        {
            if (_toolRing) Kill(_toolRing.gameObject);
            _toolRing = null;
            if (_toolRingBtn) { var vis = _toolRingBtn.Find("Vis"); if (vis) vis.localScale = Vector3.one; }
            _toolRingBtn = null;
            foreach (var b in _toolFrame) if (b) Kill(b.gameObject);
            _toolFrame.Clear();
            if (_toolCursor) Kill(_toolCursor.gameObject);
            _toolCursor = null; _cursorA = _cursorB = _cursorGun = null;
        }

        /// <summary>Her karede: halka/çerçeve nabzı ve seçili hedefte araç imleci.</summary>
        private void ToolModeTick(Vector2? target, bool heat, bool horiz)
        {
            float w = 0.5f + 0.5f * Mathf.Sin(_now * Mathf.PI * 2f / 0.9f);
            var col = heat ? HeatCol : CutCol;
            if (_toolRing)
            {
                _toolRing.color = new Color(col.r, col.g, col.b, 0.75f + 0.25f * w);
                _toolRing.rectTransform.localScale = Vector3.one * (0.94f + 0.1f * w);
                var vis = _toolRingBtn ? _toolRingBtn.Find("Vis") : null;
                if (vis) vis.localScale = Vector3.one * (1.12f + 0.03f * w);
            }
            foreach (var b in _toolFrame) if (b) b.color = new Color(col.r, col.g, col.b, 0.6f + 0.4f * w);
            if (target == null) { if (_toolCursor) _toolCursor.gameObject.SetActive(false); return; }
            if (!_toolCursor)
            {
                _toolCursor = UiFactory.Rect("ToolCursor", _fx);
                if (heat)
                {
                    _cursorGun = Art("Gun", _toolCursor, "A31/Tools/gun");
                    _cursorGun.raycastTarget = false;
                    Put(_cursorGun.rectTransform, 0f, 0f, 200f, 153f);
                }
                else
                {
                    _cursorA = Blade("A", _toolCursor, "A31/Tools/scissors_blade_a");
                    _cursorB = Blade("B", _toolCursor, "A31/Tools/scissors_blade_b");
                }
            }
            _toolCursor.gameObject.SetActive(true);
            var c = target.Value;
            if (heat)
            {
                // Tabanca hedefin sağ üstünde, namlu hedefe dönük; hafif titreşim.
                Put(_toolCursor, c.x + 150f, c.y - 120f + 5f * Mathf.Sin(_now * 9f), 10f, 10f);
                _toolCursor.localRotation = Quaternion.Euler(0f, 0f, 38f);
            }
            else
            {
                // Açık makas bandın ortasında, ağız bandın üstünde; yavaşça açılıp kapanır.
                Put(_toolCursor, c.x, c.y, 10f, 10f);
                _toolCursor.localRotation = Quaternion.Euler(0f, 0f, horiz ? 0f : 90f);
                float open = 8f + 10f * w;
                _cursorA.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -open);
                _cursorB.rectTransform.localRotation = Quaternion.Euler(0f, 0f, open);
            }
        }

        /// <summary>Makas bıçağı: dönme noktası iki bıçağın kesiştiği yer (0.5, 0.59); ağız yukarı.</summary>
        private Image Blade(string name, RectTransform parent, string art)
        {
            var b = Art(name, parent, art);
            b.raycastTarget = false;
            var r = b.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.pivot = new Vector2(0.5f, 0.59f);
            r.sizeDelta = new Vector2(230f, 230f);
            r.anchoredPosition = new Vector2(0f, -40f);
            return b;
        }

        // ---- Makas kesişi -------------------------------------------------------------------------------------------------------
        /// <summary>
        /// 0–160 ms açık makas düğmeden banda süzülür (ağız 34°), 160–260 açılır, 260–330 ağız kapanır (şak), 330'da ışıltı + 10 lif,
        /// ardından bant iki parçaya ayrılır (SplitTape, PeelTape yerine).
        /// </summary>
        private float ScissorsFx(int t)
        {
            var d = _lv.Tapes[t];
            var c = TapeCenter(t);
            bool horiz = d.Dir.x != 0;
            ToolModeOff();
            var grp = UiFactory.Rect("Scissors", _fx);
            grp.localScale = Vector3.zero;
            var a = Blade("A", grp, "A31/Tools/scissors_blade_a");
            var b = Blade("B", grp, "A31/Tools/scissors_blade_b");
            float rot = horiz ? 0f : 90f;
            var from = c + new Vector2(0f, 420f);
            if (_cutBtn)
            {
                var wp = _cutBtn.position;
                var lp = _fx.InverseTransformPoint(wp);
                from = new Vector2(lp.x + _fx.rect.width * _fx.pivot.x, -(lp.y - _fx.rect.height * (1f - _fx.pivot.y)));
            }
            T(0f, 0.36f, p =>
            {
                if (!grp) return;
                float ms = p * 360f;
                float k = GlassArt.EO(Mathf.Clamp01(ms / 160f));
                var pos = Vector2.Lerp(from, c, k);
                Put(grp, pos.x, pos.y, 10f, 10f);
                grp.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(rot - 30f, rot, k));
                grp.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.05f, k);
                float open = ms < 160f ? 22f : ms < 260f ? Mathf.Lerp(22f, 30f, (ms - 160f) / 100f) : ms < 330f ? Mathf.Lerp(30f, -2f, GlassArt.EI((ms - 260f) / 70f)) : -2f;
                a.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -open);
                b.rectTransform.localRotation = Quaternion.Euler(0f, 0f, open);
            });
            After(0.33f, () =>
            {
                Sound?.Invoke("ui-stone-tap", 0f, 1.35f);
                Haptic?.Invoke(1);
                var gl = Art("CutGlint", _fx, "A31/Tools/scissors_cut_glint");
                gl.raycastTarget = false; gl.color = new Color(1f, 1f, 1f, 0f);
                var gr = Put(gl.rectTransform, c.x, c.y, 60f, 60f);
                T(0f, 0.3f, p => { if (!gl) return; float s = Mathf.Lerp(60f, 210f, GlassArt.EO(p)); Put(gr, c.x, c.y, s, s); gr.localRotation = Quaternion.Euler(0f, 0f, 45f * p); gl.color = new Color(1f, 1f, 1f, 1f - p); },
                    () => { if (gl) Kill(gl.gameObject); });
                for (int q = 0; q < 10; q++)
                {
                    var f = Art("Fiber", _fx, "A31/Tools/scissors_fiber");
                    f.raycastTarget = false; f.color = new Color(1f, 1f, 1f, 0f);
                    float ang = (q / 10f) * Mathf.PI * 2f + 0.3f;
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    float dist = 70f + 40f * ((q * 37) % 5) / 4f;
                    var fr = Put(f.rectTransform, c.x, c.y, 46f, 30f);
                    var tint = FiberTint(d.Color);
                    T(0f, 0.45f, p =>
                    {
                        if (!f) return;
                        var pp = c + dir * dist * GlassArt.EO(p) + new Vector2(0f, 60f * p * p);
                        Put(fr, pp.x, pp.y, 46f * (1f - 0.4f * p), 30f * (1f - 0.4f * p));
                        fr.localRotation = Quaternion.Euler(0f, 0f, ang * Mathf.Rad2Deg + 200f * p);
                        f.color = new Color(tint.r, tint.g, tint.b, 1f - p);
                    }, () => { if (f) Kill(f.gameObject); });
                }
            });
            // Makas 330–560 ms hafif yukarı kalkıp söner.
            T(0.36f, 0.24f, p =>
            {
                if (!grp) return;
                var cg = grp.GetComponent<CanvasGroup>(); if (!cg) cg = grp.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = 1f - p;
                Put(grp, c.x, c.y - 40f * p, 10f, 10f);
            }, () => { if (grp) Kill(grp.gameObject); });
            _cutSplit.Add(t);
            return 0.33f;
        }

        private static Color FiberTint(string col)
        {
            switch (col)
            {
                case "red": return new Color(1f, 0.42f, 0.45f);
                case "yellow": return new Color(1f, 0.82f, 0.3f);
                case "purple": return new Color(0.7f, 0.45f, 1f);
                case "mint": return new Color(0.3f, 0.88f, 0.78f);
                default: return Color.white;
            }
        }

        /// <summary>Kesilen bant: iki yarı ayrı maskede, uçlara doğru kayıp hafif düşerek söner; tetikler kesik anında.</summary>
        private void SplitTape(int t, float start, Action<float> fire)
        {
            var v = _view[t];
            if (v == null || !v.Wrap) { After(start, () => fire(float.MaxValue)); return; }
            var d = _lv.Tapes[t];
            bool horiz = d.Dir.x != 0;
            var c = TapeCenter(t);
            var ax = horiz ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
            float L = v.L;
            After(start, () =>
            {
                if (!v.Wrap) { fire(float.MaxValue); return; }
                // İki yarı: bandın gövde görseli (dilimli) yarı boyda; dikey bantta 90° döner. Kesik uçları birbirinden kayar.
                var bi = v.BodyImg;
                var col0 = bi ? bi.color : Color.white;
                var br = bi ? bi.rectTransform.rect : new Rect(0f, 0f, L, 132f);
                float across = Mathf.Max(60f, Mathf.Min(br.width, br.height));
                float half = L / 2f - 4f;
                for (int s = -1; s <= 1; s += 2)
                {
                    var pc = UiFactory.Image("Half", _fx, bi ? bi.sprite : UiArt.Box, bi ? bi.color : Color.white);
                    pc.type = bi ? bi.type : Image.Type.Sliced;
                    pc.raycastTarget = false;
                    var pr = pc.rectTransform;
                    var cen = c + ax * (s * L / 4f);
                    Put(pr, cen.x, cen.y, half, across);
                    pr.localRotation = Quaternion.Euler(0f, 0f, horiz ? 0f : 90f);
                    int ss = s;
                    T(0f, 0.6f, p =>
                    {
                        if (!pc) return;
                        float e = GlassArt.EO(p);
                        var pos = cen + ax * (ss * 50f * e) + new Vector2(0f, 80f * p * p);
                        Put(pr, pos.x, pos.y, half * (1f - 0.08f * e), across * (1f - 0.08f * e));
                        pr.localRotation = Quaternion.Euler(0f, 0f, (horiz ? 0f : 90f) + ss * 6f * e);
                        var cc = col0;
                        pc.color = new Color(cc.r, cc.g, cc.b, p < 0.45f ? 1f : 1f - (p - 0.45f) / 0.55f);
                    }, () => { if (pc) Kill(pc.gameObject); });
                }
                HidePerf(t);
                Kill(v.Wrap.gameObject);
                _view[t] = null;
                fire(float.MaxValue);
                After(0.56f, () => { _peeling.Remove(t); RefreshCuts(); });
            });
        }

        // ---- Isı tabancası: alev akışı --------------------------------------------------------------------------------------------
        /// <summary>Namludan hedefe 0,45 s boyunca alev parçacıkları (sarı→turuncu→kırmızı), sonunda kıvılcım.</summary>
        private void FlameStream(Vector2 nozzle, Vector2 to, float at, float dur, int seed)
        {
            // Çekirdek jet: namludan hedefe uzanan sıcak ışık şeridi.
            var dir = to - nozzle; float len = dir.magnitude;
            After(at, () =>
            {
                var jet = Art("Jet", _fx, "A31/Tools/heat_glow");
                jet.raycastTarget = false; jet.color = new Color(1f, 1f, 1f, 0f);
                var jr = Put(jet.rectTransform, (nozzle.x + to.x) / 2f, (nozzle.y + to.y) / 2f, len + 60f, 140f);
                jr.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg);
                T(0f, dur + 0.1f, p => { if (jet) jet.color = new Color(1f, 1f, 1f, 1f * Mathf.Sin(Mathf.Min(1f, p * 1.2f) * Mathf.PI) * (0.8f + 0.2f * Mathf.Sin(p * 40f))); },
                    () => { if (jet) Kill(jet.gameObject); });
            });
            int n = Mathf.RoundToInt(dur / 0.02f);
            for (int q = 0; q < n; q++)
            {
                float t0 = at + q * 0.02f;
                int qq = q + seed * 13;
                After(t0, () =>
                {
                    var f = Art("Flame", _fx, "A31/Tools/heat_glow");
                    f.raycastTarget = false; f.color = new Color(1f, 1f, 1f, 0f);
                    var fr = Put(f.rectTransform, nozzle.x, nozzle.y, 40f, 40f);
                    var jit = new Vector2(((qq * 53) % 11 - 5) * 7f, ((qq * 29) % 11 - 5) * 7f);
                    T(0f, 0.3f, p =>
                    {
                        if (!f) return;
                        var pos = Vector2.Lerp(nozzle, to + jit, GlassArt.EO(p)) + new Vector2(0f, -24f * p);
                        float sz = Mathf.Lerp(50f, 150f, p);
                        Put(fr, pos.x, pos.y, sz, sz);
                        var col = p < 0.3f ? Color.Lerp(new Color(1f, 1f, 0.8f), new Color(1f, 0.72f, 0.2f), p / 0.3f) : Color.Lerp(new Color(1f, 0.72f, 0.2f), new Color(1f, 0.3f, 0.08f), (p - 0.3f) / 0.7f);
                        f.color = new Color(1f, col.g + 0.2f, col.b + 0.3f, p < 0.12f ? p / 0.12f : 1f - (p - 0.12f) / 0.88f);
                    }, () => { if (f) Kill(f.gameObject); });
                    // Beyaz-sarı sıcak çekirdek kıvılcımı.
                    var k = UiFactory.Image("Core", _fx, UiArt.Circle, new Color(1f, 0.97f, 0.75f, 0f));
                    k.raycastTarget = false;
                    var kr = Put(k.rectTransform, nozzle.x, nozzle.y, 20f, 20f);
                    T(0f, 0.22f, p =>
                    {
                        if (!k) return;
                        var pos = Vector2.Lerp(nozzle, to + jit * 0.5f, p);
                        float sz = Mathf.Lerp(22f, 10f, p);
                        Put(kr, pos.x, pos.y, sz, sz);
                        k.color = new Color(1f, Mathf.Lerp(0.97f, 0.7f, p), Mathf.Lerp(0.75f, 0.2f, p), 1f - p * p);
                    }, () => { if (k) Kill(k.gameObject); });
                });
            }
        }

        /// <summary>Banda kızarma: gövde turuncuya döner, üstünden kıvılcım ve sonra duman yükselir.</summary>
        private void ScorchTape(int t, float at)
        {
            var v = _view[t];
            if (v == null || !v.BodyImg) return;
            // Kızarma katmanı: gövde görselinin turuncu kopyası üstte belirir (rengi karartmadan).
            var hot = UiFactory.Image("Scorch", v.Body, v.BodyImg.sprite, new Color(1f, 0.55f, 0.15f, 0f));
            hot.type = v.BodyImg.type; hot.raycastTarget = false;
            UiFactory.Stretch(hot.rectTransform);
            hot.transform.SetAsLastSibling();
            T(at, 0.4f, p => { if (hot) hot.color = new Color(1f, 0.8f + 0.06f * Mathf.Sin(p * 18f), 0.45f, 0.5f * p); });
            var c = TapeCenter(t);
            bool horiz = _lv.Tapes[t].Dir.x != 0;
            float L = v.L;
            for (int q = 0; q < 8; q++)
            {
                int qq = q + t * 7;
                float f = ((qq * 37) % 9) / 8f - 0.5f;
                var p0 = c + (horiz ? new Vector2(f * L * 0.8f, 0f) : new Vector2(0f, f * L * 0.8f));
                After(at + 0.1f + 0.04f * q, () =>
                {
                    var sp = UiFactory.Image("Ember", _fx, UiArt.Circle, new Color(1f, 0.8f, 0.3f, 0f));
                    sp.raycastTarget = false;
                    var sr = Put(sp.rectTransform, p0.x, p0.y, 16f, 16f);
                    float dx = ((qq * 17) % 7 - 3) * 14f;
                    T(0f, 0.5f, p =>
                    {
                        if (!sp) return;
                        Put(sr, p0.x + dx * p, p0.y - 120f * GlassArt.EO(p), 16f * (1f - p * 0.6f), 16f * (1f - p * 0.6f));
                        sp.color = new Color(1f, Mathf.Lerp(0.85f, 0.35f, p), 0.2f, 1f - p);
                    }, () => { if (sp) Kill(sp.gameObject); });
                });
                if (q < 4)
                    After(at + 0.5f + 0.08f * q, () =>
                    {
                        var sm = UiFactory.Image("Smoke", _fx, UiArt.Circle, new Color(0.55f, 0.58f, 0.6f, 0f));
                        sm.raycastTarget = false;
                        var smr = Put(sm.rectTransform, p0.x, p0.y, 40f, 40f);
                        T(0f, 0.8f, p =>
                        {
                            if (!sm) return;
                            float s = Mathf.Lerp(40f, 130f, p);
                            Put(smr, p0.x + 20f * Mathf.Sin(p * 4f + qq), p0.y - 160f * p, s, s);
                            sm.color = new Color(0.55f, 0.58f, 0.6f, 0.35f * Mathf.Sin(p * Mathf.PI));
                        }, () => { if (sm) Kill(sm.gameObject); });
                    });
            }
        }
    }
}
