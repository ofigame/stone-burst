using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Okyanus bölüm sonu kutlaması (ChatGPT "StoneBurst_Okyanus_Kutlama" 2026-12-28; docs/varliklar/bant/okyanus_kutlama). Paketin
    /// OceanWinModal'ının proje uyarlaması: görseller Resources/Tape/Okyanus/win, yazı SatinKit.Font, metinler Loc ile 9 dil.
    /// Oyunun son karesi arkada kalır; karartma tam ekran, ön plan güvenli alana sığar (TapeStage'in Safe katmanı). Saat dışarıdan
    /// (<see cref="Tick"/>) sürülür; yakalamada da aynı. Canlılar yuvaya <see cref="Mount"/> ile bağlanır (TapeCritter).
    /// Bu sınıf bakiyeye dokunmaz; gösterilen tutar denetleyicinin verdiği kesin toplamdır.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class OceanWinModal : MonoBehaviour, IWinModal
    {
        public delegate Action Mount(int rescueIndex, RectTransform slot);
        public event Action<string> Pressed;
        public bool Visible { get; private set; }
        public bool Waiting { get; private set; }
        public bool Ready => Visible && !Waiting && _age >= (_reduce ? 0.18f : 2f);
        /// <summary>Güvenli alan referansı (yoksa kök).</summary>
        public RectTransform Safe { get; set; }
        /// <summary>Ödül kartı (1080×825, sol üst yerel; küçük kurtarma panosu buraya).</summary>
        public RectTransform Card => _card;

        private sealed class Part { public RectTransform R; public Vector2 Pos; public CanvasGroup Group; public TextMeshProUGUI Text; }

        private readonly Dictionary<string, Part> _ui = new Dictionary<string, Part>();
        private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
        private readonly List<Action> _release = new List<Action>();
        private readonly List<RectTransform> _slots = new List<RectTransform>();
        private RectTransform _root, _stage, _card, _actions;
        private CanvasGroup _cardAlpha, _actionAlpha;
        private OceanBursts _bursts;
        private Image _scrim;
        private float _age;
        private bool _reduce, _withAd;
        private const string Dir = "Tape/Okyanus/win/";

        private static float Parse(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        private static RectTransform Box(Transform parent, string id, float w, float h, bool top = false)
        {
            var r = (RectTransform)new GameObject(id, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, top ? 1f : 0.5f);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        private static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        }

        private Sprite Load(string key)
        {
            if (_sprites.TryGetValue(key, out var s)) return s;
            var tex = Resources.Load<Texture2D>(Dir + key);
            if (!tex) { Debug.LogWarning("Kutlama görseli yok: " + key); return null; }
            var border = key == "kart" ? Vector4.one * 159f : Vector4.zero;
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect, border, false);
            _sprites[key] = s;
            return s;
        }

        internal static void Arch(TMP_TextInfo info)
        {
            if (info.characterCount < 1) return;
            float mid = (info.characterInfo[0].origin + info.characterInfo[info.characterCount - 1].xAdvance) * 0.5f;
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible) continue;
                var pts = info.meshInfo[ch.materialReferenceIndex].vertices;
                float x = (ch.origin + ch.xAdvance) * 0.5f, d = (x - mid) / 440f;
                var p = new Vector3(x, (ch.ascender + ch.descender) * 0.5f, 0f);
                var rot = Quaternion.Euler(0f, 0f, -19f * d);
                for (int j = ch.vertexIndex; j < ch.vertexIndex + 4; j++)
                    pts[j] = p + rot * (pts[j] - p) + Vector3.up * (34f - 110f * d * d);
            }
        }

        private static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        /// <summary>Kontur malzemesi (OUTLINE_ON + UpdateShaderRatios; yoksa kontur çizilmez).</summary>
        internal static void Style(TextMeshProUGUI t, string key, Color32 outline, float width, float dilate)
        {
            if (!Mats.TryGetValue(key, out var m) || !m)
            {
                var src = t.font ? t.font.material : t.fontSharedMaterial;
                if (!src) return;
                m = new Material(src);
                m.SetFloat(ShaderUtilities.ID_FaceDilate, dilate + width * 0.5f);
                m.SetFloat(ShaderUtilities.ID_OutlineWidth, width);
                m.SetColor(ShaderUtilities.ID_OutlineColor, outline);
                if (width > 0f) m.EnableKeyword("OUTLINE_ON");
                ShaderUtilities.UpdateShaderRatios(m);
                Mats[key] = m;
            }
            t.fontSharedMaterial = m;
        }

        internal static TextMeshProUGUI MakeText(RectTransform r, string text, float size)
        {
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            if (SatinKit.Font) t.font = SatinKit.Font;
            t.alignment = TextAlignmentOptions.Center;
            t.text = text; t.richText = false;
            t.fontSizeMax = size; t.fontSizeMin = size * 0.46f; t.fontSize = size;
            t.enableAutoSizing = true;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        private void Build()
        {
            var source = Resources.Load<TextAsset>(Dir + "layout");
            if (!source) throw new InvalidOperationException("Tape/Okyanus/win/layout.csv eksik");
            bool rtl = Loc.IsRtl;
            _root = Box(transform, "WinOverlay", 0, 0); Stretch(_root);
            _scrim = Box(_root, "Karartma", 0, 0).gameObject.AddComponent<Image>(); Stretch(_scrim.rectTransform);
            _scrim.raycastTarget = true;
            _stage = Box(_root, "SafeStage", 1080, 2160);
            _bursts = Box(_stage, "Fireworks", 1080, 2160).gameObject.AddComponent<OceanBursts>();
            _bursts.raycastTarget = false;
            _card = Box(_stage, "Reward", 1080, 825, true); _cardAlpha = _card.gameObject.AddComponent<CanvasGroup>();
            _actions = Box(_card, "Actions", 1080, 825, true); _actionAlpha = _actions.gameObject.AddComponent<CanvasGroup>();
            foreach (var line in source.text.Split('\n'))
            {
                var a = line.TrimEnd('\r').Split(',');
                if (a.Length != 14 || a[0] == "file") continue;
                string id = a[8];
                var parent = a[13] == "sky" ? _stage : a[13] == "card" ? _card : _actions;
                var r = Box(parent, id, Parse(a[3]), Parse(a[4]));
                r.anchorMin = r.anchorMax = Vector2.up;
                r.pivot = new Vector2(Parse(a[6]), Parse(a[7]));
                r.anchoredPosition = new Vector2(Parse(a[1]) + r.sizeDelta.x * r.pivot.x, -Parse(a[2]) - r.sizeDelta.y * (1 - r.pivot.y));
                var part = new Part { R = r, Pos = r.anchoredPosition, Group = r.gameObject.AddComponent<CanvasGroup>() };
                _ui.Add(id, part);
                Graphic graphic;
                if (a[0] != "")
                {
                    var img = r.gameObject.AddComponent<Image>(); img.sprite = Load(a[0]); graphic = img;
                    if (id == "frame") { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1.5f; }
                }
                else
                {
                    float size = Parse(a[10]), stroke = Parse(a[12]);
                    var t = MakeText(r, a[9], size); part.Text = t; graphic = t;
                    if (ColorUtility.TryParseHtmlString(a[11], out var c)) t.color = c;
                    if (stroke > 0f) Style(t, "w" + a[12] + "_" + a[10], new Color32(4, 33, 64, 255), Mathf.Clamp(2.45f * stroke / size, 0.08f, 0.3f), 0.08f);
                    else Style(t, "plain", new Color32(0, 0, 0, 0), 0f, 0.05f);
                    if (id == "title")
                    {
                        if (!rtl) t.OnPreRenderText += Arch;
                        Depth(part, "ink", new Color32(0, 25, 53, 255), 36, rtl);
                        Depth(part, "edge", new Color32(235, 153, 28, 255), 12, rtl);
                    }
                }
                graphic.raycastTarget = id == "map" || id == "next" || id == "ad";
                if (graphic.raycastTarget)
                {
                    var btn = r.gameObject.AddComponent<Button>(); btn.targetGraphic = graphic;
                    var nav = btn.navigation; nav.mode = Navigation.Mode.None; btn.navigation = nav;
                    string bid = id;
                    btn.onClick.AddListener(() => Choose(bid));
                }
            }
            _card.SetAsLastSibling(); _actions.SetAsLastSibling(); _root.gameObject.SetActive(false);
        }

        private void Depth(Part src, string name, Color32 color, float offset, bool rtl)
        {
            var r = Box(_stage, name, src.R.sizeDelta.x, src.R.sizeDelta.y);
            r.SetSiblingIndex(src.R.GetSiblingIndex());
            r.anchorMin = r.anchorMax = Vector2.up;
            r.anchoredPosition = src.Pos + Vector2.down * offset;
            var t = MakeText(r, src.Text.text, src.Text.fontSizeMax);
            t.raycastTarget = false; t.color = color;
            Style(t, "depth_" + name, color, name == "ink" ? 0.21f : 0.09f, 0.08f);
            if (!rtl) t.OnPreRenderText += Arch;
            _ui.Add(name, new Part { R = r, Pos = r.anchoredPosition, Text = t, Group = r.gameObject.AddComponent<CanvasGroup>() });
        }

        public void Label(string id, string text)
        {
            if (!_root) Build();
            if (!_ui.TryGetValue(id, out var p) || p.Text == null) return;
            Loc.Set(p.Text, text);
            if (id == "title") { Loc.Set(_ui["edge"].Text, text); Loc.Set(_ui["ink"].Text, text); }
        }

        public void Show(int count, Mount mount, int totalGold, bool offerAd, bool reducedMotion = false)
        {
            if (count < 1 || count > 3) throw new ArgumentOutOfRangeException(nameof(count));
            if (mount == null) throw new ArgumentNullException(nameof(mount));
            if (Visible) return;
            if (!_root) Build();
            _age = 0f; _reduce = reducedMotion; Waiting = false; Visible = true;
            _root.gameObject.SetActive(true); transform.SetAsLastSibling();
            try
            {
                Label("amount", "+" + Mathf.Max(0, totalGold));
                SetOffer(offerAd);
                for (int i = 0; i < count; i++)
                {
                    float size = count == 1 ? 523f : count == 2 ? 412f : i == 0 ? 453f : 266f;
                    var slot = Box(_stage, "Rescue_" + i, size, size, true); slot.pivot = new Vector2(0.5f, 0f);
                    slot.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                    _slots.Add(slot);
                    var cleanup = mount(i, slot);
                    if (cleanup != null) _release.Add(cleanup);
                }
                _slots[0].SetAsLastSibling();
                _card.SetAsLastSibling();
                Fit(); Draw();
            }
            catch { Hide(); throw; }
        }

        private void SetOffer(bool value)
        {
            _withAd = value;
            foreach (string id in new[] { "ad", "play", "adText" }) _ui[id].R.gameObject.SetActive(value);
            foreach (string id in new[] { "next", "nextText", "map" }) _ui[id].R.anchoredPosition = _ui[id].Pos + Vector2.up * (value ? 0f : 129f);
        }

        /// <summary>Son bölümde "Sonraki bölüm" düğmesi yok; harita düğmesi onun yerine çıkar.</summary>
        public void HideNext()
        {
            if (!_root) Build();
            _ui["next"].R.gameObject.SetActive(false);
            _ui["nextText"].R.gameObject.SetActive(false);
            var m = _ui["map"]; m.Pos = _ui["next"].Pos + new Vector2(0f, 40f);
        }

        internal void Choose(string id)
        {
            if (!Ready || (id == "ad" && !_withAd) || Pressed == null) return;
            Waiting = true; _actionAlpha.interactable = false; Pressed.Invoke(id);
        }

        /// <summary>Ana iş parçacığı. Yalnız doğrulanmış toplamı gösterir, bakiye değiştirmez.</summary>
        public void Resume(int totalGold, bool offerAd)
        {
            if (!Visible) return;
            Waiting = false; Label("amount", "+" + totalGold); SetOffer(offerAd); Draw();
        }

        public void Hide()
        {
            Visible = false; Waiting = false;
            foreach (var done in _release) { try { done(); } catch (Exception ex) { Debug.LogException(ex); } }
            _release.Clear();
            foreach (var s in _slots) if (s) { s.gameObject.SetActive(false); Destroy(s.gameObject); }
            _slots.Clear();
            if (_root) _root.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            Hide();
            foreach (var s in _sprites.Values) if (s) Destroy(s);
        }

        /// <summary>Ön plan güvenli alanın ortasına, 1080×2160 sığacak ölçekte.</summary>
        private void Fit()
        {
            var safe = Safe ? Safe : _root;
            var sr = safe.rect;
            if (sr.width < 1f || sr.height < 1f) return;
            Vector3 c = _root.InverseTransformPoint(safe.TransformPoint(sr.center));
            _stage.anchoredPosition = new Vector2(c.x, c.y);
            float k = safe.lossyScale.x / Mathf.Max(1e-5f, _root.lossyScale.x);
            _stage.localScale = Vector3.one * Mathf.Min(sr.width * k / 1080f, sr.height * k / 2160f);
        }

        private static float E(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        public void Tick(float dt)
        {
            if (!Visible) return;
            _age += dt;
            Fit(); Draw();
        }

        private void Draw()
        {
            float t = _reduce ? 3f : _age;
            _scrim.color = new Color(0.008f, 0.06f, 0.123f, 0.73f * E(t, 0f, 0.22f));
            _bursts.Sample(_reduce ? -1f : Mathf.Min(t, 2.8f));
            float b = E(t, 0.8f, 1.15f), expand = E(t, 1.45f, 1.88f);
            float y = 1094f - 83f * expand + 225f * (1f - b);
            _card.anchoredPosition = Vector2.down * y; _cardAlpha.alpha = b;
            float height = Mathf.Lerp(398f, _withAd ? 825f : 696f, expand);
            _ui["frame"].R.sizeDelta = new Vector2(904f, height);
            _ui["shadow"].R.anchoredPosition = new Vector2(540f, -height + 39f);
            _actionAlpha.alpha = E(t, 1.8f, 2f);
            _actionAlpha.interactable = _actionAlpha.blocksRaycasts = Ready;
            _ui["map"].R.anchoredPosition = _ui["map"].Pos + Vector2.up * (_withAd ? 0f : 129f);
            float entry = E(t, 0.09f, 0.40f);
            foreach (var id in TitleIds) { var v = _ui[id]; v.Group.alpha = entry; v.R.localScale = Vector3.one * (0.67f + 0.33f * entry + 0.06f * (entry - E(t, 0.40f, 0.53f))); }
            _ui["halo"].Group.alpha = entry; _ui["rays"].Group.alpha = entry * 0.86f;
            _ui["splash"].Group.alpha = E(t, 0.12f, 0.41f) * (1f - E(t, 0.76f, 0.99f));
            _ui["splash"].R.localScale = Vector3.one * (0.45f + 0.55f * E(t, 0.09f, 0.56f));
            for (int i = 0; i < _slots.Count; i++)
            {
                float d = i * 0.054f, p = E(t, 0.10f + d, 0.48f + d);
                float x = _slots.Count == 1 ? 0f : _slots.Count == 2 ? (i == 0 ? -202f : 202f) : i == 0 ? 0f : i == 1 ? -287f : 287f;
                float foot = 1262f - 154f * E(t, 0.72f, 1.18f) - 72f * expand;
                if (_slots.Count == 3 && i == 0) foot -= 27f * (1f - expand);
                _slots[i].anchoredPosition = new Vector2(x * p, -foot - 210f * (1f - p) + 39f * (p - E(t, 0.50f + d, 0.70f + d)));
                _slots[i].localScale = Vector3.one * p;
            }
            for (int i = 0; i < 4; i++)
            {
                var v = _ui[Ribbons[i]]; float p = E(t, 0.23f + 0.046f * i, 0.78f + 0.05f * i);
                v.Group.alpha = _reduce ? 0f : p * (1f - E(t, 1.72f, 2.65f));
                v.R.anchoredPosition = Vector2.Lerp(new Vector2(540f, -1000f), v.Pos, p) + Vector2.down * 155f * E(t, 1f, 2.7f);
                v.R.localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0 ? 1f : -1f) * (1f - p) * 155f);
            }
            float q = E(t, 0.94f, 1.23f);
            _ui["gold"].R.localScale = Vector3.one * (q + 0.13f * (q - E(t, 1.23f, 1.43f)));
            _ui["amount"].Group.alpha = _ui["currency"].Group.alpha = E(t, 1.08f, 1.37f);
            for (int i = 0; i < Stars.Length; i++) _ui[Stars[i]].R.localScale = Vector3.one * (_reduce ? 1f : 0.85f + 0.19f * Mathf.Sin(t * 5f + i));
        }

        private static readonly string[] TitleIds = { "ink", "edge", "title", "starTitle" };
        private static readonly string[] Ribbons = { "ribbon0", "ribbon1", "ribbon2", "ribbon3" };
        private static readonly string[] Stars = { "starGold", "starLeft", "starRight" };
    }
}
