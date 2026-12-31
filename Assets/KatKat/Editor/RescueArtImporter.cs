using System;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// Kurtarma Merkezi (Resources/Rescue): paket dokuyu sıkıştırmasız istiyordu (üç plaka ~27 MB bellek ve APK); görünür fark
    /// olmadan ASTC kullanılır. 2026-12-31: paket küçülsün diye harita çizimleri 6×6, ana sayfa parçaları 5×5. Sesler Vorbis.
    /// Unity, kenarı ikinin kuvveti olmayan mipmap'li dokuyu sıkıştırmaz (ham RGBA kalır; harita 270 MB bellekti): bunlar içe aktarmada
    /// bir büyük kuvvete tamamlanır. Bu yüzden Rescue/Home ve Rescue/Map çizimlerinin oranı dokudan değil yerleşim verisinden okunur.
    /// </summary>
    public sealed class RescueArtImporter : AssetPostprocessor
    {
        private const string Dir = "Assets/KatKat/Resources/Rescue/";

        public override uint GetVersion() => 5;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Dir, StringComparison.Ordinal)) return;
            var ti = (TextureImporter)assetImporter;
            if (assetPath.StartsWith(Dir + "Map/", StringComparison.Ordinal) && MapTexture(ti)) return;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = assetPath.StartsWith(Dir + "Home/", StringComparison.Ordinal); // düğmeler 3–5 kat küçülerek çizilir, kenarı tırtıklanmasın
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            int max = assetPath.EndsWith("Home/logo.png", StringComparison.Ordinal) ? 1024 : 4096; // logo ekranda ~250 px
            ti.maxTextureSize = max;
            ti.npotScale = ti.mipmapEnabled ? TextureImporterNPOTScale.ToLarger : TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.isReadable = false;
            var home = ti.mipmapEnabled ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_4x4;
            ti.SetPlatformTextureSettings(ShellAssetImporter.AndroidAstc(max, home));
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "iPhone", overridden = true, maxTextureSize = max, format = home, compressionQuality = 100,
            });
        }

        /// <summary>Takımadalar haritası: deniz dokuları ve maskeler ham veri; çizimler uzaktan titremesin diye mipmap'li.</summary>
        private static bool MapTexture(TextureImporter ti)
        {
            string p = ti.assetPath, n = System.IO.Path.GetFileNameWithoutExtension(p);
            bool sea = p.Contains("/Map/Sea/"), shore = n == "kiyi" || n == "kiyi_ada", data = sea || shore || n == "akis" || n == "maske";
            ti.textureType = TextureImporterType.Default;
            ti.npotScale = data ? TextureImporterNPOTScale.None : TextureImporterNPOTScale.ToLarger;
            ti.isReadable = false;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.sRGBTexture = !data || n == "kiyi";
            ti.alphaIsTransparency = !data;
            ti.mipmapEnabled = !data || sea;
            ti.wrapMode = sea ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            ti.filterMode = n == "kiyi_ada" ? FilterMode.Point : data ? FilterMode.Bilinear : FilterMode.Trilinear;
            ti.maxTextureSize = 4096;
            ti.textureCompression = data ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
            var f = !data ? TextureImporterFormat.ASTC_6x6 : shore ? TextureImporterFormat.R8 : sea ? TextureImporterFormat.RGBA32 : TextureImporterFormat.RGB24;
            foreach (var platform in new[] { "Android", "iPhone" })
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = platform, overridden = true, maxTextureSize = 4096, format = f, compressionQuality = 100 });
            return true;
        }

        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Dir, StringComparison.Ordinal)) return;
            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            s.loadType = AudioClipLoadType.CompressedInMemory;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            ai.defaultSampleSettings = s;
        }
    }
}
