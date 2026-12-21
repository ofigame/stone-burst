using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-13 modüler sahne kiti (kullanıcı: "arkaplanların ortak noktalarını çıkartalım ... 100 değil belki 30 parça olur").
    /// Sahne tek resim yerine katmanlardan kurulur: gökyüzü, uzak plan, orta plan, zemin, süsler ve kodla renk/ışık havası.
    /// Katmanlar farklı hızda kayar (paralaks). Görseller Resources/Platform/Kit/&lt;kit&gt; (ChatGPT paftaları
    /// docs/varliklar/platform/kaynak/kit, plan Logs/oyun_yazarligi/platform_sahne_kiti_mavi_liman.md).
    /// </summary>
    public sealed class PlatformScene
    {
        public string Id, Kit = "Liman", Sky, Far, Mid, Ground, Mood = "";
        /// <summary>Süsler: görsel adı, silah yuvasına (C) göre x, dünya birimi yükseklik.</summary>
        public (string Name, float X, float H)[] Props = new (string, float, float)[0];

        /// <summary>Tam arka plan kipi (kullanıcı 2026-12-13: "bütün arkaplanları iste, engelleri ve çözüm parçalarını ayrı al"):
        /// Resources/Platform/&lt;Kit&gt;/&lt;Bg&gt; tek dikey manzara; zemin şeridi (Ground), engel ve çözüm parçaları ayrı.</summary>
        public string Bg;
        /// <summary>Manzaranın yürüme çizgisinin altında kalan payı (alttan oran; zemin şeridinin arkası).</summary>
        public float BgWalk = 0.22f;

        public static PlatformScene Full(string id, string bg, float walk, string ground, string mood, params (string, float, float)[] props)
            => new PlatformScene(id, null, null, null, ground, mood, props) { Bg = bg, BgWalk = walk };

        /// <summary>Mavi Liman tam arka planları (ChatGPT, docs/varliklar/platform/kaynak/liman_bg; ölçüler o resimlerden).</summary>
        public static readonly PlatformScene[] LimanBg =
        {
            Full("01_baslangic_iskelesi", "bg01", 0.36f, "ground_wood", ""),
        };

        public PlatformScene(string id, string sky, string far, string mid, string ground, string mood, params (string, float, float)[] props)
        { Id = id; Sky = sky; Far = far; Mid = mid; Ground = ground; Mood = mood ?? ""; Props = props; }

        /// <summary>Mavi Liman'ın 10 alt ortamı (her biri 10 bölüm).</summary>
        public static readonly PlatformScene[] Liman =
        {
            new PlatformScene("01_baslangic_iskelesi", "sky_day", "far_sea", "mid_pier", "ground_wood", "", ("prop_ring", -470f, 250f), ("prop_rope", 400f, 95f), ("prop_gull", 560f, 215f)),
            new PlatformScene("02_yuk_depolari", "sky_day", "far_town", "mid_depot", "ground_concrete", "", ("prop_crate", -480f, 130f), ("prop_barrel", -610f, 120f), ("prop_barrier", 440f, 105f)),
            new PlatformScene("03_balikci_rihtimi", "sky_fog", "far_sea", "mid_pier", "ground_wood", "fog", ("prop_net", -470f, 90f), ("prop_barrel", 400f, 120f), ("prop_lamp", 560f, 360f)),
            new PlatformScene("04_eski_tersane", "sky_fog", "far_industry", "mid_yard", "ground_metal", "fog", ("prop_anchor", -470f, 215f), ("prop_pipe", 440f, 100f)),
            new PlatformScene("05_kiyi_kayaliklari", "sky_day", "far_cliff", null, "ground_rock", "", ("prop_crystal", -470f, 120f), ("prop_gull", 440f, 215f)),
            new PlatformScene("06_deniz_magaralari", "sky_cave", null, "mid_cave", "ground_cave", "cave", ("prop_crystal", -470f, 165f), ("prop_crystal", 440f, 120f)),
            new PlatformScene("07_su_tesisi", "sky_day", "far_industry", "mid_plant", "ground_metal", "", ("prop_pipe", -470f, 100f), ("prop_barrier", 440f, 105f)),
            new PlatformScene("08_firtina_mendiregi", "sky_storm", "far_sea", "mid_pier", "ground_concrete", "storm", ("prop_bollard", -470f, 100f), ("prop_bollard", 440f, 100f)),
            new PlatformScene("09_acik_deniz_terminali", "sky_day", "far_town", "mid_terminal", "ground_concrete", "", ("prop_crate", -470f, 130f), ("prop_lamp", 440f, 360f)),
            new PlatformScene("10_buyuk_liman_cikisi", "sky_day", "far_sea", "mid_terminal", "ground_concrete", "sunset", ("prop_bollard", -470f, 100f), ("prop_gull", 440f, 215f)),
        };
    }

    public sealed partial class PlatformStage
    {
        /// <summary>Kurulacak kit sahnesi (null → P01 orman resmi). Create'ten önce verilir.</summary>
        public static PlatformScene Scene;

        // Dünya ölçüleri (birim = 1080 px maket pikseli, yürüme çizgisi y = 0).
        private const float KitHorizon = 300f;     // gökyüzü ufku ve uzak planın tabanı
        private const float KitSkyH = 2900f;
        private const float KitFarW = 2600f, KitMidW = 2400f, KitGroundW = 2700f;
        private const float KitGroundWalk = 0.13f; // zemin şeridinde yürüme çizgisi (üstten oran)
        private const float KitMidBase = 12f;      // orta planın düz tabanı zeminin arkasına girer

        private readonly List<(RectTransform Layer, float Par)> _kitPar = new List<(RectTransform, float)>();

        /// <summary>Gökyüzü ufkunun üstten oranı (ölçüm: gün 0,621, sis 0,619, fırtına 0,637, mağara 0,738).</summary>
        private static float SkyHorizon(string sky) => sky == "sky_cave" ? 0.738f : sky == "sky_storm" ? 0.637f : 0.62f;

        /// <summary>Zemin şeridinin altındaki boşluk rengi (şeridin alt kenarı ölçümünün koyusu).</summary>
        private static Color UnderColor(string g)
        {
            switch (g)
            {
                case "ground_wood": return new Color(0.07f, 0.22f, 0.32f, 1f);
                case "ground_concrete": return new Color(0.25f, 0.25f, 0.29f, 1f);
                case "ground_rock": return new Color(0.2f, 0.15f, 0.2f, 1f);
                case "ground_cave": return new Color(0.08f, 0.12f, 0.19f, 1f);
                default: return new Color(0.13f, 0.16f, 0.22f, 1f);
            }
        }

        /// <summary>Havaya göre katman tonu: gök, uzak, orta, zemin+süs.</summary>
        private static Color[] MoodTints(string mood)
        {
            var w = Color.white;
            switch (mood)
            {
                case "fog": return new[] { w, new Color(0.9f, 0.93f, 0.97f, 0.75f), new Color(0.88f, 0.92f, 0.96f, 1f), new Color(0.93f, 0.95f, 0.98f, 1f) };
                case "storm": var s = new Color(0.55f, 0.6f, 0.75f, 1f); return new[] { w, s, s, new Color(0.66f, 0.7f, 0.82f, 1f) };
                case "cave": var c = new Color(0.78f, 0.9f, 1f, 1f); return new[] { w, c, c, c };
                case "sunset": var u = new Color(1f, 0.88f, 0.74f, 1f); return new[] { new Color(1f, 0.82f, 0.68f, 1f), u, u, new Color(1f, 0.93f, 0.84f, 1f) };
                default: return new[] { w, w, w, w };
            }
        }

        private RectTransform KitLayer(string name, float par)
        {
            var rt = UiFactory.Rect(name, _world);
            rt.anchorMin = rt.anchorMax = Vector2.zero; rt.pivot = Vector2.zero; rt.sizeDelta = Vector2.zero;
            _kitPar.Add((rt, par));
            return rt;
        }

        /// <summary>Yatay döşer: bir düz bir aynalı (kenarlar birleşir), taban y'de.</summary>
        private void KitTiles(RectTransform layer, string sprite, float w, float y, float pivotY, Color tint)
        {
            for (int i = -3; i <= 4; i++)
            {
                var t = Pic("Tile", layer, sprite, w + 2f, new Vector2(0.5f, pivotY), out var img);
                t.anchoredPosition = new Vector2(C + i * w, y);
                if ((i & 1) != 0) t.localScale = new Vector3(-1f, 1f, 1f);
                img.color = tint;
            }
        }

        private void BuildKit(PlatformScene sc)
        {
            var tint = MoodTints(sc.Mood);
            string d = "Kit/" + sc.Kit + "/";
            if (sc.Bg != null) BuildFullBg(sc, tint);
            else
            {

            // Gökyüzü: kamerayla neredeyse birlikte gider; ufku KitHorizon'da.
            var sky = KitLayer("KitSky", 0.95f);
            var ss = Spr(d + sc.Sky);
            float skyW = ss != null ? KitSkyH * ss.rect.width / ss.rect.height : 4000f;
            var s0 = Pic("Sky", sky, d + sc.Sky, skyW, new Vector2(0.5f, 1f - SkyHorizon(sc.Sky)), out var simg);
            s0.anchoredPosition = new Vector2(C, KitHorizon);
            simg.color = tint[0];

            if (sc.Far != null) KitTiles(KitLayer("KitFar", 0.7f), d + sc.Far, KitFarW, KitHorizon - 8f, 0f, tint[1]);
            if (sc.Mid != null) KitTiles(KitLayer("KitMid", 0.35f), d + sc.Mid, KitMidW, KitMidBase - 40f, 0f, tint[2]);
            if (sc.Mood == "fog")
            {
                var fog = UiFactory.Image("KitFog", _world, KatKat.View.FxKit.Glow, new Color(0.92f, 0.95f, 1f, 0.35f));
                fog.raycastTarget = false;
                var frt = fog.rectTransform;
                frt.anchorMin = frt.anchorMax = Vector2.zero; frt.pivot = new Vector2(0.5f, 0.5f);
                frt.sizeDelta = new Vector2(9000f, 700f);
                frt.anchoredPosition = new Vector2(C, 260f);
            }

            }

            // Zemin: altında koyu boşluk, üstünde döşenmiş şerit; yürüme çizgisi y = 0.
            var under = UiFactory.Image("Under", _world, null, UnderColor(sc.Ground) * tint[3]);
            under.raycastTarget = false;
            var urt = under.rectTransform;
            urt.anchorMin = urt.anchorMax = Vector2.zero; urt.pivot = new Vector2(0.5f, 1f);
            urt.sizeDelta = new Vector2(9000f, 3000f);
            var gs = Spr(d + sc.Ground);
            float gH = gs != null ? KitGroundW * gs.rect.height / gs.rect.width : 220f;
            urt.anchoredPosition = new Vector2(C, -(1f - KitGroundWalk) * gH + 6f);
            // Köprü engelinde (PlatformStage.Bridge) şerit kırık iskele paftasının (DeckL–DeckR) iki yanında kesilir.
            for (int i = -3; i <= 4; i++)
            {
                var g = Pic("Ground", _world, d + sc.Ground, KitGroundW + 1f, new Vector2(0.5f, 1f - KitGroundWalk), out var gimg);
                float gx = C + i * KitGroundW;
                if (_bridge) gx = i <= 0 ? DeckL + 12f - KitGroundW * 0.5f + i * KitGroundW : DeckR - 12f + KitGroundW * 0.5f + (i - 1) * KitGroundW;
                g.anchoredPosition = new Vector2(gx, 0f);
                if ((i & 1) != 0) g.localScale = new Vector3(-1f, 1f, 1f);
                gimg.color = tint[3];
            }
            if (_bridge) BuildBridge(d + sc.Ground, gH, tint[3]);

            foreach (var p in sc.Props)
            {
                var ps = Spr(d + p.Name);
                float w = ps != null ? p.H * ps.rect.width / ps.rect.height : p.H;
                var rt = Pic("Prop", _world, d + p.Name, w, new Vector2(0.5f, 0.03f), out var pimg);
                rt.anchoredPosition = new Vector2(C + p.X, 0f);
                pimg.color = tint[3];
            }

            if (sc.Mood == "storm" || sc.Mood == "cave")
            {
                // Hafif kararma (işçi ve silah bunun önünde kalır: sonra kurulur).
                var dim = UiFactory.Image("KitDim", _world, null, sc.Mood == "storm" ? new Color(0.05f, 0.07f, 0.16f, 0.22f) : new Color(0.02f, 0.06f, 0.1f, 0.15f));
                dim.raycastTarget = false;
                var drt = dim.rectTransform;
                drt.anchorMin = drt.anchorMax = Vector2.zero; drt.pivot = new Vector2(0.5f, 0.5f);
                drt.sizeDelta = new Vector2(9000f, 9000f);
                drt.anchoredPosition = new Vector2(C, 0f);
            }
        }

        // ---- Tam arka plan -------------------------------------------------------------------------------------------------

        private const float BgW = 1600f;
        private PlatformScene _fullBg;
        private Sprite _bgSprite;

        /// <summary>Manzara (zeminsiz; kullanıcı: "platformlarda ayrı parça olmalı arkaplanla bir olmamalı"): yavaş kayan katman,
        /// alt BgBelow kısmı zemin şeridinin arkasında kalır; bir düz bir aynalı döşenir.</summary>
        private void BuildFullBg(PlatformScene sc, Color[] tint)
        {
            _fullBg = sc;
            string path = sc.Kit + "/" + sc.Bg;
            _bgSprite = Spr(path);
            var layer = KitLayer("KitBg", 0.3f);
            for (int i = -3; i <= 3; i++)
            {
                var t = Pic("Bg", layer, path, BgW + 2f, new Vector2(0.5f, sc.BgWalk), out var img);
                t.anchoredPosition = new Vector2(C + i * BgW, 0f);
                if ((i & 1) != 0) t.localScale = new Vector3(-1f, 1f, 1f);
                img.color = tint[0];
            }
        }

        /// <summary>Paralaks: katman, kameranın C'den uzaklaşmasının Par katı kadar onunla gider.</summary>
        private void KitCamera(float cx)
        {
            for (int i = 0; i < _kitPar.Count; i++) _kitPar[i].Layer.anchoredPosition = new Vector2((cx - C) * _kitPar[i].Par, 0f);
        }
    }
}
