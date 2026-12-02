using System;
using System.Collections.Generic;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-02 şerit koşusu dünyaları (kullanıcı: "kaç çeşit dünyamız varsa hepsi için örnekler yap … tasarımlarda bu dünyaların
    /// konseptine uyumlu olacak"; "gezegenlerin renk tonlarını koşunun çevre alan tasarımına tarzına uygula"). Haritadaki 9 gezegen
    /// (PremiumV6/globe/g0–g8): her birinin zemini, gökyüzü, alttaki boşluk (su / bulut denizi / uzay), uzak çevresi, süsleri, köprüsü
    /// ve engel görünümü o gezegenin resmindeki tonlarla. Yol hepsinde gezegen resimlerindeki gibi kum taşı tuğla, altın bordür.
    /// </summary>
    public sealed partial class LaneRun
    {
        public const int WorldCount = 9;
        private static readonly string[] WorldNames = { "Yeşil Tepe", "Kayalı Ada", "Fenerli Bahçe", "Küre Şehir", "Bulut Adası", "Kristal Çöl", "Kızıl Gezegen", "Kristal Ay", "Neon Gezegen" };
        public static string WorldName(int i) => Loc.T("planet." + i, WorldNames[Mathf.Clamp(i, 0, WorldCount - 1)]);

        private enum SkyKind { Day, Space }
        private enum Below { Water, Clouds, Void }
        private enum Far { None, Hills, Dunes, Mesas, Craters, CloudMounds }
        private enum Dec { Tree, Pine, Palm, Cactus, Flowers, Hedge, Crystal, Crater, Mesa, Rock, Bush, Puff, Starfish, Arch }
        /// <summary>Engel üslubu: doğa, şehir, bulut, uzay.</summary>
        private enum Style { Nature, City, Cloud, Space }

        private struct SkyBody { public Vector3 Dir; public float Size; public Color A, B; public bool Ring; }

        private sealed class World
        {
            public int Index; public string Id;
            public SkyKind Sky = SkyKind.Day; public Below Below = Below.Water; public Far Far = Far.Hills; public Style Style = Style.Nature;
            public Tx Ground = Tx.Grass, Bridge = Tx.Wood;
            public Color Land, Side, Path = new Color(0.9f, 0.71f, 0.53f), Curb = new Color(0.96f, 0.76f, 0.4f), Water, Wood, Wood2, Leaf, Leaf2, Trunk, Rock;
            public Color Accent, Accent2, Haze, SkyTint = new Color(0.48f, 0.56f, 0.72f), SkyGround = new Color(0.55f, 0.6f, 0.66f), FarCol;
            public Color Sun = new Color(1f, 0.94f, 0.83f), AmbSky, AmbEq, AmbGr;
            public float SunI = 1.1f, Exposure = 1.3f, Atmos = 0.8f, ShadowStr = 0.62f;
            // Uzay göğü.
            public Color SpaceTop, SpaceHorizon, Nebula, Nebula2; public SkyBody[] Bodies = new SkyBody[0];
            public (Dec d, float w)[] Decor;
            public float Lamps; public bool Fence, GlowCraters, WaterRocks;
            public Dec Landmark = Dec.Tree;
            public bool Mirror;
        }

        private World _w;

        private static World MakeWorld(int i)
        {
            i = Mathf.Clamp(i, 0, WorldCount - 1);
            var w = new World { Index = i, Mirror = i % 2 == 1 };
            switch (i)
            {
                case 0: // Yeşil Tepe: yumuşak yeşil tepeler, mor kristaller, çevresi deniz.
                    w.Id = "green";
                    w.Land = new Color(0.42f, 0.64f, 0.25f); w.Side = new Color(0.5f, 0.37f, 0.25f); w.Water = new Color(0.12f, 0.48f, 0.6f);
                    w.Wood = new Color(0.62f, 0.43f, 0.27f); w.Wood2 = new Color(0.5f, 0.34f, 0.2f); w.Leaf = new Color(0.24f, 0.52f, 0.22f); w.Leaf2 = new Color(0.38f, 0.62f, 0.25f);
                    w.Trunk = new Color(0.43f, 0.31f, 0.21f); w.Rock = new Color(0.62f, 0.61f, 0.58f); w.Accent = new Color(0.66f, 0.38f, 0.92f); w.Accent2 = new Color(0.85f, 0.55f, 1f);
                    w.Haze = new Color(0.78f, 0.88f, 0.95f); w.FarCol = new Color(0.4f, 0.6f, 0.3f);
                    w.Decor = new[] { (Dec.Tree, 4f), (Dec.Pine, 2f), (Dec.Bush, 2f), (Dec.Rock, 1.4f), (Dec.Crystal, 0.6f), (Dec.Flowers, 1f) };
                    break;
                case 1: // Kayalı Ada: kumsal, sudaki kayalar, fenerler, palmiye, deniz yıldızı.
                    w.Id = "rocky"; w.Ground = Tx.Sand;
                    w.Land = new Color(0.88f, 0.78f, 0.58f); w.Side = new Color(0.62f, 0.52f, 0.38f); w.Water = new Color(0.08f, 0.52f, 0.66f);
                    w.Wood = new Color(0.66f, 0.47f, 0.3f); w.Wood2 = new Color(0.52f, 0.36f, 0.22f); w.Leaf = new Color(0.27f, 0.55f, 0.25f); w.Leaf2 = new Color(0.4f, 0.64f, 0.28f);
                    w.Trunk = new Color(0.55f, 0.42f, 0.28f); w.Rock = new Color(0.55f, 0.56f, 0.58f); w.Accent = new Color(0.98f, 0.5f, 0.32f); w.Accent2 = new Color(1f, 0.75f, 0.4f);
                    w.Haze = new Color(0.76f, 0.88f, 0.96f); w.FarCol = new Color(0.5f, 0.52f, 0.52f); w.Far = Far.Hills;
                    w.Decor = new[] { (Dec.Rock, 4f), (Dec.Palm, 2f), (Dec.Starfish, 1f), (Dec.Bush, 1f) };
                    w.Lamps = 16f; w.WaterRocks = true; w.Landmark = Dec.Palm;
                    break;
                case 2: // Fenerli Bahçe: çimen, yol boyu fenerler, ahşap çit, çiçekler; gökte süzülen ada.
                    w.Id = "lantern"; w.Below = Below.Clouds; w.Far = Far.CloudMounds;
                    w.Land = new Color(0.45f, 0.66f, 0.27f); w.Side = new Color(0.6f, 0.52f, 0.42f); w.Water = new Color(0.94f, 0.96f, 1f);
                    w.Wood = new Color(0.64f, 0.45f, 0.28f); w.Wood2 = new Color(0.52f, 0.36f, 0.22f); w.Leaf = new Color(0.25f, 0.55f, 0.24f); w.Leaf2 = new Color(0.4f, 0.66f, 0.28f);
                    w.Trunk = new Color(0.45f, 0.32f, 0.22f); w.Rock = new Color(0.66f, 0.64f, 0.6f); w.Accent = new Color(1f, 0.84f, 0.45f); w.Accent2 = new Color(1f, 0.95f, 0.75f);
                    w.Haze = new Color(0.74f, 0.86f, 0.98f); w.FarCol = new Color(0.95f, 0.97f, 1f); w.SkyTint = new Color(0.45f, 0.58f, 0.82f);
                    w.Decor = new[] { (Dec.Flowers, 3f), (Dec.Tree, 1.5f), (Dec.Bush, 1.2f), (Dec.Rock, 0.8f) };
                    w.Lamps = 11f; w.Fence = true;
                    break;
                case 3: // Küre Şehir: lavanta taş döşeme, fenerler, saksılı çit; gökte.
                    w.Id = "city"; w.Below = Below.Clouds; w.Far = Far.CloudMounds; w.Ground = Tx.Paving; w.Style = Style.City; w.Bridge = Tx.Stone;
                    w.Land = new Color(0.74f, 0.7f, 0.78f); w.Side = new Color(0.6f, 0.57f, 0.64f); w.Water = new Color(0.93f, 0.94f, 1f);
                    w.Wood = new Color(0.78f, 0.75f, 0.8f); w.Wood2 = new Color(0.62f, 0.6f, 0.66f); w.Leaf = new Color(0.25f, 0.52f, 0.25f); w.Leaf2 = new Color(0.38f, 0.62f, 0.3f);
                    w.Trunk = new Color(0.42f, 0.33f, 0.26f); w.Rock = new Color(0.7f, 0.68f, 0.74f); w.Accent = new Color(1f, 0.84f, 0.45f); w.Accent2 = new Color(0.55f, 0.85f, 1f);
                    w.Haze = new Color(0.76f, 0.84f, 0.97f); w.FarCol = new Color(0.94f, 0.95f, 1f); w.SkyTint = new Color(0.47f, 0.55f, 0.82f);
                    w.Decor = new[] { (Dec.Hedge, 3f), (Dec.Tree, 1.2f), (Dec.Bush, 0.8f) };
                    w.Lamps = 10f; w.Landmark = Dec.Hedge;
                    break;
                case 4: // Bulut Adası: lavanta-pembe bulutlar, pembe kristaller, pastel gök.
                    w.Id = "cloud"; w.Below = Below.Clouds; w.Far = Far.CloudMounds; w.Ground = Tx.Cloud; w.Style = Style.Cloud;
                    w.Land = new Color(0.95f, 0.9f, 0.98f); w.Side = new Color(0.86f, 0.8f, 0.94f); w.Water = new Color(0.98f, 0.92f, 0.98f);
                    w.Wood = new Color(0.94f, 0.78f, 0.86f); w.Wood2 = new Color(0.82f, 0.62f, 0.76f); w.Leaf = new Color(0.98f, 0.92f, 1f); w.Leaf2 = new Color(0.94f, 0.84f, 0.98f);
                    w.Trunk = new Color(0.86f, 0.72f, 0.9f); w.Rock = new Color(0.9f, 0.84f, 0.96f); w.Accent = new Color(0.98f, 0.45f, 0.82f); w.Accent2 = new Color(1f, 0.75f, 0.95f);
                    w.Haze = new Color(0.94f, 0.86f, 0.98f); w.FarCol = new Color(0.98f, 0.93f, 1f); w.SkyTint = new Color(0.62f, 0.5f, 0.72f); w.SkyGround = new Color(0.95f, 0.85f, 0.95f);
                    w.Sun = new Color(1f, 0.93f, 0.96f); w.ShadowStr = 0.4f;
                    w.Decor = new[] { (Dec.Puff, 4f), (Dec.Crystal, 1.5f) };
                    w.Landmark = Dec.Crystal;
                    break;
                case 5: // Kristal Çöl: altın kumullar, kaktüs, mor kristaller, taş kemerler; kıyısı deniz.
                    w.Id = "desert"; w.Ground = Tx.Sand; w.Far = Far.Dunes;
                    w.Land = new Color(0.93f, 0.74f, 0.44f); w.Side = new Color(0.74f, 0.54f, 0.34f); w.Water = new Color(0.1f, 0.5f, 0.62f);
                    w.Wood = new Color(0.72f, 0.56f, 0.38f); w.Wood2 = new Color(0.6f, 0.45f, 0.3f); w.Leaf = new Color(0.32f, 0.56f, 0.26f); w.Leaf2 = new Color(0.44f, 0.64f, 0.3f);
                    w.Trunk = new Color(0.55f, 0.42f, 0.28f); w.Rock = new Color(0.8f, 0.6f, 0.42f); w.Accent = new Color(0.66f, 0.36f, 0.92f); w.Accent2 = new Color(0.86f, 0.6f, 1f);
                    w.Haze = new Color(0.9f, 0.88f, 0.84f); w.FarCol = new Color(0.92f, 0.73f, 0.45f); w.Sun = new Color(1f, 0.92f, 0.78f); w.SunI = 1.18f;
                    w.Decor = new[] { (Dec.Cactus, 3f), (Dec.Rock, 1.5f), (Dec.Crystal, 1f), (Dec.Arch, 0.3f), (Dec.Bush, 0.4f) };
                    w.Landmark = Dec.Cactus;
                    break;
                case 6: // Kızıl Gezegen: turuncu-kızıl toprak, kraterler, mor kristaller, masa dağları; uzay.
                    w.Id = "mars"; w.Sky = SkyKind.Space; w.Below = Below.Void; w.Far = Far.Mesas; w.Ground = Tx.Moon; w.Style = Style.Space; w.Bridge = Tx.Metal;
                    w.Land = new Color(0.8f, 0.4f, 0.22f); w.Side = new Color(0.6f, 0.28f, 0.16f); w.Water = Color.black;
                    w.Wood = new Color(0.5f, 0.52f, 0.56f); w.Wood2 = new Color(0.36f, 0.37f, 0.42f); w.Leaf = new Color(0.8f, 0.4f, 0.22f); w.Leaf2 = new Color(0.86f, 0.5f, 0.28f);
                    w.Trunk = new Color(0.4f, 0.3f, 0.3f); w.Rock = new Color(0.66f, 0.32f, 0.2f); w.Accent = new Color(0.72f, 0.36f, 0.98f); w.Accent2 = new Color(0.9f, 0.6f, 1f);
                    w.Haze = new Color(0.36f, 0.16f, 0.2f); w.FarCol = new Color(0.62f, 0.27f, 0.17f); w.Sun = new Color(1f, 0.88f, 0.76f); w.SunI = 1.2f;
                    w.SpaceTop = new Color(0.03f, 0.02f, 0.08f); w.SpaceHorizon = new Color(0.36f, 0.16f, 0.2f); w.Nebula = new Color(0.55f, 0.18f, 0.35f); w.Nebula2 = new Color(0.25f, 0.12f, 0.45f);
                    w.Bodies = new[] { new SkyBody { Dir = new Vector3(0.6f, 0.35f, 1f), Size = 0.07f, A = new Color(0.85f, 0.4f, 0.25f), B = new Color(0.45f, 0.15f, 0.1f) },
                        new SkyBody { Dir = new Vector3(-0.8f, 0.5f, 0.9f), Size = 0.035f, A = new Color(0.8f, 0.78f, 0.75f), B = new Color(0.35f, 0.33f, 0.32f) } };
                    w.Decor = new[] { (Dec.Crater, 3f), (Dec.Rock, 2f), (Dec.Crystal, 1.2f), (Dec.Mesa, 0.8f) };
                    w.Landmark = Dec.Crystal;
                    break;
                case 7: // Kristal Ay: gri regolit, kraterler, mavi kristaller; uzayda Dünya.
                    w.Id = "moon"; w.Sky = SkyKind.Space; w.Below = Below.Void; w.Far = Far.Craters; w.Ground = Tx.Moon; w.Style = Style.Space; w.Bridge = Tx.Metal;
                    w.Land = new Color(0.68f, 0.69f, 0.74f); w.Side = new Color(0.5f, 0.5f, 0.56f); w.Water = Color.black;
                    w.Wood = new Color(0.55f, 0.58f, 0.64f); w.Wood2 = new Color(0.38f, 0.4f, 0.46f); w.Leaf = new Color(0.68f, 0.69f, 0.74f); w.Leaf2 = new Color(0.75f, 0.76f, 0.8f);
                    w.Trunk = new Color(0.4f, 0.4f, 0.45f); w.Rock = new Color(0.58f, 0.59f, 0.64f); w.Accent = new Color(0.3f, 0.72f, 1f); w.Accent2 = new Color(0.7f, 0.92f, 1f);
                    w.Haze = new Color(0.12f, 0.14f, 0.28f); w.FarCol = new Color(0.6f, 0.61f, 0.67f); w.Sun = new Color(0.95f, 0.97f, 1f); w.SunI = 1.25f; w.ShadowStr = 0.75f;
                    w.SpaceTop = new Color(0.02f, 0.02f, 0.07f); w.SpaceHorizon = new Color(0.12f, 0.14f, 0.28f); w.Nebula = new Color(0.2f, 0.3f, 0.6f); w.Nebula2 = new Color(0.35f, 0.2f, 0.55f);
                    w.Bodies = new[] { new SkyBody { Dir = new Vector3(0.7f, 0.42f, 1f), Size = 0.085f, A = new Color(0.3f, 0.6f, 0.95f), B = new Color(0.35f, 0.7f, 0.35f) } };
                    w.Decor = new[] { (Dec.Crater, 4f), (Dec.Rock, 2f), (Dec.Crystal, 1.5f) };
                    w.Landmark = Dec.Crystal;
                    break;
                default: // Neon Gezegen: mor zemin, ışıldayan krater kenarları, camgöbeği ve pembe kristaller, halkalı gezegen.
                    w.Id = "neon"; w.Sky = SkyKind.Space; w.Below = Below.Void; w.Far = Far.Craters; w.Ground = Tx.Moon; w.Style = Style.Space; w.Bridge = Tx.Metal;
                    w.Land = new Color(0.46f, 0.27f, 0.7f); w.Side = new Color(0.32f, 0.18f, 0.5f); w.Water = Color.black;
                    w.Wood = new Color(0.4f, 0.36f, 0.55f); w.Wood2 = new Color(0.28f, 0.24f, 0.4f); w.Leaf = new Color(0.46f, 0.27f, 0.7f); w.Leaf2 = new Color(0.56f, 0.34f, 0.8f);
                    w.Trunk = new Color(0.3f, 0.2f, 0.4f); w.Rock = new Color(0.4f, 0.26f, 0.6f); w.Accent = new Color(0.25f, 0.85f, 1f); w.Accent2 = new Color(1f, 0.4f, 0.85f);
                    w.Haze = new Color(0.2f, 0.1f, 0.34f); w.FarCol = new Color(0.44f, 0.26f, 0.68f); w.Sun = new Color(0.9f, 0.85f, 1f); w.SunI = 1.15f;
                    w.SpaceTop = new Color(0.03f, 0.01f, 0.09f); w.SpaceHorizon = new Color(0.22f, 0.1f, 0.36f); w.Nebula = new Color(0.6f, 0.2f, 0.75f); w.Nebula2 = new Color(0.15f, 0.4f, 0.75f);
                    w.Bodies = new[] { new SkyBody { Dir = new Vector3(0.55f, 0.4f, 1f), Size = 0.06f, A = new Color(0.75f, 0.55f, 0.95f), B = new Color(0.35f, 0.2f, 0.6f), Ring = true } };
                    w.Decor = new[] { (Dec.Crater, 3f), (Dec.Crystal, 2.2f), (Dec.Rock, 1f) };
                    w.GlowCraters = true; w.Landmark = Dec.Crystal;
                    break;
            }
            if (w.Sky == SkyKind.Space)
            {
                w.AmbSky = Color.Lerp(w.Nebula, new Color(0.6f, 0.62f, 0.75f), 0.55f) * 0.75f;
                w.AmbEq = Color.Lerp(w.Haze, w.Land, 0.4f) * 0.8f;
                w.AmbGr = w.Side * 0.5f;
            }
            else
            {
                w.AmbSky = Color.Lerp(w.Haze, new Color(0.62f, 0.75f, 0.95f), 0.4f) * 0.88f;
                w.AmbEq = Color.Lerp(w.Haze, w.Land, 0.3f) * 0.78f;
                w.AmbGr = Color.Lerp(w.Land, w.Side, 0.5f) * 0.55f;
            }
            return w;
        }

        private Pal PalFor(World w) => new Pal
        {
            Kind = w.Id, Sky = w.Haze, Land = w.Land, Side = w.Side, Path = w.Path, Water = w.Water, Wood = w.Wood, Wood2 = w.Wood2,
            Leaf = w.Leaf, Leaf2 = w.Leaf2, Trunk = w.Trunk, Rock = w.Rock,
        };

        // ---- Uzay göğü ------------------------------------------------------------------------------

        /// <summary>Enlem-boylam gök dokusu: koyu degrade, bulutsu, yıldızlar, gezegenler (Skybox/Panoramic).</summary>
        private Material SpaceSky(World w)
        {
            var src = Res.Load<Material>("LaneRun/run_sky_pano");
            Shader sh = src != null ? src.shader : Shader.Find("Skybox/Panoramic");
            if (sh == null) return null;
            const int W = 1024, H = 512;
            var px = new Color[W * H];
            var sun = new Vector3(-0.4f, 0.8f, -0.5f).normalized;
            for (int y = 0; y < H; y++)
            {
                float lat = ((y + 0.5f) / H - 0.5f) * Mathf.PI;
                float cy = Mathf.Sin(lat), cl = Mathf.Cos(lat);
                for (int x = 0; x < W; x++)
                {
                    float lon = ((x + 0.5f) / W) * Mathf.PI * 2f - Mathf.PI;
                    var d = new Vector3(Mathf.Sin(lon) * cl, cy, Mathf.Cos(lon) * cl);
                    float up = Mathf.Clamp01(cy * 1.6f + 0.15f);
                    var c = Color.Lerp(w.SpaceHorizon, w.SpaceTop, Mathf.Pow(up, 0.6f));
                    if (cy < -0.05f) c = Color.Lerp(w.SpaceHorizon, w.SpaceTop, Mathf.Clamp01(-cy * 2f));
                    float n1 = N3(d * 2.2f + Vector3.one * 3f), n2 = N3(d * 4.5f + Vector3.one * 9f);
                    float neb = Smooth(0.45f, 0.75f, n1 * 0.7f + n2 * 0.3f) * (1f - Mathf.Abs(cy) * 0.5f);
                    c += Color.Lerp(w.Nebula, w.Nebula2, n2) * neb * 0.55f;
                    float st = H01(x, y, 991);
                    float sz = Mathf.Cos(lat);
                    if (st > 1f - 0.0026f * sz) c += Color.white * Mathf.Lerp(0.4f, 1f, H01(x, y, 992));
                    else if (st > 1f - 0.012f * sz) c += new Color(0.7f, 0.75f, 1f) * 0.18f;
                    foreach (var b in w.Bodies)
                    {
                        var bd = b.Dir.normalized;
                        float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, bd), -1f, 1f));
                        if (b.Ring)
                        {
                            var axis = Vector3.Cross(bd, Vector3.up).normalized;
                            var nrm = Quaternion.AngleAxis(25f, axis) * Vector3.up;
                            var rel = d - bd * Vector3.Dot(d, bd);
                            float r = rel.magnitude / b.Size;
                            float flat = Mathf.Abs(Vector3.Dot(rel.normalized, nrm));
                            float rr = r * (1f + flat * 2.6f);
                            if (Vector3.Dot(d, bd) > 0.9f && rr > 1.35f && rr < 2.1f && !(ang < b.Size && Vector3.Dot(rel, nrm) > 0f))
                                c = Color.Lerp(c, Color.Lerp(b.A, Color.white, 0.3f), 0.75f * Smooth(1.35f, 1.45f, rr) * (1f - Smooth(1.95f, 2.1f, rr)));
                        }
                        if (ang < b.Size)
                        {
                            float t = ang / b.Size;
                            var rel = (d - bd).normalized;
                            float lit = Mathf.Clamp01(0.25f + 0.85f * Vector3.Dot(rel, sun) + 0.35f * Mathf.Sqrt(1f - t * t));
                            float pat = N3(d * 40f);
                            var bc = Color.Lerp(b.A, b.B, Smooth(0.4f, 0.65f, pat)) * lit;
                            bc += Color.Lerp(b.A, Color.white, 0.5f) * Smooth(0.85f, 1f, t) * 0.35f;
                            c = Color.Lerp(c, bc, Smooth(1f, 0.96f, t));
                        }
                        else if (ang < b.Size * 1.25f) c += b.A * 0.25f * (1f - (ang - b.Size) / (b.Size * 0.25f));
                    }
                    c.a = 1f;
                    px[y * W + x] = c;
                }
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "run_space_" + w.Id };
            tex.wrapModeU = TextureWrapMode.Repeat;
            tex.SetPixels(px);
            tex.Apply(false, false);
            _owned.Add(tex);
            var m = src != null ? new Material(src) : new Material(sh);
            m.hideFlags = HideFlags.DontSave;
            m.mainTexture = tex;
            if (m.HasProperty("_Exposure")) m.SetFloat("_Exposure", 1f);
            if (m.HasProperty("_Tint")) m.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
            if (m.HasProperty("_Mapping")) m.SetFloat("_Mapping", 1f);
            if (m.HasProperty("_Rotation")) m.SetFloat("_Rotation", 0f);
            _owned.Add(m);
            return m;
        }

        // ---- Süsler -----------------------------------------------------------------------------------

        private Dec PickDec(System.Random rng)
        {
            float tot = 0f;
            foreach (var e in _w.Decor) tot += e.w;
            float r = (float)rng.NextDouble() * tot;
            foreach (var e in _w.Decor) { r -= e.w; if (r <= 0f) return e.d; }
            return _w.Decor[0].d;
        }

        private Transform DecRoot(Vector3 at, float scale, float yaw)
        {
            var root = new GameObject("Decor").transform;
            root.SetParent(_world, false);
            root.localPosition = at;
            root.localScale = Vector3.one * scale;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.gameObject.layer = Layer;
            return root;
        }

        /// <summary>Dünyanın bir süs öğesi (kök noktası zemin).</summary>
        private Transform PlaceDec(Dec d, Vector3 at, float scale, System.Random rng)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var w = _w;
            var root = DecRoot(at, scale, R(0f, 360f));
            switch (d)
            {
                case Dec.Tree: Tree(root, Vector3.zero, 1f, 0); break;
                case Dec.Pine: Tree(root, Vector3.zero, 1f, 1); break;
                case Dec.Palm:
                {
                    float tilt = R(-9f, 9f);
                    var top = new Vector3(-Mathf.Sin(tilt * Mathf.Deg2Rad) * 3.4f, 3.4f, 0f);
                    for (int i = 0; i < 4; i++)
                        Prim(PrimitiveType.Cylinder, "Palm", new Vector3(-Mathf.Sin(tilt * Mathf.Deg2Rad) * (0.42f + i * 0.85f), 0.42f + i * 0.85f, 0f), new Vector3(0.26f - i * 0.025f, 0.45f, 0.26f - i * 0.025f), Color.Lerp(w.Trunk, Color.black, (i % 2) * 0.12f), root, new Vector3(0f, 0f, tilt));
                    for (int i = 0; i < 7; i++)
                        Prim(PrimitiveType.Cube, "Frond", top + Quaternion.Euler(0f, i * 51f, 0f) * new Vector3(0f, -0.25f, 0.85f), new Vector3(0.55f, 0.05f, 1.9f), i % 2 == 0 ? w.Leaf : w.Leaf2, root, new Vector3(24f + R(-6f, 6f), i * 51f, 0f));
                    break;
                }
                case Dec.Cactus:
                {
                    var g = Color.Lerp(new Color(0.3f, 0.55f, 0.3f), w.Leaf, 0.3f);
                    float h = R(0.8f, 1.3f);
                    Prim(PrimitiveType.Capsule, "Cactus", new Vector3(0f, 1f * h, 0f), new Vector3(0.5f, 1f * h, 0.5f), g, root);
                    Prim(PrimitiveType.Capsule, "Arm", new Vector3(0.45f, 1.15f * h, 0f), new Vector3(0.3f, 0.42f, 0.3f), g, root);
                    Prim(PrimitiveType.Capsule, "Arm", new Vector3(-0.42f, 0.85f * h, 0f), new Vector3(0.28f, 0.36f, 0.28f), g, root);
                    if (rng.NextDouble() < 0.5) Prim(PrimitiveType.Sphere, "Flower", new Vector3(0f, 2f * h + 0.05f, 0f), Vector3.one * 0.22f, new Color(1f, 0.55f, 0.75f), root);
                    break;
                }
                case Dec.Flowers:
                {
                    var cols = new[] { new Color(1f, 0.55f, 0.7f), new Color(1f, 0.85f, 0.3f), new Color(0.98f, 0.97f, 0.95f), new Color(0.75f, 0.55f, 1f) };
                    var col = cols[rng.Next(cols.Length)];
                    for (int i = 0; i < 7; i++)
                    {
                        var p = new Vector3(R(-0.7f, 0.7f), 0f, R(-0.7f, 0.7f));
                        Prim(PrimitiveType.Sphere, "Bush", p + Vector3.up * 0.1f, new Vector3(0.35f, 0.22f, 0.35f), w.Leaf2, root);
                        Prim(PrimitiveType.Sphere, "Flower", p + Vector3.up * 0.26f, Vector3.one * R(0.14f, 0.2f), col, root);
                    }
                    break;
                }
                case Dec.Hedge:
                {
                    var stone = Color.Lerp(w.Rock, Color.white, 0.2f);
                    Box("Wall", new Vector3(0f, 0.3f, 0f), new Vector3(2.2f, 0.6f, 1.1f), stone, root);
                    Box("Top", new Vector3(0f, 0.63f, 0f), new Vector3(2.35f, 0.08f, 1.25f), Color.Lerp(stone, Color.white, 0.2f), root);
                    for (int i = 0; i < 3; i++)
                        Prim(PrimitiveType.Sphere, "Bush", new Vector3(-0.7f + i * 0.7f, 0.95f, 0f), new Vector3(0.95f, 0.75f, 0.95f), i == 1 ? w.Leaf : w.Leaf2, root);
                    break;
                }
                case Dec.Crystal: Crystals(root, Vector3.zero, R(0.8f, 1.4f), rng, true); break;
                case Dec.Crater: Crater(root, R(1.6f, 3.2f)); break;
                case Dec.Mesa:
                    Prim(PrimitiveType.Sphere, "Rock", new Vector3(0f, 1.4f, 0f), new Vector3(R(2.4f, 3.4f), R(3.4f, 4.6f), R(2.2f, 3f)), w.Rock, root);
                    Prim(PrimitiveType.Sphere, "Rock2", new Vector3(1.2f, 0.5f, 0.6f), new Vector3(1.6f, 1.4f, 1.5f), Color.Lerp(w.Rock, Color.black, 0.15f), root);
                    break;
                case Dec.Rock:
                {
                    var rc = Color.Lerp(w.Rock, Color.black, R(0f, 0.15f));
                    float s = R(0.6f, 1.5f);
                    Prim(PrimitiveType.Sphere, "Rock", Vector3.up * 0.2f * s, new Vector3(s * 1.2f, s * 0.8f, s), rc, root);
                    if (rng.NextDouble() < 0.4) Prim(PrimitiveType.Sphere, "Rock2", new Vector3(s * 0.6f, 0.08f, s * 0.3f), new Vector3(s * 0.5f, s * 0.4f, s * 0.5f), rc, root);
                    if (w.Style == Style.Nature && rng.NextDouble() < 0.35) Prim(PrimitiveType.Sphere, "Bush", new Vector3(-s * 0.5f, 0.1f, -s * 0.3f), new Vector3(0.5f, 0.35f, 0.5f), w.Leaf2, root);
                    break;
                }
                case Dec.Bush:
                    Prim(PrimitiveType.Sphere, "Bush", Vector3.up * 0.25f, new Vector3(R(0.8f, 1.5f), R(0.6f, 0.9f), R(0.8f, 1.4f)), rng.NextDouble() < 0.5 ? w.Leaf : w.Leaf2, root);
                    break;
                case Dec.Puff:
                {
                    int n = rng.Next(3, 6);
                    for (int i = 0; i < n; i++)
                    {
                        float s = R(1f, 2.2f);
                        Prim(PrimitiveType.Sphere, "Puff", new Vector3(R(-1.2f, 1.2f), s * 0.3f, R(-1.2f, 1.2f)), new Vector3(s, s * 0.75f, s), i % 2 == 0 ? w.Leaf : w.Leaf2, root);
                    }
                    break;
                }
                case Dec.Starfish:
                {
                    var g = new GameObject("Starfish");
                    g.layer = Layer;
                    g.transform.SetParent(root, false);
                    g.transform.localPosition = Vector3.up * 0.04f;
                    g.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    g.transform.localScale = new Vector3(1.3f, 1.3f, 0.6f);
                    g.AddComponent<MeshFilter>().sharedMesh = StarMesh();
                    var mr = g.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = MatG(w.Accent, 0.3f);
                    break;
                }
                case Dec.Arch:
                {
                    var rc = Color.Lerp(w.Rock, w.Land, 0.3f);
                    foreach (float sx in new[] { -1.4f, 1.4f })
                        Prim(PrimitiveType.Sphere, "Rock", new Vector3(sx, 1.2f, 0f), new Vector3(1.1f, 2.8f, 1f), rc, root);
                    Prim(PrimitiveType.Sphere, "Rock", new Vector3(0f, 2.5f, 0f), new Vector3(4f, 1.1f, 1.1f), rc, root);
                    break;
                }
            }
            return root;
        }

        /// <summary>Engelin kökü altına süs (engel çarpınca birlikte sarsılır).</summary>
        private void PlaceDecAt(Dec d, Transform parent, float scale, RunItem it)
        {
            var t = PlaceDec(d, Vector3.zero, scale, new System.Random(Mathf.RoundToInt(it.S * 10f) + it.Lane));
            t.SetParent(parent, false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
        }

        /// <summary>Kristal kümesi: altıgen gövdeli sivri kristaller, hafif ışıldar; isteğe bağlı kaya taban.</summary>
        private void Crystals(Transform root, Vector3 at, float k, System.Random rng, bool withBase)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var w = _w;
            if (withBase) Prim(PrimitiveType.Sphere, "Rock", at + new Vector3(0f, 0.1f, 0f) * k, new Vector3(1.4f, 0.5f, 1.2f) * k, Color.Lerp(w.Rock, Color.black, 0.15f), root);
            int n = rng.Next(3, 6);
            for (int i = 0; i < n; i++)
            {
                var col = rng.NextDouble() < 0.7 ? w.Accent : w.Accent2;
                float h = i == 0 ? R(1.3f, 1.8f) : R(0.6f, 1.2f);
                var g = new GameObject("Crystal");
                g.layer = Layer;
                g.transform.SetParent(root, false);
                g.transform.localPosition = at + new Vector3(i == 0 ? 0f : R(-0.45f, 0.45f), 0.15f, i == 0 ? 0f : R(-0.4f, 0.4f)) * k;
                g.transform.localRotation = Quaternion.Euler(i == 0 ? R(-6f, 6f) : R(-35f, 35f), R(0f, 360f), i == 0 ? R(-6f, 6f) : R(-35f, 35f));
                g.transform.localScale = new Vector3(0.36f, h, 0.36f) * k;
                g.AddComponent<MeshFilter>().sharedMesh = CrystalMesh();
                var mr = g.AddComponent<MeshRenderer>();
                mr.sharedMaterial = MatE(col, col * 0.32f, 0.92f);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }

        /// <summary>Krater: çanak, kabarık kenar; neon dünyada kenarı ışıldar.</summary>
        private void Crater(Transform root, float r)
        {
            var g = new GameObject("Crater");
            g.layer = Layer;
            g.transform.SetParent(root, false);
            g.transform.localScale = new Vector3(r, r, r);
            g.AddComponent<MeshFilter>().sharedMesh = CraterMesh();
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MatT(Color.Lerp(_w.Land, Color.black, 0.08f), _w.Ground, 0.06f, 0f, 1f);
            mr.receiveShadows = true;
            if (_w.GlowCraters)
            {
                var ring = new GameObject("CraterGlow");
                ring.layer = Layer;
                ring.transform.SetParent(root, false);
                ring.transform.localPosition = Vector3.up * 0.02f;
                ring.transform.localScale = new Vector3(r, r, r);
                ring.AddComponent<MeshFilter>().sharedMesh = RingMesh();
                ring.AddComponent<MeshRenderer>().sharedMaterial = MatE(_w.Accent, _w.Accent * 0.9f, 0.5f);
            }
        }

        private static Mesh s_crystal, s_crater, s_ring;

        private static Mesh CrystalMesh()
        {
            if (s_crystal != null) return s_crystal;
            var v = new List<Vector3>(); var t = new List<int>();
            const int sides = 6;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var b0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * 0.5f; var b1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * 0.5f;
                var u0 = b0 + Vector3.up * 0.72f; var u1 = b1 + Vector3.up * 0.72f;
                var tip = Vector3.up;
                int c = v.Count;
                v.Add(b0); v.Add(b1); v.Add(u0); v.Add(u1);
                t.Add(c); t.Add(c + 2); t.Add(c + 1); t.Add(c + 1); t.Add(c + 2); t.Add(c + 3);
                c = v.Count;
                v.Add(u0); v.Add(u1); v.Add(tip);
                t.Add(c); t.Add(c + 2); t.Add(c + 1);
            }
            s_crystal = new Mesh { name = "RunCrystal", hideFlags = HideFlags.DontSave };
            s_crystal.SetVertices(v); s_crystal.SetTriangles(t, 0);
            s_crystal.RecalculateNormals(); s_crystal.RecalculateBounds();
            return s_crystal;
        }

        private static Mesh CraterMesh()
        {
            if (s_crater != null) return s_crater;
            const int A = 28, Rn = 12;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= A; i++)
            {
                float a = i * Mathf.PI * 2f / A;
                for (int j = 0; j <= Rn; j++)
                {
                    float r = 1.45f * j / Rn;
                    float y = r < 1f ? -0.22f * (1f - r * r) : 0f;
                    y += 0.16f * Mathf.Exp(-((r - 1f) / 0.16f) * ((r - 1f) / 0.16f));
                    if (j == Rn) y = -0.02f;
                    var p = new Vector3(Mathf.Cos(a) * r, y + 0.02f, Mathf.Sin(a) * r);
                    v.Add(p); uv.Add(new Vector2(p.x, p.z) * 0.5f);
                }
            }
            int row = Rn + 1;
            for (int i = 0; i < A; i++)
                for (int j = 0; j < Rn; j++)
                {
                    int a = i * row + j, b = a + 1, d = a + row, e = d + 1;
                    t.Add(a); t.Add(d); t.Add(b); t.Add(b); t.Add(d); t.Add(e);
                }
            s_crater = new Mesh { name = "RunCrater", hideFlags = HideFlags.DontSave };
            s_crater.SetVertices(v); s_crater.SetUVs(0, uv); s_crater.SetTriangles(t, 0);
            s_crater.RecalculateNormals(); s_crater.RecalculateBounds();
            return s_crater;
        }

        private static Mesh RingMesh()
        {
            if (s_ring != null) return s_ring;
            const int A = 32;
            var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i <= A; i++)
            {
                float a = i * Mathf.PI * 2f / A;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(dir * 0.92f + Vector3.up * 0.16f); v.Add(dir * 1.06f + Vector3.up * 0.16f);
            }
            for (int i = 0; i < A; i++) { int a = i * 2; t.Add(a); t.Add(a + 2); t.Add(a + 1); t.Add(a + 1); t.Add(a + 2); t.Add(a + 3); }
            s_ring = new Mesh { name = "RunRing", hideFlags = HideFlags.DontSave };
            s_ring.SetVertices(v); s_ring.SetTriangles(t, 0);
            s_ring.RecalculateNormals(); s_ring.RecalculateBounds();
            return s_ring;
        }

        /// <summary>Yol kenarı dizileri: fenerler (ışıldayan), ahşap çit.</summary>
        private void Roadside()
        {
            var tr = _track; var w = _w;
            float L = tr.Length;
            if (w.Lamps > 0f)
            {
                int k = 0;
                for (float s = 4f; s < L - 8f; s += w.Lamps, k++)
                {
                    float side = k % 2 == 0 ? -1f : 1f;
                    if (!SolidAround(s)) continue;
                    var r = Root("Lamp", s, side * (PathHalf + 0.95f), 0f);
                    var pole = new Color(0.2f, 0.2f, 0.24f);
                    Prim(PrimitiveType.Cylinder, "LampPole", new Vector3(0f, 1.35f, 0f), new Vector3(0.12f, 1.35f, 0.12f), pole, r);
                    Prim(PrimitiveType.Cylinder, "LampPole", new Vector3(0f, 0.1f, 0f), new Vector3(0.3f, 0.1f, 0.3f), pole, r);
                    Prim(PrimitiveType.Cube, "LampPole", new Vector3(0f, 2.78f, 0f), new Vector3(0.34f, 0.08f, 0.34f), pole, r);
                    Prim(PrimitiveType.Sphere, "LampGlow", new Vector3(0f, 2.98f, 0f), new Vector3(0.3f, 0.36f, 0.3f), new Color(1f, 0.86f, 0.5f), r);
                    Prim(PrimitiveType.Cube, "LampPole", new Vector3(0f, 3.2f, 0f), new Vector3(0.38f, 0.07f, 0.38f), pole, r);
                    var gl = new GameObject("Glow").AddComponent<SpriteRenderer>();
                    gl.gameObject.layer = Layer;
                    gl.transform.SetParent(r, false);
                    gl.transform.localPosition = new Vector3(0f, 2.98f, 0f);
                    gl.sprite = FxKit.Glow;
                    gl.color = new Color(1f, 0.8f, 0.4f, 0.55f);
                    float gk = 1.5f / Mathf.Max(0.001f, FxKit.Glow.bounds.size.x);
                    gl.transform.localScale = Vector3.one * gk;
                    FxKit.MakeAdditive(gl);
                }
            }
            if (w.Fence)
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3? prevT = null, prevM = null; float prevS = -99f;
                    for (float s = 0f; s < L; s += 2.2f)
                    {
                        if (!SolidAround(s) || tr.Surf(s) != RunSurf.Ground) { prevT = null; continue; }
                        float x = side * (PathHalf + 2.1f);
                        var top = tr.Point(s, x, TerrainY(Mathf.Abs(x)) + 0.85f);
                        var mid = tr.Point(s, x, TerrainY(Mathf.Abs(x)) + 0.45f);
                        PrimQ(PrimitiveType.Cube, "Post", tr.Point(s, x, TerrainY(Mathf.Abs(x)) + 0.45f), new Vector3(0.14f, 0.95f, 0.14f), w.Wood, null, Quaternion.Euler(0f, tr.Yaw(s), 0f));
                        if (prevT.HasValue && s - prevS < 2.5f) { Bar("Rail", prevT.Value, top, 0.08f, w.Wood); Bar("Rail", prevM.Value, mid, 0.07f, w.Wood); }
                        prevT = top; prevM = mid; prevS = s;
                    }
                }
            }
        }

        private bool SolidAround(float s)
        {
            for (float d = -2f; d <= 2f; d += 1f)
                if (_track.Surf(Mathf.Clamp(s + d, 0f, _track.Length)) != RunSurf.Ground) return false;
            return true;
        }

        /// <summary>Altta: su (sudaki kayalarla), bulut denizi ya da uzay boşluğu.</summary>
        private void BuildBelow(Vector3 cen, float waterY, System.Random rng)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var w = _w;
            if (w.Below == Below.Water)
            {
                Box("Water", new Vector3(cen.x, waterY, cen.z), new Vector3(1400f, 0.2f, 1400f), w.Water);
                if (w.WaterRocks)
                    for (int i = 0; i < 40; i++)
                    {
                        float s = R(-20f, _track.Length + 20f), x = (rng.NextDouble() < 0.5 ? -1f : 1f) * R(TerrainW + 6f, TerrainW + 60f);
                        var at = _track.Point(s, x, 0f); at.y = waterY;
                        if (NearRoad(at, s, TerrainW + 4f)) continue;
                        float k = R(1.5f, 5f);
                        Prim(PrimitiveType.Sphere, "Rock", at + Vector3.up * k * 0.25f, new Vector3(k * 1.3f, k, k * 1.1f), Color.Lerp(w.Rock, Color.black, R(0f, 0.2f)));
                        if (rng.NextDouble() < 0.4) Prim(PrimitiveType.Sphere, "Bush", at + Vector3.up * k * 0.7f, new Vector3(k * 0.6f, k * 0.3f, k * 0.6f), w.Leaf2);
                    }
            }
            else if (w.Below == Below.Clouds)
            {
                var sea = new GameObject("CloudSea");
                Box("CloudSea", new Vector3(cen.x, waterY, cen.z), new Vector3(1400f, 0.2f, 1400f), w.Water);
                for (int i = 0; i < 70; i++)
                {
                    float s = R(-30f, _track.Length + 30f), x = (rng.NextDouble() < 0.5 ? -1f : 1f) * R(TerrainW - 6f, TerrainW + 70f);
                    var at = _track.Point(s, x, 0f); at.y = waterY + R(0f, 3f);
                    float k = R(5f, 12f);
                    Prim(PrimitiveType.Sphere, "Puff", at, new Vector3(k * 1.4f, k * 0.6f, k), rng.NextDouble() < 0.5 ? w.FarCol : Color.Lerp(w.FarCol, w.Haze, 0.4f));
                }
                Kill(sea);
            }
        }

        // ---- Dünya seçici (Test listesi) --------------------------------------------------------------

        /// <summary>Koşudan önce gezegen seçimi: 9 gezegen resmi ve adı; seçince koşu o dünyada başlar.</summary>
        public static GameObject ShowWorldPicker(Action<int> pick, Action back)
        {
            var go = new GameObject("RunWorldPicker", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 970;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(HudView.RefWidth, HudView.RefHeight);
            scaler.matchWidthOrHeight = UiAspect.Match;
            go.AddComponent<GraphicRaycaster>();
            var ui = UiFactory.Stretch(UiFactory.Rect("Root", go.transform));
            var bg = UiFactory.Image("Bg", ui, null, new Color(0.06f, 0.08f, 0.16f, 0.94f));
            UiFactory.Stretch(bg.rectTransform);
            var title = Ui1.Label("Title", ui, Loc.T("run.pickworld"), 64, Color.white);
            UiFactory.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -200f), new Vector2(1000f, 100f));
            for (int i = 0; i < WorldCount; i++)
            {
                int idx = i;
                int col = i % 3, row = i / 3;
                var pos = new Vector2((col - 1) * 330f, 520f - row * 540f);
                var b = UiFactory.SpriteButton("World" + i, ui, null, new Vector2(300f, 500f), () => { Kill(go); pick?.Invoke(idx); });
                b.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.06f);
                UiFactory.Place((RectTransform)b.transform, new Vector2(0.5f, 0.5f), pos, new Vector2(300f, 500f));
                var img = UiFactory.Image("Planet", b.transform, SpecialArt.V6("globe/g" + i), Color.white);
                img.preserveAspect = true; img.raycastTarget = false;
                UiFactory.Place(img.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -215f), new Vector2(240f, 420f));
                var t = Ui1.Label("Name", b.transform, WorldName(i), 34, Color.white);
                UiFactory.Place(t.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(300f, 60f));
                t.enableAutoSizing = true; t.fontSizeMin = 22; t.fontSizeMax = 34;
                PressFeedback.Attach(b, null, 80f, 120f);
            }
            Ui1.Button("Back", ui, Loc.T("btn.home"), false, new Vector2(0.5f, 0f), new Vector2(0f, 170f), new Vector2(420f, 120f), () => { Kill(go); back?.Invoke(); });
            return go;
        }
    }
}
