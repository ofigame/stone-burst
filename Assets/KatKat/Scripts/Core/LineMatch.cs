using System.Collections.Generic;

namespace KatKat.Core
{
    /// <summary>
    /// 2026-12-06 blok indirme kaydırma kuralı (kullanıcı: "bu dizilimdeki alt 3lü patlar üsteki aynı renk dahi olsa patlamaz. mutlaka ya
    /// dikeyde yada yatayda 3lemesi lazım kare hariç"): yalnız yatayda ya da dikeyde 3+ aynı renk sıradaki taşlar ve 2x2 aynı renk karenin
    /// taşları patlar. Sıraya/kareye değen ama kendisi sırada olmayan aynı renk taş gruba girmez. İşaretli taşlar kenar komşuluğuyla
    /// birleşerek tek grup olur (L/T biçimli iki sıra = bir grup).
    /// </summary>
    public static class LineMatch
    {
        /// <summary>Patlayacak taşların işaretleri (hücre dizini).</summary>
        public static bool[] Marks(BoardState b)
        {
            var m = new bool[b.Count];
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    Run(b, x, y, 1, 0, m);
                    Run(b, x, y, 0, 1, m);
                    if (Same(b, x, y, x + 1, y) && Same(b, x, y, x, y + 1) && Same(b, x, y, x + 1, y + 1))
                    {
                        m[b.Index(x, y)] = m[b.Index(x + 1, y)] = m[b.Index(x, y + 1)] = m[b.Index(x + 1, y + 1)] = true;
                    }
                }
            return m;
        }

        /// <summary>(x,y) taşının patlayacak grubu; taş sırada/karede değilse boş.</summary>
        public static List<int> At(BoardState b, int x, int y)
        {
            var res = new List<int>();
            if (!b.InBounds(x, y) || !b[x, y].IsSelectable) return res;
            // Önce yerel bakış: taş hiçbir sırada/karede değilse tüm tahtayı taramaya gerek yok.
            if (!Local(b, x, y)) return res;
            var m = Marks(b);
            Flood(b, m, b.Index(x, y), new bool[b.Count], res);
            res.Sort();
            return res;
        }

        /// <summary>Tahtadaki bütün patlayacak gruplar.</summary>
        public static List<List<int>> Groups(BoardState b)
        {
            var all = new List<List<int>>();
            var m = Marks(b);
            var seen = new bool[b.Count];
            for (int i = 0; i < b.Count; i++)
            {
                if (!m[i] || seen[i]) continue;
                var g = new List<int>();
                Flood(b, m, i, seen, g);
                g.Sort();
                all.Add(g);
            }
            return all;
        }

        /// <summary>Gruptaki en uzun düz (yatay ya da dikey) sıra; yalnız grubun hücrelerine bakar (taşlar kalkmış olabilir).</summary>
        /// <summary>2026-12-13 prototip (ChatGPT kuralları): en uzun sıra dikey mi (eşitse yatay sayılır).</summary>
        public static bool LongestIsVertical(BoardState b, List<int> group)
        {
            var set = new HashSet<int>(group);
            int h = 0, v = 0;
            foreach (int i in group)
            {
                int x = b.X(i), y = b.Y(i);
                if (!(x > 0 && set.Contains(i - 1))) { int n = 1; while (x + n < b.Width && set.Contains(i + n)) n++; if (n > h) h = n; }
                if (!(y > 0 && set.Contains(i - b.Width))) { int n = 1; while (y + n < b.Height && set.Contains(i + n * b.Width)) n++; if (n > v) v = n; }
            }
            return v > h;
        }

