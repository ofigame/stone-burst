using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Kenar borusu görünümü (kullanıcı 2026-12-13: "su boruları taşların altından değil, tahtanın kenarlarından borular ile
    /// gitsin"; "vanalar hareketli olsun büyüyüp küçülsünler"; oyuncu ne yapacağını bilmeli). Boru tahtanın dışında, kaynak
    /// deposundan tahliyeye. Oyuncuya aktarım (ChatGPT ile birlikte, 2026-12-13): yalnız sıradaki vana nabız gibi atar ve altın
    /// parlar, sonrakiler mat, açılanlar camgöbeği; vanayı açan kenar hücreleri hareketli altın çerçeveyle işaretli; su ilk kapalı
    /// vanada dalgalanır, arkası kuru; vana açılınca kol 90° döner, kıvılcım saçar, su ilerler; son vanada boru boyunca ışık
    /// dalgası, tahliyeden damlalar hedefe uçar ve +N görünür. Bölüm başında su ilk vanaya koşar, el vanayı açan hamleyi gösterir.
    /// Görseller blok indirmenin su parçaları (DropHud: kapsül depo, vana, tahliye, el).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private sealed class TapView
        {
            public RectTransform Root, Handle;
            public Image Body, Glow;
            public Image[] Pips;
            public Vector2 At;        // borudaki nokta (kök birimi)
            public float Dist;        // borunun başından uzaklık (px)
            public float Rot;         // boru yönü (derece)
            public Vector2 Out;       // tahtadan dışarı birim yön
        }

        private readonly List<Vector2> _pipePts = new List<Vector2>();
        private readonly List<float> _pipeCum = new List<float>();
        private readonly List<TapView> _tapViews = new List<TapView>();
        private readonly List<(RectTransform rt, Image img, float d0, float len)> _waterSegs = new List<(RectTransform, Image, float, float)>();
        private readonly List<(Image img, float d)> _waterJoints = new List<(Image, float)>();
        private readonly List<Image> _shineDots = new List<Image>();
        private readonly List<Image> _trigBars = new List<Image>();
        private RectTransform _pipeRoot, _trigDot, _pipeTank, _pipeDrain;
        private float _waterLen, _waterTarget, _pipeT, _pipeWave = -1f, _bubbleT, _trigLen;
        private readonly List<Vector2> _trigPts = new List<Vector2>();
        private int _pipeFrontShown;
        private bool _pipeIntroDone;
        private int _pipeIntroFor;

        private bool PipeMode => E != null && E.HasPipe;

        /// <summary>Boru için yerleşim payı (hücre adımı): üstte depo, altta tahliye.</summary>
        /// <summary>Kullanıcı 2026-12-13: "bazı şeyleri çok küçük yapıyorsun, dengeli ölçülendirme yap": boru ~0,4 hücre kalın,
        /// vana ~1,5 hücre, depo ~2,4 hücre, tahliye ~1,5 hücre; yer için tahta biraz küçülür.</summary>
        private const float PipeExtraTop = 1.35f, PipeExtraBottom = 1.15f, PipeExtraSide = 0.4f;

        private static readonly Color PipeWaterC = new Color(0.28f, 0.78f, 1f, 1f);
        private static readonly Color PipeGold = new Color(1f, 0.8f, 0.25f, 1f);

        private static Sprite DropHud(string n) => Resources.Load<Sprite>("DropHud/" + n);

        // ---- kurulum --------------------------------------------------------------------------------------------------

        private void BuildPipe()
        {
            _pipePts.Clear(); _pipeCum.Clear(); _tapViews.Clear(); _trigPts.Clear();
            _pipeRoot = _trigDot = _pipeTank = _pipeDrain = null;
            if (!PipeMode) return;
            var L = Layout; var e = E; var pp = e.Level.Pipe;
            float P = L.Cell + SwipeLayout.CellGap;
            float off = P * 0.72f;                                  // boru ekseni çerçevenin dışında
            float gx0 = L.Grid.X - off, gx1 = L.Grid.XMax + off, gy0 = L.Grid.Y - off, gy1 = L.Grid.YMax + off;
            Vector2 Spot(char side, int idx)
            {
                var (cx, cy) = L.CellCenter(side == 'R' ? e.Cols - 1 : side == 'L' ? 0 : idx, side == 'T' ? 0 : side == 'B' ? e.Rows - 1 : idx);
                return side switch { 'T' => new Vector2(cx, gy1), 'B' => new Vector2(cx, gy0), 'R' => new Vector2(gx1, cy), _ => new Vector2(gx0, cy) };
            }
            Vector2 OutDir(char side) => side switch { 'T' => Vector2.up, 'B' => Vector2.down, 'R' => Vector2.right, _ => Vector2.left };

            // Yol: kaynak ağzı → kenar noktası → köşeler (boru yönünde, tahliyeden önce) → tahliye noktası → tahliye ağzı.
            float per = 2f * (e.Rows + e.Cols);
            float dOut = e.PipeDistance(pp.OutSide, pp.OutIdx), sSrc = e.PerimeterPos(pp.SrcSide, pp.SrcIdx);
            var corners = new List<(float d, Vector2 p)>();
            var cs = new[] { (0f, new Vector2(gx0, gy1)), ((float)e.Cols, new Vector2(gx1, gy1)), ((float)(e.Cols + e.Rows), new Vector2(gx1, gy0)), ((float)(2 * e.Cols + e.Rows), new Vector2(gx0, gy0)) };
            foreach (var (s, p) in cs)
            {
                float d = pp.Ccw ? sSrc - s : s - sSrc;
                d %= per; if (d < 0) d += per;
                if (d > 0f && d < dOut) corners.Add((d, p));
            }
            corners.Sort((a, b) => a.d.CompareTo(b.d));
            var raw = new List<Vector2>();
            var srcAt = Spot(pp.SrcSide, pp.SrcIdx); var outAt = Spot(pp.OutSide, pp.OutIdx);
            raw.Add(srcAt + OutDir(pp.SrcSide) * P * 0.55f);
            raw.Add(srcAt);
            foreach (var c in corners) raw.Add(c.p);
            raw.Add(outAt);
            raw.Add(outAt + OutDir(pp.OutSide) * P * 0.45f);
            // Köşeler yuvarlak (boru bükümü).
            float rad = P * 0.42f;
            _pipePts.Add(raw[0]);
            for (int i = 1; i < raw.Count - 1; i++)
            {
                Vector2 a = raw[i - 1], c = raw[i], b = raw[i + 1];
                float ra = Mathf.Min(rad, (a - c).magnitude * 0.5f), rb = Mathf.Min(rad, (b - c).magnitude * 0.5f);
                Vector2 p0 = c + (a - c).normalized * ra, p1 = c + (b - c).normalized * rb;
                if (Mathf.Abs(Vector2.Dot((a - c).normalized, (b - c).normalized)) > 0.99f) { _pipePts.Add(c); continue; }
                for (int k = 0; k <= 6; k++) { float t = k / 6f; _pipePts.Add((1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * c + t * t * p1); }
            }
            _pipePts.Add(raw[raw.Count - 1]);
            _pipeCum.Add(0f);
            for (int i = 1; i < _pipePts.Count; i++) _pipeCum.Add(_pipeCum[i - 1] + (_pipePts[i] - _pipePts[i - 1]).magnitude);

            _pipeRoot = UiFactory.Rect("Pipe", _root);
            UiFactory.Stretch(_pipeRoot);
            // Gövde: koyu kenar, bakır, cam kanal; ortada açık bakır parıltısı.
            _waterSegs.Clear(); _waterJoints.Clear(); _shineDots.Clear(); _trigBars.Clear();
            PipeStrip("PipeRim", P * 0.46f, new Color(0.25f, 0.11f, 0.04f, 1f));
            PipeStrip("PipeCopper", P * 0.4f, new Color(0.84f, 0.48f, 0.2f, 1f));
            PipeStrip("PipeSheen", P * 0.16f, new Color(1f, 0.8f, 0.52f, 1f));
            PipeStrip("PipeGlass", P * 0.24f, new Color(0.07f, 0.1f, 0.2f, 1f));
            // Su: parça başına sol ucundan uzayan şerit; eklemlerde yuvarlak.
            for (int i = 1; i < _pipePts.Count; i++)
            {
                Vector2 a = _pipePts[i - 1], b = _pipePts[i];
                float len = (b - a).magnitude;
                if (len < 0.5f) continue;
                var img = UiFactory.Image("Water", _pipeRoot, null, PipeWaterC);
                img.raycastTarget = false;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = Vector2.zero; rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = a; rt.sizeDelta = new Vector2(0f, P * 0.19f);
                rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2((b - a).y, (b - a).x) * Mathf.Rad2Deg);
                _waterSegs.Add((rt, img, _pipeCum[i - 1], len));
                var j = UiFactory.Image("WaterJ", _pipeRoot, UiArt.Circle, PipeWaterC);
                j.raycastTarget = false;
                Place(j.rectTransform, b.x, b.y, P * 0.19f, P * 0.19f);
                _waterJoints.Add((j, _pipeCum[i]));
            }
            for (int k = 0; k < 64; k++)
            {
                var d = UiFactory.Image("Shine", _pipeRoot, FxKit.Glow, new Color(0.8f, 0.97f, 1f, 0f));
                d.raycastTarget = false;
                if (FxKit.Additive != null) d.material = FxKit.Additive;
                Place(d.rectTransform, 0f, 0f, P * 0.55f, P * 0.3f);
                _shineDots.Add(d);
            }
            // Bakır bilezikler: düz parçalarda hücre başına bir.
            for (float d = P * 0.7f; d < _pipeCum[_pipeCum.Count - 1] - P * 0.3f; d += P)
            {
                var (pt, dir) = PipeAt(d);
                bool bend = false;
                for (int i = 1; i < _pipePts.Count - 1 && !bend; i++) if (Mathf.Abs(_pipeCum[i] - d) < P * 0.35f && (_pipePts[i + 1] - _pipePts[i]).normalized != (_pipePts[i] - _pipePts[i - 1]).normalized) bend = true;
                if (bend) continue;
                var band = UiFactory.Image("Band", _pipeRoot, UiArt.Box, new Color(0.6f, 0.32f, 0.13f, 1f), true);
                band.raycastTarget = false;
                Place(band.rectTransform, pt.x, pt.y, P * 0.13f, P * 0.56f);
                band.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
                var hi = UiFactory.Image("BandHi", band.transform, UiArt.Box, new Color(1f, 0.78f, 0.45f, 0.8f), true);
                hi.raycastTarget = false;
                UiFactory.Stretch(hi.rectTransform, P * 0.03f, P * 0.03f, P * 0.04f, P * 0.04f);
            }
            // Kaynak deposu (blok indirmenin kapsülü, su mavisi) ve tahliye ağzı.
            var od = OutDir(pp.SrcSide);
            var tank = UiFactory.Image("PipeTank", _pipeRoot, DropHud("capsule"), new Color(0.42f, 0.86f, 1f, 1f));
            tank.raycastTarget = false; tank.preserveAspect = true;
            var tc = raw[0] + od * P * 0.4f;
            Place(tank.rectTransform, tc.x, tc.y, P * 3.3f, P * 0.88f);
            tank.rectTransform.localRotation = Quaternion.Euler(0, 0, pp.SrcSide == 'T' || pp.SrcSide == 'B' ? 0f : 90f);
            _pipeTank = tank.rectTransform;
            var dr = UiFactory.Image("PipeDrain", _pipeRoot, DropHud("water_drain"), Color.white);
            dr.raycastTarget = false; dr.preserveAspect = true;
            var dc = raw[raw.Count - 1] + OutDir(pp.OutSide) * P * 0.2f;
            Place(dr.rectTransform, dc.x, dc.y, P * 1.9f, P * 1f);
            dr.rectTransform.localRotation = Quaternion.Euler(0, 0, pp.OutSide == 'B' ? 0f : pp.OutSide == 'T' ? 180f : pp.OutSide == 'R' ? 90f : -90f);
            _pipeDrain = dr.rectTransform;

            // Vanalar: borunun üstünde, alt ağzı tahtaya bakar.
            for (int i = 0; i < e.TapCount; i++)
            {
                var tp = e.TapAt(i);
                var at = Spot(tp.Side, tp.Idx);
                var v = new TapView { At = at, Dist = PipeDist(at), Out = OutDir(tp.Side) };
                v.Rot = tp.Side == 'T' ? 0f : tp.Side == 'B' ? 180f : tp.Side == 'R' ? -90f : 90f;
                v.Root = UiFactory.Rect("Tap" + i, _pipeRoot);
                Place(v.Root, at.x, at.y, P * 2f, P * 0.94f);
                v.Root.localRotation = Quaternion.Euler(0, 0, v.Rot);
                v.Glow = UiFactory.Image("Glow", v.Root, FxKit.Glow, new Color(PipeGold.r, PipeGold.g, PipeGold.b, 0f));
                v.Glow.raycastTarget = false;
                if (FxKit.Additive != null) v.Glow.material = FxKit.Additive;
                Place(v.Glow.rectTransform, P * 1f, P * 0.47f, P * 3f, P * 3f);
                v.Body = UiFactory.Image("Valve", v.Root, DropHud("water_valve"), Color.white);
                v.Body.raycastTarget = false; v.Body.preserveAspect = false;
                // Görselde boru ekseni üstten %36'da; ekseni boru çizgisine oturt.
                Place(v.Body.rectTransform, P * 1f, P * 0.47f - P * 0.94f * (0.5f - 0.36f), P * 2f, P * 0.94f);
                v.Handle = UiFactory.Rect("Handle", v.Root);
                Place(v.Handle, P * 1f, P * 0.47f, P * 1f, P * 0.2f);
                var hs = UiFactory.Image("HandleShade", v.Handle, UiArt.Box, new Color(0.3f, 0.14f, 0.02f, 1f), true);
                hs.raycastTarget = false; UiFactory.Stretch(hs.rectTransform);
                var hg = UiFactory.Image("HandleGold", v.Handle, UiArt.Box, new Color(1f, 0.82f, 0.3f, 1f), true);
                hg.raycastTarget = false; UiFactory.Stretch(hg.rectTransform, P * 0.02f, P * 0.02f, P * 0.025f, P * 0.025f);
                int max = e.TapMaxHp(i);
                v.Pips = new Image[max > 1 ? max : 0];
                for (int k = 0; k < v.Pips.Length; k++)
                {
                    var pip = UiFactory.Image("Pip", v.Root, UiArt.Circle, PipeGold);
                    pip.raycastTarget = false;
                    Place(pip.rectTransform, P * 1f + (k - (max - 1) * 0.5f) * P * 0.32f, P * 0.94f + P * 0.1f, P * 0.26f, P * 0.26f);
                    v.Pips[k] = pip;
                }
                _tapViews.Add(v);
                TapLook(i, e.TapHp(i), true);
            }

            // Sıradaki vananın tetik hücreleri: taşların üstünde hareketli altın çerçeve.
            for (int k = 0; k < 8; k++)
            {
                var bar = UiFactory.Image(k < 4 ? "TrigGlow" : "TrigLine", _pipeRoot, null, k < 4 ? new Color(1f, 0.72f, 0.2f, 0.45f) : PipeGold);
                bar.raycastTarget = false;
                if (k < 4 && FxKit.Additive != null) bar.material = FxKit.Additive;
                _trigBars.Add(bar);
            }
            var dot = UiFactory.Image("TrigDot", _pipeRoot, FxKit.Glow, new Color(1f, 0.95f, 0.7f, 1f));
            dot.raycastTarget = false;
            if (FxKit.Additive != null) dot.material = FxKit.Additive;
            Place(dot.rectTransform, 0f, 0f, P * 0.6f, P * 0.6f);
            _trigDot = dot.rectTransform;

            _pipeFrontShown = e.PipeFront;
            _waterTarget = WaterTargetFor(_pipeFrontShown);
            bool intro = !_pipeIntroDone || _pipeIntroFor != e.Level.Id;
            intro &= e.Turns == 0 && e.Result == SwResult.Playing;
            _waterLen = intro ? 0f : _waterTarget;
            SetTrigger(_pipeFrontShown);
            if (intro) { _pipeIntroDone = true; _pipeIntroFor = e.Level.Id; Go(PipeIntro()); }
        }

        /// <summary>Boru katmanı: parça başına döndürülmüş dikdörtgen, eklemlerde daire (kesintisiz büküm).</summary>
        private void PipeStrip(string name, float w, Color c)
        {
            for (int i = 1; i < _pipePts.Count; i++)
            {
                Vector2 a = _pipePts[i - 1], b = _pipePts[i];
                float len = (b - a).magnitude;
                if (len < 0.5f) continue;
                var img = UiFactory.Image(name, _pipeRoot, null, c);
                img.raycastTarget = false;
                var m = (a + b) * 0.5f;
                Place(img.rectTransform, m.x, m.y, len + 1f, w);
                img.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2((b - a).y, (b - a).x) * Mathf.Rad2Deg);
                if (i < _pipePts.Count - 1)
                {
                    var j = UiFactory.Image(name + "J", _pipeRoot, UiArt.Circle, c);
                    j.raycastTarget = false;
                    Place(j.rectTransform, b.x, b.y, w, w);
                }
            }
        }

        private UiLine PipeLine(string name, bool hard, bool additive)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(_pipeRoot, false);
            Place(rt, 0f, 0f, 0f, 0f);
            var l = go.AddComponent<UiLine>();
            l.raycastTarget = false; l.Hard = hard;
            if (additive && FxKit.Additive != null) l.material = FxKit.Additive;
            return l;
        }

        /// <summary>Boru üstünde d px uzaklıktaki nokta ve yön.</summary>
        private (Vector2 p, Vector2 dir) PipeAt(float d)
        {
            int n = _pipePts.Count;
            if (n < 2) return (Vector2.zero, Vector2.right);
            d = Mathf.Clamp(d, 0f, _pipeCum[n - 1]);
            for (int i = 1; i < n; i++)
            {
                if (_pipeCum[i] < d && i < n - 1) continue;
                float seg = _pipeCum[i] - _pipeCum[i - 1];
                float t = seg > 0.001f ? (d - _pipeCum[i - 1]) / seg : 0f;
                var dir = (_pipePts[i] - _pipePts[i - 1]).normalized;
                return (Vector2.Lerp(_pipePts[i - 1], _pipePts[i], t), dir);
            }
            return (_pipePts[n - 1], Vector2.right);
        }

        /// <summary>Noktanın boru üstündeki uzaklığı (en yakın parça).</summary>
        private float PipeDist(Vector2 p)
        {
            float best = float.MaxValue, at = 0f;
            for (int i = 1; i < _pipePts.Count; i++)
            {
                Vector2 a = _pipePts[i - 1], b = _pipePts[i], ab = b - a;
                float t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                float dd = (a + ab * t - p).sqrMagnitude;
                if (dd < best) { best = dd; at = _pipeCum[i - 1] + ab.magnitude * t; }
            }
            return at;
        }

        private float PipeTotal => _pipeCum.Count > 0 ? _pipeCum[_pipeCum.Count - 1] : 0f;

        /// <summary>Su cephesi: ilk kapalı vananın hemen önü; hepsi açıksa tahliye.</summary>
        private float WaterTargetFor(int front)
        {
            if (front >= _tapViews.Count) return PipeTotal;
            return Mathf.Max(0f, _tapViews[front].Dist - (Layout.Cell + SwipeLayout.CellGap) * 0.42f);
        }

        /// <summary>Vana görünümü: can göstergesi, kol yönü, renk.</summary>
        private void TapLook(int i, int hp, bool instant)
        {
            var v = _tapViews[i];
            for (int k = 0; k < v.Pips.Length; k++) v.Pips[k].color = k < hp ? PipeGold : new Color(0.25f, 0.2f, 0.3f, 0.9f);
            if (hp <= 0) v.Handle.localRotation = Quaternion.identity;               // kol boruya paralel: açık
            else v.Handle.localRotation = Quaternion.Euler(0, 0, 90f);            // kol boruya dik: kapalı
        }

        /// <summary>Sıradaki vananın tetik hücreleri çevresine çerçeve (taşların üstünde).</summary>
        private void SetTrigger(int front)
        {
            _trigPts.Clear(); _trigLen = 0f;
            if (_trigBars.Count == 0) return;
            foreach (var b in _trigBars) b.gameObject.SetActive(false);
            if (front < E.TapCount)
            {
                var L = Layout;
                float xmin = float.MaxValue, xmax = float.MinValue, ymin = float.MaxValue, ymax = float.MinValue;
                foreach (var q in E.TapTriggers(front))
                {
                    var (x, y) = L.CellCenter(q.C, q.R);
                    xmin = Mathf.Min(xmin, x); xmax = Mathf.Max(xmax, x); ymin = Mathf.Min(ymin, y); ymax = Mathf.Max(ymax, y);
                }
                float h = L.Cell * 0.5f + 1f;
                xmin -= h; xmax += h; ymin -= h; ymax += h;
                _trigPts.Add(new Vector2(xmin, ymin)); _trigPts.Add(new Vector2(xmin, ymax)); _trigPts.Add(new Vector2(xmax, ymax));
                _trigPts.Add(new Vector2(xmax, ymin)); _trigPts.Add(new Vector2(xmin, ymin));
                for (int i = 1; i < _trigPts.Count; i++) _trigLen += (_trigPts[i] - _trigPts[i - 1]).magnitude;
                for (int k = 0; k < 4; k++)
                {
                    Vector2 a = _trigPts[k], b = _trigPts[k + 1], m = (a + b) * 0.5f;
                    bool hz = Mathf.Abs(a.y - b.y) < 1f;
                    float len = (b - a).magnitude, g = L.Cell * 0.26f, t = L.Cell * 0.085f;
                    var glow = _trigBars[k]; glow.gameObject.SetActive(true);
                    Place(glow.rectTransform, m.x, m.y, hz ? len + g : g, hz ? g : len + g);
                    var line = _trigBars[k + 4]; line.gameObject.SetActive(true);
                    Place(line.rectTransform, m.x, m.y, hz ? len + t : t, hz ? t : len + t);
                }
            }
            if (_trigDot) _trigDot.gameObject.SetActive(_trigPts.Count > 0);
        }

        private Vector2 TrigAt(float d)
        {
            for (int i = 1; i < _trigPts.Count; i++)
            {
                float seg = (_trigPts[i] - _trigPts[i - 1]).magnitude;
                if (d <= seg) return Vector2.Lerp(_trigPts[i - 1], _trigPts[i], seg > 0f ? d / seg : 0f);
                d -= seg;
            }
            return _trigPts.Count > 0 ? _trigPts[0] : Vector2.zero;
        }

        // ---- kare güncellemesi ------------------------------------------------------------------------------------------

        private void PipeTick(float dt)
        {
            if (_pipeRoot == null || !PipeMode) return;
            _pipeT += dt;
            float P = Layout.Cell + SwipeLayout.CellGap;
            // Su cephesi hedefe akar (boru basıncı: hızlı başlar, yavaşlar).
            if (!Mathf.Approximately(_waterLen, _waterTarget))
                _waterLen = Mathf.MoveTowards(_waterLen, _waterTarget, Mathf.Max(P * 4f, Mathf.Abs(_waterTarget - _waterLen) * 3.5f) * dt);
            bool open = _pipeFrontShown >= _tapViews.Count;
            // Su şeridi (parça parça uzar) ve üstünde akan parıltı (açıkken hızlı akış, bekliyorken cephede dalgalanma).
            foreach (var (rt, img, d0, len) in _waterSegs)
                if (rt) rt.sizeDelta = new Vector2(Mathf.Clamp(_waterLen - d0, 0f, len + 1f), rt.sizeDelta.y);
            foreach (var (img, d) in _waterJoints) if (img) img.enabled = _waterLen > d;
            float gap = P * 0.9f, speed = open ? P * 3.2f : P * 0.5f;
            for (int k = 0; k < _shineDots.Count; k++)
            {
                var dot = _shineDots[k];
                float d = Mathf.Repeat(_pipeT * speed, gap) + k * gap;
                if (!open) d = _waterLen - P * 0.25f - k * P * 0.35f + Mathf.Sin(_pipeT * 6f + k) * P * 0.12f;
                bool on = d >= 0f && d <= _waterLen && (open || k < 3);
                float a = 0f;
                if (on) a = open ? 0.75f : 0.5f;
                if (_pipeWave >= 0f && on) a = Mathf.Max(a, Mathf.Clamp01(1f - Mathf.Abs(d - _pipeWave) / (P * 1.5f)) * 1.2f);
                dot.enabled = on;
                if (!on) continue;
                var (p, dir) = PipeAt(d);
                dot.rectTransform.anchoredPosition = p;
                dot.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
                dot.color = new Color(0.8f, 0.97f, 1f, Mathf.Clamp01(a));
            }
            // Vanalar: sıradaki nabız gibi atar (büyüyüp küçülür) ve altın parlar; sonrakiler mat; açılanlar camgöbeği.
            for (int i = 0; i < _tapViews.Count; i++)
            {
                var v = _tapViews[i];
                if (!v.Root) continue;
                bool opened = E.TapHp(i) <= 0;
                bool active = i == _pipeFrontShown;
                float s = active ? 1f + 0.13f * (0.5f + 0.5f * Mathf.Sin(_pipeT * 5.5f)) : 1f;
                v.Root.localScale = new Vector3(s, s, 1f);
                v.Body.color = opened ? new Color(0.85f, 1f, 1f, 1f) : active ? Color.white : new Color(0.62f, 0.6f, 0.68f, 1f);
                var gc = opened ? new Color(0.3f, 0.9f, 1f, 0.35f) : active ? new Color(1f, 0.78f, 0.25f, 0.45f + 0.4f * (0.5f + 0.5f * Mathf.Sin(_pipeT * 5.5f))) : new Color(0f, 0f, 0f, 0f);
                v.Glow.color = gc;
            }
            // Tetik çerçevesi: nabız ve çevresinde dolaşan ışık.
            if (_trigPts.Count > 0)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(_pipeT * 5.5f);
                for (int b = 0; b < 4 && b < _trigBars.Count; b++) _trigBars[b].color = new Color(1f, 0.72f, 0.2f, 0.25f + 0.5f * k);
                for (int b = 4; b < _trigBars.Count; b++) _trigBars[b].color = new Color(1f, 0.82f + 0.15f * k, 0.3f + 0.4f * k, 1f);
                if (_trigDot) _trigDot.anchoredPosition = TrigAt(Mathf.Repeat(_pipeT * Layout.Cell * 2.6f, Mathf.Max(1f, _trigLen)));
            }
            // Bekleyen su: cephede kabarcık; açık boru: tahliyede sıçrama.
            _bubbleT += dt;
            if (_bubbleT > (open ? 0.07f : 0.16f) && _waterLen > 1f && !ReducedMotion)
            {
                _bubbleT = 0f;
                var (p, dir) = PipeAt(_waterLen);
                if (open)
                {
                    var dp = _pipePts[_pipePts.Count - 1];
                    PEmit(FxKit.Dot, false, dp, new Vector2(R(-1f, 1f), R(0.6f, 1.6f)) * P, R(0.35f, 0.55f), P * 0.12f, P * 0.04f,
                        new Color(0.7f, 0.95f, 1f, 0.95f), new Color(0.3f, 0.8f, 1f, 0f), gravity: -P * 6f, drag: 1.5f);
                }
                else
                {
                    var side = new Vector2(-dir.y, dir.x);
                    PEmit(FxKit.Dot, true, p - dir * P * 0.05f + side * R(-0.05f, 0.05f) * P, (-dir * R(0.1f, 0.4f) + side * R(-0.3f, 0.3f)) * P, R(0.3f, 0.5f),
                        P * R(0.08f, 0.14f), P * 0.03f, new Color(0.85f, 0.98f, 1f, 0.9f), new Color(0.5f, 0.9f, 1f, 0f), drag: 2f);
                }
            }
        }

        // ---- hamle sonucu -------------------------------------------------------------------------------------------------

        private IEnumerator PlayPipe(SwPipeStep st)
        {
            if (_tapViews.Count == 0 || st == null) yield break;
            float P = Layout.Cell + SwipeLayout.CellGap;
            bool anyHit = false;
            for (int i = 0; i < _tapViews.Count && i < st.HpBefore.Length; i++)
            {
                if (st.HpAfter[i] >= st.HpBefore[i]) continue;
                anyHit = true;
                var v = _tapViews[i];
                bool opened = st.HpAfter[i] <= 0;
                Sfx?.Invoke(opened ? "star-gain" : "crate-armor");
                HapticLevel(opened ? 2 : 1);
                PFlash(v.At, opened ? new Color(1f, 0.85f, 0.35f) : new Color(1f, 0.7f, 0.3f), opened ? 2.4f : 1.4f, 0.4f, 0.9f);
                PRing(v.At, PipeGold, 0.3f, opened ? 2.2f : 1.3f, 0.45f, 0.9f);
                int n = opened ? 26 : 10;
                for (int k = 0; k < n; k++)
                {
                    float a = R(0f, Mathf.PI * 2f);
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) + v.Out * 0.6f;
                    PEmit(FxKit.Star, true, v.At, d.normalized * P * R(2f, 4.5f), R(0.4f, 0.7f), P * R(0.18f, 0.32f), P * 0.04f,
                        new Color(1f, 0.95f, 0.6f, 1f), new Color(1f, 0.7f, 0.2f, 0f), gravity: -P * 4f, drag: 2.2f, rot: R(0f, 360f), rotVel: R(-400f, 400f));
                }
                // Kol: kapalıda sarsılır; açılışta 90° döner, vana sıçrar.
                var h = v.Handle; var root = v.Root;
                if (opened)
                {
                    Go(ShakeFx(P * 0.06f, 0.25f));
                    yield return Tween(0.32f, t =>
                    {
                        if (h) h.localRotation = Quaternion.Euler(0, 0, 90f * (1f - EaseOut(t)));
                        if (root) root.localScale = Vector3.one * (1f + 0.35f * Mathf.Sin(t * Mathf.PI));
                    });
                    for (int k = 0; k < 8; k++)
                        PEmit(FxKit.Dot, false, v.At, (v.Out * R(0.5f, 1.4f) + new Vector2(R(-1f, 1f), R(-1f, 1f)) * 0.8f) * P * 2f, R(0.35f, 0.55f),
                            P * 0.14f, P * 0.04f, new Color(0.7f, 0.95f, 1f, 1f), new Color(0.3f, 0.8f, 1f, 0f), gravity: -P * 6f, drag: 1.8f);
                }
                else
                {
                    yield return Tween(0.24f, t => { if (h) h.localRotation = Quaternion.Euler(0, 0, 90f + Mathf.Sin(t * Mathf.PI * 4f) * 14f * (1f - t)); });
                }
                TapLook(i, st.HpAfter[i], false);
            }
            if (st.FrontAfter != _pipeFrontShown)
            {
                _pipeFrontShown = st.FrontAfter;
                _waterTarget = WaterTargetFor(_pipeFrontShown);
                SetTrigger(_pipeFrontShown);
                Sfx?.Invoke("booster-recolor");
                bool open = _pipeFrontShown >= _tapViews.Count;
                if (open) _pipeWave = 0f;
                for (float w = 0f; w < 0.9f && Mathf.Abs(_waterLen - _waterTarget) > P * 0.2f; w += Time.deltaTime) yield return null;
                if (open && !ReducedMotion)
                {
                    var dp = _pipePts[_pipePts.Count - 1];
                    PFlash(dp, PipeWaterC, 2.4f, 0.5f, 0.9f);
                    PRing(dp, PipeWaterC, 0.4f, 2.4f, 0.5f, 0.9f);
                }
            }
            else if (anyHit) yield return Wait(0.1f);
            // Açık boru: tahliyeden damlalar hedefe uçar, +N yazısı.
            if (st.Units > 0 && st.Goal >= 0)
            {
                var dp = _pipePts[_pipePts.Count - 1];
                FloatText(dp + Vector2.up * P * 0.2f, "+" + st.Units);
                for (int u = 0; u < st.Units && u < 8; u++)
                {
                    if (st.Goal >= _goalIcons.Length || _goalIcons[st.Goal] == null) break;
                    var g = UiFactory.Image("Drop", _fx, GoalSprite('w'), Color.white);
                    g.raycastTarget = false; g.preserveAspect = true;
                    Place(g.rectTransform, dp.x, dp.y, _stoneSize * 0.6f, _stoneSize * 0.6f);
                    Go(FlyLater(g.rectTransform, st.Goal, u * 0.07f));
                }
            }
        }

        private void FloatText(Vector2 at, string s)
        {
            if (_fx == null) return;
            var t = UiFactory.Title("Plus", _fx, s, Mathf.RoundToInt(Layout.Cell * 0.5f), Color.white, new Color(0.05f, 0.3f, 0.6f, 1f));
            t.raycastTarget = false;
            Place(t.rectTransform, at.x, at.y, Layout.Cell * 2f, Layout.Cell * 0.8f);
            var rt = t.rectTransform;
            Go(FloatUp(rt, t));
        }

        private IEnumerator FloatUp(RectTransform rt, TMPro.TMP_Text t)
        {
            var p0 = rt.anchoredPosition;
            yield return Tween(0.9f, k =>
            {
                if (!rt) return;
                rt.anchoredPosition = p0 + Vector2.up * Layout.Cell * 0.9f * EaseOut(k);
                rt.localScale = Vector3.one * (k < 0.2f ? Mathf.Lerp(0.5f, 1.15f, k / 0.2f) : 1f);
                t.alpha = k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f;
            });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        // ---- bölüm başı tanıtımı ----------------------------------------------------------------------------------------

        /// <summary>
        /// İlk 5 saniye (ChatGPT önerisi, 2026-12-13): su depodan ilk kapalı vanaya koşar ve çarpar, vana sarsılır, tetik hücreleri
        /// parlar, yazı belirir, el vanayı açan hamleyi iki kez gösterir.
        /// </summary>
        private IEnumerator PipeIntro()
        {
            yield return Wait(0.35f);
            if (!PipeMode || _tapViews.Count == 0) yield break;
            float P = Layout.Cell + SwipeLayout.CellGap;
            if (_pipeTank) PFlash(_pipeTank.anchoredPosition, PipeWaterC, 2.2f, 0.5f, 0.8f);
            Sfx?.Invoke("booster-recolor");
            for (float w = 0f; w < 1.6f && _waterLen < _waterTarget - P * 0.1f; w += Time.deltaTime) yield return null;
            int f = E.PipeFront;
            if (f < _tapViews.Count)
            {
                var v = _tapViews[f];
                PRing(v.At, PipeWaterC, 0.3f, 1.4f, 0.4f, 0.8f);
                var root = v.Root;
                yield return Tween(0.4f, t => { if (root) root.localRotation = Quaternion.Euler(0, 0, v.Rot + Mathf.Sin(t * Mathf.PI * 6f) * 7f * (1f - t)); });
                if (root) root.localRotation = Quaternion.Euler(0, 0, v.Rot);
            }
            Banner(Loc.T("swipe.pipe_hint"), 3.4f);
            if (E.FindTapHint(out var a, out var b)) yield return HandShow(a, b, 2);
        }

        private RectTransform _banner;

        /// <summary>Tahtanın üst kenarında kısa yönerge (taşları örtmez; dokunmayı engellemez).</summary>
        private void Banner(string text, float secs)
        {
            if (_banner) UiFactory.Kill(_banner.gameObject);
            var L = Layout;
            var bg = UiFactory.Image("PipeBanner", _root, UiArt.Box, new Color(0.08f, 0.2f, 0.42f, 0.94f), true);
            bg.raycastTarget = false;
            float w = Mathf.Min(L.Column.W - 40f, 760f), h = 92f;
            Place(bg.rectTransform, L.Column.CenterX, L.Grid.YMax - h * 0.5f - L.Cell * 0.2f, w, h);
            var t = UiFactory.Title("Text", bg.transform, text, 34, Color.white, new Color(0.02f, 0.1f, 0.25f, 1f));
            t.raycastTarget = false; t.enableAutoSizing = true; t.fontSizeMax = 34; t.fontSizeMin = 18;
            UiFactory.Stretch(t.rectTransform, 18f, 18f, 8f, 8f);
            _banner = bg.rectTransform;
            Go(BannerLife(_banner, bg, t, secs));
        }

        private IEnumerator BannerLife(RectTransform rt, Image bg, TMPro.TMP_Text t, float secs)
        {
            yield return Tween(0.25f, k => { if (rt) rt.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, EaseOut(k)); });
            yield return Wait(secs);
            var c = bg.color;
            yield return Tween(0.35f, k => { if (bg) bg.color = new Color(c.r, c.g, c.b, c.a * (1f - k)); if (t) t.alpha = 1f - k; });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        /// <summary>El a'ya iner, b'ye kaydırır (n kez); oyuncu dokununca biter.</summary>
        private IEnumerator HandShow(SwPos a, SwPos b, int times)
        {
            var spr = DropHud("hand3d");
            if (spr == null || _fx == null) yield break;
            var hand = UiFactory.Image("Hand", _fx, spr, Color.white);
            hand.raycastTarget = false; hand.preserveAspect = true;
            var rt = hand.rectTransform;
            float s = Layout.Cell * 1.1f;
            rt.pivot = new Vector2(0.38f, 0.92f); // parmak ucu
            Vector2 pa = RootPos(a.R, a.C), pb = RootPos(b.R, b.C);
            rt.anchorMin = rt.anchorMax = Vector2.zero; rt.sizeDelta = new Vector2(s, s); rt.anchoredPosition = pa;
            float idle0 = _idle;
            for (int k = 0; k < times && rt; k++)
            {
                yield return Tween(0.25f, t => { if (rt) { rt.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, t); hand.color = new Color(1, 1, 1, Mathf.Min(1f, t * 2f)); } });
                yield return Tween(0.55f, t => { if (rt) rt.anchoredPosition = Vector2.Lerp(pa, pb, t * t * (3f - 2f * t)); });
                yield return Wait(0.25f);
                yield return Tween(0.2f, t => { if (rt) hand.color = new Color(1, 1, 1, 1f - t); });
                if (rt) rt.anchoredPosition = pa;
                if (!InputOpen || _busy) break;
            }
            if (rt) UiFactory.Kill(rt.gameObject);
        }
    }
}
