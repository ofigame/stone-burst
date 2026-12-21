using System;
using System.Collections.Generic;

namespace KatKat.Levels
{
    /// <summary>
    /// 2026-12-21 Home Tide 3.2 "Kıyı Hazineleri" (ChatGPT tasarımı, kullanıcı onayı "Evet, başla"). Kaydırarak üçlü eşleştirme:
    /// şekilli tahta (üst sol köken, y aşağı artar), yalnız işaretli üst giriş hücrelerinden eşzamanlı dolum, sabit engeller
    /// (kasa/çelik/kum/istiridye/inci sandığı/kaya), taşı kilitleyen ağ/buz, taşın altında yosun, dört özel güç (Dalga, İnci, Girdap,
    /// Gelgit) ve on kombinasyon, çoklu görev (engel, renk, inci, yavru). Kurallar görünümden bağımsızdır; her hamle görünümün
    /// sırayla canlandıracağı dalgalar (CoastWave) üretir.
    /// </summary>
    public static class CoastRules
    {
        public const string Colors = "CBYGP";            // deniz yıldızı, damla, kabuk, balık, spiral
        public const int None = 0, WaveH = 1, WaveV = 2, Pearl = 3, Whirl = 4, Tide = 5;
        public const string Blocks = "WSNDOKA";          // ahşap, çelik, ağ, kum, istiridye, inci sandığı, kaya

        public static int ColorOf(char c) => Colors.IndexOf(c);
        public static bool IsBlock(char c) => c != '\0' && Blocks.IndexOf(c) >= 0;

        // ---- Kurulum -------------------------------------------------------------------------------------------------------
        public static CoastState Start(CoastLevel lv, int seed = -1)
        {
            int h = lv.Rows.Length, w = lv.Rows[0].Length;
            var st = new CoastState(w, h) { Level = lv, Moves = lv.Moves, Rng = new Random(seed >= 0 ? seed : lv.Seed) };
            st.Palette = new int[lv.Colors.Length];
            for (int k = 0; k < lv.Colors.Length; k++) st.Palette[k] = ColorOf(lv.Colors[k]);
            var preset = new List<int>();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                char c = lv.Rows[y][x];
                char f = lv.Floor != null ? lv.Floor[y][x] : '.';
                int layer = lv.Layers != null && lv.Layers[y][x] >= '1' && lv.Layers[y][x] <= '9' ? lv.Layers[y][x] - '0' : 0;
                st.Col[i] = -1;
                if (c == '.') continue;
                st.Act[i] = true;
                if (f == 'R' || c == 'R') st.Gate[i] = true;
                if (f == 'M') st.Moss[i] = 1;
                if (c == 'R') continue;
                if (c == 'M') { st.Moss[i] = layer > 0 ? layer : 1; continue; }   // yosun: boş başlar, ilk hamleden sonra dolar
                if (IsBlock(c)) { st.Blk[i] = c; st.BHp[i] = layer > 0 ? layer : DefaultHp(c); continue; }
                if (c == 'I') { st.Lck[i] = c; st.LHp[i] = layer > 0 ? layer : 1; st.Col[i] = -2; continue; }
                if (c == 'H' || c == 'X' || c == 'V' || c == 'Q' || c == 'T')
                {
                    st.Spec[i] = c == 'H' ? WaveH : c == 'X' ? WaveV : c == 'V' ? Whirl : c == 'Q' ? Pearl : Tide;
                    st.Id[i] = ++st.NextId;
                    preset.Add(i);
                    continue;
                }
                if (ColorOf(c) >= 0) { st.Col[i] = ColorOf(c); st.Id[i] = ++st.NextId; }
                else if (c == '?') { st.Col[i] = -2; }
            }
            // Rastgele ('?') hücreler ve hazır özel güçlerin rengi: hazır üçlü/kare oluşturmayacak şekilde.
            for (int i = 0; i < st.N; i++)
                if (st.Col[i] == -2 || (st.Spec[i] != None && st.Spec[i] != Tide && st.Col[i] < 0))
                {
                    st.Col[i] = -1;
                    st.Col[i] = SafeColor(st, i);
                    if (st.Id[i] == 0) st.Id[i] = ++st.NextId;
                }
            if (lv.Spawns != null) foreach (var sp in lv.Spawns) st.Spawn[sp] = true;
            else
                for (int x = 0; x < w; x++)
                    for (int y = 0; y < h; y++)
                        if (st.Act[y * w + x]) { st.Spawn[y * w + x] = true; break; }
            foreach (var g in lv.Goals) { st.Goals[g.Kind] = g.Count; st.GoalStart[g.Kind] = g.Count; }
            st.PupDone = new bool[lv.Pups?.Length ?? 0];
            st.GateOpen = !Array.Exists(st.Gate, b => b);
            if (!HasMove(st)) Shuffle(st, null);
            return st;
        }

        /// <summary>Engel/zemin harfinin görev adı.</summary>
        public static string GoalName(char k) => k switch
        {
            'W' => "wood", 'S' => "steel", 'N' => "net", 'D' => "sand", 'I' => "ice", 'M' => "moss", 'A' => "rock",
            'O' => "oyster", 'K' => "chest", 'C' => "starfish", 'B' => "blue", 'Y' => "scallop", 'P' => "spiral", 'G' => "fish",
            _ => k.ToString()
        };

        public static int DefaultHp(char b) => b switch { 'S' => 2, 'D' => 2, 'O' => 2, 'K' => 2, 'A' => 3, _ => 1 };

        private static int SafeColor(CoastState st, int i)
        {
            for (int tries = 0; tries < 24; tries++)
            {
                int c = st.Palette[st.Rng.Next(st.Palette.Length)];
                if (!WouldMatch(st, i, c)) return c;
            }
            return st.Palette[st.Rng.Next(st.Palette.Length)];
        }

