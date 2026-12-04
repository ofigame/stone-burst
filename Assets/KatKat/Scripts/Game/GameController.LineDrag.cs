using KatKat.Core;
using UnityEngine;

namespace KatKat.Game
{
    public sealed partial class GameController
    {
        private bool _lineDragging;
        private Vector2 _lineStart;
        private int _lineX, _lineY;

        private bool BeginLineDrag(Vector2 pos, int x, int y)
        {
            if (!Line3DActive || CurrentPhase != Phase.Idle || _paintMode || _boosterMode != null || _traySlot >= 0)
                return false;
            var c = _session.State.Board[x, y];
            if (!c.IsSelectable && !c.HasSpecial) return false;
            _lineDragging = true;
            _lineStart = pos;
            _lineX = x;
            _lineY = y;
            return true;
        }

        private bool LineDragTick()
        {
            if (!_lineDragging) return false;
            if (!Line3DActive || CurrentPhase != Phase.Idle || _hud.PanelOpen || _menu.IsOpen)
            {
                _lineDragging = false;
                return false;
            }

            Vector2 pos = Input.mousePosition;
            if (Input.touchCount > 0)
            {
                var touch = Input.GetTouch(0);
                if (touch.phase == TouchPhase.Canceled) { _lineDragging = false; return true; }
                if (touch.phase != TouchPhase.Ended) return true;
                pos = touch.position;
            }
            else if (Input.GetMouseButton(0)) return true;

            _lineDragging = false;
            if ((pos - _lineStart).sqrMagnitude < 36f)
            {
                if (_session.State.Board[_lineX, _lineY].HasSpecial) OnCellPressed(_lineX, _lineY);
                return true;
            }
            if (!_board.TryCellAt(_cam.ScreenToWorldPoint(pos), out int x, out int y)) return true;
            int dx = x - _lineX, dy = y - _lineY;
            if (Mathf.Abs(dx) + Mathf.Abs(dy) != 1) return true;
            OnSwap(_lineX, _lineY, dx == 1 ? 0 : dy == 1 ? 1 : dx == -1 ? 2 : 3);
            return true;
        }
    }
}
