using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-05 blok indirme suyu çizimi (kullanıcı: "oyun tahtamızın üst border kısmı tıpkı bir şelale gibi su boşaltacak … Suyun üst
    /// kısmı dalgalı olacak iç kısmı ise çok az tazyikli ve baloncuklu olacak duru bir su istiyorum"; "Taşlar 3d olduğu için suda ona
    /// göre olmalı").
    /// <para>Tek dinamik ağ: dolu hücre parçaları (gövde; yüzey köşeleri gölgelendiricide dalgalanır), üst kenardan dökülen şelale
    /// örtüsü ve dökülen sütunlara inen akıntılar, akıntının suya vurduğu yerde köpük, dipten tahliye olan sütunun altında akıntı.
    /// Su gövdesi zeminin hemen üstünde, taşların altında çizilir ve komşu taşın hücresine bir parça taşar (kullanıcı: "taşların oval
    /// kenarlarından dolayı suyun taşla olan sınırı göze hoş gelmiyor" → "ikisi birlikte"): taşın yuvarlak kenarı suyun içinde durur,
    /// sınırda hafif köpük ışıltısı vardır. Akıntı, köpük ve boru taşların üstünde kalır.</para>
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private MeshRenderer _waterMr;
        private Mesh _waterMesh;
        private float[] _pourS = new float[0], _drainS = new float[0];
        private float _sheetS, _pipeReach;
        private readonly List<Vector3> _wv = new List<Vector3>();
        private readonly List<Vector4> _wuv = new List<Vector4>();
        private readonly List<Color> _wc = new List<Color>();
        private readonly List<int> _wt = new List<int>();
        private float _waterLast = -1f;

        /// <summary>Su yüzeyinin dalga genliği (hücre boyu oranı) ve gövdenin yatay dilim sayısı.</summary>
        public const float WaveAmp = 0.035f;

        public void ClearWater()
        {
            if (_waterMr != null) _waterMr.gameObject.SetActive(false);
            _sheetS = _pipeReach = 0f;
            _pebs.Clear();
            System.Array.Clear(_pourS, 0, _pourS.Length);
            System.Array.Clear(_drainS, 0, _drainS.Length);
            _waterLast = -1f;
        }

        // 2026-12-06 kullanıcının ürettiği akış görselleri (Resources/DropHud/Flow): kum, çakıl, lav taneleri ve su yüzeyi.
        private static Texture2D _sandGrains, _gravelGrains, _lavaBlobs, _waterSurface;
        private static bool _flowArtLoaded;
        private DropFlowKind _flowArtKind = (DropFlowKind)(-1);

        private void FlowArt(DropFlowKind kind)
        {
            if (_flowArtKind == kind) return;
            _flowArtKind = kind;
            if (!_flowArtLoaded)
            {
                _flowArtLoaded = true;
                _sandGrains = Resources.Load<Texture2D>("DropHud/Flow/sand_grains");
                _gravelGrains = Resources.Load<Texture2D>("DropHud/Flow/gravel_grains");
                _lavaBlobs = Resources.Load<Texture2D>("DropHud/Flow/lava_blobs");
                _waterSurface = Resources.Load<Texture2D>("DropHud/Flow/water_surface");
                if (_waterSurface != null) _waterSurface.wrapMode = TextureWrapMode.Repeat;
            }
            var m = _waterMr.sharedMaterial;
            var g = kind == DropFlowKind.Sand ? _sandGrains : kind == DropFlowKind.Gravel ? _gravelGrains : kind == DropFlowKind.Lava ? _lavaBlobs : null;
            m.SetTexture("_Grains", g);
            m.SetFloat("_GrainGrid", kind == DropFlowKind.Sand ? 8f : 3f); // kum: 8x8 ince tane atlası (2026-12-07)
            m.SetFloat("_GrainOn", g != null ? 1f : 0f);
            m.SetTexture("_WaterTex", _waterSurface);
            m.SetFloat("_WaterTexOn", kind == DropFlowKind.Water && _waterSurface != null ? 1f : 0f);
        }

        private void EnsureWater()
        {
            if (_waterMr != null) { if (_waterMr.transform.parent != GridRoot) _waterMr.transform.SetParent(GridRoot, false); return; }
            var sh = Resources.Load<Shader>("Shaders/KatKatWater");
            if (sh == null) return;
            var go = new GameObject("Water");
            go.layer = FloorLayer;
            go.transform.SetParent(GridRoot, false);
            _waterMesh = new Mesh { name = "Water", hideFlags = HideFlags.DontSave };
            _waterMesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = _waterMesh;
            _waterMr = go.AddComponent<MeshRenderer>();
            _waterMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _waterMr.receiveShadows = false;
            _waterMr.sharedMaterial = new Material(sh) { name = "Water", hideFlags = HideFlags.DontSave, renderQueue = 3030 };
        }

        /// <summary>Suyu çizer (her su adımında).</summary>
        private int _wRows;

        public void SetWater(DropWater w)
        {
            // 2026-12-08 (kullanıcı: "Tüm bölümlerde satır sayısı görünenin iki katı olacak"): kayan tahtada akış yalnız görünen pencerede
            // (w.H = ViewRows); su ağı pencerenin ortasına taşınır.
            if (w == null || GridRoot == null || _rows <= 0 || w.W != _cols || w.H != _rows && !(Windowed && w.H == _viewRows)) return;
            _wRows = w.H;
            EnsureWater();
            if (_waterMr == null) return;
            _waterMr.transform.localPosition = new Vector3(0f, 0f, w.H == _rows ? 0f : WindowZ(FixTop) + ScrollZ);
            _waterMr.gameObject.SetActive(true);
            // 2026-12-07 (kullanıcı: "akan şeyler karonun sınırında durmalı. şuan karo üstündeki taşa kadar geliyor su"): referans
            // görünümünde akış zeminin (2480) üstünde, karoların (2490) altında; karo ve taş onu örter, akış boş hücrelerde ve karo
            // aralarında görünür. Eski görünümde tahtanın üstünde (3030).
            _waterMr.sharedMaterial.renderQueue = NaturalGems ? 2485 : 3030;
            float now = Time.time;
            float dt = _waterLast < 0f ? 0f : Mathf.Clamp(now - _waterLast, 0f, 0.1f);
            _waterLast = now;
            if (_pourS.Length != _cols) { _pourS = new float[_cols]; _drainS = new float[_cols]; }
            bool any = false;
            for (int x = 0; x < _cols; x++)
            {
                _pourS[x] = Mathf.MoveTowards(_pourS[x], w.PourCol[x] > 0f ? 1f : 0f, dt * (w.PourCol[x] > 0f ? 6f : 2.5f));
                _drainS[x] = Mathf.MoveTowards(_drainS[x], w.DrainCol[x] > 0f ? 1f : 0f, dt * (w.DrainCol[x] > 0f ? 6f : 2.5f));
                any |= w.PourCol[x] > 0f;
            }

            var s = S;
            float cx = s.CellSizeX, cz = s.CellSizeZ;
            float gridHalf = 0.5f * (_wRows * cz - s.CellGap);
            float y0 = DropBlocks.Layers * s.LayerStep + 0.02f;
            _waterMr.sharedMaterial.SetFloat("_Cell", cx * Mathf.Abs(GridRoot.lossyScale.x));
            // 2026-12-05 kum: aynı ağ, gölgelendiricide taneli opak kum (dalga, baloncuk, ışık hüzmesi yok).
            bool sand = w.Kind != DropFlowKind.Water; // dalış köpüğü yalnız suda
            _waterMr.sharedMaterial.SetFloat("_Kind", w.Kind == DropFlowKind.Sand ? 1f : w.Kind == DropFlowKind.Gravel ? 2f : w.Kind == DropFlowKind.Lava ? 3f : w.Kind == DropFlowKind.Snow ? 4f : 0f);
            FlowArt(w.Kind);
            _wv.Clear(); _wuv.Clear(); _wc.Clear(); _wt.Clear();

            // Gövde: ince ağ suyu dokuya yazılır, tahta boyunca tek yüzey çizilir; gölgelendirici dokuyu yumuşak süzer (hücre sınırı
            // yok, yüzey kıvrılarak eğimlenir).
            MarkAir(w);
            FillWaterTex(w);
            float gx = _cols * cx * 0.5f, gz = _wRows * cz * 0.5f;
            {
                int q = _wv.Count;
                var c = new Color(1f, 1f, 1f, 1f);
                const float yb = 0.03f; // zeminin hemen üstü: taşlar suyun üstünde
                _wv.Add(new Vector3(-gx, yb, -gz)); _wuv.Add(new Vector4(0f, 0f, 4f, 0f)); _wc.Add(c);
                _wv.Add(new Vector3(gx, yb, -gz)); _wuv.Add(new Vector4(1f, 0f, 4f, 0f)); _wc.Add(c);
                _wv.Add(new Vector3(-gx, yb, gz)); _wuv.Add(new Vector4(0f, 1f, 4f, 0f)); _wc.Add(c);
                _wv.Add(new Vector3(gx, yb, gz)); _wuv.Add(new Vector4(1f, 1f, 4f, 0f)); _wc.Add(c);
                _wt.Add(q); _wt.Add(q + 2); _wt.Add(q + 3);
                _wt.Add(q); _wt.Add(q + 3); _wt.Add(q + 1);
            }

            // Şelale (2026-12-05, kullanıcının referans görseli): boru ve vana arayüzde (HudView.DropWater); su vananın ağzından tek ve
            // geniş bir akıntı olarak, dökülen sütunların ağırlıklı ortasına iner, suya vurduğu yerde köpürür.
            float sum = 0f, z1 = float.MinValue, zShallow = float.MinValue;
            int zx = -1, pxMin = int.MaxValue, pxMax = -1;
            for (int x = 0; x < _cols; x++)
            {
                if (_pourS[x] <= 0.01f) continue;
                sum += _pourS[x];
                float e = PourEnd(w, x, cz, gridHalf);
                if (z1 == float.MinValue || e < z1) { z1 = e; zx = x; }
                zShallow = Mathf.Max(zShallow, e);
                pxMin = Mathf.Min(pxMin, x); pxMax = Mathf.Max(pxMax, x);
            }
            float fallA = Mathf.Clamp01(sum);
            // Akıntının ucu yukarıdan iner (DropWater.PourHead): yere değene dek akıntı havada biter, altı boş kalır.
            float headZ = _wRows * cz * 0.5f - w.PourHead * cz / DropWater.R;
            bool falling = w.PourLand >= 0 && w.PourHead < w.PourLand;
            if (z1 != float.MinValue && headZ > z1) z1 = headZ;
            if (fallA > 0.01f)
            {
                // 2026-12-05 (kullanıcı: "su akışı sadece musluktan olacak"): akıntı hep musluğun tam altından (tahta ortası) iner,
                // dökülen sütunların ortasına kaymaz.
                float xc = 0f;
                float zTop = gridHalf + WellPad;
                // Gür (kullanıcı: "akış daha yoğun ve gür olsun incecik akmasın"): akıntı musluk ağzı genişliğinde; kenar dalgası için dörtgen
                // biraz geniş, gölgelendirici kenarı içeri çeker.
                // Sonra (kullanıcı: "vananın altından da akıyor hala"): akıntı vananın ağız açıklığı genişliğinde (~0,38 hücre); daha geniş
                // akıntının kenarları vananın gövdesinin altından görünüyordu.
                float wt = 0.38f * cx * Mathf.Lerp(0.7f, 1f, fallA);
                float xl = xc - wt * 0.5f, xr = xc + wt * 0.5f;
                // Vana iki sütunun sınırında (kullanıcı, işaretli görsel: "suyun akışında taşın üstüne hatalı geliyor"): bir yanın suyu daha
                // yukarıda bitiyorsa (taş ya da dolu), akıntı ve dalış köpüğü derine inen sütunun içinde kalır, yandaki taşın üstüne binmez.
                // Akıntı yalnız suyun girdiği sütun(lar)ın içinde: bir yan taşla kapalıysa akıntı o yanın üstüne binmez, tam genişliğiyle
                // açık sütuna kayar; iki yan da açıksa ve biri daha yukarıda bitiyorsa derine inen sütunun içinde kalır.
                float colL = float.MinValue, colR = float.MaxValue;
                if (zx >= 0)
                {
                    int lo = pxMin, hi = pxMax;
                    if (zShallow - z1 > 0.1f * cz) lo = hi = zx;
                    colL = (lo - (_cols - 1) * 0.5f) * cx - 0.5f * cx + 0.5f * S.CellGap;
                    colR = (hi - (_cols - 1) * 0.5f) * cx + 0.5f * cx - 0.5f * S.CellGap;
                    float wd = Mathf.Min(wt, colR - colL);
                    xc = Mathf.Clamp(0f, colL + wd * 0.5f, colR - wd * 0.5f);
                    xl = xc - wd * 0.5f; xr = xc + wd * 0.5f;
                }
                if (zTop - z1 > 0.02f && w.Kind != DropFlowKind.Gravel && w.Kind != DropFlowKind.Snow)
                {
                    // 2026-12-05 (kullanıcı: "musluk yuvarlağının içinden gür şekilde akmalı"): akıntı vananın ağzından gür ve tam opak çıkar;
                    // ışık hüzmesi gibi açılmadan, dik ve aynı kalınlıkta iner (kullanıcı: "direkt doğru olarak aşağı inmeli").
                    // 2026-12-07 (kullanıcı, işaretli görsel: vananın altında kare parça): akıntının üst ucu vana ağzında (ortada) kalır, alt
                    // ucu derin sütuna kayar; arayüzdeki ağız parçasıyla birleşik görünür.
                    float wTop = xr - xl;
                    StreamBent(w.Tilt, 0.5f * (xl + xr), wTop, zTop, gridHalf, z1 - (falling ? 0f : 0.06f * cz), y0 + 0.012f, cx, cz, fallA, falling ? fallA * 0.5f : fallA * 0.92f);
                }
                // Dalış (kullanıcı: "suyun değdiği yerde yuvarlak halka oluşturuyor … hata gibi duruyor. Akan su temas ettiği birikmiş
                // suyun içine hücum edip o alanı tazyikli yapacak"): halka yok; akıntı birikmiş suya dalar, altında aşağı itilen ve
                // genişleyerek sönen köpüklü, kaynayan bir sütun; yüzeyde düzensiz çalkantı (shader mod 2). Sütun altta taş ya da dipte biter.
                float depth = Mathf.Min(1.6f * cz, PlungeDepth(w, zx, cz));
                if (!sand && !falling && depth > 0.05f * cz) Foam(xc, Mathf.Max(colL, xc - 0.58f * cx), Mathf.Min(colR, xc + 0.58f * cx), 0.58f * cx, z1 + 0.1f * cz, depth + 0.1f * cz, y0 + 0.014f, fallA);
            }
            Airborne(w, cx, cz, y0);
            Rollers(w, dt, cx, cz, gridHalf, y0);
            if (w.Kind == DropFlowKind.Gravel) Pebbles(w, dt, fallA, cx, cz, gridHalf, y0);
            else if (w.Kind == DropFlowKind.Snow) { _pebs.Clear(); SnowCaps(cx, cz, y0, gridHalf); SnowFlights(cx, cz, gridHalf); }
            else _pebs.Clear();
            // Tahliye: yalnız gider ağzından (alt kenarın ortası) aşağı akan tek akıntı (2026-12-06 kullanıcı: "su sadece tahliye alanından
            // dışarı çıkacak"; önceden her sütunun dibinden ayrı akıntı iniyordu).
            float drainMax = 0f;
            for (int x = 0; x < _cols; x++) drainMax = Mathf.Max(drainMax, _drainS[x]);
            if (drainMax > 0.01f && w.Kind != DropFlowKind.Gravel)
            {
                float xc = 0f, ds = drainMax;
                float wt = 0.62f * cx * ds, wb = 0.4f * cx * ds;
                float zTop = -gridHalf + 0.05f * cz, zBot = -gridHalf - 0.6f * cz;
                Stream(xc - wt * 0.5f, xc + wt * 0.5f, xc - wb * 0.5f, xc + wb * 0.5f, zTop, zBot, y0 + 0.012f, cz, ds * 0.9f, 0f);
            }

            _waterMesh.Clear();
            _waterMesh.SetVertices(_wv);
            _waterMesh.SetUVs(0, _wuv);
            _waterMesh.SetColors(_wc);
            _waterMesh.SetTriangles(_wt, 0);
            _waterMesh.bounds = new Bounds(Vector3.zero, new Vector3(_cols * cx + 4f, 4f, _wRows * cz + 4f));
        }

        // 2026-12-05 çakıl (kullanıcı: "çakıl yukarıdan düşmüyor da olduğu yerde oluşuyormuş gibi görünüyor. ve akan çakıl çakıla
        // benzemiyor"): akıntı şeridi yerine musluk ağzından tek tek yuvarlak çakıl taneleri düşer (yerçekimiyle hızlanır, hafif savrulur,
        // yığının yüzeyine çarpınca yığına katılır); giderde de dipten aşağı tek tek düşer.
        // 2026-12-07 (kullanıcı: "Çakıl kum lav bunlar tahtada yığıldığında tepeden yanlara akış gerçek parçalarla olsun"): yığının
        // tepesinden yana kayan malzeme yuvarlanan taneler olarak görünür (DropWater.Slides; taneli kayma ve lavın yana akışı).
        private struct Roll { public float X0, Z0, X1, Z1, T, Dur, S, Id; }
        private readonly List<Roll> _rolls = new List<Roll>();
        private const int RollMax = 220;

        private void Rollers(DropWater w, float dt, float cx, float cz, float gridHalf, float y0)
        {
            if (w.Kind == DropFlowKind.Water || w.Kind == DropFlowKind.Snow) { _rolls.Clear(); return; }
            float fx = cx / DropWater.R, fz = cz / DropWater.R;
            float x00 = -(_cols * 0.5f) * cx, zTop = gridHalf;
            bool lava = w.Kind == DropFlowKind.Lava, gravel = w.Kind == DropFlowKind.Gravel;
            float per = lava ? 2.2f : gravel ? 1.6f : 3f; // ince parça başına tane
            foreach (var sl in w.Slides)
            {
                if (_rolls.Count >= RollMax) break;
                float want = sl.M * per;
                int n = (int)want + (Random.value < want - (int)want ? 1 : 0);
                for (int k = 0; k < n && _rolls.Count < RollMax; k++)
                {
                    float jx = Random.Range(-0.4f, 0.4f) * fx, jz = Random.Range(-0.3f, 0.3f) * fz;
                    _rolls.Add(new Roll
                    {
                        X0 = x00 + (sl.X + 0.5f) * fx + jx, Z0 = zTop - (sl.Y + 0.5f) * fz + jz,
                        X1 = x00 + (sl.Nx + 0.5f) * fx + jx * 0.5f, Z1 = zTop - (sl.Ny + 0.5f) * fz + jz * 0.5f - (lava ? 0f : 0.25f * fz),
                        T = 0f, Dur = (lava ? 0.32f : gravel ? 0.2f : 0.16f) * Random.Range(0.8f, 1.25f),
                        S = (lava ? Random.Range(0.16f, 0.24f) : gravel ? Random.Range(0.1f, 0.15f) : Random.Range(0.05f, 0.08f)) * cx,
                        Id = Random.value,
                    });
                }
            }
            for (int i = _rolls.Count - 1; i >= 0; i--)
            {
                var r = _rolls[i];
                r.T += dt;
                if (r.T >= r.Dur) { _rolls.RemoveAt(i); continue; }
                _rolls[i] = r;
                float u = r.T / r.Dur;
                // Yuvarlanma: yana ilerler, sonunda yokuştan aşağı hızlanır; başta ve sonda saydamlaşır (yığına karışır).
                float px = Mathf.Lerp(r.X0, r.X1, u), pz = Mathf.Lerp(r.Z0, r.Z1, u * u);
                float a = Mathf.Clamp01(u * 6f) * Mathf.Clamp01((1f - u) * 4f);
                float h = r.S * 0.5f, y = y0 + 0.017f;
                int b = _wv.Count;
                var c = new Color(1f, 1f, 1f, a);
                _wv.Add(new Vector3(px - h, y, pz - h)); _wuv.Add(new Vector4(0f, 0f, 5f, r.Id)); _wc.Add(c);
                _wv.Add(new Vector3(px + h, y, pz - h)); _wuv.Add(new Vector4(1f, 0f, 5f, r.Id)); _wc.Add(c);
                _wv.Add(new Vector3(px - h, y, pz + h)); _wuv.Add(new Vector4(0f, 1f, 5f, r.Id)); _wc.Add(c);
                _wv.Add(new Vector3(px + h, y, pz + h)); _wuv.Add(new Vector4(1f, 1f, 5f, r.Id)); _wc.Add(c);
                _wt.Add(b); _wt.Add(b + 2); _wt.Add(b + 3);
                _wt.Add(b); _wt.Add(b + 3); _wt.Add(b + 1);
            }
        }

        private struct Peb { public float X, Z, V, Vx, S, Asp, Id, A; public bool Drain; }
        private readonly List<Peb> _pebs = new List<Peb>();
        private float _pebAcc;
        private float[] _pebDrainAcc = new float[0];

        private void Pebbles(DropWater w, float dt, float fallA, float cx, float cz, float gridHalf, float y0)
        {
            if (_pebDrainAcc.Length != _cols) _pebDrainAcc = new float[_cols];
            float zTop = gridHalf + WellPad;
            _pebAcc += dt * 120f * fallA; // taneler küçüldü (2026-12-07), akış yoğunluğu aynı kalsın
            while (_pebAcc >= 1f)
            {
                _pebAcc -= 1f;
                _pebs.Add(new Peb { X = Random.Range(-0.1f, 0.1f) * cx, Z = zTop + Random.Range(0f, 0.15f) * cz, V = Random.Range(0.6f, 1.6f) * cz,
                    Vx = Random.Range(-0.15f, 0.15f) * cx, S = Random.Range(0.11f, 0.17f) * cx, Asp = Random.Range(0.75f, 1f), Id = Random.value, A = 1f });
            }
            for (int x = 0; x < _cols; x++)
            {
                _pebDrainAcc[x] += dt * 80f * _drainS[x];
                while (_pebDrainAcc[x] >= 1f)
                {
                    _pebDrainAcc[x] -= 1f;
                    float xc = 0f; // 2026-12-06: çakıl da yalnız gider ağzından (alt kenarın ortası) düşer
                    _pebs.Add(new Peb { X = xc + Random.Range(-0.2f, 0.2f) * cx, Z = -gridHalf + Random.Range(0.05f, 0.3f) * cz, V = Random.Range(0.4f, 1.2f) * cz,
                        Vx = Random.Range(-0.1f, 0.1f) * cx, S = Random.Range(0.15f, 0.22f) * cx, Asp = Random.Range(0.75f, 1f), Id = Random.value, A = 1f, Drain = true });
                }
            }
            for (int i = _pebs.Count - 1; i >= 0; i--)
            {
                var p = _pebs[i];
                p.V += 26f * cz * dt;
                p.Z -= p.V * dt;
                p.X += p.Vx * dt;
                if (p.Drain)
                {
                    float below = -gridHalf - p.Z;
                    p.A = 1f - Mathf.Clamp01((below - 0.25f * cz) / (0.45f * cz));
                    if (p.A <= 0f) { _pebs.RemoveAt(i); continue; }
                }
                else
                {
                    int col = Mathf.Clamp(Mathf.RoundToInt(p.X / cx + (_cols - 1) * 0.5f), 0, _cols - 1);
                    if (p.Z - p.S * 0.3f <= PourEnd(w, col, cz, gridHalf)) { _pebs.RemoveAt(i); continue; }
                }
                _pebs[i] = p;
                int b = _wv.Count;
                float hx = p.S * 0.5f, hz = p.S * 0.5f * p.Asp, y = y0 + 0.016f;
                var c = new Color(1f, 1f, 1f, p.A);
                _wv.Add(new Vector3(p.X - hx, y, p.Z - hz)); _wuv.Add(new Vector4(0f, 0f, 5f, p.Id)); _wc.Add(c);
                _wv.Add(new Vector3(p.X + hx, y, p.Z - hz)); _wuv.Add(new Vector4(1f, 0f, 5f, p.Id)); _wc.Add(c);
                _wv.Add(new Vector3(p.X - hx, y, p.Z + hz)); _wuv.Add(new Vector4(0f, 1f, 5f, p.Id)); _wc.Add(c);
                _wv.Add(new Vector3(p.X + hx, y, p.Z + hz)); _wuv.Add(new Vector4(1f, 1f, 5f, p.Id)); _wc.Add(c);
                _wt.Add(b); _wt.Add(b + 2); _wt.Add(b + 3);
                _wt.Add(b); _wt.Add(b + 3); _wt.Add(b + 1);
            }
        }

        // 2026-12-05 kar (kullanıcı: "altta beyaz boyadığım gibi yağacak kar"): tahtanın dibinden yükselen kar örtüsü, taşların önünde
        // sütun sütun; yüzey komşu sütunlara yumuşak eğimle bağlanır. Altta buza dönmüş kısım (buz çizgisi), üstünde taze kar.
        /// <summary>Sütun başına kar yüksekliği, buz yüksekliği (hücre) ve sıradaki katmanın donmaya yakınlığı (0–1); oyun doldurur.</summary>
        public float[] SnowH, SnowIce, SnowWarm;
        /// <summary>Havadaki kar taneleri: x sütun, y kimlik (0–1), z ilerleme (0 ağız … 1 kar yüzeyine kondu), w 1 gerçek tane.</summary>
        public readonly List<Vector4> SnowFlightList = new List<Vector4>();

        private void SnowCaps(float cx, float cz, float y0, float gridHalf)
        {
            if (SnowH == null || SnowH.Length != _cols) return;
            float zb = -gridHalf, y = DropBlocks.Layers * S.LayerStep + 0.02f;
            const float over = 0.35f; // yüzey dalgası ve köpük payı (hücre)
            float Edge(float[] a, int c, int d) => c + d < 0 || c + d >= _cols ? a[c] : 0.5f * (a[c] + a[c + d]);
            for (int c = 0; c < _cols; c++)
            {
                float hc = SnowH[c];
                if (hc <= 0.01f && Edge(SnowH, c, -1) <= 0.01f && Edge(SnowH, c, 1) <= 0.01f) continue;
                var p = CellLocal(0, c);
                float xl = p.x - 0.5f * cx, xr = p.x + 0.5f * cx;
                if (c == 0) xl += 0.5f * S.CellGap;
                if (c == _cols - 1) xr -= 0.5f * S.CellGap;
                // İki yarım: sol kenar → orta → sağ kenar (kenarda komşu ortalaması).
                for (int half = 0; half < 2; half++)
                {
                    float x0 = half == 0 ? xl : p.x, x1 = half == 0 ? p.x : xr;
                    float h0 = half == 0 ? Edge(SnowH, c, -1) : hc, h1 = half == 0 ? hc : Edge(SnowH, c, 1);
                    float i0 = half == 0 ? Edge(SnowIce, c, -1) : SnowIce[c], i1 = half == 0 ? SnowIce[c] : Edge(SnowIce, c, 1);
                    float w0 = half == 0 ? Edge(SnowWarm, c, -1) : SnowWarm[c], w1 = half == 0 ? SnowWarm[c] : Edge(SnowWarm, c, 1);
                    int b = _wv.Count;
                    // uv.y: yüzeye göre hücre (+ yukarı); uv.w: buz çizgisine göre hücre. Renk r: ısınma, g: yerel kar yüksekliği.
                    _wv.Add(new Vector3(x0, y, zb)); _wuv.Add(new Vector4(0f, -h0, 7f, -i0)); _wc.Add(new Color(w0, h0, 0f, 1f));
                    _wv.Add(new Vector3(x1, y, zb)); _wuv.Add(new Vector4(0f, -h1, 7f, -i1)); _wc.Add(new Color(w1, h1, 0f, 1f));
                    _wv.Add(new Vector3(x0, y, zb + (h0 + over) * cz)); _wuv.Add(new Vector4(0f, over, 7f, h0 + over - i0)); _wc.Add(new Color(w0, h0, 0f, 1f));
                    _wv.Add(new Vector3(x1, y, zb + (h1 + over) * cz)); _wuv.Add(new Vector4(0f, over, 7f, h1 + over - i1)); _wc.Add(new Color(w1, h1, 0f, 1f));
                    _wt.Add(b); _wt.Add(b + 2); _wt.Add(b + 3);
                    _wt.Add(b); _wt.Add(b + 3); _wt.Add(b + 1);
                }
            }
        }

        // 2026-12-05 kar (kullanıcı: "suyun aktığı ağız kar püskürtecek"): taneler vana ağzından yelpaze gibi açılır (yana savrulur,
        // salınarak iner) ve sütununun kar yüzeyine konup söner.
        private void SnowFlights(float cx, float cz, float gridHalf)
        {
            float zTop = gridHalf + WellPad * 0.5f;
            float y = DropBlocks.Layers * S.LayerStep + 0.03f;
            foreach (var f in SnowFlightList)
            {
                int c = Mathf.Clamp((int)f.x, 0, _cols - 1);
                float id = f.y, pr = Mathf.Clamp01(f.z);
                var to = CellLocal(0, c);
                to.x += (Mathf.Repeat(id * 7.31f, 1f) - 0.5f) * 0.9f * cx;
                float hs = SnowH != null && SnowH.Length == _cols ? SnowH[c] : 0f;
                to.z = -gridHalf + hs * cz + 0.06f * cz;
                float px = Mathf.Min(1f, pr * 1.8f);
                float ex = 1f - (1f - px) * (1f - px);
                float ez = Mathf.Pow(pr, 1.3f);
                float x = Mathf.Lerp(0f, to.x, ex) + Mathf.Sin(pr * 9f + id * 30f) * 0.14f * cx * (1f - pr);
                float z = Mathf.Lerp(zTop, to.z, ez);
                float sz = Mathf.Lerp(0.14f, 0.3f, id) * cx * Mathf.Lerp(0.7f, 1f, Mathf.Min(1f, pr * 4f));
                float a = Mathf.Min(1f, pr * 8f) * (1f - Mathf.Clamp01((pr - 0.9f) / 0.1f) * 0.85f);
                Quad(x, z, sz * 0.5f, sz * 0.5f, y, 5f, id, a);
            }
        }

        /// <summary>Dökülen akıntının bittiği yer: sütun ortasındaki ince sütunda ilk su yüzeyi, yoksa ilk kapalı parçanın üstü ya da
        /// tahtanın dibi.</summary>
        private float PourEnd(DropWater w, int x, float cz, float gridHalf)
        {
            int R = DropWater.R, fx = x * R + R / 2;
            float top = _wRows * cz * 0.5f, step = cz / R;
            for (int fy = 0; fy < w.FH; fy++)
            {
                if (!w.Open[(fy / R) * _cols + x]) return top - fy * step;
                float v = w.Fine[fy * w.FW + fx];
                if (v > 0.4f) return top - fy * step - (1f - v) * step;
            }
            return -gridHalf;
        }

        /// <summary>Akıntının çarptığı yüzeyin altında, sütunun ortasında kesintisiz birikmiş su derinliği (dünya birimi).</summary>
        private float PlungeDepth(DropWater w, int x, float cz)
        {
            if (x < 0) return 0f;
            int R = DropWater.R, fx = x * R + R / 2, n = 0;
            bool inWater = false;
            for (int fy = 0; fy < w.FH; fy++)
            {
                bool open = w.Open[(fy / R) * _cols + x];
                bool wet = open && w.Fine[fy * w.FW + fx] > 0.4f;
                if (!inWater) { if (!open) return 0f; if (wet) inWater = true; else continue; }
                if (!wet) break;
                n++;
            }
            return n * cz / R;
        }

        /// <summary>Havadaki parça: açık, dolu değil altı açık ve dolmamış (düşüyor). Alan dokusunda çizilmez (kesik çizgi görünüyordu).</summary>
        private static bool InAir(DropWater w, int i)
        {
            int b = i + w.FW;
            if (b >= w.Fine.Length || w.Fine[i] <= 1e-3f) return false;
            int R = DropWater.R, cols = w.W;
            int fx = i % w.FW, fy = i / w.FW;
            return w.Open[(fy / R) * cols + fx / R] && w.Open[((fy + 1) / R) * cols + fx / R] && w.Fine[b] < 0.98f;
        }

        // 2026-12-05 (kullanıcı: "yukarıdan gelmiyor da direkt alanlar boyanıyor gibi … tepeden aşağıya dağılması sorunlu"): havada
        // düşen malzeme alan dokusunda değil, ince sütun başına kesintisiz akıntı şeridi olarak çizilir (yamaçtan dökülen kum ince bir
        // akıntıyla iner, patlayan taşın üstündeki yığın bütün halde düşer); çakılda tek tek taneler.
        private bool[] _air = new bool[0];

        /// <summary>Havada çizilecek parçalar: en az <see cref="MinAirRun"/> parça uzunluğunda düşen dizi (kısa düşüşler alan dokusunda
        /// kalır; yayılan suyun kenarında tarak dişi görünmesin). Çakılda her düşen tane.</summary>
        private void MarkAir(DropWater w)
        {
            if (_air.Length != w.Fine.Length) _air = new bool[w.Fine.Length];
            System.Array.Clear(_air, 0, _air.Length);
            int min = w.Kind == DropFlowKind.Gravel || w.Kind == DropFlowKind.Snow || w.Kind == DropFlowKind.Lava ? 1 : MinAirRun; // lav: tek parça da damla (2026-12-07)
            for (int fx = 0; fx < w.FW; fx++)
            {
                int fy = 0;
                while (fy < w.FH)
                {
                    if (!InAir(w, fy * w.FW + fx)) { fy++; continue; }
                    int a = fy;
                    while (fy < w.FH && InAir(w, fy * w.FW + fx)) fy++;
                    if (fy - a < min) continue;
                    for (int k = a; k < fy; k++) _air[k * w.FW + fx] = true;
                }
            }
        }

        private const int MinAirRun = 3;

        private void Airborne(DropWater w, float cx, float cz, float y0)
        {
            int R = DropWater.R;
            float step = cz / R, sx = cx / R;
            float top = _wRows * cz * 0.5f, left = -_cols * cx * 0.5f;
            for (int fx = 0; fx < w.FW; fx++)
            {
                int fy = 0;
                while (fy < w.FH)
                {
                    if (!_air[fy * w.FW + fx]) { fy++; continue; }
                    int a = fy; float sum = 0f;
                    while (fy < w.FH && _air[fy * w.FW + fx]) { sum += w.Fine[fy * w.FW + fx]; fy++; }
                    float avg = sum / (fy - a);
                    float xc = left + (fx + 0.5f) * sx;
                    if (w.Kind == DropFlowKind.Gravel || w.Kind == DropFlowKind.Snow)
                    {
                        bool snowy = w.Kind == DropFlowKind.Snow;
                        for (int k = a; k < fy; k++)
                        {
                            float v = w.Fine[k * w.FW + fx];
                            if (v < 0.25f) continue;
                            float id = Mathf.Repeat(fx * 0.618f + k * 0.37f, 1f);
                            float sz = sx * Mathf.Lerp(0.9f, 1.25f, id) * Mathf.Sqrt(v) * (snowy ? 1.4f : 1f);
                            Quad(xc, top - (k + 0.5f) * step, sz * 0.5f, sz * 0.45f, y0 + 0.016f, 5f, id, 1f);
                        }
                        continue;
                    }
                    if (w.Kind == DropFlowKind.Lava)
                    {
                        // 2026-12-07 (kullanıcı, işaretli görsel: "Lavların görünümünde hata var bu lavların yığından kenarlara kayması ile
                        // oluşuyor"): yığından taşıp düşen lav dikdörtgen şerit (basamak, ince dik sütun) yerine yuvarlak kızgın damlalar.
                        for (int k = a; k < fy; k++)
                        {
                            float v = w.Fine[k * w.FW + fx];
                            if (v < 0.15f) continue;
                            float id = Mathf.Repeat(fx * 0.618f + k * 0.37f, 1f);
                            float sz = sx * Mathf.Lerp(1.15f, 1.5f, id) * Mathf.Sqrt(v);
                            Quad(xc + (id - 0.5f) * sx * 0.3f, top - (k + 0.5f) * step, sz * 0.5f, sz * 0.5f, y0 + 0.016f, 5f, id, 1f);
                        }
                        continue;
                    }
                    // Yan yana düşen ince sütunların şeritleri kaynaşır (boşluksuz perde); azken ince bir sızıntı.
                    float wd = sx * Mathf.Lerp(0.7f, 1.5f, Mathf.Clamp01(avg * 1.6f));
                    Stream(xc - wd * 0.5f, xc + wd * 0.5f, xc - wd * 0.5f, xc + wd * 0.5f, top - a * step + 0.2f * step, top - fy * step - 0.6f * step, y0 + 0.011f, cz, 1f, 1f);
                }
            }
        }

        private void Quad(float x, float z, float hx, float hz, float y, float mode, float id, float a)
        {
            int b = _wv.Count;
            var c = new Color(1f, 1f, 1f, a);
            _wv.Add(new Vector3(x - hx, y, z - hz)); _wuv.Add(new Vector4(0f, 0f, mode, id)); _wc.Add(c);
            _wv.Add(new Vector3(x + hx, y, z - hz)); _wuv.Add(new Vector4(1f, 0f, mode, id)); _wc.Add(c);
            _wv.Add(new Vector3(x - hx, y, z + hz)); _wuv.Add(new Vector4(0f, 1f, mode, id)); _wc.Add(c);
            _wv.Add(new Vector3(x + hx, y, z + hz)); _wuv.Add(new Vector4(1f, 1f, mode, id)); _wc.Add(c);
            _wt.Add(b); _wt.Add(b + 2); _wt.Add(b + 3);
            _wt.Add(b); _wt.Add(b + 3); _wt.Add(b + 1);
        }

        private Texture2D _waterTex;
        private Color32[] _waterPx;

        /// <summary>Su dokusu: r = parça suyu, g = açık parça (yüzey çizgisi taş altında çıkmasın; taş sınırı köpüğü). Dokunun alt satırı
        /// tahtanın dibi. Kapalı (taşlı) parça, komşu açık parçaların en çok suyunu alır: su taşın altına bir parça (¼ hücre) uzanır,
        /// taşın yuvarlak köşesiyle arasında boşluk kalmaz.</summary>
        private void FillWaterTex(DropWater w)
        {
            if (_waterTex == null || _waterTex.width != w.FW || _waterTex.height != w.FH)
            {
                if (_waterTex != null) Destroy(_waterTex);
                _waterTex = new Texture2D(w.FW, w.FH, TextureFormat.RGBA32, false, true)
                    { name = "WaterField", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                _waterPx = new Color32[w.FW * w.FH];
            }
            int R = DropWater.R;
            for (int fy = 0; fy < w.FH; fy++)
            {
                int row = (w.FH - 1 - fy) * w.FW;
                for (int fx = 0; fx < w.FW; fx++)
                {
                    bool op = w.Open[(fy / R) * _cols + fx / R];
                    float v = _air[fy * w.FW + fx] ? 0f : w.Fine[fy * w.FW + fx];
                    if (!op)
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = fx + dx, ny = fy + dy;
                                if (nx < 0 || ny < 0 || nx >= w.FW || ny >= w.FH || !w.Open[(ny / R) * _cols + nx / R]) continue;
                                v = Mathf.Max(v, w.Fine[ny * w.FW + nx]);
                            }
                    int ci = (fy / R) * _cols + fx / R;
                    bool rock = w.Rock != null && w.Rock[ci];
                    float cool = w.CoolTime > 0f ? Mathf.Clamp01(w.Still[ci] / w.CoolTime) : 0f;
                    _waterPx[row + fx] = new Color32((byte)(Mathf.Clamp01(v) * 255f + 0.5f), (byte)(op ? 255 : 0), (byte)(rock ? 255 : 0), (byte)(255 - cool * 255f));
                }
            }
            _waterTex.SetPixels32(_waterPx);
            _waterTex.Apply(false, false);
            _waterMr.sharedMaterial.SetTexture("_Field", _waterTex);
        }

        /// <summary>Akıntı dörtgeni (üstte xl0–xr0, altta xl1–xr1); boy konumu hücre biriminde aşağı artar.</summary>
        private void Stream(float xl0, float xr0, float xl1, float xr1, float zTop, float zBot, float y, float cz, float aTop, float aBot)
        {
            int b = _wv.Count;
            float len = (zTop - zBot) / cz;
            _wv.Add(new Vector3(xl0, y, zTop)); _wuv.Add(new Vector4(0f, 0f, 1f, 0f)); _wc.Add(new Color(1f, 1f, 1f, aTop));
            _wv.Add(new Vector3(xr0, y, zTop)); _wuv.Add(new Vector4(1f, 0f, 1f, 0f)); _wc.Add(new Color(1f, 1f, 1f, aTop));
            _wv.Add(new Vector3(xl1, y, zBot)); _wuv.Add(new Vector4(0f, len, 1f, 0f)); _wc.Add(new Color(1f, 1f, 1f, aBot));
            _wv.Add(new Vector3(xr1, y, zBot)); _wuv.Add(new Vector4(1f, len, 1f, 0f)); _wc.Add(new Color(1f, 1f, 1f, aBot));
            _wt.Add(b); _wt.Add(b + 1); _wt.Add(b + 3);
            _wt.Add(b); _wt.Add(b + 3); _wt.Add(b + 2);
        }

        /// <summary>
        /// 2026-12-08 (kullanıcı: "o eğimi en tepeden değil oval şekilde kırılma olmadan biraz aşağılardan yap"): musluk akıntısı parça
        /// parça; ağızdan dik iner, biraz aşağıda kırılmadan yumuşak yayla eğime döner (DropWater.PourBend, malzemenin düştüğü yerle aynı
        /// eğri). Alt uç <paramref name="xBot"/>'a (dökülen sütun) yumuşak düzeltmeyle oturur; tepe hep ağızda (x = 0).
        /// </summary>
        private void StreamBent(float tilt, float xBot, float wd, float zTop, float gridTop, float zBot, float y, float cx, float cz, float aTop, float aBot)
        {
            if (zTop - zBot < 1e-4f) return;
            float fx = cx / DropWater.R, fz = cz / DropWater.R;
            float Curve(float z) => tilt * DropWater.PourBend(Mathf.Max(0f, (gridTop - z) / fz)) * fx;
            // Uç, dökülen sütuna eğriyle orantılı oturur (tepe hep dik kalır); eğri yoksa (düz telefon) yumuşak geçişle.
            float cb = Curve(zBot), scale = 1f, fix = 0f;
            if (Mathf.Abs(cb) > 0.05f * cx && Mathf.Abs(xBot) > 1e-4f && Mathf.Sign(cb) == Mathf.Sign(xBot)) scale = xBot / cb; else fix = xBot - cb;
            const int N = 16;
            int b0 = _wv.Count;
            float hw = 0.5f * wd;
            for (int i = 0; i <= N; i++)
            {
                float u = i / (float)N;
                float z = Mathf.Lerp(zTop, zBot, u);
                float x = Curve(z) * scale + fix * u * u * (3f - 2f * u);
                // Akıntı yönüne dik kalınlık: eğik kısımda incelmesin.
                float zA = Mathf.Lerp(zTop, zBot, Mathf.Max(0f, u - 0.02f)), zB = Mathf.Lerp(zTop, zBot, Mathf.Min(1f, u + 0.02f));
                float uA = Mathf.Max(0f, u - 0.02f), uB = Mathf.Min(1f, u + 0.02f);
                float dx = (Curve(zB) * scale + fix * uB * uB * (3f - 2f * uB)) - (Curve(zA) * scale + fix * uA * uA * (3f - 2f * uA));
                float dz = zB - zA;
                float k = Mathf.Min(2f, Mathf.Sqrt(1f + (dz * dz > 1e-8f ? dx * dx / (dz * dz) : 0f))); // kısa akıntıda yatay yayılma olmasın
                var c = new Color(1f, 1f, 1f, Mathf.Lerp(aTop, aBot, u));
                float v = (zTop - z) / cz;
                _wv.Add(new Vector3(x - hw * k, y, z)); _wuv.Add(new Vector4(0f, v, 1f, 0f)); _wc.Add(c);
                _wv.Add(new Vector3(x + hw * k, y, z)); _wuv.Add(new Vector4(1f, v, 1f, 0f)); _wc.Add(c);
                if (i == 0) continue;
                int q = b0 + 2 * (i - 1);
                _wt.Add(q); _wt.Add(q + 1); _wt.Add(q + 3);
                _wt.Add(q); _wt.Add(q + 3); _wt.Add(q + 2);
            }
        }

        /// <summary>Dalış köpüğü dörtgeni: <paramref name="xl"/>–<paramref name="xr"/> arası (sütun sınırında kırpılmış), desen
        /// <paramref name="xc"/> merkezli ve <paramref name="halfW"/> yarı genişlikte; üst kenarı <paramref name="zTop"/>, <paramref name="h"/>
        /// kadar aşağı iner (uv.y 1 üstte).</summary>
        private void Foam(float xc, float xl, float xr, float halfW, float zTop, float h, float y, float a)
        {
            if (xr <= xl) return;
            int b = _wv.Count;
            var c = new Color(1f, 1f, 1f, a);
            float ul = 0.5f + (xl - xc) / (2f * halfW), ur = 0.5f + (xr - xc) / (2f * halfW);
            _wv.Add(new Vector3(xl, y, zTop - h)); _wuv.Add(new Vector4(ul, 0f, 2f, 0f)); _wc.Add(c);
            _wv.Add(new Vector3(xr, y, zTop - h)); _wuv.Add(new Vector4(ur, 0f, 2f, 0f)); _wc.Add(c);
            _wv.Add(new Vector3(xl, y, zTop)); _wuv.Add(new Vector4(ul, 1f, 2f, 0f)); _wc.Add(c);
            _wv.Add(new Vector3(xr, y, zTop)); _wuv.Add(new Vector4(ur, 1f, 2f, 0f)); _wc.Add(c);
            _wt.Add(b); _wt.Add(b + 1); _wt.Add(b + 3);
            _wt.Add(b); _wt.Add(b + 3); _wt.Add(b + 2);
        }
    }
}
