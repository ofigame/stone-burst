using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Bant ana sayfası "Kurtarma Panosu", Okyanus HD (ChatGPT 2026-12-28, SBHD paketi; docs/varliklar/bant/okyanus_hd, 00_home.csv
    /// 1080×2160). Yapımcı onayı: küre değil pano; bantlar tek parça (00_home_tapes), canlı ayrı. Yerleşim paketteki OceanScreen.Reflow
    /// ile aynı: Top (üst çubuk) ve Bottom (alt menü) grupları kenar ölçeğiyle (edge = min(genişlik/1080, yükseklik/1679,4)) güvenli
    /// alana yaslı; üst çubuk çentiğe, alt menü ekran altına ve iki yana 9 dilimle uzar. Center grubu (cam, çerçeve, bant, canlı,
    /// beşli taş) aradaki boşluğa çekirdek ölçeğiyle ortalanır; deniz ve dalga kenar renkleriyle ekrana uzatılır. İlk taş
    /// Clamp(güncel−2, 1, toplam−4). Kilitli bölümde sayı yok, yalnız kilit ve dokunulmaz (kullanıcı kararı). Logo orijinal logo.
    /// </summary>
    public sealed class SatinPanoHome : TapeHomeBase
    {
        public const string Dir = SatinPanel.Dir;

        public Action<int> Play;
        public Action Aquarium, Regions, Settings, HeartsPressed, Shop;

        private SatinHome.Info _info;
        private RectTransform _top, _center, _bottom;
        private TextMeshProUGUI _heartTimer;
        private CanvasGroup _fade;
        private float _t;
        private int _a, _shown = -1;
        private readonly SatinAnim _anim = new SatinAnim();
        private List<SatinKit.Row> _rows;

        // Canlılık (kullanıcı isteği 2026-12-28): arka planda baloncuklar, göz kırpan logo pengueni, ışıltılı güncel taş,
        // altın külçede yıldız parıltısı, kalpte yavaş atış. Azaltılmış harekette hiçbiri çalışmaz.
        private RectTransform _bubbles, _aqBubbles, _aqBox, _heartBeat, _pet, _gemBox, _goldBox;
        private Image _petImg;
        private Sprite _petOpen, _petBlink, _star, _bubble;
        private readonly List<RectTransform> _bob = new List<RectTransform>();
        private readonly List<Vector2> _bobHome = new List<Vector2>();
        private Vector2 _petHome;
        // Akvaryumda bekleyen SB Gold rozeti (kullanıcı 2026-12-28: "akvaryumda sb gold var ise anasayfa menü iconunda gösterelim").
        private RectTransform _aqGold, _aqRays, _aqIngot;
        private Vector2 _aqIngotHome, _aqGoldAt;
        private float _nextAqStar;
        private float _nextBubble, _nextAqBubble = 0.3f, _nextBlink = 2f, _blinkLeft, _nextGemStar, _nextGoldStar;
        private bool Live => !SatinPanel.ReducedMotion && !Motion.Reduced;

        // 2026-12-29 beş aşamalı Okyanus panosu (ChatGPT StoneBurst_Okyanus_Pano). Kapatılırsa eski cam/çerçeve/tek parça bant döner.
        public static bool OceanPanoOn = true;
        /// <summary>Ses: "stone-swap" bant çözülürken, "crystal-chime" kristal kırılırken.</summary>
        public Action<string> Sfx;
        private OceanPano _pano;
        private RectTransform _gems;
        private int _cycle, _panoN, _panoWait = -1;
        private float _panoAfter = -1f, _aqPulse = -1f, _playGlow = -1f, _nextPlayStar;
        private RectTransform _playBtn;
        private readonly List<(float at, string name)> _sfxQ = new List<(float, string)>();
        public OceanPano PanoForTest => _pano;

        // Paket birimleri (627×1254) × 1080/627: üst 111 → 191,2; alt 241 → 415,1; çekirdek 902 → 1553,7; kenar 975 → 1679,4.
        private const float TopH = 191.196f, BottomH = 415.12f, Core = 1553.7f, EdgeH = 1679.4f, CoreMid = 968.0f;
        private const float K = 1080f / 627f;

        // Bölge canlısı (04_regions kartlarıyla aynı): fok onaylı ana sayfa pozu, diğerleri pet_* görselleri.
        private static readonly string[] Pets = { "seal", "otter", "puffin", "axolotl", "whale" };

        private int Total => Mathf.Max(1, _info.Total);
        private bool AllCleared => _info.IsDone != null && _info.IsDone(Total);

        public static SatinPanoHome Create(RectTransform parent, SatinHome.Info info)
        {
            var go = new GameObject("SatinPanoHome", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<SatinPanoHome>();
            UiFactory.Stretch((RectTransform)go.transform);
            h._info = info;
            h._a = Mathf.Clamp(info.Current, 1, h.Total);
            h.Build();
            return h;
        }

        public void Refresh(SatinHome.Info info) { _info = info; _a = Mathf.Clamp(info.Current, 1, Total); Build(); }

        /// <summary>Yakalama/test: gösterilen bölüm.</summary>
        public override void SetPosition(float p) { _a = Mathf.Clamp(Mathf.RoundToInt(p), 1, Total); Build(); }

        private static Sprite S(string f) => SatinKit.S("ui/" + f, Dir);

        private static RectTransform Put(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x + w / 2f, -(y + h / 2f));
            return rt;
        }

        private static Image Pic(Transform parent, string name, string file, float x, float y, float w, float h)
        {
            var img = UiFactory.Image(name, parent, S(file), Color.white);
            img.raycastTarget = false;
            Put(img.rectTransform, x, y, w, h);
            return img;
        }

        /// <summary>Dokunun kenar dilimi (deniz/dalga uzatması): içerik esnetilmez, uç renk ekrana yayılır.</summary>
        private static void Strip(Transform parent, Sprite sp, Rect uv, float x, float y, float w, float h)
        {
            if (!sp || w <= 0f || h <= 0f) return;
            var go = new GameObject("Edge", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.SetAsFirstSibling();
            var ri = go.AddComponent<RawImage>();
            ri.texture = sp.texture;
            ri.uvRect = uv;
            ri.raycastTarget = false;
            Put(ri.rectTransform, x, y, w, h);
        }

        /// <summary>Kökün ekran kenarlarına uzaklığı (çentik ve alt güvenli alan), kök biriminde.</summary>
        private static void Insets(RectTransform root, out float top, out float bottom)
        {
            top = bottom = 0f;
            var c = root.GetComponentInParent<Canvas>();
            if (!c) return;
            var cr = (RectTransform)c.rootCanvas.transform;
            var a = new Vector3[4]; var b = new Vector3[4];
            root.GetWorldCorners(a); cr.GetWorldCorners(b);
            float k = root.lossyScale.y;
            if (k <= 1e-6f) return;
            top = Mathf.Max(0f, (b[1].y - a[1].y) / k);
            bottom = Mathf.Max(0f, (a[0].y - b[0].y) / k);
        }

        private SatinKit.Row R(string id) => _rows.Find(r => r.Id == id);

        private static Image Img(Transform parent, SatinKit.Row r) => r == null ? null : SatinKit.Img(parent, r, null, Dir);

        private static RectTransform Group(RectTransform root, string name, float scale, float anchorY, float pivotY, float y)
        {
            var g = UiFactory.Rect(name, root);
            g.anchorMin = g.anchorMax = new Vector2(0.5f, anchorY);
            g.pivot = new Vector2(0.5f, pivotY);
            g.sizeDelta = new Vector2(SatinKit.W, 2160f);
            g.localScale = new Vector3(scale, scale, 1f);
            g.anchoredPosition = new Vector2(0f, y);
            return g;
        }

        private void Build()
        {
            foreach (Transform c in transform) Destroy(c.gameObject);
            _anim.Clear(); _heartTimer = null; _shown = -1; _pano = null; _gems = null; _panoAfter = _aqPulse = _playGlow = -1f; _playBtn = null; _sfxQ.Clear();
            _bubbles = _aqBubbles = _aqBox = _heartBeat = _pet = _gemBox = _goldBox = null; _aqGold = _aqRays = _aqIngot = null; _petImg = null; _bob.Clear(); _bobHome.Clear();
            _star = Resources.Load<Sprite>("Tape/Art/FX/star");
            _bubble = SatinKit.S("tank/bubble");
            _rows = SatinKit.Csv("00_home", Dir);
            var root = (RectTransform)transform;
            var rr = root.rect;
            float width = rr.width > 1f ? rr.width : SatinKit.W, height = rr.height > 1f ? rr.height : 2160f;
            float screenW = Mathf.Max(width, SatinKit.ScreenWidthIn(root));
            Insets(root, out float inTop, out float inBottom);

            // OceanScreen.Reflow (ana sayfa): kenar ve çekirdek ölçekleri.
            float sc = width / SatinKit.W;
            float edge = Mathf.Min(sc, height / EdgeH);
            float free = height - edge * (TopH + BottomH);
            float core = Mathf.Max(0.05f, Mathf.Min(sc, free / Core));

            // Tıklamalar alt katmana geçmesin: ekranın tamamını kaplayan görünmez engel.
            var block = UiFactory.Image("Block", root, null, new Color(0f, 0f, 0f, 0f));
            block.raycastTarget = true;
            var brt = block.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(-600f, -inBottom - 4f); brt.offsetMax = new Vector2(600f, inTop + 4f);

            _center = Group(root, "Center", core, 1f, 1f - CoreMid / 2160f, -(TopH * edge + free / 2f));
            _bottom = Group(root, "Bottom", edge, 0f, 0f, 0f);
            _top = Group(root, "Top", edge, 1f, 1f, 0f);

            int region = Mathf.Clamp((_a - 1) / SatinHome.RegionSize, 0, Pets.Length - 1);
            BuildCenter(region, screenW / core, (height + inTop + inBottom) / core);
            BuildBottom(screenW / edge, inBottom / edge);
            BuildTop(screenW / edge, inTop / edge);

            if (!SatinPanel.ReducedMotion && !Motion.Reduced)
            {
                _fade = gameObject.GetComponent<CanvasGroup>(); if (!_fade) _fade = gameObject.AddComponent<CanvasGroup>();
                _fade.alpha = 0f;
                _anim.Add(0.2f, k => { if (_fade) _fade.alpha = k; });
            }
        }

        /// <summary>Center grubu: deniz (kenar renkleriyle ekrana uzar), fener, bölge adı, cam, çerçeve, tek parça bant, canlı, taşlar.</summary>
        private void BuildCenter(int region, float spanW, float spanH)
        {
            var seaRow = R("sea");
            var sea = Img(_center, seaRow);
            if (sea)
            {
                var sp = sea.sprite;
                // Geniş ekranda (tablet) yan şeritler mercanları çizgi gibi gerdiği için deniz oranı korunarak büyütülür;
                // üstte ve altta kalan pay (çubukların altında) uç renkle doldurulur.
                float f = Mathf.Max(1f, (spanW + 8f) / seaRow.Wd);
                float w = seaRow.Wd * f, h = seaRow.Ht * f, x0 = seaRow.X + (seaRow.Wd - w) / 2f, y0 = seaRow.Y + (seaRow.Ht - h) / 2f, up = spanH + 4f;
                Put(sea.rectTransform, x0, y0, w, h);
                Strip(_center, sp, new Rect(0f, 0.999f, 1f, 0.001f), x0, y0 - up, w, up + 1f);
                Strip(_center, sp, new Rect(0f, 0f, 1f, 0.001f), x0, y0 + h - 1f, w, up + 1f);
            }
            Img(_center, R("beacon"));
            _bubbles = UiFactory.Rect("Bubbles", _center);
            _bubbles.anchorMin = _bubbles.anchorMax = new Vector2(0f, 1f); _bubbles.pivot = new Vector2(0f, 1f);
            _bubbles.sizeDelta = Vector2.zero; _bubbles.anchoredPosition = Vector2.zero;
            _bubbleSpan = spanW;
            if (Live) for (int i = 0; i < 14; i++) Bubble(UnityEngine.Random.value);
            SatinKit.Text(_center, R("region"), SatinHome.RegionNames[region]);
            if (OceanPanoOn && BuildPano()) return;
            Img(_center, R("glass"));
            Img(_center, R("frame"));
            var tapes = Img(_center, R("tapes"));
            if (tapes) SatinKit.Tap(tapes, () => Play?.Invoke(_a));

            // Canlı: logo pengueni (00_home_penguin, gözler kapalı karesi 00_home_penguin_blink; kullanıcı kararı 2026-12-28).
            // Görsel yoksa eski düzen: fok onaylı poz, diğer bölgelerde pet_*. Dokununca kısa tepki.
            var slot = R("animal");
            _petOpen = S("00_home_penguin"); _petBlink = S("00_home_penguin_blink");
            if (!_petOpen) _petBlink = null;
            var pet = UiFactory.Image("Animal", _center, _petOpen ? _petOpen : region == 0 ? S("00_home_animal") : S("pet_" + Pets[region]), Color.white);
            pet.preserveAspect = true;
            Put(pet.rectTransform, slot.X, slot.Y, slot.Wd, slot.Ht);
            var prt = pet.rectTransform;
            _pet = prt; _petImg = pet; _petHome = prt.anchoredPosition;
            SatinKit.Tap(pet, () =>
            {
                if (SatinPanel.ReducedMotion) return;
                _anim.Add(0.32f, k =>
                {
                    if (!prt) return;
                    float b = Mathf.Sin(k * Mathf.PI);
                    prt.localScale = new Vector3(1f + 0.06f * b, 1f - 0.05f * b + 0.09f * Mathf.Sin(k * Mathf.PI * 2f) * (1f - k), 1f);
                });
            });

            // Beşli taş (OceanState.Home, paket birimi × K).
            int first = Mathf.Clamp(_a - 2, 1, Mathf.Max(1, Total - 4));
            BuildGems(first, -1);
        }

        /// <summary>Ardışık ilk geçilen bölüm sayısı (ilerleme): güncel bölümden bir eksik, hepsi bitmişse toplam.</summary>
        private int Streak => AllCleared ? Total : Mathf.Clamp(_a - 1, 0, Total);

        /// <summary>Beş taş. step &lt; 0: eski kural (güncel bölüm ortada); step ≥ 0: pano döngüsü, j&lt;step tik, j==step oyna, diğerleri kilit.</summary>
        private void BuildGems(int first, int step)
        {
            if (_gems) Destroy(_gems.gameObject);
            _gems = UiFactory.Rect("Gems", _center);
            _gems.anchorMin = _gems.anchorMax = new Vector2(0f, 1f); _gems.pivot = new Vector2(0f, 1f);
            _gems.sizeDelta = Vector2.zero; _gems.anchoredPosition = Vector2.zero;
            _gemBox = null; _bob.Clear(); _bobHome.Clear();
            bool all = AllCleared;
            float[] xs = { 89.5f, 198f, 314.5f, 434f, 541f };
            var num0 = R("num0"); var num2 = R("num2");
            for (int i = 0; i < 5; i++)
            {
                int n = first + i;
                if (n > Total) break;
                bool active, done;
                if (step < 0) { active = n == _a && !all; done = !active && (n < _a || all || (_info.IsDone != null && _info.IsDone(n))); }
                else { active = i == step && n == _a && !all; done = i < step || (step >= 5) || (!active && _info.IsDone != null && _info.IsDone(n)); }
                float x = xs[i];
                if (active && i == 0) x = 82f;
                if (active && i == 4) x = 547f;
                float side = active ? 121f : done ? 90f : 88f;
                var gem = Pic(_gems, "Gem" + n, active ? "gem_active" : done ? "gem_done" : "gem_locked", (x - side / 2f) * K, (active ? 820f : 835f) * K, side * K, side * K);
                float mw = active ? 28f : done ? 25f : 40f, my = active ? 910f : done ? 903f : 879f;
                var mark = Pic(_gems, "Mark" + n, active ? "mark_play" : done ? "mark_tick" : "mark_lock", (x - mw / 2f) * K, (my - mw / 2f) * K, mw * K, mw * K);
                if (!active && !done) continue; // kilitli: yalnız kilit, sayı yok, dokunulmaz
                var nr = (active ? num2 : num0).Copy();
                float nw = active ? 62f : 47f;
                nr.Id = "num" + i; nr.X = (x - nw / 2f) * K; nr.Wd = nw * K; nr.MaxW = side * 0.73f * K;
                var num = SatinKit.Text(_gems, nr, n.ToString());
                if (active)
                {
                    // Güncel (kırmızı) taş: hafif süzülme ve atış; taş, işaret ve sayı birlikte hareket eder.
                    _gemBox = gem.rectTransform;
                    foreach (var r in new[] { gem.rectTransform, mark.rectTransform, num ? num.rectTransform : null })
                        if (r) { _bob.Add(r); _bobHome.Add(r.anchoredPosition); }
                }
                int lv = n;
                SatinKit.Tap(gem, () => Play?.Invoke(lv));
            }
        }

        /// <summary>Döngünün canlısı: döngünün 5. bölümünde kurtarılan tür (bölüm verisinden, sabit). Rig yoksa fok.</summary>
        internal static string CycleKind(int cycle)
        {
            try
            {
                var lv = TapeStage.Levels;
                for (int k = 4; k >= 0; k--)
                {
                    int i = cycle * 5 + k;
                    if (i < 0 || i >= lv.Count || lv[i].Kinds.Count == 0) continue;
                    foreach (var kind in lv[i].Kinds) if (Array.IndexOf(SatinAquarium.Kinds, kind) >= 0) return kind;
                }
            }
            catch (Exception) { }
            return "seal";
        }

        /// <summary>
        /// Okyanus panosu: cam, dört saten bant, kristal, su, inciler ve döngü canlısı (paket alanı 900×1000; bölge başlığının altı ile
        /// taşların üstü arasına iki eksende aynı katsayıyla sığar, taşlara en az 24 birim). Eski cam, çerçeve, bant ve penguen gizli.
        /// </summary>
        private bool BuildPano()
        {
            var reg = R("region");
            float top = reg != null ? reg.Y + reg.Ht + 26f : 360f;
            float bottom = 820f * K - 24f;
            float h = Mathf.Min(1000f, bottom - top), w = Mathf.Min(900f, h * 0.9f);
            h = Mathf.Min(h, w / 0.9f);
            // Panoya dokunuş eski tek parça bant gibi güncel bölümü açar (görseller dokunma geçirgen, altta tek görünmez alan).
            var hit = UiFactory.Image("PanoHit", _center, null, new Color(1f, 1f, 1f, 0f));
            hit.raycastTarget = true;
            Put(hit.rectTransform, 540f - w * 0.42f, top + h * 0.04f, w * 0.84f, h * 0.86f);
            SatinKit.Tap(hit, () => Play?.Invoke(_a));
            _pano = new OceanPano(_center);
            _pano.Yerlestir(new Vector2(540f, top + h / 2f), w, h);
            // Üst ve alt çubukların önünde (büyük kurtarmada karartma ekranı kaplar, canlı akvaryum simgesine uçarken çubuğun arkasında kalmaz).
            _pano.Root.SetParent(transform, true);
            _pano.AzHareket = !Live;
            _pano.Buyuk = true;
            _pano.UcHedef = () => _aqBox ? _aqBox.position : _pano.Root.position;
            _pano.Cue = s =>
            {
                if (s < 5) _sfxQ.Add((_t + 0.05f, "stone-swap"));
                else { _sfxQ.Add((_t + 0.30f, "stone-swap")); _sfxQ.Add((_t + 0.60f, "crystal-chime")); _sfxQ.Add((_t + 1.0f, "star-gain")); }
            };
            _pano.Gorunum += step => BuildGems(_cycle * 5 + 1, step);
            _pano.Bitti += step =>
            {
                if (step == 5) { _panoAfter = _t + (_pano.Buyuk && Live ? 0f : 0.85f); _panoWait = _panoN; }
                KatKat.Game.GameAnalytics.Log(step == 5 ? "panel_rescue_shown" : "panel_step_shown", ("step", step), ("cycle", _cycle + 1), ("level", _panoN));
            };

            int n = Streak, anim = _info.PanoAnimate;
            _info.PanoAnimate = 0;
            if (anim > 0 && anim == n && n > 0)
            {
                int hedef = 1 + (n - 1) % 5;
                _cycle = (n - 1) / 5; _panoN = n;
                _pano.Canli(CycleKind(_cycle));
                _pano.Goster(hedef - 1);
                _pano.Ilerle(hedef);
            }
            else
            {
                int step = OceanPano.Durum(n, Total, false);
                _cycle = step == 5 ? (n - 1) / 5 : n / 5; _panoN = n;
                _pano.Canli(CycleKind(_cycle));
                _pano.Goster(step);
            }
            KatKat.Game.GameAnalytics.Log("home_view", ("level", _a), ("step", _pano.Adim), ("cycle", _cycle + 1));
            return true;
        }

        /// <summary>Kurtarma sonrası: 850 ms bekle, akvaryum simgesi %108 atış (200 ms), sonra sonraki döngünün boş panosu.</summary>
        private void PanoTick(float dt)
        {
            if (_pano == null) return;
            _pano.AzHareket = !Live;
            _pano.Tick(dt);
            for (int i = _sfxQ.Count - 1; i >= 0; i--) if (_t >= _sfxQ[i].at) { Sfx?.Invoke(_sfxQ[i].name); _sfxQ.RemoveAt(i); }
            if (_panoAfter >= 0f && _t >= _panoAfter)
            {
                _panoAfter = -1f;
                if (_panoWait != Streak) return; // ilerleme değiştiyse iptal
                _aqPulse = 0f;
                if (_panoN < Total)
                {
                    _cycle = _panoN / 5;
                    _pano.Canli(CycleKind(_cycle));
                    _pano.GosterYeni(0);
                    _playGlow = 0.4f; // 2,5 sn'de OYNA parlar
                }
            }
            if (_playGlow > -0.5f && _playBtn)
            {
                _playGlow -= dt;
                if (_playGlow <= 0f)
                {
                    float g = -_playGlow; // 0..1,8 sn: üç atış
                    float sc = 1f + 0.07f * Mathf.Abs(Mathf.Sin(g * Mathf.PI / 0.6f));
                    _playBtn.localScale = new Vector3(sc, sc, 1f);
                    if (Live && (_nextPlayStar -= dt) <= 0f) { _nextPlayStar = 0.12f; Twinkle(_bottom, Inside(_playBtn, 0.05f, 0.95f, 0.1f, 0.9f), UnityEngine.Random.Range(26f, 46f), Color.white); }
                    if (g >= 1.8f) { _playGlow = -1f; _playBtn.localScale = Vector3.one; }
                }
            }
            if (_aqPulse >= 0f && _aqBox)
            {
                _aqPulse += dt;
                float k = Mathf.Clamp01(_aqPulse / 0.2f), sc = 1f + 0.08f * Mathf.Sin(k * Mathf.PI);
                _aqBox.localScale = new Vector3(sc, sc, 1f);
                if (k >= 1f) { _aqPulse = -1f; _aqBox.localScale = Vector3.one; }
            }
        }

        /// <summary>Top grubu: üst çubuk (çentiğe ve iki yana 9 dilim), logo, kalp ve bakiye kapsülleri (tamamı dokunma alanı), ayarlar.</summary>
        private void BuildTop(float spanW, float notch)
        {
            float wide = Mathf.Max(SatinKit.W, spanW + 4f);
            var bar = Pic(_top, "TopBar", "00_home_top_bar", (SatinKit.W - wide) / 2f, -notch - 2f, wide, TopH + notch + 2f);
            if (bar.sprite && bar.sprite.border.sqrMagnitude > 0f) { bar.type = Image.Type.Sliced; bar.pixelsPerUnitMultiplier = bar.sprite.rect.width / SatinKit.W; }

            // 2026-12-28 kullanıcı: "logoyu, kalbi, sb goldu ve ayarlar butonunu ölçülü şekilde biraz küçült": her parça
            // kendi kapsülünün merkezine doğru TopK oranında (yazılar kapsülle birlikte).
            var logoRow = R("logo");
            SatinKit.Logo(_top, Shrink(logoRow, logoRow, TopK));
            bool inf = _info.UnlimitedSeconds > 0;
            bool timer = inf || _info.Hearts < _info.HeartsMax;
            var hr0 = R("hearts");
            var hr = Shrink(hr0, hr0);
            var hearts = Img(_top, hr);
            if (hearts)
            {
                if (!inf && _info.Hearts <= 0) hearts.color = new Color(0.8f, 0.84f, 0.86f, 1f);
                Press(hearts, () => HeartsPressed?.Invoke());
                // Kalp ayrı parça (00_home_hearts içindeki kalbin kesiti, 442×287'de 23,42–226,222): yavaşça büyüyüp küçülür.
                var beat = UiFactory.Image("HeartBeat", _top, S("00_home_heart_pulse"), hearts.color);
                if (beat.sprite)
                {
                    beat.raycastTarget = false;
                    float fx = hr.Wd / 442f, fy = hr.Ht / 287f;
                    Put(beat.rectTransform, hr.X + 23f * fx, hr.Y + 42f * fy, 203f * fx, 180f * fy);
                    _heartBeat = beat.rectTransform;
                }
                else Destroy(beat.gameObject);
            }
            var hc = R("heartCount");
            string lives = inf ? "∞" : Mathf.Clamp(_info.Hearts, 0, 99).ToString();
            if (timer)
            {
                // Dolum süresi: sayı biraz yukarı, altında küçük sayaç (aynı kapsül içinde).
                var top = hc.Copy(-14f); top.Font *= 0.84f;
                SatinKit.Text(_top, Shrink(top, hr0), lives);
                var tm = hc.Copy(36f); tm.Id = "heart_timer"; tm.Font = 34f; tm.Ht = 36f; tm.X = hc.X + hc.Wd / 2f - 60f; tm.Wd = 120f; tm.MaxW = 150f;
                _heartTimer = SatinKit.Text(_top, Shrink(tm, hr0), Clock(inf ? _info.UnlimitedSeconds : _info.HeartSeconds));
            }
            else SatinKit.Text(_top, Shrink(hc, hr0), lives);

            var gr0 = R("gold");
            var gold = Img(_top, Shrink(gr0, gr0));
            if (gold) { Press(gold, () => Shop?.Invoke()); _goldBox = gold.rectTransform; }
            SatinKit.Text(_top, Shrink(R("goldCount"), gr0), _info.Gold.ToString());
            var sr0 = R("settings");
            var gear = Img(_top, Shrink(sr0, sr0));
            if (gear) Press(gear, () => Settings?.Invoke());
        }

        // Logo 0,88; kalp, SB Gold kapsülleri ve ayarlar 0,80 (2026-12-28 kullanıcı: "logonun boyutu iyi … bunları biraz daha küçültelim").
        private const float TopK = 0.88f, TopK2 = 0.80f;

        /// <summary>Satırı <paramref name="g"/> satırının merkezine doğru <see cref="TopK"/> oranında küçültür (yazı boyu dahil).</summary>
        private static SatinKit.Row Shrink(SatinKit.Row r, SatinKit.Row g, float k = TopK2)
        {
            if (r == null || g == null) return r;
            var c = r.Copy();
            float cx = g.X + g.Wd / 2f, cy = g.Y + g.Ht / 2f;
            float mx = r.X + r.Wd / 2f, my = r.Y + r.Ht / 2f;
            c.Wd = r.Wd * k; c.Ht = r.Ht * k;
            c.X = cx + (mx - cx) * k - c.Wd / 2f;
            c.Y = cy + (my - cy) * k - c.Ht / 2f;
            c.Font *= k; c.Stroke *= k; c.MaxW *= k;
            return c;
        }

        /// <summary>Bottom grubu: dalga (iki yana uzar), alt menü zemini (ekran altına ve iki yana 9 dilim), akvaryum, OYNA, bölgeler.</summary>
        private void BuildBottom(float spanW, float below)
        {
            float wide = Mathf.Max(SatinKit.W, spanW + 4f), side = (wide - SatinKit.W) / 2f;
            var waveRow = R("wave");
            var wave = Img(_bottom, waveRow);
            if (wave && side > 0f)
            {
                Strip(_bottom, wave.sprite, new Rect(0f, 0f, 0.001f, 1f), -side, waveRow.Y, side + 1f, waveRow.Ht);
                Strip(_bottom, wave.sprite, new Rect(0.999f, 0f, 0.001f, 1f), SatinKit.W - 1f, waveRow.Y, side + 1f, waveRow.Ht);
            }
            var dr = R("dock");
            var dock = Pic(_bottom, "Dock", "00_home_dock", -side, dr.Y, wide, BottomH + below + 2f);
            if (dock.sprite && dock.sprite.border.sqrMagnitude > 0f) { dock.type = Image.Type.Sliced; dock.pixelsPerUnitMultiplier = dock.sprite.rect.width / SatinKit.W; }

            var aq = Img(_bottom, R("aquarium"));
            if (aq)
            {
                Press(aq, () => { KatKat.Game.GameAnalytics.Log("aquarium_open", ("from", "home")); Aquarium?.Invoke(); });
                // Fanustaki kabarcıklar (ikonun üstünde, yazının altında).
                _aqBox = aq.rectTransform;
                _aqBubbles = UiFactory.Rect("AqBubbles", _bottom);
                _aqBubbles.anchorMin = _aqBubbles.anchorMax = new Vector2(0f, 1f); _aqBubbles.pivot = new Vector2(0f, 1f);
                _aqBubbles.sizeDelta = Vector2.zero; _aqBubbles.anchoredPosition = Vector2.zero;
            }
            var rg = Img(_bottom, R("regions"));
            if (rg) Press(rg, () => Regions?.Invoke());
            var play = Img(_bottom, R("play"));
            _playBtn = play ? play.rectTransform : null;
            if (play) Press(play, () => Play?.Invoke(_a));
            SatinKit.Text(_bottom, R("playText"), "OYNA");
            SatinKit.Text(_bottom, R("playLevel"), Loc.AutoF("Bölüm {0}", _a.ToString()));
            SatinKit.Text(_bottom, R("aquariumText"), "Akvaryum");
            SatinKit.Text(_bottom, R("regionsText"), "Bölgeler");
            AquaBadge();
        }

        /// <summary>Akvaryumda SB Gold alınınca ana sayfa rozeti güncellenir.</summary>
        public override void SetAquaGold(int gold) { _info.AquaGold = gold; AquaBadge(); }

        /// <summary>Akvaryum simgesinin sağ üstünde dönen ışınlı altın külçe ve "+N"; dokununca akvaryum açılır.</summary>
        private void AquaBadge()
        {
            if (_aqGold) Destroy(_aqGold.gameObject);
            _aqGold = _aqRays = _aqIngot = null;
            var ar = R("aquarium");
            if (_info.AquaGold <= 0 || ar == null || !_bottom) return;
            _aqGold = UiFactory.Rect("AqGold", _bottom);
            _aqGold.anchorMin = _aqGold.anchorMax = new Vector2(0f, 1f); _aqGold.pivot = new Vector2(0f, 1f);
            _aqGold.sizeDelta = Vector2.zero; _aqGold.anchoredPosition = Vector2.zero;
            float cx = ar.X + ar.Wd - 62f, cy = ar.Y + 46f;
            _aqGoldAt = new Vector2(cx, cy);
            var rays = UiFactory.Image("Rays", _aqGold, S("ext_gold_rays"), Color.white);
            rays.raycastTarget = false;
            _aqRays = Put(rays.rectTransform, cx - 105f, cy - 105f, 210f, 210f);
            var ing = UiFactory.Image("Ingot", _aqGold, Resources.Load<Sprite>("Shop/ingot"), Color.white);
            ing.preserveAspect = true;
            _aqIngot = Put(ing.rectTransform, cx - 64f, cy - 64f, 128f, 128f);
            _aqIngotHome = _aqIngot.anchoredPosition;
            Press(ing, () => { KatKat.Game.GameAnalytics.Log("aquarium_open", ("from", "home_gold")); Aquarium?.Invoke(); });
            // Kırmızı bildirim hapı: "+N" (fanusun sağ üstünde, külçenin altında).
            float px = cx + 6f, py = cy + 58f, pw = 128f, ph = 64f;
            var pill = UiFactory.Image("Pill", _aqGold, S("ext_badge_red"), Color.white);
            pill.raycastTarget = false;
            if (pill.sprite && pill.sprite.border.sqrMagnitude > 0f) { pill.type = Image.Type.Sliced; pill.pixelsPerUnitMultiplier = 1.9f; }
            Put(pill.rectTransform, px - pw / 2f, py - ph / 2f, pw, ph);
            var tr = R("aquariumText");
            if (tr != null)
            {
                var r = tr.Copy(); r.Id = "aqGoldText"; r.X = px - pw / 2f + 8f; r.Y = py - ph / 2f + 4f; r.Wd = pw - 16f; r.Ht = ph - 10f; r.MaxW = pw - 16f; r.Font = 40f;
                var t = SatinKit.Text(_aqGold, r, "+" + _info.AquaGold);
                if (t) t.raycastTarget = false;
            }
        }

        /// <summary>Ana sayfa üst çubuğunun yüksekliği (1080 tuvalinde).</summary>
        public const float TopBarH = TopH;

        /// <summary>
        /// 2026-12-28 kullanıcı: "bant mağazasının üst katmanını düzelt, anasayfanın üst tasarımını uygula". Ana sayfa üst çubuğu
        /// (çubuk, logo, kalp ve SB Gold kapsülleri, aynı TopK küçültmeleri) bir sayfa kartının tepesine kurulur; ayarlar yerine
        /// solda geri düğmesi, diğer parçalar bir yuva sağa kayar. <paramref name="timer"/> null ise kalp sayısı ortada (dolu).
        /// Dönen sözlük: "bar", "lives", "timer", "balance" (yazıların kutuları, SatinPanel.Items'a eklenebilir).
        /// </summary>
        public static Dictionary<string, RectTransform> TopFor(RectTransform card, string lives, string timer, string gold,
            Action back, Action hearts, Action shop)
        {
            var rows = SatinKit.Csv("00_home", Dir);
            SatinKit.Row Row(string id) => rows.Find(r => r.Id == id);
            var outp = new Dictionary<string, RectTransform>();
            var set = Row("settings");
            float dx = set != null ? set.Wd : 174f;
            SatinKit.Row Sh(SatinKit.Row r) { if (r == null) return null; var c = r.Copy(); c.X += dx; return c; }
            var bar = Pic(card, "TopBar", "00_home_top_bar", 0f, 0f, SatinKit.W, TopH);
            if (bar.sprite && bar.sprite.border.sqrMagnitude > 0f) { bar.type = Image.Type.Sliced; bar.pixelsPerUnitMultiplier = bar.sprite.rect.width / SatinKit.W; }
            bar.raycastTarget = true;
            outp["bar"] = bar.rectTransform;
            var bk = Pic(card, "Back", "04_regions_back", dx / 2f - 62f, TopH / 2f - 57f, 124f, 114f);
            if (bk.sprite) Press(bk, () => back?.Invoke()); else UnityEngine.Object.Destroy(bk.gameObject);
            var logo = Sh(Row("logo"));
            if (logo != null) SatinKit.Logo(card, Shrink(logo, logo, TopK));
            var hr0 = Sh(Row("hearts"));
            var hi = Img(card, Shrink(hr0, hr0));
            if (hi) Press(hi, () => hearts?.Invoke());
            var hc = Sh(Row("heartCount"));
            if (hc != null)
            {
                if (timer != null)
                {
                    var top = hc.Copy(-14f); top.Font *= 0.84f;
                    var lt = SatinKit.Text(card, Shrink(top, hr0), lives);
                    if (lt) outp["lives"] = (RectTransform)lt.transform.parent;
                    var tm = hc.Copy(36f); tm.Id = "heart_timer"; tm.Font = 34f; tm.Ht = 36f; tm.X = hc.X + hc.Wd / 2f - 60f; tm.Wd = 120f; tm.MaxW = 150f;
                    var tt = SatinKit.Text(card, Shrink(tm, hr0), timer);
                    if (tt) outp["timer"] = (RectTransform)tt.transform.parent;
                }
                else
                {
                    var lt = SatinKit.Text(card, Shrink(hc, hr0), lives);
                    if (lt) outp["lives"] = (RectTransform)lt.transform.parent;
                }
            }
            var gr0 = Sh(Row("gold"));
            var gi = Img(card, Shrink(gr0, gr0));
            if (gi) Press(gi, () => shop?.Invoke());
            var gc = Sh(Row("goldCount"));
            if (gc != null) { var g = SatinKit.Text(card, Shrink(gc, gr0), gold); if (g) outp["balance"] = (RectTransform)g.transform.parent; }
            return outp;
        }

        /// <summary>Basılı renk (0,83 0,88 0,94), 70 ms (Okyanus HD varsayılan basılı süre).</summary>
        private static void Press(Image img, Action act)
        {
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var c = b.colors; c.pressedColor = new Color(0.83f, 0.88f, 0.94f); c.disabledColor = Color.white; c.fadeDuration = 0.07f; b.colors = c;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            b.onClick.AddListener(() => act());
        }

        private static string Clock(int sec) { sec = Mathf.Max(0, sec); return sec >= 3600 ? (sec / 3600) + ":" + (sec % 3600 / 60).ToString("00") + ":" + (sec % 60).ToString("00") : (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00"); }

        private void Update()
        {
            if (!Application.isPlaying) return;
            Tick(Time.unscaledDeltaTime);
        }

        private float _bubbleSpan = SatinKit.W;

        /// <summary>Denizden yükselen baloncuk; k0 başlangıç ilerlemesi (açılışta ekran boş görünmesin).</summary>
        private void Bubble(float k0)
        {
            if (!_bubbles || !_bubble) return;
            var b = UiFactory.Image("Bubble", _bubbles, _bubble, Color.white);
            b.raycastTarget = false;
            var rt = b.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            float sz = Mathf.Lerp(18f, 60f, UnityEngine.Random.value * UnityEngine.Random.value);
            rt.sizeDelta = new Vector2(sz, sz);
            float side = (_bubbleSpan - SatinKit.W) / 2f;
            float x0 = UnityEngine.Random.Range(-side + 20f, SatinKit.W + side - 20f), y0 = 1730f, y1 = 230f;
            float ph = UnityEngine.Random.value * 6.28f, amp = 6f + sz * 0.25f, dur = Mathf.Lerp(9f, 6f, sz / 60f) * (1f - k0);
            float peak = Mathf.Lerp(0.6f, 0.95f, sz / 60f);
            _anim.Add(Mathf.Max(0.5f, dur), k =>
            {
                if (!rt) return;
                float q = k0 + k * (1f - k0);
                rt.anchoredPosition = new Vector2(x0 + Mathf.Sin(q * 9f + ph) * amp, -Mathf.Lerp(y0, y1, q));
                float a = Mathf.Min(1f, q / 0.08f) * Mathf.Min(1f, (1f - q) / 0.25f);
                b.color = new Color(1f, 1f, 1f, a * peak);
                if (k >= 1f) Destroy(b.gameObject);
            });
        }

        /// <summary>Akvaryum ikonundaki kabarcık: f = ikon kutusunda oran; su yüzeyine (≈0,31) kadar yükselir.</summary>
        private void AqBubble(Vector2 f)
        {
            if (!_bubble) return;
            var b = UiFactory.Image("AqBubble", _aqBubbles, _bubble, Color.white);
            b.raycastTarget = false;
            var rt = b.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            var c = _aqBox.anchoredPosition; var z = _aqBox.sizeDelta;
            float left = c.x - z.x / 2f, top = -c.y - z.y / 2f;
            float sz = UnityEngine.Random.Range(11f, 22f);
            rt.sizeDelta = new Vector2(sz, sz);
            float x0 = left + z.x * f.x, y0 = top + z.y * f.y, y1 = top + z.y * 0.31f, ph = UnityEngine.Random.value * 6.28f;
            float dur = 0.9f + (y0 - y1) / 120f;
            _anim.Add(dur, k =>
            {
                if (!rt) return;
                rt.anchoredPosition = new Vector2(x0 + Mathf.Sin(k * 10f + ph) * 3f, -Mathf.Lerp(y0, y1, k));
                float a = Mathf.Min(1f, k / 0.15f) * Mathf.Min(1f, (1f - k) / 0.2f);
                float g = k > 0.85f ? 1f + (k - 0.85f) * 2.5f : 1f; // yüzeyde hafif büyüyüp söner
                rt.localScale = new Vector3(g, g, 1f);
                b.color = new Color(1f, 1f, 1f, 0.9f * a);
                if (k >= 1f) Destroy(b.gameObject);
            });
        }

        /// <summary>Parlayan yıldız: belirir, döner, söner (center = grup biriminde sol üst köşeye göre).</summary>
        private void Twinkle(RectTransform parent, Vector2 center, float size, Color c)
        {
            if (!_star || !parent) return;
            var s = UiFactory.Image("Star", parent, _star, c);
            s.raycastTarget = false;
            var rt = s.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = new Vector2(center.x, -center.y);
            float spin = UnityEngine.Random.Range(-90f, 90f), dur = UnityEngine.Random.Range(0.55f, 0.9f);
            _anim.Add(dur, k =>
            {
                if (!rt) return;
                float b = Mathf.Sin(k * Mathf.PI);
                rt.localScale = new Vector3(b, b, 1f);
                rt.localEulerAngles = new Vector3(0f, 0f, spin * k);
                if (k >= 1f) Destroy(s.gameObject);
            });
        }

        /// <summary>Bir kutunun (sol üst sabitli) içinde rastgele nokta, oranlarla.</summary>
        private static Vector2 Inside(RectTransform r, float x0, float x1, float y0, float y1)
        {
            var c = r.anchoredPosition; var z = r.sizeDelta;
            float left = c.x - z.x / 2f, top = -c.y - z.y / 2f;
            return new Vector2(left + z.x * UnityEngine.Random.Range(x0, x1), top + z.y * UnityEngine.Random.Range(y0, y1));
        }

        private void Lively(float dt)
        {
            if (!Live) return;
            // Baloncuklar
            if ((_nextBubble -= dt) <= 0f) { _nextBubble = UnityEngine.Random.Range(0.35f, 0.8f); Bubble(0f); }
            // Akvaryum ikonu: balığın ağzından ve fanus dibinden yükselen küçük kabarcıklar, su yüzünde söner.
            if (_aqBubbles && _aqBox && (_nextAqBubble -= dt) <= 0f)
            {
                _nextAqBubble = UnityEngine.Random.Range(0.22f, 0.5f);
                bool mouth = UnityEngine.Random.value < 0.6f;
                AqBubble(mouth ? new Vector2(0.69f, 0.41f) : new Vector2(UnityEngine.Random.Range(0.38f, 0.72f), 0.54f));
            }
            // Kalp: 1,6 sn'de bir yavaş büyüyüp küçülme
            if (_heartBeat) { float h = 1f + 0.07f * (0.5f - 0.5f * Mathf.Cos(_t * Mathf.PI * 2f / 1.6f)); _heartBeat.localScale = new Vector3(h, h, 1f); }
            // Güncel taş: süzülme ve hafif atış, çevresinde yıldızlar
            if (_gemBox)
            {
                float y = Mathf.Sin(_t * 2.2f) * 6f, g = 1f + 0.025f * Mathf.Sin(_t * 4.4f);
                for (int i = 0; i < _bob.Count; i++) if (_bob[i]) { _bob[i].anchoredPosition = _bobHome[i] + new Vector2(0f, y); _bob[i].localScale = new Vector3(g, g, 1f); }
                if ((_nextGemStar -= dt) <= 0f)
                {
                    _nextGemStar = UnityEngine.Random.Range(0.25f, 0.55f);
                    var p = Inside(_gemBox, 0.05f, 0.95f, 0.05f, 0.95f); p.y -= y;
                    Twinkle(_center, p, UnityEngine.Random.Range(26f, 52f), new Color(1f, 0.97f, 0.9f, 1f));
                }
            }
            // Akvaryum altın rozeti: ışınlar döner, külçe zıplar ve parlar
            if (_aqIngot)
            {
                if (_aqRays) { _aqRays.localEulerAngles = new Vector3(0f, 0f, -_t * 40f); float rk = 1f + 0.08f * Mathf.Sin(_t * 3f); _aqRays.localScale = new Vector3(rk, rk, 1f); }
                float hop = Mathf.Abs(Mathf.Sin(_t * 2.6f));
                _aqIngot.anchoredPosition = _aqIngotHome + new Vector2(0f, hop * 12f);
                _aqIngot.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(_t * 2.6f) * 6f);
                if ((_nextAqStar -= dt) <= 0f)
                {
                    _nextAqStar = UnityEngine.Random.Range(0.25f, 0.55f);
                    Twinkle(_aqGold, _aqGoldAt + new Vector2(UnityEngine.Random.Range(-70f, 70f), UnityEngine.Random.Range(-60f, 40f)), UnityEngine.Random.Range(22f, 40f), Color.white);
                }
            }
            // Altın külçe: üstünde yıldız parıltısı
            if (_goldBox && (_nextGoldStar -= dt) <= 0f)
            {
                _nextGoldStar = UnityEngine.Random.Range(0.4f, 0.9f);
                Twinkle(_top, Inside(_goldBox, 0.1f, 0.42f, 0.24f, 0.68f), UnityEngine.Random.Range(18f, 34f), Color.white);
            }
            // Penguen: hafif sallanma ve göz kırpma (ara ara çift kırpma)
            if (_pet)
            {
                _pet.anchoredPosition = _petHome + new Vector2(0f, Mathf.Sin(_t * 1.7f) * 4f);
                _pet.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(_t * 0.9f) * 1.6f);
                if (_petImg && _petBlink)
                {
                    if (_blinkLeft > 0f) { if ((_blinkLeft -= dt) <= 0f) _petImg.sprite = _petOpen; }
                    else if ((_nextBlink -= dt) <= 0f)
                    {
                        _petImg.sprite = _petBlink; _blinkLeft = 0.13f;
                        _nextBlink = UnityEngine.Random.value < 0.25f ? 0.22f : UnityEngine.Random.Range(2.2f, 4.5f);
                    }
                }
            }
        }

        public override void Tick(float dt)
        {
            _t += dt;
            _anim.Tick(dt);
            PanoTick(dt);
            Lively(dt);
            if (_heartTimer)
            {
                int left = _info.UnlimitedSeconds > 0 ? _info.UnlimitedSeconds - (int)_t : _info.HeartSeconds - (int)_t;
                if (left == _shown) return;
                _shown = left;
                Loc.Set(_heartTimer, Clock(left));
            }
        }
    }
}
