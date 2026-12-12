using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art (2026-12-12; ChatGPT paketleri 00a–01e, 01b_v2): W01 depoları tahtanın üstünde bağımsız nesneler.
    /// Depo = arka + shader su (maske alfası) + ön cam + parlama + çerçeve; vana = gölge + gövde + mil + dönen çark + ışık;
    /// tahliye = gövde + ızgara + sıçrama. Konumlar 01e layout.json (hücre birimi, (c,r) merkez, y aşağı). Görseller
    /// SwipeDraft/modular altında (yalnız geliştirme/test, TASLAK). Su rengi sprite'ta değil shader parametresinde.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string ModDir = "SwipeDraft/modular/W01/";
        /// <summary>Depolar için tahtanın üstünde, tahliyeler için altında ayrılan yer (hücre adımı).</summary>
        private float ModularExtraTop { get { var g = ModGeo.Load(); return -g.TankY + g.TankH * 0.5f - 0.5f + 0.1f; } }
        private float ModularExtraBottom { get { var g = ModGeo.Load(); return g.DrainDy + g.Drain * 0.5f - 0.5f + 0.05f; } }

        private bool ModularTanks => E != null && E.HasTanks && SwipeArt.TemporaryAllowed;

        private sealed class TankView
        {
            public Material Water;
            public float Shown;            // gösterilen seviye 0..1 (yumuşak)
            public RectTransform Wheel, Grate;
            public Image Light, Splash;
            public float ValveT;           // 0 kapalı → 1 açık (350 ms)
            public float GrateRest, Flow;
            public Image[] Bubbles;
            public Vector2 TankCenter;
        }

        private readonly List<TankView> _tanks = new List<TankView>();
        private static Shader _tankShader;
        private static readonly Dictionary<string, Sprite> ModSprites = new Dictionary<string, Sprite>();

        private static Sprite ModSprite(string path)
        {
            if (ModSprites.TryGetValue(path, out var s) && s != null) return s;
            s = Resources.Load<Sprite>(ModDir + path);
            if (s != null) SwipeArt.MarkDraft();
            return ModSprites[path] = s;
        }

        /// <summary>Yerleşim ölçüleri (SwipeDraft/modular/W01/geometry.txt); yeni paket gelince yalnız dosya değişir.</summary>
        private sealed class ModGeo
        {
            public float CanvasW = 960, CanvasH = 400, TankW = 3f, TankH = 1.25f, TankY = -2f, OutletY = 0.6f;
            public float MaskX0 = 109, MaskX1 = 843, MaskY0 = 126, MaskY1 = 308;
            public float ValveY = -0.85f, Valve = 0.8f, DrainDy = 1.2f, Drain = 0.85f, PipeW = 0.42f;

            public static ModGeo Load()
            {
                var g = new ModGeo();
                var ta = Resources.Load<TextAsset>(ModDir + "geometry");
                if (ta == null) return g;
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                float F(string v) => float.Parse(v.Trim(), ci);
                foreach (var raw in ta.text.Split((char)10))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == (char)35) continue;
                    int eq = line.IndexOf((char)61); if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    var xy = v.Split((char)120); var cs = v.Split((char)44);
                    switch (k)
                    {
                        case "tank_canvas": g.CanvasW = F(xy[0]); g.CanvasH = F(xy[1]); break;
                        case "tank_cells": g.TankW = F(xy[0]); g.TankH = F(xy[1]); break;
                        case "tank_y": g.TankY = F(v); break;
                        case "mask_bbox": g.MaskX0 = F(cs[0]); g.MaskX1 = F(cs[1]); g.MaskY0 = F(cs[2]); g.MaskY1 = F(cs[3]); break;
                        case "tank_outlet_y": g.OutletY = F(v); break;
                        case "valve_y": g.ValveY = F(v); break;
                        case "valve_cells": g.Valve = F(v); break;
                        case "drain_dy": g.DrainDy = F(v); break;
                        case "drain_cells": g.Drain = F(v); break;
                        case "pipe_w": g.PipeW = F(v); break;
                    }
                }
                return g;
            }
        }

        private ModGeo _geo;
        // Animasyon durumu ekran yeniden kurulsa da korunur (boyut değişimi, yakalama); yeni deneme = yeni motor = sıfırdan.
        private object _modEngine;
        private float[] _keepShown, _keepValve, _keepFlow;

        private void BuildModular()
        {
            _tanks.Clear();
            if (!ModularTanks) return;
            var g = _geo = ModGeo.Load();
            var L = Layout;
            float P = L.Cell + SwipeLayout.CellGap;
            var o = L.CellCenter(0, 0);
            Vector2 At(float x, float y) => new Vector2(o.x + x * P, o.y - y * P);
            var tanks = E.Level.Tanks;
            bool keep = ReferenceEquals(_modEngine, E) && _keepShown != null && _keepShown.Length == tanks.Count;
            if (!keep) { _modEngine = E; _keepShown = new float[tanks.Count]; _keepValve = new float[tanks.Count]; _keepFlow = new float[tanks.Count]; }

            var under = UiFactory.Rect("ModularUnder", _root);
            UiFactory.Stretch(under);
            under.SetSiblingIndex(Mathf.Min(2, _root.childCount - 1)); // arka plan + örtünün hemen üstü, tahtanın altı
            var over = UiFactory.Rect("ModularOver", _root);
            UiFactory.Stretch(over);

            Image Part(Transform parent, string sprite, Vector2 c, float wCells, float hCells, float rot = 0f)
            {
                var img = UiFactory.Image(System.IO.Path.GetFileName(sprite), parent, ModSprite(sprite), Color.white);
                img.raycastTarget = false;
                img.preserveAspect = false;
                Place(img.rectTransform, c.x, c.y, wCells * P, hCells * P);
                img.rectTransform.localRotation = Quaternion.Euler(0, 0, rot);
                return img;
            }

            // Dikey boru: paket pipe_vertical (dikey tekrar) varsa o; yoksa geçici altın boru (gölge + gövde + parlama).
            var pipeSprite = ModSprite("pipe/pipe_vertical");
            void Pipe(Transform parent, float x, float yTop, float yBot)
            {
                if (yBot - yTop < 0.02f) return;
                var c = At(x, (yTop + yBot) * 0.5f);
                float len = (yBot - yTop) * P;
                if (pipeSprite != null)
                {
                    var img = UiFactory.Image("Pipe", parent, pipeSprite, Color.white);
                    img.raycastTarget = false;
                    img.type = Image.Type.Tiled;
                    img.pixelsPerUnitMultiplier = pipeSprite.rect.width / P;
                    Place(img.rectTransform, c.x, c.y, P, len);
                    return;
                }
                float w = g.PipeW * P;
                var sh = UiFactory.Image("PipeShade", parent, UiArt.Box, new Color(0.35f, 0.16f, 0.05f, 1f), true); sh.raycastTarget = false;
                Place(sh.rectTransform, c.x, c.y, w, len);
                var body = UiFactory.Image("Pipe", parent, UiArt.Box, new Color(0.93f, 0.62f, 0.16f, 1f), true); body.raycastTarget = false;
                Place(body.rectTransform, c.x - w * 0.04f, c.y, w * 0.78f, len);
                var hi = UiFactory.Image("PipeHi", parent, UiArt.Box, new Color(1f, 0.9f, 0.55f, 0.85f), true); hi.raycastTarget = false;
                Place(hi.rectTransform, c.x - w * 0.18f, c.y, w * 0.16f, len);
            }

            if (_tankShader == null) _tankShader = Resources.Load<Shader>("Shaders/KatKatTankWater");
            var normal = Resources.Load<Texture2D>(ModDir + "water/water_normal");
            var caustics = Resources.Load<Texture2D>(ModDir + "water/water_caustics");
            bool v3Drain = ModSprite("drain/drain_body") != null;

            for (int i = 0; i < tanks.Count; i++)
            {
                var tk = tanks[i];
                var v = new TankView();
                float cx = (tk.ColMin + tk.ColMax) * 0.5f;
                float dc = tk.DrainCol >= 0 ? tk.DrainCol : cx;
                var tc = At(cx, g.TankY);
                // Boru tahta çerçevesine dek iner: depo sütununun ilk oynanır satırı (maskeli tahtada üst köşe boşsa daha aşağıda;
                // kullanıcı 2026-12-12: "borunun devamı yok").
                int firstRow = E.Rows - 1;
                foreach (int col in new[] { Mathf.FloorToInt(cx), Mathf.CeilToInt(cx) })
                    for (int r = 0; r < E.Rows; r++) if (col >= 0 && col < E.Cols && !E.IsVoid(r, col)) { firstRow = Mathf.Min(firstRow, r); break; }
                float frameTop = firstRow - 0.5f - 0.4f, boardBottom = E.Rows - 1 + 0.5f, dy = E.Rows - 1 + g.DrainDy;

                // Borular önce (depo, vana ve çerçevenin altında kalır): depo ağzı → vana → tahta kenarı; tahta altı → tahliye.
                Pipe(under, cx, g.TankY + g.OutletY - 0.1f, g.ValveY);
                Pipe(under, cx, g.ValveY, frameTop + 0.25f);
                Pipe(under, dc, boardBottom, dy);
                // Akış: boşalırken borularda kayan su, giderden aşağı şelale (kullanıcı 2026-12-12).
                {
                    var tv = v; float pw = g.PipeW * P * 0.55f;
                    foreach (var (y0, y1, col) in new[] { (g.TankY + g.OutletY - 0.1f, g.ValveY, cx), (g.ValveY, frameTop + 0.25f, cx), (boardBottom, dy, dc) })
                    {
                        var fs = FlowStrip(under, At(col, y0), At(col, y1), pw, 'w');
                        if (fs != null) fs.Level = () => tv.Flow;
                    }
                    var ff = FlowFall(under, At(dc, dy + g.Drain * 0.3f), g.Drain * P * 0.55f, P * 1.6f, 'w');
                    if (ff != null) { ff.Level = () => tv.Flow > 0.05f ? 1f : 0f; ff.Img.transform.SetAsLastSibling(); }
                }

                // Depo: tüm parçalar aynı tuvalde merkez pivot.
                Part(under, "tank/shadow", At(cx, g.TankY + 0.039f), g.TankW * 0.948f, g.TankH * 0.918f);
                Part(under, "tank/back", tc, g.TankW, g.TankH);
                var water = Part(under, "tank/water_mask", tc, g.TankW, g.TankH);
                v.Shown = keep ? _keepShown[i] : E.TankVolume(i) / (float)Mathf.Max(1, tk.Capacity);
                v.ValveT = keep ? _keepValve[i] : (E.TankOpen(i) ? 1f : 0f);
                v.Flow = keep ? _keepFlow[i] : 0f;
                if (_tankShader != null)
                {
                    v.Water = new Material(_tankShader) { name = "TankWater" + i };
                    if (normal != null) v.Water.SetTexture("_NormalTex", normal);
                    if (caustics != null) v.Water.SetTexture("_CausticsTex", caustics);
                    v.Water.SetFloat("_FillMin", 1f - g.MaskY1 / g.CanvasH);
                    v.Water.SetFloat("_FillMax", 1f - g.MaskY0 / g.CanvasH);
                    v.Water.SetFloat("_Aspect", g.CanvasW / g.CanvasH);
                    v.Water.SetFloat("_Level", v.Shown);
                    water.material = v.Water;
                }
                else water.color = new Color(0.1f, 0.74f, 0.88f, 0.85f);
                // Kabarcıklar (01d water_bubble): suyun içinde yükselir, yüzeyde söner; boşalırken çoğalır. Camın altında.
                v.TankCenter = tc;
                var bub = ModSprite("water/water_bubble");
                v.Bubbles = new Image[7];
                for (int b = 0; b < v.Bubbles.Length; b++)
                {
                    var bi = UiFactory.Image("Bubble" + b, under, bub, new Color(1, 1, 1, 0));
                    bi.raycastTarget = false;
                    float sz = P * (0.16f + 0.06f * (b % 3));
                    Place(bi.rectTransform, tc.x, tc.y, sz, sz);
                    v.Bubbles[b] = bi;
                }
                Part(over, "tank/glass_front", tc, g.TankW, g.TankH);
                Part(over, "tank/glass_highlight", tc, g.TankW, g.TankH);
                Part(over, "tank/frame", tc, g.TankW, g.TankH);

                // Vana: gölge, gövde, mil sabit; çark 0→90°, 350 ms; ışık açık durumu.
                float k = g.Valve / 0.8f;
                var vc = At(cx, g.ValveY);
                Part(over, "valve/shadow", At(cx, g.ValveY + 0.024f * k), 0.8f * k, 0.7325f * k);
                Part(over, "valve/body", vc, 0.435f * k, 0.8f * k);
                Part(over, "valve/shaft", vc, 0.24f * k, 0.24f * k);
                v.Wheel = Part(over, "valve/wheel", vc, 0.705f * k, 0.705f * k).rectTransform;
                v.Light = Part(over, "valve/light", vc, 0.35f * k, 0.35f * k);

                // Tahliye: borunun ucunda gövde; paket (v3) gövde + ayrı ızgara varsa ızgara açılınca 0,35 hücre kalkar,
                // yoksa boyalı 01c gövde (ızgara gövdede). Sıçrama akış sırasında.
                var dpos = At(dc, dy);
                if (v3Drain)
                {
                    Part(under, "drain/drain_body", dpos, g.Drain, g.Drain);
                    v.Grate = Part(over, "drain/drain_grate", dpos, g.Drain, g.Drain).rectTransform;
                    v.GrateRest = v.Grate.anchoredPosition.y;
                }
                else Part(under, "channel/drain_body_painted", dpos, g.Drain, g.Drain);
                v.Splash = Part(over, "water/water_splash", At(dc, dy - 0.05f), g.Drain * 1.05f, g.Drain * 1.05f);
                v.Splash.color = new Color(1, 1, 1, 0);
                _tanks.Add(v);
            }
            ApplyModular(0f);
        }

        /// <summary>Yakalama: modüler mekanizma animasyonunu (vana, su, ızgara) belirli süre ilerletir; oyun modu gerekmez.</summary>
        public void AdvanceModularForCapture(float seconds)
        {
            for (float t = 0f; t < seconds - 0.0001f; t += 0.02f) ApplyModular(Mathf.Min(0.02f, seconds - t));
        }

        private void TickModular(float dt)
        {
            if (_tanks.Count == 0 || E == null || !E.HasTanks) return;
            ApplyModular(dt);
        }

        private void ApplyModular(float dt)
        {
            var tanks = E.Level.Tanks;
            float P = Layout.Cell + SwipeLayout.CellGap;
            for (int i = 0; i < _tanks.Count && i < tanks.Count; i++)
            {
                var v = _tanks[i];
                float target = E.TankVolume(i) / (float)Mathf.Max(1, tanks[i].Capacity);
                // Saniyede 20 birim boşalma (01e), yumuşak yaklaşma.
                float step = 20f / Mathf.Max(1, tanks[i].Capacity) * dt;
                bool flowing = v.Shown > target + 0.0005f;
                v.Shown = flowing ? (dt > 0f ? Mathf.Max(target, v.Shown - step) : v.Shown) : target;
                v.Flow = Mathf.MoveTowards(v.Flow, flowing ? 1f : 0f, dt * 3f);
                if (v.Water != null) { v.Water.SetFloat("_Level", v.Shown); v.Water.SetFloat("_Flow", v.Flow); }

                bool open = E.TankOpen(i);
                if (dt > 0f) v.ValveT = Mathf.MoveTowards(v.ValveT, open ? 1f : 0f, dt / 0.35f);
                float e = v.ValveT * v.ValveT * (3f - 2f * v.ValveT);
                if (v.Wheel != null) v.Wheel.localRotation = Quaternion.Euler(0, 0, -90f * e);
                if (v.Light != null)
                {
                    float pulse = open ? 0.8f + 0.2f * Mathf.Sin(Time.time * 4f) : 0f;
                    v.Light.color = new Color(1, 1, 1, e * pulse);
                }
                if (v.Bubbles != null)
                {
                    // Maske açıklığı (geometry.txt, px) → depo merkezine göre.
                    var g = _geo;
                    float bottom = (0.5f - g.MaskY1 / g.CanvasH) * g.TankH * P, full = (0.5f - g.MaskY0 / g.CanvasH) * g.TankH * P;
                    float surf = bottom + (full - bottom) * v.Shown;
                    float x0 = (g.MaskX0 / g.CanvasW - 0.5f) * g.TankW * P, x1 = (g.MaskX1 / g.CanvasW - 0.5f) * g.TankW * P;
                    for (int b = 0; b < v.Bubbles.Length; b++)
                    {
                        var bi = v.Bubbles[b];
                        bool active = b < 3 || v.Flow > 0.05f;
                        float speed = 0.35f + 0.12f * (b % 4) + 0.5f * v.Flow;
                        float ph = Mathf.Repeat(Time.time * speed + b * 0.37f, 1f);
                        float bx = Mathf.Lerp(x0 + 0.25f * P, x1 - 0.25f * P, Mathf.Repeat(b * 0.618f + 0.11f, 1f)) + Mathf.Sin(Time.time * 3f + b) * 0.04f * P;
                        float by = Mathf.Lerp(bottom + 0.05f * P, surf - 0.04f * P, ph);
                        float a = active && v.Shown > 0.03f ? Mathf.Clamp01(Mathf.Min(ph * 5f, (1f - ph) * 4f)) * (0.55f + 0.35f * v.Flow) : 0f;
                        bi.color = new Color(1, 1, 1, a);
                        bi.rectTransform.anchoredPosition = new Vector2(v.TankCenter.x + bx, v.TankCenter.y + by);
                    }
                }
                if (v.Grate != null) { var p = v.Grate.anchoredPosition; p.y = v.GrateRest + 0.35f * P * e; v.Grate.anchoredPosition = p; }
                _keepShown[i] = v.Shown; _keepValve[i] = v.ValveT; _keepFlow[i] = v.Flow;
                // Hedef sayacı gösterilen suyla: kalan = hedef − görünen tahliye (motorun değerinden aşağı inmez).
                if (_shownGoals != null)
                    for (int gi = 0; gi < E.Goals.Count && gi < _shownGoals.Length; gi++)
                    {
                        var goal = E.Goals[gi];
                        if (goal.Kind != SwGoalKind.Tank || goal.Index != i) continue;
                        int drained = Mathf.FloorToInt(tanks[i].Capacity * (1f - v.Shown) + 0.001f);
                        int shown = Mathf.Max(goal.Remaining, goal.Target - drained);
                        if (_shownGoals[gi] != shown) { _shownGoals[gi] = shown; SetGoalCount(gi, shown, false); }
                    }
                if (v.Splash != null)
                {
                    v.Splash.color = new Color(1, 1, 1, v.Flow * (0.75f + 0.25f * Mathf.Sin(Time.time * 11f)));
                    float s = 1f + 0.08f * Mathf.Sin(Time.time * 7f) * v.Flow;
                    v.Splash.rectTransform.localScale = new Vector3(s, s, 1);
                }
            }
        }
    }
}
