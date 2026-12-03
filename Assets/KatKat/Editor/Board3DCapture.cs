using System.IO;
using System.Text;
using KatKat.Board3D;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-04 3D tahta prototipi: sahneyi kurar (Scenes/Board3DPrototype.unity, yapı listesinde değil) ve doğrular. Farklı ekran
    /// oranları (9:16, 9:20, 3:4) ve kamera açıları (45/55/70°) yakalaması; bütün üst taşlarda ışınla seçme sınaması (taşın üst yüz
    /// merkezinin ekran noktası → aynı hücre); bazı üst katmanlar kaldırılınca alttakinin yerinde kaldığı ve yapının alçaldığı.
    /// Çıktı Logs/captures/board3d/*.png, Logs/board3d_prototype.md. Komut: tools/unity.ps1 board3d-proto.
    /// </summary>
    public static class Board3DCapture
    {
        private const string ScenePath = "Assets/KatKat/Scenes/Board3DPrototype.unity";

        public static void RunBatch()
        {
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var root = new GameObject("GameScene");
                var boardGo = new GameObject("BoardRoot");
                boardGo.transform.SetParent(root.transform, false);
                var board = boardGo.AddComponent<BoardRenderer3D>();
                board.Settings = AssetDatabase.LoadAssetAtPath<BoardVisualSettings>("Assets/KatKat/Resources/Board3D/BoardVisualSettings.asset");
                var proto = boardGo.AddComponent<Board3DPrototype>();
                proto.Board = board;
                EditorSceneManager.SaveScene(scene, ScenePath);

                // Doğrulama ve yakalama (kurulu nesneler sahneye kaydedilmez: sahne yalnız BoardRoot + bileşenler).
                proto.BuildSample();
                string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs/captures/board3d");
                Directory.CreateDirectory(dir);
                var sb = new StringBuilder("# 3D tahta prototipi\n\n");
                var s = board.Settings;
                float el0 = s.CameraElevation;
                Shot(board, dir, "01_9x16_55", 1080, 1920);
                Shot(board, dir, "02_9x20_55", 1080, 2400);
                Shot(board, dir, "03_3x4_55", 1536, 2048);
                s.CameraElevation = 45f; Shot(board, dir, "04_9x16_45", 1080, 1920);
                s.CameraElevation = 70f; Shot(board, dir, "05_9x16_70", 1080, 1920);
                s.CameraElevation = el0;

                // Seçme: her hücrenin üst yüz merkezi ekrana izdüşür → ışın aynı hücreyi bulmalı.
                var rt = new RenderTexture(1080, 1920, 24);
                board.BoardCamera.targetTexture = rt;
                board.FitCamera();
                int ok = 0, total = 0;
                var miss = new StringBuilder();
                for (int r = 0; r < board.Rows; r++)
                for (int c = 0; c < board.Columns; c++)
                {
                    if (board.Height(r, c) == 0) continue;
                    total++;
                    var p = board.TopWorld(r, c) - new Vector3(0f, 0.02f, 0f);
                    var sp = board.BoardCamera.WorldToScreenPoint(p);
                    if (board.TryPick(sp, out int pr, out int pc, true) && pr == r && pc == c) ok++;
                    else miss.Append($" ({r},{c})→({pr},{pc})");
                }
                sb.AppendLine($"- Işınla seçme: {ok}/{total} üst taş doğru hücre{(miss.Length > 0 ? "; hatalı:" + miss : "")}");

                // Üst katman kaldırma: alttaki taşın dünya konumu değişmemeli; yükseklik azalmalı.
                int rr = 3, cc = 2;
                int h0 = board.Height(rr, cc);
                var belowPos = board.StonesAt(rr, cc)[h0 - 2].transform.position;
                board.RemoveTop(rr, cc);
                board.CompleteAnimations();
                var after = board.StonesAt(rr, cc)[h0 - 2];
                bool stay = (after.transform.position - belowPos).sqrMagnitude < 1e-8f;
                sb.AppendLine($"- Üst katman kaldırma ({rr},{cc}): yükseklik {h0} → {board.Height(rr, cc)}, alttaki taş yerinde: {(stay ? "evet" : "HAYIR")}, alttaki seçilebilir: {after.IsTopLayer}");
                // Tepeyi kazı: ortadaki 4'lük hücrelerden ve çevreden birer/ikişer katman.
                foreach (var (r, c, n) in new[] { (2, 2, 2), (2, 3, 3), (3, 3, 1), (1, 2, 1), (4, 3, 2), (5, 1, 1) })
                    for (int k = 0; k < n; k++) board.RemoveTop(r, c);
                board.CompleteAnimations();
                board.BoardCamera.targetTexture = null;
                rt.Release();
                Shot(board, dir, "06_9x16_55_kazilmis", 1080, 1920);
                // Örtüşme sınaması için yakın plan: ortadaki tepe.
                sb.AppendLine($"- Kamera: dik izdüşüm, yükselme {s.CameraElevation}°, sapma 0°, yuvarlanma 0°");
                sb.AppendLine($"- Taş: {s.StoneWidth} × {s.StoneHeight} × {s.StoneDepth}, hücre aralığı {s.CellGap}, katman aralığı {s.LayerGap}, katman adımı {s.LayerStep}");
                sb.AppendLine($"- Tepsi iç taban (dünya): {board.Tray.FloorY:0.###}; ızgara kökü y {board.GridRoot.position.y:0.###}");
                File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), "Logs/board3d_prototype.md"), sb.ToString());
                Debug.Log("[KatKat] board3d-proto\n" + sb);
                EditorApplication.Exit(ok == total && stay ? 0 : 1);
            }
            catch (System.Exception e) { Debug.LogError(e); EditorApplication.Exit(1); }
        }

        private static void Shot(BoardRenderer3D board, string dir, string name, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            var cam = board.BoardCamera;
            cam.targetTexture = rt;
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
