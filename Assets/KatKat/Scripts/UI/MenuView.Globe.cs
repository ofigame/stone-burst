using System.Collections.Generic;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Küre harita (2026-11-28, kullanıcı: "haritamızın görsellerini bunlarla değiştirmeni istiyorum fakat sanki bir küre üzerinde
    /// küreyi çeviriyormuşum gibi olacak. bölüm noktaları sadece yollarda olacak köprülerde olmayacak. köprülerden çizgi
    /// geçmeyecek. yol üzerindeki bölümlerin arasında çizgi çizilecek"; "görsellerde renk farklılıkları var bu nedenle bağlantı
    /// noktalarında yumuşak bir geçiş yapman lazım"; "bir görseli 2 defa kullan art arda"; "görseller arası bağlantı köprüler ile
    /// sağlanacak"; "küre ovalliğini verecek misin? üst kısmada uzay arkaplanı yaparsın").
    /// <para>Kaynak: docs/varliklar/gorseller/harita/yeni (9 gezegen) → tools/globe_map.ps1 → Resources/PremiumV6/globe/g0..g8 +
    /// globe-path.txt (yolun orta çizgisi, yol bölgesi, kenar renkleri). Alttan k. karo: gezegen (k/2) mod 9 (her biri iki kez).
    /// Her karonun yol bölgesinde (köprüler hariç) <see cref="GlobeNodes"/> bölüm, yol boyunca eşit aralıkla; bölüm çizgisi yalnız
    /// aynı karonun bölümleri arasında (köprüden geçmez). Ek yerlerinde renk geçiş bandı; ekran <see cref="GlobeWarp"/> ile küreye
    /// sarılır, ufkun üstünde uzay.</para>
    /// </summary>
    public sealed partial class MenuView
    {
        private const int GlobeNodes = 7;
        private const float GlobeW = 1080f;

        private sealed class GlobePart
        {
            public string Id;
            public Sprite Sprite;
            public float RoadTop, RoadBot; // px üstten
            public Color Top, Bot;
            public Vector2[] Pts;          // karo yerelinde (x merkez 0, y alttan), alttan yukarı
            public float[] Arc;
            public float Len;
        }

        private static GlobePart[] _globe;
        private static float _globeH;
        private static bool _globeTried;

        /// <summary>Küre harita varlıkları yüklü mü (değilse eski şerit/harita).</summary>
        private static bool GlobeOn
        {
            get
            {
                if (_globeTried) return _globe != null;
                _globeTried = true;
                var ta = Res.Load<TextAsset>("PremiumV6/globe/globe-path");
                if (ta == null) return false;
                var lines = ta.text.Split('\n');
                var head = lines[0].Trim().Split(' ');
                int n = int.Parse(head[0]);
                float h = float.Parse(head[1], System.Globalization.CultureInfo.InvariantCulture);
                int step = int.Parse(head[2]);
                var parts = new List<GlobePart>();
                GlobePart cur = null;
                var xs = new List<float>();
                void Close()
                {
                    if (cur == null) return;
                    var pts = new List<Vector2>();
                    // Dosyada yolÜst'ten aşağı; alttan yukarı çevir.
                    for (int i = xs.Count - 1; i >= 0; i--)
                    {
                        float row = cur.RoadTop + i * step;
                        pts.Add(new Vector2((xs[i] - 0.5f) * GlobeW, h - row));
                    }
                    cur.Pts = pts.ToArray();
                    cur.Arc = new float[cur.Pts.Length];
                    for (int i = 1; i < cur.Pts.Length; i++) cur.Arc[i] = cur.Arc[i - 1] + (cur.Pts[i] - cur.Pts[i - 1]).magnitude;
                    cur.Len = cur.Arc[cur.Arc.Length - 1];
                    parts.Add(cur);
                }
                for (int li = 1; li < lines.Length; li++)
                {
                    var s = lines[li].Trim();
                    if (s.Length == 0) continue;
                    if (s[0] == 'P')
                    {
                        Close();
                        var f = s.Split(' ');
                        Color C(int o) => new Color(int.Parse(f[o]) / 255f, int.Parse(f[o + 1]) / 255f, int.Parse(f[o + 2]) / 255f);
                        cur = new GlobePart
                        {
                            Id = f[1], RoadTop = float.Parse(f[2]), RoadBot = float.Parse(f[3]), Top = C(4), Bot = C(7),
                            Sprite = SpecialArt.V6("globe/g" + parts.Count),
                        };
                        xs.Clear();
                        continue;
                    }
                    xs.Add(float.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
                }
                Close();
                if (parts.Count != n || parts.Exists(p => p.Sprite == null || p.Pts.Length < 2)) return false;
                _globe = parts.ToArray();
                _globeH = h;
                return true;
            }
        }

        private static GlobePart GlobeTilePart(int k) => _globe[((k / 2) % _globe.Length + _globe.Length) % _globe.Length];

        private static Vector2 GlobeAt(GlobePart p, float s)
        {
            s = Mathf.Clamp(s, 0f, p.Len);
            int i = 1;
            // İkili arama (yay uzunluğu artan).
            int lo = 1, hi = p.Arc.Length - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (p.Arc[mid] < s) lo = mid + 1; else hi = mid; }
            i = lo;
            float seg = Mathf.Max(1e-4f, p.Arc[i] - p.Arc[i - 1]);
            return Vector2.Lerp(p.Pts[i - 1], p.Pts[i], (s - p.Arc[i - 1]) / seg);
        }

        private static float GlobeNodeArc(GlobePart p, int j) => (j + 0.5f) / GlobeNodes * p.Len;

        private static Vector2 GlobeNodePos(int i)
        {
            int k = i / GlobeNodes, j = i % GlobeNodes;
            var p = GlobeTilePart(k);
            return GlobeAt(p, GlobeNodeArc(p, j)) + new Vector2(0f, k * _globeH);
        }

        /// <summary>Yolun ortası: yol bölgesinde orta çizgi, köprülerde 0 (köprü ortada).</summary>
        private static float GlobeRoadX(float y)
        {
            int k = Mathf.FloorToInt(y / _globeH);
            var p = GlobeTilePart(k);
            float yl = y - k * _globeH;
            if (yl <= p.Pts[0].y || yl >= p.Pts[p.Pts.Length - 1].y) return 0f;
            int lo = 1, hi = p.Pts.Length - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (p.Pts[mid].y < yl) lo = mid + 1; else hi = mid; }
            var a = p.Pts[lo - 1]; var b = p.Pts[lo];
            return Mathf.Lerp(a.x, b.x, (yl - a.y) / Mathf.Max(1e-4f, b.y - a.y));
        }

        /// <summary>Bölge tabelası: bölgenin ilk bölümüyle bir önceki arasının ortası (ilk bölgede ilk bölümün altı).</summary>
        private static float GlobeSignY(int region)
        {
            int i = region * ThemeDefinition.RegionSize;
            if (i <= 0) return GlobeNodePos(0).y - 190f;
            return (GlobeNodePos(i - 1).y + GlobeNodePos(i).y) * 0.5f;
        }

        private static float GlobeHeight(int total) => ((total - 1) / GlobeNodes + 1) * _globeH;

        // ---- Sahne parçaları ----------------------------------------------------------------------------------

        private RectTransform _layerSeam, _signsLayer;
        private readonly Dictionary<int, GameObject> _globeSeams = new Dictionary<int, GameObject>();
        private readonly List<Graphic> _globeGraphics = new List<Graphic>();
        private GlobeRimGraphic _globeRim;

        private sealed class SkyCloud { public RectTransform T; public float X, Y, Speed; }
        private readonly List<SkyCloud> _skyClouds = new List<SkyCloud>();

        private RectTransform _skyImage;

        /// <summary>
        /// 2026-11-28 (kullanıcı: "bulutları hareketli yap. oldukları yerde hafif hareket etsinler"): gökyüzü görseli yerinde çok
        /// yavaş yana salınır ve hafifçe nefes alır (zemin düz mavi olduğu için hareket bulutlarda görünür); azaltılmış harekette durur.
        /// </summary>
        private void TickSkyClouds()
        {
            if (KatKat.UI.Motion.Reduced) return;
            if (_skyImage != null)
            {
                float x = 14f * Mathf.Sin(_clock * 0.21f) + 5f * Mathf.Sin(_clock * 0.53f + 1.3f);
                _skyImage.anchoredPosition = new Vector2(x, 0f);
            }
            foreach (var c in _skyClouds)
            {
                if (c.T == null) continue;
                float ph = c.Speed; // evre
                float dx = 34f * Mathf.Sin(_clock * 0.31f + ph) + 9f * Mathf.Sin(_clock * 0.83f + ph * 1.7f); // 2026-11-28: "birazdaha hareket"
                float dy = 9f * Mathf.Sin(_clock * 0.47f + ph * 0.8f);
                float s = 1f + 0.035f * Mathf.Sin(_clock * 0.39f + ph * 1.3f);
                c.T.anchoredPosition = new Vector2(c.X + dx, c.Y + dy);
                float sx = Mathf.Sign(c.T.localScale.x);
                c.T.localScale = new Vector3(sx * s, s, 1f);
            }
        }
        /// <summary>Küre ayarı: ön nokta görünümün alt dörtte biri, ufuk üstten ~%18 aşağıda.</summary>
        private void GlobeParams()
        {
            var m = _map;
            GlobeWarp.On = GlobeOn && !KatKat.UI.Motion.Reduced;
            // 2026-11-28 (kullanıcı: "alt kısım küre olmayacak üst kısım küre olacak"; "Üstten %15 boşluk ver"): görünümün alt
            // %45'i düz; üstü dikeyde ufka kıvrılır, ufuk görünümün %70'inde (üst kartın altında ~%15 gökyüzü ve bulut bandı).
            GlobeWarp.Yb = ScrollY + m.ViewH * 0.45f;
            GlobeWarp.Dist = 3f;
            GlobeWarp.R = m.ViewH * 0.25f * (GlobeWarp.Dist + 1f) / GlobeWarp.Dist;
        }

        /// <summary>Görünüm alanının arkasına uzay, önüne atmosfer parıltısı (ShowLevels).</summary>
        private void BuildGlobeFrame(RectTransform viewport)
        {
            var space = UiFactory.Image("Space", viewport, GlobeSpace.Sprite, Color.white);
            space.raycastTarget = false;
            UiFactory.Stretch(space.rectTransform, 0, 0, 0, 0);
            space.transform.SetSiblingIndex(0);
            _skyClouds.Clear();
            // 2026-11-28 (kullanıcı: gökyüzü görseli "bunu kullan"): üstte kullanıcının bulutlu gökyüzü görseli (docs/varliklar/gorseller/
            // harita/yeni_gokyuzu.png → PremiumV6/globe/sky); görünümün üstünde, ekran genişliğinde (oranı korunur).
            // Altındaki kodla çizilen açık gradyan yedek. Kodla üretilen bulutlar kaldırıldı.
            // 2026-11-28 (kullanıcı: "ben sana direkt bulut görseli vereyim sen bu görseldeki mavi gökyüzünün rengini al bulutları ekle"):
            // gökyüzü görseli kullanılmıyor; rengi gradyana alındı (GlobeSpace), bulutlar kullanıcının bulut görsellerinden gelecek.
            Sprite skySprite = null;
            if (skySprite != null)
            {
                var holder = UiFactory.Rect("SkyImage", viewport);
                holder.anchorMin = new Vector2(0f, 0.56f); holder.anchorMax = Vector2.one;
                holder.offsetMin = holder.offsetMax = Vector2.zero;
                holder.SetSiblingIndex(1);
                var img = UiFactory.Image("Sky", holder, skySprite, Color.white);
                img.raycastTarget = false;
                var fit = img.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = skySprite.rect.width / skySprite.rect.height;
                img.rectTransform.pivot = new Vector2(0.5f, 0f);
            }
            // 2026-11-28 (kullanıcı: bulut görselleri "C:\Users\Trigon\Desktop\bulut" → docs/varliklar/gorseller/harita/bulut,
            // kırpılmış: PremiumV6/globe/cloud-0..1): gökyüzü bandında beş bulut, haritanın arkasında; her biri yerinde hafifçe
            // salınır, iner-kalkar ve nefes alır (TickSkyClouds).
            var c0 = SpecialArt.V6("globe/cloud-0"); var c1 = SpecialArt.V6("globe/cloud-1");
            if (c0 != null && c1 != null)
            {
                var layer = UiFactory.Rect("SkyClouds", viewport);
                UiFactory.Stretch(layer, 0, 0, 0, 0);
                layer.SetSiblingIndex(1);
                AddSkyCloud(layer, c0, new Vector2(-300f, -410f), 430f, false, 0f);
                AddSkyCloud(layer, c1, new Vector2(330f, -380f), 280f, false, 1.7f);
                AddSkyCloud(layer, c1, new Vector2(400f, -540f), 340f, true, 3.1f);
                AddSkyCloud(layer, c0, new Vector2(-60f, -170f), 240f, true, 4.4f);
                AddSkyCloud(layer, c1, new Vector2(-470f, -70f), 220f, false, 5.6f);
            }            var rimRt = UiFactory.Rect("GlobeRim", viewport);
            UiFactory.Stretch(rimRt, 0, 0, 0, 0);
            rimRt.gameObject.AddComponent<CanvasRenderer>();
            _globeRim = rimRt.gameObject.AddComponent<GlobeRimGraphic>();
            _globeRim.raycastTarget = false;
        }

        private void AddSkyCloud(RectTransform layer, Sprite sp, Vector2 topPos, float w, bool flip, float phase)
        {
            var img = UiFactory.Image("SkyCloud", layer, sp, Color.white);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(w, w * sp.rect.height / sp.rect.width);
            rt.anchoredPosition = topPos;
            if (flip) rt.localScale = new Vector3(-1f, 1f, 1f);
            _skyClouds.Add(new SkyCloud { T = rt, X = topPos.x, Y = topPos.y, Speed = phase });
        }
        /// <summary>Görünen karolar ve ek yerleri (UpdateMap).</summary>
        private void UpdateGlobeTiles(float y0, float y1)
        {
            var m = _map;
            int t0 = Mathf.Max(0, Mathf.FloorToInt(y0 / _globeH)), t1 = Mathf.FloorToInt(y1 / _globeH);
            var keep = new HashSet<int>();
            for (int k = t0; k <= t1; k++)
            {
                if (k * _globeH > m.Height) break;
                keep.Add(k);
                if (!_bgTiles.ContainsKey(k))
                {
                    var part = GlobeTilePart(k);
                    var holder = Layer(_layerBg, "Globe" + k);
                    holder.gameObject.AddComponent<CanvasRenderer>();
                    var g = holder.gameObject.AddComponent<GlobeTileGraphic>();
                    g.raycastTarget = false;
                    var sp = part.Sprite;
                    g.Tex = sp.texture;
                    var r0 = sp.textureRect;
                    float tw = sp.texture.width, th = sp.texture.height;
                    g.Uv = new Rect(r0.x / tw, r0.y / th, r0.width / tw, r0.height / th);
                    g.Y0 = k * _globeH; g.H = _globeH; g.W = GlobeW;
                    _bgTiles[k] = holder.gameObject;
                }
                if (k > 0 && !_globeSeams.ContainsKey(k))
                {
                    // Ek yeri: alttaki görsel üste, üstteki görsel alta ayna gibi uzayıp söner (iki dokulu katman).
                    var holder = Layer(_layerSeam, "Seam" + k);
                    for (int side = 0; side < 2; side++)
                    {
                        bool up = side == 0;
                        var src = GlobeTilePart(up ? k - 1 : k).Sprite;
                        var rt = Layer(holder, up ? "FromBelow" : "FromAbove");
                        rt.gameObject.AddComponent<CanvasRenderer>();
                        var s = rt.gameObject.AddComponent<GlobeSeamGraphic>();
                        s.raycastTarget = false;
                        s.Tex = src.texture;
                        var r0 = src.textureRect;
                        float tw = src.texture.width, th = src.texture.height;
                        s.Uv = new Rect(r0.x / tw, r0.y / th, r0.width / tw, r0.height / th);
                        s.Y = k * _globeH; s.H = _globeH; s.W = GlobeW; s.Up = up;
                    }
                    _globeSeams[k] = holder.gameObject;
                }
            }
            var drop = new List<int>();
            foreach (var kv in _bgTiles) if (!keep.Contains(kv.Key)) drop.Add(kv.Key);
            foreach (var k in drop) { UiFactory.Kill(_bgTiles[k]); _bgTiles.Remove(k); }
            drop.Clear();
            foreach (var kv in _globeSeams) if (!keep.Contains(kv.Key)) drop.Add(kv.Key);
            foreach (var k in drop) { UiFactory.Kill(_globeSeams[k]); _globeSeams.Remove(k); }
        }

        /// <summary>Karonun bölüm çizgisi: karodaki ilk bölümden son bölüme yol orta çizgisi boyunca (köprüye girmez).</summary>
        private GameObject[] BuildGlobeTrail(int k)
        {
            var m = _map;
            int i0 = k * GlobeNodes, i1 = Mathf.Min(m.Total - 1, i0 + GlobeNodes - 1);
            if (i1 <= i0) return new GameObject[0];
            // 2026-11-28 (kullanıcı: "çizgiler çok fazla düzensiz ve yamuk onları kusursuz kıvrımda yapalım"): izlenen orta çizgi
            // yerine bölüm noktalarından geçen Catmull-Rom eğrisi (uçlarda yol yönünde birer yardımcı nokta).
            var nodes = new List<Vector2>();
            for (int i = i0; i <= i1; i++) nodes.Add(GlobeNodePos(i));
            var p = GlobeTilePart(k);
            var off = new Vector2(0f, k * _globeH);
            float a = GlobeNodeArc(p, i0 - k * GlobeNodes), b = GlobeNodeArc(p, i1 - k * GlobeNodes);
            var pre = GlobeAt(p, Mathf.Max(0f, a - p.Len / GlobeNodes)) + off;
            var post = GlobeAt(p, Mathf.Min(p.Len, b + p.Len / GlobeNodes)) + off;
            var pts = new List<Vector2>();
            for (int s = 0; s < nodes.Count - 1; s++)
            {
                var p0 = s == 0 ? pre : nodes[s - 1];
                var p3 = s + 2 < nodes.Count ? nodes[s + 2] : post;
                for (int t = 0; t < 24; t++) pts.Add(CatmullRom(p0, nodes[s], nodes[s + 1], p3, t / 24f));
            }
            pts.Add(nodes[nodes.Count - 1]);
            return RoadSet(pts, i0);
        }

        /// <summary>
        /// 2026-11-28 (kullanıcı: "her alandaki bölüm noktalarını farklı renkte yapalım"): gezegene göre bölüm noktası rengi
        /// (zeminle karşıtlık): tepe turuncu, ada mercan, fener mavi, şehir turkuaz, bulut pembe-mor, çöl gök mavisi, mars camgöbeği,
        /// ay mor, neon altın.
        /// </summary>
        private static readonly Color[] GlobeNodeColors =
        {
            new Color(1f, 0.70f, 0.22f), new Color(1f, 0.50f, 0.42f), new Color(0.22f, 0.52f, 0.95f),
            new Color(0.12f, 0.66f, 0.58f), new Color(0.86f, 0.30f, 0.66f), new Color(0.16f, 0.60f, 0.88f),
            new Color(0.15f, 0.74f, 0.72f), new Color(0.56f, 0.34f, 0.92f), new Color(1f, 0.82f, 0.22f),
        };

        private static Color? GlobeNodeColor(int index)
        {
            if (!GlobeOn) return null;
            int k = index / GlobeNodes;
            return GlobeNodeColors[((k / 2) % _globe.Length + _globe.Length) % _globe.Length % GlobeNodeColors.Length];
        }

        /// <summary>Bükmeyi uygular: karolar, ek yerleri, çizgiler yeniden örülür; düğüm, maskot ve tabelalar yer ve boy alır.</summary>
        private void ApplyGlobeWarp()
        {
            var m = _map;
            if (m == null || !GlobeOn) return;
            GlobeParams();
            foreach (var go in _bgTiles.Values) if (go != null) { var g = go.GetComponent<Graphic>(); if (g != null) g.SetVerticesDirty(); }
            foreach (var go in _globeSeams.Values) if (go != null) foreach (var g in go.GetComponentsInChildren<Graphic>()) g.SetVerticesDirty();
            foreach (var arr in m.Chunks.Values)
                foreach (var go in arr)
                    if (go != null) { var t = go.GetComponent<TrailGraphic>(); if (t != null) t.SetVerticesDirty(); }
            foreach (var kv in m.Nodes) if (kv.Value != null) WarpHolder((RectTransform)kv.Value.transform, NodePos(kv.Key));
            if (_pinHolder != null) WarpHolder(_pinHolder, NodePos(m.Current));
            if (_signsLayer != null)
                foreach (Transform c in _signsLayer)
                {
                    var rt = (RectTransform)c;
                    if (c.name == "EndSign") WarpHolder(rt, new Vector2(0f, EndSignY(m.Total)));
                    else if (c.name.StartsWith("Sign") && int.TryParse(c.name.Substring(4), out int r)) WarpHolder(rt, new Vector2(0f, SignY(r - 1)));
                }
            if (_globeRim != null)
            {
                _globeRim.OffY = -ScrollY + m.Viewport.rect.yMin;
                _globeRim.SetVerticesDirty();
            }
        }

        /// <summary>İçerik katmanı tutucusunu (kök: içerik alt ortası) p noktası küre üstündeki yerine taşır ve ölçekler.</summary>
        private static void WarpHolder(RectTransform holder, Vector2 p)
        {
            if (!GlobeWarp.On) { holder.localScale = Vector3.one; holder.anchoredPosition = Vector2.zero; return; }
            var q = GlobeWarp.Map(p, out float s);
            s = Mathf.Max(0f, s);
            holder.localScale = new Vector3(s, s, 1f);
            holder.anchoredPosition = q - p * s;
        }

        /// <summary>Bulut: konumu ve boyu küreye uyar (TickClouds).</summary>
        private static void WarpCloud(RectTransform t, Vector2 pos, Vector3 scale)
        {
            if (!GlobeWarp.On) { t.anchoredPosition = pos; t.localScale = scale; return; }
            var q = GlobeWarp.Map(pos, out float s);
            t.anchoredPosition = q;
            t.localScale = new Vector3(scale.x * s, scale.y * s, 1f);
        }
    }
}
