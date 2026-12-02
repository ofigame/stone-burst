using KatKat.View.Fluid;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>2026-12-01 tank prototipi: sıvı profil varlıkları (Low/Medium/High) ve WaterPhysicsTest sahnesi.</summary>
    public static class FluidTools
    {
        [MenuItem("KatKat/Sıvı profillerini oluştur")]
        public static void CreateProfiles()
        {
            const string dir = "Assets/KatKat/Resources/Fluid";
            System.IO.Directory.CreateDirectory(dir);
            foreach (var q in new[] { "Low", "Medium", "High" })
            {
                string path = $"{dir}/FluidProfile_{q}.asset";
                if (AssetDatabase.LoadAssetAtPath<FluidSimulationProfile>(path) != null) continue;
                var p = ScriptableObject.CreateInstance<FluidSimulationProfile>();
                p.ApplyQuality(q);
                AssetDatabase.CreateAsset(p, path);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Sıvı] profiller hazır");
        }

        [MenuItem("KatKat/WaterPhysicsTest sahnesini oluştur")]
        public static void CreateTestScene()
        {
            CreateProfiles();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.orthographic = true;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            new GameObject("WaterPhysicsTest").AddComponent<WaterPhysicsTest>();
            EditorSceneManager.SaveScene(scene, "Assets/KatKat/Scenes/WaterPhysicsTest.unity");
            Debug.Log("[Sıvı] WaterPhysicsTest sahnesi kaydedildi");
        }

        /// <summary>Toplu yakalama: test sahnesinin birkaç senaryosu → Logs/captures/tank/test_sahnesi_*.png ve rapor.</summary>
        public static void CaptureTestScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera").AddComponent<Camera>();
            cam.tag = "MainCamera"; cam.orthographic = true; cam.transform.position = new Vector3(0f, 0f, -10f);
            var dir = System.IO.Path.Combine("Logs", "captures", "tank");
            System.IO.Directory.CreateDirectory(dir);
            var sb = new System.Text.StringBuilder();
            foreach (var (n, sec) in new[] { (1, 3f), (3, 10f), (5, 8f), (7, 9f), (11, 6f), (13, 6f), (14, 12f), (15, 6f) })
            {
                var go = new GameObject("WaterPhysicsTest");
                var t = go.AddComponent<WaterPhysicsTest>();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                string info = t.SimulateForCapture(n, sec);
                sw.Stop();
                var rt = new RenderTexture(720, 1280, 24);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(720, 1280, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 720, 1280), 0, 0);
                tex.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"test_sahnesi_{n:00}.png"), tex.EncodeToPNG());
                RenderTexture.active = null; cam.targetTexture = null;
                Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
                sb.Append($"== {info}\n(gerçek {sw.ElapsedMilliseconds} ms / {sec * 60:0} kare)\n\n");
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "test_sahnesi_rapor.txt"), sb.ToString());
        }

        /// <summary>Toplu kip: profiller + sahne.</summary>
        public static void RunBatch() => CreateTestScene();
    }
}
