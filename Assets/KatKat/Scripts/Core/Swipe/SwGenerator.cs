using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KatKat.Core.Swipe
{
    /// <summary>Katalog satırı (StoneBurst_Master_V2/levels/catalog.json): içerik yönü; tahta üretici tarafından kurulur.</summary>
    public sealed class SwCatalogEntry
    {
        public int Id, Seed, MovesCandidate;
        public string Theme = "", Focus = "", Pattern = "", Pace = "standard";
    }

    /// <summary>Üretilen aday: bölüm metni, imza ve ayar ölçümü.</summary>
    public sealed class SwCandidate
    {
        public SwCatalogEntry Entry;
        public int Variant;
        public string Text;
        public SwLevel Level;
        public string Recipe = "";
        /// <summary>Benzerlik imzası: boyut, hedef türleri, engel maskesi (satır×sütun bit), engel histogramı.</summary>
        public string Size = "", GoalKinds = "", Histogram = "";
        public HashSet<int> Mask = new HashSet<int>();
        public string Reject;      // null = kabul edilebilir
        public int Moves;
        public float TuneGreedy, TuneRandom;
    }

    /// <summary>
    /// A7 bölüm üretici (08_LEVELS): seed → maske (desen), renk sayısı, engel/hedef bütçesi, kanal/portal/konveyör/aşama verisi.
    /// Engel dizilimi sol-sağ ayna simetrik (kullanıcı kararı); hedef miktarı gerçek yerleşimden türetilir. Doğrulama:
    /// ayrıştırma (portal döngüsüz, konveyör kapalı, anahtar/kapı/vana bağları), başlangıçta eşleşme yok + hamle var, bot ile
    /// erişilebilir hedef. Hamle sayısı açgözlü botun kazanmak için kullandığı hamle dağılımından seçilir (rastgele oran sınırlı).
    /// Saf C#: Unity olmadan (tools/swgen) ve EditMode testlerinde çalışır.
    /// </summary>
    public static class SwGenerator
    {
        public const string AllSpecials = "rocket,bomb,prism,hunter,lightning,vortex";

        // ---- katalog ----------------------------------------------------------------------------------------------------

        /// <summary>catalog.json'un düz ayrıştırması (yalnız bilinen alanlar; bağımlılık yok).</summary>
        public static List<SwCatalogEntry> ParseCatalog(string json)
        {
            var list = new List<SwCatalogEntry>();
            int i = 0;
            while ((i = json.IndexOf('{', i)) >= 0)
            {
                int j = json.IndexOf('}', i);
                if (j < 0) break;
                string obj = json.Substring(i + 1, j - i - 1);
                var e = new SwCatalogEntry();
                foreach (var part in obj.Split(','))
                {
                    int k = part.IndexOf(':');
                    if (k < 0) continue;
                    string key = part.Substring(0, k).Trim().Trim('"');
                    string val = part.Substring(k + 1).Trim().Trim('"');
                    switch (key)
                    {
                        case "id": e.Id = int.Parse(val, CultureInfo.InvariantCulture); break;
                        case "seed": e.Seed = int.Parse(val, CultureInfo.InvariantCulture); break;
                        case "movesCandidate": e.MovesCandidate = int.Parse(val, CultureInfo.InvariantCulture); break;
                        case "theme": e.Theme = val; break;
                        case "focus": e.Focus = val; break;
                        case "pattern": e.Pattern = val; break;
                        case "pace": e.Pace = val; break;
                    }
                }
                if (e.Id > 0) list.Add(e);
                i = j + 1;
            }
            return list;
        }

        public static string FocusName(string focus) => focus switch
        {
            "gear" => "Dişli", "water" => "Su", "energy" => "Enerji", "sand" => "Kum", "ice" => "Buz", "lava" => "Lav",
            "portal" => "Portal", "combined" => "Birleşik", "phases" => "Çok aşama", "final" => "Final", _ => focus,
        };

        /// <summary>Hedef açgözlü kazanma oranı: 10'luk blokta testere dişi; 5. nefes, 10. kilometre taşı (zorluk düz artmaz).</summary>
        public static float GreedyTarget(SwCatalogEntry e)
        {
            if (e.Pace == "relief") return 0.98f;
            if (e.Pace == "milestone") return 0.86f;
            int k = e.Id % 10;
            float[] saw = { 0.86f, 0.95f, 0.93f, 0.92f, 0.90f, 0.98f, 0.94f, 0.92f, 0.90f, 0.88f };
            float late = e.Id > 500 ? 0.01f : 0f; // geç bölümlerde hafif sıkılaşma
            return saw[k] - late;
        }

        /// <summary>Rastgele botun bu hamlede kazanma oranı üst sınırı (mantıkla çözülsün; kullanıcı kuralı).</summary>
        public static float RandomCap(SwCatalogEntry e) => e.Pace == "relief" ? 0.25f : 0.15f; // ilk 30 rampası 30. bölümde %8 bitiyor

        // ---- tahta inşası -------------------------------------------------------------------------------------------------

        private sealed class B
        {
            public int Cols, Rows;
            public char[,] G;
            public char[,] Env;        // null = fizik yok
            public char[,] Conv;       // null = konveyör yok
            public SwRng Rng;
            public readonly List<string> Head = new List<string>();
            public readonly List<string> Goals = new List<string>();
            public readonly Dictionary<string, int> Hp = new Dictionary<string, int>();
            public readonly Dictionary<string, int> Cap = new Dictionary<string, int>();
            public readonly Dictionary<string, int> Rate = new Dictionary<string, int>();
            public readonly List<string> Portals = new List<string>();
            public readonly List<string> Exits = new List<string>();
            public string Energy = "";
            public string Colors = "RWBT";
            public readonly List<(List<string> goals, char[,] grid)> Phases = new List<(List<string>, char[,])>();
            public readonly List<string> Recipe = new List<string>();

            public B(int cols, int rows, SwRng rng) { Cols = cols; Rows = rows; Rng = rng; G = Blank(); }
            public char[,] Blank() { var g = new char[Rows, Cols]; for (int r = 0; r < Rows; r++) for (int c = 0; c < Cols; c++) g[r, c] = '.'; return g; }
            public int Mir(int c) => Cols - 1 - c;
            public bool Free(char[,] g, int r, int c) => r >= 0 && r < Rows && c >= 0 && c < Cols && g[r, c] == '.';
            /// <summary>Ayna çiftine yazar (orta sütunda tek).</summary>
            public void Set2(char[,] g, int r, int c, char ch) { g[r, c] = ch; g[r, Mir(c)] = ch; }
            public bool Free2(char[,] g, int r, int c) => Free(g, r, c) && Free(g, r, Mir(c)) && (Env == null || g != G || (Env[r, c] == '.' && Env[r, Mir(c)] == '.'));
            public int Count(char[,] g, char ch) { int n = 0; foreach (var x in g) if (x == ch) n++; return n; }
            public int Rnd(int lo, int hi) => lo + Rng.Next(hi - lo + 1);
            public bool Chance(int pct) => Rng.Next(100) < pct;
        }

        private static readonly string[] Patterns = { "notched", "split", "cross", "ring", "rectangle" };

        /// <summary>Desen bölgesi (engel konabilecek hücreler); üst iki satır dolum için hep boş.</summary>
        private static bool Zone(string pattern, int r, int c, int rows, int cols)
        {
            if (r < 2) return false;
            int cc = cols / 2, cr = (rows + 1) / 2;
            int dc = Math.Min(Math.Abs(c - cc), Math.Abs(c - (cols - 1 - cc)));
            switch (pattern)
            {
                case "notched": return r >= rows - 3 && (c % 2 == 0 || r == rows - 1) || (r == rows - 4 && (c == 0 || c == cols - 1));
                case "split": return dc == 0 && r >= 3 && r <= rows - 2 || r == rows - 1 && (c <= 1 || c >= cols - 2);
                case "cross": return dc == 0 && r >= 3 || r == cr && c >= 1 && c <= cols - 2;
                case "ring":
                {
                    int d = Math.Max(Math.Abs(r - cr), Math.Min(Math.Abs(c - cc), Math.Abs(c - (cols - 1 - cc))));
                    return d == 2 || r == rows - 1 && (c == 0 || c == cols - 1);
                }
                default: return r >= rows - 3 && (c == 0 || c == cols - 1 || r == rows - 1) || r == rows - 3 && (c == 1 || c == cols - 2);
            }
        }

        /// <summary>Desen bölgesine ayna simetrik engeller dağıtır (kaba sayı: bölgenin fill yüzdesi). pal: ağırlıklı işaret listesi.</summary>
        private static void FillZone(B b, char[,] g, string pattern, int fillPct, string pal)
        {
            int half = (b.Cols + 1) / 2;
            for (int r = 2; r < b.Rows; r++)
                for (int c = 0; c < half; c++)
                {
                    if (!Zone(pattern, r, c, b.Rows, b.Cols) || !b.Free2(g, r, c)) continue;
                    if (!b.Chance(fillPct)) continue;
                    b.Set2(g, r, c, pal[b.Rng.Next(pal.Length)]);
                }
        }

        private static string Join(char[,] g, int rows, int cols)
        {
            var sb = new StringBuilder();
            for (int r = 0; r < rows; r++) { for (int c = 0; c < cols; c++) sb.Append(g[r, c]); sb.Append('\n'); }
            return sb.ToString();
        }

        /// <summary>Katalog satırından (ve varyanttan) bölüm metni üretir.</summary>
        public static SwCandidate Build(SwCatalogEntry e, int variant)
        {
            var rng = new SwRng(e.Seed * 7 + variant * 7919);
            int cols = 7 + rng.Next(3), rows = 8 + rng.Next(2);
            if (e.Focus == "final" || e.Pace == "milestone") { cols = 8; rows = 9; }
            var b = new B(cols, rows, rng);
            string pattern = variant == 0 ? e.Pattern : Patterns[(Array.IndexOf(Patterns, e.Pattern) + variant) % Patterns.Length];
            bool five = e.Id >= 150 && b.Chance(e.Id >= 500 ? 55 : 35);
            b.Colors = five ? "RWBPT" : "RWBT";
            b.Recipe.Add(pattern);

            switch (e.Focus)
            {
                case "gear": Gear(b, pattern, e); break;
                case "water": Flow(b, pattern, e, 'w'); break;
                case "sand": Flow(b, pattern, e, 's'); break;
                case "lava": Flow(b, pattern, e, 'l'); break;
                case "energy": Energy(b, pattern, e); break;
                case "ice": Ice(b, pattern, e); break;
                case "portal": Portal(b, pattern, e); break;
                case "combined": Combined(b, pattern, e, variant); break;
                case "phases": Phases(b, pattern, e, variant); break;
                case "final": Final(b, e); break;
                default: Basic(b, b.G, pattern, e, null); break;
            }
            if (b.Goals.Count == 0) Basic(b, b.G, pattern, e, null);
            ClearKeyPaths(b);
            return Assemble(b, e, variant);
        }

        // ---- odak tarifleri -------------------------------------------------------------------------------------------------

        /// <summary>Eski mekaniklerden ikincil engel paleti (tekrar eden dağılımın önüne geçmek için seed ile döner).</summary>
        private static string SecondaryPalette(B b, SwCatalogEntry e)
        {
            string[] pals = { "k", "kk", "ks", "z", "kz", "i", "ki", "v", "kv", "s" };
            return pals[b.Rng.Next(pals.Length)];
        }

        /// <summary>Izgaradaki hedeflenebilir engelleri sayıp hedef ekler (miktar = gerçek yerleşim).</summary>
        private static void CountGoals(B b, char[,] g, List<string> goals, bool includeAll)
        {
            int wood = b.Count(g, 'k'), steel = b.Count(g, 's'), ice = b.Count(g, 'i'), chain = b.Count(g, 'z');
            int barrel = b.Count(g, 'v'), chest = b.Count(g, 'j'), cage = b.Count(g, 'g') / 4, crate = b.Count(g, 'c');
            void Add(string n, int v) { if (v > 0 && goals.Count < 3 && !goals.Any(x => x.StartsWith(n + ":"))) goals.Add($"{n}:{v}"); }
            Add("cage", cage); Add("chest", chest); Add("icecrate", crate); Add("barrel", barrel);
            Add("chain", chain); Add("ice", ice); Add("steel", steel); Add("wood", wood);
            if (!includeAll) return;
        }

        private static void Basic(B b, char[,] g, string pattern, SwCatalogEntry e, List<string> goals)
        {
            goals ??= b.Goals;
            FillZone(b, g, pattern, b.Rnd(55, 85), SecondaryPalette(b, e) + "k");
            if (b.Count(g, '.') == b.Rows * b.Cols) b.Set2(g, b.Rows - 1, 0, 'k');
            CountGoals(b, g, goals, true);
            if (goals.Count == 0 || b.Chance(30)) goals.Add($"{b.Colors[b.Rng.Next(b.Colors.Length)]}:{b.Rnd(14, 26)}");
        }

        private static void Gear(B b, string pattern, SwCatalogEntry e)
        {
            // Dişli (D6): bir çift dişli (q) ortada; döndükçe alt köşelerdeki kapılar (d) açılır, arkasındaki hazine/kafes kurtulur.
            int gr = b.Rnd(3, b.Rows - 4), gc = b.Rnd(1, b.Cols / 2 - 1);
            b.Set2(b.G, gr, gc, 'q');
            int hp = e.Id < 40 ? 3 : e.Id < 50 ? 4 : b.Rnd(4, 5);
            b.Hp["gear"] = hp;
            int br = b.Rows - 1;
            b.Set2(b.G, br, 0, 'd'); b.Set2(b.G, br - 1, 0, 'd');
            bool chest = b.Chance(60);
            b.Set2(b.G, br, 1, chest ? 'j' : 'k');
            b.Set2(b.G, br - 1, 1, 'd');
            FillZone(b, b.G, pattern, b.Rnd(45, 75), SecondaryPalette(b, e) + "k");
            b.Goals.Add($"gear:{b.Count(b.G, 'q')}");
            b.Goals.Add("door:1");
            if (chest) b.Goals.Add($"chest:{b.Count(b.G, 'j')}");
            else CountGoals(b, b.G, b.Goals, false);
            b.Recipe.Add($"dişli×{b.Count(b.G, 'q')} hp{hp} kapı");
        }

        /// <summary>Kanal katmanı: kaynaklar üstte, kollar aşağı iner; birleşik ya da iki ayrı kanal; çıkışlar (o) en alt satırda.</summary>
        private static void Channels(B b, char src, bool twin, int srcCol, out List<(int r, int c)> path)
        {
            b.Env = b.Blank();
            path = new List<(int, int)>();
            int rows = b.Rows, cols = b.Cols;
            int a = srcCol, m = b.Mir(a);
            b.Env[0, a] = src; b.Env[0, m] = src;
            if (twin)
            {
                for (int r = 1; r < rows - 1; r++) { b.Env[r, a] = '='; b.Env[r, m] = '='; path.Add((r, a)); }
                b.Env[rows - 1, a] = 'o'; b.Env[rows - 1, m] = 'o';
                return;
            }
            int j = b.Rnd(2, Math.Max(2, rows / 2 - 1));
            int c0 = (cols - 1) / 2, c1 = cols / 2;      // orta sütun(lar)
            for (int r = 1; r <= j; r++) { b.Env[r, a] = '='; b.Env[r, m] = '='; path.Add((r, a)); }
            for (int c = Math.Min(a, c0); c <= Math.Max(a, c0); c++) { b.Env[j, c] = '='; b.Env[j, b.Mir(c)] = '='; }
            for (int r = j + 1; r < rows - 1; r++) { b.Env[r, c0] = '='; b.Env[r, c1] = '='; path.Add((r, c0)); }
            b.Env[rows - 1, c0] = 'o'; b.Env[rows - 1, c1] = 'o';
        }

        private static void Flow(B b, string pattern, SwCatalogEntry e, char mat)
        {
            bool twin = e.Id % 100 == 0 || b.Chance(30);
            char src = mat == 'l' ? 'w' : mat;
            int a = b.Rnd(1, Math.Max(1, b.Cols / 2 - 2));
            Channels(b, src, twin, a, out var path);
            if (mat == 'l')
            {
                // Lav: ortada lav kaynağı; suyla buluşunca kaya olur, eşleşmeyle kırılır (04_PHYSICS).
                int lc = (b.Cols - 1) / 2;
                if (b.Env[0, lc] == '.') { b.Env[0, lc] = 'l'; b.Env[0, b.Mir(lc)] = 'l'; for (int r = 1; r < 3; r++) if (b.Env[r, lc] == '.') { b.Env[r, lc] = '='; b.Env[r, b.Mir(lc)] = '='; } }
                b.Cap["lava"] = b.Rnd(3, 5);
                b.Recipe.Add("lav");
            }
            // Tıkaçlar kanal üstünde (ayna); bazen vana + dişli (100, 500 ve kalan bölümlerin bir kısmı).
            bool valve = e.Id % 100 == 0 || e.Id >= 70 && b.Chance(30);
            var plugs = path.Where(p => p.r >= 2 && p.r < b.Rows - 1).OrderBy(_ => b.Rng.Next(1000)).Take(b.Rnd(2, 3)).ToList();
            string plugPal = e.Id < 80 ? "kk" : "ks";
            foreach (var p in plugs) b.Set2(b.G, p.r, p.c, plugPal[b.Rng.Next(plugPal.Length)]);
            if (valve)
            {
                var vp = path.Where(p => p.r >= 2 && b.G[p.r, p.c] == '.').OrderBy(p => -p.r).FirstOrDefault();
                if (vp.r > 0)
                {
                    b.Set2(b.G, vp.r, vp.c, 'm');
                    int gr = b.Rnd(3, b.Rows - 3), gc = 0;
                    for (int t = 0; t < 20 && !b.Free2(b.G, gr, gc); t++) { gr = b.Rnd(2, b.Rows - 2); gc = b.Rnd(0, b.Cols / 2 - 1); }
                    if (b.Free2(b.G, gr, gc)) { b.Set2(b.G, gr, gc, 'q'); b.Hp["gear"] = 3; b.Recipe.Add("vana+dişli"); }
                    else b.Set2(b.G, vp.r, vp.c, 'k');
                }
            }
            FillZone(b, b.G, pattern, b.Rnd(30, 60), SecondaryPalette(b, e));
            if (b.Count(b.G, 'm') > 0 && b.Count(b.G, 'q') == 0) for (int r = 0; r < b.Rows; r++) for (int c = 0; c < b.Cols; c++) if (b.G[r, c] == 'm') b.G[r, c] = 'k';
            int sources = b.Count(b.Env, src);
            int cap = b.Rnd(8, 12);
            string key = src == 's' ? "sand" : "water";
            b.Cap[key] = cap;
            b.Rate[key] = b.Rnd(2, 3);
            if (b.Count(b.G, 's') > 0) b.Hp["steel"] = e.Id < 120 ? 2 : 3;
            if (e.Id > 120 && b.Chance(40)) b.Hp["wood"] = 2;
            int goal = Math.Max(4, cap * sources * b.Rnd(55, 80) / 100);
            b.Goals.Add($"{key}:{goal}");
            if (b.Count(b.G, 'q') > 0) b.Goals.Add($"gear:{b.Count(b.G, 'q')}");
            else CountGoals(b, b.G, b.Goals, false);
            b.Recipe.Add((twin ? "iki kanal" : "birleşik kanal") + $" {key}:{goal}/{cap * sources}");
        }

        private static void Energy(B b, string pattern, SwCatalogEntry e)
        {
            int pairs = e.Id < 120 ? 1 : b.Rnd(1, 2);
            var cols = new StringBuilder();
            for (int k = 0; k < pairs; k++)
            {
                for (int t = 0; t < 30; t++)
                {
                    int r = b.Rnd(2, b.Rows - 3), c = b.Rnd(1, b.Cols / 2 - 1);
                    if (!b.Free2(b.G, r, c)) continue;
                    b.Set2(b.G, r, c, 'n');
                    break;
                }
            }
            FillZone(b, b.G, pattern, b.Rnd(45, 75), SecondaryPalette(b, e) + "v");
            // Renkler okuma sırasıyla (soldan sağa): çift üyeleri farklı renk ister → ayna oyunu tek renge kilitlemez.
            int n = b.Count(b.G, 'n');
            for (int i = 0; i < n; i++) cols.Append(b.Colors[b.Rng.Next(b.Colors.Length)]);
            b.Energy = cols.ToString();
            if (e.Id > 130) b.Hp["energy"] = b.Rnd(3, 4);
            b.Goals.Add($"energy:{n}");
            CountGoals(b, b.G, b.Goals, false);
            b.Recipe.Add($"enerji×{n} {b.Energy}");
        }

        private static void Ice(B b, string pattern, SwCatalogEntry e)
        {
            FillZone(b, b.G, pattern, b.Rnd(60, 90), b.Chance(50) ? "iic" : "iik");
            // Bölge dışı buzlu taşlar (orta satırlar): buz hedefini büyütür, tahtayı açık tutar.
            for (int t = 0; t < b.Rnd(2, 4); t++) { int r = b.Rnd(2, b.Rows - 2), c = b.Rnd(0, b.Cols / 2 - 1); if (b.Free2(b.G, r, c)) b.Set2(b.G, r, c, 'i'); }
            if (e.Id > 220) { b.Hp["ice"] = 2; b.Hp["icecrate"] = b.Rnd(2, 4); }
            CountGoals(b, b.G, b.Goals, false);
            b.Recipe.Add("buz");
        }

        private static void Portal(B b, string pattern, SwCatalogEntry e)
        {
            // Engel bandı ortada; taşlar bandın üstünden altına portalla geçer (tek yön, döngüsüz).
            int band = b.Rnd(3, b.Rows - 4);
            int half = (b.Cols + 1) / 2;
            for (int c = 1; c < half; c++) b.Set2(b.G, band, c, b.Chance(70) ? 's' : 'k');
            b.Set2(b.G, band, 0, '.');
            int shift = e.Id > 350 && b.Chance(50) ? 1 : 0;
            for (int c = 1; c < half; c++)
            {
                if (b.G[band, c] == '.') continue;
                int ex = Math.Min(Math.Max(1, c + (c % 2 == 0 ? shift : -shift)), b.Cols - 2);
                b.Portals.Add($"{band - 1},{c}>{band + 1},{ex}");
                int m = b.Mir(c), mx = b.Mir(ex);
                if (m != c) b.Portals.Add($"{band - 1},{m}>{band + 1},{mx}");
            }
            for (int r = band + 2; r < b.Rows; r++) for (int c = 0; c < half; c++) if (Zone(pattern, r, c, b.Rows, b.Cols) && b.Free2(b.G, r, c) && b.Chance(55)) b.Set2(b.G, r, c, "kkj"[b.Rng.Next(3)]);
            if (b.Count(b.G, 's') > 0) b.Hp["steel"] = e.Id < 350 ? 2 : 3;
            CountGoals(b, b.G, b.Goals, false);
            if (b.Chance(50)) b.Goals.Add($"{b.Colors[b.Rng.Next(b.Colors.Length)]}:{b.Rnd(12, 20)}");
            b.Recipe.Add($"portal×{b.Portals.Count} bant {band}" + (shift > 0 ? " kaydırmalı" : ""));
        }

        private static void KeyDoor(B b, SwCatalogEntry e)
        {
            int c0 = (b.Cols - 1) / 2;
            b.G[0, c0] = 'y';
            b.Exits.Add($"{b.Rows - 1},{c0}");
            if (b.Cols % 2 == 0) b.Exits.Add($"{b.Rows - 1},{c0 + 1}");
            b.Set2(b.G, b.Rows - 1, 0, 'd'); b.Set2(b.G, b.Rows - 2, 0, 'd');
            b.Set2(b.G, b.Rows - 1, 1, 'j');
        }

        /// <summary>Anahtar sütunu ve çıkış hücreleri engelsiz kalır (anahtar yer çekimiyle çıkışa inebilmeli).</summary>
        private static void ClearKeyPaths(B b)
        {
            foreach (var x in b.Exits)
            {
                var p = x.Split(','); int er = int.Parse(p[0]), ec = int.Parse(p[1]);
                for (int r = 1; r <= er; r++)
                {
                    if (b.G[r, ec] == '.') continue;
                    b.G[r, ec] = '.'; b.G[r, b.Mir(ec)] = '.';
                }
            }
        }

        private static void ConveyorLoop(B b, int r0)
        {
            b.Conv = b.Blank();
            int c0 = (b.Cols - 1) / 2 - 1, c1 = b.Cols / 2 + 1; // orta etrafında halka
            for (int c = c0; c < c1; c++) b.Conv[r0, c] = '>';
            b.Conv[r0, c1] = 'v';
            for (int c = c0 + 1; c <= c1; c++) b.Conv[r0 + 1, c] = '<';
            b.Conv[r0 + 1, c0] = '^';
        }

        private static void Combined(B b, string pattern, SwCatalogEntry e, int variant)
        {
            switch ((e.Id + variant) % 5)
            {
                case 0: Flow(b, pattern, e, 'w'); break;                       // su + vana/dişli + tıkaç
                case 1: Energy(b, pattern, e); break;                          // enerji + varil
                case 2:
                    KeyDoor(b, e); ConveyorLoop(b, 2);
                    FillZone(b, b.G, pattern, b.Rnd(35, 60), "kz");
                    for (int r = 2; r < 4; r++) for (int c = 0; c < b.Cols; c++) if (b.Conv[r, c] != '.' && b.G[r, c] != '.') b.G[r, c] = '.';
                    b.Goals.Add("door:1"); b.Goals.Add($"chest:{b.Count(b.G, 'j')}");
                    b.Recipe.Add("anahtar+konveyör"); break;
                case 3: Flow(b, pattern, e, 's'); break;                       // kum + buz/zincir
                default: Portal(b, pattern, e); break;
            }
            b.Recipe.Add("birleşik");
        }

        /// <summary>Çok aşama: 1. aşama bir odak tarifi, sonraki aşama(lar) ızgara tabanlı farklı engel/hedef; kalan hamle taşınır.</summary>
        private static void Phases(B b, string pattern, SwCatalogEntry e, int variant)
        {
            string[] firsts = { "gear", "energy", "ice", "portal", "keyconv", "water", "sand", "basic" };
            string first = firsts[(e.Id * 3 + variant) % firsts.Length];
            if (e.Id == 750) first = "keyconv"; // 750: portal ve konveyörle hedef taşıma (15_CONTENT_RHYTHM)
            switch (first)
            {
                case "gear": Gear(b, pattern, e); break;
                case "energy": Energy(b, pattern, e); break;
                case "ice": Ice(b, pattern, e); break;
                case "portal": Portal(b, pattern, e); break;
                case "water": Flow(b, pattern, e, 'w'); break;
                case "sand": Flow(b, pattern, e, 's'); break;
                case "keyconv":
                    KeyDoor(b, e); ConveyorLoop(b, 2);
                    FillZone(b, b.G, pattern, b.Rnd(30, 55), "kz");
                    for (int r = 2; r < 4; r++) for (int c = 0; c < b.Cols; c++) if (b.Conv[r, c] != '.' && b.G[r, c] != '.') b.G[r, c] = '.';
                    b.Goals.Add("door:1"); b.Goals.Add($"chest:{b.Count(b.G, 'j')}");
                    b.Recipe.Add("anahtar+konveyör"); break;
                default: Basic(b, b.G, pattern, e, null); break;
            }
            int extra = e.Pace == "milestone" ? 2 : 1;
            for (int k = 0; k < extra; k++)
            {
                var g = b.Blank();
                var goals = new List<string>();
                string p2 = Patterns[(Array.IndexOf(Patterns, pattern) + 2 + k) % Patterns.Length];
                string[] pals = { "kj", "kg", "ki", "kz", "kv", "sk", "kc" };
                string pal = pals[(e.Id + k + variant) % pals.Length];
                if (pal.Contains('g'))
                {
                    int r = b.Rows - 2, c = b.Cols % 2 == 0 ? b.Cols / 2 - 1 : 1;
                    g[r, c] = g[r, c + 1] = g[r + 1, c] = g[r + 1, c + 1] = 'g';
                    if (b.Cols % 2 == 1) { int m = b.Mir(c + 1); g[r, m] = g[r, m + 1] = g[r + 1, m] = g[r + 1, m + 1] = 'g'; }
                    b.Hp["cage"] = b.Rnd(4, 5);
                    pal = "k";
                }
                FillZone(b, g, p2, b.Rnd(50, 80), pal);
                CountGoals(b, g, goals, false);
                if (goals.Count == 0) { b.Set2(g, b.Rows - 1, 0, 'k'); goals.Add($"wood:{b.Count(g, 'k')}"); }
                b.Phases.Add((goals, g));
            }
            b.Recipe.Add($"{1 + extra} aşama ({first})");
        }

        private static void Final(B b, SwCatalogEntry e)
        {
            // 1000: kurtarma, enerji ve tahliye finali (15_CONTENT_RHYTHM).
            Flow(b, "rectangle", e, 'w');
            for (int t = 0; t < 30; t++) { int r = b.Rnd(2, 4), c = b.Rnd(1, b.Cols / 2 - 1); if (b.Free2(b.G, r, c)) { b.Set2(b.G, r, c, 'n'); break; } }
            int n = b.Count(b.G, 'n');
            b.Energy = new string('.', n);
            if (n > 0 && b.Goals.Count < 3) b.Goals.Add($"energy:{n}");
            var g = b.Blank();
            int cr = b.Rows - 2, cc = b.Cols / 2 - 1;
            g[cr, cc] = g[cr, cc + 1] = g[cr + 1, cc] = g[cr + 1, cc + 1] = 'g';
            b.Hp["cage"] = 6;
            FillZone(b, g, "ring", 70, "kz");
            var goals = new List<string> { "cage:1" };
            CountGoals(b, g, goals, false);
            b.Phases.Add((goals, g));
            b.Recipe.Add("final: tahliye + enerji, sonra kurtarma");
        }

        // ---- birleştirme ------------------------------------------------------------------------------------------------------

        private static SwCandidate Assemble(B b, SwCatalogEntry e, int variant)
        {
            var sb = new StringBuilder();
            sb.Append($"# A7 katalog {e.Id} ({e.Theme}/{e.Focus}/{e.Pattern}/{e.Pace}), seed {e.Seed}, varyant {variant}: {string.Join(", ", b.Recipe)}\n");
            sb.Append($"id={e.Id}\ntitle={FocusName(e.Focus)} {e.Id}\nsize={b.Cols}x{b.Rows}\ncolors={b.Colors}\nmoves=30\n");
            sb.Append($"goals={string.Join(",", b.Goals.Take(3))}\nspecials={AllSpecials}\n");
            if (b.Hp.Count > 0) sb.Append("hp=" + string.Join(",", b.Hp.Select(kv => $"{kv.Key}:{kv.Value}")) + "\n");
            if (b.Cap.Count > 0) sb.Append("cap=" + string.Join(",", b.Cap.Select(kv => $"{kv.Key}:{kv.Value}")) + "\n");
            if (b.Rate.Count > 0) sb.Append("rate=" + string.Join(",", b.Rate.Select(kv => $"{kv.Key}:{kv.Value}")) + "\n");
            if (b.Energy.Length > 0) sb.Append($"energy={b.Energy}\n");
            if (b.Exits.Count > 0) sb.Append($"exits={string.Join(";", b.Exits)}\n");
            if (b.Portals.Count > 0) sb.Append($"portals={string.Join(";", b.Portals)}\n");
            sb.Append("stars=1000,1500,2000\n");
            sb.Append($"seed={e.Seed}\ngrid:\n{Join(b.G, b.Rows, b.Cols)}");
            if (b.Env != null) sb.Append("env:\n" + Join(b.Env, b.Rows, b.Cols));
            if (b.Conv != null) sb.Append("conveyor:\n" + Join(b.Conv, b.Rows, b.Cols));
            foreach (var (goals, grid) in b.Phases) sb.Append($"phase:\ngoals={string.Join(",", goals.Take(3))}\ngrid:\n{Join(grid, b.Rows, b.Cols)}");

            var cand = new SwCandidate { Entry = e, Variant = variant, Text = sb.ToString().TrimEnd('\n') + "\n", Recipe = string.Join(", ", b.Recipe) };
            cand.Size = $"{b.Cols}x{b.Rows}";
            cand.GoalKinds = string.Join("+", b.Goals.Take(3).Select(g => g.Split(':')[0]).Select(n => n.Length == 1 ? "C" : n).OrderBy(x => x)); // Signature() ile aynı biçim (küçük harf tür adları)
            var hist = new SortedDictionary<char, int>();
            for (int r = 0; r < b.Rows; r++)
                for (int c = 0; c < b.Cols; c++)
                {
                    char ch = b.G[r, c];
                    if (ch == '.' || "RWBPT".IndexOf(ch) >= 0) continue;
                    cand.Mask.Add(r * 32 + c);
                    hist.TryGetValue(ch, out int n); hist[ch] = n + 1;
                }
            cand.Histogram = string.Concat(hist.Select(kv => $"{kv.Key}{kv.Value}"));
            try
            {
                cand.Level = SwLevelParser.Parse(cand.Text);
                for (int a = 0; a < 3; a++)
                {
                    var eng = new SwEngine(cand.Level, a);
                    if (eng.Errors.Count > 0) { cand.Reject = "başlangıç: " + eng.Errors[0]; break; }
                    if (eng.AnyMatch() || !eng.HasValidMove()) { cand.Reject = "başlangıç kararsız"; break; }
                }
                foreach (var g in cand.Level.Goals) if (g.Target <= 0) cand.Reject = "boş hedef";
            }
            catch (Exception ex) { cand.Reject = "ayrıştırma: " + ex.Message; }
            return cand;
        }

        // ---- ölçüm ve hamle seçimi ------------------------------------------------------------------------------------------------

        /// <summary>
        /// Hamle seçimi: botlar bol hamleyle oynar, kazanmak için kullandıkları hamle sayısı kaydedilir. Hamle = açgözlü
        /// dağılımının hedef yüzdeliği; rastgele kazanma oranı aynı hamlede okunur. Hamle seçimini değiştirmeden tek geçiş.
        /// </summary>
        public static void Tune(SwCandidate cand, int seeds = 40)
        {
            if (cand.Reject != null) return;
            var lv = SwLevelParser.Parse(cand.Text);
            lv.Moves = 60;
            var g = new List<int>(); var rnd = new List<int>();
            int gFail = 0;
            for (int i = 0; i < seeds; i++)
            {
                var e1 = new SwEngine(lv, i);
                if (SwBot.PlayGreedy(e1, i * 31 + 7) == SwResult.Win) g.Add(lv.Moves - e1.MovesLeft); else gFail++;
                var e2 = new SwEngine(lv, i);
                if (SwBot.PlayRandom(e2, i * 13 + 5) == SwResult.Win) rnd.Add(lv.Moves - e2.MovesLeft);
            }
            if (gFail > seeds / 10) { cand.Reject = $"açgözlü 60 hamlede {gFail}/{seeds} kaybetti (hedef erişimi)"; return; }
            g.Sort();
            float target = GreedyTarget(cand.Entry);
            int idx = Math.Min(g.Count - 1, (int)Math.Ceiling(target * seeds) - 1);
            int moves = g[Math.Max(0, idx)];
            moves = Math.Max(moves, 8);
            cand.Moves = moves;
            cand.TuneGreedy = g.Count(x => x <= moves) / (float)seeds;
            cand.TuneRandom = rnd.Count(x => x <= moves) / (float)seeds;
            if (moves > 35) cand.Reject = $"çok uzun ({moves} hamle)";
            else if (cand.TuneRandom > RandomCap(cand.Entry)) cand.Reject = $"rastgele ile geçiliyor (%{cand.TuneRandom * 100:0})";
        }

        /// <summary>Metindeki moves= ve stars= alanlarını yazar.</summary>
        public static string Finalize(string text, int moves, int[] stars)
        {
            var lines = text.Split('\n').ToList();
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].StartsWith("moves=")) lines[i] = $"moves={moves}";
                else if (lines[i].StartsWith("stars=")) lines[i] = $"stars={stars[0]},{stars[1]},{stars[2]}";
                else if (lines[i] == "grid:") break;
            }
            return string.Join("\n", lines);
        }

        /// <summary>Yıldız eşikleri: açgözlü kazançların puan dağılımından (%20, %50, %80), 50'ye yuvarlanır, artan.</summary>
        public static int[] StarsFrom(List<int> scores)
        {
            if (scores.Count == 0) return new[] { 500, 1000, 1500 };
            scores.Sort();
            int P(float q) => scores[Math.Min(scores.Count - 1, (int)(q * scores.Count))];
            int R(int v) => Math.Max(50, (int)Math.Round(v / 50.0) * 50);
            int s1 = R((int)(P(0.2f) * 0.8f)), s2 = Math.Max(s1 + 50, R(P(0.5f))), s3 = Math.Max(s2 + 50, R(P(0.8f)));
            return new[] { s1, s2, s3 };
        }

        // ---- benzerlik ----------------------------------------------------------------------------------------------------------

        /// <summary>Var olan bölüm (el yapımı 1–30 ya da önceki üretim) için benzerlik imzası.</summary>
        public static SwCandidate Signature(SwLevel lv)
        {
            var c = new SwCandidate { Level = lv, Size = $"{lv.Cols}x{lv.Rows}" };
            c.GoalKinds = string.Join("+", lv.Goals.Select(g => g.Kind == SwGoalKind.Color ? "C" : g.Kind.ToString().ToLowerInvariant()).OrderBy(x => x));
            var hist = new SortedDictionary<char, int>();
            for (int r = 0; r < lv.Rows; r++)
                for (int k = 0; k < lv.Cols; k++)
                {
                    char ch = lv.Grid[r][k];
                    if (ch == '.' || "RWBPT".IndexOf(ch) >= 0) continue;
                    c.Mask.Add(r * 32 + k);
                    hist.TryGetValue(ch, out int n); hist[ch] = n + 1;
                }
            c.Histogram = string.Concat(hist.Select(kv => $"{kv.Key}{kv.Value}"));
            return c;
        }

        public static float Jaccard(HashSet<int> a, HashSet<int> b)
        {
            if (a.Count == 0 && b.Count == 0) return 1f;
            int inter = a.Count(b.Contains);
            return inter / (float)(a.Count + b.Count - inter);
        }

        /// <summary>08_LEVELS: aynı tahta + hedef + engel birleşimi (maske Jaccard ≥ 0,8, aynı hedef türleri ve boyut, ya da aynı histogram) yasak.</summary>
        public static bool TooSimilar(SwCandidate a, SwCandidate b, out float jac)
        {
            jac = Jaccard(a.Mask, b.Mask);
            if (a.Size != b.Size || a.GoalKinds != b.GoalKinds) return false;
            return jac >= 0.8f || a.Histogram == b.Histogram && jac >= 0.6f;
        }
    }
}
