using KatKat.Core;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-05 blok indirme suyu HUD'u (kullanıcı: "blok üretme merkezi su tankı olacak … o bordera da su tanktan gelecek"; "Görev
    /// su tahliyesi olsun"): görev şeridinde kalan su kutusu ve kapsül camında dalgalı su tankı (döküldükçe azalır, baloncuklu). Tanktan
    /// tahtaya giden borular, vana ve alttaki gider <c>HudView.DropWaterRig.cs</c>'de.
    /// </summary>
    public sealed partial class HudView
    {
        private GoalChip _waterChip;
        private GoalState _waterGoal;
        private RectTransform _tank, _tankFill, _tankWave;
        private RawImage _tankWaveImg;
        private readonly RectTransform[] _tankBubbles = new RectTransform[5];
        private float _tankLevel = 1f, _tankShown = 1f;
        private bool _tankPour, _tankUsed;
        private DropFlowKind _flowKind;
        private static Texture2D _waterGrad, _waterWaveTex, _waterStreamTex;

        /// <summary>Su bölümü HUD'unu kurar (<paramref name="goal"/> ≤ 0: kaldırır).</summary>
        /// <summary>Hamle sınırsız ama akış yok (kasalı bölümde kapanan kar): sağ üst hamle sayacı gizli.</summary>
        public void DropHideMoves()
        {
            // 2026-12-08 (kullanıcı: "Sağ üstteki bölüm numarası kayboluyor"): rozet bölüm numarasını gösteriyorsa gizlenmez.
            if (_dropCounter != null) _dropCounter.transform.parent.gameObject.SetActive(_dropLevelNo > 0);
        }

        public void DropWaterShow(int goal, DropFlowKind kind = DropFlowKind.Water)
        {
            _flowKind = kind;
            if (_waterChip != null) { UiFactory.Kill(_waterChip.Root.gameObject); _waterChip = null; }
            if (_tank != null) { Destroy(_tank.gameObject); _tank = null; }
            ClearWaterRig();
            _tankLevel = _tankShown = 1f;
            _tankPour = _tankUsed = false;
            if (_dropStones != null) _dropStones.gameObject.SetActive(true);
            if (_dropChevron != null) _dropChevron.gameObject.SetActive(true);
            // Su bölümünde hamle sınırsız: sağ üstteki hamle sayacı gizli.
            if (_dropCounter != null) _dropCounter.transform.parent.gameObject.SetActive(goal <= 0 || _dropLevelNo > 0);
            if (goal <= 0 || _dropGoals == null || _dropStones == null) return;

            _waterGoal = new GoalState { Type = GoalType.FillWater, Amount = goal, Progress = 0 };
            _waterChip = GoalChip.CreateDrop(_dropGoals, _waterGoal, DropGoalSize);
            if (kind != DropFlowKind.Snow) _waterChip.HideCount();
            if (kind == DropFlowKind.Sand) _waterChip.SetIcon(SandIcon());
            if (kind == DropFlowKind.Gravel) _waterChip.SetIcon(GravelIcon());
            if (kind == DropFlowKind.Lava) _waterChip.SetIcon(LavaIcon());
            if (kind == DropFlowKind.Snow) _waterChip.SetIcon(SnowIcon());
            _waterChip.Root.anchorMin = _waterChip.Root.anchorMax = new Vector2(0.5f, 0.5f);
            _waterChip.Root.pivot = new Vector2(0.5f, 0.5f);
            _waterChip.Root.anchoredPosition = Vector2.zero;

            // Tank: kapsül camının içi, blok taşlarının arkasında. 2026-12-05 (kullanıcı: "cam havuzda su köşeleri keskin çizgi gibi
            // duruyor … cam havuzun kıvrımlarının şeklini alsın tıpkı bir tankın içinde su varmış gibi"): su camın iç biçimiyle
            // maskelenir — üstte kubbe köşeleri, yanlarda cam duvar, altta kaidenin eliptik ön kenarı (kapsül görseli 672 × 178'de
            // ölçüldü: iç alan x 194–478, y 12–166; cam duvarı dışarıda kalır).
            var cap = _dropStones.parent as RectTransform;
            _tank = UiFactory.Rect("WaterTank", cap);
            _tank.anchorMin = new Vector2(TankX0 / 672f, 1f - TankY1 / 178f);
            _tank.anchorMax = new Vector2(TankX1 / 672f, 1f - TankY0 / 178f);
            _tank.offsetMin = _tank.offsetMax = Vector2.zero;
            _tank.SetSiblingIndex(_dropStones.GetSiblingIndex());
            var maskImg = _tank.gameObject.AddComponent<Image>();
            maskImg.sprite = TankShape();
            maskImg.raycastTarget = false;
            var mask = _tank.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;
            _tankFill = UiFactory.Rect("Fill", _tank);
            _tankFill.anchorMin = new Vector2(0f, 0f);
            _tankFill.anchorMax = new Vector2(1f, 0f);
            _tankFill.pivot = new Vector2(0.5f, 0f);
            var body = UiFactory.Rect("Body", _tankFill);
            UiFactory.Stretch(body);
            var bodyImg = body.gameObject.AddComponent<RawImage>();
            bodyImg.texture = kind == DropFlowKind.Sand ? SandGradient() : kind == DropFlowKind.Gravel ? GravelBody() : kind == DropFlowKind.Lava ? LavaBody() : kind == DropFlowKind.Snow ? SnowBody() : WaterGradient();
            bodyImg.raycastTarget = false;
            _tankWave = UiFactory.Rect("Wave", _tankFill);
            _tankWave.anchorMin = new Vector2(0f, 1f);
            _tankWave.anchorMax = new Vector2(1f, 1f);
            _tankWave.pivot = new Vector2(0.5f, 0f);
            _tankWave.sizeDelta = new Vector2(0f, 16f);
            _tankWave.anchoredPosition = new Vector2(0f, -6f);
            _tankWaveImg = _tankWave.gameObject.AddComponent<RawImage>();
            _tankWaveImg.texture = kind == DropFlowKind.Sand ? SandTop() : kind == DropFlowKind.Gravel ? GravelTop() : kind == DropFlowKind.Lava ? LavaTop() : kind == DropFlowKind.Snow ? SnowTop() : WaterWave();
            _tankWaveImg.raycastTarget = false;
            for (int i = 0; i < _tankBubbles.Length; i++)
            {
                var b = UiFactory.Image("Bubble" + i, _tankFill, UiArt.Circle, new Color(0.9f, 0.98f, 1f, 0.55f));
                b.raycastTarget = false;
                var rt = b.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.1f + 0.2f * i, 0f);
                rt.sizeDelta = Vector2.one * (7f + 3f * (i % 3));
                _tankBubbles[i] = rt;
            }

            BuildWaterRig();
            SizeTank();
        }

        /// <summary>Kalan görev, tank doluluğu (0–1) ve dökülüyor mu.</summary>
        public void SetDropWater(int left, float tank01, bool pouring, bool instant, bool draining = false)
        {
            _rigDrain = draining;
            if (_waterChip == null) return;
            int progress = _waterGoal.Amount - left;
            if (progress != _waterChip.Shown || instant) _waterChip.Set(progress, !instant && progress > _waterChip.Shown);
            _tankLevel = Mathf.Clamp01(tank01);
            if (instant) _tankShown = _tankLevel;
            _tankPour = pouring;
            if (pouring || tank01 < 0.999f) _tankUsed = true;
        }

        private void SizeTank()
        {
            if (_tank == null) return;
            float h = _tank.rect.height;
            _tankFill.sizeDelta = new Vector2(0f, Mathf.Max(0f, h * _tankShown));
            _tankFill.anchoredPosition = Vector2.zero;
            _tankWave.gameObject.SetActive(_tankShown > 0.01f);
        }

        /// <summary>HudView.Update'ten: dalga kayar, baloncuklar yükselir, akıntı yumuşakça açılıp kapanır.</summary>
        private void TickDropWater(float dt)
        {
            if (_waterChip == null || _tank == null) return;
            _waterChip.Tick(dt);
            // Kar bölümü: donma kutusu görev kutularıyla tek sıra, ortalı (en sağda).
            if (_flowKind == DropFlowKind.Snow)
            {
                int n = 0;
                foreach (var c in _chips) if (c != null && c.Root != null && c.Root.parent == _dropGoals) n++;
                int k = 0, all = n + 1;
                float step = DropGoalSize + DropGoalGap;
                foreach (var c in _chips)
                    if (c != null && c.Root != null && c.Root.parent == _dropGoals)
                        c.Root.anchoredPosition = new Vector2((k++ - (all - 1) * 0.5f) * step, 0f);
                _waterChip.Root.anchoredPosition = new Vector2((n - (all - 1) * 0.5f) * step, 0f);
            }
            _tankShown = Mathf.MoveTowards(_tankShown, _tankLevel, dt * 0.6f);
            SizeTank();
            float t = Time.unscaledTime;
            _tankWaveImg.uvRect = new Rect(_flowKind == DropFlowKind.Sand || _flowKind == DropFlowKind.Gravel || _flowKind == DropFlowKind.Snow ? 0f : _flowKind == DropFlowKind.Lava ? t * 0.08f % 1f : t * 0.35f % 1f, 0f, 2f, 1f);
            float fh = _tankFill.rect.height;
            for (int i = 0; i < _tankBubbles.Length; i++)
            {
                float u = (t * (0.22f + 0.07f * i) + i * 0.37f) % 1f;
                _tankBubbles[i].anchoredPosition = new Vector2(Mathf.Sin(t * 2f + i) * 5f, u * Mathf.Max(0f, fh - 10f));
                _tankBubbles[i].gameObject.SetActive(fh > 14f && _flowKind == DropFlowKind.Water);
            }
            if (_dropStones != null) _dropStones.gameObject.SetActive(!_tankUsed);
            if (_dropChevron != null) _dropChevron.gameObject.SetActive(false);
            TickWaterRig(dt);
        }

        private const float TankX0 = 194f, TankX1 = 478f, TankY0 = 12f, TankY1 = 166f;
        private static Sprite _tankShape;

        /// <summary>Camın iç biçimi (kapsül görseli pikselinde): kubbe köşeleri elips (yarıçap 72 × 70), altta kaidenin ön kenarı
        /// (yanlarda y 148, ortada 166).</summary>
        private static bool InTank(float x, float y)
        {
            if (x < TankX0 || x > TankX1 || y < TankY0) return false;
            const float cy = 82f, rx = 72f, ry = 70f, cl = TankX0 + rx, cr = TankX1 - rx;
            if (y < cy && (x < cl || x > cr))
            {
                float dx = (x < cl ? x - cl : x - cr) / rx, dy = (y - cy) / ry;
                if (dx * dx + dy * dy > 1f) return false;
            }
            float u = (x - 336f) / 142f;
            float bottom = 148f + 18f * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u));
            return y <= bottom;
        }

        private static Sprite TankShape()
        {
            if (_tankShape != null) return _tankShape;
            int w = Mathf.RoundToInt(TankX1 - TankX0), h = Mathf.RoundToInt(TankY1 - TankY0);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "TankShape", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    int n = 0;
                    for (int s = 0; s < 4; s++)
                        if (InTank(TankX0 + i + 0.25f + 0.5f * (s & 1), TankY1 - (j + 0.25f + 0.5f * (s >> 1)))) n++;
                    px[j * w + i] = new Color32(255, 255, 255, (byte)(n * 255 / 4));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _tankShape = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            _tankShape.hideFlags = HideFlags.DontSave;
            return _tankShape;
        }

        /// <summary>Tank suyu: üstte açık turkuaz, dipte derin mavi.</summary>
        private static Texture2D WaterGradient()
        {
            if (_waterGrad != null) return _waterGrad;
            const int H = 64;
            _waterGrad = new Texture2D(1, H, TextureFormat.RGBA32, false) { name = "TankWater", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < H; y++)
            {
                float k = y / (H - 1f);
                var c = Color.Lerp(new Color(0.12f, 0.42f, 0.86f, 0.92f), new Color(0.36f, 0.8f, 1f, 0.85f), k);
                _waterGrad.SetPixel(0, y, c);
            }
            _waterGrad.Apply(false, true);
            return _waterGrad;
        }

        /// <summary>Tank yüzeyi: yatayda tekrarlanan yumuşak dalga sırtı, parlak çizgili.</summary>
        private static Texture2D WaterWave()
        {
            if (_waterWaveTex != null) return _waterWaveTex;
            const int W = 128, H = 32;
            _waterWaveTex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "TankWave", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            var top = new Color(0.36f, 0.8f, 1f, 0.85f);
            for (int x = 0; x < W; x++)
            {
                float a = x / (float)W * Mathf.PI * 2f;
                float crest = H * (0.55f + 0.18f * Mathf.Sin(a * 2f) + 0.08f * Mathf.Sin(a * 5f + 1f));
                for (int y = 0; y < H; y++)
                {
                    float d = crest - y;
                    Color c;
                    if (d < -1f) c = Color.clear;
                    else if (d < 3f) c = Color.Lerp(new Color(0.95f, 1f, 1f, 1f), top, Mathf.Clamp01(d / 3f));
                    else c = top;
                    if (d >= -1f && d < 0f) c.a *= 1f + d;
                    _waterWaveTex.SetPixel(x, y, c);
                }
            }
            _waterWaveTex.Apply(false, true);
            return _waterWaveTex;
        }

        /// <summary>Akıntı: kenarları yumuşak, boyuna açık çizgili dikey su (dikeyde tekrarlanır).</summary>
        private static Texture2D WaterStream()
        {
            if (_waterStreamTex != null) return _waterStreamTex;
            const int W = 32, H = 64;
            _waterStreamTex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "TankStream", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W;
                    float side = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.3f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / 0.3f));
                    float streak = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(u * 21f), 3f);
                    float band = 0.5f + 0.5f * Mathf.Sin(y / (float)H * Mathf.PI * 4f);
                    float lines = streak * 0.45f + band * band * 0.25f;
                    var c = Color.Lerp(new Color(0.42f, 0.8f, 1f), new Color(0.93f, 0.99f, 1f), lines);
                    c.a = side * (0.72f + lines * 0.25f);
                    _waterStreamTex.SetPixel(x, y, c);
                }
            _waterStreamTex.Apply(false, true);
            return _waterStreamTex;
        }
    }
}
