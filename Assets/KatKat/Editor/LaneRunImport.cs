using System.Linq;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-02 köprü koşusu testi (kullanıcı: "test amaçlı yap"; karakter docs/3d/karakter): Resources/LaneRun altındaki FBX'ler
    /// eski (Legacy) animasyon tipiyle içe alınır; koşu, klipleri kendisi örnekler (SampleAnimation), Animator gerekmez.
    /// </summary>
    public sealed class LaneRunImport : AssetPostprocessor
    {
        private bool Ours => assetPath.Replace('\\', '/').Contains("/Resources/LaneRun/");

        private void OnPreprocessTexture()
        {
            if (!Ours) return;
            var ti = (TextureImporter)assetImporter;
            ti.maxTextureSize = 1024; // 2048 doku: telefonda 1024 yeterli
            ti.mipmapEnabled = true;
        }

        private void OnPreprocessModel()
        {
            if (!Ours) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Legacy;
            mi.importAnimation = assetPath.Contains("@");
            mi.importCameras = false;
            mi.importLights = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.isReadable = false;
        }

        /// <summary>Batch: model bilgisi (kemikler, boy, malzemeler, klipler) günlüğe.</summary>
        public static void Inspect()
        {
            AssetDatabase.Refresh();
            var go = Resources.Load<GameObject>("LaneRun/karakter");
            Debug.Log("[LaneRun] model: " + (go != null));
            if (go != null)
            {
                var inst = Object.Instantiate(go);
                var rs = inst.GetComponentsInChildren<Renderer>();
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                Debug.Log("[LaneRun] renderers=" + rs.Length + " bounds=" + b + " scale=" + inst.transform.localScale);
                foreach (var r in rs) Debug.Log("[LaneRun] r " + r.name + " " + r.GetType().Name + " mats=" + string.Join(",", r.sharedMaterials.Select(m => m == null ? "null" : m.name + ":" + m.shader.name + ":" + (m.mainTexture != null ? m.mainTexture.name : "-"))));
                foreach (Transform t in inst.GetComponentsInChildren<Transform>()) if (t.name.Contains("Hips") || t.parent == inst.transform) Debug.Log("[LaneRun] t " + t.name + " lp=" + t.localPosition + " lr=" + t.localEulerAngles + " ls=" + t.localScale);
                Debug.Log("[LaneRun] anim comp=" + (inst.GetComponent<Animation>() != null) + " animator=" + (inst.GetComponent<Animator>() != null));
            }
            if (go != null)
            {
                var inst = Object.Instantiate(go);
                var smr = inst.GetComponentInChildren<SkinnedMeshRenderer>();
                Transform hips = null; foreach (var t in inst.GetComponentsInChildren<Transform>()) if (t.name.EndsWith("Hips")) hips = t;
                var walk = Resources.LoadAll<AnimationClip>("LaneRun/karakter@Walk")[0];
                foreach (float u in new[] { 0f, 0.5f, 0.999f })
                {
                    walk.SampleAnimation(inst, walk.length * u);
                    var m = new Mesh(); smr.BakeMesh(m);
                    var v = m.vertices; Vector3 mn = Vector3.one * 1e9f, mx = -mn;
                    foreach (var p in v) { var w = inst.transform.InverseTransformPoint(smr.transform.TransformPoint(p)); mn = Vector3.Min(mn, w); mx = Vector3.Max(mx, w); }
                    Debug.Log("[LaneRun] walk u=" + u + " min=" + mn.ToString("F3") + " max=" + mx.ToString("F3") + " hips lp=" + hips.localPosition.ToString("F3") + " lr=" + hips.localEulerAngles.ToString("F1"));
                }
            }
            foreach (var n in new[] { "Walk", "Victory", "Wave" })
            {
                var clips = Resources.LoadAll<AnimationClip>("LaneRun/karakter@" + n);
                foreach (var c in clips) Debug.Log("[LaneRun] clip " + n + ": " + c.name + " len=" + c.length + " legacy=" + c.legacy + " loop=" + c.isLooping);
            }
        }

        public static void InspectBatch() { try { Inspect(); } finally { EditorApplication.Exit(0); } }
    }
}
