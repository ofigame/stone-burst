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
    /// 2026-11-23 kova kipi ekran denetimi (test bölümleri): bölüm başı, taşlar kovaya uçarken, yarım kova ("Gönder"), gönderim
    /// anı, yeni kova, tepside Altın Rulo + roket. Çıktı Logs/captures/kova/ (tools/unity.ps1 capture-bucket).
    /// </summary>
    public static class CaptureBucket
    {
        private const int W = 1080, H = 2340;

        public static void RunBatch()
        {
            int code = 0;
            try { Run(); }
            catch (Exception e) { Debug.LogError("[KatKat] kova yakalama hata: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static void Run()
        {
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, "kova"));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // 2026-11-24 katalog torba bölümleri: farklı oyuk ve tahta biçimleri.
            foreach (int n in new[] { 15, 47, 55, 63, 71, 79, 87, 103, 111 }) CatalogShot($"katalog_{n:000}", n - 1);
            Debug.Log("[KatKat] kova yakalamaları tamam → " + Path.Combine(PeelCapture.OutDir, "kova"));
        }

        private static void CatalogShot(string name, int index)
        {
            GameCapture.ShotPublic($"kova/{name}.png", W, H, gc =>
            {
                gc.StartLevel(index);
                gc.Hud.HideRuleCard(false);
                for (int i = 0; i < 8; i++) gc.Hud.BucketStoneIn();
                gc.Hud.AdvanceBucket(2f);
                UnityEngine.Canvas.ForceUpdateCanvases();
                gc.Hud.AdvanceBucket(0f);
            });
        }

        private static void TapBucketGroup(GameController gc)
        {
            var s = gc.Session.State;
            var b = s.Board;
            var g = GroupFinder.AllComponents(b).Where(c => c.Count >= GroupFinder.MinGroup && b[c[0]].Top == s.Bucket.Color).OrderBy(c => c.Count < s.Bucket.Need ? 0 : 1).ThenBy(c => c.Count).FirstOrDefault();
            if (g == null) { Debug.LogWarning("[KatKat] kova renginde grup yok"); return; }
            gc.OnCellPressed(b.X(g[0]), b.Y(g[0]));
        }

        /// <summary>Tahta zaman çizgisi, soyulma uçuşları ve kova animasyonu birlikte ilerler.</summary>
        private static void Run(GameController gc, float ms)
        {
            for (float t = 0f; t < ms; t += 20f)
            {
                gc.Board.Advance(20f);
                gc.Board.Director.Advance(20f);
                gc.Hud.AdvanceBucket(0.02f);
            }
        }
    }
}
