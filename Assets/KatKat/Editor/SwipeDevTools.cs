using System.IO;
using KatKat.Core;
using KatKat.Game;
using KatKat.UI;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// Master V2 A1 editör araçları (2026-12-11):
    /// - <c>Resources/SwipeDev</c> içe aktarma ayarları (Sprite, mipmap yok, saydamlık; çerçeve 9-dilim).
    /// - Yayın (geliştirme dışı) derlemede prototip klasörü derleme süresince Resources dışına alınır (D9: prototip yalnız
    ///   geliştirme sürümünde); derleme bitince ya da editör açılınca geri konur.
    /// - "Kat Kat/Yeni mod" menüsü: newSwipeMode aç/kapa, A1 ekran görüntüleri.
    /// </summary>
    public sealed class SwipeDevImporter : AssetPostprocessor
    {
        public const string Folder = "Assets/KatKat/Resources/SwipeDev";
        /// <summary>Level Art konseptleri (K1, 2026-12-12): yalnız geliştirme/test yapısında, ekranda TASLAK; nihailer SwipeArt'ta.</summary>
        public const string DraftFolder = "Assets/KatKat/Resources/SwipeDraft";

        private void OnPreprocessTexture()
        {
            var ap = assetPath.Replace('\\', '/');
            if (!ap.StartsWith(Folder + "/") && !ap.StartsWith(DraftFolder + "/") && !ap.StartsWith("Assets/KatKat/Resources/SwipeArt/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.sRGBTexture = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            // Arayüz parçaları sıkıştırılmaz: blok sıkıştırma saydam kenarlarda beyaz kırıntı bırakıyordu.
            ti.textureCompression = Path.GetFileName(assetPath).StartsWith("bg_") ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = Path.GetFileName(assetPath).StartsWith("bg_") ? 2048 : 1024;
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(s);
            // Çerçeve köşe süslerini koruyan 9-dilim (1024 kaynakta yaklaşık 170 px).
            ti.spriteBorder = Border(Path.GetFileNameWithoutExtension(assetPath));
        }

        /// <summary>9-dilim kenarları (sol, alt, sağ, üst; kırpılmış görsel pikseli). Panel: alttaki kristal süsü dilimin altında kalır.</summary>
        public static Vector4 Border(string name)
        {
            switch (name)
            {
                case "board_frame_purple": return new Vector4(170, 170, 170, 170);
                case "goal_card_empty": return new Vector4(84, 136, 84, 84); // köşe yarıçapı ~80 px: dilim köşeyi kesmesin
                case "button_primary_normal":
                case "button_primary_pressed":
                case "button_secondary_pressed": return new Vector4(200, 0, 200, 0);
                // Batch09 (3D konsept kırpımları; gömülü yazı/simge silindi)
                case "b09_board_frame": return new Vector4(100, 100, 100, 100);
                case "b09_btn_normal":
                case "b09_btn_pressed":
                case "b09_btn_disabled":
                case "b09_btn_purple":
                case "b09_btn_gold": return new Vector4(62, 0, 62, 0);
                case "b09_progress_track": return new Vector4(160, 0, 30, 0);
                case "b09_progress_fill": return new Vector4(24, 0, 24, 0);
                // Level Art 01 kenar (290×123): uç tuğla + yuvarlak kapak korunur, orta tuğla (93–197 px) tekrarlanır.
                case "edge_top": return new Vector4(93, 0, 93, 0);
                default: return Vector4.zero;
            }
        }
    }

    public sealed class SwipeDevBuildGuard : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public const string Parked = "Assets/KatKat/SwipeDevParked";
        public const string DraftParked = "Assets/KatKat/SwipeDraftParked";
        public int callbackOrder => -100;

        public void OnPreprocessBuild(BuildReport report)
        {
            bool dev = (report.summary.options & BuildOptions.Development) != 0;
            // iOS test yapısı ("-katkatTestGold 1", App Store'a gönderilmez) yeni modu açık çalıştırır; prototip görseller gerekli
            // (2026-12-12 kullanıcı: TestFlight'ta "arkaplanlar yok efektler yok, sadece taşlar ve kasalar var").
            bool testGold = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-katkatTestGold") is int i && i >= 0
                && i + 1 < System.Environment.GetCommandLineArgs().Length && System.Environment.GetCommandLineArgs()[i + 1] == "1";
            // Windows exe yalnız yerel deneme, mağazaya gitmez (kullanıcı 2026-12-12: "exede arkaplanlar yok konsept ailesinde").
            bool windows = report.summary.platform == BuildTarget.StandaloneWindows64 || report.summary.platform == BuildTarget.StandaloneWindows;
            if (dev || testGold || windows) return;
            // Level Art taslakları (K1): mağaza yapısına kesinlikle girmez.
            if (AssetDatabase.IsValidFolder(SwipeDevImporter.DraftFolder))
            {
                string derr = AssetDatabase.MoveAsset(SwipeDevImporter.DraftFolder, DraftParked);
                if (!string.IsNullOrEmpty(derr)) throw new BuildFailedException("Taslak klasörü yayın derlemesinden çıkarılamadı: " + derr);
                Debug.Log("[KatKat] Yayın derlemesi: Resources/SwipeDraft taslakları derleme dışı.");
            }
            if (!AssetDatabase.IsValidFolder(SwipeDevImporter.Folder)) return;
            string err = AssetDatabase.MoveAsset(SwipeDevImporter.Folder, Parked);
            if (!string.IsNullOrEmpty(err)) throw new BuildFailedException("Prototip klasörü yayın derlemesinden çıkarılamadı: " + err);
            Debug.Log("[KatKat] Yayın derlemesi: Resources/SwipeDev prototipleri derleme dışı.");
        }

        public void OnPostprocessBuild(BuildReport report) => Restore();

        [InitializeOnLoadMethod]
        private static void RestoreOnLoad() => EditorApplication.delayCall += () => { if (!BuildPipeline.isBuildingPlayer) Restore(); };

        public static void Restore()
        {
            if (AssetDatabase.IsValidFolder(DraftParked) && !AssetDatabase.IsValidFolder(SwipeDevImporter.DraftFolder))
            {
                string derr = AssetDatabase.MoveAsset(DraftParked, SwipeDevImporter.DraftFolder);
                if (!string.IsNullOrEmpty(derr)) Debug.LogError("[KatKat] SwipeDraft geri konamadı: " + derr);
            }
            if (!AssetDatabase.IsValidFolder(Parked) || AssetDatabase.IsValidFolder(SwipeDevImporter.Folder)) return;
            string err = AssetDatabase.MoveAsset(Parked, SwipeDevImporter.Folder);
            if (!string.IsNullOrEmpty(err)) Debug.LogError("[KatKat] SwipeDev geri konamadı: " + err);
        }
    }

    public static class SwipeMenu
    {
        private const string Toggle = "Kat Kat/Yeni mod/newSwipeMode (kaydırma modu)";

        [MenuItem(Toggle)]
        private static void Flip() => SwipeMode.Set(!SwipeMode.On);

        [MenuItem(Toggle, true)]
        private static bool FlipCheck() { Menu.SetChecked(Toggle, SwipeMode.On); return true; }

        [MenuItem("Kat Kat/Yeni mod/A1 ekran görüntüleri")]
        public static void CaptureA1()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const string dir = "swipe_a1";
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, dir));
            var notch = new Rect(0f, 0.018f, 1f, 1f - 0.018f - 0.045f); // 19.5:9 çentik + alt çubuk
            var nine = SwipeA1Variant(9, 9, "RWBPT");
            try
            {
                Shot($"{dir}/01_telefon_16x9_1080x1920.png", 1080, 1920, null, 2.625f, null, false);
                Shot($"{dir}/02_telefon_19.5x9_1080x2340.png", 1080, 2340, notch, 2.625f, null, false);
                Shot($"{dir}/03_tablet_4x3_1620x2160.png", 1620, 2160, null, 2f, null, false);
                Shot($"{dir}/04_tablet_ipad_2048x2732.png", 2048, 2732, null, 2f, null, false);
                Shot($"{dir}/05_telefon_hedef_karti.png", 1080, 2340, notch, 2.625f, null, true);
                Shot($"{dir}/06_telefon_duraklat.png", 1080, 2340, notch, 2.625f, s => s.OpenPause(), false);
                Shot($"{dir}/07_telefon_cikis_onayi.png", 1080, 2340, notch, 2.625f, s => s.OpenConfirmForCapture(), false);
                Shot($"{dir}/08_telefon_9sutun_9x9.png", 1080, 2340, notch, 2.625f, null, false, nine);
                Shot($"{dir}/09_tablet_9sutun_9x9.png", 1620, 2160, null, 2f, null, false, nine);
                Shot($"{dir}/10_telefon_8sutun_8x9.png", 1080, 1920, null, 2.625f, null, false, SwipeA1Variant(8, 9, "RWBPT"));
            }
            finally
            {
                SwipeScreen.CaptureSize = null;
                SwipeScreen.CaptureDensity = null;
                SwipeMode.Override = null;
            }
            Debug.Log("[KatKat] A1 ekran görüntüleri: " + Path.GetFullPath(Path.Combine(PeelCapture.OutDir, dir)));
        }

        [MenuItem("Kat Kat/Yeni mod/A2 ekran görüntüleri")]
        public static void CaptureA2()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const string dir = "swipe_a2";
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, dir));
            var notch = new Rect(0f, 0.018f, 1f, 1f - 0.018f - 0.045f);
            SwipeScreenData L(int n) => GameController.SwipeData(GameController.LoadSwipeLevel(n), 0);
            try
            {
                Shot($"{dir}/01_bolum1_baslangic.png", 1080, 2340, notch, 2.625f, null, false, L(1));
                Shot($"{dir}/02_bolum1_ilk_kaydirma_roket.png", 1080, 2340, notch, 2.625f, s => s.ApplyForCapture(new KatKat.Core.Swipe.SwPos(3, 3), new KatKat.Core.Swipe.SwPos(4, 3)), false, L(1));
                Shot($"{dir}/03_bolum2_kasalar.png", 1080, 2340, notch, 2.625f, null, false, L(2));
                Shot($"{dir}/04_bolum3_hedef_karti.png", 1080, 2340, notch, 2.625f, null, true, L(3));
                Shot($"{dir}/05_bolum3_bomba.png", 1080, 2340, notch, 2.625f, s => s.ApplyForCapture(new KatKat.Core.Swipe.SwPos(2, 3), new KatKat.Core.Swipe.SwPos(3, 3)), false, L(3));
                Shot($"{dir}/06_kazanma.png", 1080, 2340, notch, 2.625f, s => s.ShowEnd(true), false, L(1));
                Shot($"{dir}/07_kaybetme.png", 1080, 2340, notch, 2.625f, s => s.ShowEnd(false), false, L(1));
                Shot($"{dir}/08_tablet_bolum3.png", 1620, 2160, null, 2f, null, false, L(3));
            }
            finally
            {
                SwipeScreen.CaptureSize = null;
                SwipeScreen.CaptureDensity = null;
                SwipeMode.Override = null;
            }
            Debug.Log("[KatKat] A2 ekran görüntüleri: " + Path.GetFullPath(Path.Combine(PeelCapture.OutDir, dir)));
        }

        /// <summary>Master V2 A3: yeni özel güçler, engeller ve can aşamaları (Logs/captures/swipe_a3).</summary>
        public static void CaptureA3()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const string dir = "swipe_a3";
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, dir));
            var notch = new Rect(0f, 0.018f, 1f, 1f - 0.018f - 0.045f);
            SwipeScreenData L(int n) => GameController.SwipeData(GameController.LoadSwipeLevel(n), 0);
            SwipeScreenData Showcase()
            {
                var lv = KatKat.Core.Swipe.SwLevelParser.Parse("id=990\ntitle=Vitrin\nsize=7x8\ncolors=RWBT\nmoves=20\ngoals=steel:1,ice:2,cage:1,chest:1\n" +
                    "specials=rocket,bomb,prism,hunter,lightning,vortex\nhp=wood:2,steel:3,ice:2,icecrate:2,cage:3,chest:2\nstars=100,200,300\nseed=99\ngrid:\n" +
                    string.Join("\n", System.Linq.Enumerable.Repeat(".......", 8)));
                var d = GameController.SwipeData(lv, 0);
                d.Engine.SetBoardForTest(new[]
                {
                    "hRvWbBpTuRlWxB",
                    "RWBTRWB",
                    "BTRWBTR",
                    "kWsjcBk",
                    "RWiBbTiRWB",
                    "BTggBTR",
                    "RWggRWB",
                    "BTRWBTR",
                });
                return d;
            }
            var P = new System.Func<int, int, KatKat.Core.Swipe.SwPos>((r, c) => new KatKat.Core.Swipe.SwPos(r, c));
            try
            {
                Shot($"{dir}/01_vitrin_ozel_ve_engeller.png", 1080, 2340, notch, 2.625f, null, false, Showcase());
                Shot($"{dir}/02_vitrin_bomba_sonrasi_can_asamalari.png", 1080, 2340, notch, 2.625f, s => s.ApplyForCapture(P(4, 3), P(4, 3)), false, Showcase());
                Shot($"{dir}/03_bolum4_buz.png", 1080, 2340, notch, 2.625f, null, false, L(4));
                Shot($"{dir}/04_bolum5_hazir_birlesim.png", 1080, 2340, notch, 2.625f, null, false, L(5));
                Shot($"{dir}/05_bolum5_roket_bomba_sonrasi.png", 1080, 2340, notch, 2.625f, s => s.ApplyForCapture(P(2, 2), P(2, 3)), false, L(5));
                Shot($"{dir}/06_bolum6_celik.png", 1080, 2340, notch, 2.625f, null, false, L(6));
                Shot($"{dir}/07_bolum8_kafes.png", 1080, 2340, notch, 2.625f, null, false, L(8));
                Shot($"{dir}/08_bolum10_hazine.png", 1080, 2340, notch, 2.625f, null, false, L(10));
                Shot($"{dir}/09_bolum8_hedef_karti.png", 1080, 2340, notch, 2.625f, null, true, L(8));
            }
            finally
            {
                SwipeScreen.CaptureSize = null;
                SwipeScreen.CaptureDensity = null;
                SwipeMode.Override = null;
            }
            Debug.Log("[KatKat] A3 ekran görüntüleri: " + Path.GetFullPath(Path.Combine(PeelCapture.OutDir, dir)));
        }

        /// <summary>A4 fizik prototipleri: su, su rotası, kum, lav/kaya, portal, iki aşama (Logs/captures/swipe_a4).</summary>
        [MenuItem("KatKat/Kaydırma modu/A4 ekran görüntüleri")]
        public static void CaptureA4()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const string dir = "swipe_a4";
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, dir));
            var notch = new Rect(0f, 0.018f, 1f, 1f - 0.018f - 0.045f);
            SwipeScreenData L(int n) => GameController.SwipeData(GameController.LoadSwipeLevel(n), 0);
            try
            {
                Shot($"{dir}/01_su_baslangic.png", 1080, 2340, notch, 2.625f, null, false, L(1001));
                Shot($"{dir}/02_su_tikac_ustunde.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(1), false, L(1001));
                Shot($"{dir}/03_su_cikisa_akiyor.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(10, e => e.CollectedWater > 0 || e.Goals[0].Remaining <= 4), false, L(1001));
                Shot($"{dir}/04_su_rotasi.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(1), false, L(1002));
                Shot($"{dir}/05_kum.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(1), false, L(1003));
                Shot($"{dir}/06_lav_kaya.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(10, e => HasRock(e) || e.Goals[0].Remaining <= 4), false, L(1004));
                Shot($"{dir}/07_portal.png", 1080, 2340, notch, 2.625f, null, false, L(1005));
                Shot($"{dir}/08_portal_sonrasi.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(2), false, L(1005));
                Shot($"{dir}/09_iki_asama_ikinci_tahta.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(30, e => e.Phase > 0), false, L(1006));
                Shot($"{dir}/10_su_hedef_karti.png", 1080, 2340, notch, 2.625f, null, true, L(11));
            }
            finally
            {
                SwipeScreen.CaptureSize = null;
                SwipeScreen.CaptureDensity = null;
                SwipeMode.Override = null;
            }
            Debug.Log("[KatKat] A4 ekran görüntüleri: " + Path.GetFullPath(Path.Combine(PeelCapture.OutDir, dir)));
        }

/// <summary>A7 katalog: her odak bandından bir bölüm (Logs/captures/swipe_a7).</summary>
        [MenuItem("KatKat/Kaydırma modu/A7 ekran görüntüleri")]
        public static void CaptureA7()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const string dir = "swipe_a7";
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, dir));
            var notch = new Rect(0f, 0.018f, 1f, 1f - 0.018f - 0.045f);
            SwipeScreenData L(int n) => GameController.SwipeData(GameController.LoadSwipeLevel(n), 0);
            try
            {
                Shot($"{dir}/01_b31_disli.png", 1080, 2340, notch, 2.625f, null, false, L(31));
                Shot($"{dir}/02_b100_su_vana_tahliye.png", 1080, 2340, notch, 2.625f, null, false, L(100));
                Shot($"{dir}/03_b120_enerji.png", 1080, 2340, notch, 2.625f, null, false, L(120));
                Shot($"{dir}/04_b160_kum.png", 1080, 2340, notch, 2.625f, null, false, L(160));
                Shot($"{dir}/05_b210_buz.png", 1080, 2340, notch, 2.625f, null, false, L(210));
                Shot($"{dir}/06_b260_lav.png", 1080, 2340, notch, 2.625f, null, false, L(260));
                Shot($"{dir}/07_b310_portal.png", 1080, 2340, notch, 2.625f, null, false, L(310));
                Shot($"{dir}/08_b420_birlesik.png", 1080, 2340, notch, 2.625f, null, false, L(420));
                Shot($"{dir}/09_b510_cok_asama.png", 1080, 2340, notch, 2.625f, null, false, L(510));
                Shot($"{dir}/10_b750_anahtar_konveyor.png", 1080, 2340, notch, 2.625f, null, false, L(750));
                Shot($"{dir}/11_b1000_final.png", 1080, 2340, notch, 2.625f, null, false, L(1000));
                Shot($"{dir}/12_b31_disli_3hamle.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(3), false, L(31));
            }
            finally
            {
                SwipeScreen.CaptureSize = null;
                SwipeScreen.CaptureDensity = null;
                SwipeMode.Override = null;
            }
            Debug.Log("[KatKat] A7 ekran görüntüleri: " + Path.GetFullPath(Path.Combine(PeelCapture.OutDir, dir)));
        }

/// <summary>A6 ilk 30: yeni mekaniklerin bölümleri (başlangıç ve birkaç hamle sonrası; Logs/captures/swipe_a6).</summary>
        [MenuItem("KatKat/Kaydırma modu/A6 ekran görüntüleri")]
        public static void CaptureA6()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const string dir = "swipe_a6";
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, dir));
            var notch = new Rect(0f, 0.018f, 1f, 1f - 0.018f - 0.045f);
            SwipeScreenData L(int n) => GameController.SwipeData(GameController.LoadSwipeLevel(n), 0);
            try
            {
                Shot($"{dir}/01_b11_varil.png", 1080, 2340, notch, 2.625f, null, false, L(11));
                Shot($"{dir}/02_b11_varil_3hamle.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(3), false, L(11));
                Shot($"{dir}/03_b13_anahtar.png", 1080, 2340, notch, 2.625f, null, false, L(13));
                Shot($"{dir}/04_b14_iki_kapi.png", 1080, 2340, notch, 2.625f, null, false, L(14));
                Shot($"{dir}/05_b18_konveyor.png", 1080, 2340, notch, 2.625f, null, false, L(18));
                Shot($"{dir}/06_b19_anahtar_konveyor.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(2), false, L(19));
                Shot($"{dir}/07_b21_zincir.png", 1080, 2340, notch, 2.625f, null, false, L(21));
                Shot($"{dir}/08_b23_enerji.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(3), false, L(23));
                Shot($"{dir}/09_b28_iki_asama.png", 1080, 2340, notch, 2.625f, null, false, L(28));
                Shot($"{dir}/10_b30_final.png", 1080, 2340, notch, 2.625f, null, false, L(30));
                Shot($"{dir}/11_b23_hedef_karti.png", 1080, 2340, notch, 2.625f, null, true, L(23));
            }
            finally
            {
                SwipeScreen.CaptureSize = null;
                SwipeScreen.CaptureDensity = null;
                SwipeMode.Override = null;
            }
            Debug.Log("[KatKat] A6 ekran görüntüleri: " + Path.GetFullPath(Path.Combine(PeelCapture.OutDir, dir)));
        }

/// <summary>A5 ödül: ilk kazanma, tekrar, milestone + hazine + sandık, haritaya dönüş (geçici kayıt klasörü; Logs/captures/swipe_a5).</summary>
        [MenuItem("KatKat/Kaydırma modu/A5 ekran görüntüleri")]
        public static void CaptureA5()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const string dir = "swipe_a5";
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, dir));
            var tmp = Path.Combine(Path.GetTempPath(), "katkat_capture_a5");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            GameController.SaveDirectoryOverride = tmp;
            var notch = new Rect(0f, 0.018f, 1f, 1f - 0.018f - 0.045f);
            System.Action<SwipeScreen> Win = s => { s.EngineForTest.SetMovesForTest(60); s.GreedyForCapture(80); };
            try
            {
                Shot($"{dir}/01_ilk_kazanma_odul.png", 1080, 2340, notch, 2.625f, s => { GameControllerOpen(s, 0); Win(s); }, false);
                Shot($"{dir}/02_tekrar_kazanma_altin_yok.png", 1080, 2340, notch, 2.625f, s => { GameControllerOpen(s, 0); Win(s); GameControllerOpen(s, 0); Win(Gc().Swipe); }, false);
                Shot($"{dir}/03_ikinci_bolum.png", 1080, 2340, notch, 2.625f, s => { GameControllerOpen(s, 1); Win(s); }, false);
                Shot($"{dir}/04_ucuncu_ilk_kazanma_bolum10_sandik_milestone.png", 1080, 2340, notch, 2.625f, s => { GameControllerOpen(s, 1); Win(s); GameControllerOpen(s, 2); Win(Gc().Swipe); GameControllerOpen(s, 9); Win(Gc().Swipe); }, false);
                Shot($"{dir}/05_haritaya_donus.png", 1080, 2340, notch, 2.625f, s => { GameControllerOpen(s, 2); Win(s); s.ContinueForTest(); }, false);
            }
            finally
            {
                GameController.SaveDirectoryOverride = null;
                SwipeScreen.CaptureSize = null;
                SwipeScreen.CaptureDensity = null;
                SwipeMode.Override = null;
            }
            Debug.Log("[KatKat] A5 ekran görüntüleri: " + Path.GetFullPath(Path.Combine(PeelCapture.OutDir, dir)));
        }

        /// <summary>
        /// Level Art aile teslim görüntüleri (05_KABUL, K2; 2026-12-12): başlangıç (telefon 19.5:9 ve 16:9, tablet 4:3, iPad),
        /// hedef kartı, ilk etkileşim, roketin boşluğu geçtiği an, zafer (telefon ve tablet). Test oturumu (kayda yazılmaz).
        /// Deneme: yakalama politikasıyla bütçe içinde kazanan (video ile aynı). Çıktı Logs/captures/levelart_&lt;kod&gt;/.
        /// Ortam: KATKAT_LEVELART=C01 yalnız o aile.
        /// </summary>
        [MenuItem("Kat Kat/Yeni mod/Level Art aile görüntüleri")]
        public static void CaptureLevelArt()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var only = System.Environment.GetEnvironmentVariable("KATKAT_LEVELART");
            try
            {
                foreach (var fam in GameController.SwipeFamilies())
                    if (string.IsNullOrEmpty(only) || only == fam.Code) CaptureFamily(fam.Level, fam.Code);
            }
            finally
            {
                SwipeScreen.CaptureSize = null;
                SwipeScreen.CaptureDensity = null;
                SwipeMode.Override = null;
            }
        }

        private static void CaptureFamily(int level, string code)
        {
            string dir = "levelart_" + code;
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, dir));
            var lv = GameController.LoadSwipeLevel(level);
            int attempt = SwipeScreen.WinningAttempt(lv, 80, out bool cross, out int used);
            if (attempt < 0) attempt = 0;
            var notch = new Rect(0f, 0.018f, 1f, 1f - 0.018f - 0.045f);
            System.Action<SwipeScreen> cross1 = s =>
            {
                var e = s.EngineForTest;
                for (int i = 0; i < 80 && e.Result == KatKat.Core.Swipe.SwResult.Playing; i++)
                {
                    var m = SwipeScreen.CaptureMove(e);
                    var t = s.ApplyForCapture(m.A, m.Tap ? m.A : m.B);
                    bool hit = false;
                    foreach (var w in t.Waves) foreach (var f in w.Fires) if (SwipeScreen.CrossesVoid(e, f)) hit = true;
                    if (hit) break;
                }
            };
            FamilyShot($"{dir}/01_baslangic_telefon_19.5x9.png", 1080, 2340, notch, 2.625f, null, false, level, attempt);
            FamilyShot($"{dir}/02_baslangic_telefon_16x9.png", 1080, 1920, null, 2.625f, null, false, level, attempt);
            FamilyShot($"{dir}/03_baslangic_tablet_4x3.png", 1620, 2160, null, 2f, null, false, level, attempt);
            FamilyShot($"{dir}/04_baslangic_ipad_2048x2732.png", 2048, 2732, null, 2f, null, false, level, attempt);
            FamilyShot($"{dir}/05_hedef_karti.png", 1080, 2340, notch, 2.625f, null, true, level, attempt);
            FamilyShot($"{dir}/06_ilk_etkilesim.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(1), false, level, attempt);
            FamilyShot($"{dir}/07_roket_boslugu_gecti.png", 1080, 2340, notch, 2.625f, cross1, false, level, attempt);
            FamilyShot($"{dir}/08_zafer_telefon.png", 1080, 2340, notch, 2.625f, s => s.GreedyForCapture(80), false, level, attempt);
            FamilyShot($"{dir}/09_zafer_tablet.png", 1620, 2160, null, 2f, s => s.GreedyForCapture(80), false, level, attempt);
            if (lv.Tanks.Count > 0)
            {
                // Modüler depo: kapı kırıldığı hamleden sonra vana dönüşü ve tahliye, zaman adımlı kareler.
                System.Func<KatKat.Core.Swipe.SwEngine, bool> opened = en => { for (int i = 0; i < en.Level.Tanks.Count; i++) if (en.TankOpen(i) && en.TankVolume(i) < en.Level.Tanks[i].Capacity) return true; return false; };
                foreach (var sec in new[] { 0f, 0.12f, 0.35f, 1f, 2.5f })
                    FamilyShot($"{dir}/1{(int)(sec * 100):000}_depo_{sec:0.00}s.png".Replace(",", "."), 1080, 2340, notch, 2.625f,
                        s => { s.GreedyForCapture(80, opened); s.AdvanceModularForCapture(sec); }, false, level, attempt);
            }
            File.WriteAllText(Path.Combine(PeelCapture.OutDir, dir, "bilgi.txt"),
                $"bölüm {level} ({code} {lv.Title})\ndeneme {attempt}\nroket boşluğu geçti: {cross}\nkullanılan hamle {used}/{lv.Moves}\n" +
                $"taslak görsel: {SwipeArt.UsedDraft}\neksik bağlama: {string.Join(", ", SwipeArt.Missing)}\n");
            Debug.Log("[KatKat] Level Art " + code + ": " + Path.GetFullPath(Path.Combine(PeelCapture.OutDir, dir)));
        }

        private static void FamilyShot(string file, int w, int h, Rect? safe, float density, System.Action<SwipeScreen> after, bool card, int level, int attempt)
        {
            GameCapture.ShotPublic(file, w, h, safe, gc =>
            {
                SwipeScreen.CaptureSize = new Vector2Int(w, h);
                SwipeScreen.CaptureDensity = density;
                SwipeMode.Override = true;
                gc.OpenSwipeTest(level);
                gc.Swipe.Show(GameController.SwipeData(GameController.LoadSwipeLevel(level), attempt), card);
                after?.Invoke(gc.Swipe);
            });
        }

        private static GameController Gc() => Object.FindAnyObjectByType<GameController>();

        private static void GameControllerOpen(SwipeScreen s, int index)
        {
            var gc = Gc();
            gc.OpenSwipe(index);
            gc.Swipe.SkipGoalCard();
        }

        private static bool HasRock(KatKat.Core.Swipe.SwEngine e)
        {
            for (int r = 0; r < e.Rows; r++) for (int c = 0; c < e.Cols; c++) if (e.RockAt(r, c)) return true;
            return false;
        }

        private static SwipeScreenData SwipeA1Variant(int cols, int rows, string colors)
        {
            var d = GameController.SwipeA1Level(1);
            d.Grid = SwipeSeedBoard.Generate(cols, rows, colors, 7 + cols * 31 + rows);
            d.Goals = new System.Collections.Generic.List<(char, int)> { ('R', 20), ('W', 18), ('B', 16), ('P', 14) };
            d.Moves = 26;
            return d;
        }

        private static void Shot(string file, int w, int h, Rect? safe, float density, System.Action<SwipeScreen> after, bool card, SwipeScreenData data = null)
        {
            GameCapture.ShotPublic(file, w, h, safe, gc =>
            {
                SwipeScreen.CaptureSize = new Vector2Int(w, h);
                SwipeScreen.CaptureDensity = density;
                SwipeMode.Override = true;
                gc.StartLevel(0);
                if (data != null) gc.Swipe.Show(data, card);
                else if (!card) gc.Swipe.SkipGoalCard();
                after?.Invoke(gc.Swipe);
            });
        }
    }
}
