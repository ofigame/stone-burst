using System;
using System.Collections.Generic;
using UnityEngine;
using KatKat.View;
using UnityEngine.Rendering;
using K = KatKat.UI.RunItemKind;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-02 şerit koşusu görünümü (kullanıcı: "çevrenin tasarımı fazla yapay ve basit. daha gerçekçi renkler yansımalar
    /// olmalı. karakterde çok ışıksız kalmış … rampalarda derinlik yok"). Gökyüzü kubbesi, sis, üç tonlu ortam ışığı, yumuşak
    /// gölge, ortam yansıması (gökten küp harita), yordamsal döşenebilir dokular (çimen, toprak, tahta, kaya, katman, yaprak, su)
    /// ve normal haritaları, doğal kaya ve ağaç biçimleri, uzak tepe ve dağ halkası, hacimli rampalar, karaktere ayrı dolgu ışığı.
    /// Her şey koşu bitince eski haline döner.
    /// </summary>
    public sealed partial class LaneRun
    {
        /// <summary>Koşucunun katmanı: dolgu ışığı yalnız onu aydınlatır.</summary>
        public const int CharLayer = 29;

        private enum Tx { None, Grass, Dirt, Wood, Rock, Soil, Leaf, Water, Metal, Stone, Brick, Sand, Moon, Paving, Cloud }

        private const int TexSize = 128;
        private static readonly Dictionary<Tx, Texture2D> s_alb = new Dictionary<Tx, Texture2D>();
        private static readonly Dictionary<Tx, Texture2D> s_nrm = new Dictionary<Tx, Texture2D>();
        private static Mesh s_rock, s_blob, s_cone;
        private readonly Dictionary<string, Material> _tmats = new Dictionary<string, Material>();
        private Material _nrmBase, _emitBase, _sky, _water;
        private RenderTexture _refl;
        private Light _fill;
        private Color _haze;

        // Kaydedilen görüntü ayarları.
        private Material _sky0; private Light _sun0;
        private Color _ambSky0, _ambEq0, _ambGr0; private float _ambI0, _reflI0;
        private DefaultReflectionMode _reflM0; private Texture _reflT0;
        private ShadowQuality _shQ0; private float _shD0; private ShadowResolution _shR0; private int _shC0;

        // ---- Ortam --------------------------------------------------------------------------------

        private void SetupLook()
        {
            _sky0 = RenderSettings.skybox; _sun0 = RenderSettings.sun;
            _ambSky0 = RenderSettings.ambientSkyColor; _ambEq0 = RenderSettings.ambientEquatorColor; _ambGr0 = RenderSettings.ambientGroundColor;
            _ambI0 = RenderSettings.ambientIntensity; _reflI0 = RenderSettings.reflectionIntensity;
            _reflM0 = RenderSettings.defaultReflectionMode; _reflT0 = RenderSettings.customReflectionTexture;
            _shQ0 = QualitySettings.shadows; _shD0 = QualitySettings.shadowDistance; _shR0 = QualitySettings.shadowResolution; _shC0 = QualitySettings.shadowCascades;

            var p = _pal; var w = _w;
            _haze = w.Haze;

            Material sky = null;
            if (w.Sky == SkyKind.Space) sky = SpaceSky(w);
            else
            {
                // Gök: sahnenin varsayılan yordamsal göğü kopyalanır (aynı gölgelendirici varyantı derlemede zaten var).
                var src = RenderSettings.skybox;
                if (src != null && src.shader != null && src.shader.name == "Skybox/Procedural") sky = new Material(src);
                else
                {
                    var sh = Shader.Find("Skybox/Procedural");
                    if (sh != null) sky = new Material(sh);
                }
                if (sky != null)
                {
                    sky.hideFlags = HideFlags.DontSave;
                    if (sky.HasProperty("_SkyTint")) sky.SetColor("_SkyTint", w.SkyTint);
                    if (sky.HasProperty("_GroundColor")) sky.SetColor("_GroundColor", w.SkyGround);
                    if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", w.Atmos);
                    if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", w.Exposure);
                    if (sky.HasProperty("_SunSize")) sky.SetFloat("_SunSize", 0.035f);
                    if (sky.HasProperty("_SunSizeConvergence")) sky.SetFloat("_SunSizeConvergence", 6f);
                    _owned.Add(sky);
                }
            }
            if (sky != null)
            {
                _sky = sky;
                RenderSettings.skybox = sky;
                _cam.clearFlags = CameraClearFlags.Skybox;
            }
            _cam.backgroundColor = _haze;
            _cam.cullingMask = (1 << Layer) | (1 << CharLayer);

            RenderSettings.fogColor = _haze;
            RenderSettings.fogStartDistance = w.Sky == SkyKind.Space ? 70f : 40f;
            RenderSettings.fogEndDistance = w.Sky == SkyKind.Space ? 340f : 290f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = w.AmbSky;
            RenderSettings.ambientEquatorColor = w.AmbEq;
            RenderSettings.ambientGroundColor = w.AmbGr;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.sun = _light;

            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowDistance = 42f;
            QualitySettings.shadowResolution = ShadowResolution.High;
            QualitySettings.shadowCascades = 2;

            _light.intensity = w.SunI;
            _light.color = w.Sun;
            _light.shadows = LightShadows.Soft;
            _light.shadowStrength = w.ShadowStr;
            _light.shadowBias = 0.05f;
            _light.shadowNormalBias = 0.35f;
            _light.cullingMask = (1 << Layer) | (1 << CharLayer);

            // Karaktere arkadan-yukarıdan dolgu ışığı (yalnız karakter katmanı).
            var fg = new GameObject("CharFill");
            fg.transform.SetParent(_runner, false);
            fg.transform.localPosition = new Vector3(0.9f, 2.6f, -2.4f);
            _fill = fg.AddComponent<Light>();
            _fill.type = LightType.Point;
            _fill.range = 6.5f;
            _fill.intensity = 1.35f;
            _fill.color = new Color(1f, 0.97f, 0.92f);
            _fill.shadows = LightShadows.None;
            _fill.cullingMask = 1 << CharLayer;
            _fill.renderMode = LightRenderMode.ForcePixel;
        }

        private void RestoreLook()
        {
            RenderSettings.skybox = _sky0; RenderSettings.sun = _sun0;
            RenderSettings.ambientSkyColor = _ambSky0; RenderSettings.ambientEquatorColor = _ambEq0; RenderSettings.ambientGroundColor = _ambGr0;
            RenderSettings.ambientIntensity = _ambI0; RenderSettings.reflectionIntensity = _reflI0;
            RenderSettings.defaultReflectionMode = _reflM0; RenderSettings.customReflectionTexture = _reflT0;
            QualitySettings.shadows = _shQ0; QualitySettings.shadowDistance = _shD0; QualitySettings.shadowResolution = _shR0; QualitySettings.shadowCascades = _shC0;
        }

        /// <summary>Gök ve uzak çevre küp haritaya bir kez çizilir; parlak yüzeyler (su, taş, metal) bunu yansıtır.</summary>
        private void BakeReflection()
        {
            var go = new GameObject("ReflCam");
            go.transform.SetParent(_world, false);
            go.transform.localPosition = _track.Point(_track.Length * 0.5f, 0f, 3f);
            var c = go.AddComponent<Camera>();
            c.enabled = false;
            c.cullingMask = 1 << Layer;
            c.clearFlags = _sky != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            c.backgroundColor = _haze;
            c.nearClipPlane = 0.5f;
            c.farClipPlane = 700f;
            try
            {
                _refl = new RenderTexture(128, 128, 16, RenderTextureFormat.ARGB32)
                {
                    dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = true, hideFlags = HideFlags.DontSave,
                };
                _refl.Create();
                c.RenderToCubemap(_refl, 63);
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = _refl;
                RenderSettings.reflectionIntensity = 1f;
                _owned.Add(_refl);
            }
            catch (Exception e) { Debug.LogWarning("[KatKat] koşu yansıması: " + e.Message); }
            Kill(go);
        }

        // ---- Malzemeler ------------------------------------------------------------------------------

        /// <summary>Dokulu, normal haritalı malzeme (renk dokuyla çarpılır).</summary>
        private Material MatT(Color c, Tx t, float gloss, float metal = 0f, float tile = 1f)
        {
            string key = ColorUtility.ToHtmlStringRGB(c) + t + gloss.ToString("0.00") + metal.ToString("0.00") + tile.ToString("0.0");
            if (_tmats.TryGetValue(key, out var m)) return m;
            if (_nrmBase == null)
            {
                var r = Res.Load<Material>("LaneRun/run_nrm");
                _nrmBase = r != null ? r : _base;
            }
            m = new Material(_nrmBase) { hideFlags = HideFlags.DontSave };
            m.color = c;
            m.mainTexture = Alb(t);
            m.mainTextureScale = new Vector2(tile, tile);
            if (m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", Nrm(t));
                m.SetFloat("_BumpScale", t == Tx.Water ? 0.9f : 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            m.DisableKeyword("_EMISSION");
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            _tmats[key] = m;
            _owned.Add(m);
            return m;
        }

        /// <summary>Işıldayan malzeme (kristal, fener, neon kenar). Varyant Resources/LaneRun/run_emit ile derlemede.</summary>
        private Material MatE(Color c, Color emit, float gloss)
        {
            string key = "e" + ColorUtility.ToHtmlStringRGB(c) + ColorUtility.ToHtmlStringRGB(emit) + gloss.ToString("0.00");
            if (_tmats.TryGetValue(key, out var m)) return m;
            if (_emitBase == null)
            {
                var r = Res.Load<Material>("LaneRun/run_emit");
                _emitBase = r != null ? r : _base;
            }
            m = new Material(_emitBase) { hideFlags = HideFlags.DontSave };
            m.mainTexture = null;
            m.color = c;
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emit);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.1f);
            _tmats[key] = m;
            _owned.Add(m);
            return m;
        }

        /// <summary>Dokusuz, ayarlı parlaklıkta malzeme.</summary>
        private Material MatG(Color c, float gloss, float metal = 0f)
        {
            string key = "g" + ColorUtility.ToHtmlStringRGB(c) + gloss.ToString("0.00") + metal.ToString("0.00");
            if (_tmats.TryGetValue(key, out var m)) return m;
            m = new Material(_base) { hideFlags = HideFlags.DontSave };
            m.mainTexture = null;
            m.color = c;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            _tmats[key] = m;
            _owned.Add(m);
            return m;
        }

        /// <summary>İlkel nesnenin adına göre yüzeyi: tahta, kaya, yaprak, parlak taş, buz, metal.</summary>
        private Material SurfMat(string n, Color c)
        {
            switch (n)
            {
                case "Plank": case "Edge": case "Beam": case "Pile": case "Splinter":
                    return MatT(c, _w.Bridge, _w.Bridge == Tx.Metal ? 0.55f : 0.16f, _w.Bridge == Tx.Metal ? 0.45f : 0f);
                case "Post": case "Rail":
                    return MatT(c, _w.Bridge == Tx.Metal ? Tx.Metal : Tx.Wood, _w.Bridge == Tx.Metal ? 0.55f : 0.16f, _w.Bridge == Tx.Metal ? 0.45f : 0f);
                case "Crate": case "Band": case "BandV": case "Log": case "Trunk": case "Branch": case "Palm": case "Door":
                    return MatT(c, Tx.Wood, 0.16f);
                case "Container": case "Pipe": return MatT(c, Tx.Metal, 0.6f, 0.5f);
                case "Puff": return MatT(c, Tx.Cloud, 0.02f, 0f, 1f);
                case "CloudSea": return MatT(c, Tx.Cloud, 0.02f, 0f, 160f);
                case "Flower": return MatG(c, 0.3f);
                case "LampPole": return MatG(c, 0.5f, 0.6f);
                case "LampGlow": return MatE(c, new Color(1f, 0.78f, 0.4f), 0.6f);
                case "Neon": return MatE(c, c * 0.9f, 0.6f);
                case "Rock": case "Rock2": case "Boulder": case "Boulder2": case "FallCliff": case "Wall": case "Brick":
                    return MatT(c, Tx.Rock, 0.2f);
                case "Pillar": case "Top": case "Column": case "Base": case "Capital": case "ArchPost": case "ArchBeam": case "GatePost": case "GateTop":
                    return MatT(c, Tx.Stone, 0.24f);
                case "Crown": case "Crown2": case "Leaves": case "Leaves2": case "Bush": case "Moss": case "Vine": case "Frond": case "Pine":
                case "Cactus": case "Arm": case "FallTop":
                    return MatT(c, Tx.Leaf, 0.1f);
                case "Stone": case "MoverStone": return MatG(c, 0.68f, 0.05f);
                case "Cap": return MatG(c, 0.75f);
                case "Ice": case "IceCap": return MatG(c, 0.92f, 0.1f);
                case "Fall": return MatT(c, Tx.Water, 0.9f, 0f, 3f);
                case "Water": return WaterMat();
                case "Coin": return MatG(c, 0.8f, 0.35f);
                case "Rim": return MatG(c, 0.82f, 0.85f);
                case "RampRail": case "RampLip": case "RampBrace": return MatT(c, Tx.Metal, 0.72f, 0.7f);
                case "Cloud": case "Foam": return MatG(c, 0f);
                case "Stem": return MatG(c, 0.3f);
            }
            return Mat(c);
        }

        private Material WaterMat()
        {
            if (_water != null) return _water;
            _water = MatT(Color.Lerp(_pal.Water, new Color(0.1f, 0.3f, 0.36f), 0.45f), Tx.Water, 0.95f, 0.1f, 260f);
            return _water;
        }

        private void TickLook()
        {
            if (_water != null)
            {
                var o = new Vector2(_clock * 0.011f, _clock * 0.007f);
                _water.mainTextureOffset = o;
            }
            // Güneş kameranın arkasından-yandan: karakter ve rampaların yanları gölgeli, yüzleri aydınlık; gölge ileri düşer.
            if (_light != null && _cam != null)
                _light.transform.rotation = Quaternion.Euler(43f, _cam.transform.eulerAngles.y + 38f, 0f);
        }

        // ---- Yordamsal dokular -------------------------------------------------------------------------

        private static Texture2D Alb(Tx t) { if (!s_alb.ContainsKey(t)) Gen(t); return s_alb[t]; }
        private static Texture2D Nrm(Tx t) { if (!s_nrm.ContainsKey(t)) Gen(t); return s_nrm[t]; }

        private static int Mod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }

        private static float H01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>Döşenebilir değer gürültüsü (px, py periyotlu).</summary>
        private static float VN(float x, float y, int px, int py, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int xa = Mod(x0, px), xb = Mod(x0 + 1, px), ya = Mod(y0, py), yb = Mod(y0 + 1, py);
            return Mathf.Lerp(Mathf.Lerp(H01(xa, ya, seed), H01(xb, ya, seed), fx), Mathf.Lerp(H01(xa, yb, seed), H01(xb, yb, seed), fx), fy);
        }

        private static float Fbm(float u, float v, int fx, int fy, int oct, int seed)
        {
            float s = 0f, a = 0.5f, n = 0f;
            for (int o = 0; o < oct; o++)
            {
                int px = fx << o, py = fy << o;
                s += a * VN(u * px, v * py, px, py, seed + o * 17);
                n += a; a *= 0.5f;
            }
            return s / n;
        }

        /// <summary>Hücre içi rastgele daireler (çakıl, budak): 0..1 tümsek ve hücre kimliği.</summary>
        private static float Pebbles(float u, float v, int cells, int seed, float rMin, float rMax, out float id)
        {
            float best = 0f; id = 0f;
            float x = u * cells, y = v * cells;
            int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int gx = cx + i, gy = cy + j;
                    int wx = Mod(gx, cells), wy = Mod(gy, cells);
                    float px = gx + H01(wx, wy, seed), py = gy + H01(wx, wy, seed + 1);
                    float r = Mathf.Lerp(rMin, rMax, H01(wx, wy, seed + 2));
                    float dx = (x - px) / 1.2f, dy = y - py;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                    if (d < 1f)
                    {
                        float b = Mathf.Sqrt(1f - d * d);
                        if (b > best) { best = b; id = H01(wx, wy, seed + 3); }
                    }
                }
            return best;
        }

        private static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        private static void Gen(Tx t)
        {
            int n = TexSize;
            var h = new float[n * n];
            var col = new Color[n * n];
            float strength = 2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float hh = 0f; Color c = Color.white;
                    switch (t)
                    {
                        case Tx.Grass:
                        {
                            float big = Fbm(u, v, 3, 3, 4, 11), fine = Fbm(u, v, 32, 32, 2, 12), dry = Smooth(0.56f, 0.78f, Fbm(u, v, 2, 2, 3, 13));
                            hh = big * 0.35f + fine * 0.65f;
                            float l = 0.74f + 0.2f * fine + 0.14f * (big - 0.5f);
                            c = new Color(l, l, l) * Color.Lerp(Color.white, new Color(1f, 0.9f, 0.6f), dry * 0.55f);
                            strength = 2.4f;
                            break;
                        }
                        case Tx.Dirt:
                        {
                            float base0 = Fbm(u, v, 4, 4, 5, 21);
                            float pb = Pebbles(u, v, 22, 22, 0.08f, 0.2f, out float id) * (H01(Mathf.FloorToInt(u * 22f), Mathf.FloorToInt(v * 22f), 29) < 0.55f ? 1f : 0f);
                            float fine = Fbm(u, v, 24, 24, 2, 23);
                            hh = base0 * 0.45f + fine * 0.3f + pb * 0.3f;
                            float l = 0.82f + 0.14f * (base0 - 0.5f) * 2f + 0.06f * (fine - 0.5f);
                            c = new Color(l, l * 0.98f, l * 0.95f);
                            if (pb > 0f) c = Color.Lerp(c, id > 0.5f ? new Color(0.94f, 0.92f, 0.88f) : new Color(0.7f, 0.66f, 0.62f), Smooth(0f, 0.4f, pb) * 0.5f);
                            strength = 1.6f;
                            break;
                        }
                        case Tx.Wood:
                        {
                            float warp = Fbm(u, v, 2, 4, 3, 31);
                            float grain = Fbm(u, v, 1, 40, 3, 32);
                            float ring = 0.5f + 0.5f * Mathf.Sin((v * 9f + warp * 2.2f) * Mathf.PI * 2f);
                            float kn = Pebbles(u, v, 3, 33, 0.05f, 0.1f, out _);
                            hh = grain * 0.6f + ring * 0.25f - kn * 0.4f;
                            float l = 0.7f + 0.22f * grain + 0.1f * ring - kn * 0.35f;
                            c = new Color(l, l * 0.97f, l * 0.92f);
                            strength = 1.8f;
                            break;
                        }
                        case Tx.Rock: case Tx.Stone:
                        {
                            bool stone = t == Tx.Stone;
                            float base0 = Fbm(u, v, stone ? 3 : 4, stone ? 3 : 4, 6, stone ? 41 : 42);
                            float rid = 1f - Mathf.Abs(2f * Fbm(u, v, 3, 3, 4, 43) - 1f);
                            float crack = Smooth(0.9f, 0.985f, rid) * (stone ? 0.5f : 1f);
                            float spk = H01(x, y, 44);
                            hh = base0 * 0.8f - crack * 0.5f;
                            float l = (stone ? 0.82f : 0.72f) + (stone ? 0.16f : 0.28f) * (base0 - 0.5f) * 2f - crack * 0.3f + (spk - 0.5f) * 0.06f;
                            c = new Color(l, l, l * 0.98f);
                            strength = stone ? 1.6f : 2.8f;
                            break;
                        }
                        case Tx.Soil:
                        {
                            float w = Fbm(u, v, 2, 3, 3, 51);
                            float band = Mathf.Repeat(u * 5f + w * 0.9f, 1f);
                            float layer = H01(Mathf.FloorToInt(u * 5f + w * 0.9f) & 63, 0, 52);
                            float pb = Pebbles(u, v, 16, 53, 0.06f, 0.14f, out _) * 0.6f;
                            float fine = Fbm(u, v, 16, 16, 2, 54);
                            hh = fine * 0.5f + pb * 0.5f + Smooth(0.9f, 1f, band) * 0.3f;
                            float l = 0.68f + 0.22f * layer + 0.1f * fine + pb * 0.12f - Smooth(0.92f, 1f, band) * 0.2f;
                            c = new Color(l, l * 0.96f, l * 0.9f);
                            strength = 1.7f;
                            break;
                        }
                        case Tx.Leaf:
                        {
                            float cl = Fbm(u, v, 6, 6, 4, 61);
                            float lf = Pebbles(u, v, 12, 62, 0.25f, 0.45f, out float id);
                            hh = cl * 0.5f + lf * 0.6f;
                            float l = 0.55f + 0.35f * cl + 0.15f * lf * id;
                            if (cl < 0.38f) l *= 0.7f;
                            c = new Color(l * 0.96f, l, l * 0.9f);
                            strength = 2.6f;
                            break;
                        }
                        case Tx.Brick:
                        {
                            const int rows = 8, per = 3;
                            float rv = v * rows; int ri = Mathf.FloorToInt(rv);
                            float ru = u * per + (ri % 2) * 0.5f; int ci = Mathf.FloorToInt(ru);
                            float fu = ru - ci, fv = rv - ri;
                            float edge = Mathf.Min(Mathf.Min(fu, 1f - fu) * 2.6f, Mathf.Min(fv, 1f - fv));
                            float brick = Smooth(0.03f, 0.09f, edge);
                            float var0 = H01(Mod(ci, per), Mod(ri, rows), 101);
                            float grit = Fbm(u, v, 16, 16, 3, 102);
                            hh = brick * (0.75f + 0.15f * grit) + Smooth(0.09f, 0.2f, edge) * 0.1f;
                            float l = brick > 0.5f ? 0.82f + 0.16f * var0 + 0.08f * (grit - 0.5f) : 0.62f;
                            c = new Color(l, l * (0.97f + 0.03f * var0), l * (0.93f + 0.05f * var0));
                            strength = 3f;
                            break;
                        }
                        case Tx.Sand:
                        {
                            float wv = Fbm(u, v, 2, 2, 3, 111);
                            float rip = 0.5f + 0.5f * Mathf.Sin((v * 10f + wv * 2.5f) * Mathf.PI * 2f);
                            float gr = H01(x, y, 112);
                            float fine = Fbm(u, v, 16, 16, 2, 113);
                            hh = rip * 0.45f + fine * 0.3f + gr * 0.08f;
                            float l = 0.86f + 0.08f * rip + 0.06f * (fine - 0.5f) + (gr - 0.5f) * 0.05f;
                            c = new Color(l, l, l * 0.97f);
                            strength = 1.4f;
                            break;
                        }
                        case Tx.Moon:
                        {
                            float base0 = Fbm(u, v, 4, 4, 5, 121);
                            float cr = 0f;
                            float x0 = u * 7f, y0 = v * 7f; int cx = Mathf.FloorToInt(x0), cy = Mathf.FloorToInt(y0);
                            for (int j = -1; j <= 1; j++)
                                for (int i = -1; i <= 1; i++)
                                {
                                    int gx = Mod(cx + i, 7), gy = Mod(cy + j, 7);
                                    if (H01(gx, gy, 125) > 0.6f) continue;
                                    float px = cx + i + H01(gx, gy, 122), py = cy + j + H01(gx, gy, 123);
                                    float rr = Mathf.Lerp(0.15f, 0.42f, H01(gx, gy, 124));
                                    float d = Mathf.Sqrt((x0 - px) * (x0 - px) + (y0 - py) * (y0 - py)) / rr;
                                    if (d < 1.35f) cr += (d < 1f ? -(1f - d * d) * 0.6f : 0f) + 0.35f * Mathf.Exp(-((d - 1f) / 0.15f) * ((d - 1f) / 0.15f));
                                }
                            float gr = H01(x, y, 126);
                            hh = base0 * 0.5f + cr * 0.6f + gr * 0.05f;
                            float l = 0.78f + 0.18f * (base0 - 0.5f) * 2f + cr * 0.12f + (gr - 0.5f) * 0.06f;
                            c = new Color(l, l, l);
                            strength = 2.4f;
                            break;
                        }
                        case Tx.Paving:
                        {
                            const int tiles = 4;
                            float tu = u * tiles, tv = v * tiles; int ti = Mathf.FloorToInt(tu), tj = Mathf.FloorToInt(tv);
                            float fu = tu - ti, fv = tv - tj;
                            float edge = Mathf.Min(Mathf.Min(fu, 1f - fu), Mathf.Min(fv, 1f - fv));
                            float tile = Smooth(0.02f, 0.05f, edge);
                            float var0 = H01(ti, tj, 131);
                            float grit = Fbm(u, v, 8, 8, 3, 132);
                            hh = tile * (0.8f + 0.1f * grit);
                            float l = tile > 0.5f ? 0.86f + 0.1f * var0 + 0.06f * (grit - 0.5f) : 0.68f;
                            c = new Color(l, l, l);
                            strength = 2.2f;
                            break;
                        }
                        case Tx.Cloud:
                        {
                            float b1 = Fbm(u, v, 3, 3, 4, 141), b2 = Pebbles(u, v, 6, 142, 0.35f, 0.6f, out _);
                            hh = b1 * 0.5f + b2 * 0.5f;
                            float l = 0.9f + 0.1f * hh;
                            c = new Color(l, l, l);
                            strength = 1.2f;
                            break;
                        }
                        case Tx.Water:
                        {
                            float w1 = Fbm(u, v, 4, 2, 4, 71), w2 = Fbm(u, v, 2, 5, 4, 72);
                            hh = w1 * 0.6f + w2 * 0.4f;
                            c = Color.white;
                            strength = 1.5f;
                            break;
                        }
                        case Tx.Metal:
                        {
                            float br = Fbm(u, v, 1, 64, 3, 81), sc = Fbm(u, v, 8, 8, 3, 82);
                            hh = br * 0.3f + sc * 0.2f;
                            float l = 0.86f + 0.1f * br + 0.04f * sc;
                            c = new Color(l, l, l);
                            strength = 0.8f;
                            break;
                        }
                    }
                    h[y * n + x] = hh;
                    c.a = 1f;
                    col[y * n + x] = c;
                }
            var alb = new Texture2D(n, n, TextureFormat.RGBA32, true, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "run_" + t };
            alb.SetPixels(col);
            alb.Apply(true, false);
            var nc = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = h[y * n + Mod(x + 1, n)] - h[y * n + Mod(x - 1, n)];
                    float dy = h[Mod(y + 1, n) * n + x] - h[Mod(y - 1, n) * n + x];
                    var nv = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                    // R=x, G=y, A=1: hem DXT5nm (AG) hem RGB açma yolu doğru okur.
                    nc[y * n + x] = new Color(nv.x * 0.5f + 0.5f, nv.y * 0.5f + 0.5f, nv.z * 0.5f + 0.5f, 1f);
                }
            var nrm = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "run_n_" + t };
            nrm.SetPixels(nc);
            nrm.Apply(true, false);
            s_alb[t] = alb;
            s_nrm[t] = nrm;
        }

        // ---- Doğal biçimler ----------------------------------------------------------------------------

        private static float N3(Vector3 p)
            => (Mathf.PerlinNoise(p.x + 3.1f, p.y + 7.7f) + Mathf.PerlinNoise(p.y + 1.3f, p.z + 5.2f) + Mathf.PerlinNoise(p.z + 9.4f, p.x + 2.6f)) / 3f;

        /// <summary>Küreden pürüzlü biçim: kaya (altı düz, keskin) ya da yaprak/bulut kümesi (yumuşak).</summary>
        private static Mesh Lumpy(bool rock)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var src = tmp.GetComponent<MeshFilter>().sharedMesh;
            var v = src.vertices; var uv = src.uv; var tris = src.triangles;
            if (Application.isPlaying) Destroy(tmp); else DestroyImmediate(tmp);
            for (int i = 0; i < v.Length; i++)
            {
                var p = v[i];
                float n1 = N3(p * (rock ? 2.4f : 3.2f)), n2 = N3(p * 7f + Vector3.one * 4f);
                float k = rock ? 0.72f + 0.5f * n1 + 0.12f * n2 : 0.82f + 0.32f * n1 + 0.08f * n2;
                p = p.normalized * 0.5f * k;
                if (rock && p.y < -0.28f) p.y = -0.28f - (p.y + 0.28f) * 0.15f;
                v[i] = p;
            }
            var m = new Mesh { name = rock ? "RunRock" : "RunBlob", hideFlags = HideFlags.DontSave };
            m.vertices = v; m.uv = uv; m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh Cone()
        {
            const int seg = 12;
            var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                float wob = 1f + 0.1f * Mathf.Sin(a * 3f);
                v.Add(new Vector3(Mathf.Cos(a) * 0.5f * wob, -0.5f, Mathf.Sin(a) * 0.5f * wob)); uv.Add(new Vector2(i / (float)seg, 0f));
                v.Add(new Vector3(0f, 0.5f, 0f)); uv.Add(new Vector2(i / (float)seg, 1f));
            }
            for (int i = 0; i < seg; i++) { int a = i * 2; t.Add(a); t.Add(a + 1); t.Add(a + 2); }
            int c = v.Count; v.Add(new Vector3(0f, -0.5f, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < seg; i++) { t.Add(c); t.Add(i * 2); t.Add(i * 2 + 2); }
            var m = new Mesh { name = "RunCone", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals();
            return m;
        }

        private static Mesh MeshFor(string n)
        {
            switch (n)
            {
                case "Rock": case "Rock2": case "Boulder": case "Boulder2":
                    return s_rock != null ? s_rock : s_rock = Lumpy(true);
                case "Crown": case "Crown2": case "Leaves": case "Leaves2": case "Bush": case "Moss": case "Cloud": case "Foam": case "Puff":
                    return s_blob != null ? s_blob : s_blob = Lumpy(false);
                case "Pine":
                    return s_cone != null ? s_cone : s_cone = Cone();
            }
            return null;
        }

        private static bool CastsShadow(string n)
            => n != "Cloud" && n != "Water" && n != "CloudSea" && n != "LampGlow" && n != "Glow" && n != "Arrow" && n != "Foam" && n != "Fall" && n != "FallCliff" && n != "Pile";

        /// <summary>Ağaç: yapraklı (4–6 düzensiz küme) ya da çam (üç katlı koni); boy ve ton değişken.</summary>
        private void Tree(Transform root, Vector3 at, float k, int kind = -1)
        {
            var p = _pal;
            var wp = root.localPosition + at;
            var rng = new System.Random(Mathf.Abs(Mathf.RoundToInt(wp.x * 13.7f) * 92821 + Mathf.RoundToInt(wp.z * 7.3f) * 68917));
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            bool pine = kind < 0 ? rng.NextDouble() < 0.32 : kind == 1;
            float th = R(0.85f, 1.25f);
            var shade = new[] { p.Leaf, Color.Lerp(p.Leaf, p.Leaf2, 0.5f), p.Leaf2, Color.Lerp(p.Leaf, Color.black, 0.15f) };
            Prim(PrimitiveType.Cylinder, "Trunk", at + new Vector3(0f, 0.75f * th, 0f) * k, new Vector3(0.24f, 0.75f * th, 0.24f) * k, p.Trunk, root);
            if (pine)
            {
                var pc = Color.Lerp(p.Leaf, new Color(0.12f, 0.36f, 0.24f), 0.45f);
                for (int i = 0; i < 3; i++)
                    Prim(PrimitiveType.Sphere, "Pine", at + new Vector3(0f, (1.45f + i * 0.78f) * th, 0f) * k, new Vector3(2.1f - i * 0.5f, 1.5f, 2.1f - i * 0.5f) * k * th, pc, root,
                        new Vector3(0f, R(0f, 360f), 0f));
            }
            else
            {
                int cnt = rng.Next(4, 7);
                for (int i = 0; i < cnt; i++)
                {
                    float a = R(0f, Mathf.PI * 2f), r = i == 0 ? 0f : R(0.35f, 0.75f);
                    var off = new Vector3(Mathf.Cos(a) * r, 2.05f * th + R(-0.25f, 0.55f) + (i == 0 ? 0.2f : 0f), Mathf.Sin(a) * r);
                    float s = i == 0 ? R(1.6f, 1.9f) : R(0.9f, 1.4f);
                    Prim(PrimitiveType.Sphere, "Crown", at + off * k, new Vector3(s, s * R(0.8f, 0.95f), s) * k, shade[rng.Next(shade.Length)], root, new Vector3(0f, R(0f, 360f), 0f));
                }
            }
        }

        // ---- Uzak çevre ------------------------------------------------------------------------------

        /// <summary>Yolun çevresinde iç halka yeşil tepeler, dış halka mavimsi dağlar (sisle kaybolur).</summary>
        private void BuildHills(float waterY)
        {
            var tr = _track; var p = _pal;
            var c = tr.Centroid;
            float maxR = 0f;
            for (float s = -30f; s < tr.Length + 40f; s += 4f)
            {
                var q = tr.Center(Mathf.Clamp(s, 0f, tr.Length));
                maxR = Mathf.Max(maxR, new Vector2(q.x - c.x, q.z - c.z).magnitude);
            }
            maxR += TerrainW + 30f;
            var w = _w;
            switch (w.Far)
            {
                case Far.Hills:
                    Ring("Hills", c, maxR + 20f, maxR + 120f, waterY, 3f, 14f, MatT(Color.Lerp(w.FarCol, p.Leaf, 0.35f), w.Index == 1 ? Tx.Rock : Tx.Grass, 0.06f, 0f, 1f), 3, false);
                    Ring("Mountains", c, maxR + 170f, maxR + 380f, waterY, 18f, 62f, MatT(Color.Lerp(p.Rock, new Color(0.5f, 0.6f, 0.74f), 0.5f), Tx.Stone, 0.08f, 0f, 1f), 7, false);
                    break;
                case Far.Dunes:
                    Ring("Dunes", c, maxR + 10f, maxR + 150f, waterY, 4f, 22f, MatT(w.FarCol, Tx.Sand, 0.05f, 0f, 1f), 5, false);
                    Ring("Mountains", c, maxR + 170f, maxR + 380f, waterY, 14f, 48f, MatT(Color.Lerp(w.Rock, w.Haze, 0.35f), Tx.Rock, 0.06f, 0f, 1f), 8, true);
                    break;
                case Far.Mesas:
                    Ring("Plain", c, maxR, maxR + 90f, waterY, 1f, 6f, MatT(w.FarCol, w.Ground, 0.05f, 0f, 1f), 4, false);
                    Ring("Mesas", c, maxR + 100f, maxR + 330f, waterY, 20f, 70f, MatT(Color.Lerp(w.Rock, w.FarCol, 0.4f), Tx.Rock, 0.06f, 0f, 1f), 9, true);
                    break;
                case Far.Craters:
                    Ring("Plain", c, maxR, maxR + 120f, waterY, 1f, 8f, MatT(w.FarCol, w.Ground, 0.05f, 0f, 1f), 4, false);
                    Ring("Rim", c, maxR + 130f, maxR + 330f, waterY, 12f, 45f, MatT(Color.Lerp(w.FarCol, w.Rock, 0.5f), Tx.Moon, 0.06f, 0f, 1f), 6, false);
                    break;
                case Far.CloudMounds:
                    Ring("CloudMounds", c, maxR + 10f, maxR + 200f, waterY, 6f, 26f, MatT(w.FarCol, Tx.Cloud, 0.02f, 0f, 1f), 2, false);
                    break;
            }
        }

        private void Ring(string name, Vector3 c, float r0, float r1, float y0, float hMin, float hMax, Material mat, int seed, bool flatTop)
        {
            const int A = 144, Rn = 16;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= A; i++)
            {
                float th = i / (float)A * Mathf.PI * 2f;
                float cx = Mathf.Cos(th), cz = Mathf.Sin(th);
                for (int j = 0; j <= Rn; j++)
                {
                    float f = j / (float)Rn;
                    float rr = Mathf.Lerp(r0, r1, f);
                    float prof = Smooth(0f, 0.45f, f) * (1f - 0.55f * Smooth(0.75f, 1f, f));
                    float big = Mathf.PerlinNoise(cx * 2.2f + seed, cz * 2.2f + seed * 1.7f);
                    float det = Mathf.PerlinNoise(cx * 9f + seed * 3f + f * 2f, cz * 9f - seed + f * 2f);
                    float ridge = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(cx * 5f + seed * 5f, cz * 5f + f * 3f) - 1f);
                    float hgt = prof * Mathf.Lerp(hMin, hMax, big) * (0.75f + 0.25f * det + 0.2f * ridge);
                    if (flatTop) hgt = Mathf.Lerp(hMin * 0.2f, hMax, Smooth(0.42f, 0.5f, big * 0.8f + det * 0.2f)) * Smooth(0f, 0.2f, f) * (1f - Smooth(0.85f, 1f, f)) * (0.95f + 0.05f * det);
                    var pt = new Vector3(c.x + cx * rr, y0 - 1f + hgt, c.z + cz * rr);
                    v.Add(pt);
                    uv.Add(new Vector2(pt.x, pt.z) / 28f);
                }
            }
            int row = Rn + 1;
            for (int i = 0; i < A; i++)
                for (int j = 0; j < Rn; j++)
                {
                    int a = i * row + j, b = a + 1, d = a + row, e = d + 1;
                    t.Add(a); t.Add(d); t.Add(b);
                    t.Add(b); t.Add(d); t.Add(e);
                }
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            _owned.Add(mesh);
            var go = new GameObject(name);
            go.layer = Layer;
            go.transform.SetParent(_world, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // ---- Rampa ------------------------------------------------------------------------------------

        /// <summary>
        /// Hacimli rampa: kalın tahta güverte, iki yanda kapalı gövde, metal kenar rayları, çaprazlı yan destekler, ucunda
        /// sarı-siyah dudak. Büyük rampa çelik gövdeli ve vadiye inen ön yüzlü.
        /// </summary>
        private void BuildRamp(RunItem it)
        {
            var tr = _track;
            float x0 = LX(it.Lane) - LaneW * 0.5f + 0.06f, x1 = LX(it.Lane2) + LaneW * 0.5f - 0.06f;
            bool big = it.Kind == K.BigRamp;
            var deck = big ? new Color(0.8f, 0.64f, 0.46f) : Color.Lerp(_pal.Wood, Color.white, 0.12f);
            var body = big ? new Color(0.42f, 0.45f, 0.5f) : _pal.Wood2;
            var steel = new Color(0.62f, 0.66f, 0.7f);
            var yellow = new Color(1f, 0.76f, 0.12f);
            var dark = new Color(0.16f, 0.15f, 0.15f);
            Tx bodyTx = big ? Tx.Metal : Tx.Wood;
            float s0 = it.S, s1 = it.S + it.Len, bottom = big ? -6f : 0f;
            Func<float, float> hh = s => it.Y * Mathf.Clamp01((s - s0) / it.Len) + 0.03f;
            // Güverte (tahtalar boyuna değil enine: doku v ekseni yol boyunca).
            Ribbon("RampTop", s0, s1, 0.25f, s => tr.Point(s, x0, hh(s)), s => tr.Point(s, x1, hh(s)), deck, tex: Tx.Wood, uvs: 0.75f);
            // Yan gövdeler (dışa bakan) ve kalınlık.
            Ribbon("RampSideL", s0, s1, 0.25f, s => tr.Point(s, x0 - 0.1f, 0f), s => tr.Point(s, x0 - 0.1f, hh(s) + 0.02f), body, tex: bodyTx, uvs: 0.6f);
            Ribbon("RampSideR", s0, s1, 0.25f, s => tr.Point(s, x1 + 0.1f, hh(s) + 0.02f), s => tr.Point(s, x1 + 0.1f, 0f), body, tex: bodyTx, uvs: 0.6f);
            Ribbon("RampEdgeL", s0, s1, 0.25f, s => tr.Point(s, x0 - 0.1f, hh(s) + 0.02f), s => tr.Point(s, x0, hh(s) + 0.02f), body, tex: bodyTx);
            Ribbon("RampEdgeR", s0, s1, 0.25f, s => tr.Point(s, x1, hh(s) + 0.02f), s => tr.Point(s, x1 + 0.1f, hh(s) + 0.02f), body, tex: bodyTx);
            Ribbon("RampFront", x0 - 0.1f, x1 + 0.1f, (x1 - x0) / 4f, x => tr.Point(s1, x, bottom), x => tr.Point(s1, x, it.Y + 0.05f), body, tex: bodyTx, uvs: 0.6f);
            // Kenar rayları: dikmeler ve tutamak.
            foreach (float xr in new[] { x0 - 0.05f, x1 + 0.05f })
            {
                Vector3? prev = null;
                for (float s = s0 + 0.3f; s <= s1 + 0.001f; s += Mathf.Max(0.6f, it.Len / 5f))
                {
                    float ss = Mathf.Min(s, s1 - 0.05f);
                    var top = tr.Point(ss, xr, hh(ss) + 0.32f);
                    Bar("RampRail", tr.Point(ss, xr, hh(ss)), top, 0.06f, steel);
                    if (prev.HasValue) Bar("RampRail", prev.Value, top, 0.07f, steel);
                    prev = top;
                }
            }
            // Yan çapraz destekler (derinlik ve yapı hissi).
            float step = big ? 1.5f : 1.2f;
            foreach (float xb in new[] { x0 - 0.13f, x1 + 0.13f })
                for (float s = s0 + 0.4f; s + step <= s1 + 0.01f; s += step)
                {
                    float y1 = hh(s + step) - 0.04f;
                    if (y1 < 0.25f) continue;
                    Bar("RampBrace", tr.Point(s, xb, 0.05f), tr.Point(s + step, xb, y1), 0.07f, big ? dark : Color.Lerp(_pal.Wood2, Color.black, 0.2f));
                    Bar("RampBrace", tr.Point(s + step, xb, 0.05f), tr.Point(s + step, xb, y1), 0.08f, big ? dark : Color.Lerp(_pal.Wood2, Color.black, 0.2f));
                }
            // Uç dudağı: sarı-siyah şeritli metal kiriş.
            int segs = Mathf.Max(4, Mathf.RoundToInt((x1 - x0) / 0.36f));
            for (int i = 0; i < segs; i++)
            {
                float xa = Mathf.Lerp(x0, x1, i / (float)segs), xc = Mathf.Lerp(x0, x1, (i + 1) / (float)segs);
                Bar("RampLip", tr.Point(s1 - 0.08f, xa, it.Y + 0.1f), tr.Point(s1 - 0.08f, xc, it.Y + 0.1f), 0.15f, i % 2 == 0 ? yellow : dark);
            }
            // Güvertede sarı ok (şeritte rampa uzaktan okunsun).
            for (int l = it.Lane; l <= it.Lane2; l++)
                for (int a = 0; a < 2; a++)
                {
                    float s = s0 + it.Len * (0.3f + a * 0.35f);
                    var rot = Quaternion.Euler(-Mathf.Atan(it.Y / it.Len) * Mathf.Rad2Deg, tr.Yaw(s), 0f);
                    var at = tr.Point(s, LX(l), hh(s) + 0.02f);
                    PrimQ(PrimitiveType.Cube, "Arrow", at + rot * new Vector3(-0.17f, 0f, -0.1f), new Vector3(0.46f, 0.025f, 0.14f), yellow, null, rot * Quaternion.Euler(0f, -36f, 0f));
                    PrimQ(PrimitiveType.Cube, "Arrow", at + rot * new Vector3(0.17f, 0f, -0.1f), new Vector3(0.46f, 0.025f, 0.14f), yellow, null, rot * Quaternion.Euler(0f, 36f, 0f));
                }
        }
    }
}
