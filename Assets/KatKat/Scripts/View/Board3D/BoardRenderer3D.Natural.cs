using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-07 doğal taşlar (kullanıcı: "Kare taşlar yerine doğal kesimli taşlar"; taşlar yerinde çok hafif süzülür, altında gölge).
    /// 2026-12-07 referans görünümü (kullanıcının referans sayfası ve ekranı: "bire bir bunu istiyorum"; "taş olarak bizim 3d taşları
    /// kullan"): her taş referanstaki yuvarlak köşeli beyaz karonun (Resources/DropRef/tile_empty) üstünde durur; karolar arasında
    /// boşluk, tahta zemini mor hücreler, çevresinde referansın altın çerçevesi (9 dilim, kulaklı). Sürpriz taş soru işaretli karo.
    /// <para>Yalnız dik kamerada (blok indirme). Her taşın Visual'ı altında "Nat" kökü (Visual ölçeği geri alınır, ızgara biriminde):
    /// Platform (karo dörtgeni) ve üstünde taş görseli (Resources/DropRef/stones; 2026-12-08 3D doğal taş modelleri kaldırıldı) ile altındaki yumuşak
    /// gölge. Patlama/sekme ölçeği Visual'dan geldiği için karo ve taş birlikte küçülür; uçan taşın karosu gizlenir.</para>
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        /// <summary>Doğal taş görünümü (dik kamera).</summary>
        public bool NaturalGems => TopDown;

        private const float ShadowOff = 0.14f;    // taş gölgesinin sağ alta kayması (hücre oranı)
        private const float PlatTop = 0.06f;      // karo yüzü (ızgara birimi; taş tabanı)
        /// <summary>Karo gövdesi (hücre oranı; aradaki boşluk referanstaki gibi).</summary>
        private const float TileBody = 0.955f;
        /// <summary>Taş karonun üstünde (2026-12-07 kullanıcı: "taşları bulundukları platforma göre biraz küçük yap": 1,15 → 1,0; karonun ~%65i).</summary>
        private const float GemOnTile = 1.0f;
        /// <summary>Karo görselinde gövde ve görsel boyu (piksel; Resources/DropRef/tile_*): gövde 148 × 152, görsel 164 × 172, gövde
        /// sol üstü (8, 6).</summary>
        private const float TileTexW = 164f, TileTexH = 172f, TileBodyW = 148f, TileBodyH = 152f, TileBodyTop = 6f;

        private static Material _tileMat, _tileQMat, _gemBlobMat;
        private static Texture2D _gemBlobTex;
        /// <summary>Taş görselinin karo gövdesine oranı: karonun düz üst yüzü gövdenin ~%84'ü; taş onun içinde kenara az pay bırakır.</summary>
        private const float StoneOnTop = 0.8f;
        private static readonly string[] StoneNames = { "coral", "blue", "yellow", "purple", "green", "navy" }; // LayerColor sırası
        private static readonly Material[] _stoneMats = new Material[6];

        /// <summary>Renk → saten taş malzemesi (düz alfa, karo ve gölgenin üstünde).</summary>
        private static Material StoneMat(LayerColor c)
        {
            int i = Mathf.Clamp((int)c, 0, StoneNames.Length - 1);
            if (_stoneMats[i] != null) return _stoneMats[i];
            var tex = Resources.Load<Texture2D>("DropRef/stones/stone_" + StoneNames[i]);
            if (tex == null) { Debug.LogWarning("[Board3D] taş görseli yok: " + StoneNames[i]); return null; }
            var m = new Material(Resources.Load<Shader>("Shaders/KatKatTile")) { name = "Stone_" + StoneNames[i], hideFlags = HideFlags.DontSave, mainTexture = tex };
            m.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            m.renderQueue = 2497; // karo (2490) ve taş gölgesinin (2495) üstünde
            return _stoneMats[i] = m;
        }

        /// <summary>Spawn sonrası: dik kamerada doğal taş parçalarını kurar/gösterir, değilse eski kare taşı gösterir.</summary>
        private void EnsureNatural(StoneView3D st, LayerColor c)
        {
            var vr = st.Visual != null ? st.Visual.GetComponent<MeshRenderer>() : null;
            if (!NaturalGems || StoneMat(c) == null)
            {
                if (vr != null) vr.enabled = true;
                if (st.Gem != null) st.Gem.parent.gameObject.SetActive(false);
                return;
            }
            if (vr != null) vr.enabled = false;
            var s = S;
            if (st.Gem == null)
            {
                var nat = new GameObject("Nat").transform;
                nat.SetParent(st.Visual, false);
                // Karo: görsel gövdesi hücrenin TileBody kadarı; görselin gölge payı dışarı taşar, gövde hücreye ortalanır.
                var plat = new GameObject("Platform");
                plat.transform.SetParent(nat, false);
                st.PlatformFilter = plat.AddComponent<MeshFilter>();
                st.PlatformFilter.sharedMesh = QuadMesh();
                var pr = plat.AddComponent<MeshRenderer>();
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
                float bw = TileBody * s.CellSizeX, bh = TileBody * s.CellSizeZ;
                float tz = (TileTexH * 0.5f - (TileBodyTop + TileBodyH * 0.5f)) / TileBodyH * bh; // gövde merkezi görselin merkezinin üstünde
                plat.transform.localPosition = new Vector3(0f, PlatTop, -tz);
                plat.transform.localScale = new Vector3(bw * TileTexW / TileBodyW, 1f, bh * TileTexH / TileBodyH);
                st.Platform = plat.transform;
                var blob = new GameObject("GemShadow");
                blob.transform.SetParent(nat, false);
                blob.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
                var br = blob.AddComponent<MeshRenderer>();
                br.sharedMaterial = BlobMaterial();
                br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                br.receiveShadows = false;
                // 2026-12-07 (kullanıcı: "altına gölge yapalım havada gibi dursun"): taştan sağ alta kaymış, taştan küçük gölge; taş
                // yavaşça süzülür, yükseldikçe gölge uzaklaşır, küçülür ve açılır (Sway).
                blob.transform.localPosition = new Vector3(ShadowOff * s.CellSizeX, PlatTop + 0.003f, -ShadowOff * s.CellSizeZ);
                blob.transform.localScale = new Vector3(0.8f * s.StoneWidth, 1f, 0.8f * s.StoneDepth);
                st.Shadow = blob.transform;
                st.ShadowBase = new Vector2(0.8f * s.StoneWidth, 0.8f * s.StoneDepth);
                // 2026-12-07 (kullanıcı: "şuan yayında olan versiyondaki taşların png lerini o düzlüğe oturt"): taş, karonun düz üst
                // yüzüne oturan düz saten taş görseli (Resources/DropRef/stones; docs/varliklar/gorseller/taslar).
                var gem = new GameObject("Gem");
                gem.transform.SetParent(nat, false);
                gem.transform.localPosition = new Vector3(0f, PlatTop + 0.004f, 0f);
                st.GemScale = new Vector3(StoneOnTop * bw, 1f, StoneOnTop * bh);
                gem.transform.localScale = st.GemScale;
                st.ShadowCell = new Vector2(s.CellSizeX, s.CellSizeZ);
                gem.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
                var gr = gem.AddComponent<MeshRenderer>();
                gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                gr.receiveShadows = false;
                st.Gem = gem.transform;
                st.GemYaw = Quaternion.identity;
                st.SwayPhase = new Vector2(Random.Range(0f, 6.28f), Random.Range(0f, 6.28f));
                SetLayer(nat.gameObject, st.gameObject.layer);
            }
            // Visual ölçeği (taş boyu) geri alınır: Nat içi ızgara biriminde.
            var nt = st.Gem.parent;
            nt.gameObject.SetActive(true);
            nt.localScale = new Vector3(1f / Mathf.Max(1e-4f, s.StoneWidth), 1f / Mathf.Max(1e-4f, s.StoneHeight), 1f / Mathf.Max(1e-4f, s.StoneDepth));
            st.Gem.GetComponent<MeshRenderer>().sharedMaterial = StoneMat(c);
            st.Platform.gameObject.SetActive(true);
            NaturalMystery(st);
        }

        /// <summary>Sürpriz taş: taş modeli ve gölgesi gizlenir, karo soru işaretli karoya döner.</summary>
        private void NaturalMystery(StoneView3D st)
        {
            if (st.Gem != null) st.Gem.gameObject.SetActive(NaturalGems && !st.Mystery);
            if (st.Shadow != null) st.Shadow.gameObject.SetActive(NaturalGems && !st.Mystery);
            if (st.Platform != null) st.Platform.GetComponent<MeshRenderer>().sharedMaterial = TileMaterial(st.Mystery);
        }

        /// <summary>Uçan taş karosuz uçar.</summary>
        private static void NaturalDetach(StoneView3D st)
        {
            if (st.Platform != null) st.Platform.gameObject.SetActive(false);
        }

        private static Material TileMaterial(bool mystery)
        {
            var m = mystery ? _tileQMat : _tileMat;
            var tex = Resources.Load<Texture2D>(mystery ? "DropRef/tile_q" : "DropRef/tile_empty"); // 2026-12-07 kullanıcı: "ilk yaptığımız temadaki karoyu kullan hatta tüm temalarda o karoyu kullan"
            if (m != null) { if (m.mainTexture != tex) m.mainTexture = tex; return m; }
            var sh = Resources.Load<Shader>("Shaders/KatKatTile");
            m = new Material(sh) { name = mystery ? "TileQ" : "Tile", hideFlags = HideFlags.DontSave, mainTexture = tex };
            m.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            m.renderQueue = 2490; // kuyu zemininden (2480) sonra
            if (mystery) _tileQMat = m; else _tileMat = m;
            return m;
        }

        private static Material BlobMaterial()
        {
            if (_gemBlobMat != null) return _gemBlobMat;
            const int n = 64;
            _gemBlobTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "GemShadow", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x - (n - 1) * 0.5f) / ((n - 1) * 0.5f), dy = (y - (n - 1) * 0.5f) / ((n - 1) * 0.5f);
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                a = a * a * (3f - 2f * a) * 0.5f; // karonun üstünde havada duran taşın gölgesi
                // Önceden çarpılmış alfa: koyu mor gölge.
                px[y * n + x] = new Color32((byte)(0.06f * a * 255f), (byte)(0.02f * a * 255f), (byte)(0.14f * a * 255f), (byte)(a * 255f));
            }
            _gemBlobTex.SetPixels32(px);
            _gemBlobTex.Apply(false, true);
            var sh = Resources.Load<Shader>("Shaders/KatKatBoard3D");
            _gemBlobMat = new Material(sh) { name = "GemShadow", hideFlags = HideFlags.DontSave, mainTexture = _gemBlobTex };
            _gemBlobMat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            _gemBlobMat.renderQueue = 2495; // karonun üstünde, taşın altında
            return _gemBlobMat;
        }

        private static void Sway(StoneView3D st, float t)
        {
            if (st.Gem == null) return;
            var p = st.SwayPhase;
            // 2026-12-07 (kullanıcı: "taşlar bulundukları zeminde hareketli olacaklar"): taş karosunun üstünde belirgin yalpalar, sağa
            // sola döner ve karo içinde küçük bir daire çizerek kayar (karodan taşmaz); her taşın evresi ayrı.
            // Düz saten taş (karonun üst yüzünde): yalnız düzlem içinde hafif döner ve kayar, üst yüzden taşmaz.
            st.Gem.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * 0.9f + p.y) * 4f, 0f) * st.GemYaw;
            float dx = Mathf.Sin(t * 1.3f + p.y * 1.7f) * 0.018f, dz = Mathf.Cos(t * 1.1f + p.x * 1.4f) * 0.015f;
            st.Gem.localPosition = new Vector3(dx * st.ShadowCell.x, PlatTop + 0.004f, dz * st.ShadowCell.y);
            // Süzülme (0 alçak, 1 yüksek): yukarıdan bakışta taş büyür, gölge sağ alta uzaklaşır ve küçülür.
            float h = 0.5f + 0.5f * Mathf.Sin(t * 2.2f + p.x * 1.3f);
            st.Gem.localScale = new Vector3(st.GemScale.x * (1f + 0.04f * h), 1f, st.GemScale.z * (1f + 0.04f * h));
            if (st.Shadow != null)
            {
                float o = ShadowOff * (0.7f + 0.6f * h);
                st.Shadow.localPosition = new Vector3(o * st.ShadowCell.x + dx * st.ShadowCell.x, st.Shadow.localPosition.y, -o * st.ShadowCell.y + dz * st.ShadowCell.y);
                float k = 1f - 0.08f * h;
                st.Shadow.localScale = new Vector3(st.ShadowBase.x * k, 1f, st.ShadowBase.y * k);
            }
        }

        /// <summary>İnen bloğun taşları da karolarıyla iner (karo ayrı ayrı; komşuya göre değişmez).</summary>
        private void NaturalFalling(IReadOnlyList<FallingStone> stones) { }

        private void LateUpdate()
        {
            if (!NaturalGems || _rows <= 0 || _cells.Length != _rows * _cols) return;
            float t = Time.time;
            for (int r = 0; r < _rows; r++)
            for (int c = 0; c < _cols; c++)
            {
                var list = _cells[r * _cols + c];
                if (list == null || list.Count == 0) continue;
                for (int k = 0; k < list.Count; k++)
                {
                    var st = list[k];
                    if (st == null || st.Platform == null) continue;
                    // Yalnız tabandaki taşın karosu var (üst kattaki taş alttakinin üstünde durur).
                    if (k > 0 && st.Platform.gameObject.activeSelf) st.Platform.gameObject.SetActive(false);
                    Sway(st, t);
                }
            }
            foreach (var st in _falling) if (st != null) Sway(st, t);
        }

        // ---- Tahta zemini ve çerçeve (referans görünümü) ----------------------------------------------------------------

        /// <summary>Izgara ile çerçevenin iç kenarı arası (hücre oranı).</summary>
        private const float RefGap = 0.09f;
        /// <summary>Kuyu payı: iç boşluk + çerçevenin görünen kalınlığı (hücre oranı).</summary>
        // 2026-12-13 Crystal Satin (kullanıcı: "oyun tahtasının borderları olmasın", "ekranın yanlarına full olsun"): çerçeve yok, pay
        // yalnız ızgaranın çevresindeki ince boşluk.
        private static float RefPad => RefGap + (KatKat.UI.Satin.On ? 0f : 0.53f);
        /// <summary>Çerçeve görseli (Resources/DropRef/frame, 575 × 787): iç kenara uzaklıklar ve 9 dilim kenarları (piksel); hücre başına
        /// görsel pikseli (referansta çerçeve kalınlığı hücrenin yarısı).</summary>
        // 2026-12-07: ölçüler temanın çerçeve görselinden (DropTheme; morda 575 × 787, iç kenar 56/58/59/59, dilim 200/200/200/64, 105 px/hücre).
        private static KatKat.View.DropTheme.FrameInfo Fr => KatKat.UI.Satin.On ? SatinFrame : KatKat.View.DropTheme.Current.frame;
        /// <summary>Crystal Satin tahta çerçevesi (Resources/DropSatin/board_frame, ChatGPT paftası 5; 627 × 811, iç kenar ~51 px).</summary>
        private static readonly KatKat.View.DropTheme.FrameInfo SatinFrame = new KatKat.View.DropTheme.FrameInfo
        {
            texW = 627f, texH = 811f, inL = 51f, inT = 50f, inR = 52f, inB = 53f,
            sliceL = 112f, sliceR = 112f, sliceT = 112f, sliceB = 112f, pxPerCell = 232f,
        };
        private static Texture FrameTexture => KatKat.UI.Satin.On ? Resources.Load<Texture2D>("DropSatin/board_frame") : KatKat.View.DropTheme.Texture("frame");
        private static float FrameTexW => Fr.texW; private static float FrameTexH => Fr.texH;
        private static float FrameInL => Fr.inL; private static float FrameInT => Fr.inT; private static float FrameInR => Fr.inR; private static float FrameInB => Fr.inB;
        private static float FrameSliceL => Fr.sliceL; private static float FrameSliceR => Fr.sliceR; private static float FrameSliceT => Fr.sliceT; private static float FrameSliceB => Fr.sliceB;
        private static float FramePxPerCell => Fr.pxPerCell;

        private MeshRenderer _refFrame;
        private Mesh _refFrameMesh;
        private Texture2D _refFloorTex;
        private int _refFloorKey;

        /// <summary>Referans zemini: mor hücreler (yuvarlak köşeli, araları koyu çizgi), çerçevenin altına doğru iç gölge; çerçevenin
        /// iç kenarının dışı saydam (çerçeve ve arka plan görünür).</summary>
        private void RefFloor(float w, float d)
        {
            var s = S;
            const int px = 64;
            int tw = Mathf.RoundToInt(w / s.CellSizeX * px), th = Mathf.RoundToInt(d / s.CellSizeZ * px);
            int key = tw * 7919 + th * 31 + _cols * 3 + _rows + Mathf.RoundToInt(_wellNotch * 100f) * 104729 + KatKat.View.DropTheme.Index * 15485863;
            if (_refFloorTex != null && _refFloorKey == key) { _well.sharedMaterial.mainTexture = _refFloorTex; return; }
            if (_refFloorTex != null) { if (Application.isPlaying) Destroy(_refFloorTex); else DestroyImmediate(_refFloorTex); }
            _refFloorTex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { name = "RefFloor", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            _refFloorKey = key;
            var p = new Color32[tw * th];
            float pad = WellPad / s.CellSizeX * px, gap = RefGap * px;
            float padX = 0.5f * (w - (_cols * s.CellSizeX - s.CellGap)) / s.CellSizeX * px; // yan payı (yan çerçevesiz zeminde geniş)
            var thm = KatKat.View.DropTheme.Current; // 2026-12-07: zemin renkleri temadan (morda 146,104,214 …)
            var cell = thm.FloorCell;
            var cellTop = thm.FloorCellTop;
            var line = thm.FloorLine;
            var hi = thm.FloorHi;
            float inL = NoSideFrame ? -1f : padX - gap, inR = NoSideFrame ? tw + 1f : tw - padX + gap, inB = pad - gap, inT = th - pad + gap;
            for (int y = 0; y < th; y++)
            for (int x = 0; x < tw; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                // Yılan bölümü: alt kenarın ortası kafese kadar zemin (çerçeve orada açık).
                bool notchCol = _wellNotch > 0f && Mathf.Abs(fx - tw * 0.5f) < _wellNotch * px;
                if (fx < inL || fx > inR || (fy < inB && !notchCol) || fy > inT) continue; // çerçeve ve dışı saydam
                Color c = line;
                float gx = (fx - padX) / px, gy = (fy - pad) / px;
                if (gx > 0f && gy > 0f && gx < _cols && gy < _rows)
                {
                    float ux = gx - Mathf.Floor(gx), uy = gy - Mathf.Floor(gy);
                    // Hücre: kenardan 0,03 içeride, 0,09 yuvarlak köşe; üst kenarında ince aydınlık çizgi.
                    float qx = Mathf.Abs(ux - 0.5f) - (0.5f - 0.03f - 0.09f), qy = Mathf.Abs(uy - 0.5f) - (0.5f - 0.03f - 0.09f);
                    float dd = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - 0.09f;
                    float a = Mathf.Clamp01(-dd * px + 0.5f);
                    if (a > 0f)
                    {
                        var cc = Color.Lerp(cell, cellTop, uy);
                        float edge = Mathf.Clamp01(1f - Mathf.Abs(dd * px + 1.2f) / 1.2f) * (uy > 0.5f ? 0.8f : 0.25f);
                        cc = Color.Lerp(cc, hi, edge);
                        c = Color.Lerp(line, cc, a);
                    }
                }
                // Çerçevenin altından düşen iç gölge: üstte geniş, yanlarda ince.
                float dT = inT - fy, dL = fx - inL, dR = inR - fx, dB = fy - inB;
                float sh = Mathf.Max(Mathf.Max(Wall(dT, px * 0.38f, 0.42f), notchCol ? 0f : Wall(dB, px * 0.12f, 0.2f)), NoSideFrame ? 0f : Mathf.Max(Wall(dL, px * 0.2f, 0.32f), Wall(dR, px * 0.2f, 0.32f)));
                var dark = thm.FloorShadow;
                c = Color.Lerp(c, dark, sh);
                p[y * tw + x] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), 255);
            }
            _refFloorTex.SetPixels32(p);
            _refFloorTex.Apply(false, false);
            _well.sharedMaterial.mainTexture = _refFloorTex;
        }

        /// <summary>Referansın altın çerçevesi: iç kenarı ızgaranın RefGap dışında; köşeler (kulaklar) ölçeklenmez, kenarlar uzar.
        /// Taşların ve inen bloğun üstüne çizilir (bloklar çerçevenin altından girer).</summary>
        private void LayoutRefFrame()
        {
            var s = S;
            if (_refFrame == null)
            {
                var go = new GameObject("RefFrame");
                go.layer = FloorLayer;
                go.AddComponent<MeshFilter>();
                _refFrame = go.AddComponent<MeshRenderer>();
                _refFrame.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _refFrame.receiveShadows = false;
                var m = new Material(Resources.Load<Shader>("Shaders/KatKatTile")) { name = "RefFrame", hideFlags = HideFlags.DontSave, mainTexture = FrameTexture };
                m.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
                m.renderQueue = 3245; // maskeden (3240) sonra
                _refFrame.sharedMaterial = m;
            }
            if (KatKat.UI.Satin.On) { _refFrame.gameObject.SetActive(false); return; } // saten görünümde çerçeve yok
            _refFrame.sharedMaterial.mainTexture = FrameTexture;
            _refFrame.transform.SetParent(GridRoot, false);
            _refFrame.transform.localPosition = new Vector3(0f, 0.002f, WindowZ(FixTop)); // kayan tahta: çerçeve ekranda sabit
            _refFrame.transform.localRotation = Quaternion.identity;
            _refFrame.transform.localScale = Vector3.one;
            _refFrame.gameObject.SetActive(true);
            float k = s.CellSizeX / FramePxPerCell;
            float hw = 0.5f * (_cols * s.CellSizeX - s.CellGap) + RefGap * s.CellSizeX, hd = 0.5f * (VisRows * s.CellSizeZ - s.CellGap) + RefGap * s.CellSizeZ;
            float l = -hw - FrameInL * k, r = hw + FrameInR * k, t = hd + FrameInT * k, b = -hd - FrameInB * k;
            float[] xs = { l, l + FrameSliceL * k, r - FrameSliceR * k, r };
            float[] us = { 0f, FrameSliceL / FrameTexW, 1f - FrameSliceR / FrameTexW, 1f };
            float[] zs = { t, t - FrameSliceT * k, b + FrameSliceB * k, b };
            float[] vs = { 1f, 1f - FrameSliceT / FrameTexH, FrameSliceB / FrameTexH, 0f };
            if (_refFrameMesh == null) _refFrameMesh = new Mesh { name = "RefFrame", hideFlags = HideFlags.DontSave };
            var verts = new List<Vector3>(48); var uv = new List<Vector2>(48); var tris = new List<int>(72);
            void Quad(float x0, float x1, float u0, float u1, float z0, float z1, float v0, float v1)
            {
                int n = verts.Count;
                verts.Add(new Vector3(x0, 0f, z0)); verts.Add(new Vector3(x1, 0f, z0)); verts.Add(new Vector3(x1, 0f, z1)); verts.Add(new Vector3(x0, 0f, z1));
                uv.Add(new Vector2(u0, v0)); uv.Add(new Vector2(u1, v0)); uv.Add(new Vector2(u1, v1)); uv.Add(new Vector2(u0, v1));
                tris.Add(n); tris.Add(n + 1); tris.Add(n + 2); tris.Add(n); tris.Add(n + 2); tris.Add(n + 3);
            }
            // 2026-12-06 yılan bölümü: alt kenarın ortası açık (kafes tahtaya çerçevesiz bağlanır; WellNotchCells).
            float notch = _wellNotch * s.CellSizeX;
            // Yan çerçeve yok: üst ve alt bant (orta dilim) ekranın iki kenarını aşacak kadar uzar.
            if (NoSideFrame) { xs[0] = xs[1] = l - 2f * s.CellSizeX; xs[2] = xs[3] = r + 2f * s.CellSizeX; }
            for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++)
            {
                if (i == 1 && j == 1) continue;
                if (NoSideFrame && i != 1) continue; // orta dilim (tahta içi) çizilmez
                if (j == 2 && i == 1 && notch > 0f)
                {
                    float Uat(float x) => Mathf.Lerp(us[1], us[2], (x - xs[1]) / (xs[2] - xs[1]));
                    if (-notch > xs[1]) Quad(xs[1], -notch, us[1], Uat(-notch), zs[j], zs[j + 1], vs[j], vs[j + 1]);
                    if (notch < xs[2]) Quad(notch, xs[2], Uat(notch), us[2], zs[j], zs[j + 1], vs[j], vs[j + 1]);
                    continue;
                }
                Quad(xs[i], xs[i + 1], us[i], us[i + 1], zs[j], zs[j + 1], vs[j], vs[j + 1]);
            }
            _refFrameMesh.Clear();
            _refFrameMesh.SetVertices(verts); _refFrameMesh.SetUVs(0, uv); _refFrameMesh.SetTriangles(tris, 0);
            _refFrameMesh.RecalculateBounds();
            _refFrame.GetComponent<MeshFilter>().sharedMesh = _refFrameMesh;
        }
    }
}
