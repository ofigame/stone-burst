using System;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-22 Bant Kurtarma sanatı (ChatGPT "Bolum24_Unity_Art_v1" + "Bolum24_Mimik_Katmanlari_v1"; docs/varliklar/bant).
    /// Resources/Tape/Art parçaları Manifest.json kenar paylarıyla (borderLTRB → Unity L,B,R,T) ve kendi ppu'larıyla (bant/HUD 200,
    /// diğerleri 100) sprite olur. Mimik katmanları görünen alanına kırpıldı (Rig.json: crop, pivotPx, z).
    /// </summary>
    public static class TapeArt
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        private static Dictionary<string, (Vector4 border, float ppu)> _meta;

        private static Dictionary<string, (Vector4, float)> Meta
        {
            get
            {
                if (_meta != null) return _meta;
                _meta = new Dictionary<string, (Vector4, float)>();
                var ta = Resources.Load<TextAsset>("Tape/Manifest");
                if (ta == null) return _meta;
                var root = (Dictionary<string, object>)MiniJson.Parse(ta.text);
                foreach (var o in (List<object>)root["assets"])
                {
                    var d = (Dictionary<string, object>)o;
                    string path = (string)d["path"];
                    var b = (List<object>)d["borderLTRB"];
                    float l = F(b[0]), t = F(b[1]), r = F(b[2]), bo = F(b[3]);
                    _meta[path.Substring(0, path.Length - 4)] = (new Vector4(l, bo, r, t), d.TryGetValue("ppu", out var p) ? F(p) : 100f);
                }
                return _meta;
            }
        }

        internal static float F(object o) => o is double d ? (float)d : o is long l ? l : o is int i ? i : 0f;

        /// <summary>Paket parçası ("Tape/red_body", "HUD/undo" …).</summary>
        public static Sprite S(string path)
        {
            if (Cache.TryGetValue(path, out var s) && s) return s;
            var t = Resources.Load<Texture2D>("Tape/Art/" + path);
            if (t == null) { Debug.LogWarning("[Tape] görsel yok: " + path); return Cache[path] = null; }
            Meta.TryGetValue(path, out var m);
            float ppu = m.Item2 > 0f ? m.Item2 : 100f;
            s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect, m.Item1);
            return Cache[path] = s;
        }

        /// <summary>Mimik katmanı (kırpılmış, ppu 100).</summary>
        public static Sprite Rig(string path)
        {
            string key = "rig:" + path;
            if (Cache.TryGetValue(key, out var s) && s) return s;
            var t = Resources.Load<Texture2D>("Tape/Rig/" + path);
            if (t == null) { Debug.LogWarning("[Tape] katman yok: " + path); return Cache[key] = null; }
            s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            return Cache[key] = s;
        }

        public static Image Img(string name, Transform parent, Sprite s, bool sliced = false)
        {
            var img = UiFactory.Image(name, parent, s, Color.white);
            img.raycastTarget = false;
            if (sliced && s != null && s.border.sqrMagnitude > 0f) img.type = Image.Type.Sliced;
            return img;
        }

        // ---- Rig.json ------------------------------------------------------------------------------------------------------------
        public sealed class Layer
        {
            public string Path, Name;
            public Rect Crop;
            public Vector2 PivotPx;
            public int Z;
        }

        public sealed class RigDef
        {
            public string Id;
            public Vector2 Size;
            public float EdgeY;
            public Vector2[] ArmPivot = new Vector2[2];
            public Vector2[] EyeCenter = new Vector2[2], EyeMax = new Vector2[2];
            public readonly List<Layer> Layers = new List<Layer>();
        }

        private static Dictionary<string, RigDef> _rigs;
        private static Dictionary<string, object> _expr;

        public static Dictionary<string, object> Expressions { get { _ = Rigs; return _expr; } }

        public static Dictionary<string, RigDef> Rigs
        {
            get
            {
                if (_rigs != null) return _rigs;
                _rigs = new Dictionary<string, RigDef>();
                var ta = Resources.Load<TextAsset>("Tape/Rig");
                if (ta == null) { _expr = new Dictionary<string, object>(); return _rigs; }
                var root = (Dictionary<string, object>)MiniJson.Parse(ta.text);
                _expr = root.TryGetValue("expressions", out var e) ? (Dictionary<string, object>)e : new Dictionary<string, object>();
                foreach (var o in (List<object>)root["rigs"])
                {
                    var d = (Dictionary<string, object>)o;
                    var r = new RigDef { Id = (string)d["id"], Size = V(d["size"]), EdgeY = d["edgeY"] == null ? -1f : F(d["edgeY"]) };
                    var arms = (List<object>)d["armPivotPx"];
                    for (int k = 0; k < 2; k++) r.ArmPivot[k] = V(arms[k]);
                    var eyes = (List<object>)d["eyes"];
                    for (int k = 0; k < 2; k++)
                    {
                        var ed = (Dictionary<string, object>)eyes[k];
                        r.EyeCenter[k] = V(ed["center"]);
                        r.EyeMax[k] = V(ed["maxOffset"]);
                    }
                    _rigs[r.Id] = r;
                }
                foreach (var o in (List<object>)root["layers"])
                {
                    var d = (Dictionary<string, object>)o;
                    if (!_rigs.TryGetValue((string)d["rig"], out var r)) continue;
                    var c = (List<object>)d["crop"];
                    r.Layers.Add(new Layer
                    {
                        Path = (string)d["path"], Name = (string)d["name"], Crop = new Rect(F(c[0]), F(c[1]), F(c[2]), F(c[3])),
                        PivotPx = V(d["pivotPx"]), Z = (int)F(d["z"]),
                    });
                }
                foreach (var r in _rigs.Values) r.Layers.Sort((a, b) => a.Z.CompareTo(b.Z));
                return _rigs;
            }
        }

        private static Vector2 V(object o) { var l = (List<object>)o; return new Vector2(F(l[0]), F(l[1])); }

        public static Dictionary<string, object> Obj(Dictionary<string, object> d, string k) =>
            d != null && d.TryGetValue(k, out var v) && v is Dictionary<string, object> r ? r : new Dictionary<string, object>();

        public static float Num(Dictionary<string, object> d, string k, float def) => d != null && d.TryGetValue(k, out var v) && v != null && !(v is List<object>) ? F(v) : def;

        public static Vector2 Range(Dictionary<string, object> d, string k, Vector2 def) =>
            d != null && d.TryGetValue(k, out var v) && v is List<object> l && l.Count >= 2 ? new Vector2(F(l[0]), F(l[1])) : def;
    }

    /// <summary>
    /// Mimikli canlı (ChatGPT Mimik_TR.md + expressions.json): katmanlar aynı tuvalde; göz bebeği ve parlama göz maskesi altında kayar.
    /// Öncelik: sevinç &gt; tek bant heyecanı &gt; yakın sarılma şaşkınlığı &gt; dokunmaya bakış &gt; endişe &gt; bekleme. Kaş/ağız geçişi
    /// 45 ms çapraz söner; kırpma 35/55/35 ms. Kök hareketi tek ölçekle, hitbox ve mantık etkilenmez.
    /// </summary>
    public sealed class TapeCritter
    {
        public readonly string Kind;
        public readonly bool Free;
        public readonly RectTransform Root;
        private readonly TapeArt.RigDef _rig;
        private readonly Dictionary<string, Image> _img = new Dictionary<string, Image>();
        /// <summary>V3.2 F39.2 donma: soğuk renk karışımı (göz/ağız katmanlarına oranın %35'i).</summary>
        public Color ColdRgb = Color.white;
        public float ColdAmt;
        private bool _coldWas;
        private readonly Dictionary<string, float> _alpha = new Dictionary<string, float>();
        private readonly RectTransform[] _arm = new RectTransform[2], _armShadow = new RectTransform[2];
        private readonly RectTransform[] _gaze = new RectTransform[4]; // pupil L/R, glint L/R
        private readonly RectTransform[] _eyeGroup = new RectTransform[2];
        private readonly System.Random _rng;
        private readonly Dictionary<string, object> _ex, _var;

        // İfade hedefleri.
        private string _brow = "normal", _mouth = "calm";
        private int _lid; // 0 açık, 1 yarı, 2 kapalı
        private float _blush = 0.6f, _eyeScale = 1f;
        private Vector2 _gazeNow, _gazeFrom, _gazeTo;
        private float _gazeT0, _gazeDur = 0.1f;
        private float _now, _nextBlink, _nextLook, _lookBack = -1f, _modeEnd, _nearCool, _lowNext;
        private int _blinkPhase = -1;
        private float _blinkT;
        private bool _doubleBlink;
        private int _mode; // 0 bekleme, 1 endişe, 2 bakış, 3 şaşkınlık, 4 heyecan, 5 sevinç
        private float _wave0, _waveDur, _waveAmp;
        private int _waveCount;

        public float Amplitude = 1f; // dört hedefte uzak olanlar %40

        private readonly RectTransform _clip, _body;
        private readonly RectMask2D _clipMask;
        private readonly Vector2 _bodyBase;
        private float _duckHead, _duckPaw;
        // F26: baş çevirme (gözler önce, baş türüne göre gecikmeli takip).
        private float _headX, _lvl, _turnAng, _turnShift, _turnLift, _turnSx = 1f;

        /// <summary>Kaybetme pozu: yüzgeç açısı eki (sol, sağ; derece) ve nefes süresi (sn, 0 = yok).</summary>
        public float ArmBiasL, ArmBiasR, Breath;

        /// <summary>
        /// Revizyon 04 F02: kıvrım yaklaşırken saklanma. head 0..1 → baş 40 px iner, ölçek 1→0,88 (kenarın 6 px altı kırpılır);
        /// paw 0..1 → yüzgeçler 19 px iner. Değerler ekran pikselidir.
        /// </summary>
        public void Duck(float head, float paw)
        {
            _duckHead = Mathf.Clamp01(head);
            _duckPaw = Mathf.Clamp01(paw);
            ApplyDuck();
        }

        public float DuckHead => _duckHead;

        private void ApplyDuck()
        {
            if (_rig == null || !_body) return;
            float k = Root.localScale.x > 0.0001f ? 1f / Root.localScale.x : 1f;
            float breath = Breath > 0f ? 1f + 0.012f * Mathf.Sin(_now / Breath * Mathf.PI * 2f) : 1f;
            _body.anchoredPosition = _bodyBase + new Vector2(_turnShift * k, (-40f * _duckHead + _turnLift) * k);
            float sc = Mathf.Lerp(1f, 0.88f, _duckHead);
            _body.localScale = new Vector3(sc * _turnSx, sc * breath, 1f);
            _body.localRotation = Quaternion.Euler(0f, 0f, -_turnAng);
            if (_clipMask) _clip.sizeDelta = new Vector2(0f, _duckHead > 0.001f ? _rig.EdgeY + 6f * k : _rig.Size.y);
            for (int s = 0; s < 2; s++)
            {
                if (_arm[s]) _arm[s].localPosition = BaseLocal(_arm[s]) + new Vector3(0f, -19f * k * _duckPaw, 0f);
                if (_armShadow[s]) _armShadow[s].localPosition = BaseLocal(_armShadow[s]) + new Vector3(0f, -19f * k * _duckPaw, 0f);
            }
        }

        /// <summary>Bakışı sabit bir yöne çevirir (kaybetme: göz bebekleri aşağı).</summary>
        public void Gaze(Vector2 dir) => SetGaze(dir, 0.12f);

        public void SetBlush(float b) => _blush = b;

        public TapeCritter(Transform parent, string kind, bool free, int seed)
        {
            Kind = kind;
            Free = free;
            _rng = new System.Random(seed);
            TapeArt.Rigs.TryGetValue(kind + (free ? "/free" : "/peek"), out _rig);
            _ex = TapeArt.Expressions;
            _var = TapeArt.Obj(TapeArt.Obj(_ex, "variants"), kind);
            Root = UiFactory.Rect("Critter_" + kind, parent);
            Root.anchorMin = Root.anchorMax = new Vector2(0f, 1f);
            if (_rig == null) { Root.sizeDelta = new Vector2(10, 10); return; }
            Root.sizeDelta = _rig.Size;
            // Kök pivotu: peek'te bant ön kenarı (edgeY) ortası, free'de merkez.
            Root.pivot = free || _rig.EdgeY < 0f ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 1f - _rig.EdgeY / _rig.Size.y);
            // Revizyon 04 F02: gövde (baş, gözler) ayrı katmanda; peek'te bant açıklığına iner ve kenarın 6 px altından kırpılır.
            // Yüzgeçler ve gölgeleri kökte kalır (ön dudağın önünde).
            _clip = UiFactory.Rect("Clip", Root);
            _clip.anchorMin = new Vector2(0f, 1f); _clip.anchorMax = new Vector2(1f, 1f); _clip.pivot = new Vector2(0.5f, 1f);
            _clip.anchoredPosition = Vector2.zero; _clip.sizeDelta = new Vector2(0f, _rig.Size.y);
            if (!free) _clipMask = _clip.gameObject.AddComponent<RectMask2D>();
            _body = UiFactory.Rect("Body", _clip);
            _body.anchorMin = _body.anchorMax = new Vector2(0f, 1f);
            _body.pivot = Root.pivot;
            _body.sizeDelta = _rig.Size;
            _bodyBase = new Vector2(Root.pivot.x * _rig.Size.x, -(1f - Root.pivot.y) * _rig.Size.y);
            _body.anchoredPosition = _bodyBase;
            var masks = new RectTransform[2];
            foreach (var l in _rig.Layers)
            {
                if (l.Name == "mask_L" || l.Name == "mask_R")
                {
                    int side = l.Name.EndsWith("_L") ? 0 : 1;
                    var mrt = Place(UiFactory.Rect(l.Name, _body), l, Vector2.zero);
                    var mimg = mrt.gameObject.AddComponent<Image>();
                    mimg.sprite = TapeArt.Rig(l.Path);
                    mimg.raycastTarget = false;
                    var mask = mrt.gameObject.AddComponent<Mask>();
                    mask.showMaskGraphic = false;
                    masks[side] = mrt;
                }
            }
            foreach (var l in _rig.Layers)
            {
                if (l.Name.StartsWith("mask_")) continue;
                bool gaze = l.Name.StartsWith("pupil_") || l.Name.StartsWith("glint_");
                int side = l.Name.EndsWith("_L") ? 0 : 1;
                bool front = l.Name.StartsWith("arm_") || l.Name.StartsWith("edgeShadow_");
                Transform host = front ? (Transform)Root : _body;
                Vector2 origin = Vector2.zero;
                if (gaze && masks[side])
                {
                    host = masks[side];
                    var mc = _rig.Layers.Find(x => x.Name == (side == 0 ? "mask_L" : "mask_R"));
                    origin = new Vector2(mc.Crop.x, mc.Crop.y);
                }
                var img = TapeArt.Img(l.Name, host, TapeArt.Rig(l.Path));
                var rt = Place(img.rectTransform, l, origin);
                _img[l.Name] = img;
                if (gaze) _gaze[(l.Name.StartsWith("pupil_") ? 0 : 2) + side] = rt;
                if (l.Name == "arm_L") _arm[0] = rt;
                if (l.Name == "arm_R") _arm[1] = rt;
                if (l.Name == "edgeShadow_L") _armShadow[0] = rt;
                if (l.Name == "edgeShadow_R") _armShadow[1] = rt;
            }
            // Maske sırası: göz akından hemen sonra (manifest z ile), kapaklar maskenin üstünde.
            for (int s = 0; s < 2; s++)
            {
                if (!masks[s]) continue;
                string white = s == 0 ? "white_L" : "white_R";
                if (_img.TryGetValue(white, out var w)) masks[s].SetSiblingIndex(w.transform.GetSiblingIndex() + 1);
                _eyeGroup[s] = masks[s];
            }
            foreach (var k in _img.Keys) _alpha[k] = k == "spout" ? 0f : 1f;
            float delay = (float)_rng.NextDouble() * 1.7f;
            _nextBlink = delay + BlinkGap();
            _nextLook = delay + RangeRnd(TapeArt.Range(TapeArt.Obj(_ex, "idle"), "lookInterval", new Vector2(1800, 3600)) / 1000f);
            _lowNext = 3f + (float)_rng.NextDouble() * 2f;
            Apply(1f);
        }

        /// <summary>Kırpılmış katman: tuvalin sol üstünden crop konumu, pivot pivotPx'te.</summary>
        private static RectTransform Place(RectTransform rt, TapeArt.Layer l, Vector2 origin)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(l.Crop.width, l.Crop.height);
            rt.pivot = new Vector2((l.PivotPx.x - l.Crop.x) / l.Crop.width, 1f - (l.PivotPx.y - l.Crop.y) / l.Crop.height);
            rt.anchoredPosition = new Vector2(l.PivotPx.x - origin.x, -(l.PivotPx.y - origin.y));
            return rt;
        }

        private float RangeRnd(Vector2 r) => Mathf.Lerp(r.x, r.y, (float)_rng.NextDouble());
        private float BlinkGap() => RangeRnd(TapeArt.Range(_var, "blinkInterval", new Vector2(2600, 4400)) / 1000f);
        private float GazeMul => TapeArt.Num(_var, "gazeDurationMultiplier", 1f);

        // ---- Olaylar ---------------------------------------------------------------------------------------------------------------
        /// <summary>Dokunulan noktaya bak (yerel tuval yönü; y aşağı).</summary>
        public void LookAt(Vector2 dirCanvas, bool hold)
        {
            if (_mode > 2 || _rig == null) return;
            var tr = TapeArt.Obj(_ex, "track");
            SetGaze(dirCanvas.normalized * Amplitude, TapeArt.Num(tr, "go", 90) / 1000f);
            _mode = 2;
            _modeEnd = hold ? float.MaxValue : _now + TapeArt.Num(tr, "holdAfterUp", 180) / 1000f;
            _brow = "normal"; _mouth = "calm";
        }

        public void ReleaseLook()
        {
            if (_mode != 2) return;
            _modeEnd = _now + TapeArt.Num(TapeArt.Obj(_ex, "track"), "holdAfterUp", 180) / 1000f;
        }

        /// <summary>Komşu hücredeki bant sarıldı: kısa şaşkınlık (bekleme 750 ms).</summary>
        public void NearPeel(Vector2 dirCanvas)
        {
            if (_mode > 3 || _now < _nearCool || _rig == null) return;
            var n = TapeArt.Obj(_ex, "nearPeel");
            _mode = 3;
            _brow = "raised"; _mouth = "oh"; _blush = TapeArt.Num(n, "blush", 0.75f); _lid = 0; _blinkPhase = -1;
            _eyeScale = 1.06f;
            SetGaze(dirCanvas.normalized * 0.8f, 0.06f);
            _modeEnd = _now + (TapeArt.Num(n, "in", 60) + TapeArt.Num(n, "hold", 200)) / 1000f;
            _nearCool = _now + TapeArt.Num(n, "cooldown", 750) / 1000f;
        }

        /// <summary>Üstünde tek bant kaldı: heyecan, iki yüzgeç sallama.</summary>
        public void LastTape()
        {
            if (_mode > 4 || _rig == null) return;
            var n = TapeArt.Obj(_ex, "lastTape");
            _mode = 4;
            _brow = "raised"; _mouth = "laugh"; _blush = TapeArt.Num(n, "blush", 0.95f); _lid = 0; _blinkPhase = -1;
            _eyeScale = 1f;
            float hold = TapeArt.Num(n, "hold", 400) / 1000f;
            _modeEnd = _now + TapeArt.Num(n, "in", 120) / 1000f + hold;
            Wave((int)TapeArt.Num(n, "waveCount", 2), hold, ArmDeg);
        }

        /// <summary>Sonlu hamlede 1–2 hamle kaldı: 3–5 sn'de bir kısa endişe.</summary>
        public void LowMoves(bool on)
        {
            if (!on || _rig == null || _mode != 0 || _now < _lowNext) return;
            var n = TapeArt.Obj(_ex, "lowMoves");
            _mode = 1;
            _brow = "furrow"; _mouth = "worry"; _blush = TapeArt.Num(n, "blush", 0.45f); _lid = 1;
            float half = TapeArt.Num(n, "half", 150) / 1000f, open = TapeArt.Num(n, "open", 420) / 1000f;
            _lowHalfEnd = _now + TapeArt.Num(n, "in", 120) / 1000f + half;
            _modeEnd = _lowHalfEnd + open;
            _lowNext = _modeEnd + RangeRnd(TapeArt.Range(n, "interval", new Vector2(3000, 5000)) / 1000f);
        }

        private float _lowHalfEnd;

        /// <summary>Kurtarılma sevinci (free pozunda; süre türe göre). 0..1 ilerlemeye göre gözler açık → kapalı gülüş → açık.</summary>
        public void Rescue()
        {
            if (_rig == null) return;
            _mode = 5;
            _brow = "raised"; _mouth = "laugh"; _blush = 1f; _lid = 0;
            _modeEnd = float.MaxValue;
            float dur = RescueSec;
            Wave(2, dur * 0.8f, ArmDeg);
        }

        public float RescueSec => TapeArt.Num(_var, "rescue", 400) / 1000f;

        private float ArmDeg
        {
            get
            {
                var r = TapeArt.Range(_var, "armDegrees", new Vector2(8, 14));
                return Free ? r.y : r.x;
            }
        }

        private Image _lip, _hole;

        /// <summary>
        /// Bölüm 500 ek paketi 2.1: canlı bant açıklığından bakar. Açıklık gölgesi (150×108, pivot 40/216) başın arkasında, taşıyıcı
        /// bant renginde ön dudak (150×50, pivot .85, P+5) başın önünde, yüzgeçler ve gölgeleri en önde. P = kökün ön kenar çizgisi.
        /// </summary>
        public void AddOpening(string color, bool horizontal)
        {
            if (_rig == null || Free) return;
            float k = Root.localScale.x > 0.0001f ? 1f / Root.localScale.x : 1f;
            var p = new Vector2(_rig.Size.x / 2f, -_rig.EdgeY);
            _hole = TapeArt.Img("Opening", Root, TapeArt.S("Peek/PeekOpeningShadow"));
            var h = _hole.rectTransform;
            h.anchorMin = h.anchorMax = new Vector2(0f, 1f);
            h.pivot = new Vector2(0.5f, 40f / 216f);
            h.sizeDelta = new Vector2(150f, 108f) * k;
            h.anchoredPosition = p;
            h.SetAsFirstSibling();
            _lip = TapeArt.Img("Lip", Root, null);
            var l = _lip.rectTransform;
            l.anchorMin = l.anchorMax = new Vector2(0f, 1f);
            l.pivot = new Vector2(0.5f, 0.85f);
            l.sizeDelta = new Vector2(150f, 50f) * k;
            l.anchoredPosition = p + new Vector2(0f, 5f * k);
            int front = Root.childCount;
            foreach (var n in new[] { "edgeShadow_L", "edgeShadow_R", "arm_L", "arm_R" })
                if (_img.TryGetValue(n, out var im) && im) front = Mathf.Min(front, im.transform.GetSiblingIndex());
            l.SetSiblingIndex(Mathf.Min(front, Root.childCount - 1));
            SetLip(color, horizontal);
        }

        private readonly List<(Image img, float a, float rgb)> _pocket = new List<(Image, float, float)>();

        /// <summary>
        /// F23 (Art V2.4) katmanlı kurtarma cebi: renkler alttan üste (0 = canlının tuttuğu kurtarma bandı, son = ilk kalkacak).
        /// İç derinlik başın arkasında (çizginin 37,5 px üstü); dudaklar 150×22, merkezleri çizginin 8,5 / 21,5 (20,5) / 32,5 px altında;
        /// her dudaktan önce 7 px yukarıda temas gölgesi (alfa .28; aynı renk komşuda .32 ve arkadaki dudak RGB .88).
        /// İlk dudak patilerin arkasında, diğerleri önünde. Eski tek ön dudak kapanır.
        /// </summary>
        public void SetPocket(IList<string> colors)
        {
            foreach (var pi in _pocket) if (pi.img) { if (Application.isPlaying) UnityEngine.Object.Destroy(pi.img.gameObject); else UnityEngine.Object.DestroyImmediate(pi.img.gameObject); }
            _pocket.Clear();
            if (_rig == null || Free) return;
            if (_lip) _lip.enabled = false;
            if (_hole) _hole.enabled = false;
            _pocketOn = true;
            int n = colors.Count;
            if (n == 0) return;
            float k = Root.localScale.x > 0.0001f ? 1f / Root.localScale.x : 1f;
            var p = new Vector2(_rig.Size.x / 2f, -_rig.EdgeY);
            Image Make(string name, string path, float w, float h, float dy, float a, float rgb)
            {
                var im = TapeArt.Img(name, Root, TapeArt.S(path));
                var r = im.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
                r.pivot = new Vector2(0.5f, 0.5f);
                r.sizeDelta = new Vector2(w, h) * k;
                r.anchoredPosition = p + new Vector2(0f, -dy * k);
                im.color = new Color(rgb, rgb, rgb, a * Fade);
                _pocket.Add((im, a, rgb));
                return im;
            }
            var inner = Make("PocketInterior", "Pocket/CreaturePocket_Interior", 150f, 90f, -37.5f, 0.75f, 1f);
            inner.transform.SetAsFirstSibling();
            float[] cy = n == 1 ? new[] { 8.5f } : n == 2 ? new[] { 8.5f, 21.5f } : new[] { 8.5f, 20.5f, 32.5f };
            int armAt = Root.childCount;
            foreach (var nm in new[] { "edgeShadow_L", "edgeShadow_R", "arm_L", "arm_R" })
                if (_img.TryGetValue(nm, out var im) && im) armAt = Mathf.Min(armAt, im.transform.GetSiblingIndex());
            for (int i = 0; i < Mathf.Min(n, 3); i++)
            {
                string c = colors[i];
                bool samePrev = i > 0 && colors[i - 1] == c, sameNext = i < n - 1 && colors[i + 1] == c;
                string cap = c == "red" ? "Red" : c == "yellow" ? "Yellow" : c == "mint" ? "Mint" : "Purple";
                var sh = Make("PocketShadow", "Pocket/CreatureLip_ContactShadow", 150f, 14f, cy[i] - 7f, samePrev ? 0.32f : 0.28f, 1f);
                var lp = Make("PocketLip", "Pocket/CreatureLip_" + cap, 150f, 22f, cy[i], 1f, sameNext ? 0.88f : 1f);
                if (i == 0) { sh.transform.SetSiblingIndex(armAt); lp.transform.SetSiblingIndex(armAt + 1); }
                else { sh.transform.SetAsLastSibling(); lp.transform.SetAsLastSibling(); }
            }
        }

        private bool _pocketOn;

        /// <summary>Taşıyıcı bant değişince dudak rengi (null: açıklık söner).</summary>
        public void SetLip(string color, bool horizontal)
        {
            if (!_lip || _pocketOn) return;
            // V2.2: taşıyıcı yatay ise _H, dikey ise _V; ikisi de döndürülmez.
            // A3.1 özel bant: turkuaz dudak elektrik mavisine boyanır (#079CEB ağırlıklı).
            bool spc = color == "special";
            var sp = string.IsNullOrEmpty(color) ? null : TapeArt.S("Peek/" + (spc ? "mint" : color) + "_PeekLip_" + (horizontal ? "H" : "V"));
            _lip.color = spc ? new Color(0.36f, 0.72f, 1f, 1f) : Color.white;
            _lip.sprite = sp;
            _lip.enabled = sp != null;
            if (_hole) _hole.enabled = sp != null;
        }

        /// <summary>Sabit ifade (kaybetme paneli: furrow + worry, gözler açık).</summary>
        public void Hold(string brow, string mouth)
        {
            _mode = 6; _brow = brow; _mouth = mouth; _lid = 0; _blush = 0.6f; _modeEnd = float.MaxValue; _blinkPhase = -1;
        }

        public void ResetNeutral()
        {
            _mode = 0; _brow = "normal"; _mouth = "calm"; _lid = 0; _blush = 0.6f; _eyeScale = 1f; _blinkPhase = -1; _waveCount = 0;
            SetGaze(Vector2.zero, 0.15f);
        }

        private void Wave(int count, float dur, float deg)
        {
            _wave0 = _now; _waveDur = Mathf.Max(0.1f, dur); _waveCount = count; _waveAmp = deg;
        }

        private void SetGaze(Vector2 to, float dur)
        {
            _gazeFrom = _gazeNow; _gazeTo = Vector2.ClampMagnitude(to, 1f); _gazeT0 = _now; _gazeDur = Mathf.Max(0.01f, dur * GazeMul);
        }

        /// <summary>Sevinç sırasında göz evresi (rescue ilerlemesi 0..1).</summary>
        private float _rescueP = -1f;

        public void RescuePhase(float p)
        {
            if (_mode != 5) return;
            _rescueP = p;
            if (p < 0.2f) { _lid = 0; _brow = "raised"; }
            else if (p < 0.65f) { _lid = 2; _brow = "normal"; }
            else { _lid = 0; _brow = "normal"; }
        }

        // ---- Saat ------------------------------------------------------------------------------------------------------------------
        public void Tick(float dt)
        {
            if (_rig == null || !Root) return;
            _now += dt;
            if (_mode != 5 && _mode != 6 && _now >= _modeEnd)
            {
                if (_mode == 2) SetGaze(Vector2.zero, TapeArt.Num(TapeArt.Obj(_ex, "track"), "return", 150) / 1000f);
                if (_mode != 0) { _mode = 0; _brow = "normal"; _mouth = "calm"; _lid = 0; _blush = 0.6f; _eyeScale = 1f; }
                _modeEnd = float.MaxValue;
            }
            if (_mode == 1 && _now >= _lowHalfEnd) { _lid = 0; SetGaze(new Vector2(0f, -0.5f), 0.12f); }
            // Bekleme: ara ara etrafa bakış.
            if (_mode == 0)
            {
                var idle = TapeArt.Obj(_ex, "idle");
                if (_lookBack > 0f && _now >= _lookBack) { SetGaze(Vector2.zero, TapeArt.Num(idle, "return", 160) / 1000f); _lookBack = -1f; }
                if (_now >= _nextLook)
                {
                    float a = (float)_rng.NextDouble() * Mathf.PI * 2f, m = Mathf.Lerp(0.35f, 0.5f, (float)_rng.NextDouble());
                    SetGaze(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * m, TapeArt.Num(idle, "go", 110) / 1000f);
                    _lookBack = _now + 0.11f + RangeRnd(TapeArt.Range(idle, "hold", new Vector2(350, 750)) / 1000f);
                    _nextLook = _now + RangeRnd(TapeArt.Range(idle, "lookInterval", new Vector2(1800, 3600)) / 1000f);
                }
            }
            // Göz kırpma (şaşkınlık ve heyecanda yok).
            if (_blinkPhase < 0 && (_mode == 0 || _mode == 2 || _mode == 6) && _now >= _nextBlink) { _blinkPhase = 0; _blinkT = _now; }
            int blinkLid = -1;
            if (_blinkPhase >= 0)
            {
                var b = TapeArt.Obj(_ex, "blink");
                float h1 = TapeArt.Num(b, "halfIn", 35) / 1000f, c = TapeArt.Num(_var, "closed", TapeArt.Num(b, "closed", 55)) / 1000f, h2 = TapeArt.Num(b, "halfOut", 35) / 1000f;
                float t = _now - _blinkT;
                blinkLid = t < h1 ? 1 : t < h1 + c ? 2 : t < h1 + c + h2 ? 1 : -1;
                if (blinkLid < 0)
                {
                    _blinkPhase = -1;
                    bool again = !_doubleBlink && (float)_rng.NextDouble() < TapeArt.Num(_var, "doubleBlinkChance", 0f);
                    _doubleBlink = again;
                    _nextBlink = again ? _now + TapeArt.Num(_var, "doubleBlinkGap", 130) / 1000f : _now + BlinkGap();
                }
            }
            // Bakış.
            float gp = Mathf.Clamp01((_now - _gazeT0) / _gazeDur);
            float e = 1f - Mathf.Pow(1f - gp, 3f);
            _gazeNow = Vector2.Lerp(_gazeFrom, _gazeTo, e);
            for (int s = 0; s < 2; s++)
            {
                var off = new Vector2(_gazeNow.x * _rig.EyeMax[s].x, -_gazeNow.y * _rig.EyeMax[s].y);
                if (_gaze[s]) _gaze[s].localPosition = BaseLocal(_gaze[s]) + (Vector3)off;
                if (_gaze[2 + s]) _gaze[2 + s].localPosition = BaseLocal(_gaze[2 + s]) + (Vector3)off;
                if (_eyeGroup[s]) _eyeGroup[s].localScale = Vector3.one * Mathf.MoveTowards(_eyeGroup[s].localScale.y, _eyeScale, dt * 1.2f);
            }
            // Yüzgeç sallama (başlangıç açısından sinüs; samur free tersi).
            float armA = 0f;
            if (_waveCount > 0)
            {
                float wp = (_now - _wave0) / _waveDur;
                if (wp >= 1f) _waveCount = 0;
                else armA = Mathf.Sin(wp * Mathf.PI * 2f * _waveCount) * _waveAmp * Mathf.Sin(wp * Mathf.PI);
            }
            float sign = Kind == "otter" && Free ? -1f : 1f;
            for (int s = 0; s < 2; s++)
            {
                if (!_arm[s]) continue;
                float ang = (s == 0 ? -1f : 1f) * sign * Mathf.Abs(armA) * Amplitude + (s == 0 ? ArmBiasL : ArmBiasR);
                _arm[s].localRotation = Quaternion.Euler(0f, 0f, ang);
                if (_armShadow[s]) _armShadow[s].localRotation = Quaternion.Euler(0f, 0f, ang * 0.3f);
            }
            if (_armShadow[0]) SetA("edgeShadow_L", armA != 0f ? 0.5f : 1f);
            if (_armShadow[1]) SetA("edgeShadow_R", armA != 0f ? 0.5f : 1f);
            _blinkLidNow = blinkLid;
            Turn(dt);
            ApplyDuck();
            Apply(dt);
        }

        /// <summary>
        /// F26 (Revizyon 06): baş bakış yönüne döner. Normal bakış / yakın hareket / şaşırma: açı 4/7/9° (türe göre en çok
        /// penguen 9, fok 7, samur 10, kaplumbağa 6), yatay kayma 4/6/8, yükselme 1/3/5, yüz ek kayması 2/4/5, göz bebeği 2/3/4,
        /// ağız ve yanak 1/2/3 px, yatay ölçek .995/.98/.97. Uzak göz %5 daralır, uzak yanak alfa .85. Takip süresi türe göre.
        /// </summary>
        private void Turn(float dt)
        {
            float k = Root.localScale.x > 0.0001f ? 1f / Root.localScale.x : 1f;
            // Paket 2–3 (P02/P03 Unity_TR): palyaço balığı ±7° 170 ms, deniz papağanı ±7° 165 ms.
            float tc = Kind == "penguin" ? 0.16f : Kind == "seal" ? 0.21f : Kind == "otter" ? 0.145f : Kind == "clownfish" ? 0.17f : Kind == "puffin" ? 0.165f : Kind == "seahorse" ? 0.18f : Kind == "axolotl" ? 0.19f : 0.25f;
            float kmax = Kind == "penguin" ? 9f : Kind == "seal" ? 7f : Kind == "otter" ? 10f : Kind == "clownfish" || Kind == "puffin" ? 7f : 6f; // denizatı ±6° (P04)
            bool still = _mode == 5 || _mode == 6 || _duckHead > 0.01f;
            float lvlT = still ? 0f : _mode == 3 ? 2f : _mode == 2 ? 1f : 0f;
            _lvl = Mathf.MoveTowards(_lvl, lvlT, dt * 8f);
            float hxT = still ? 0f : Mathf.Clamp(_gazeNow.x, -1f, 1f);
            _headX += (hxT - _headX) * (1f - Mathf.Exp(-dt * 3f / tc));
            float P(float a, float b, float c) => _lvl < 1f ? Mathf.Lerp(a, b, _lvl) : Mathf.Lerp(b, c, _lvl - 1f);
            float ax = Mathf.Abs(_headX);
            _turnAng = Mathf.Min(P(4f, 7f, 9f), kmax) * _headX;
            _turnShift = P(4f, 6f, 8f) * _headX;
            _turnLift = P(1f, 3f, 5f) * ax;
            _turnSx = 1f - (1f - P(0.995f, 0.98f, 0.97f)) * ax;
            float face = P(2f, 4f, 5f) * _headX, pup = P(2f, 3f, 4f) * _headX, mouth = P(1f, 2f, 3f) * _headX;
            int far = _headX > 0f ? 0 : 1;
            foreach (var kv in _img)
            {
                var n = kv.Key;
                if (!kv.Value || n == "base" || n.StartsWith("arm_") || n.StartsWith("back_") || n.StartsWith("middle_") || n.StartsWith("front_") || n.StartsWith("edgeShadow_") || n.StartsWith("pupil_") || n.StartsWith("glint_")) continue;
                var rt = kv.Value.rectTransform;
                float off = face + (n.StartsWith("mouth") || n.StartsWith("nose") || n.StartsWith("blush") ? mouth : 0f);
                rt.localPosition = BaseLocal(rt) + new Vector3(off * k, 0f, 0f);
                bool eye = n.StartsWith("white_") || n.StartsWith("lid");
                int side = n.EndsWith("_L") ? 0 : 1;
                rt.localScale = new Vector3(eye && side == far ? 1f - 0.05f * ax : 1f, 1f, 1f);
            }
            for (int s = 0; s < 2; s++)
            {
                if (_eyeGroup[s])
                {
                    _eyeGroup[s].localPosition = BaseLocal(_eyeGroup[s]) + new Vector3(face * k, 0f, 0f);
                    float es = _eyeGroup[s].localScale.y;
                    _eyeGroup[s].localScale = new Vector3(es * (s == far ? 1f - 0.05f * ax : 1f), es, 1f);
                }
                if (_gaze[s]) _gaze[s].localPosition += new Vector3(pup * k, 0f, 0f);
                if (_gaze[2 + s]) _gaze[2 + s].localPosition += new Vector3(pup * k, 0f, 0f);
            }
        }

        private int _blinkLidNow = -1;
        private readonly Dictionary<RectTransform, Vector3> _base = new Dictionary<RectTransform, Vector3>();

        private Vector3 BaseLocal(RectTransform rt)
        {
            if (!_base.TryGetValue(rt, out var v)) _base[rt] = v = rt.localPosition;
            return v;
        }

        private readonly Dictionary<string, float> _target = new Dictionary<string, float>();

        private void SetA(string name, float a) => _target[name] = a;

        /// <summary>Katman görünürlükleri: kaş/ağız 45 ms çapraz sönme, kapaklar anında.</summary>
        private void Apply(float dt)
        {
            int lid = _blinkLidNow >= 0 ? Mathf.Max(_blinkLidNow, _lid) : _lid;
            foreach (var b in new[] { "normal", "raised", "furrow" })
            {
                SetA("brow_" + b + "_L", _brow == b ? 1f : 0f);
                SetA("brow_" + b + "_R", _brow == b ? 1f : 0f);
            }
            foreach (var m in new[] { "calm", "oh", "laugh", "worry" }) SetA("mouth_" + m, _mouth == m ? 1f : 0f);
            for (int s = 0; s < 2; s++)
            {
                string sd = s == 0 ? "_L" : "_R";
                SetA("white" + sd, lid < 2 ? 1f : 0f);
                SetA("pupil" + sd, lid < 2 ? 1f : 0f);
                SetA("glint" + sd, lid < 2 ? 1f : 0f);
                SetA("lidHalf" + sd, lid == 1 ? 1f : 0f);
                SetA("lidClosed" + sd, lid == 2 ? 1f : 0f);
                SetA("blush" + sd, _blush * ((_headX > 0f ? 0 : 1) == s ? 1f - 0.15f * Mathf.Abs(_headX) : 1f));
            }
            // P05 yavru balina: fıskiye yalnız sevinçte (ölçek .6→1→.9, son kısımda söner), kuyruk kendi pivotunda ±9°.
            if (_img.ContainsKey("spout"))
            {
                float q = _rescueP < 0f ? -1f : Mathf.InverseLerp(0.3f, 0.62f, _rescueP);
                float sa = q <= 0f || q >= 1f ? 0f : q > 0.68f ? 1f - (q - 0.68f) / 0.32f : 1f;
                SetA("spout", sa);
                var sp = _img["spout"];
                if (sp) sp.rectTransform.localScale = Vector3.one * (q < 0.5f ? Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(q * 2f)) : Mathf.Lerp(1f, 0.9f, (q - 0.5f) * 2f));
            }
            if (_img.TryGetValue("tail", out var tl) && tl)
                tl.rectTransform.localRotation = Quaternion.Euler(0f, 0f, _rescueP < 0f ? 0f : Mathf.Sin(_rescueP * Mathf.PI * 4f) * 9f * (1f - _rescueP));
            // P08 aksolotl: solungaçlar kendi kökünde ters yönde ±5°, 1,8 s; şaşırmada 12° açılır.
            if (_img.TryGetValue("gill_L", out var gl) && gl && _img.TryGetValue("gill_R", out var gr) && gr)
            {
                float ga = Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 1.8f) * 5f + (_mode == 3 ? 12f : 0f);
                gl.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ga);
                gr.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -ga);
            }
            // P09 ahtapot: kurtarmada kol çiftleri 0/45/90/135 ms gecikmeyle 300 ms sinüs, ±9/6/5/4°, sağ-sol karşıt.
            if (_img.ContainsKey("back_L"))
            {
                string[] pr = { "back", "middle", "front" };
                float[] amp = { 6f, 5f, 4f };
                for (int i = 0; i < 3; i++)
                {
                    float tt = _rescueP < 0f ? -1f : _rescueP * 1.1f - 0.045f * (i + 1);
                    float an = tt < 0f || tt > 0.3f ? 0f : Mathf.Sin(tt / 0.3f * Mathf.PI * 2f) * amp[i];
                    if (_img.TryGetValue(pr[i] + "_L", out var a1) && a1) a1.rectTransform.localRotation = Quaternion.Euler(0f, 0f, an);
                    if (_img.TryGetValue(pr[i] + "_R", out var a2) && a2) a2.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -an);
                }
            }
            float step = dt / 0.045f;
            foreach (var kv in _img)
            {
                if (!kv.Value) continue;
                float target = _target.TryGetValue(kv.Key, out var t) ? t : 1f;
                bool instant = kv.Key.StartsWith("lid") || kv.Key.StartsWith("white") || kv.Key.StartsWith("pupil") || kv.Key.StartsWith("glint");
                float a = _alpha.TryGetValue(kv.Key, out var cur) ? cur : 1f;
                a = instant ? target : Mathf.MoveTowards(a, target, step);
                _alpha[kv.Key] = a;
                var c = kv.Value.color;
                c.a = a * Fade;
                if (ColdAmt > 0f || _coldWas)
                {
                    bool face = kv.Key.StartsWith("white") || kv.Key.StartsWith("pupil") || kv.Key.StartsWith("mouth") || kv.Key.StartsWith("glint") || kv.Key.StartsWith("lid");
                    var tint = Color.Lerp(Color.white, ColdRgb, ColdAmt * (face ? 0.35f : 1f));
                    c.r = tint.r; c.g = tint.g; c.b = tint.b;
                }
                kv.Value.color = c;
                kv.Value.enabled = c.a > 0.004f;
            }
            _coldWas = ColdAmt > 0f;
            if (_lip) _lip.color = new Color(1f, 1f, 1f, Fade);
            foreach (var pi in _pocket) if (pi.img) pi.img.color = new Color(pi.rgb, pi.rgb, pi.rgb, pi.a * Fade);
            if (_hole) _hole.color = new Color(1f, 1f, 1f, Fade);
        }

        /// <summary>Toplu saydamlık (kurtarmada son 90 ms, peek sönmesi).</summary>
        public float Fade = 1f;
    }
}
