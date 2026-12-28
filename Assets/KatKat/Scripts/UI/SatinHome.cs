using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Bant ana sayfası "Saten" (ChatGPT 2026-12-25 paketi; region_01–05.csv, unity_tr.md "Harita hareketi"). Üç katlı saten bant
    /// üzerinde 9 yer: satırlar bölge başından sayılır, tek indeksli satır sağdan sola okunur (1 2 3 / 6 5 4 / 7 8 9). Dikey
    /// sürükleme (16 px eşik) satır kaydırır: 0,4 satır ya da 850 px/sn eşiği, 260 ms ease-out. Bölge sonu geçilince sonraki
    /// bölgenin bantları gelir. Mercan etiket güncel bölümde; tamamlananda tik, kilitlide kilit. Kalp, SB Gold kayıttan.
    /// </summary>
    public sealed class SatinHome : MonoBehaviour
    {
        public struct Info
        {
            public int Current, Total, Gold, Hearts, HeartsMax, HeartSeconds, UnlimitedSeconds;
            public Func<int, bool> IsDone;
            /// <summary>Tür → kurtarılan sayı (null: yakalama, bölge canlısı olduğu gibi).</summary>
            public IDictionary<string, int> Rescued;
            /// <summary>2026-12-28: akvaryumda alınmayı bekleyen SB Gold (ana sayfa akvaryum simgesinde rozet).</summary>
            public int AquaGold;
            /// <summary>2026-12-29 Okyanus panosu: ana sayfa açılınca oynanacak yeni zafer (ardışık ilk geçilen bölüm sayısı N); 0 yok.</summary>
            public int PanoAnimate;
        }

        public Action<int> Play;
        public Action Aquarium, Regions, Settings, HeartsPressed, Shop;

        public const int RegionSize = 100;
        public static readonly string[] RegionNames = { "İlk Kurtarmalar", "Renkli Katmanlar", "Donmuş Şeritler", "Kesik Şeritler", "İki Yön" };

        private static readonly float[][] SlotX = { new[] { 262f, 547f, 834f }, new[] { 239f, 528f, 816f }, new[] { 204f, 451f, 700f } };
        private static readonly float[] SlotY = { 636f, 1030f, 1409f };
        private const float RowStep = 394f;

        private RectTransform _parent, _host, _stage, _slots;
        private Info _info;
        private int _region, _row;
        private float _drag;
        private bool _moving;
        private readonly SatinAnim _anim = new SatinAnim();
        private readonly List<Image> _hearts = new List<Image>();
        private TextMeshProUGUI _heartTimer;
        private float _t;

        public int Region => _region;
        public int RowStart => _row;

        public static SatinHome Create(RectTransform parent, Info info)
        {
            var go = new GameObject("SatinHome", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<SatinHome>();
            h._parent = parent;
            h._info = info;
            UiFactory.Stretch((RectTransform)go.transform);
            int cur = Mathf.Clamp(info.Current, 1, Mathf.Max(1, info.Total));
            h._region = Mathf.Clamp((cur - 1) / RegionSize, 0, RegionNames.Length - 1);
            int rowCur = (cur - 1 - h._region * RegionSize) / 3;
            h._row = Mathf.Clamp(rowCur - 1, 0, h.MaxRow);
            h.Build();
            return h;
        }

        private int RegionFirst => _region * RegionSize + 1;
        private int RegionLast => Mathf.Min(_info.Total, RegionFirst + RegionSize - 1);
        private int MaxRow => Mathf.Max(0, (RegionLast - RegionFirst) / 3 - 2);

        private void Update()
        {
            if (!Application.isPlaying) return;
            Tick(Time.unscaledDeltaTime);
        }

        public void Tick(float dt)
        {
            _t += dt;
            _anim.Tick(dt);
            foreach (var a in _ambient) a(_t);
            if (_heartTimer && _info.HeartSeconds > 0)
            {
                int left = Mathf.Max(0, _info.HeartSeconds - Mathf.FloorToInt(_t));
                _heartTimer.text = (left / 60).ToString("00") + ":" + (left % 60).ToString("00");
            }
        }

        /// <summary>Kalp ve külçe sayısı değişince (kalp kartı, mağaza) çubuğu yeniler.</summary>
        public void Refresh(Info info) { _info = info; _t = 0f; Build(); }

        // ---- Kurulum -----------------------------------------------------------------------------------------------------------------
        private void Build()
        {
            _anim.Clear();
            _ambient.Clear();
            _rollSpin = null;
            _hearts.Clear();
            SatinKit.HomeShadow(_region == 2 || _region == 4 ? 0.58f : 0.48f); // S02: buzlu / açık turkuaz bantlar
            _heartTimer = null;
            if (_host) { _host.gameObject.SetActive(false); Destroy(_host.gameObject); }
            string rid = "r" + (_region + 1);
            var rows = SatinKit.Csv("region_0" + (_region + 1));

            _host = UiFactory.Stretch(UiFactory.Rect("Host", (RectTransform)transform));
            // Oran farkında kenarlar da su: tam ekran zemin (güvenli alanın dışı dahil).
            var bg = UiFactory.Image("Bleed", _host, SatinKit.S(rid + "/water"), Color.white);
            UiFactory.Stretch(bg.rectTransform);
            bg.rectTransform.offsetMin = new Vector2(-300f, -400f);
            bg.rectTransform.offsetMax = new Vector2(300f, 400f);
            bg.raycastTarget = true; // arkadaki menü dokunulmaz
            _stage = SatinKit.Stage(_host, "Satin");

            bool slotsBuilt = false;
            int lifeIdx = 0;
            foreach (var r in rows)
            {
                string id = r.Id;
                if (id.StartsWith("done_") || id.StartsWith("lock_") || id.StartsWith("active_") || id.StartsWith("level_") && id != "level_play")
                {
                    if (!slotsBuilt) { BuildSlots(); slotsBuilt = true; }
                    continue;
                }
                if (r.IsText)
                {
                    switch (id)
                    {
                        case "gold_value": SatinKit.Text(_stage, r, _info.Gold.ToString()); break;
                        case "region": SatinKit.Text(_stage, r, RegionNames[_region]); break;
                        case "level_play": SatinKit.Text(_stage, r, "Bölüm " + Mathf.Max(1, _info.Current)); break;
                        default: SatinKit.Text(_stage, r); break;
                    }
                    continue;
                }
                if (id.StartsWith("life_"))
                {
                    // Kullanıcı 2026-12-25: kalpler eskisi gibi tek simge + sayı (dolarken yanında süre); dokununca kalp kartı (reklam).
                    if (lifeIdx++ > 0) continue;
                    bool inf = _info.UnlimitedSeconds > 0;
                    var li = SatinKit.Img(_stage, r, _info.Hearts > 0 || inf ? "common/life.png" : "common/life_empty.png");
                    SatinKit.Place(li.rectTransform, 356f, 40f, 70f, 63f);
                    _hearts.Add(li);
                    var cnt = new SatinKit.Row { Id = "hearts_value", X = 424f, Y = 29f, Wd = 74f, Ht = 84f, Px = 0.5f, Py = 0.5f, Color = "#005852", Font = 56f };
                    SatinKit.Text(_stage, cnt, inf ? "∞" : _info.Hearts.ToString());
                    if (!inf && _info.Hearts < _info.HeartsMax && _info.HeartSeconds > 0)
                    {
                        var tr = new SatinKit.Row { Id = "heart_timer", X = 494f, Y = 46f, Wd = 140f, Ht = 50f, Px = 0.5f, Py = 0.5f, Color = "#005852", Font = 34f };
                        _heartTimer = SatinKit.Text(_stage, tr, "");
                    }
                    var hit = UiFactory.Image("HeartsHit", _stage, null, new Color(1f, 1f, 1f, 0f));
                    SatinKit.Place(hit.rectTransform, 340f, 14f, 300f, 120f);
                    SatinKit.Tap(hit, () => HeartsPressed?.Invoke());
                    continue;
                }
                if (id.StartsWith("gold_7"))
                {
                    var gi = SatinKit.Img(_stage, r);
                    SatinKit.Button(gi, () => Shop?.Invoke());
                    continue;
                }
                if (id == "underlay_42") continue; // eski yeşil düğmenin kendi gölgesi var
                if (id.StartsWith("play_"))
                {
                    var pb = SatinKit.OldButton(_stage, "map_play_normal", 540f, 1966f, 534f, 222f);
                    // S10: OYNA yüzeyinde 6 sn'de bir hafif ışık.
                    var pbi = pb;
                    _ambient.Add(t => { if (pbi) { float k = Mathf.Repeat(t + 2.3f, 6f); float g = k < 0.8f ? Mathf.Sin(k / 0.8f * Mathf.PI) * 0.12f : 0f; pbi.color = new Color(1f + g, 1f + g, 1f + g, 1f); } });
                    SatinKit.Button(pb, () => Play?.Invoke(_info.Current), Resources.Load<Sprite>("Tape/Map/ui/map_play_pressed"));
                    continue;
                }
                if (id.StartsWith("bowl")) { var ab = SatinKit.OldButton(_stage, "map_aquarium", 143f, 1924f, 166f, 160f); SatinKit.Button(ab, () => Aquarium?.Invoke()); continue; }
                if (id.StartsWith("regions")) { var rb = SatinKit.OldButton(_stage, "map_regions", 945f, 1924f, 166f, 160f); SatinKit.Button(rb, () => Regions?.Invoke()); continue; }
                var img = SatinKit.Img(_stage, r);
                if (id.StartsWith("gear")) SatinKit.Button(img, () => Settings?.Invoke());
                else if (id.StartsWith("play_")) SatinKit.Button(img, () => Play?.Invoke(_info.Current), SatinKit.S("common/play_down"));
                else if (id.StartsWith("bowl")) SatinKit.Button(img, () => Aquarium?.Invoke());
                else if (id.StartsWith("regions")) SatinKit.Button(img, () => Regions?.Invoke());
                else if (id.StartsWith("resident"))
                {
                    // S03: canlı ancak kurtarıldıysa görünür; değilse en çok kurtarılan türle değişir, hiç yoksa gizlenir.
                    string kind = ResidentKind(r.File);
                    if (kind == null) { img.gameObject.SetActive(false); continue; }
                    if (kind != r.File) { img.sprite = SatinKit.S(kind); img.preserveAspect = true; }
                    var rt = img.rectTransform; var home = rt.anchoredPosition;
                    float amp = kind.Contains("whale") ? 7f : 5f, per = kind.Contains("whale") ? 4.6f : 3.8f;
                    _ambient.Add(t => { if (rt && !_hopping) rt.anchoredPosition = home + new Vector2(0f, amp * Mathf.Sin(t / per * Mathf.PI * 2f)); });
                    SatinKit.Tap(img, () => Hop(rt, home));
                }
                else if (id.StartsWith("map_gem"))
                {
                    var rt = img.rectTransform; var home = rt.anchoredPosition;
                    _ambient.Add(t => { if (rt) rt.anchoredPosition = home + new Vector2(0f, 4f * Mathf.Sin((t + 1.1f) / 3.5f * Mathf.PI * 2f)); });
                    float next = 5f;
                    _ambient.Add(t => { if (t >= next) { next = t + 5f + Mathf.Repeat(t * 7.3f, 3f); Gleam(rt); } });
                    SatinKit.Tap(img, () => Gleam(rt));
                }
                else if (id.StartsWith("roll_")) RollSpin(img, r);
                else if (id.StartsWith("r2/glint") || id.StartsWith("glint")) { var g = img; float ph = r.X * 0.01f; _ambient.Add(t => { if (g) g.color = new Color(1f, 1f, 1f, 0.55f + 0.45f * Mathf.Sin(t * 1.3f + ph)); }); }
            }
            if (!slotsBuilt) BuildSlots();
        }

        /// <summary>9 yer: görünen 3 satır (_row, _row+1, _row+2). Satır kaydırma ve dokunuşlar bu katmanda.</summary>
        private void BuildSlots()
        {
            _slots = UiFactory.Rect("Slots", _stage);
            SatinKit.Place(_slots, 0f, 0f, SatinKit.W, SatinKit.H, 0f, 1f);
            var catcher = UiFactory.Image("Catcher", _slots, null, new Color(1f, 1f, 1f, 0f));
            SatinKit.Place(catcher.rectTransform, 0f, 440f, SatinKit.W, 1260f, 0f, 1f);
            catcher.raycastTarget = true;
            var drag = _slots.gameObject.AddComponent<SatinDrag>();
            drag.Delta = d => { if (!_moving) { _drag = Mathf.Clamp(_drag + d, -RowStep, RowStep); Offset(_drag); } };
            drag.End = (sum, vel) => Release(vel);
            FillSlots();
        }

        private RectTransform _slotLayer;

        private void FillSlots()
        {
            if (_slotLayer) { _slotLayer.gameObject.SetActive(false); Destroy(_slotLayer.gameObject); }
            _slotLayer = UiFactory.Rect("Levels", _slots);
            SatinKit.Place(_slotLayer, 0f, 0f, SatinKit.W, SatinKit.H, 0f, 1f);
            // Mercan etiket önce (arka planda), sonra yazılar ve simgeler.
            for (int pass = 0; pass < 2; pass++)
                for (int v = 0; v < 3; v++)
                {
                    int R = _row + v;
                    for (int j = 0; j < 3; j++)
                    {
                        int lv = RegionFirst + R * 3 + j;
                        if (lv > RegionLast) continue;
                        int p = R % 2 == 0 ? j : 2 - j;
                        Slot(pass, lv, SlotX[v][p], SlotY[v]);
                    }
                }
        }

        private void Slot(int pass, int lv, float x, float y)
        {
            bool cur = lv == _info.Current;
            bool done = !cur && (lv < _info.Current || _info.IsDone != null && _info.IsDone(lv)); // güncelden öncekiler açılmış
            if (pass == 0)
            {
                if (cur)
                {
                    var c = UiFactory.Image("Current", _slotLayer, SatinKit.S("common/current"), Color.white);
                    c.raycastTarget = false;
                    SatinKit.Place(c.rectTransform, x - 152f, y - 111f, 305f, 223f, 0.84f, 0.87f);
                    // S10: kalkık uç 3,2 sn'de hafifçe esner (pivot sağ üstte, uç solda).
                    var crt = c.rectTransform;
                    _ambient.Add(t => { if (crt) crt.localEulerAngles = new Vector3(0f, 0f, -1.6f * Mathf.Sin((t + 0.6f) / 3.2f * Mathf.PI * 2f)); });
                }
                return;
            }
            int digits = lv >= 100 ? 3 : lv >= 10 ? 2 : 1;
            float size = cur ? (digits == 1 ? 155f : digits == 2 ? 130f : 96f) : (digits == 1 ? 134f : digits == 2 ? 112f : 85f);
            float ty = cur ? y : y - 27f;
            var row = new SatinKit.Row { Id = "L" + lv, X = x - 122.5f, Y = ty - 100.5f, Wd = 245f, Ht = 201f, Px = 0.5f, Py = 0.5f, Color = "#ffffff", Font = size, Stroke = 3.5f };
            SatinKit.Text(_slotLayer, row, lv.ToString(), null, 0.12f); // S01: bölüm numarası Face Dilate +0,12
            Image icon = null;
            if (done)
            {
                icon = UiFactory.Image("Tick", _slotLayer, SatinKit.S("common/tick"), Color.white);
                SatinKit.Place(icon.rectTransform, x - 30f, y + 32f, 60f, 47f);
            }
            else if (!cur)
            {
                icon = UiFactory.Image("Lock", _slotLayer, SatinKit.S("common/lock"), Color.white);
                SatinKit.Place(icon.rectTransform, x - 26f, y + 30f, 52f, 58f);
            }
            if (icon) icon.raycastTarget = false;
            // Dokunma alanı: açılmış bölüm tekrar oynanır, kilitli titrer.
            var hit = UiFactory.Image("Hit" + lv, _slotLayer, null, new Color(1f, 1f, 1f, 0f));
            SatinKit.Place(hit.rectTransform, x - 122.5f, y - 110f, 245f, 220f);
            int k = lv;
            var lockRt = !done && !cur && icon ? icon.rectTransform : null;
            SatinKit.Tap(hit, () =>
            {
                if (_moving || Mathf.Abs(_drag) > 1f) return;
                if (cur || done) Play?.Invoke(k);
                else if (lockRt) Shake(lockRt);
            });
        }

        // ---- Satır kaydırma ---------------------------------------------------------------------------------------------------------
        private void Offset(float dy)
        {
            if (_rollSpin) _rollSpin.localEulerAngles = new Vector3(0f, 0f, _rollBase - dy / RowStep * 160f); // S08: satır başına ~160°
            if (!_slotLayer) return;
            _slotLayer.anchoredPosition = new Vector2(0f, dy);
            var cg = _slotLayer.GetComponent<CanvasGroup>();
            if (!cg) cg = _slotLayer.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 1f - 0.55f * Mathf.Clamp01(Mathf.Abs(dy) / RowStep);
        }

        private void Release(float vel)
        {
            if (_moving) return;
            int dir = 0;
            if (_drag > RowStep * 0.4f || vel > 850f) dir = 1;      // parmak yukarı: sonraki satırlar
            else if (_drag < -RowStep * 0.4f || vel < -850f) dir = -1;
            if (dir != 0 && !CanStep(dir)) dir = 0;
            float from = _drag, to = dir * RowStep;
            _moving = true;
            _anim.Add(0.26f, k =>
            {
                Offset(Mathf.Lerp(from, to, SatinAnim.EaseOut(k)));
                if (k < 1f) return;
                _drag = 0f;
                _moving = false;
                if (dir != 0) Step(dir);
                else Offset(0f);
            });
        }

        private bool CanStep(int dir)
        {
            if (dir > 0) return _row < MaxRow || (_region + 1 < RegionNames.Length && (_region + 1) * RegionSize + 1 <= _info.Total);
            return _row > 0 || _region > 0;
        }

        private void Step(int dir)
        {
            if (dir > 0 && _row >= MaxRow) { _region++; _row = 0; Build(); return; }
            if (dir < 0 && _row <= 0) { _region--; _row = MaxRow; Build(); return; }
            _row += dir;
            _rollBase -= dir * 160f;
            FillSlots();
            Offset(-dir * RowStep * 0.35f);
            float from = -dir * RowStep * 0.35f;
            _anim.Add(0.18f, k => Offset(Mathf.Lerp(from, 0f, SatinAnim.EaseOut(k))));
        }

        private string ResidentKind(string file)
        {
            if (_info.Rescued == null) return file;
            string k = file.Replace("animals/", "").Replace(".png", "");
            if (k == "puffer") k = "pufferfish";
            if (_info.Rescued.TryGetValue(k, out int n) && n > 0) return file;
            string best = null; int bn = 0;
            foreach (var kv in _info.Rescued) if (kv.Value > bn) { bn = kv.Value; best = kv.Key; }
            return best == null ? null : "animals/" + (best == "pufferfish" ? "puffer" : best) + ".png";
        }

        /// <summary>Test/yakalama: satıra ya da bölgeye doğrudan geç.</summary>
        public void ShowRow(int region, int row)
        {
            _region = Mathf.Clamp(region, 0, RegionNames.Length - 1);
            _row = Mathf.Clamp(row, 0, MaxRow);
            Build();
        }

        // ---- Rulo (S08) ---------------------------------------------------------------------------------------------------------------
        private RectTransform _rollSpin;
        private float _rollBase;
        private bool _hopping;
        private readonly List<Action<float>> _ambient = new List<Action<float>>();

        /// <summary>
        /// Rulonun dış gövdesi sabit; iç halka yüzü eliptik maskede "eliptik dönüş" yapar (S·R·S⁻¹): maske diski elipse
        /// ölçeklenir, içinde döndürücü, onun içinde ters ölçekli rulo görüntüsü. Açı parmak mesafesine bağlı.
        /// </summary>
        private void RollSpin(Image roll, SatinKit.Row r)
        {
            float kx = r.Wd / 328f, ky = r.Ht / 374f;            // roll.png 328×374
            float cx = 222f * kx, cy = 190f * ky, rx = 80f * kx, ry = 160f * ky; // halka yüzü (kaynak pikselde)
            var mask = UiFactory.Image("RingMask", roll.rectTransform, SatinKit.Disc, Color.white);
            mask.raycastTarget = false;
            var mrt = mask.rectTransform;
            mrt.anchorMin = mrt.anchorMax = new Vector2(0f, 1f);
            mrt.pivot = new Vector2(0.5f, 0.5f);
            mrt.sizeDelta = new Vector2(100f, 100f);
            mrt.anchoredPosition = new Vector2(cx, -cy);
            float sx = rx * 2f / 100f, sy = ry * 2f / 100f;
            mrt.localScale = new Vector3(sx, sy, 1f);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var spin = UiFactory.Rect("Spin", mrt);
            spin.anchorMin = spin.anchorMax = spin.pivot = new Vector2(0.5f, 0.5f);
            spin.sizeDelta = Vector2.zero;
            var inner = UiFactory.Image("Ring", spin, roll.sprite, Color.white);
            inner.raycastTarget = false;
            var irt = inner.rectTransform;
            irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
            irt.pivot = new Vector2(cx / r.Wd, 1f - cy / r.Ht);
            irt.sizeDelta = new Vector2(r.Wd, r.Ht);
            irt.anchoredPosition = Vector2.zero;
            irt.localScale = new Vector3(1f / sx, 1f / sy, 1f);
            // Ters ölçek döndürücünün içinde: önce elips→daire, sonra dönüş, sonra daire→elips.
            var unsq = UiFactory.Rect("Unsquash", spin);
            unsq.anchorMin = unsq.anchorMax = unsq.pivot = new Vector2(0.5f, 0.5f);
            irt.SetParent(unsq, false);
            unsq.localScale = Vector3.one;
            _rollSpin = spin;
            spin.localEulerAngles = new Vector3(0f, 0f, _rollBase);
        }

        // ---- Tepkiler (unity_tr.md) ---------------------------------------------------------------------------------------------------
        private void Hop(RectTransform rt, Vector2 home)
        {
            _hopping = true;
            _anim.Add(0.34f, k => { if (rt) rt.anchoredPosition = home + new Vector2(0f, 18f * Mathf.Sin(k * Mathf.PI)); if (k >= 1f) _hopping = false; });
        }

        private void Gleam(RectTransform rt)
        {
            var img = rt.GetComponent<Image>();
            _anim.Add(0.18f, k =>
            {
                if (!rt) return;
                float s = 1f + 0.07f * Mathf.Sin(k * Mathf.PI);
                rt.localScale = new Vector3(s, s, 1f);
                if (img) img.color = Color.Lerp(Color.white, new Color(1.25f, 1.25f, 1.25f, 1f), Mathf.Sin(k * Mathf.PI));
            });
        }

        private void Shake(RectTransform rt)
        {
            var home = rt.anchoredPosition;
            _anim.Add(0.15f, k => { if (rt) rt.anchoredPosition = home + new Vector2(4f * Mathf.Sin(k * Mathf.PI * 4f), 0f); });
        }
    }
}
