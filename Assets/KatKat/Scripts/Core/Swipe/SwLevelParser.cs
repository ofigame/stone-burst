using System;
using System.Collections.Generic;
using System.Globalization;

namespace KatKat.Core.Swipe
{
    /// <summary>
    /// Kaydırma modu bölüm dosyası (Resources/SwipeLevels/level_NNN.txt). Biçim: "anahtar=değer" satırları, ardından
    /// "grid:" ve satır 0'dan başlayarak ızgara. Bilinmeyen anahtar, hedef, özel güç ya da ızgara işareti hata verir (09_TECH).
    /// </summary>
    public static class SwLevelParser
    {
        public const string GridChars = ".RWBPTikKscjgG>^*@%!&zvdDnyYqQmM";

        public static SwLevel Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new FormatException("Boş bölüm dosyası.");
            var lv = new SwLevel();
            var grid = new List<string>();
            List<string> env = null, conv = null, mask = null;
            SwPhase phase = null;          // 2. ve sonraki aşamalar
            List<string> phaseGrid = null, phaseMask = null;
            int section = 0;               // 0 anahtar, 1 ızgara, 2 çevre, 3 konveyör, 4 maske
            void ClosePhase() { if (phase != null) { phase.Grid = phaseGrid.ToArray(); phase.Mask = phaseMask?.ToArray(); lv.Phases.Add(phase); } }
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                // Maske satırı "#" ile başlayabilir: maske bölümünde yalnız # ve . içeren satır yorum değildir.
                if (section == 4 && line.Trim('#', '.').Length == 0) { (phase != null ? phaseMask : mask).Add(line); continue; }
                if (line.StartsWith("#")) continue;
                if (line == "phase:") { ClosePhase(); phase = new SwPhase(); phaseGrid = new List<string>(); phaseMask = null; section = 0; continue; }
                if (line == "mask:") { if (phase != null) phaseMask = new List<string>(); else mask = new List<string>(); section = 4; continue; }
                if (line == "grid:") { section = 1; continue; }
                if (line == "env:") { if (phase != null) throw new FormatException("env yalnız 1. aşamada"); env = new List<string>(); section = 2; continue; }
                if (line == "conveyor:") { if (phase != null) throw new FormatException("conveyor yalnız 1. aşamada"); conv = new List<string>(); section = 3; continue; }
                if (section == 1) { (phase != null ? phaseGrid : grid).Add(line); continue; }
                if (section == 2) { env.Add(line); continue; }
                if (section == 3) { conv.Add(line); continue; }
                if (section == 4) throw new FormatException("Maskede yalnız # ve . olur: " + line);
                if (phase != null)
                {
                    if (!line.StartsWith("goals=")) throw new FormatException("Aşamada yalnız goals= ve grid: olur: " + line);
                    phase.Goals.AddRange(ParseGoals(line.Substring(6)));
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0) throw new FormatException("Satır anlaşılmadı: " + line);
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "id": lv.Id = Int(v); break;
                    case "version": lv.Version = Int(v); break;
                    case "title": lv.Title = v; break;
                    case "theme": lv.Theme = v; break;
                    case "size":
                        var sz = v.Split('x');
                        if (sz.Length != 2) throw new FormatException("size: sütun x satır olmalı");
                        lv.Cols = Int(sz[0]); lv.Rows = Int(sz[1]);
                        break;
                    case "colors": lv.Colors = v; break;
                    case "moves": lv.Moves = Int(v); break;
                    case "seed": lv.Seed = Int(v); break;
                    case "stars":
                        var st = v.Split(',');
                        if (st.Length != 3) throw new FormatException("stars: üç eşik olmalı");
                        lv.Stars = new[] { Int(st[0]), Int(st[1]), Int(st[2]) };
                        break;
                    case "specials":
                        lv.Specials = SwSpecialSet.None;
                        foreach (var s in v.Split(','))
                        {
                            var n = s.Trim();
                            if (n == "none" || n.Length == 0) continue;
                            lv.Specials |= n switch
                            {
                                "rocket" => SwSpecialSet.Rocket,
                                "bomb" => SwSpecialSet.Bomb,
                                "prism" => SwSpecialSet.Prism,
                                "hunter" => SwSpecialSet.Hunter,
                                "lightning" => SwSpecialSet.Lightning,
                                "vortex" => SwSpecialSet.Vortex,
                                _ => throw new FormatException("Bilinmeyen özel güç: " + n),
                            };
                        }
                        break;
                    case "hp":
                        foreach (var h in v.Split(','))
                        {
                            var p = h.Split(':');
                            if (p.Length != 2) throw new FormatException("hp: ad:can olmalı");
                            int hp = Int(p[1]);
                            if (hp < 1 || hp > (p[0].Trim() == "wheel" ? 24 : 6)) throw new FormatException("hp 1–6 olmalı (çark 1–24)");
                            switch (p[0].Trim())
                            {
                                case "wood": lv.HpWood = hp; break;
                                case "steel": lv.HpSteel = hp; break;
                                case "ice": lv.HpIce = hp; break;
                                case "icecrate": lv.HpIceCrate = hp; break;
                                case "cage": lv.HpCage = hp; break;
                                case "chest": lv.HpChest = hp; break;
                                case "chain": lv.HpChain = hp; break;
                                case "barrel": lv.HpBarrel = hp; break;
                                case "energy": lv.HpEnergy = hp; break;
                                case "gear": lv.HpGear = hp; break;
                                case "wheel": lv.HpWheel = hp; break;
                                default: throw new FormatException("Bilinmeyen engel: " + p[0]);
                            }
                        }
                        break;
                    case "goals": lv.Goals.AddRange(ParseGoals(v)); break;
                    case "cap":
                        foreach (var h in v.Split(','))
                        {
                            var p = h.Split(':');
                            if (p.Length != 2) throw new FormatException("cap: malzeme:birim olmalı");
                            int n = Int(p[1]);
                            if (n < 1 || n > 99) throw new FormatException("cap 1–99 olmalı");
                            switch (p[0].Trim())
                            {
                                case "water": lv.CapWater = n; break;
                                case "sand": lv.CapSand = n; break;
                                case "lava": lv.CapLava = n; break;
                                default: throw new FormatException("Bilinmeyen malzeme: " + p[0]);
                            }
                        }
                        break;
                    case "rate":
                        foreach (var h in v.Split(','))
                        {
                            var q = h.Split(':');
                            if (q.Length != 2) throw new FormatException("rate: malzeme:birim olmalı");
                            int n = Int(q[1]);
                            if (n < 1 || n > 99) throw new FormatException("rate 1–99 olmalı");
                            switch (q[0].Trim())
                            {
                                case "water": lv.RateWater = n; break;
                                case "sand": lv.RateSand = n; break;
                                case "lava": lv.RateLava = n; break;
                                default: throw new FormatException("Bilinmeyen malzeme: " + q[0]);
                            }
                        }
                        break;
                    case "exits":
                        foreach (var pr in v.Split(';')) lv.Exits.Add(Pos(pr));
                        break;
                    case "energy": lv.EnergyColors = v; break;
                    case "energyopens": lv.EnergyOpens = (byte)Int(v); break;
                    case "tanks":
                        // tanks=cmin-cmax/kapasite/hedef/taşbaşı/kapıR.kapıC;... (01e: 0-3/100/80/5/3.1;4-7/100/80/5/3.6)
                        foreach (var tk in v.Split(';'))
                        {
                            var f = tk.Split('/');
                            if (f.Length != 5 && f.Length != 6) throw new FormatException("tanks: cmin-cmax/kap/hedef/taş/r.c[/tahliyeSütunu] olmalı");
                            var cr = f[0].Split('-'); var gp = f[4].Split('.');
                            lv.Tanks.Add(new SwTank { ColMin = Int(cr[0]), ColMax = Int(cr[1]), Capacity = Int(f[1]), Target = Int(f[2]), PerStone = Int(f[3]), Gate = new SwPos(Int(gp[0]), Int(gp[1])), DrainCol = f.Length > 5 ? Int(f[5]) : -1 });
                        }
                        break;
                    case "pipe":
                    {
                        // pipe=T1,B6[,ccw]: kaynak ve tahliye yeri (kenar harfi + sıra), varsayılan saat yönü.
                        var f = v.Split(',');
                        if (f.Length < 2) throw new FormatException("pipe: kaynak,tahliye[,ccw] olmalı (ör. T1,B6)");
                        lv.Pipe ??= new SwPipe();
                        (lv.Pipe.SrcSide, lv.Pipe.SrcIdx) = Spot(f[0]);
                        (lv.Pipe.OutSide, lv.Pipe.OutIdx) = Spot(f[1]);
                        lv.Pipe.Ccw = f.Length > 2 && f[2].Trim() == "ccw";
                        break;
                    }
                    case "taps":
                        // taps=T4,R3:2,B9 — kenar vanaları (isteğe bağlı :can).
                        lv.Pipe ??= new SwPipe();
                        foreach (var tp in v.Split(','))
                        {
                            var hp = tp.Split(':');
                            var (sd, ix) = Spot(hp[0]);
                            lv.Pipe.Taps.Add(new SwTap { Side = sd, Idx = ix, Hp = hp.Length > 1 ? Int(hp[1]) : 1 });
                        }
                        break;
                    case "caps": foreach (var n in v.Split(',')) lv.SourceCaps.Add(Int(n)); break;
                    case "portals":
                        foreach (var pr in v.Split(';'))
                        {
                            var ab = pr.Split('>');
                            if (ab.Length != 2) throw new FormatException("portals: r,c>r,c;... olmalı");
                            lv.Portals.Add((Pos(ab[0]), Pos(ab[1])));
                        }
                        break;
                    default: throw new FormatException("Bilinmeyen anahtar: " + k);
                }
            }
            ClosePhase();
            lv.Grid = grid.ToArray();
            lv.Env = env?.ToArray();
            lv.Conveyor = conv?.ToArray();
            lv.Mask = mask?.ToArray();
            Validate(lv);
            return lv;
        }

        private static SwPos Pos(string s)
        {
            var p = s.Split(',');
            if (p.Length != 2) throw new FormatException("Konum r,c olmalı: " + s);
            return new SwPos(Int(p[0]), Int(p[1]));
        }

        private static List<SwGoal> ParseGoals(string v)
        {
            var list = new List<SwGoal>();
            foreach (var g in v.Split(','))
            {
                var p = g.Split(':');
                if (p.Length != 2) throw new FormatException("goals: ad:adet olmalı");
                var name = p[0].Trim(); int cnt = Int(p[1]);
                var goal = new SwGoal { Target = cnt, Remaining = cnt };
                if (name.Length == 1 && "RWBPT".IndexOf(name[0]) >= 0) { goal.Kind = SwGoalKind.Color; goal.Color = name[0]; }
                else goal.Kind = name switch
                {
                    "wood" => SwGoalKind.Wood,
                    "steel" => SwGoalKind.Steel,
                    "ice" => SwGoalKind.Ice,
                    "icecrate" => SwGoalKind.IceCrate,
                    "cage" => SwGoalKind.Cage,
                    "chest" => SwGoalKind.Chest,
                    "water" => SwGoalKind.Water,
                    "sand" => SwGoalKind.Sand,
                    "chain" => SwGoalKind.Chain,
                    "barrel" => SwGoalKind.Barrel,
                    "door" => SwGoalKind.Door,
                    "energy" => SwGoalKind.Energy,
                    "tank" => SwGoalKind.Tank,
                    "gear" => SwGoalKind.Gear,
                    "rock" => SwGoalKind.Rock,
                    _ => throw new FormatException("Bilinmeyen hedef: " + name),
                };
                list.Add(goal);
            }
            return list;
        }
        private static (char, int) Spot(string t)
        {
            t = t.Trim();
            if (t.Length < 2 || "TRBL".IndexOf(t[0]) < 0) throw new FormatException("boru yeri T/R/B/L + sıra olmalı: " + t);
            return (t[0], int.Parse(t.Substring(1), System.Globalization.CultureInfo.InvariantCulture));
        }


        private static int Int(string s) => int.Parse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);

        public static void Validate(SwLevel lv)
        {
            if (lv.Cols < 5 || lv.Cols > (lv.Mask != null ? 14 : 9) || lv.Rows < 5 || lv.Rows > (lv.Mask != null ? 14 : 11)) throw new FormatException($"Tahta boyutu geçersiz: {lv.Cols}x{lv.Rows}");
            if (lv.Moves <= 0) throw new FormatException("moves > 0 olmalı");
            if (lv.Goals.Count == 0 || lv.Goals.Count > 4) throw new FormatException("1–4 hedef olmalı");
            if (lv.Colors.Length < 3) throw new FormatException("En az 3 renk");
            foreach (var ch in lv.Colors) if ("RWBPT".IndexOf(ch) < 0) throw new FormatException("Bilinmeyen renk: " + ch);
            if (lv.Grid.Length != lv.Rows) throw new FormatException($"Izgara {lv.Grid.Length} satır; {lv.Rows} bekleniyordu");
            foreach (var row in lv.Grid)
            {
                if (row.Length != lv.Cols) throw new FormatException($"Izgara satırı {row.Length} sütun; {lv.Cols} bekleniyordu");
                foreach (var ch in row) if (GridChars.IndexOf(ch) < 0) throw new FormatException("Izgarada bilinmeyen işaret: " + ch);
            }
            foreach (var ph in lv.Phases)
            {
                if (ph.Goals.Count == 0 || ph.Goals.Count > 4) throw new FormatException("Aşama: 1–4 hedef olmalı");
                if (ph.Grid.Length != lv.Rows) throw new FormatException("Aşama ızgarası satır sayısı farklı");
                foreach (var row in ph.Grid)
                {
                    if (row.Length != lv.Cols) throw new FormatException("Aşama ızgarası sütun sayısı farklı");
                    foreach (var ch in row) if (GridChars.IndexOf(ch) < 0) throw new FormatException("Izgarada bilinmeyen işaret: " + ch);
                }
            }
            if (lv.Env != null)
            {
                if (lv.Env.Length != lv.Rows) throw new FormatException("env satır sayısı farklı");
                foreach (var row in lv.Env)
                {
                    if (row.Length != lv.Cols) throw new FormatException("env sütun sayısı farklı");
                    foreach (var ch in row) if (".=wslohx".IndexOf(ch) < 0) throw new FormatException("env: bilinmeyen işaret " + ch);
                }
            }
            ValidatePortals(lv);
            ValidateConveyor(lv);
            ValidateKeys(lv);
            ValidateMask(lv);
            CheckCages(lv.Grid, lv);
            foreach (var ph in lv.Phases) CheckCages(ph.Grid, lv);
            if (!(lv.Stars[0] <= lv.Stars[1] && lv.Stars[1] <= lv.Stars[2])) throw new FormatException("stars artan olmalı");
        }

        /// <summary>Tema adları (arka plan ve çerçeve seti; Level Art paketleri).</summary>
        public static readonly string[] Themes = { "forest", "cosmic", "waterfall", "temple", "ice", "lava", "desert", "reservoir", "keytower", "treasure", "factory", "icecave", "powerplant", "mine", "islands", "watermill", "hourglass", "dam", "ruins", "crystalarc", "volcano", "portal" };

        /// <summary>
        /// Level Art maskesi (2026-12-12): satır/sütun sayısı tahtayla aynı, yalnız '#' ve '.'; boşlukta ızgara '.', çevre ve
        /// konveyör yok, portal ve çıkış yok. Aşama maskesi de aynı kurallarla kendi ızgarasına göre denetlenir.
        /// </summary>
        /// <summary>
        /// Boşlukta durabilen mekanizmalar (Level Art, 2026-12-12): q/Q dişli (aynı numara tek gövde), n enerji hücresi, g kafes,
        /// m/M vana (boşluktaki boru/şelale üstünde).
        /// Kenarındaki ada eşleşmeleri ve boşluğu geçen roket bunlara ulaşır; taş, dolum ve yer çekimi yoktur. Kanal katmanı
        /// (env) boşlukta görünür boru/şelale/hazne olarak akar.
        /// </summary>
        public const string VoidMechs = "qQngmM";

        public static void ValidateMask(SwLevel lv)
        {
            if (lv.Theme.Length > 0 && Array.IndexOf(Themes, lv.Theme) < 0) throw new FormatException("Bilinmeyen tema: " + lv.Theme);
            void Check(string[] mask, string[] grid, string where)
            {
                if (mask == null) return;
                if (mask.Length != lv.Rows) throw new FormatException(where + "maske satır sayısı farklı");
                int active = 0;
                for (int r = 0; r < lv.Rows; r++)
                {
                    if (mask[r].Length != lv.Cols) throw new FormatException(where + "maske sütun sayısı farklı");
                    for (int c = 0; c < lv.Cols; c++)
                    {
                        char m = mask[r][c];
                        if (m != '#' && m != '.') throw new FormatException(where + "maskede bilinmeyen işaret: " + m);
                        if (m == '#') { active++; continue; }
                        if (grid[r][c] != '.' && VoidMechs.IndexOf(grid[r][c]) < 0) throw new FormatException($"{where}boşluk ({r},{c}) ızgarada '.' ya da boşluk mekanizması olmalı");
                    }
                }
                if (active < 9) throw new FormatException(where + "maskede en az 9 oynanabilir hücre olmalı");
            }
            Check(lv.Mask, lv.Grid, "");
            for (int i = 0; i < lv.Phases.Count; i++) Check(lv.Phases[i].Mask, lv.Phases[i].Grid, $"Aşama {i + 2}: ");
            if (lv.Mask == null) return;
            bool Void(int r, int c) => lv.Mask[r][c] == '.';
            for (int r = 0; r < lv.Rows; r++)
                for (int c = 0; c < lv.Cols; c++)
                {
                    if (!Void(r, c)) continue;
                    if (lv.Conveyor != null && lv.Conveyor[r][c] != '.') throw new FormatException($"Boşluk ({r},{c}) üstünde konveyör olamaz");
                }
            foreach (var (en, ex) in lv.Portals)
                if (Void(en.R, en.C) || Void(ex.R, ex.C)) throw new FormatException("Portal boşlukta olamaz");
            foreach (var x in lv.Exits)
                if (Void(x.R, x.C)) throw new FormatException("Anahtar çıkışı boşlukta olamaz");
        }

        /// <summary>Kafes 'g' hücreleri tam 2×2 bloklar oluşturmalı.</summary>
        private static void CheckCages(string[] grid, SwLevel lv)
        {
            var used = new bool[lv.Rows, lv.Cols];
            for (int r = 0; r < lv.Rows; r++)
                for (int c = 0; c < lv.Cols; c++)
                {
                    if (grid[r][c] == 'G' && !used[r, c])
                    {
                        // Level Art: dikdörtgen kapı/kafes (1×2 kapı, 3×3 kafes …): en az iki hücre, tam dikdörtgen
                        int h = 1, w = 1;
                        while (r + h < lv.Rows && grid[r + h][c] == 'G') h++;
                        while (c + w < lv.Cols && grid[r][c + w] == 'G') w++;
                        if (h * w < 2) throw new FormatException($"Kapı ({r},{c}) tek hücre");
                        for (int y = r; y < r + h; y++)
                            for (int x = c; x < c + w; x++)
                            {
                                if (grid[y][x] != 'G' || used[y, x]) throw new FormatException($"Kapı ({r},{c}) dikdörtgen değil");
                                used[y, x] = true;
                            }
                        continue;
                    }
                    if (grid[r][c] != 'g' || used[r, c]) continue;
                    if (r + 1 >= lv.Rows || c + 1 >= lv.Cols || grid[r][c + 1] != 'g' || grid[r + 1][c] != 'g' || grid[r + 1][c + 1] != 'g' || used[r, c + 1])
                        throw new FormatException($"Kafes ({r},{c}) 2×2 blok değil");
                    used[r, c] = used[r, c + 1] = used[r + 1, c] = used[r + 1, c + 1] = true;
                }
        }

        private const string Blockers = "kKscjgGizvdDnqQmM";

        /// <summary>Konveyör (04_PHYSICS): her yön hücresi tahtada bir konveyör hücresine gider, her hücrenin tek girişi vardır
        /// (eşzamanlı kapalı döngü); konveyör üstünde sabit engel ya da örtü olmaz.</summary>
        public static void ValidateConveyor(SwLevel lv)
        {
            if (lv.Conveyor == null) return;
            if (lv.Conveyor.Length != lv.Rows) throw new FormatException("conveyor satır sayısı farklı");
            var inDeg = new int[lv.Rows, lv.Cols];
            for (int r = 0; r < lv.Rows; r++)
            {
                if (lv.Conveyor[r].Length != lv.Cols) throw new FormatException("conveyor sütun sayısı farklı");
                for (int c = 0; c < lv.Cols; c++)
                {
                    char ch = lv.Conveyor[r][c];
                    if (ch == '.') continue;
                    if ("<>^v".IndexOf(ch) < 0) throw new FormatException("conveyor: bilinmeyen işaret " + ch);
                    if (Blockers.IndexOf(lv.Grid[r][c]) >= 0) throw new FormatException($"Konveyör ({r},{c}) engel/örtü üstünde");
                    var to = ConveyorNext(r, c, ch);
                    if (to.R < 0 || to.R >= lv.Rows || to.C < 0 || to.C >= lv.Cols || lv.Conveyor[to.R][to.C] == '.')
                        throw new FormatException($"Konveyör ({r},{c}) döngü dışına çıkıyor");
                    inDeg[to.R, to.C]++;
                }
            }
            for (int r = 0; r < lv.Rows; r++)
                for (int c = 0; c < lv.Cols; c++)
                    if (lv.Conveyor[r][c] != '.' && inDeg[r, c] != 1) throw new FormatException($"Konveyör ({r},{c}) kapalı döngü değil");
        }

        public static SwPos ConveyorNext(int r, int c, char ch) => ch switch
        {
            '<' => new SwPos(r, c - 1), '>' => new SwPos(r, c + 1), '^' => new SwPos(r - 1, c), _ => new SwPos(r + 1, c),
        };

        /// <summary>Anahtar/kapı: her kapı numarasının bir anahtarı olmalı; anahtar varsa çıkış tanımlı olmalı.</summary>
        public static void ValidateKeys(SwLevel lv)
        {
            void Check(string[] grid)
            {
                string all = string.Concat(grid);
                bool k1 = all.IndexOf('y') >= 0, k2 = all.IndexOf('Y') >= 0, g1 = all.IndexOf('q') >= 0, g2 = all.IndexOf('Q') >= 0;
                if (lv.EnergyOpens == 1) g1 = true; else if (lv.EnergyOpens == 2) g2 = true; // Level Art E01: enerji jeneratörü açar
                if (all.IndexOf('d') >= 0 && !k1 && !g1) throw new FormatException("Kapı 1 (d) için anahtar (y) ya da dişli (q) yok");
                if (all.IndexOf('D') >= 0 && !k2 && !g2) throw new FormatException("Kapı 2 (D) için anahtar (Y) ya da dişli (Q) yok");
                if (all.IndexOf('m') >= 0 && !g1) throw new FormatException("Vana 1 (m) için dişli (q) yok");
                if (all.IndexOf('M') >= 0 && !g2) throw new FormatException("Vana 2 (M) için dişli (Q) yok");
                if ((k1 || k2) && lv.Exits.Count == 0) throw new FormatException("Anahtar var ama exits= yok");
            }
            Check(lv.Grid);
            foreach (var ph in lv.Phases) Check(ph.Grid);
            foreach (var p in lv.Exits)
                if (p.R < 0 || p.R >= lv.Rows || p.C < 0 || p.C >= lv.Cols || Blockers.IndexOf(lv.Grid[p.R][p.C]) >= 0) throw new FormatException("Çıkış geçersiz: " + p);
        }

        /// <summary>
        /// Portal: giriş ve çıkış tahtada, engel değil, her hücre tek kez. Döngü yasak (04_PHYSICS): i çıkışının altındaki bölmede
        /// j girişi varsa i → j kenarı; yönlü grafikte çevrim varsa bölüm reddedilir.
        /// </summary>
        public static void ValidatePortals(SwLevel lv)
        {
            var seen = new HashSet<SwPos>();
            foreach (var (en, ex) in lv.Portals)
                foreach (var p in new[] { en, ex })
                {
                    if (p.R < 0 || p.R >= lv.Rows || p.C < 0 || p.C >= lv.Cols) throw new FormatException("Portal tahta dışında: " + p);
                    if (Blockers.IndexOf(lv.Grid[p.R][p.C]) >= 0) throw new FormatException("Portal engel hücresinde: " + p);
                    if (!seen.Add(p)) throw new FormatException("Portal hücresi tekrar kullanılmış: " + p);
                }
            int n = lv.Portals.Count;
            var adj = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                adj[i] = new List<int>();
                var ex = lv.Portals[i].Exit;
                for (int j = 0; j < n; j++)
                {
                    var en = lv.Portals[j].Entry;
                    if (en.C != ex.C || en.R < ex.R) continue;
                    bool open = true;
                    for (int r = ex.R; r <= en.R; r++) if (Blockers.IndexOf(lv.Grid[r][ex.C]) >= 0) { open = false; break; }
                    if (open) adj[i].Add(j);
                }
            }
            var state = new int[n]; // 0 bakılmadı, 1 yolda, 2 bitti
            bool Cycle(int v)
            {
                state[v] = 1;
                foreach (var u in adj[v]) { if (state[u] == 1 || (state[u] == 0 && Cycle(u))) return true; }
                state[v] = 2;
                return false;
            }
            for (int i = 0; i < n; i++) if (state[i] == 0 && Cycle(i)) throw new FormatException("Portal döngüsü: bölüm reddedildi");
        }
    }
}