        public static int LongestRun(BoardState b, List<int> group)
        {
            var set = new HashSet<int>(group);
            int best = 0;
            foreach (int i in group)
            {
                int x = b.X(i), y = b.Y(i);
                if (!(x > 0 && set.Contains(i - 1)))
                {
                    int n = 1;
                    while (x + n < b.Width && set.Contains(i + n)) n++;
                    if (n > best) best = n;
                }
                if (!(y > 0 && set.Contains(i - b.Width)))
                {
                    int n = 1;
                    while (y + n < b.Height && set.Contains(i + n * b.Width)) n++;
                    if (n > best) best = n;
                }
            }
            return best;
        }

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Birde 3 e 3 L şeklinde de prizma vermeli"): grupta bir hücreden hem yatay hem dikey 3+ sıra geçiyor mu
        /// (L, T ya da artı biçimi; yalnız grubun hücrelerine bakar).
        /// </summary>
        public static bool Crossing(BoardState b, List<int> group)
        {
            var set = new HashSet<int>(group);
            foreach (int i in group)
            {
                int x = b.X(i), y = b.Y(i);
                int h = 1, v = 1;
                for (int k = 1; x + k < b.Width && set.Contains(i + k); k++) h++;
                for (int k = 1; x - k >= 0 && set.Contains(i - k); k++) h++;
                if (h < 3) continue;
                for (int k = 1; y + k < b.Height && set.Contains(i + k * b.Width); k++) v++;
                for (int k = 1; y - k >= 0 && set.Contains(i - k * b.Width); k++) v++;
                if (v >= 3) return true;
            }
            return false;
        }

        /// <summary>
        /// 2026-12-08 (kullanıcı: "4 lü küptede roket oluşurken yarım roket kasaya veya buza gitsin"): grupta 2x2 kare var mı (yalnız
        /// grubun hücrelerine bakar). Kare de 4'lü sıra gibi roket verir.
        /// </summary>
        public static bool Square(BoardState b, List<int> group)
        {
            var set = new HashSet<int>(group);
            foreach (int i in group)
            {
                int x = b.X(i), y = b.Y(i);
                if (x + 1 >= b.Width || y + 1 >= b.Height) continue;
                if (set.Contains(i + 1) && set.Contains(i + b.Width) && set.Contains(i + b.Width + 1)) return true;
            }
            return false;
        }

        public static bool Any(BoardState b)
        {
            var m = Marks(b);
            for (int i = 0; i < m.Length; i++) if (m[i]) return true;
            return false;
        }

        /// <summary>Taş kendi satırında/sütununda 3+ sırada ya da bir 2x2 karede mi.</summary>
        public static bool Local(BoardState b, int x, int y)
        {
            if (!b.InBounds(x, y) || !b[x, y].IsSelectable) return false;
            int h = 1 + Count(b, x, y, 1, 0) + Count(b, x, y, -1, 0);
            if (h >= 3) return true;
            int v = 1 + Count(b, x, y, 0, 1) + Count(b, x, y, 0, -1);
            if (v >= 3) return true;
            for (int dx = -1; dx <= 0; dx++)
                for (int dy = -1; dy <= 0; dy++)
                {
                    int ox = x + dx, oy = y + dy;
                    if (Same(b, x, y, ox, oy) && Same(b, x, y, ox + 1, oy) && Same(b, x, y, ox, oy + 1) && Same(b, x, y, ox + 1, oy + 1)) return true;
                }
            return false;
        }

        private static int Count(BoardState b, int x, int y, int dx, int dy)
        {
            int n = 0;
            while (Same(b, x, y, x + (n + 1) * dx, y + (n + 1) * dy)) n++;
            return n;
        }

        private static void Run(BoardState b, int x, int y, int dx, int dy, bool[] m)
        {
            if (!b[x, y].IsSelectable || Same(b, x, y, x - dx, y - dy)) return;
            int n = 1;
            while (Same(b, x, y, x + n * dx, y + n * dy)) n++;
            if (n < 3) return;
            for (int k = 0; k < n; k++) m[b.Index(x + k * dx, y + k * dy)] = true;
        }

        /// <summary>(nx,ny) (x,y) ile aynı üst renkte seçilebilir taş mı (kendisi de olabilir).</summary>
        private static bool Same(BoardState b, int x, int y, int nx, int ny) =>
            b.InBounds(nx, ny) && b.InBounds(x, y) && b[x, y].IsSelectable && b[nx, ny].IsSelectable && b[x, y].Top == b[nx, ny].Top;

        private static void Flood(BoardState b, bool[] m, int start, bool[] seen, List<int> outp)
        {
            var color = b[start].Top;
            var st = new Stack<int>();
            st.Push(start);
            seen[start] = true;
            while (st.Count > 0)
            {
                int i = st.Pop();
                outp.Add(i);
                int x = b.X(i), y = b.Y(i);
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (!b.InBounds(nx, ny)) continue;
                    int n = b.Index(nx, ny);
                    if (seen[n] || !m[n] || b[n].Top != color) continue;
                    seen[n] = true;
                    st.Push(n);
                }
            }
        }
    }
}
