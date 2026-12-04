using System.Collections.Generic;
using System.IO;
using System.Text;
using KatKat.Board3D;
using KatKat.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-04 "Stone Burst – 3D Oyun Alanı Görsel ve Teknik Revizyonu" §18: ana oyundan bağımsız 3D görsel test sahnesi. Aynı
    /// BoardRenderer3D (tepsi, taş prefabları, kamera, ışık, gerçek zamanlı gölge) boş bir sahnede kurulur; dört test ayrı yakalanır:
    /// 1 boş tepsi (iç gölgeler), 2 tek taş (oturma ve temas gölgesi), 3 dört katman (hiza, birbirine gölge), 4 farklı yükseklikler
    /// (komşu gölgeleri, okunabilirlik, beş renk). Kamera açısı KATKAT_LAB_ELEV ("50,55,60,65,70"; boşsa ayardaki) için ayrı ayrı.
    /// Ek olarak 4. testte üst taş kaldırılıp yeniden çizilir (gölge güncellemesi). Çıktı Logs/captures/lab/*.png, Logs/board3d_lab.md.
    /// Komut: tools/unity.ps1 board3d-lab.
    /// </summary>
    public static class Board3DLab
    {
        private static readonly LayerColor[] Five = { LayerColor.Coral, LayerColor.Blue, LayerColor.Purple, LayerColor.Yellow, LayerColor.Navy };

        // Satır yukarıdan (arka), rakam = yığın yüksekliği. Hepsi 5x5 tahta (aynı tepsi).
        private static readonly (string name, string[] rows)[] Cases =
        {
            ("1_bos_tepsi", new[] { ".....", ".....", ".....", ".....", "....." }),
            ("2_tek_tas", new[] { ".....", ".....", "..1..", ".....", "....." }),
            ("3_dort_katman", new[] { ".....", ".....", "..4..", ".....", "....." }),
            ("4_farkli_yukseklik", new[] { ".....", ".1234", ".2443", ".1321", "....." }),
        };

        public static void RunBatch()
        {
            try
            {
                var settings = AssetDatabase.LoadAssetAtPath<BoardVisualSettings>("Assets/KatKat/Resources/Board3D/BoardVisualSettings.asset");
                float el0 = settings.CameraElevation;
                string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs/captures/lab");
                Directory.CreateDirectory(dir);
                foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
                var sb = new StringBuilder("# 3D görsel test sahnesi\n\n");
                string env = System.Environment.GetEnvironmentVariable("KATKAT_LAB_ELEV");
                var elevs = new List<float>();
                if (string.IsNullOrEmpty(env)) elevs.Add(el0);
                else foreach (var e in env.Split(',')) elevs.Add(float.Parse(e, System.Globalization.CultureInfo.InvariantCulture));
                try
                {
                    foreach (float el in elevs)
                    {
                        settings.CameraElevation = el;
                        foreach (var (name, rows) in Cases)
                        {
                            var board = Setup(settings, rows);
                            // Yeni sahne kullanılmayan varlıkları boşaltıp ayarı diskten yeniden yükleyebilir: açı kurulumdan sonra verilir.
                            board.Settings.CameraElevation = el;
                            Shot(board, dir, $"{el:00}_{name}");
                            if (name.StartsWith("4_"))
                            {
                                // Üst taş patlatıldı: gölgesi kalkmalı, alttaki ışık almalı (gerçek render; elle düzeltme yok).
                                board.RemoveTop(2, 2);
                                board.CompleteAnimations();
                                Shot(board, dir, $"{el:00}_{name}_ustu_kalkti");
                            }
                        }
                        sb.AppendLine($"- {el}°: {Cases.Length} test + üst taş kaldırma");
                    }
                }
                finally { settings.CameraElevation = el0; }
                settings = AssetDatabase.LoadAssetAtPath<BoardVisualSettings>("Assets/KatKat/Resources/Board3D/BoardVisualSettings.asset");
                settings.CameraElevation = el0;
                var s = settings;
                sb.AppendLine();
                sb.AppendLine($"- Kamera: {(s.Perspective ? "perspektif" : "dik izdüşüm")}, yükselme {el0}°, sapma 0°, yuvarlanma 0°");
                sb.AppendLine($"- Taş: {s.StoneWidth} × {s.StoneDepth} × {s.StoneHeight}, hücre adımı {s.CellSizeX}, katman adımı {s.LayerStep}");
                sb.AppendLine($"- Ana ışık: yön (x {s.KeyLightAngles.x}°, y {s.KeyLightAngles.y}°), şiddet {s.KeyLightIntensity}, yumuşak gölge, gölge gücü {s.ShadowStrength}, sapma {s.ShadowBias}/{s.ShadowNormalBias}");
                sb.AppendLine($"- Dolgu ışığı: {s.FillLightIntensity} (gölgesiz)");
                sb.AppendLine($"- Taş malzemesi: metalik {s.StoneMetallic}, pürüzsüzlük {s.StoneSmoothness}, ışıma {s.StoneEmission}");
                sb.AppendLine($"- Tepsi: pürüzsüzlük {s.TraySmoothness}, kenar payı {s.TrayPadding}");
                File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), "Logs/board3d_lab.md"), sb.ToString());
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogError(e); EditorApplication.Exit(1); }
        }

        private static BoardRenderer3D Setup(BoardVisualSettings settings, string[] rows)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("GameplayScene");
            var boardGo = new GameObject("BoardRoot");
            boardGo.transform.SetParent(root.transform, false);
            var board = boardGo.AddComponent<BoardRenderer3D>();
            board.Settings = settings != null ? settings : AssetDatabase.LoadAssetAtPath<BoardVisualSettings>("Assets/KatKat/Resources/Board3D/BoardVisualSettings.asset");
            board.ViewportOverride = new Rect(0.05f, 0.06f, 0.9f, 0.88f);
            int h = rows.Length, w = rows[0].Length;
            board.Build(h, w, null, (r, c) =>
            {
                char ch = rows[r][c];
                int n = ch >= '1' && ch <= '9' ? ch - '0' : 0;
                var list = new List<LayerColor>(n);
                for (int k = 0; k < n; k++) list.Add(Five[(r * 2 + c + k * 3) % Five.Length]);
                return list;
            });
            return board;
        }

        private static void Shot(BoardRenderer3D board, string dir, string name)
        {
            const int w = 1080, h = 1080;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            var cam = board.BoardCamera;
            cam.targetTexture = rt;
            cam.aspect = 1f;
            board.FitCamera();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
        }
    }
}
