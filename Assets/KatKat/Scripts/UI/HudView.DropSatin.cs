using KatKat.Core;
using KatKat.Meta;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-13 Crystal Satin oyun ekranı (kullanıcı: "tasarımı bire bir uygula ölçüler boşluklar aynı olsun"; onaylı maketler
    /// Logs/oyun_yazarligi/maketler 01_dizme, 02_kirma). Üç katman: üst bilgi paneli, aşama şeridi ve tahta, alt güç paneli.
    /// <para>Ölçüler maketten: yatay konum ve boylar <see cref="Satin.K"/> (686 px → 1080), dikey konumlar maket boyu 1568 px →
    /// tuval 2340 (<see cref="Kv"/>; maket telefondan biraz uzun çizildi, katmanlar ekran boyuna oranla yerleşir).</para>
    /// </summary>
    public sealed partial class HudView
    {
        private const float Kv0 = 2340f / 1568f;
        /// <summary>
        /// Dikey katsayı. 2026-12-13 (kullanıcı: "oyun tahtası ekranın yanlarına full olsun"): tahta önce ekran genişliğine sığar; satır
        /// sayısı yüksekliğe sığmazsa üst ve alt paneldeki dikey aralıklar orantıyla daralır (en çok %13), öğeler de aynı oranda küçülür.
        /// </summary>
        private static float _satKv = Kv0;
        private static float Kv => _satKv;
        /// <summary>Panel öğelerinin ölçeği (daralmada).</summary>
        private static float SatS => _satKv / Kv0;
        private const float SatKvMin = 1.30f;
        // Maket pikselleri (02_kirma.png, 686 × 1568).
        private static float SatPanelBottom => 318f * Kv;   // üst panelin alt kenarı
        private static float SatStripY => 365f * Kv;        // aşama şeridinin merkezi
        private static float SatStripH => 56f * Kv;
        private static float SatBoardTop => 404f * Kv;      // tahtanın üst kenarı
        private static float SatBottomH => (1568f - 1268f) * Kv; // alt panelin üst kenarı (ekran altından)
        private static float SatSlotY => (1568f - 1335f) * Kv;   // roket yuvaları sırası merkezi
        private static float SatBoosterY => (1568f - 1478f) * Kv; // güçlendirici sırası merkezi

        /// <summary>Dikey yerleşimi yeniden uygulanacak öğeler: maket y'si, maket boyu (dikey ölçekli; &lt;0 değil), öğe ölçeklenir mi.</summary>
        private readonly System.Collections.Generic.List<(RectTransform rt, float my, float mh, bool scale)> _satV =
            new System.Collections.Generic.List<(RectTransform, float, float, bool)>();
        private Image _satPanelBg, _satSlotSheet, _satBoosterCard;

        /// <summary>
        /// Bölüm başında (tahta kurulmadan): görünen ızgara tam genişliğe sığacak dikey katsayı. Tahta yüksekliği satır × (1080 / sütun);
        /// kalan yükseklik maketteki 404 + 300 piksellik üst/alt paylarına bölünür.
        /// </summary>
        public void SatinFit(int cols, int rows)
        {
            if (!Satin.On || cols <= 0 || rows <= 0) return;
            float h = _safe != null && _safe.rect.height > 100f ? _safe.rect.height : RefHeight;
            float cell = 1080f / (cols + 0.18f);
            float board = (rows + 0.18f) * cell + 8f;
            float kv = Mathf.Clamp((h - board) / (404f + 300f), SatKvMin, Kv0);
            if (Mathf.Abs(kv - _satKv) < 0.001f) return;
            _satKv = kv;
            SatApply();
        }

        private void SatApply()
        {
            float s = SatS;
            foreach (var e in _satV)
            {
                if (e.rt == null) continue;
                e.rt.anchoredPosition = new Vector2(e.rt.anchoredPosition.x, -e.my * Kv);
                if (e.mh > 0f) e.rt.sizeDelta = new Vector2(e.rt.sizeDelta.x, e.mh * Kv);
                if (e.scale) e.rt.localScale = Vector3.one * s;
            }
            if (_satPanelBg != null)
            {
                var r = _satPanelBg.rectTransform;
                r.anchoredPosition = new Vector2(0f, -(SatPanelBottom - 120f) * 0.5f);
                r.sizeDelta = new Vector2(r.sizeDelta.x, SatPanelBottom + 120f);
            }
            if (_satStripImg != null) _satStripImg.pixelsPerUnitMultiplier = (_satBreak ? 128f : 131f) / SatStripH;
            LayoutSatinBottom();
            LayoutBottom();
        }
        private const float SatSlotSize = 118f * Satin.K * 0.82f;
        private const float SatGoalSize = 80f * Satin.K, SatGoalStep = 100f * Satin.K;

        private Image _satStripImg;
        private Text _satStripText, _satMoves;
        private RectTransform _satBottom, _satStrip;
        private Image[] _satBoosterBadge;
        private bool _satBreak;

        /// <summary>Üst çapalı yerleşim; y maket pikseli (Kv ile), boy dikey ölçekliyse mh maket pikseli.</summary>
        private RectTransform SatTop(RectTransform rt, float x, float my, float w, float h, float mh = 0f, bool scale = true)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, -my * Kv);
            rt.sizeDelta = new Vector2(w, mh > 0f ? mh * Kv : h);
            _satV.Add((rt, my, mh, scale));
            return rt;
        }

        private Image SatImage(string name, RectTransform parent, string sprite, bool sliced = false, float slicedSrcH = 0f, float h = 0f)
        {
            var img = UiFactory.Image(name, parent, Satin.Sprite(sprite), Color.white, sliced);
            img.raycastTarget = false;
            if (sliced && slicedSrcH > 0f && h > 0f) img.pixelsPerUnitMultiplier = slicedSrcH / h;
            return img;
        }

        private Text SatLabel(string name, RectTransform parent, string text, int size, Color color)
        {
            var t = UiFactory.Title(name, parent, text, size, color, Satin.TealDeep);
            t.raycastTarget = false;
            t.alignment = TMPro.TextAlignmentOptions.Center;
            return t;
        }

        /// <summary>Üst paneli maket yerleşimine çevirir (BuildDropHead sonunda; mevcut öğeler yeni parçalarla yeniden giydirilir).</summary>
        private void BuildSatinHead(RectTransform head)
        {
            // Panel gövdesi: maket x 5–681, y (ekran üstü)–318; çentik payı için 120 birim yukarı taşar.
            var bg = SatImage("SatinPanel", head, "top_panel_bg", true, 198f, SatPanelBottom + 120f);
            var bgr = bg.rectTransform;
            bgr.anchorMin = bgr.anchorMax = new Vector2(0.5f, 1f);
            bgr.pivot = new Vector2(0.5f, 0.5f);
            bgr.sizeDelta = new Vector2(1080f - 8f, SatPanelBottom + 120f);
            bgr.anchoredPosition = new Vector2(0f, -(SatPanelBottom - 120f) * 0.5f);
            bg.pixelsPerUnitMultiplier = 1f;
            _satPanelBg = bg;
            bg.transform.SetAsFirstSibling();

            // Duraklat (58, 50) ⌀70.
            if (_dropPauseImg != null)
            {
                _dropPauseImg.sprite = Satin.Sprite("pause_button");
                var p = _dropPauseImg.rectTransform;
                p.anchorMin = p.anchorMax = new Vector2(0f, 1f);
                p.anchoredPosition = new Vector2(58f * Satin.K, -50f * Kv);
                p.sizeDelta = Vector2.one * 70f * Satin.K;
                _satV.Add((p, 50f, 0f, true));
            }

            // Bölüm rozeti (343, 45), defneli 186 × 82.
            if (_dropCounterImg != null)
            {
                _dropCounterImg.sprite = Satin.Sprite("level_badge");
                _dropCounterImg.preserveAspect = true;
                var c = _dropCounterImg.rectTransform;
                c.anchorMin = c.anchorMax = new Vector2(0.5f, 1f);
                c.anchoredPosition = new Vector2(0f, -45f * Kv);
                c.sizeDelta = new Vector2(186f, 82f) * Satin.K;
                _satV.Add((c, 45f, 0f, true));
                var lbl = SatLabel("SatLevel", c, Loc.T("satin.level"), 32, Color.white);
                lbl.rectTransform.anchorMin = new Vector2(0.5f, 0.5f); lbl.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.anchoredPosition = new Vector2(0f, 24f);
                lbl.rectTransform.sizeDelta = new Vector2(180f, 40f);
                if (_dropCounter != null)
                {
                    _dropCounter.rectTransform.offsetMin = new Vector2(70f, 14f);
                    _dropCounter.rectTransform.offsetMax = new Vector2(-70f, -40f);
                    _dropCounter.fontSizeMax = 50;
                    UiTypography.StyleTitle(_dropCounter, Satin.TealDeep);
                }
            }

            // Görevler başlığı (175, 105) ve yuvalar (merkez y 158, 80 px, adım 100 px); ayraç x 350.
            var gl = SatLabel("SatGoalsLabel", head, Loc.T("satin.goals"), 40, Satin.Label);
            SatTop(gl.rectTransform, (175f - 343f) * Satin.K, 99f, 320f, 50f);
            if (_dropGoals != null) SatTop(_dropGoals, (175f - 343f) * Satin.K, 158f, 4f * SatGoalStep, SatGoalSize + 10f);
            var div = SatImage("SatDivider", head, "section_divider");
            SatTop(div.rectTransform, (350f - 343f) * Satin.K, 155f, 6f, 0f, 110f, false);

            // Hamle başlığı ve kutusu (452, 105/165), 130 × 70. Dalga kutusu (604) takviye dalgaları gelince açılacak; şimdilik yok,
            // hamle kutusu sağ yarının ortasına alınır.
            float mx = (515f - 343f) * Satin.K;
            var ml = SatLabel("SatMovesLabel", head, Loc.T("satin.moves"), 40, Satin.Label);
            SatTop(ml.rectTransform, mx, 99f, 260f, 50f);
            var mb = SatImage("SatMoves", head, "moves_box", true, 172f, 70f * Satin.K);
            SatTop(mb.rectTransform, mx, 165f, 130f * Satin.K, 70f * Satin.K);
            _satMoves = SatLabel("N", mb.rectTransform, _moves != null ? _moves.text : "0", 62, Color.white);
            UiFactory.Stretch(_satMoves.rectTransform);
            _satMoves.rectTransform.offsetMin = new Vector2(30f, 8f);
            _satMoves.rectTransform.offsetMax = new Vector2(-30f, -4f);
            _satMoves.enableAutoSizing = true; _satMoves.fontSizeMin = 30; _satMoves.fontSizeMax = 62;

            // Yıldız çubuğu: x 60–625, merkez y 270, 52 px.
            if (_dropBarImg != null)
            {
                _dropBarImg.sprite = Satin.Sprite("mastery_bar_track");
                _dropBarImg.type = Image.Type.Sliced;
                float bw = 565f * Satin.K, bh = 52f * Satin.K;
                _dropBarImg.pixelsPerUnitMultiplier = 87f / bh;
                SatTop(_dropBarImg.rectTransform, (342.5f - 343f) * Satin.K, 270f, bw, bh);
                _dropFillTrack.anchorMin = _dropFillTrack.anchorMax = new Vector2(0f, 1f);
                _dropFillTrack.pivot = new Vector2(0f, 1f);
                _dropFillTrack.anchoredPosition = new Vector2(bh * 0.16f, -bh * 0.17f);
                _dropFillTrack.sizeDelta = new Vector2(bw - bh * 0.32f, bh * 0.66f);
                if (_dropFillImg != null)
                {
                    _dropFillImg.sprite = Satin.Sprite("star_bar_fill");
                    _dropFillImg.pixelsPerUnitMultiplier = 87f / (bh * 0.66f);
                }
                if (_dropPct != null) _dropPct.gameObject.SetActive(false);
                float[] fx = { 1f / 3f, 2f / 3f, 1f };
                for (int i = 0; i < 3; i++)
                {
                    var st = _dropStars[i];
                    if (st == null) continue;
                    st.sprite = Satin.Sprite("bar_star_off");
                    st.preserveAspect = true;
                    var srt = st.rectTransform;
                    srt.SetParent(_dropFillTrack, false);
                    srt.anchorMin = srt.anchorMax = new Vector2(fx[i], 0.5f);
                    srt.anchoredPosition = new Vector2(i == 2 ? -4f : 0f, 4f);
                    srt.sizeDelta = Vector2.one * 50f * Satin.K;
                }
            }

            BuildBurstHead(head, ml.rectTransform, mb.rectTransform); // Burst Flow: aşamaya göre değişen üst panel

            // Aşama şeridi: maket y 338–392, tam genişlik; tahtanın üst kenarının hemen üstünde.
            _satStripImg = SatImage("SatStrip", head, "phase_strip_teal", true, 131f, SatStripH);
            _satStrip = SatTop(_satStripImg.rectTransform, 0f, 365f, 1080f + 16f, 0f, 56f, false);
            _satStripText = SatLabel("T", _satStrip, Loc.T("satin.phase.place"), 56, Color.white);
            _satStripText.fontStyle = TMPro.FontStyles.Italic | TMPro.FontStyles.Bold;
            UiFactory.Stretch(_satStripText.rectTransform);
            _satBreak = false;
            SetSatinPhase(false, true);

            // Eski başlıktaki kapsül, ok, görev paneli bu görünümde yok.
            if (_dropGoalPanel != null) _dropGoalPanel.gameObject.SetActive(false);
            BuildSatinBottom();
        }

        /// <summary>Aşama şeridi: dizmede turkuaz "Tahtanı hazırla!", kırmada mor "Kırma zamanı!".</summary>
        private void SetSatinPhase(bool breaking, bool force = false)
        {
            if (_satStripImg == null || (!force && breaking == _satBreak)) return;
            _satBreak = breaking;
            _satStripImg.sprite = Satin.Sprite(breaking ? "phase_strip_purple" : "phase_strip_teal");
            _satStripImg.pixelsPerUnitMultiplier = (breaking ? 128f : 131f) / SatStripH;
            _satStripText.text = Loc.T(breaking ? "satin.phase.break" : "satin.phase.place");
            if (!force) _satStripPop = 0f;
            BurstPhaseHud(breaking);
        }

        private float _satStripPop = 1f;

        /// <summary>
        /// Alt güç paneli (maket 02, alt bölge büyütülerek ölçüldü): altın kenar yok. Yuva şeridi tahtanın hemen altından (maket y 1278)
        /// ekranın altına uzanan, üst kenarı ince açık turkuaz çizgili cam tabaka; güçlendirici kartı (y 1401–1556, yanlardan 15 px içeride,
        /// köşe 30 px) aynı camdan, ince açık turkuaz kenarlı. Renkler maketten örneklendi.
        /// </summary>
        private void BuildSatinBottom()
        {
            _satBottom = UiFactory.Rect("SatinBottom", transform);
            _satBottom.SetAsFirstSibling();
            _satBottom.anchorMin = new Vector2(0f, 0f);
            _satBottom.anchorMax = new Vector2(1f, 0f);
            _satBottom.pivot = new Vector2(0.5f, 0f);
            _satBottom.anchoredPosition = Vector2.zero;
            var rim = new Color32(0x7C, 0xF2, 0xF0, 0xE6);
            _satSlotSheet = UiFactory.Image("SlotSheet", _satBottom,
                Ui3.Rounded(40f, new Color32(0x2A, 0xD0, 0xD6, 0x66), new Color32(0x08, 0xA8, 0xB6, 0x33), 3f, rim, 0f, default, 160), Color.white, true);
            _satSlotSheet.raycastTarget = false;
            _satSlotSheet.pixelsPerUnitMultiplier = 1f;
            _satBoosterCard = UiFactory.Image("BoosterCard", _satBottom,
                Ui3.Rounded(46f, new Color32(0x3E, 0xD6, 0xDC, 0x8C), new Color32(0x10, 0xB4, 0xBE, 0x8C), 3f, rim, 0f, default, 200), Color.white, true);
            _satBoosterCard.raycastTarget = false;
            _satBoosterCard.pixelsPerUnitMultiplier = 1f;
            LayoutSatinBottom();
            _satBottom.gameObject.SetActive(true); // blok indirme dışında TickSatin gizler
        }

        /// <summary>Platform prototipi: bulmaca kipinde sahne önizlemesinin oturduğu alt kart.</summary>
        public RectTransform PlatformCard => _satBoosterCard != null ? _satBoosterCard.rectTransform : null;

        /// <summary>Platform prototipi: aşama şeridi (bulmaca kipinde sahne şeritten tahtaya dek uzanır).</summary>
        public RectTransform PhaseStrip => _satStrip;

        private void LayoutSatinBottom()
        {
            if (_satBottom == null) return;
            _satBottom.sizeDelta = new Vector2(0f, SatBottomH);
            float sheetTop = (1278f - 1268f) * Kv, cardTop = (1401f - 1268f) * Kv, cardBottom = (1568f - 1556f) * Kv;
            var urt = _satSlotSheet.rectTransform;
            urt.anchorMin = new Vector2(0f, 0f); urt.anchorMax = new Vector2(1f, 1f); urt.pivot = new Vector2(0.5f, 0.5f);
            urt.offsetMin = new Vector2(-4f, -80f); urt.offsetMax = new Vector2(4f, -sheetTop);
            var lrt = _satBoosterCard.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(1f, 0f); lrt.pivot = new Vector2(0.5f, 0f);
            float m = 15f * Satin.K;
            lrt.offsetMin = new Vector2(m, cardBottom); lrt.offsetMax = new Vector2(-m, SatBottomH - cardTop);
        }

        /// <summary>Her karede: alt panelin görünürlüğü, şerit aşaması ve sekmesi.</summary>
        private void TickSatin(float dt)
        {
            if (!Satin.On || _dropHead == null) return;
            if (_satBottom != null) _satBottom.gameObject.SetActive(_dropOn && !_platApplied);
            SetSatinPhase(!DropChevronOn);
            TickBurst(dt);
            if (_satStrip != null)
            {
                if (_satStripPop < 1f) _satStripPop = Mathf.Min(1f, _satStripPop + dt / 0.45f);
                float k = 1f + 0.08f * Mathf.Sin(_satStripPop * Mathf.PI);
                _satStripText.rectTransform.localScale = Vector3.one * k;
            }
        }

        /// <summary>Hamle kutusu (SetMoves → SetDropCounter).</summary>
        private void SetSatinMoves(int moves)
        {
            if (_satMoves == null) return;
            _satMoves.text = moves.ToString();
        }

        /// <summary>Roket yuvaları: maket x 168 ve 330 (takviye yuvası x 516 Burst Flow gelince); yuva 120 × 90 px.</summary>
        private void LayoutSatinTray()
        {
            // Takviye yuvası varken maketteki gibi x 168, 330 | 421 | 516; yoksa iki yuva ortada.
            float half = (330f - 168f) * 0.5f * Satin.K;
            float[] xs = _satWavesOn ? new[] { (168f - 343f) * Satin.K, (330f - 343f) * Satin.K } : new[] { -half, half };
            _bottomScale = SatSlotSize / (TraySlot * 1.08f) * SatS;
            for (int i = 0; i < LevelState.TrayCapacity; i++)
            {
                if (i >= DropSlotCount) { _traySlots[i].gameObject.SetActive(false); continue; }
                var srt = (RectTransform)_traySlots[i].transform;
                srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.anchoredPosition = new Vector2(xs[i], 0f);
                srt.localScale = Vector3.one * _bottomScale * (i == _traySelected ? TraySelScale : 1f);
                var baseImg = _traySlots[i].GetComponent<Image>();
                if (baseImg != null) baseImg.color = Color.clear;
                if (_trayDiscs[i] != null) _trayDiscs[i].gameObject.SetActive(false);
                if (_dropSockets[i] != null)
                {
                    // Maket 02: yuva çerçevesi 185 × 140 birim (genişlik sabit, boy dikey ölçekle); yuva içinde ölçek _bottomScale.
                    _dropSockets[i].sprite = Satin.Sprite("rocket_slot_empty");
                    _dropSockets[i].color = Color.white;
                    _dropSockets[i].preserveAspect = false;
                    _dropSockets[i].type = Image.Type.Sliced;
                    _dropSockets[i].pixelsPerUnitMultiplier = 64f / (34f / _bottomScale);
                    _dropSockets[i].rectTransform.sizeDelta = new Vector2(185f, 140f * SatS) / _bottomScale;
                }
            }
            LayoutBurstSlot();
        }

        /// <summary>
        /// Güçlendiriciler: maket kartında üç krem düğme (merkez x 133, 342, 548; y 1478; 140 × 125 px), simge üstte, adı altta, sarı
        /// adet rozeti sağ üstte.
        /// </summary>
        private void LayoutSatinBoosters()
        {
            if (_bottomBar == null) return;
            string[] icons = { "icon_plus3", "icon_swap", "icon_bomb" };
            float[] xs = { 133f, 342f, 548f };
            var bar = _bottomBar.rect;
            // _bottomBar merkezinin ekran altından yüksekliği (Band: alt pay BottomGap, boy BottomH).
            float barMid = BottomGap + BottomH * 0.5f;
            if (_satBoosterBadge == null) _satBoosterBadge = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var btn = _boosters[i];
                var rt = (RectTransform)btn.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                // Maket 02 (alt bölge ölçüldü): düğme 215 birim genişlik, kartın üst ve alt kenarından ~22 birim içeride, kartta dikey ortalı.
                float cardBottom = (1568f - 1556f) * Kv, cardH = (1556f - 1401f) * Kv;
                rt.anchoredPosition = new Vector2((xs[i] - 343f) * Satin.K, (_platApplied ? PlatBoosterY : cardBottom + cardH * 0.5f) - barMid);
                rt.sizeDelta = new Vector2(215f, cardH - 44f);
                _boosterScale = 1f;
                rt.localScale = Vector3.one * (i == _boosterSelected ? TraySelScale : 1f) * (_platApplied ? PlatBoosterScale : 1f);
                var bg = (Image)btn.targetGraphic;
                if (bg.sprite != Satin.Sprite("booster_button_normal"))
                {
                    bg.sprite = Satin.Sprite("booster_button_normal");
                    bg.type = Image.Type.Sliced;
                    bg.preserveAspect = false;
                    bg.pixelsPerUnitMultiplier = 80f / 46f;
                    var st = btn.spriteState;
                    st.pressedSprite = Satin.Sprite("booster_button_pressed");
                    st.disabledSprite = Satin.Sprite("booster_button_locked");
                    btn.transition = Selectable.Transition.SpriteSwap;
                    btn.spriteState = st;
                    var ic = _boosterIcons[i];
                    ic.sprite = Satin.Sprite(icons[i]);
                    var irt = ic.rectTransform;
                    irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
                    irt.anchoredPosition = new Vector2(0f, 22f);
                    irt.sizeDelta = Vector2.one * 64f * Satin.K;
                    var name = SatLabel("SatName", rt, Loc.T("booster." + ShopCatalog.Key(ShopCatalog.All[i])), 28, Satin.Ink);
                    name.outlineWidth = 0f;
                    var nrt = name.rectTransform;
                    nrt.anchorMin = new Vector2(0f, 0f); nrt.anchorMax = new Vector2(1f, 0f); nrt.pivot = new Vector2(0.5f, 0f);
                    nrt.anchoredPosition = new Vector2(0f, 22f); nrt.sizeDelta = new Vector2(-24f, 40f);
                    name.enableAutoSizing = true; name.fontSizeMin = 18; name.fontSizeMax = 28;
                    var badge = _boosterBadges[i];
                    badge.sprite = Satin.Sprite("count_badge");
                    badge.type = Image.Type.Simple;
                    badge.preserveAspect = true;
                    var brt = badge.rectTransform;
                    brt.anchorMin = brt.anchorMax = new Vector2(1f, 1f);
                    brt.anchoredPosition = new Vector2(-10f, -6f);
                    brt.sizeDelta = Vector2.one * 30f * Satin.K;
                    _boosterCounts[i].color = Satin.Ink;
                    _boosterCounts[i].outlineWidth = 0f;
                    _boosterAura[i].rectTransform.sizeDelta = rt.sizeDelta * 1.5f;
                    _boosterSel[i].rectTransform.sizeDelta = rt.sizeDelta * 1.6f;
                }
            }
            if (_boosterPlate != null) _boosterPlate.gameObject.SetActive(false);
        }
    }
}
