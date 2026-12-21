using System.Collections.Generic;

namespace KatKat.Levels
{
    /// <summary>
    /// 2026-12-21 Home Tide (ChatGPT "Stone Burst — A new creative direction", Part V; kullanıcı: "Çok beğendim ve hemen test etmek
    /// istiyorum birebir uygulamaya çalış"). 7×10 tahta, alt sol köken. Oyuncu dikey çift bırakır (alttaki taş önce); tahtada takas
    /// yok, otomatik dolum yok. Aynı renkten dikey/yatay bağlı 3+ taş "yüklü" olur ve yerinde kalır. Her dördüncü bırakışta yüklü
    /// gruplar birlikte kırılır; farklı renkte iki yüklü grup kenardan değiyorsa (bağlı) dördüncü çiftin sütununa tam boy su akıntısı
    /// iner. Ardından düşme ve kendiliğinden 3+ kırılış dalgaları. Sütun bütünüyle boşsa altındaki yavru kurtulur (döngüde bir yavru).
    /// Ahşap kasa sabit destektir: bitişik kırılış ya da akıntı bir vuruş; çelik iki vuruş, bir dalgada en çok bir vuruş.
    /// Kayıp: çift sığacak sütun kalmazsa ya da çiftler biter ve yavru kalırsa.
    /// </summary>
    public static class TideRules
    {
        public const int W = 7, H = 10, N = W * H;
        public const string Colors = "CBYPQ";

        public static int X(int i) => i % W;
        public static int Y(int i) => i / W;
        public static int At(int x, int y) => y * W + x;
        public static bool IsColor(char c) => Colors.IndexOf(c) >= 0;
        public static bool IsCrate(char c) => c == 'W' || c == 'T' || c == 'D';

        /// <summary>Sütundaki dolu en üst hücrenin üstü (ilk boş satır).</summary>
        public static int Height(char[] b, int col)
        {
            int h = 0;
            for (int y = 0; y < H; y++) if (b[At(col, y)] != '.') h = y + 1;
            return h;
        }

        public static bool CanDrop(TideState st, int col) => col >= 0 && col < W && Height(st.Board, col) <= H - 2;

        public static bool AnyRoom(TideState st)
        {
            for (int c = 0; c < W; c++) if (CanDrop(st, c)) return true;
            return false;
        }

        /// <summary>Dördüncü bırakış mı (döngüdeki sıra 0 tabanlı 3).</summary>
        public static bool IsFourth(TideState st) => st.Next % 4 == 3;

        /// <summary>Aynı renkten bağlı 3+ taş grupları.</summary>
        public static List<List<int>> Groups(char[] b)
        {
            var seen = new bool[N];
            var outList = new List<List<int>>();
            var stack = new Stack<int>();
            for (int i = 0; i < N; i++)
            {
                char k = b[i];
                if (seen[i] || !IsColor(k)) continue;
                var g = new List<int>();
                seen[i] = true;
                stack.Push(i);
                while (stack.Count > 0)
                {
                    int c = stack.Pop();
                    g.Add(c);
                    foreach (int n in Near(c))
                        if (!seen[n] && b[n] == k) { seen[n] = true; stack.Push(n); }
                }
                if (g.Count >= 3) { g.Sort(); outList.Add(g); }
            }
            return outList;
        }

        public static IEnumerable<int> Near(int i)
        {
            int x = X(i), y = Y(i);
            if (x > 0) yield return i - 1;
            if (x < W - 1) yield return i + 1;
            if (y > 0) yield return i - W;
            if (y < H - 1) yield return i + W;
        }

        /// <summary>Farklı renkte iki grubun kenardan değdiği hücre çiftleri (bağlantı dikişleri).</summary>
        public static List<(int a, int b)> Seams(char[] b, List<List<int>> groups)
        {
            var owner = new int[N];
            for (int i = 0; i < N; i++) owner[i] = -1;
            for (int g = 0; g < groups.Count; g++) foreach (int c in groups[g]) owner[c] = g;
            var seams = new List<(int, int)>();
            for (int i = 0; i < N; i++)
            {
                if (owner[i] < 0) continue;
                foreach (int n in Near(i))
                    if (n > i && owner[n] >= 0 && owner[n] != owner[i] && b[n] != b[i]) seams.Add((i, n));
            }
            return seams;
        }

