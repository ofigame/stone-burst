using System;
using System.IO;
using KatKat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-02 şerit koşusu görsel denetimi: örnek parkurun önemli anları (S virajı, yokuş zirvesi, iniş, köprü, rampa uçuşu,
    /// vadi sıçraması, üç güzergâh, sonuç kartı) ve otomatik oyuncunun topladıkları. Çıktı Logs/captures/kosu/.
    /// </summary>
    public static class CaptureLaneRun
    {
        private const int W = 1080, H = 2340;

        public static void RunBatch()
        {
            int code = 0;
            try { Run(); }
            catch (Exception e) { Debug.LogError("[KatKat] koşu yakalama hata: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>Hızlı denetim: yalnız Yeşil Tepe'nin önemli anları (Logs/captures/kosu_hizli/).</summary>
        public static void RunQuickBatch()
        {
            int code = 0;
            try
            {
                string dir = Path.Combine(PeelCapture.OutDir, "kosu_hizli");
                Directory.CreateDirectory(dir);
                foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
                EnsureAssets();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
                LaneRun.ManualTime = true;
                try
                {
                    var r = LaneRun.Begin(22, 0, null);
                    r.Auto = true;
                    r.ForceCanvas(W, H);
                    // Yeşil Tepe: parkurun işaretli anları; güzergâh bölümünde koşucu alternatif yola sokulur.
                    var marks = new System.Collections.Generic.List<RunMark>(r.Course.Marks);
                    if (QuickPoints != null) { marks.Clear(); foreach (float q in QuickPoints) marks.Add(new RunMark { Name = "", S = q }); }
                    var br = r.Course.Branches.Count > 0 ? r.Course.Branches[0] : null;
                    int i = 0;
                    foreach (var m in marks)
                    {
                        if (br != null && m.S > br.S0 && r.S < br.S0)
                        {
                            r.AdvanceToS(br.S0 - 4f);
                            r.Auto = false;
                            r.DebugLane(br.Lane);
                            r.AdvanceToS(br.S0 + 1f);
                            r.Auto = true;
                            Debug.Log($"[KatKat] güzergâha girildi: yol {r.OnTrack}");
                        }
                        r.AdvanceToS(m.S);
                        Debug.Log($"[KatKat] an {m.Name}: {r.DebugState}");
                        Save(r, Path.Combine(dir, $"{++i:00}_{m.S:0}_{m.Name}.png"));
                    }
                    Debug.Log($"[KatKat] hızlı koşu: yol {r.CourseLength:0} m, yıldız {r.Stars}/{r.StarsAvailable}, çarpma {r.Hits}, düşme {r.Falls}");
                    r.Close();
                }
                finally { LaneRun.ManualTime = false; }
            }
            catch (Exception e) { Debug.LogError("[KatKat] hızlı koşu yakalama hata: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>Hızlı yakalamanın noktaları (null: varsayılan).</summary>
        public static float[] QuickPoints;

        public static void Run()
        {
            string dir = Path.Combine(PeelCapture.OutDir, "kosu");
            Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
            EnsureAssets();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            LaneRun.ManualTime = true;
            try
            {
                // Her gezegen: başlangıç, zirve, köprü, büyük rampa.
                for (int wi = 0; wi < LaneRun.WorldCount; wi++)
                {
                    var q = LaneRun.Begin(22, wi, null);
                    q.Auto = true;
                    q.ForceCanvas(W, H);
                    foreach (var (s, n) in new[] { (22f, "a_baslangic"), (113f, "b_zirve"), (166f, "c_kopru"), (272f, "d_buyuk_rampa") })
                    {
                        q.AdvanceToS(s);
                        Save(q, Path.Combine(dir, $"w{wi}_{n}.png"));
                    }
                    q.Close();
                }

                var r = LaneRun.Begin(22, 0, null);
                r.Auto = true;
                r.ForceCanvas(W, H);
                for (int i = 0; i < 20; i++) r.Step(1f / 30f);
                Save(r, Path.Combine(dir, "01_giris.png"));
                foreach (var (s, n) in new[] { (20f, "02_baslangic"), (44f, "03_s_viraji"), (96f, "04_yokus"), (113f, "05_zirve"), (128f, "06_inis"),
                             (162f, "07_kopru_eksik_tahta"), (184.5f, "08_rampa_ucus"), (200f, "09_kemer"), (220f, "10_viraj_hareketli"),
                             (246f, "11_hendek"), (272f, "12_buyuk_rampa"), (284.5f, "13_vadi_sicrama"), (296f, "14_inis_yildiz"), (312f, "15_uc_guzergah") })
                {
                    r.AdvanceToS(s);
                    Save(r, Path.Combine(dir, n + ".png"));
                }
                int guard = 0;
                while (!r.InCard && !r.Finished && guard++ < 3000) r.Step(1f / 30f);
                if (!r.Finished) Save(r, Path.Combine(dir, "16_kart.png"));
                Debug.Log($"[KatKat] koşu örnek: süre {r.Elapsed:0.0} sn, yol {r.CourseLength:0} m, yıldız {r.Stars}/{r.StarsAvailable}, hamle {r.MovesGot}, roket {r.RocketsGot} (nadir {r.Available}), çarpma {r.Hits}, düşme {r.Falls}");
                r.Close();

                foreach (int lv in new[] { 22, 100, 300 })
                {
                    var q = LaneRun.Begin(lv, lv == 100 ? 6 : lv == 300 ? 8 : 0, null);
                    q.Auto = true;
                    int g = 0;
                    while (!q.Finished && !q.InCard && g++ < 9000) q.Step(1f / 60f);
                    Debug.Log($"[KatKat] koşu {lv}: süre {q.Elapsed:0.0} sn, yıldız {q.Stars}/{q.StarsAvailable}, hamle {q.MovesGot}, roket {q.RocketsGot}, çarpma {q.Hits}, düşme {q.Falls}");
                    q.Close();
                }
                var plan = RunRewardPlan.Make(0, 4, 2);
                Debug.Log("[KatKat] dağıtım 4 hamle + 2 roket: hamle " + string.Join(",", plan.moves) + " roket " + string.Join(",", plan.rockets));
            }
            finally { LaneRun.ManualTime = false; }
            Debug.Log("[KatKat] koşu yakalamaları tamam → " + dir);
        }

        /// <summary>Uzay göğü için Skybox/Panoramic malzemesi (Resources: gölgelendirici derlemeye girsin).</summary>
        private static void EnsureAssets()
        {
            const string p = "Assets/KatKat/Resources/LaneRun/run_sky_pano.mat";
            if (File.Exists(p)) return;
            var sh = Shader.Find("Skybox/Panoramic");
            if (sh == null) { Debug.LogWarning("[KatKat] Skybox/Panoramic yok"); return; }
            AssetDatabase.CreateAsset(new Material(sh), p);
            AssetDatabase.SaveAssets();
        }

        private static void Save(LaneRun r, string path)
        {
            Canvas.ForceUpdateCanvases();
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var cam = r.Cam;
            cam.aspect = (float)W / H;
            r.Step(0f);
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