        private static bool WouldMatch(CoastState st, int i, int c)
        {
            int keep = st.Col[i]; st.Col[i] = c;
            bool m = MatchAt(st, i);
            st.Col[i] = keep;
            return m;
        }

        // ---- Sorgular ------------------------------------------------------------------------------------------------------
        public static bool Adjacent(CoastState st, int a, int b)
        {
            int ax = a % st.W, ay = a / st.W, bx = b % st.W, by = b / st.W;
            return Math.Abs(ax - bx) + Math.Abs(ay - by) == 1;
        }

        /// <summary>Hücredeki taş eşleşmeye girebilir mi (yalnız normal taşlar; özel güçler renksizdir, takas ya da dokunuşla çalışır).</summary>
        private static int MatchColor(CoastState st, int i) => st.Act[i] && st.Blk[i] == '\0' && !st.Gate[i] && st.Spec[i] == None ? st.Col[i] : -1;

        private static bool MatchAt(CoastState st, int i)
        {
            int c = MatchColor(st, i);
            if (c < 0) return false;
            int x = i % st.W, y = i / st.W;
            int run = 1;
            for (int k = x - 1; k >= 0 && MatchColor(st, y * st.W + k) == c; k--) run++;
            for (int k = x + 1; k < st.W && MatchColor(st, y * st.W + k) == c; k++) run++;
            if (run >= 3) return true;
            run = 1;
            for (int k = y - 1; k >= 0 && MatchColor(st, k * st.W + x) == c; k--) run++;
            for (int k = y + 1; k < st.H && MatchColor(st, k * st.W + x) == c; k++) run++;
            if (run >= 3) return true;
            for (int dx = -1; dx <= 0; dx++)
            for (int dy = -1; dy <= 0; dy++)
            {
                int sx = x + dx, sy = y + dy;
                if (sx < 0 || sy < 0 || sx + 1 >= st.W || sy + 1 >= st.H) continue;
                if (MatchColor(st, sy * st.W + sx) == c && MatchColor(st, sy * st.W + sx + 1) == c &&
                    MatchColor(st, (sy + 1) * st.W + sx) == c && MatchColor(st, (sy + 1) * st.W + sx + 1) == c) return true;
            }
            return false;
        }

        public static bool CanSwap(CoastState st, int a, int b) =>
            a >= 0 && b >= 0 && a < st.N && b < st.N && Adjacent(st, a, b) && st.Movable(a) && st.Movable(b);

        /// <summary>Takas geçerli mi (eşleşme oluşturur ya da özel güç içerir).</summary>
        public static bool IsValidSwap(CoastState st, int a, int b)
        {
            if (!CanSwap(st, a, b)) return false;
            if (st.Spec[a] != None || st.Spec[b] != None) return true;
            st.SwapCells(a, b);
            bool m = MatchAt(st, a) || MatchAt(st, b);
            st.SwapCells(a, b);
            return m;
        }

        public static List<(int a, int b)> ValidMoves(CoastState st)
        {
            var list = new List<(int, int)>();
            for (int i = 0; i < st.N; i++)
            {
                int x = i % st.W;
                if (x + 1 < st.W && IsValidSwap(st, i, i + 1)) list.Add((i, i + 1));
                if (i + st.W < st.N && IsValidSwap(st, i, i + st.W)) list.Add((i, i + st.W));
            }
            return list;
        }

        public static bool HasMove(CoastState st)
        {
            for (int i = 0; i < st.N; i++)
            {
                if (st.Spec[i] != None && st.Movable(i)) return true;
                int x = i % st.W;
                if (x + 1 < st.W && IsValidSwap(st, i, i + 1)) return true;
                if (i + st.W < st.N && IsValidSwap(st, i, i + st.W)) return true;
            }
            return false;
        }

        public static bool Won(CoastState st)
        {
            foreach (var kv in st.Goals) if (kv.Value > 0) return false;
            return true;
        }

        // ---- Hamle ---------------------------------------------------------------------------------------------------------
        /// <summary>İki komşu taşı takas eder. Geçersizse null (hamle harcanmaz).</summary>
        public static CoastTurn Swap(CoastState st, int a, int b)
        {
            if (st.Over || !CanSwap(st, a, b)) return null;
            int sa = st.Spec[a], sb = st.Spec[b];
            var turn = new CoastTurn { A = a, B = b };
            var wave = new CoastWave();
            if (sa != None && sb != None)
            {
                st.SwapCells(a, b);
                Combo(st, wave, b, a);
            }
            else if (sa != None || sb != None)
            {
                st.SwapCells(a, b);
                int sp = sa != None ? b : a;      // özel taşın yeni yeri
                int other = sa != None ? a : b;
                int color = st.Col[other];
                var groups = FindGroups(st);
                ApplyGroups(st, wave, groups, a, b);
                wave.Blasts.Add(new Blast(sp, st.Spec[sp], color));
            }
            else
            {
                st.SwapCells(a, b);
                var groups = FindGroups(st);
                if (groups.Count == 0) { st.SwapCells(a, b); return null; }
                ApplyGroups(st, wave, groups, a, b);
            }
            st.Moves--;
            turn.Swapped = true;
            Run(st, turn, wave);
            return turn;
        }

        /// <summary>Özel taşa dokunma: yerinde çalışır (Gelgit en yaygın rengi seçer). 1 hamle.</summary>
        public static CoastTurn Tap(CoastState st, int i)
        {
            if (st.Over || i < 0 || i >= st.N || !st.Movable(i) || st.Spec[i] == None) return null;
            var turn = new CoastTurn { A = i, B = -1 };
            var wave = new CoastWave();
            wave.Blasts.Add(new Blast(i, st.Spec[i], MostCommon(st)));
            st.Moves--;
            Run(st, turn, wave);
            return turn;
        }

