using System.Collections.Generic;

namespace KatKat.Levels
{
    /// <summary>
    /// 2026-12-20 Cam Atlas (ChatGPT "Stone Burst Design v1"; kullanıcı: "ilk 10 bölümü test listesine yap"): tek tahta, iki hamle.
    /// <para>Her hamlede oyuncu ya rayda bekleyen dikey çifti (alttaki önce) bir sütuna bırakır ya da yan yana iki taşı değiştirir (yalnız
    /// eşleşme kuruyorsa). Eşleşmeler hemen kırılır; zincirleme dalgalar, roket (H/V), bomba (O), prizma (X) vardır. Altın çerçeveli
    /// hücredeki taş kırılınca çerçeve açılır ve o taşın rengi cama işlenir. Yeni taş yalnız çiftlerden gelir.</para>
    /// <para>Kurallar ChatGPT'nin docs/varliklar/tasarim_v1/kit/verify.py doğrulayıcısının birebir C# karşılığıdır (aynı sıra, aynı
    /// eşitlik kuralları); EditMode testleri 30 bölümün çözüm yolunu ve beklenen tahtalarını yeniden oynatır. Hücreler 0 tabanlı,
    /// sol alttan satır satır: i = (y-1)·W + (x-1).</para>
    /// </summary>
    public static class GlassRules
    {
        public const int W = 7, H = 9, N = W * H;
        public const string Colors = "CBYPQG", Specials = "HVOX", Crates = "WTD";

        public static bool IsColor(char c) => Colors.IndexOf(c) >= 0 && c != '\0';
        public static bool IsSpecial(char c) => Specials.IndexOf(c) >= 0 && c != '\0';
        public static bool IsCrate(char c) => Crates.IndexOf(c) >= 0 && c != '\0';
        public static bool IsStone(char c) => IsColor(c) || IsSpecial(c);

        public static int Pos(int x, int y) => (y - 1) * W + x - 1;
        public static int X(int i) => i % W + 1;
        public static int Y(int i) => i / W + 1;

        private static readonly int[][] Adj = BuildAdj();
        private static readonly int[][] Shapes = BuildShapes();
        private static readonly int[][][] ByCell = BuildByCell();

        private static int[][] BuildAdj()
        {
            var a = new int[N][];
            for (int i = 0; i < N; i++)
            {
                var l = new List<int>(4);
                if (i % W != 0) l.Add(i - 1);
                if (i % W < W - 1) l.Add(i + 1);
                if (i >= W) l.Add(i - W);
                if (i < N - W) l.Add(i + W);
                a[i] = l.ToArray();
            }
            return a;
        }

        private static int[][] BuildShapes()
        {
            var s = new List<int[]>();
            for (int i = 0; i < N; i++)
            {
                if (i % W < W - 2) s.Add(new[] { i, i + 1, i + 2 });
                if (i < N - 2 * W) s.Add(new[] { i, i + W, i + 2 * W });
                if (i % W < W - 1 && i < N - W) s.Add(new[] { i, i + 1, i + W, i + W + 1 });
            }
            return s.ToArray();
        }

        private static int[][][] BuildByCell()
        {
            var r = new int[N][][];
            for (int i = 0; i < N; i++)
            {
                var l = new List<int[]>();
                foreach (var sh in Shapes) if (System.Array.IndexOf(sh, i) >= 0) l.Add(sh);
                r[i] = l.ToArray();
            }
            return r;
        }

        public static IReadOnlyList<int> Neighbors(int i) => Adj[i];

        /// <summary>Üçlü sıra ve 2×2 kareler; ortak taşı olan desenler birleşir (geçişli).</summary>
        public static List<HashSet<int>> Matches(char[] b)
        {
            var found = new List<HashSet<int>>();
            foreach (var sh in Shapes)
            {
                char a = b[sh[0]];
                if (!IsColor(a) || a != b[sh[1]] || a != b[sh[2]] || (sh.Length == 4 && a != b[sh[3]])) continue;
                var s = new HashSet<int>(sh);
                for (int k = found.Count - 1; k >= 0; k--)
                {
                    if (!s.Overlaps(found[k])) continue;
                    s.UnionWith(found[k]);
                    found.RemoveAt(k);
                }
                found.Add(s);
            }
            return found;
        }

