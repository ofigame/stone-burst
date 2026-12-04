using System.Collections.Generic;
using UnityEngine;

namespace KatKat.View
{
    public sealed partial class BoardView
    {
        private SpriteRenderer _digTray, _digTrayShadow;
        private readonly List<SpriteRenderer> _digPockets = new List<SpriteRenderer>();
        private static Sprite _sandTraySprite, _sandPocketSprite, _sandShadowSprite;

        private void LayoutDigTray(Vector2 center, float gridWidth, float gridHeight)
        {
            if (!_digFloor)
            {
                if (_digTray != null) _digTray.gameObject.SetActive(false);
                return;
            }

            if (_digTray == null)
            {
                _sandTraySprite ??= BakeSandSurface(false, false);
                _sandPocketSprite ??= BakeSandSurface(true, false);
                _sandShadowSprite ??= BakeSandSurface(false, true);
                _digTray = CreateDigSurface("SandTray", _sandTraySprite, 1, transform);
                _digTrayShadow = CreateDigSurface("SandTrayShadow", _sandShadowSprite, 0, _digTray.transform);
            }
            _digTray.gameObject.SetActive(true);
            var size = new Vector2(gridWidth + _pitch * 0.36f, gridHeight + _pitch * 0.37f);
            _digTray.transform.localPosition = center;
            _digTray.transform.localScale = new Vector3(size.x, size.y, 1f);
            _digTrayShadow.transform.localPosition = new Vector3(0.009f, -0.018f, 0f);
            _digTrayShadow.transform.localScale = new Vector3(1.07f, 1.10f, 1f);

            int count = _width * _height;
            while (_digPockets.Count < count)
                _digPockets.Add(CreateDigSurface("SandPocket", _sandPocketSprite, 2, _digTray.transform));
            for (int i = 0; i < _digPockets.Count; i++)
            {
                bool visible = i < count && _inShape[i];
                var pocket = _digPockets[i];
                pocket.gameObject.SetActive(visible);
                if (!visible) continue;
                var point = CellCenter(i % _width, i / _width);
                pocket.transform.localPosition = new Vector3((point.x - center.x) / size.x, (point.y - center.y - _pitch * 0.09f) / size.y, 0f);
                pocket.transform.localScale = new Vector3(_colPitch * 0.97f / size.x, _rowPitch * 0.95f / size.y, 1f);
            }
        }

        private static SpriteRenderer CreateDigSurface(string name, Sprite sprite, int order, Transform parent)
        {
            var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(parent, false);
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            return renderer;
        }

        private static Sprite BakeSandSurface(bool pocket, bool shadow)
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[size * size];
            var sand = new Color(0.70f, 0.42f, 0.23f);
            float radius = pocket ? 0.17f : 0.065f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var uv = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    var q = new Vector2(Mathf.Abs(uv.x - 0.5f), Mathf.Abs(uv.y - 0.5f)) - Vector2.one * (0.49f - radius);
                    float inset = radius - new Vector2(Mathf.Max(0f, q.x), Mathf.Max(0f, q.y)).magnitude - Mathf.Min(0f, Mathf.Max(q.x, q.y));
                    var color = sand;
                    if (shadow)
                    {
                        color = new Color(0.25f, 0.11f, 0.04f, 0.44f * Mathf.SmoothStep(0f, 1f, inset / 0.065f));
                    }
                    else
                    {
                        float bevel = 1f - Mathf.Clamp01(inset / (pocket ? 0.08f : 0.025f));
                        float light = 0.82f + 0.23f * uv.y;
                        float rimTone = pocket ? 0.73f : 0.53f + 0.70f * uv.y;
                        color *= Mathf.Lerp(light, rimTone, bevel);
                        color.a = Mathf.Clamp01(inset * size);
                    }
                    pixels[y * size + x] = color;
                }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
        }
    }
}
