// 2026-12-13 blok indirme bölüm botu. Oyunun kural motoruyla (Core) bir bölümü baştan sona oynar: dizmede bloğu bir sütuna bırakır
// (taşlar sütunlarına ayrı ayrı düşer), tepeye varınca dolum (grup kurmayan renkler), kendiliğinden kırılışlar, kırmada kaydırma.
// Burst Flow: ustalık puanı ve ödülleri (tepsi roketi, takviye), %60/%35 takviye dalgaları, tıkanınca erken dalga → takviye → kurtarma.
// Üç oyuncu: random (rastgele yerleşim ve rastgele geçerli kaydırma), greedy (görev taşını en çok kıran kaydırma, ustalığa göre yerleşim),
// smart (greedy + kırılıştan sonra kalan kaydırma sayısını da gözetir).
// Kullanım: dotnet run -c Release --project tools/DropBot -- <ilk> <son> <oyun sayısı> [klasör]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KatKat.Core;
using KatKat.Levels;

static class P
{
    static int Main(string[] a)
    {
        int from = a.Length > 0 ? int.Parse(a[0]) : 1, to = a.Length > 1 ? int.Parse(a[1]) : 10, n = a.Length > 2 ? int.Parse(a[2]) : 100;
        string dir = a.Length > 3 ? a[3] : "Assets/KatKat/Resources/Drop";
        Console.WriteLine("bölüm\toyuncu\tkazanma\tort.hamle kalan\tort.ustalık\tdalga\ttakviye\tkurtarma\tilk kırılış (blok)\tkayıp nedeni");
        for (int lv = from; lv <= to; lv++)
        {
            string f = Path.Combine(dir, $"drop_{lv:0000}.json");
            var d = LevelParser.Parse(File.ReadAllText(f), Path.GetFileNameWithoutExtension(f));
            foreach (var pol in new[] { "random", "greedy", "smart" })
            {
                int win = 0; double left = 0, pts = 0, waves = 0, reinf = 0, resc = 0, first = 0;
                var why = new Dictionary<string, int>();
                for (int k = 0; k < n; k++)
                {
                    var sim = new Sim(d, lv, k * 7919 + 13, pol);
                    var r = sim.Run();
                    if (r.Won) { win++; left += r.MovesLeft; } else why[r.Why] = why.TryGetValue(r.Why, out var c) ? c + 1 : 1;
                    pts += r.Points; waves += r.Waves; reinf += r.Reinforce; resc += r.Rescue ? 1 : 0; first += r.FirstBreakBlock;
                }
                Console.WriteLine($"{lv}\t{pol}\t%{100 * win / n}\t{(win > 0 ? left / win : 0):0.0}\t{pts / n:0.0}\t{waves / n:0.00}\t{reinf / n:0.00}\t{resc / n:0.00}\t{first / n:0.0}\t" +
                    string.Join(", ", why.OrderByDescending(e => e.Value).Select(e => e.Key + " " + e.Value)));
            }
        }
        return 0;
    }
}

sealed class Result { public bool Won; public int MovesLeft, Points, Waves, Reinforce, FirstBreakBlock; public bool Rescue; public string Why = ""; }

sealed class Sim
{
    readonly LevelData d; readonly int lv; readonly Random rng, brng; readonly string pol;
    LevelState s; BoardState b; readonly List<LayerColor> pal = new List<LayerColor>();
    int fixedIdx, blocks, pts, step, reinforce, owed, wave, waveMoves, baseCount, firstBreak = -1, rescueUsed;
    readonly Dictionary<int, int> credit = new Dictionary<int, int>();
    static readonly int[] Steps = { 10, 20, 30 }, StepsEarly = { 5, 10, 16 };
    int[] StepsNow => lv <= 10 ? StepsEarly : Steps;
    int WaveCount => d.DropWaves >= 0 ? Math.Min(d.DropWaves, 2) : 2;
    readonly List<DropBlocks.Piece> wavePieces = new List<DropBlocks.Piece>();

    public Sim(LevelData d, int lv, int seed, string pol)
    {
        this.d = d; this.lv = lv; this.pol = pol;
        rng = new Random(d.DropSeed > 0 ? d.DropSeed : seed);   // oyundaki gibi: sabit tohumlu bölümde dolum hep aynı
        brng = new Random(lv * 7919 + 101);
        prng = new Random(seed * 31 + 7);                        // oyuncunun kararları
    }
    readonly Random prng;