        /// <summary>Sütunları aşağı sıkıştırır; kasalar sabit engeldir. Hareketler (nereden → nereye) listeye eklenir.</summary>
        /// <summary>2026-12-20 kullanıcı ("buzlu taşı hareket ettirebiliyorum"): buz taşı kilitler — buzlu taş değiştirilemez
        /// ve düşmez; buz kalkana dek kasa gibi sabit destektir.</summary>
        public static bool IceLocks = true;

        public static void Settle(char[] b, char[] origin = null, List<(int from, int to)> falls = null, bool[] ice = null)
        {
            for (int x = 0; x < W; x++)
            {
                int p = x;
                for (int i = x; i < N; i += W)
                {
                    if (IsCrate(b[i]) || (ice != null && IceLocks && ice[i] && b[i] != '.')) p = i + W;
                    else if (b[i] != '.')
                    {
                        if (i != p)
                        {
                            b[p] = b[i]; b[i] = '.';
                            if (origin != null) { origin[p] = origin[i]; origin[i] = '\0'; }
                            falls?.Add((i, p));
                        }
                        p += W;
                    }
                }
            }
        }

        /// <summary>Bir sütuna bırakılan çiftin alt taşının ineceği hücre (üstte iki boş hücre yoksa -1).</summary>
        public static int DropLanding(char[] b, int col)
        {
            if (col < 0 || col >= W) return -1;
            if (b[N - W + col] != '.' || b[N - 2 * W + col] != '.') return -1;
            for (int v = N - W + col; v >= 0; v -= W)
                if (b[v] != '.') return v + W;
            return col;
        }

        /// <summary>Değişim bir eşleşme kuruyor mu (iki uçtan birine değen).</summary>
        public static bool SwapMatches(char[] b, int i, int j)
        {
            if (!IsColor(b[i]) || !IsColor(b[j]) || b[i] == b[j]) return false;
            bool adj = System.Array.IndexOf(Adj[i], j) >= 0;
            if (!adj) return false;
            (b[i], b[j]) = (b[j], b[i]);
            bool ok = AnyShape(b, ByCell[i]) || AnyShape(b, ByCell[j]);
            (b[i], b[j]) = (b[j], b[i]);
            return ok;
        }

        private static bool AnyShape(char[] a, int[][] shapes)
        {
            foreach (var sh in shapes)
            {
                char c = a[sh[0]];
                if (!IsColor(c)) continue;
                bool all = true;
                for (int k = 1; k < sh.Length; k++) if (a[sh[k]] != c) { all = false; break; }
                if (all) return true;
            }
            return false;
        }

        /// <summary>Kararlı tahtada yasal hamleler: bırakmalar, iki yönlü değişimler, özel taş dokunuşları.</summary>
        public static List<GlassAction> Actions(GlassState st, GlassLevel lv)
        {
            var list = new List<GlassAction>();
            var b = st.Board;
            if (st.PairIndex < lv.Pairs.Count)
                for (int x = 0; x < W; x++)
                    if (b[N - W + x] == '.' && b[N - 2 * W + x] == '.') list.Add(GlassAction.Drop(x + 1));
            for (int i = 0; i < N; i++)
            {
                char c = b[i];
                if (IsSpecial(c))
                {
                    if (!(IceLocks && st.Ice[i]))
                    {
                        list.Add(GlassAction.Activate(X(i), Y(i)));
                        // V1.2: komşu iki özel taş birleşir (hedef hücrede); P0.2: buzlu uç birleşmez.
                        foreach (int j in Adj[i]) if (IsSpecial(b[j]) && !(IceLocks && st.Ice[j])) list.Add(GlassAction.Merge(X(i), Y(i), X(j), Y(j)));
                    }
                }
                if (!IsColor(c)) continue;
                foreach (int j in Adj[i])
                {
                    if (j <= i || !IsColor(b[j]) || b[j] == c) continue;
                    if (IceLocks && (st.Ice[i] || st.Ice[j])) continue;
                    if (!SwapMatches(b, i, j)) continue;
                    list.Add(GlassAction.Swap(X(i), Y(i), X(j), Y(j)));
                    list.Add(GlassAction.Swap(X(j), Y(j), X(i), Y(i)));
                }
            }
            return list;
        }