        /// <summary>Yardımcı güç (alt şerit), hamle harcamaz. Çekiç tek hücre; Dalga satırı; Girdap 3×3 + halka.</summary>
        public static CoastTurn Boost(CoastState st, int i, int spec)
        {
            if (st.Over || i < 0 || i >= st.N || !st.Act[i] || st.Gate[i]) return null;
            var turn = new CoastTurn { A = i, B = -1, Booster = true };
            var wave = new CoastWave();
            if (spec <= 0) wave.Blasts.Add(new Blast(i, -1, -1) { Cells = new List<int> { i }, Combo = "cekic" });
            else wave.Blasts.Add(new Blast(i, -1, -1) { Cells = BoostArea(st, wave, i, spec), Combo = spec == Whirl ? "girdap" : "dalga" });
            Run(st, turn, wave);
            return turn;
        }

        public static CoastTurn Hammer(CoastState st, int i) => Boost(st, i, 0);

        private static List<int> BoostArea(CoastState st, CoastWave wave, int i, int spec)
        {
            var bl = new Blast(i, spec, -1);
            return Area(st, wave, bl);
        }

        /// <summary>Takas yardımcısı: komşu iki taşı eşleşme şartı olmadan değiştirir (hamle harcamaz).</summary>
        public static CoastTurn FreeSwap(CoastState st, int a, int b)
        {
            if (st.Over || !CanSwap(st, a, b)) return null;
            var turn = new CoastTurn { A = a, B = b, Swapped = true, Booster = true };
            st.SwapCells(a, b);
            var wave = new CoastWave();
            var groups = FindGroups(st);
            if (groups.Count > 0) ApplyGroups(st, wave, groups, a, b);
            Run(st, turn, wave);
            return turn;
        }

        private static void Run(CoastState st, CoastTurn turn, CoastWave wave)
        {
            int guard = 0;
            while (wave != null && guard++ < 60)
            {
                Resolve(st, wave);
                Settle(st, wave);
                CheckMechanisms(st, wave);
                turn.Waves.Add(wave);
                CoastWave next = null;
                if (wave.Pending.Count > 0)
                {
                    next = new CoastWave { Stage2 = true };
                    next.Blasts.AddRange(wave.Pending);
                }
                var groups = FindGroups(st);
                if (groups.Count > 0)
                {
                    next ??= new CoastWave();
                    ApplyGroups(st, next, groups, -1, -1);
                }
                if (next != null) next.Chain = wave.Chain + 1;
                wave = next;
            }
            turn.Win = Won(st);
            if (turn.Win) st.Over = true;
            else if (st.Moves <= 0) { st.Over = true; turn.Lose = true; }
            else if (!HasMove(st)) { Shuffle(st, turn); }
        }

        // ---- Eşleşme grupları ------------------------------------------------------------------------------------------------
        public sealed class Group
        {
            public int Color;
            public readonly List<int> Cells = new List<int>();
            public int MaxH, MaxV;
            public bool Square;
            public int MakeSpec, At = -1;
        }

        public static List<Group> FindGroups(CoastState st)
        {
            int n = st.N, w = st.W;
            var inRun = new bool[n];
            var hLen = new int[n];
            var vLen = new int[n];
            var square = new bool[n];
            for (int y = 0; y < st.H; y++)
            {
                int x = 0;
                while (x < w)
                {
                    int c = MatchColor(st, y * w + x), e = x + 1;
                    if (c >= 0) while (e < w && MatchColor(st, y * w + e) == c) e++;
                    if (c >= 0 && e - x >= 3) for (int k = x; k < e; k++) { inRun[y * w + k] = true; hLen[y * w + k] = e - x; }
                    x = e;
                }
            }
            for (int x = 0; x < w; x++)
            {
                int y = 0;
                while (y < st.H)
                {
                    int c = MatchColor(st, y * w + x), e = y + 1;
                    if (c >= 0) while (e < st.H && MatchColor(st, e * w + x) == c) e++;
                    if (c >= 0 && e - y >= 3) for (int k = y; k < e; k++) { inRun[k * w + x] = true; vLen[k * w + x] = e - y; }
                    y = e;
                }
            }
            for (int y = 0; y + 1 < st.H; y++)
            for (int x = 0; x + 1 < w; x++)
            {
                int i = y * w + x, c = MatchColor(st, i);
                if (c < 0 || MatchColor(st, i + 1) != c || MatchColor(st, i + w) != c || MatchColor(st, i + w + 1) != c) continue;
                square[i] = square[i + 1] = square[i + w] = square[i + w + 1] = true;
            }
            var seen = new bool[n];
            var groups = new List<Group>();
            for (int i = 0; i < n; i++)
            {
                if (seen[i] || (!inRun[i] && !square[i])) continue;
                var g = new Group { Color = MatchColor(st, i) };
                var stack = new Stack<int>();
                stack.Push(i); seen[i] = true;
                while (stack.Count > 0)
                {
                    int c = stack.Pop();
                    g.Cells.Add(c);
                    g.MaxH = Math.Max(g.MaxH, hLen[c]);
                    g.MaxV = Math.Max(g.MaxV, vLen[c]);
                    if (square[c]) g.Square = true;
                    int cx = c % w;
                    foreach (int d in new[] { cx > 0 ? c - 1 : -1, cx < w - 1 ? c + 1 : -1, c - w, c + w })
                        if (d >= 0 && d < n && !seen[d] && (inRun[d] || square[d]) && MatchColor(st, d) == g.Color)
                        { seen[d] = true; stack.Push(d); }
                }
                int longest = Math.Max(g.MaxH, g.MaxV);
                g.MakeSpec = longest >= 5 ? Tide
                    : g.MaxH >= 3 && g.MaxV >= 3 ? Whirl
                    : longest == 4 ? (g.MaxH == 4 ? WaveH : WaveV)
                    : g.Square ? Pearl : None;
                groups.Add(g);
            }
            return groups;
        }

