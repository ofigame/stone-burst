using System;
using System.IO;
using KatKat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-02 köprü koşusu görsel denetimi: giriş, kara, köprü, ikinci kara, kapı ve sonuç kartı; üç bölge; otomatik oyuncunun
    /// farklı bölümlerde kaç ek topladığı (zorluk eğrisi). Çıktı Logs/captures/kosu/.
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

        public static void Run()
        {
            string dir = Path.Combine(PeelCapture.OutDir, "kosu");
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            LaneRun.ManualTime = true;
            try
            {
                Seq(dir, "coast", 22);
                Shot(dir, "garden_kopru", "garden", 120, 0.5f);
                Shot(dir, "desert_kopru", "desert", 260, 0.5f);
                Shot(dir, "desert_kara", "desert", 260, 0.2f);
                foreach (int lv in new[] { 22, 29, 50, 100, 200, 400 })
                {
                    var r = LaneRun.Begin(lv, "garden", null);
                    r.Auto = true;
                    int guard = 0;
                    while (!r.Finished && !r.InCard && guard++ < 6000) r.Step(1f / 60f);
                    Debug.Log($"[KatKat] koşu {lv}: otomatik oyuncu {r.Collected.Count}/{r.Available} ek: " + string.Join(",", r.Collected));
                    r.Close();
                }
            }
            finally { LaneRun.ManualTime = false; }
            Debug.Log("[KatKat] koşu yakalamaları tamam → " + dir);
        }

        private static void Seq(string dir, string theme, int level)
        {
            var r = LaneRun.Begin(level, theme, null);
            r.Auto = true;
            r.ForceCanvas(W, H);
            for (int i = 0; i < 20; i++) r.Step(1f / 30f);
            Save(r, Path.Combine(dir, $"{theme}_01_giris.png"));
            foreach (var (p, n) in new[] { (0.12f, "02_kara"), (0.3f, "03_kopru_basi"), (0.5f, "04_kopru"), (0.75f, "05_ikinci_kara"), (0.93f, "06_kapi") })
            {
                r.AdvanceTo(p);
                Save(r, Path.Combine(dir, $"{theme}_{n}.png"));
            }
            int guard = 0;
            while (!r.InCard && !r.Finished && guard++ < 600) r.Step(1f / 30f);
            if (!r.Finished) Save(r, Path.Combine(dir, $"{theme}_07_kart.png"));
            r.Close();
        }

        private static void Shot(string dir, string name, string theme, int level, float p)
        {
            var r = LaneRun.Begin(level, theme, null);
            r.Auto = true;
            r.ForceCanvas(W, H);
            r.AdvanceTo(p);
            Save(r, Path.Combine(dir, name + ".png"));
            r.Close();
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