        /// <summary>Kalan görev birimi: çerçeve + buz + renk + kasa (çeliğin ikinci vuruşu dahil). 0 = kazanıldı.</summary>
        /// <summary>P0.1: kalan birim = konum hedefleri + şeritte kalan kutu.</summary>
        public static int Units(GlassState st, GlassLevel lv) => Cost(st) + (lv.Ribbon.Length - st.Slot);

        public static int Cost(GlassState st)
        {
            int n = 0;
            for (int i = 0; i < N; i++)
            {
                if (st.Frame[i]) n++;
                if (st.Ice[i]) n++;
                char c = st.Board[i];
                if (IsCrate(c)) n++;
                if (c == 'T') n++;
            }
            return n + st.ColorLeft;
        }

        public static HashSet<int> Zone(char[] b, int i)
        {
            var z = new HashSet<int>();
            switch (b[i])
            {
                case 'H': for (int k = i / W * W; k < i / W * W + W; k++) z.Add(k); break;
                case 'V': for (int k = i % W; k < N; k += W) z.Add(k); break;
                case 'O':
                    for (int n = 0; n < N; n++)
                        if (System.Math.Abs(n % W - i % W) <= 1 && System.Math.Abs(n / W - i / W) <= 1) z.Add(n);
                    break;
                default:
                    char hue = PrismHue(b);
                    for (int n = 0; n < N; n++) if (b[n] == hue) z.Add(n);
                    break;
            }
            return z;
        }

        /// <summary>Prizma: en çok bulunan renk; eşitlikte C, B, Y, P, G sırası.</summary>
        public static char PrismHue(char[] b)
        {
            char best = Colors[0]; int bestN = -1;
            foreach (char c in Colors)
            {
                int n = 0;
                foreach (char x in b) if (x == c) n++;
                if (n > bestN) { best = c; bestN = n; }
            }
            return best;
        }

        /// <summary>
        /// Hamleyi uygular ve dalgaları kaydeder. Yasal olmayan hamlede null. Satır atışı (T, tepsi roketi) taze bir dalgadır; hamle sayısı
        /// ve tepsi zinciri çağıranın işidir (<see cref="GlassState"/> burada yalnız tahta, çerçeve, buz, renk, çift sırası ve cam).
        /// </summary>
        private static IEnumerable<int> MergeZone(char c, int i, int r)
        {
            if (c == 'H') { for (int x = 0; x < W; x++) yield return i / W * W + x; yield break; }
            if (c == 'V') { for (int y = 0; y < H; y++) yield return y * W + i % W; yield break; }
            for (int j = 0; j < N; j++) if (System.Math.Abs(i % W - j % W) <= r && System.Math.Abs(i / W - j / W) <= r) yield return j;
        }

