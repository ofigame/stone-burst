using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Akvaryum, Okyanus HD (ChatGPT 2026-12-28, 24_aquarium.csv 1080×2160). Onaylı deniz zemininde kurtarılan bütün türler
    /// oyunun TapeCritter rig'iyle (göz kırpma, bakış, kurtarma sevinci) yüzer (kullanıcı 2026-12-28; sahnenin beş sabit pozu kalktı). Top/Center/Bottom grupları paket Reflow'u gibi: üst güvenli alanın
    /// üstüne, alt kart ve düğme altına yaslı, canlılar ortada. Koleksiyon kartı 4 portre/sayfa; ilk sayfa onaylı dört portre,
    /// diğer türler sonraki sayfalarda; kart parmakla sağa sola kayar (kullanıcı 2026-12-25). SB Gold ödülü: bir türden her 10
    /// kurtarmada canlının üstünde külçe, dokununca kazanılır (hak edişi GameController doğrular).
    /// </summary>
    public sealed class SatinAquarium : MonoBehaviour
    {
        public static readonly string[] Kinds =
        {
            "penguin", "seal", "otter", "turtle", "clownfish", "puffin", "seahorse",
            "axolotl", "pufferfish", "octopus", "dolphin", "manta", "whale",
        };

        /// <summary>Oyun türü adı → paket dosya adı.</summary>
        private static string File(string kind) => kind == "pufferfish" ? "puffer" : kind;

        // Onaylı sahnedeki yuva → tür; ilk koleksiyon sayfasının onaylı portreleri.
        private static readonly string[] SlotIds = { "penguin", "turtle", "otter", "fish", "seal" };
        private static readonly string[] PortraitKinds = { "penguin", "seal", "clownfish", "turtle" };

        public Action Close;

        /// <summary>Üst çubuk verisi ve ödül bağlantıları (yaratmadan önce verilir).</summary>
        public static string GoldText;
        public static int HeartsNow = 3;
        /// <summary>RewardPending: türün bekleyen SB Gold miktarı (0: yok); ClaimReward: alır, verilen miktarı döner.</summary>
        public static Func<string, int> RewardPending, ClaimReward;
        /// <summary>2026-12-28: alınan ödülü reklamla ikiye katlama (null ya da false: teklif yok); AdDouble(miktar, bitince).</summary>
        public static Func<bool> AdDoubleAllowed;
        public static Action<int, Action<bool>> AdDouble;

        private RectTransform _top, _center, _bottom, _strip;
        private IDictionary<string, int> _counts;
        private int _page;
        private readonly SatinAnim _anim = new SatinAnim();
        private readonly List<Swimmer> _swim = new List<Swimmer>();
        private List<SatinKit.Row> _rows;
        private List<string> _pages;
        private RectTransform _reward, _rewardRays, _rewardIngot, _rewardTap;
        private Vector2 _rewardHome;
        private Sprite _star;
        private float _t, _nextStar;

        private sealed class Swimmer { public string Kind; public RectTransform Rt; public Vector2 Home; public float Phase, Amp, Size, NextCheer; public bool Busy; public TapeCritter Critter; }

        /// <summary>Satır başına canlı sayısı (1–13 tür).</summary>
        private static readonly int[][] RowsFor =
        {
            new[] { 1 }, new[] { 1 }, new[] { 2 }, new[] { 1, 2 }, new[] { 2, 2 }, new[] { 2, 3 }, new[] { 3, 3 }, new[] { 3, 4 },
            new[] { 3, 2, 3 }, new[] { 3, 3, 3 }, new[] { 3, 4, 3 }, new[] { 4, 3, 4 }, new[] { 3, 3, 3, 3 }, new[] { 3, 4, 3, 3 },
        };

        /// <summary>
        /// Kurtarılan bütün türler (en çok kurtarılan önce) başlık ile koleksiyon kartı arasındaki suya satır satır dizilir; satırlar
        /// yarım adım kaydırılır, her canlı kendi evresinde yavaşça yüzer. Oyundaki kurtarma sevinci (yüzgeç sallama) 4–8 sn'de bir.
        /// </summary>
        private void BuildCritters()
        {
            var list = new List<string>(Kinds);
            list.RemoveAll(k => N(k) <= 0);
            list.Sort((a, b) => N(b) != N(a) ? N(b).CompareTo(N(a)) : Array.IndexOf(Kinds, a).CompareTo(Array.IndexOf(Kinds, b)));
            int n = Mathf.Min(list.Count, RowsFor.Length - 1);
            if (n <= 0) return;
            var rows = RowsFor[n];
            float top = 470f, bottom = 1240f; // 2160 tuvalinde: ödül kutusuna yer bırakır; koleksiyon kartının üstüne dek
            float rowH = (bottom - top) / rows.Length;
            int maxRow = 0; foreach (int c in rows) maxRow = Mathf.Max(maxRow, c);
            float size = Mathf.Min(rowH * 1.08f, 980f / maxRow * 0.92f, 400f);
            int idx = 0;
            var rng = new System.Random(7);
            for (int r = 0; r < rows.Length; r++)
            {
                int c = rows[r];
                float gap = 980f / c, cy = top + rowH * (r + 0.5f);
                for (int i = 0; i < c && idx < n; i++, idx++)
                {
                    string kind = list[idx];
                    float cx = 50f + gap * (i + 0.5f) + (rows.Length > 1 && c == maxRow ? 0f : ((r & 1) == 0 ? -1f : 1f) * gap * 0.08f);
                    float jy = ((idx * 37) % 5 - 2) * 10f;
                    var cr = new TapeCritter(_center, kind, true, 9001 + idx);
                    cr.Root.localScale = Vector3.one * (size / 512f);
                    cr.Root.anchoredPosition = new Vector2(cx, -(cy + jy));
                    cr.Amplitude = 1f;
                    var hit = UiFactory.Image("Hit", cr.Root, null, new Color(1f, 1f, 1f, 0f));
                    UiFactory.Stretch(hit.rectTransform);
                    hit.rectTransform.SetAsLastSibling();
                    var s = new Swimmer
                    {
                        Kind = kind, Rt = cr.Root, Home = cr.Root.anchoredPosition, Phase = idx * 1.7f, Amp = 14f, Size = size,
                        Critter = cr, NextCheer = 1.2f + (float)rng.NextDouble() * 5f,
                    };
                    _swim.Add(s);
                    SatinKit.Tap(hit, () => React(s));
                }
            }
        }

        public static SatinAquarium Create(RectTransform parent, IDictionary<string, int> counts, bool stoneRescued)
        {
            var go = new GameObject("SatinAquarium", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            UiFactory.Stretch((RectTransform)go.transform);
            go.transform.SetAsLastSibling();
            var a = go.AddComponent<SatinAquarium>();
            a._counts = counts;
            a.Build();
            return a;
        }

        private int N(string k) => _counts != null && _counts.TryGetValue(k, out int n) ? n : 0;

        private void Update() { if (Application.isPlaying) Tick(Time.unscaledDeltaTime); }

        public void Tick(float dt)
        {
            _t += dt;
            _anim.Tick(dt);
            foreach (var s in _swim)
            {
                if (s.Critter != null && s.Rt)
                {
                    s.Critter.Tick(dt);
                    if (!s.Busy && !SatinPanel.ReducedMotion && (s.NextCheer -= dt) <= 0f)
                    {
                        s.NextCheer = UnityEngine.Random.Range(4f, 8f);
                        Cheer(s, false);
                    }
                }
                if (!s.Rt || s.Busy || s.Amp <= 0f) continue;
                float a = (_t + s.Phase) * 1.1f;
                s.Rt.anchoredPosition = s.Home + new Vector2(Mathf.Sin(a * 0.5f) * s.Amp * 0.6f, Mathf.Sin(a) * s.Amp);
            }
            // Ödül (kullanıcı 2026-12-28: "daha anlaşılır, dikkat çekici, oyuncu tıklaması gerektiğini anlasın"): dönen ışınlar,
            // zıplayan külçe, nabız gibi atan "Dokun!" ve yıldız parıltıları.
            if (_reward && !SatinPanel.ReducedMotion)
            {
                if (_rewardRays) { _rewardRays.localEulerAngles = new Vector3(0f, 0f, -_t * 35f); float rk = 1f + 0.1f * Mathf.Sin(_t * 2.6f); _rewardRays.localScale = new Vector3(rk, rk, 1f); }
                if (_rewardIngot)
                {
                    float hop = Mathf.Abs(Mathf.Sin(_t * 2.4f));
                    _rewardIngot.anchoredPosition = new Vector2(0f, 78f + hop * 18f);
                    _rewardIngot.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(_t * 2.4f) * 7f);
                }
                if (_rewardTap) { float tk = 1f + 0.09f * Mathf.Max(0f, Mathf.Sin(_t * 5f)); _rewardTap.localScale = new Vector3(tk, tk, 1f); }
                if ((_nextStar -= dt) <= 0f) { _nextStar = UnityEngine.Random.Range(0.18f, 0.4f); Sparkle(); }
            }
        }

        private SatinKit.Row R(string id) => _rows.Find(r => r.Id == id);

        private static RectTransform Group(RectTransform root, string name, float scale, Vector2 anchor, Vector2 pivot)
        {
            var g = UiFactory.Rect(name, root);
            g.anchorMin = g.anchorMax = anchor;
            g.pivot = pivot;
            g.sizeDelta = new Vector2(SatinKit.W, 2160f);
            g.localScale = new Vector3(scale, scale, 1f);
            g.anchoredPosition = Vector2.zero;
            return g;
        }

        private RectTransform Layer(SatinKit.Row r) => r.Anchor == "Top" ? _top : r.Anchor == "Bottom" ? _bottom : _center;

        private void Build()
        {
            var host = (RectTransform)transform;
            var rr = host.rect;
            _rows = SatinKit.Csv("24_aquarium", SatinPanel.Dir);
            float width = rr.width > 1f ? rr.width : SatinKit.W, height = rr.height > 1f ? rr.height : 2160f;
            float s = Mathf.Min(width / SatinKit.W, height / 2160f);

            // Deniz: onaylı akvaryum zemini ekranın tamamını orantılı kaplar (çentik ve yanlar dahil).
            var sea = UiFactory.Image("Sea", host, SatinKit.S("ui/24_aquarium_sea", SatinPanel.Dir), Color.white);
            sea.raycastTarget = true; // alt katman girişleri engellenir
            var srt = sea.rectTransform;
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
            float sw = Mathf.Max(SatinKit.ScreenWidthIn(host), width) + 4f, sh = height + 900f;
            float cover = Mathf.Max(sw / SatinKit.W, sh / 2160f);
            srt.sizeDelta = new Vector2(SatinKit.W * cover, 2160f * cover);

            _center = Group(host, "Center", s, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _bottom = Group(host, "Bottom", s, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            _top = Group(host, "Top", s, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));

            int total = 0, kinds = 0;
            foreach (var k in Kinds) { int n = N(k); total += n; if (n > 0) kinds++; }


            foreach (var r in _rows)
            {
                if (r.Anchor == "Fill") continue;
                // 2026-12-28 (kullanıcı: "kazandığım tüm canlılar akvaryumda değil", "canlıları hareketli yap, bantlardaki
                // animasyonları uygula"): sahnenin beş sabit pozu yerine kurtarılan her tür, oyunun TapeCritter rig'iyle (göz
                // kırpma, etrafa bakma, yüzgeç sallama) suda yüzer; ödül hak edişi olan tür artık her zaman görünür.
                if (Array.IndexOf(SlotIds, r.Id) >= 0) continue;
                if (r.Id.StartsWith("portrait") || r.Id.StartsWith("count") || r.Id == "reward") continue; // şerit ve ödül ayrı
                if (r.IsText)
                {
                    switch (r.Id)
                    {
                        case "title": SatinKit.Text(_top, r, "Akvaryum"); break;
                        case "subtitle": SatinKit.Text(_top, r, total > 0 ? Loc.AutoF("{0} canlı kurtarıldı · {1}/{2} tür", total.ToString(), kinds.ToString(), Kinds.Length.ToString()) : "Bölümleri geçip canlıları kurtar"); break;
                        case "collectionTitle": SatinKit.Text(_bottom, r, "Canlılarım"); break;
                        case "backText": SatinKit.Text(_bottom, r, "Haritaya dön"); break;
                        default: SatinKit.Text(Layer(r), r); break;
                    }
                    continue;
                }
                var img = SatinKit.Img(Layer(r), r, null, SatinPanel.Dir);
                if (!img) continue;
                if (r.Id == "back" || r.Id == "return") Press(img, () => Close?.Invoke());
            }
            BuildCritters();
            BuildPages();
            Strip();
            ShowReward();
        }

        /// <summary>
        /// Ödül: hak edişi olan ilk görünen canlının üstünde dönen altın ışınlar, zıplayan SB Gold külçesi, "+N SB Gold" ve
        /// "Dokun!"; bütün kutu dokunulabilir. Dokununca kazanılır, sonraki hak varsa ona geçer.
        /// </summary>
        private void ShowReward()
        {
            if (_reward) { Destroy(_reward.gameObject); _reward = null; }
            _rewardRays = _rewardIngot = _rewardTap = null;
            if (RewardPending == null) return;
            var tx = R("collectionTitle"); // beyaz, konturlu yazı
            foreach (var s in _swim)
            {
                int gold = s.Rt ? RewardPending(s.Kind) : 0;
                if (gold <= 0) continue;
                var home = s.Home; var sz = s.Rt.sizeDelta;
                var box = UiFactory.Rect("Reward", _center);
                box.anchorMin = box.anchorMax = s.Rt.anchorMin;
                box.pivot = new Vector2(0.5f, 0.5f);
                box.sizeDelta = new Vector2(300f, 330f);
                box.anchoredPosition = s.Critter != null
                    ? new Vector2(Mathf.Clamp(home.x, 160f, SatinKit.W - 160f), home.y + s.Size * 0.42f + 150f)
                    : new Vector2(home.x + (0.5f - s.Rt.pivot.x) * sz.x, home.y + (1f - s.Rt.pivot.y) * sz.y + 165f);
                _rewardHome = box.anchoredPosition;
                // Dokunma alanı: bütün kutu (görünmez).
                var hit = UiFactory.Image("Hit", box, null, new Color(1f, 1f, 1f, 0f));
                UiFactory.Stretch(hit.rectTransform);
                var rays = UiFactory.Image("Rays", box, SatinKit.S("ui/ext_gold_rays", SatinPanel.Dir), Color.white);
                rays.raycastTarget = false;
                _rewardRays = rays.rectTransform;
                _rewardRays.sizeDelta = new Vector2(340f, 340f); _rewardRays.anchoredPosition = new Vector2(0f, 78f);
                var ing = UiFactory.Image("Ingot", box, Resources.Load<Sprite>("Shop/ingot"), Color.white);
                ing.preserveAspect = true; ing.raycastTarget = false;
                _rewardIngot = ing.rectTransform;
                _rewardIngot.sizeDelta = new Vector2(156f, 156f); _rewardIngot.anchoredPosition = new Vector2(0f, 78f);
                if (tx != null)
                {
                    // Kırmızı hap: "+N SB Gold"; altında nabız gibi atan "Dokun!" (2027-01-01: canlının yüzünü örtmez).
                    var pill = UiFactory.Image("Pill", box, SatinKit.S("ui/ext_badge_red", SatinPanel.Dir), Color.white);
                    pill.raycastTarget = false;
                    if (pill.sprite && pill.sprite.border.sqrMagnitude > 0f) { pill.type = Image.Type.Sliced; pill.pixelsPerUnitMultiplier = 1.3f; }
                    pill.rectTransform.sizeDelta = new Vector2(290f, 86f); pill.rectTransform.anchoredPosition = new Vector2(0f, -12f);
                    var gr = tx.Copy(); gr.Id = "rewardGold"; gr.X = 0f; gr.Y = 0f; gr.Wd = 260f; gr.Ht = 70f; gr.MaxW = 260f; gr.Depth = 0f; gr.Angle = 0f;
                    var g = SatinKit.Text(box, gr, Loc.AutoF("+{0} SB Gold", gold.ToString()), 46f);
                    if (g) { g.raycastTarget = false; var grt = (RectTransform)g.transform.parent; grt.anchorMin = grt.anchorMax = new Vector2(0.5f, 0.5f); grt.anchoredPosition = new Vector2(0f, -8f); }
                    var tr = tx.Copy(); tr.Id = "rewardTap"; tr.X = 0f; tr.Y = 0f; tr.Wd = 300f; tr.Ht = 76f; tr.MaxW = 300f; tr.Depth = 0f; tr.Angle = 0f;
                    var t = SatinKit.Text(box, tr, "Dokun!", 64f);
                    if (t) { t.raycastTarget = false; _rewardTap = (RectTransform)t.transform.parent; _rewardTap.anchorMin = _rewardTap.anchorMax = new Vector2(0.5f, 0.5f); _rewardTap.anchoredPosition = new Vector2(0f, -90f); }
                }
                string kind = s.Kind;
                _reward = box;
                SatinKit.Tap(hit, () =>
                {
                    int got = ClaimReward == null ? 0 : ClaimReward(kind);
                    if (got <= 0) return;
                    var fly = _reward; _reward = null; _rewardRays = _rewardIngot = _rewardTap = null;
                    var from = fly.anchoredPosition;
                    var cg = fly.gameObject.AddComponent<CanvasGroup>(); cg.blocksRaycasts = false;
                    if (AdDouble != null && AdDoubleAllowed != null && AdDoubleAllowed()) DoubleOffer(from, got);
                    for (int i = 0; i < 8; i++) Sparkle(fly.parent as RectTransform, from + UnityEngine.Random.insideUnitCircle * 140f);
                    _anim.Add(0.5f, k =>
                    {
                        if (!fly) return;
                        fly.anchoredPosition = from + new Vector2(0f, 200f * SatinAnim.EaseOut(k));
                        float sc = 1f + 0.3f * k; fly.localScale = new Vector3(sc, sc, 1f);
                        cg.alpha = 1f - k;
                        if (k >= 1f) { Destroy(fly.gameObject); ShowReward(); }
                    });
                });
                return;
            }
        }

        private void Sparkle() { if (_reward) Sparkle(_reward, new Vector2(UnityEngine.Random.Range(-140f, 140f), UnityEngine.Random.Range(-60f, 150f))); }

        /// <summary>Yıldız parıltısı: belirir, döner, söner.</summary>
        private void Sparkle(RectTransform parent, Vector2 at)
        {
            if (!_star) _star = Resources.Load<Sprite>("Tape/Art/FX/star");
            if (!_star || !parent) return;
            var s = UiFactory.Image("Star", parent, _star, Color.white);
            s.raycastTarget = false;
            var rt = s.rectTransform;
            rt.anchorMin = rt.anchorMax = parent == _reward ? new Vector2(0.5f, 0.5f) : rt.anchorMin;
            float size = UnityEngine.Random.Range(30f, 58f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = at;
            float spin = UnityEngine.Random.Range(-90f, 90f), dur = UnityEngine.Random.Range(0.5f, 0.85f);
            _anim.Add(dur, k =>
            {
                if (!rt) return;
                float b = Mathf.Sin(k * Mathf.PI);
                rt.localScale = new Vector3(b, b, 1f);
                rt.localEulerAngles = new Vector3(0f, 0f, spin * k);
                if (k >= 1f) Destroy(s.gameObject);
            });
        }

        /// <summary>Ödülün alındığı yerde 6 sn amber hap: "▶ ×2"; dokununca reklam, ödül hak edilirse aynı miktar bir daha.</summary>
        private void DoubleOffer(Vector2 at, int gold)
        {
            var bg = R("return"); var tx = R("backText");
            if (bg == null || tx == null) return;
            var pill = SatinKit.Img(_center, bg, null, SatinPanel.Dir);
            var rt = pill.rectTransform;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(270f, 92f);
            rt.anchoredPosition = at;
            var vr = bg.Copy(); vr.File = "ui/ext_old_video.png";
            var icon = SatinKit.Img(rt, vr, null, SatinPanel.Dir);
            icon.raycastTarget = false;
            SatinKit.Place(icon.rectTransform, 46f, 16f, 54f, 54f);
            var lr = tx.Copy(); lr.Id = "x2"; lr.X = 110f; lr.Y = 8f; lr.Wd = 140f; lr.Ht = 70f; lr.MaxW = 140f; lr.Depth = 0f; lr.Angle = 0f;
            SatinKit.Text(rt, lr, "×2", 58f);
            bool used = false;
            Press(pill, () =>
            {
                if (used) return;
                used = true;
                AdDouble(gold, ok => { if (pill) Destroy(pill.gameObject); });
            });
            _anim.Add(6f, k =>
            {
                if (!pill) return;
                rt.localScale = Vector3.one * (k < 0.05f ? Mathf.Lerp(0.6f, 1f, k / 0.05f) : 1f + 0.04f * Mathf.Sin(k * 40f));
                if (k >= 1f && !used) Destroy(pill.gameObject);
            });
        }

        private static void Press(Image img, Action act)
        {
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var c = b.colors; c.pressedColor = new Color(0.83f, 0.88f, 0.94f); c.disabledColor = Color.white; c.fadeDuration = 0.07f; b.colors = c;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            b.onClick.AddListener(() => act());
        }

        /// <summary>Oyundaki kurtarma sevinci: gülerek yüzgeç sallar, sonra beklemeye döner; dokununca küçük sıçrama da.</summary>
        private void Cheer(Swimmer s, bool hop)
        {
            var cr = s.Critter;
            if (cr == null || !cr.Root) return;
            cr.Rescue();
            float dur = Mathf.Max(0.6f, cr.RescueSec * 1.4f);
            _anim.Add(dur, k => { if (cr.Root) { cr.RescuePhase(k); if (k >= 1f) cr.ResetNeutral(); } });
            if (!hop) return;
            s.Busy = true;
            var rt = s.Rt; var home = rt.anchoredPosition;
            Bubbles(home + new Vector2(0f, s.Size * 0.3f));
            _anim.Add(0.5f, k =>
            {
                if (!rt) return;
                rt.anchoredPosition = home + new Vector2(0f, 46f * Mathf.Sin(k * Mathf.PI));
                if (k >= 1f) { rt.anchoredPosition = home; s.Busy = false; }
            });
        }

        private void React(Swimmer s)
        {
            if (s.Critter != null) { if (!s.Busy) { s.NextCheer = UnityEngine.Random.Range(4f, 8f); Cheer(s, true); } return; }
            if (s.Busy || !s.Rt) return;
            s.Busy = true;
            var rt = s.Rt; var home = rt.anchoredPosition; var sc = rt.localScale;
            Action<float> f;
            float dur = 0.45f;
            switch (s.Kind)
            {
                case "pufferfish": dur = 0.6f; f = k => { float g = 1f + 0.18f * Mathf.Sin(k * Mathf.PI); rt.localScale = new Vector3(sc.x * g, g, 1f); }; break;
                case "dolphin": dur = 0.65f; f = k => rt.anchoredPosition = home + new Vector2(60f * k - 30f, 60f * Mathf.Sin(k * Mathf.PI)); break;
                case "seahorse": f = k => rt.localEulerAngles = new Vector3(0f, 0f, 20f * Mathf.Sin(k * Mathf.PI * 2f)); break;
                case "clownfish": dur = 0.5f; f = k => rt.anchoredPosition = home + new Vector2(24f * Mathf.Sin(k * Mathf.PI * 2f), 0f); break;
                case "manta": dur = 0.65f; f = k => rt.anchoredPosition = home + new Vector2(80f * Mathf.Sin(k * Mathf.PI), 0f); break;
                case "axolotl": case "octopus": f = k => { float g = 1f + 0.08f * Mathf.Sin(k * Mathf.PI * 2f); rt.localScale = new Vector3(sc.x * g, 2f - g, 1f); }; break;
                case "otter": f = k => rt.localEulerAngles = new Vector3(0f, 0f, 6f * Mathf.Sin(k * Mathf.PI * 3f) * (1f - k)); break;
                case "turtle": dur = 0.55f; f = k => rt.anchoredPosition = home + new Vector2(-40f * Mathf.Sin(k * Mathf.PI), 0f); break;
                case "penguin": f = k => rt.localEulerAngles = new Vector3(0f, 0f, 5f * Mathf.Sin(k * Mathf.PI * 2f) * (1f - k)); break;
                case "seal": f = k => { float g = 1f + 0.05f * Mathf.Sin(k * Mathf.PI); rt.localScale = new Vector3(g, 2f - g, 1f); }; break;
                default: f = k => rt.anchoredPosition = home + new Vector2(0f, 18f * Mathf.Sin(k * Mathf.PI)); break;
            }
            Bubbles(home + new Vector2(0f, rt.sizeDelta.y * 0.25f));
            _anim.Add(dur, k =>
            {
                if (!rt) return;
                f(k);
                if (k >= 1f) { rt.localEulerAngles = Vector3.zero; rt.localScale = sc; rt.anchoredPosition = home; s.Busy = false; }
            });
        }

        private void Bubbles(Vector2 at)
        {
            var sp = SatinKit.S("tank/bubble");
            if (!sp) return;
            for (int i = 0; i < 4; i++)
            {
                var b = UiFactory.Image("Bubble", _center, sp, Color.white);
                b.raycastTarget = false;
                var rt = b.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                float sz = 16f + i * 9f;
                rt.sizeDelta = new Vector2(sz, sz);
                var from = at + new Vector2((i - 1.5f) * 24f, 0f);
                float ph = i * 1.3f;
                _anim.Add(0.9f + i * 0.1f, k =>
                {
                    if (!rt) return;
                    rt.anchoredPosition = from + new Vector2(Mathf.Sin(k * 8f + ph) * 10f, 200f * k);
                    b.color = new Color(1f, 1f, 1f, 1f - k);
                    if (k >= 1f) Destroy(b.gameObject);
                });
            }
        }

        // ---- Koleksiyon kartı -------------------------------------------------------------------------------------------------------
        /// <summary>Sayfa 0: onaylı dört portre (penguen, fok, palyaço balığı, kaplumbağa); sonra diğer dokuz tür, kurtarılanlar önde.</summary>
        private void BuildPages()
        {
            _pages = new List<string>(PortraitKinds);
            var rest = new List<string>(Kinds);
            rest.RemoveAll(k => Array.IndexOf(PortraitKinds, k) >= 0);
            rest.Sort((a, b) => (N(b) > 0) != (N(a) > 0) ? (N(b) > 0).CompareTo(N(a) > 0) : Array.IndexOf(Kinds, a).CompareTo(Array.IndexOf(Kinds, b)));
            _pages.AddRange(rest);
        }

        private int Pages => (_pages.Count + 3) / 4;

        private void Strip()
        {
            if (_strip) { _strip.gameObject.SetActive(false); Destroy(_strip.gameObject); }
            _strip = UiFactory.Rect("Strip", _bottom);
            SatinKit.Place(_strip, 0f, 0f, SatinKit.W, 2160f, 0f, 1f);
            var card = R("collection");
            var zone = UiFactory.Image("SwipeZone", _strip, null, new Color(1f, 1f, 1f, 0f));
            zone.raycastTarget = true;
            SatinKit.Place(zone.rectTransform, card.X, card.Y, card.Wd, card.Ht, 0f, 1f);
            var sw = _strip.gameObject.AddComponent<StripSwipe>();
            sw.Strip = _strip;
            sw.Turn = Turn;
            for (int i = 0; i < 4; i++)
            {
                int idx = _page * 4 + i;
                if (idx >= _pages.Count) break;
                string k = _pages[idx]; int n = N(k);
                var pr = R("portrait" + i); var cr = R("count" + i);
                Image p;
                if (_page == 0) p = SatinKit.Img(_strip, pr, null, SatinPanel.Dir);
                else
                {
                    // Onaylı portresi olmayan türler: koleksiyon portresi, yuvanın camı içinde (%84).
                    p = UiFactory.Image("portrait_" + k, _strip, SatinKit.S("tank/portrait_" + File(k)), Color.white);
                    p.preserveAspect = true;
                    float d = Mathf.Min(pr.Wd, pr.Ht) * 0.84f;
                    SatinKit.Place(p.rectTransform, pr.X + (pr.Wd - d) / 2f, pr.Y + (pr.Ht - d) / 2f, d, d);
                }
                if (!p) continue;
                if (n <= 0) p.color = new Color(0.14f, 0.26f, 0.36f, 1f);
                string kk = k;
                var prt = p.rectTransform;
                SatinKit.Tap(p, () => Feature(kk, prt));
                if (cr != null)
                {
                    var t = SatinKit.Text(_strip, cr, "×" + n);
                    if (n <= 0) t.alpha = 0.55f;
                }
            }
            // Sayfa noktaları kartın alt kenarında: etkin amber, diğerleri açık turkuaz.
            float y = card.Y + card.Ht - 30f;
            for (int i = 0; i < Pages; i++)
            {
                bool on = i == _page;
                float d = on ? 20f : 14f, cx = 540f + (i - (Pages - 1) / 2f) * 32f;
                var dot = UiFactory.Image("Dot" + i, _strip, SatinKit.Disc, SatinKit.Hex(on ? "#FFC94A" : "#7FC6D6"));
                SatinKit.Place(dot.rectTransform, cx - d / 2f, y - d / 2f, d, d);
                int pi = i;
                SatinKit.Tap(dot, () => { _page = pi; Strip(); });
            }
        }

        /// <summary>Kaydırma: -1 sola (sonraki sayfa), +1 sağa (önceki). Yeni sayfa 180 ms kayarak gelir.</summary>
        private void Turn(int dir)
        {
            if (Pages <= 1) { if (_strip) _strip.anchoredPosition = new Vector2(0f, _strip.anchoredPosition.y); return; }
            _page = (_page - dir + Pages) % Pages;
            Strip();
            var st = _strip; float y = st.anchoredPosition.y;
            _anim.Add(Motion.Reduced ? 0.1f : 0.18f, k => { if (st) st.anchoredPosition = new Vector2(-dir * 260f * (1f - k) * (1f - k), y); });
        }

        /// <summary>Şerit sürükleme: parmakla birlikte kayar, 90 px ya da hızlı fiskede sayfa değişir; azsa yerine döner.</summary>
        private sealed class StripSwipe : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            public RectTransform Strip;
            public Action<int> Turn;
            private float _x0, _t0, _y;
            public void OnBeginDrag(PointerEventData e) { _x0 = e.position.x; _t0 = Time.unscaledTime; if (Strip) _y = Strip.anchoredPosition.y; }
            public void OnDrag(PointerEventData e)
            {
                if (!Strip) return;
                float s = Strip.parent && Strip.parent.lossyScale.x > 1e-4f ? Strip.parent.lossyScale.x : 1f;
                float dx = (e.position.x - _x0) / s; // ekran pikseli → tuval birimi
                Strip.anchoredPosition = new Vector2(Mathf.Clamp(dx, -320f, 320f) * 0.8f, _y);
            }
            public void OnEndDrag(PointerEventData e)
            {
                float dx = Strip ? Strip.anchoredPosition.x / 0.8f : 0f;
                float v = (e.position.x - _x0) / Mathf.Max(0.05f, Time.unscaledTime - _t0);
                int dir = dx <= -90f || v < -900f ? -1 : dx >= 90f || v > 900f ? 1 : 0;
                if (dir != 0) Turn?.Invoke(dir);
                else if (Strip) Strip.anchoredPosition = new Vector2(0f, _y);
            }
        }

        /// <summary>Portre: tür akvaryumdaysa tepki verir; değilse portre kısa zıplar.</summary>
        private void Feature(string kind, RectTransform portrait)
        {
            if (N(kind) <= 0) return;
            foreach (var s in _swim) if (s.Kind == kind) { React(s); return; }
            _anim.Add(0.2f, k => { if (portrait) { float g = 1f + 0.08f * Mathf.Sin(k * Mathf.PI); portrait.localScale = new Vector3(g, g, 1f); } });
        }
    }
}