    public Result Run()
    {
        DropBlocks.DeferSettle = false;
        s = LevelLoader.ToState(d);
        b = s.Board;
        s.DropMode = true; s.DropLineMatch = true; s.TrayLimit = 2;
        foreach (var id in d.DropColors) if (ColorIds.TryParse(id, out var c) && !pal.Contains(c)) pal.Add(c);
        if (pal.Count == 0) foreach (var g in s.Goals) if (g.Type == GoalType.CollectColor && !pal.Contains(g.Color)) pal.Add(g.Color);
        if (pal.Count < 3) foreach (var c in new[] { LayerColor.Coral, LayerColor.Yellow, LayerColor.Purple }) if (pal.Count < 3 && !pal.Contains(c)) pal.Add(c);
        ApplyMap();
        for (int i = 0; i < WaveCount * 2; i++) wavePieces.Add(Small());
        var res = new Result();
        // ---- dizme ----
        for (int guard = 0; guard < 200; guard++)
        {
            var p = NextPiece();
            if (!Place(p)) { if (Environment.GetEnvironmentVariable("BOTDBG") == "1") Console.Error.WriteLine("yerleşmedi " + blocks); break; }
            blocks++;
            if (TopReached()) break;
        }
        Fill();
        s.DropFilled = true;
        AutoPop();
        if (!d.DropGoalsFixed) foreach (var g in s.Goals) { int n = CountColor(g.Color); g.Amount = Math.Max(1, (int)Math.Round(n * 0.6)) + g.Progress; }
        else foreach (var g in s.Goals) g.Amount = Math.Max(1, Math.Min(g.Amount, g.Progress + CountColor(g.Color)));
        baseCount = Playable();
        // ---- kırma ----
        for (int guard = 0; guard < 400; guard++)
        {
            if (GoalsDone()) { res.Won = true; break; }
            while (owed > 0 && s.Tray.Count < s.TrayLimit) { s.Tray.Add(SpecialKind.RocketRow); owed--; }
            if (s.MovesLeft <= 0) { res.Why = "hamle bitti"; break; }
            // dalga
            if (wave < WaveCount && (wave == 0 || waveMoves - s.MovesLeft >= 3) && Playable() < (wave == 0 ? 0.6 : 0.35) * baseCount) { StartWave(); continue; }
            var moves = Moves();
            if (moves.Count == 0)
            {
                if (s.Tray.Count > 0) { FireTray(); continue; }
                if (wave < WaveCount) { StartWave(); continue; }
                if (reinforce > 0) { reinforce--; res.Reinforce++; DropInKirma(Small()); continue; }
                if (rescueUsed == 0 && !d.DropNoRescue) { rescueUsed = 1; DropInKirma(RescuePiece()); continue; }
                res.Why = "tıkandı"; break;
            }
            var mv = Choose(moves);
            Apply(mv);
            AutoPop();
            // kalan özel taş tepsiye değil tahtada; oyuncu ona sonra dokunur (Moves listesinde)
        }
        if (!res.Won && res.Why == "") res.Why = GoalsDone() ? "" : "sınır";
        if (GoalsDone()) res.Won = true;
        res.MovesLeft = s.MovesLeft; res.Points = pts; res.Waves = wave; res.Rescue = rescueUsed > 0; res.FirstBreakBlock = firstBreak < 0 ? blocks : firstBreak;
        return res;
    }

    // ---------- harita ----------
    void ApplyMap()
    {
        var map = d.DropMap;
        if (map == null || map.Length == 0) return;
        for (int i = 0; i < b.Count; i++) { b[i].Layers.Clear(); b[i].Crate = 0; b[i].IceHitsRemaining = 0; }
        int off = b.Height - map.Length;
        for (int r = map.Length - 1; r >= 0; r--)
        {
            int y = off + r;
            string row = map[r];
            for (int x = 0; x < b.Width && x < row.Length; x++)
            {
                char ch = row[x];
                if (ch == '.') continue;
                if (ch >= '0' && ch <= '5') { b[x, y].Layers.Add((LayerColor)(ch - '0')); continue; }
                if (ch == 'w' || ch == 'W') b[x, y].Crate = 1;
                else if (ch == 's' || ch == 'S') b[x, y].Crate = 2;
                else if (ch == 'c' || ch == 'k') { b[x, y].Crate = ch == 'k' ? 2 : 1; b[x, y].IceHitsRemaining = 1; }
                else if (ch == 'i') b[x, y].IceHitsRemaining = 1;
                else if (ch == 'I') b[x, y].IceHitsRemaining = 2;
                else if (ch == 'x' || ch == 'y') { b[x, y].CrateKind = ch == 'x' ? CellState.CrateKindCrystal : CellState.CrateKindLayer; b[x, y].Crate = CellState.CrateKindHits(b[x, y].CrateKind); }
                b[x, y].Layers.Add(NoClash(x, y));
            }
        }
    }

