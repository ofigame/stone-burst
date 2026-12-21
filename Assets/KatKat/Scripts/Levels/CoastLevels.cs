using System;
using System.Collections.Generic;

namespace KatKat.Levels
{
    /// <summary>
    /// Home Tide 3.2 bölümleri (ChatGPT HomeTide_32_Unity paketi, Levels.json). Koordinatlar 1 tabanlı (satır, sütun), sol üst köken.
    /// Metin, Resources/Coast/Levels.json'dan okunur; ayrıştırma motor dışında test edilebilsin diye burada.
    /// </summary>
    public static class CoastLevels
    {
        public static List<CoastLevel> Parse(string json)
        {
            var root = (Dictionary<string, object>)MiniJson.Parse(json);
            var list = new List<CoastLevel>();
            foreach (var o in (List<object>)root["levels"])
            {
                var d = (Dictionary<string, object>)o;
                int cols = I(d["cols"]);
                var lv = new CoastLevel
                {
                    Number = I(d["id"]),
                    Id = "L" + I(d["id"]).ToString("00"),
                    Name = (string)d["title"],
                    Moves = I(d["moves"]),
                    Rows = Strs(d["cells"]),
                    Layers = d.TryGetValue("layers", out var ly) ? Strs(ly) : null,
                    Floor = d.TryGetValue("floor", out var fl) ? Strs(fl) : null,
                    Mechanism = d.TryGetValue("mechanism", out var me) ? me as string : null,
                    BoardX = d.TryGetValue("boardX", out var bx) ? (float)(double)bx : 40,
                    BoardY = d.TryGetValue("boardY", out var by) ? (float)(double)by : 739,
                    Pitch = d.TryGetValue("pitch", out var pi) ? (float)(double)pi : 100,
                    Seed = I(d["id"]) * 7919 + 13,
                };
                var colors = "";
                foreach (var c in (List<object>)d["activeColors"]) colors += (string)c;
                lv.Colors = colors;
                var spawns = new List<int>();
                foreach (var e in (List<object>)d["entries"])
                {
                    var ed = (Dictionary<string, object>)e;
                    spawns.Add((I(ed["row"]) - 1) * cols + I(ed["col"]) - 1);
                }
                lv.Spawns = spawns.ToArray();
                var goals = new List<CoastGoal>();
                foreach (var g in (List<object>)d["goals"])
                {
                    var gd = (Dictionary<string, object>)g;
                    goals.Add(new CoastGoal((string)gd["type"], I(gd["count"])));
                }
                lv.Goals = goals.ToArray();
                var pups = new List<CoastPup>();
                if (d.TryGetValue("rescues", out var rs))
                    foreach (var r in (List<object>)rs)
                    {
                        var rd = (Dictionary<string, object>)r;
                        pups.Add(new CoastPup
                        {
                            Goal = (string)rd["goal"], At = I(rd["at"]), Column = I(rd["col"]) - 1,
                            CenterX = (float)(double)rd["centerX"], CenterY = (float)(double)rd["centerY"],
                        });
                    }
                lv.Pups = pups.ToArray();
                list.Add(lv);
            }
            return list;
        }

        private static int I(object o) => (int)Math.Round((double)o);

        private static string[] Strs(object o)
        {
            var l = (List<object>)o;
            var a = new string[l.Count];
            for (int k = 0; k < a.Length; k++) a[k] = (string)l[k];
            return a;
        }
    }
}