        public static GlassResult Advance(GlassState st, GlassAction act, GlassLevel lv)
        {
            var b = st.Board;
            var res = new GlassResult { Action = act };
            var blast = new HashSet<int>();
            var prefer = new List<int>();
            var silent = new HashSet<int>();
            switch (act.Kind)
            {
                case 'D':
                {
                    int i = DropLanding(b, act.A - 1);
                    if (i < 0 || st.PairIndex >= lv.Pairs.Count) return null;
                    string pair = lv.Pairs[st.PairIndex];
                    b[i] = pair[0]; b[i + W] = pair[1];
                    st.Origin[i] = '\0'; st.Origin[i + W] = '\0';
                    st.PairIndex++;
                    prefer.Add(i); prefer.Add(i + W);
                    res.Landing = i;
                    break;
                }
                case 'S':
                {
                    int i = Pos(act.A, act.B), j = Pos(act.C, act.D);
                    if (IceLocks && (st.Ice[i] || st.Ice[j])) return null;
                    if (!SwapMatches(b, i, j)) return null;
                    (b[i], b[j]) = (b[j], b[i]);
                    (st.Origin[i], st.Origin[j]) = (st.Origin[j], st.Origin[i]);
                    prefer.Add(j); prefer.Add(i);
                    break;
                }
                case 'A':
                {
                    int i = Pos(act.A, act.B);
                    if (!IsSpecial(b[i]) || (IceLocks && st.Ice[i])) return null;
                    blast.Add(i);
                    break;
                }
                case 'M':
                {
                    // ChatGPT verify.py: iki taş sessizce kalkar, birleşik etki hedefte. X+X tüm tahta; X+özel en yaygın rengin her
                    // taşında o özelin alanı; O+O 5×5; O+roket hedefin 3 satır + 3 sütunu; roket+roket artı.
                    int src = Pos(act.A, act.B), dst = Pos(act.C, act.D);
                    if (IceLocks && (st.Ice[src] || st.Ice[dst])) return null;
                    if (!IsSpecial(b[src]) || !IsSpecial(b[dst])) return null;
                    bool adj = false; foreach (int j in Adj[src]) if (j == dst) adj = true;
                    if (!adj) return null;
                    silent.Add(src); silent.Add(dst);
                    blast.UnionWith(silent);
                    char a = b[src], c = b[dst];
                    if (a == 'X' && c == 'X') { for (int i = 0; i < N; i++) blast.Add(i); }
                    else if (a == 'X' || c == 'X')
                    {
                        char other = a == 'X' ? c : a;
                        char hue = '\0'; int best = -1;
                        foreach (char col in Colors) { int n = 0; foreach (char s in b) if (s == col) n++; if (n > best) { best = n; hue = col; } }
                        for (int i = 0; i < N; i++) if (b[i] == hue) blast.UnionWith(MergeZone(other, i, 1));
                    }
                    else if (a == 'O' && c == 'O') blast.UnionWith(MergeZone('O', dst, 2));
                    else if (a == 'O' || c == 'O')
                    {
                        for (int j = 0; j < N; j++) if (System.Math.Abs(j % W - dst % W) <= 1 || System.Math.Abs(j / W - dst / W) <= 1) blast.Add(j);
                    }
                    else { blast.UnionWith(MergeZone('H', dst, 1)); blast.UnionWith(MergeZone('V', dst, 1)); }
                    res.Merge = (src, dst);
                    break;
                }
                case 'T':
                {
                    int row = act.A;
                    bool any = false;
                    for (int x = 1; x <= W; x++) { char c = b[Pos(x, row)]; if (c != '.') any = true; }
                    if (!any) return null;
                    for (int x = 1; x <= W; x++) blast.Add(Pos(x, row));
                    res.ShotRow = row;
                    break;
                }
                default: return null;
            }

            var groups = Matches(b);
            int guard = 0;
            while ((blast.Count > 0 || groups.Count > 0) && guard++ < N + 4)
            {
                var wave = new GlassWave();
                var hit = new HashSet<int>(blast);
                var create = new Dictionary<int, char>();
                var fired = new HashSet<int>();
                foreach (var g in groups)
                {
                    hit.UnionWith(g);
                    wave.Groups.Add(new List<int>(g));
                    if (g.Count < 4) continue;
                    int p = -1;
                    foreach (int k in prefer) if (g.Contains(k)) { p = k; break; }
                    if (p < 0) { p = int.MaxValue; foreach (int k in g) if (k < p) p = k; }
                    var cols = new HashSet<int>(); foreach (int k in g) cols.Add(k % W);
                    create[p] = g.Count >= 6 ? 'X' : g.Count == 5 ? 'O' : cols.Count == 1 ? 'V' : 'H';
                }
                var todo = new List<int>();
                foreach (int i in hit) if (IsSpecial(b[i]) && !silent.Contains(i)) todo.Add(i);
                silent.Clear();
                while (todo.Count > 0)
                {
                    int i = todo[todo.Count - 1]; todo.RemoveAt(todo.Count - 1);
                    if (!fired.Add(i)) continue;
                    var zone = Zone(b, i);
                    wave.Fired.Add((i, b[i], zone));
                    foreach (int n in zone) if (!hit.Contains(n) && IsSpecial(b[n])) todo.Add(n);
                    hit.UnionWith(zone);
                }
                var removed = new HashSet<int>();
                foreach (int i in hit) if (IsStone(b[i])) removed.Add(i);
                var dmg = new HashSet<int>();
                foreach (int i in hit) if (IsCrate(b[i])) dmg.Add(i);
                foreach (int i in removed) foreach (int j in Adj[i]) if (IsCrate(b[j])) dmg.Add(j);

                foreach (int i in removed)
                {
                    if (st.Frame[i])
                    {
                        char ink = IsSpecial(b[i]) ? (st.Origin[i] != '\0' ? st.Origin[i] : lv.Palette[0]) : b[i];
                        st.Inks[i] = ink;
                        wave.Frames.Add((i, ink));
                    }
                    if (st.Ice[i]) wave.IceBroken.Add(i);
                }
                foreach (int i in removed) { wave.Removed.Add((i, b[i])); st.Origin[i] = create.ContainsKey(i) ? b[i] : '\0'; }
                foreach (int i in removed) { st.Frame[i] = false; st.Ice[i] = false; }
                int got = 0;
                if (lv.Color != '\0') foreach (int i in removed) if (b[i] == lv.Color) got++;
                wave.ColorCollected = System.Math.Min(got, st.ColorLeft);
                st.ColorLeft = System.Math.Max(0, st.ColorLeft - got);
                foreach (int i in removed) b[i] = create.TryGetValue(i, out var sp) ? sp : '.';
                foreach (var kv in create) wave.Created.Add((kv.Key, kv.Value));
                foreach (int i in dmg)
                {
                    char before = b[i];
                    b[i] = before == 'T' ? 'D' : '.';
                    wave.CrateHits.Add((i, before, b[i]));
                }
                Settle(b, st.Origin, wave.Falls, st.Ice);
                res.Waves.Add(wave);
                prefer.Clear();
                blast.Clear();
                groups = Matches(b);
            }
            return res;
        }
    }

