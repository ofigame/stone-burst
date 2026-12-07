using System;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-04 blok indirme ekranı (kullanıcı ham görseli; parçalar Resources/DropHud): UI sprite, mip yok, NPOT ölçeklenmez.
    /// Yıldız çubuğu yatayda uzayıp kısalır (sol yıldız ve sağ uç sabit kenar).
    /// </summary>
    public sealed class DropHudImporter : AssetPostprocessor
    {
        private const string Dir = "Assets/KatKat/Resources/DropHud/";

        public override uint GetVersion() => 3;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Dir, StringComparison.Ordinal)) return;
            if (assetPath.StartsWith(Dir + "Crate/", StringComparison.Ordinal)) return; // 3D kasa dokuları (eski Test/Crate): kendi ayarları kalır
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.Compressed;
            // Yatayda uzayan parçalar: çubuk (sol yıldız ve sağ uç sabit), yeşil dolgu (yuvarlak uçlar sabit).
            ti.spriteBorder = assetPath.EndsWith("/bar2.png", StringComparison.Ordinal) ? new Vector4(70f, 0f, 28f, 0f)
                : assetPath.EndsWith("/fill.png", StringComparison.Ordinal) ? new Vector4(22f, 0f, 22f, 0f) : Vector4.zero;
        }
    }
}
