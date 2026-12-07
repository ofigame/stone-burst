using System;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-08 işçi bölümü (kullanıcı: "yılan bölümü gibi kafeste bekleyen işçimiz olsun. Daha önce verdiğim bir 3d model karakter
    /// vardı onu kullanırız"): Resources/Models/Worker altındaki karakter (docs/3d/karakter, worker.fbx) ve animasyonları (worker@walk,
    /// push, idle, victory, happy). Eski usul (Legacy) animasyon: oyunda Animation bileşeniyle oynatılır, Animator denetleyicisi gerekmez.
    /// Animasyon dosyalarında malzeme alınmaz; dokular 1024'e sınırlı.
    /// </summary>
    public sealed class WorkerModelImporter : AssetPostprocessor
    {
        private const string Dir = "Assets/KatKat/Resources/Models/Worker/";

        public override uint GetVersion() => 1;

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Dir, StringComparison.Ordinal)) return;
            var mi = (ModelImporter)assetImporter;
            bool anim = assetPath.Contains("@");
            mi.animationType = ModelImporterAnimationType.Legacy;
            mi.generateAnimations = ModelImporterGenerateAnimations.GenerateAnimations;
            mi.importAnimation = anim;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.materialImportMode = anim ? ModelImporterMaterialImportMode.None : ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.meshCompression = ModelImporterMeshCompression.Medium;
            mi.isReadable = false;
            mi.animationCompression = ModelImporterAnimationCompression.KeyframeReductionAndCompression;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Dir, StringComparison.Ordinal)) return;
            var ti = (TextureImporter)assetImporter;
            ti.maxTextureSize = 1024;
            ti.textureCompression = TextureImporterCompression.Compressed;
        }
    }
}