    public struct GlassAction
    {
        /// <summary>D bırak (A = sütun), S değiştir (A,B → C,D), A özel taşı ateşle (A,B), T tepsi roketi (A = satır).</summary>
        public char Kind;
        public int A, B, C, D;

        public static GlassAction Drop(int col) => new GlassAction { Kind = 'D', A = col };
        public static GlassAction Swap(int x1, int y1, int x2, int y2) => new GlassAction { Kind = 'S', A = x1, B = y1, C = x2, D = y2 };
        public static GlassAction Activate(int x, int y) => new GlassAction { Kind = 'A', A = x, B = y };
        public static GlassAction Merge(int x1, int y1, int x2, int y2) => new GlassAction { Kind = 'M', A = x1, B = y1, C = x2, D = y2 };
        public static GlassAction Shot(int row) => new GlassAction { Kind = 'T', A = row };

        public override string ToString() => Kind == 'D' || Kind == 'T' ? $"{Kind}{A}" : Kind == 'A' ? $"A{A},{B}" : $"{Kind}{A},{B}>{C},{D}";
        public bool Same(GlassAction o) => Kind == o.Kind && A == o.A && B == o.B && C == o.C && D == o.D;
    }

    public sealed class GlassWave
    {
        public readonly List<List<int>> Groups = new List<List<int>>();
        public readonly List<(int cell, char was)> Removed = new List<(int, char)>();
        public readonly List<(int cell, char kind)> Created = new List<(int, char)>();
        public readonly List<(int cell, char kind, HashSet<int> zone)> Fired = new List<(int, char, HashSet<int>)>();
        public readonly List<(int cell, char before, char after)> CrateHits = new List<(int, char, char)>();
        public readonly List<(int cell, char ink)> Frames = new List<(int, char)>();
        public readonly List<int> IceBroken = new List<int>();
        public readonly List<(int from, int to)> Falls = new List<(int, int)>();
        public int ColorCollected;
    }

