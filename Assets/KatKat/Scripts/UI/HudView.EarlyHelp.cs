using System;
using System.Collections.Generic;
using KatKat.Meta;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// İlk bölüm yardımlarının kartları (kullanıcı, 2026-11-30; kurallar <see cref="EarlyHelp"/>), ui3 860 modal kalıbında:
    /// - Bedava +5 hamle teklifi: büyük ışıltılı "+5", yeşil nabızlı "Bedava" düğmesi, altta "Hayır, teşekkürler".
    ///   Kabul edilince "+5" ekranın ortasından hamle sayacına uçar.
    /// - Ödül sandığı: kart açılır, sandık sallanır, parlayarak açılır; güçlendiriciler sandıktan fırlayıp yuvalarına konar.
    /// Kartlar HUD kökünün en üstünde (zafer kartının da üstünde) durur; karartma dokunuşu yutar.
    /// </summary>
    public sealed partial class HudView
    {
        private RectTransform _freeCard, _chestCard;
        public bool FreeMovesOfferShown => _freeCard != null;
        public bool RewardChestShown => _chestCard != null;
        /// <summary>İlk bölüm yardım kartlarından biri açık (otomatik ipucu ve girdi beklemesi için).</summary>
        public bool EarlyCardOpen => _freeCard != null || _chestCard != null;

        private Action _freeAccept, _freeDecline, _chestClosed;
        private RectTransform _freeBadge;
        private Image _freeGlow;
        private float _freeT;

        // ---- Bedava +5 hamle --------------------------------------------------------------------------------------

        public void ShowFreeMovesOffer(int moves, Action accept, Action decline)
        {
            CloseFreeMovesOffer();
            const float W = 860f, H = 850f;
            var card = MenuView.U3Modal((RectTransform)transform, "FreeMovesCard", W, H, null, out var root);
            root.SetAsLastSibling();
            _freeCard = root;
            _freeAccept = accept;
            _freeDecline = decline;
            _freeT = 0f;

            // Işıltılı "+5" madalyonu: arkada sıcak hale ve dönen halka.
            var badge = UiFactory.Rect("Badge", card);
            MenuView.U3In(badge, W, 230f, 40f, 400f, 300f);
            _freeBadge = badge;
            _freeGlow = UiFactory.Image("Glow", badge, SpecialArt.Glow, new Color(1f, 0.82f, 0.35f, 0.85f));
            _freeGlow.raycastTarget = false;
            UiFactory.Place(_freeGlow.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(420f, 420f));
            var ring = UiFactory.Image("Ring", badge, FxKit.Ring, new Color(1f, 0.92f, 0.6f, 0.9f));
            ring.raycastTarget = false;
            UiFactory.Place(ring.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 300f));
            var plus = UiFactory.Title("Plus", badge, "+" + moves, 168, new Color(1f, 0.93f, 0.55f), new Color32(0x6A, 0x3A, 0x08, 0xFF));
            plus.raycastTarget = false;
            UiFactory.Place(plus.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 8f), new Vector2(400f, 220f));
            var tw = Twinkle.Attach(badge, 4, 54f, 0.42f);
            tw.SetOn(!Motion.Reduced);

            var title = UiFactory.Text("Title", card, Loc.T("free.title"), 58, Ui3.Ink);
            title.raycastTarget = false;
            MenuView.U3In(title.rectTransform, W, 56f, 340f, 748f, 84f);
            title.enableAutoSizing = true; title.fontSizeMax = 58; title.fontSizeMin = 30;
            var body = UiFactory.Text("Body", card, Loc.F("free.body", moves), 34, Ui3.InkSecondary, TextAnchor.MiddleCenter, FontStyle.Normal);
            body.raycastTarget = false;
            body.textWrappingMode = TMPro.TextWrappingModes.Normal;
            MenuView.U3In(body.rectTransform, W, 70f, 430f, 720f, 110f);
            body.enableAutoSizing = true; body.fontSizeMax = 34; body.fontSizeMin = 22;

            Ui1.PriceButton("Accept", card, Loc.F("free.btn", moves), new Vector2(0.5f, 1f), new Vector2(0f, -(572f + 60f)), new Vector2(748f, 120f),
                () => { var a = _freeAccept; _freeAccept = _freeDecline = null; a?.Invoke(); }, null, 46);
            Ui1.Button("Skip", card, Loc.T("free.skip"), false, new Vector2(0.5f, 1f), new Vector2(0f, -(712f + 42f)), new Vector2(560f, 84f),
                () => { var d = _freeDecline; _freeAccept = _freeDecline = null; d?.Invoke(); }, null, 34);
            card.localScale = Vector3.one * 0.6f;
        }

        public void CloseFreeMovesOffer()
        {
            if (_freeCard != null) UiFactory.Kill(_freeCard.gameObject);
            _freeCard = null;
            _freeBadge = null;
            _freeGlow = null;
        }

        /// <summary>Testler: teklif kartında düğmeye basış.</summary>
        public void PressFreeMovesForTest(bool accept)
        {
            if (_freeCard == null) return;
            _freeCard.Find("Card/" + (accept ? "Accept" : "Skip")).GetComponent<Button>().onClick.Invoke();
        }

        /// <summary>Bedava hamle alındı: "+n" ekranın ortasından yıldız iziyle hamle sayacına uçar; varınca sayaç zıplar.</summary>
        public void PlayFreeMovesGain(int amount, Action arrived)
        {
            if (_moves == null || Motion.Reduced) { _movesPop = 0f; arrived?.Invoke(); return; }
            var to = FxLocal(_moves.transform);
            var from = new Vector2(0f, 80f);
            var label = UiFactory.Title("FreeGain", FxLayer(), "+" + amount, 150, new Color(1f, 0.93f, 0.55f), new Color32(0x6A, 0x3A, 0x08, 0xFF));
            label.raycastTarget = false;
            label.rectTransform.sizeDelta = new Vector2(360f, 200f);
            label.rectTransform.localPosition = from;
            EmitUi(SpecialArt.Glow, from, Vector2.zero, 0.5f, 160f, 620f, new Color(1f, 0.95f, 0.7f, 0.95f), new Color(1f, 0.7f, 0.2f, 0f));
            EmitUi(FxKit.Ring, from, Vector2.zero, 0.55f, 80f, 700f, new Color(1f, 0.9f, 0.5f, 1f), new Color(1f, 0.6f, 0.2f, 0f));
            _flyers.Add(new Flyer
            {
                Rt = label.rectTransform, From = from, Ctrl = new Vector2(from.x + 320f, (from.y + to.y) * 0.5f), To = to, Dur = 0.95f,
                Done = () =>
                {
                    _movesPop = 0f;
                    arrived?.Invoke();
                    EmitUi(SpecialArt.Glow, to, Vector2.zero, 0.5f, 100f, 380f, new Color(1f, 0.95f, 0.7f, 1f), new Color(1f, 0.7f, 0.2f, 0f));
                    EmitUi(FxKit.Ring, to, Vector2.zero, 0.5f, 60f, 440f, new Color(1f, 0.9f, 0.5f, 1f), new Color(1f, 0.6f, 0.2f, 0f));
                    for (int j = 0; j < 20; j++)
                    {
                        float a = j / 20f * Mathf.PI * 2f;
                        EmitUi(FxKit.Star, to, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * UnityEngine.Random.Range(300f, 600f), 0.6f, 46f, 6f,
                            new Color(1f, 0.95f, 0.6f, 1f), new Color(1f, 0.6f, 0.2f, 0f), drag: 2.5f, rotVel: 200f);
                    }
                },
            });
        }

        // ---- Ödül sandığı -------------------------------------------------------------------------------------------

        private sealed class ChestItem
        {
            public RectTransform Rt;
            public Vector2 Slot;
            public bool Landed;
        }

        private readonly List<ChestItem> _chestItems = new List<ChestItem>();
        private RectTransform _chestArt, _chestRays, _chestFx;
        private Image _chestImg, _chestGlow, _chestRayImg;
        private Vector2 _chestCenter;
        private float _chestT;
        private bool _chestOpened;

        /// <summary>Sandık zaman çizelgesi (sn): kart girişi, sallanma, açılış, eşyaların sırayla uçuşu.</summary>
        public const float ChestPopIn = 0.35f, ChestShakeEnd = 1.25f, ChestItemGap = 0.2f, ChestItemFly = 0.6f;

        /// <summary>Animasyonun bittiği an (sn).</summary>
        public float ChestDoneAt => ChestShakeEnd + 0.15f + Mathf.Max(0, _chestItems.Count - 1) * ChestItemGap + ChestItemFly;

        /// <param name="levelNumber">Kazanılan bölüm (başlıkta).</param>
        /// <param name="items">Sandıktan çıkan güçlendiriciler (her biri 1 adet).</param>
        /// <param name="lockedNote">Kilitli güçlendirici varsa "çantanda saklı" notu.</param>
        public void ShowRewardChest(int levelNumber, IList<Booster> items, bool lockedNote, Action closed)
        {
            CloseRewardChest();
            const float W = 860f, H = 1100f;
            var card = MenuView.U3Modal((RectTransform)transform, "RewardChestCard", W, H, null, out var root);
            root.SetAsLastSibling();
            _chestCard = root;
            _chestClosed = closed;
            _chestT = 0f;
            _chestOpened = false;
            _chestItems.Clear();

            var title = UiFactory.Text("Title", card, Loc.T("chest.title"), 60, Ui3.Ink);
            title.raycastTarget = false;
            MenuView.U3In(title.rectTransform, W, 56f, 40f, 748f, 84f);
            title.enableAutoSizing = true; title.fontSizeMax = 60; title.fontSizeMin = 30;
            var body = UiFactory.Text("Body", card, Loc.F("chest.body", levelNumber), 34, Ui3.InkSecondary, TextAnchor.MiddleCenter, FontStyle.Normal);
            body.raycastTarget = false;
            body.textWrappingMode = TMPro.TextWrappingModes.Normal;
            MenuView.U3In(body.rectTransform, W, 70f, 124f, 720f, 64f);
            body.enableAutoSizing = true; body.fontSizeMax = 34; body.fontSizeMin = 22;

            // Sandık alanı: dönen ışık huzmeleri, sıcak hale, sandık.
            var stage = UiFactory.Rect("Stage", card);
            MenuView.U3In(stage, W, 80f, 196f, 700f, 400f);
            _chestCenter = new Vector2(0f, -(196f + 200f));
            _chestRays = UiFactory.Rect("Rays", stage);
            UiFactory.Place(_chestRays, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(620f, 620f));
            _chestRayImg = UiFactory.Image("RayImg", _chestRays, Rays, new Color(1f, 0.86f, 0.45f, 0f));
            _chestRayImg.raycastTarget = false;
            UiFactory.Stretch(_chestRayImg.rectTransform);
            _chestGlow = UiFactory.Image("Glow", stage, SpecialArt.Glow, new Color(1f, 0.8f, 0.4f, 0.25f));
            _chestGlow.raycastTarget = false;
            UiFactory.Place(_chestGlow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(560f, 460f));
            _chestArt = UiFactory.Rect("Chest", stage);
            UiFactory.Place(_chestArt, new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(500f, 348f));
            _chestArt.pivot = new Vector2(0.5f, 0.15f);
            _chestArt.anchoredPosition = new Vector2(0f, -10f - 348f * 0.35f);
            _chestImg = UiFactory.Image("Art", _chestArt, Ui1.Art("chest"), new Color(0.72f, 0.66f, 0.62f, 1f));
            _chestImg.preserveAspect = true;
            _chestImg.raycastTarget = false;
            UiFactory.Stretch(_chestImg.rectTransform);

            // Eşya yuvaları (sandıktan uçup buraya konar).
            int n = items != null ? items.Count : 0;
            const float slot = 170f, gap = 44f;
            float rowW = n * slot + Mathf.Max(0, n - 1) * gap;
            for (int i = 0; i < n; i++)
            {
                var key = ShopCatalog.Key(items[i]);
                float x = -rowW * 0.5f + slot * 0.5f + i * (slot + gap);
                var slotPos = new Vector2(x, -(624f + 85f));
                var it = UiFactory.Rect("Item_" + key, card);
                UiFactory.Place(it, new Vector2(0.5f, 1f), _chestCenter, new Vector2(slot, slot));
                var plate = MenuView.U3Plate("Plate", it, 40f, slot);
                UiFactory.Stretch(plate.rectTransform);
                var ic = UiFactory.Image("Icon", it, MenuView.ShopArt(key), Color.white);
                ic.preserveAspect = true;
                ic.raycastTarget = false;
                UiFactory.Place(ic.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 6f), new Vector2(slot * 0.86f, slot * 0.86f));
                var badge = UiFactory.Image("Badge", it, Ui3.Rounded(26f, Ui3.TealTop, Ui3.TealBottom, 3f, Ui3.Brass), Color.white, true);
                badge.pixelsPerUnitMultiplier = 1f;
                badge.raycastTarget = false;
                UiFactory.Place(badge.rectTransform, new Vector2(1f, 0f), new Vector2(-10f, 14f), new Vector2(70f, 54f));
                var cnt = UiFactory.Title("Count", badge.transform, "+1", 32, Color.white, Ui3.TealPressed);
                cnt.raycastTarget = false;
                UiFactory.Stretch(cnt.rectTransform, 2f, 2f, 2f, 4f);
                var name = UiFactory.Text("Name", it, Loc.T("booster." + key), 28, Ui3.Ink);
                name.raycastTarget = false;
                UiFactory.Place(name.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -30f), new Vector2(slot + gap, 48f));
                name.enableAutoSizing = true; name.fontSizeMax = 28; name.fontSizeMin = 18;
                it.localScale = Vector3.zero;
                _chestItems.Add(new ChestItem { Rt = it, Slot = slotPos });
            }
            if (lockedNote)
            {
                var note = UiFactory.Text("Note", card, Loc.T("chest.locked"), 28, Ui3.InkMuted, TextAnchor.MiddleCenter, FontStyle.Normal);
                note.raycastTarget = false;
                note.textWrappingMode = TMPro.TextWrappingModes.Normal;
                MenuView.U3In(note.rectTransform, W, 70f, 866f, 720f, 56f);
                note.enableAutoSizing = true; note.fontSizeMax = 28; note.fontSizeMin = 18;
            }
            Ui1.Button("Collect", card, Loc.T("chest.collect"), true, new Vector2(0.5f, 1f), new Vector2(0f, -(944f + 56f)), new Vector2(748f, 112f), CollectChest, null, 46);
            // Parçacık kökü kartın üst-orta noktasında (konumlar sandık ve yuvalarla aynı uzayda).
            _chestFx = UiFactory.Rect("Fx", card);
            _chestFx.anchorMin = _chestFx.anchorMax = new Vector2(0.5f, 1f);
            _chestFx.pivot = new Vector2(0.5f, 0.5f);
            _chestFx.sizeDelta = Vector2.zero;
            _chestFx.anchoredPosition = Vector2.zero;
            card.localScale = Vector3.one * 0.6f;
            StepChest(0f);
        }

        private void CollectChest()
        {
            var done = _chestClosed;
            _chestClosed = null;
            CloseRewardChest();
            done?.Invoke();
        }

        public void CloseRewardChest()
        {
            if (_chestCard != null) UiFactory.Kill(_chestCard.gameObject);
            _chestCard = null;
            _chestItems.Clear();
            _chestArt = _chestRays = _chestFx = null;
            _chestImg = _chestGlow = _chestRayImg = null;
            // Sandığın parçacıkları kartla birlikte gider.
            for (int i = _uiP.Count - 1; i >= 0; i--) if (_uiP[i].Img == null) _uiP.RemoveAt(i);
        }

        /// <summary>Testler: "Topla".</summary>
        public void PressChestCollectForTest() { if (_chestCard != null) _chestCard.Find("Card/Collect").GetComponent<Button>().onClick.Invoke(); }
        /// <summary>Testler: yuvasına konmuş eşya sayısı.</summary>
        public int ChestItemsLanded { get { int k = 0; foreach (var c in _chestItems) if (c.Landed) k++; return k; } }
        public bool ChestOpened => _chestOpened;

        /// <summary>Yakalama/testler: kart animasyonlarını verilen süre (sn) ilerletir.</summary>
        public void AdvanceEarlyHelp(float sec)
        {
            for (float t = 0f; t < sec - 1e-4f; t += 1f / 30f)
            {
                float dt = Mathf.Min(1f / 30f, sec - t);
                TickEarlyHelp(dt);
                TickUiParticles(dt);
            }
        }

        private void TickEarlyHelp(float dt)
        {
            if (_freeCard != null)
            {
                _freeT += dt;
                var card = (RectTransform)_freeCard.Find("Card");
                if (card != null) card.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, Ease.OutBack(_freeT / ChestPopIn));
                if (_freeBadge != null && !Motion.Reduced)
                {
                    float w = Mathf.Sin(_freeT * 2f * Mathf.PI / 1.1f);
                    _freeBadge.localScale = Vector3.one * (1f + 0.06f * w);
                    if (_freeGlow != null) _freeGlow.color = new Color(1f, 0.82f, 0.35f, 0.65f + 0.25f * w);
                }
            }
            if (_chestCard != null) StepChest(dt);
        }

        private void StepChest(float dt)
        {
            _chestT += dt;
            float t = _chestT;
            var card = (RectTransform)_chestCard.Find("Card");
            if (card != null) card.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, Ease.OutBack(t / ChestPopIn));
            bool still = Motion.Reduced;
            if (_chestArt == null) return;
            if (t < ChestShakeEnd)
            {
                // Sallanma: gittikçe hızlanan ve büyüyen sarsıntı, sandık hafifçe şişer.
                float k = Mathf.Clamp01((t - ChestPopIn) / (ChestShakeEnd - ChestPopIn));
                float rot = still ? 0f : Mathf.Sin(t * (18f + 26f * k)) * (3f + 9f * k);
                _chestArt.localRotation = Quaternion.Euler(0f, 0f, rot);
                _chestArt.localScale = Vector3.one * (1f + 0.06f * k);
                if (_chestGlow != null) _chestGlow.color = new Color(1f, 0.8f, 0.4f, 0.25f + 0.35f * k);
                return;
            }
            if (!_chestOpened)
            {
                _chestOpened = true;
                _chestImg.color = Color.white;
                var at = _chestCenter + new Vector2(0f, 40f);
                EmitIn(_chestFx, SpecialArt.Glow, at, Vector2.zero, 0.55f, 200f, 900f, new Color(1f, 1f, 0.9f, 1f), new Color(1f, 0.75f, 0.3f, 0f));
                EmitIn(_chestFx, FxKit.Ring, at, Vector2.zero, 0.6f, 120f, 980f, new Color(1f, 0.92f, 0.55f, 1f), new Color(1f, 0.6f, 0.2f, 0f));
                if (!still)
                    for (int j = 0; j < 34; j++)
                    {
                        float a = (j + UnityEngine.Random.Range(-0.3f, 0.3f)) / 34f * Mathf.PI * 2f;
                        var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.8f + 0.45f);
                        var col = Color.HSVToRGB(Mathf.Repeat(0.11f + UnityEngine.Random.Range(-0.06f, 0.5f), 1f), 0.4f, 1f);
                        EmitIn(_chestFx, FxKit.Star, at, dir * UnityEngine.Random.Range(420f, 900f), UnityEngine.Random.Range(0.6f, 0.95f), UnityEngine.Random.Range(36f, 66f), 6f,
                            col, new Color(col.r, col.g, col.b, 0f), grav: 1000f, drag: 2f, rotVel: UnityEngine.Random.Range(-260f, 260f));
                    }
            }
            float o = t - ChestShakeEnd;
            // Açılış zıplaması, sonra yumuşak nefes; huzmeler döner.
            float pop = o < 0.4f ? 1f + 0.18f * Mathf.Sin(o / 0.4f * Mathf.PI) : 1f + (still ? 0f : 0.025f * Mathf.Sin((o - 0.4f) * 3f));
            _chestArt.localRotation = Quaternion.identity;
            _chestArt.localScale = Vector3.one * pop;
            if (_chestGlow != null) _chestGlow.color = new Color(1f, 0.82f, 0.42f, Mathf.Lerp(0.95f, 0.6f, Mathf.Clamp01(o / 0.8f)));
            if (_chestRayImg != null)
            {
                _chestRayImg.color = new Color(1f, 0.86f, 0.45f, 0.55f * Mathf.Clamp01(o / 0.3f));
                if (!still) _chestRays.localRotation = Quaternion.Euler(0f, 0f, -o * 24f);
            }
            for (int i = 0; i < _chestItems.Count; i++)
            {
                var it = _chestItems[i];
                if (it.Rt == null) continue;
                float f = (o - 0.15f - i * ChestItemGap) / ChestItemFly;
                if (f <= 0f) { it.Rt.localScale = Vector3.zero; continue; }
                float e = Ease.OutCubic(f);
                // Sandıktan yukarı fırlayıp kavisle yuvasına iner.
                var from = _chestCenter + new Vector2(0f, 30f);
                var ctrl = new Vector2((from.x + it.Slot.x) * 0.5f, from.y + 260f);
                var a = Vector2.Lerp(from, ctrl, e);
                var b = Vector2.Lerp(ctrl, it.Slot, e);
                it.Rt.anchoredPosition = Vector2.Lerp(a, b, e);
                float s = f < 1f ? Mathf.Lerp(0.3f, 1.12f, e) : 1f;
                it.Rt.localScale = Vector3.one * s;
                if (f >= 1f && !it.Landed)
                {
                    it.Landed = true;
                    it.Rt.anchoredPosition = it.Slot;
                    EmitIn(_chestFx, FxKit.Ring, it.Slot, Vector2.zero, 0.45f, 60f, 360f, new Color(1f, 0.92f, 0.55f, 1f), new Color(1f, 0.6f, 0.2f, 0f));
                    if (!still)
                        for (int j = 0; j < 12; j++)
                        {
                            float a2 = j / 12f * Mathf.PI * 2f;
                            EmitIn(_chestFx, FxKit.Star, it.Slot, new Vector2(Mathf.Cos(a2), Mathf.Sin(a2)) * UnityEngine.Random.Range(220f, 420f), 0.5f, 36f, 5f,
                                new Color(1f, 0.95f, 0.6f, 1f), new Color(1f, 0.6f, 0.2f, 0f), drag: 2.6f, rotVel: 200f);
                        }
                }
            }
        }

        /// <summary>Verilen kökte parçacık (kartın üstünde kalsın diye; ortak parçacık döngüsüyle ilerler).</summary>
        private void EmitIn(RectTransform parent, Sprite sp, Vector2 pos, Vector2 vel, float life, float s0, float s1, Color c0, Color c1,
            float grav = 0f, float drag = 0f, float rotVel = 0f)
        {
            if (parent == null) return;
            var img = UiFactory.Image("P", parent, sp, Color.clear);
            img.raycastTarget = false;
            img.preserveAspect = true;
            var p = new UiP { Img = img, Pos = pos, Vel = vel, Life = life, S0 = s0, S1 = s1, C0 = c0, C1 = c1, Grav = grav, Drag = drag,
                Rot = UnityEngine.Random.Range(0f, 90f), RotVel = rotVel };
            ApplyUi(p);
            _uiP.Add(p);
        }

        private static Sprite _rays;
        /// <summary>Yumuşak kenarlı 12 ışık huzmesi (merkezden sönen).</summary>
        private static Sprite Rays
        {
            get
            {
                if (_rays != null) return _rays;
                const int n = 256;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "chest-rays", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / 0.5f;
                    float ang = Mathf.Atan2(dy, dx);
                    float ray = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(ang * 12f * 0.5f)), 6f);
                    float fade = Mathf.Clamp01(1f - r) * Mathf.Clamp01(r * 4f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(ray * fade * 1.2f)));
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                _rays = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
                return _rays;
            }
        }
    }
}
