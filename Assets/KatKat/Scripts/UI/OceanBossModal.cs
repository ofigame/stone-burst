using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>Normal ve patron kutlamasının ortak yüzü (TapeStage.OceanWin ikisini aynı akışla sürer).</summary>
    public interface IWinModal
    {
        event Action<string> Pressed;
        bool Visible { get; }
        bool Waiting { get; }
        RectTransform Safe { get; set; }
        void Label(string id, string text);
        void Show(int count, OceanWinModal.Mount mount, int totalGold, bool offerAd, bool reducedMotion = false);
        void Resume(int totalGold, bool offerAd);
        void HideNext();
        void Hide();
        void Tick(float dt);
    }

    /// <summary>
    /// Okyanus patron zaferi (ChatGPT "StoneBurst_Patron_01/02" 2026-12-28; docs/varliklar/bant/okyanus_patron). Paketin
    /// OceanBossModal'ının proje uyarlaması: taçlı kurdele başlık, sandık kapağı açılır, altın yığını ve uçan külçeler, sandık kartın
    /// köşesine küçülür. Görseller Resources/Tape/Okyanus/boss, yazı SatinKit.Font, metinler Loc. Saat dışarıdan sürülür; ön plan
    /// TapeStage'in güvenli alanına sığar. Bakiyeye dokunmaz.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class OceanBossModal : MonoBehaviour, IWinModal
    {
        public event Action<string> Pressed;
        public bool Visible { get; private set; }
        public bool Waiting { get; private set; }
        public bool Ready => Visible && !Waiting && _age >= (_reduce ? 0.18f : 3f);
        public RectTransform Safe { get; set; }

        private sealed class Part { public RectTransform R; public Vector2 Pos; public CanvasGroup Group; public TextMeshProUGUI Text; }

        private readonly Dictionary<string, Part> _ui = new Dictionary<string, Part>();
        private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
        private readonly List<Action> _release = new List<Action>();
        private readonly List<RectTransform> _slots = new List<RectTransform>();
        private RectTransform _root, _stage, _card, _actions, _chest, _front;
        private CanvasGroup _cardAlpha, _actionAlpha;
        private BossBursts _bursts;
        private Image _scrim;
        private float _age;
        private bool _reduce, _withAd, _noNext;
        private const string Dir = "Tape/Okyanus/boss/";

        private static float Parse(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        private static RectTransform Box(Transform parent, string id, float w, float h, bool top = false)
        {
            var r = (RectTransform)new GameObject(id, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, top ? 1f : 0.5f);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        private static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

        private Sprite Load(string key)
        {
            if (_sprites.TryGetValue(key, out var s)) return s;
            var tex = Resources.Load<Texture2D>(Dir + key);
            if (!tex) { Debug.LogWarning("Patron görseli yok: " + key); return null; }
            var border = key == "kart" ? Vector4.one * 186f : Vector4.zero;
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect, border, false);
            _sprites[key] = s;
            return s;
        }

        private void Build()
        {
            var source = Resources.Load<TextAsset>(Dir + "layout");
            if (!source) throw new InvalidOperationException("Tape/Okyanus/boss/layout.csv eksik");
            bool rtl = Loc.IsRtl;
            _root = Box(transform, "BossOverlay", 0, 0); Stretch(_root);
            _scrim = Box(_root, "Karartma", 0, 0).gameObject.AddComponent<Image>(); Stretch(_scrim.rectTransform);
            _scrim.raycastTarget = true;
            _stage = Box(_root, "SafeStage", 1080, 2160);
            _bursts = Box(_stage, "Fireworks", 1080, 2160).gameObject.AddComponent<BossBursts>();
            _bursts.raycastTarget = false;
            _card = Box(_stage, "Reward", 1080, 1000, true); _cardAlpha = _card.gameObject.AddComponent<CanvasGroup>();
            _actions = Box(_card, "Actions", 1080, 1000, true); _actionAlpha = _actions.gameObject.AddComponent<CanvasGroup>();
            _chest = Box(_stage, "Chest", 720, 1000, true); _chest.pivot = new Vector2(0.5f, 0f);
            _front = Box(_stage, "RewardText", 1080, 2160);
            foreach (var line in source.text.Split('\n'))
            {
                var a = line.TrimEnd('\r').Split(',');
                if (a.Length != 14 || a[0] == "file") continue;
                string id = a[8];
                var parent = a[13] == "sky" ? _stage : a[13] == "card" ? _card : a[13] == "chest" ? _chest : a[13] == "front" ? _front : _actions;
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
                    var t = OceanWinModal.MakeText(r, a[9], size); part.Text = t; graphic = t;
                    if (ColorUtility.TryParseHtmlString(a[11], out var c)) t.color = c;
                    if (stroke > 0f) OceanWinModal.Style(t, "bw" + a[12] + "_" + a[10], new Color32(4, 33, 64, 255), Mathf.Clamp(2.45f * stroke / size, 0.08f, 0.3f), 0.08f);
                    else OceanWinModal.Style(t, "plain", new Color32(0, 0, 0, 0), 0f, 0.05f);
                    if (id == "title")
                    {
                        if (!rtl) t.OnPreRenderText += OceanWinModal.Arch;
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
            var t = OceanWinModal.MakeText(r, src.Text.text, src.Text.fontSizeMax);
            t.raycastTarget = false; t.color = color;
            OceanWinModal.Style(t, "depth_" + name, color, name == "ink" ? 0.21f : 0.09f, 0.08f);
            if (!rtl) t.OnPreRenderText += OceanWinModal.Arch;
            _ui.Add(name, new Part { R = r, Pos = r.anchoredPosition, Text = t, Group = r.gameObject.AddComponent<CanvasGroup>() });
        }

        public void Label(string id, string text)
        {
            if (!_root) Build();
            if (!_ui.TryGetValue(id, out var p) || p.Text == null) return;
            Loc.Set(p.Text, text);
            if (id == "title") { Loc.Set(_ui["edge"].Text, text); Loc.Set(_ui["ink"].Text, text); }
        }

        public void Show(int count, OceanWinModal.Mount mount, int totalGold, bool offerAd, bool reducedMotion = false)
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
                    float size = count == 1 ? 510f : count == 2 ? 430f : i == 0 ? 492f : 348f;
                    var slot = Box(_stage, "Rescue_" + i, size, size, true); slot.pivot = new Vector2(0.5f, 0f);
                    slot.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                    _slots.Add(slot);
                    var cleanup = mount(i, slot);
                    if (cleanup != null) _release.Add(cleanup);
                }
                _slots[0].SetAsLastSibling(); _card.SetAsLastSibling(); _chest.SetAsLastSibling(); _front.SetAsLastSibling();
                Fit(); Draw();
            }
            catch { Hide(); throw; }
        }

        private float _mini;
        /// <summary>Ödül kartının soluna küçük harita kartı gelir: sandık ve tutar kalan alanda ortalanır.</summary>
        public RectTransform MiniHost() { _mini = 1f; Draw(); return _card; }

        private void SetOffer(bool value)
        {
            _withAd = value;
            foreach (string id in new[] { "ad", "play", "adText" }) _ui[id].R.gameObject.SetActive(value);
        }

        /// <summary>Son bölüm: "Sonraki bölüm" yok, "Haritaya dön" onun yerine yukarı çıkar.</summary>
        public void HideNext()
        {
            if (!_root) Build();
            _noNext = true;
            _ui["next"].R.gameObject.SetActive(false);
            _ui["nextText"].R.gameObject.SetActive(false);
        }

        internal void Choose(string id)
        {
            if (!Ready || (id == "ad" && !_withAd) || Pressed == null) return;
            Waiting = true; _actionAlpha.interactable = false; Pressed.Invoke(id);
        }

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

        private static readonly string[] TitleIds = { "ink", "edge", "title", "banner", "boss", "crown", "starTitle" };
        private static readonly string[] Ribbons = { "ribbon0", "ribbon1", "ribbon2", "ribbon3" };
        private static readonly string[] Coins = { "fly0", "fly1", "fly2", "fly3" };
        private static readonly string[] NewPose = { "inner", "light", "beam", "pile", "starLeft", "starRight" };
        private static readonly string[] OldPose = { "body", "lid", "seam", "blink" };
        private static readonly string[] Trim = { "left", "right", "lower" };

        private void Draw()
        {
            float t = _reduce ? 5f : _age;
            _scrim.color = new Color(0.008f, 0.04f, 0.11f, 0.79f * E(t, 0f, 0.2f));
            _bursts.Sample(_reduce ? -1f : Mathf.Min(t, 4f));
            float entry = E(t, 0.04f, 0.36f), lift = E(t, 0.78f, 1.21f), pose = E(t, 1.06f, 1.2f), dock = E(t, 2f, 2.68f);
            foreach (var key in TitleIds)
            {
                var v = _ui[key]; v.Group.alpha = entry;
                v.R.localScale = Vector3.one * (0.75f + 0.25f * entry + 0.07f * (entry - E(t, 0.36f, 0.55f)));
            }
            _ui["starTitle"].R.localScale *= _reduce ? 1f : 0.8f + 0.3f * Mathf.Sin(t * 6f);
            _ui["halo"].Group.alpha = entry * (1f - 0.46f * lift);
            _ui["rays"].Group.alpha = entry * (1f - 0.58f * lift);
            for (int i = 0; i < _slots.Count; i++)
            {
                float d = i * 0.045f, p = E(t, 0.14f + d, 0.58f + d);
                float x = _slots.Count == 1 ? 0f : _slots.Count == 2 ? (i == 0 ? -201f : 201f) : i == 0 ? 0f : i == 1 ? -282f : 282f;
                float size = _slots[i].sizeDelta.x;
                float finalSize = _slots.Count == 3 && i != 0 ? 256f : 365f;
                float foot = Mathf.Lerp(_slots.Count == 3 && i != 0 ? 1250f : 1122f, 930f - 12f * dock, lift);
                _slots[i].anchoredPosition = new Vector2(x * p, -foot - 160f * (1f - p) + 55f * (p - E(t, 0.59f + d, 0.76f + d)));
                _slots[i].localScale = Vector3.one * (p * Mathf.Lerp(1f, finalSize / size, lift));
            }
            for (int i = 0; i < 4; i++)
            {
                var v = _ui[Ribbons[i]]; float p = E(t, 0.16f + 0.042f * i, 0.65f + 0.04f * i);
                v.Group.alpha = _reduce ? 0f : p * (1f - E(t, 2.35f, 3.55f));
                v.R.anchoredPosition = Vector2.Lerp(new Vector2(540f, -1200f), v.Pos, p) + Vector2.down * 200f * E(t, 1f, 3.6f);
                v.R.localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0 ? 1f : -1f) * (1f - p) * 155f);
            }
            // Tek sandık: gövde ve kapak aynı ebeveynle kartın içine taşınır.
            float jump = E(t, 0.13f, 0.47f);
            float shake = 8f * Mathf.Sin(t * 68f) * E(t, 0.6f, 0.7f) * (1f - E(t, 0.92f, 1.04f));
            _chest.anchoredPosition = new Vector2((-187f + 150f * _mini) * dock + shake, -1932f + 596f * dock - 46f * (1f - jump));
            _chest.localScale = Vector3.one * (jump * (1f - 0.62f * dock));
            foreach (string k in OldPose) _ui[k].Group.alpha = 1f - pose;
            foreach (string k in NewPose) _ui[k].Group.alpha = pose;
            _ui["base"].Group.alpha = E(t, 0.96f, 1.03f);
            _ui["lid"].R.localScale = new Vector3(1f, 1f - 0.91f * E(t, 0.96f, 1.14f), 1f);
            _ui["inner"].R.localScale = new Vector3(1f, 0.05f + 0.95f * E(t, 1.08f, 1.39f) + 0.06f * (E(t, 1.3f, 1.4f) - E(t, 1.4f, 1.55f)), 1f);
            _ui["ring"].Group.alpha = 1f - dock;
            _ui["light"].Group.alpha = pose * (1f - 0.2f * dock);
            _ui["beam"].Group.alpha = pose * (1f - 0.52f * dock);
            float gold = E(t, 1.18f, 1.6f);
            _ui["gold"].R.localScale = Vector3.one * (gold + 0.12f * (gold - E(t, 1.6f, 1.76f)));
            _ui["gold"].R.anchoredPosition = _ui["gold"].Pos + Vector2.down * (406f * (1f - gold) + 270f * dock);
            _ui["starGold"].Group.alpha = gold;
            _ui["starGold"].R.anchoredPosition = _ui["starGold"].Pos + Vector2.down * 270f * dock;
            for (int i = 0; i < 4; i++)
            {
                float f = E(t, 1.23f + i * 0.043f, 1.72f + i * 0.045f); var v = _ui[Coins[i]];
                v.Group.alpha = f * (1f - dock);
                v.R.anchoredPosition = Vector2.Lerp(new Vector2(360f, -590f), v.Pos, f) + Vector2.up * 98f * Mathf.Sin(f * Mathf.PI);
                v.R.localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0 ? -1f : 1f) * (316f * (1f - f) + 15f));
            }
            float y = 895f + 135f * (1f - dock);
            float h = _withAd ? 1000f : 871f;
            _card.anchoredPosition = Vector2.down * y; _cardAlpha.alpha = E(t, 2.03f, 2.48f);
            _ui["frame"].R.sizeDelta = new Vector2(940f, h);
            _ui["shadow"].R.anchoredPosition = new Vector2(540f, -h + 42f);
            foreach (var key in Trim) _ui[key].R.anchoredPosition = _ui[key].Pos + Vector2.up * (1000f - h);
            _ui["right"].R.localScale = new Vector3(-1f, 1f, 1f);
            // Reklamsız: düğmeler 129 birim yukarı; son bölümde harita düğmesi "Sonraki" yerine.
            float up = _withAd ? 0f : 129f;
            foreach (string id in new[] { "next", "nextText" }) _ui[id].R.anchoredPosition = _ui[id].Pos + Vector2.up * up;
            _ui["map"].R.anchoredPosition = _ui["map"].Pos + Vector2.up * (up + (_noNext ? 170f : 0f));
            _actionAlpha.alpha = E(t, 2.54f, 2.99f);
            _actionAlpha.interactable = _actionAlpha.blocksRaycasts = Ready;
            MoveText("amount", new Vector2(746f + 78f * _mini, -1090f), 0.88f, dock, E(t, 1.41f, 1.71f));
            MoveText("currency", new Vector2(746f + 78f * _mini, -1221f), 0.76f, dock, E(t, 1.48f, 1.77f));
        }

        private void MoveText(string key, Vector2 end, float scale, float f, float a)
        {
            var v = _ui[key]; v.Group.alpha = a;
            v.R.anchoredPosition = Vector2.Lerp(v.Pos, end, f);
            v.R.localScale = Vector3.one * Mathf.Lerp(1f, scale, f);
        }
    }
}
