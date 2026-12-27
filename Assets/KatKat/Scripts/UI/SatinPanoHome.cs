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
    public sealed class SatinPanoHome : MonoBehaviour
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
        public void SetPosition(float p) { _a = Mathf.Clamp(Mathf.RoundToInt(p), 1, Total); Build(); }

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
            _anim.Clear(); _heartTimer = null; _shown = -1;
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
            SatinKit.Text(_center, R("region"), SatinHome.RegionNames[region]);
            Img(_center, R("glass"));
            Img(_center, R("frame"));
            var tapes = Img(_center, R("tapes"));
            if (tapes) SatinKit.Tap(tapes, () => Play?.Invoke(_a));

            // Canlı: fok onaylı poz (00_home_animal), diğer bölgelerde pet_* oranı korunarak aynı yuvada. Dokununca kısa tepki.
            var slot = R("animal");
            var pet = UiFactory.Image("Animal", _center, region == 0 ? S("00_home_animal") : S("pet_" + Pets[region]), Color.white);
            pet.preserveAspect = true;
            Put(pet.rectTransform, slot.X, slot.Y, slot.Wd, slot.Ht);
            var prt = pet.rectTransform;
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
            bool all = AllCleared;
            int first = Mathf.Clamp(_a - 2, 1, Mathf.Max(1, Total - 4));
            float[] xs = { 89.5f, 198f, 314.5f, 434f, 541f };
            var num0 = R("num0"); var num2 = R("num2");
            for (int i = 0; i < 5; i++)
            {
                int n = first + i;
                if (n > Total) break;
                bool active = n == _a && !all, done = !active && (n < _a || all || (_info.IsDone != null && _info.IsDone(n)));
                float x = xs[i];
                if (active && i == 0) x = 82f;
                if (active && i == 4) x = 547f;
                float side = active ? 121f : done ? 90f : 88f;
                var gem = Pic(_center, "Gem" + n, active ? "gem_active" : done ? "gem_done" : "gem_locked", (x - side / 2f) * K, (active ? 820f : 835f) * K, side * K, side * K);
                float mw = active ? 28f : done ? 25f : 40f, my = active ? 910f : done ? 903f : 879f;
                Pic(_center, "Mark" + n, active ? "mark_play" : done ? "mark_tick" : "mark_lock", (x - mw / 2f) * K, (my - mw / 2f) * K, mw * K, mw * K);
                if (!active && !done) continue; // kilitli: yalnız kilit, sayı yok, dokunulmaz
                var nr = (active ? num2 : num0).Copy();
                float nw = active ? 62f : 47f;
                nr.Id = "num" + i; nr.X = (x - nw / 2f) * K; nr.Wd = nw * K; nr.MaxW = side * 0.73f * K;
                SatinKit.Text(_center, nr, n.ToString());
                int lv = n;
                SatinKit.Tap(gem, () => Play?.Invoke(lv));
            }
        }

        /// <summary>Top grubu: üst çubuk (çentiğe ve iki yana 9 dilim), logo, kalp ve bakiye kapsülleri (tamamı dokunma alanı), ayarlar.</summary>
        private void BuildTop(float spanW, float notch)
        {
            float wide = Mathf.Max(SatinKit.W, spanW + 4f);
            var bar = Pic(_top, "TopBar", "00_home_top_bar", (SatinKit.W - wide) / 2f, -notch - 2f, wide, TopH + notch + 2f);
            if (bar.sprite && bar.sprite.border.sqrMagnitude > 0f) { bar.type = Image.Type.Sliced; bar.pixelsPerUnitMultiplier = bar.sprite.rect.width / SatinKit.W; }

            SatinKit.Logo(_top, R("logo"));
            bool inf = _info.UnlimitedSeconds > 0;
            bool timer = inf || _info.Hearts < _info.HeartsMax;
            var hearts = Img(_top, R("hearts"));
            if (hearts)
            {
                if (!inf && _info.Hearts <= 0) hearts.color = new Color(0.8f, 0.84f, 0.86f, 1f);
                Press(hearts, () => HeartsPressed?.Invoke());
            }
            var hc = R("heartCount");
            string lives = inf ? "∞" : Mathf.Clamp(_info.Hearts, 0, 99).ToString();
            if (timer)
            {
                // Dolum süresi: sayı biraz yukarı, altında küçük sayaç (aynı kapsül içinde).
                var top = hc.Copy(-14f); top.Font *= 0.84f;
                SatinKit.Text(_top, top, lives);
                var tm = hc.Copy(36f); tm.Id = "heart_timer"; tm.Font = 34f; tm.Ht = 36f; tm.X = hc.X + hc.Wd / 2f - 60f; tm.Wd = 120f; tm.MaxW = 150f;
                _heartTimer = SatinKit.Text(_top, tm, Clock(inf ? _info.UnlimitedSeconds : _info.HeartSeconds));
            }
            else SatinKit.Text(_top, hc, lives);

            var gold = Img(_top, R("gold"));
            if (gold) Press(gold, () => Shop?.Invoke());
            SatinKit.Text(_top, R("goldCount"), _info.Gold.ToString());
            var gear = Img(_top, R("settings"));
            if (gear) Press(gear, () => Settings?.Invoke());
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
            if (aq) Press(aq, () => Aquarium?.Invoke());
            var rg = Img(_bottom, R("regions"));
            if (rg) Press(rg, () => Regions?.Invoke());
            var play = Img(_bottom, R("play"));
            if (play) Press(play, () => Play?.Invoke(_a));
            SatinKit.Text(_bottom, R("playText"), "OYNA");
            SatinKit.Text(_bottom, R("playLevel"), Loc.AutoF("Bölüm {0}", _a.ToString()));
            SatinKit.Text(_bottom, R("aquariumText"), "Akvaryum");
            SatinKit.Text(_bottom, R("regionsText"), "Bölgeler");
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

        public void Tick(float dt)
        {
            _t += dt;
            _anim.Tick(dt);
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
