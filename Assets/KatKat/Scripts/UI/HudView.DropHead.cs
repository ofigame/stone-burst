using System.Collections.Generic;
using KatKat.Core;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-04 blok indirme üst alanı (kullanıcı referansı ve ham görseli: "üst kısmı böyle olacak. geri butonu kalkacak. Yıldız olan
    /// alan oyunun tamamlanma yüzdesi olacak. Yıldız yine 3 taneye kadar çıkabilir görsel olarak"; "alanda bekleyen blok oradan cuk diye
    /// şişerek çıkacak. Altındaki ok ise hareketli olacak"; "blok inerken de blok bekleme alanında 3d blokun üretimi gerçekleşsin aşama
    /// aşama").
    /// <para>Krem panel (yapraklı köşeler, duraklat, maskotlu lomboz, yıldızlı tamamlanma çubuğu) tek ölçekte yan yana parçalardan
    /// kurulur; çubuk yatayda uzar. Altında borulu bekleme penceresi: sıradaki blok taş taş belirir (önce alt kat, sonra üst kat), blok
    /// çıkarken şişip söner. Pencerenin altındaki çift ok ışık şeridinde aşağı salınır. Roket/prizma yuvaları pencerenin iki yanında.</para>
    /// </summary>
    public sealed partial class HudView
    {
        /// <summary>Panel sırasının ölçeği (ham görsel pikseli → tuval birimi) ve pencere grubunun ölçeği.</summary>
        private const float DropK = 0.7f, DropKw = 0.72f;
        /// <summary>Panel yüksekliği, pencere üstü, pencere merkezi ve ok şeridinin altı (güvenli üstten, tuval birimi).</summary>
        private const float DropPanelH = 300f * DropK, DropWinTop = DropPanelH - 6f, DropWinH = 224f * DropKw;
        private const float DropWinCenterY = DropWinTop + 90f * DropKw, DropBeamTop = DropWinTop + 220f * DropKw, DropHeadBottom = DropBeamTop + 151f * DropKw - 46f;

        private RectTransform _dropHead, _dropFill, _dropStones, _dropChevron, _dropFillTrack;
        private Text _dropPct;
        private readonly Image[] _dropStars = new Image[3];
        private readonly float[] _dropStarPop = { 1f, 1f, 1f };
        private int _dropStarsLit;
        private bool _dropOn;
        private MascotView _mascotMain, _mascotDrop;

        private sealed class PreviewStone
        {
            public RectTransform Rt;
            public Image Img;
            public float Pop = 1f, Base = 1f;
        }

        private readonly List<PreviewStone> _dropPreview = new List<PreviewStone>();
        private readonly List<PreviewStone> _dropLeaving = new List<PreviewStone>();
        private float _dropLeaveT = 1f;

        private static Sprite DropArt(string n) => Resources.Load<Sprite>("DropHud/" + n);

        /// <summary>Blok indirme üst alanı açık mı (eski başlık, geri al, hedef kartı gizlenir).</summary>
        public bool DropHeader
        {
            get => _dropOn;
            set
            {
                if (value && _dropHead == null) BuildDropHead();
                if (_dropHead == null) return;
                _dropOn = value;
                _dropHead.gameObject.SetActive(value);
                if (_head != null) _head.gameObject.SetActive(!value);
                if (_vr2Panel != null) _vr2Panel.gameObject.SetActive(!value);
                if (_vr2Shade != null) _vr2Shade.gameObject.SetActive(!value);
                if (_mascotMain == null) _mascotMain = _mascot;
                _mascot = value ? _mascotDrop : _mascotMain;
                if (!value) ClearDropPreview();
                LayoutBottom();
                PlaceSkillBar();
            }
        }

        private void BuildDropHead()
        {
            if (DropArt("panel_m") == null) return;
            var head = UiFactory.Rect("DropHead", _safe);
            head.anchorMin = head.anchorMax = new Vector2(0.5f, 1f);
            head.pivot = new Vector2(0.5f, 1f);
            head.sizeDelta = new Vector2(RefWidth, DropHeadBottom);
            head.anchoredPosition = Vector2.zero;
            if (_head != null) head.SetSiblingIndex(_head.GetSiblingIndex() + 1);
            _dropHead = head;

            // Pencere grubu panelin arkasında (borular panelin altından çıkar).
            var win = Img("Window", head, DropArt("window"), new Vector2(0f, -DropWinTop), new Vector2(792f, 224f) * DropKw);
            var beam = Img("Beam", head, DropArt("beam"), new Vector2((880f + 115f - 1002f) * DropKw, -DropBeamTop), new Vector2(230f, 151f) * DropKw);
            _dropChevron = Img("Chevron", beam.rectTransform, DropArt("chevron"), Vector2.zero, new Vector2(230f, 151f) * DropKw).rectTransform;
            _dropChevron.anchorMin = _dropChevron.anchorMax = new Vector2(0.5f, 1f);
            // Bekleme penceresinin iç alanı (ham görsel x 810–1178, y 312–474; pencere parçası 606,296'dan).
            _dropStones = UiFactory.Rect("Next", win.transform);
            _dropStones.anchorMin = _dropStones.anchorMax = new Vector2(0.5f, 1f);
            _dropStones.pivot = new Vector2(0.5f, 0.5f);
            _dropStones.anchoredPosition = new Vector2((994f - 1002f) * DropKw, -(393f - 296f) * DropKw);
            _dropStones.sizeDelta = new Vector2(360f, 156f) * DropKw;

            // Panel: üst güvenli alan dışını da krem zemin örter.
            var fill = UiFactory.Image("TopFill", head, UiArt.Box, new Color32(0xF3, 0xD8, 0xD2, 0xFF));
            fill.raycastTarget = false;
            fill.rectTransform.anchorMin = new Vector2(0f, 1f);
            fill.rectTransform.anchorMax = new Vector2(1f, 1f);
            fill.rectTransform.pivot = new Vector2(0.5f, 0f);
            fill.rectTransform.sizeDelta = new Vector2(0f, 400f);
            fill.rectTransform.anchoredPosition = new Vector2(0f, -40f * DropK);
            float l = -28f, wl = 216f * DropK, wh = 530f * DropK, wr = 210f * DropK, r = RefWidth + 28f;
            Left("PanelL", head, DropArt("panel_l"), l, wl, 300f * DropK);
            float midL = l + wl + wh - 2f, midR = r - wr + 2f;
            Left("PanelM", head, DropArt("panel_m"), midL, midR - midL, 300f * DropK);
            Left("HeadL", head, DropArt("head_l"), l + wl - 1f, wh, 314f * DropK);
            Left("PanelR", head, DropArt("panel_r"), r - wr, wr, 300f * DropK);

            // Yıldız çubuğu (yatayda uzar; sol yıldız ve sağ uç sabit).
            float bx = midL + 18f, bw = midR + 1f - bx; // çubuk parçası sağ köşeye dek (ham görselde x 1790)
            var bar = Left("Bar", head, DropArt("bar"), bx, bw, 300f * DropK);
            bar.type = Image.Type.Sliced;
            bar.pixelsPerUnitMultiplier = 1f / DropK;
            // İç oluk: ham görsel y 112–208 (çubuk parçası y 0–300), x yıldızın sağından sağ uca.
            _dropFillTrack = UiFactory.Rect("Track", bar.transform);
            _dropFillTrack.anchorMin = new Vector2(0f, 1f);
            _dropFillTrack.anchorMax = new Vector2(1f, 1f);
            _dropFillTrack.pivot = new Vector2(0f, 1f);
            _dropFillTrack.offsetMin = new Vector2(170f * DropK, -(208f - 4f) * DropK);
            _dropFillTrack.offsetMax = new Vector2(-134f * DropK, -(112f + 4f) * DropK);
            var green = UiFactory.Image("Fill", _dropFillTrack, Ui3.Rounded(30f, new Color32(0x9C, 0xE8, 0x3A, 0xFF), new Color32(0x3E, 0xA8, 0x1C, 0xFF), 0f, default, 3f, new Color(1f, 1f, 1f, 0.45f), 60), Color.white, true);
            green.raycastTarget = false;
            _dropFill = green.rectTransform;
            _dropFill.anchorMin = new Vector2(0f, 0f);
            _dropFill.anchorMax = new Vector2(0f, 1f);
            _dropFill.pivot = new Vector2(0f, 0.5f);
            _dropFill.anchoredPosition = Vector2.zero;
            // Sol yıldız çubuğun üstünde kalsın: yıldızı yeniden çiz (çubuk parçasının sol ucu).
            var star = UiFactory.Image("StarCap", bar.transform, DropArt("bar"), Color.white);
            star.raycastTarget = false;
            star.type = Image.Type.Filled;
            star.fillMethod = Image.FillMethod.Horizontal;
            star.fillAmount = 205f / 900f;
            star.rectTransform.anchorMin = star.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            star.rectTransform.pivot = new Vector2(0f, 0.5f);
            star.rectTransform.anchoredPosition = Vector2.zero;
            star.rectTransform.sizeDelta = new Vector2(900f, 300f) * DropK;
            for (int i = 0; i < 3; i++)
            {
                var s = UiFactory.Image("Star" + i, _dropFillTrack, PremiumArt.V4("icons/star") ?? ProceduralArt.StarSprite, Color.white);
                s.raycastTarget = false;
                s.preserveAspect = true;
                s.rectTransform.anchorMin = s.rectTransform.anchorMax = new Vector2((i + 1) / 3f, 0.5f);
                s.rectTransform.anchoredPosition = new Vector2(i == 2 ? -18f : 0f, 0f);
                s.rectTransform.sizeDelta = new Vector2(46f, 46f);
                _dropStars[i] = s;
            }
            _dropPct = UiFactory.Title("Pct", _dropFillTrack, "0%", 40, Color.white, new Color32(0x3A, 0x18, 0x6A, 0xFF));
            _dropPct.raycastTarget = false;
            _dropPct.alignment = TMPro.TextAlignmentOptions.Center;
            // Yazı birinci ve ikinci yıldız eşiğinin arasında (yıldızlarla çakışmaz).
            _dropPct.rectTransform.anchorMin = new Vector2(1f / 3f, 0f);
            _dropPct.rectTransform.anchorMax = new Vector2(2f / 3f, 1f);
            _dropPct.rectTransform.offsetMin = new Vector2(22f, 0f);
            _dropPct.rectTransform.offsetMax = new Vector2(-22f, 0f);
            _dropPct.enableAutoSizing = true;
            _dropPct.fontSizeMin = 22;
            _dropPct.fontSizeMax = 40;

            // Duraklat (ham görsel merkez 300,162) ve lomboz (587,156; iç yarıçap ~118).
            float hx = l + wl - 1f;
            var pause = UiFactory.Image("Pause", head, UiArt.Circle, new Color(1f, 1f, 1f, 0f));
            pause.rectTransform.anchorMin = pause.rectTransform.anchorMax = new Vector2(0f, 1f);
            pause.rectTransform.anchoredPosition = new Vector2(hx + (300f - 216f) * DropK, -162f * DropK);
            pause.rectTransform.sizeDelta = new Vector2(150f, 150f);
            var pb = pause.gameObject.AddComponent<Button>();
            pb.onClick.AddListener(() => PausePressed?.Invoke());
            var port = UiFactory.Rect("Porthole", head);
            port.anchorMin = port.anchorMax = new Vector2(0f, 1f);
            port.anchoredPosition = new Vector2(hx + (587f - 216f) * DropK, -156f * DropK);
            port.sizeDelta = new Vector2(236f, 236f) * DropK;
            var mask = UiFactory.Image("Mask", port, UiArt.Circle, Color.white);
            mask.raycastTarget = false;
            UiFactory.Stretch(mask.rectTransform);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var inner = UiFactory.Rect("Inner", mask.transform);
            UiFactory.Stretch(inner);
            var hands = UiFactory.Rect("Hands", mask.transform);
            UiFactory.Stretch(hands);
            float mw = 236f * DropK * 0.98f;
            // Maskot çapası gövde tabanında (kaynak y 770); yüz (y ~520) lombozun ortasına gelir.
            _mascotDrop = MascotView.Create(inner, new Vector2(0f, -(770f - 520f) * mw / 893f), hands, mw);
            SetDropProgress(0f, false);
        }

        private Image Img(string name, RectTransform parent, Sprite sp, Vector2 topPos, Vector2 size)
        {
            var i = UiFactory.Image(name, parent, sp, Color.white);
            i.raycastTarget = false;
            var rt = i.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = topPos;
            rt.sizeDelta = size;
            return i;
        }

        private static Image Left(string name, RectTransform parent, Sprite sp, float x, float w, float h)
        {
            var i = UiFactory.Image(name, parent, sp, Color.white);
            i.raycastTarget = false;
            var rt = i.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(w, h);
            return i;
        }

        /// <summary>Tamamlanma yüzdesi (0–1): yeşil dolgu, yazı, 1/3–2/3–tam eşiklerinde yanan üç yıldız.</summary>
        public void SetDropProgress(float p, bool animate = true)
        {
            if (_dropFill == null) return;
            p = Mathf.Clamp01(p);
            float w = _dropFillTrack.rect.width;
            if (w <= 0f) w = 400f;
            _dropFill.sizeDelta = new Vector2(Mathf.Max(p > 0f ? 40f : 0f, w * p), 0f);
            _dropFill.gameObject.SetActive(p > 0f);
            _dropFillP = p;
            _dropPct.text = Mathf.RoundToInt(p * 100f) + "%";
            int lit = p >= 0.999f ? 3 : p >= 2f / 3f ? 2 : p >= 1f / 3f ? 1 : 0;
            for (int i = 0; i < 3; i++)
            {
                bool on = i < lit;
                _dropStars[i].color = on ? Color.white : new Color(0.85f, 0.78f, 0.95f, 0.38f);
                if (animate && on && i >= _dropStarsLit) { _dropStarPop[i] = 0f; _mascot?.Excite(2); }
            }
            _dropStarsLit = lit;
        }

        private float _dropFillP;
        public float DropProgressShown => _dropFillP;
        public int DropStarsLit => _dropStarsLit;

        /// <summary>
        /// Sıradaki blok: şekil (satır, sütun) ve iki katın renkleri; built kadar taş görünür (önce alt kat, sonra üst kat). Yeni beliren
        /// taş küçükten büyüyerek yerine oturur.
        /// </summary>
        public void SetDropNext(int[,] cells, LayerColor[][] colors, int built)
        {
            if (_dropStones == null) return;
            int n = cells.GetLength(0), total = n * colors.Length;
            if (_dropPreview.Count != total || _dropPreview.Count > 0 && _dropPreview[0].Img.sprite != PremiumArt.Chip(colors[0][0]) && built <= 1)
            {
                ClearDropPreview();
                int rows = 0, cols = 0;
                for (int i = 0; i < n; i++) { rows = Mathf.Max(rows, cells[i, 0] + 1); cols = Mathf.Max(cols, cells[i, 1] + 1); }
                var area = _dropStones.sizeDelta;
                float cell = Mathf.Min(64f, area.x / cols, area.y / rows);
                for (int k = 0; k < colors.Length; k++)
                    for (int i = 0; i < n; i++)
                    {
                        var img = UiFactory.Image("S" + k + i, _dropStones, PremiumArt.Chip(colors[k][i]) ?? UiArt.Chip(colors[k][i]), k == 0 ? new Color(0.78f, 0.78f, 0.78f, 1f) : Color.white);
                        img.raycastTarget = false;
                        img.preserveAspect = true;
                        var rt = img.rectTransform;
                        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                        rt.anchoredPosition = new Vector2((cells[i, 1] - (cols - 1) * 0.5f) * cell, ((rows - 1) * 0.5f - cells[i, 0]) * cell + k * 4f);
                        rt.sizeDelta = new Vector2(cell, cell) * 0.96f;
                        var ps = new PreviewStone { Rt = rt, Img = img, Base = k == 0 ? 1f : 0.72f, Pop = 1f };
                        rt.localScale = Vector3.zero;
                        img.enabled = false;
                        _dropPreview.Add(ps);
                    }
            }
            for (int i = 0; i < _dropPreview.Count; i++)
            {
                var ps = _dropPreview[i];
                bool show = i < built;
                if (show && !ps.Img.enabled) { ps.Img.enabled = true; ps.Pop = 0f; }
                else if (!show) { ps.Img.enabled = false; ps.Pop = 1f; }
            }
        }

        /// <summary>Sıradaki blok pencereden çıkar: taşlar şişip söner (yerine yeni blok üretilmeye başlar).</summary>
        public void DropNextEmerge()
        {
            foreach (var s in _dropLeaving) if (s.Rt != null) Destroy(s.Rt.gameObject);
            _dropLeaving.Clear();
            foreach (var s in _dropPreview) if (s.Img.enabled) _dropLeaving.Add(s); else Destroy(s.Rt.gameObject);
            _dropPreview.Clear();
            _dropLeaveT = 0f;
        }

        private void ClearDropPreview()
        {
            foreach (var s in _dropPreview) if (s.Rt != null) Destroy(s.Rt.gameObject);
            _dropPreview.Clear();
        }

        /// <summary>Testler ve yakalama: önizleme ve yıldız animasyonlarını bitirir.</summary>
        public void FinishDropAnims()
        {
            foreach (var st in _dropPreview) { st.Pop = 1f; st.Rt.localScale = Vector3.one * st.Base; }
            foreach (var st in _dropLeaving) if (st.Rt != null) Destroy(st.Rt.gameObject);
            _dropLeaving.Clear();
            _dropLeaveT = 1f;
            for (int i = 0; i < 3; i++) { _dropStarPop[i] = 1f; if (_dropStars[i] != null) _dropStars[i].rectTransform.localScale = Vector3.one; }
        }

        public int DropPreviewShown { get { int c = 0; foreach (var s in _dropPreview) if (s.Img.enabled) c++; return c; } }

        private void TickDropHead(float dt)
        {
            if (!_dropOn || _dropHead == null) return;
            // Çift ok şeritte aşağı salınır ve aşağıda söner.
            float u = Time.unscaledTime * 1.6f % 1f;
            _dropChevron.anchoredPosition = new Vector2(0f, -u * 26f);
            var cc = _dropChevron.GetComponent<Image>();
            cc.color = new Color(1f, 1f, 1f, u < 0.7f ? 1f : 1f - (u - 0.7f) / 0.3f);
            foreach (var s in _dropPreview)
            {
                if (s.Pop >= 1f) { s.Rt.localScale = Vector3.one * s.Base; continue; }
                s.Pop = Mathf.Min(1f, s.Pop + dt / 0.22f);
                float t = s.Pop, k = t < 0.6f ? Mathf.Lerp(0f, 1.25f, t / 0.6f) : Mathf.Lerp(1.25f, 1f, (t - 0.6f) / 0.4f);
                s.Rt.localScale = Vector3.one * s.Base * k;
            }
            if (_dropLeaveT < 1f)
            {
                _dropLeaveT = Mathf.Min(1f, _dropLeaveT + dt / 0.26f);
                float t = _dropLeaveT, k = 1f + 0.55f * Mathf.Sin(t * Mathf.PI * 0.5f);
                foreach (var s in _dropLeaving)
                {
                    s.Rt.localScale = Vector3.one * s.Base * k;
                    var c = s.Img.color;
                    s.Img.color = new Color(c.r, c.g, c.b, 1f - t * t);
                }
                if (_dropLeaveT >= 1f)
                {
                    foreach (var s in _dropLeaving) if (s.Rt != null) Destroy(s.Rt.gameObject);
                    _dropLeaving.Clear();
                }
            }
            for (int i = 0; i < 3; i++)
            {
                if (_dropStarPop[i] >= 1f) { _dropStars[i].rectTransform.localScale = Vector3.one; continue; }
                _dropStarPop[i] = Mathf.Min(1f, _dropStarPop[i] + dt / 0.4f);
                _dropStars[i].rectTransform.localScale = Vector3.one * (1f + 0.6f * Mathf.Sin(_dropStarPop[i] * Mathf.PI));
            }
            if (_dropFillTrack != null && _dropFillTrack.rect.width > 0f && _dropFill.gameObject.activeSelf)
                _dropFill.sizeDelta = new Vector2(Mathf.Max(40f, _dropFillTrack.rect.width * _dropFillP), 0f);
        }

        /// <summary>Blok indirmede roket/prizma yuvaları pencerenin iki yanında (ikişer).</summary>
        private void LayoutDropTray()
        {
            if (!_dropOn || _trayRoot == null || _skillBar == null) return;
            _skillBar.anchoredPosition = new Vector2(0f, -(DropWinCenterY - BandH * 0.5f));
            _trayRoot.anchorMin = _trayRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _trayRoot.anchoredPosition = Vector2.zero;
            _trayRoot.sizeDelta = new Vector2(RefWidth, TraySlot + 24f);
            _bottomScale = 0.8f;
            float[] xs = { -462f, -352f, 352f, 462f };
            for (int i = 0; i < LevelState.TrayCapacity && i < xs.Length; i++)
            {
                var srt = (RectTransform)_traySlots[i].transform;
                srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.anchoredPosition = new Vector2(xs[i], 0f);
                srt.localScale = Vector3.one * _bottomScale * (i == _traySelected ? TraySelScale : 1f);
            }
        }
    }
}
