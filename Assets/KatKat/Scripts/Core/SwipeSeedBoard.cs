using System;

namespace KatKat.Core
{
    /// <summary>
    /// Kaydırma modu için başlangıç tahtası: verilen renklerden, tohumla belirlenen, başlangıçta hazır eşleşmesi olmayan
    /// (yatay/dikey 3'lü ve 2×2 yok) ızgara. Renk kodları Master V2 sırası: R, W, B, P, T. A1'de yalnız görünüm içindir;
    /// geçerli hamle güvencesi ve karıştırma A2'de (01_CORE).
    /// </summary>
    public static class SwipeSeedBoard
    {
        public static char[,] Generate(int cols, int rows, string colors, int seed)
        {
            if (string.IsNullOrEmpty(colors) || colors.Length < 3) throw new ArgumentException("En az 3 renk gerekir.", nameof(colors));
            var rng = new Random(seed);
            var g = new char[rows, cols];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int start = rng.Next(colors.Length);
                    char pick = '\0';
                    for (int k = 0; k < colors.Length; k++)
                    {
                        char ch = colors[(start + k) % colors.Length];
                        if (Allowed(g, r, c, ch)) { pick = ch; break; }
                    }
                    if (pick == '\0') pick = colors[start]; // 3+ renkte olmaz; güvenlik
                    g[r, c] = pick;
                }
            }
            return g;
        }

        private static bool Allowed(char[,] g, int r, int c, char ch)
        {
            if (c >= 2 && g[r, c - 1] == ch && g[r, c - 2] == ch) return false;
            if (r >= 2 && g[r - 1, c] == ch && g[r - 2, c] == ch) return false;
            if (r >= 1 && c >= 1 && g[r - 1, c] == ch && g[r, c - 1] == ch && g[r - 1, c - 1] == ch) return false;
            return true;
        }

        /// <summary>Izgarada hazır eşleşme var mı (3'lü sıra ya da 2×2).</summary>
        public static bool HasMatch(char[,] g)
        {
            int rows = g.GetLength(0), cols = g.GetLength(1);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    char ch = g[r, c];
                    if (c + 2 < cols && g[r, c + 1] == ch && g[r, c + 2] == ch) return true;
                    if (r + 2 < rows && g[r + 1, c] == ch && g[r + 2, c] == ch) return true;
                    if (r + 1 < rows && c + 1 < cols && g[r + 1, c] == ch && g[r, c + 1] == ch && g[r + 1, c + 1] == ch) return true;
                }
            return false;
        }
    }
}
