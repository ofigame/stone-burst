using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-23 Tasarım V3.1 M02 fermuar + M03 iplik makarası (yapımcı onayı: "chatgpt yazmış onaylıyorum al ve başla").
    /// Fermuar: iki bandın ortak kenarında diş sırası ve tutacak; tutacak açılma yönünde sürüklenir, %50'yi geçip bırakılırsa açılır (1 hamle).
    /// Makara: makara noktasından ip yolu ve X dikişleri; makaradan ipin ters yönüne sürüklenir, %50'de erişilen dikişler açılır (1 hamle).
    /// Dokunuş yalnız yönü gösterir (tutacak yön boyunca seker).
    /// </summary>
    public sealed partial class TapeStage
    {
        private sealed class ZipView
        {
            public RectTransform Grp, Slider;
            public readonly List<RectTransform> TeethA = new List<RectTransform>(), TeethB = new List<RectTransform>();
            public readonly List<float> ToothX = new List<float>();
            public float X0, X1; // tutacak yolu (grup yereli, +x açılma yönü)
            public Vector2 Axis;  // hit yereli açılma yönü
            public int Parent;
            public Image Glow;
            public float FxUntil;
            public float UsableAt = -1f; // tutacağın açığa çıktığı an (dikkat animasyonu 350 ms sonra başlar)
        }

        private sealed class SpoolView
        {
            public RectTransform Grp, Spool, Loop;
            public Vector2 LoopBase, LoopAxis; // halka (tuval yereli) ve makaraya doğru sürükleme yönü (hit yereli)
            public readonly List<RectTransform> Cord = new List<RectTransform>();
            public readonly List<RectTransform> Stitch = new List<RectTransform>();
            public Vector2 Axis; // hit yereli sarım sürükleme yönü
            public float Spin;
            public RectTransform Caps; // V3.2 F38.4: kapalı makaranın engel bandın kenarlarından görünen başlıkları
            public bool Closed;
            public Image RingGlow;
            public bool Idling;
        }

        private ZipView[] _zipView = new ZipView[0];
        private SpoolView[] _spoolView = new SpoolView[0];

        /// <summary>Mekanik sürükleme: 0 fermuar, 1 makara; Idx dizin; Start hit yereli; P ilerleme.</summary>
        private sealed class MechDrag { public int Kind, Idx, Id; public Vector2 Start; public float P, Max = 1f, Len; public bool Moved, Ring; }
        private MechDrag _mech;

        private Vector2 HitToCanvas(Vector2 lp) => new Vector2(lp.x + 540f, BY + _lv.Rows * P / 2f - lp.y);

        private void BuildMech()
        {
            foreach (var z in _zipView) if (z != null && z.Grp) Kill(z.Grp.gameObject);
            foreach (var s in _spoolView) { if (s != null && s.Grp) Kill(s.Grp.gameObject); if (s != null && s.Caps) Kill(s.Caps.gameObject); }
            _zipView = new ZipView[_lv.Zippers.Count];
            _spoolView = new SpoolView[_lv.Spools.Count];
            for (int z = 0; z < _lv.Zippers.Count; z++) if (!_st.Zip[z]) _zipView[z] = MakeZip(z);
            for (int s = 0; s < _lv.Spools.Count; s++) if (_st.Spool[s] < _lv.Spools[s].StitchAt.Count) _spoolView[s] = MakeSpool(s);
            SpoolCaps(_st.Active, false);
            _introT0 = -100f;
            if (_spHand) Kill(_spHand.gameObject);
            _spHand = null; _spHandNext = -1f; _spHandCount = 0; _spHandEnd = -100f;
        }

        /// <summary>L541 makara tanıtımı: aşamalı kısa metinler (V3.2 F38.2).</summary>
        private const int SpoolIntroLevel = 541;

        private int SpoolBlocker(int s, bool[] active)
        {
            var sp = _lv.Spools[s];
            int top = -1;
            for (int i = 0; i < _lv.Tapes.Count; i++)
                if (active[i] && _lv.Tapes[i].Layer > sp.Layer && TapeRules.Covers(_lv.Tapes[i], sp.Dock) && (top < 0 || _lv.Tapes[i].Layer > _lv.Tapes[top].Layer)) top = i;
            return top;
        }

        /// <summary>
        /// V3.2 F38.4/6.3: makara noktası üst bir bantla örtülüyken makaranın iki ahşap başlığı bandın kenarlarından 16 px görünür
        /// (yatay bantta üst/alt, dikeyde sol/sağ). Engel kalkınca başlıklar söner, makara 1,10→1, ip boyunca ışık halkaya akar.
        /// </summary>
        private void SpoolCaps(bool[] active, bool fx)
        {
            for (int s = 0; s < _spoolView.Length; s++)
            {
                var sv = _spoolView[s];
                if (sv == null || !sv.Spool) continue;
                int b = SpoolBlocker(s, active);
                if (b >= 0 && !sv.Caps)
                {
                    var d = CellC(_lv.Spools[s].Dock);
                    sv.Caps = Put(UiFactory.Rect("SpoolCaps_" + s, _over), d.x, d.y, 86f, BodyW + 32f);
                    if (_lv.Tapes[b].Dir.x == 0) sv.Caps.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    for (int e = -1; e <= 1; e += 2)
                    {
                        // Ahşap başlık: makara görselinin yalnız uç 16 px'i (Filled kırpım), bandın kenarından dışarı taşar.
                        float edge = BodyW / 2f + 16f;
                        var cs = GlassArt.Shadow("CapShadow", sv.Caps, GlassArt.A(GlassArt.Hex(0x01212B), 0.35f), 8f);
                        var csr = cs.rectTransform;
                        csr.anchorMin = csr.anchorMax = csr.pivot = new Vector2(0.5f, 0.5f);
                        csr.sizeDelta = new Vector2(80f, 12f);
                        csr.anchoredPosition = new Vector2(0f, e * (BodyW / 2f + 2f));
                        var im = Art("CapImg", sv.Caps, "V31/Thread/Spool");
                        im.type = Image.Type.Filled;
                        im.fillMethod = Image.FillMethod.Vertical;
                        im.fillOrigin = e > 0 ? (int)Image.OriginVertical.Top : (int)Image.OriginVertical.Bottom;
                        im.fillAmount = 16f / 108f;
                        var ir = im.rectTransform;
                        ir.anchorMin = ir.anchorMax = ir.pivot = new Vector2(0.5f, 0.5f);
                        ir.sizeDelta = new Vector2(86f, 108f);
                        ir.anchoredPosition = new Vector2(0f, e * (edge - 54f));
                    }
                    sv.Closed = true;
                }
                else if (b < 0 && sv.Caps)
                {
                    var caps = sv.Caps; sv.Caps = null; sv.Closed = false;
                    var imgs = caps.GetComponentsInChildren<Image>();
                    if (!fx) { Kill(caps.gameObject); continue; }
                    T(0f, 0.12f, p => { foreach (var im in imgs) if (im) { var c = im.color; c.a = 1f - p; im.color = c; } }, () => { if (caps) Kill(caps.gameObject); });
                    var spr = sv.Spool;
                    After(0.12f, () => T(0f, 0.16f, p => { if (spr) spr.localScale = Vector3.one * Mathf.Lerp(1.10f, 1f, GlassArt.EO(p)); }));
                    var pts = new List<Vector2> { CellC(_lv.Spools[s].Dock) };
                    foreach (var c in _lv.Spools[s].Path) pts.Add(CellC(c));
                    var glow = Art("CordLight", _fx, "FX/glint");
                    var gr = Put(glow.rectTransform, pts[0].x, pts[0].y, 60f, 60f);
                    glow.color = new Color(1f, 0.95f, 0.7f, 0f);
                    var lp = sv.Loop;
                    After(0.28f, () => T(0f, 0.24f, p =>
                    {
                        if (!gr) return;
                        float u = p * (pts.Count - 1); int i0 = Mathf.Min((int)u, pts.Count - 2);
                        var q = Vector2.Lerp(pts[i0], pts[i0 + 1], u - i0);
                        gr.anchoredPosition = new Vector2(q.x, -q.y);
                        glow.color = new Color(1f, 0.95f, 0.7f, 0.9f * Mathf.Sin(p * Mathf.PI));
                    }, () =>
                    {
                        if (gr) Kill(gr.gameObject);
                        if (lp) T(0f, 0.26f, p => { if (lp) lp.localScale = Vector3.one * (1f + 0.14f * Mathf.Sin(p * Mathf.PI)); });
                    }));
                    if (_lv.Id == SpoolIntroLevel) { After(0.3f, () => FlashTip("Halkayı makaraya doğru çek!", 0f)); _spHandNext = _now + 0.65f; }
                    else if (_lv.Id == SpoolIntroLevel + 1) After(0.3f, () => FlashTip("Dikişleri çöz, bantları serbest bırak!", 0f));
                }
            }
        }

        private float _introT0 = -100f;

        // ---- V4.0 M03.5: makara el eğitimi (L541 otomatik, L542 yalnız 5 sn kararsızlıkta) ----
        private RectTransform _spHand;
        private float _spHandNext = -1f, _spHandEnd = -100f;
        private int _spHandCount;

        private void SpoolHandTick()
        {
            if (_spHand || (_lv.Id != SpoolIntroLevel && _lv.Id != SpoolIntroLevel + 1)) return;
            if (_spoolView.Length == 0 || _spoolView[0] == null || !_spoolView[0].Loop || _spoolView[0].Caps) return;
            if (_st.Spool[0] >= _lv.Spools[0].StitchAt.Count || !TapeRules.CanWind(_lv, _st, 0)) return;
            if (_busy || _mech != null || _drag != null || SheetOpenForTest) return;
            bool due = _lv.Id == SpoolIntroLevel
                ? (_spHandCount < 2 ? _spHandNext > 0f && _now >= _spHandNext : _now - _lastActAt > 6f && _now - _spHandEnd > 6f)
                : _now - _lastActAt > 5f && _now - _spHandEnd > 6f;
            if (due) SpoolHand(0);
        }

        /// <summary>
        /// El halkada belirir (250 ms), basar ve halka 0,92'ye iner (160 ms), ipin %65'i boyunca makaraya ilerler (840 ms),
        /// bırakır (250 ms), kaybolur (250 ms). Oyun durumunu değiştirmez; dokunulunca 60 ms'de kaybolur.
        /// </summary>
        private void SpoolHand(int s)
        {
            var sv = _spoolView[s];
            var sp = TapeArt.S("Tutorial/TutorialHand_Drag");
            if (!sp || !sv.Loop || !sv.Spool) return;
            _spHandCount++;
            sv.Loop.anchoredPosition = sv.LoopBase; sv.Loop.localScale = Vector3.one;
            if (sv.RingGlow) sv.RingGlow.color = new Color(1f, 1f, 1f, 0f);
            Vector2 a = _fx.InverseTransformPoint(sv.Loop.position), b = _fx.InverseTransformPoint(sv.Spool.position);
            var e = Vector2.Lerp(a, b, 0.65f);
            var root = UiFactory.Rect("SpoolHand", _fx);
            root.localPosition = Vector3.zero; root.sizeDelta = Vector2.zero;
            root.SetAsLastSibling();
            _spHand = root;
            var sh = UiFactory.Image("HandShadow", root, sp, new Color(0f, 0.1f, 0.15f, 0f));
            var hd = UiFactory.Image("Hand", root, sp, new Color(1f, 1f, 1f, 0f));
            foreach (var im in new[] { sh, hd })
            {
                im.raycastTarget = false;
                var r = im.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
                r.pivot = new Vector2(0.305f, 0.922f);
                r.sizeDelta = new Vector2(120f, 150f);
            }
            var lr = sv.Loop;
            T(0f, 1.75f, p =>
            {
                if (!root) return;
                float ms = p * 1750f;
                float alpha = ms < 250f ? ms / 250f : ms < 1500f ? 1f : 1f - (ms - 1500f) / 250f;
                float press = ms < 250f ? 0f : ms < 410f ? (ms - 250f) / 160f : ms < 1250f ? 1f : ms < 1500f ? 1f - (ms - 1250f) / 250f : 0f;
                float mv = ms < 410f ? 0f : ms < 1250f ? GlassArt.ES((ms - 410f) / 840f) : 1f;
                var pos = Vector2.Lerp(a, e, mv) + new Vector2(0f, 12f * (1f - press));
                float k = Mathf.Lerp(1.04f, 0.94f, press);
                hd.rectTransform.localPosition = pos; hd.rectTransform.localScale = Vector3.one * k;
                hd.color = new Color(1f, 1f, 1f, 0.94f * Mathf.Clamp01(alpha));
                sh.rectTransform.localPosition = pos + new Vector2(4f, -8f); sh.rectTransform.localScale = Vector3.one * k;
                sh.color = new Color(0f, 0.1f, 0.15f, 0.22f * Mathf.Clamp01(alpha));
                if (lr && _mech == null) lr.localScale = Vector3.one * Mathf.Lerp(1f, 0.92f, press);
            }, () =>
            {
                if (root) Kill(root.gameObject);
                if (_spHand == root) _spHand = null;
                if (lr && _mech == null) lr.localScale = Vector3.one;
                _spHandEnd = _now;
                if (_lv.Id == SpoolIntroLevel && _spHandCount < 2) _spHandNext = _now + 2.5f;
            });
        }

        private void HideSpoolHand()
        {
            var h = _spHand;
            if (!h) return;
            _spHand = null;
            _spHandEnd = _now;
            if (_lv.Id == SpoolIntroLevel && _spHandCount < 2) _spHandCount = 2;
            var imgs = h.GetComponentsInChildren<Image>();
            T(0f, 0.06f, p => { foreach (var im in imgs) if (im) { var c = im.color; c.a *= 1f - p; im.color = c; } }, () => { if (h) Kill(h.gameObject); });
        }

        /// <summary>
        /// F43.2 L541: makara engeli bandı 0/350/700/1050/1400 ms'de parlaklık 1/1,12/1/1,10/1 ve ölçek 1/1,018/1/1,012/1;
        /// açılışta iki döngü, sonra 5 sn hareketsizlikte tekrar.
        /// </summary>
        private void SpoolIntroPulse()
        {
            if (_lv.Id != SpoolIntroLevel || _spoolView.Length == 0 || _spoolView[0] == null || !_spoolView[0].Caps) return;
            int b = SpoolBlocker(0, _st.Active);
            if (b < 0 || _view[b] == null || !_view[b].Wrap) return;
            if (_introT0 < -50f) _introT0 = _now;
            float t = _now - _introT0, ph = -1f;
            if (t < 2.8f) ph = t % 1.4f;
            else if (_now - _lastActAt > 5f && (_now - _lastActAt - 5f) % 6f < 1.4f) ph = (_now - _lastActAt - 5f) % 6f;
            float ms = ph < 0f || _busy || _drag != null ? -1f : ph * 1000f;
            float br = 0f, sc = 0f;
            if (ms >= 0f)
            {
                float u = ms < 700f ? ms / 700f : (ms - 700f) / 700f;
                float k = Mathf.Sin(u * Mathf.PI);
                br = (ms < 700f ? 0.12f : 0.10f) * k;
                sc = (ms < 700f ? 0.018f : 0.012f) * k;
            }
            if (ms < 0f && !_introPulsing) return; // başka ışıkları (engel uyarısı) ezme
            _introPulsing = ms >= 0f;
            var v = _view[b];
            v.Wrap.localScale = Vector3.one * (1f + sc);
            if (v.Flash) v.Flash.color = new Color(1f, 1f, 1f, br);
        }

        private bool _introPulsing;

        /// <summary>Kısa öğretici metin: 0 tutma süresi = bir sonraki metne dek kalır.</summary>
        private void FlashTip(string msg, float hold)
        {
            if (!_tutorial) return;
            var tu = _tutorial;
            tu.enabled = true;
            Loc.Set(tu, Loc.Auto(msg));
            var rt = tu.rectTransform;
            T(0f, 0.16f, p => { if (tu) { tu.alpha = p; rt.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, p); } });
            if (hold > 0f) After(0.16f + hold, () => { if (tu && tu.text == msg) T(0f, 0.2f, p => { if (tu && tu.text == msg) tu.alpha = 1f - p; }); });
        }

        // ---- Fermuar ---------------------------------------------------------------------------------------------------------------
        private ZipView MakeZip(int z)
        {
            var zp = _lv.Zippers[z];
            var path = TapeRules.ZipPath(_lv, z);
            if (path.Count == 0) return null;
            // Grup, iki banttan sonra çizilenin Wrap'ında (üst katman bantlar örter).
            int par = zp.B;
            if (_view[zp.A] != null && _view[zp.B] != null && _view[zp.A].Wrap.GetSiblingIndex() > _view[zp.B].Wrap.GetSiblingIndex()) par = zp.A;
            var pv = _view[par];
            if (pv == null) return null;
            var td = _lv.Tapes[par];
            var mid = (CellC(td.Start) + CellC(td.End)) / 2f;
            Vector2 SeamC((TCell a, TCell b) q) => (CellC(q.a) + CellC(q.b)) / 2f;
            var c0 = SeamC(path[0]); var c1 = SeamC(path[path.Count - 1]);
            var cen = (c0 + c1) / 2f - mid;
            var zv = new ZipView { Parent = par, Axis = new Vector2(zp.Dir.x, zp.Dir.y) };
            zv.Grp = Local(UiFactory.Rect("Zip_" + zp.Id, pv.Wrap), cen.x, -cen.y, 1f, 1f);
            float ang = Mathf.Atan2(zp.Dir.y, zp.Dir.x) * Mathf.Rad2Deg;
            zv.Grp.localRotation = Quaternion.Euler(0f, 0f, ang);
            float half = (c1 - c0).magnitude / 2f + P / 2f - 26f;
            // Diş sırası: 24 px adım, karşı sıra 180° ve yarım adım kaymış; gölge şeridi altta.
            var shade = GlassArt.Shadow("ZipShade", zv.Grp, GlassArt.A(GlassArt.Hex(0x01212B), 0.22f), 10f);
            Local(shade.rectTransform, 0f, -2f, 2f * half + 16f, 40f);
            for (float x = -half; x <= half + 0.1f; x += 24f)
            {
                var a = Art("ToothA", zv.Grp, "V31/Zip/Tooth");
                zv.TeethA.Add(Local(a.rectTransform, x, 8f, 22f, 20f));
                a.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);
                var b = Art("ToothB", zv.Grp, "V31/Zip/Tooth");
                zv.TeethB.Add(Local(b.rectTransform, x + 12f, -8f, 22f, 20f));
                zv.ToothX.Add(x);
            }
            zv.X0 = A31 ? -half + 18f : -half - 18f; zv.X1 = half + 14f; // A31-14: tutacak çerçeveden ~36 px içeri (kenar güvenliği ≥12)
            var sl = Art("Slider", zv.Grp, "V31/Zip/Slider");
            zv.Slider = sl.rectTransform;
            zv.Slider.anchorMin = zv.Slider.anchorMax = new Vector2(0.5f, 0.5f);
            zv.Slider.pivot = new Vector2(0.76f, 0.5f);
            zv.Slider.sizeDelta = new Vector2(124f, 66f); // V3.2 F37.1
            zv.Slider.anchoredPosition = new Vector2(zv.X0, 0f);
            // Çekme halkası sürükleme yönünü gösterir: halka önde (açılma yönünde) olsun.
            zv.Slider.localScale = new Vector3(-1f, 1f, 1f);
            return zv;
        }

        private void SetZip(ZipView zv, float p)
        {
            if (zv == null || !zv.Slider) return;
            float sx = Mathf.Lerp(zv.X0, zv.X1, p);
            zv.Slider.anchoredPosition = new Vector2(sx, 0f);
            for (int i = 0; i < zv.ToothX.Count; i++)
            {
                // Tutacağın geçtiği dişler 12–18 px ayrılır, ±8° döner.
                float k = Mathf.Clamp01((sx - zv.ToothX[i] - 6f) / 40f);
                float sep = Mathf.Lerp(0f, 12f + 6f * ((i * 7) % 3) / 2f, GlassArt.EO(k));
                if (zv.TeethA[i]) { zv.TeethA[i].anchoredPosition = new Vector2(zv.ToothX[i], 8f + sep); zv.TeethA[i].localRotation = Quaternion.Euler(0f, 0f, 180f + 8f * k * ((i & 1) == 0 ? 1 : -1)); }
                if (zv.TeethB[i]) { zv.TeethB[i].anchoredPosition = new Vector2(zv.ToothX[i] + 12f, -8f - sep); zv.TeethB[i].localRotation = Quaternion.Euler(0f, 0f, -8f * k * ((i & 1) == 0 ? 1 : -1)); }
            }
        }

        /// <summary>
        /// 2026-12-23 yapımcı: "fermuarın kendini göstermesi için baş tarafı büyüyüp küçülmeli". Tutacak 1,8 sn'de bir 0,6 sn nefes alır
        /// (1 → 1,16 → 1) ve hafif parlar; sürüklenirken ya da oyun meşgulken durur. Ara tween'ler (basış, uyarı) bunun üstüne yazar.
        /// </summary>
        // V3.2 B2: tutacak bağlantı noktasından büyüyüp küçülür (dişler sabit): ölçek / dönüş / açılma yönüne kayma / ışık alfa.
        private static readonly float[] ZipKeyT = { 0f, 160f, 300f, 460f, 620f, 850f };
        private static readonly float[] ZipKeyS = { 1f, 1.13f, 1.20f, 1.08f, 1.14f, 1f };
        private static readonly float[] ZipKeyR = { 0f, -4f, 3f, -2f, 1f, 0f };
        private static readonly float[] ZipKeyY = { 0f, 5f, 9f, 4f, 6f, 0f };
        private static readonly float[] ZipKeyA = { 0f, 0.20f, 0.38f, 0.18f, 0.24f, 0f };
        private int _zipAttn = -1;

        private static float ZipKey(float[] v, float ms)
        {
            for (int i = 1; i < ZipKeyT.Length; i++)
                if (ms <= ZipKeyT[i]) return Mathf.Lerp(v[i - 1], v[i], Mathf.SmoothStep(0f, 1f, (ms - ZipKeyT[i - 1]) / (ZipKeyT[i] - ZipKeyT[i - 1])));
            return v[v.Length - 1];
        }

        private bool ZipUsable(int z)
        {
            if (_st.Zip[z]) return false;
            var p = TapeRules.ZipPath(_lv, z);
            if (p.Count == 0) return false;
            var zp = _lv.Zippers[z];
            int ta = TapeRules.Top(_lv, _st, p[0].a), tb = TapeRules.Top(_lv, _st, p[0].b);
            return (ta == zp.A || ta == zp.B) && (tb == zp.A || tb == zp.B);
        }

        private void ZipIdle()
        {
            bool dragging = _mech != null || _drag != null;
            float period = _lv.Id <= 335 || !string.IsNullOrEmpty(_lv.Tip) ? 2.4f : 3.8f; // öğretim bölümlerinde sık
            int pick = -1;
            for (int z = 0; z < _zipView.Length; z++)
            {
                var zv = _zipView[z];
                if (zv == null || !zv.Slider) continue;
                bool ok = ZipUsable(z);
                if (!ok) zv.UsableAt = -1f;
                else if (zv.UsableAt < 0f) zv.UsableAt = _now;
                if (ok && pick < 0) pick = z; // aynı anda tek tutacak
            }
            for (int z = 0; z < _zipView.Length; z++)
            {
                var zv = _zipView[z];
                if (zv == null || !zv.Slider || _busy || _now < zv.FxUntil || (_mech != null && _mech.Kind == 0 && _mech.Idx == z)) continue;
                float ms = 900f, since = -1f;
                if (z == pick && !dragging && !_busy)
                {
                    since = _now - zv.UsableAt - 0.35f;
                    if (since >= 0f) ms = (since % period) * 1000f;
                }
                if (ms > 850f) ms = 850f;
                // F37.1: öğretimde en büyük ölçek 1,24; ilk dikkat döngüsünde ilk 4 diş 65 ms arayla 180 ms parlar (#FFF4C8, alfa .34).
                float sc = ZipKey(ZipKeyS, ms);
                if (period < 3f) sc = 1f + (sc - 1f) * 1.2f;
                bool firstCycle = since >= 0f && since < period;
                for (int k = 0; k < 4 && k < zv.TeethA.Count; k++)
                {
                    float u = firstCycle ? (since * 1000f - 65f * k) / 180f : -1f;
                    float g = u >= 0f && u <= 1f ? 0.34f * Mathf.Sin(u * Mathf.PI) / 0.34f : 0f;
                    var col = Color.Lerp(Color.white, GlassArt.Hex(0xFFF4C8), g);
                    foreach (var tr in new[] { zv.TeethA[k], zv.TeethB[k] })
                    {
                        if (!tr) continue;
                        var ti = tr.GetComponent<Image>();
                        if (ti) ti.color = col;
                        float ts = 1f + 0.18f * g;
                        tr.localScale = new Vector3(ts, ts, 1f);
                    }
                }
                zv.Slider.localScale = new Vector3(-1f, 1f, 1f) * sc;
                zv.Slider.localRotation = Quaternion.Euler(0f, 0f, ZipKey(ZipKeyR, ms));
                zv.Slider.anchoredPosition = new Vector2(zv.X0 + ZipKey(ZipKeyY, ms), 0f);
                float ga = ZipKey(ZipKeyA, ms);
                if (!zv.Glow && ga > 0f)
                {
                    zv.Glow = Art("ZipGlow", zv.Grp, "FX/aqua");
                    var gr = zv.Glow.rectTransform;
                    gr.anchorMin = gr.anchorMax = new Vector2(0.5f, 0.5f);
                    gr.sizeDelta = new Vector2(130f, 130f);
                    gr.SetSiblingIndex(zv.Slider.GetSiblingIndex());
                }
                if (zv.Glow)
                {
                    zv.Glow.rectTransform.anchoredPosition = new Vector2(zv.X0 + 20f, 0f);
                    zv.Glow.color = new Color(1f, 0.92f, 0.6f, ga);
                }
            }
        }

        /// <summary>Fermuarın hücre çiftlerinden biri mi (tutacak ilk çiftte; bütün yol tutulabilir, parmak yön boyunca ilerler).</summary>
        private int ZipAtCell(TCell c)
        {
            for (int z = 0; z < _lv.Zippers.Count; z++)
            {
                if (_st.Zip[z] || _zipView[z] == null) continue;
                var p = TapeRules.ZipPath(_lv, z);
                int top = TapeRules.Top(_lv, _st, c);
                if (p.Count > 0 && (p[0].a == c || p[0].b == c) && (top == _lv.Zippers[z].A || top == _lv.Zippers[z].B)) return z;
            }
            return -1;
        }

        private int SpoolAtCell(TCell c)
        {
            for (int s = 0; s < _lv.Spools.Count; s++)
                if (_spoolView[s] != null && _st.Spool[s] < _lv.Spools[s].StitchAt.Count && (_lv.Spools[s].Dock == c || _lv.Spools[s].Path[0] == c || _lv.Spools[s].Path[_lv.Spools[s].Path.Count - 1] == c)
                    && !TapeRules.ThreadBlocked(_lv, _st, c, _lv.Spools[s].Layer)) return s;
            return -1;
        }

        /// <summary>Kapalı fermuarı olan banda dokunuş / engelli fermuar: tutacak 8 px geri teper (210 ms), engel bantları parlar.</summary>
        private void ZipWarn(int z, bool blockers)
        {
            var zv = z >= 0 && z < _zipView.Length ? _zipView[z] : null;
            if (zv == null) return;
            float x0 = zv.X0;
            zv.FxUntil = _now + 0.25f;
            if (zv.Slider) zv.Slider.localRotation = Quaternion.identity;
            T(0f, 0.21f, p =>
            {
                if (!zv.Slider) return;
                float d = p < 0.3f ? 14f * GlassArt.EO(p / 0.3f) : Mathf.Lerp(14f, 0f, GlassArt.ES((p - 0.3f) / 0.7f));
                zv.Slider.anchoredPosition = new Vector2(x0 + d, 0f);
                zv.Slider.localScale = new Vector3(-1f, 1f, 1f) * (1f + 0.08f * Mathf.Sin(p * Mathf.PI));
            });
            if (blockers) foreach (int b in TapeRules.ZipBlockers(_lv, _st, z)) Flash(b, 0.065f, 0.26f, 0.52f, 2);
            Sound?.Invoke("stone-swap", 12f * Mathf.Log(1.35f, 2f), 0.3f);
        }

        /// <summary>Fermuar açılışı: p0'dan sona otomatik (kalan mesafeye göre 220–650 ms), bantlar ayrılır (340 ms), geri esner (180 ms).</summary>
        private void ZipOpenFx(int z, float p0)
        {
            var zv = _zipView[z];
            _zipView[z] = null;
            if (zv == null) return;
            var zp = _lv.Zippers[z];
            int cells = TapeRules.ZipPath(_lv, z).Count;
            float full = Mathf.Clamp(0.36f + 0.11f * cells, 0.69f, 1.05f);
            float dur = Mathf.Clamp(full * (1f - p0), 0.22f, 0.65f);
            int lastTooth = -1;
            T(0f, dur, p =>
            {
                float q = Mathf.Lerp(p0, 1f, GlassArt.ES(p));
                SetZip(zv, q);
                if (zv.Slider) zv.Slider.localScale = new Vector3(-1f, 1f, 1f) * (1f + 0.10f * Mathf.Sin(p * Mathf.PI));
                int tooth = Mathf.FloorToInt(q * zv.ToothX.Count / 3f);
                if (tooth != lastTooth) { lastTooth = tooth; Sound?.Invoke("stone-swap", 12f * Mathf.Log(1.35f, 2f), 0.22f); }
            });
            After(dur, () =>
            {
                Haptic?.Invoke(1);
                Sound?.Invoke("crystal-chime", 12f * Mathf.Log(1.18f, 2f), 0.45f);
                if (zv.Slider) Burst(CanvasOf(zv.Slider), "FX/glint", 8, 22f, 90f, 0.5f, new Color(1f, 0.88f, 0.5f, 1f), true);
            });
            // Bantlar ayrılır (340 ms) ve geri esner (180 ms): iki bant yan yana 7 px açılır.
            var va = _view[zp.A]; var vb = _view[zp.B];
            Vector2 side = Vector2.zero;
            if (va != null && vb != null) side = (va.Base - vb.Base).normalized;
            T(dur, 0.52f, p =>
            {
                float ms = p * 520f;
                float d = ms < 340f ? 7f * GlassArt.EO(ms / 340f) : Mathf.Lerp(7f, 0f, GlassArt.ES((ms - 340f) / 180f));
                if (va != null && va.Wrap) va.Wrap.anchoredPosition = va.Base + side * d;
                if (vb != null && vb.Wrap) vb.Wrap.anchoredPosition = vb.Base - side * d;
                if (zv.Grp)
                {
                    float f = Mathf.Clamp01(ms / 300f);
                    foreach (var img in zv.Grp.GetComponentsInChildren<Image>()) { var c = img.color; c.a = 1f - f; img.color = c; }
                }
            }, () =>
            {
                if (va != null && va.Wrap) va.Wrap.anchoredPosition = va.Base;
                if (vb != null && vb.Wrap) vb.Wrap.anchoredPosition = vb.Base;
                if (zv.Grp) Kill(zv.Grp.gameObject);
                Flash(zp.A, 0f, 0.2f, 0.35f);
                Flash(zp.B, 0f, 0.2f, 0.35f);
            });
        }

        private Vector2 CanvasOf(RectTransform rt)
        {
            var w = _over.InverseTransformPoint(rt.position);
            return new Vector2(w.x, -w.y);
        }

        // ---- Makara ----------------------------------------------------------------------------------------------------------------
        private SpoolView MakeSpool(int s)
        {
            var sp = _lv.Spools[s];
            var sv = new SpoolView();
            // İplik kendi katmanındaki bantların önünde, üst katmanların altında: _tapes içinde katmana göre sıra.
            sv.Grp = Layer("Spool_" + sp.Id, _tapes);
            int at = 0;
            for (int i = 0; i < _tapes.childCount; i++)
            {
                var ch = _tapes.GetChild(i);
                if (ch == sv.Grp) continue;
                int ti = -1;
                for (int k = 0; k < _view.Length; k++) if (_view[k] != null && _view[k].Wrap == ch) { ti = k; break; }
                if (ti >= 0 && _lv.Tapes[ti].Layer <= sp.Layer) at = i + 1;
            }
            sv.Grp.SetSiblingIndex(Mathf.Min(at, _tapes.childCount - 1));
            var pts = new List<Vector2> { CellC(sp.Dock) };
            foreach (var c in sp.Path) pts.Add(CellC(c));
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var a = pts[i]; var b = pts[i + 1];
                // V3.2 A2: fildişi-altın örgülü kalın ip (18 px), temas gölgesi Y +4 px alfa 0,32.
                float ang = -Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg, len = (b - a).magnitude + 12f;
                var csh = GlassArt.Shadow("CordShadow", sv.Grp, GlassArt.A(GlassArt.Hex(0x01212B), 0.32f), 6f);
                var cr = Put(csh.rectTransform, (a.x + b.x) / 2f, (a.y + b.y) / 2f + 4f, len, 16f);
                cr.localRotation = Quaternion.Euler(0f, 0f, ang);
                sv.Cord.Add(cr);
                var img = Art("Cord", sv.Grp, "V32/Cord");
                var rt = Put(img.rectTransform, (a.x + b.x) / 2f, (a.y + b.y) / 2f, len, 18f);
                rt.localRotation = Quaternion.Euler(0f, 0f, ang);
                sv.Cord.Add(rt);
            }
            for (int k = 0; k < sp.StitchAt.Count; k++)
            {
                var c = CellC(sp.Path[sp.StitchAt[k]]);
                var img = Art("Stitch", sv.Grp, "V32/StitchX");
                var rt = Put(img.rectTransform, c.x, c.y, 96f, 84f);
                bool vert = Mathf.Abs(pts[1].x - pts[0].x) < 1f;
                if (vert) rt.localRotation = Quaternion.Euler(0f, 0f, 90f);
                if (k < _st.Spool[s]) img.color = new Color(1f, 1f, 1f, 0f);
                sv.Stitch.Add(rt);
            }
            var d = CellC(sp.Dock);
            var sh = GlassArt.Shadow("SpoolShadow", sv.Grp, GlassArt.A(GlassArt.Hex(0x01212B), 0.3f), 20f);
            Put(sh.rectTransform, d.x + 3f, d.y + 10f, 78f, 92f);
            sv.Spool = Put(Art("Spool", sv.Grp, "V31/Thread/Spool").rectTransform, d.x, d.y, 86f, 108f);
            var dir = pts[1] - pts[0];
            sv.Axis = new Vector2(-dir.x, dir.y).normalized; // hit yereli (y yukarı): ilk kesitin ters yönü
            // V3.2 A2: serbest uçta altın çekme halkası (88×104); yerel yukarı makaraya doğru. Oyuncu halkayı makaraya çeker.
            var end = pts[pts.Count - 1]; var prev = pts[pts.Count - 2];
            var toSpool = prev - end; // tuval (y aşağı)
            sv.LoopAxis = new Vector2(toSpool.x, -toSpool.y).normalized;
            // Halka son dikişin üstüne binmesin: ipin ucu yarım hücre dışarı uzar.
            var tail = end - toSpool.normalized * 62f;
            var tc = Art("Cord", sv.Grp, "V32/Cord");
            var tcr = Put(tc.rectTransform, (end.x + tail.x) / 2f, (end.y + tail.y) / 2f, 70f, 18f);
            tcr.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Atan2(-toSpool.y, -toSpool.x) * Mathf.Rad2Deg);
            sv.Cord.Add(tcr);
            end = tail;
            var lsh = GlassArt.Shadow("LoopShadow", sv.Grp, GlassArt.A(GlassArt.Hex(0x01212B), 0.3f), 14f);
            Put(lsh.rectTransform, end.x + 2f, end.y + 6f, 70f, 80f);
            sv.Loop = Put(Art("PullLoop", sv.Grp, "V32/PullLoop").rectTransform, end.x, end.y, 88f, 104f);
            sv.Loop.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(sv.LoopAxis.y, sv.LoopAxis.x) * Mathf.Rad2Deg - 90f);
            sv.LoopBase = sv.Loop.anchoredPosition;
            return sv;
        }

        private void SpoolWarn(int s, bool blockers)
        {
            var sv = s >= 0 && s < _spoolView.Length ? _spoolView[s] : null;
            if (sv == null || !sv.Spool) return;
            var rt = sv.Spool;
            T(0f, 0.34f, p =>
            {
                if (!rt) return;
                rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(p * Mathf.PI * 4f) * (1f - p) * 10f);
                rt.localScale = Vector3.one * (1f - 0.06f * Mathf.Sin(p * Mathf.PI));
            }, () => { if (rt) { rt.localRotation = Quaternion.identity; rt.localScale = Vector3.one; } });
            if (blockers) foreach (int b in TapeRules.ThreadBlockers(_lv, _st, s)) Flash(b, 0.065f, 0.26f, 0.52f, 2);
            Sound?.Invoke("stone-swap", 12f * Mathf.Log(0.82f, 2f), 0.3f);
        }

        /// <summary>Şartname §6.3: basma 85, gerilme 180, her dikiş 240 ms (makara 160° döner), son dikişte geri çekilme 220 + kutlama 450.</summary>
        private float WindFx(int s, int from, int to)
        {
            var sv = _spoolView[s];
            if (sv == null) return 0.3f;
            var sp = _lv.Spools[s];
            var rt = sv.Spool;
            T(0f, 0.085f, p => { if (rt) rt.localScale = Vector3.one * (1f - 0.08f * Mathf.Sin(p * Mathf.PI)); });
            foreach (var c in sv.Cord) { var cc = c; T(0.085f, 0.18f, p => { if (cc) cc.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.75f, p), 1f); }); }
            float t0 = 0.265f;
            for (int k = from; k < to; k++)
            {
                int kk = k; float at = t0 + 0.24f * (k - from);
                var stc = sv.Stitch[k];
                var cell = CellC(sp.Path[sp.StitchAt[k]]);
                var dock = CellC(sp.Dock);
                T(at, 0.24f, p =>
                {
                    if (!stc) return;
                    // %25 gerilim, %55 ilk çapraz, %80 ikinci çapraz çekilir; X makaraya doğru küçülür.
                    float e = p < 0.25f ? 0f : GlassArt.EI((p - 0.25f) / 0.75f);
                    var pos = Vector2.Lerp(cell, dock, e * 0.35f);
                    stc.anchoredPosition = new Vector2(pos.x, -pos.y);
                    stc.localScale = new Vector3(1f, p < 0.55f ? 1f : Mathf.Lerp(1f, 0.1f, (p - 0.55f) / 0.25f), 1f) * (p < 0.8f ? 1f : Mathf.Lerp(1f, 0f, (p - 0.8f) / 0.2f));
                }, () => { if (stc) stc.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f); });
                After(at + 0.1f, () =>
                {
                    Sound?.Invoke("crystal-chime", 12f * Mathf.Log(1.18f + 0.04f * (kk - from), 2f), 0.4f);
                    Sound?.Invoke("stone-swap", 12f * Mathf.Log(0.82f, 2f), 0.3f);
                    Burst(cell, "FX/glint", 3, 9f, 50f, 0.45f, new Color(1f, 0.95f, 0.82f, 1f), true);
                    int tape = sp.StitchTape[kk];
                    var tv = tape >= 0 && tape < _view.Length ? _view[tape] : null;
                    if (tv != null && tv.Wrap)
                        T(0f, 0.24f, q => { if (tv.Wrap) tv.Wrap.anchoredPosition = tv.Base + new Vector2(0f, 4f * Mathf.Sin(q * Mathf.PI)); },
                            () => { if (tv.Wrap) tv.Wrap.anchoredPosition = tv.Base; });
                    Flash(tape, 0f, 0.2f, 0.3f);
                    Haptic?.Invoke(0);
                });
            }
            // Makara dönüşü: her dikiş 160°.
            float spin0 = sv.Spin, spinTo = sv.Spin + 160f * (to - from);
            sv.Spin = spinTo;
            T(t0, 0.24f * (to - from), p =>
            {
                if (!rt) return;
                float a = Mathf.Lerp(spin0, spinTo, p);
                rt.localScale = new Vector3(0.9f + 0.1f * Mathf.Abs(Mathf.Cos(a * Mathf.Deg2Rad)), 1f, 1f);
            });
            float end = t0 + 0.24f * (to - from);
            foreach (var c in sv.Cord) { var cc = c; T(end, 0.12f, p => { if (cc) cc.localScale = new Vector3(1f, Mathf.Lerp(0.75f, 1f, p), 1f); }); }
            if (to >= sp.StitchAt.Count)
            {
                // Son dikiş: ip makaraya geri çekilir (220 ms), 8 yıldız, makara kutlaması (450 ms) ve kaybolur.
                _spoolView[s] = null;
                var dockC = CellC(sp.Dock);
                foreach (var c in sv.Cord)
                {
                    var cc = c; var p0 = cc.anchoredPosition;
                    T(end, 0.22f, p => { if (!cc) return; cc.localScale = new Vector3(1f - p, 1f, 1f); cc.anchoredPosition = Vector2.Lerp(p0, new Vector2(dockC.x, -dockC.y), GlassArt.EI(p)); });
                }
                var loop = sv.Loop;
                if (loop)
                {
                    var q0 = loop.anchoredPosition;
                    T(end, 0.32f, p => { if (loop) loop.anchoredPosition = Vector2.Lerp(q0, new Vector2(dockC.x, -dockC.y), 1f - Mathf.Pow(1f - p, 3f)); });
                    var li = loop.GetComponent<Image>();
                    T(end + 0.14f, 0.18f, p => { if (!loop) return; loop.localScale = Vector3.one * Mathf.Lerp(1f, 0.65f, p); li.color = new Color(1f, 1f, 1f, 1f - p); });
                }
                After(end + 0.22f, () =>
                {
                    Sound?.Invoke("star-gain", 0f, 0.4f);
                    Haptic?.Invoke(1);
                    for (int i = 0; i < 8; i++) StarPop(dockC + new Vector2(Mathf.Cos(i * 0.785f), Mathf.Sin(i * 0.785f)) * 62f, 22f, 0.03f * i, 0.2f);
                });
                T(end + 0.22f, 0.45f, p =>
                {
                    if (!rt) return;
                    rt.localScale = Vector3.one * (p < 0.4f ? Mathf.Lerp(1f, 1.15f, p / 0.4f) : Mathf.Lerp(1.15f, 0f, GlassArt.EI((p - 0.4f) / 0.6f)));
                }, () => { if (sv.Grp) Kill(sv.Grp.gameObject); });
                end += 0.67f;
            }
            return end;
        }

        // ---- Sürükleme / eylem -----------------------------------------------------------------------------------------------------
        /// <summary>Basış fermuar tutacağına ya da makaraya denk geldiyse mekanik sürüklemeyi başlatır.</summary>
        private bool MechDown(TCell cell, Vector2 lp, int pointer)
        {
            if (_busy || SheetOpenForTest) return false;
            // Yapımcı 2026-12-23: halka komşu hücreye taşar; dokunma hücreye değil halkanın kendisine göre (95 px), alttaki bandın önüne geçer.
            int rs = RingAt(HitToCanvas(lp));
            if (rs >= 0) return SpoolGrab(rs, lp, pointer, true);
            int z = _lv.Zippers.Count > 0 ? ZipAtCell(cell) : -1;
            if (z >= 0)
            {
                var zv = _zipView[z];
                _mech = new MechDrag { Kind = 0, Idx = z, Start = lp, Id = pointer, Len = Mathf.Max(60f, zv.X1 - zv.X0) };
                if (zv.Slider) { zv.Slider.localRotation = Quaternion.identity; zv.Slider.localScale = new Vector3(-1f, 1f, 1f); }
                if (zv.Glow) zv.Glow.color = new Color(1f, 0.92f, 0.6f, 0f);
                if (!TapeRules.CanUnzip(_lv, _st, z))
                {
                    // İlk kapalı çifte kadar ilerleyebilir.
                    var path = TapeRules.ZipPath(_lv, z);
                    int ok = 0;
                    var zp = _lv.Zippers[z];
                    while (ok < path.Count && TapeRules.Top(_lv, _st, path[ok].a) == zp.A && TapeRules.Top(_lv, _st, path[ok].b) == zp.B) ok++;
                    _mech.Max = Mathf.Clamp01((ok * P - 30f) / Mathf.Max(1f, _mech.Len));
                }
                Sound?.Invoke("ui-stone-tap", 0f, 0.7f);
                var sl = zv.Slider;
                T(0f, 0.075f, p => { if (sl) sl.localScale = new Vector3(-1f, 1f, 1f) * (1f + 0.1f * p); });
                return true;
            }
            int s = _lv.Spools.Count > 0 ? SpoolAtCell(cell) : -1;
            if (s >= 0) return SpoolGrab(s, lp, pointer, _lv.Spools[s].Path[_lv.Spools[s].Path.Count - 1] == cell);
            return false;
        }

        private int RingAt(Vector2 c)
        {
            for (int s = 0; s < _spoolView.Length; s++)
            {
                var sv = _spoolView[s];
                if (sv == null || !sv.Loop || _st.Spool[s] >= _lv.Spools[s].StitchAt.Count) continue;
                if ((new Vector2(sv.LoopBase.x, -sv.LoopBase.y) - c).magnitude < 95f) return s;
            }
            return -1;
        }

        private bool SpoolGrab(int s, Vector2 lp, int pointer, bool ring)
        {
            // V4.0 M03.4: engelli makaranın halkasına dokunuş alttaki bandı oynatmaz; makara üstündeki engel bant 320 ms parlar.
            if (!TapeRules.CanWind(_lv, _st, s))
            {
                int b = SpoolBlocker(s, _st.Active);
                if (b >= 0) Flash(b, 0f, 0.32f, 0.30f);
            }
            {
                _mech = new MechDrag { Kind = 1, Idx = s, Start = lp, Id = pointer, Len = 170f, Max = TapeRules.CanWind(_lv, _st, s) ? 1f : 0.18f, Ring = ring };
                Sound?.Invoke("ui-stone-tap", 0f, 0.7f);
                // V3.2: halkayı tutma 100 ms, ölçek 1 → 0,92 → 1,04.
                var lr = _spoolView[s]?.Loop;
                if (lr) T(0f, 0.1f, p => { if (lr) lr.localScale = Vector3.one * (p < 0.5f ? Mathf.Lerp(1f, 0.92f, p * 2f) : Mathf.Lerp(0.92f, 1.04f, (p - 0.5f) * 2f)); });
                return true;
            }
        }

        /// <summary>
        /// Yapımcı 2026-12-23 "ipi çalıştırma anlaşılmıyor": sarılabilir makaranın halkası 2,4 sn'de bir makaraya doğru 14 px
        /// çekilip döner, 1→1,16→1 büyür ve altın ışık verir (sürükleme/animasyon sırasında durur).
        /// </summary>
        private void SpoolIdle()
        {
            bool still = _mech == null && _drag == null && !_busy && !_spHand;
            for (int s = 0; s < _spoolView.Length; s++)
            {
                var sv = _spoolView[s];
                if (sv == null || !sv.Loop || sv.Caps || (_mech != null && _mech.Kind == 1 && _mech.Idx == s)) continue;
                bool ok = still && TapeRules.CanWind(_lv, _st, s);
                if (!ok)
                {
                    // Başka animasyonlar (sarım, bırakış) halkayı yönetir; yalnız bir kez dinlenme konumuna dön.
                    if (sv.Idling) { sv.Idling = false; if (still) { sv.Loop.anchoredPosition = sv.LoopBase; sv.Loop.localScale = Vector3.one; } if (sv.RingGlow) sv.RingGlow.color = new Color(1f, 1f, 1f, 0f); }
                    continue;
                }
                sv.Idling = true;
                float ph = ((_now + 0.4f * s) % 2.4f) / 0.7f;
                float k = ph < 1f ? Mathf.Sin(ph * Mathf.PI) : 0f;
                var dir = new Vector2(sv.LoopAxis.x, sv.LoopAxis.y); // yerel yukarı makaraya doğru (UI y yukarı)
                sv.Loop.anchoredPosition = sv.LoopBase + dir * (14f * k);
                sv.Loop.localScale = Vector3.one * (1f + 0.16f * k);
                if (!sv.RingGlow && k > 0f)
                {
                    sv.RingGlow = Art("RingGlow", sv.Grp, "FX/aqua");
                    var gr = sv.RingGlow.rectTransform;
                    gr.anchorMin = sv.Loop.anchorMin; gr.anchorMax = sv.Loop.anchorMax;
                    gr.sizeDelta = new Vector2(150f, 150f);
                    gr.SetSiblingIndex(sv.Loop.GetSiblingIndex());
                }
                if (sv.RingGlow)
                {
                    sv.RingGlow.rectTransform.anchoredPosition = sv.Loop.anchoredPosition;
                    sv.RingGlow.color = new Color(1f, 0.9f, 0.55f, 0.45f * k);
                }
            }
        }

        private void MechMove(Vector2 lp)
        {
            var m = _mech;
            if (m == null) return;
            var axis = m.Kind == 0 ? _zipView[m.Idx]?.Axis ?? Vector2.right : m.Ring ? _spoolView[m.Idx]?.LoopAxis ?? Vector2.right : _spoolView[m.Idx]?.Axis ?? Vector2.right;
            float proj = Vector2.Dot(lp - m.Start, axis);
            if (Mathf.Abs(proj) > 14f) m.Moved = true;
            float p = Mathf.Clamp(proj / m.Len, 0f, m.Max);
            m.P = p;
            if (m.Kind == 0) SetZip(_zipView[m.Idx], p);
            else
            {
                var sv = _spoolView[m.Idx];
                // Makara dönüşü: 150 px başına 220°; ip gerilir (kalınlık 1 → 0,88); halka parmakla makaraya doğru gelir.
                float ang = p * m.Len / 150f * 220f * Mathf.Deg2Rad;
                if (sv != null && sv.Spool) sv.Spool.localScale = new Vector3(0.88f + 0.12f * Mathf.Abs(Mathf.Cos(ang)), 1f, 1f);
                if (sv != null) foreach (var c in sv.Cord) if (c) c.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.88f, Mathf.Clamp01(p * 3f)), 1f);
                if (sv != null && sv.Loop) sv.Loop.anchoredPosition = sv.LoopBase + new Vector2(sv.LoopAxis.x, sv.LoopAxis.y) * (p * m.Len * 0.5f);
            }
        }

        private void MechUp()
        {
            var m = _mech;
            _mech = null;
            if (m == null) return;
            if (m.Kind == 0)
            {
                var zv = _zipView[m.Idx];
                if (m.P >= 0.5f && TapeRules.CanUnzip(_lv, _st, m.Idx)) { DoUnzip(m.Idx, m.P); return; }
                if (!m.Moved) { ZipHintNudge(m.Idx); if (!TapeRules.CanUnzip(_lv, _st, m.Idx)) ZipWarn(m.Idx, true); return; }
                if (m.Max < 1f && m.P >= m.Max - 0.02f) ZipWarn(m.Idx, true);
                float p0 = m.P;
                T(0f, 0.18f, p => SetZip(zv, Mathf.Lerp(p0, 0f, GlassArt.EO(p))), () => { if (zv != null && zv.Slider) zv.Slider.localScale = new Vector3(-1f, 1f, 1f); });
            }
            else
            {
                var sv = _spoolView[m.Idx];
                if (m.P >= 0.5f && TapeRules.CanWind(_lv, _st, m.Idx)) { DoWind(m.Idx); return; }
                if (!TapeRules.CanWind(_lv, _st, m.Idx)) { SpoolWarn(m.Idx, true); }
                else if (!m.Moved) SpoolNudge(m.Idx);
                if (sv != null) foreach (var c in sv.Cord) { var cc = c; T(0f, 0.18f, p => { if (cc) cc.localScale = Vector3.one; }); }
                if (sv != null && sv.Spool) { var r = sv.Spool; T(0f, 0.18f, p => { if (r) r.localScale = Vector3.one; }); }
                if (sv != null && sv.Loop)
                {
                    var lr = sv.Loop; var l0 = lr.anchoredPosition; var lb = sv.LoopBase;
                    T(0f, 0.2f, p => { if (!lr) return; lr.anchoredPosition = Vector2.Lerp(l0, lb, GlassArt.EO(p)); lr.localScale = Vector3.one; });
                }
            }
        }

        /// <summary>Dokunuş: tutacak açılma yönünde 26 px kayıp geri döner (yön öğretir).</summary>
        private void ZipHintNudge(int z)
        {
            var zv = _zipView[z];
            if (zv == null) return;
            float k = 26f / Mathf.Max(60f, zv.X1 - zv.X0);
            zv.FxUntil = _now + 0.45f;
            T(0f, 0.42f, p => SetZip(zv, k * Mathf.Sin(p * Mathf.PI)), () => SetZip(zv, 0f));
        }

        private void SpoolNudge(int s)
        {
            var sv = _spoolView[s];
            if (sv == null || !sv.Spool) return;
            var r = sv.Spool;
            T(0f, 0.4f, p => { if (r) r.localScale = new Vector3(1f - 0.12f * Mathf.Sin(p * Mathf.PI * 2f), 1f, 1f); }, () => { if (r) r.localScale = Vector3.one; });
            foreach (var c in sv.Cord) { var cc = c; T(0f, 0.4f, p => { if (cc) cc.localScale = new Vector3(1f, 1f - 0.25f * Mathf.Sin(p * Mathf.PI), 1f); }); }
        }

        public bool DoUnzip(int z, float p0 = 0f)
        {
            if (_busy || _zipView.Length <= z) return false;
            var before = _st.Clone();
            if (!TapeRules.Unzip(_lv, _st, z)) return false;
            _history.Push(before);
            LogAct("ZIP:" + _lv.Zippers[z].Id);
            _busy = true;
            RefreshMoves(true);
            ZipOpenFx(z, p0);
            EndMechTurn(1.2f);
            return true;
        }

        public bool DoWind(int s)
        {
            if (_busy || _spoolView.Length <= s) return false;
            var before = _st.Clone();
            int from = TapeRules.Wind(_lv, _st, s);
            if (from < 0) return false;
            _history.Push(before);
            LogAct("SPOOL:" + _lv.Spools[s].Id);
            _busy = true;
            RefreshMoves(true);
            float end = WindFx(s, from, _st.Spool[s]);
            EndMechTurn(end + 0.05f);
            if (_lv.Id == SpoolIntroLevel)
            {
                FlashTip("Dikişler açılıyor!", 0f);
                if (_st.Spool[s] >= _lv.Spools[s].StitchAt.Count) After(end, () => FlashTip("Artık bantları kaldırabilirsin!", 1.8f));
            }
            return true;
        }

        private void EndMechTurn(float at)
        {
            After(at, () =>
            {
                RefreshHud(true);
                if (TapeRules.Won(_lv, _st)) Victory();
                else if (TapeRules.Lost(_lv, _st)) LoseFlow();
                else _busy = false;
            });
        }

        /// <summary>Kapalı fermuarlı ya da dikişli banda dokunuş: neyin tuttuğunu gösterir.</summary>
        private void MechHeld(int t)
        {
            if (_lv.Zippers.Count > 0) { int z = TapeRules.ZippedBy(_lv, _st, t); if (z >= 0) ZipWarn(z, false); }
            if (_lv.Spools.Count > 0) { var (s, _) = TapeRules.StitchedBy(_lv, _st, t); if (s >= 0) SpoolWarn(s, false); }
        }

        private void HintMech(int act)
        {
            if (act >= 20000) { SpoolNudge(act - 20000); SpoolWarn(act - 20000, false); }
            else if (act >= 10000) ZipHintNudge(act - 10000);
        }
    }
}