    LayerColor NoClash(int x, int y)
    {
        var pool = pal.Where(c => !Nb(x, y).Any(q => b[q.x, q.y].Layers.Count > 0 && b[q.x, q.y].Top == c)).ToList();
        if (pool.Count == 0) pool = pal;
        return pool[rng.Next(pool.Count)];
    }

    IEnumerable<(int x, int y)> Nb(int x, int y)
    {
        if (x > 0) yield return (x - 1, y);
        if (x + 1 < b.Width) yield return (x + 1, y);
        if (y > 0) yield return (x, y - 1);
        if (y + 1 < b.Height) yield return (x, y + 1);
    }

    // ---------- bloklar ----------
    DropBlocks.Piece NextPiece()
    {
        if (d.DropBlocks != null && fixedIdx < d.DropBlocks.Length) return Parse(d.DropBlocks[fixedIdx++]);
        var p = DropBlocks.Make(rng, pal, 0.3f, b.Width <= 7);
        // oyundaki gibi: bloğun taşları birbirinden farklı renk (paletten sırayla)
        var order = pal.OrderBy(_ => rng.Next()).ToList();
        for (int i = 0; i < p.Count; i++) p.Colors[0][i] = order[i % order.Count];
        return p;
    }

    DropBlocks.Piece Small()
    {
        DropBlocks.Piece p = null;
        for (int i = 0; i < 12; i++) { p = DropBlocks.Make(brng, pal, 0.3f, true); if (p.Count <= 3) break; }
        return p;
    }

    DropBlocks.Piece RescuePiece()
    {
        var c = s.Goals.Where(g => g.Type == GoalType.CollectColor && !g.IsComplete).Select(g => g.Color).DefaultIfEmpty(pal[0]).First();
        var p = new DropBlocks.Piece { Cells = new[,] { { 0, 0 }, { 1, 0 }, { 2, 0 } }, Column = -1 };
        p.Colors[0] = new[] { c, c, c };
        return p;
    }

    static DropBlocks.Piece Parse(string str)
    {
        var rows = str.Split('/');
        var cells = new List<(int y, int x, LayerColor c)>();
        for (int y = 0; y < rows.Length; y++) for (int x = 0; x < rows[y].Length; x++) if (rows[y][x] >= '0' && rows[y][x] <= '5') cells.Add((y, x, (LayerColor)(rows[y][x] - '0')));
        var p = new DropBlocks.Piece { Cells = new int[cells.Count, 2], Column = -1 };
        p.Colors[0] = new LayerColor[cells.Count];
        for (int i = 0; i < cells.Count; i++) { p.Cells[i, 0] = cells[i].y; p.Cells[i, 1] = cells[i].x; p.Colors[0][i] = cells[i].c; }
        return p;
    }

    static List<(int dy, int dx, LayerColor c)> Rot(DropBlocks.Piece p, int r)
    {
        var l = new List<(int dy, int dx, LayerColor c)>();
        for (int i = 0; i < p.Count; i++) l.Add((p.Dy(i), p.Dx(i), p.Colors[0][i]));
        for (int k = 0; k < r; k++)
        {
            int maxDy = l.Max(q => q.dy);
            l = l.Select(q => (q.dx, maxDy - q.dy, q.c)).ToList();
        }
        int my = l.Min(q => q.dy), mx = l.Min(q => q.dx);
        return l.Select(q => (q.dy - my, q.dx - mx, q.c)).ToList();
    }

    bool Free(int x, int y) => b.InBounds(x, y) && b[x, y].Active && b[x, y].Layers.Count == 0 && !DropBlocks.Solid(b[x, y]);

    /// <summary>Bırakma: her taş kendi sütununda düşer (alttaki önce). Yerleşen hücreler.</summary>
    List<int> Drop(List<(int dy, int dx, LayerColor c)> cells, int col, int top, bool commit)
    {
        var placed = new List<(int x, int y, LayerColor c)>();
        foreach (var q in cells.OrderByDescending(q => q.dy))
        {
            int x = col + q.dx, y = top + q.dy;
            if (!Free(x, y) || placed.Any(o => o.x == x && o.y == y)) return null;
            while (Free(x, y + 1) && !placed.Any(o => o.x == x && o.y == y + 1)) y++;
            placed.Add((x, y, q.c));
        }
        var idx = new List<int>();
        foreach (var o in placed) { idx.Add(b.Index(o.x, o.y)); if (commit) b[o.x, o.y].Layers.Add(o.c); }
        return idx;
    }

