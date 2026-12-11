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
        public const string GridChars = ".RWBPTikscjg>^*@%";

        public static SwLevel Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new FormatException("Boş bölüm dosyası.");
            var lv = new SwLevel();
            var grid = new List<string>();
            bool inGrid = false;
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                if (inGrid) { grid.Add(line); continue; }
                if (line == "grid:") { inGrid = true; continue; }
                int eq = line.IndexOf('=');
                if (eq <= 0) throw new FormatException("Satır anlaşılmadı: " + line);
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "id": lv.Id = Int(v); break;
                    case "version": lv.Version = Int(v); break;
                    case "title": lv.Title = v; break;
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
                            if (hp < 1 || hp > 6) throw new FormatException("hp 1–6 olmalı");
                            switch (p[0].Trim())
                            {
                                case "wood": lv.HpWood = hp; break;
                                case "steel": lv.HpSteel = hp; break;
                                case "ice": lv.HpIce = hp; break;
                                case "icecrate": lv.HpIceCrate = hp; break;
                                case "cage": lv.HpCage = hp; break;
                                case "chest": lv.HpChest = hp; break;
                                default: throw new FormatException("Bilinmeyen engel: " + p[0]);
                            }
                        }
                        break;
                    case "goals":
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
                                _ => throw new FormatException("Bilinmeyen hedef: " + name),
                            };
                            lv.Goals.Add(goal);
                        }
                        break;
                    default: throw new FormatException("Bilinmeyen anahtar: " + k);
                }
            }
            lv.Grid = grid.ToArray();
            Validate(lv);
            return lv;
        }

        private static int Int(string s) => int.Parse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);

        public static void Validate(SwLevel lv)
        {
            if (lv.Cols < 5 || lv.Cols > 9 || lv.Rows < 5 || lv.Rows > 11) throw new FormatException($"Tahta boyutu geçersiz: {lv.Cols}x{lv.Rows}");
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
            // Kafes 'g' hücreleri tam 2×2 bloklar oluşturmalı.
            var used = new bool[lv.Rows, lv.Cols];
            for (int r = 0; r < lv.Rows; r++)
                for (int c = 0; c < lv.Cols; c++)
                {
                    if (lv.Grid[r][c] != 'g' || used[r, c]) continue;
                    if (r + 1 >= lv.Rows || c + 1 >= lv.Cols || lv.Grid[r][c + 1] != 'g' || lv.Grid[r + 1][c] != 'g' || lv.Grid[r + 1][c + 1] != 'g' || used[r, c + 1])
                        throw new FormatException($"Kafes ({r},{c}) 2×2 blok değil");
                    used[r, c] = used[r, c + 1] = used[r + 1, c] = used[r + 1, c + 1] = true;
                }
            if (!(lv.Stars[0] <= lv.Stars[1] && lv.Stars[1] <= lv.Stars[2])) throw new FormatException("stars artan olmalı");
        }
    }
}
