using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-11-28 küre harita denetimi (tools/unity.ps1 capture-globe): farklı ilerlemelerde harita (farklı gezegenler ve ek
    /// yerleri). Çıktı Logs/globe/.
    /// </summary>
    public static class CaptureGlobe
    {
        public static void RunBatch()
        {
            int code = 0;
            try { Run(); }
            catch (Exception e) { Debug.LogError("[KatKat] küre harita yakalama hata: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static void Run()
        {
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, "../globe"));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            bool tape = KatKat.Game.GameController.TapeIsMain;
            KatKat.Game.GameController.TapeIsMain = false; // eski küre harita (bant ana oyununda gizli)
            try
            {
                foreach (int p in new[] { 30, 68, 100, 170, 240, 310, 380, 450, 520, 590 })
                    GameCapture.ShotPublic($"../globe/harita_{p:000}.png", 1080, 1920, gc => { CaptureV13Pages.Progress(gc, p); gc.ShowLevels(); });
            }
            finally { KatKat.Game.GameController.TapeIsMain = tape; }
            Debug.Log("[KatKat] küre harita yakalamaları tamam");
        }
    }
}
