using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Saten akvaryum (ChatGPT 2026-12-25, aquarium.csv + catalog.csv; unity_tr.md "Akvaryum"). Cam, su, kum ve bitkiler tek dekor;
    /// canlılar, kabarcıklar, kristal, yüzer saten, tünel ve yatak bağımsız. En çok 5 canlı vitrinde (en çok kurtarılandan); ilk
    /// penguenle yüzer saten, ilk palyaço balığıyla tünel, ilk fokla yatak, ilk taşlı kurtarmada kristal açılır. Koleksiyon şeridi
    /// 4 portre/sayfa, keşfedilmemiş tür gölgeli. Portreye dokununca tür vitrine gelir. Canlılar 4–8 sn hafif eğriyle dolaşır,
    /// dokununca türüne özgü kısa tepki (300–650 ms).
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

        public Action Close;

        private RectTransform _stage, _tankLayer, _strip;
        private IDictionary<string, int> _counts;
        private bool _gem;
        private int _page;
        private readonly SatinAnim _anim = new SatinAnim();
        private readonly List<Swimmer> _swim = new List<Swimmer>();
        private Dictionary<string, SatinKit.Row> _cat;
        private List<SatinKit.Row> _rows;
        private float _t;

        private sealed class Swimmer { public string Kind; public RectTransform Rt; public Vector2 Home; public float Phase, Period, Face = 1f; public bool Busy; }

        /// <summary>S04: fok yatağında, samur sırtüstü, penguen su çizgisinde: yön değiştirmez.</summary>
        private static bool Fixed(string k) => k == "seal" || k == "otter" || k == "penguin";

        public static SatinAquarium Create(RectTransform parent, IDictionary<string, int> counts, bool stoneRescued)
        {
            var go = new GameObject("SatinAquarium", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            UiFactory.Stretch((RectTransform)go.transform);
            go.transform.SetAsLastSibling();
            var a = go.AddComponent<SatinAquarium>();
            a._counts = counts;
            a._gem = stoneRescued;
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
                if (!s.Rt || s.Busy) continue;
                float a = (_t + s.Phase) / s.Period * Mathf.PI * 2f;
                bool fx = Fixed(s.Kind);
                float ax = fx ? 8f : 22f;
                s.Rt.anchoredPosition = s.Home + new Vector2(Mathf.Sin(a) * ax, Mathf.Sin(a * 2f) * (fx ? 4f : 9f));
                if (!fx)
                {
                    // S04: yüzdüğü yöne döner; ani flipX yerine 0,3 sn'lik yumuşak geçiş.
                    float want = Mathf.Cos(a) >= 0f ? 1f : -1f;
                    s.Face = Mathf.MoveTowards(s.Face, want, dt / 0.15f);
                    s.Rt.localScale = new Vector3(Mathf.Abs(s.Face) < 0.08f ? 0.08f * Mathf.Sign(want) : s.Face, 1f, 1f);
                }
            }
        }

        private void Build()
        {
            var host = (RectTransform)transform;
            var bleed = UiFactory.Image("Bleed", host, SatinKit.S("r1/water"), Color.white);
            UiFactory.Stretch(bleed.rectTransform);
            bleed.rectTransform.offsetMin = new Vector2(-300f, -400f);
            bleed.rectTransform.offsetMax = new Vector2(300f, 400f);
            bleed.raycastTarget = true;
            _stage = SatinKit.Stage(host, "Satin");
            SatinKit.HomeShadow(0.48f);
            _rows = SatinKit.Csv("aquarium");
            _cat = SatinKit.Catalog("aquarium.csv");

            int total = 0, kinds = 0;
            foreach (var k in Kinds) { int n = N(k); total += n; if (n > 0) kinds++; }

            PickShown();
            _tankLayer = _stage;
            foreach (var r in _rows)
            {
                string id = r.Id;
                // Canlılar kendi katmanında (tünel palyaço balığının, yatak fokun önünde); gizli türler katalog katmanında.
                foreach (var k in _shown)
                    if (!_spawned.Contains(k) && _cat.TryGetValue("animals/" + File(k) + ".png", out var cr) && cr.Layer <= r.Layer && !Placed(k)) Spawn(k);
                if (r.File.StartsWith("animals/"))
                {
                    foreach (var k in _shown) if (!_spawned.Contains(k) && "animals/" + File(k) + ".png" == r.File) Spawn(k);
                    continue;
                }
                if (id.StartsWith("tank/portrait_") || id.StartsWith("species_") || id.StartsWith("count_") || id == "page") continue;
                if (id.StartsWith("tank/float") && N("penguin") <= 0) continue;
                if (id.StartsWith("tank/tunnel") && N("clownfish") <= 0) continue;
                if (id.StartsWith("tank/bed") && N("seal") <= 0) continue;
                if (id.StartsWith("jewel") && !_gem) continue;
                if (r.IsText)
                {
                    switch (id)
                    {
                        case "summary": SatinKit.Text(_stage, r, total > 0 ? $"{total} canlı kurtarıldı  ·  {kinds}/{Kinds.Length} tür" : "Bölümleri geçip canlıları kurtar"); break;
                        case "gold_value": SatinKit.Text(_stage, r, GoldText ?? "0"); break;
                        case "more": var m = SatinKit.Text(_stage, r); SatinKit.Tap(m, () => { _page = (_page + 1) % Pages; Strip(); }); break;
                        case "return": BackLabel(r); break;
                        default: SatinKit.Text(_stage, r); break;
                    }
                    continue;
                }
                if (id.StartsWith("life_"))
                {
                    if (id[5] != '0') continue; // tek kalp + sayı (ana sayfayla aynı)
                    var li = SatinKit.Img(_stage, r, HeartsNow > 0 ? "common/life.png" : "common/life_empty.png");
                    SatinKit.Place(li.rectTransform, 356f, 40f, 70f, 63f);
                    SatinKit.Text(_stage, new SatinKit.Row { Id = "hearts_value", X = 424f, Y = 29f, Wd = 74f, Ht = 84f, Px = 0.5f, Py = 0.5f, Color = "#005852", Font = 56f }, HeartsNow.ToString());
                    continue;
                }
                var img = SatinKit.Img(_stage, r);
                if (id.StartsWith("back")) SatinKit.Button(img, () => Close?.Invoke());
                else if (id.StartsWith("gear")) SatinKit.Button(img, () => Close?.Invoke());
                else if (id.StartsWith("jewel")) { var rt = img.rectTransform; SatinKit.Tap(img, () => Pop(rt, 1.07f, 0.18f)); }
                else if (id.StartsWith("tank/bubble")) { var rt = img.rectTransform; var home = rt.anchoredPosition; float ph = r.X * 0.01f; _anim.Add(9999f, k => { if (rt) rt.anchoredPosition = home + new Vector2(Mathf.Sin(_t * 1.3f + ph) * 6f, Mathf.Repeat(_t * 26f + ph * 40f, 60f)); }); }
            }
            Strip();
        }

        /// <summary>S07: "Haritaya dön" — 46×36 px, 7 px kalın ok + 16 px boşluk + yazı, tek grup olarak ortada.</summary>
        private void BackLabel(SatinKit.Row r)
        {
            var t = SatinKit.Text(_stage, r, "Haritaya dön");
            t.ForceMeshUpdate();
            float tw = t.preferredWidth, total = 46f + 16f + tw;
            float cx = r.X + r.Wd / 2f, cy = r.Y + r.Ht / 2f - 2f, left = cx - total / 2f;
            foreach (Transform ch in t.transform.parent) ((RectTransform)ch).anchoredPosition += new Vector2((46f + 16f) / 2f, 0f);
            var arrow = UiFactory.Rect("Arrow", _stage);
            SatinKit.Place(arrow, left, cy - 18f, 46f, 36f);
            for (int pass = 0; pass < 2; pass++) // gölge sonra beyaz
            {
                var col = pass == 0 ? new Color(0f, 0.243f, 0.282f, 0.31f) : Color.white;
                var g = UiFactory.Rect(pass == 0 ? "Shadow" : "Ink", arrow);
                UiFactory.Stretch(g);
                g.anchoredPosition = pass == 0 ? new Vector2(0f, -5f) : Vector2.zero;
                Seg(g, new Vector2(4f, 18f), new Vector2(44f, 18f), col);
                Seg(g, new Vector2(4f, 18f), new Vector2(20f, 3f), col);
                Seg(g, new Vector2(4f, 18f), new Vector2(20f, 33f), col);
            }
        }

        private static void Seg(RectTransform parent, Vector2 a, Vector2 b, Color col)
        {
            var im = UiFactory.Image("Seg", parent, null, col);
            im.raycastTarget = false;
            var rt = im.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            var d = b - a;
            rt.sizeDelta = new Vector2(d.magnitude + 3.5f, 7f);
            rt.anchoredPosition = new Vector2(a.x - 1.75f, -a.y);
            rt.localEulerAngles = new Vector3(0f, 0f, -Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        /// <summary>Üst çubuk verisi (kalp, külçe) yaratırken verilir.</summary>
        public static string GoldText;
        public static int HeartsNow = 3;
        private static bool LifeFull(string id) { int i = id.Length > 5 && char.IsDigit(id[5]) ? id[5] - '0' : 0; return i < HeartsNow; }

        // ---- Vitrin -------------------------------------------------------------------------------------------------------------------
        private readonly List<string> _shown = new List<string>();

        private readonly HashSet<string> _spawned = new HashSet<string>();

        private void PickShown()
        {
            var list = new List<string>(Kinds);
            list.RemoveAll(k => N(k) <= 0);
            list.Sort((a, b) => N(b).CompareTo(N(a)));
            _shown.Clear();
            for (int i = 0; i < list.Count && _shown.Count < 5; i++) _shown.Add(list[i]);
        }

        private bool Placed(string kind)
        {
            string f = "animals/" + File(kind) + ".png";
            foreach (var r in _rows) if (r.File == f) return true;
            return false;
        }

        private void Spawn(string kind)
        {
            string file = "animals/" + File(kind) + ".png";
            SatinKit.Row r = null;
            foreach (var row in _rows) if (row.File == file) { r = row; break; }
            if (r == null && !_cat.TryGetValue(file, out r)) return;
            _spawned.Add(kind);
            // İki tür aynı alternatif yere düşmesin: gizli türler sırayla kaydırılır.
            var img = UiFactory.Image(kind, _tankLayer, SatinKit.S(file), Color.white);
            SatinKit.Place(img.rectTransform, r);
            var s = new Swimmer { Kind = kind, Rt = img.rectTransform, Phase = _swim.Count * 1.7f, Period = 4f + (_swim.Count * 1.3f % 4f) };
            // S04: yüz merkezleri arasında en az 150 px (hareket genliği dahil ~190 px); tank içinde kalacak şekilde kaydır.
            var pos = img.rectTransform.anchoredPosition;
            for (int tries = 0; tries < 8; tries++)
            {
                bool hit = false;
                foreach (var o in _swim) if (Vector2.Distance(Center(o.Rt, o.Home), Center(img.rectTransform, pos)) < 190f) { hit = true; break; }
                if (!hit) break;
                pos += new Vector2(tries % 2 == 0 ? 150f : -260f, -110f);
                pos.x = Mathf.Clamp(pos.x, 160f, 920f); pos.y = Mathf.Clamp(pos.y, -1420f, -480f);
            }
            img.rectTransform.anchoredPosition = pos;
            s.Home = img.rectTransform.anchoredPosition;
            _swim.Add(s);
            SatinKit.Tap(img, () => React(s));
        }

        private static Vector2 Center(RectTransform rt, Vector2 at) => at + new Vector2((0.5f - rt.pivot.x) * rt.sizeDelta.x, (0.5f - rt.pivot.y) * rt.sizeDelta.y);

        private void React(Swimmer s)
        {
            if (s.Busy || !s.Rt) return;
            s.Busy = true;
            var rt = s.Rt; var home = rt.anchoredPosition; var sc = rt.localScale;
            Action<float> f;
            float dur = 0.45f;
            switch (s.Kind)
            {
                case "pufferfish": dur = 0.6f; f = k => { float g = 1f + 0.18f * Mathf.Sin(k * Mathf.PI); rt.localScale = new Vector3(sc.x * g, g, 1f); }; break;
                case "dolphin": dur = 0.65f; f = k => rt.anchoredPosition = home + new Vector2(60f * k - 30f, 60f * Mathf.Sin(k * Mathf.PI)); break;
                case "seahorse": f = k => rt.localEulerAngles = new Vector3(0f, 0f, 360f * SatinAnim.EaseOut(k)); break;
                case "clownfish": dur = 0.6f; f = k => { var im = rt.GetComponent<Image>(); if (im) im.color = new Color(1f, 1f, 1f, 1f - Mathf.Sin(k * Mathf.PI) * 0.85f); }; break;
                case "manta": dur = 0.65f; f = k => rt.anchoredPosition = home + new Vector2(80f * Mathf.Sin(k * Mathf.PI), 0f); break;
                case "axolotl": case "octopus": f = k => { float g = 1f + 0.08f * Mathf.Sin(k * Mathf.PI * 2f); rt.localScale = new Vector3(sc.x * g, 2f - g, 1f); }; break;
                case "otter": f = k => rt.localEulerAngles = new Vector3(0f, 0f, 10f * Mathf.Sin(k * Mathf.PI * 3f) * (1f - k)); break;
                case "turtle": dur = 0.55f; f = k => rt.anchoredPosition = home + new Vector2(-40f * Mathf.Sin(k * Mathf.PI), 0f); break;
                case "penguin": f = k => rt.anchoredPosition = home + new Vector2(0f, 16f * Mathf.Sin(k * Mathf.PI)); break;
                default: f = k => rt.anchoredPosition = home + new Vector2(0f, 18f * Mathf.Sin(k * Mathf.PI)); break;
            }
            Bubbles(home);
            _anim.Add(dur, k =>
            {
                if (!rt) return;
                f(k);
                if (k >= 1f) { rt.localEulerAngles = Vector3.zero; rt.localScale = sc; var im = rt.GetComponent<Image>(); if (im) im.color = Color.white; s.Busy = false; }
            });
        }

        private void Bubbles(Vector2 at)
        {
            var sp = SatinKit.S("tank/bubble");
            for (int i = 0; i < 4; i++)
            {
                var b = UiFactory.Image("Bubble", _tankLayer, sp, Color.white);
                b.raycastTarget = false;
                var rt = b.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                float sz = 16f + i * 9f;
                rt.sizeDelta = new Vector2(sz, sz);
                var from = at + new Vector2((i - 1.5f) * 24f, 40f);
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

        private void Pop(RectTransform rt, float amp, float dur)
        {
            _anim.Add(dur, k => { if (rt) { float s = 1f + (amp - 1f) * Mathf.Sin(k * Mathf.PI); rt.localScale = new Vector3(s, s, 1f); } });
        }

        // ---- Koleksiyon şeridi ------------------------------------------------------------------------------------------------------
        private List<string> Order()
        {
            var l = new List<string>(Kinds);
            l.Sort((a, b) => (N(b) > 0).CompareTo(N(a) > 0) != 0 ? (N(b) > 0).CompareTo(N(a) > 0) : Array.IndexOf(Kinds, a).CompareTo(Array.IndexOf(Kinds, b)));
            return l;
        }

        private int Pages => (Kinds.Length + 3) / 4;

        private void Strip()
        {
            if (_strip) { _strip.gameObject.SetActive(false); Destroy(_strip.gameObject); }
            _strip = UiFactory.Rect("Strip", _stage);
            SatinKit.Place(_strip, 0f, 0f, SatinKit.W, SatinKit.H, 0f, 1f);
            // 2026-12-25 (kullanıcı: "alt kart parmakla sağa sola sürüklendiğinde kaysın"): kart alanında yatay sürükleme sayfa değiştirir;
            // portrelerden başlayan sürükleme de şeride çıkar (Tap yalnız tıklamayı yakalar).
            var zone = UiFactory.Image("SwipeZone", _strip, null, new Color(1f, 1f, 1f, 0f));
            zone.raycastTarget = true;
            SatinKit.Place(zone.rectTransform, 20f, 1740f, 1040f, 380f);
            var sw = _strip.gameObject.AddComponent<StripSwipe>();
            sw.Strip = _strip;
            sw.Turn = dir => Turn(dir);
            var order = Order();
            var portraits = new List<SatinKit.Row>(); var names = new List<SatinKit.Row>(); var counts = new List<SatinKit.Row>(); SatinKit.Row page = null;
            foreach (var r in _rows)
            {
                if (r.Id.StartsWith("tank/portrait_")) portraits.Add(r);
                else if (r.Id.StartsWith("species_")) names.Add(r);
                else if (r.Id.StartsWith("count_")) counts.Add(r);
                else if (r.Id == "page") page = r;
            }
            for (int i = 0; i < 4; i++)
            {
                int idx = _page * 4 + i;
                if (idx >= order.Count || i >= portraits.Count) break;
                string k = order[idx]; int n = N(k);
                var p = SatinKit.Img(_strip, portraits[i], "tank/portrait_" + File(k) + ".png");
                if (n <= 0) p.color = new Color(0.2f, 0.3f, 0.32f, 0.55f);
                string kk = k;
                SatinKit.Tap(p, () => Feature(kk));
                if (i < names.Count) SatinKit.Text(_strip, names[i], n > 0 ? TapeStage.KindName(k) : "???");
                if (i < counts.Count) SatinKit.Text(_strip, counts[i], n > 0 ? "×" + n : "");
            }
            // S06: aktif 20 px #00AE98, pasif 14 px #A1DCD5, merkezler arası 30 px, grup merkezi (540,2066).
            for (int i = 0; i < Pages; i++)
            {
                bool on = i == _page;
                float d = on ? 20f : 14f, cx = 540f + (i - (Pages - 1) / 2f) * 30f;
                var dot = UiFactory.Image("Dot" + i, _strip, SatinKit.Disc, SatinKit.Hex(on ? "#00AE98" : "#A1DCD5"));
                SatinKit.Place(dot.rectTransform, cx - d / 2f, 2066f - d / 2f, d, d);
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

        /// <summary>Portre: tür vitrinde değilse en eski canlının yerine 200 ms geçişle gelir.</summary>
        private void Feature(string kind)
        {
            if (N(kind) <= 0) return;
            foreach (var s in _swim) if (s.Kind == kind) { React(s); return; }
            if (_swim.Count >= 5)
            {
                var old = _swim[0];
                _swim.RemoveAt(0);
                var im = old.Rt ? old.Rt.GetComponent<Image>() : null;
                _anim.Add(0.2f, k => { if (im) im.color = new Color(1f, 1f, 1f, 1f - k); if (k >= 1f && old.Rt) Destroy(old.Rt.gameObject); });
            }
            Spawn(kind);
            var nw = _swim[_swim.Count - 1];
            var ni = nw.Rt.GetComponent<Image>();
            _anim.Add(0.2f, k => { if (ni) ni.color = new Color(1f, 1f, 1f, k); });
        }
    }
}
