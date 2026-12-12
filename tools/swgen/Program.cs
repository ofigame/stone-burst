using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using KatKat.Core.Swipe;

/// <summary>
/// A7 (17_ACCEPTANCE): katalog → üretici → benzerlik denetimi → bot ölçümü → bölüm dosyaları ve seed raporu.
/// Kullanım: dotnet run -c Release -- [ilk=31] [son=1000] [ölçüm tohumu=100]
/// Çıktı: Assets/KatKat/Resources/SwipeLevels/level_NNN.txt ve tools/swgen/a7_seed_report.csv
/// </summary>
static class Program
{
    static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
    static string LevelDir => Path.Combine(Root, "Assets/KatKat/Resources/SwipeLevels");

    static int Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "fix") return Fix(a.Skip(1).Select(int.Parse).ToList());
        if (a.Length > 0 && a[0] == "merge") { Merge(); return 0; }
        if (a.Length > 0 && a[0] == "measure") return MeasureFile(a.Skip(1).ToArray());
        if (a.Length > 0 && a[0] == "trace") return Trace(a.Skip(1).ToArray());
        int from = a.Length > 0 ? int.Parse(a[0]) : 31, to = a.Length > 1 ? int.Parse(a[1]) : 1000, n = a.Length > 2 ? int.Parse(a[2]) : 100;
        var catalog = SwGenerator.ParseCatalog(File.ReadAllText(Path.Combine(Root, "StoneBurst_Master_V2/levels/catalog.json"))).ToDictionary(x => x.Id);
        var ids = Enumerable.Range(from, to - from + 1).Where(catalog.ContainsKey).ToList();
        var sw = System.Diagnostics.Stopwatch.StartNew();

        // 1) Aday üretimi ve ayar (paralel): bölüm başına en çok 2 kabul edilebilir aday (24 tohumla ayar), en çok 12 varyant.
        var cands = new ConcurrentDictionary<int, List<SwCandidate>>();
        var rejects = new ConcurrentDictionary<int, List<string>>();
        Parallel.ForEach(ids, id =>
        {
            var ok = new List<SwCandidate>(); var why = new List<string>();
            for (int v = 0; v < 12 && ok.Count < 2; v++)
            {
                var c = SwGenerator.Build(catalog[id], v);
                SwGenerator.Tune(c, 24);
                if (c.Reject == null) ok.Add(c); else why.Add($"v{v}: {c.Reject}");
            }
            cands[id] = ok; rejects[id] = why;
        });
        Console.WriteLine($"Adaylar: {sw.Elapsed.TotalSeconds:0}s");

        // 2) Benzerlik (sıralı): son 10 bölümle aynı boyut+hedef+maske birleşimi yasak.
        var chosen = new Dictionary<int, SwCandidate>();
        var history = new List<(int id, SwCandidate sig)>();
        for (int k = Math.Max(1, from - 10); k < from; k++)
        {
            var p = Path.Combine(LevelDir, $"level_{k:000}.txt");
            if (File.Exists(p)) history.Add((k, SwGenerator.Signature(SwLevelParser.Parse(File.ReadAllText(p)))));
        }
        var maxJac = new Dictionary<int, float>();
        var failed = new List<int>();
        foreach (var id in ids)
        {
            var recent = history.Where(h => h.id >= id - 10).ToList();
            SwCandidate pick = null; float best = 0f;
            foreach (var c in cands[id])
            {
                float worst = 0f; bool clash = false;
                foreach (var h in recent) { if (SwGenerator.TooSimilar(c, h.sig, out float j)) clash = true; if (c.Size == h.sig.Size) worst = Math.Max(worst, j); }
                if (!clash) { pick = c; best = worst; break; }
                rejects[id].Add($"v{c.Variant}: benzerlik");
            }
            if (pick == null) { failed.Add(id); Console.WriteLine($"{id}: UYGUN ADAY YOK | " + string.Join(" | ", rejects[id].Take(6))); continue; }
            chosen[id] = pick; maxJac[id] = best;
            history.Add((id, pick));
        }
        Console.WriteLine($"Seçim: {chosen.Count}/{ids.Count}, {sw.Elapsed.TotalSeconds:0}s");

        // 3) Son ölçüm (paralel): üç bot × n tohum; açgözlü hedefin 6 puan altındaysa hamle +1 (en çok 4).
        var rows = new ConcurrentDictionary<int, string>();
        Parallel.ForEach(chosen.Keys, id =>
        {
            var c = chosen[id];
            int moves = c.Moves;
            float target = SwGenerator.GreedyTarget(c.Entry);
            (float g, float cb, float r, List<int> used, List<int> scores) m = default;
            for (int t = 0; t < 5; t++)
            {
                var lv = SwLevelParser.Parse(c.Text); lv.Moves = moves;
                m = Measure(lv, n);
                if (m.g >= target - 0.06f) break;
                moves++;
            }
            var stars = SwGenerator.StarsFrom(m.scores);
            string text = SwGenerator.Finalize(c.Text, moves, stars);
            SwLevelParser.Parse(text); // son doğrulama
            File.WriteAllText(Path.Combine(LevelDir, $"level_{id:000}.txt"), text);
            m.used.Sort();
            int P(float q) => m.used.Count == 0 ? 0 : m.used[Math.Min(m.used.Count - 1, (int)(q * m.used.Count))];
            var lv2 = SwLevelParser.Parse(text);
            string goals = string.Join(" ", lv2.Goals.Select(x => (x.IsColor ? x.Color.ToString() : x.Kind.ToString().ToLowerInvariant()) + ":" + x.Target));
            string flags = (m.g < 0.85f ? "açgözlü<85 " : "") + (m.r > SwGenerator.RandomCap(c.Entry) ? "rastgele yüksek " : "");
            rows[id] = string.Join(";", id, c.Entry.Seed, c.Variant, c.Entry.Theme, c.Entry.Focus, c.Entry.Pattern, c.Entry.Pace, c.Size, lv2.Colors.Length,
                goals, lv2.Phases.Count + 1, moves, c.Entry.MovesCandidate, Pct(m.g), Pct(m.cb), Pct(m.r), P(0.5f), P(0.9f),
                $"{stars[0]}/{stars[1]}/{stars[2]}", maxJac[id].ToString("0.00"), c.Recipe.Replace(';', ','), flags.Trim());
        });

        var csv = new StringBuilder("bölüm;seed;varyant;tema;odak;desen;tempo;boyut;renk;hedefler;aşama;hamle;katalog_hamle;açgözlü_%;birleşim_%;rastgele_%;hamle_p50;hamle_p90;yıldız;max_jaccard_10;tarif;uyarı\n");
        foreach (var id in rows.Keys.OrderBy(x => x)) csv.Append(rows[id]).Append('\n');
        string report = Path.Combine(Root, "tools/swgen", from == 31 && to == 1000 ? "a7_seed_report.csv" : $"a7_seed_report_{from}_{to}.csv");
        File.WriteAllText(report, csv.ToString(), new UTF8Encoding(true));
        Console.WriteLine($"Yazıldı: {rows.Count} bölüm, başarısız {failed.Count} [{string.Join(",", failed)}], {sw.Elapsed.TotalMinutes:0.0} dk → {report}");
        return failed.Count == 0 ? 0 : 1;
    }

    const string Header = "bölüm;seed;varyant;tema;odak;desen;tempo;boyut;renk;hedefler;aşama;hamle;katalog_hamle;açgözlü_%;birleşim_%;rastgele_%;hamle_p50;hamle_p90;yıldız;max_jaccard_10;tarif;uyarı";
    static string ReportPath => Path.Combine(Root, "tools/swgen/a7_seed_report.csv");

    /// <summary>Parça raporlarını tek seed raporunda birleştirir (bölüm sırasıyla).</summary>
    static void Merge()
    {
        var rows = new SortedDictionary<int, string>();
        foreach (var f in Directory.GetFiles(Path.Combine(Root, "tools/swgen"), "a7_seed_report*.csv"))
            foreach (var line in File.ReadAllLines(f).Skip(1))
                if (line.Length > 0) rows[int.Parse(line.Split(';')[0])] = line;
        foreach (var f in Directory.GetFiles(Path.Combine(Root, "tools/swgen"), "a7_seed_report_*.csv")) File.Delete(f);
        File.WriteAllText(ReportPath, Header + "\n" + string.Join("\n", rows.Values) + "\n", new UTF8Encoding(true));
        Console.WriteLine($"Birleşik rapor: {rows.Count} satır");
    }

    /// <summary>
    /// Uyarılı bölümleri yeniden kurar: varyant 0–23 arasında, 100 tohum son ölçümde açgözlü en az yüzde 85 ve rastgele sınır
    /// altında olan, iki yandaki 10 bölümle benzer olmayan ilk aday seçilir; hamle gerekirse 6 hamleye dek artırılır.
    /// </summary>
    static int Fix(List<int> ids)
    {
        var catalog = SwGenerator.ParseCatalog(File.ReadAllText(Path.Combine(Root, "StoneBurst_Master_V2/levels/catalog.json"))).ToDictionary(x => x.Id);
        var rows = File.ReadAllLines(ReportPath).Skip(1).Where(l => l.Length > 0).ToDictionary(l => int.Parse(l.Split(';')[0]));
        var sigs = new Dictionary<int, SwCandidate>();
        for (int k = 1; k <= 1000; k++) sigs[k] = SwGenerator.Signature(SwLevelParser.Parse(File.ReadAllText(Path.Combine(LevelDir, $"level_{k:000}.txt"))));
        var still = new ConcurrentBag<int>();
        var lockObj = new object();
        Parallel.ForEach(ids, id =>
        {
            var entry = catalog[id];
            float cap = SwGenerator.RandomCap(entry) - 0.03f; // düzeltmede sınırın altında pay (ilk tohumlarda şans payı)
            for (int v = 0; v < 24; v++)
            {
                var c = SwGenerator.Build(entry, v);
                SwGenerator.Tune(c, 40);
                if (c.Reject != null) continue;
                float worst = 0f; bool clash = false;
                lock (lockObj)
                    foreach (var k in Enumerable.Range(id - 10, 21).Where(k => k != id && k >= 1 && k <= 1000))
                    { if (SwGenerator.TooSimilar(c, sigs[k], out float j)) clash = true; if (c.Size == sigs[k].Size && k < id) worst = Math.Max(worst, j); }
                if (clash) continue;
                int moves = c.Moves;
                (float g, float cb, float r, List<int> used, List<int> scores) m = default;
                for (int t = 0; t <= 6; t++)
                {
                    var lv = SwLevelParser.Parse(c.Text); lv.Moves = moves;
                    m = Measure(lv, 100);
                    if (m.g >= 0.85f || m.r > cap) break;
                    moves++;
                }
                if (m.g < 0.85f || m.r > cap) continue;
                var stars = SwGenerator.StarsFrom(m.scores);
                string text = SwGenerator.Finalize(c.Text, moves, stars);
                File.WriteAllText(Path.Combine(LevelDir, $"level_{id:000}.txt"), text);
                m.used.Sort();
                int P(float q) => m.used.Count == 0 ? 0 : m.used[Math.Min(m.used.Count - 1, (int)(q * m.used.Count))];
                var lv2 = SwLevelParser.Parse(text);
                string goals = string.Join(" ", lv2.Goals.Select(x => (x.IsColor ? x.Color.ToString() : x.Kind.ToString().ToLowerInvariant()) + ":" + x.Target));
                lock (lockObj)
                {
                    sigs[id] = c;
                    rows[id] = string.Join(";", id, entry.Seed, v, entry.Theme, entry.Focus, entry.Pattern, entry.Pace, c.Size, lv2.Colors.Length,
                        goals, lv2.Phases.Count + 1, moves, entry.MovesCandidate, Pct(m.g), Pct(m.cb), Pct(m.r), P(0.5f), P(0.9f),
                        $"{stars[0]}/{stars[1]}/{stars[2]}", worst.ToString("0.00"), c.Recipe.Replace(';', ','), "");
                }
                Console.WriteLine($"{id}: düzeldi (v{v}, hamle {moves}, açgözlü {Pct(m.g)}, rastgele {Pct(m.r)})");
                return;
            }
            still.Add(id);
            Console.WriteLine($"{id}: düzelmedi");
        });
        File.WriteAllText(ReportPath, Header + "\n" + string.Join("\n", rows.OrderBy(kv => kv.Key).Select(kv => kv.Value)) + "\n", new UTF8Encoding(true));
        Console.WriteLine($"Düzelmeyen: {still.Count} [{string.Join(",", still.OrderBy(x => x))}]");
        return 0;
    }

    static string Pct(float f) => (f * 100).ToString("0");

    static (float g, float cb, float r, List<int> used, List<int> scores) Measure(SwLevel lv, int n)
    {
        int g = 0, cb = 0, rnd = 0; var used = new List<int>(); var scores = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var e = new SwEngine(lv, i);
            if (SwBot.PlayGreedy(e, i * 31 + 7) == SwResult.Win) { g++; used.Add(lv.Moves - e.MovesLeft); scores.Add(e.Score); }
            if (SwBot.PlayCombo(new SwEngine(lv, i), i * 17 + 3) == SwResult.Win) cb++;
            if (SwBot.PlayRandom(new SwEngine(lv, i), i * 13 + 5) == SwResult.Win) rnd++;
        }
        return (g / (float)n, cb / (float)n, rnd / (float)n, used, scores);
    }

    /// <summary>
    /// Level Art aile bölümü ölçümü (2026-12-12): dotnet run -c Release -- measure level_1101.txt [n=200] [hamle...]
    /// Her hamle değeri için açgözlü/birleşik/rastgele kazanma ve açgözlünün kullandığı ortalama hamle.
    /// </summary>
    /// <summary>Level Art: açgözlü botla tek oyun; her tur hedefler, kaynaklar, çark ve geçit (takılma teşhisi).</summary>
    static int Trace(string[] a)
    {
        var path = a[0].Contains("/") || a[0].Contains("\\") ? a[0] : Path.Combine(LevelDir, a[0]);
        int seed = a.Length > 1 ? int.Parse(a[1]) : 0;
        var lv = SwLevelParser.Parse(File.ReadAllText(path));
        SwEngine e;
        try { e = new SwEngine(lv, seed); } catch (Exception ex) { Console.WriteLine("KURULUM: " + ex.Message); return 1; }
        if (a.Length > 2 && a[2] == "bot") SwBot.PlayGreedy(e, seed * 31 + 7);
        for (int t = 0; t < lv.Moves + 2 && e.Result == SwResult.Playing; t++)
        {
            var moves = SwBot.ValidMoves(e);
            if (moves.Count == 0) { Console.WriteLine("hamle yok"); break; }
            SwBot.Move best = moves[0]; int bv = int.MinValue;
            for (int k = 0; k < moves.Count; k++)
            {
                var p = e.CloneForSearch(k + 1);
                int g0 = p.Goals.Sum(x => x.Remaining), s0 = p.Score;
                SwBot.Apply(p, moves[k]);
                int v = (g0 - p.Goals.Sum(x => x.Remaining)) * 1000 + p.Score - s0;
                if (v > bv) { bv = v; best = moves[k]; }
            }
            try { SwBot.Apply(e, best); } catch (Exception ex) { Console.WriteLine("HATA: " + ex); return 1; }
            var g = string.Join(" ", e.Goals.Select(x => (x.IsColor ? x.Color.ToString() : x.Kind.ToString()) + ":" + x.Remaining));
            string src = "";
            if (e.HasEnv) for (int i = 0; i < e.SourceCount; i++) src += " k" + i + "=" + e.SourceLeft(i);
            Console.WriteLine($"tur {t + 1} kalan {e.MovesLeft} {g}{src} çark {e.WheelCount} geçit {e.GatesOpen} sonuç {e.Result}");
        }
        Console.WriteLine("son: " + string.Join(" ", e.Goals.Select(x => (x.IsColor ? x.Color.ToString() : x.Kind.ToString()) + ":" + x.Remaining)) + " " + e.Result + " kalan " + e.MovesLeft + " çark " + e.WheelCount);
        for (int r = 0; r < e.Rows; r++)
        {
            var sb = new System.Text.StringBuilder();
            for (int c = 0; c < e.Cols; c++)
            {
                var x = e.Cells[r, c];
                char ch = x.Obstacle switch { SwObstacle.None => e.IsVoid(r, c) ? (char)32 : (x.Color == (char)0 ? (char)95 : x.Color), SwObstacle.Gear => (char)(48 + x.Hp), SwObstacle.Valve => (char)109, SwObstacle.Wood => (char)107, SwObstacle.Steel => (char)115, SwObstacle.Door => (char)100, SwObstacle.Energy => (char)(48 + x.Hp), SwObstacle.Cage => (char)103, _ => (char)63 };
                sb.Append(ch);
                sb.Append(e.HasEnv && e.ChannelAt(r, c) ? (char)(48 + e.AmountAt(r, c)) : (char)32);
            }
            Console.WriteLine(sb);
        }
        return 0;
    }

    static int MeasureFile(string[] a)
    {
        var path = a[0].Contains("/") || a[0].Contains("\\") ? a[0] : Path.Combine(LevelDir, a[0]);
        int n = a.Length > 1 ? int.Parse(a[1]) : 200;
        var text = File.ReadAllText(path);
        var movesList = a.Length > 2 ? a.Skip(2).Select(int.Parse).ToList() : new List<int> { SwLevelParser.Parse(text).Moves };
        foreach (var mv in movesList)
        {
            var lv = SwLevelParser.Parse(text);
            lv.Moves = mv;
            var m = SwBot.Measure3(lv, n);
            var scores = new List<int>();
            for (int i = 0; i < n; i++) { var e = new SwEngine(lv, i); if (SwBot.PlayGreedy(e, i * 31 + 7) == SwResult.Win) scores.Add(e.Score); }
            var st = SwGenerator.StarsFrom(scores);
            Console.WriteLine($"hamle {mv}: açgözlü %{m.greedy * 100:0} birleşik %{m.combo * 100:0} rastgele %{m.random * 100:0} kullanılan {m.usedGreedy:0.0} yıldız {st[0]},{st[1]},{st[2]}");
        }
        return 0;
    }
}