        /// <summary>Yüklü hücreler (görünüm için).</summary>
        public static bool[] Charged(char[] b)
        {
            var m = new bool[N];
            foreach (var g in Groups(b)) foreach (int c in g) m[c] = true;
            return m;
        }

        /// <summary>Taşlar düşer (kasa sabit, üstündekini taşır).</summary>
        public static void Settle(char[] b, List<(int from, int to)> falls)
        {
            for (int x = 0; x < W; x++)
            {
                int floor = 0;
                for (int y = 0; y < H; y++)
                {
                    int i = At(x, y);
                    char k = b[i];
                    if (k == '.') continue;
                    if (IsCrate(k)) { floor = y + 1; continue; }
                    if (y != floor)
                    {
                        int to = At(x, floor);
                        b[to] = k;
                        b[i] = '.';
                        falls?.Add((i, to));
                    }
                    floor++;
                }
            }
        }

        /// <summary>Kasa bir vuruş alır; kırılırsa true.</summary>
        private static bool HitCrate(char[] b, int i, TideWave w)
        {
            switch (b[i])
            {
                case 'W':
                case 'D':
                    w.Crates.Add((i, b[i], '.'));
                    b[i] = '.';
                    return true;
                case 'T':
                    w.Crates.Add((i, 'T', 'D'));
                    b[i] = 'D';
                    return false;
            }
            return false;
        }

        /// <summary>Çifti bırakır ve sonucu uygular. Geçersizse null.</summary>
        public static TideResult Drop(TideState st, TideLevel lv, int col, bool flipped = false)
        {
            if (st.Over || st.Next >= lv.Queue.Length || !CanDrop(st, col)) return null;
            string pair = lv.Queue[st.Next];
            char low = flipped ? pair[1] : pair[0], high = flipped ? pair[0] : pair[1];
            var b = st.Board;
            int h = Height(b, col);
            var res = new TideResult { Col = col, Low = low, High = high, A = At(col, h), B = At(col, h + 1), Fourth = IsFourth(st), DropIndex = st.Next };
            b[res.A] = low;
            b[res.B] = high;
            st.Next++;

            if (res.Fourth)
            {
                var groups = Groups(b);
                res.Groups = groups;
                res.Seams = Seams(b, groups);
                res.Linked = res.Seams.Count > 0;
                if (groups.Count > 0 || res.Linked) Resolve(st, res);
                st.Cycles++;
                if (st.Pup[col] && ColumnEmpty(b, col))
                {
                    st.Pup[col] = false;
                    st.Rescued++;
                    res.Rescue = true;
                }
            }

            int left = 0;
            for (int c = 0; c < W; c++) if (st.Pup[c]) left++;
            if (left == 0) { res.Win = true; st.Over = true; }
            else if (st.Next >= lv.Queue.Length) { res.Lose = true; res.LoseWhy = "supply"; st.Over = true; }
            else if (!AnyRoom(st)) { res.Lose = true; res.LoseWhy = "overflow"; st.Over = true; }
            return res;
        }

        public static bool ColumnEmpty(char[] b, int col)
        {
            for (int y = 0; y < H; y++) if (b[At(col, y)] != '.') return false;
            return true;
        }

        private static void Resolve(TideState st, TideResult res)
        {
            var b = st.Board;
            // İlk dalga: yüklü gruplar + (bağlıysa) sütun akıntısı.
            var w = new TideWave();
            var gone = new HashSet<int>();
            foreach (var g in res.Groups) foreach (int c in g) gone.Add(c);
            var hit = new HashSet<int>();
            if (res.Linked)
            {
                for (int y = 0; y < H; y++)
                {
                    int i = At(res.Col, y);
                    if (IsColor(b[i]) && !gone.Contains(i)) { gone.Add(i); w.Current.Add(i); }
                    else if (IsCrate(b[i])) hit.Add(i);
                }
            }
            foreach (int c in gone)
                foreach (int n in Near(c))
                    if (IsCrate(b[n])) hit.Add(n);
            foreach (int c in gone) { w.Removed.Add((c, b[c])); }
            foreach (int c in gone) b[c] = '.';
            foreach (int c in hit) HitCrate(b, c, w);
            Settle(b, w.Falls);
            res.Waves.Add(w);

            // Kendiliğinden dalgalar.
            for (int guard = 0; guard < 40; guard++)
            {
                var groups = Groups(b);
                if (groups.Count == 0) break;
                var cw = new TideWave();
                var cells = new HashSet<int>();
                foreach (var g in groups) foreach (int c in g) cells.Add(c);
                var ch = new HashSet<int>();
                foreach (int c in cells)
                    foreach (int n in Near(c))
                        if (IsCrate(b[n])) ch.Add(n);
                foreach (int c in cells) cw.Removed.Add((c, b[c]));
                foreach (int c in cells) b[c] = '.';
                foreach (int c in ch) HitCrate(b, c, cw);
                Settle(b, cw.Falls);
                res.Waves.Add(cw);
            }
        }

