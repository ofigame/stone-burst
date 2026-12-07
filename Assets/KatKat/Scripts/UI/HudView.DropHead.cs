using System.Collections.Generic;
using KatKat.Core;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-04 blok indirme ekranı (kullanıcı ham görseli ve referansı: "bunu uygulayalım"; "geri tuşunu kaldır. Oraya oyunun bitiş
    /// sayacını koy"; "alttaki borderı kaldır. referanstaki taş zemini koy"). Önceki istekler korunur: tamamlanma yüzdesi ve 3 yıldız,
    /// bekleyen blok "cuk diye şişerek" çıkar, altındaki ok hareketli, sıradaki 3D blok pencerede aşama aşama üretilir.
    /// <para>Üst sıra: duraklat, yıldızlı tamamlanma çubuğu (sol yıldız 1/3, ikinci 2/3, sağ uçtaki tam), kalan blok sayacı. Altında
    /// borulu cam kapsül sıradaki bloğu tutar; çift ok tahtanın üst kenarına iner. (Sarmaşıklı sütunlar kaldırıldı: kullanıcı "arkaplandaki sarmaşıklı kolonu kaldıralım".) Tahtanın altında taş zemin (tuval kökünde, kuyunun alt kenarına oturur); roket/prizma yuvaları zeminin üstünde.</para>
    /// <para>Ölçüler ham görsel pikselinden (953 px genişlik) <see cref="DropK"/> ile tuval birimine.</para>
    /// </summary>
    public sealed partial class HudView
    {
        /// <summary>Ham görsel pikseli → tuval birimi (953 → 1080).</summary>
        private const float DropK = 1080f / 953f;
        /// <summary>
        /// Görev alanı (2026-12-05, kullanıcı: "Yıldız ile blok üreticisi arasındaki boşluğu. Hedef taş görevi alanı yapalım"): üst
        /// sıranın altından başlayan şeridin yüksekliği, kutu boyu ve aralığı. Kapsül bu kadar aşağıda.
        /// </summary>
        private const float DropGoalsTop = 104f, DropGoalsH = 150f, DropGoalSize = 128f, DropGoalGap = 30f;
        /// <summary>Üst alanın altı (tahtanın üst kenarı; güvenli üstten tuval birimi) ve üst sıranın merkezi.</summary>
        /// 2026-12-07 (kullanıcı: "üretim merkezi ve aynı zamanda depo olan şeyi küçültelim tahtayı yukarı doğru büyütüp satır sayısını
        /// arttıralım"): kapsül CapScale ölçeğinde; kazanılan yükseklik tahtaya gider.
        private const float CapScale = 0.75f;
        private const float DropHeadBottom = (280f - 178f * (1f - CapScale)) * DropK + DropGoalsH, DropRowY = 52f * DropK;
        /// <summary>
        /// Taş zemin görselinin oranı (gezegen zeminleri 1600 × 320). 2026-12-07 (kullanıcı: "taş zemin ince uzun duruyor. kalınlaştıralım
        /// ve sağdan soldan ekrana ful olsun ... alttada boşluk olmasın"): ekran genişliğinde, alt kenarı ekranın altına oturur.
        /// </summary>
        private const float LedgeAspect = 320f / 1600f, LedgeFloorTop = 0.40f;
        /// <summary>Roket/prizma yuva sırasının yüksekliği (kuyu ile taş zemin arası; yuvalar bunun tam ortasında).</summary>
        private const float DropSlotRowH = 140f;

        /// <summary>
        /// Kuyunun altında her ekranda aynı pay (tuval birimi): yuva sırası + taş zeminin ekranda görünen boyu (zemin genişliği
        /// ekran genişliği 1080, altta boşluk yok). 3D köprü kuyuyu bunun üstüne yaslar.
        /// </summary>
        public const float DropBottomReserve = DropSlotRowH + 1080f * LedgeAspect;

        private RectTransform _dropGoals;
        private RectTransform _dropHead, _dropFill, _dropStones, _dropChevron, _dropFillTrack, _dropLedge, _dropFeeder;
        private Text _dropPct, _dropCounter;
        private readonly Image[] _dropStars = new Image[3];
        private readonly float[] _dropStarPop = { 1f, 1f, 1f };
        private float _dropCounterPop = 1f;
        private int _dropStarsLit;
        private bool _dropOn;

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

        private string _dropWorld;
        private Image _dropLedgeImg;
        private Sprite LedgeArt() => (_dropWorld != null ? DropArt("ledge_" + _dropWorld) : null) ?? DropArt("ledge");

        /// <summary>Taş zemin bölümün dünyasının renginde (küre haritanın gezegeni; ThemeDefinition.PlanetId, bkz. Backdrop.SetCave).</summary>
        public void SetDropWorld(string world)
        {
            _dropWorld = world;
            if (_dropLedgeImg != null) _dropLedgeImg.sprite = LedgeArt();
        }

        /// <summary>Blok indirme ekranı açık mı (eski başlık, geri al, hedef kartı gizlenir).</summary>
        public bool DropHeader
        {
            get => _dropOn;
            set
            {
                if (value && _dropHead == null) BuildDropHead();
                if (_dropHead == null) return;
                bool changed = _dropOn != value;
                _dropOn = value;
                if (changed) RebuildChips();
                _dropHead.gameObject.SetActive(value);
                if (_dropLedge != null) _dropLedge.gameObject.SetActive(false); // kuyu konumu gelince açılır
                if (_head != null) _head.gameObject.SetActive(!value);
                if (_vr2Panel != null) _vr2Panel.gameObject.SetActive(!value);
                if (_vr2Shade != null) _vr2Shade.gameObject.SetActive(!value);
                // 2026-12-05 (kullanıcı, iPhone: "Üst çentiğin altı beyaz oluyor. Arkaplan ne ise o olmalı"): krem panelin çentik şeridi de gizlenir.
                if (_vr2Cap != null) _vr2Cap.gameObject.SetActive(!value);
                if (!value) ClearDropPreview();
                if (!value) for (int i = 0; i < _dropSockets.Length; i++) if (_dropSockets[i] != null) _dropSockets[i].gameObject.SetActive(false);
                LayoutBottom();
                PlaceSkillBar();
            }
        }

        private void BuildDropHead()
        {
            if (DropArt("capsule") == null) return;
            var head = UiFactory.Rect("DropHead", _safe);
            head.anchorMin = head.anchorMax = new Vector2(0.5f, 1f);
            head.pivot = new Vector2(0.5f, 1f);
            head.sizeDelta = new Vector2(RefWidth, DropHeadBottom);
            head.anchoredPosition = Vector2.zero;
            if (_head != null) head.SetSiblingIndex(_head.GetSiblingIndex() + 1);
            _dropHead = head;

            // Kapsül (ham görsel x 140–812, y 104–282) ve cam içi (x 360–600, y 125–235).
            // Kapsül ve oklar tahtanın üst kenarını izler (uzun ekranda tahta alta yaslanınca birlikte iner).
            _dropFeeder = UiFactory.Rect("Feeder", head);
            UiFactory.Stretch(_dropFeeder);
            var cap = Img("Capsule", _dropFeeder, DropArt("capsule"), new Vector2(0f, -104f * DropK + 10f - DropGoalsH), new Vector2(672f, 178f) * DropK);
            cap.rectTransform.localScale = Vector3.one * CapScale;
            _dropStones = UiFactory.Rect("Next", cap.transform);
            _dropStones.anchorMin = _dropStones.anchorMax = new Vector2(0.5f, 1f);
            _dropStones.pivot = new Vector2(0.5f, 0.5f);
            _dropStones.anchoredPosition = new Vector2(4f, -76f) * DropK;
            _dropStones.sizeDelta = new Vector2(240f, 110f) * DropK;
            // Çift ok (x 418–534, y 284–338): tahtanın üst kenarına biner.
            var chev = UiFactory.Rect("ChevronBase", _dropFeeder);
            chev.anchorMin = chev.anchorMax = new Vector2(0.5f, 1f);
            chev.pivot = new Vector2(0.5f, 1f);
            chev.anchoredPosition = new Vector2((476f - 476.5f) * DropK, -(104f + 180f * CapScale) * DropK + 10f - DropGoalsH);
            chev.sizeDelta = new Vector2(116f, 54f) * DropK;
            _dropChevron = Img("Chevron", chev, DropArt("chevron2"), Vector2.zero, new Vector2(116f, 54f) * DropK).rectTransform;

            // Görev şeridi: çubuk ile kapsül arasında (kutular BuildDropGoals'ta).
            _dropGoals = UiFactory.Rect("DropGoals", head);
            _dropGoals.anchorMin = _dropGoals.anchorMax = new Vector2(0.5f, 1f);
            _dropGoals.pivot = new Vector2(0.5f, 0.5f);
            _dropGoals.anchoredPosition = new Vector2(0f, -(DropGoalsTop + DropGoalsH * 0.5f));
            _dropGoals.sizeDelta = new Vector2(RefWidth, DropGoalsH);

            // Tamamlanma çubuğu (ham görsel x 184–768, y 24–94); oluk x 248–757, y 38–80.
            var bar = UiFactory.Image("Bar", head, DropArt("bar2"), Color.white, true);
            bar.raycastTarget = false;
            bar.pixelsPerUnitMultiplier = 1f / DropK;
            var brt = bar.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(0f, 1f);
            brt.pivot = new Vector2(0f, 0.5f);
            float bx = 166f * DropK, bw = (800f - 166f) * DropK;
            brt.anchoredPosition = new Vector2(bx, -DropRowY);
            brt.sizeDelta = new Vector2(bw, 70f * DropK);
            _dropFillTrack = UiFactory.Rect("Track", brt);
            _dropFillTrack.anchorMin = Vector2.zero;
            _dropFillTrack.anchorMax = Vector2.one;
            _dropFillTrack.offsetMin = new Vector2(64f, 16f) * DropK;
            _dropFillTrack.offsetMax = new Vector2(-11f, -16f) * DropK;
            var green = UiFactory.Image("Fill", _dropFillTrack, DropArt("fill"), Color.white, true);
            green.pixelsPerUnitMultiplier = 1f / DropK;
            _dropFill = green.rectTransform;
            _dropFill.anchorMin = new Vector2(0f, 0f);
            _dropFill.anchorMax = new Vector2(0f, 1f);
            _dropFill.pivot = new Vector2(0f, 0.5f);
            _dropFill.offsetMin = new Vector2(0f, -2f * DropK);
            _dropFill.offsetMax = new Vector2(0f, 2f * DropK);
            _dropPct = UiFactory.Title("Pct", _dropFillTrack, "0%", 40, Color.white, new Color32(0x24, 0x14, 0x40, 0xFF));
            _dropPct.raycastTarget = false;
            _dropPct.alignment = TMPro.TextAlignmentOptions.Center;
            _dropPct.rectTransform.anchorMin = new Vector2(0.3f, 0f);
            _dropPct.rectTransform.anchorMax = new Vector2(0.6f, 1f);
            _dropPct.rectTransform.offsetMin = new Vector2(0f, -6f);
            _dropPct.rectTransform.offsetMax = new Vector2(0f, 6f);
            // Yıldızlar: 1. soldaki büyük yıldız (sönükken gri örtü), 2. ve 3. olukta 2/3 ve sağ uçta.
            for (int i = 0; i < 3; i++)
            {
                var s = UiFactory.Image("Star" + i, i == 0 ? brt : _dropFillTrack, DropArt("star_off"), Color.white);
                s.preserveAspect = true;
                var srt = s.rectTransform;
                if (i == 0)
                {
                    srt.anchorMin = srt.anchorMax = new Vector2(0f, 0.5f);
                    srt.anchoredPosition = new Vector2((216f - 184f) * DropK, 0f);
                    srt.sizeDelta = new Vector2(58f, 62f) * DropK * 1.3f;
                }
                else
                {
                    srt.anchorMin = srt.anchorMax = new Vector2(i == 1 ? 0.7f : 0.95f, 0.5f);
                    srt.anchoredPosition = Vector2.zero;
                    srt.sizeDelta = new Vector2(58f, 62f) * DropK;
                }
                _dropStars[i] = s;
            }

            // Duraklat (x 42–136, y 17–113) ve kalan blok sayacı (geri tuşunun yerinde).
            var pause = Img("Pause", head, DropArt("pause"), Vector2.zero, new Vector2(94f, 96f) * DropK);
            pause.raycastTarget = true; // önceki sürümde kapalıydı: düğme tıklanmıyordu
            pause.rectTransform.anchorMin = pause.rectTransform.anchorMax = new Vector2(0f, 1f);
            pause.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            pause.rectTransform.anchoredPosition = new Vector2(89f * DropK - 18f, -DropRowY);
            pause.gameObject.AddComponent<Button>().onClick.AddListener(() => PausePressed?.Invoke());
            var counter = Img("Counter", head, DropArt("counter"), Vector2.zero, new Vector2(96f, 98f) * DropK);
            counter.rectTransform.anchorMin = counter.rectTransform.anchorMax = new Vector2(1f, 1f);
            counter.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            counter.rectTransform.anchoredPosition = new Vector2(-(89f * DropK - 18f), -DropRowY);
            _dropCounter = UiFactory.Title("Count", counter.transform, "0", 50, Color.white, new Color32(0x0A, 0x3C, 0x3E, 0xFF));
            _dropCounter.raycastTarget = false;
            _dropCounter.alignment = TMPro.TextAlignmentOptions.Center;
            UiFactory.Stretch(_dropCounter.rectTransform);
            _dropCounter.enableAutoSizing = true;
            _dropCounter.fontSizeMin = 26;
            _dropCounter.fontSizeMax = 50;
            _dropCounter.rectTransform.offsetMin = new Vector2(16f, 14f);
            _dropCounter.rectTransform.offsetMax = new Vector2(-16f, -14f);
            if (_moves != null) _dropCounter.text = _moves.text;

            // Taş zemin: tuval kökünde en arkada (güvenli alanın altına da uzanır).
            var ledge = UiFactory.Image("DropLedge", transform, LedgeArt(), Color.white);
            _dropLedgeImg = ledge;
            ledge.raycastTarget = false;
            _dropLedge = ledge.rectTransform;
            _dropLedge.SetAsFirstSibling();
            _dropLedge.anchorMin = _dropLedge.anchorMax = new Vector2(0.5f, 0.5f);
            _dropLedge.pivot = new Vector2(0.5f, 1f);
            _dropLedge.gameObject.SetActive(false);
            SetDropProgress(0f, false);
        }

        /// <summary>Blok indirme görev kutuları: ortalı tek sıra (dizin sırası korunur; su görevi yok).</summary>
        private void BuildDropGoals(IList<GoalState> goals)
        {
            int n = goals.Count;
            for (int i = 0; i < n; i++)
            {
                var c = GoalChip.CreateDrop(_dropGoals, goals[i], DropGoalSize);
                c.Root.anchorMin = c.Root.anchorMax = new Vector2(0.5f, 0.5f);
                c.Root.pivot = new Vector2(0.5f, 0.5f);
                c.Root.anchoredPosition = new Vector2((i - (n - 1) * 0.5f) * (DropGoalSize + DropGoalGap), 0f);
                _chips.Add(c);
            }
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

        /// <summary>Kalan blok sayacı (geri tuşunun yerinde); azalınca kısa sekme.</summary>
        private void SetDropCounter(int moves)
        {
            if (_dropCounter == null) return;
            string t = moves.ToString();
            if (_dropCounter.text != t && _dropOn) _dropCounterPop = 0f;
            _dropCounter.text = t;
        }

        /// <summary>Tamamlanma yüzdesi (0–1): yeşil dolgu, yazı, 1/3–2/3–tam eşiklerinde yanan üç yıldız.</summary>
        public void SetDropProgress(float p, bool animate = true)
        {
            if (_dropFill == null) return;
            p = Mathf.Clamp01(p);
            _dropFillP = p;
            SizeDropFill();
            _dropPct.text = Mathf.RoundToInt(p * 100f) + "%";
            int lit = p >= 0.999f ? 3 : p >= 2f / 3f ? 2 : p >= 1f / 3f ? 1 : 0;
            var on = DropArt("star_on");
            for (int i = 0; i < 3; i++)
            {
                bool l = i < lit;
                // Soldaki büyük yıldız çubuğun kendi altın yıldızı: yanınca gri örtü kalkar.
                if (i == 0) _dropStars[0].enabled = !l;
                else _dropStars[i].sprite = l ? on : DropArt("star_off");
                if (animate && l && i >= _dropStarsLit) _dropStarPop[i] = 0f;
            }
            _dropStarsLit = lit;
        }

        private void SizeDropFill()
        {
            float w = _dropFillTrack.rect.width;
            if (w <= 0f) w = 500f;
            float minW = 40f * DropK;
            _dropFill.gameObject.SetActive(_dropFillP > 0f);
            _dropFill.sizeDelta = new Vector2(Mathf.Max(minW, w * _dropFillP), _dropFill.sizeDelta.y);
        }

        private float _dropFillP;
        public float DropProgressShown => _dropFillP;
        public int DropStarsLit => _dropStarsLit;

        /// <summary>
        /// Sıradaki blok: şekil (satır, sütun) ve katların renkleri; built kadar taş görünür (çok katta önce alt kat). Yeni beliren taş
        /// küçükten büyüyerek yerine oturur.
        /// </summary>
        public void SetDropNext(int[,] cells, LayerColor[][] colors, int built, int mystery = 0)
        {
            if (_dropStones == null) return;
            int n = cells.GetLength(0), total = n * colors.Length;
            bool multi = colors.Length > 1;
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
                        bool lower = multi && k == 0;
                        var img = UiFactory.Image("S" + k + i, _dropStones, (mystery >> i & 1) != 0 ? KatKat.View.MysteryArt.Sprite() : PremiumArt.Chip(colors[k][i]) ?? UiArt.Chip(colors[k][i]), lower ? new Color(0.78f, 0.78f, 0.78f, 1f) : Color.white);
                        img.raycastTarget = false;
                        img.preserveAspect = true;
                        var rt = img.rectTransform;
                        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                        rt.anchoredPosition = new Vector2((cells[i, 1] - (cols - 1) * 0.5f) * cell, ((rows - 1) * 0.5f - cells[i, 0]) * cell + k * 4f);
                        rt.sizeDelta = new Vector2(cell, cell) * 0.96f;
                        var ps = new PreviewStone { Rt = rt, Img = img, Base = multi && k > 0 ? 0.72f : 1f, Pop = 1f };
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

        /// <summary>Sıradaki blok kapsülden çıkar: taşlar şişip söner (yerine yeni blok üretilmeye başlar).</summary>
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

        /// <summary>Testler ve yakalama: önizleme, yıldız ve sayaç animasyonlarını bitirir; zemini kuyuya oturtur.</summary>
        public void FinishDropAnims()
        {
            foreach (var st in _dropPreview) { st.Pop = 1f; st.Rt.localScale = Vector3.one * st.Base; }
            foreach (var st in _dropLeaving) if (st.Rt != null) Destroy(st.Rt.gameObject);
            _dropLeaving.Clear();
            _dropLeaveT = 1f;
            _dropCounterPop = 1f;
            for (int i = 0; i < 3; i++) { _dropStarPop[i] = 1f; if (_dropStars[i] != null) _dropStars[i].rectTransform.localScale = Vector3.one; }
            PlaceDropLedge();
        }

        public int DropPreviewShown { get { int c = 0; foreach (var s in _dropPreview) if (s.Img.enabled) c++; return c; } }

        /// <summary>
        /// Taş zemin kuyunun alt kenarına oturur (3D tahtanın izdüşümünden), kapsül ve oklar üst kenarına iner; roket/prizma yuvaları
        /// zeminin üstünde. Dönüşüm görüş alanı oranıyla (tuval kamerayı tam kaplar; ekran pikseli yakalama boyutundan bağımsız).
        /// </summary>
        private void PlaceDropLedge()
        {
            if (_dropLedge == null) return;
            var br = KatKat.Board3D.Board3DBridge.IsOn ? KatKat.Board3D.Board3DBridge.Instance : null;
            var cam = _canvas != null ? _canvas.worldCamera : null;
            if (!_dropOn || br == null || cam == null || !br.HasWell)
            {
                _dropLedge.gameObject.SetActive(false);
                if (_rig != null) _rig.gameObject.SetActive(false);
                if (_snakeRoot != null) _snakeRoot.gameObject.SetActive(false);
                return;
            }
            var root = (RectTransform)transform;
            var rr = root.rect;
            Vector2 Local(Vector3 world)
            {
                var v = cam.WorldToViewportPoint(world);
                return new Vector2(rr.xMin + v.x * rr.width, rr.yMin + v.y * rr.height);
            }
            var bottom = Local(br.WellBottomWorld);
            float w = rr.width, h = w * LedgeAspect;
            // 2026-12-05 (kullanıcı: "roket ve prizma yuvaları taş zemin ile tahta arasında boşlukta olmalı"): taş zemin ekranın altına
            // oturur; yuvalar kuyunun alt kenarı ile zeminin tam ortasında (kuyu DropBottomReserve payının üstünde).
            // Zemin kuyuya göre: yatay ekranda/geniş tuvalde zemin büyüse de yuva sırası kuyunun altında sabit kalır (telefonda bu
            // nokta zemin üstüdür; DropBottomReserve).
            // Zeminin alt kenarı ekranın altında (boşluk yok, kırpılma yok); yuvalar kuyu ile zemin arasında.
            float ledgeTop = rr.yMin + h;
            _dropLedge.gameObject.SetActive(true);
            _dropLedge.sizeDelta = new Vector2(w, h);
            _dropLedge.anchoredPosition = new Vector2(0f, ledgeTop);
            float SafeY(Vector2 rootLocal) => _safe.InverseTransformPoint(root.TransformPoint(rootLocal)).y;
            float safeTop = _safe.rect.yMax;
            if (_dropFeeder != null)
            {
                float drop = Mathf.Max(0f, safeTop - SafeY(Local(br.WellTopWorld)) - DropHeadBottom - WaterRigLift);
                _dropFeeder.anchoredPosition = new Vector2(0f, -drop);
                // Görev şeridi çubuk ile kapsül arasında dikeyde ortalı (kullanıcı: "Görev taşlarıda bulunduğu alanda dikeyde ortalı
                // olmalı"): kapsül inince yarısı kadar iner. Taban düzende şerit merkezi (179) çubuk altı (~99) ile kapsül üstü (~258) ortası.
                if (_dropGoals != null) _dropGoals.anchoredPosition = new Vector2(0f, -(DropGoalsTop + DropGoalsH * 0.5f) - drop * 0.5f);
            }
            LayoutWaterRig(br, Local);
            LayoutSnake(br, Local);
            if (_skillBar != null)
            {
                // Tam orta: kuyunun alt kenarı ile taş döşemenin üst kenarı (görselin üstünden ~%40; uçlardaki gezegen süsleri sayılmaz).
                float c = SafeY(new Vector2(0f, (bottom.y + ledgeTop - h * LedgeFloorTop) * 0.5f));
                _skillBar.anchoredPosition = new Vector2(0f, -(safeTop - c) + _skillBar.sizeDelta.y * 0.5f);
            }
        }

        private void TickDropHead(float dt)
        {
            if (!_dropOn || _dropHead == null) return;
            PlaceDropLedge();
            // Çift ok aşağı salınır ve aşağıda söner.
            float u = Time.unscaledTime * 1.6f % 1f;
            _dropChevron.anchoredPosition = new Vector2(0f, -u * 22f);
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
            if (_dropCounter != null)
            {
                if (_dropCounterPop < 1f) _dropCounterPop = Mathf.Min(1f, _dropCounterPop + dt / 0.3f);
                _dropCounter.rectTransform.localScale = Vector3.one * (1f + 0.3f * Mathf.Sin(_dropCounterPop * Mathf.PI));
            }
            if (_dropFillTrack != null && _dropFillTrack.rect.width > 0f) SizeDropFill();
            TickDropWater(dt);
        }

        /// <summary>Yuva ölçeği ve yatay konumları.</summary>
        private const float DropSlotScale = 0.72f;
        private static readonly float[] DropSlotXs = { -201f, -67f, 67f, 201f };
        /// <summary>Blok indirmede roket/prizma yuvası sayısı (kullanıcı 2026-12-05: "roket ve prizma alanı 4 değil 2 tane olsun").</summary>
        /// 2026-12-06 (kullanıcı: "özel taş yuvası kalksın. Daha sonra güçlendiriciler için açarız"): kaydırma oyununda yuva yok; özel taş
        /// tahtada durur.
        // 2026-12-06 (kullanıcı: "Tahtanın alt kısmındaki roket alanımızda 2 yer olsun"): kaydırma oyununda da iki yuva.
        public static int DropSlotCount => 2;
        private static readonly float[] DropSlotXs2 = { -90f, 90f };
        private readonly Image[] _dropSockets = new Image[LevelState.TrayCapacity];
        private static readonly Color DropSocketColor = new Color32(0x16, 0x0B, 0x2E, 0xB8);

        /// <summary>
        /// Blok indirmede roket/prizma yuvaları (kullanıcı: "roket ve prizma alanı yok. Onları göremiyorum"); 2026-12-05'ten beri taş
        /// zeminin üstünde yan yana dört yuva (önce kapsülün iki yanında).
        /// Mor zeminde boş yuva görünsün diye her yuvanın arkasında düz koyu yuva diski.
        /// </summary>
        private void LayoutDropTray()
        {
            if (_trayRoot == null || _skillBar == null) return;
            for (int i = 0; i < _dropSockets.Length; i++) if (_dropSockets[i] != null) _dropSockets[i].gameObject.SetActive(_dropOn && i < DropSlotCount);
            if (!_dropOn) return;
            _trayRoot.anchorMin = _trayRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _trayRoot.anchoredPosition = Vector2.zero;
            _trayRoot.sizeDelta = new Vector2(RefWidth, TraySlot + 24f);
            _bottomScale = DropSlotScale;
            var xs = DropSlotCount == 2 ? (_snakeCage ? DropSlotXsSnake : DropSlotXs2) : DropSlotXs;
            for (int i = 0; i < LevelState.TrayCapacity; i++)
            {
                if (i >= xs.Length || i >= DropSlotCount) { _traySlots[i].gameObject.SetActive(false); continue; }
                var srt = (RectTransform)_traySlots[i].transform;
                srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.anchoredPosition = new Vector2(xs[i], 0f);
                srt.localScale = Vector3.one * _bottomScale * (i == _traySelected ? TraySelScale : 1f);
                if (_dropSockets[i] == null)
                {
                    // 2026-12-05 (kullanıcı: "o yuvalar ana oyundaki gibi düz koyu renk olmalı kabartı olmayacak"): düz koyu daire.
                    var sock = UiFactory.Image("DropSocket", srt, UiArt.Circle, DropSocketColor);
                    sock.raycastTarget = false;
                    UiFactory.Place(sock.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(TraySlot, TraySlot) * 1.08f);
                    sock.transform.SetAsFirstSibling();
                    _dropSockets[i] = sock;
                }
            }
            PlaceDropLedge();
        }
    }
}
