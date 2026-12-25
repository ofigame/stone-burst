using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Bant ana sayfası "Kurtarma Panosu" (ChatGPT 2026-12-25, StoneBurst_Kurtarma_Panosu_Katmanli; kurulum_tr.md, ana_sayfa.csv,
    /// bolgeler.csv). Yapımcı onayı: küre değil pano. Ortada bantlı pano içinde bölgenin canlısı, altında beşli bölüm taşları.
    /// Tam ekran: sahne ölçeği = genişlik / 1080; üst grup (163) güvenli alanın üstüne, alt grup (300) altına yaslı; zeminleri
    /// çentiğe, ekran altına ve iki yana uzar. Pano aradaki pencereye sığacak kadar orantılı küçülür (k = (m − 240) / 1100 ≤ 1).
    /// Kilitli bölümde sayı yok, yalnız kilit (kullanıcı kararı).
    /// </summary>
    public sealed class SatinPanoHome : MonoBehaviour
    {
        public const string Dir = "Tape/SatinPano/";

        public Action<int> Play;
        public Action Aquarium, Regions, Settings, HeartsPressed, Shop;

        private SatinHome.Info _info;
        private RectTransform _stage, _board;
        private TextMeshProUGUI _heartTimer;
        private CanvasGroup _fade;
        private float _t;
        private int _a;
        private readonly SatinAnim _anim = new SatinAnim();

        private const float TopH = 163f, BottomH = 300f, BottomOver = 50f;
        private float _vis = SatinKit.H, _e; // _e: sütun dışında kalan yan pay (tablet), sahne biriminde
        private float BottomY => _vis - BottomH;
        private float B(float y) => y - 2040f + BottomY; // ana_sayfa.csv alt satırı → sahne

        // bolgeler.csv: canlı, x, y, w, h, zemin, gök (bölge başına 100 bölüm).
        private static readonly (string pet, float x, float y, float w, float h, string ground, string sky)[] Themes =
        {
            ("seal", 359f, 270f, 362f, 362f, "r1_ground", "pano_sky"),
            ("otter", 336f, 311f, 409f, 274f, "r2_ground", "r2_sky"),
            ("puffin", 414f, 270f, 261f, 340f, "r3_ground", "r3_sky"),
            ("axolotl", 345f, 282f, 398f, 308f, "r4_ground", "r4_sky"),
            ("whale", 366f, 289f, 357f, 310f, "r5_ground", "r5_sky"),
        };

        private int Total => Mathf.Max(1, _info.Total);
        private bool Done(int k) => k < _a || (_info.IsDone != null && _info.IsDone(k));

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

        private static Image Sliced(Transform parent, string name, string file, float x, float y, float w, float h)
        {
            var img = Pic(parent, name, file, x, y, w, h);
            img.type = Image.Type.Sliced;
            img.fillCenter = true;
            return img;
        }

        private static SatinKit.Row Row(string id, float x, float y, float w, float h, float font, string color) =>
            new SatinKit.Row { Id = id, X = x, Y = y, Wd = w, Ht = h, Px = 0.5f, Py = 0.5f, Font = font, Color = color };

        private void Build()
        {
            foreach (Transform c in transform) Destroy(c.gameObject);
            _anim.Clear(); _heartTimer = null;
            SatinKit.HomeShadow(0.48f);
            var root = (RectTransform)transform;
            _stage = SatinKit.Stage(root, "Pano", false, 2340f);
            var r = root.rect;
            _vis = SatinKit.H; _e = 0f;
            if (r.width > 1f && r.height > 1f)
            {
                float s = r.width / SatinKit.W;
                _stage.localScale = new Vector3(s, s, 1f);
                _vis = r.height / s;
                _e = Mathf.Max(0f, (SatinKit.ScreenWidthIn(root) - r.width) / 2f / s);
            }
            float f = (SatinKit.W + 2f * _e) / SatinKit.W;
            int region = Mathf.Clamp((_a - 1) / SatinHome.RegionSize, 0, Themes.Length - 1);
            var th = Themes[region];

            // Zemin: kar (pencere boyu, en az 2160) ve gök (üstte çentiğe uzar; alt 758 px yumuşak geçiş korunur).
            Pic(_stage, "Snow", th.ground, -_e, TopH, 1080f * f, Mathf.Max(2160f * f, BottomY - TopH + 200f));
            var sky = Sliced(_stage, "Sky", th.sky, -_e, -700f, 1080f * f, 700f + TopH + 680f + 758f * (f - 1f));
            sky.pixelsPerUnitMultiplier = 1f / f; // geniş ekranda dağlar orantılı büyür, yatay gerilmez

            BuildBoard(th);

            // Tam ekran üst zemin (bar: alt köşeler yuvarlak, beyaz yay korunur) ve alt menü zemini.
            Sliced(_stage, "TopFill", "bar", -_e, -700f, 1080f + 2f * _e, 700f + TopH);
            Sliced(_stage, "BottomFill", "dock", -300f - _e, BottomY - BottomOver, 1680f + 2f * _e, BottomH + BottomOver + 700f);
            BuildTop(region);
            BuildBottom();

            if (!SatinPanel.ReducedMotion && !Motion.Reduced)
            {
                _fade = _stage.gameObject.AddComponent<CanvasGroup>();
                _fade.alpha = 0f;
                _anim.Add(0.2f, k => { if (_fade) _fade.alpha = k; });
            }
        }

        private void BuildBoard((string pet, float x, float y, float w, float h, string ground, string sky) th)
        {
            float m = Mathf.Max(1f, BottomY - TopH);
            float k = Mathf.Clamp((m - 240f) / 1100f, 0.1f, 1f);
            _board = UiFactory.Rect("Board", _stage);
            _board.anchorMin = _board.anchorMax = _board.pivot = new Vector2(0f, 1f);
            _board.sizeDelta = new Vector2(1080f, 1100f);
            _board.localScale = new Vector3(k, k, 1f);
            _board.anchoredPosition = new Vector2((1080f - 1080f * k) / 2f, -(TopH + 200f + (m - 200f - 1100f * k) / 2f));

            Pic(_board, "Shadow", "contact", 105f, 738f, 870f, 175f);
            var tray = Pic(_board, "Tray", "ivory", 110f, 0f, 860f, 860f);
            Pic(_board, "BandLeft", "band_left", 193f, 248f, 223f, 498f);
            Pic(_board, "BandBottom", "band_bottom", 298f, 528f, 552f, 224f);
            Pic(_board, "BandRight", "band_right", 673f, 120f, 218f, 552f);
            Pic(_board, "BandTop", "band_top", 223f, 79f, 562f, 229f);
            Pic(_board, "Animal", th.pet, th.x, th.y, th.w, th.h);
            SatinKit.Tap(tray, () => Play?.Invoke(_a));

            int first = Mathf.Clamp(_a - 2, 1, Mathf.Max(1, Total - 4));
            for (int j = 0; j < 5; j++)
            {
                int no = first + j;
                if (no > Total) break;
                bool cur = no == _a, done = !cur && Done(no), locked = !cur && !done;
                float cx = 136f + 202f * j, h = cur ? 186f : 148f;
                var gem = Pic(_board, "Gem" + no, cur ? "gem_active" : done ? "gem_done" : "gem_locked", cx - h / 2f, 1000f - h / 2f, h, h);
                if (locked)
                {
                    Pic(_board, "Lock" + no, "mark_lock", cx - 30f, 970f, 60f, 60f);
                    continue;
                }
                float fs = (cur ? 76f : 61f) * (no >= 100 ? 0.78f : 1f);
                SatinKit.Text(_board, Row("num_" + j, cx - 74f, cur ? 942f : 942f, 148f, 90f, fs, "#FFFFFF"), no.ToString(), null, 0.12f);
                Pic(_board, "Mark" + no, cur ? "mark_play" : "mark_tick", cx - 16f, 984f + Mathf.Round(h / 4f), 32f, 32f);
                int lv = no;
                SatinKit.Tap(gem, () => Play?.Invoke(lv));
            }
        }

        private void BuildTop(int region)
        {
            SatinKit.Logo(_stage, Row("logo", 37f, 23f, 205f, 132f, 0f, null));
            bool inf = _info.UnlimitedSeconds > 0;
            bool timer = inf || _info.Hearts < _info.HeartsMax;
            Sliced(_stage, "LivesPill", "pill", 305f, 21f, 263f, 138f);
            var life = Pic(_stage, "Heart", "life_heart", 269f, 29f, 128f, 116f);
            if (!inf && _info.Hearts <= 0) life.color = new Color(0.75f, 0.8f, 0.8f, 1f);
            string lives = inf ? "∞" : _info.Hearts.ToString();
            if (timer)
            {
                SatinKit.Text(_stage, Row("lives", 392f, 30f, 137f, 62f, 49f, "#00524F"), lives);
                _heartTimer = SatinKit.Text(_stage, Row("heart_timer", 392f, 88f, 137f, 40f, 29f, "#00524F"), "");
            }
            else SatinKit.Text(_stage, Row("lives", 392f, 33f, 137f, 105f, 72f, "#00524F"), lives);
            var hh = UiFactory.Image("HeartsHit", _stage, null, new Color(1f, 1f, 1f, 0f));
            Put(hh.rectTransform, 269f, 21f, 299f, 138f);
            SatinKit.Tap(hh, () => HeartsPressed?.Invoke());

            Sliced(_stage, "WalletPill", "pill", 620f, 21f, 302f, 138f);
            Pic(_stage, "Ingot", "sb_gold", 570f, 20f, 144f, 134f);
            var bal = SatinKit.Text(_stage, Row("balance", 706f, 33f, 192f, 105f, 72f, "#00524F"), _info.Gold.ToString());
            if (bal) { bal.enableAutoSizing = true; bal.fontSizeMin = 32f; bal.fontSizeMax = 72f; }
            var gh = UiFactory.Image("GoldHit", _stage, null, new Color(1f, 1f, 1f, 0f));
            Put(gh.rectTransform, 570f, 20f, 352f, 140f);
            SatinKit.Tap(gh, () => Shop?.Invoke());

            var gear = Pic(_stage, "Gear", "gear", 960f, 43f, 90f, 90f);
            SatinKit.Button(gear, () => Settings?.Invoke());

            Pic(_stage, "Plaque", "plaque", 195f, 220f, 690f, 148f);
            Pic(_stage, "Beacon", "beacon", 244f, 238f, 112f, 112f);
            SatinKit.Text(_stage, Row("region", 354f, 255f, 480f, 78f, 50f, "#00524F"), SatinHome.RegionNames[region]);
        }

        private void BuildBottom()
        {
            Pic(_stage, "CtaShadow", "underlay", 155f, B(2098f), 767f, 242f);
            var play = Pic(_stage, "Play", "map_play_normal", 273f, B(2056f), 534f, 212f);
            SatinKit.Button(play, () => Play?.Invoke(_a), S("map_play_pressed"));
            SatinKit.Text(_stage, Row("play", 315f, B(2052f), 450f, 150f, 96f, "#FFFFFF"), "OYNA");
            SatinKit.Text(_stage, Row("play_label", 335f, B(2168f), 410f, 69f, 44f, "#FFFFFF"), "Bölüm " + _a);
            var aq = Pic(_stage, "Aquarium", "map_aquarium", 62f, B(2042f), 164f, 158f);
            SatinKit.Button(aq, () => Aquarium?.Invoke());
            var rg = Pic(_stage, "Regions", "map_regions", 855f, B(2042f), 164f, 158f);
            SatinKit.Button(rg, () => Regions?.Invoke());
            SatinKit.Text(_stage, Row("aquarium", 9f, B(2204f), 270f, 64f, 41f, "#00524F"), "Akvaryum");
            SatinKit.Text(_stage, Row("regions", 805f, B(2204f), 265f, 64f, 41f, "#00524F"), "Bölgeler");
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
                string s = Clock(left);
                foreach (var t in _heartTimer.transform.parent.GetComponentsInChildren<TextMeshProUGUI>()) t.text = s;
            }
        }
    }
}