        private static void ApplyGroups(CoastState st, CoastWave wave, List<Group> groups, int a, int b)
        {
            foreach (var g in groups)
            {
                wave.Matches.Add(g.Cells.ToArray());
                if (g.MakeSpec != None)
                {
                    int at = g.Cells.Contains(b) ? b : g.Cells.Contains(a) ? a : -1;
                    if (at < 0)
                    {
                        at = g.Cells[0];
                        foreach (int c in g.Cells)
                            if (c / st.W > at / st.W || (c / st.W == at / st.W && c % st.W < at % st.W)) at = c;
                    }
                    g.At = at;
                    wave.Makes.Add((at, g.MakeSpec, g.MakeSpec == Tide ? -1 : g.Color));
                }
                foreach (int c in g.Cells) wave.MatchCells.Add(c);
            }
        }

        // ---- Çözümleme -------------------------------------------------------------------------------------------------------
        public sealed class Blast
        {
            public int Cell, Spec, Color;
            public List<int> Cells;       // önceden hesaplanmış alan (çekiç, ikinci aşama)
            public int Target = -1;       // İnci hedefi (görünüm uçuşu)
            public string Combo;
            public Blast(int cell, int spec, int color) { Cell = cell; Spec = spec; Color = color; }
        }

        private static void Resolve(CoastState st, CoastWave wave)
        {
            var hitBlock = new HashSet<int>();
            var makeAt = new HashSet<int>();
            foreach (var m in wave.Makes) makeAt.Add(m.cell);
            // 1) Eşleşen taşlar: kırılır; içindeki özel güçler tetiklenir; komşu engellere vuruş.
            foreach (int c in wave.MatchCells) Destroy(st, wave, c, hitBlock, true);
            foreach (int c in wave.MatchCells)
            {
                int x = c % st.W;
                foreach (int d in new[] { x > 0 ? c - 1 : -1, x < st.W - 1 ? c + 1 : -1, c - st.W, c + st.W })
                    if (d >= 0 && d < st.N && st.Act[d] && st.Blk[d] != '\0') HitBlock(st, wave, d, hitBlock);
            }
            // 2) Patlama kuyruğu (zincirleme özel güçler dahil).
            int guard = 0;
            for (int q = 0; q < wave.Blasts.Count && guard++ < 400; q++)
            {
                var bl = wave.Blasts[q];
                if (bl.Spec > 0 && st.Spec[bl.Cell] == bl.Spec && bl.Cells == null)
                {
                    // Tetiklenen özel taş hücresinden kalkar.
                    st.Spec[bl.Cell] = None; st.Col[bl.Cell] = -1;
                    wave.Removed.Add(new CoastRemoved(bl.Cell, st.Id[bl.Cell], -1, bl.Spec, true));
                    st.Id[bl.Cell] = 0;
                    MossHit(st, wave, bl.Cell, hitBlock);
                }
                var cells = bl.Cells ?? Area(st, wave, bl);
                bl.Cells = cells;
                wave.Fired.Add(bl);
                foreach (int c in cells) Destroy(st, wave, c, hitBlock, false);
            }
            // 3) Yeni özel taşlar eşleşme hücresinde belirir.
            foreach (var mk in wave.Makes)
            {
                if (!st.CanHold(mk.cell)) continue;
                st.Spec[mk.cell] = mk.spec; st.Col[mk.cell] = mk.color; st.Id[mk.cell] = ++st.NextId;
                wave.Created.Add((mk.cell, st.Id[mk.cell], mk.spec, mk.color));
            }
        }

        private static void Destroy(CoastState st, CoastWave wave, int c, HashSet<int> hitBlock, bool matched)
        {
            if (c < 0 || c >= st.N || !st.Act[c]) return;
            if (st.Blk[c] != '\0') { HitBlock(st, wave, c, hitBlock); return; }
            if (st.Lck[c] != '\0')
            {
                if (!hitBlock.Add(c)) return;
                char k = st.Lck[c];
                st.LHp[c]--;
                wave.Hits.Add(new CoastHit(c, k, st.LHp[c] + 1, st.LHp[c]));
                if (st.LHp[c] <= 0) { st.Lck[c] = '\0'; Count(st, wave, GoalName(k), 1); }
                if (!matched) return;     // özel güç kilidi kırar, taş kalır; eşleşmede taş da gider
            }
            if (st.Col[c] < 0 && st.Spec[c] == None) return;
            if (st.Spec[c] != None)
            {
                // Özel taş başka bir etkiyle kırılırsa kendi gücünü çalıştırır.
                bool queued = false;
                foreach (var b in wave.Blasts) if (b.Cell == c && b.Spec == st.Spec[c] && b.Cells == null) queued = true;
                if (!queued) { wave.Blasts.Add(new Blast(c, st.Spec[c], st.Spec[c] == Tide ? MostCommon(st) : st.Col[c])); return; }
                return;
            }
            int col = st.Col[c];
            wave.Removed.Add(new CoastRemoved(c, st.Id[c], col, None, matched));
            st.Col[c] = -1; st.Id[c] = 0;
            Count(st, wave, GoalName(Colors[col]), 1);
            MossHit(st, wave, c, hitBlock);
        }

        /// <summary>Yosun yalnız üstündeki taş kırılınca ya da güç doğrudan vurunca kalkar (komşu kırılış yetmez).</summary>
        private static void MossHit(CoastState st, CoastWave wave, int c, HashSet<int> hitBlock)
        {
            if (st.Moss[c] <= 0 || !hitBlock.Add(-1 - c)) return;
            st.Moss[c]--;
            wave.Hits.Add(new CoastHit(c, 'M', st.Moss[c] + 1, st.Moss[c]));
            if (st.Moss[c] == 0) Count(st, wave, "moss", 1);
        }