    bool Place(DropBlocks.Piece p)
    {
        var opts = new List<(int r, int col, double score)>();
        for (int r = 0; r < 4; r++)
        {
            var cells = Rot(p, r);
            int w = cells.Max(q => q.dx) + 1;
            for (int col = 0; col + w <= b.Width; col++)
            {
                var idx = Drop(cells, col, 0, false);
                if (idx == null) continue;
                double sc = 0;
                if (pol != "random")
                {
                    var c0 = s.Clone(); var bb = b; var cr = new Dictionary<int, int>(credit);
                    Drop(cells, col, 0, true);
                    sc = Mastery(idx, false) * 10 - idx.Sum(i => b.Height - b.Y(i)) * 0.05;
                    if (pol == "smart") sc += LineMatch.Groups(b).Count * 0.5;
                    Restore(c0);
                }
                opts.Add((r, col, sc + prng.NextDouble() * 0.01));
            }
        }
        if (opts.Count == 0) return false;
        var pick = pol == "random" ? opts[prng.Next(opts.Count)] : opts.OrderByDescending(o => o.score).First();
        var placed = Drop(Rot(p, pick.r), pick.col, 0, true);
        int got = Mastery(placed, true);
        if (got > 0 && firstBreak < 0) firstBreak = blocks + 1;
        return true;
    }

    void Restore(LevelState c0) { s = c0; b = s.Board; }

    bool TopReached() { for (int x = 0; x < b.Width; x++) if (b[x, 0].Layers.Count > 0) return true; return false; }

    int Mastery(List<int> placed, bool commit)
    {
        int gain = 0, made = 0;
        var cr = commit ? credit : new Dictionary<int, int>(credit);
        foreach (var g in LineMatch.Groups(b))
        {
            if (!g.Any(placed.Contains)) continue;
            int score = g.Count >= 6 ? 4 : g.Count == 5 ? 3 : g.Count == 4 ? 2 : g.Count >= 3 ? 1 : 0;
            int prev = g.Select(i => cr.TryGetValue(i, out var v) ? v : 0).Max();
            int add = score - prev;
            if (add <= 0) continue;
            made++;
            if (prev == 0)
            {
                var c = b[g[0]].Top;
                if (s.Goals.Any(q => q.Type == GoalType.CollectColor && q.Color == c && !q.IsComplete)) add++;
                if (g.Any(i => Nb(b.X(i), b.Y(i)).Any(q => b[q.x, q.y].Crate > 0 || b[q.x, q.y].IceHitsRemaining > 0))) add++;
            }
            gain += add;
            foreach (int i in g) cr[i] = Math.Max(score, cr.TryGetValue(i, out var v) ? v : 0);
        }
        if (made >= 2) gain++;
        gain = Math.Min(gain, 6);
        if (commit && gain > 0)
        {
            pts += gain;
            var st = StepsNow;
            while (step < st.Length && pts >= st[step])
            {
                if (step == 1 && WaveCount >= 0) reinforce++; else owed++;
                step++;
            }
        }
        return gain;
    }

    void Fill()
    {
        for (int x = 0; x < b.Width; x++)
            for (int y = 0; y < b.Height; y++)
            {
                if (!Free(x, y)) continue;
                // sütunun en altındaki boşluğa iner
                int yy = y; while (Free(x, yy + 1)) yy++;
                if (yy != y) continue;
                b[x, y].Layers.Add(NoClash(x, y));
            }
        // üstten aşağı tekrar: kalan boşluk kalmasın
        bool any = true;
        while (any)
        {
            any = false;
            for (int x = 0; x < b.Width; x++)
                for (int y = b.Height - 1; y >= 0; y--)
                    if (Free(x, y)) { int yy = y; while (Free(x, yy + 1)) yy++; b[x, yy].Layers.Add(NoClash(x, yy)); any = true; }
        }
    }

