using System;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-07 blok indirme referans görünümü (kullanıcının referans sayfası; "bire bir bunu istiyorum"): Resources/DropRef altındaki
    /// parçalar. Tek Sprite, mip yok, ASTC 4×4. Dilimlenen parçaların kenarları (9 dilim) burada: görev paneli, çubuk, dolgu, alt taban.
    /// </summary>
    public sealed class DropRefImporter : AssetPostprocessor
    {
        private const string Dir = "Assets/KatKat/Resources/DropRef/";
        /// <summary>2026-12-07: diğer temalar (tools/drop-theme.js) aynı ayarlarla.</summary>
        private const string ThemesDir = "Assets/KatKat/Resources/DropThemes/";

        public override uint GetVersion() => 3;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Dir, StringComparison.Ordinal) && !assetPath.StartsWith(ThemesDir, StringComparison.Ordinal)) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.mipmapEnabled = false;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.maxTextureSize = 1024;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.isReadable = false;
            ti.spritePixelsPerUnit = 100f;
            ti.SetPlatformTextureSettings(ShellAssetImporter.AndroidAstc(1024, TextureImporterFormat.ASTC_4x4));
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "iPhone", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.ASTC_4x4, compressionQuality = 100,
            });
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(s);
            ti.spriteBorder = Border(System.IO.Path.GetFileNameWithoutExtension(assetPath));
        }

        /// <summary>9 dilim kenarları (sol, alt, sağ, üst; piksel).</summary>
        private static Vector4 Border(string name)
        {
            switch (name)
            {
                case "goalpanel": return new Vector4(56f, 0f, 56f, 0f);
                case "fill": return new Vector4(22f, 0f, 22f, 0f);
                case "base": return new Vector4(280f, 0f, 280f, 0f);
                case "toppanel": return new Vector4(70f, 70f, 70f, 70f); // 2026-12-13 prototip üst paneli (DropThemes/dmm)
                case "goalbox": return new Vector4(64f, 64f, 64f, 64f); // 2026-12-13 prototip görev/yıldız kutusu
                default: return Vector4.zero;
            }
        }
    }
}