    public sealed class GlassResult
    {
        public GlassAction Action;
        public int Landing = -1, ShotRow = -1;
        public (int src, int dst) Merge = (-1, -1);
        public readonly List<GlassWave> Waves = new List<GlassWave>();
        public int Removed { get { int n = 0; foreach (var w in Waves) n += w.Removed.Count; foreach (var w in Waves) n += w.CrateHits.Count; return n; } }
    }

    /// <summary>Bölüm durumu (geri alma için kopyalanabilir). Tepsi ve hamle sayacı da burada tutulur.</summary>
    public sealed class GlassState
    {
        public char[] Board = new char[GlassRules.N];
        public char[] Origin = new char[GlassRules.N];
        public bool[] Frame = new bool[GlassRules.N];
        public bool[] Ice = new bool[GlassRules.N];
        public Dictionary<int, char> Inks = new Dictionary<int, char>();
        public int ColorLeft, PairIndex, MovesLeft, MovesUsed;
        public int TrayRockets, TrayChain;
        /// <summary>P0.1: kabul edilen her girdide artan sayaç (dolum tohumu) ve şeritteki etkin kutu.</summary>
        public int Tick, Slot;

        public GlassState Clone()
        {
            var s = (GlassState)MemberwiseClone();
            s.Board = (char[])Board.Clone();
            s.Origin = (char[])Origin.Clone();
            s.Frame = (bool[])Frame.Clone();
            s.Ice = (bool[])Ice.Clone();
            s.Inks = new Dictionary<int, char>(Inks);
            return s;
        }

        public static GlassState Start(GlassLevel lv)
        {
            var s = new GlassState();
            for (int i = 0; i < GlassRules.N; i++)
            {
                s.Board[i] = lv.Board[i];
                s.Origin[i] = GlassRules.IsSpecial(lv.Board[i]) ? lv.Palette[0] : '\0';
            }
            foreach (int f in lv.Frames) s.Frame[f] = true;
            foreach (int f in lv.IceCells) s.Ice[f] = true;
            s.ColorLeft = lv.ColorCount;
            s.MovesLeft = lv.Moves;
            return s;
        }
    }

    public sealed class GlassLevel
    {
        public int Id, Piece, Moves, ColorCount;
        public string Name, Pace, Mosaic, Palette;
        /// <summary>P0.1 (GA_P0_1): Renk Şeridi, dolum tabanı, dolum tohumu, içerik sürümü. Şeritsiz eski bölümde Ribbon "".</summary>
        public string Ribbon = "", Revision = "", LessonKey = "";
        public int[] FloorHeights;
        public uint FeedSeed;
        public char Color;
        public string Board;
        public readonly List<int> Frames = new List<int>();
        public readonly List<int> IceCells = new List<int>();
        public readonly List<string> Pairs = new List<string>();
        public readonly List<GlassAction> Witness = new List<GlassAction>();
        public readonly List<List<GlassAction>> Openings = new List<List<GlassAction>>();
        /// <summary>Beklenen kararlı tahtalar (yalnız testler): her çözüm hamlesinden sonra satırlar (alttan), cam dizisi, kalan.</summary>
        public readonly List<(string rows, string glass, int remaining)> Expected = new List<(string, string, int)>();
        /// <summary>P0.1 beklenen şerit kutusu (yalnız testler; yoksa -1).</summary>
        public readonly List<int> ExpectedSlot = new List<int>();

