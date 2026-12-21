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
        // 2026-12-07 referans görünümü (kullanıcı: "bire bir bunu istiyorum"): görev paneli 178 birim, yuva 138, aralık 40.
        // 2026-12-07 (kullanıcı: "üst kısımda görev alanını daha küçük yapıp tahtayı üste doğru uzatalım"): şerit ~%65 boyda; kazanılan
        // yükseklik tahtaya (tools/drop-levels.js satır sayısı bu paya göre). Sonra ("boşluklar fazla"): şerit çubuğa ve boruya yakın.
        private const float DropGoalsTop = 132f, DropGoalsH = 100f, DropGoalSize = 128f, DropGoalGap = 28f;
        // 2026-12-08 kullanıcı: "görev alanındaki görev nesnelerini biraz büyüt aşağıya doğru büyüt altlarında alan var" (92 → 128):
        // üst kenar eski yerinde kalır, büyüme aşağı doğru.
        // Sonra ("görev rozeti tahta ile yıldız çubuğunun tam ortasında olsun"): rozetler şeritte ortalı, şerit çubuk ile tahta arasında.
        private const float DropBarBottom = 136f;
        private const float FrameTopClear = 38f; // çerçeve dokusunun üstündeki saydam pay (görünen bant bunun altında başlar) // yıldız çubuğunun alt kenarı (güvenli üstten tuval birimi)
        private const float GoalPanelPad = 48f, GoalPanelH = 118f;
        /// <summary>Üst alanın altı (tahtanın üst kenarı; güvenli üstten tuval birimi) ve üst sıranın merkezi.</summary>
        /// 2026-12-07 (kullanıcı: "üretim merkezi ve aynı zamanda depo olan şeyi küçültelim tahtayı yukarı doğru büyütüp satır sayısını
        /// arttıralım"): kapsül CapScale ölçeğinde; kazanılan yükseklik tahtaya gider.
        private const float CapScale = 0.75f;
        /// 2026-12-07 (kullanıcının çizdiği ekran: "üretim merkezini kaldır. tahtaya akıtan vana ve boru kalsın. akıtma olmayan bölümlerde
        /// ise aşağı ok olsun"): kapsül gizli; görev şeridinin altında yalnız boru sırası (vana üstü kuyunun üst kenarından ~105 birim).
        private const float DropPipeRowH = 60f, DropArrowRowH = 10f;
        // 2026-12-07 (kullanıcı: "boruyu tam bordera oturtalım yukarıdan alan açmaya da gerek kalmaz"; ok tahtanın içinde): boru ekseni
        // kuyunun üst kenarında, üstte yalnız vananın taşan kısmı kadar pay; ok sırası yok.
        /// <summary>Akıtmalı bölüm mü (boru sırası); değilse yalnız aşağı ok, tahta o kadar yukarı uzar. Tahta kurulmadan önce atanır.</summary>
        public bool DropFlowRow { get; set; }

        /// <summary>Aşağı ok (dizme aşaması); 2026-12-08 kullanıcı: "Blok inme bittikten sonra ok ortadan kalksın".</summary>
        public bool DropChevronOn { get => _dropChevronOn; set { _dropChevronOn = value; SetSatinPhase(!value); } }
        private bool _dropChevronOn = true;
        private float DropHeadBottom => Satin.On ? SatBoardTop : DropGoalsTop + DropGoalsH + (DropFlowRow ? DropPipeRowH : DropArrowRowH);
        private const float DropRowY = 88f; // 2026-12-07 referans: üst sıra merkezi (yıldızlar çubuğun üstüne taşar)
        /// <summary>
        /// Taş zemin görselinin oranı (gezegen zeminleri 1600 × 320). 2026-12-07 (kullanıcı: "taş zemin ince uzun duruyor. kalınlaştıralım
        /// ve sağdan soldan ekrana ful olsun ... alttada boşluk olmasın"): ekran genişliğinde, alt kenarı ekranın altına oturur.
        /// </summary>
        // 2026-12-07 referans görünümü: alt taban (Resources/DropRef/base, 886 × 230; uçlarda kristalli kaideler, 9 dilim) ekran
        // genişliğinde, kaideler referanstaki boyda; döşeme üstü görselin üstünden %43 aşağıda.
        private const float LedgeAspect = 250f / 1080f, LedgeFloorTop = 0.43f;
        /// <summary>Roket/prizma yuva sırasının yüksekliği (kuyu ile taş zemin arası; yuvalar bunun tam ortasında).</summary>
        /// 2026-12-07 (kullanıcı: "alttaki taş zemin ile tahta arasındaki roket alanını tam sığdıralım, roket alanı ile taş zemin ve tahta
        /// arasına az boşluk koyalım"): yuva çapı ~95 (TraySlot × 1,08 × 0,72), üstte ve altta ~15 birim; zeminin döşeme üstü görselin
        /// üstünden %40 aşağıda olduğu için o pay (216 × 0,4) bu sıraya dahildir.
        private const float DropSlotRowTight = 125f - 1080f * LedgeAspect * LedgeFloorTop;
        /// <summary>Yılan bölümü işareti (yuva dizilimi için). 2026-12-07 (kullanıcı: "tahtanın alt kısmı mutlaka bu ölçüde olacak. eğer
        /// kafes gelirse aşağıya doğru sarksın taş zeminin üstüne taşabilir"): alt pay her bölümde aynı; kafes zeminin üstüne sarkar.</summary>
        public static bool DropSnakeReserve;
        private static float DropSlotRowH => DropSlotRowTight;

        /// <summary>
        /// Kuyunun altında her ekranda aynı pay (tuval birimi): yuva sırası + taş zeminin ekranda görünen boyu (zemin genişliği
        /// ekran genişliği 1080, altta boşluk yok). 3D köprü kuyuyu bunun üstüne yaslar.
        /// </summary>
        public static float DropBottomReserve => Satin.On ? (PlatformLayoutOn ? PlatBottomReserve : SatBottomH) : DropSlotRowH + 1080f * LedgeAspect;

        private RectTransform _dropGoals;
        private Image _dropGoalPanel;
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
        /// <summary>2026-12-07 referans görünümü parçaları (Resources/DropRef; Editor/DropRefImporter).</summary>
        private static Sprite RefArt(string n) => KatKat.View.DropTheme.Sprite(n); // 2026-12-07: 10 bölümde bir tema (DropTheme)

        private string _dropWorld;
        private Image _dropLedgeImg;
        private Sprite LedgeArt() => RefArt("base") ?? (_dropWorld != null ? DropArt("ledge_" + _dropWorld) : null) ?? DropArt("ledge");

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

        private Image _dropBarImg, _dropFillImg, _dropPauseImg, _dropCounterImg;

        /// <summary>2026-12-07 (kullanıcı: "bu temalar 10 bölümde bir değişecek"): bölüm başında temanın görselleri ve yazı kenar rengi
        /// (KatKat.View.DropTheme). Düzen aynı kalır.</summary>
        public void ApplyDropTheme()
        {
            if (Satin.On) return; // 2026-12-13 Crystal Satin görünümünde tema parçaları kullanılmaz (HudView.DropSatin)
            void Set(Image i, string n) { if (i == null) return; var sp = RefArt(n); if (sp != null) i.sprite = sp; }
            Set(_dropBarImg, "bar"); Set(_dropFillImg, "fill"); Set(_dropPauseImg, "pause"); Set(_dropCounterImg, "moves");
            for (int i = 0; i < _dropStars.Length; i++) Set(_dropStars[i], "star" + i);
            if (_dropChevron != null) Set(_dropChevron.GetComponent<Image>(), "chevron");
            Set(_dropGoalPanel, "goalpanel");
            for (int i = 0; i < _dropSockets.Length; i++) Set(_dropSockets[i], "socket");
            if (_dropLedgeImg != null) _dropLedgeImg.sprite = LedgeArt();
            var o = KatKat.View.DropTheme.Current.Outline;
            if (_dropPct != null) UiTypography.StyleTitle(_dropPct, o);
            if (_dropCounter != null) UiTypography.StyleTitle(_dropCounter, o);
        }

        private void BuildDropHead()
        {
            if (DropArt("capsule") == null) return;
            var head = UiFactory.Rect("DropHead", _safe);
            head.anchorMin = head.anchorMax = new Vector2(0.5f, 1f);
            head.pivot = new Vector2(0.5f, 1f);
            head.sizeDelta = new Vector2(RefWidth, DropGoalsTop + DropGoalsH + DropPipeRowH);
            head.anchoredPosition = Vector2.zero;
            if (_head != null) head.SetSiblingIndex(_head.GetSiblingIndex() + 1);
            _dropHead = head;

            // Kapsül (ham görsel x 140–812, y 104–282) ve cam içi (x 360–600, y 125–235).
            // Kapsül ve oklar tahtanın üst kenarını izler (uzun ekranda tahta alta yaslanınca birlikte iner).
            _dropFeeder = UiFactory.Rect("Feeder", head);
            UiFactory.Stretch(_dropFeeder);
            var cap = Img("Capsule", _dropFeeder, DropArt("capsule"), new Vector2(0f, -104f * DropK + 10f - DropGoalsH), new Vector2(672f, 178f) * DropK);
            cap.rectTransform.localScale = Vector3.one * CapScale;
            cap.gameObject.SetActive(false); // üretim merkezi kaldırıldı (önizleme taşları içinde gizli kalır)
            _dropStones = UiFactory.Rect("Next", cap.transform);
            _dropStones.anchorMin = _dropStones.anchorMax = new Vector2(0.5f, 1f);
            _dropStones.pivot = new Vector2(0.5f, 0.5f);
            _dropStones.anchoredPosition = new Vector2(4f, -76f) * DropK;
            _dropStones.sizeDelta = new Vector2(240f, 110f) * DropK;
            // Çift ok (x 418–534, y 284–338): tahtanın üst kenarına biner.
            var chev = UiFactory.Rect("ChevronBase", _dropFeeder);
            chev.anchorMin = chev.anchorMax = new Vector2(0.5f, 1f);
            chev.pivot = new Vector2(0.5f, 1f);
            chev.anchoredPosition = new Vector2(0f, -(DropHeadBottom - 54f * DropK - 18f));
            chev.sizeDelta = new Vector2(66f, 60f);
            _dropChevron = Img("Chevron", chev, RefArt("chevron") ?? DropArt("chevron2"), Vector2.zero, new Vector2(66f, 60f)).rectTransform;

            // Görev şeridi: çubuk ile kapsül arasında (kutular BuildDropGoals'ta).
            _dropGoals = UiFactory.Rect("DropGoals", head);
            _dropGoals.anchorMin = _dropGoals.anchorMax = new Vector2(0.5f, 1f);
            _dropGoals.pivot = new Vector2(0.5f, 0.5f);
            _dropGoals.anchoredPosition = new Vector2(0f, -(DropGoalsTop + DropGoalsH * 0.5f));
            _dropGoals.sizeDelta = new Vector2(RefWidth, DropGoalsH);

            // 2026-12-07 referans görünümü: altın çerçeveli mor çubuk (Resources/DropRef/bar, 638 × 140, görsel pikseli = tuval birimi),
            // oluk x 26–611, y 53–109; üç yıldız çubuğun üst kenarında (referanstaki yerlerinde), yanınca parlar.
            var bar = UiFactory.Image("Bar", head, RefArt("bar"), Color.white);
            _dropBarImg = bar;
            bar.raycastTarget = false;
            var brt = bar.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 1f);
            brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(638f, 140f);
            brt.anchoredPosition = new Vector2(0f, -DropRowY + 11.5f);
            _dropFillTrack = UiFactory.Rect("Track", brt);
            _dropFillTrack.anchorMin = _dropFillTrack.anchorMax = new Vector2(0f, 1f);
            _dropFillTrack.pivot = new Vector2(0f, 1f);
            _dropFillTrack.anchoredPosition = new Vector2(32f, -58f);
            _dropFillTrack.sizeDelta = new Vector2(573f, 46f);
            var fill = UiFactory.Image("Fill", _dropFillTrack, RefArt("fill"), Color.white, true);
            _dropFillImg = fill;
            fill.raycastTarget = false;
            fill.pixelsPerUnitMultiplier = 44f / 46f;
            _dropFill = fill.rectTransform;
            _dropFill.anchorMin = new Vector2(0f, 0f);
            _dropFill.anchorMax = new Vector2(0f, 1f);
            _dropFill.pivot = new Vector2(0f, 0.5f);
            _dropFill.offsetMin = Vector2.zero;
            _dropFill.offsetMax = Vector2.zero;
            _dropPct = UiFactory.Title("Pct", _dropFillTrack, "0%", 42, Color.white, new Color32(0x2A, 0x08, 0x4A, 0xFF));
            _dropPct.raycastTarget = false;
            _dropPct.alignment = TMPro.TextAlignmentOptions.Center;
            UiFactory.Stretch(_dropPct.rectTransform);
            _dropPct.rectTransform.offsetMin = new Vector2(0f, -8f);
            _dropPct.rectTransform.offsetMax = new Vector2(0f, 8f);
            float[] starX = { 152f, 362f, 497f }, starW = { 108f, 98f, 98f };
            for (int i = 0; i < 3; i++)
            {
                var st = UiFactory.Image("Star" + i, brt, RefArt("star" + i), Color.white);
                st.raycastTarget = false;
                var srt = st.rectTransform;
                srt.anchorMin = srt.anchorMax = new Vector2(0f, 1f);
                srt.pivot = new Vector2(0.5f, 0.5f);
                srt.anchoredPosition = new Vector2(starX[i] + starW[i] * 0.5f, -37.5f);
                srt.sizeDelta = new Vector2(starW[i], 75f);
                _dropStars[i] = st;
            }

            // Duraklat (x 42–136, y 17–113) ve kalan blok sayacı (geri tuşunun yerinde).
            var pause = Img("Pause", head, RefArt("pause") ?? DropArt("pause"), Vector2.zero, new Vector2(123f, 123f));
            _dropPauseImg = pause;
            pause.raycastTarget = true; // önceki sürümde kapalıydı: düğme tıklanmıyordu
            pause.rectTransform.anchorMin = pause.rectTransform.anchorMax = new Vector2(0f, 1f);
            pause.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            pause.rectTransform.anchoredPosition = new Vector2(92f, -DropRowY);
            pause.gameObject.AddComponent<Button>().onClick.AddListener(() => PausePressed?.Invoke());
            var counter = Img("Counter", head, RefArt("moves") ?? DropArt("counter"), Vector2.zero, new Vector2(135f, 138f));
            _dropCounterImg = counter;
            counter.rectTransform.anchorMin = counter.rectTransform.anchorMax = new Vector2(1f, 1f);
            counter.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            counter.rectTransform.anchoredPosition = new Vector2(-92f, -DropRowY);
            _dropCounter = UiFactory.Title("Count", counter.transform, "0", 58, Color.white, new Color32(0x2A, 0x08, 0x4A, 0xFF));
            _dropCounter.raycastTarget = false;
            _dropCounter.alignment = TMPro.TextAlignmentOptions.Center;
            UiFactory.Stretch(_dropCounter.rectTransform);
            _dropCounter.enableAutoSizing = true;
            _dropCounter.fontSizeMin = 26;
            _dropCounter.fontSizeMax = 58;
            _dropCounter.rectTransform.offsetMin = new Vector2(26f, 30f);
            _dropCounter.rectTransform.offsetMax = new Vector2(-26f, -26f);
            _dropCounter.text = _dropLevelNo > 0 ? _dropLevelNo.ToString() : _moves != null ? _moves.text : "0";

            // Taş zemin: tuval kökünde en arkada (güvenli alanın altına da uzanır).
            var ledge = UiFactory.Image("DropLedge", transform, LedgeArt(), Color.white);
            _dropLedgeImg = ledge;
            ledge.raycastTarget = false;
            _dropLedge = ledge.rectTransform;
            _dropLedge.SetAsFirstSibling();
            _dropLedge.anchorMin = _dropLedge.anchorMax = new Vector2(0.5f, 0.5f);
            _dropLedge.pivot = new Vector2(0.5f, 1f);
            _dropLedge.gameObject.SetActive(false);
            if (Satin.On) BuildSatinHead(head);
            SetDropProgress(0f, false);
        }

        /// <summary>Blok indirme görev kutuları: ortalı tek sıra (dizin sırası korunur; su görevi yok).</summary>
        private void BuildDropGoals(IList<GoalState> goals)
        {
            int n = goals.Count;
            // 2026-12-07 referans görünümü: yuvalar altın kapaklı mor panelde (Resources/DropRef/goalpanel, 9 dilim).
            if (_dropGoalPanel == null && RefArt("goalpanel") != null)
            {
                _dropGoalPanel = UiFactory.Image("Panel", _dropGoals, RefArt("goalpanel"), Color.white, true);
                _dropGoalPanel.raycastTarget = false;
                _dropGoalPanel.pixelsPerUnitMultiplier = 200f / GoalPanelH;
                _dropGoalPanel.rectTransform.anchorMin = _dropGoalPanel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                _dropGoalPanel.rectTransform.SetAsFirstSibling();
            }
            if (_dropGoalPanel != null)
            {
                // 2026-12-07 (kullanıcı: "görev alanındaki çerçeveyi kaldıralım sadece görev taşı ve dış ince bireysel çerçevesi kalsın").
                _dropGoalPanel.gameObject.SetActive(false);
                _dropGoalPanel.rectTransform.sizeDelta = new Vector2(n * DropGoalSize + (n - 1) * DropGoalGap + 2f * GoalPanelPad, GoalPanelH);
                _dropGoalPanel.rectTransform.anchoredPosition = Vector2.zero;
            }
            for (int i = 0; i < n; i++)
            {
                var c = GoalChip.CreateDrop(_dropGoals, goals[i], DropGoalSize);
                c.Root.anchorMin = c.Root.anchorMax = new Vector2(0.5f, 0.5f);
                c.Root.pivot = new Vector2(0.5f, 0.5f);
                c.Root.anchoredPosition = new Vector2((i - (n - 1) * 0.5f) * (DropGoalSize + DropGoalGap), 0f);
                _chips.Add(c);
            }
            LayoutDropGoalRow(); // buz / kasa kutuları varsa sıraya katılır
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

        /// <summary>2026-12-08 (kullanıcı: "yıldızın sağındaki sayıyı bölüm numarası yapalım"): ana bölümde rozet bölüm numarasını gösterir
        /// (0: eski davranış, kalan hamle — günlük bulmaca vb.).</summary>
        public int DropLevelNo
        {
            get => _dropLevelNo;
            set { _dropLevelNo = value; if (_dropCounter != null && value > 0) { _dropCounter.text = value.ToString(); _dropCounter.transform.parent.gameObject.SetActive(true); } }
        }
        private int _dropLevelNo;

        /// <summary>Sağ üst rozet: bölüm numarası (DropLevelNo) ya da kalan hamle; değişince kısa sekme.</summary>
        private void SetDropCounter(int moves)
        {
            if (_dropCounter == null) return;
            string t = _dropLevelNo > 0 ? _dropLevelNo.ToString() : moves.ToString();
            SetSatinMoves(moves);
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
            for (int i = 0; i < 3; i++)
            {
                bool l = i < lit;
                // Sönük yıldız koyu mor tonda; yanınca kendi altın renginde.
                if (Satin.On) { _dropStars[i].sprite = Satin.Sprite(l ? "bar_star_on" : "bar_star_off"); _dropStars[i].color = Color.white; }
                else _dropStars[i].color = l ? Color.white : new Color(0.80f, 0.74f, 0.88f, 1f);
                if (animate && l && i >= _dropStarsLit) _dropStarPop[i] = 0f;
            }
            _dropStarsLit = lit;
        }

        private void SizeDropFill()
        {
            float w = _dropFillTrack.rect.width;
            if (w <= 0f) w = 500f;
            float minW = 44f;
            _dropFill.gameObject.SetActive(_dropFillP > 0f);
            _dropFill.sizeDelta = new Vector2(Mathf.Max(minW, w * _dropFillP), _dropFill.sizeDelta.y);
            PlatformGunAt(w * _dropFillP);
        }

        private float _dropFillP;
        public float DropProgressShown => _dropFillP;
        public int DropStarsLit => _dropStarsLit;

        /// <summary>
        /// Sıradaki blok: şekil (satır, sütun) ve katların renkleri; built kadar taş görünür (çok katta önce alt kat). Yeni beliren taş
        /// küçükten büyüyerek yerine oturur.
        /// </summary>
        public void SetDropNext(int[,] cells, LayerColor[][] colors, int built, int mystery = 0, int ice = 0, int crate = 0)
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
                        // 2026-12-08: buzlu taşın üstünde buz kapağı, kasalı taş kasa olarak görünür.
                        if ((crate >> i & 1) != 0)
                        {
                            var cs = KatKat.Board3D.BoardRenderer3D.PreviewCrate();
                            if (cs != null) img.sprite = cs;
                        }
                        else if ((ice >> i & 1) != 0)
                        {
                            var isp = KatKat.Board3D.BoardRenderer3D.PreviewIce();
                            if (isp != null)
                            {
                                var cap = UiFactory.Image("Ice", rt, isp, Color.white);
                                cap.raycastTarget = false;
                                var crt = cap.rectTransform;
                                crt.anchorMin = Vector2.zero; crt.anchorMax = Vector2.one;
                                crt.offsetMin = crt.offsetMax = Vector2.zero;
                            }
                        }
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
            _dropLedge.gameObject.SetActive(!Satin.On);
            _dropLedge.sizeDelta = new Vector2(w, h);
            // Referans tabanı 9 dilim: kaideler yükseklikle orantılı, aradaki şerit uzar.
            if (_dropLedgeImg != null && _dropLedgeImg.sprite != null && _dropLedgeImg.sprite.border.x > 0f)
            {
                _dropLedgeImg.type = Image.Type.Sliced;
                _dropLedgeImg.pixelsPerUnitMultiplier = _dropLedgeImg.sprite.rect.height / Mathf.Max(1f, h);
            }
            _dropLedge.anchoredPosition = new Vector2(0f, ledgeTop);
            float SafeY(Vector2 rootLocal) => _safe.InverseTransformPoint(root.TransformPoint(rootLocal)).y;
            float safeTop = _safe.rect.yMax;
            if (_dropFeeder != null)
            {
                float drop = Mathf.Max(0f, safeTop - SafeY(Local(br.WellTopWorld)) - DropHeadBottom);
                _dropFeeder.anchoredPosition = new Vector2(0f, -drop);
                // Aşağı ok yalnız akıtmasız bölümde (akıtmalıda vana ve boru kuyunun üstünde).
                if (_dropChevron != null)
                {
                    _dropChevron.parent.gameObject.SetActive(_rig == null && DropChevronOn);
                    // 2026-12-07 (kullanıcı: "oklarıda tahtanın içinde yatayda tam ortaya"; "en üst satırda tam ortaya"): ok tahtanın en üst
                    // satırının merkezinde (ok sırası için üstte pay yok). Ok animasyonu 0…22 aşağı kayar; merkez bu aralığın ortası.
                    var chev = (RectTransform)_dropChevron.parent;
                    chev.pivot = new Vector2(0.5f, 0.5f);
                    var rowC = Local(br.TopRowWorld); // kayan tahtada pencerenin üst satırı
                    chev.position = root.TransformPoint(new Vector2(Local(br.WellTopWorld).x, rowC.y + 11f));
                }
                // Görev şeridi çubuk ile kapsül arasında dikeyde ortalı (kullanıcı: "Görev taşlarıda bulunduğu alanda dikeyde ortalı
                // olmalı"): kapsül inince yarısı kadar iner. Taban düzende şerit merkezi (179) çubuk altı (~99) ile kapsül üstü (~258) ortası.
                // 2026-12-08 (kullanıcı: "görev rozeti tahta ile yıldız çubuğunun tam ortasında olsun"): şerit merkezi çubuğun alt kenarı
                // ile çerçevenin üst dış kenarının ortasında.
                if (_dropGoals != null && !Satin.On)
                {
                    float boardTop = safeTop - SafeY(Local(br.FrameTopWorld)) + FrameTopClear; // dokunun saydam üst payı düşülür
                    _dropGoals.anchoredPosition = new Vector2(0f, -0.5f * (DropBarBottom + boardTop));
                }
            }
            LayoutWaterRig(br, Local);
            LayoutSnake(br, Local);
            if (_skillBar != null)
            {
                // Tam orta: kuyunun alt kenarı ile taş döşemenin üst kenarı (görselin üstünden ~%40; uçlardaki gezegen süsleri sayılmaz).
                float mid = Satin.On ? rr.yMin + SatSlotY : (bottom.y + ledgeTop - h * LedgeFloorTop) * 0.5f;
                // Geniş tuvalde (tablet/yatay) taban yükselir; yuvalar tahtanın alt sırasına binmesin (dokunuş taşa gitsin).
                mid = Mathf.Min(mid, bottom.y - TraySlot * DropSlotScale * 0.5f - 8f);
                float c = SafeY(new Vector2(0f, mid));
                _skillBar.anchoredPosition = new Vector2(0f, -(safeTop - c) + _skillBar.sizeDelta.y * 0.5f);
            }
        }

        private void TickDropHead(float dt)
        {
            TickSatin(dt);
            if (!_dropOn || _dropHead == null) { TickDropFinger(dt); return; }
            PlaceDropLedge();
            TickDropFinger(dt);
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
        private static readonly float[] DropSlotXs2 = { -105f, 105f };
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
                    var sock = UiFactory.Image("DropSocket", srt, RefArt("socket") ?? UiArt.Circle, RefArt("socket") != null ? Color.white : DropSocketColor);
                    sock.raycastTarget = false;
                    UiFactory.Place(sock.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(TraySlot, TraySlot) * 1.08f);
                    sock.transform.SetAsFirstSibling();
                    _dropSockets[i] = sock;
                }
            }
            if (Satin.On) LayoutSatinTray();
            PlaceDropLedge();
        }
    }
}
