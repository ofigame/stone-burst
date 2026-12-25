using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Bant ana sayfası "Küre Yolculuğu" (ChatGPT 2026-12-25, saten_kure paketi; hareket_tr.md). Kullanıcı: "yolculuk haritamız
    /// vardı ya dönen küre, ondan yapalım; yolda bantlar olsun ama kıvrımlı değil düz; sağında solunda kurtardığımız canlılar,
    /// taşlar olsun; yine dönen küre hissi versin". 1–500 tek kesintisiz yol: ondalıklı konum P, açı θ = 20° + 14°·(L − P),
    /// y = 1480 − 930·sinθ, yol genişliği B = 110 + 0,384·(y − 550); bant B'nin 1,42 (güncel) / 0,87 (geçilen) / 1,06 (kilitli)
    /// katı, h = 0,37·w·cos(θ)^0,55; ufukta 76°→90° ve altta 1630→1780 arası saydamlaşma. Havuz: floor(P)−4…+6 (11 bant).
    /// Yan nesneler sabit dünya konumunda (6 + ofset + 5k), bölgeye göre tür; kurtarılmamış tür gizli. Bölge sınırında
    /// (100/200/300/400) zemin P = N…N+1 arasında yumuşak geçer, rozet N + 0,5'te değişir, sınıra köprü kopyası gelir.
    /// Sürükleme içerik parmağı izler (aşağı çekince bantlar aşağı iner, ileri bölümler ufuktan gelir); bırakınca en yakın
    /// bölüme 240 ms. OYNA ve güncel bant güncel bölümü, geçilen bant kendi bölümünü açar; kilitli bant iki kez 4 px sallanır.
    /// </summary>
    public sealed class SatinGlobeHome : MonoBehaviour
    {
        public const string Dir = "Tape/SatinGlobe/";

        public Action<int> Play;
        public Action Aquarium, Regions, Settings, HeartsPressed, Shop;

        private SatinHome.Info _info;
        private RectTransform _stage, _bands, _links, _side;
        private RawImage _sky, _sky2, _shore, _shore2;
        private RollingGround _ground, _ground2, _road;
        private TextMeshProUGUI _region, _heartTimer, _playLabel;
        private float _p, _t, _vel;
        private int _a, _shownRegion = -1;
        private bool _drag, _travel;
        private float _from, _to, _clock, _dur;
        private readonly SatinAnim _anim = new SatinAnim();
        private readonly List<Band> _pool = new List<Band>();
        private readonly List<TapeMesh> _tapes = new List<TapeMesh>();
        private readonly SatinGlobe.Pose[] _gemPose = new SatinGlobe.Pose[11];
        private readonly List<Side> _sides = new List<Side>();
        private readonly List<Side> _sideOrder = new List<Side>();

        // ChatGPT bölge yan canlıları (sol, sağ) ve taş.
        private static readonly string[][] Pets =
        {
            new[] { "penguin", "seal" }, new[] { "clownfish", "otter" }, new[] { "puffin", "seal" },
            new[] { "otter", "axolotl" }, new[] { "dolphin", "whale" },
        };
        private static readonly string[][] PetFiles =
        {
            new[] { "penguin_map", "r1_seal" }, new[] { "clownfish", "r2_pet" }, new[] { "puffin", "r3_pet" },
            new[] { "otter", "r4_pet" }, new[] { "dolphin", "r5_pet" },
        };
        // ChatGPT V3 yuvalar.csv: çapa A = 6 + 8k, L = A + fark. tür: 0 taş (1. bölge gem_group), 1 sol canlı, 2 sağ canlı,
        // 3 karlı çam, 4 karlı kaya (3–4 yalnız 1. bölge).
        private static readonly (float off, int side, float w, float dist, int kind)[] SideSlots =
        {
            (2.22f, -1, 300f, 1.26f, 3), (2.48f, 1, 176f, 1.32f, 4), (1f, 1, 315f, 1.12f, 2), (1.28f, -1, 183f, 1.36f, 0),
            (-0.34f, -1, 211f, 1.10f, 1), (-0.59f, 1, 218f, 1.04f, 3), (-1.62f, 1, 152f, 1f, 0), (-1.64f, -1, 168f, 1f, 4),
        };

        // V4 Kristal Yolu: bölüm düğmesi kristal; iki kristal arasında yukarı oklu dikey bant.
        private sealed class Band
        {
            public RectTransform Root, Shadow, Face, Icon, Glow, Label;
            public Image FaceImg, IconImg;
            public TextMeshProUGUI Text, TextShadow;
            public CanvasGroup Group;
            public int Level;
            public float Shake;
            public SatinGlobe.Pose Pose;
        }

        private static readonly string[] StripFiles = { "mint_up", "purple_up", "yellow_up", "red_up" };

        private sealed class Side
        {
            public RectTransform Root, Base, Img;
            public Image Pic;
            public float L, W, Aspect, Hop, Dist;
            public int SideDir;
            public Sprite Normal, Blink;
        }

        private int Total => Mathf.Max(1, _info.Total);
        private static int RegionOf(float level) => Mathf.Clamp(Mathf.FloorToInt((level - 1f) / SatinHome.RegionSize), 0, SatinHome.RegionNames.Length - 1);
        private bool Done(int k) => k < _a || (_info.IsDone != null && _info.IsDone(k));

        public static SatinGlobeHome Create(RectTransform parent, SatinHome.Info info)
        {
            var go = new GameObject("SatinGlobeHome", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<SatinGlobeHome>();
            UiFactory.Stretch((RectTransform)go.transform);
            h._info = info;
            h._a = Mathf.Clamp(info.Current, 1, h.Total);
            h._p = h._a;
            h.Build();
            return h;
        }

        public void Refresh(SatinHome.Info info) { _info = info; _a = Mathf.Clamp(info.Current, 1, Total); Build(); }

        /// <summary>Yakalama/test: konuma git (animasyonsuz).</summary>
        public void SetPosition(float p) { _p = Mathf.Clamp(p, 1f, Total); _travel = false; Layout(); }

        private static Sprite S(string f) => SatinKit.S("ui/" + f, Dir);

        private static RectTransform Put(RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(cx, -cy);
            return rt;
        }

        private Image Pic(Transform parent, string name, string file, float x, float y, float w, float h)
        {
            var img = UiFactory.Image(name, parent, S(file), Color.white);
            img.raycastTarget = false;
            Put(img.rectTransform, x + w / 2f, y + h / 2f, w, h);
            return img;
        }

        private static SatinKit.Row Row(string id, float x, float y, float w, float h, float font, string color) =>
            new SatinKit.Row { Id = id, X = x, Y = y, Wd = w, Ht = h, Px = 0.5f, Py = 0.5f, Font = font, Color = color };

        /// <summary>Güvenli alan tasarımdan geniş oranlıysa (iPhone çentikli ekran, 2026-12-25 kullanıcı: "yanlar full değil")
        /// sahne genişliği doldurur; sığmayan yükseklik kadar alt menü yukarı alınır (zemin menünün arkasında kırpılır).
        /// Tablette yukarı alma <see cref="MaxLift"/> ile sınırlı, kalanı eski gibi yanlarda boşluk.</summary>
        private const float FullH = 2290f, MaxLift = 440f;
        private float _lift;
        private float DockTop => 1954f - _lift;

        private void FillWidth(RectTransform root)
        {
            _lift = 0f;
            var r = root.rect;
            if (r.width <= 1f || r.height <= 1f) return;
            float s = Mathf.Min(r.width / SatinKit.W, r.height / (FullH - MaxLift));
            if (s <= _stage.localScale.x + 0.0001f) return;
            _stage.localScale = new Vector3(s, s, 1f);
            _lift = Mathf.Max(0f, FullH - r.height / s);
        }

        private void Build()
        {
            foreach (Transform c in transform) Destroy(c.gameObject);
            _pool.Clear(); _tapes.Clear(); _sides.Clear(); _shownRegion = -1;
            SatinKit.HomeShadow(0.48f);
            var root = (RectTransform)transform;
            // Zemin ekranı taşar (çentik ve uzun ekran): gökyüzü üstte, kıyı altta.
            _stage = SatinKit.Stage(root, "Globe", false, 2290f); // V5 alt menü: OYNA alt kenarı ≈2257
            FillWidth(root);
            // Dönen zemin (ChatGPT saten_zemin, kurulum_tr.md): sabit gökyüzü, küreye sarılı zemin ve taş yol (P ile akar),
            // sabit kıyı ve köprü; bantlar ve yan nesneler bunların üstünde.
            _sky = Fixed("Sky", 0f, 760f, true); _sky2 = Fixed("Sky2", 0f, 760f, true);
            _ground = RollingGround.Add(_stage, "Ground", false); _ground2 = RollingGround.Add(_stage, "Ground2", false);
            // V3: eğrilik uyumlu kıyı (0,1270) 1080×1070; sabit ekran katmanları gölge / sis / ufuk halkası.
            _shore = Fixed("Shore", 1270f, 1070f, false); _shore2 = Fixed("Shore2", 1270f, 1070f, false);
            // V5: yol kıyının önünde, alt panelin arkasına dek sürer.
            _road = RollingGround.Add(_stage, "Road", true);
            _road.Image.texture = Tex("lane", TextureWrapMode.Clamp, TextureWrapMode.Repeat);
            Pic(_stage, "Shade", "shade", 0f, 350f, 1080f, 1540f).color = new Color(1f, 1f, 1f, 0.85f);
            Pic(_stage, "Mist", "mist", 0f, 450f, 1080f, 480f);
            Pic(_stage, "Rim", "rim", 0f, 455f, 1080f, 360f);
            _side = UiFactory.Rect("Side", _stage);
            Put(_side, SatinKit.W / 2f, SatinKit.H / 2f, SatinKit.W, SatinKit.H);
            BuildSides();
            // V4: önce bütün bağlantı bantları, sonra bütün kristaller (ayrı kardeş gruplar: ok numarayı kapatmaz).
            _links = UiFactory.Rect("Links", _stage);
            Put(_links, SatinKit.W / 2f, SatinKit.H / 2f, SatinKit.W, SatinKit.H);
            for (int i = 0; i < 11; i++) _tapes.Add(TapeMesh.Add(_links, "Tape" + i)); // V7: her taşa bir gelen bant
            _bands = UiFactory.Rect("Gems", _stage);
            Put(_bands, SatinKit.W / 2f, SatinKit.H / 2f, SatinKit.W, SatinKit.H);
            for (int i = 0; i < 11; i++) _pool.Add(NewBand(_bands, i));
            // V4 alt menü: bağımsız dock (iskele ve alt şerit kalktı); yol arkasında biter. Kaynağın alt satırı aşağı uzar.
            Pic(_stage, "Dock", "dock", 0f, 1900f - _lift, 1080f, 500f);
            var dock = S("dock");
            if (dock)
            {
                var ext = new GameObject("DockExt", typeof(RectTransform)).AddComponent<RawImage>();
                ext.transform.SetParent(_stage, false);
                ext.texture = dock.texture;
                ext.uvRect = new Rect(0f, 0f, 1f, 0.01f);
                ext.raycastTarget = false;
                Put(ext.rectTransform, 540f, 2299f - _lift + 350f, 1080f, 700f);
            }
            BuildHit();
            BuildHud();
            Layout();
            if (!SatinPanel.ReducedMotion && !Motion.Reduced)
            {
                var cg = _stage.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = 0f;
                _anim.Add(0.2f, k => { if (cg) cg.alpha = k; });
            }
        }

        /// <summary>Sabit katman (gökyüzü / kıyı). Gökyüzü üstte 400 px çentik payına en üst satırını uzatır.</summary>
        private RawImage Fixed(string name, float y, float h, bool sky)
        {
            var w = new GameObject(name, typeof(RectTransform)).AddComponent<RawImage>();
            w.transform.SetParent(_stage, false);
            w.raycastTarget = false;
            var rt = w.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0f);
            float top = sky ? 400f : 0f;
            rt.sizeDelta = new Vector2(SatinKit.W, h + top);
            rt.anchoredPosition = new Vector2(SatinKit.W / 2f, -(y + h));
            w.uvRect = new Rect(0f, 0f, 1f, (h + top) / h);
            return w;
        }

        private static Texture Tex(string file, TextureWrapMode u, TextureWrapMode v)
        {
            var sp = S(file);
            if (!sp) return null;
            var t = sp.texture;
            t.wrapModeU = u; t.wrapModeV = v; // içe aktarıcı Clamp verir; zemin döngüsü için tekrar
            return t;
        }

        private static float Smooth(float e0, float e1, float x) => Mathf.SmoothStep(0f, 1f, (x - e0) / (e1 - e0));

        // ---- Bantlar --------------------------------------------------------------------------------------------------------------
        private Band NewBand(RectTransform parent, int i)
        {
            var b = new Band();
            b.Root = UiFactory.Rect("Gem" + i, parent);
            Put(b.Root, 540f, 1000f, 100f, 50f);
            b.Group = b.Root.gameObject.AddComponent<CanvasGroup>();
            b.Group.blocksRaycasts = false;
            var glow = UiFactory.Image("Glow", b.Root, S("warm"), new Color(1f, 1f, 1f, 0.95f)); glow.raycastTarget = false; b.Glow = glow.rectTransform;
            var sh = UiFactory.Image("Shadow", b.Root, S("tape_shadow"), Color.white); sh.raycastTarget = false; b.Shadow = sh.rectTransform;
            b.FaceImg = UiFactory.Image("Face", b.Root, S("gem_locked"), Color.white); b.FaceImg.raycastTarget = false; b.Face = b.FaceImg.rectTransform;
            b.IconImg = UiFactory.Image("Icon", b.Root, S("mark_lock"), Color.white); b.IconImg.raycastTarget = false; b.Icon = b.IconImg.rectTransform;
            b.Label = UiFactory.Rect("Label", b.Root);
            b.TextShadow = SatinKit.MakeText(b.Label, "Shadow", "", 40f, new Color(0f, 0.12f, 0.16f, 0.5f), 0.12f, 0f, default);
            b.Text = SatinKit.MakeText(b.Label, "Text", "", 40f, Color.white, 0.12f, 1.8f, new Color(1f, 1f, 1f, 0.6f));
            foreach (var rt in new[] { b.Glow, b.Shadow, b.Face, b.Icon, b.Label })
            {
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
            }
            b.Level = -1;
            return b;
        }

        /// <summary>V4 KristalYolu.Kristal: h = yuvarla(min(111, 0,31B + 9) × (güncel 1,32)), genişlik 2h.</summary>
        private void PlaceBand(Band b, int level, SatinGlobe.Pose pose)
        {
            bool cur = level == _a, done = !cur && Done(level);
            b.Pose = pose;
            if (!pose.Visible || pose.Y - pose.H * 0.5f >= DockTop || level < 1 || level > Total) { b.Root.gameObject.SetActive(false); b.Level = -1; return; }
            b.Root.gameObject.SetActive(true);
            if (b.Level != level)
            {
                b.Level = level;
                b.FaceImg.sprite = S(cur ? "gem_active" : done ? "gem_done" : "gem_locked");
                b.IconImg.sprite = S(cur ? "mark_play" : done ? "mark_tick" : "mark_lock");
                b.Text.text = b.TextShadow.text = level.ToString();
                b.Label.gameObject.SetActive(cur || done); // kilitli taşta sayı yok, yalnız kilit
                b.Glow.gameObject.SetActive(cur);
            }
            float w = pose.W, h = pose.H;
            float shake = b.Shake > 0f ? 4f * Mathf.Sin(b.Shake * Mathf.PI * 4f) : 0f;
            b.Root.anchoredPosition = new Vector2(pose.X + shake, -pose.Y);
            b.Root.sizeDelta = new Vector2(w, h);
            b.Face.sizeDelta = new Vector2(w, h); b.Face.anchoredPosition = Vector2.zero;
            b.Shadow.sizeDelta = new Vector2(1.28f * h, 1.38f * h); b.Shadow.anchoredPosition = new Vector2(0f, -0.09f * h);
            float font = h * (level >= 100 ? 0.336f : 0.43f);
            b.Label.sizeDelta = new Vector2(2f * w, h); b.Label.anchoredPosition = new Vector2(0f, 0.036f * h);
            foreach (var t in new[] { b.Text, b.TextShadow }) { t.fontSize = font; t.rectTransform.sizeDelta = new Vector2(2f * w, h); }
            b.TextShadow.rectTransform.anchoredPosition = new Vector2(0f, -3f);
            bool locked = !cur && !done;
            float ic = (locked ? 0.42f : 0.21f) * h;
            b.Icon.sizeDelta = new Vector2(ic, ic); b.Icon.anchoredPosition = locked ? Vector2.zero : new Vector2(0f, -0.254f * h);
            if (cur) { b.Glow.sizeDelta = new Vector2(2f * h, 1.8f * h); b.Glow.anchoredPosition = Vector2.zero; }
            b.Group.alpha = pose.Alpha;
        }

        // ---- Yan canlılar ve taşlar ----------------------------------------------------------------------------------------------
        private bool Rescued(string kind) => _info.Rescued == null || (_info.Rescued.TryGetValue(kind, out int n) && n > 0);

        private void BuildSides()
        {
            // Sabit dünya: L = 6 + ofset + 8k (bütün yol boyunca); bölgeye göre tür.
            float per = 8f * 14f / SatinGlobe.Step; // V3 yuva yoğunluğu: 8 bölüm × 14° açısal periyot; L = çapa + (20 + 14·fark − Merkez) / Adım
            for (int k = -2; k * per + 6f <= Total + 8f; k++)
                foreach (var s in SideSlots)
                {
                    float L = 6f + per * k + (20f + 14f * s.off - SatinGlobe.Center) / SatinGlobe.Step;
                    if (L < -1f || L > Total + 3f) continue;
                    int rg = RegionOf(Mathf.Clamp(L, 1f, Total));
                    string file;
                    if (s.kind >= 3) { if (rg != 0) continue; file = s.kind == 3 ? "snow_fir" : "snow_rocks"; }
                    else if (s.kind == 0) file = rg == 0 ? "gem_group" : "r" + (rg + 1) + "_gem";
                    else
                    {
                        string kind = Pets[rg][s.kind - 1];
                        if (!Rescued(kind)) continue;
                        file = PetFiles[rg][s.kind - 1];
                    }
                    var sp = S(file);
                    if (!sp) continue;
                    var side = new Side { L = L, W = s.w, Dist = s.dist, SideDir = s.side, Normal = sp, Blink = S(file + "_blink"), Aspect = sp.rect.height / sp.rect.width };
                    side.Root = UiFactory.Rect("Side_" + file, _side);
                    side.Root.anchorMin = side.Root.anchorMax = new Vector2(0f, 1f);
                    side.Root.pivot = new Vector2(0.5f, 0.5f);
                    var bs = UiFactory.Image("Base", side.Root, S("contact"), Color.white); bs.raycastTarget = false; side.Base = bs.rectTransform;
                    side.Pic = UiFactory.Image("Pic", side.Root, sp, Color.white); side.Pic.raycastTarget = false; side.Img = side.Pic.rectTransform;
                    foreach (var rt in new[] { side.Base, side.Img }) { rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f); }
                    side.Root.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                    _sides.Add(side);
                }
        }

        private void PlaceSide(Side s)
        {
            var pose = SatinGlobe.ProjectSide(s.L, _p, s.SideDir, s.W, s.Aspect, s.Dist);
            if (!pose.Visible) { s.Root.gameObject.SetActive(false); return; }
            s.Root.gameObject.SetActive(true);
            float w = pose.W, h = pose.H;
            float hop = s.Hop > 0f ? 12f * pose.Scale * Mathf.Sin(s.Hop * Mathf.PI) : 0f;
            // V3: pose.Y ayak; görsel merkezi y − 0,44h; temas gölgesi (x+8, ayak), 1,36w × 0,41w.
            s.Root.anchoredPosition = new Vector2(pose.X, -(pose.Y - 0.44f * h));
            s.Root.sizeDelta = new Vector2(w, h);
            s.Img.sizeDelta = new Vector2(w, h); s.Img.anchoredPosition = new Vector2(0f, hop);
            s.Base.sizeDelta = new Vector2(1.36f * w, 0.41f * w); s.Base.anchoredPosition = new Vector2(8f, -0.44f * h);
            s.Root.GetComponent<CanvasGroup>().alpha = pose.Alpha;
            if (s.Blink) s.Pic.sprite = (_t + s.L * 0.7f) % 4.3f < 0.14f ? s.Blink : s.Normal;
        }

        // ---- Yerleşim ------------------------------------------------------------------------------------------------------------
        private void Layout()
        {
            int f = Mathf.FloorToInt(_p);
            // V4: kristaller L = f−4 … f+6; bantlar her komşu çift (L−1 → L) arasında.
            for (int i = 0; i < _pool.Count; i++)
            {
                int L = f - 4 + i;
                _gemPose[i] = L >= 1 && L <= Total ? SatinGlobe.Gem(L, _p, L == _a ? 1f : 0f) : default;
                PlaceBand(_pool[i], L, _gemPose[i]);
            }
            // V7: her taş n için gelen bant (n−1 → n); taşlar yalnız bant uçları arasında.
            for (int i = 0; i < _tapes.Count; i++)
            {
                int n = f - 4 + i;
                bool ok = n >= 2 && n <= Total;
                var v = ok ? SatinGlobe.Tape(n, _p, n == _a ? 1f : 0f, n - 1 == _a ? 1f : 0f) : default;
                _tapes[i].Set(v, ok ? Tex(StripFiles[((n - 1) / 10) % 4], TextureWrapMode.Clamp, TextureWrapMode.Clamp) : null);
            }
            // Arkadan öne: büyük L arkada.
            var order = new List<Band>(_pool);
            order.Sort((x, y) => y.Level.CompareTo(x.Level));
            foreach (var b in order) b.Root.SetAsLastSibling();
            foreach (var s in _sides) PlaceSide(s);
            _sideOrder.Clear(); _sideOrder.AddRange(_sides);
            _sideOrder.Sort((x, y) => y.L.CompareTo(x.L));
            foreach (var s in _sideOrder) s.Root.SetAsLastSibling();
            // Zemin: bölge sınırında (kurulum_tr.md "Sınırlar") gelen zemin dünya koordinatında smoothstep(N−0,5, N+1,5, L) ile
            // ufuktan başlar; gökyüzü smoothstep(N−4, N−2, P), kıyı smoothstep(N+1, N+3, P). Geçiş dışında ikinci katman kapalı.
            int baseRg = RegionOf(_p), nextRg = -1, edge = 0;
            for (int n = SatinHome.RegionSize; n < Total; n += SatinHome.RegionSize)
                if (_p >= n - 5.5f && _p <= n + 4.7f) { baseRg = RegionOf(n); nextRg = RegionOf(n + 1); edge = n; }
            SetGround(_ground, baseRg, 0);
            SetFixed(_sky, "r" + (baseRg + 1) + "_sky", 1f);
            SetFixed(_shore, ShoreFile(baseRg), 1f);
            bool tr = nextRg >= 0;
            _ground2.gameObject.SetActive(tr); _sky2.gameObject.SetActive(tr); _shore2.gameObject.SetActive(tr);
            if (tr)
            {
                SetGround(_ground2, nextRg, edge);
                SetFixed(_sky2, "r" + (nextRg + 1) + "_sky", Smooth(edge - 4f, edge - 2f, _p));
                SetFixed(_shore2, ShoreFile(nextRg), Smooth(edge + 1f, edge + 3f, _p));
            }
            _road.SetPosition(_p);
            int shown = RegionOf(Mathf.Floor(_p + 0.5f));
            if (shown != _shownRegion && _region)
            {
                _shownRegion = shown;
                string rn = Loc.Auto(SatinHome.RegionNames[shown]);
                foreach (var t in _region.transform.parent.GetComponentsInChildren<TextMeshProUGUI>()) Loc.Set(t, rn);
            }
        }

        private static string ShoreFile(int rg) => rg == 0 ? "shore_arc" : "r" + (rg + 1) + "_shore_arc";

        private void SetGround(RollingGround g, int region, int boundary)
        {
            var t = Tex("r" + (region + 1) + "_ground", TextureWrapMode.Repeat, TextureWrapMode.Repeat);
            if (t && g.Image.texture != t) g.Image.texture = t;
            g.Boundary = boundary;
            g.SetPosition(_p);
        }

        private static void SetFixed(RawImage w, string file, float alpha)
        {
            var sp = S(file);
            if (sp && w.texture != sp.texture) w.texture = sp.texture;
            w.color = new Color(1f, 1f, 1f, alpha);
        }

        // ---- Girdi ---------------------------------------------------------------------------------------------------------------
        private void BuildHit()
        {
            var hit = UiFactory.Image("GlobeHit", _stage, null, new Color(1f, 1f, 1f, 0f));
            hit.raycastTarget = true;
            Put(hit.rectTransform, 540f, 1252f, 1080f, 1404f); // 550–1954 (V5 dock sınırı)
            // Dock opak alanı: küreye dokunuş geçmez (düğmeler üstte).
            var blk = UiFactory.Image("DockBlock", _stage, null, new Color(1f, 1f, 1f, 0f));
            blk.raycastTarget = true;
            Put(blk.rectTransform, 540f, DockTop + 500f, 1080f, 1000f);
            var d = hit.gameObject.AddComponent<GlobeInput>();
            d.Owner = this;
        }

        internal void BeginDrag() { _drag = true; _travel = false; _vel = 0f; }

        internal void DragBy(float dyLocal, float dt)
        {
            // İçerik parmağı izler: aşağı çekiş (y < 0) P'yi artırır, bantlar parmakla aşağı iner.
            float dp = -dyLocal / 200f;
            _p = Mathf.Clamp(_p + dp, 1f, Total);
            if (dt > 0f) _vel = Mathf.Lerp(_vel, dp / dt, 0.35f);
            Layout();
        }

        internal void EndDrag()
        {
            _drag = false;
            float aim = _p + Mathf.Clamp(_vel * 0.18f, -3f, 3f); // kısa savurma
            Go(Mathf.RoundToInt(Mathf.Clamp(aim, 1f, Total)), 0.24f);
        }

        public void Go(int level, float seconds)
        {
            _from = _p; _to = Mathf.Clamp(level, 1, Total); _clock = 0f; _dur = seconds;
            _travel = seconds > 0f && !Motion.Reduced;
            if (!_travel) { _p = _to; Layout(); }
        }

        internal void Tap(Vector2 local)
        {
            // local: sahne koordinatı (sol üst köken, y aşağı pozitif).
            Band best = null;
            foreach (var b in _pool)
            {
                if (b.Level < 1 || !b.Root.gameObject.activeSelf) continue;
                var p = b.Pose;
                if (Mathf.Abs(local.x - p.X) <= Mathf.Max(p.W, 96f) / 2f && Mathf.Abs(local.y - p.Y) <= Mathf.Max(p.H, 96f) / 2f)
                    if (best == null || b.Pose.Y > best.Pose.Y) best = b;
            }
            if (best == null) { HopSide(local); return; }
            int L = best.Level;
            // V4 Dokunulur: alfa ≥ 0,9, h ≥ 64, dock üstünde; değilse önce merkeze getirilir.
            if (best.Pose.H < 64f || best.Pose.Alpha < 0.9f || best.Pose.Y + best.Pose.H * 0.5f >= DockTop) { Go(L, 0.52f); return; }
            if (L == _a || Done(L)) { Play?.Invoke(L); return; }
            var bb = best;
            _anim.Add(0.32f, k => bb.Shake = k >= 1f ? 0f : k);
        }

        private void HopSide(Vector2 local)
        {
            foreach (var s in _sides)
            {
                if (!s.Root.gameObject.activeSelf) continue;
                var a = s.Root.anchoredPosition; var sz = s.Root.sizeDelta;
                if (Mathf.Abs(local.x - a.x) <= sz.x / 2f && Mathf.Abs(local.y + a.y) <= sz.y / 2f)
                {
                    var ss = s;
                    _anim.Add(0.16f, k => ss.Hop = k >= 1f ? 0f : k);
                    return;
                }
            }
        }

        // ---- Üst çubuk ve alt düğmeler -----------------------------------------------------------------------------------------
        private void BuildHud()
        {
            Pic(_stage, "Bar", "bar", 0f, 0f, 1080f, 154f);
            // Çentik: üst çubuk ekranın en üstüne dek uzar (çubuğun düz üst dilimi gerilir).
            var bar = S("bar");
            if (bar)
            {
                var top = new GameObject("NotchTop", typeof(RectTransform)).AddComponent<RawImage>();
                top.transform.SetParent(_stage, false);
                top.texture = bar.texture;
                top.uvRect = new Rect(0f, 0.86f, 1f, 0.1f);
                top.raycastTarget = false;
                var trt = top.rectTransform;
                trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 1f);
                trt.pivot = new Vector2(0.5f, 0f);
                trt.sizeDelta = new Vector2(SatinKit.W + 600f, 400f);
                trt.anchoredPosition = Vector2.zero; // çubuk yarı saydam: üst üste binerse parlak çizgi olur, tam kenarda birleşir
            }
            SatinKit.Logo(_stage, Row("logo_43", 62f, 16f, 183f, 121f, 0f, null));
            bool inf = _info.UnlimitedSeconds > 0;
            var life = Pic(_stage, "Life", "life", 330f, 48f, 64f, 57f);
            if (!inf && _info.Hearts <= 0) life.color = new Color(0.75f, 0.8f, 0.8f, 1f);
            SatinKit.Text(_stage, Row("lives", 401f, 35f, 75f, 82f, 52f, "#00524F"), inf ? "∞" : _info.Hearts.ToString());
            if (inf || _info.Hearts < _info.HeartsMax)
                _heartTimer = SatinKit.Text(_stage, Row("heart_timer", 470f, 50f, 150f, 52f, 39f, "#00524F"), "");
            var hh = UiFactory.Image("HeartsHit", _stage, null, new Color(1f, 1f, 1f, 0f));
            Put(hh.rectTransform, 460f, 76f, 300f, 120f);
            SatinKit.Tap(hh, () => HeartsPressed?.Invoke());
            var gold = Pic(_stage, "Gold", "gold", 668f, 38f, 90f, 76f);
            SatinKit.Text(_stage, Row("balance", 758f, 35f, 115f, 83f, 53f, "#00524F"), _info.Gold.ToString());
            var gh = UiFactory.Image("GoldHit", _stage, null, new Color(1f, 1f, 1f, 0f));
            Put(gh.rectTransform, 760f, 76f, 220f, 120f);
            SatinKit.Tap(gh, () => Shop?.Invoke());
            var gear = Pic(_stage, "Gear", "gear", 947f, 31f, 89f, 89f);
            gear.raycastTarget = true;
            SatinKit.Button(gear, () => Settings?.Invoke());
            Pic(_stage, "Plaque", "plaque", 195f, 241f, 690f, 148f);
            Pic(_stage, "Beacon", "beacon", 244f, 259f, 112f, 112f);
            _region = SatinKit.Text(_stage, Row("region", 354f, 276f, 480f, 78f, 50f, "#00524F"), SatinHome.RegionNames[RegionOf(_a)]);
            Pic(_stage, "CtaShadow", "underlay", 155f, 2087f - _lift, 767f, 242f);
            var play = Pic(_stage, "Play", "map_play_normal", 273f, 2045f - _lift, 534f, 212f);
            play.raycastTarget = true;
            SatinKit.Button(play, () => Play?.Invoke(_a), S("map_play_pressed"));
            SatinKit.Text(_stage, Row("play", 315f, 2042f - _lift, 450f, 150f, 96f, "#FFFFFF"), "OYNA");
            _playLabel = SatinKit.Text(_stage, Row("play_label", 335f, 2158f - _lift, 410f, 69f, 44f, "#FFFFFF"), "Bölüm " + _a);
            var aq = Pic(_stage, "Aquarium", "map_aquarium", 62f, 2031f - _lift, 164f, 158f);
            aq.raycastTarget = true;
            SatinKit.Button(aq, () => Aquarium?.Invoke());
            var rg = Pic(_stage, "Regions", "map_regions", 855f, 2031f - _lift, 164f, 158f);
            rg.raycastTarget = true;
            SatinKit.Button(rg, () => Regions?.Invoke());
            SatinKit.Text(_stage, Row("aquarium", 9f, 2193f - _lift, 270f, 64f, 41f, "#00524F"), "Akvaryum");
            SatinKit.Text(_stage, Row("regions", 805f, 2193f - _lift, 265f, 64f, 41f, "#00524F"), "Bölgeler");
        }

        private static string Clock(int sec) { sec = Mathf.Max(0, sec); return sec >= 3600 ? (sec / 3600) + ":" + (sec % 3600 / 60).ToString("00") + ":" + (sec % 60).ToString("00") : (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00"); }

        // ---- Zaman -------------------------------------------------------------------------------------------------------------
        private void Update()
        {
            if (!Application.isPlaying) return;
            Tick(Time.unscaledDeltaTime);
        }

        public void Tick(float dt)
        {
            _t += dt;
            _anim.Tick(dt);
            if (_travel)
            {
                _clock += dt;
                float k = Mathf.Clamp01(_clock / Mathf.Max(0.01f, _dur));
                _p = Mathf.SmoothStep(_from, _to, k);
                if (k >= 1f) _travel = false;
            }
            if (_heartTimer)
            {
                int left = _info.UnlimitedSeconds > 0 ? _info.UnlimitedSeconds - (int)_t : _info.HeartSeconds - (int)_t;
                string s = Clock(left);
                foreach (var t in _heartTimer.transform.parent.GetComponentsInChildren<TextMeshProUGUI>()) t.text = s; // yalnız saat
            }
            Layout();
        }

        /// <summary>Küre girdisi: 16 px eşikten sonra sürükleme, altında dokunma (bant / canlı).</summary>
        private sealed class GlobeInput : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
        {
            public SatinGlobeHome Owner;
            private bool _dragged;
            private float _lastT;

            private Vector2 Local(Vector2 screen, Camera cam)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(Owner._stage, screen, cam, out var lp);
                // Sahne pivotu üst orta; sol üst kökene çevir, y aşağı pozitif.
                var r = Owner._stage.rect;
                return new Vector2(lp.x - r.xMin, r.yMax - lp.y);
            }

            private Vector2 Local(PointerEventData e) => Local(e.position, e.pressEventCamera);

            public void OnPointerDown(PointerEventData e) { _dragged = false; }

            public void OnBeginDrag(PointerEventData e) { _dragged = true; _lastT = Time.unscaledTime; Owner.BeginDrag(); }

            public void OnDrag(PointerEventData e)
            {
                var b = Local(e);
                var a = Local(e.position - e.delta, e.pressEventCamera);
                float now = Time.unscaledTime, dt = now - _lastT; _lastT = now;
                Owner.DragBy(-(b.y - a.y), dt); // y aşağı pozitif → yerel yukarı pozitif
            }

            public void OnEndDrag(PointerEventData e) { Owner.EndDrag(); }

            public void OnPointerClick(PointerEventData e)
            {
                if (_dragged) return;
                Owner.Tap(Local(e));
            }
        }
    }

    /// <summary>ChatGPT SatinGlobe.Project (saten_kure paketi): küre üstü bant/yan nesne izdüşümü.</summary>
    public static class SatinGlobe
    {
        /// <summary>Bölüm başına küre dönüşü (derece). V5/V6: 18°.</summary>
        public const float Center = 26f, Step = 26f; // V7 KurePozu.Merkez / Adim

        public struct Pose
        {
            public float X, Y, W, H, Alpha, Scale;
            public bool Visible => Alpha > 0f;
        }

        /// <summary>V3 KurePozu.Hesapla (bant): ufukta y 606–682 arası belirir, önde solma yok.</summary>
        public static Pose Project(float level, float center, bool current, bool completed)
        {
            float a = Center + Step * (level - center);
            if (a >= 90f || a <= -55f) return default;
            float t = a * Mathf.Deg2Rad, y = 1480f - 930f * Mathf.Sin(t);
            float road = 110f + 0.384f * (y - 550f), s = road / 360f;
            float w = Mathf.Round(road * (current ? 1.46f : completed ? 0.89f : 1.08f));
            float alpha = Mathf.SmoothStep(0f, 1f, (y - 606f) / 76f);
            return new Pose { X = 540f, Y = y, W = w, H = Mathf.Round(w * 0.37f * Mathf.Pow(Mathf.Cos(t), 0.55f)), Alpha = alpha, Scale = s };
        }

        /// <summary>V4 KristalYolu.Kristal: KurePozu merkezi, h = yuvarla(min(111, 0,31B + 9) × lerp(1, 1,32, aktiflik)), w = 2h.</summary>
        public static Pose Gem(float level, float center, float active)
        {
            float a = Center + Step * (level - center);
            if (a >= 90f || a <= -55f) return default;
            float t = a * Mathf.Deg2Rad, y = 1480f - 930f * Mathf.Sin(t);
            float b = 110f + 0.384f * (y - 550f);
            float h = Mathf.Round(Mathf.Min(106f, 0.23f * b + 28f) * Mathf.Lerp(1f, 1.26f, active)); // V5 kare taş
            float al = Mathf.SmoothStep(0f, 1f, (y - 606f) / 76f);
            return new Pose { X = 540f, Y = y, W = h, H = h, Alpha = al, Scale = b / 360f };
        }

        /// <summary>V6 KurePozu.YolEni: görünür yol eni.</summary>
        public static float RoadW(float y) => 106f + 0.079f * (y - 550f); // V7

        /// <summary>V7 KristalYolu.Bant: üst uç hedef taşın altından 6 px, alt uç önceki taşın üstüne 6 px kala; en 0,70W.</summary>
        public static Pose Tape(int n, float p, float upActive, float downActive)
        {
            float a = Center + Step * (n - p);
            if (a <= -55f || a - Step >= 90f) return default;
            var up = Gem(n, p, upActive);
            var dn = Gem(n - 1, p, downActive);
            float top = 550f;
            if (up.H > 0f) top = Mathf.Lerp(550f, up.Y + up.H * 0.5f + 6f, Mathf.SmoothStep(0f, 1f, (up.Y - 571f) / 35f));
            float bot = dn.H == 0f ? 2210f : dn.Y - dn.H * 0.5f - 6f;
            if (top >= 1954f || bot <= 583f || bot - top < 8f) return default;
            return new Pose { X = 540f, Y = (top + bot) * 0.5f, W = 0.7f * RoadW(bot), H = bot - top, Alpha = 1f };
        }

        /// <summary>V3 KurePozu.Hesapla (yan nesne): Y ayak hizası, küre eğriliğiyle kenarda aşağı iner; boy ≤ 284.</summary>
        public static Pose ProjectSide(float level, float center, int side, float width, float ratio, float dist)
        {
            float a = Center + Step * (level - center);
            if (a >= 90f || a <= -55f) return default;
            float t = a * Mathf.Deg2Rad, y = 1480f - 930f * Mathf.Sin(t);
            float b = 110f + 0.384f * (y - 550f), s = b / 360f;
            float boy = Mathf.Min(284f, Mathf.Round(width * s));
            float dx = Mathf.Min(520f - boy / 2f, dist * (180f * s + 154f * Mathf.Sqrt(s)));
            float foot = y + (154f - 272f * (y - 550f) / 1150f) * dx * dx / (540f * 540f);
            float alpha = Mathf.SmoothStep(0f, 1f, (y - 606f) / 76f) * Mathf.SmoothStep(0f, 1f, (1590f - foot) / 90f);
            return new Pose { X = 540f + Mathf.Sign(side) * dx, Y = foot, W = boy, H = boy * ratio, Alpha = alpha, Scale = s };
        }
    }

    /// <summary>
    /// ChatGPT RollingGround (saten_zemin): düz zemin/yol dokusunu küre izdüşümüyle saran mesh. 160 enine dilim (zeminde 32,
    /// yolda 2 sütun); döngü 8 bölüm, P+1 = V +0,125; V mesh boyunca sürekli (frac yok, tekrar örnekleyicide); ufuk alfası
    /// smoothstep(550 + 86·z², +60, y); geçiş katmanı smoothstep(N−0,5, N+1,5, L).
    /// </summary>
    [RequireComponent(typeof(RawImage))]
    public sealed class RollingGround : BaseMeshEffect
    {
        public bool IsRoad;
        public int Boundary;
        public float Position = 6f;
        public RawImage Image;

        public static RollingGround Add(RectTransform stage, string name, bool road)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(stage, false);
            var img = go.AddComponent<RawImage>();
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(SatinKit.W, SatinKit.H);
            rt.anchoredPosition = new Vector2(SatinKit.W / 2f, -SatinKit.H / 2f);
            var g = go.AddComponent<RollingGround>();
            g.IsRoad = road; g.Image = img;
            return g;
        }

        private int _lastBoundary = -1;

        public void SetPosition(float value)
        {
            if (Mathf.Approximately(Position, value) && _lastBoundary == Boundary) return;
            Position = value; _lastBoundary = Boundary;
            if (graphic) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            vh.Clear();
            Rect r = graphic.rectTransform.rect;
            const int rows = 240;
            int cols = IsRoad ? 16 : 48;
            float end = Mathf.Asin((1480f - 2210f) / 930f) * Mathf.Rad2Deg;
            for (int j = 0; j <= rows; j++)
            {
                float a = Mathf.Lerp(90f, end, j / (float)rows);
                float y = 1480f - 930f * Mathf.Sin(a * Mathf.Deg2Rad);
                float l = Position + (a - SatinGlobe.Center) / SatinGlobe.Step;
                float b = 110f + 0.384f * (y - 550f), s = b / 360f;
                float scale = (180f * s + 154f * Mathf.Sqrt(s)) / 334f;
                float v = (l - 8f * Mathf.Floor(Position / 8f)) / 8f;
                float mix = Boundary <= 0 ? 1f : Mathf.SmoothStep(0f, 1f, (l - Boundary + 0.5f) * 0.5f);
                for (int k = 0; k <= cols; k++)
                {
                    float f = k / (float)cols, x = 540f + (f - 0.5f) * (IsRoad ? SatinGlobe.RoadW(y) * 512f / 412f : 1080f); // V6 yol eni W(y); lane 512 içinde 412
                    float u = IsRoad ? f : 0.5f + (x - 540f) / (1024f * scale);
                    float z = (x - 540f) / 540f;
                    Color c = graphic.color;
                    c.a *= mix * Mathf.SmoothStep(0f, 1f, (y - 550f) / (IsRoad ? 82f : 23f));
                    float bend = z * z * (154f - 272f * (y - 550f) / 1150f); // V3 küre eğriliği: kenarlar aşağı iner
                    vh.AddVert(new Vector3(r.xMin + x * r.width / 1080f, r.yMax - (y + bend) * r.height / 2340f, 0f), c, new Vector2(u, v));
                    if (j > 0 && k > 0)
                    {
                        int n = j * (cols + 1) + k;
                        vh.AddTriangle(n - cols - 2, n - cols - 1, n - 1);
                        vh.AddTriangle(n - 1, n - cols - 1, n);
                    }
                }
            }
        }
    }

    /// <summary>
    /// ChatGPT V6 PerspektifBant: çift bant dokusunu yol enine (0,70W) göre her satırda daraltan mesh. Dokunun ilk 180 (ok ucu) ve
    /// son 105 pikseli ayrı ölçeklenir, ortadaki 435 piksel kalan boyu alır; dış kenarlarda saydam gölge.
    /// </summary>
    [RequireComponent(typeof(RawImage))]
    public sealed class TapeMesh : BaseMeshEffect
    {
        private float _top, _bot;
        private RawImage _img;

        public static TapeMesh Add(RectTransform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<RawImage>();
            img.raycastTarget = false;
            img.enabled = false;
            var m = go.AddComponent<TapeMesh>();
            m._img = img;
            return m;
        }

        public void Set(SatinGlobe.Pose v, Texture tex)
        {
            bool on = v.Visible && v.H > 0f && tex;
            _img.enabled = on;
            if (!on) { _top = _bot = 0f; return; }
            _img.texture = tex;
            _top = v.Y - v.H * 0.5f; _bot = _top + v.H;
            var rt = _img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(v.X, -v.Y);
            rt.sizeDelta = new Vector2(v.W, v.H);
            _img.SetVerticesDirty();
        }

        private static void Link(VertexHelper vh, int n) { vh.AddTriangle(n - 2, n - 1, n); vh.AddTriangle(n, n - 1, n + 1); }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            vh.Clear();
            float h = _bot - _top;
            if (h < 1f) return;
            float head = Mathf.Min(h * 0.32f, 0.7f * SatinGlobe.RoadW(_top) * 180f / 270f);
            float tail = Mathf.Min(h * 0.21f, 0.7f * SatinGlobe.RoadW(_bot) * 105f / 270f);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int j = 0; j <= 48; j++)
                {
                    float d = j * h / 48f, y = _top + d, x = 0.35f * SatinGlobe.RoadW(y);
                    float a = 0.31f * Mathf.SmoothStep(0f, 1f, (y - 583f) / 94f) * Mathf.SmoothStep(0f, 1f, d / 20f) * Mathf.SmoothStep(0f, 1f, (h - d) / 12f);
                    for (int k = 0; k < 2; k++)
                    {
                        float edge = side * (x - 3f + 15f * (side > 0 ? k : 1 - k));
                        vh.AddVert(new Vector3(edge, h * 0.5f - d, 0f), new Color(0f, 0f, 0f, k == (side > 0 ? 0 : 1) ? a : 0f), new Vector2(0.5f, 0.5f));
                    }
                    if (j > 0) Link(vh, vh.currentVertCount - 2);
                }
            }
            for (int j = 0; j <= 64; j++)
            {
                float d = j <= 16 ? head * j / 16f : j <= 52 ? head + (h - head - tail) * (j - 16) / 36f : h - tail + tail * (j - 52) / 12f;
                float v = j <= 16 ? 180f * j / 16f : j <= 52 ? 180f + 435f * (j - 16) / 36f : 615f + 105f * (j - 52) / 12f;
                float y = _top + d, x = 0.35f * SatinGlobe.RoadW(y);
                Color c = graphic.color; c.a *= Mathf.SmoothStep(0f, 1f, (y - 583f) / 94f);
                for (int i = 0; i < 2; i++) vh.AddVert(new Vector3(i == 0 ? -x : x, h * 0.5f - d, 0f), c, new Vector2(i, 1f - v / 720f));
                if (j > 0) Link(vh, vh.currentVertCount - 2);
            }
        }
    }
}
