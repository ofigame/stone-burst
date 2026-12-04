using UnityEngine;
using KatKat.Game;
using KatKat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-03 katmanlı yapı test bölümleri yakalaması: Test listesi; her bölümün açılışı ve kayıtlı çözümün ortası (yapı
    /// küçülmüş) ile sonuna yakın hâli. Çıktı Logs/captures/stack/*.png. Komut: tools/unity.ps1 capture-stack.
    /// </summary>
    public static class CaptureStack
    {
        /// <summary>
        /// KATKAT_STACKDEV="g,y,ü,a" (genişlik, yükseklik, üst ve alt güvenli alan payı px): cihaz ölçüsü; KATKAT_STACKPHONE=1 iPhone 15
        /// (1179×2556, 177/102). Yoksa 1080×1920, pay yok.
        /// </summary>
        private static int[] Dev
        {
            get
            {
                string d = System.Environment.GetEnvironmentVariable("KATKAT_STACKDEV");
                if (string.IsNullOrEmpty(d) && System.Environment.GetEnvironmentVariable("KATKAT_STACKPHONE") == "1") d = "1179,2556,177,102";
                if (string.IsNullOrEmpty(d)) return new[] { 1080, 1920, 0, 0 };
                var p = d.Split(',');
                return new[] { int.Parse(p[0]), int.Parse(p[1]), p.Length > 2 ? int.Parse(p[2]) : 0, p.Length > 3 ? int.Parse(p[3]) : 0 };
            }
        }

        private static void Shot(string name, System.Action<GameController> act)
        {
            var d = Dev;
            GameCapture.ShotPublic($"stack/{name}.png", d[0], d[1],
                d[2] + d[3] > 0 ? new Rect(0f, d[3] / (float)d[1], 1f, (d[1] - d[2] - d[3]) / (float)d[1]) : (Rect?)null, gc =>
            {
                GameController.ToursOverride = false;
                act(gc);
                GameController.ToursOverride = null;
            });
        }

        private static void Play(GameController gc, int i, float frac)
        {
            gc.StartV1(i);
            gc.Hud.HideRuleCard(false);
            var sol = gc.CurrentLevel.Solution;
            int n = UnityEngine.Mathf.FloorToInt(sol.Count * frac);
            for (int k = 0; k < n; k++)
            {
                gc.PlayStep(sol[k]);
                gc.Board.CompleteImmediately();
            }
            // 2026-12-04 blok indirme: çözüm yok; inen bloklar adım adım (orta: bir blok oturmuş, biri inerken).
            if (gc.CurrentLevel.TrialType == "drop3d") gc.DropStepsForTest(UnityEngine.Mathf.RoundToInt(frac * 40f));
            gc.FxStepForTest(3f); // kombo parıltıları sönsün (oynatma dışında kendiliğinden ilerlemez)
        }

        public static void RunBatch()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "stack"));
                Vr1Proto.Override = true;
                GameController.DropSeedOverride = 7;
                Shot("00_test_listesi", gc => { gc.ShowLevels(); gc.ShowPilots(); });
                string only = System.Environment.GetEnvironmentVariable("KATKAT_STACKONLY");
                for (int i = 0; i < GameController.PilotCount; i++)
                {
                    int k = i;
                    if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(','), (k + 1).ToString()) < 0) continue;
                    Shot($"{k + 1:00}_a_acilis", gc => { gc.StartV1(k); gc.Hud.HideRuleCard(false); });
                    Shot($"{k + 1:00}_b_orta", gc => Play(gc, k, 0.45f));
                    Shot($"{k + 1:00}_c_sona_dogru", gc => Play(gc, k, 0.85f));
                }
                // 2026-12-04 uçan 3D taş kare dizisi: KATKAT_STACKFLY=bölüm no; çözümün ortasındaki hamle 70 ms aralıklarla.
                string fly = System.Environment.GetEnvironmentVariable("KATKAT_STACKFLY");
                if (!string.IsNullOrEmpty(fly) && int.TryParse(fly, out int fl))
                {
                    int k = fl - 1;
                    GameCapture.FramesPublic($"stack/{fl:00}_ucus", 1080, 1920, gc =>
                    {
                        GameController.ToursOverride = false;
                        Play(gc, k, 0.45f);
                        var sol = gc.CurrentLevel.Solution;
                        gc.PlayStep(sol[UnityEngine.Mathf.FloorToInt(sol.Count * 0.45f)]);
                        GameController.ToursOverride = null;
                    }, 22, (gc, f) => { if (f > 0) gc.Board.Advance(70f); });
                }
                Vr1Proto.Override = null;
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { UnityEngine.Debug.LogError(e); EditorApplication.Exit(1); }
        }
    }
}
