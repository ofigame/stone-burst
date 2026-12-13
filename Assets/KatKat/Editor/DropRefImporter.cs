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
        /// <summary>2026-12-13 Crystal Satin arayüz parçaları (ChatGPT paftaları, tools/pafta_kes.ps1); aynı ayarlar, kendi 9 dilimleri.</summary>
        private const string SatinDir = "Assets/KatKat/Resources/DropSatin/";

        public override uint GetVersion() => 5;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Dir, StringComparison.Ordinal) && !assetPath.StartsWith(ThemesDir, StringComparison.Ordinal)
                && !assetPath.StartsWith(SatinDir, StringComparison.Ordinal)) return;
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
            ti.spriteBorder = assetPath.StartsWith(SatinDir, StringComparison.Ordinal)
                ? SatinBorder(System.IO.Path.GetFileNameWithoutExtension(assetPath))
                : Border(System.IO.Path.GetFileNameWithoutExtension(assetPath));
        }

        /// <summary>Crystal Satin 9 dilim kenarları (sol, alt, sağ, üst; piksel). Köşe yarıçapı + altın kenar + gölge payı.</summary>
        private static Vector4 SatinBorder(string name)
        {
            switch (name)
            {
                case "top_panel_bg": return new Vector4(96f, 70f, 96f, 70f);
                case "bottom_panel_bg": return new Vector4(82f, 70f, 82f, 70f);
                case "phase_strip_teal": case "phase_strip_purple": case "phase_strip_amber": return new Vector4(70f, 0f, 70f, 0f);
                case "mastery_bar_track": case "star_bar_fill": return new Vector4(46f, 0f, 46f, 0f);
                case "mastery_bar_fill": return new Vector4(32f, 0f, 32f, 0f);
                case "card_bg": return new Vector4(90f, 90f, 90f, 90f);
                case "card_row": return new Vector4(60f, 0f, 60f, 0f);
                case "button_primary": return new Vector4(64f, 0f, 64f, 0f);
                case "button_secondary": case "button_tertiary": return new Vector4(52f, 0f, 52f, 0f);
                case "league_row_highlight": case "row_warning": return new Vector4(48f, 0f, 48f, 0f);
                case "moves_box": return new Vector4(86f, 0f, 86f, 0f);
                case "wave_box": return new Vector4(68f, 0f, 68f, 0f);
                case "next_blocks_box": return new Vector4(56f, 50f, 56f, 50f);
                case "goal_slot": return new Vector4(50f, 50f, 50f, 50f);
                case "rocket_slot_empty": case "rocket_slot_filled": case "rocket_slot_ready": case "reinforce_slot_empty": case "reinforce_slot_filled": return new Vector4(64f, 64f, 64f, 64f);
                case "booster_button_normal": case "booster_button_pressed": case "booster_button_locked": return new Vector4(80f, 80f, 80f, 80f);
                default: return Vector4.zero;
            }
        }

        /// <summary>9 dilim kenarları (sol, alt, sağ, üst; piksel).</summary>
        private static Vector4 Border(string name)
        {
            switch (name)
            {
                case "goalpanel": return new Vector4(56f, 0f, 56f, 0f);
                case "fill": return new Vector4(22f, 0f, 22f, 0f);
                case "base": return new Vector4(280f, 0f, 280f, 0f);
                default: return Vector4.zero;
            }
        }
    }
}