    int CountColor(LayerColor c) { int n = 0; for (int i = 0; i < b.Count; i++) if (b[i].Active) foreach (var l in b[i].Layers) if (l == c) n++; return n; }
    int Playable() { int n = 0; for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].Crate <= 0) n += b[i].Layers.Count; return n; }
    bool GoalsDone() => s.Goals.All(g => g.IsComplete);

    /// <summary>Kendiliğinden kırılış: en alttaki grup, hamle harcamadan; zincir 3'te bir tepsi roketi.</summary>
    void AutoPop()
    {
        int chain = 0;
        for (int guard = 0; guard < 200; guard++)
        {
            List<int> best = null; int by = -1;
            foreach (var g in LineMatch.Groups(b)) { int my = g.Max(i => b.Y(i)); if (g.Count >= 3 && my > by) { best = g; by = my; } }
            if (best == null) return;
            int m = s.MovesLeft;
            s.MovesLeft = m + 1;
            var r = RulesEngine.TryApply(s, Command.Tap(b.X(best[0]), b.Y(best[0])));
            s.MovesLeft = m;
            if (!r.Accepted) return;
            if (++chain % 3 == 0 && s.Tray.Count < s.TrayLimit) s.Tray.Add(SpecialKind.RocketRow);
        }
    }

    // ---------- kırma ----------
    List<Command> Moves()
    {
        var l = new List<Command>();
        for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++)
            {
                if (b[x, y].HasSpecial && b[x, y].Layers.Count == 0) { l.Add(Command.Tap(x, y)); continue; }
                if (x + 1 < b.Width && RulesEngine.ValidateSwapFast(b, x, y, x + 1, y, true)) l.Add(Command.Swap(x, y, 0));
                if (y + 1 < b.Height && RulesEngine.ValidateSwapFast(b, x, y, x, y + 1, true)) l.Add(Command.Swap(x, y, 1));
            }
        return l;
    }

    int GoalLeft() => s.Goals.Sum(g => Math.Max(0, g.Amount - g.Progress));
    int CratesLeft() { int n = 0; for (int i = 0; i < b.Count; i++) n += b[i].Crate + b[i].IceHitsRemaining; return n; }

    Command Choose(List<Command> moves)
    {
        if (pol == "random") return moves[prng.Next(moves.Count)];
        Command best = moves[0]; double bs = double.MinValue;
        foreach (var m in moves)
        {
            var c0 = s.Clone();
            int gl = GoalLeft(), cl = CratesLeft(), ml = s.MovesLeft;
            var r = RulesEngine.TryApply(s, m);
            double sc = -1e9;
            if (r.Accepted)
            {
                AutoPop();
                sc = (gl - GoalLeft()) * 10 + (cl - CratesLeft()) * 2 + (ml - s.MovesLeft == 0 ? 3 : 0);
                if (pol == "smart") sc += Math.Min(6, Moves().Count) * 1.5 - (Moves().Count == 0 ? 20 : 0);
            }
            Restore(c0);
            sc += prng.NextDouble() * 0.5;
            if (sc > bs) { bs = sc; best = m; }
        }
        return best;
    }

    void Apply(Command m) => RulesEngine.TryApply(s, m);

    void FireTray()
    {
        // en çok görev taşı olan satır
        int by = 0, bn = -1;
        for (int y = 0; y < b.Height; y++)
        {
            int n = 0;
            for (int x = 0; x < b.Width; x++) if (b[x, y].Layers.Count > 0 && s.Goals.Any(g => !g.IsComplete && g.Color == b[x, y].Top)) n++;
            if (n > bn) { bn = n; by = y; }
        }
        int tx = 0;
        for (int x = 0; x < b.Width; x++) if (b[x, by].Layers.Count > 0) { tx = x; break; }
        var r = RulesEngine.TryApply(s, Command.UseSpecial(0, tx, by));
        if (!r.Accepted) s.Tray.RemoveAt(0);
        AutoPop();
    }

    void StartWave()
    {
        int w = wave++;
        waveMoves = s.MovesLeft;
        for (int i = 0; i < 2; i++) DropInKirma(w * 2 + i < wavePieces.Count ? wavePieces[w * 2 + i] : Small());
    }

    void DropInKirma(DropBlocks.Piece p)
    {
        // oyuncu bloğu kırılış kuracağı yere götürür (random: rastgele sütun)
        var opts = new List<(int r, int col, int score)>();
        for (int r = 0; r < 4; r++)
        {
            var cells = Rot(p, r);
            int w = cells.Max(q => q.dx) + 1;
            for (int col = 0; col + w <= b.Width; col++)
            {
                var c0 = s.Clone();
                var idx = Drop(cells, col, 0, true);
                int sc = idx == null ? -1 : LineMatch.Groups(b).Count;
                Restore(c0);
                if (idx != null) opts.Add((r, col, sc));
            }
        }
        if (opts.Count == 0) return;
        var pick = pol == "random" ? opts[prng.Next(opts.Count)] : opts.OrderByDescending(o => o.score).ThenBy(_ => prng.Next()).First();
        Drop(Rot(p, pick.r), pick.col, 0, true);
        AutoPop();
    }
}
