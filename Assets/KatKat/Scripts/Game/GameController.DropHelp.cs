using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-08 blok indirme yardımları.
    /// <para>İpucu (kullanıcı: "oyuncu bir süre dokunmazsa en büyük grubun çevresini çizerek hatırlatsın"): patlatma aşamasında tahta
    /// durgunken <see cref="DropHintDelay"/> sn dokunulmazsa, yer değiştirmeyle kurulabilecek en büyük grubun (yer değiştirecek iki taş
    /// dahil) çevresi parlak çizilir; ilk dokunuşta kalkar.</para>
    /// <para>Parmak (kullanıcı: "ilk bölümlerde parmağı kullanarak oyuncuya bloğu hızlı indirmeyi öğretmek amacıyla ekranın sağ tarafında
    /// tahta içerisinde boş bir alanda parmak çıksın ve aşağı kaydırma yapsın parmağın altındada aşağı ok olsun"; "videolar için
    /// kullandığımız parmağı kullan"): ilk <see cref="DropFingerLevels"/> bölümde blok inerken tahtanın sağındaki boş sütunda reklam
    /// videolarındaki 3D el aşağı kaydırır, altında aşağı ok; oyuncu bölümde <see cref="DropFingerSwipes"/> kez hızlı indirince kalkar.</para>
    /// </summary>
    public sealed partial class GameController
    {
        public const float DropHintDelay = 5f;
        public const int DropFingerLevels = 3, DropFingerSwipes = 2;

        private float _dropIdleT;
        private bool _dropHintShown;
        private int _dropFastCount;

        /// <summary>Testler: ipucu çizgisi görünüyor mu.</summary>
        public bool DropHintVisible => _dropHintShown;

        private void DropHelpReset()
        {
            _dropIdleT = 0f;
            _dropFastCount = 0;
            DropHintHide();
            _hud.DropFingerSet(false, Vector3.zero, Vector3.zero);
        }

        private void DropHintHide()
        {
            _dropHintShown = false;
            if (Board3DBridge.IsOn && Board3DBridge.Instance.Renderer != null) Board3DBridge.Instance.Renderer.HideGroupHint();
        }

        /// <summary>Her kare (DropTick başında; paneller açıkken çağrılmaz).</summary>
        private void DropHelpTick(float dt)
        {
            var rend = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            var s = _session.State;
            bool press = Input.touchCount > 0 || Input.GetMouseButton(0);
            bool calm = rend != null && DropSwapMode && CurrentPhase == Phase.Idle && _loose.Count == 0 && !_specialMoving && !DropScrollBusy
                && !_snakeOn && !_workOn && _crateStrikes <= 0 && _iceFlying <= 0 && !rend.SwapAnimating && !rend.CrateBusy && s.MovesLeft > 0;
            if (press || !calm)
            {
                _dropIdleT = 0f;
                if (_dropHintShown) DropHintHide();
            }
            else if (!_dropHintShown)
            {
                _dropIdleT += dt;
                if (_dropIdleT >= DropHintDelay)
                {
                    _dropIdleT = 0f; // grup yoksa bir süre sonra yeniden bakılır
                    var g = DropBestSwapGroup();
                    if (g != null) { rend.ShowGroupHint(g); _dropHintShown = true; }
                }
            }
            if (_dropHintShown) rend.TickGroupHint(dt);
            DropFingerTick();
        }

        /// <summary>Yer değiştirmeyle kurulabilecek en büyük grup (yer değiştirecek taşın eski hücresi dahil); yoksa null.
        /// Kayan tahtada yalnız görünen satırlar.</summary>
        private List<int> DropBestSwapGroup()
        {
            var b = _session.State.Board;
            bool lines = _session.State.DropLineMatch;
            int top = DropTopRow;
            List<int> best = null;
            int src = -1;
            for (int y = top; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    for (int d = 0; d < 2; d++)
                    {
                        int nx = x + (d == 0 ? 1 : 0), ny = y + (d == 1 ? 1 : 0);
                        if (!b.InBounds(nx, ny)) continue;
                        for (int k = 0; k < 2; k++)
                        {
                            int ax = k == 0 ? x : nx, ay = k == 0 ? y : ny, cx = k == 0 ? nx : x, cy = k == 0 ? ny : y;
                            var g = RulesEngine.SwapGroupPreview(b, ax, ay, cx, cy, lines);
                            if (g == null || (best != null && g.Count <= best.Count)) continue;
                            bool hidden = false;
                            foreach (int i in g) if (b.Y(i) < top) { hidden = true; break; }
                            if (hidden) continue; // kayan tahtada grup görünmeyen satırlara uzanıyorsa gösterilmez
                            best = new List<int>(g);
                            src = b.Index(ax, ay);
                        }
                    }
            if (best == null) return null;
            if (!best.Contains(src)) best.Add(src);
            return best;
        }

        /// <summary>Parmak: ilk bölümlerde blok inerken (hızlı indirme henüz yeterince yapılmadıysa) sağdaki boş sütunda.</summary>
        private void DropFingerTick()
        {
            var s = _session.State;
            bool main = _level != null && _level.Id != null && _level.Id.StartsWith("drop_");
            bool want = main && _dropLv <= DropFingerLevels && _dropFastCount < DropFingerSwipes && !s.DropFilled && _pieceLeft > 0 && !_dropFast
                && CurrentPhase == Phase.Idle && !_snakeOn && !_workOn && Board3DBridge.IsOn;
            if (!want) { _hud.DropFingerSet(false, Vector3.zero, Vector3.zero); return; }
            var b = s.Board;
            int top = DropTopRow, r0 = top + 1, r1 = Mathf.Min(b.Height - 1, top + 4);
            // Sağ yarıda, üst satırları boş en sağdaki sütun (el parmak ucunun sağına uzandığı için en sağdan bir önceki).
            int col = b.Width - 2;
            for (int x = b.Width - 2; x > b.Width / 2; x--)
            {
                bool free = true;
                for (int y = top; y <= r1 && free; y++) if (b[x, y].Layers.Count > 0 || DropBlocks.Solid(b[x, y])) free = false;
                foreach (var o in _loose) if (o.X == x && o.RowF <= r1 + 1) free = false;
                if (free) { col = x; break; }
            }
            var br = Board3DBridge.Instance;
            _hud.DropFingerSet(true, br.CellWorld(col, r0), br.CellWorld(col, r1));
        }
    }
}
