using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Saten pencere paketi (ChatGPT 2026-12-25, docs/varliklar/bant/saten_paneller; paneller_tr.md). 01/02 kalp, 03 ayarlar,
    /// 04/05 listeler, 06–09 oyun pencereleri. CSV yerleşimi SatinKit ile aynı; parçalar Resources/Tape/SatinPanels/ui.
    /// Ortak hareket: 0–150 ms karartma (#002933 %60), 0–210 ms kart 0,94→1,015→1 ve 22 px aşağıdan; kapanış 140 ms alfa 1→0,
    /// ölçek 1→0,97. Azaltılmış harekette yalnız 100 ms alfa. Düğme 65 ms 0,97, bırakınca 95 ms 1; küçük simgelerde ≥100 px hit.
    /// </summary>
    public sealed class SatinPanel : MonoBehaviour
    {
        public const string Dir = "Tape/SatinPanels/";

        /// <summary>Kimlik → nesne (görsel ya da yazı tutucusu).</summary>
        public readonly Dictionary<string, RectTransform> Items = new Dictionary<string, RectTransform>();
        public readonly Dictionary<string, TextMeshProUGUI> Texts = new Dictionary<string, TextMeshProUGUI>();
        public RectTransform Stage, Card;
        public Image Shade;
        public List<SatinKit.Row> Rows;
        public string Folder = Dir;
        private readonly SatinAnim _anim = new SatinAnim();
        private bool _closing;
        public Action<float> OnTick;

        public static bool ReducedMotion;

        /// <summary>
        /// Kurulum. <paramref name="stage"/> verilirse (oyun içi: TapeStage'in 1080×2340 tutucusu) oraya, yoksa ebeveyni dolduran
        /// Saten tuvaline. <paramref name="text"/> metin satırının yazısını verir (null: CSV); <paramref name="skip"/> satırı atlar;
        /// <paramref name="custom"/> satırı kendisi kurar (true dönerse CSV görseli çizilmez).
        /// </summary>
        public static SatinPanel Build(RectTransform parent, string csv, RectTransform stage = null,
            Func<SatinKit.Row, string> text = null, Func<SatinKit.Row, bool> skip = null, Func<SatinKit.Row, RectTransform, bool> custom = null,
            string dir = null)
        {
            string d = dir ?? Dir;
            var go = new GameObject("SatinPanel_" + csv, typeof(RectTransform));
            go.transform.SetParent(stage ? stage : parent, false);
            var p = go.AddComponent<SatinPanel>();
            var root = (RectTransform)go.transform;
            SatinKit.PanelShadow();
            p.Rows = SatinKit.Csv(csv, d);
            p.Folder = d;
            bool modal = p.Rows.Count > 0 && p.Rows[0].File == "ui/shade.png";
            if (stage)
            {
                root.anchorMin = root.anchorMax = new Vector2(0f, 1f); root.pivot = new Vector2(0f, 1f);
                root.sizeDelta = new Vector2(SatinKit.W, SatinKit.H); root.anchoredPosition = Vector2.zero;
                p.Stage = root;
            }
            else
            {
                UiFactory.Stretch(root);
                p.Stage = SatinKit.Stage(root, "Satin", modal); // pencere güvenli alanda ortalı; sayfa üste yaslı
            }

            // Tam sayfa (su) ya da karartma ekranın tamamını kaplar (çentik ve güvenli alan dışı dahil).
            if (p.Rows.Count > 0)
            {
                var bg = p.Rows[0];
                var bleed = UiFactory.Image(modal ? "Shade" : "Water", root, modal ? null : SatinKit.S(bg.File, d), modal ? new Color(0f, 0.16f, 0.2f, 0.6f) : Color.white);
                bleed.raycastTarget = true; // alt katman girişleri engellenir
                var brt = bleed.rectTransform;
                brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
                brt.offsetMin = stage ? new Vector2(-1200f, -1600f) : new Vector2(-300f, -400f);
                brt.offsetMax = stage ? new Vector2(1200f, 1600f) : new Vector2(300f, 400f);
                brt.SetAsFirstSibling();
                p.Shade = modal ? bleed : null;
            }
            p.Card = UiFactory.Rect("Card", p.Stage);
            p.Card.anchorMin = p.Card.anchorMax = new Vector2(0f, 1f);
            p.Card.pivot = new Vector2(0.5f, 0.5f);
            p.Card.sizeDelta = new Vector2(SatinKit.W, SatinKit.H);
            p.Card.anchoredPosition = new Vector2(SatinKit.W / 2f, -SatinKit.H / 2f);
            for (int i = 1; i < p.Rows.Count; i++)
            {
                var r = p.Rows[i];
                if (skip != null && skip(r)) continue;
                if (custom != null && custom(r, p.Card)) continue;
                if (r.IsText)
                {
                    var t = SatinKit.Text(p.Card, r, text?.Invoke(r) ?? r.Text);
                    p.Texts[r.Id] = t;
                    p.Items[r.Id] = (RectTransform)t.transform.parent;
                }
                else
                {
                    var img = SatinKit.Img(p.Card, r, null, d);
                    if (img) p.Items[r.Id] = img.rectTransform;
                }
            }
            if (!modal) WidenTopBar(p, root);
            if (modal) p.Open(); else p.OpenPage();
            return p;
        }

        /// <summary>Dışarıdan sürülür (TapeStage.Tick / yakalama): Update ilerletmez.</summary>
        public bool Driven;

        private void Update() { if (Application.isPlaying && !Driven) Tick(Time.unscaledDeltaTime); }

        public void Tick(float dt) { _anim.Tick(dt); OnTick?.Invoke(dt); }

        // ---- Açılış / kapanış -------------------------------------------------------------------------------------------------------
        private void Open()
        {
            var cg = Card.gameObject.AddComponent<CanvasGroup>();
            var shade = Shade; var col = shade ? shade.color : Color.clear;
            if (ReducedMotion)
            {
                cg.alpha = 0f;
                _anim.Add(0.1f, k => { cg.alpha = k; if (shade) shade.color = new Color(col.r, col.g, col.b, col.a * k); });
                return;
            }
            var home = Card.anchoredPosition;
            if (shade) shade.color = new Color(col.r, col.g, col.b, 0f);
            _anim.Add(0.15f, k => { if (shade) shade.color = new Color(col.r, col.g, col.b, col.a * k); });
            cg.alpha = 0f;
            _anim.Add(0.21f, k =>
            {
                if (!Card) return;
                float sc = k < 0.62f ? Mathf.Lerp(0.94f, 1.015f, SatinAnim.EaseOut(k / 0.62f)) : Mathf.Lerp(1.015f, 1f, (k - 0.62f) / 0.38f);
                Card.localScale = new Vector3(sc, sc, 1f);
                Card.anchoredPosition = home + new Vector2(0f, -22f * (1f - SatinAnim.EaseOut(k)));
                cg.alpha = Mathf.Clamp01(k * 2.2f);
            });
        }

        private void OpenPage()
        {
            var cg = Card.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            _anim.Add(ReducedMotion ? 0.1f : 0.16f, k => cg.alpha = k);
        }

        /// <summary>140 ms alfa 1→0, ölçek 1→0,97; sonra yok edilir ve <paramref name="done"/>.</summary>
        public void Close(Action done = null)
        {
            if (_closing) return;
            _closing = true;
            if (!Application.isPlaying) { done?.Invoke(); DestroyImmediate(gameObject); return; }
            var cg = Card.GetComponent<CanvasGroup>() ?? Card.gameObject.AddComponent<CanvasGroup>();
            var shade = Shade; var col = shade ? shade.color : Color.clear;
            _anim.Add(ReducedMotion ? 0.1f : 0.14f, k =>
            {
                cg.alpha = 1f - k;
                if (!ReducedMotion && Card) Card.localScale = Vector3.one * Mathf.Lerp(1f, 0.97f, k);
                if (shade) shade.color = new Color(col.r, col.g, col.b, col.a * (1f - k));
                if (k >= 1f) { done?.Invoke(); if (this) Destroy(gameObject); }
            });
        }

        // ---- Düğmeler ---------------------------------------------------------------------------------------------------------------
        /// <summary>Kimliği verilen görseli düğme yapar (ölçek tepkisi kartla birlikte etiketine de uygulanır).</summary>
        public void Click(string id, Action act, string labelId = null, float minHit = 100f)
        {
            if (!Items.TryGetValue(id, out var rt) || !rt) return;
            RectTransform label = null;
            if (labelId != null) Items.TryGetValue(labelId, out label);
            var hitGo = new GameObject("Hit_" + id, typeof(RectTransform));
            var hrt = (RectTransform)hitGo.transform;
            hrt.SetParent(Card, false);
            hrt.anchorMin = hrt.anchorMax = new Vector2(0f, 1f);
            hrt.pivot = rt.pivot;
            hrt.anchoredPosition = rt.anchoredPosition;
            hrt.sizeDelta = new Vector2(Mathf.Max(minHit, rt.sizeDelta.x), Mathf.Max(minHit, rt.sizeDelta.y));
            var img = hitGo.AddComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0f);
            var press = hitGo.AddComponent<SatinPress>();
            press.Targets = label ? new[] { rt, label } : new[] { rt };
            press.Anim = _anim;
            press.Act = () => { if (!_closing) act?.Invoke(); };
        }

        /// <summary>Şablon satırları <paramref name="dy"/> kaydırarak kurar (liste satırı); satır kartı ve ok tek dokunma hedefi.</summary>
        public static void Press(RectTransform parent, List<SatinKit.Row> tpl, float dy, Func<SatinKit.Row, string> text, Action click, float alpha = 1f)
        {
            Image hit = null;
            int first = parent.childCount;
            foreach (var r0 in tpl)
            {
                var r = new SatinKit.Row { File = r0.File, Id = r0.Id, Text = r0.Text, Color = r0.Color, X = r0.X, Y = r0.Y + dy, Wd = r0.Wd, Ht = r0.Ht, Px = r0.Px, Py = r0.Py, Font = r0.Font, Stroke = r0.Stroke, Layer = r0.Layer };
                if (r.IsText) { SatinKit.Text(parent, r, text?.Invoke(r) ?? r.Text); continue; }
                var img = SatinKit.Img(parent, r, null, Dir);
                if (r.File == "ui/entry.png") hit = img;
            }
            if (alpha < 1f) // kilitli satır: soluk
                for (int i = first; i < parent.childCount; i++)
                {
                    var cg = parent.GetChild(i).gameObject.AddComponent<CanvasGroup>();
                    cg.alpha = alpha;
                }
            if (hit) SatinKit.Tap(hit, () => click?.Invoke());
        }

        /// <summary>2026-12-25 kullanıcı: "sayfalardaki üst alanı sağa sola full yap". Sahne güvenli alan yüksekliğine göre
        /// küçüldüğünde (iPhone, tablet) üst çubuk ekran genişliğine uzatılır; yerleşim ve öğeler aynı kalır.</summary>
        private static void WidenTopBar(SatinPanel p, RectTransform root)
        {
            float s = p.Stage ? p.Stage.localScale.x : 1f;
            float w = SatinKit.ScreenWidthIn(root);
            if (s <= 0.0001f || w <= 1f) return;
            float need = w / s + 8f;
            if (need <= SatinKit.W + 1f) return;
            foreach (var r in p.Rows)
            {
                if (r.File != "ui/bar.png" || r.Y > 1f || !p.Items.TryGetValue(r.Id, out var rt) || !rt) continue;
                rt.sizeDelta = new Vector2(need, rt.sizeDelta.y);
            }
        }

        public RectTransform Item(string id) => Items.TryGetValue(id, out var rt) ? rt : null;

        public TextMeshProUGUI Txt(string id) => Texts.TryGetValue(id, out var t) ? t : null;

        public void SetText(string id, string s)
        {
            if (!Items.TryGetValue(id, out var h) || !h) return;
            s = Loc.Auto(s);
            foreach (var t in h.GetComponentsInChildren<TextMeshProUGUI>(true)) Loc.Set(t, s);
        }

        public void Sprite(string id, string file)
        {
            var rt = Item(id);
            var im = rt ? rt.GetComponent<Image>() : null;
            if (im) im.sprite = SatinKit.S(file, Folder);
        }

        public void Tint(string id, Color c)
        {
            if (!Items.TryGetValue(id, out var h) || !h) return;
            bool white = c.r > 0.95f && c.g > 0.95f && c.b > 0.95f;
            foreach (var t in h.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (t.name == "Text") t.color = c;
                else if (t.name == "Shadow") t.enabled = white; // koyu yazıda gölge yok
            }
        }

        public void Hide(string id) { if (Items.TryGetValue(id, out var rt) && rt) rt.gameObject.SetActive(false); }
    }

    /// <summary>65 ms 0,97 basma, 95 ms 1 bırakma; tıklama tekilleştirilir (aynı karede ikinci dokunuş yok).</summary>
    internal sealed class SatinPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
    {
        public RectTransform[] Targets;
        public SatinAnim Anim;
        public Action Act;
        private float _last = -1f;
        private bool _down;

        private void Scale(float to, float dur)
        {
            if (Targets == null) return;
            var from = Targets[0] ? Targets[0].localScale.x : 1f;
            if (SatinPanel.ReducedMotion || Anim == null) { foreach (var t in Targets) if (t) t.localScale = Vector3.one * to; return; }
            Anim.Add(dur, k => { float s = Mathf.Lerp(from, to, k); foreach (var t in Targets) if (t) t.localScale = new Vector3(s, s, 1f); });
        }

        public void OnPointerDown(PointerEventData e) { _down = true; Scale(0.97f, 0.065f); }
        public void OnPointerUp(PointerEventData e) { if (_down) Scale(1f, 0.095f); _down = false; }
        public void OnPointerExit(PointerEventData e) { if (_down) Scale(1f, 0.095f); _down = false; }

        public void OnPointerClick(PointerEventData e)
        {
            if (Time.unscaledTime - _last < 0.35f) return;
            _last = Time.unscaledTime;
            Act?.Invoke();
        }
    }
}
