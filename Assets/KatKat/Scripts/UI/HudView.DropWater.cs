using KatKat.Core;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-05 blok indirme suyu HUD'u (kullanıcı: "blok üretme merkezi su tankı olacak … o bordera da su tanktan gelecek"; "Görev
    /// su tahliyesi olsun"): görev şeridinde kalan su kutusu, kapsül camında dalgalı su tankı (döküldükçe azalır, baloncuklu) ve
    /// dökülürken kapsülden tahtanın üst kenarına inen su akıntısı (ok yerine).
    /// </summary>
    public sealed partial class HudView
    {
        private GoalChip _waterChip;
        private GoalState _waterGoal;
        private RectTransform _tank, _tankFill, _tankWave, _tankStream;
        private RawImage _tankWaveImg, _tankStreamImg;
        private readonly RectTransform[] _tankBubbles = new RectTransform[5];
        private float _tankLevel = 1f, _tankShown = 1f, _streamA;
        private bool _tankPour, _tankUsed;
        private static Texture2D _waterGrad, _waterWaveTex, _waterStreamTex;

        /// <summary>Su bölümü HUD'unu kurar (<paramref name="goal"/> ≤ 0: kaldırır).</summary>
        public void DropWaterShow(int goal)
        {
            if (_waterChip != null) { UiFactory.Kill(_waterChip.Root.gameObject); _waterChip = null; }
            if (_tank != null) { Destroy(_tank.gameObject); _tank = null; }
            if (_tankStream != null) { Destroy(_tankStream.gameObject); _tankStream = null; }
            _tankLevel = _tankShown = 1f;
            _tankPour = _tankUsed = false;
            _streamA = 0f;
            if (_dropStones != null) _dropStones.gameObject.SetActive(true);
            if (_dropChevron != null) _dropChevron.gameObject.SetActive(true);
            if (goal <= 0 || _dropGoals == null || _dropStones == null) return;

            _waterGoal = new GoalState { Type = GoalType.FillWater, Amount = goal, Progress = 0 };
            _waterChip = GoalChip.CreateDrop(_dropGoals, _waterGoal, DropGoalSize);
            _waterChip.Root.anchorMin = _waterChip.Root.anchorMax = new Vector2(0.5f, 0.5f);
            _waterChip.Root.pivot = new Vector2(0.5f, 0.5f);
            _waterChip.Root.anchoredPosition = Vector2.zero;

            // Tank: kapsül camının içi (sıradaki blok penceresiyle aynı yer), blok taşlarının arkasında.
            var cap = _dropStones.parent as RectTransform;
            _tank = UiFactory.Rect("WaterTank", cap);
            _tank.anchorMin = _tank.anchorMax = _dropStones.anchorMin;
            _tank.pivot = new Vector2(0.5f, 0.5f);
            _tank.anchoredPosition = _dropStones.anchoredPosition;
            _tank.sizeDelta = _dropStones.sizeDelta + new Vector2(14f, 8f);
            _tank.SetSiblingIndex(_dropStones.GetSiblingIndex());
            var mask = _tank.gameObject.AddComponent<RectMask2D>();
            mask.softness = new Vector2Int(10, 6);
            _tankFill = UiFactory.Rect("Fill", _tank);
            _tankFill.anchorMin = new Vector2(0f, 0f);
            _tankFill.anchorMax = new Vector2(1f, 0f);
            _tankFill.pivot = new Vector2(0.5f, 0f);
            var body = UiFactory.Rect("Body", _tankFill);
            UiFactory.Stretch(body);
            var bodyImg = body.gameObject.AddComponent<RawImage>();
            bodyImg.texture = WaterGradient();
            bodyImg.raycastTarget = false;
            _tankWave = UiFactory.Rect("Wave", _tankFill);
            _tankWave.anchorMin = new Vector2(0f, 1f);
            _tankWave.anchorMax = new Vector2(1f, 1f);
            _tankWave.pivot = new Vector2(0.5f, 0f);
            _tankWave.sizeDelta = new Vector2(0f, 16f);
            _tankWave.anchoredPosition = new Vector2(0f, -6f);
            _tankWaveImg = _tankWave.gameObject.AddComponent<RawImage>();
            _tankWaveImg.texture = WaterWave();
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

            // Akıntı: kapsülden tahtanın üst kenarına (çift okun yerinde).
            var chev = _dropChevron.parent as RectTransform;
            _tankStream = UiFactory.Rect("WaterStream", chev.parent);
            _tankStream.anchorMin = _tankStream.anchorMax = chev.anchorMin;
            _tankStream.pivot = new Vector2(0.5f, 1f);
            _tankStream.anchoredPosition = chev.anchoredPosition + new Vector2(0f, 14f);
            // Akıntı borunun ortasında biter (tahtaya inmez; su tahtaya yalnız borudan dökülür).
            _tankStream.sizeDelta = new Vector2(64f, Mathf.Max(24f, chev.sizeDelta.y - 44f));
            _tankStreamImg = _tankStream.gameObject.AddComponent<RawImage>();
            _tankStreamImg.texture = WaterStream();
            _tankStreamImg.raycastTarget = false;
            _tankStreamImg.color = new Color(1f, 1f, 1f, 0f);
            SizeTank();
        }

        /// <summary>Kalan görev, tank doluluğu (0–1) ve dökülüyor mu.</summary>
        public void SetDropWater(int left, float tank01, bool pouring, bool instant)
        {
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
            _tankShown = Mathf.MoveTowards(_tankShown, _tankLevel, dt * 0.6f);
            SizeTank();
            float t = Time.unscaledTime;
            _tankWaveImg.uvRect = new Rect(t * 0.35f % 1f, 0f, 2f, 1f);
            float fh = _tankFill.rect.height;
            for (int i = 0; i < _tankBubbles.Length; i++)
            {
                float u = (t * (0.22f + 0.07f * i) + i * 0.37f) % 1f;
                _tankBubbles[i].anchoredPosition = new Vector2(Mathf.Sin(t * 2f + i) * 5f, u * Mathf.Max(0f, fh - 10f));
                _tankBubbles[i].gameObject.SetActive(fh > 14f);
            }
            if (_dropStones != null) _dropStones.gameObject.SetActive(!_tankUsed);
            if (_dropChevron != null) _dropChevron.gameObject.SetActive(!_tankUsed);
            _streamA = Mathf.MoveTowards(_streamA, _tankPour ? 1f : 0f, dt * (_tankPour ? 5f : 2f));
            _tankStreamImg.color = new Color(1f, 1f, 1f, _streamA);
            _tankStreamImg.uvRect = new Rect(0f, -t * 1.8f % 1f, 1f, 1f);
            float sw = Mathf.Lerp(20f, 64f, _streamA);
            _tankStream.sizeDelta = new Vector2(sw, _tankStream.sizeDelta.y);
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
