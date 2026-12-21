using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-13 Mavi Liman E01 Kırık İskele v2 — Dev Yengeç (kullanıcı: "böcek saldırısı bölümünün kalitesi yok ... yeniden tasarla").
    /// P01 iskeleti: düşman canlı ve saldırır, işçinin canı zamanla azalır, çözüm parçaları kasalardan gelir, final parça parça kurulur ve
    /// düşmanı yener.
    /// <para>Yengeç iskelenin sağında sudan yükselir; her PoisonEvery saniyede büyük kıskacını kaldırıp güverteye indirir. Her vuruşta
    /// kıymık sıçrar, iskele sarsılır, işçi irkilir ve canı azalır. Can düştükçe güverte tahtaları vuruş noktasından işçiye doğru tek tek
    /// kopar, sağ kiriş ortadan kırılır, orta kazık kırılır. Can biterse iskele çöker, işçi suya düşer (bölüm kaybı).</para>
    /// <para>Bulmaca çözülünce yeni köprü tahta tahta iner, korkuluk dikmeleri ve halatlar kurulur, son kazık yengecin tepesine çakılır;
    /// yengeç takla atıp suya düşer. İşçi sevinir, köprüden geçer.</para>
    /// <para>Görseller (ChatGPT, docs/varliklar/platform/kaynak/kit/yengec.png, iskele_parca.png, kopru_parca.png) →
    /// Resources/Platform/Kit/Liman/E01. Yengeç paftası hücreleri kırpılmadan kesildi (512 px hücre; çıpalar hücre içi oran).</para>
    /// </summary>
    public sealed partial class PlatformStage
    {
        /// <summary>Engel türü: "gun" (P01 Böcek Sürüsü) ya da "bridge" (Kırık İskele). Create'ten önce verilir.</summary>
        public static string Obstacle = "gun";

        /// <summary>Kasalardan gelecek köprü parçası sayısı.</summary>
        public static int BridgePieces = 4;

        private const string E01 = "Kit/Liman/E01/";

        // İskele (dünya birimi; yürüme çizgisi y = 0). Zemin şeridi DeckL–DeckR arasında kesilir, burada parçalardan kurulur.
        private const float DeckL = C - 430f, DeckR = C + 520f;
        private const float PlankW = 96f, PlankWalk = 0.45f;   // tahta görselinde yürüme çizgisi (üstten)
        private const float BeamY = -40f, WaterY = -235f;
        /// <summary>Kırılabilir tahtalar bu x'ten sağda (işçinin bastığı tahtalar yalnız çöküşte gider).</summary>
        private const float BreakFromX = C - 70f;
        private const float BrL = C - 95f;                      // yeni köprünün sol ucu (işçinin hemen önü)
        private const float StripWalkBridge = 300f;

        // Yengeç: hücre 512 px = CrabCell birim; gövde merkezi CrabHome.
        private const float CrabCell = 400f;
        private static readonly Vector2 CrabHome = new Vector2(C + 265f, 55f);
        private static readonly Vector2 SocketOff = new Vector2((0.80f - 0.5f) * CrabCell, (0.281f - 0.5f) * CrabCell);
        private static readonly Vector2 SmallOff = new Vector2((150f - 256f) / 512f * CrabCell, (256f - 380f) / 512f * CrabCell);
        private static readonly Vector2 LegsOff = new Vector2((300f - 256f) / 512f * CrabCell, (256f - 440f) / 512f * CrabCell);
        private const float StrikeAngle = 33f, WindAngle = -62f, RestAngle = -36f; // dinlenirken kıskaç başın üstünde (yüz görünür)

        private bool _bridge;
        private int _pieceCount = 4;

        private sealed class Plank
        {
            public RectTransform Rt; public Image Img; public float X; public bool Breakable;
            public bool Falling, Splashed; public float Delay, Fall, Y, V, Spin, Rot;
        }
        private readonly List<Plank> _planks = new List<Plank>();
        private readonly List<Plank> _breakOrder = new List<Plank>();
        private int _plankGone;
        private RectTransform _deck, _deckBack;                    // sarsıntı için güverte kökü
        private RectTransform _beamR, _beamRL, _beamRR, _postMid, _postMidBroken;
        private float _beamCrack = -1f, _postCrack = -1f;
        private Image _water;

        // Yengeç.
        private RectTransform _crab, _claw, _clawSmall;
        private Image _clawImg;
        private Sprite _clawClosed, _clawOpen;
        private float _strikeT = -1f;
        private bool _strikeHit;
        private Vector2 _crabPos = CrabHome;
        private float _crabKnock = -1f, _crabRot;

        // Yeni köprü (hayalet + kurulum).
        private RectTransform _newBridge;
        private readonly List<(RectTransform Rt, Image Img, float X)> _newPlanks = new List<(RectTransform, Image, float)>();
        private readonly List<(RectTransform Rt, Image Img, float X)> _rails = new List<(RectTransform, Image, float)>();
        private readonly List<(RectTransform Rt, Image Img)> _ropes = new List<(RectTransform, Image)>();
        private RectTransform _stake;
        private float _buildT = -1f;

        // Çöküş ve tedirgin işçi.
        private float _collapseT = -1f, _workerY, _workerVy;
        private bool _workerSplash;
        private float _nervX, _flinch, _sweatT, _alarmT;
        private TMPro.TextMeshProUGUI _alarm;
        private readonly List<(RectTransform Rt, Image Img, Vector2 V, float T)> _drops = new List<(RectTransform, Image, Vector2, float)>();
        private readonly List<(RectTransform Rt, Image Img, float T, float Life, Vector2 V, float Spin)> _fx = new List<(RectTransform, Image, float, float, Vector2, float)>();

        // ---- Kurulum ---------------------------------------------------------------------------------------------------

        /// <summary>Kit zemininden sonra (zemin DeckL–DeckR arasında kesik): iskele, yengeç, hayalet köprü.</summary>
        private void BuildBridge(string groundSprite, float gH, Color tint)
        {
            // Kazıklar ve çaprazlar (en arkada), sonra yengeç (iskelenin arkasında sudan yükselir), kirişler, tahtalar, ön su.
            // Arka: kazıklar ve çaprazlar; sonra yengeç; ön: kirişler ve tahtalar (yengeç iskelenin arkasından yükselir).
            _deckBack = UiFactory.Rect("DeckBack", _world);
            _deckBack.anchorMin = _deckBack.anchorMax = Vector2.zero; _deckBack.pivot = Vector2.zero; _deckBack.sizeDelta = Vector2.zero;
            float[] posts = { DeckL + 150f, (DeckL + DeckR) * 0.5f + 40f, DeckR - 110f };
            for (int i = 0; i < posts.Length - 1; i++)
            {
                var br = Pic("Brace", _deckBack, E01 + "brace", 190f, new Vector2(0.5f, 0.5f), out var bimg);
                br.anchoredPosition = new Vector2((posts[i] + posts[i + 1]) * 0.5f, BeamY - 115f);
                if ((i & 1) == 1) br.localScale = new Vector3(-1f, 1f, 1f);
                bimg.color = new Color(0.82f, 0.82f, 0.86f, 1f) * tint;
            }
            for (int i = 0; i < posts.Length; i++)
            {
                var p = Pic("Post", _deckBack, E01 + "post", 100f, new Vector2(0.5f, 1f), out var pimg);
                p.anchoredPosition = new Vector2(posts[i], BeamY + 10f);
                pimg.color = tint;
                if (i == 1)
                {
                    _postMid = p;
                    _postMidBroken = Pic("PostBroken", _deckBack, E01 + "post_broken", 88f, new Vector2(0.5f, 0f), out var pb);
                    _postMidBroken.anchoredPosition = new Vector2(posts[i], BeamY - 260f);
                    pb.color = tint;
                    _postMidBroken.gameObject.SetActive(false);
                }
            }

            BuildCrab();
            _deck = UiFactory.Rect("Deck", _world);
            _deck.anchorMin = _deck.anchorMax = Vector2.zero; _deck.pivot = Vector2.zero; _deck.sizeDelta = Vector2.zero;

            // Kirişler: sol sağlam; sağ sağlam (kırılınca iki yarı).
            float half = (DeckR - DeckL) * 0.5f;
            var bl = Pic("BeamL", _deck, E01 + "beam", half + 20f, new Vector2(0f, 1f), out var blImg);
            bl.anchoredPosition = new Vector2(DeckL - 6f, BeamY);
            blImg.color = tint;
            _beamR = Pic("BeamR", _deck, E01 + "beam", half + 20f, new Vector2(1f, 1f), out var brImg);
            _beamR.anchoredPosition = new Vector2(DeckR + 6f, BeamY);
            brImg.color = tint;
            _beamRL = Pic("BeamRL", _deck, E01 + "beam_l", half * 0.52f, new Vector2(0f, 1f), out var b1);
            _beamRL.anchoredPosition = new Vector2(DeckL + half - 10f, BeamY);
            _beamRR = Pic("BeamRR", _deck, E01 + "beam_r", half * 0.52f, new Vector2(1f, 1f), out var b2);
            _beamRR.anchoredPosition = new Vector2(DeckR + 6f, BeamY);
            b1.color = b2.color = tint;
            _beamRL.gameObject.SetActive(false);
            _beamRR.gameObject.SetActive(false);

            // Güverte tahtaları (dört çeşit sırayla, hafif bindirmeli).
            int n = Mathf.CeilToInt((DeckR - DeckL) / (PlankW - 4f));
            float step = (DeckR - DeckL) / n;
            for (int i = 0; i < n; i++)
            {
                float x = DeckL + (i + 0.5f) * step;
                var rt = Pic("Plank", _deck, E01 + "plank" + (i % 4), PlankW + 2f, new Vector2(0.5f, 1f - PlankWalk), out var img);
                rt.anchoredPosition = new Vector2(x, 0f);
                img.color = tint;
                _planks.Add(new Plank { Rt = rt, Img = img, X = x, Breakable = x > BreakFromX });
            }
            // Kopma sırası: vuruş noktasından (C+60) dışa, işçiye en yakın olan en son.
            foreach (var p in _planks) if (p.Breakable) _breakOrder.Add(p);
            _breakOrder.Sort((a, b) => Mathf.Abs(a.X - (C + 60f)).CompareTo(Mathf.Abs(b.X - (C + 60f))));

            // Önde ince su: kazıkların dibi suya gömülü görünsün.
            _water = UiFactory.Image("WaterFront", _world, null, new Color(0.25f, 0.72f, 0.86f, 0.55f));
            _water.raycastTarget = false;
            var wrt = _water.rectTransform;
            wrt.anchorMin = wrt.anchorMax = Vector2.zero; wrt.pivot = new Vector2(0.5f, 1f);
            wrt.sizeDelta = new Vector2(DeckR - DeckL + 900f, 600f);
            wrt.anchoredPosition = new Vector2((DeckL + DeckR) * 0.5f, WaterY);

            // Büyük kıskaç güvertenin önünde (tahtaya iner).
            _clawClosed = Spr(E01 + "crab_claw");
            _clawOpen = Spr(E01 + "crab_claw_open");
            _claw = Pic("Claw", _world, E01 + "crab_claw", CrabCell, new Vector2(0.816f, 0.219f), out _clawImg);

            BuildNewBridge(tint);

            _alarm = UiFactory.Title("Alarm", _world, "!", 110, new Color(1f, 0.86f, 0.2f, 1f), new Color(0.35f, 0.1f, 0.02f, 1f));
            _alarm.raycastTarget = false;
            var art = _alarm.rectTransform;
            art.anchorMin = art.anchorMax = Vector2.zero;
            art.pivot = new Vector2(0.5f, 0f);
            art.sizeDelta = new Vector2(120f, 150f);
            _alarm.gameObject.SetActive(false);
        }

        private void BuildCrab()
        {
            _crab = UiFactory.Rect("Crab", _world);
            _crab.anchorMin = _crab.anchorMax = Vector2.zero; _crab.pivot = Vector2.zero; _crab.sizeDelta = Vector2.zero;
            _clawSmall = Pic("ClawSmall", _crab, E01 + "crab_claw_small", CrabCell, new Vector2(0.686f, 0.379f));
            _clawSmall.anchoredPosition = SmallOff;
            var lb = Pic("LegsBack", _crab, E01 + "crab_legs", CrabCell, new Vector2(0.49f, 0.707f), out var lbi);
            lb.anchoredPosition = LegsOff + new Vector2(70f, 6f);
            lbi.color = new Color(0.72f, 0.6f, 0.6f, 1f);
            var lf = Pic("Legs", _crab, E01 + "crab_legs", CrabCell, new Vector2(0.49f, 0.707f));
            lf.anchoredPosition = LegsOff;
            var body = Pic("Body", _crab, E01 + "crab_body", CrabCell, new Vector2(0.5f, 0.5f));
            body.anchoredPosition = Vector2.zero;
        }

        /// <summary>Yeni köprü: işçinin önünden iskelenin sonuna yeni tahtalar, üç korkuluk dikmesi ve iki halat; bitişteki son kazık.</summary>
        private void BuildNewBridge(Color tint)
        {
            _newBridge = UiFactory.Rect("NewBridge", _world);
            _newBridge.anchorMin = _newBridge.anchorMax = Vector2.zero; _newBridge.pivot = Vector2.zero; _newBridge.sizeDelta = Vector2.zero;
            int n = Mathf.CeilToInt((DeckR - BrL) / (PlankW - 4f));
            float step = (DeckR - BrL) / n;
            for (int i = 0; i < n; i++)
            {
                float x = BrL + (i + 0.5f) * step;
                var rt = Pic("NewPlank", _newBridge, E01 + "bplank", PlankW + 2f, new Vector2(0.5f, 1f - PlankWalk), out var img);
                rt.anchoredPosition = new Vector2(x, 0f);
                _newPlanks.Add((rt, img, x));
            }
            float[] rx = { BrL + 20f, (BrL + DeckR) * 0.5f, DeckR - 30f };
            for (int i = 0; i < rx.Length - 1; i++)
            {
                var r = Pic("Rope", _newBridge, E01 + "rope", rx[i + 1] - rx[i] + 20f, new Vector2(0f, 0.5f), out var rimg);
                r.anchoredPosition = new Vector2(rx[i] - 10f, 120f);
                _ropes.Add((r, rimg));
            }
            foreach (float x in rx)
            {
                var rt = Pic("Rail", _newBridge, E01 + "rpost", 70f, new Vector2(0.5f, 0.06f), out var img);
                rt.anchoredPosition = new Vector2(x, 8f);
                _rails.Add((rt, img, x));
            }
            _stake = Pic("Stake", _world, E01 + "part_1", 170f, new Vector2(0.5f, 0.1f));
            _stake.gameObject.SetActive(false);
        }

        // ---- Parçalar ------------------------------------------------------------------------------------------------

        /// <summary>Parça uçuşunun hedefi: yeni köprünün ilgili dilimi (HUD kökü yerel).</summary>
        private Vector2 BridgeRoot(int slot)
        {
            slot = Mathf.Clamp(slot, 0, Mathf.Max(0, _pieceCount - 1));
            float sw = (DeckR - BrL) / Mathf.Max(1, _pieceCount);
            var w = _world.TransformPoint(new Vector3(BrL + (slot + 0.5f) * sw, 60f, 0f));
            return (Vector2)_parent.InverseTransformPoint(w) - _parent.rect.center;
        }

        private void BridgeArrive(int slot)
        {
            float sw = (DeckR - BrL) / Mathf.Max(1, _pieceCount);
            Puff(new Vector2(BrL + (Mathf.Clamp(slot, 0, _pieceCount - 1) + 0.5f) * sw, 60f), 0.8f, new Color(0.6f, 1f, 1f, 1f));
        }

        /// <summary>Bulmaca bitti: köprü kurulumu başlar (Assemble kipinde BridgeBuildStep).</summary>
        private void BridgeComplete()
        {
            _buildT = 0f;
            _strikeT = -1f;
            _alarm.gameObject.SetActive(false);
            foreach (var p in _newPlanks) p.Rt.gameObject.SetActive(false);
            foreach (var r in _rails) r.Rt.gameObject.SetActive(false);
            foreach (var r in _ropes) r.Rt.gameObject.SetActive(false);
        }

        /// <summary>Köprü kurulumu; bitince true.</summary>
        private bool BridgeBuildStep(float dt)
        {
            _buildT += dt;
            float t = _buildT;
            for (int i = 0; i < _newPlanks.Count; i++)
            {
                var p = _newPlanks[i];
                float k = Mathf.Clamp01((t - i * 0.08f) / 0.32f);
                p.Rt.gameObject.SetActive(k > 0f);
                p.Img.color = Color.white;
                p.Rt.anchoredPosition = new Vector2(p.X, (1f - EaseOutBounce(k)) * 520f);
                p.Rt.localEulerAngles = new Vector3(0f, 0f, (1f - k) * (i % 2 == 0 ? 14f : -12f));
                if (k >= 1f && t - dt < i * 0.08f + 0.32f) { Sound?.Invoke("block-land", 3f + i * 0.4f, 0.45f); Fx(E01 + "dust", new Vector2(p.X, -20f), 120f, 0.45f, new Vector2(0f, 40f), 0f); }
            }
            float rt0 = _newPlanks.Count * 0.08f + 0.2f;
            for (int j = 0; j < _rails.Count; j++)
            {
                var r = _rails[j];
                float k = Mathf.Clamp01((t - rt0 - j * 0.12f) / 0.3f);
                r.Rt.gameObject.SetActive(k > 0f);
                r.Img.color = Color.white;
                r.Rt.anchoredPosition = new Vector2(r.X, 8f + (1f - EaseOutBounce(k)) * 460f);
                if (k >= 1f && t - dt < rt0 + j * 0.12f + 0.3f) { Sound?.Invoke("crate-armor", 2f + j, 0.5f); Haptic?.Invoke(); }
            }
            float ro = rt0 + _rails.Count * 0.12f + 0.25f;
            for (int j = 0; j < _ropes.Count; j++)
            {
                var r = _ropes[j];
                float k = Mathf.Clamp01((t - ro - j * 0.1f) / 0.25f);
                r.Rt.gameObject.SetActive(k > 0f);
                r.Img.color = Color.white;
                r.Rt.localScale = new Vector3(k, 1f, 1f);
            }
            // Son kazık yengecin tepesine çakılır, yengeç takla atıp suya düşer.
            float st = ro + 0.45f;
            if (t >= st && _crabKnock < 0f)
            {
                float k = Mathf.Clamp01((t - st) / 0.3f);
                _stake.gameObject.SetActive(true);
                _stake.anchoredPosition = new Vector2(_crabPos.x + 10f, Mathf.Lerp(1100f, _crabPos.y + 120f, k * k));
                if (k >= 1f)
                {
                    _crabKnock = 0f;
                    Sound?.Invoke("crate-armor", -4f, 0.9f);
                    Sound?.Invoke("bug-poof", -2f, 0.8f);
                    Haptic?.Invoke();
                    Fx(E01 + "dust", _crabPos + new Vector2(0f, 140f), 260f, 0.6f, Vector2.zero, 0f);
                }
            }
            if (_crabKnock >= 0f)
            {
                _crabKnock += dt;
                float k = _crabKnock;
                _stake.anchoredPosition = new Vector2(_crabPos.x + 10f, _crabPos.y + 120f) + new Vector2(0f, -900f * k * k);
                _stake.localEulerAngles = new Vector3(0f, 0f, -60f * k);
            }
            return _crabKnock > 1.3f;
        }

        // ---- Her kare ------------------------------------------------------------------------------------------------

        /// <summary>Yengeç vuruşu (PoisonStep zehir yerine çağırır).</summary>
        private void CrabStrike()
        {
            if (_strikeT >= 0f || _collapseT >= 0f) return;
            _strikeT = 0f;
            _strikeHit = false;
            Sound?.Invoke("laser-zap", -12f, 0.18f);
        }

        /// <summary>Vuruş indi: kıymık, sarsıntı, irkilme; can düşüşüne göre tahta kopar, kiriş ve kazık kırılır.</summary>
        private void CrabImpact(Vector2 tip)
        {
            Fx(E01 + "splinters", tip + new Vector2(0f, 30f), 150f, 0.55f, new Vector2(0f, 120f), 160f);
            Fx(E01 + "dust", tip + new Vector2(0f, 10f), 170f, 0.5f, new Vector2(0f, 50f), 0f);
            Sound?.Invoke("crate-armor", -6f, 0.65f);
            Haptic?.Invoke();
            _deckShake = 1f;
            _flinch = 1f;
            _alarmT = 0.9f;
            // Can: zehirle aynı ölçü (PoisonEvery / HpSeconds); bitince çöküş (PoisonStep'teki _burnT sayacı WorkerDown'ı çağırır).
            _hp = Mathf.Max(0f, _hp - PoisonEvery / HpSeconds);
            _hurt = 1f;
            BreakToHp();
            if (_hp <= 0f && _burnT < 0f) { _burnT = 0f; BridgeCollapse(); }
        }

        private float _deckShake;

        private void BreakToHp()
        {
            float lost = 1f - _hp;
            int want = Mathf.Min(_breakOrder.Count, Mathf.FloorToInt(lost * (_breakOrder.Count + 1) * 0.95f));
            while (_plankGone < want) DropPlank(_breakOrder[_plankGone++], 0f);
            if (lost >= 0.5f && _beamCrack < 0f) { _beamCrack = 0f; _beamR.gameObject.SetActive(false); _beamRL.gameObject.SetActive(true); _beamRR.gameObject.SetActive(true); Sound?.Invoke("crate-armor", -9f, 0.6f); }
            if (lost >= 0.72f && _postCrack < 0f) { _postCrack = 0f; _postMid.gameObject.SetActive(false); _postMidBroken.gameObject.SetActive(true); }
        }

        private void DropPlank(Plank p, float delay)
        {
            if (p.Falling) return;
            p.Falling = true;
            p.Delay = delay;
            p.Fall = 0f;
            p.Y = 0f;
            p.V = 220f + Random.Range(0f, 120f);
            p.Spin = Random.value < 0.5f ? -150f : 170f;
            p.Rot = 0f;
        }

        /// <summary>Apply'dan her karede: kıskaç, yengeç, tahtalar, kiriş, çöküş, hayalet köprü, tedirgin işçi.</summary>
        private void BridgeApply()
        {
            if (!_bridge || _deck == null) return;
            float dt = _dt;
            bool live = (_mode == Mode.Puzzle || _mode == Mode.ToPuzzle || _mode == Mode.WaitTap) && _collapseT < 0f;
            float danger = 1f - _hp;

            // Yengeç gövdesi: hafif sallanma; giriş kipinde sudan yükselir; vuruşta öne eğilir.
            float rise = _mode == Mode.Intro ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_t - 0.6f) / 1.2f)) : 1f;
            var pos = CrabHome + new Vector2(0f, Mathf.Sin(_time * 2.1f) * 8f - (1f - rise) * 330f);
            float lean = 0f;
            if (_strikeT >= 0f)
            {
                float s = _strikeT;
                lean = s < 0.3f ? -5f * (s / 0.3f) : s < 0.42f ? Mathf.Lerp(-5f, 8f, (s - 0.3f) / 0.12f) : Mathf.Lerp(8f, 0f, Mathf.Clamp01((s - 0.42f) / 0.6f));
            }
            if (_crabKnock >= 0f)
            {
                float k = _crabKnock;
                pos = _crabPos + new Vector2(260f * k, 300f * k - 1200f * k * k);
                _crabRot = -420f * k;
                if (pos.y < WaterY - 60f && !_crabSplashed) { _crabSplashed = true; Fx(E01 + "splash", new Vector2(pos.x, WaterY + 60f), 360f, 0.8f, Vector2.zero, 0f); Sound?.Invoke("block-land", -8f, 0.9f); }
            }
            else _crabPos = pos;
            _crab.anchoredPosition = pos;
            _crab.localEulerAngles = new Vector3(0f, 0f, _crabKnock >= 0f ? _crabRot : lean);
            _clawSmall.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(_time * 3.3f) * 7f);

            // Büyük kıskaç: geri çekil (açık) → vur (kapalı) → bekle → dön.
            float ang = RestAngle + Mathf.Sin(_time * 1.7f) * 5f;
            bool open = Mathf.Repeat(_time, 2.6f) < 0.35f;
            if (_strikeT >= 0f)
            {
                _strikeT += dt;
                float s = _strikeT;
                if (s < 0.3f) { ang = Mathf.Lerp(RestAngle, WindAngle, Mathf.SmoothStep(0f, 1f, s / 0.3f)); open = true; }
                else if (s < 0.42f) { ang = Mathf.Lerp(WindAngle, StrikeAngle, (s - 0.3f) / 0.12f); open = false; }
                else if (s < 0.75f) ang = StrikeAngle + Mathf.Sin((s - 0.42f) * 40f) * 2f * (0.75f - s);
                else ang = Mathf.Lerp(StrikeAngle, RestAngle, Mathf.SmoothStep(0f, 1f, (s - 0.75f) / 0.5f));
                if (!_strikeHit && s >= 0.42f) { _strikeHit = true; if (_mode <= Mode.Puzzle) CrabImpact(ClawTip(StrikeAngle)); }
                if (s > 1.3f) _strikeT = -1f;
            }
            var shoulder = pos + Rotate(SocketOff, _crabKnock >= 0f ? _crabRot : lean);
            _claw.anchoredPosition = shoulder;
            _claw.localEulerAngles = new Vector3(0f, 0f, ang + (_crabKnock >= 0f ? _crabRot : lean));
            _clawImg.sprite = open && _clawOpen != null ? _clawOpen : _clawClosed;
            _claw.gameObject.SetActive(_crabKnock < 0f || _crabKnock < 1.2f);
            _crab.gameObject.SetActive(_crabKnock < 1.2f);

            // Güverte sarsıntısı.
            _deckShake = Mathf.Max(0f, _deckShake - dt * 3f);
            _deck.anchoredPosition = new Vector2(Mathf.Sin(_time * 60f) * 5f * _deckShake, -Mathf.Abs(Mathf.Sin(_time * 45f)) * 4f * _deckShake);
            _deckBack.anchoredPosition = _deck.anchoredPosition * 0.6f;

            // Tahtalar.
            foreach (var p in _planks)
            {
                if (!p.Rt.gameObject.activeSelf) continue;
                if (!p.Falling) continue;
                if (p.Delay > 0f) { p.Delay -= dt; continue; }
                p.Fall += dt;
                p.V -= 1700f * dt;
                p.Y += p.V * dt;
                p.Rot += p.Spin * dt;
                p.Rt.anchoredPosition = new Vector2(p.X + p.Fall * p.Spin * 0.4f, p.Y);
                p.Rt.localEulerAngles = new Vector3(0f, 0f, p.Rot);
                if (!p.Splashed && p.Y < WaterY + 40f)
                {
                    p.Splashed = true;
                    Fx(E01 + "splash", new Vector2(p.X + p.Fall * p.Spin * 0.4f, WaterY + 50f), 170f, 0.6f, Vector2.zero, 0f);
                    Sound?.Invoke("block-land", -4f, 0.35f);
                }
                if (p.Splashed) { var c = p.Img.color; c.a = Mathf.Max(0f, c.a - dt * 4f); p.Img.color = c; if (c.a <= 0f) p.Rt.gameObject.SetActive(false); }
            }

            // Kırık kiriş yarıları aşağı sarkar; kırık kazık hafif yatar.
            if (_beamCrack >= 0f)
            {
                _beamCrack = Mathf.Min(1f, _beamCrack + dt * 2f);
                float sag = EaseOutBounce(_beamCrack);
                _beamRL.localEulerAngles = new Vector3(0f, 0f, -16f * sag);
                _beamRR.localEulerAngles = new Vector3(0f, 0f, 14f * sag);
            }

            CollapseStep(dt);

            // Hayalet köprü: bulmaca ilerledikçe dolar; tahtalar yalnız kopmuş tahtaların üstünde.
            if (_buildT < 0f)
            {
                float prog = Mathf.Clamp01(Progress?.Invoke() ?? 0f);
                float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 4f);
                bool show = _mode == Mode.Puzzle || _mode == Mode.ToPuzzle || _mode == Mode.ToPlatform || _mode == Mode.WaitTap;
                float a = show ? 0.16f + 0.2f * pulse + 0.45f * prog : 0f;
                var gc = new Color(0.5f, 1f, 1f, a);
                foreach (var np in _newPlanks)
                {
                    bool hole = true;
                    foreach (var p in _planks) if (Mathf.Abs(p.X - np.X) < PlankW * 0.6f && !p.Falling) { hole = false; break; }
                    np.Img.color = hole ? gc : Color.clear;
                }
                foreach (var r in _rails) r.Img.color = gc;
                foreach (var r in _ropes) r.Img.color = gc;
            }

            WorkerNervous(dt, live, danger);
            TickFx(dt);
        }

        private bool _crabSplashed;
        private float _splashAt;

        private Vector2 ClawTip(float angle)
        {
            var tipLocal = new Vector2((40f - 418f) / 512f * CrabCell, (400f - 120f) / 512f * CrabCell);
            return _crabPos + SocketOff + Rotate(tipLocal, angle);
        }

        private static Vector2 Rotate(Vector2 v, float deg)
        {
            float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        /// <summary>Can bitti: iskele sağdan sola çöker, işçi suya düşer; WorkerDown PoisonStep'teki sayaçla.</summary>
        private void BridgeCollapse()
        {
            if (_collapseT >= 0f) return;
            _collapseT = 0f;
            _alarm.gameObject.SetActive(false);
            var rest = _planks.FindAll(p => !p.Falling);
            rest.Sort((a, b) => b.X.CompareTo(a.X));
            for (int i = 0; i < rest.Count; i++) DropPlank(rest[i], i * 0.05f);
            if (_beamCrack < 0f) { _beamCrack = 0f; _beamR.gameObject.SetActive(false); _beamRL.gameObject.SetActive(true); _beamRR.gameObject.SetActive(true); }
            Sound?.Invoke("crate-armor", -10f, 0.8f);
            Haptic?.Invoke();
        }

        private void CollapseStep(float dt)
        {
            if (_collapseT < 0f) return;
            _collapseT += dt;
            if (_collapseT > 0.35f)
            {
                _workerVy -= 1500f * dt;
                _workerY += _workerVy * dt;
                if (!_workerSplash && _workerY < WaterY - 20f)
                {
                    _workerSplash = true;
                    Fx(E01 + "splash", new Vector2(_workerX + HpBarDx, WaterY + 70f), 380f, 0.8f, Vector2.zero, 0f);
                    Sound?.Invoke("block-land", -9f, 0.9f);
                }
            }
            if (_wView != null && _workerSplash) { _splashAt += dt; var c = _wView.color; c.a = Mathf.Clamp01(1f - _splashAt * 3f); _wView.color = c; }
        }

        /// <summary>İşçi: titrer (tehlike arttıkça çok), her vuruşta irkilip geri çekilir, "!" çıkar, ara ara ter damlası düşer.</summary>
        private void WorkerNervous(float dt, bool live, float danger)
        {
            _flinch = Mathf.Max(0f, _flinch - dt * 2.2f);
            _nervX = live ? Mathf.Sin(_time * 38f) * (1.5f + 4.5f * danger) - 36f * Mathf.Sin(_flinch * Mathf.PI * 0.5f) : 0f;

            _alarmT -= dt;
            bool on = live && _mode != Mode.WaitTap && (_alarmT > 0f || danger > 0.6f);
            _alarm.gameObject.SetActive(on);
            if (on)
            {
                float hop = _alarmT > 0f ? Mathf.Sin(Mathf.Clamp01(_alarmT / 0.9f) * Mathf.PI) * 20f : 0f;
                _alarm.rectTransform.anchoredPosition = new Vector2(_workerX + _nervX + HpBarDx + 10f, 370f + hop);
                _alarm.rectTransform.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(_time * 9f));
            }

            if (live && _mode == Mode.Puzzle)
            {
                _sweatT -= dt;
                if (_sweatT <= 0f)
                {
                    _sweatT = Mathf.Lerp(1.4f, 0.45f, danger);
                    var img = UiFactory.Image("Sweat", _world, KatKat.View.FxKit.Glow, new Color(0.7f, 0.93f, 1f, 0.95f));
                    img.raycastTarget = false;
                    var rt = img.rectTransform;
                    rt.anchorMin = rt.anchorMax = Vector2.zero;
                    rt.sizeDelta = new Vector2(26f, 34f);
                    float side = Random.value < 0.5f ? -1f : 1f;
                    rt.anchoredPosition = new Vector2(_workerX + _nervX + HpBarDx + side * 38f, 290f);
                    _drops.Add((rt, img, new Vector2(side * 70f, 120f), 0f));
                }
            }
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                var (rt, img, v, t) = _drops[i];
                t += dt;
                v.y -= 700f * dt;
                rt.anchoredPosition += v * dt;
                img.color = new Color(0.7f, 0.93f, 1f, Mathf.Clamp01(1f - (t - 0.35f) / 0.3f));
                if (t > 0.65f) { UiFactory.Kill(rt.gameObject); _drops.RemoveAt(i); continue; }
                _drops[i] = (rt, img, v, t);
            }
        }

        /// <summary>Kısa ömürlü efekt görseli (kıymık, toz, sıçrama): büyür, döner, söner.</summary>
        private void Fx(string sprite, Vector2 p, float w, float life, Vector2 v, float spin)
        {
            if (Spr(sprite) == null) { Puff(p, w / 170f); return; }
            var rt = Pic("Fx", _world, sprite, w, new Vector2(0.5f, 0.5f), out var img);
            rt.anchoredPosition = p;
            _fx.Add((rt, img, 0f, life, v, spin));
        }

        private void TickFx(float dt)
        {
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                var (rt, img, t, life, v, spin) = _fx[i];
                t += dt;
                float k = t / life;
                if (k >= 1f) { UiFactory.Kill(rt.gameObject); _fx.RemoveAt(i); continue; }
                rt.anchoredPosition += v * dt;
                rt.localScale = Vector3.one * (0.55f + 0.6f * Mathf.Sqrt(k));
                rt.localEulerAngles = new Vector3(0f, 0f, spin * t);
                img.color = new Color(1f, 1f, 1f, k < 0.55f ? 1f : 1f - (k - 0.55f) / 0.45f);
                _fx[i] = (rt, img, t, life, v, spin);
            }
        }

        /// <summary>Yakalama: canı ve iskele hasarını verilen değere getirir.</summary>
        public void BridgeDamageForTest(float hp)
        {
            _hp = _hpShown = Mathf.Clamp01(hp);
            BreakToHp();
            if (_hp <= 0f && _burnT < 0f) { _burnT = 0f; BridgeCollapse(); }
        }

        /// <summary>Yakalama: yengeç vuruşunu başlatır.</summary>
        public void CrabStrikeForTest() => CrabStrike();
    }
}
