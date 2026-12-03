using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// Bağımsız 3D tahta deneme sahnesi (Scenes/Board3DPrototype; ana oyuna bağlı değil): 6 sütun × 7 satır, 1–4 katmanlı hücreler,
    /// beş taş modeli. Dokununca üst katman kalkar; ekrandaki kaydırıcıyla kamera açısı 40–75°. Ayarlar Resources/Board3D/BoardVisualSettings.
    /// </summary>
    public sealed class Board3DPrototype : MonoBehaviour
    {
        public const int Rows = 7, Cols = 6;
        public BoardRenderer3D Board;

        /// <summary>Örnek yükseklikler (satır yukarıdan): kenarlarda alçak, ortada 4'lük tepe; her yükseklik var.</summary>
        public static readonly string[] Heights =
        {
            "112211",
            "123321",
            "234432",
            "234432",
            "123321",
            "122221",
            "111111",
        };

        private static readonly LayerColor[] Palette = { LayerColor.Coral, LayerColor.Blue, LayerColor.Purple, LayerColor.Yellow, LayerColor.Navy };

        public static IReadOnlyList<LayerColor> SampleLayers(int r, int c)
        {
            int h = Heights[r][c] - '0';
            var list = new List<LayerColor>(h);
            for (int k = 0; k < h; k++)
            {
                // Komşu katmanlar farklı; renkler hücreye ve katmana göre dağılır.
                int i = (r * 2 + c * 3 + k * 2 + (k > 0 ? 1 : 0)) % Palette.Length;
                if (k > 0 && Palette[i] == list[k - 1]) i = (i + 1) % Palette.Length;
                list.Add(Palette[i]);
            }
            return list;
        }

        public void BuildSample()
        {
            if (Board == null) Board = GetComponent<BoardRenderer3D>();
            Board.Build(Rows, Cols, null, SampleLayers);
        }

        private void Start() => BuildSample();

        private void Update()
        {
            if (Board == null || Board.BoardCamera == null) return;
            if (Input.GetMouseButtonDown(0) && Board.TryPick(Input.mousePosition, out int r, out int c))
                Board.RemoveTop(r, c);
        }

        private void OnGUI()
        {
            if (Board == null || Board.Settings == null) return;
            float w = Screen.width;
            float u = Mathf.Max(1f, Screen.height / 960f);
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(16 * u) };
            GUI.Label(new Rect(20 * u, 20 * u, w - 40 * u, 28 * u), $"Kamera açısı {Board.Settings.CameraElevation:0}°", style);
            Board.Settings.CameraElevation = GUI.HorizontalSlider(new Rect(20 * u, 52 * u, w - 40 * u, 28 * u), Board.Settings.CameraElevation, 40f, 75f);
            if (GUI.Button(new Rect(20 * u, 86 * u, 160 * u, 40 * u), "Yeniden kur")) BuildSample();
        }
    }
}
