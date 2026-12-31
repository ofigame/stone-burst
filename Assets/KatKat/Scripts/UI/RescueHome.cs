using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Ana sayfa: harita bütün ekranı kaplar (<see cref="IslandMap"/>), düğmeler denizin üstünde yüzer ("Yüzen Cam", yapımcı onayı
    /// 2026-12-31; ChatGPT P09, docs/varliklar/bant/anasayfa_p09). İnşaat kartı yalnız çekice dokununca ya da zaferdeki KUR'dan gelince
    /// açılır; bölüm eşiği açılmamışsa kart hangi bölümün biteceğini söyler. SB Gold yalnız KUR'a basınca harcanır (<see cref="Buy"/>).
    /// Yerleşim Rescue/Home/yerlesim.json, 1080×2340 maket biriminde. Önceki şeritli görünüm: docs/varliklar/bant/anasayfa_p04_yedek.
    /// </summary>
    public sealed class RescueHome : TapeHomeBase
    {
        public sealed class State
        {
            public int Lives, Gold, Stars, Next, Rank, AquaGold;
            /// <summary>En son geçilmiş bölüm (projelerin bölüm eşiği buna bakar).</summary>
            public int Completed;
            /// <summary>Kurulmuş projeler (MapArt.Projects dizini).</summary>
            public bool[] Built;
            /// <summary>Zafer penceresindeki KUR'dan gelindi: onay kartı açık başlar.</summary>
            public bool Confirm;
            /// <summary>İlk kurulumun el işareti gösterilsin.</summary>
            public bool Guide;
        }

        public enum Stage { Done, Locked, Short, Ready }

        public Action Play, Aquarium, Regions, Settings, Lives, Gold, Ranking;
        /// <summary>KUR: bedeli alır ve kaydeder; başarısızsa false (kurulum başlamaz).</summary>
        public Func<int, bool> Buy;
        /// <summary>Güncel bakiye: mağaza, sandık ya da akvaryum değiştirirse kart kendini yeniler.</summary>
        public Func<int> GoldNow;
        /// <summary>Kurulum (ve ada geçişi) bitti.</summary>
        public Action Finished;
        /// <summary>Denetleyicideki ses ayarı.</summary>
        public bool Sound = true;

        [Serializable] private sealed class Row { public string id, art, key, anchor, group, color; public float x, y, w, h, font, min, stroke; }
        [Serializable] private sealed class Sheet { public Row[] rows, touch; }

        private const float W0 = 1080f, H0 = 2340f, MapUnit = W0 / 436f;
        private const float TopFree = 410f, BottomFree = 300f, CardFree = 660f;

        private RectTransform _root, _uiRoot;
        private IslandMap _map;
        private readonly Dictionary<string, Graphic> _g = new Dictionary<string, Graphic>();
        private readonly Dictionary<string, string> _txt = new Dictionary<string, string>();
        private Sheet _ui;
        private AudioSource _speaker;
        private Button _build;

        private State _s;
        private bool _ready, _ask, _lack, _touched;
        private float _u, _w, _h, _top, _bottom, _idle, _askAt = 9f, _still, _fontScale;
        private Vector2 _last;
        private Rect _safe;

        public bool Running => _map && _map.Busy;
        public bool AskOpen => _ask;
        public IslandMap Map => _map;
        public int BuiltNow { get { int n = 0; if (_s?.Built != null) foreach (var b in _s.Built) if (b) n++; return n; } }

        private static bool Reduced => SatinPanel.ReducedMotion || Motion.Reduced;

        public static RescueHome Create(RectTransform parent)
        {
            var go = new GameObject("RescueHome", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<RescueHome>();
            h.Init();
            return h;
        }

        // ---- Kurulum ----------------------------------------------------------------------------------------------------------------
        private static Color C(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.white;

        private T Add<T>(string id, Transform parent) where T : Graphic
        {
            var o = new GameObject(id, typeof(RectTransform));
            o.transform.SetParent(parent, false);
            var v = o.AddComponent<T>();
            v.raycastTarget = false;
            v.rectTransform.anchorMin = v.rectTransform.anchorMax = v.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _g[id] = v;
            return v;
        }

        private static RectTransform Group(string name, Transform parent)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            return UiFactory.Stretch(rt);
        }

        private void Label(Row r)
        {
            var a = UiFactory.Text(r.id, _uiRoot, "", 24, C(r.color), TextAnchor.MiddleCenter);
            a.rectTransform.anchorMin = a.rectTransform.anchorMax = a.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            a.raycastTarget = false;
            a.textWrappingMode = TextWrappingModes.NoWrap;
            a.enableAutoSizing = true;
            if (r.color.StartsWith("#F")) { UiTypography.StyleTitle(a, C("#062F43")); Bold(a, r.stroke >= 4f); }
            _g[r.id] = a;
        }

        private static Material _bold, _heavy;
        /// <summary>Tok yazı: dış çizgi harfin içini inceltmesin. Doğrudan haritanın üstünde duran yazılar kalın konturludur.</summary>
        internal static void Bold(TextMeshProUGUI a, bool heavy)
        {
            var m = heavy ? _heavy : _bold;
            if (!m)
            {
                m = new Material(a.fontSharedMaterial) { name = heavy ? "KatKat SDF Rescue Heavy" : "KatKat SDF Rescue", hideFlags = HideFlags.DontSave };
                m.SetFloat(ShaderUtilities.ID_FaceDilate, heavy ? 0.46f : 0.2f);
                if (heavy) m.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.42f);
                if (heavy) _heavy = m; else _bold = m;
            }
            a.fontSharedMaterial = m;
            a.UpdateMeshPadding();
        }

        private void Set(string id, string s)
        {
            if (_txt.TryGetValue(id, out var old) && old == s) return;
            _txt[id] = s;
            Loc.Set((TextMeshProUGUI)_g[id], s);
        }

        private static Texture2D Tex(string file)
        {
            var t = Resources.Load<Texture2D>(RescueArt.Dir + "Home/" + file);
            if (!t) Debug.LogError("[KatKat] Kurtarma Merkezi görseli yok: " + file);
            return t;
        }

        private RawImage Pic(string id, Texture t)
        {
            var g = Add<RawImage>(id, _uiRoot);
            g.texture = t;
            var s = g.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0f, 0.085f, 0.17f, 0.3f); s.effectDistance = new Vector2(0f, -6f);
            return g;
        }

        /// <summary>Görünmez dokunma alanı.</summary>
        private sealed class Hit : Graphic
        {
            public override void SetMaterialDirty() { }
            public override void SetVerticesDirty() { }
            protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();
        }

        /// <summary>Kurulum ve ada geçişi sürerken düğmeler kısa süre kilitlidir.</summary>
        private Button Link(string id, Action act)
        {
            var a = Add<Hit>("hit_" + id, _uiRoot);
            a.raycastTarget = true;
            var b = a.gameObject.AddComponent<Button>();
            b.targetGraphic = a;
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { _touched = true; if (!Running) act(); });
            return b;
        }

        private void Init()
        {
            _root = (RectTransform)transform;
            _map = IslandMap.Create(_root);
            _map.Picked = _ => { _touched = true; Ask(true); };
            _map.Waiting = _ => { _touched = true; if (Now(out var _) == Stage.Locked) Ask(true); else { Ask(false); _map.Home(); } }; // sırası gelmeyen temel: kamera çekice döner
            _map.Cleared = () => { _touched = true; Ask(false); };
            _map.Cue = Cue;
            _map.Settled = Settled;
            _uiRoot = Group("UI", _root);
            _ui = JsonUtility.FromJson<Sheet>(Resources.Load<TextAsset>(RescueArt.Dir + "Home/yerlesim").text);
            foreach (var r in _ui.rows)
                if (string.IsNullOrEmpty(r.art)) Label(r); else Pic(r.id, Tex(r.art));
            _g["buildPanel"].raycastTarget = _g["shortBg"].raycastTarget = true; // karta dokunmak onu kapatmasın
            var ingot = Resources.Load<Sprite>("Tape/Okyanus/win/odul_gold");
            Pic("aquaGold", ingot ? ingot.texture : null);
            Label(new Row { id = "aquaGoldText", color = "#FFF2A8", font = 48f, min = 26f });

            foreach (var t in _ui.touch)
            {
                string id = t.id;
                var b = Link(id, () => Press(id));
                if (id == "build") _build = b;
            }
            foreach (var id in new[] { "shine0", "shine1" }) Add<RawImage>(id, _uiRoot).texture = Resources.Load<Texture2D>("Tape/Art/P12/glintGold");
            Pic("hand", Resources.Load<Texture2D>("Tape/Art/Tutorial/TutorialHand_Drag"));

            _speaker = gameObject.AddComponent<AudioSource>();
            _speaker.playOnAwake = false; _speaker.spatialBlend = 0f;
            _ready = true;
        }

        private void Press(string id)
        {
            switch (id)
            {
                case "play": Play?.Invoke(); break;
                case "aquarium": Aquarium?.Invoke(); break;
                case "regions": Regions?.Invoke(); break;
                case "settings": Settings?.Invoke(); break;
                case "lives": Lives?.Invoke(); break;
                case "gold": Gold?.Invoke(); break;
                case "rank": Ranking?.Invoke(); break;
                case "build": Build(); break;
            }
        }

        // ---- Durum ------------------------------------------------------------------------------------------------------------------
        /// <summary>Sıradaki proje ve durumu.</summary>
        public Stage Now(out MapArt.Row p)
        {
            int i = MapArt.Next(_s.Built);
            p = i < 0 ? null : MapArt.Projects[i];
            return i < 0 ? Stage.Done : _s.Completed < p.level ? Stage.Locked : _s.Gold < p.gold ? Stage.Short : Stage.Ready;
        }

        public void Show(State s)
        {
            _s = s;
            _speaker.Stop();
            _still = 0f; _touched = false; _ask = false;
            Set("livesCount", s.Lives.ToString());
            Set("rankCount", s.Rank > 0 ? s.Rank.ToString() : "—");
            Set("playTitle", Loc.Auto("OYNA"));
            Set("aquariumLabel", Loc.Auto("Akvaryum"));
            Set("regionsLabel", Loc.Auto("Bölgeler"));
            Set("buildTitle", Loc.Auto("KUR"));
            Set("starsCount", s.Stars.ToString());
            Set("playLevel", Loc.AutoF("Bölüm {0}", s.Next));
            SetAquaGold(s.AquaGold);
            Place(); // harita kadrajı yerleşimden gelir
            _map.Show(s.Built, s.Completed);
            Card();
            if (s.Confirm && Now(out _) == Stage.Ready) Ask(true);
            Draw();
        }

        /// <summary>Semt adı, SB Gold ve inşaat kartı.</summary>
        private void Card()
        {
            Set("goldCount", _s.Gold.ToString());
            Set("district", Loc.Auto(_map.ActiveIsland < MapArt.IslandCount ? "Kurtarma Merkezi" : MapArt.City[_map.ActiveIsland - MapArt.IslandCount].Name));
            var st = Now(out var p);
            _map.Hammer(st == Stage.Ready);
            _build.interactable = st == Stage.Ready;
            if (p == null) return;
            string count = MapArt.Count(_s.Built);
            Set("buildName", Loc.Auto(p.role)); Set("shortName", Loc.Auto(p.role));
            Set("buildPrice", p.gold.ToString()); Set("shortPrice", p.gold.ToString());
            Set("buildCount", count); Set("shortProgress", count);
            Set("shortMessage", st == Stage.Locked ? Loc.AutoF("{0}. bölümü bitir", p.level) : st == Stage.Short ? Loc.AutoF("{0} SB Gold eksik", p.gold - _s.Gold) : "");
            if (_ask) _lack = st != Stage.Ready;
        }

        private void Ask(bool open)
        {
            var st = Now(out _);
            if (open) open = !Running && st != Stage.Done;
            if (open == _ask) return;
            _ask = open;
            if (open) _lack = st != Stage.Ready;
            _askAt = 0f; _still = 0f;
            if (open) _map.Home();
            _map.Reveal(open ? MapArt.Next(_s.Built) : -1, _bottom + CardFree * _u - _h / 2f);
            Draw();
        }

        private void Build()
        {
            int i = MapArt.Next(_s.Built);
            if (!_ask || Running || Now(out var p) != Stage.Ready || Buy == null || !Buy(i)) return;
            _s.Gold -= p.gold; _s.Guide = false;
            Set("goldCount", _s.Gold.ToString());
            Ask(false);
            _map.Build(i);
            _s.Built[i] = true;
            Draw();
        }

        private void Settled()
        {
            Card();
            _still = 0f;
            Draw();
            Finished?.Invoke();
        }

        private void Cue(string name)
        {
            if (!Sound || !Application.isPlaying) return;
            var c = Resources.Load<AudioClip>(RescueArt.Dir + "Sfx/" + name);
            if (c) _speaker.PlayOneShot(c);
        }

        /// <summary>Sunucudan gelen gerçek dünya sırası (0: bilinmiyor).</summary>
        public void SetRank(int rank) { if (_s == null) return; _s.Rank = rank; Set("rankCount", rank > 0 ? rank.ToString() : "—"); }

        public override void SetPosition(float p) { }

        public override void SetAquaGold(int gold)
        {
            if (_s != null) _s.AquaGold = gold;
            Set("aquaGoldText", gold > 0 ? "+" + gold : "");
        }

        private void Update() => Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f));

        public override void Tick(float dt)
        {
            if (!_ready || _s == null) return;
            _idle += dt; _still += dt; _askAt += dt;
            if (!Running && GoldNow != null && GoldNow() != _s.Gold) { _s.Gold = GoldNow(); Card(); Draw(); }
            bool was = Running;
            _map.Tick(dt);
            bool hand = _s.Guide && !_touched;
            if (was || _askAt < 0.4f || _s.AquaGold > 0 || hand || _g["hand"].enabled || CanvasSize() != _last || SafeAreaFitter.CurrentNormalizedRaw() != _safe) Draw();
            Pulse();
        }

        // P12: kalp iki vuruşla atar, ardından külçe büyüyüp küçülür ve üstünden iki yıldız ışığı geçer; ikisi aynı anda atmaz.
        private const float BeatLoop = 3.2f;
        private static readonly Vector2[] HeartBeat = { new Vector2(0f, 1f), new Vector2(0.15f, 1.105f), new Vector2(0.285f, 1f), new Vector2(0.41f, 1.055f), new Vector2(0.64f, 1f) };
        private static readonly Vector2[] GoldBeat = { new Vector2(1.4f, 1f), new Vector2(1.67f, 1.075f), new Vector2(2.06f, 1f) };

        private static float Beat(Vector2[] keys, float t)
        {
            for (int i = 1; i < keys.Length; i++)
                if (t >= keys[i - 1].x && t < keys[i].x) return Mathf.Lerp(keys[i - 1].y, keys[i].y, Mathf.SmoothStep(0f, 1f, (t - keys[i - 1].x) / (keys[i].x - keys[i - 1].x)));
            return 1f;
        }

        private void Pulse()
        {
            float t = Reduced ? 0f : _idle % BeatLoop;
            float h = Beat(HeartBeat, t), g = Beat(GoldBeat, t);
            _g["livesIcon"].rectTransform.localScale = new Vector3(h, h, 1f);
            var gold = _g["goldIcon"].rectTransform;
            gold.localScale = new Vector3(g, g, 1f);
            Shine("shine0", gold, 0.69f, 0.09f, (t - 1.5f) / 0.47f, 104f);
            Shine("shine1", gold, 0.29f, 0.40f, (t - 1.84f) / 0.38f, 62f);
        }

        private void Shine(string id, RectTransform gold, float fx, float fy, float p, float size)
        {
            var a = _g[id];
            bool on = p > 0f && p < 1f && !Reduced;
            if (a.enabled != on) a.enabled = on;
            if (!on) return;
            float s = Mathf.Sin(p * Mathf.PI) * size * _u * 1.6f; // görselin ışıması boş kenarlı: görünen yıldız istenen boyda olsun
            var rt = a.rectTransform;
            rt.anchoredPosition = gold.anchoredPosition + new Vector2((fx - 0.5f) * gold.sizeDelta.x, (0.5f - fy) * gold.sizeDelta.y);
            rt.sizeDelta = new Vector2(s, s);
            rt.localRotation = Quaternion.Euler(0f, 0f, 40f * (p - 0.5f));
        }

        // ---- Çizim ------------------------------------------------------------------------------------------------------------------
        private float X(float x) => _w * (_safe.xMin + _safe.xMax) * 0.5f + (x - W0 / 2f) * _u;
        private float YB(float y) => _h - _bottom - (H0 - y) * _u;

        private Vector2 CanvasSize()
        {
            var c = GetComponentInParent<Canvas>();
            return c ? ((RectTransform)c.rootCanvas.transform).rect.size : _root.rect.size;
        }

        /// <summary>Kök güvenli alanın içinde olsa da bütün ekranı kaplar.</summary>
        private void FillScreen()
        {
            var c = GetComponentInParent<Canvas>();
            var parent = (RectTransform)_root.parent;
            if (!c || !parent) { UiFactory.Stretch(_root); return; }
            var k = new Vector3[4];
            ((RectTransform)c.rootCanvas.transform).GetWorldCorners(k);
            Vector2 a = parent.InverseTransformPoint(k[0]), b = parent.InverseTransformPoint(k[2]);
            _root.anchorMin = Vector2.zero; _root.anchorMax = Vector2.one;
            _root.offsetMin = a - parent.rect.min;
            _root.offsetMax = b - parent.rect.max;
        }

        private void Pos(string id, float x, float y, float width, float height, float opacity = 1f, float pop = 1f)
        {
            var a = _g[id];
            bool on = opacity > 0.001f && height > 0.001f && width > 0.001f;
            if (a.enabled != on) a.enabled = on;
            if (!on) return;
            var rt = a.rectTransform;
            rt.anchoredPosition = new Vector2(x - _w / 2f, _h / 2f - y);
            var size = new Vector2(width, height);
            if (rt.sizeDelta != size) rt.sizeDelta = size;
            rt.localScale = new Vector3(pop, pop, 1f);
            var col = a.color;
            float al = Mathf.Clamp01(opacity);
            if (!Mathf.Approximately(col.a, al)) { col.a = al; a.color = col; }
        }

        /// <summary>Ekran ölçüsü ve haritanın serbest alanı (başlığın altı – alt düğmelerin üstü; kart açılınca harita yukarı kayar).</summary>
        private bool Place()
        {
            FillScreen();
            _last = CanvasSize(); _safe = SafeAreaFitter.CurrentNormalizedRaw();
            _w = _last.x; _h = _last.y;
            if (_w < 1f || _h < 1f) return false;
            _top = _h * (1f - _safe.yMax); _bottom = _h * _safe.yMin;
            _u = Mathf.Min(_w * _safe.width / W0, (_h - _top - _bottom) / 1900f);
            float y0 = _top + TopFree * _u, y1 = _h - _bottom - BottomFree * _u, wide = 1030f * _u;
            _map.SetView(new Rect(-wide / 2f, _h / 2f - y1, wide, y1 - y0), _u * MapUnit);
            if (!Mathf.Approximately(_fontScale, _u))
            {
                _fontScale = _u;
                foreach (var r in _ui.rows) if (_g[r.id] is TextMeshProUGUI t) Size(t, r.font, r.min);
                Size((TextMeshProUGUI)_g["aquaGoldText"], 48f, 26f);
            }
            return true;
        }

        private void Size(TextMeshProUGUI t, float max, float min) { t.fontSizeMax = max * _u; t.fontSizeMin = min * _u * (Loc.IsRtl ? 0.8f : 1f); }

        /// <summary>Maket kutusu (sol üst köşe); üstteki satırlar güvenli üste, diğerleri güvenli alta bağlıdır.</summary>
        private void Box(string id, bool top, float x, float y, float w, float h, float alpha = 1f, float pop = 1f)
        {
            float cy = y + h / 2f;
            if (Loc.IsRtl && _g[id] is TextMeshProUGUI) h *= 1.5f; // Arapça satır yüksekliği büyük: kutu, yazıyı küçültmesin
            Pos(id, X(x + w / 2f), top ? _top + cy * _u : YB(cy), w * _u, h * _u, alpha, pop);
        }

        private void Draw()
        {
            if (!_ready || _s == null || !Place()) return;
            float open = Reduced ? (_ask ? 1f : 0f) : _ask ? Mathf.Clamp01(_askAt / 0.15f) : 1f - Mathf.Clamp01(_askAt / 0.1f);
            float drop = _ask ? 20f * (1f - open) : 0f;
            foreach (var r in _ui.rows)
            {
                bool card = r.group == "card" || r.group == "short";
                Box(r.id, r.anchor == "top", r.x, r.y + (card ? drop : 0f), r.w, r.h, !card ? 1f : r.group == "short" == _lack ? open : 0f);
            }
            foreach (var t in _ui.touch) Box("hit_" + t.id, t.anchor == "top", t.x, t.y, t.w, t.h, t.id != "build" || _ask && !_lack ? 1f : 0f);

            float aq = _s.AquaGold > 0 ? 1f : 0f, beat = 1f + (Reduced ? 0f : 0.07f * Mathf.Sin(_idle * 4f));
            Box("aquaGold", false, 176f, 2042f, 108f, 74f, aq, beat);
            Box("aquaGoldText", false, 160f, 2100f, 140f, 62f, aq);
            Hand(Now(out _));
        }

        /// <summary>İlk kurulum: bir süre dokunulmazsa el, çekici (kart açıksa KUR'u) iki vuruşla gösterir; ilk dokunuşta kaybolur.</summary>
        private void Hand(Stage st)
        {
            if (!_s.Guide || _touched && !_ask || st != Stage.Ready || Running || _still < 1.2f) { Pos("hand", 0f, 0f, 0f, 0f, 0f); return; }
            float t = (_still - 1.2f) % 1.9f, press = Reduced || t > 1.44f ? 0f : Mathf.Abs(Mathf.Sin(t / 0.72f * Mathf.PI));
            Vector2 at;
            if (_ask) at = new Vector2(X(726f), YB(1892f));
            else { var c = _map.SiteOnCanvas(MapArt.Next(_s.Built)); at = new Vector2(_w / 2f + c.x, _h / 2f - c.y); }
            float w = 104f * _u, h = 131f * _u;
            Pos("hand", at.x + 0.2f * w, at.y + 0.45f * h + 22f * _u * (1f - press), w, h, Mathf.Clamp01((_still - 1.2f) / 0.25f));
        }

        // ---- Test ve görüntü --------------------------------------------------------------------------------------------------------
        public void PressBuildForTest() => Build();
        public void TapForTest(int project) => _map.TapForTest(project);
        public bool BuildEnabledForTest => _ask && _build.interactable;
    }
}
