using System;
using System.Collections.Generic;

namespace KatKat.Core
{
    internal static class TopLineMatch
    {
        internal static RejectReason ValidateSwap(BoardState board, Command cmd, out List<int> hits)
        {
            hits = new List<int>();
            if (cmd.Row < 0 || cmd.Row > 3 || !board.InBounds(cmd.X, cmd.Y) || !board.InBounds(cmd.SwapX, cmd.SwapY))
                return RejectReason.OutOfBounds;
            var a = board[cmd.X, cmd.Y];
            var b = board[cmd.SwapX, cmd.SwapY];
            if (!a.IsSelectable || !b.IsSelectable || a.Protected || b.Protected || a.Area != b.Area)
                return RejectReason.SwapInvalid;
            if (a.Top == b.Top) return RejectReason.SameColor;

            var copy = board.Clone();
            Swap(copy[cmd.X, cmd.Y], copy[cmd.SwapX, cmd.SwapY]);
            hits = Find(copy);
            return hits.Contains(board.Index(cmd.X, cmd.Y)) || hits.Contains(board.Index(cmd.SwapX, cmd.SwapY))
                ? RejectReason.None : RejectReason.SwapNoMatch;
        }

        internal static void Swap(CellState a, CellState b)
        {
            var color = a.Top;
            a.Layers[a.Layers.Count - 1] = b.Top;
            b.Layers[b.Layers.Count - 1] = color;
        }

        internal static List<int> Find(BoardState board)
        {
            var found = new SortedSet<int>();
            for (int y = 0; y < board.Height; y++)
                for (int x = 0; x < board.Width; x++)
                {
                    AddRun(board, x, y, 1, 0, found);
                    AddRun(board, x, y, 0, 1, found);
                }
            return new List<int>(found);
        }

        internal static List<int> At(BoardState board, int i)
        {
            var found = new SortedSet<int>();
            int x = board.X(i), y = board.Y(i);
            int left = x, top = y;
            while (Same(board, x, y, left - 1, y)) left--;
            while (Same(board, x, y, x, top - 1)) top--;
            AddRun(board, left, y, 1, 0, found);
            AddRun(board, x, top, 0, 1, found);
            return new List<int>(found);
        }

        private static void AddRun(BoardState board, int x, int y, int dx, int dy, SortedSet<int> found)
        {
            if (!board[x, y].IsSelectable || Same(board, x, y, x - dx, y - dy)) return;
            int count = 1;
            while (Same(board, x, y, x + count * dx, y + count * dy)) count++;
            if (count < 3) return;
            for (int k = 0; k < count; k++) found.Add(board.Index(x + k * dx, y + k * dy));
        }

        private static bool Same(BoardState board, int x, int y, int nx, int ny) =>
            board.InBounds(nx, ny) && board[x, y].IsSelectable && board[nx, ny].IsSelectable
            && board[x, y].Area == board[nx, ny].Area && board[x, y].Top == board[nx, ny].Top;
    }
}
