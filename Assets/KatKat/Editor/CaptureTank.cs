using System;
using System.Text;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>
    /// Tank / sıvı prototipi yakalaması (2026-12-01): gerçek oyun tahtasında "Premium Realistic Water Physics" senaryoları.
    /// Çıktı Logs/captures/tank/*.png ve Logs/captures/tank/rapor.txt (kütle muhasebesi, süreler). Komut: tools/unity.ps1 capture-tank.
    /// Tahta 7×8; gider 4. sütun (x 3). Taş kaldırma/koyma doğrudan (motorun düşürmesi olmadan) — fizik senaryosu içindir.
    /// </summary>
    public static class CaptureTank
    {
        public static void RunWithProfiles() { FluidTools.CreateProfiles(); RunBatch(); }
        private static readonly StringBuilder Report = new StringBuilder();

        private static void Clear(KatKat.Game.GameController gc, int x0, int y0, int x1, int y1)
        {
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) gc.TankClearForTest(x, y);
        }

        private static void Shot(string name, Action<KatKat.Game.GameController> setup, float seconds, Action<KatKat.Game.GameController> mid = null, float after = 0f, int debugView = 0, string kind = null)
        {
            GameCapture.ShotPublic($"tank/{name}.png", 1080, 1920, null, gc =>
            {
                gc.StartTankTest(kind);
                gc.Hud.HideRuleCard(false);
                setup?.Invoke(gc);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                gc.AdvanceTankForTest(seconds);
                if (mid != null) { mid(gc); gc.AdvanceTankForTest(after); }
                sw.Stop();
                gc.TankDebugViewForTest(debugView);
                gc.AdvanceTankForTest(1f / 60f);
                float simSec = seconds + after;
                Report.Append($"== {name} ({simSec:0.0} sn benzetim, gerçek {sw.ElapsedMilliseconds} ms → kare başı {sw.ElapsedMilliseconds / Math.Max(1f, simSec * 60f):0.00} ms)\n{gc.FluidDebugText}\n\n");
            });
        }

        public static void RunBatch()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "tank"));
            Report.Clear();
            // 0) Başlangıç: gider taşla kapalı, su tankta bekler.
            Shot("00_kapali_gider", null, 2f);
            // 1) Düz dikey kanal.
            Shot("01_duz_kanal", gc => Clear(gc, 3, 0, 3, 7), 3f);
            // 2) L kanal: aşağı, sağa, aşağı.
            Shot("02_L_kanal", gc => { Clear(gc, 3, 0, 3, 4); Clear(gc, 3, 4, 5, 4); Clear(gc, 5, 4, 5, 7); }, 4f);
            // 3) U cep (kapalı): su birikir, kollarda dengelenir.
            Shot("03_U_cep", gc => { Clear(gc, 3, 0, 3, 2); Clear(gc, 1, 6, 5, 6); Clear(gc, 1, 3, 1, 6); Clear(gc, 5, 3, 5, 6); Clear(gc, 3, 2, 3, 6); }, 9f);
            Shot("03b_U_cep_25sn", gc => { Clear(gc, 3, 0, 3, 2); Clear(gc, 1, 6, 5, 6); Clear(gc, 1, 3, 1, 6); Clear(gc, 5, 3, 5, 6); Clear(gc, 3, 2, 3, 6); }, 25f);
            // 4) Geniş boşluk aşağıdan yukarı dolar (dar açıklıktan geniş alana).
            Shot("04_genis_bosluk_dolar", gc => { Clear(gc, 3, 0, 3, 2); Clear(gc, 1, 3, 5, 6); }, 5f);
            Shot("04b_genis_bosluk_dolu", gc => { Clear(gc, 3, 0, 3, 2); Clear(gc, 1, 3, 5, 6); }, 14f);
            // 5) İki kanala ayrılan su.
            Shot("05_iki_kanal", gc => { Clear(gc, 3, 0, 3, 3); Clear(gc, 1, 3, 5, 3); Clear(gc, 1, 3, 1, 7); Clear(gc, 5, 3, 5, 7); }, 5f);
            // 6) Su dolu cebin altındaki taş kaldırılır: biriken su boşalır.
            Shot("06_dolu_cebin_alti_acilir", gc => { Clear(gc, 3, 0, 3, 2); Clear(gc, 1, 3, 5, 6); }, 12f, gc => Clear(gc, 3, 7, 3, 7), 2f);
            // 7) Suyun bulunduğu yere taş yerleşir: su yer değiştirir (kütle korunur).
            Shot("07_suya_tas_yerlesir", gc => { Clear(gc, 3, 0, 3, 2); Clear(gc, 1, 3, 5, 6); }, 12f, gc => { gc.TankFillForTest(2, 6); gc.TankFillForTest(3, 6); gc.TankFillForTest(4, 6); }, 0.5f);
            // 8) Roket: uzun yatay kanal + çıkış.
            Shot("08_roket_kanali", gc => { Clear(gc, 3, 0, 3, 5); Clear(gc, 0, 5, 6, 5); Clear(gc, 0, 5, 0, 7); }, 5f);
            // 9) Çok boşluk (Prizma benzeri dağınık).
            Shot("09_cok_bosluk", gc => { Clear(gc, 3, 0, 3, 1); foreach (var (x, y) in new[] { (2, 1), (2, 2), (1, 2), (1, 3), (4, 2), (4, 3), (5, 3), (5, 4), (1, 4), (1, 5), (5, 5), (5, 6), (5, 7) }) Clear(gc, x, y, x, y); }, 6f);
            // 12) Kullanıcının durumu: dolu cebin altındaki ve yanındaki taşlar temizlenir; su kare kare akar (boyama değil).
            foreach (var after in new[] { 0.1f, 0.3f, 0.7f })
            {
                float a = after;
                Shot($"12_tas_temizlenir_{(int)(a * 1000):0000}ms", gc => { Clear(gc, 3, 0, 3, 2); Clear(gc, 1, 3, 5, 5); }, 12f, gc => { Clear(gc, 4, 6, 5, 7); Clear(gc, 6, 4, 6, 7); }, a);
            }
            // 13) Çakıl ve kum: aynı akış, taneli görünüm.
            foreach (var k in new[] { "gravel", "sand" })
            {
                string kk = k;
                Shot($"13_{kk}_bosluk_dolar", gc => { Clear(gc, 3, 0, 3, 2); Clear(gc, 1, 3, 5, 6); }, 4f, kind: kk);
                Shot($"13_{kk}_alti_acilir", gc => { Clear(gc, 3, 0, 3, 2); Clear(gc, 1, 3, 5, 5); }, 8f, gc => { Clear(gc, 4, 6, 5, 7); }, 0.4f, kind: kk);
            }
            // 10) Hata ayıklama görünümleri.
            Shot("10_engel_gorunumu", gc => { Clear(gc, 3, 0, 3, 4); Clear(gc, 3, 4, 5, 4); Clear(gc, 5, 4, 5, 7); }, 3f, debugView: 1);
            Shot("11_akis_gorunumu", gc => { Clear(gc, 3, 0, 3, 4); Clear(gc, 3, 4, 5, 4); Clear(gc, 5, 4, 5, 7); }, 3f, debugView: 2);
            System.IO.File.WriteAllText(System.IO.Path.Combine(PeelCapture.OutDir, "tank", "rapor.txt"), Report.ToString(), new UTF8Encoding(false));
        }
    }
}
