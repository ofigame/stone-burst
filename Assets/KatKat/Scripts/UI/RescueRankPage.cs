using System;
using System.Collections.Generic;
using KatKat.Game;
using KatKat.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Sıralama sayfası, Yüzen Cam dili (ChatGPT P11 + P12, 2026-12-31; docs/varliklar/bant/siralama_p11, combo_p12). Yerleşim Rescue/Rank/yerlesim.json,
    /// 1080×2340 maket biriminde. Podyum, ilk 10 ve altta sabit "Senin sıran"; yalnız sunucudan gelen gerçek kayıtlar. Listenin yerine geçen
    /// durumlar: internet yok, yükleniyor, 10 bölüm bitmedi, ad yazıp katılma, boş. Sıra iyileşince alt kart bir kez kutlar.
    /// Arapçada sütunlar ve düğmeler aynalanır; podyum dizilimi aynı kalır.
    /// </summary>
    public sealed class RescueRankPage : MonoBehaviour
    {
        /// <summary>Sayfanın düğmeleri. Join null ise ad alanı yerine tek düğme (<see cref="Login"/>); Connect null ise ikincil düğme yok.</summary>
        public sealed class Actions
        {
            public Action Back, Retry, Login;
            public Action<LeaderboardScope> Tab;
            /// <summary>Ad ile katılma; başarısızsa false gelir (sayfa açık kalır).</summary>
            public Action<string, Action<bool>> Join;
            public Action<Action<bool>> Connect;
            public string Name;
        }

        [Serializable] private class El { public string id, art, key, anchor, group, color; public float x, y, w, h, font, min, stroke; }
        [Serializable] private class Sheet { public El[] rows; }

        private const float W0 = 1080f, H0 = 2340f, ScrollTop = 331f, FootH = 295f, Fill = 788f;
        private static Sheet _sheet;
        private static readonly HashSet<string> Shared = new HashSet<string> { "aqua", "cup", "deep", "logo", "play", "star" };

        private RectTransform _root, _top, _bottom, _mid, _view, _content;
        private RawImage _bay;
        private readonly Dictionary<string, Graphic> _g = new Dictionary<string, Graphic>();
        private TMP_InputField _input;
        private Vector2 _last;
        private Rect _safe;
        private float _rise = -1f;
        private bool _busy, _dead;
        private string _country;

        public static RescueRankPage Create(RectTransform parent, MenuView.RankScreenModel m, bool signIn, Actions act)
        {
            var go = new GameObject("RescueRank", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<RescueRankPage>();
            p.Build(m, signIn, act);
            return p;
        }

        private static Color C(string h) => ColorUtility.TryParseHtmlString(h, out var c) ? c : Color.white;
        private static string N(int n) => n.ToString("N0", Loc.Culture);
        private static Sprite Art(string f) => RescueArt.Sliced((Shared.Contains(f) ? "Home/" : "Rank/") + f, f == "panel" ? new Vector4(70f, 70f, 70f, 70f) : Vector4.zero);
        private static bool Reduced => SatinPanel.ReducedMotion || Motion.Reduced;

        private RectTransform Holder(string name, Vector2 anchor)
        {
            var r = UiFactory.Rect(name, _root);
            r.anchorMin = r.anchorMax = r.pivot = anchor;
            r.sizeDelta = Vector2.zero;
            return r;
        }

        private void Build(MenuView.RankScreenModel m, bool signIn, Actions act)
        {
            _sheet ??= JsonUtility.FromJson<Sheet>(Resources.Load<TextAsset>(RescueArt.Dir + "Rank/yerlesim").text);
            var res = m.Result;
            var top = res != null && res.Status == LeaderboardStatus.Ready ? res.Top : null;
            int n = top != null ? Mathf.Min(10, top.Count) : 0;
            var self = res?.Self ?? m.Self;
            bool ranked = !signIn && !m.Loading && self != null && self.Rank > 0 && self.Score > 0;
            bool noNet = Application.internetReachability == NetworkReachability.NotReachable && !Application.isBatchMode;
            string state = noNet && n == 0 ? "offline" : m.Completed < m.MinLevels ? "unlock" : signIn ? "register" : m.Loading ? "loading"
                : n > 0 ? "list" : res != null && res.Status == LeaderboardStatus.Empty ? "empty" : "offline";
            string offline = Loc.Auto("İnternet bağlantısı yok");
            bool retry = true;
            if (state == "offline" && !noNet && res != null)
                switch (res.Status)
                {
                    case LeaderboardStatus.NoCountry: offline = Loc.T("rank.nocountry"); retry = false; break;
                    case LeaderboardStatus.NotConnected: offline = Loc.T("rank.offline"); break;
                    case LeaderboardStatus.Error: offline = Loc.T("rank.error"); break;
                }
            _country = m.CountryCode;
            bool world = m.Scope == LeaderboardScope.World, form = act.Join != null;
            bool rise = ranked && Improved(m, self.Rank);

            _root = (RectTransform)transform;
            UiFactory.Stretch(_root);
            _bay = UiFactory.Rect("Sea", _root).gameObject.AddComponent<RawImage>();
            _bay.texture = Resources.Load<Texture2D>(RescueArt.Dir + "Rank/sea");
            UiFactory.Stretch(_bay.rectTransform);
            _view = UiFactory.Rect("List", _root);
            _content = UiFactory.Rect("Rows", _view);
            _content.anchorMin = _content.anchorMax = _content.pivot = new Vector2(0.5f, 1f);
            _content.sizeDelta = new Vector2(W0, 871f - ScrollTop + 220f + 132f * n + 10f);
            var hit = _view.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            _view.gameObject.AddComponent<RectMask2D>();
            var sc = _view.gameObject.AddComponent<ScrollRect>();
            sc.content = _content; sc.viewport = _view; sc.horizontal = false; sc.movementType = ScrollRect.MovementType.Clamped;
            _view.gameObject.SetActive(state == "list");
            _mid = Holder("Middle", new Vector2(0.5f, 0.5f));
            _top = Holder("Top", new Vector2(0.5f, 1f));
            _bottom = Holder("Bottom", new Vector2(0.5f, 0f));

            foreach (var e in _sheet.rows)
            {
                if (e.id == "bg") continue;
                if (e.group == "list" && state != "list" || e.group == "state" && state == "list") continue;
                if ((e.group == "register" || e.group == "empty" || e.group == "offline" || e.group == "loading" || e.group == "unlock") && e.group != state) continue;
                if (e.group == "ranked" && !ranked || e.group == "unranked" && ranked || e.group == "rise" && !rise) continue;
                if ((e.id == "retry" || e.id == "retryText") && !retry) continue;
                if ((e.id == "input" || e.id == "placeholder") && !form || (e.id == "act1" || e.id == "cap1") && act.Connect == null) continue;
                if ((e.id == "slot" || e.id == "flag") && !RankFace.Flag(m.CountryCode)) continue;
                float dx = 0f;
                LeaderboardEntry who = e.group == "ranked" ? self : null;
                if (e.group == "list")
                {
                    int pod = e.id.StartsWith("pod") || e.id.StartsWith("place") || e.id.StartsWith("leader") || e.id.StartsWith("points") ? e.id[e.id.Length - 1] - '0' : e.id.StartsWith("portrait") ? e.id[8] - '0' : e.id == "trophy" ? 1 : 0;
                    if (pod > n) continue;
                    if (pod > 0) { who = top[pod - 1]; if (n == 2) dx = pod == 1 ? -167f : 501f; }
                    int row = e.id.StartsWith("row") ? e.id[3] - '0' : e.id.Length > 2 && e.id[0] == 'r' && char.IsDigit(e.id[1]) ? e.id[1] - '0' : -1;
                    if (row >= n) continue;
                    if (row >= 0) who = top[row];
                }
                var g = Make(e, who, dx);
                switch (e.id)
                {
                    case "back": Hit(g, act.Back); if (Loc.IsRtl) g.rectTransform.localScale = new Vector3(-1f, 1f, 1f); break;
                    case "tab0": Tab(g, world); Hit(g, () => { if (!world) act.Tab?.Invoke(LeaderboardScope.World); }); break;
                    case "tab1": Tab(g, !world); Hit(g, () => { if (world) act.Tab?.Invoke(LeaderboardScope.Country); }); break;
                    case "title": Say(g, Loc.Auto("Sıralama")); break;
                    case "tabText0": Caption(g, world); Say(g, Loc.Auto("Dünya")); break;
                    case "tabText1": Caption(g, !world); Say(g, string.IsNullOrEmpty(m.CountryName) ? Loc.Auto("Ülke") : m.CountryName); break;
                    case "panel": Size(g, e, 0f, 220f + 132f * n); break;
                    case "top": Say(g, Loc.Auto("İLK 10")); break;
                    case "labelrank": Say(g, "#"); break;
                    case "labelname": Say(g, Loc.Auto("Oyuncu")); break;
                    case "labellevel": Say(g, Loc.Auto("Bölüm")); break;
                    case "labelstars": Say(g, Loc.Auto("Yıldız")); break;
                    case "labelscore": Say(g, Loc.Auto("Puan")); break;
                    case "mine": Say(g, Loc.Auto("Senin sıran")); break;
                    case "noRank": Say(g, state == "loading" ? Loc.Auto("Yükleniyor…") : state == "offline" ? "—" : Loc.Auto("Henüz sıralaman yok")); break;
                    case "up": Say(g, Loc.Auto("Sıran yükseldi!")); break;
                    case "register": Say(g, Loc.Auto("Sıralamaya katıl")); break;
                    case "placeholder": Say(g, Loc.T("acct.name.hint")); Field((Image)_g["input"], (TextMeshProUGUI)g, act.Name); break;
                    case "cap0": Say(g, form ? Loc.Auto("Katıl") : Loc.T("acct.signin.rank")); break;
                    case "act0": Hit(g, () => Join(act)); break;
                    case "act1": Hit(g, () => { if (_busy) return; _busy = true; act.Connect(ok => { if (!_dead) _busy = false; }); }); break;
                    case "cap1": Say(g, Loc.Auto("Play Games ile bağlan")); break;
                    case "empty": Say(g, Loc.Auto("Henüz kimse yok")); break;
                    case "loading": Say(g, Loc.Auto("Yükleniyor…")); break;
                    case "offline": Say(g, offline); break;
                    case "retry": Hit(g, act.Retry); break;
                    case "retryText": Say(g, Loc.Auto("Tekrar dene")); break;
                    case "unlock": Say(g, Loc.AutoF("{0} bölüm tamamla", m.MinLevels)); break;
                    case "value":
                        float f = Mathf.Clamp01(m.Completed / (float)Mathf.Max(1, m.MinLevels));
                        g.gameObject.SetActive(f > 0f);
                        var im = (Image)g; im.type = Image.Type.Filled; im.fillMethod = Image.FillMethod.Horizontal; im.fillAmount = f;
                        im.fillOrigin = Loc.IsRtl ? 1 : 0;
                        Size(g, e, Fill, 0f);
                        break;
                    case "count": Say(g, m.Completed + "/" + m.MinLevels); break;
                }
            }
            Face();
            if (rise)
            {
                _rise = 0f;
                _g["mine"].gameObject.SetActive(false);
                if (Reduced) for (int k = 0; k < 6; k++) _g["spark" + k].gameObject.SetActive(false);
                else RiseAt(0f);
            }
            Layout();
        }

        // ---- Parçalar ---------------------------------------------------------------------------------------------------------------
        private Graphic Make(El e, LeaderboardEntry who, float dx)
        {
            var parent = e.group == "list" ? _content : e.anchor == "top" ? _top : e.anchor == "bottom" ? _bottom : _mid;
            Graphic g;
            if (e.key == "$flag" || e.key == "$avatar")
            {
                var raw = UiFactory.Rect(e.id, parent).gameObject.AddComponent<RawImage>();
                raw.texture = e.key == "$flag" ? RankFace.Flag(_country) : Resources.Load<Texture2D>("Tape/Art/Animal/" + RankFace.Kind(who?.Level ?? 1) + "_portrait");
                raw.enabled = raw.texture;
                g = raw;
            }
            else if (!string.IsNullOrEmpty(e.art))
            {
                var im = UiFactory.Rect(e.id, parent).gameObject.AddComponent<Image>();
                im.sprite = Art(who != null && who.IsSelf && e.art == "row" ? "self" : e.art);
                if (e.art == "panel") im.type = Image.Type.Sliced;
                g = im;
            }
            else
            {
                var t = UiFactory.Text(e.id, parent, "", (int)e.font, C(e.color), TextAnchor.MiddleCenter);
                t.richText = false;
                t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Ellipsis;
                t.enableAutoSizing = true; t.fontSizeMax = e.font; t.fontSizeMin = e.min;
                if (e.stroke > 0f) Outline(t);
                if (who != null)
                    switch (e.key)
                    {
                        case "$rank": Loc.Set(t, who.Rank > 0 ? N(who.Rank) : "—"); break;
                        case "$name": Name(t, who.Name); break;
                        case "$stars": Loc.Set(t, N(who.Stars)); break;
                        case "$level": Loc.Set(t, N(who.Level)); break;
                        case "$score": Loc.Set(t, N(who.Score)); break;
                        default: if (e.id.StartsWith("place")) Loc.Set(t, N(who.Rank)); break;
                    }
                g = t;
            }
            g.raycastTarget = false;
            _g[e.id] = g;
            bool fixedX = e.id == "trophy" || e.id.StartsWith("pod") || e.id.StartsWith("place") && e.group == "list" || e.id.StartsWith("leader") || e.id.StartsWith("points") || e.id.StartsWith("portrait");
            float x = (Loc.IsRtl && !fixedX ? W0 - e.x - e.w : e.x) + dx + e.w / 2f - W0 / 2f;
            float y = e.group == "list" ? ScrollTop - e.y - e.h / 2f : e.anchor == "top" ? -(e.y + e.h / 2f) : e.anchor == "bottom" ? H0 - e.y - e.h / 2f : 1170f - e.y - e.h / 2f;
            var r = g.rectTransform;
            var a = e.group == "list" || e.anchor == "top" ? new Vector2(0.5f, 1f) : e.anchor == "bottom" ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0.5f);
            r.anchorMin = r.anchorMax = a; r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(e.w, e.h); r.anchoredPosition = new Vector2(x, y);
            return g;
        }

        private static void Name(TextMeshProUGUI t, string s)
        {
            if (!Loc.IsRtl && ArabicShaper.HasArabic(s)) t.text = ArabicShaper.ShapeLine(s); else Loc.Set(t, s ?? "");
        }

        private static void Outline(TextMeshProUGUI t) { UiTypography.StyleTitle(t, C("#00314E")); RescueHome.Bold(t, false); }

        /// <summary>Ölçüyü değiştirir, sol üst köşe yerinde kalır (0: aynı kalsın).</summary>
        private static void Size(Graphic g, El e, float w, float h)
        {
            if (w <= 0f) w = e.w;
            if (h <= 0f) h = e.h;
            var r = g.rectTransform;
            r.sizeDelta = new Vector2(w, h);
            r.anchoredPosition += new Vector2((Loc.IsRtl ? -1f : 1f) * (w - e.w) / 2f, -(h - e.h) / 2f);
        }

        private static void Say(Graphic g, string s) => Loc.Set((TextMeshProUGUI)g, s);
        private static void Tab(Graphic g, bool on) => ((Image)g).sprite = Art(on ? "button" : "deep");
        private static void Caption(Graphic g, bool on)
        {
            var t = (TextMeshProUGUI)g;
            t.color = C(on ? "#703708" : "#FFF7E4");
            if (on) t.fontSharedMaterial = t.font.material; else Outline(t);
        }

        private static void Hit(Graphic g, Action act)
        {
            g.raycastTarget = true;
            var b = g.gameObject.AddComponent<Button>();
            b.targetGraphic = g;
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => act?.Invoke());
        }

        // ---- Ad yazıp katılma --------------------------------------------------------------------------------------------------------
        private void Field(Image box, TextMeshProUGUI hint, string name)
        {
            box.raycastTarget = true;
            box.gameObject.SetActive(false);
            var area = UiFactory.Rect("TextArea", box.transform);
            UiFactory.Stretch(area, 44f, 44f, 8f, 8f);
            area.gameObject.AddComponent<RectMask2D>();
            hint.transform.SetParent(area, false);
            UiFactory.Stretch(hint.rectTransform);
            var tx = UiFactory.Text("Text", area, "", (int)hint.fontSizeMax, C("#FFF7E4"), TextAnchor.MiddleCenter);
            UiFactory.Stretch(tx.rectTransform);
            tx.enableAutoSizing = false; tx.richText = false; tx.raycastTarget = false;
            _input = box.gameObject.AddComponent<TMP_InputField>();
            _input.textViewport = area; _input.textComponent = tx; _input.placeholder = hint;
            _input.lineType = TMP_InputField.LineType.SingleLine;
            _input.characterLimit = PlayerNameRules.MaxLength;
            _input.richText = false;
            _input.caretColor = C("#FFE17E"); _input.customCaretColor = true; _input.caretWidth = 4;
            _input.text = PlayerNameRules.Clean(name);
            _input.onValueChanged.AddListener(_ => Face());
            box.gameObject.SetActive(true);
        }

        private bool NameOk => _input == null || PlayerNameRules.Problem(PlayerNameRules.Clean(_input.text)) == null;

        /// <summary>Ad geçersizken ya da istek sürerken Katıl soluktur.</summary>
        private void Face()
        {
            if (!_g.TryGetValue("act0", out var b)) return;
            float a = NameOk && !_busy ? 1f : 0.55f;
            b.color = new Color(1f, 1f, 1f, a);
            _g["cap0"].color = GlassArt.A(C("#703708"), Mathf.Max(a, 0.7f));
        }

        private void Join(Actions act)
        {
            if (_busy || !NameOk) return;
            if (_input == null) { act.Login?.Invoke(); return; }
            _busy = true;
            Face();
            act.Join(PlayerNameRules.Clean(_input.text), ok => { if (_dead) return; _busy = false; Face(); });
        }

        private void OnDestroy() => _dead = true;

        // ---- Sıra yükselmesi --------------------------------------------------------------------------------------------------------
        /// <summary>Aynı kapsamda son görülen sıradan daha iyiyse true; yeni sıra saklanır, kutlama yinelenmez.</summary>
        private static bool Improved(MenuView.RankScreenModel m, int rank)
        {
            if (Application.isBatchMode) return m.RiseForTest;
            string key = "sb.rank.last." + (m.Scope == LeaderboardScope.World ? "world" : m.CountryCode);
            int was = PlayerPrefs.GetInt(key, 0);
            if (was != rank) { PlayerPrefs.SetInt(key, rank); PlayerPrefs.Save(); }
            return was > rank;
        }

        private void RiseAt(float t)
        {
            float s = t < 0.15f ? Mathf.Lerp(1f, 1.035f, t / 0.15f) : Mathf.Lerp(1.035f, 1f, (t - 0.15f) / 0.17f);
            _g["foot"].rectTransform.localScale = Vector3.one * s;
            for (int k = 0; k < 6; k++)
            {
                float p = Mathf.Clamp01((t - 0.06f * k) / 0.4f);
                var g = _g["spark" + k];
                g.color = new Color(1f, 1f, 1f, Mathf.Sin(p * Mathf.PI));
                foreach (var e in _sheet.rows) if (e.id == g.name) { var r = g.rectTransform; r.anchoredPosition = new Vector2(r.anchoredPosition.x, H0 - e.y - e.h / 2f + 26f * p); break; }
            }
        }

        private void Update()
        {
            if (_rise >= 0f)
            {
                _rise += Time.unscaledDeltaTime;
                if (!Reduced) RiseAt(_rise);
                if (_rise >= 1.1f) { _rise = -1f; _g["up"].gameObject.SetActive(false); _g["mine"].gameObject.SetActive(true); }
            }
            var c = GetComponentInParent<Canvas>();
            if (c && (((RectTransform)c.rootCanvas.transform).rect.size != _last || SafeAreaFitter.CurrentNormalizedRaw() != _safe)) Layout();
        }

        private void Layout()
        {
            var c = GetComponentInParent<Canvas>();
            var parent = (RectTransform)_root.parent;
            if (!c || !parent) return;
            var k = new Vector3[4];
            var cr = (RectTransform)c.rootCanvas.transform;
            cr.GetWorldCorners(k);
            Vector2 a = parent.InverseTransformPoint(k[0]), b = parent.InverseTransformPoint(k[2]);
            _root.anchorMin = Vector2.zero; _root.anchorMax = Vector2.one;
            _root.offsetMin = a - parent.rect.min; _root.offsetMax = b - parent.rect.max;
            _last = cr.rect.size; _safe = SafeAreaFitter.CurrentNormalizedRaw();
            float w = _last.x, h = _last.y;
            if (w < 1f || h < 1f) return;
            float top = h * (1f - _safe.yMax), bottom = h * _safe.yMin, usable = h * _safe.height;
            float s = Mathf.Min(w * _safe.width / W0, usable / 1900f), cx = w * (_safe.xMin + _safe.xMax - 1f) / 2f;
            foreach (var r in new[] { _top, _bottom, _mid, _view }) r.localScale = new Vector3(s, s, 1f);
            _top.anchoredPosition = new Vector2(cx, -top);
            _bottom.anchoredPosition = new Vector2(cx, bottom);
            float listH = usable / s - ScrollTop - FootH;
            _mid.anchoredPosition = new Vector2(cx, bottom - h / 2f + (FootH + listH / 2f) * s);
            _view.anchorMin = _view.anchorMax = _view.pivot = new Vector2(0.5f, 1f);
            _view.sizeDelta = new Vector2(W0, listH);
            _view.anchoredPosition = new Vector2(cx, -top - ScrollTop * s);
            var tex = _bay.texture;
            float cover = Mathf.Max(w / tex.width, h / tex.height), uw = w / (tex.width * cover), uh = h / (tex.height * cover);
            _bay.uvRect = new Rect((1f - uw) / 2f, (1f - uh) / 2f, uw, uh);
        }
    }
}
