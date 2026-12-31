using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Takımadalar bitince kuzeyde kurulan şehir (yapımcı 2026-12-31: "bir yerden sonra şehir kurmaya geçelim"; ChatGPT P05+). Semt de bir
    /// "ada" gibi davranır: bitmeden sonraki açılmaz, kapalı semt bulutludur. Görseller sırası yaklaşınca yüklenir.
    /// </summary>
    public sealed partial class IslandMap
    {
        private const float VoyageSec = 3.2f, VoyageCloud = 1.3f, CityFar = 0.24f, CityBuildZoom = 0.44f;
        private static readonly Vector2 BuildReach = new Vector2(110f, 85f);
        /// <summary>Fok, mağara iskelesinden kıyıyı dolaşarak yeni limana yüzer.</summary>
        private static readonly Vector2[] GuideWay = { new Vector2(15f, -1494f), new Vector2(292f, -1570f), new Vector2(338f, -1910f), new Vector2(0f, -2150f), new Vector2(0f, -2380f) };

        private RectTransform _cityGround, _cityThings, _cityLife;
        private readonly HashSet<int> _loaded = new HashSet<int>();
        private readonly List<CityResident> _residents = new List<CityResident>();
        private RectTransform _guide;
        private TapeCritter _guideRig;

        private static MapArt.Row CityBase(int i) { var d = MapArt.DistrictOf(i); return d.Bases[i - d.First]; }

        private void CityInit()
        {
            _cityGround = Node(_world, "CityGround");
            _cityThings = Node(_world, "CityThings");
            _cityLife = Node(_world, "CityLife");
        }

        /// <summary>Açık semtleri kurar; açık yerde tek yapı kaldıysa sıradaki semti de hazırlar (geçişte takılmasın).</summary>
        private void CityLoad(int upto = -1)
        {
            int left = 0;
            for (int i = 0; i < _built.Length; i++) if (!_built[i] && MapArt.IslandOf(i) == _active) left++;
            upto = Mathf.Max(upto, left <= 1 ? _active + 1 : _active);
            foreach (var d in MapArt.City) if (d.Island <= upto && _loaded.Add(d.Island)) Build(d);
        }

        private void Build(MapArt.District d)
        {
            foreach (var g in d.Ground)
            {
                var slot = Node(_cityGround, "Slot_" + d.Id);
                var a = Item(g);
                a.transform.SetParent(slot, false);
                a.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                a.gameObject.SetActive(false);
                _slot[a] = slot;
                _ground[d.Island].Add(a);
            }
            // Kuzeydeki semt arkadadır. Semt içinde temeli yukarıda olan önce çizilir.
            var things = Node(_cityThings, d.Id);
            things.SetAsFirstSibling();
            var order = new int[d.Rows.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) => d.Bases[a].y.CompareTo(d.Bases[b].y));
            foreach (int n in order)
            {
                var r = d.Rows[n]; var b = d.Bases[n];
                if (r.split)
                {
                    var both = Node(things, "Shade").gameObject.AddComponent<RawImage>();
                    both.raycastTarget = false; both.color = Color.clear;
                    foreach (float s in new[] { -1f, 1f }) Shadow(both.transform, r.x + s * r.w * r.foot, r.y + r.h * 0.4f, r.w * 0.36f, r.w * 0.14f);
                    _shadow[d.First + n] = both;
                }
                else _shadow[d.First + n] = Shadow(things, b.x, b.y + 23f, r.w * 1.28f, r.w * 0.32f);
            }
            foreach (int n in order)
            {
                int i = d.First + n;
                var b = d.Bases[n];
                _base[i] = Img(things, b.art, b.x, b.y, b.w, b.h);
                _pieces[i] = Item(d.Rows[n]);
                _pieces[i].transform.SetParent(things, false);
                _group[i] = _pieces[i].gameObject.AddComponent<CanvasGroup>();
                _group[i].blocksRaycasts = false;
                _home[i] = _pieces[i].rectTransform.anchoredPosition;
                _base[i].gameObject.SetActive(false); _pieces[i].gameObject.SetActive(false); _shadow[i].gameObject.SetActive(false);
            }
            var life = Node(_cityLife, d.Id);
            life.SetAsFirstSibling();
            foreach (var a in d.Animals)
            {
                int p = MapArt.Index(a.unlock);
                if (p >= d.First && p < d.First + d.Rows.Length) _residents.Add(new CityResident(life, a, p, MapArt.Tex("hale"), _residents.Count));
            }
        }

        private static RawImage Shadow(Transform parent, float x, float y, float w, float h)
        {
            var s = Img(parent, "hale", x, y, w, h);
            s.color = new Color(0.204f, 0.149f, 0.137f, 0.44f);
            return s;
        }

        private void CityRefresh() { foreach (var a in _residents) a.Host.gameObject.SetActive(_built[a.Project]); }

        private RawImage _seaImg;
        private int _maskAt = -1;

        /// <summary>
        /// Kıyı maskesi. İlk semte dek ortak çift: A–G 1–7, ilk semt 0. Sonraki semtlerin kendi çifti vardır ve bütün eski yerleri de
        /// kapsar: 1 takımadalar, 2 ilk semt, 3 ikinci semt… (shader 8 kimlik taşır).
        /// </summary>
        private void Mask(int island)
        {
            int k = Mathf.Max(MapArt.IslandCount, island);
            if (k == _maskAt) return;
            _maskAt = k;
            bool own = k > MapArt.IslandCount;
            var d = MapArt.City.Length > 0 ? MapArt.City[k - MapArt.IslandCount] : null;
            string dir = own ? "Sehir/" + d.Id + "/" : "";
            _seaImg.texture = MapArt.Tex(dir + "kiyi");
            _sea.SetTexture("_Ada", MapArt.Tex(dir + "kiyi_ada"));
            _sea.SetVector("_MaskeYeri", new Vector4(1f, d == null ? 1f : 2560f / d.Sea, 0f, 0f));
            Array.Clear(_coast, 0, _coast.Length);
            for (int i = 0; i < k; i++) Coast(i, 1f);
            _sea.SetFloatArray("_Acik", _coast);
        }

        private void Coast(int k, float open)
        {
            if (_maskAt > MapArt.IslandCount) _coast[k < MapArt.IslandCount ? 1 : k - MapArt.IslandCount + 2] = open;
            else if (k <= MapArt.IslandCount) _coast[k < MapArt.IslandCount ? k + 1 : 0] = open;
        }

        private Vector2 CityBuildPan(float z)
        {
            var c = new Vector2(Cam.rows[_active].x, Cam.rows[_active].y); var at = BasePos(_building);
            return PanTo(c + new Vector2(Mathf.Clamp(at.x - c.x, -BuildReach.x, BuildReach.x), Mathf.Clamp(at.y - c.y, -BuildReach.y, BuildReach.y)), z);
        }

        // ---- Adalardan şehre yolculuk -----------------------------------------------------------------------------------------------
        private void VoyageTick()
        {
            float t = _travel, far = 0.22f, near = IslandZoom(_target);
            if (t >= VoyageSec)
            {
                if (_guide) _guide.gameObject.SetActive(false);
                _active = _target; _target = -1; _travel = -1f;
                Open(); Focus(); Refresh(); Settled?.Invoke();
                return;
            }
            var a = Cam.rows[_active]; var b = Cam.rows[_target];
            _zoom = t < 2f ? Mathf.Lerp(_fromZoom, far, E(t / 0.55f)) : Mathf.Lerp(far, near, E((t - 2f) / 1.1f));
            _pan = PanTo(Vector2.Lerp(new Vector2(a.x, a.y), new Vector2(b.x, b.y), E((t - 0.4f) / 1.8f)), _zoom);
            Apply();
            float k = E((t - 1.45f) / 0.6f);
            foreach (var g in _ground[_target]) g.GetComponent<CanvasGroup>().alpha = k;
            Coast(_target, E((t - 1.6f) / 0.7f));
            _sea.SetFloatArray("_Acik", _coast);
            Guide(t);
        }

        private void Guide(float t)
        {
            if (!_guide)
            {
                _guide = Node(_cityLife, "Guide");
                _guide.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                _guideRig = CityResident.Rig(_guide, "seal", 170f, 5400);
            }
            _guide.SetAsLastSibling();
            _guide.gameObject.SetActive(true);
            var at = Along(GuideWay, E((t - 0.25f) / 2.6f));
            _guide.anchoredPosition = new Vector2(at.x, -at.y + 7f * Mathf.Sin(t * 7f));
            _guide.localRotation = Quaternion.Euler(0f, 0f, 7f * Mathf.Sin(t * 5f));
            _guide.GetComponent<CanvasGroup>().alpha = Mathf.Min(Mathf.Clamp01(t / 0.25f), Mathf.Clamp01((VoyageSec - t) / 0.3f));
            _guideRig.Tick(Time.deltaTime);
        }

        /// <summary>Çizgi üzerinde uzunlukla orantılı nokta.</summary>
        internal static Vector2 Along(Vector2[] way, float u)
        {
            float all = 0f;
            for (int i = 1; i < way.Length; i++) all += Vector2.Distance(way[i - 1], way[i]);
            float left = Mathf.Clamp01(u) * all;
            for (int i = 1; i < way.Length; i++)
            {
                float d = Vector2.Distance(way[i - 1], way[i]);
                if (left <= d) return Vector2.Lerp(way[i - 1], way[i], d > 0f ? left / d : 0f);
                left -= d;
            }
            return way[way.Length - 1];
        }
    }

    /// <summary>Şehrin sakini: oyundaki mimikli iskelet, yapısı kurulunca kendi yolunda gidip gelir; dokununca bir kez sevinir.</summary>
    public sealed class CityResident
    {
        private const float Pause = 0.35f, Joy = 1.55f, Rest = 4f, RigPx = 492f;
        public readonly int Project;
        public readonly float Size;
        public readonly RectTransform Host;
        public readonly string Kind;
        /// <summary>Final gösterisinde durduğu yer.</summary>
        public Vector2? Pin;
        public Vector2 World { get; private set; }
        private readonly TapeCritter _rig;
        private readonly Vector2[] _way;
        private readonly float _sec;
        private readonly bool _swims;
        private float _clock, _since = 10f;
        private bool _cheer;

        public static TapeCritter Rig(RectTransform host, string kind, float size, int seed)
        {
            var c = new TapeCritter(host, kind, true, seed);
            c.Root.anchorMin = c.Root.anchorMax = new Vector2(0.5f, 0.5f);
            c.Root.anchoredPosition = Vector2.zero;
            c.Root.localScale = Vector3.one * (size / RigPx);
            foreach (var g in c.Root.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            return c;
        }

        public CityResident(Transform parent, MapArt.Resident r, int project, Texture halo, int order)
        {
            Project = project; Kind = r.species; Size = Mathf.Max(r.w, r.h) * 1.15f;
            _sec = Mathf.Max(1f, r.secondsOneWay); _swims = r.mode == "swim"; _clock = order * 1.7f;
            _way = Array.ConvertAll(r.path, p => new Vector2(p.x, p.y));
            Host = UiFactory.Rect("Resident_" + r.species, parent);
            Host.sizeDelta = Vector2.one * Size;
            if (!_swims)
            {
                var s = UiFactory.Rect("Shadow", Host).gameObject.AddComponent<RawImage>();
                s.texture = halo; s.raycastTarget = false; s.color = new Color(0.08f, 0.06f, 0.1f, 0.45f);
                s.rectTransform.sizeDelta = new Vector2(Size, Size * 0.24f);
                s.rectTransform.anchoredPosition = new Vector2(0f, -Size * 0.43f);
            }
            _rig = Rig(Host, r.species, Size, 5301 + order);
            Place();
        }

        public void Cheer(bool now = false)
        {
            if (_since < Rest && !now) return;
            _since = 0f; _cheer = true;
            _rig.Rescue();
        }

        /// <param name="still">Kurulum sırasında yolunda bekler.</param>
        public void Tick(float dt, bool still)
        {
            _since += dt;
            if (!still && !_cheer) _clock += dt;
            if (_cheer) { _rig.RescuePhase(Mathf.Clamp01(_since / Joy)); if (_since >= Joy) { _cheer = false; _rig.ResetNeutral(); } }
            _rig.Tick(dt);
            Place();
        }

        private void Place()
        {
            float leg = _sec + Pause, t = _clock % (2f * leg), u = t < leg ? t / _sec : 1f - (t - leg) / _sec;
            World = Pin ?? IslandMap.Along(_way, u);
            bool moving = u > 0f && u < 1f;
            float hop = _cheer ? Size * 0.16f * Mathf.Abs(Mathf.Sin(Mathf.PI * 2f * Mathf.Clamp01(_since / Joy))) : !moving ? 0f : _swims ? 2.5f * Mathf.Sin(_clock * 2.1f) : 3f * Mathf.Abs(Mathf.Sin(_clock * 5f));
            Host.anchoredPosition = new Vector2(World.x, -World.y);
            _rig.Root.anchoredPosition = Vector2.up * hop;
            _rig.Root.localRotation = Quaternion.Euler(0f, 0f, !moving ? 0f : _swims ? 4f * Mathf.Sin(_clock * 1.6f) : 3.5f * Mathf.Sin(_clock * 5f));
        }
    }
}