        private static void HitBlock(CoastState st, CoastWave wave, int c, HashSet<int> hitBlock)
        {
            if (st.Blk[c] == '\0' || !hitBlock.Add(c)) return;
            char k = st.Blk[c];
            st.BHp[c]--;
            wave.Hits.Add(new CoastHit(c, k, st.BHp[c] + 1, st.BHp[c]));
            if (st.BHp[c] <= 0)
            {
                st.Blk[c] = '\0';
                if (k == 'O' || k == 'K') Count(st, wave, "pearl", 1, c);   // istiridye/sandık sıfırda bir inci verir
                Count(st, wave, GoalName(k), 1);
            }
        }

        private static void Count(CoastState st, CoastWave wave, string kind, int n, int from = -1)
        {
            if (!st.Goals.TryGetValue(kind, out int left) || left <= 0) return;
            int take = Math.Min(left, n);
            st.Goals[kind] = left - take;
            wave.Goals.Add((kind, take, from));
        }

        // ---- Özel güç alanları -----------------------------------------------------------------------------------------------
        private static List<int> Area(CoastState st, CoastWave wave, Blast bl)
        {
            int w = st.W, x = bl.Cell % w, y = bl.Cell / w;
            var cells = new List<int>();
            switch (bl.Spec)
            {
                case WaveH: for (int k = 0; k < w; k++) Add(st, cells, k, y); break;
                case WaveV: for (int k = 0; k < st.H; k++) Add(st, cells, x, k); break;
                case Pearl:
                    Add(st, cells, x - 1, y); Add(st, cells, x + 1, y); Add(st, cells, x, y - 1); Add(st, cells, x, y + 1);
                    bl.Target = PearlTarget(st, wave, bl.Cell);
                    if (bl.Target >= 0) cells.Add(bl.Target);
                    break;
                case Whirl:
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) Add(st, cells, x + dx, y + dy);
                    var second = new List<int>();
                    Add(st, second, x - 2, y); Add(st, second, x + 2, y); Add(st, second, x, y - 2); Add(st, second, x, y + 2);
                    wave.Pending.Add(new Blast(bl.Cell, -1, -1) { Cells = second, Combo = "girdap2" });
                    break;
                case Tide:
                    int col = bl.Color >= 0 ? bl.Color : MostCommon(st);
                    for (int i = 0; i < st.N; i++)
                        if (st.Act[i] && st.Blk[i] == '\0' && st.Col[i] == col && st.Spec[i] == None) cells.Add(i);
                    bl.Color = col;
                    break;
            }
            return cells;
        }

        private static void Add(CoastState st, List<int> cells, int x, int y)
        {
            if (x < 0 || y < 0 || x >= st.W || y >= st.H) return;
            int i = y * st.W + x;
            if (st.Act[i]) cells.Add(i);
        }

        /// <summary>En çok bulunan renk (eşitlikte Colors sırası).</summary>
        public static int MostCommon(CoastState st)
        {
            var n = new int[Colors.Length];
            for (int i = 0; i < st.N; i++) if (st.Act[i] && st.Spec[i] == None && st.Col[i] >= 0) n[st.Col[i]]++;
            int best = st.Palette[0];
            foreach (int c in st.Palette) if (n[c] > n[best]) best = c;
            return best;
        }

        private static bool Wants(CoastState st, string kind) => st.Goals.TryGetValue(kind, out int n) && n > 0;

        private static bool GoalCell(CoastState st, int i)
        {
            if (!st.Act[i]) return false;
            if (st.Blk[i] != '\0')
                return Wants(st, GoalName(st.Blk[i])) || (st.Blk[i] == 'O' || st.Blk[i] == 'K') && Wants(st, "pearl") || PupCell(st, i);
            if (st.Lck[i] != '\0') return Wants(st, GoalName(st.Lck[i])) || PupCell(st, i);
            if (st.Moss[i] > 0 && !st.Gate[i]) return Wants(st, "moss");
            return false;
        }

        /// <summary>Hücre, sıradaki yavrunun beklediği görevin engeli mi.</summary>
        private static bool PupCell(CoastState st, int i)
        {
            var pups = st.Level.Pups;
            if (pups == null) return false;
            for (int p = 0; p < pups.Length; p++)
            {
                if (st.PupDone[p]) continue;
                char k = st.Blk[i] != '\0' ? st.Blk[i] : st.Lck[i];
                return k != '\0' && (GoalName(k) == pups[p].Goal || pups[p].Goal == "pearl" && (k == 'O' || k == 'K'));
            }
            return false;
        }

        /// <summary>İnci hedefi: yavruyu bekleten engel &gt; az canlı görev engeli &gt; en yakın görev hücresi &gt; en yakın taş.</summary>
        private static int PearlTarget(CoastState st, CoastWave wave, int from)
        {
            int best = -1;
            long bestScore = long.MaxValue;
            for (int i = 0; i < st.N; i++)
            {
                if (i == from || wave.Reserved.Contains(i) || !GoalCell(st, i)) continue;
                int hp = st.Blk[i] != '\0' ? st.BHp[i] : st.Lck[i] != '\0' ? st.LHp[i] : st.Moss[i];
                int dist = Math.Abs(i % st.W - from % st.W) + Math.Abs(i / st.W - from / st.W);
                long score = (PupCell(st, i) ? 0 : 1_000_000) + hp * 10_000 + dist * 100 + i / st.W * 10 + i % st.W;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            if (best < 0)
            {
                for (int i = 0; i < st.N; i++)
                {
                    if (i == from || !st.Act[i] || st.Col[i] < 0 || wave.Reserved.Contains(i)) continue;
                    int dist = Math.Abs(i % st.W - from % st.W) + Math.Abs(i / st.W - from / st.W);
                    if (dist < bestScore) { bestScore = dist; best = i; }
                }
            }
            if (best >= 0) wave.Reserved.Add(best);
            return best;
        }

        // ---- Kombinasyonlar --------------------------------------------------------------------------------------------------
        private static bool IsWave(int s) => s == WaveH || s == WaveV;

        private static void Combo(CoastState st, CoastWave wave, int at, int from)
        {
            int s1 = st.Spec[at], s2 = st.Spec[from];
            int lo = Math.Min(IsWave(s1) ? WaveH : s1, IsWave(s2) ? WaveH : s2);
            int hi = Math.Max(IsWave(s1) ? WaveH : s1, IsWave(s2) ? WaveH : s2);
            int waveSpec = IsWave(s1) ? s1 : IsWave(s2) ? s2 : WaveH;
            // İki özel taş da kalkar; birleşim merkezde çalışır.
            foreach (int c in new[] { at, from })
            {
                wave.Removed.Add(new CoastRemoved(c, st.Id[c], -1, st.Spec[c], true));
                st.Spec[c] = None; st.Col[c] = -1; st.Id[c] = 0;
            }
            int w = st.W, x = at % w, y = at / w;
            var cells = new List<int>();
            string name;
            if (lo == WaveH && hi == WaveH)
            {
                name = "capraz_akinti";
                for (int k = 0; k < w; k++) Add(st, cells, k, y);
                for (int k = 0; k < st.H; k++) Add(st, cells, x, k);
            }
            else if (lo == WaveH && hi == Pearl)
            {
                name = "iz_suren_dalga";
                int t = PearlTarget(st, wave, at);
                if (t < 0) t = at;
                int rowGoals = 0, colGoals = 0;
                for (int k = 0; k < w; k++) if (GoalCell(st, t / w * w + k)) rowGoals++;
                for (int k = 0; k < st.H; k++) if (GoalCell(st, k * w + t % w)) colGoals++;
                wave.Blasts.Add(new Blast(at, -1, -1) { Cells = new List<int> { t }, Target = t, Combo = "inci_ucus" });
                wave.Blasts.Add(new Blast(t, -1, -1) { Cells = Line(st, t, rowGoals >= colGoals), Combo = name });
                return;
            }
            else if (lo == WaveH && hi == Whirl)
            {
                name = "firtina";
                bool horiz = waveSpec == WaveH;
                for (int d = -1; d <= 1; d++)
                {
                    if (horiz) for (int k = 0; k < w; k++) Add(st, cells, k, y + d);
                    else for (int k = 0; k < st.H; k++) Add(st, cells, x + d, k);
                }
            }
            else if (lo == WaveH && hi == Tide)
            {
                name = "dalga_surusu";
                Transform(st, wave, at, 6, WaveH, true);
                return;
            }
            else if (lo == Pearl && hi == Pearl)
            {
                name = "inci_yagmuru";
                Add(st, cells, x - 1, y); Add(st, cells, x + 1, y); Add(st, cells, x, y - 1); Add(st, cells, x, y + 1);
                wave.Blasts.Add(new Blast(at, -1, -1) { Cells = cells, Combo = name });
                for (int k = 0; k < 4; k++)
                {
                    int t = PearlTarget(st, wave, at);
                    if (t >= 0) wave.Blasts.Add(new Blast(at, -1, -1) { Cells = new List<int> { t }, Target = t, Combo = "inci_ucus" });
                }
                return;
            }
            else if (lo == Pearl && hi == Whirl)
            {
                name = "derin_dalis";
                int t = DensestBlock(st, at);
                wave.Blasts.Add(new Blast(at, -1, -1) { Cells = new List<int>(), Target = t, Combo = "inci_ucus" });
                int tx = t % w, ty = t / w;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) Add(st, cells, tx + dx, ty + dy);
                wave.Blasts.Add(new Blast(t, -1, -1) { Cells = cells, Combo = name });
                var second = new List<int>();
                Add(st, second, tx - 2, ty); Add(st, second, tx + 2, ty); Add(st, second, tx, ty - 2); Add(st, second, tx, ty + 2);
                wave.Pending.Add(new Blast(t, -1, -1) { Cells = second, Combo = "girdap2" });
                return;
            }
            else if (lo == Pearl && hi == Tide)
            {
                name = "inci_resifi";
                Transform(st, wave, at, 5, Pearl, false);
                return;
            }
            else if (lo == Whirl && hi == Whirl)
            {
                name = "dev_girdap";
                for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) Add(st, cells, x + dx, y + dy);
                var second = new List<int>();
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) Add(st, second, x + dx, y + dy);
                wave.Pending.Add(new Blast(at, -1, -1) { Cells = second, Combo = "dev_girdap2" });
            }
            else if (lo == Whirl && hi == Tide)
            {
                name = "okyanus_kalbi";
                Transform(st, wave, at, 3, Whirl, false);
                return;
            }
            else
            {
                name = "buyuk_gelgit";
                for (int i = 0; i < st.N; i++) if (st.Act[i]) cells.Add(i);
                var second = new List<int>();
                for (int i = 0; i < st.N; i++) if (GoalCell(st, i) && st.Blk[i] != '\0') second.Add(i);
                wave.Pending.Add(new Blast(at, -1, -1) { Cells = second, Combo = "buyuk_gelgit2" });
            }
            wave.Blasts.Add(new Blast(at, -1, -1) { Cells = cells, Combo = name });
        }

        private static List<int> Line(CoastState st, int c, bool row)
        {
            var cells = new List<int>();
            int x = c % st.W, y = c / st.W;
            if (row) for (int k = 0; k < st.W; k++) Add(st, cells, k, y);
            else for (int k = 0; k < st.H; k++) Add(st, cells, x, k);
            return cells;
        }

        /// <summary>Gelgit kombinasyonu: en yaygın renkten en çok n taşı özel güce çevirip sırayla çalıştırır.</summary>
        private static void Transform(CoastState st, CoastWave wave, int at, int n, int spec, bool alternate)
        {
            int col = MostCommon(st);
            var picks = new List<int>();
            for (int i = 0; i < st.N; i++) if (st.Act[i] && st.Blk[i] == '\0' && st.Col[i] == col && st.Spec[i] == None) picks.Add(i);
            // Hedef yakınlığı: görev hücresine komşu olanlar önce; sonra birbirinden uzak olanlar.
            picks.Sort((a, b) => NearGoal(st, b).CompareTo(NearGoal(st, a)));
            var chosen = new List<int>();
            foreach (int p in picks)
            {
                if (chosen.Count >= n) break;
                bool far = true;
                foreach (int q in chosen) if (Math.Abs(p % st.W - q % st.W) + Math.Abs(p / st.W - q / st.W) < 2) far = false;
                if (far || picks.Count <= n) chosen.Add(p);
            }
            for (int k = 0; k < chosen.Count; k++)
            {
                int c = chosen[k];
                int s = alternate ? (k % 2 == 0 ? WaveH : WaveV) : spec;
                st.Spec[c] = s;
                wave.Created.Add((c, st.Id[c], s, col));
                wave.Blasts.Add(new Blast(c, s, col));
            }
        }

        private static int NearGoal(CoastState st, int i)
        {
            int x = i % st.W, n = 0;
            foreach (int d in new[] { x > 0 ? i - 1 : -1, x < st.W - 1 ? i + 1 : -1, i - st.W, i + st.W })
                if (d >= 0 && d < st.N && GoalCell(st, d)) n++;
            return n;
        }

        private static int DensestBlock(CoastState st, int from)
        {
            int best = from, bestN = -1;
            for (int i = 0; i < st.N; i++)
            {
                if (!st.Act[i]) continue;
                int x = i % st.W, y = i / st.W, n = 0;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < st.W && ny < st.H && GoalCell(st, ny * st.W + nx)) n++;
                }
                if (n > bestN) { bestN = n; best = i; }
            }
            return best;
        }

        // ---- Yerçekimi ve dolum ----------------------------------------------------------------------------------------------
        /// <summary>Taşlar sütunda aşağı akar, sırasını korur; engel/kilit/tahta dışı hücre geçit vermez. Yalnız giriş hücrelerinden
        /// yeni taş doğar (bütün sütunlar aynı anda). Engel altındaki boşluk, yukarıdan yol açılana dek bekler (çapraz kayma yok).</summary>
        public static void Settle(CoastState st, CoastWave wave)
        {
            int w = st.W, h = st.H;
            var path = new Dictionary<int, List<int>>();
            void Move(int from, int to)
            {
                int id = st.Id[from];
                if (!path.TryGetValue(id, out var p)) { p = new List<int> { from }; path[id] = p; }
                p.Add(to);
                st.Col[to] = st.Col[from]; st.Spec[to] = st.Spec[from]; st.Id[to] = id;
                st.Col[from] = -1; st.Spec[from] = None; st.Id[from] = 0;
            }
            var spawnCount = new int[w];
            for (int pass = 0; pass < 200; pass++)
            {
                bool changed = false;
                // 1) Dikey akış (alttan yukarı).
                for (int x = 0; x < w; x++)
                for (int y = h - 1; y >= 0; y--)
                {
                    int i = y * w + x;
                    if (!st.CanHold(i) || st.HasGem(i)) continue;
                    int up = i - w;
                    if (up >= 0 && st.CanHold(up) && st.HasGem(up) && st.Lck[up] == '\0') { Move(up, i); changed = true; }
                }
                // 2) Giriş hücreleri: boşsa yeni taş.
                for (int i = 0; i < st.N; i++)
                {
                    if (!st.Spawn[i] || !st.CanHold(i) || st.HasGem(i)) continue;
                    if (i - w >= 0 && st.CanHold(i - w)) continue;     // giriş hücresinin üstü açıksa taş oradan gelir
                    int x = i % w;
                    st.Col[i] = st.Palette[st.Rng.Next(st.Palette.Length)];
                    st.Id[i] = ++st.NextId;
                    spawnCount[x]++;
                    wave.Spawns.Add((i, st.Id[i], st.Col[i], spawnCount[x]));
                    changed = true;
                }
                if (changed) continue;
                if (!changed) break;
            }
            foreach (var kv in path) wave.Falls.Add((kv.Key, kv.Value.ToArray()));
        }

        // ---- Mekanizmalar: köprü kapıları ve yavrular -------------------------------------------------------------------------
        private static void CheckMechanisms(CoastState st, CoastWave wave)
        {
            if (!st.GateOpen)
            {
                bool all = true;
                for (int i = 0; i < st.N; i++) if (st.Gate[i] && st.Blk[i] != '\0') all = false;
                if (all)
                {
                    st.GateOpen = true;
                    for (int i = 0; i < st.N; i++) if (st.Gate[i]) { st.Gate[i] = false; wave.Gates.Add(i); }
                    Count(st, wave, "gate", 1);
                    Settle(st, wave);
                }
            }
            var pups = st.Level.Pups;
            if (pups == null) return;
            for (int p = 0; p < pups.Length; p++)
            {
                if (st.PupDone[p]) continue;
                var pp = pups[p];
                int done = st.GoalStart.TryGetValue(pp.Goal, out int s0) ? s0 - st.GoalLeft(pp.Goal) : 0;
                if (done < pp.At) break;          // sırayla: önceki yavru kurtulmadan sonraki beklemez ama önüne geçmez
                st.PupDone[p] = true;
                wave.Pups.Add(p);
                Count(st, wave, "pup", 1);
            }
        }

        // ---- Karıştırma ------------------------------------------------------------------------------------------------------
        public static void Shuffle(CoastState st, CoastTurn turn)
        {
            var cells = new List<int>();
            for (int i = 0; i < st.N; i++) if (st.Movable(i) && st.Spec[i] == None) cells.Add(i);
            var cols = new List<int>();
            foreach (int c in cells) cols.Add(st.Col[c]);
            for (int attempt = 0; attempt < 60; attempt++)
            {
                for (int k = cols.Count - 1; k > 0; k--) { int j = st.Rng.Next(k + 1); (cols[k], cols[j]) = (cols[j], cols[k]); }
                for (int k = 0; k < cells.Count; k++) st.Col[cells[k]] = cols[k];
                if (FindGroups(st).Count == 0 && HasMove(st)) break;
                if (attempt > 40)
                    for (int k = 0; k < cells.Count; k++) cols[k] = SafeColor(st, cells[k]);
            }
            if (turn != null) turn.Shuffled = true;
        }
    }

    // ---- Veri türleri ------------------------------------------------------------------------------------------------------
    public sealed class CoastState
    {
        public readonly int W, H, N;
        public readonly bool[] Act, Gate, Spawn;
        public readonly int[] Col, Spec, Id, BHp, LHp, Moss;
        public readonly char[] Blk, Lck;
        public readonly Dictionary<string, int> Goals = new Dictionary<string, int>();
        public readonly Dictionary<string, int> GoalStart = new Dictionary<string, int>();
        public CoastLevel Level;
        public int[] Palette;
        public int Moves, NextId;
        public bool Over, GateOpen;
        public bool[] PupDone;
        public Random Rng;

        public CoastState(int w, int h)
        {
            W = w; H = h; N = w * h;
            Act = new bool[N]; Gate = new bool[N]; Spawn = new bool[N];
            Col = new int[N]; Spec = new int[N]; Id = new int[N]; BHp = new int[N]; LHp = new int[N]; Moss = new int[N];
            Blk = new char[N]; Lck = new char[N];
        }

        public bool CanHold(int i) => Act[i] && Blk[i] == '\0' && !Gate[i];
        public bool HasGem(int i) => Col[i] >= 0 || Spec[i] != CoastRules.None;
        public bool Movable(int i) => CanHold(i) && HasGem(i) && Lck[i] == '\0';

        public void SwapCells(int a, int b)
        {
            (Col[a], Col[b]) = (Col[b], Col[a]);
            (Spec[a], Spec[b]) = (Spec[b], Spec[a]);
            (Id[a], Id[b]) = (Id[b], Id[a]);
        }

        public int GoalLeft(string kind) => Goals.TryGetValue(kind, out int n) ? n : 0;
    }

    public readonly struct CoastRemoved
    {
        public readonly int Cell, Id, Color, Spec;
        public readonly bool Matched;
        public CoastRemoved(int cell, int id, int color, int spec, bool matched) { Cell = cell; Id = id; Color = color; Spec = spec; Matched = matched; }
    }

    public readonly struct CoastHit
    {
        public readonly int Cell, Before, After;
        public readonly char Kind;
        public CoastHit(int cell, char kind, int before, int after) { Cell = cell; Kind = kind; Before = before; After = after; }
    }

    public sealed class CoastWave
    {
        public int Chain;
        public bool Stage2;
        public readonly List<int[]> Matches = new List<int[]>();
        public readonly HashSet<int> MatchCells = new HashSet<int>();
        public readonly List<(int cell, int spec, int color)> Makes = new List<(int, int, int)>();
        public readonly List<CoastRules.Blast> Blasts = new List<CoastRules.Blast>();
        public readonly List<CoastRules.Blast> Fired = new List<CoastRules.Blast>();
        public readonly List<CoastRules.Blast> Pending = new List<CoastRules.Blast>();
        public readonly HashSet<int> Reserved = new HashSet<int>();
        public readonly List<CoastRemoved> Removed = new List<CoastRemoved>();
        public readonly List<CoastHit> Hits = new List<CoastHit>();
        public readonly List<(int cell, int id, int spec, int color)> Created = new List<(int, int, int, int)>();
        public readonly List<(string kind, int n, int from)> Goals = new List<(string, int, int)>();
        public readonly List<(int id, int[] path)> Falls = new List<(int, int[])>();
        public readonly List<(int cell, int id, int color, int order)> Spawns = new List<(int, int, int, int)>();
        public readonly List<int> Gates = new List<int>();
        public readonly List<int> Pups = new List<int>();
    }

    public sealed class CoastTurn
    {
        public int A, B;
        public bool Swapped, Win, Lose, Shuffled, Booster;
        public readonly List<CoastWave> Waves = new List<CoastWave>();
    }

    public sealed class CoastGoal
    {
        public string Kind;   // wood, steel, net, ice, moss, sand, pearl, pup, gate, starfish, blue, scallop, spiral, fish
        public int Count;
        public CoastGoal(string kind, int count) { Kind = kind; Count = count; }
    }

    public sealed class CoastPup
    {
        public string Goal;    // bu görevde toplam At adet tamamlanınca kurtulur (sırayla)
        public int At, Column;
        public float CenterX, CenterY;
    }

    public sealed class CoastLevel
    {
        public int Number;
        public string Id, Name, Mechanism;
        public string[] Rows, Layers, Floor;
        public string Colors;
        public int Moves, Seed = 1;
        public CoastGoal[] Goals;
        public int[] Spawns;
        public CoastPup[] Pups;
        public float BoardX, BoardY, Pitch;
    }
}