        /// <summary>Bırakmadan sonucu gösterir (durum değişmez).</summary>
        public static TideResult Preview(TideState st, TideLevel lv, int col, bool flipped = false)
        {
            var c = st.Clone();
            return Drop(c, lv, col, flipped);
        }
    }

    public sealed class TideWave
    {
        public readonly List<(int cell, char was)> Removed = new List<(int, char)>();
        /// <summary>Akıntının kendisinin kırdığı taşlar (alttan üste).</summary>
        public readonly List<int> Current = new List<int>();
        public readonly List<(int cell, char was, char now)> Crates = new List<(int, char, char)>();
        public readonly List<(int from, int to)> Falls = new List<(int, int)>();
    }

    public sealed class TideResult
    {
        public int Col, A, B, DropIndex;
        public char Low, High;
        public bool Fourth, Linked, Rescue, Win, Lose;
        public string LoseWhy;
        public List<List<int>> Groups = new List<List<int>>();
        public List<(int a, int b)> Seams = new List<(int, int)>();
        public readonly List<TideWave> Waves = new List<TideWave>();
    }

    public sealed class TideState
    {
        public char[] Board = new char[TideRules.N];
        public bool[] Pup = new bool[TideRules.W];
        public int Next, Cycles, Rescued;
        public bool Over;

        public TideState Clone()
        {
            var s = (TideState)MemberwiseClone();
            s.Board = (char[])Board.Clone();
            s.Pup = (bool[])Pup.Clone();
            return s;
        }

        public static TideState Start(TideLevel lv)
        {
            var s = new TideState();
            for (int i = 0; i < TideRules.N; i++) s.Board[i] = '.';
            for (int y = 0; y < lv.Rows.Length; y++)
                for (int x = 0; x < TideRules.W && x < lv.Rows[y].Length; x++)
                    s.Board[TideRules.At(x, y)] = lv.Rows[y][x];
            foreach (int c in lv.Pups) s.Pup[c] = true;
            return s;
        }

        public int PupsLeft { get { int n = 0; foreach (bool p in Pup) if (p) n++; return n; } }
    }

    public sealed class TideLevel
    {
        public int Id;
        public string Name, Key;
        /// <summary>Alttan üste satırlar (soldan sağa).</summary>
        public string[] Rows;
        /// <summary>Çift sırası; her çift "alt üst".</summary>
        public string[] Queue;
        /// <summary>Yavruların sütunları (0 tabanlı).</summary>
        public int[] Pups;
        /// <summary>Çifti ters çevirme (L03'ten).</summary>
        public bool Flip;
        /// <summary>Doğrulanmış tanık yolu (sütunlar 0 tabanlı).</summary>
        public int[] Witness;

        public int Moves => Queue.Length;

        /// <summary>ChatGPT Part VII "L01 — First swim": doğrulanmış başlangıç, çift sırası ve 12 bırakışlık kazanma yolu.</summary>
        public static readonly TideLevel L01 = new TideLevel
        {
            Id = 1,
            Name = "İlk Yüzüş",
            Key = "tide.name.1",
            Rows = new[] { "YWYWBWC", "CBCYCBB" },
            Queue = new[]
            {
                "BY", "BY", "BY", "CY",
                "YC", "BY", "CB", "YB",
                "CB", "YB", "BC", "CY",
                "YB", "YB", "YB", "BC",
                "YB", "YB", "YB", "CB",
            },
            Pups = new[] { 1, 3, 5 },
            Flip = false,
            Witness = new[] { 2, 3, 4, 1, 4, 5, 5, 3, 2, 1, 3, 5 },
        };

        public static readonly TideLevel[] All = { L01 };
    }
}
