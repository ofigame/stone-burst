using KatKat.Core;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// Tek hedef göstergesi: renk/şekil taşı + "ilerleme/miktar"; tamamlanınca yeşil onay rozeti.
    /// Uçuş vardığında kısa parlama (dört uçlu ışık + hale). Sayı gerçek metindir.
    /// </summary>
    public sealed class GoalChip
    {
        public const float FlashMs = 360f;

        public RectTransform Root;
        public RectTransform Icon;
        public GoalState Goal;
        private Text _count;
        /// <summary>Gösterilen ilerleme (sayaç sayarak artarken kaldığı yer).</summary>
        public int Shown { get; private set; }
        private float _countPulse;
        private RectTransform _check;
        private Image _sparkle, _glow;
        private float _pulse;
        // Taş akışı odağı (2026-11-19, kullanıcı: "hedef taşlardada hangi renk patlatılmış ise o büyüsün yerine gelincede normal
        // boyutuna dönsünler"): 1 iken simge ~1,3x; yumuşak geçiş.
        public bool Focus;
        private float _focus;
        public const float FocusScale = 1.3f;
        private float _flash = 1f;
        /// <summary>
        /// 2026-12-07 blok indirme (kullanıcı: "görev alanında ise görev taşları veya diğerleri görevle ilgili işlem olduğunda büyüyüp
        /// küçülsünler"): görevle ilgili her olayda (varış, sayaç artışı, tamamlanma) bütün kutu kısa süre büyüyüp yerine oturur.
        /// </summary>
        private bool _boxPop;
        private float _boxT = 1f;
        /// <summary>Simgenin taban ölçeği (yılan görevindeki ışıltılı yem görseli 1,45).</summary>
        public float IconBase = 1f;

        public static GoalChip Create(RectTransform parent, GoalState goal, bool compact = false, bool divider = false)
        {
            var c = new GoalChip { Goal = goal.Clone() };
            c.Root = UiFactory.Rect("Goal", parent);
            // 200×84: hap (100) içinde üst/alt 8 pay; sayı "14/14" 42 punto ~105 genişlik, alanı 116.
            c.Root.sizeDelta = new Vector2(200f, 84f);
            if (divider)
            {
                var rule = UiFactory.Image("Divider", c.Root, UiArt.Box, new Color(0.64f, 0.37f, 0.19f, 0.25f));
                UiFactory.Place(rule.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, 65f));
            }
            var sprite = IconFor(goal);

            c._glow = UiFactory.Image("Glow", c.Root, PremiumArt.Get("fx_glow") ?? UiArt.Circle, new Color(1f, 0.95f, 0.75f, 0f));
            UiFactory.Place(c._glow.rectTransform, new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(150f, 150f));
            var icon = UiFactory.Image("Chip", c.Root, sprite, Color.white);
            icon.preserveAspect = true;
            UiFactory.Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(72f, 72f));
            c.Icon = icon.rectTransform;
            c._sparkle = UiFactory.Image("Sparkle", c.Root, PremiumArt.Get("fx_sparkle") ?? UiArt.Icon(UiIcon.Ring), new Color(1f, 1f, 1f, 0f));
            UiFactory.Place(c._sparkle.rectTransform, new Vector2(0f, 0.5f), new Vector2(64f, 22f), new Vector2(60f, 60f));

            c._count = UiFactory.Text("Count", c.Root, "", 42, UiArt.Brown, TextAnchor.MiddleLeft);
            UiFactory.Place(c._count.rectTransform, new Vector2(0f, 0.5f), new Vector2(142f, 0f), new Vector2(116f, 72f));
            c._count.fontSizeMax = 42;
            c._count.fontSizeMin = 26;
            c._count.enableAutoSizing = true;

            // Onay rozeti: yeşil daire + beyaz işaret, taşın sağ altında (taşın içinde kalır, hapı taşmaz).
            var badge = UiFactory.Image("Check", icon.transform, UiArt.Circle, UiArt.CheckGreen);
            UiFactory.Place(badge.rectTransform, new Vector2(1f, 0f), new Vector2(-6f, 10f), new Vector2(36f, 36f));
            var ring = badge.gameObject.AddComponent<Outline>();
            ring.effectColor = Color.white;
            ring.effectDistance = new Vector2(2f, -2f);
            var mark = UiFactory.Image("Mark", badge.transform, UiArt.Icon(UiIcon.Check), Color.white);
            UiFactory.Stretch(mark.rectTransform, 3, 3, 3, 3);
            c._check = badge.rectTransform;
            if (compact)
            {
                c.Root.sizeDelta = new Vector2(110f, 88f);
                UiFactory.Place(c._glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 13f), Vector2.one * 93f);
                UiFactory.Place(c._sparkle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(18f, 29f), Vector2.one * 43f);
                UiFactory.Place(c.Icon, new Vector2(0.5f, 0.5f), new Vector2(0f, 13f), Vector2.one * 55f);
                UiFactory.Place(c._count.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -31f), new Vector2(90f, 30f));
                c._count.alignment = TMPro.TextAlignmentOptions.Center;
                c._count.fontSizeMax = 22;
                c._count.fontSizeMin = 15;
                c._check.localScale = Vector3.one * 0.72f;
            }
            c.Set(goal.Progress, false);
            return c;
        }

        /// <summary>
        /// v6 oyun üstü hedef çipi (kullanıcı referansı): açık krem hap, solda simge, sağda koyu turkuaz "12/48".
        /// Tamamlanınca simgede yeşil onay. Uçuş hedefi Icon'dur.
        /// </summary>
        public static GoalChip CreatePill(RectTransform parent, GoalState goal, Vector2 size)
        {
            var c = new GoalChip { Goal = goal.Clone() };
            c.Root = UiFactory.Rect("Goal", parent);
            c.Root.sizeDelta = size;
            var bg = UiFactory.Image("Bg", c.Root, UiArt.Box, new Color32(0xFF, 0xF7, 0xEA, 0xFF), true);
            bg.pixelsPerUnitMultiplier = UiArt.Box.border.x / (size.y * 0.5f);
            UiFactory.Stretch(bg.rectTransform);
            var o = bg.gameObject.AddComponent<Outline>();
            o.effectColor = new Color32(0xE2, 0xC3, 0x95, 0xFF);
            o.effectDistance = new Vector2(2f, -2f);
            var sh = bg.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0.45f, 0.3f, 0.12f, 0.18f);
            sh.effectDistance = new Vector2(0f, -3f);
            if (Ui3.Ready)
            {
                // ui3 goalChip: ivoryTop→ivoryBottom, yarıçap yüksekliğin yarısı, 2 px kum kontur; gölge yok.
                bg.sprite = Ui3.Rounded(size.y * 0.5f, Ui3.IvoryTop, Ui3.IvoryBottom, 2f, Ui3.Sand, 0f, default, Mathf.RoundToInt(size.y));
                bg.color = Color.white;
                bg.pixelsPerUnitMultiplier = 1f;
                o.enabled = false;
                sh.enabled = false;
            }
            // VR2 (referans onayli-ekran.png): simge ve sayaç doğrudan hedef yuvasının krem zemininde; ayrı hap yok.
            if (Vr2.Ready) { bg.color = Color.clear; o.enabled = false; sh.enabled = false; }

            float iconSize = Ui1.Ready ? size.y - 16f : Mathf.Min(66f, size.y - 14f); // ui1/12–13: simge ~78
            float iconX = 14f + iconSize * 0.5f;
            var sprite = IconFor(goal);
            c._glow = UiFactory.Image("Glow", c.Root, PremiumArt.Get("fx_glow") ?? UiArt.Circle, new Color(1f, 0.95f, 0.75f, 0f));
            UiFactory.Place(c._glow.rectTransform, new Vector2(0f, 0.5f), new Vector2(iconX, 0f), Vector2.one * (iconSize * 1.7f));
            var icon = UiFactory.Image("Chip", c.Root, sprite, Color.white);
            icon.preserveAspect = true;
            UiFactory.Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(iconX, 0f), Vector2.one * iconSize);
            c.Icon = icon.rectTransform;
            c._sparkle = UiFactory.Image("Sparkle", c.Root, PremiumArt.Get("fx_sparkle") ?? UiArt.Icon(UiIcon.Ring), new Color(1f, 1f, 1f, 0f));
            UiFactory.Place(c._sparkle.rectTransform, new Vector2(0f, 0.5f), new Vector2(iconX + 20f, 20f), new Vector2(46f, 46f));

            float textX = iconX + iconSize * 0.5f + 6f;
            c._count = UiFactory.Text("Count", c.Root, "", Ui3.Ready ? 38 : Ui1.Ready ? 40 : 32, Ui1.Ready ? (Color32)Ui1.Navy : new Color32(0x1A, 0x4E, 0x4B, 0xFF), TextAnchor.MiddleLeft);
            UiFactory.Place(c._count.rectTransform, new Vector2(0f, 0.5f), new Vector2(textX + (size.x - textX - 8f) * 0.5f, 0f), new Vector2(size.x - textX - 8f, 50f));
            c._count.fontSizeMax = Ui3.Ready ? 38 : Ui1.Ready ? 40 : 32;
            c._count.fontSizeMin = 18;
            c._count.enableAutoSizing = true;

            var badge = UiFactory.Image("Check", icon.transform, UiArt.Circle, UiArt.CheckGreen);
            UiFactory.Place(badge.rectTransform, new Vector2(1f, 0f), new Vector2(-4f, 6f), new Vector2(28f, 28f));
            var ring = badge.gameObject.AddComponent<Outline>();
            ring.effectColor = Color.white;
            ring.effectDistance = new Vector2(2f, -2f);
            var mark = UiFactory.Image("Mark", badge.transform, UiArt.Icon(UiIcon.Check), Color.white);
            UiFactory.Stretch(mark.rectTransform, 3, 3, 3, 3);
            c._check = badge.rectTransform;
            c.Set(goal.Progress, false);
            return c;
        }

        /// <summary>Blok indirme görev kutusunda sayı kalanı gösterir (12 → 0); rozet yalnız sayaçken görünür.</summary>
        private bool _remaining;
        private GameObject _badge;

        /// <summary>
        /// 2026-12-05 blok indirme görev kutusu (kullanıcı: "Yıldız ile blok üreticisi arasındaki boşluğu. Hedef taş görevi alanı yapalım.
        /// Görev alanı eski mevcut bölümlerdeki tasarımla yapma, blok tasarımımıza uygun olsun"): kuyu ızgarasıyla aynı koyu mor taban,
        /// kuyu çerçevesinin pembe-altın kenarı; ortada 3D taşın simgesi, sağ altta üst sıradaki sayaçla aynı turkuaz disk içinde
        /// kalan sayı. Görev dolunca disk yerine yeşil onay.
        /// </summary>
        public static GoalChip CreateDrop(RectTransform parent, GoalState goal, float size)
        {
            var c = new GoalChip { Goal = goal.Clone(), _remaining = true, _boxPop = true };
            c.Root = UiFactory.Rect("DropGoal", parent);
            c.Root.sizeDelta = new Vector2(size, size);
            int h = Mathf.RoundToInt(size);
            // 2026-12-07 referans görünümü: ince altın kenarlı koyu mor yuva (Resources/DropRef/goalslot), panelin içinde.
            var slot = KatKat.View.DropTheme.Sprite("goalslot");
            var bg = UiFactory.Image("Bg", c.Root, slot != null ? slot : Ui3.Rounded(size * 0.2f, new Color32(0x3A, 0x22, 0x6A, 0xFF), new Color32(0x1C, 0x0F, 0x38, 0xFF),
                4f, new Color32(0xFF, 0xA8, 0x82, 0xFF), 2f, new Color32(0x6E, 0x42, 0x9E, 0xFF), h), Color.white, true);
            bg.raycastTarget = false;
            UiFactory.Stretch(bg.rectTransform);
            if (slot == null)
            {
            var halo = bg.gameObject.AddComponent<Shadow>();
            halo.effectColor = new Color(1f, 0.45f, 0.7f, 0.35f);
            halo.effectDistance = new Vector2(0f, -4f);
            }

            float iconSize = size * 0.72f;
            c._glow = UiFactory.Image("Glow", c.Root, PremiumArt.Get("fx_glow") ?? UiArt.Circle, new Color(1f, 0.95f, 0.75f, 0f));
            UiFactory.Place(c._glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), Vector2.one * (iconSize * 1.7f));
            var icon = UiFactory.Image("Chip", c.Root, IconFor(goal), Color.white);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            UiFactory.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), Vector2.one * iconSize);
            c.Icon = icon.rectTransform;
            c._sparkle = UiFactory.Image("Sparkle", c.Root, PremiumArt.Get("fx_sparkle") ?? UiArt.Icon(UiIcon.Ring), new Color(1f, 1f, 1f, 0f));
            UiFactory.Place(c._sparkle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(iconSize * 0.3f, iconSize * 0.3f), Vector2.one * 46f);

            float bs = size * 0.48f;
            // Sayı rozeti: referanstaki gibi yuvanın sağ alt köşesine binen altın kenarlı mor hap.
            var pill = KatKat.View.DropTheme.Sprite("goalbadge");
            var badge = UiFactory.Image("Count", c.Root, pill ?? Resources.Load<Sprite>("DropHud/counter") ?? UiArt.Circle, Color.white);
            badge.raycastTarget = false;
            badge.preserveAspect = true;
            if (pill != null) UiFactory.Place(badge.rectTransform, new Vector2(1f, 0f), new Vector2(-size * 0.17f, size * 0.15f), new Vector2(size * 0.5f, size * 0.38f));
            else UiFactory.Place(badge.rectTransform, new Vector2(1f, 0f), new Vector2(-bs * 0.18f, bs * 0.18f), Vector2.one * bs);
            c._badge = badge.gameObject;
            c._count = UiFactory.Title("N", badge.transform, "", 34, Color.white, pill != null ? new Color32(0x2A, 0x08, 0x4A, 0xFF) : new Color32(0x0A, 0x3C, 0x3E, 0xFF));
            c._count.raycastTarget = false;
            c._count.alignment = TMPro.TextAlignmentOptions.Center;
            UiFactory.Stretch(c._count.rectTransform);
            c._count.rectTransform.offsetMin = new Vector2(bs * 0.16f, bs * 0.14f);
            c._count.rectTransform.offsetMax = new Vector2(-bs * 0.16f, -bs * 0.14f);
            c._count.enableAutoSizing = true;
            c._count.fontSizeMin = 16;
            c._count.fontSizeMax = 34;

            var check = UiFactory.Image("Check", c.Root, UiArt.Circle, UiArt.CheckGreen);
            check.raycastTarget = false;
            UiFactory.Place(check.rectTransform, new Vector2(1f, 0f), new Vector2(-bs * 0.18f, bs * 0.18f), Vector2.one * bs * 0.8f);
            var ring = check.gameObject.AddComponent<Outline>();
            ring.effectColor = Color.white;
            ring.effectDistance = new Vector2(2f, -2f);
            var mark = UiFactory.Image("Mark", check.transform, UiArt.Icon(UiIcon.Check), Color.white);
            UiFactory.Stretch(mark.rectTransform, 5, 5, 5, 5);
            c._check = check.rectTransform;
            if (Satin.On) c.SatinSkin(size);
            c.Set(goal.Progress, false);
            return c;
        }

        /// <summary>
        /// 2026-12-13 Crystal Satin maketi: krem yuva (DropSatin/goal_slot), taş üstte, kalan sayı altında koyu yazıyla (rozet hapı yok);
        /// tamamlanınca yeşil onay rozeti.
        /// </summary>
        private void SatinSkin(float size)
        {
            var bg = Root.Find("Bg")?.GetComponent<Image>();
            if (bg != null) { bg.sprite = Satin.Sprite("goal_slot"); bg.type = Image.Type.Sliced; bg.pixelsPerUnitMultiplier = 178f / size; }
            float iconSize = size * 0.44f; // maket: simge kutunun üst yarısında, sayı altında kutu içinde
            Icon.anchoredPosition = new Vector2(0f, size * 0.15f);
            Icon.sizeDelta = Vector2.one * iconSize;
            if (_glow != null) _glow.rectTransform.anchoredPosition = Icon.anchoredPosition;
            if (_badge != null)
            {
                var b = _badge.GetComponent<Image>();
                if (b != null) b.enabled = false;
                var brt = (RectTransform)_badge.transform;
                brt.anchorMin = new Vector2(0f, 0f);
                brt.anchorMax = new Vector2(1f, 0f);
                brt.pivot = new Vector2(0.5f, 0f);
                brt.sizeDelta = new Vector2(0f, size * 0.34f);
                brt.anchoredPosition = new Vector2(0f, size * 0.10f);
            }
            if (_count != null)
            {
                UiFactory.Stretch(_count.rectTransform);
                _count.color = Satin.Ink;
                _count.outlineWidth = 0f;
                // 2026-12-13 (kullanıcı: "görevlerdeki sayı okunmuyor"): sabit, kalın, büyük rakam.
                _count.enableAutoSizing = false;
                _count.fontSize = Mathf.RoundToInt(size * 0.32f);
                _count.fontStyle = TMPro.FontStyles.Bold;
                _count.alignment = TMPro.TextAlignmentOptions.Center;
                _count.overflowMode = TMPro.TextOverflowModes.Overflow;
            }
            if (_check != null)
            {
                var ck = _check.GetComponent<Image>();
                var sp = Satin.Sprite("icon_check");
                if (ck != null && sp != null)
                {
                    ck.sprite = sp; ck.color = Color.white; ck.preserveAspect = true;
                    var ol = ck.GetComponent<Outline>(); if (ol != null) ol.enabled = false;
                    var mk = _check.Find("Mark"); if (mk != null) mk.gameObject.SetActive(false);
                }
                _check.anchorMin = _check.anchorMax = new Vector2(1f, 0f);
                _check.anchoredPosition = new Vector2(-size * 0.12f, size * 0.12f);
                _check.sizeDelta = Vector2.one * size * 0.4f;
            }
        }

        // v14 (kullanıcı 2026-11-16: zincir tamamen kaldırılsın): zincir hedefinin zincir işareti kalktı.

        /// <summary>Hedef simgesi: renk taşı, yıldız ya da zarf (HUD, zafer kartı ve uçuş hedefi aynı simge).</summary>
        public static Sprite IconFor(GoalState goal)
        {
            switch (goal.Type)
            {
                case GoalType.CollectStars: return KatKat.View.SpecialArt.V6("tripo/bottom-star") ?? PremiumArt.Get("icon_star") ?? ProceduralArt.StarSprite;
                case GoalType.CollectEnvelopes: return TileSkin.Sprite("mechanics/envelope-closed") ?? PremiumArt.Get("ov_envelope") ?? ProceduralArt.StarSprite;
                case GoalType.CollectSponges: return SpecialArt.SpongeGoal;
                case GoalType.FillWater: return WaterArt.Puddle; // 2026-11-25 su kipi
                case GoalType.CollectBalloons: return HazardPaint.Balloon; // konsept pilotu
                default: return PremiumArt.Chip(goal.Color) ?? UiArt.Chip(goal.Color);
            }
        }

        private bool _noCount;

        /// <summary>Sayı rozetini gizler (2026-12-05 su görevi, kullanıcı: "Görev alanında su sayacı var sayaç olmasın"); onay rozeti kalır.</summary>
        /// <summary>Simgeyi değiştirir (2026-12-05 kum görevi).</summary>
        public void SetIcon(Sprite s)
        {
            var img = Icon != null ? Icon.GetComponent<UnityEngine.UI.Image>() : null;
            if (img != null && s != null) img.sprite = s;
        }

        public void HideCount()
        {
            _noCount = true;
            if (_badge != null) _badge.SetActive(false);
        }

        public void Set(int progress, bool pulse)
        {
            int shown = Mathf.Min(progress, Goal.Amount);
            Shown = shown;
            _count.text = _remaining ? (Goal.Amount - shown).ToString() : shown + "/" + Goal.Amount;
            _check.gameObject.SetActive(progress >= Goal.Amount);
            if (_badge != null) _badge.SetActive(progress < Goal.Amount && !_noCount);
            if (pulse)
            {
                _boxT = 0f;
                _pulse = 1f;
                _flash = 0f;
                _countPulse = 1f;
            }
        }

        // 2026-11-26 hedef isabeti (kullanıcı: "Normal Taş Patlatma ve Hedefe Taş Toplama Animasyonu"): her varışta simge %110–120'ye
        // seker; üst üste gelen varışlar büyümeyi biriktirmez, sekme baştan başlar (tepe en çok yeni ya da süren tepe). Görev dolunca
        // ~%125 vuruş ve onay rozeti sekmesi.
        private float _punchT = 1f, _punchPeak = 1f, _punchMs = 200f, _checkPop = 1f, _checkBase = -1f;

        /// <summary>Hedef kopyası vardı: simge sekmesi, sayı büyüyüp oturur, kısa parıltı; <paramref name="complete"/> görev doldu.</summary>
        public void Hit(float peak, float ms, bool complete)
        {
            bool running = _punchT < 1f;
            _punchPeak = running ? Mathf.Max(peak, Mathf.Lerp(_punchPeak, 1f, Mathf.Clamp01(_punchT))) : peak;
            _punchT = 0f;
            _punchMs = Mathf.Max(60f, ms);
            _countPulse = 1f;
            _boxT = 0f;
            if (_flash >= 1f || complete) _flash = 0f;
            if (complete && _check != null) { if (_checkBase < 0f) _checkBase = _check.localScale.x; _checkPop = 0f; }
        }

        /// <summary>Sekme eğrisi: hızlı tepe (%30), yumuşak dönüş ve küçük geri yaylanma.</summary>
        private float PunchScale()
        {
            if (_punchT >= 1f) return 1f;
            float t = _punchT;
            float a = _punchPeak - 1f;
            if (t < 0.3f) { float u = t / 0.3f; return 1f + a * (1f - (1f - u) * (1f - u)); }
            float v = (t - 0.3f) / 0.7f;
            return 1f + a * Mathf.Cos(v * Mathf.PI * 0.5f) * (1f - v) - a * 0.12f * Mathf.Sin(v * Mathf.PI) * v;
        }

        public void Tick(float dt)
        {
            float target = Focus ? 1f : 0f;
            bool punching = _punchT < 1f;
            if (punching) _punchT = Mathf.Min(1f, _punchT + dt * 1000f / _punchMs);
            if (_checkPop < 1f && _check != null && _checkBase > 0f)
            {
                _checkPop = Mathf.Min(1f, _checkPop + dt / 0.32f);
                float u = _checkPop;
                float s = u < 0.5f ? Mathf.Lerp(0.2f, 1.3f, u / 0.5f) : Mathf.Lerp(1.3f, 1f, (u - 0.5f) / 0.5f);
                _check.localScale = Vector3.one * (s * _checkBase);
            }
            bool scaleDirty = _pulse > 0f || punching || !Mathf.Approximately(_focus, target);
            _focus = Mathf.MoveTowards(_focus, target, dt / (Focus ? 0.22f : 0.3f));
            if (_pulse > 0f) _pulse = Mathf.Max(0f, _pulse - dt * 4f);
            if (_countPulse > 0f)
            {
                // Sayı her artışta büyüyüp yerine oturur (2026-11-24: "görev sayısı efektif artmıyor").
                _countPulse = Mathf.Max(0f, _countPulse - dt * 4f);
                _count.transform.localScale = Vector3.one * (1f + 0.3f * Mathf.Sin(_countPulse * Mathf.PI));
            }
            if (scaleDirty || _focus > 0f)
            {
                float f = _focus * _focus * (3f - 2f * _focus);
                float s = Mathf.Lerp(1f, FocusScale, f) * (1f + 0.22f * Mathf.Sin(_pulse * Mathf.PI)) * PunchScale();
                Icon.localScale = new Vector3(s * IconBase, s * IconBase, 1f);
            }
            if (_boxPop && Root != null && (_boxT < 1f || Root.localScale.x != 1f))
            {
                _boxT = Mathf.Min(1f, _boxT + dt / 0.34f);
                float u = _boxT, k = u < 0.4f ? 1f + 0.2f * Mathf.Sin(u / 0.4f * Mathf.PI * 0.5f) : 1f + 0.2f * Mathf.Cos((u - 0.4f) / 0.6f * Mathf.PI * 0.5f);
                Root.localScale = new Vector3(k, k, 1f);
            }
            if (_flash < 1f)
            {
                _flash = Mathf.Min(1f, _flash + dt * 1000f / FlashMs);
                float a = Mathf.Sin(_flash * Mathf.PI);
                _sparkle.color = new Color(1f, 1f, 1f, a);
                float s = Mathf.Lerp(0.4f, 1.2f, _flash);
                _sparkle.rectTransform.localScale = new Vector3(s, s, 1f);
                _sparkle.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 40f * _flash);
                _glow.color = new Color(1f, 0.95f, 0.75f, a * 0.8f);
            }
        }
    }
}
