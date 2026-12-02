using KatKat.Core;
using KatKat.Game;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-03 rakip yarışı testi yakalaması: Test listesi, açılış, birkaç hamle sonrası (geçiş), ortalama geçildi, zafer
    /// kartı. Çıktı Logs/captures/rival/*.png. Komut: tools/unity.ps1 capture-rival.
    /// </summary>
    public static class CaptureRival
    {
        private static void Shot(string name, System.Action<GameController> act) =>
            GameCapture.ShotPublic($"rival/{name}.png", 1080, 1920, null, gc =>
            {
                gc.ShowPilots();
                gc.StartV1(GameController.RivalSlot);
                gc.Hud.HideRuleCard(false);
                Settle(gc, 0.6f);
                act?.Invoke(gc);
            });

        private static void Settle(GameController gc, float sec)
        {
            // Yakalamada uçuş geri çağrıları atlanır: çubuk mantık puanına yumuşakça gider.
            gc.Hud.SetScore(gc.Session.State.Score, gc.Session.State.StarThresholds, true);
            for (float t = 0f; t < sec; t += 0.05f)
            {
                gc.Hud.AdvanceEffects(50f);
                gc.RivalStripForTest?.Step(0.05f);
            }
        }

        /// <summary>En büyük grubu oynar (puan hızlı artsın); oynanacak yoksa false.</summary>
        private static bool PlayBest(GameController gc)
        {
            if (gc.Session.State.Status != GameStatus.Idle) return false;
            var b = gc.Session.State.Board;
            System.Collections.Generic.List<int> best = null;
            foreach (var comp in GroupFinder.AllComponents(b))
                if (comp.Count >= GroupFinder.MinGroup && (best == null || comp.Count > best.Count)) best = comp;
            if (best == null) return false;
            gc.OnCellPressed(b.X(best[0]), b.Y(best[0]));
            gc.Board.CompleteImmediately();
            return true;
        }

        private static void PlayUntil(GameController gc, System.Func<bool> stop, int max)
        {
            for (int i = 0; i < max && !stop(); i++)
            {
                if (!PlayBest(gc)) break;
                Settle(gc, 1.2f);
            }
        }

        public static void RunBatch()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(PeelCapture.OutDir, "rival"));
            Shot("01_acilis", null);
            Shot("02_uc_hamle", gc => PlayUntil(gc, () => false, 3));
            Shot("03_gecis_ani", gc =>
            {
                PlayUntil(gc, () => false, 4);
                if (PlayBest(gc)) Settle(gc, 0.3f);
                UnityEngine.Debug.Log("[KatKat] rakip puan=" + gc.Session.State.Score + " sira=" + gc.RivalStripForTest?.Rank + " ort=" + gc.RivalBoardForTest?.Average);
            });
            Shot("04_ortalama_gecildi", gc => PlayUntil(gc, () => gc.RivalStripForTest == null || gc.RivalStripForTest.AverageReached, 40));
            Shot("05_zafer", gc =>
            {
                PlayUntil(gc, () => false, 6);
                gc.RivalWonForTest();
                gc.Hud.AdvanceEffects(3000f);
                gc.Hud.AdvancePanel(4000f);
            });
            var b = RivalBoardSummary();
            UnityEngine.Debug.Log(b);
        }

        private static string RivalBoardSummary()
        {
            var sb = new System.Text.StringBuilder("[KatKat] rakip örnek tabloları:");
            foreach (int lv in new[] { 11, 30, 100, 300 })
            {
                var t = KatKat.Meta.RivalBoard.Sample("level_" + lv.ToString("000"), lv, new[] { 3000, 5000 });
                sb.Append($" L{lv}: n={t.Players} ort={t.Average} ilk={t.Scores[0]} son={t.Scores[t.Players - 1]} ortSirasi={t.RankFor(t.Average)};");
            }
            return sb.ToString();
        }
    }
}
