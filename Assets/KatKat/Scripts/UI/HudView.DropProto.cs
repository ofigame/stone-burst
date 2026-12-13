using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-13 Drop, Match &amp; Move prototipi (kullanıcı: "Yeni tasarımı tıpkı chatgpt nin verdiği tasarım gibi yap"; konsept
    /// Logs/oyun_yazarligi/varliklar/konsept_ekran.png). Yalnız Test listesindeki anında eşleşme bölümlerinde (DropTheme.ProtoOn).
    /// <para>Üst bölge: solda büyük kaşif maskot; "Görevler" kutusu (görev taşları), "Hamle" kutusu (sayaç), yıldız kutusu (yıldızlı
    /// çubuk); altında enerji şeridi (şimşek, n/6, 6 bölme) ile işçi ve yılan rozetleri. Alt bölge: ayar düğmesi (duraklat) ve beş
    /// güçlendirici (çekiç, bomba, roket, prizma, kürek; yeşil + rozetli). Eski duraklat, alt taş zemin ve özel taş yuvaları gizli.</para>
    /// <para>Enerji ve güçlendiriciler henüz bağlı değil (prototip B): şerit başlangıç enerjisini (2/6) gösterir, düğmeler görseldir.</para>
    /// </summary>
    public sealed partial class HudView
    {
        /// <summary>Üst ve alt bölge yüksekliği (güvenli alan tuval birimi; tahta aradaki alanı doldurur).</summary>
        private const float ProtoHeadH = 352f, ProtoBottomH = 250f;
        private const float ProtoBoxTop = 22f, ProtoBoxH = 190f, ProtoRow2Y = 270f;
        /// <summary>Başlangıç enerjisi ve kapasite (ChatGPT kuralları v1.0: Logs/oyun_yazarligi/ozel_tas_kurallari.md).</summary>
        public const int ProtoEnergyMax = 6, ProtoEnergyStart = 2;

        private RectTransform _protoRoot, _protoBottom;
        private Image _protoPanel, _protoMascot;
        private readonly Image[] _protoEnergy = new Image[ProtoEnergyMax];
        private Text _protoEnergyText;
        private int _protoEnergyShown = -1;
        private float _protoExcite, _protoLastFill = -1f, _protoBob;
        private int _protoMood;
        private bool _protoWasOn;
        // Eski yerleşim (prototip kapanınca geri alınır).
        private Vector2 _cntAnchor, _cntPos, _cntSize, _cntOffMin, _cntOffMax;

        /// <summary>Maskot ifadesi (1 mutlu, 4 heyecanlı, 5 endişeli, 7 zafer; DropThemes/dmm/mascotN).</summary>
        public int DropMascotMood => _protoMood;
        public bool DropProtoShown => _protoRoot != null && _protoRoot.gameObject.activeSelf;

        private static bool ProtoOn => KatKat.View.DropTheme.ProtoOn;
        private static Sprite PArt(string n) => KatKat.View.DropTheme.Sprite(n);

        private void SyncDropProto()
        {
            if (_dropHead == null) return;
            bool on = ProtoOn && _dropOn;
            if (on && _protoRoot == null) BuildDropProto();
            if (_protoRoot != null) _protoRoot.gameObject.SetActive(on);
            if (_protoBottom != null) _protoBottom.gameObject.SetActive(on);
            if (_dropPauseImg != null) _dropPauseImg.gameObject.SetActive(!on);
            if (on && !_protoWasOn && _dropCounterImg != null && _dropCounter != null)
            {
                var c = _dropCounterImg.rectTransform;
                _cntAnchor = c.anchorMin; _cntPos = c.anchoredPosition; _cntSize = c.sizeDelta;
                _cntOffMin = _dropCounter.rectTransform.offsetMin; _cntOffMax = _dropCounter.rectTransform.offsetMax;
            }
            if (!on && _protoWasOn)
            {
                if (_dropGoals != null) _dropGoals.localScale = Vector3.one;
                if (_dropBarImg != null) { _dropBarImg.rectTransform.localScale = Vector3.one; _dropBarImg.rectTransform.anchoredPosition = new Vector2(0f, -DropRowY + 11.5f); }
                if (_dropCounterImg != null && _dropCounter != null)
                {
                    var c = _dropCounterImg.rectTransform;
                    c.anchorMin = c.anchorMax = _cntAnchor; c.anchoredPosition = _cntPos; c.sizeDelta = _cntSize;
                    _dropCounterImg.color = Color.white;
                    _dropCounter.rectTransform.offsetMin = _cntOffMin; _dropCounter.rectTransform.offsetMax = _cntOffMax;
                    _dropCounter.fontSizeMax = 58;
                }
            }
            _protoWasOn = on;
            _protoLastFill = -1f;
            _protoExcite = 0f;
            _protoEnergyShown = -1;
            if (on) { SetMascot(1); SetDropEnergy(ProtoEnergyStart); LayoutDropProto(); }
        }

        private Image PImg(string name, Transform parent, Sprite sp, Vector2 center, Vector2 size, Color? tint = null, bool sliced = false)
        {
            var i = UiFactory.Image(name, parent, sp, tint ?? Color.white, sliced && sp != null && sp.border.x > 0f);
            i.raycastTarget = false;
            if (!sliced) i.preserveAspect = true;
            if (i.type == Image.Type.Sliced) i.pixelsPerUnitMultiplier = 1.6f;
            var rt = i.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(center.x, -center.y);
            rt.sizeDelta = size;
            return i;
        }

        private Text PText(string name, Transform parent, string text, int size, Vector2 center, Vector2 box)
        {
            var t = UiFactory.Title(name, parent, text, size, Color.white, new Color32(0x3A, 0x0E, 0x6E, 0xFF));
            t.raycastTarget = false;
            t.alignment = TMPro.TextAlignmentOptions.Center;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(center.x, -center.y);
            rt.sizeDelta = box;
            return t;
        }

        /// <summary>Başlık hapı (kutunun üst kenarına biner).</summary>
        private void PTitle(string name, Transform parent, string key, string fallback, float cx, float w)
        {
            PImg(name + "Pill", parent, PArt("goalbox"), new Vector2(cx, ProtoBoxTop + 6f), new Vector2(w, 50f), new Color(0.55f, 0.32f, 0.92f, 1f), true);
            PText(name, parent, Loc.T(key, fallback), 30, new Vector2(cx, ProtoBoxTop + 4f), new Vector2(w, 46f));
        }

        private void BuildDropProto()
        {
            // Üst: koyu mor zemin paneli (çentiğin altına da uzanır), en arkada.
            _protoRoot = UiFactory.Rect("DropProto", _dropHead);
            _protoRoot.anchorMin = new Vector2(0f, 1f);
            _protoRoot.anchorMax = new Vector2(1f, 1f);
            _protoRoot.pivot = new Vector2(0.5f, 1f);
            _protoRoot.anchoredPosition = Vector2.zero;
            _protoRoot.sizeDelta = new Vector2(0f, ProtoHeadH);
            _protoRoot.SetAsFirstSibling();
            // 2026-12-13 (kullanıcı: "Yeni üst düzeninde arkaplanını al, alt kısmındaki hafif oval borderı dahil"): ChatGPT'nin boş üst
            // zemini (topbg: dalgalı iç katman, altta oval altın kenar); oval kenar üst bölgenin alt sınırında, tam genişlik.
            _protoPanel = UiFactory.Image("Panel", _protoRoot, PArt("topbg") ?? PArt("toppanel"), Color.white);
            _protoPanel.raycastTarget = false;
            var prt = _protoPanel.rectTransform;
            prt.anchorMin = new Vector2(0f, 1f);
            prt.anchorMax = new Vector2(1f, 1f);
            prt.pivot = new Vector2(0.5f, 1f);
            prt.anchoredPosition = new Vector2(0f, 34f);
            prt.sizeDelta = new Vector2(0f, ProtoHeadH + 34f);

            // Kutular: Görevler (250–565), Hamle (580–740), Yıldız (755–1066).
            var box = PArt("goalbox");
            float cy = ProtoBoxTop + ProtoBoxH * 0.5f;
            PImg("GoalsBox", _protoRoot, box, new Vector2(408f, cy), new Vector2(318f, ProtoBoxH), null, true);
            PImg("MovesBox", _protoRoot, PArt("moves"), new Vector2(660f, cy), new Vector2(162f, ProtoBoxH)).preserveAspect = false;
            PImg("StarBox", _protoRoot, box, new Vector2(911f, cy), new Vector2(312f, ProtoBoxH), new Color(0.62f, 0.46f, 0.96f, 1f), true);
            PTitle("GoalsTitle", _protoRoot, "dmm.goals", "Görevler", 408f, 190f);
            PTitle("MovesTitle", _protoRoot, "hud.moves", "Hamle", 660f, 130f);

            // Enerji şeridi (250–740) ve rozetler.
            PImg("EnergyPill", _protoRoot, box, new Vector2(495f, ProtoRow2Y), new Vector2(490f, 82f), new Color(0.40f, 0.24f, 0.74f, 1f), true);
            PImg("Bolt", _protoRoot, PArt("bolt"), new Vector2(290f, ProtoRow2Y), new Vector2(54f, 70f));
            _protoEnergyText = PText("EnergyText", _protoRoot, "0/6", 36, new Vector2(355f, ProtoRow2Y), new Vector2(90f, 60f));
            PImg("EnergyFrame", _protoRoot, PArt("energy_frame"), new Vector2(575f, ProtoRow2Y), new Vector2(300f, 70f)).preserveAspect = false;
            for (int i = 0; i < ProtoEnergyMax; i++)
            {
                _protoEnergy[i] = PImg("Energy" + i, _protoRoot, PArt("energy_on"), new Vector2(575f - 150f + 300f * (0.115f + i * 0.154f), ProtoRow2Y), new Vector2(40f, 44f));
                _protoEnergy[i].preserveAspect = false;
            }
            PImg("Worker", _protoRoot, PArt("badge_worker"), new Vector2(838f, ProtoRow2Y), new Vector2(104f, 104f));
            PImg("Snake", _protoRoot, PArt("badge_snake"), new Vector2(975f, ProtoRow2Y), new Vector2(104f, 104f));

            // Maskot: en solda, iki sırayı kaplar (ayakları alt kenarda).
            _protoMascot = PImg("Mascot", _protoRoot, PArt("mascot1"), new Vector2(122f, 0f), new Vector2(236f, 290f));
            _protoMascot.rectTransform.pivot = new Vector2(0.5f, 0f);
            _protoMood = 1;

            // Alt bölge: ayar + 5 güçlendirici (güvenli alanın altında).
            _protoBottom = UiFactory.Rect("DropProtoBottom", _safe);
            _protoBottom.anchorMin = _protoBottom.anchorMax = new Vector2(0.5f, 0f);
            _protoBottom.pivot = new Vector2(0.5f, 0f);
            _protoBottom.sizeDelta = new Vector2(1080f, ProtoBottomH);
            _protoBottom.anchoredPosition = Vector2.zero;
            string[] icons = { null, "b_hammer", "b_bomb", "b_rocket", "b_prism", "b_shovel" };
            for (int i = 0; i < icons.Length; i++)
            {
                var btn = UiFactory.Image(i == 0 ? "Settings" : "Booster" + i, _protoBottom, i == 0 ? PArt("gear") : PArt("socket"), Color.white);
                btn.preserveAspect = true;
                UiFactory.Place(btn.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-430f + i * 172f, 8f), new Vector2(150f, 150f));
                if (i == 0)
                {
                    btn.raycastTarget = true;
                    btn.gameObject.AddComponent<Button>().onClick.AddListener(() => PausePressed?.Invoke());
                    continue;
                }
                btn.raycastTarget = false;
                var ic = UiFactory.Image("Icon", btn.rectTransform, PArt(icons[i]), Color.white);
                ic.raycastTarget = false;
                ic.preserveAspect = true;
                UiFactory.Place(ic.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(108f, 108f));
                var plus = UiFactory.Image("Plus", btn.rectTransform, PArt("b_plus"), Color.white);
                plus.raycastTarget = false;
                plus.preserveAspect = true;
                UiFactory.Place(plus.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(52f, -50f), new Vector2(54f, 54f));
            }
        }

        /// <summary>Enerji şeridi (n/6; dolu bölmeler).</summary>
        public void SetDropEnergy(int n)
        {
            n = Mathf.Clamp(n, 0, ProtoEnergyMax);
            if (n == _protoEnergyShown || _protoEnergyText == null) return;
            _protoEnergyShown = n;
            _protoEnergyText.text = n + "/" + ProtoEnergyMax;
            for (int i = 0; i < ProtoEnergyMax; i++) if (_protoEnergy[i] != null) _protoEnergy[i].enabled = i < n;
        }

        private void SetMascot(int mood)
        {
            if (_protoMascot == null || mood == _protoMood && _protoMascot.sprite != null) return;
            var sp = PArt("mascot" + mood);
            if (sp == null) return;
            _protoMascot.sprite = sp;
            _protoMood = mood;
        }

        private void TickDropProto(float dt)
        {
            if (!DropProtoShown) return;
            _protoBob = Mathf.Abs(Mathf.Sin(Time.unscaledTime * (_protoExcite > 0f ? 9f : 2.2f))) * (_protoExcite > 0f ? 14f : 4f);
            LayoutDropProto();
            // İfade: kırılışta (çubuk ilerleyince) heyecanlı; az hamle kalınca endişeli; üç yıldızda zafer.
            float fill = _dropFillP;
            if (_protoLastFill >= 0f && fill > _protoLastFill + 1e-4f) _protoExcite = 1.1f;
            _protoLastFill = fill;
            if (_protoExcite > 0f) _protoExcite -= dt;
            int left = int.TryParse(_dropCounter != null ? _dropCounter.text : "", out var n) ? n : 99;
            SetMascot(_protoExcite > 0f ? 4 : _dropStarsLit >= 3 ? 7 : left <= 3 ? 5 : 1);
        }

        /// <summary>Mevcut öğeler kutulara taşınır (PlaceDropLedge'den de çağrılır: oynatma dışı ekran görüntüsünde de yerinde).</summary>
        private void LayoutDropProto()
        {
            if (!DropProtoShown) return;
            float cy = ProtoBoxTop + ProtoBoxH * 0.5f;
            // Görev taşları Görevler kutusunda.
            if (_dropGoals != null)
            {
                int n = 0;
                foreach (Transform t in _dropGoals) if (t.gameObject.activeSelf && (_dropGoalPanel == null || t != _dropGoalPanel.transform)) n++;
                float row = Mathf.Max(1, n) * DropGoalSize + Mathf.Max(0, n - 1) * DropGoalGap;
                float k = Mathf.Min(0.66f, 292f / row);
                _dropGoals.localScale = new Vector3(k, k, 1f);
                _dropGoals.anchoredPosition = new Vector2(408f - 540f, -(cy + 14f));
            }
            // Hamle sayacı Hamle kutusunda (kutunun kendi görseli var; sayaç görseli saydam).
            if (_dropCounterImg != null && _dropCounter != null)
            {
                var c = _dropCounterImg.rectTransform;
                c.anchorMin = c.anchorMax = new Vector2(0.5f, 1f);
                c.anchoredPosition = new Vector2(660f - 540f, -(cy + 16f));
                c.sizeDelta = new Vector2(150f, 130f);
                _dropCounterImg.color = new Color(1f, 1f, 1f, 0f);
                _dropCounter.rectTransform.offsetMin = new Vector2(10f, 6f);
                _dropCounter.rectTransform.offsetMax = new Vector2(-10f, -6f);
                _dropCounter.fontSizeMax = 72;
            }
            // Yıldızlı çubuk yıldız kutusunda.
            if (_dropBarImg != null)
            {
                var b = _dropBarImg.rectTransform;
                b.localScale = new Vector3(0.48f, 0.48f, 1f);
                b.anchoredPosition = new Vector2(911f - 540f, -(cy + 6f));
            }
            if (_protoMascot != null) _protoMascot.rectTransform.anchoredPosition = new Vector2(122f, -(ProtoHeadH - 18f) + _protoBob);
            if (_skillBar != null && _skillBar.gameObject.activeSelf) _skillBar.gameObject.SetActive(false); // özel taş yuvası yok (taşlar tahtada)
            if (_dropPauseImg != null && _dropPauseImg.gameObject.activeSelf) _dropPauseImg.gameObject.SetActive(false);
        }
    }
}
