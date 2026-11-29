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
            public int Index;                                  // gezegen sırası (gökyüzü paleti)
            public Dictionary<char, List<Vector2>> Life;       // w su halkası, f kelebek, s ışıltı (0..1 uv, sol alt köken)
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
                            Sprite = SpecialArt.V6("globe/g" + parts.Count), Index = parts.Count,
                            Life = MapMotion.GlobePoints("g" + parts.Count),
                        };
                        // Uzay gezegenlerinde yıldızlı zemin su sayılmasın: halka yok.
                        if (cur.Id == "mars" || cur.Id == "ay" || cur.Id == "neon") cur.Life['w'].Clear();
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

        /// <summary>2026-11-29 (kullanıcı: "aynı haritaları art arda 10 tane yapalım"): her gezegen art arda bu kadar karo.</summary>
        private const int GlobeRepeat = 10;

        /// <summary>
        /// 2026-11-29 (kullanıcı: "yeşillik-köy-balıkçı-şehir-bulut-uzay-kızıl gezegen-ay bu sırayla olsun"; çöl: "Şehirden sonra"):
        /// gezegen sırası (dosya sırası g0..g8: tepe, ada, fener, şehir, bulut, çöl, mars, ay, neon).
        /// </summary>
        private static readonly int[] GlobeOrder = { 0, 2, 1, 3, 5, 4, 8, 6, 7 };

        private static GlobePart GlobeTilePart(int k)
        {
            int n = GlobeOrder.Length;
            return _globe[GlobeOrder[((k / GlobeRepeat) % n + n) % n]];
        }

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

        private RectTransform _skyImage, _skyCloudLayer;

        /// <summary>
        /// 2026-11-28 (kullanıcı: "bulutları hareketli yap. oldukları yerde hafif hareket etsinler"): gökyüzü görseli yerinde çok
        /// yavaş yana salınır ve hafifçe nefes alır (zemin düz mavi olduğu için hareket bulutlarda görünür); azaltılmış harekette durur.
        /// </summary>
        private void TickSkyClouds()
        {
            if (KatKat.UI.Motion.Reduced) return;
            TickGlobeLife(_clock);
            TickSkyPalette();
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
                float dy = 6f + 6f * Mathf.Sin(_clock * 0.47f + ph * 0.8f); // yalnız yukarı salınır, ufka inmez
                float s = 1f + 0.035f * Mathf.Sin(_clock * 0.39f + ph * 1.3f);
                // Y: ufuk çizgisinin üstünde (görünüm üstünden ufuk = görünümün %30'u).
                float hz = _map != null ? _map.ViewH * 0.30f : 576f;
                c.T.anchoredPosition = new Vector2(c.X + dx, c.Y - hz + dy);
                float sx = Mathf.Sign(c.T.localScale.x);
                c.T.localScale = new Vector3(sx * s, s, 1f);
            }
        }
        /// <summary>Küre ayarı: ön nokta görünümün alt dörtte biri, ufuk üstten ~%18 aşağıda.</summary>
        private void GlobeParams()
        {
            var m = _map;
            GlobeWarp.On = GlobeOn && !KatKat.UI.Motion.Reduced;
            GlobeWarp.ScreenHalf = GlobeW * 0.5f + _mapSide; // tablette yanlara (FitPageToFullWidth)
            // 2026-11-28 (kullanıcı: "alt kısım küre olmayacak üst kısım küre olacak"; "Üstten %15 boşluk ver"): görünümün alt
            // %45'i düz; üstü dikeyde ufka kıvrılır, ufuk görünümün %70'inde (üst kartın altında ~%15 gökyüzü ve bulut bandı).
            GlobeWarp.Yb = ScrollY + m.ViewH * 0.45f;
            GlobeWarp.Dist = 3f;
            GlobeWarp.R = m.ViewH * 0.25f * (GlobeWarp.Dist + 1f) / GlobeWarp.Dist;
        }

        /// <summary>Görünüm alanının arkasına uzay, önüne atmosfer parıltısı (ShowLevels).</summary>
        private void BuildGlobeFrame(RectTransform viewport)
        {
            // 2026-11-29: gökyüzü tam ekran sayfa zemininde (MenuView._bg, çentik dahil); görünüm alanı saydam, arkasından görünür.
            _skyClouds.Clear();
            BuildSkyExtras(viewport);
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
                // 2026-11-29 (kullanıcı: "bulutlar kısmen haritaya denk gelsin ve üzerinde olsun" → "haritanın içine alma birleşme noktasında azıcık üstüne koy"): bulutlar haritanın önünde; alttakiler
                // kenarları ufuk çizgisinin ~20 birim üstüne biner, haritanın içine girmez (Y: ufkun üstünde, bulut merkezi).
                var layer = UiFactory.Rect("SkyClouds", viewport);
                UiFactory.Stretch(layer, 0, 0, 0, 0);
                _skyCloudLayer = layer;
                // 2026-11-29 (kullanıcı: "bulutları ufuk çizgisinin yukarısına alalım. ufuk çizgisini kapatmasın ve ufuk çizgisinde olan
                // ortadaki bulutu kaldıralım"): Y artık bulutun ALT kenarının ufuktan yüksekliği; salınımda bile ufka değmez.
                AddSkyCloud(layer, c0, new Vector2(-330f, 20f), 400f, false, 0f);
                AddSkyCloud(layer, c1, new Vector2(350f, 20f), 290f, false, 1.7f);
                AddSkyCloud(layer, c0, new Vector2(-40f, 165f), 230f, true, 4.4f);
                AddSkyCloud(layer, c1, new Vector2(-470f, 362f), 220f, false, 5.6f);
            }            var rimRt = UiFactory.Rect("GlobeRim", viewport);
            UiFactory.Stretch(rimRt, 0, 0, 0, 0);
            rimRt.gameObject.AddComponent<CanvasRenderer>();
            _globeRim = rimRt.gameObject.AddComponent<GlobeRimGraphic>();
            _globeRim.raycastTarget = false;
            if (_skyCloudLayer != null) _skyCloudLayer.SetAsLastSibling(); // bulutlar haritanın ve ufuk parıltısının önünde
        }

        private void AddSkyCloud(RectTransform layer, Sprite sp, Vector2 topPos, float w, bool flip, float phase)
        {
            var img = UiFactory.Image("SkyCloud", layer, sp, Color.white);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0f); // alt kenardan (ufka göre)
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
                    // 2026-11-29 (kullanıcı: "harita görsellerindeki su alanlarına hareket ekleyelim bir önceki haritadaki gibi"): su
                    // dalgalanır ve parlar, yaprak salınır (MapMotion maskesi, tools/map_motion_masks.ps1 -Globe).
                    var mot = MapMotion.For(sp, "PremiumV6/globe/");
                    if (mot != null) g.material = mot;
                    _bgTiles[k] = holder.gameObject;
                    BuildGlobeLife(k, part);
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
            foreach (var k in drop)
            {
                UiFactory.Kill(_bgTiles[k]); _bgTiles.Remove(k);
                if (_globeLife.TryGetValue(k, out var life)) { foreach (var it in life) if (it.T != null) UiFactory.Kill(it.T.gameObject); _globeLife.Remove(k); }
            }
            drop.Clear();
            foreach (var kv in _globeSeams) if (!keep.Contains(kv.Key)) drop.Add(kv.Key);
            foreach (var k in drop) { UiFactory.Kill(_globeSeams[k]); _globeSeams.Remove(k); }
        }

        // ---- Canlılık: kelebek, su halkası, kristal/kaya ışıltısı (2026-11-29, kullanıcı: "kelebekleri ve kaya taşlara ışıltı
        // ekleyelim"). Konumlar karonun 0..1 uv'sinde; her kare küre bükmesiyle yerleşir (GlobeWarp), ufukta söner. ----

        /// <summary>
        /// Gökyüzü ufuktaki gezegenin paletini alır (GlobeSpace.Pals); iki gezegen arasındaki ek yerine yaklaşırken üst gezegenin
        /// gökyüzü üstte yumuşakça belirir (sayfa zemini _bg + _bgFade). Bulutlar uzayda kaybolur, gün batımında renk alır.
        /// </summary>
        private void TickSkyPalette()
        {
            if (_map == null || !GlobeOn || _bg == null) return;
            float yH = GlobeWarp.Yb + GlobeWarp.R * GlobeWarp.Limb;
            int k = Mathf.FloorToInt(yH / _globeH);
            float f = yH / _globeH - k;
            int pa = GlobeTilePart(k).Index, pb = GlobeTilePart(k + 1).Index;
            _skyPal = pa;
            float t = pa == pb ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((f - 0.55f) / 0.45f));
            var sa = GlobeSpace.Sky(pa);
            if (_bg.sprite != sa) { _bg.sprite = sa; _bg.enabled = true; _bgFit.aspectRatio = sa.rect.width / sa.rect.height; }
            if (_bgFade != null)
            {
                bool on = t > 0.005f;
                _bgFade.enabled = on;
                if (on)
                {
                    var sb = GlobeSpace.Sky(pb);
                    if (_bgFade.sprite != sb) { _bgFade.sprite = sb; _bgFade.GetComponent<AspectRatioFitter>().aspectRatio = sb.rect.width / sb.rect.height; }
                    _bgFade.color = new Color(1f, 1f, 1f, t);
                }
            }
            var A = GlobeSpace.Pals[pa]; var B = GlobeSpace.Pals[pb];
            float cl = Mathf.Lerp(A.Clouds, B.Clouds, t);
            var tint = Color.Lerp(A.CloudTint, B.CloudTint, t); tint.a = cl;
            if (_globeRim != null)
            {
                // Ufuk parıltısı gökyüzünün ufuk renginde; gündüz hafif açık, uzayda sönük.
                var low = Color.Lerp(A.Low, B.Low, t);
                float day = Mathf.Lerp(A.Stars > 1f ? 0f : 1f, B.Stars > 1f ? 0f : 1f, t);
                var glow = Color.Lerp(low, Color.white, 0.25f * day);
                glow.a = Mathf.Lerp(0.3f, 0.55f, day);
                if (_globeRim.Glow != glow) { _globeRim.Glow = glow; _globeRim.SetVerticesDirty(); }
            }
            foreach (var c in _skyClouds)
            {
                if (c.T == null) continue;
                var img = c.T.GetComponent<Image>();
                if (img != null) img.color = tint;
            }
            // 2026-11-29 (kullanıcı: "bulutlu gökyüzü olan yerlerde gezegen olmasın"): az da olsa bulut varsa (Kristal Çöl 0,6)
            // gezegen ve büyük yıldız yok; yalnız bulutsuz göklerde (bulut < 0,25'te belirmeye başlar).
            TickSkyExtras(Mathf.Clamp01(1f - cl / 0.25f), Color.Lerp(A.Sun, B.Sun, t));
        }

        // ---- 2026-11-29 (kullanıcı: "bulut olmayan gökyüzlerinde büyük yıldızlar olsun yıldızlar parlayıp sönsün. hareket eden
        // gezegenlerde koyalım bulut olmayanlara"): bulutsuz gökyüzlerinde (Kızıl Gezegen, Kristal Ay, Neon) ufkun üstünde parlayıp
        // sönen büyük yıldızlar ve yavaşça yana süzülen uzak gezegenler. Görünürlük bulut yoğunluğunun tersi; gezegen geçişinde
        // yumuşakça belirir. Azaltılmış harekette sabit. ----

        private sealed class SkyThing { public Image I; public float X, Y, Size, Phase, Speed; public bool Planet; }
        private readonly List<SkyThing> _skyThings = new List<SkyThing>();
        private RectTransform _skyExtras;

        private void BuildSkyExtras(RectTransform viewport)
        {
            _skyThings.Clear();
            _skyExtras = UiFactory.Rect("SkyExtras", viewport);
            UiFactory.Stretch(_skyExtras, 0, 0, 0, 0);
            _skyExtras.SetSiblingIndex(0); // haritanın ve bulutların arkasında
            var rnd = new System.Random(7177);
            // Gezegenler: (tür, x, ufuktan yükseklik, boy, hız px/sn).
            AddSkyThing(GlobeSpace.Planet(1), -120f, 175f, 250f, 0.6f, 7f, true);
            AddSkyThing(GlobeSpace.Planet(0), 330f, 95f, 120f, 2.1f, -5f, true);
            AddSkyThing(GlobeSpace.Planet(2), -420f, 250f, 64f, 4.0f, 9f, true);
            for (int i = 0; i < 16; i++)
            {
                float x = -520f + 1040f * (float)rnd.NextDouble();
                float y = 40f + 500f * (float)rnd.NextDouble();
                float s = 28f + 40f * (float)rnd.NextDouble();
                AddSkyThing(GlobeSpace.BigStar, x, y, s, (float)rnd.NextDouble() * 6.28f, 0.7f + 1.3f * (float)rnd.NextDouble(), false);
            }
        }

        private void AddSkyThing(Sprite sp, float x, float y, float size, float phase, float speed, bool planet)
        {
            var img = UiFactory.Image(planet ? "SkyPlanet" : "SkyStar", _skyExtras, sp, new Color(1f, 1f, 1f, 0f));
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(size, size * sp.rect.height / sp.rect.width);
            _skyThings.Add(new SkyThing { I = img, X = x, Y = y, Size = size, Phase = phase, Speed = speed, Planet = planet });
        }

        private void TickSkyExtras(float vis, Color tint)
        {
            if (_skyExtras == null) return;
            bool on = vis > 0.01f;
            if (_skyExtras.gameObject.activeSelf != on) _skyExtras.gameObject.SetActive(on);
            if (!on) return;
            bool still = KatKat.UI.Motion.Reduced;
            float hz = _map != null ? _map.ViewH * 0.30f : 576f;
            float tm = _clock;
            foreach (var s in _skyThings)
            {
                if (s.I == null) continue;
                var rt = s.I.rectTransform;
                if (s.Planet)
                {
                    // Yana çok yavaş süzülür; ekranın bir ucundan çıkınca öbür uçtan girer, hafifçe iner-kalkar.
                    const float span = 1400f;
                    float x = still ? s.X : Mathf.Repeat(s.X + s.Speed * tm + span * 0.5f, span) - span * 0.5f;
                    float y = s.Y + (still ? 0f : 6f * Mathf.Sin(tm * 0.25f + s.Phase));
                    rt.anchoredPosition = new Vector2(x, y - hz);
                    if (!still) rt.localEulerAngles = new Vector3(0f, 0f, 3f * Mathf.Sin(tm * 0.11f + s.Phase));
                    s.I.color = new Color(1f, 1f, 1f, 0.95f * vis);
                }
                else
                {
                    // Parlayıp söner: çoğu zaman sönük, ara ara parlak; parlarken büyür ve hafifçe döner.
                    float w = still ? 0.5f : Mathf.Pow(0.5f + 0.5f * Mathf.Sin(tm * s.Speed + s.Phase), 3f);
                    rt.anchoredPosition = new Vector2(s.X, s.Y - hz);
                    float k = 0.7f + 0.55f * w;
                    rt.localScale = new Vector3(k, k, 1f);
                    if (!still) rt.localEulerAngles = new Vector3(0f, 0f, 12f * Mathf.Sin(tm * 0.3f + s.Phase));
                    var c = Color.Lerp(Color.white, tint, 0.35f);
                    c.a = vis * (0.3f + 0.7f * w);
                    s.I.color = c;
                }
            }
        }

        private int _globeSeg = -1;
        /// <summary>Son gösterilen gökyüzü paleti (mağaza zemini de bunu kullanır).</summary>
        private static int _skyPal;
        private static readonly string[] PlanetNames = { "Yeşil Tepe", "Kayalı Ada", "Fenerli Bahçe", "Küre Şehir", "Bulut Adası", "Kristal Çöl", "Kızıl Gezegen", "Kristal Ay", "Neon Gezegen" };

        /// <summary>
        /// 2026-11-29 (kullanıcı: "üst çubukta haritanın isimlerinide güncelleyelim"): ekranın ortasındaki gezegen kesiti (aynı gezegenin
        /// art arda GlobeRepeat karosu): sıra, ad (9 dil, strings.txt planet.N) ve bölüm aralığı.
        /// </summary>
        private bool GlobeHeader(out string name, out int seg, out int first, out int last)
        {
            name = null; seg = first = last = 0;
            if (!GlobeOn || _map == null || _globeSeg < 0) return false;
            seg = _globeSeg;
            int idx = GlobeTilePart(seg * GlobeRepeat).Index;
            name = Loc.T("planet." + idx, PlanetNames[idx % PlanetNames.Length]);
            first = seg * GlobeRepeat * GlobeNodes + 1;
            last = Mathf.Min(_map.Total, (seg + 1) * GlobeRepeat * GlobeNodes);
            return true;
        }

        /// <summary>Ekranın ortasındaki gezegen kesiti değişince başlık kartı yenilenir (UpdateMap).</summary>
        private void UpdateGlobeHeader()
        {
            if (!GlobeOn || _map == null) return;
            float mid = ScrollY + _map.ViewH * 0.5f;
            int seg = Mathf.Max(0, Mathf.FloorToInt(mid / _globeH) / GlobeRepeat);
            if (seg == _globeSeg) return;
            _globeSeg = seg;
            SetHeaderRegion(Mathf.Max(0, _map.HeaderRegion));
        }

        private sealed class LifeItem
        {
            public int Kind;            // 0 kelebek, 1 halka, 2 ışıltı, 3 lamba ışığı
            public RectTransform T;
            public Image A, B;          // kelebek kanatları / halka / ışıltı + parıltı / huzme + hale
            public bool Small;
            public int K, From, To;
            public float Phase, Speed;
            public Vector2 At;
            public List<Vector2> Pts;
        }

        private readonly Dictionary<int, List<LifeItem>> _globeLife = new Dictionary<int, List<LifeItem>>();
        private RectTransform _layerLife;
        private static readonly Color[] LifeFlyColors = { new Color(1f, 0.78f, 0.25f), new Color(0.55f, 0.8f, 1f), new Color(1f, 0.6f, 0.82f) };

        private void BuildGlobeLife(int k, GlobePart part)
        {
            if (_layerLife == null || part.Life == null) return;
            var list = new List<LifeItem>();
            var rng = new System.Random(k * 7919 + 31);
            // 2026-11-29 (kullanıcı: "sokak lambalarına fenerdeki gibi ışık saçma koyalım"): lamba camından dışa yayılan, yavaşça
            // dönen ışık huzmeleri ve sıcak hale; hafifçe titrer. Azaltılmış harekette sabit yanar.
            if (part.Life.TryGetValue('l', out var lamps))
                foreach (var at in lamps)
                {
                    var root = UiFactory.Rect("Lamba", _layerLife);
                    root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
                    root.sizeDelta = Vector2.one;
                    var halo = UiFactory.Image("Hale", root, View.FxKit.Glow, new Color(1f, 0.85f, 0.45f, 0f));
                    halo.raycastTarget = false;
                    var rays = UiFactory.Image("Huzme", root, GlobeSpace.LampRays, new Color(1f, 0.9f, 0.6f, 0f));
                    rays.raycastTarget = false;
                    list.Add(new LifeItem { Kind = 3, T = root, A = rays, B = halo, K = k, At = at,
                        Phase = (float)rng.NextDouble() * 6f, Speed = (rng.Next(2) == 0 ? 1f : -1f) * (6f + 4f * (float)rng.NextDouble()) });
                }
            if (KatKat.UI.Motion.Reduced) { _globeLife[k] = list; return; }
            var flowers = part.Life['f'];
            if (flowers.Count >= 2)
                for (int i = 0; i < 2; i++)
                {
                    var root = UiFactory.Rect("Kelebek", _layerLife);
                    root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
                    root.sizeDelta = Vector2.one;
                    var col = LifeFlyColors[(k + i) % LifeFlyColors.Length];
                    Image W(bool left)
                    {
                        var img = UiFactory.Image(left ? "Sol" : "Sag", root, MapMotion.Wing(), col);
                        img.raycastTarget = false;
                        img.rectTransform.pivot = new Vector2(0f, 0.5f);
                        img.rectTransform.sizeDelta = new Vector2(34f, 50f);
                        img.rectTransform.anchoredPosition = Vector2.zero;
                        return img;
                    }
                    var l = W(true); var r = W(false);
                    var body = UiFactory.Image("Govde", root, View.SpecialArt.Disc, new Color(0.25f, 0.18f, 0.12f));
                    body.raycastTarget = false;
                    body.rectTransform.sizeDelta = new Vector2(9f, 34f);
                    list.Add(new LifeItem { Kind = 0, T = root, A = l, B = r, K = k, Pts = flowers, From = rng.Next(flowers.Count),
                        Phase = (float)rng.NextDouble() * 10f, Speed = 0.8f + 0.4f * (float)rng.NextDouble() });
                }
            var water = part.Life['w'];
            for (int i = 0; i < Mathf.Min(4, water.Count); i++)
            {
                var img = UiFactory.Image("Halka", _layerLife, View.FxKit.Ring, new Color(1f, 1f, 1f, 0f));
                img.raycastTarget = false;
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                list.Add(new LifeItem { Kind = 1, T = img.rectTransform, A = img, K = k, At = water[(i * 3 + k) % water.Count],
                    Phase = (float)rng.NextDouble() * 6f, Speed = 3.2f + 1.6f * (float)rng.NextDouble() });
            }
            // 2026-11-29 (kullanıcı: "haritadaki taşlara daha fazla ışıltı verelim"): 7 yerine tüm noktalar, her noktada iki ışıltı
            // (biri küçük, yanında), arkalarında yumuşak parıltı; daha sık, daha uzun ve daha büyük parlar.
            var spark = part.Life['s'];
            for (int i = 0; i < spark.Count * 2; i++)
            {
                bool second = i >= spark.Count;
                var at = spark[i % spark.Count];
                if (second) at += new Vector2(((i * 37) % 2 == 0 ? 1f : -1f) * 0.018f, 0.012f);
                var root = UiFactory.Rect("Isilti", _layerLife);
                root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
                root.sizeDelta = Vector2.one;
                var glow = UiFactory.Image("Parilti", root, View.FxKit.Glow, new Color(1f, 1f, 1f, 0f));
                glow.raycastTarget = false;
                var star = UiFactory.Image("Yildiz", root, View.FxKit.Star, new Color(1f, 1f, 1f, 0f));
                star.raycastTarget = false;
                list.Add(new LifeItem { Kind = 2, T = root, A = star, B = glow, K = k, At = at, Small = second,
                    Phase = (float)rng.NextDouble() * 6f, Speed = 1.5f + 1.3f * (float)rng.NextDouble() });
            }
            _globeLife[k] = list;
        }

        private Vector2 LifePos(int k, Vector2 uv) => new Vector2((uv.x - 0.5f) * GlobeW, (k + uv.y) * _globeH);

        private static void LifePlace(RectTransform t, Vector2 p, float rot)
        {
            if (!GlobeWarp.On) { t.anchoredPosition = p; t.localScale = Vector3.one; t.localEulerAngles = new Vector3(0f, 0f, rot); return; }
            var q = GlobeWarp.Map(p, out float s);
            t.anchoredPosition = q;
            t.localScale = new Vector3(s, s, 1f);
            t.localEulerAngles = new Vector3(0f, 0f, rot);
        }

        private void TickGlobeLife(float t)
        {
            foreach (var kv in _globeLife)
            foreach (var it in kv.Value)
            {
                if (it.T == null) continue;
                if (it.Kind == 0)
                {
                    // 6 sn döngü: 4,2 sn çiçekten çiçeğe kavisli uçuş, 1,8 sn konup kanat açıp kapama (eski harita gibi).
                    float cyc = 6f / it.Speed, tt = t + it.Phase * cyc;
                    int n = Mathf.FloorToInt(tt / cyc);
                    float u = tt / cyc - n;
                    int a = (it.From + n * 3) % it.Pts.Count, b = (it.From + n * 3 + 1) % it.Pts.Count;
                    var pa = LifePos(it.K, it.Pts[a]); var pb = LifePos(it.K, it.Pts[b]);
                    float e = Mathf.Clamp01(u / 0.7f); e = e * e * (3f - 2f * e);
                    var pos = Vector2.Lerp(pa, pb, e) + new Vector2(Mathf.Sin(tt * 2.1f) * 13f, Mathf.Sin(e * Mathf.PI) * 65f + Mathf.Sin(tt * 3.3f) * 9f);
                    bool rest = u >= 0.7f;
                    float hz = rest ? 1.1f : 7.5f;
                    float open = rest ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(tt * hz * Mathf.PI)) : 0.2f + 0.8f * Mathf.Abs(Mathf.Sin(tt * hz * Mathf.PI));
                    it.A.rectTransform.localScale = new Vector3(-open, 1f, 1f);
                    it.B.rectTransform.localScale = new Vector3(open, 1f, 1f);
                    float dir = pb.x >= pa.x ? -1f : 1f;
                    LifePlace(it.T, pos, rest ? Mathf.Sin(tt * 0.8f) * 6f : dir * 14f + Mathf.Sin(tt * 4f) * 6f);
                    float al = GlobeWarp.On ? GlobeWarp.Alpha(pos) : 1f;
                    var c = it.A.color; c.a = al; it.A.color = c; it.B.color = c;
                }
                else if (it.Kind == 1)
                {
                    float x = Mathf.Repeat(t / it.Speed + it.Phase, 1f);
                    var p = LifePos(it.K, it.At);
                    LifePlace(it.T, p, 0f);
                    float sz = 22f + 76f * x;
                    it.T.sizeDelta = new Vector2(sz, sz * 0.45f);
                    float al = GlobeWarp.On ? GlobeWarp.Alpha(p) : 1f;
                    it.A.color = new Color(1f, 1f, 1f, 0.55f * (1f - x) * Mathf.Clamp01(x * 6f) * al);
                }
                else if (it.Kind == 2)
                {
                    // Işıltı: parlayıp söner, dönerek büyür (kristal/kaya üstünde); arkasında yumuşak parıltı.
                    float x = Mathf.Repeat(t / it.Speed + it.Phase, 1f);
                    float pulse = x < 0.5f ? Mathf.Sin(x / 0.5f * Mathf.PI) : 0f;
                    var p = LifePos(it.K, it.At);
                    LifePlace(it.T, p, 0f);
                    float k = it.Small ? 0.6f : 1f;
                    float sz = (30f + 52f * pulse) * k;
                    it.A.rectTransform.sizeDelta = new Vector2(sz, sz);
                    it.A.rectTransform.localEulerAngles = new Vector3(0f, 0f, x * 120f);
                    it.B.rectTransform.sizeDelta = new Vector2(sz * 1.6f, sz * 1.6f);
                    float al = GlobeWarp.On ? GlobeWarp.Alpha(p) : 1f;
                    it.A.color = new Color(1f, 1f, 0.95f, pulse * al);
                    it.B.color = new Color(1f, 0.95f, 1f, 0.5f * pulse * al);
                }
                else
                {
                    // Lamba: dönen huzmeler, nefes alan sıcak hale, hafif titreme.
                    var p = LifePos(it.K, it.At);
                    LifePlace(it.T, p, 0f);
                    bool still = KatKat.UI.Motion.Reduced;
                    float br = still ? 0.85f : 0.82f + 0.1f * Mathf.Sin(t * 1.7f + it.Phase) + 0.05f * Mathf.Sin(t * 11f + it.Phase * 3f);
                    float sz = 330f * (still ? 1f : 0.94f + 0.06f * Mathf.Sin(t * 1.1f + it.Phase));
                    it.A.rectTransform.sizeDelta = new Vector2(sz, sz);
                    if (!still) it.A.rectTransform.localEulerAngles = new Vector3(0f, 0f, t * it.Speed + it.Phase * 30f);
                    it.B.rectTransform.sizeDelta = new Vector2(190f, 190f);
                    float al = GlobeWarp.On ? GlobeWarp.Alpha(p) : 1f;
                    it.A.color = new Color(1f, 0.92f, 0.62f, Mathf.Min(1f, 1.05f * br) * al);
                    it.B.color = new Color(1f, 0.86f, 0.45f, 0.85f * br * al);
                }
            }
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
            return GlobeNodeColors[GlobeTilePart(k).Index % GlobeNodeColors.Length];
        }

        /// <summary>Bükmeyi uygular: karolar, ek yerleri, çizgiler yeniden örülür; düğüm, maskot ve tabelalar yer ve boy alır.</summary>
        private void ApplyGlobeWarp()
        {
            var m = _map;
            if (m == null || !GlobeOn) return;
            GlobeParams();
            TickSkyPalette();
            TickGlobeLife(_clock);
            TickSkyClouds(); // bulutlar ufka göre yerleşir (ilk karede de)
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
