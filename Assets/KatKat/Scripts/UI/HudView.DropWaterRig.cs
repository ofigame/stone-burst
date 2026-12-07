using KatKat.Core;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-05 su boruları ve gider (kullanıcının referans görseli: "suyun berraklığı ve gerçekliği. Yukarıdan su borularını, tahtaya
    /// akışını. Alttan tahliye deliğini … tam olarak bundan istiyorum"; görseller kullanıcıdan, "Parlak Mor Cam Boru Seti" ve "Parlak Altın
    /// Boru Ağızlığı Braketi"). Kapsülün iki yanındaki mor çubuğun ucundan bakır boru dışa, tahtanın köşesine iner ve üst kenar boyunca
    /// cam boruya döner; ortada damla simgeli vana, ağzından su tahtaya dökülür (akıntı 3D çizicide). Cam borunun içinde su köşelerden
    /// ortaya dolar, tank boşalınca çekilir. Alt kenarın ortasında altın gider; sütunlardan tahliye olan su oradan aşağı dökülür.
    /// <para>Görseldeki dirsek Z biçimli (çubuk dışta); kapsülün çubukları içte olduğu için dirsek dikey kısmındaki halkadan bölündü:
    /// üst yarı aynalanır, arada boyu ekrana göre uzayan dikey dilim, alt yarı camı ortaya çevirir. Ölçüler kırpılmış görsel pikselinde,
    /// <see cref="RigK"/> ile tuval birimine.</para>
    /// </summary>
    public sealed partial class HudView
    {
        /// <summary>Boru görsel pikseli → tuval birimi.</summary>
        private const float RigK = 0.3f;
        /// <summary>Gider görsel pikseli → tuval birimi.</summary>
        private const float DrainK = 0.13f;
        /// <summary>Vana görsel pikseli → tuval birimi (ağzı gür akıntıya yetecek genişlikte; cam saplamaları yandaki camla aynı kalınlıkta).</summary>
        private const float ValveK = 0.4f;
        /// <summary>Cam borunun ekseni kuyunun üst kenarından bu kadar yukarıda (tuval birimi). 2026-12-05 (kullanıcı: "tahta ile su borusu
        /// arasında mesafe olsun musluk ağzı tahtanın biraz içinde olur"): camın altı ile tahta arasında ~24 birim boşluk, vananın ağzı
        /// tahtaya ~25 birim girer.</summary>
        /// 2026-12-07: kapsül kalkınca boru sırası görev şeridinin altına sığsın diye 42 (vananın üstü kuyudan ~105; DropPipeRowH).
        private const float PipeLift = 0f; // 2026-12-07 (kullanıcı: "boruyu tam bordera oturtalım"): eksen kuyunun üst kenarında

        private RectTransform _rig;
        private RectTransform _bendTopL, _bendTopR, _vertL, _vertR, _bendBotL, _bendBotR, _glassL, _glassR, _valve, _drain;
        private RectTransform _capL, _capR, _stubL, _stubR;
        private static Sprite _flangeSprite;
        private RectTransform _pipeWaterL, _pipeWaterR, _drainFall, _valveFall, _valveMouth;
        private RawImage _pipeWaterLImg, _pipeWaterRImg, _drainFallImg, _valveFallImg;
        private Image _valveMouthImg;
        // 2026-12-05 (kullanıcı: "görsel sorunlarını düzelt premium görüntü istiyorum"): kum, çakıl ve lav bölümünde vananın camındaki
        // mavi su damlası yerine o malzemenin simgesi (koyu cam diskin önünde).
        private RectTransform _valveGem;
        private static Sprite _portholeSprite;
        private float _valveA;
        private Image _drainImg;
        private float _pipeFill, _drainA;
        private bool _rigDrain;
        private static Texture2D _pipeWaterTex;

        private void ClearWaterRig()
        {
            if (_rig != null) Destroy(_rig.gameObject);
            _rig = null;
            _pipeFill = _drainA = _valveA = 0f;
            _rigDrain = false;
        }

        private RectTransform RigImage(string name, string art, Vector2 pivot, Vector2 artSize, bool flip)
        {
            var img = UiFactory.Image(name, _rig, DropArt(art), Color.white, true);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(pivot.x / artSize.x, pivot.y / artSize.y);
            rt.sizeDelta = artSize * RigK;
            rt.localScale = new Vector3(flip ? -1f : 1f, 1f, 1f);
            return rt;
        }

        private RectTransform RigWater(string name, out RawImage img)
        {
            var rt = UiFactory.Rect(name, _rig);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            img = rt.gameObject.AddComponent<RawImage>();
            img.texture = _flowKind == DropFlowKind.Sand ? PipeSandTex() : _flowKind == DropFlowKind.Gravel ? PipeGravelTex() : _flowKind == DropFlowKind.Lava ? PipeLavaTex() : _flowKind == DropFlowKind.Snow ? PipeSnowTex() : PipeWaterTex();
            img.raycastTarget = false;
            return rt;
        }

/// <summary>Boru ucu flanşı: üst dirsek görselinin halka kısmı; dönünce dış yüzü yukarı bakar, alt kenarı borunun ucuna oturur.</summary>
        private RectTransform RigFlange(string name)
        {
            var src = DropArt("water_bend_top");
            if (_flangeSprite == null && src != null)
            {
                var r = src.textureRect;
                float k = r.width / 342f;
                _flangeSprite = Sprite.Create(src.texture, new Rect(r.x + 6f * k, r.y + 58f * k, 96f * k, 182f * k), new Vector2(1f, 0.5f), 100f);
                _flangeSprite.hideFlags = HideFlags.DontSave;
            }
            var img = UiFactory.Image(name, _rig, _flangeSprite, Color.white, true);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(96f, 182f) * RigK;
            rt.localRotation = Quaternion.Euler(0f, 0f, -90f);
            return rt;
        }

        /// <summary>Vana camı: koyu lacivert cam disk, ortası biraz açık, sol üstte hilal parıltı, kenarı yumuşak.</summary>
        private static Sprite Porthole()
        {
            if (_portholeSprite != null) return _portholeSprite;
            const int S = 128;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "Porthole", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01((1f - r) * 40f);
                    var c = Color.Lerp(new Color(0.13f, 0.21f, 0.32f), new Color(0.03f, 0.06f, 0.11f), Mathf.SmoothStep(0f, 1f, r));
                    // Sol üst hilal parıltı ve alt kenarda iç gölge.
                    float arc = Mathf.Clamp01(1f - Mathf.Abs(r - 0.8f) / 0.07f) * Mathf.Clamp01((-u + v) * 0.9f);
                    c = Color.Lerp(c, new Color(0.7f, 0.85f, 1f), arc * 0.35f);
                    c *= 1f - Mathf.Clamp01((r - 0.82f) / 0.18f) * 0.35f;
                    c.a = a;
                    t.SetPixel(x, y, c);
                }
            t.Apply(false, true);
            _portholeSprite = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _portholeSprite.hideFlags = HideFlags.DontSave;
            return _portholeSprite;
        }

        private void BuildWaterRig()
        {
            ClearWaterRig();
            if (DropArt("water_valve") == null) return;
            _rig = UiFactory.Rect("WaterRig", _dropHead != null ? _dropHead.parent : transform);
            _rig.anchorMin = _rig.anchorMax = new Vector2(0.5f, 0.5f);
            _rig.pivot = new Vector2(0.5f, 0.5f);
            _rig.sizeDelta = Vector2.zero;
            if (_dropHead != null) _rig.SetSiblingIndex(_dropHead.GetSiblingIndex() + 1);

            // Borudaki su camın önünde, yarı saydam (cam görseli opak mor); bakır dirsekler ve vana üstte.
            _pipeWaterL = RigWater("PipeWaterL", out _pipeWaterLImg);
            _pipeWaterR = RigWater("PipeWaterR", out _pipeWaterRImg);
            _pipeWaterL.pivot = new Vector2(0f, 0.5f);
            _pipeWaterR.pivot = new Vector2(1f, 0.5f);
            _glassL = RigImage("GlassL", "water_glass", new Vector2(0f, 85f), new Vector2(370f, 170f), false);
            _glassR = RigImage("GlassR", "water_glass", new Vector2(0f, 85f), new Vector2(370f, 170f), true);
            _pipeWaterL.SetAsLastSibling();
            _pipeWaterR.SetAsLastSibling();
            _vertL = RigImage("VertL", "water_vertical", new Vector2(62f, 0f), new Vector2(126f, 14f), true);
            _vertR = RigImage("VertR", "water_vertical", new Vector2(62f, 0f), new Vector2(126f, 14f), false);
            // Üst dirsek: çubuğa oturan flanş (x 4) ve çubuk ekseni (alttan 145); sol tarafta aynalı (boru dışa gider).
            _bendTopL = RigImage("BendTopL", "water_bend_top", new Vector2(4f, 145f), new Vector2(342f, 244f), true);
            _bendTopR = RigImage("BendTopR", "water_bend_top", new Vector2(4f, 145f), new Vector2(342f, 244f), false);
            // Alt dirsek: dikey eksen (x 69) ve cam ekseni (alttan 78); sağ tarafta aynalı (cam ortaya döner).
            _bendBotL = RigImage("BendBotL", "water_bend_bottom", new Vector2(69f, 78f), new Vector2(410f, 164f), false);
            _bendBotR = RigImage("BendBotR", "water_bend_bottom", new Vector2(69f, 78f), new Vector2(410f, 164f), true);
            // 2026-12-07 (kullanıcının çizimi: kapsül yok, boru uçları yukarı kıvrılır): alt dirseğin dikey ucuna kısa dilim ve üst
            // dirsek görselinin flanşı (x 6–102, alttan 58–240) 90° döndürülüp ağız olarak takılır.
            _stubL = RigImage("StubL", "water_vertical", new Vector2(62f, 0f), new Vector2(126f, 14f), true);
            _stubR = RigImage("StubR", "water_vertical", new Vector2(62f, 0f), new Vector2(126f, 14f), false);
            _capL = RigFlange("CapL");
            _capR = RigFlange("CapR");
            _bendTopL.gameObject.SetActive(false); _bendTopR.gameObject.SetActive(false);
            _vertL.gameObject.SetActive(false); _vertR.gameObject.SetActive(false);
            // Vana: merkez (x 374) ve cam ekseni (alttan 191).
            _valve = RigImage("Valve", "water_valve", new Vector2(374f, 191f), new Vector2(748f, 348f), false);
            _valve.sizeDelta = new Vector2(748f, 348f) * ValveK;
            if (_flowKind != DropFlowKind.Water)
            {
                var gem = UiFactory.Image("ValveGem", _rig, Porthole(), Color.white, true);
                gem.raycastTarget = false;
                _valveGem = gem.rectTransform;
                _valveGem.anchorMin = _valveGem.anchorMax = new Vector2(0.5f, 0.5f);
                _valveGem.sizeDelta = new Vector2(166f, 166f) * ValveK;
                var ic = UiFactory.Image("Icon", _valveGem, _flowKind == DropFlowKind.Sand ? SandIcon() : _flowKind == DropFlowKind.Gravel ? GravelIcon() : _flowKind == DropFlowKind.Snow ? SnowIcon() : LavaIcon(), Color.white, true);
                ic.raycastTarget = false;
                ic.preserveAspect = true;
                var irt = ic.rectTransform;
                irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
                irt.sizeDelta = new Vector2(118f, 118f) * ValveK;
                irt.anchoredPosition = Vector2.zero;
            }
            else _valveGem = null;
            // 2026-12-05 (kullanıcı, işaretli görsel: "akış musluğun altında değil kırmızı çerçeveye aldığım ağızdan akmalı"): akan malzeme
            // vananın ağız açıklığını doldurur (görselde ağız ortası x 377, alttan 23; iç genişlik ~88, yükseklik ~24) ve akıntı ağzın
            // içinden başlayıp ön dudağın üstünden tahtadaki akıntıya bağlanır (vananın önünde çizilir).
            _valveMouth = UiFactory.Rect("ValveMouth", _rig);
            _valveMouth.anchorMin = _valveMouth.anchorMax = new Vector2(0.5f, 0.5f);
            _valveMouthImg = _valveMouth.gameObject.AddComponent<Image>();
            _valveMouthImg.sprite = UiArt.Circle;
            _valveMouthImg.raycastTarget = false;
            _valveMouthImg.color = new Color(1f, 1f, 1f, 0f);
            _valveFall = UiFactory.Rect("ValveFall", _rig);
            _valveFall.anchorMin = _valveFall.anchorMax = new Vector2(0.5f, 0.5f);
            _valveFall.pivot = new Vector2(0.5f, 1f);
            _valveFallImg = _valveFall.gameObject.AddComponent<RawImage>();
            _valveFallImg.texture = _flowKind == DropFlowKind.Sand ? SandStream() : _flowKind == DropFlowKind.Gravel ? GravelStream() : _flowKind == DropFlowKind.Lava ? LavaStream() : _flowKind == DropFlowKind.Snow ? SnowStream() : WaterStream();
            _valveFallImg.raycastTarget = false;
            _valveFallImg.color = new Color(1f, 1f, 1f, 0f);

            // Gider: braketin üstü (alttan 627) kuyunun alt kenarına, ağız ortası x 668.
            var d = UiFactory.Image("Drain", _rig, DropArt("water_drain"), Color.white, true);
            d.raycastTarget = false;
            _drainImg = d;
            // Kar bölümünde gider yok (kar tahtada kalır, patlatmayla dağılır).
            if (_flowKind == DropFlowKind.Snow) d.enabled = false;
            _drain = d.rectTransform;
            _drain.anchorMin = _drain.anchorMax = new Vector2(0.5f, 0.5f);
            _drain.pivot = new Vector2(668f / 1336f, 627f / 700f);
            _drain.sizeDelta = new Vector2(1336f, 700f) * DrainK;
            // 2026-12-05 (kullanıcı: "gider vanasının içinden çıkıyormuş gibi", "ekranın en altına kadar aksın gür şekilde"): akıntı
            // giderin önünde, ağzın içindeki çukurdan başlar, ön dudaktan taşıp ekranın altına iner.
            _drainFall = UiFactory.Rect("DrainFall", _rig);
            _drainFall.anchorMin = _drainFall.anchorMax = new Vector2(0.5f, 0.5f);
            _drainFall.pivot = new Vector2(0.5f, 1f);
            _drainFallImg = _drainFall.gameObject.AddComponent<RawImage>();
            _drainFallImg.texture = _flowKind == DropFlowKind.Sand ? SandStream() : _flowKind == DropFlowKind.Gravel ? GravelStream() : _flowKind == DropFlowKind.Lava ? LavaStream() : _flowKind == DropFlowKind.Snow ? SnowStream() : WaterStream();
            _drainFallImg.raycastTarget = false;
            _drainFallImg.color = new Color(1f, 1f, 1f, 0f);
            _rig.gameObject.SetActive(false);
        }

        /// <summary>Boruları kapsül çubuklarına ve kuyunun kenarlarına oturtur (<see cref="PlaceDropLedge"/>'den, her kare).</summary>
        private void LayoutWaterRig(KatKat.Board3D.Board3DBridge br, System.Func<Vector3, Vector2> local)
        {
            if (_rig == null) return;
            _rig.gameObject.SetActive(true);
            var root = (RectTransform)transform;
            void Put(RectTransform rt, Vector2 p) => rt.position = root.TransformPoint(p);

            var top = local(br.WellTopWorld);
            var bottom = local(br.WellBottomWorld);
            float pipeY = top.y + PipeLift;

            // 2026-12-05 (kullanıcı: "boru kıvrımları tahtadan daha geniş olmasın tahtanın genişliği kadar olsun"): dirseğin dış kenarı
            // (eksenden 70 px) kuyunun kenarını geçmez; gerekirse üst dirsek içeri kayar, flanşı mor çubuğun üstüne biner.
            var edgeL = local(br.WellEdgeWorld(true, -1f));
            var edgeR = local(br.WellEdgeWorld(true, 1f));
            // Dirsekler kuyunun iki kenarında (dış kenar kuyuyu geçmez), dikey uçlar kısa dilim ve flanşla yukarıda biter.
            float outer = 70f * RigK, stub = 8f;
            float axL = edgeL.x + outer + 4f, axR = edgeR.x - outer - 4f;
            Put(_bendBotL, new Vector2(axL, pipeY));
            Put(_bendBotR, new Vector2(axR, pipeY));
            float vy0 = pipeY + 86f * RigK - 1f;
            _stubL.sizeDelta = _stubR.sizeDelta = new Vector2(126f * RigK, stub + 2f);
            Put(_stubL, new Vector2(axL, vy0));
            Put(_stubR, new Vector2(axR, vy0));
            Put(_capL, new Vector2(axL, vy0 + stub));
            Put(_capR, new Vector2(axR, vy0 + stub));
            float cx = top.x, valveHalf = 370f * ValveK;
            Put(_valve, new Vector2(cx, pipeY));
            // Vana camının ortası: görselde x 377, alttan 220 (eksen alttan 191).
            if (_valveGem != null) Put(_valveGem, new Vector2(cx + 3f * ValveK, pipeY + 29f * ValveK));
            {
                float my = pipeY - (191f - 23f) * ValveK, mx = cx + 3f * ValveK;
                _valveMouth.sizeDelta = new Vector2(84f, 22f) * ValveK;
                Put(_valveMouth, new Vector2(mx, my));
                // Ağız ortasından vananın altına ve biraz daha aşağıya (tahtadaki akıntının üst ucuyla örtüşür).
                float bottomY = pipeY - 191f * ValveK - 16f;
                _valveFall.sizeDelta = new Vector2(84f * ValveK * (_flowKind == DropFlowKind.Snow ? 1.7f : 1f), Mathf.Max(0f, my - bottomY));
                Put(_valveFall, new Vector2(mx, my));
            }
            float gL = axL + (407f - 69f) * RigK, gR = axR - (407f - 69f) * RigK;
            float wL = cx - valveHalf - gL + 4f;
            _glassL.gameObject.SetActive(wL > 0f);
            _glassR.gameObject.SetActive(wL > 0f);
            if (wL > 0f)
            {
                _glassL.sizeDelta = _glassR.sizeDelta = new Vector2(wL, 170f * RigK);
                Put(_glassL, new Vector2(gL - 2f, pipeY));
                Put(_glassR, new Vector2(gR + 2f, pipeY));
            }
            // Borudaki su: camın başladığı yerden (dirsek bakırının bitişi, x 142) ortaya, dolum oranı kadar.
            float sL = axL + (142f - 69f) * RigK, sR = axR - (142f - 69f) * RigK;
            float h = 84f * RigK;
            _pipeWaterL.sizeDelta = new Vector2(Mathf.Max(0f, (cx - sL) * _pipeFill), h);
            _pipeWaterR.sizeDelta = new Vector2(Mathf.Max(0f, (sR - cx) * _pipeFill), h);
            Put(_pipeWaterL, new Vector2(sL, pipeY));
            Put(_pipeWaterR, new Vector2(sR, pipeY));

            Put(_drain, new Vector2(bottom.x, bottom.y + 2f));
            // Ağzın içindeki çukurun ortası (görselde üstten 425) → tuvalin altı.
            float mouth = bottom.y + 2f - (425f - 73f) * DrainK;
            float floor = root.rect.yMin;
            _drainFall.sizeDelta = new Vector2(430f * DrainK * Mathf.Lerp(0.6f, 1f, _drainA), Mathf.Max(0f, mouth - floor));
            Put(_drainFall, new Vector2(bottom.x, mouth));
        }

        private void TickWaterRig(float dt)
        {
            if (_rig == null) return;
            bool feed = _tankLevel > 0.001f && (_tankPour || _tankUsed);
            _pipeFill = Mathf.MoveTowards(_pipeFill, feed ? 1f : 0f, dt * (feed ? 0.9f : 0.35f));
            float t = Time.unscaledTime;
            _pipeWaterLImg.uvRect = new Rect(-t * 0.9f % 1f, 0f, 3f, 1f);
            _pipeWaterRImg.uvRect = new Rect(t * 0.9f % 1f, 0f, -3f, 1f);
            _drainA = Mathf.MoveTowards(_drainA, _rigDrain ? 1f : 0f, dt * (_rigDrain ? 4f : 1.5f));
            _valveA = Mathf.MoveTowards(_valveA, _tankPour ? 1f : 0f, dt * (_tankPour ? 6f : 2.5f));
            _valveFallImg.color = new Color(1f, 1f, 1f, _valveA);
            _valveFallImg.uvRect = new Rect(0f, t * 2.6f % 1f, 1f, Mathf.Max(0.3f, _valveFall.rect.height / 90f));
            var mc = _flowKind == DropFlowKind.Sand ? new Color(0.93f, 0.76f, 0.47f) : _flowKind == DropFlowKind.Gravel ? new Color(0.55f, 0.5f, 0.45f) : _flowKind == DropFlowKind.Lava ? new Color(1f, 0.62f, 0.15f) : _flowKind == DropFlowKind.Snow ? new Color(0.95f, 0.98f, 1f) : new Color(0.55f, 0.88f, 1f);
            mc.a = _valveA;
            _valveMouthImg.color = mc;
            _drainFallImg.color = new Color(1f, 1f, 1f, _drainA);
            _drainFallImg.uvRect = new Rect(0f, t * 2.6f % 1f, 1f, Mathf.Max(1f, _drainFall.rect.height / 90f));
            // Tahliye sırasında ağız hafifçe parlar.
            float g = 1f + 0.18f * _drainA * (0.6f + 0.4f * Mathf.Sin(t * 6f));
            _drainImg.color = new Color(Mathf.Min(1f, g * 0.95f), Mathf.Min(1f, g), Mathf.Min(1f, g), 1f);
        }

        /// <summary>Borudaki su: dikeyde üstü açık turkuaz, altı koyu; yatayda tekrarlanan hafif akış çizgileri.</summary>
        private static Texture2D PipeWaterTex()
        {
            if (_pipeWaterTex != null) return _pipeWaterTex;
            const int W = 64, H = 16;
            _pipeWaterTex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "PipeWater", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = y / (H - 1f), u = x / (float)W;
                    var c = Color.Lerp(new Color(0.05f, 0.45f, 0.85f), new Color(0.45f, 0.92f, 1f), v);
                    float streak = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(u * Mathf.PI * 2f * 3f + v * 2f), 6f);
                    c = Color.Lerp(c, new Color(0.9f, 1f, 1f), streak * 0.35f);
                    c.a = 0.78f;
                    _pipeWaterTex.SetPixel(x, y, c);
                }
            _pipeWaterTex.Apply(false, true);
            return _pipeWaterTex;
        }
    }
}
