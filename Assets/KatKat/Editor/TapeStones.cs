using System.Collections.Generic;
using System.IO;
using System.Text;
using KatKat.Levels;
using KatKat.UI;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// A3.1 taş yerleştirme (Claude müfredatı). Plan dosyası Logs/tas_plani.csv: "bolum;tas1,tas2,...;ipucu" — tas = "aqua:pet",
    /// "emerald:free" ... Taşlar bölümün kayıtlı en kısa çözüm yolunda yeterli darbe alacak hücrelere konur (canlılı taş canlı hücresine,
    /// bağımsız taş boş/örtülü bir hücreye). Taş yalnız kısıt eklediği için en kısa yol uzunluğu değişmez; yol kurallarla baştan oynatılıp
    /// kazanma doğrulanır, sonra "stones" (ve varsa ipucu) Levels.json satırına yazılır.
    /// Çalıştırma: -executeMethod KatKat.EditorTools.TapeStones.RunBatch [KATKAT_STONES_WRITE=1]
    /// </summary>
    public static class TapeStones
    {
        private static readonly int[] Hp = { 1, 2, 3, 4 };

        public static void RunBatch()
        {
            bool write = System.Environment.GetEnvironmentVariable("KATKAT_STONES_WRITE") == "1";
            var plan = File.ReadAllLines("Logs/tas_plani.csv");
            var levels = TapeStage.Levels;
            var outStones = new Dictionary<int, string>();
            var tips = new Dictionary<int, string>();
            var log = new StringBuilder("bolum,taslar,ilk_darbe,durum\n");
            foreach (var raw in plan)
            {
                if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("#")) continue;
                var p = raw.Split(';');
                int id = int.Parse(p[0]);
                var lv = levels[id - 1];
                lv.Stones.Clear();
                var want = new List<(string kind, bool pet)>();
                foreach (var w in p[1].Split(',')) { var q = w.Split(':'); want.Add((q[0], q.Length > 1 && q[1] == "pet")); }
                string json = Place(lv, want, out int first, out string why);
                log.Append($"{id},{p[1].Replace(',', '+')},{first},{why}\n");
                if (json != null) { outStones[id] = json; if (p.Length > 2 && p[2].Length > 0) tips[id] = p[2]; }
                Debug.Log($"[TapeStones] L{id}: {why}");
            }
            File.WriteAllText("Logs/tas_yerlesim.csv", log.ToString(), new UTF8Encoding(false));
            if (write) Write(outStones, tips);
        }

        /// <summary>Kayıtlı yol boyunca her adımda sökülen bantlar ve özel mi (patlamada tetiklenen özel bant).</summary>
        private static List<List<(int t, bool sp)>> Steps(TapeLevel lv)
        {
            var st = TapeRules.NewGame(lv);
            var r = new List<List<(int, bool)>>();
            foreach (var id in lv.Solution)
            {
                var step = new List<(int, bool)>();
                if (id.StartsWith("ZIP:")) { TapeRules.Unzip(lv, st, lv.Zippers.FindIndex(z => z.Id == id.Substring(4))); r.Add(step); continue; }
                if (id.StartsWith("SPOOL:")) { TapeRules.Wind(lv, st, lv.Spools.FindIndex(z => z.Id == id.Substring(6))); r.Add(step); continue; }
                var turn = TapeRules.Tap(lv, st, TapeRules.IndexOf(lv, id), id.EndsWith("<"));
                if (turn == null) return null;
                foreach (int t in turn.Peeled) step.Add((t, turn.Blast && turn.Triggered.Contains(t)));
                r.Add(step);
            }
            return r;
        }

        private static int HpOf(string kind) => kind switch { "emerald" => 2, "sapphire" => 3, "pink" => 4, _ => 1 };

        /// <summary>Hücre yol boyunca kaç darbe alır; ilk darbe ve HP'nin bittiği adım.</summary>
        private static (int hits, int first, int breakAt) Hits(TapeLevel lv, List<List<(int t, bool sp)>> steps, TCell c, int hp)
        {
            int hits = 0, first = -1, brk = -1, left = hp;
            for (int k = 0; k < steps.Count; k++)
                foreach (var (t, sp) in steps[k])
                {
                    if (!TapeRules.Touches(lv.Tapes[t], c)) continue;
                    hits++;
                    if (first < 0) first = k;
                    left = sp ? 0 : left - 1;
                    if (left <= 0 && brk < 0) brk = k;
                }
            return (hits, first, brk);
        }

        private static string Place(TapeLevel lv, List<(string kind, bool pet)> want, out int first, out string why)
        {
            first = -1;
            var steps = Steps(lv);
            if (steps == null) { why = "çözüm geçersiz"; return null; }
            var used = new HashSet<TCell>();
            var stones = new List<TapeStone>();
            int si = 0;
            // Zor taşlar önce (darbe isteği yüksek olan hücre seçeneği daha az).
            var order = new List<(string kind, bool pet)>(want);
            order.Sort((a, b) => HpOf(b.kind).CompareTo(HpOf(a.kind)));
            foreach (var (kind, pet) in order)
            {
                int hp = HpOf(kind);
                TCell best = new TCell(-1, -1); float bs = float.MinValue; int bAnimal = -1; int bFirst = -1;
                var cands = new List<(TCell c, int a)>();
                if (pet) { for (int a = 0; a < lv.Animals.Count; a++) cands.Add((lv.Animals[a], a)); }
                else
                    for (int x = 0; x < lv.Cols; x++)
                        for (int y = 0; y < lv.Rows; y++)
                        {
                            var c = new TCell(x, y);
                            if (lv.CellOn(c) && !lv.Animals.Contains(c)) cands.Add((c, -1));
                        }
                foreach (var (c, a) in cands)
                {
                    if (used.Contains(c)) continue;
                    var (hits, f, brk) = Hits(lv, steps, c, hp);
                    if (brk < 0) continue;
                    // Komşu taşlar yan yana yığılmasın; ilk darbe erken (öğretim), kırılma yolun ortasında, fazladan darbe az.
                    bool near = false; foreach (var u in used) if (System.Math.Abs(u.x - c.x) + System.Math.Abs(u.y - c.y) <= 1) near = true;
                    float sc = -f * 1.5f - (hits - hp) * 0.6f - (near ? 6f : 0f) - System.Math.Abs(brk - steps.Count * 0.55f) * 0.4f + ((c.x * 7 + c.y * 3 + si) % 5) * 0.05f;
                    if (sc > bs) { bs = sc; best = c; bAnimal = a; bFirst = f; }
                }
                if (best.x < 0) { why = kind + (pet ? " canlılı" : " bağımsız") + " taşa yeterli darbe yok"; return null; }
                used.Add(best);
                stones.Add(new TapeStone { Id = "s" + (si++ + 1), Kind = kind, Cell = best, Animal = bAnimal, Required = true });
                if (first < 0 || bFirst < first) first = bFirst;
            }
            lv.Stones.Clear(); lv.Stones.AddRange(stones);
            // Doğrulama: yol kurallarla kazanmalı.
            var st = TapeRules.NewGame(lv);
            foreach (var id in lv.Solution)
            {
                if (id.StartsWith("ZIP:")) { TapeRules.Unzip(lv, st, lv.Zippers.FindIndex(z => z.Id == id.Substring(4))); continue; }
                if (id.StartsWith("SPOOL:")) { TapeRules.Wind(lv, st, lv.Spools.FindIndex(z => z.Id == id.Substring(6))); continue; }
                if (TapeRules.Tap(lv, st, TapeRules.IndexOf(lv, id), id.EndsWith("<")) == null) { why = "yol taşla bozuldu"; lv.Stones.Clear(); return null; }
            }
            if (!TapeRules.Won(lv, st)) { why = "yol sonunda kazanılmıyor"; lv.Stones.Clear(); return null; }
            var sb = new StringBuilder("\"stones\":[");
            for (int i = 0; i < stones.Count; i++)
            {
                var s = stones[i];
                if (i > 0) sb.Append(',');
                sb.Append($"{{\"id\":\"{s.Id}\",\"x\":{s.Cell.x},\"y\":{s.Cell.y},\"kind\":\"{s.Kind}\",\"animalIndex\":{(s.Animal >= 0 ? s.Animal.ToString() : "null")},\"required\":true}}");
            }
            sb.Append(']');
            why = "tamam";
            return sb.ToString();
        }

        private static void Write(Dictionary<int, string> stones, Dictionary<int, string> tips)
        {
            const string path = "Assets/KatKat/Resources/Tape/Levels.json";
            var lines = File.ReadAllLines(path);
            var rxS = new System.Text.RegularExpressions.Regex(",\"stones\":\\[[^\\]]*\\]");
            var rxT = new System.Text.RegularExpressions.Regex("\"tip\":\"[^\"]*\"");
            for (int i = 0; i < lines.Length; i++)
            {
                var m = System.Text.RegularExpressions.Regex.Match(lines[i], "^\\{\"id\":(\\d+),");
                if (!m.Success) continue;
                int id = int.Parse(m.Groups[1].Value);
                if (!stones.TryGetValue(id, out var js)) continue;
                string ln = rxS.Replace(lines[i], "");
                int end = ln.LastIndexOf('}');
                ln = ln.Substring(0, end) + "," + js + ln.Substring(end);
                if (tips.TryGetValue(id, out var tip))
                {
                    var tj = "\"tip\":\"" + tip + "\"";
                    ln = rxT.IsMatch(ln) ? rxT.Replace(ln, tj, 1) : ln.Substring(0, ln.LastIndexOf('}')) + "," + tj + ln.Substring(ln.LastIndexOf('}'));
                }
                lines[i] = ln;
            }
            File.WriteAllText(path, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
            AssetDatabase.Refresh();
            Debug.Log($"[TapeStones] Levels.json: {stones.Count} bölüm taşlı");
        }
    }
}