        public static List<GlassLevel> Parse(string json)
        {
            var root = (Dictionary<string, object>)MiniJson.Parse(json);
            var list = new List<GlassLevel>();
            foreach (Dictionary<string, object> o in (List<object>)root["levels"])
            {
                var l = new GlassLevel
                {
                    Id = (int)(double)o["id"],
                    Name = (string)o["name"],
                    Pace = o.TryGetValue("pace", out var p) ? (string)p : "",
                    Mosaic = o.TryGetValue("mosaic", out var m) ? (string)m : "",
                    Piece = o.TryGetValue("piece", out var pc) ? (int)(double)pc : 0,
                    Moves = (int)(double)o["moves"],
                    Palette = (string)o["palette"],
                    ColorCount = (int)(double)o["colorCount"],
                };
                if (o.TryGetValue("ribbon", out var rb) && rb is string rbs) l.Ribbon = rbs;
                if (o.TryGetValue("revision", out var rv) && rv is string rvs) l.Revision = rvs;
                if (o.TryGetValue("lessonKey", out var lk) && lk is string lks) l.LessonKey = lks;
                if (o.TryGetValue("feedSeed", out var fs)) l.FeedSeed = (uint)(double)fs;
                if (o.TryGetValue("floorHeights", out var fh) && fh is List<object> fhl)
                {
                    l.FloorHeights = new int[fhl.Count];
                    for (int k = 0; k < fhl.Count; k++) l.FloorHeights[k] = (int)(double)fhl[k];
                }
                string col = (string)o["color"];
                l.Color = string.IsNullOrEmpty(col) ? '\0' : col[0];
                var rows = (List<object>)o["rowsBottomUp"];
                var sb = new System.Text.StringBuilder();
                foreach (string r in rows) sb.Append(r);
                l.Board = sb.ToString();
                foreach (List<object> f in (List<object>)o["frames"]) l.Frames.Add(GlassRules.Pos((int)(double)f[0], (int)(double)f[1]));
                foreach (List<object> f in (List<object>)o["ice"]) l.IceCells.Add(GlassRules.Pos((int)(double)f[0], (int)(double)f[1]));
                foreach (string pr in (List<object>)o["pairsBottomFirst"]) l.Pairs.Add(pr);
                foreach (List<object> a in (List<object>)o["witness"]) l.Witness.Add(ParseAction(a));
                if (o.TryGetValue("openingRoutes", out var or) && or is List<object> routes)
                    foreach (List<object> route in routes)
                    {
                        var r = new List<GlassAction>();
                        foreach (List<object> a in route) r.Add(ParseAction(a));
                        l.Openings.Add(r);
                    }
                if (o.TryGetValue("expected", out var ex) && ex is List<object> exps)
                    foreach (Dictionary<string, object> e in exps)
                    {
                        var esb = new System.Text.StringBuilder();
                        foreach (string r in (List<object>)e["rowsBottomUp"]) esb.Append(r);
                        var gsb = new System.Text.StringBuilder();
                        foreach (string g in (List<object>)e["glass"]) gsb.Append(g);
                        l.Expected.Add((esb.ToString(), gsb.ToString(), (int)(double)e["remaining"]));
                        l.ExpectedSlot.Add(e.TryGetValue("ribbonIndex", out var ri) ? (int)(double)ri : -1);
                    }
                list.Add(l);
            }
            return list;
        }

        private static GlassAction ParseAction(List<object> a)
        {
            char k = ((string)a[0])[0];
            int V(int n) => a.Count > n ? (int)(double)a[n] : 0;
            return new GlassAction { Kind = k, A = V(1), B = V(2), C = V(3), D = V(4) };
        }
    }
}
