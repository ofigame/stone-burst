using System;
using System.IO;
using System.Linq;
using KatKat.Core;
using KatKat.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-11-25 su kipi ekran denetimi (test bölümleri): bölüm başı (sulu hücrelerde ışıltı ve damla), damlalar kovaya uçarken,
    /// yarım ve dolu tepsi, dökülme anı, örtülü ve patron bölümü. Çıktı Logs/captures/su/ (tools/unity.ps1 capture-water).
    /// </summary>
    public static class CaptureWater
    {
        private const int W = 1080, H = 2340;

        public static void RunBatch()
        {
            int code = 0;
            try { Run(); }
            catch (Exception e) { Debug.LogError("[KatKat] su yakalama hata: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static void Run()
        {
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, "su"));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // 2026-11-28: deneme bölümlerinde su hedefi kalmadı; gerçek su bölümleri (katalog 19, 115).
            Lvl("01_sulu_taslar_019", 19, gc => { });
            Lvl("02_sulu_taslar_115", 115, gc => { });
            Lvl("03_akis_015", 19, gc => { Fill(gc, 0.3f); Pour(gc); gc.Board.AdvanceWater(0.15f); });
            Lvl("03_akis_030", 19, gc => { Fill(gc, 0.3f); Pour(gc); gc.Board.AdvanceWater(0.3f); });
            Lvl("03_akis_045", 19, gc => { Fill(gc, 0.3f); Pour(gc); gc.Board.AdvanceWater(0.45f); });
            Lvl("03_akis_070", 19, gc => { Fill(gc, 0.3f); Pour(gc); gc.Board.AdvanceWater(0.7f); });
            if (Environment.GetEnvironmentVariable("KATKAT_SU_KISA") == "1") { Debug.Log("[KatKat] su yakalamaları (kısa) tamam"); return; }
            foreach (int n in new[] { 19, 115, 331, 683 }) GameCapture.ShotPublic($"su/katalog_{n:000}.png", W, H, gc => { gc.StartLevel(n - 1); gc.Hud.HideRuleCard(false); Fill(gc, 1f); gc.Hud.SetWaterBar(0.4f, true); gc.Hud.AdvanceWaterBar(0.3f); gc.Board.AdvanceWater(0.5f); UnityEngine.Canvas.ForceUpdateCanvases(); });
            Debug.Log("[KatKat] su yakalamaları tamam → " + Path.Combine(PeelCapture.OutDir, "su"));
        }

        private static void Lvl(string name, int level, Action<GameController> act)
        {
            GameCapture.ShotPublic($"su/{name}.png", W, H, gc =>
            {
                gc.StartLevel(level - 1);
                gc.Hud.HideRuleCard(false);
                act(gc);
                UnityEngine.Canvas.ForceUpdateCanvases();
                gc.Board.AdvanceWater(0.02f);
                gc.Hud.AdvanceWaterBar(0.04f);
            });
        }

        /// <summary>Tepsiyi verilen orana kadar doldurur (gizli sayaç), seviyeyi oturtur.</summary>
        private static void Fill(GameController gc, float f)
        {
            var st = gc.Session.State;
            var g = st.Goals.First(x => x.Type == GoalType.FillWater);
            int cap = st.WaterCap > 0 ? st.WaterCap : g.Amount;
            st.WaterHave = Mathf.RoundToInt(cap * f);
            gc.Board.SetWater(cap, st.WaterHave, st.Board);
            gc.Board.AdvanceWater(1.2f);
        }

        /// <summary>Üst satırlardaki üç hücreden su dökülür (yakalama için doğrudan).</summary>
        private static void Pour(GameController gc)
        {
            gc.Board.DebugPour(2, 1, 2);
            gc.Board.DebugPour(5, 2, 1);
            gc.Board.DebugPour(6, 0, 3);
        }

        /// <summary>Suyu akıtan bir grup (sulu tek katmanlı hücre içeren); yoksa sulu hücreye en çok değen grup.</summary>
        private static void TapWaterGroup(GameController gc)
        {
            var b = gc.Session.State.Board;
            var groups = GroupFinder.AllComponents(b).Where(c => c.Count >= GroupFinder.MinGroup).ToList();
            var g = groups.FirstOrDefault(c => c.Any(i => b[i].Water > 0 && b[i].Layers.Count == 1))
                ?? groups.OrderByDescending(c => c.Count(i => b[i].Water > 0)).FirstOrDefault();
            if (g == null) { Debug.LogWarning("[KatKat] su grubu yok"); return; }
            gc.OnCellPressed(b.X(g[0]), b.Y(g[0]));
        }

        private static void Run(GameController gc, float ms)
        {
            for (float t = 0f; t < ms; t += 20f)
            {
                gc.Board.Advance(20f);
                gc.Board.Director.Advance(20f);
                gc.Board.AdvanceWater(0.02f);
            }
        }
    }
}
