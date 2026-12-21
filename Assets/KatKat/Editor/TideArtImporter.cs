using System;
using UnityEditor;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-21 Home Tide sanat paketi (ChatGPT "HomeTide_Studio_01", docs/varliklar/tasarim_v1/home_tide/studio_01): Resources/Tide
    /// altındaki dünya katmanları, su kareleri, efektler ve samur pozları. Tek sprite, mip yok, kenar sabit, ASTC 4×4 (en çok 2048:
    /// akıntı kareleri 160×1600, su altı 1152×1900).
    /// </summary>
    public sealed class TideArtImporter : AssetPostprocessor
    {
        private const string Dir = "Assets/KatKat/Resources/Tide/";

        public override uint GetVersion() => 2;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Dir, StringComparison.Ordinal) && !assetPath.StartsWith("Assets/KatKat/Resources/Coast/Art/", StringComparison.Ordinal)) return; // + Kıyı Hazineleri (v32u)
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.mipmapEnabled = false;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            ti.filterMode = UnityEngine.FilterMode.Bilinear;
            ti.maxTextureSize = 2048;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.isReadable = false;
            ti.spritePixelsPerUnit = 100f;
            ti.SetPlatformTextureSettings(ShellAssetImporter.AndroidAstc(2048, TextureImporterFormat.ASTC_4x4));
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "iPhone", overridden = true, maxTextureSize = 2048, format = TextureImporterFormat.ASTC_4x4, compressionQuality = 100,
            });
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = UnityEngine.SpriteMeshType.FullRect;
            ti.SetTextureSettings(s);
        }
    }
}
