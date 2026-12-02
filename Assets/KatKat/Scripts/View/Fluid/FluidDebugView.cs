using UnityEngine;

namespace KatKat.View.Fluid
{
    /// <summary>
    /// 2026-12-01 tank prototipi: sıvı hata ayıklama ekranı. F3 aç/kapa, F1 engel maskesi, F2 akış yönü. Tank / tahta / tahliye /
    /// toplam kütle, korunum hatası, aktif hücre, simülasyon ve çizim süresi, FPS.
    /// </summary>
    public sealed class FluidDebugView : MonoBehaviour
    {
        public System.Func<FluidWorld> World;
        public System.Func<FluidRenderer> Renderer;
        public bool Show;
        private float _fps = 60f;
        private GUIStyle _style;

        private void Update()
        {
            float dt = Mathf.Max(1e-4f, Time.unscaledDeltaTime);
            _fps = Mathf.Lerp(_fps, 1f / dt, 0.05f);
            var r = Renderer?.Invoke();
            if (Input.GetKeyDown(KeyCode.F3)) Show = !Show;
            if (r != null && Input.GetKeyDown(KeyCode.F1)) r.DebugView = r.DebugView == 1 ? 0 : 1;
            if (r != null && Input.GetKeyDown(KeyCode.F2)) r.DebugView = r.DebugView == 2 ? 0 : 2;
        }

        public string Text()
        {
            var w = World?.Invoke();
            var r = Renderer?.Invoke();
            if (w == null) return "sıvı yok";
            return $"Tank   {w.TankMass,9:0.0}\nTahta  {w.BoardMass,9:0.0}\nTahliye{w.Drained,9:0.0}\nToplam {w.TankMass + w.BoardMass + w.Drained,9:0.0} / {w.TankInitial:0.0}\n" +
                   $"Hata   {w.MassError,9:0.000}\nAktif hücre {w.Sim.ActiveCells}  ({w.W}×{w.H})\nSim {w.SimMs:0.00} ms ({w.StepsLastFrame} adım)  Çizim {(r != null ? r.RenderMs : 0f):0.00} ms\nFPS {_fps:0}\n" +
                   $"F1 engel  F2 akış  F3 kapat  (görünüm {(r != null ? r.DebugView : 0)})";
        }

        private void OnGUI()
        {
            if (!Show) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = Mathf.Max(12, Screen.height / 70) };
            var txt = Text();
            var size = _style.CalcSize(new GUIContent(txt));
            GUI.Box(new Rect(8, 8, size.x + 12, size.y + 8), txt, _style);
        }
    }
}
