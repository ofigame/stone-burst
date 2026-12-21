using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-06 blok indirme kasası (kullanıcı: "taşların yerine konan ve yakınındaki patlama ile kırılan bir kasa"; "ilk verdiğim kasa
    /// tek seferde kırılan kasa olsun ... 2 seferde kırılan kasa tasarımını farklı yapalım"; "Çelik kasa parçalarına normal kasa parçalarını
    /// ekle"; çelik ilk vuruşta ahşaba döner): taşsız hücrede taş yüksekliğinde kasa kapağı. Vuruşta kasa sarsılır; çelik → ahşap geçişinde
    /// çelik parçalar, kırılınca ahşap parçalar (ve çelikten gelen kırık bant) saçılıp düşerek söner.
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private sealed class CrateView { public Transform Root; public MeshRenderer Top, Face, Shadow; public int Hits; public float Shake = -1f; public int Pending = -1; public float Wait; public Vector3 MoveFrom; public float MoveT = -1f, MoveDur; public bool MoveSmooth; public int Kind; public MeshRenderer[] Glints; public float[] GlintPh; }

        /// <summary>
        /// 2026-12-06 (kullanıcı: "kasa yanında olan patlamada ise taş ile tamamen aynı anda değil de önce grup taş sonra kasa patlayacak";
        /// "Gruptan gelen roket parçası kasaya düştüğünde patlayacak"): kasa vuruşu görünümde bu kadar sn sonra (grup taşları önce patlar).
        /// Uçan parçanın vuruşu (<see cref="CrateHitNow"/>) beklemez.
        /// </summary>
        public static float CrateHitDelay = 0.38f;
        private readonly HashSet<int> _crateNow = new HashSet<int>();

        /// <summary>Bu hücrenin bir sonraki kasa vuruşu hemen görünür (yarım roket/prizma şimşeği vardı).</summary>
        public void CrateHitNow(int index) => _crateNow.Add(index);

        /// <summary>2026-12-08 (kullanıcı: "Roketin üzerinden geçtiği taş anında patlasın senkronize şekilde"): roket şeridindeki kasa,
        /// roket kendisine vardığında (şimdiden <paramref name="sec"/> sn sonra) kırılır.</summary>
        public void CrateWaitSet(int index, float sec)
        {
            sec = Mathf.Max(0f, sec);
            if (_crates.TryGetValue(index, out var v) && v.Pending >= 0) v.Wait = sec;
            else _crateWaitNext[index] = sec;
        }
        private readonly Dictionary<int, float> _crateWaitNext = new Dictionary<int, float>();

        /// <summary>2026-12-06 (kullanıcı: "kasa kırılma sesi … ve çelik kasadan normal kasaya geçiş sesi"): kasa görünümü vuruş aldığı an
        /// (önceki, yeni vuruş sayısı); ses buradan çalınır.</summary>
        public static System.Action<int, int, int> CrateBroke;

        /// <summary>Gecikmeli kasa kırılışı bekliyor mu.</summary>
        public bool CrateBusy { get { foreach (var kv in _crates) if (kv.Value.Pending >= 0) return true; return false; } }
        private readonly Dictionary<int, CrateView> _crates = new Dictionary<int, CrateView>();

        private sealed class Shard { public Transform T; public MeshRenderer R; public Vector3 V; public float Spin, Age, Life, Grow, Size; public bool Float; }
        private readonly List<Shard> _shards = new List<Shard>();

        private static Texture2D[] _crateTex, _woodPieces, _steelPieces;
        // 2026-12-13 Kristal Kaya (4 aşama) ve Katmanlı Kaya (3 aşama) görünümleri ve kırılma parçaları.
        private static Texture2D[] _geodeTex, _layerTex, _geodePieces, _layerPieces, _goldPieces;
        private static Texture2D _crystalPiece;

        private static void LoadCrateArt()
        {
            if (_crateTex != null) return;
            _crateTex = new[] { null, Resources.Load<Texture2D>("DropHud/Crate/CrateWood"), Resources.Load<Texture2D>("DropHud/Crate/CrateSteel") };
            _woodPieces = new Texture2D[6];
            _steelPieces = new Texture2D[6];
            for (int i = 0; i < 6; i++)
            {
                _woodPieces[i] = Resources.Load<Texture2D>("DropHud/Crate/WoodPiece" + i);
                _steelPieces[i] = Resources.Load<Texture2D>("DropHud/Crate/SteelPiece" + i);
            }
            _geodeTex = new Texture2D[4];
            _layerTex = new Texture2D[3];
            for (int i = 0; i < 4; i++) _geodeTex[i] = Resources.Load<Texture2D>("DropHud/Crate/Geode" + i);
            for (int i = 0; i < 3; i++) _layerTex[i] = Resources.Load<Texture2D>("DropHud/Crate/Layer" + i);
            _geodePieces = new Texture2D[4];
            _layerPieces = new Texture2D[4];
            _goldPieces = new Texture2D[4];
            for (int i = 0; i < 4; i++)
            {
                _geodePieces[i] = Resources.Load<Texture2D>("DropHud/Crate/GeodePiece" + i);
                _layerPieces[i] = Resources.Load<Texture2D>("DropHud/Crate/LayerPiece" + i);
                _goldPieces[i] = Resources.Load<Texture2D>("DropHud/Crate/GoldPiece" + i);
            }
            _crystalPiece = Resources.Load<Texture2D>("DropHud/Crate/CrystalPiece");
        }

        private Material CrateMat(int hits) => Mat(9000000 + hits, _crateTex[Mathf.Clamp(hits, 1, 2)], 3020);

        /// <summary>Türe göre kasa yüzü: Kristal Kaya kalan 4 → kapalı kaya, 3/2/1 → üç/iki/tek kristal; Katmanlı Kaya 3 → mor katman,
        /// 2 → mavi damar, 1 → altın çekirdek. Görsel yoksa ahşap/çelik.</summary>
        private Material CrateMat(int hits, int kind)
        {
            if (kind == CellState.CrateKindCrystal && _geodeTex != null)
            {
                int st = Mathf.Clamp(4 - hits, 0, 3);
                if (_geodeTex[st] != null) return Mat(9000040 + st, _geodeTex[st], 3020);
            }
            if (kind == CellState.CrateKindLayer && _layerTex != null)
            {
                int st = Mathf.Clamp(3 - hits, 0, 2);
                if (_layerTex[st] != null) return Mat(9000050 + st, _layerTex[st], 3020);
            }
            return CrateMat(Mathf.Clamp(hits, 1, 2));
        }

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Kasaların altı boşaldığında kasalar aşağıya doğru konumlansın"): kasa görünümü başka hücreye kayar
        /// (yumuşak iniş; varınca küçük sarsıntı).
        /// </summary>
        /// <param name="smooth">İşçinin itişi: işçinin adımıyla aynı yumuşak eğri (kasa ile işçi birlikte gider, işçi kasaya girmez).</param>
        public void ShiftCrate(int from, int to, float dur, bool smooth = false)
        {
            if (from == to || !_crates.TryGetValue(from, out var v) || v.Root == null) return;
            if (to < 0 || to >= _cellRoots.Length || _cellRoots[to] == null) return;
            if (_crates.TryGetValue(to, out var old) && old != null && old != v && old.Root != null) Destroy(old.Root.gameObject);
            _crates.Remove(from);
            _crates[to] = v;
            v.Root.SetParent(_cellRoots[to], true);
            var s = S;
            if (v.Top != null) { var p = v.Top.transform.localPosition; p.y = s.StoneHeight + 0.012f + (to / _cols) * 0.0008f; v.Top.transform.localPosition = p; }
            FitCrateShadow(v, to);
            v.MoveFrom = v.Root.localPosition;
            v.MoveDur = Mathf.Max(0.01f, dur);
            v.MoveT = 0f;
            v.MoveSmooth = smooth;
        }

        /// <summary>Tahtadaki kasaları modelle eşler; vuruş azaldıysa kırılma efekti.</summary>
        public void SyncCrates(BoardState b)
        {
            if (_rows <= 0 || b == null || b.Width != _cols || b.Height != _rows) return;
            LoadCrateArt();
            if (_crateTex[1] == null) return;
            for (int r = 0; r < _rows; r++)
                for (int c = 0; c < _cols; c++)
                {
                    int i = r * _cols + c;
                    int want = b[c, r].Active ? b[c, r].Crate : 0;
                    int kind = b[c, r].Active ? b[c, r].CrateKind : 0;
                    _crates.TryGetValue(i, out var v);
                    if (v == null && want <= 0) continue;
                    if (v == null)
                    {
                        v = MakeCrate(i, want, kind);
                        _crates[i] = v;
                        continue;
                    }
                    if (v.Pending >= 0)
                    {
                        // Gecikmeli vuruş bekliyor: yeni değer beklenene yazılır; parça vardıysa hemen.
                        v.Pending = want;
                        if (_crateNow.Remove(i)) v.Wait = 0f;
                        continue;
                    }
                    if (want > 0 && kind != v.Kind && want == v.Hits)
                    {
                        // Tür değişti (aynı hücreye başka kasa geldi): görünüm yenilenir.
                        v.Kind = kind;
                        v.Top.sharedMaterial = CrateMat(want, kind);
                        CrateGlints(v, i);
                    }
                    if (want == v.Hits) { _crateNow.Remove(i); continue; }
                    if (want < v.Hits && !_crateNow.Remove(i) && CrateHitDelay > 0f) { v.Pending = want; v.Wait = _crateWaitNext.TryGetValue(i, out var wn) ? wn : CrateHitDelay; _crateWaitNext.Remove(i); continue; }
                    CrateApply(i, v, want);
                }
            foreach (int k in _crateDead) _crates.Remove(k);
            _crateDead.Clear();
            // Ön yüz yalnız altında kasa olmayan kasada görünür (alttaki kasa onu örter).
            foreach (var kv in _crates)
            {
                int r = kv.Key / _cols, c = kv.Key % _cols;
                bool below = r + 1 < _rows && b[c, r + 1].Active && b[c, r + 1].Crate > 0;
                if (kv.Value.Face != null) kv.Value.Face.enabled = !below;
            }
        }

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Kasalar taşlardan daha yüksekteymiş gibi olsun"): tepeden bakışta yükseklik hissi için kapak taş
        /// kapağından yukarıda, biraz büyük; altında (ekranda aşağıda) koyu ön yüz şeridi ve yumuşak gölge alttaki taşın üstüne düşer.
        /// </summary>
        private CrateView MakeCrate(int i, int hits, int kind = 0)
        {
            var s = S;
            var root = new GameObject("CrateRoot").transform;
            root.SetParent(_cellRoots[i], false);
            var v = new CrateView { Root = root, Hits = hits, Kind = kind };
            float face = s.CellSizeZ * CrateFace;
            // 2026-12-07 (kullanıcı: "kasaların gölgeleri sağ ve üst kısımlara düşecek"): sağ-üste düşen yumuşak gölge; komşu taşın
            // üstüne düşer, kasa kapakları (sıra 3020) onu örter.
            v.Shadow = Quad(root, "CrateShadow", s.StoneHeight + 0.004f, new Vector3(s.CellSizeX * 1.3f, 1f, s.CellSizeZ * 1.3f));
            v.Shadow.transform.localPosition = new Vector3(s.CellSizeX * 0.08f, s.StoneHeight + 0.004f, s.CellSizeZ * 0.24f);
            v.Shadow.sharedMaterial = Mat(9000020, CrateShadowTex(), 3012);
            Fade(v.Shadow, 1f);
            FitCrateShadow(v, i);
            // 2026-12-07 (kullanıcı: "kasaların alt kısmında bir parça var"): referans kasa görseli kendi derinliğini taşıdığı için
            // altındaki koyu ön yüz şeridi artık yalnız NaturalGems dışı (eski) görünümde çizilir.
            if (!NaturalGems && kind == 0)
            {
                v.Face = Quad(root, "CrateFace", s.StoneHeight + 0.008f, new Vector3(s.StoneWidth * 1.06f, 1f, face));
                v.Face.transform.localPosition = new Vector3(0f, s.StoneHeight + 0.008f, -(s.StoneDepth * 0.53f + face * 0.5f) + s.CellSizeZ * CrateLift);
                v.Face.sharedMaterial = Mat(9000010 + hits, CrateFaceTex(hits), 3016);
                Fade(v.Face, 1f);
            }
            // Alt sıradaki kasa (öndeki) üsttekinin kapağını örtsün: satır arttıkça biraz daha yüksek.
            float ty = s.StoneHeight + 0.012f + (i / _cols) * 0.0008f;
            // 2026-12-07 (kullanıcı: "kasalar hücrelerden çok daha büyükler"): referans görünümünde kasa beyaz karo boyunda ve hücresinde
            // ortalı (yukarı kaydırma yok).
            var size = NaturalGems ? new Vector3(TileBody * s.CellSizeX, 1f, TileBody * s.CellSizeZ) : new Vector3(s.StoneWidth * 1.08f, 1f, s.StoneDepth * 1.08f);
            v.Top = Quad(root, "Crate", ty, size);
            v.Top.transform.localPosition = new Vector3(0f, ty, s.CellSizeZ * Lift);
            v.Top.sharedMaterial = CrateMat(hits, kind);
            Fade(v.Top, 1f);
            CrateGlints(v, i);
            return v;
        }

        private const float CrateFace = 0.2f, CrateLift = 0.1f;
        private float Lift => NaturalGems ? 0f : CrateLift;
        private static Texture2D[] _crateFaces = new Texture2D[3];
        private static Texture2D _crateShadow;

        /// <summary>Ön yüz şeridi (önceden çarpılmış): ahşapta koyu kahve tahta, çelikte koyu gri bant ve perçinler; alta doğru kararır.</summary>
        private static Texture2D CrateFaceTex(int hits)
        {
            hits = Mathf.Clamp(hits, 1, 2);
            if (_crateFaces[hits] != null) return _crateFaces[hits];
            const int W = 128, H = 32;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "CrateFace" + hits, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[W * H];
            bool steel = hits >= 2;
            var top = steel ? new Color(0.42f, 0.43f, 0.47f) : new Color(0.62f, 0.34f, 0.12f);
            var bot = steel ? new Color(0.16f, 0.17f, 0.2f) : new Color(0.27f, 0.13f, 0.04f);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = y / (float)(H - 1); // 0 alt, 1 üst
                    var c = Color.Lerp(bot, top, v);
                    if (!steel) { float grain = Mathf.PerlinNoise(x * 0.08f, y * 0.6f); c *= 0.85f + 0.25f * grain; if (x % 42 < 2) c *= 0.6f; }
                    else { float rx = (x % 32) - 16f, ry = y - H * 0.5f; if (rx * rx + ry * ry < 9f) c = Color.Lerp(c, new Color(0.75f, 0.76f, 0.8f), 0.8f); }
                    if (y >= H - 2) c = Color.Lerp(c, Color.white, 0.25f); // üst kenar ışığı
                    float ex = Mathf.Min(x, W - 1 - x) / 4f, ey = y / 3f;
                    float a = Mathf.Clamp01(Mathf.Min(ex, ey));
                    px[y * W + x] = new Color(c.r * a, c.g * a, c.b * a, a);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return _crateFaces[hits] = t;
        }

        /// <summary>
        /// 2026-12-07 (kullanıcı: "tahta içersindekilerin gölgesi tahta dışına çıkmamalı"): sağ-üste kayık gölge kartı en sağ sütunda ve
        /// en üst sırada kuyunun iç kenarında kesilir (kart o yönde kısalır; gölge çerçeveye ve arka plana taşmaz).
        /// </summary>
        private void FitCrateShadow(CrateView v, int i)
        {
            if (v == null || v.Shadow == null || _cols <= 0) return;
            var s = S;
            float half = 0.65f, ox = 0.08f, oz = 0.24f;                       // hücre birimi: 1,3 kart, sağa 0,08 (kullanıcı: "biraz sola"), yukarı 0,24
            float minX = ox - half, maxX = ox + half, minZ = oz - half, maxZ = oz + half;
            float edgeX = 0.5f + (WellPad - WellBand) / s.CellSizeX, edgeZ = 0.5f + (WellPad - WellBand) / s.CellSizeZ;
            if (i % _cols == _cols - 1) maxX = Mathf.Min(maxX, edgeX);
            if (i % _cols == 0) minX = Mathf.Max(minX, -edgeX);
            if (i / _cols == _rows - 1) minZ = Mathf.Max(minZ, -edgeZ);
            if (i / _cols == 0) maxZ = Mathf.Min(maxZ, edgeZ);
            var tr = v.Shadow.transform;
            tr.localScale = new Vector3((maxX - minX) * s.CellSizeX, 1f, (maxZ - minZ) * s.CellSizeZ);
            tr.localPosition = new Vector3((minX + maxX) * 0.5f * s.CellSizeX, tr.localPosition.y, (minZ + maxZ) * 0.5f * s.CellSizeZ);
        }

        private static Texture2D CrateShadowTex()
        {
            if (_crateShadow != null) return _crateShadow;
            const int W = 64, H = 64;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "CrateShadow", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    // Yumuşak kenarlı kare (iç 0,74; kenara doğru söner).
                    float u = Mathf.Abs((x + 0.5f) / W * 2f - 1f), v = Mathf.Abs((y + 0.5f) / H * 2f - 1f);
                    float d = Mathf.Max(u, v);
                    // 2026-12-07 (kullanıcı: "kasa gölgelerini biraz yumuşat çok koyular"): daha açık, kenarı daha geniş söner.
                    float a = 0.45f * (1f - Edge(0.35f, 1f, d));
                    px[y * W + x] = new Color(0f, 0f, 0f, a);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return _crateShadow = t;
        }

        /// <summary>
        /// Kasa kırılma parçaları: çelik → ahşap geçişinde çelik parçalar; kırılınca ahşap (çelikten tek seferde kırıldıysa ikisi).
        /// 2026-12-06 (kullanıcı: "Kasaların parçalanması çok sönük görünmüyor bile, daha belirgin ve parçalar daha büyük olsun"): her
        /// parça iki kez, hücrenin %55–85'i boyunda, daha hızlı ve uzun uçar; vuruşta büyüyüp sönen sıcak parlama.
        /// </summary>
        private void CrateBurst(int i, int from, int to, int kind = 0)
        {
            CrateBroke?.Invoke(from, to, kind);
            var s = S;
            var root = _cellRoots[i];
            var list = new List<Texture2D>();
            if (kind == CellState.CrateKindCrystal)
            {
                // Kaya açılırken kaya parçaları; sonraki vuruşlarda kristal kıymıkları (bir kristal kırılır).
                if (from >= 4) list.AddRange(_geodePieces);
                else { list.Add(_crystalPiece); list.Add(_crystalPiece); list.Add(_crystalPiece); }
                if (to <= 0) list.AddRange(_geodePieces);
                CrateSparkleBurst(i, from >= 4 ? 10 : 7);
            }
            else if (kind == CellState.CrateKindLayer)
            {
                if (from >= 2) list.AddRange(_layerPieces);
                if (to <= 0) list.AddRange(_goldPieces);
                if (to == 2) CrateSparkleBurst(i, 5);  // mavi damar açıldı
                if (to <= 1) CrateSparkleBurst(i, 8);  // altın çekirdek açıldı ya da kırıldı
            }
            else
            {
                if (from >= 2) list.AddRange(_steelPieces);
                if (to <= 0) list.AddRange(_woodPieces);
            }
            Vector3 down = Vector3.back; // ekranın altı (satır artınca z azalır)
            float cell = s.CellSizeX;
            // Parlama: hücrede büyüyerek söner.
            var fl = Quad(root.parent, "CrateFlash", s.StoneHeight * 2.1f, Vector3.one * cell);
            fl.transform.localPosition = root.localPosition + new Vector3(0f, s.StoneHeight * 2.1f, s.CellSizeZ * Lift);
            fl.sharedMaterial = Mat(9000030, CrateFlashTex(), 3190);
            Fade(fl, 1f);
            _shards.Add(new Shard { T = fl.transform, R = fl, V = Vector3.zero, Life = 0.35f, Grow = 1.6f, Size = cell * (to <= 0 ? 1.5f : 1.1f) });
            int n = 0;
            for (int rep = 0; rep < 2; rep++)
                for (int k = 0; k < list.Count; k++)
                {
                    if (list[k] == null) continue;
                    n++;
                    float size = cell * Random.Range(0.55f, 0.85f) * (rep == 0 ? 1f : 0.75f);
                    var q = Quad(root.parent, "Shard", s.StoneHeight * 2.2f + n * 0.002f, Vector3.one * size);
                    q.transform.localPosition = root.localPosition + new Vector3(Random.Range(-0.3f, 0.3f) * cell, s.StoneHeight * 2.2f + n * 0.002f, Random.Range(-0.3f, 0.3f) * cell);
                    q.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    q.sharedMaterial = Mat(9100000 + (list[k].name.GetHashCode() & 0xFFFF), list[k], 3200);
                    Fade(q, 1f);
                    float ang = Random.Range(0f, Mathf.PI * 2f);
                    var v = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * Random.Range(2.4f, 4.6f) * cell - down * Random.Range(2.2f, 3.6f) * cell;
                    _shards.Add(new Shard { T = q.transform, R = q, V = v, Spin = Random.Range(-600f, 600f), Life = Random.Range(0.85f, 1.25f), Size = size });
                }
        }

        private static readonly Dictionary<int, Texture2D> _splashTex = new Dictionary<int, Texture2D>();

        /// <summary>
        /// 2026-12-06 (kullanıcı: "kum su lav ve çakıl bölümlerinde blok yerine oturduğunda o alandaki dolu olan şeyi efektle yerinden
        /// sıçratsın"): hücredeki malzeme damla/tane olarak yukarı ve yanlara sıçrar, düşerek söner. <paramref name="amount"/> 0–1.
        /// </summary>
        public void FlowSplash(int row, int col, Color color, float amount)
        {
            int i = row * _cols + col;
            if (i < 0 || i >= _cellRoots.Length || _cellRoots[i] == null) return;
            var s = S;
            var root = _cellRoots[i];
            float cell = s.CellSizeX;
            int key = Mathf.RoundToInt(color.r * 31f) * 1024 + Mathf.RoundToInt(color.g * 31f) * 32 + Mathf.RoundToInt(color.b * 31f);
            var mat = Mat(9400000 + key, BlobTex(key, color), 3195);
            var fl = Quad(root.parent, "SplashFlash", s.StoneHeight * 2.05f, Vector3.one * cell);
            fl.transform.localPosition = root.localPosition + new Vector3(0f, s.StoneHeight * 2.05f, 0f);
            fl.sharedMaterial = mat;
            Fade(fl, 0.9f);
            _shards.Add(new Shard { T = fl.transform, R = fl, V = Vector3.zero, Life = 0.3f, Grow = 1.2f, Size = cell * 0.9f });
            int n = 6 + Mathf.RoundToInt(10f * Mathf.Clamp01(amount));
            for (int k = 0; k < n; k++)
            {
                float size = cell * Random.Range(0.14f, 0.3f);
                var q = Quad(root.parent, "Splash", s.StoneHeight * 2.1f + k * 0.002f, Vector3.one * size);
                q.transform.localPosition = root.localPosition + new Vector3(Random.Range(-0.35f, 0.35f) * cell, s.StoneHeight * 2.1f + k * 0.002f, Random.Range(-0.35f, 0.35f) * cell);
                q.sharedMaterial = mat;
                Fade(q, 1f);
                float ang = Random.Range(0f, Mathf.PI * 2f);
                // Ekranda yukarı (+z) fırlar, yanlara saçılır, yerçekimiyle düşer.
                var v = new Vector3(Mathf.Cos(ang) * Random.Range(1.2f, 2.8f), 0f, Mathf.Abs(Mathf.Sin(ang)) * Random.Range(2.5f, 4.5f) + 1.5f) * cell;
                _shards.Add(new Shard { T = q.transform, R = q, V = v, Spin = Random.Range(-200f, 200f), Life = Random.Range(0.55f, 0.85f), Size = size });
            }
        }

        /// <summary>Malzeme renginde yumuşak kenarlı damla (önceden çarpılmış).</summary>
        private static Texture2D BlobTex(int key, Color col)
        {
            if (_splashTex.TryGetValue(key, out var have) && have != null) return have;
            const int n = 48;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "SplashBlob", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01((1f - d) * 3f);
                    // Üst-sol parlama: damla hacimli görünsün.
                    float hi = Mathf.Clamp01(1f - Mathf.Sqrt((u + 0.35f) * (u + 0.35f) + (v - 0.35f) * (v - 0.35f)) * 2.2f);
                    var c = Color.Lerp(col, Color.white, hi * 0.6f);
                    px[y * n + x] = new Color(c.r * a, c.g * a, c.b * a, a);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            _splashTex[key] = t;
            return t;
        }

        private static Texture2D _crateFlash;

        /// <summary>Sıcak beyaz yuvarlak parlama (önceden çarpılmış).</summary>
        private static Texture2D CrateFlashTex()
        {
            if (_crateFlash != null) return _crateFlash;
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "CrateFlash", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01(1f - d) ;
                    a = a * a * 0.95f;
                    var c = Color.Lerp(new Color(1f, 0.75f, 0.35f), Color.white, Mathf.Clamp01(1f - d * 1.6f));
                    px[y * n + x] = new Color(c.r * a, c.g * a, c.b * a, a);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return _crateFlash = t;
        }

        private readonly List<int> _crateDead = new List<int>();

        /// <summary>Kasa görünümüne vuruş: kırılma parçaları; sıfırsa kasa kalkar (sözlükten <see cref="_crateDead"/> ile çıkar).</summary>
        private void CrateApply(int i, CrateView v, int want)
        {
            if (want < v.Hits) CrateBurst(i, v.Hits, want, v.Kind);
            v.Hits = want;
            v.Pending = -1;
            if (want <= 0)
            {
                if (v.Root != null) Destroy(v.Root.gameObject);
                _crateDead.Add(i);
                return;
            }
            v.Top.sharedMaterial = CrateMat(want, v.Kind);
            v.Hits = want;
            CrateGlints(v, i);
            if (v.Face != null) v.Face.sharedMaterial = Mat(9000010 + want, CrateFaceTex(want), 3016);
            v.Shake = 0f;
        }

        private void CrateTick(float dt)
        {
            foreach (var kv in _crates)
            {
                var pv = kv.Value;
                if (pv.Pending < 0) continue;
                pv.Wait -= dt;
                if (pv.Wait <= 0f) CrateApply(kv.Key, pv, pv.Pending);
            }
            foreach (int k in _crateDead) _crates.Remove(k);
            _crateDead.Clear();
            foreach (var kv in _crates)
            {
                var v = kv.Value;
                if (v.MoveT < 0f || v.Root == null) continue;
                v.MoveT += dt;
                float mu = Mathf.Clamp01(v.MoveT / v.MoveDur);
                v.Root.localPosition = Vector3.LerpUnclamped(v.MoveFrom, Vector3.zero, v.MoveSmooth ? Mathf.SmoothStep(0f, 1f, mu) : mu * mu); // yerçekimiyle hızlanarak iner (itişte işçiyle aynı)
                if (mu >= 1f) { v.MoveT = -1f; v.Root.localPosition = Vector3.zero; v.Shake = 0f; }
            }
            foreach (var kv in _crates)
            {
                var v = kv.Value;
                if (v.Shake < 0f || v.Root == null) continue;
                v.Shake += dt;
                const float D = 0.3f;
                float u = Mathf.Clamp01(v.Shake / D);
                float k = 1f + Mathf.Sin(u * Mathf.PI) * 0.2f;
                var s = S;
                v.Root.localScale = new Vector3(k, 1f, k);
                v.Root.localRotation = Quaternion.Euler(0f, Mathf.Sin(u * Mathf.PI * 3f) * 7f * (1f - u), 0f);
                if (u >= 1f) v.Shake = -1f;
            }
            GlintTick(dt);
            if (_shards.Count == 0) return;
            float grav = S.CellSizeX * 9f;
            for (int k = _shards.Count - 1; k >= 0; k--)
            {
                var sh = _shards[k];
                sh.Age += dt;
                if (sh.T == null) { _shards.RemoveAt(k); continue; }
                float u = sh.Age / sh.Life;
                if (sh.Float)
                {
                    // Işıltı: yukarı süzülür, parlayıp söner, döner.
                    sh.T.localPosition += sh.V * dt;
                    sh.T.localRotation *= Quaternion.Euler(0f, sh.Spin * dt, 0f);
                    float pk = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
                    sh.T.localScale = Vector3.one * sh.Size * (0.4f + 0.8f * pk);
                    Fade(sh.R, pk);
                }
                else if (sh.Grow > 0f)
                {
                    // Parlama: büyüyüp söner.
                    sh.T.localScale = Vector3.one * sh.Size * (1f + sh.Grow * u);
                    Fade(sh.R, Mathf.Clamp01(1f - u));
                }
                else
                {
                    sh.V += Vector3.back * grav * dt;
                    sh.T.localPosition += sh.V * dt;
                    sh.T.localRotation *= Quaternion.Euler(0f, sh.Spin * dt, 0f);
                    Fade(sh.R, u < 0.7f ? 1f : Mathf.Clamp01(1f - (u - 0.7f) / 0.3f));
                }
                if (u >= 1f) { Destroy(sh.T.gameObject); _shards.RemoveAt(k); }
            }
        }

        private void CrateClear()
        {
            foreach (var kv in _crates) if (kv.Value.Root != null) Destroy(kv.Value.Root.gameObject);
            _crates.Clear();
            _crateNow.Clear();
            _crateDead.Clear();
            foreach (var sh in _shards) if (sh.T != null) Destroy(sh.T.gameObject);
            _shards.Clear();
        }
    }
}
