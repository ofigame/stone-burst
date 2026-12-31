using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Ana sayfadaki takımadalar haritası (ayrı deneme projesinde onaylanan P03.3'ün oyundaki hali). Yapımcı kuralları (2026-12-31):
    /// ada bitmeden sonraki ada açılmaz, kamera kurulacak adadadır, kapalı yerler doğal bulutla örtülüdür; açık adada kurulmamış her
    /// yerde inşaat temeli, yalnız sırası gelende çekiç durur; dokununca bedel ve KUR kartı (kart RescueHome'da) çıkar.
    /// Harita birimi: x sağa, y aşağıya. Bütün hareketler <see cref="Tick"/> ile yürür (görüntü alma ve testte elle ilerletilir).
    /// </summary>
    public sealed partial class IslandMap : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IScrollHandler
    {
        public const float TDrop = 0.15f, TLand = 0.88f, TMagic = 1.5f, TBurst = 2.44f, TEnd = 3.4f;
        private const int Dust = 7, Halo = 3, Trail = 17, Burst = 12;

        /// <summary>Sırası gelen temele dokunuldu.</summary>
        public Action<int> Picked;
        /// <summary>Sırası gelmeyen temele dokunuldu.</summary>
        public Action<int> Waiting;
        /// <summary>Boş yere dokunuldu ya da harita sürüklendi.</summary>
        public Action Cleared;
        /// <summary>"land" / "magic".</summary>
        public Action<string> Cue;
        /// <summary>Kurulum ve varsa ada geçişi bitti.</summary>
        public Action Settled;

        private static MapArt.Row[] P => MapArt.Projects;
        private static MapArt.Camera Cam => MapArt.Cam;
        private static readonly int[] GroundIsland = { 0, 1, 2, 0, 3, 4, 5, 6, 3 };

        private bool[] _built;
        private int _completed;
        private bool _swing = true;
        private RectTransform _root, _world, _opening;
        private const int Isles = MapArt.IslandProjects;
        // Dizin = proje. Semtin nesneleri sırası yaklaşınca kurulur; o ana dek null'dur (bkz. IslandMap.City.cs).
        private RawImage[] _pieces, _shadow, _base;
        private CanvasGroup[] _group;
        private Vector2[] _home;
        private float[] _baseAt;
        private List<RawImage>[] _ground;
        private readonly Dictionary<RawImage, RectTransform> _slot = new Dictionary<RawImage, RectTransform>();
        private RawImage _hammer, _glow, _palmA, _palmB, _cave, _link;
        private RawImage[] _fx;
        private Material _sea, _flow;
        private sealed class Cloud { public MapArt.CloudPart Part; public RawImage Img; public int Island; }
        private readonly List<Cloud> _clouds = new List<Cloud>();
        private readonly List<MapAnimal> _animals = new List<MapAnimal>();
        private readonly float[] _coast = new float[8];

        private Rect _free = new Rect(-218f, -300f, 436f, 600f); // serbest alan, kök merkezine göre tuval birimi
        private float _unit = 1f, _time, _zoom = 0.6f, _joyAll = 10f, _turtleJoy = -9f;
        private Vector2 _pan;
        private int _active;

        // Kurulum ve ada geçişi saatleri (-1: yok)
        private float _install = -1f, _travel = -1f, _back = -1f, _released = 9f, _fromZoom;
        private int _building = -1, _target = -1;
        private bool _landed, _magic;
        private Vector2 _fromPan;

        public bool Busy => _install >= 0f || _travel >= 0f || _show >= 0f;
        public bool Travelling => _travel >= 0f;
        public float Clock => _install;
        public bool Done => MapArt.Next(_built) < 0;
        public int ActiveIsland => _active;
        private static bool Reduced => SatinPanel.ReducedMotion || Motion.Reduced;

        public static IslandMap Create(Transform parent)
        {
            var go = new GameObject("IslandMap", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<IslandMap>();
            m.Init();
            return m;
        }

        // ---- Kurulum (nesneler) -----------------------------------------------------------------------------------------------------
        private static RectTransform Node(Transform parent, string name)
        {
            var r = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            return r;
        }

        private static void Put(RectTransform r, float x, float y, float w, float h) { r.sizeDelta = new Vector2(w, h); r.anchoredPosition = new Vector2(x, -y); }

        private static RawImage Img(Transform parent, string art, float x, float y, float w, float h)
        {
            var i = Node(parent, art).gameObject.AddComponent<RawImage>();
            i.raycastTarget = false;
            i.texture = MapArt.Tex(art);
            Put(i.rectTransform, x, y, w, h);
            return i;
        }

        private RawImage Item(MapArt.Row r, string art = null)
        {
            var a = Img(_world, art ?? r.art, r.x, r.y, r.w, r.h);
            if (r.flip) a.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            return a;
        }

        private static bool Bridge(int i) => P[i].art == "kopru";

        private void Init()
        {
            int count = P.Length;
            _pieces = new RawImage[count]; _shadow = new RawImage[count]; _base = new RawImage[count];
            _group = new CanvasGroup[count]; _home = new Vector2[count]; _baseAt = new float[count];
            _ground = new List<RawImage>[Cam.rows.Length];
            _root = (RectTransform)transform;
            UiFactory.Stretch(_root);
            var hit = gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            _world = Node(_root, "World");

            var sea = Img(_world, "kiyi", 0f, -880f, 9600f, 12800f);
            sea.uvRect = new Rect(-2.5f, -2f, 6f, 5f);
            _sea = new Material(Resources.Load<Shader>(MapArt.Dir + "DenizSh")) { hideFlags = HideFlags.DontSave };
            foreach (var d in new[] { "Yuzey", "Resif", "Kiyik" }) _sea.SetTexture("_" + d, MapArt.Tex("Sea/" + d));
            sea.material = _sea; _seaImg = sea;

            for (int i = 0; i < _ground.Length; i++) _ground[i] = new List<RawImage>();
            _opening = Node(_world, "Opening"); // açılan ada, geçiş bitene dek bulutların arkasında
            var sky = Node(_world, "Clouds");
            foreach (var r in MapArt.Sky.rows)
            {
                int k = Array.FindIndex(Cam.rows, x => x.id == r.id);
                if (k < 0) k = 99; // paketi henüz gelmemiş semt: hep bulutlu
                foreach (var p in r.parts) _clouds.Add(new Cloud { Part = p, Island = k });
            }
            _clouds.Sort((a, b) => a.Part.layer.CompareTo(b.Part.layer));
            foreach (var c in _clouds)
            {
                c.Img = Img(sky, "Cloud/" + c.Part.art, c.Part.x, c.Part.y, c.Part.w, c.Part.h);
                if (c.Part.flip) c.Img.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            }

            var g = MapArt.Ground;
            foreach (int i in new[] { 0, 1, 2, 4, 5, 6, 7 })
            {
                var a = Item(g[i]);
                Ground(i, a);
                if (i == 6)
                {
                    var fall = Img(a.transform, "selale_su", 0f, 0f, g[i].w, g[i].h);
                    _flow = new Material(Resources.Load<Shader>(MapArt.Dir + "AkintiSh")) { hideFlags = HideFlags.DontSave };
                    _flow.SetTexture("_Akis", MapArt.Tex("akis")); _flow.SetTexture("_Maske", MapArt.Tex("maske"));
                    fall.material = _flow;
                }
                if (i == 7) _cave = Img(a.transform, "magara_isik", 0f, 0f, g[i].w, g[i].h);
            }
            for (int i = 0; i < Isles; i++) if (Bridge(i)) { _pieces[i] = Item(P[i]); Rail(_pieces[i], P[i]); }
            _link = Item(MapArt.Extra[0]); Rail(_link, MapArt.Extra[0]);
            _palmB = Item(g[8]); Ground(8, _palmB); Foot(_palmB, g[8].x, g[8].y + g[8].h / 2f);

            Shade(1, 35f, 20f, 216f, 58f); Shade(3, -469f, -358f, 122f, 30f);
            foreach (int i in new[] { 7, 10, 12, 14, 15 }) Shade(i, P[i].x, P[i].y + P[i].h * 0.37f, P[i].w * 1.28f, P[i].w * 0.36f);
            foreach (int i in new[] { 0, 15, 1, 3, 5, 7, 10, 12, 14 }) _pieces[i] = Item(P[i], MapArt.Scene(i));
            for (int i = 0; i < Isles; i++)
            {
                _group[i] = _pieces[i].gameObject.AddComponent<CanvasGroup>();
                _group[i].blocksRaycasts = false;
                _home[i] = _pieces[i].rectTransform.anchoredPosition;
            }

            var halo = MapArt.Tex("hale");
            _animals.Add(new MapAnimal(_pieces[3].transform, "otter", 3, new Vector2(3f, 1f), P[3].Pos, 94f, null, 0));
            foreach (var r in MapArt.Extra)
            {
                if (r.art == "kopru") continue;
                var row = P[r.index];
                if (r.art == "kaydirak")
                {
                    var a = Img(_pieces[r.index].transform, r.art, r.x - row.x, r.y - row.y, r.w, r.h);
                    if (r.flip) a.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
                    continue;
                }
                bool seal = r.art == "fok";
                float size = seal ? 84f : 64f;
                _animals.Add(new MapAnimal(_pieces[r.index].transform, seal ? "seal" : "penguin", r.index,
                    new Vector2(r.x - row.x, r.y - row.y + (r.h - size) * 0.5f), r.Pos, size, halo, _animals.Count));
            }
            _palmA = Item(g[3]); Foot(_palmA, -68f, -35f);

            CityInit();

            _glow = Img(_world, "hale", 0f, 0f, 1f, 1f);
            for (int i = 0; i < Isles; i++)
            {
                Vector2 p = BasePos(i), b = BaseSize(i);
                _base[i] = Img(_world, "arsa", p.x, p.y, b.x, b.y);
            }
            _hammer = Img(_world, "cekic", 0f, 0f, 62f, 69f);
            _fx = new RawImage[Dust + Halo + Trail + Burst + 1];
            for (int i = 0; i < _fx.Length; i++) { _fx[i] = Img(_world, i < Dust ? "toz" : i < Dust + Halo ? "hale" : "sihir_yildiz", 0f, 0f, 1f, 1f); _fx[i].gameObject.SetActive(false); }
        }

        private static void Rail(RawImage bridge, MapArt.Row r) => Img(bridge.transform, "kopru_on", 0f, 0f, r.w, r.h);

        private static void Foot(RawImage palm, float x, float y) { palm.rectTransform.pivot = new Vector2(0.5f, 0f); palm.rectTransform.anchoredPosition = new Vector2(x, -y); }

        private void Shade(int i, float x, float y, float w, float h) { _shadow[i] = Img(_world, "hale", x, y, w, h); _shadow[i].color = new Color(0.12f, 0.05f, 0.03f, 0.6f); }

        private void Ground(int index, RawImage a)
        {
            var slot = Node(_world, "Slot" + index);
            a.transform.SetParent(slot, false);
            a.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            _slot[a] = slot;
            _ground[GroundIsland[index]].Add(a);
        }

        private void OnDestroy()
        {
            if (Application.isPlaying) { Destroy(_sea); Destroy(_flow); } else { DestroyImmediate(_sea); DestroyImmediate(_flow); }
        }

        // ---- Yerler -----------------------------------------------------------------------------------------------------------------
        private static Vector2 BaseSize(int i)
        {
            if (i >= Isles) { var c = CityBase(i); return new Vector2(c.w, c.h); }
            float w = Bridge(i) ? 118f : i == 5 ? 112f : Mathf.Clamp(P[i].w * 0.76f, 112f, 142f);
            return new Vector2(w, w * 426f / 503f);
        }

        /// <summary>İnşaat temelinin yeri (köprülerde yeni adaya basacağı uç).</summary>
        private static Vector2 BasePos(int i)
        {
            var r = P[i];
            if (i >= Isles) return CityBase(i).Pos;
            if (i == 0) return new Vector2(-115f, 101f);
            if (i == 3) return new Vector2(-469f, -368f);
            if (i == 5) return r.Pos;
            if (Bridge(i)) return new Vector2(r.x + (r.flip ? -112f : 112f) * r.w / 310f, r.y - 74f * r.h / 276f);
            return new Vector2(r.x, r.y + r.h * 0.5f - BaseSize(i).y * 0.52f);
        }

        /// <summary>Sırası gelmiş ve bölüm eşiği açılmış proje (bedel ayrıca sorulur); yoksa -1.</summary>
        public int Ready { get { int n = MapArt.Next(_built); return n >= 0 && _completed >= P[n].level ? n : -1; } }

        // ---- Durum ------------------------------------------------------------------------------------------------------------------
        public void Show(bool[] built, int completed)
        {
            _built = (bool[])built.Clone();
            _completed = completed;
            _install = _travel = _back = -1f; _building = _target = -1;
            _pointers.Clear(); _lift = _liftTo = 0f;
            _active = MapArt.ActiveIsland(_built);
            CityLoad();
            Open();
            Focus();
            Refresh();
        }

        /// <summary>SB Gold yetiyorsa çekiç vurur ve temel parlar; yetmiyorsa çekiç durur.</summary>
        public void Hammer(bool swing) => _swing = swing;

        public void SetView(Rect free, float unit)
        {
            if (free == _free && Mathf.Approximately(unit, _unit)) return;
            _free = free; _unit = unit;
            if (_built == null) return;
            if (Busy) Apply(); else Focus();
        }

        private void Refresh()
        {
            int next = MapArt.Next(_built), ready = Ready;
            for (int i = 0; i < _pieces.Length; i++)
            {
                if (!_pieces[i]) continue;
                _pieces[i].gameObject.SetActive(_built[i] || i == _building);
                if (_shadow[i]) _shadow[i].gameObject.SetActive(_built[i]);
                bool empty = !_built[i] && next >= 0 && MapArt.IslandOf(i) == _active && MapArt.IslandOf(next) == _active;
                if (empty && !_base[i].gameObject.activeSelf) _baseAt[i] = _time;
                _base[i].gameObject.SetActive(empty);
            }
            CityRefresh();
            _link.gameObject.SetActive(_built[10] && _built[14]);
            bool on = ready >= 0 && !Busy;
            _hammer.gameObject.SetActive(on); _glow.gameObject.SetActive(on);
            foreach (var f in _fx) if (_install < 0f) f.gameObject.SetActive(false);
        }

        private void Open()
        {
            Mask(_active);
            for (int k = 0; k < _ground.Length; k++)
            {
                bool on = k <= _active;
                Coast(k, on ? 1f : 0f);
                foreach (var a in _ground[k])
                {
                    a.gameObject.SetActive(on);
                    a.GetComponent<CanvasGroup>().alpha = 1f;
                    if (a.transform.parent != _slot[a]) a.transform.SetParent(_slot[a], false);
                }
            }
            foreach (var c in _clouds) { c.Img.gameObject.SetActive(c.Island > _active && (c.Island < MapArt.IslandCount || _active >= MapArt.IslandCount - 1)); c.Img.color = Color.white; }
            _sea.SetFloatArray("_Acik", _coast);
        }

        /// <summary>Kurulumu başlatır (bedel alınmış ve kayıt yazılmıştır).</summary>
        public void Build(int project)
        {
            if (Busy || _built[project]) return;
            _building = project;
            if (Reduced) { _built[project] = true; _building = -1; _active = MapArt.ActiveIsland(_built); CityLoad(); Open(); Focus(); Refresh(); Cue?.Invoke("land"); if (!Finale(project)) Settled?.Invoke(); return; }
            _install = 0f; _landed = _magic = false; _back = -1f;
            _fromPan = _pan; _fromZoom = _zoom;
            Refresh();
        }

        private void Finish()
        {
            _group[_building].alpha = 1f;
            _pieces[_building].rectTransform.anchoredPosition = _home[_building];
            _built[_building] = true;
            foreach (var a in _animals) if (a.Project == _building && a.Cheer()) _joyAll = 0f;
            if (_building == 5) _turtleJoy = _time;
            int last = _building;
            _building = -1; _install = -1f;
            int k = MapArt.ActiveIsland(_built);
            if (k != _active) { Travel(k); Refresh(); return; }
            Refresh();
            if (Finale(last)) { Refresh(); return; }
            if (_active >= MapArt.IslandCount || Done) StartReturn(); // yaklaşan kamera semtin bütününe döner
            CityLoad();
            Settled?.Invoke();
        }

        /// <summary>Sayfa kurulumun ortasında kapanırsa: yapı kurulmuştur (kayıt KUR'a basılınca yazıldı).</summary>
        private void OnDisable() { _install = _travel = _show = -1f; }

        // ---- Kamera -----------------------------------------------------------------------------------------------------------------
        private static float E(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }
        private float FreeW => _free.width / _unit;
        private float FreeH => _free.height / _unit;
        private float IslandZoom(int k) { var r = Cam.rows[k]; return Mathf.Min(r.zoom, Mathf.Min(FreeW / r.fitW, FreeH / r.fitH)); }
        private float FarZoom => Mathf.Min((FreeW - 22f) / 1410f, FreeH / 2110f);
        private static Vector2 PanTo(Vector2 w, float z) => new Vector2(-w.x * z, w.y * z);
        private bool InCity => _active >= MapArt.IslandCount;
        private bool AllIsles => Done && !InCity; // şehir paketi yokken son görünüm
        private float HomeZoom => AllIsles ? FarZoom : IslandZoom(_active);
        private Vector2 HomePan(float z) => AllIsles ? PanTo(new Vector2(0f, -826f), z) : IslandPan(_active, z);
        private Vector2 IslandPan(int k, float z) => PanTo(new Vector2(Cam.rows[k].x, Cam.rows[k].y), z);

        private void Focus()
        {
            _back = -1f; _released = 9f;
            _zoom = HomeZoom; _pan = HomePan(_zoom);
            Apply();
        }

        /// <summary>Adanın kadrajına yumuşak döner (biten haritada bütün adalar).</summary>
        private bool OffCentre => !Done && (Mathf.Abs(_zoom - IslandZoom(_active)) > 0.001f || (_pan - IslandPan(_active, _zoom)).sqrMagnitude > 0.25f);

        /// <summary>Hedefe dokunuldu: gezinen kamera kurulacak adaya döner.</summary>
        public void Home() { if (!Busy && OffCentre) StartReturn(); }

        private void Clamp()
        {
            if (_travel >= 0f || _show >= 0f) return;
            if (AllIsles && !Busy) { _pan.x = Mathf.Clamp(_pan.x, -560f * _zoom, 560f * _zoom); _pan.y = Mathf.Clamp(_pan.y, -1960f * _zoom, 220f * _zoom); return; }
            // Açılmış adaların hepsi ortaya alınabilir (yapımcı 2026-12-31: "diğer adalar köşede kalıyor"); dışarıda ayrıca pay kalır.
            float x0 = 0f, x1 = 0f, y0 = 0f, y1 = 0f;
            for (int k = 0; k <= _active; k++)
            {
                var r = Cam.rows[k];
                if (k == 0) { x0 = x1 = r.x; y0 = y1 = r.y; continue; }
                x0 = Mathf.Min(x0, r.x); x1 = Mathf.Max(x1, r.x); y0 = Mathf.Min(y0, r.y); y1 = Mathf.Max(y1, r.y);
            }
            _pan.x = Mathf.Clamp(_pan.x, -(x1 + Cam.panMaxX) * _zoom, -(x0 - Cam.panMaxX) * _zoom);
            _pan.y = Mathf.Clamp(_pan.y, (y0 - Cam.panMaxY) * _zoom, (y1 + Cam.panMaxY) * _zoom);
        }

        private void Apply()
        {
            Clamp();
            _world.anchoredPosition = Centre + _pan * _unit;
            _world.localScale = Vector3.one * (_unit * _zoom);
        }

        private float _lift, _liftTo;
        private Vector2 Centre => _free.center + Vector2.up * _lift;

        /// <summary>İnşaat kartı açıkken temel kartın üstünde kalsın diye haritayı yumuşakça yukarı kaydırır.</summary>
        /// <param name="project">-1: yerine döner.</param>
        /// <param name="limit">Kartın üst kenarı (kök merkezine göre tuval birimi).</param>
        public void Reveal(int project, float limit)
        {
            _liftTo = 0f;
            if (project < 0 || project >= _base.Length || !_base[project]) return;
            float z = HomeZoom, y = _free.center.y + (HomePan(z).y - BasePos(project).y * z) * _unit;
            _liftTo = Mathf.Max(0f, limit + (BaseSize(project).y * 0.5f * z + 10f) * _unit - y);
        }

        private void LiftTick(float dt)
        {
            if (Mathf.Approximately(_lift, _liftTo)) return;
            _lift = Reduced || Mathf.Abs(_lift - _liftTo) < 0.3f ? _liftTo : Mathf.Lerp(_lift, _liftTo, 1f - Mathf.Exp(-9f * dt));
            Apply();
        }

        private Vector2 ToWorld(Vector2 local) { var w = ((local - Centre) / _unit - _pan) / _zoom; w.y = -w.y; return w; }

        // ---- Zaman ------------------------------------------------------------------------------------------------------------------
        public void Tick(float dt)
        {
            if (_built == null) return;
            _time += dt; _joyAll += dt;
            LiftTick(dt);
            _sea.SetFloat("_Saat", _time);
            _sea.SetFloat("_Uzak", Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.32f, 0.62f, _zoom)));
            if (_flow) _flow.SetFloat("_Saat", _time);
            if (!Reduced)
            {
                _cave.color = new Color(1f, 1f, 1f, 0.58f + 0.39f * Mathf.Sin(_time * 2.6f));
                _palmA.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 1.4f * Mathf.Sin(_time * 1.45f));
                _palmB.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 1.6f * Mathf.Sin(_time * 1.32f + 0.7f));
            }
            if (_install >= 0f) InstallTick(dt); else if (_travel >= 0f) TravelTick(dt); else if (_show >= 0f) FinaleTick(dt); else ReturnTick(dt);
            CloudTick();
            SiteTick();
            LifeTick(dt);
        }

        private void InstallTick(float dt)
        {
            _install += dt;
            float t = _install, g = E(t / (InCity ? 0.5f : 0.3f)), z = InCity ? CityBuildZoom : IslandZoom(_active);
            _zoom = Mathf.Lerp(_fromZoom, z, g); _pan = Vector2.Lerp(_fromPan, InCity ? CityBuildPan(z) : IslandPan(_active, z), g);
            Apply();
            float u = Mathf.Clamp01((t - TDrop) / (TLand - TDrop));
            _pieces[_building].rectTransform.anchoredPosition = _home[_building] + Vector2.up * (92f * (1f - u * u)); // yerçekimiyle iner
            _group[_building].alpha = Mathf.Clamp01(u * 4f);
            if (!_landed && t >= TLand)
            {
                _landed = true;
                _base[_building].gameObject.SetActive(false);
                if (_shadow[_building]) _shadow[_building].gameObject.SetActive(true);
                Cue?.Invoke("land");
            }
            if (!_magic && t >= TMagic) { _magic = true; Cue?.Invoke("magic"); }
            if (t >= TEnd) { Finish(); return; }
            Effects(t);
        }

        private void Travel(int k)
        {
            _target = k; _travel = 0f; _fromZoom = _zoom; _fromPan = _pan;
            CityLoad(k);
            Mask(k);
            foreach (var c in _clouds) if (c.Island >= k) c.Img.gameObject.SetActive(true);
            foreach (var a in _ground[k]) { a.transform.SetParent(_opening, false); a.GetComponent<CanvasGroup>().alpha = 0f; a.gameObject.SetActive(true); }
        }

        private void TravelTick(float dt)
        {
            _travel += dt;
            if (_target == MapArt.IslandCount) { VoyageTick(); return; }
            var tm = MapArt.Sky.transition;
            if (_travel >= tm.duration) { _active = _target; _target = -1; _travel = -1f; Open(); Focus(); Refresh(); Settled?.Invoke(); return; }
            float t = _travel, z1 = IslandZoom(_target), za = Mathf.Min(_fromZoom, z1) * 0.88f, u = E((t - 0.18f) / 1.38f);
            var e = Cam.rows[_active]; var y = Cam.rows[_target];
            _zoom = t < 0.38f ? Mathf.Lerp(_fromZoom, za, E(t / 0.38f)) : Mathf.Lerp(za, z1, E(t - 1.32f));
            var w = Vector2.Lerp(new Vector2(e.x, e.y), new Vector2(y.x, y.y), u);
            if (e.id == "B" || e.id == "E") w.y -= 42f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - 0.18f) / 1.38f));
            _pan = Vector2.Lerp(_fromPan * (_zoom / _fromZoom), PanTo(w, _zoom), E(t / 0.5f)); // semtte kamera yapının üstünde olabilir
            Apply();
            float k = E((t - tm.landStart) / (tm.landEnd - tm.landStart));
            foreach (var a in _ground[_target]) a.GetComponent<CanvasGroup>().alpha = k;
            Coast(_target, E((t - tm.coastStart) / (tm.coastEnd - tm.coastStart)));
            _sea.SetFloatArray("_Acik", _coast);
        }

        private void ReturnTick(float dt)
        {
            if (_pointers.Count > 0) { _released = 0f; _back = -1f; return; }
            _released += dt;
            if (_back < 0f)
            {
                if (_released <= Cam.returnDelay || !OffCentre) return;
                StartReturn();
            }
            _back += dt;
            float sec = Done ? 1.6f : Cam.returnSec, u = E(_back / sec), z = HomeZoom; // son yapıdan sonra yedi adaya yumuşak açılır
            _zoom = Mathf.Lerp(_fromZoom, z, u); _pan = Vector2.Lerp(_fromPan, HomePan(z), u);
            Apply();
            if (_back >= sec) _back = -1f;
        }

        private void StartReturn() { _back = 0f; _fromPan = _pan; _fromZoom = _zoom; }

        private void CloudTick()
        {
            var tm = MapArt.Sky.transition;
            foreach (var c in _clouds)
            {
                if (!c.Img.gameObject.activeSelf) continue;
                var p = c.Part;
                float a = 2f * Mathf.PI * (Reduced ? 0f : _time) / p.period + p.phase, x = p.x + p.ampX * Mathf.Sin(a), y = p.y + p.ampY * Mathf.Cos(a);
                if (c.Island == _target && _travel >= 0f)
                {
                    float u = (_travel - (_target == MapArt.IslandCount ? VoyageCloud : tm.cloudStart) - p.delay) / p.duration, s = E(u);
                    x += p.exitX * s; y += p.exitY * s;
                    c.Img.color = new Color(1f, 1f, 1f, 1f - E((u - 0.1f) / 0.86f));
                }
                c.Img.rectTransform.anchoredPosition = new Vector2(x, -y);
            }
        }

        /// <summary>Çekiç kısa aralıklarla iki kez vurur, sonra dinlenir.</summary>
        private static float Swing(float t) { t %= 1.9f; return t < 0.8f ? -26f * Mathf.Abs(Mathf.Sin(t / 0.8f * Mathf.PI * 2f)) : 0f; }

        private void SiteTick()
        {
            int ready = _hammer.gameObject.activeSelf ? Ready : -1;
            float wave = Reduced || !_swing ? 0f : Mathf.Sin(_time * 3.4f), n = 0.5f + 0.5f * wave;
            for (int i = 0; i < _base.Length; i++)
            {
                if (!_base[i] || !_base[i].gameObject.activeSelf) continue;
                float v = Mathf.Clamp01((_time - _baseAt[i]) / 0.38f) - 1f, b = 1f + 2.7f * v * v * v + 1.7f * v * v; // hafif taşarak yerine oturur
                if (Reduced) b = 1f;
                if (i == ready) b *= 1.08f + 0.045f * wave;
                _base[i].rectTransform.localScale = Vector3.one * b;
            }
            if (ready < 0) return;
            Vector2 at = BasePos(ready), size = BaseSize(ready);
            float z = Mathf.Clamp(0.65f / _zoom, 1f, 2.3f);
            Put(_hammer.rectTransform, at.x, at.y - 37f * z, 68f * z, 76f * z);
            _hammer.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Reduced || !_swing ? 0f : Swing(_time));
            Put(_glow.rectTransform, at.x, at.y, size.x * (1.9f + 0.18f * n), size.y * (1.8f + 0.18f * n));
            _glow.color = new Color(1f, 0.86f, 0.3f, _swing ? 0.62f + 0.38f * n : 0.35f);
        }

        private void LifeTick(float dt)
        {
            if (Reduced) return;
            foreach (var a in _residents) if (a.Host.gameObject.activeInHierarchy) a.Tick(dt, _install >= 0f);
            if (_built[5])
            {
                float j = Mathf.Max(0f, 1f - (_time - _turtleJoy) / 1.3f), s = Mathf.Sin(_time * 1.66f);
                var rt = _pieces[5].rectTransform;
                rt.anchoredPosition = _home[5] + new Vector2(34f * Mathf.Sin(_time * 0.83f), j * 14f * Mathf.Abs(Mathf.Sin((_time - _turtleJoy) * 8f)) + 8f * s);
                rt.localRotation = Quaternion.Euler(0f, 0f, 6f * s);
            }
            foreach (var a in _animals)
                if (_pieces[a.Project].gameObject.activeSelf && a.Tick(dt, Busy) && !Busy && _joyAll > 5f && a.Cheer()) _joyAll = 0f;
        }

        // ---- Kurulum efekti ---------------------------------------------------------------------------------------------------------
        private static float Fade(float v) => Mathf.Min(Mathf.Clamp01(v / 0.09f), Mathf.Clamp01((1f - v) / 0.38f));

        private void Fx(int i, float x, float y, float w, float h, float a, float rot = 0f)
        {
            var f = _fx[i];
            bool on = a > 0.004f && w > 0f;
            if (f.gameObject.activeSelf != on) f.gameObject.SetActive(on);
            if (!on) return;
            Put(f.rectTransform, x, y, w, h);
            f.rectTransform.localRotation = Quaternion.Euler(0f, 0f, rot);
            f.color = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
        }

        /// <summary>Tabandan toz, yay çizen yıldız ve izi, sonda yıldız patlaması (yapımcının beğendiği V3 kurulumu).</summary>
        private void Effects(float t)
        {
            var r = P[_building];
            bool bridge = Bridge(_building);
            bool city = _building >= Isles;
            float fs = city ? 1.7f : 1f; // semt daha uzaktan görülür
            Vector2 foot = r.Pos + Vector2.up * (bridge ? 70f : r.h * 0.42f), size = Vector2.Min(new Vector2(r.w, r.h), city ? new Vector2(340f, 290f) : new Vector2(190f, 170f));
            for (int i = 0; i < Dust; i++)
            {
                float g = i / 6f, v = Mathf.Clamp01((t - TLand - 0.05f * (i % 3)) / 0.8f), w = 56f * fs * (0.55f + v), a = Mathf.Sin(v * Mathf.PI);
                if (city && r.split)
                {
                    float k = i % 2 == 0 ? -1f : 1f;
                    Fx(i, r.x + k * r.w * r.foot + (i - 3f) * (6f + 8f * v), r.y + r.h * 0.39f - 20f * v, w, w * 0.6f, 0.85f * a);
                }
                else if (bridge)
                {
                    // Köprü: toz karaya değen iki uçta kalkar.
                    bool low = i < 4;
                    float s = r.flip ? -1f : 1f, k = low ? i - 1.5f : i - 5f;
                    Fx(i, r.x + s * (low ? -112f : 112f) * r.w / 310f + k * (20f + 14f * v), r.y + (low ? 104f : -66f) * r.h / 276f - 20f * v, w, w * 0.6f, 0.85f * a);
                }
                else Fx(i, foot.x + (g - 0.5f) * size.x * (0.8f + 0.3f * v), foot.y - 20f * v, w, w * 0.6f, 0.8f * a);
            }
            float left = foot.x - size.x * 0.55f, right = foot.x + size.x * 0.55f, top = foot.y - size.y, cy = foot.y - size.y * 0.55f;
            float Arc(float g) => top + size.y * (0.78f - 0.5f * Mathf.Sin(g * Mathf.PI));
            float go = Mathf.Clamp01((t - TMagic) / 0.94f), x = Mathf.Lerp(left, right, go), end = Mathf.Clamp01((t - TBurst) / 0.9f);
            Fx(Dust, x, Arc(go), 115f * fs, 115f * fs, 0.9f * Fade(go));
            Fx(Dust + 1, foot.x, cy, 210f * fs, 210f * fs, 0.95f * Fade(end));
            Fx(Dust + 2, foot.x, cy, 120f * fs, 120f * fs, 0.6f * Fade(end));
            for (int j = 0; j < Trail; j++)
            {
                float g = j / 16f, v = Mathf.Clamp01((t - TMagic - 0.94f * g) / 0.55f), w = fs * (22f + j * 13 % 19) * (1f - 0.55f * v);
                Fx(Dust + Halo + j, Mathf.Lerp(left, right, g), Arc(g) + (j % 3 - 1) * 10f - 20f * v, w, w, Fade(v), v * 75f);
            }
            float rr = 8f + 95f * fs * (1f - (1f - end) * (1f - end));
            for (int j = 0; j < Burst; j++)
            {
                float a = j * Mathf.PI / 6f, d = rr * (j % 2 == 0 ? 1f : 0.72f), w = fs * (j % 2 == 0 ? 34f : 25f) * (1f - 0.55f * end);
                Fx(Dust + Halo + Trail + j, foot.x + d * Mathf.Cos(a), cy + d * Mathf.Sin(a), w, w, Fade(end), end * 110f);
            }
            float big = end <= 0f ? 52f : end < 0.2f ? 52f + 40f * end / 0.2f : Mathf.Lerp(92f, 58f, Mathf.Clamp01((end - 0.2f) / 0.44f));
            big *= fs;
            Fx(_fx.Length - 1, end <= 0f ? x : foot.x, end <= 0f ? Arc(go) : cy, big, big, end <= 0f ? Mathf.Clamp01(go / 0.09f) : Fade(Mathf.Max(end, 0.09f)), 35f * go);
        }

        // ---- Dokunma ----------------------------------------------------------------------------------------------------------------
        private readonly Dictionary<int, Vector2> _pointers = new Dictionary<int, Vector2>();
        private float _moved;
        private bool _multi;

        private Vector2 Local(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, e.position, e.pressEventCamera, out var p);
            return p;
        }

        private void Gather(out Vector2 mid, out float gap)
        {
            mid = Vector2.zero; gap = 0f;
            Vector2 a = default; int n = 0;
            foreach (var p in _pointers.Values) { if (n == 0) a = p; else if (n == 1) gap = Vector2.Distance(a, p); if (n < 2) mid += p; n++; }
            mid /= Mathf.Max(1, Mathf.Min(2, n));
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (_pointers.Count == 0) { _moved = 0f; _multi = false; }
            _pointers[e.pointerId] = Local(e);
            if (_pointers.Count > 1) _multi = true;
            _back = -1f;
        }

        public void OnDrag(PointerEventData e)
        {
            if (!_pointers.ContainsKey(e.pointerId)) return;
            Gather(out var m0, out float g0);
            _pointers[e.pointerId] = Local(e);
            Gather(out var m1, out float g1);
            if (Busy) return;
            _moved += Vector2.Distance(m0, m1) / _unit;
            if (_moved < 9f && !_multi) return;
            Cleared?.Invoke();
            _pan += (m1 - m0) / _unit;
            if (g0 > 5f && g1 > 5f) Scale(_zoom * g1 / g0, m1);
            Apply();
        }

        private void Scale(float z, Vector2 at)
        {
            z = AllIsles ? Mathf.Clamp(z, FarZoom, 1.6f) : InCity ? Mathf.Clamp(z, CityFar, 0.9f)
                : Mathf.Clamp(z, Mathf.Max(FarZoom, 0.6f * IslandZoom(_active)), 1.32f * IslandZoom(_active));
            var f = (at - Centre) / _unit;
            _pan = f - (f - _pan) * (z / _zoom);
            _zoom = z;
        }

        public void OnScroll(PointerEventData e)
        {
            if (Busy) return;
            Scale(_zoom + Mathf.Clamp(e.scrollDelta.y, -1f, 1f) * 0.09f, Local(e));
            _released = 0f; _back = -1f;
            Apply();
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (!_pointers.Remove(e.pointerId) || _pointers.Count > 0) return;
            _released = 0f;
            if (_show > 0.6f) { FinaleEnd(); return; }
            if (!_multi && _moved < 9f && !Busy) Tap(ToWorld(Local(e)));
        }

        private void Tap(Vector2 w)
        {
            foreach (var a in _animals) if (_built[a.Project] && Vector2.Distance(w, a.World) < Mathf.Max(46f, 24f / _zoom) && a.Cheer()) _joyAll = 0f;
            if (_built[5] && Vector2.Distance(w, P[5].Pos) < Mathf.Max(70f, 28f / _zoom)) _turtleJoy = _time;
            foreach (var a in _residents) if (_built[a.Project] && Vector2.Distance(w, a.World) < Mathf.Max(a.Size * 0.55f, 22f / _zoom)) a.Cheer();
            int hit = -1; float best = Mathf.Max(66f, 30f / _zoom);
            for (int i = 0; i < _base.Length; i++)
            {
                if (!_base[i] || !_base[i].gameObject.activeSelf) continue;
                Vector2 b = BasePos(i);
                float d = Vector2.Distance(w, b);
                if (i == Ready) d = Mathf.Min(d, Vector2.Distance(w, b - Vector2.up * 37f)) * 0.8f; // çekiç de dokunma yeridir; üst üste gelirse sırası gelen kazanır
                if (d < best) { best = d; hit = i; }
            }
            if (hit < 0) { Cleared?.Invoke(); return; }
            if (hit != Ready) { Waiting?.Invoke(hit); return; }
            if (OffCentre) StartReturn();
            Picked?.Invoke(hit);
        }

        // ---- Test ve görüntü --------------------------------------------------------------------------------------------------------
        public void TapForTest(int project) => Tap(BasePos(project));
        public bool BaseVisible(int i) => _base[i] && _base[i].gameObject.activeSelf;
        public bool HammerVisible => _hammer.gameObject.activeSelf;
        public bool IslandOpen(int k) => _ground[k].Count > 0 && _ground[k][0].gameObject.activeSelf;
        public bool CloudOver(int k) => _clouds.Exists(c => c.Island == k && c.Img.gameObject.activeSelf);
        public bool IsBuilt(int i) => _built[i];
        /// <summary>Temelin tuval yeri (kök merkezine göre).</summary>
        /// <summary>Yakalama ve test: kamerayı dünya noktasına götürür (sınırlar uygulanır), ulaşılan noktayı verir.</summary>
        public Vector2 LookForTest(Vector2 at, float zoom) { _zoom = zoom > 0f ? zoom : _zoom; _pan = PanTo(at, _zoom); _released = 0f; _back = -1f; Apply(); return new Vector2(-_pan.x, _pan.y) / _zoom; }
        public Vector2 SiteOnCanvas(int i) { var p = BasePos(i); return Centre + (new Vector2(p.x, -p.y) * _zoom + _pan) * _unit; }
    }

    /// <summary>Haritadaki canlı: oyunun mimikli iskeleti (<see cref="TapeCritter"/>). Bakınır, göz kırpar; dokununca ya da arada sevinir.</summary>
    public sealed class MapAnimal
    {
        private const float Joy = 1.55f, Lock = 2.25f, RigPx = 492f;
        public readonly int Project;
        public readonly Vector2 World;
        private readonly RectTransform _host;
        private readonly TapeCritter _rig;
        private readonly RawImage _shadow;
        private readonly string _kind;
        private readonly float _size;
        private readonly Vector2 _at;
        private float _clock, _wait, _since = 10f;
        private bool _cheer;

        public MapAnimal(Transform parent, string kind, int project, Vector2 at, Vector2 world, float size, Texture halo, int order)
        {
            Project = project; World = world; _kind = kind; _size = size; _at = at; _wait = 4f + 3f * order; _clock = order * 1.8f;
            if (halo)
            {
                _shadow = UiFactory.Rect("Shadow", parent).gameObject.AddComponent<RawImage>();
                _shadow.texture = halo; _shadow.raycastTarget = false; _shadow.color = new Color(0.08f, 0.06f, 0.1f, 0.5f);
                _shadow.rectTransform.sizeDelta = new Vector2(size * 1.02f, size * 0.24f);
            }
            _host = UiFactory.Rect("Animal_" + kind, parent);
            _host.sizeDelta = Vector2.one * size;
            _rig = new TapeCritter(_host, kind, true, 5201 + order);
            _rig.Root.anchorMin = _rig.Root.anchorMax = new Vector2(0.5f, 0.5f);
            _rig.Root.anchoredPosition = Vector2.zero;
            _rig.Root.localScale = Vector3.one * (size / RigPx);
            foreach (var g in _rig.Root.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            Place(0f);
        }

        public bool Cheer()
        {
            if (_since < Lock) return false;
            _since = 0f; _wait = 14f; _cheer = true;
            _rig.Rescue();
            return true;
        }

        private static float E(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>Arada kendi kendine sevinmek isterse true döner; karar haritanındır (hepsi aynı anda oynamasın).</summary>
        public bool Tick(float dt, bool calm)
        {
            _since += dt; _clock += dt;
            if (!calm) _wait -= dt;
            if (_cheer) { _rig.RescuePhase(Mathf.Clamp01(_since / Joy)); if (_since >= Joy) { _cheer = false; _rig.ResetNeutral(); } }
            _rig.Tick(dt);
            Place(Mathf.Clamp01(_since / Joy));
            return _wait <= 0f;
        }

        private void Place(float u)
        {
            float z = Mathf.Sin(Mathf.PI * u), s = Mathf.Sin(_clock * 1.65f), x = 0f, y, r, ground = 0f;
            if (_kind == "penguin")
            {
                // Kaydıraktan kayar, zıplayarak döner.
                float k = E((u - 0.1f) / 0.38f) * (1f - E((u - 0.55f) / 0.45f)), d = Mathf.Clamp01((u - 0.55f) / 0.45f);
                x = -40f * k; ground = 54f * k; y = ground - s * 0.8f - 9f * Mathf.Abs(Mathf.Sin(2f * Mathf.PI * d)); r = 8f * k + 1.3f * s;
            }
            else if (_kind == "seal") { y = -0.75f * s - 9f * z * Mathf.Abs(Mathf.Sin(2f * Mathf.PI * u)); r = s + 4f * z; }
            else { r = 1.1f * s + 4f * z * Mathf.Sin(2f * Mathf.PI * u); y = -0.8f * s - 3f * z; }
            _host.anchoredPosition = new Vector2(_at.x + x, -_at.y - y);
            _host.localRotation = Quaternion.Euler(0f, 0f, r);
            if (_shadow) _shadow.rectTransform.anchoredPosition = new Vector2(_at.x + x, -_at.y - ground - _size * 0.43f);
        }
    }
}
