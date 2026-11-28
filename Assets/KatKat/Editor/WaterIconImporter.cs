using System;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-11-28 sulu taş yüzleri (kullanıcı: "masaüstü/Parlak Sulu Beşli İkon Seti.png bunları kullanalım"; kaynak
    /// docs/varliklar/gorseller/taslar/sulu-ikon-seti.png, kesimler Resources/PremiumV6/water/*.png, 512 px, yüz 496 px):
    /// sprite, birim = 512 px (taş hücresi 1 birim), Kaiser mip + trilinear (5–8 kat küçük gösteriliyor). Oyuk suyu maskeleri
    /// (*-mask.png, görselden renkle çıkarıldı, yıldızda merkezden taşma dolgusu) okunabilir ve sıkıştırmasız.
    /// </summary>
    public sealed class WaterIconImporter : AssetPostprocessor
    {
        public const string Folder = "Assets/KatKat/Resources/PremiumV6/water/";

        public override uint GetVersion() => 1;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder, StringComparison.Ordinal)) return;
            var ti = (TextureImporter)assetImporter;
            if (assetPath.EndsWith("-mask.png", StringComparison.Ordinal))
            {
                // Su maskesi (192 px, alfa): çalışma anında okunur; sıkıştırmasız, mip yok.
                ti.textureType = TextureImporterType.Default;
                ti.isReadable = true;
                ti.mipmapEnabled = false;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.wrapMode = TextureWrapMode.Clamp;
                return;
            }
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = 512f;
            ti.mipmapEnabled = true;
            ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            ti.sRGBTexture = true;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.maxTextureSize = 512;
            ti.isReadable = false;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            s.spriteAlignment = (int)SpriteAlignment.Center;
            ti.SetTextureSettings(s);
        }
    }
}
