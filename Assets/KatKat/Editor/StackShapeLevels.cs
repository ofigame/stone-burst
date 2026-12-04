using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KatKat.Core;
using KatKat.Levels;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-03 katmanlı yapı bölümleri (kullanıcı: "Stone Burst – Yeni Katmanlı Taş Dizilimi ve Bölüm Tasarım Sistemi";
    /// "test menüsünde 10 bölümü bu prompt ile üret"). Test listesinin 10 bölümü: Piramit, Kalp, Kale, Krater, Su Vadisi (beş
    /// prototip) ve Merdiven, Taş Adaları, Elmas, Çiçek, Kelebek. Çıktı Resources/Test/test_NN.json, rapor Logs/stack_levels.md.
    /// <para>Yükseklik şablondan (hücre başına katman sayısı, 0 = taş yok). Renkler rastgele dağıtılmaz: her yükseklikte büyük
    /// renk bölgeleri (katman katman farklı), üstüne "kurulum" desenleri (üstte 3 taşlık grup, altında çevredeki taşların rengi →
    /// patlatınca büyük grup açılır). Her aday için: açılışta en büyük grup ≤ 6; akıllı oyuncu (ışın araması, özel taşlarla) bölümü
    /// kazanır; rastgele oyuncunun kazanma oranı ölçülür ve sınırın altında kalmalı (rastgele geçilmesin); en az iki planlı büyük
    /// patlama (≥ 7 taş). Hedef ve hamle akıllı oyuncunun oyunundan: yapının belirli bir oranı kalkınca topladığı renkler.</para>
    /// tools/unity.ps1 stack-levels
    /// </summary>
    public static class StackShapeLevels
    {
        private const string OutDir2D = "Assets/KatKat/Resources/Test", OutDir3D = "Assets/KatKat/Resources/Test3D";

        private sealed class Spec
        {
            public string Key;
            public string[] Rows;
            public int Colors = 3;
            /// <summary>0 kolay, 1 orta, 2 zor.</summary>
            public int Tier;
            public string Extra; // "stars" (dip yıldızı kulelerde), "water" (kanalda su)
            public int Seed;
            public int W => Rows[0].Length;
            public int H => Rows.Length;
            public int Height(int x, int y) { char c = Rows[y][x]; return c >= '1' && c <= '9' ? c - '0' : 0; }
        }

        private static readonly LayerColor[] Palette = { LayerColor.Coral, LayerColor.Blue, LayerColor.Purple, LayerColor.Yellow, LayerColor.Navy };

        private static List<Spec> Specs() => new List<Spec>
        {
            new Spec { Key = "pyramid", Tier = 0, Seed = 101, Rows = new[] {
                "1111111", "1222221", "1233321", "1234321", "1233321", "1222221", "1111111" } },
            new Spec { Key = "heart", Tier = 0, Seed = 202, Rows = new[] {
                ".22.22.", "2332332", "2344432", ".23432.", "..232..", "...2..." } },
            new Spec { Key = "castle", Tier = 1, Seed = 303, Extra = "stars", Rows = new[] {
                "4222224", "2111112", "21...12", "21...12", "21...12", "2111112", "4222224" } },
            new Spec { Key = "crater", Tier = 1, Seed = 404, Rows = new[] {
                "3333333", "3222223", "3211123", "321.123", "3211123", "3222223", "3333333" } },
            new Spec { Key = "valley", Tier = 1, Seed = 505, Extra = "water", Rows = new[] {
                "2321232", "3431343", "3531353", "3431343", "2321232" } },
            new Spec { Key = "stairs", Tier = 1, Seed = 606, Rows = new[] {
                "111111", "222222", "333333", "444444", "555555" } },
            new Spec { Key = "islands", Tier = 1, Seed = 707, Rows = new[] {
                "343..22", "444.232", "343..22", ".......", ".12321.", "1234321", ".12321." } },
            new Spec { Key = "diamond", Tier = 0, Seed = 808, Rows = new[] {
                "...1...", "..121..", ".12321.", "1234321", ".12321.", "..121..", "...1..." } },
            new Spec { Key = "flower", Tier = 2, Seed = 909, Colors = 4, Rows = new[] {
                ".2...2.", "232.232", ".24342.", "..454..", ".24342.", "232.232", ".2...2." } },
            new Spec { Key = "butterfly", Tier = 2, Seed = 1010, Colors = 4, Rows = new[] {
                "34...43", "4431344", "3442443", ".32123.", ".22.22.", "..1.1.." } },
        };

        // Kademe başına: yapının ne kadarı kalkınca hedef dolsun, ek hamle payı, rastgele oyuncu kazanma sınırı, bölge boyu.
        // Yapının neredeyse tamamı kalkmalı (kullanıcı: "sonunda tamamen ortadan kaldırdığını hissetmeli").
        private static readonly float[] ClearFrac = { 0.85f, 0.90f, 0.93f };
        private static readonly int[] MinSlack = { 2, 1, 1 };
        private static readonly int[] Slack = { 4, 3, 2 };
        private static readonly float[] MaxRandom = { 0.25f, 0.12f, 0.06f };
        private static readonly int[] PatchSize = { 6, 5, 4 };
        private const int RandomRuns = 300;
        private const int Beam = 24;

        /// <summary>
        /// 2026-12-04 gerçek 3D tahta test bölümleri (kullanıcı: "oyuna bağla. Ama 10 test bölümü oluştur. ana bölümlere dokunma"): en çok
        /// 4 katman (taş modeli), yükseklik farkı belirgin (çukur/tepe derinliği okunsun); yıldız ve su yok. Resources/Test3D/test3d_NN.
        /// </summary>
        // 2026-12-04 (kullanıcı örnek kalp görseliyle: "Mesela kalbi böyle yap ... tepsiyi incele bunun gibi ver boşluğu"): şekiller 9
        // sütun genişliğinde, tahta her bölümde 9x11 (şeklin üstünde ve altında en az bir boş sıra). Katman şekilden hesaplanır: şeklin
        // kenarı 2 kat, bir içi 3, daha içi 4 (ortaya doğru yükselen piramit; kenarlar daha az).
        private const int Board3DW = 6, Board3DH = 6; // 2026-12-04 kullanıcı: boş sıralar kesildi (11 → 9), sonra "taşlar büyüsün diye ... 6 sıra yapalım max" (6x6)

        private static string[] Auto3D(params string[] mask)
        {
            int w = mask[0].Length, h = mask.Length;
            var d = new int[w * h];
            var q = new Queue<int>();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool on = mask[y][x] == 'X';
                bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1
                    || mask[y][x - 1] != 'X' || mask[y][x + 1] != 'X' || mask[y - 1][x] != 'X' || mask[y + 1][x] != 'X';
                d[y * w + x] = !on ? 0 : edge ? 1 : int.MaxValue;
                if (on && edge) q.Enqueue(y * w + x);
            }
            while (q.Count > 0)
            {
                int i = q.Dequeue(), x = i % w, y = i / w;
                foreach (var (nx, ny) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int j = ny * w + nx;
                    if (d[j] == int.MaxValue) { d[j] = d[i] + 1; q.Enqueue(j); }
                }
            }
            var rows = new List<string>();
            int top = (Board3DH - h + 1) / 2;
            for (int k = 0; k < top; k++) rows.Add(new string('.', Board3DW));
            for (int y = 0; y < h; y++)
            {
                var sb = new StringBuilder();
                int pad = (Board3DW - w) / 2;
                sb.Append('.', pad);
                for (int x = 0; x < w; x++) sb.Append(d[y * w + x] == 0 ? '.' : (char)('0' + Math.Min(4, d[y * w + x] + 1)));
                sb.Append('.', Board3DW - w - pad);
                rows.Add(sb.ToString());
            }
            while (rows.Count < Board3DH) rows.Add(new string('.', Board3DW));
            return rows.ToArray();
        }

        /// <summary>Etkin komşusu 2'den az olan hücreler ("x,y").</summary>
        private static List<string> Spurs(string[] rows)
        {
            int h = rows.Length, w = rows[0].Length;
            bool On(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && rows[y][x] != '.';
            var bad = new List<string>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!On(x, y)) continue;
                    int n = (On(x - 1, y) ? 1 : 0) + (On(x + 1, y) ? 1 : 0) + (On(x, y - 1) ? 1 : 0) + (On(x, y + 1) ? 1 : 0);
                    if (n < 2) bad.Add($"{x},{y}");
                }
            return bad;
        }

        private static List<Spec> Specs3D() => new List<Spec>
        {
            new Spec { Key = "heart", Tier = 0, Seed = 1101, Rows = Auto3D(
                "XX..XX", "XXXXXX", "XXXXXX", "XXXXXX", ".XXXX.", "..XX..") },
            new Spec { Key = "plus", Tier = 0, Seed = 1202, Rows = Auto3D(
                "..XX..", "XXXXXX", "XXXXXX", "XXXXXX", "XXXXXX", "..XX..") },
            new Spec { Key = "bridge", Tier = 1, Seed = 1303, Rows = Auto3D(
                "XXXXXX", "XXXXXX", "XXXXXX", "XXXXXX", "XXXXXX", "XX..XX") },
            new Spec { Key = "diamond", Tier = 0, Seed = 1404, Rows = Auto3D(
                "..XX..", ".XXXX.", "XXXXXX", "XXXXXX", ".XXXX.", "..XX..") },
            new Spec { Key = "star", Tier = 1, Seed = 1506, Rows = Auto3D(
                "..XX..", "XXXXXX", "XXXXXX", ".XXXX.", "XXXXXX", "XX..XX") },
            new Spec { Key = "house", Tier = 1, Seed = 1606, Rows = Auto3D(
                "..XX..", ".XXXX.", "XXXXXX", "XXXXXX", "XXXXXX", "XX..XX") },
            new Spec { Key = "arrow", Tier = 1, Seed = 1707, Rows = Auto3D(
                "..XX..", ".XXXX.", "XXXXXX", "XXXXXX", "..XX..", "..XX..") },
            new Spec { Key = "butterfly", Tier = 1, Seed = 1808, Rows = new[] {
                "22..22", "233332", "234432", "234432", "233332", "22..22" } },
            new Spec { Key = "flower", Tier = 2, Seed = 1909, Colors = 4, Rows = Auto3D(
                ".XXXX.", "XXXXXX", "XXXXXX", "XXXXXX", "XXXXXX", "XX..XX") },
            new Spec { Key = "crown", Tier = 2, Seed = 2010, Colors = 4, Rows = Auto3D(
                "XX..XX", "XXXXXX", "XXXXXX", "XXXXXX", "XXXXXX", ".XXXX.") },
            new Spec { Key = "courtyard", Tier = 1, Seed = 2111, Rows = new[] {
                "443344", "432234", "32..23", "32..23", "432234", "443344" } },
            new Spec { Key = "steps", Tier = 0, Seed = 2212, Rows = new[] {
                "44....", "4433..", "443322", ".43322", "..3322", "....22" } },
            new Spec { Key = "towers", Tier = 1, Seed = 2313, Colors = 4, Rows = new[] {
                "44..44", "43..34", "322223", "322223", "43..34", "44..44" } },
            new Spec { Key = "wave", Tier = 0, Seed = 2414, Rows = new[] {
                ".221..", "23321.", "344322", "233443", ".12332", "..122." } },
            new Spec { Key = "spiral", Tier = 1, Seed = 2515, Rows = new[] {
                "443322", "3....2", "3.3322", "2.3..3", "2.3443", "222333" } },
            new Spec { Key = "fortress", Tier = 2, Seed = 2616, Colors = 4, Rows = new[] {
                "44..44", "443344", "332233", "33..33", "443344", "443344" } },
            new Spec { Key = "saddle", Tier = 1, Seed = 2717, Rows = new[] {
                "33..33", "433334", "432234", "432234", "433334", "33..33" } },
            new Spec { Key = "lantern", Tier = 0, Seed = 2818, Rows = new[] {
                "..22..", ".2332.", "234432", "234432", ".2332.", "..33.." } },
            new Spec { Key = "terraces", Tier = 2, Seed = 2919, Colors = 5, Rows = new[] {
                "444444", "443344", "333333", "332233", "222222", ".1221." } },
            new Spec { Key = "hourglass", Tier = 1, Seed = 3020, Colors = 4, Rows = new[] {
                "443344", "443344", "..33..", "..22..", "332233", "332233" } },
        };

        [MenuItem("KatKat/Katmanlı yapı test bölümlerini üret")]
        public static void Build() => Build(false);

        [MenuItem("KatKat/3D tahta test bölümlerini üret")]
        public static void Build3D() => Build(true);

        public static void Build(bool board3d)
        {
            string OutDir = board3d ? OutDir3D : OutDir2D;
            Directory.CreateDirectory(OutDir);
            var report = new StringBuilder("# Katmanlı yapı test bölümleri\n\n| # | Yapı | Tahta | Taş | Renk | Hamle | Hedef | Akıllı | Rastgele kazanma | Açgözlü kazanma | Büyük patlama | Açılış en büyük grup | Aday |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|\n");
            var specs = board3d ? Specs3D() : Specs();
            string only = Environment.GetEnvironmentVariable("KATKAT_STACKONLY");
            int written = 0;
            for (int n = 0; n < specs.Count; n++)
            {
                var sp = specs[n];
                string id = board3d ? $"test3d_{n + 1:00}" : $"test_{n + 1:00}";
                if (!string.IsNullOrEmpty(only) && Array.IndexOf(only.Split(','), (n + 1).ToString()) < 0) continue;
                // 2026-12-04 (kullanıcı: "köşelerde taş olmasına rağmen işlevi yok sadece görsel olarak orada duruyorlar"): grup en az 3
                // komşu taş ister; tek komşulu uç hücre komşusu boşalınca hiç patlatılamaz. 3D şekillerde her hücre en az 2 komşulu.
                if (board3d) { var spur = Spurs(sp.Rows); if (spur.Count > 0) throw new Exception($"[Katmanlı] {id} {sp.Key}: tek komşulu uç hücre (yalnız süs kalır): {string.Join(" ", spur)}"); }
                Result best = null;
                int tried = 0;
                for (int attempt = 0; attempt < 80; attempt++)
                {
                    tried++;
                    var rng = new System.Random(sp.Seed * 7919 + attempt);
                    var r = Try(sp, id, rng);
                    if (r == null) continue;
                    if (best == null || r.Rank > best.Rank) best = r;
                    if (attempt >= 20 && best != null) break;
                }
                if (best == null) throw new Exception($"[Katmanlı] {id} {sp.Key}: uygun dizilim bulunamadı; elenen: {string.Join(", ", Rejects.Select(kv => kv.Key + " ×" + kv.Value))}");
                written++;
                Rejects.Clear();
                File.WriteAllText(Path.Combine(OutDir, id + ".json"), best.Json, new UTF8Encoding(false));
                report.Append($"| {n + 1} | {sp.Key} | {sp.W}x{sp.H} | {best.Stones} | {sp.Colors} | {best.Moves} | {best.GoalText} | {best.SmartMoves} hamlede kazanır | %{best.RandomRate * 100:0} | %{best.GreedyRate * 100:0} | {best.BigPops} | {best.StartMax} | {tried} |\n");
                Debug.Log($"[Katmanlı] {id} {sp.Key}: hamle {best.Moves}, {best.GoalText}, rastgele %{best.RandomRate * 100:0}, büyük patlama {best.BigPops}");
            }
            report.Append("\nRastgele: her hamlede geçerli hamlelerden biri rastgele (300 oyun). Açgözlü: her hamlede en büyük grup. Büyük patlama: akıllı oyunda ≥ 7 taşlık grup (açılışta yoktu, önceki hamlelerle hazırlandı).\n");
            Directory.CreateDirectory("Logs");
            File.WriteAllText(board3d ? "Logs/board3d_levels.md" : "Logs/stack_levels.md", report.ToString());
            AssetDatabase.Refresh();
            Debug.Log($"[Katmanlı] {written} bölüm yazıldı → {OutDir}");
        }

        public static void RunBatch()
        {
            try { Build(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError(e); EditorApplication.Exit(1); }
        }

        public static void RunBatch3D()
        {
            try { Build3D(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError(e); EditorApplication.Exit(1); }
        }

        private sealed class Result
        {
            public string Json, GoalText;
            public int Moves, Stones, SmartMoves, BigPops, StartMax;
            public float RandomRate, GreedyRate, Rank;
        }

        // ---- Bir aday ----------------------------------------------------------------------------------------------

        private static readonly Dictionary<string, int> Rejects = new Dictionary<string, int>();
        private static Result Reject(string why) { Rejects[why] = Rejects.TryGetValue(why, out var n) ? n + 1 : 1; return null; }
        private static string Detail = "";

        private static Result Try(Spec sp, string id, System.Random rng)
        {
            var cols = Colorize(sp, rng);
            if (cols == null) return Reject("renk");
            int stones = 0;
            foreach (var c in cols) if (c != null) stones += c.Count;

            // 1) Keşif: hedefsiz (ulaşılmaz hedef), bol hamle; akıllı oyuncu yapıyı ne kadar, kaç hamlede kaldırıyor.
            string probeJson = Json(sp, id, cols, 60, ProbeGoals(sp, cols), null, null);
            var probe = LevelLoader.ToState(LevelParser.Parse(probeJson, id));
            int startMax = MaxGroup(probe.Board);
            if (startMax > 6) return Reject("açılış grubu " + startMax);
            if (CountGroups(probe.Board) < 3) return Reject("az grup");
            var path = BeamSearch(probe, s => ClearValue(s, stones), 60, out _);
            // Yol boyunca ölçüm.
            var s0 = probe.Clone();
            int target = Mathf.CeilToInt(stones * ClearFrac[sp.Tier]);
            int m = -1;
            var colorAt = new List<int[]>();
            var starsAt = new List<int>();
            var waterAt = new List<int>();
            int bigPops = 0;
            var initial = CountColors(s0.Board);
            int movesUsed = 0;
            foreach (var cmd in path)
            {
                int group = cmd.Type == CommandType.Tap ? GroupAt(s0.Board, cmd.X, cmd.Y) : 0;

                int before = s0.MovesLeft;
                var r = RulesEngine.TryApply(s0, cmd);
                if (r == null || !r.Accepted) break;
                if (s0.MovesLeft < before) movesUsed++;
                if (group >= 7) bigPops++;
                var now = CountColors(s0.Board);
                colorAt.Add(Enumerable.Range(0, initial.Length).Select(i => initial[i] - now[i]).ToArray());
                starsAt.Add(GoalProgress(s0, GoalType.CollectStars));
                waterAt.Add(GoalProgress(s0, GoalType.FillWater));
                int removed = stones - Stones(s0.Board);
                bool extraOk = sp.Extra == "stars" ? starsAt[starsAt.Count - 1] >= 4 : sp.Extra == "water" ? waterAt[waterAt.Count - 1] >= TotalWater(sp) : true;
                if (m < 0 && removed >= target && extraOk) { m = colorAt.Count - 1; break; }
            }
            if (m < 0) return Reject($"yapı %{(stones - Stones(s0.Board)) * 10 / stones * 10} kalktı");
            if (bigPops < 2) return Reject("büyük patlama " + bigPops);
            int movesToM = movesUsed;

            // 2) Hedef: o ana kadar en çok toplanan iki renk (yıldız/su bölümünde özel hedef + bir renk); hamle = kullanılan + pay.
            var collected = colorAt[m];
            var order = Enumerable.Range(0, collected.Length).OrderByDescending(i => collected[i]).ToList();
            var goals = new List<(string type, LayerColor color, int amount)>();
            if (sp.Extra == "stars") goals.Add(("collectStars", default, 4));
            if (sp.Extra == "water") goals.Add(("fillWater", default, TotalWater(sp)));
            // Su bölümü yalnız su hedefli (ana oyundaki su bölümleri gibi; su çubuğu hedef şeridinin tamamını kaplar).
            int colorGoals = sp.Extra == null ? 2 : sp.Extra == "water" ? 0 : 1;
            for (int k = 0; k < colorGoals; k++)
            {
                int ci = order[k];
                int amt = Mathf.Max(6, collected[ci]);
                goals.Add(("collectColor", (LayerColor)ci, amt));
            }
            // 3) Doğrulama: gerçek hedef ve hamleyle akıllı oyuncu kazanmalı; rastgele oyuncu sınırın altında kalana kadar pay azalır.
            int moves = 0;
            LevelState real = null;
            List<Command> win = null;
            float rnd = 1f;
            for (int slack = Slack[sp.Tier]; slack >= MinSlack[sp.Tier]; slack--)
            {
                moves = movesToM + slack;
                real = LevelLoader.ToState(LevelParser.Parse(Json(sp, id, cols, moves, goals, null, null), id));
                rnd = RandomRate(real, new System.Random(sp.Seed), RandomRuns);
                if (rnd > MaxRandom[sp.Tier]) continue;
                win = BeamSearch(real, s => GoalValue(s), 80, out bool ok);
                if (!ok) { win = null; break; }
                break;
            }
            if (rnd > MaxRandom[sp.Tier]) return Reject("rastgele %" + Mathf.RoundToInt(rnd * 10) * 10);
            if (win == null) return Reject("akıllı kazanamadı");
            float greedy = GreedyWins(real) ? 1f : 0f;
            // Puan ve yıldız eşikleri akıllı oyunun puanından.
            var sim = real.Clone();
            int smartMoves = 0;
            foreach (var c in win) { int b = sim.MovesLeft; RulesEngine.TryApply(sim, c); if (sim.MovesLeft < b) smartMoves++; }
            int score = sim.Score;
            var stars = new[] { Round10(score * 0.7f), Round10(score * 0.95f) };
            string json = Json(sp, id, cols, moves, goals, stars, win);
            var check = LevelParser.Parse(json, id);
            var errs = LevelValidator.ValidateStatic(check, new ValidationScope { AllowedSizes = new[] { 4, 5, 6, 7, 8, 9, 11 }, MaxLayers = 5, AllowStars = sp.Extra == "stars" })
                .Where(e => !e.Contains("kare") && !e.Contains("boyut") && !e.Contains("size")).ToList();
            if (errs.Count > 0) { Debug.LogWarning($"[Katmanlı] {id}: {string.Join("; ", errs)}"); return Reject("doğrulayıcı"); }

            string goalText = string.Join(", ", goals.Select(g => g.type == "collectColor" ? $"{ColorIds.ToId(g.color)} {g.amount}" : g.type == "collectStars" ? $"yıldız {g.amount}" : $"su {g.amount}"));
            return new Result
            {
                Json = json, GoalText = goalText, Moves = moves, Stones = stones, SmartMoves = smartMoves, BigPops = bigPops, StartMax = startMax,
                RandomRate = rnd, GreedyRate = greedy,
                Rank = bigPops * 2f - rnd * 25f - (startMax >= 6 ? 1f : 0f) + (moves - smartMoves) * 0.2f,
            };
        }

        private static int Round10(float v) => Mathf.RoundToInt(v / 10f) * 10;

        // ---- Renkler -------------------------------------------------------------------------------------------------

        /// <summary>Hücre başına katman listesi (alttan üste); taş yoksa null.</summary>
        private static List<LayerColor>[] Colorize(Spec sp, System.Random rng)
        {
            int w = sp.W, h = sp.H, maxH = 0;
            var cols = new List<LayerColor>[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) maxH = Math.Max(maxH, sp.Height(x, y));
            var pal = Palette.Take(sp.Colors).ToArray();
            // Her yükseklikte (alttan z) bölgeler: tohumlar ve en yakın tohumun rengi (büyük renk bölgeleri).
            var field = new LayerColor[maxH, w * h];
            for (int z = 0; z < maxH; z++)
            {
                var cells = new List<int>();
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (sp.Height(x, y) > z) cells.Add(y * w + x);
                if (cells.Count == 0) continue;
                int k = Math.Max(2, (int)Math.Round(cells.Count / (double)PatchSize[sp.Tier]));
                var seeds = cells.OrderBy(_ => rng.Next()).Take(Math.Min(k, cells.Count)).ToList();
                var seedCol = seeds.Select(_ => pal[rng.Next(pal.Length)]).ToList();
                foreach (int i in cells)
                {
                    int bx = i % w, by = i / w, best = 0;
                    double bd = double.MaxValue;
                    for (int s = 0; s < seeds.Count; s++)
                    {
                        double d = Math.Abs(seeds[s] % w - bx) + Math.Abs(seeds[s] / w - by) + rng.NextDouble() * 0.9;
                        if (d < bd) { bd = d; best = s; }
                    }
                    field[z, i] = seedCol[best];
                }
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int n = sp.Height(x, y);
                if (n == 0) continue;
                var l = new List<LayerColor>();
                for (int z = 0; z < n; z++)
                {
                    var c = field[z, y * w + x];
                    if (z > 0 && c == l[z - 1]) c = Other(pal, l[z - 1], rng); // her katman bir öncekinden farklı: patlatınca yeni renk
                    l.Add(c);
                }
                cols[y * w + x] = l;
            }
            // Kurulum desenleri: üstte aynı renkte 3 taş, hemen altlarında B; çevrede üstü B olan taşlar → patlatınca büyük B grubu.
            int setups = 2 + sp.Tier;
            for (int s = 0; s < setups; s++) Setup(sp, cols, pal, rng);
            // Açılış yüzeyi: üstteki aynı renkli bölgeler en çok 5 taş (büyük patlama hazırlıkla gelsin, açılışta hazır olmasın).
            for (int iter = 0; iter < 400; iter++)
            {
                var comp = BiggestTop(sp, cols);
                if (comp.Count <= 5) break;
                int i = comp[rng.Next(comp.Count)];
                var l = cols[i];
                var nbTops = Neighbours(w, h, i).Where(j => cols[j] != null).Select(j => cols[j][cols[j].Count - 1]).ToList();
                var options = pal.Where(c => c != l[l.Count - 1] && (l.Count < 2 || c != l[l.Count - 2]) && !nbTops.Contains(c)).ToList();
                if (options.Count == 0) options = pal.Where(c => c != l[l.Count - 1] && (l.Count < 2 || c != l[l.Count - 2])).ToList();
                if (options.Count == 0) continue;
                l[l.Count - 1] = options[rng.Next(options.Count)];
            }
            if (BiggestTop(sp, cols).Count > 5) return null;
            return cols;
        }

        private static List<int> BiggestTop(Spec sp, List<LayerColor>[] cols)
        {
            int w = sp.W, h = sp.H;
            var seen = new bool[w * h];
            var best = new List<int>();
            for (int s = 0; s < w * h; s++)
            {
                if (seen[s] || cols[s] == null) continue;
                var c = cols[s][cols[s].Count - 1];
                var comp = new List<int>();
                var q = new Queue<int>();
                q.Enqueue(s); seen[s] = true;
                while (q.Count > 0)
                {
                    int i = q.Dequeue();
                    comp.Add(i);
                    foreach (int j in Neighbours(w, h, i))
                        if (!seen[j] && cols[j] != null && cols[j][cols[j].Count - 1] == c) { seen[j] = true; q.Enqueue(j); }
                }
                if (comp.Count > best.Count) best = comp;
            }
            return best;
        }

        private static LayerColor Other(LayerColor[] pal, LayerColor not, System.Random rng)
        {
            LayerColor c;
            do c = pal[rng.Next(pal.Length)]; while (c == not);
            return c;
        }

        private static void Setup(Spec sp, List<LayerColor>[] cols, LayerColor[] pal, System.Random rng)
        {
            int w = sp.W, h = sp.H;
            var cand = Enumerable.Range(0, w * h).Where(i => cols[i] != null && cols[i].Count >= 2).ToList();
            if (cand.Count == 0) return;
            int c0 = cand[rng.Next(cand.Count)];
            var region = new List<int> { c0 };
            for (int g = 0; g < 8 && region.Count < 3; g++)
            {
                int from = region[rng.Next(region.Count)];
                var nb = Neighbours(w, h, from).Where(i => cols[i] != null && cols[i].Count >= 2 && !region.Contains(i)).ToList();
                if (nb.Count > 0) region.Add(nb[rng.Next(nb.Count)]);
            }
            if (region.Count < 3) return;
            var a = pal[rng.Next(pal.Length)];
            var b = Other(pal, a, rng);
            foreach (int i in region)
            {
                var l = cols[i];
                l[l.Count - 1] = a;
                l[l.Count - 2] = b;
                if (l.Count >= 3 && l[l.Count - 3] == b) l[l.Count - 3] = Other(pal, b, rng);
            }
            foreach (int i in region)
            foreach (int j in Neighbours(w, h, i))
            {
                if (region.Contains(j) || cols[j] == null || rng.NextDouble() > 0.65) continue;
                var l = cols[j];
                if (l.Count >= 2 && l[l.Count - 2] == b) continue;
                l[l.Count - 1] = b;
            }
        }

        private static IEnumerable<int> Neighbours(int w, int h, int i)
        {
            int x = i % w, y = i / w;
            if (x > 0) yield return i - 1;
            if (x < w - 1) yield return i + 1;
            if (y > 0) yield return i - w;
            if (y < h - 1) yield return i + w;
        }

        private static int TotalWater(Spec sp)
        {
            int t = 0;
            for (int y = 0; y < sp.H; y++) for (int x = 0; x < sp.W; x++) t += Water(sp, x, y);
            return t;
        }

        /// <summary>Su Vadisi: orta kanalın taşlarının dibinde su (2 birim); kanal temizlendikçe su akar.</summary>
        // 2026-12-04: su yüksek sırtların (4–5 katman) dibinde; suyu salmak için sırtlar kazılır (yalnız su hedefi, orta kanal kolay kalıyordu).
        private static int Water(Spec sp, int x, int y) => sp.Extra == "water" && sp.Height(x, y) >= 4 ? 2 : 0;

        private static bool Star(Spec sp, int x, int y) => sp.Extra == "stars" && sp.Height(x, y) >= 4;

        // ---- JSON ------------------------------------------------------------------------------------------------------

        private static List<(string type, LayerColor color, int amount)> ProbeGoals(Spec sp, List<LayerColor>[] cols)
        {
            var g = new List<(string, LayerColor, int)> { ("collectColor", LayerColor.Coral, 999) };
            if (sp.Extra == "stars") g.Add(("collectStars", default, 4));
            if (sp.Extra == "water") g.Add(("fillWater", default, TotalWater(sp)));
            return g;
        }

        private static string Json(Spec sp, string id, List<LayerColor>[] cols, int moves, List<(string type, LayerColor color, int amount)> goals, int[] stars, List<Command> solution)
        {
            var sb = new StringBuilder();
            var caps = new List<string> { "\"specials\"" };
            if (sp.Extra == "stars") caps.Add("\"star\"");
            if (sp.Extra == "water") caps.Add("\"water\"");
            sb.Append("{\n  \"schemaVersion\": 2,\n");
            sb.Append($"  \"id\": \"{id}\",\n  \"title\": \"{sp.Key}\",\n");
            sb.Append($"  \"capabilities\": [{string.Join(", ", caps)}],\n");
            sb.Append($"  \"width\": {sp.W},\n  \"height\": {sp.H},\n  \"moveLimit\": {moves},\n");
            sb.Append("  \"rollEnabled\": false,\n  \"startingRoll\": false,\n");
            if (stars != null) sb.Append($"  \"stars\": [{stars[0]}, {stars[1]}],\n");
            sb.Append("  \"goals\": [\n");
            for (int i = 0; i < goals.Count; i++)
            {
                var g = goals[i];
                string body = g.type == "collectColor" ? $"{{ \"type\": \"collectColor\", \"color\": \"{ColorIds.ToId(g.color)}\", \"amount\": {g.amount} }}" : $"{{ \"type\": \"{g.type}\", \"amount\": {g.amount} }}";
                sb.Append("    ").Append(body).Append(i < goals.Count - 1 ? ",\n" : "\n");
            }
            sb.Append("  ],\n  \"cells\": [\n");
            var lines = new List<string>();
            for (int y = 0; y < sp.H; y++)
            for (int x = 0; x < sp.W; x++)
            {
                var l = cols[y * sp.W + x];
                if (l == null) continue;
                string layers = string.Join(", ", l.Select(c => $"\"{ColorIds.ToId(c)}\""));
                string water = Water(sp, x, y) > 0 ? $", \"water\": {Water(sp, x, y)}" : "";
                lines.Add($"    {{ \"x\": {x}, \"y\": {y}, \"active\": true, \"layers\": [{layers}], \"overlay\": {{ \"kind\": \"none\" }}, \"hasBottomStar\": {(Star(sp, x, y) ? "true" : "false")}{water} }}");
            }
            sb.Append(string.Join(",\n", lines)).Append("\n  ]");
            if (solution != null)
            {
                sb.Append(",\n  \"solution\": [");
                sb.Append(string.Join(", ", solution.Select(Step)));
                sb.Append("]");
            }
            sb.Append("\n}\n");
            return sb.ToString();
        }

        private static string Step(Command c)
        {
            switch (c.Type)
            {
                case CommandType.Tap: return $"{{ \"type\": \"tap\", \"x\": {c.X}, \"y\": {c.Y} }}";
                case CommandType.UseSpecial: return $"{{ \"type\": \"use\", \"slot\": {c.Row}, \"x\": {c.X}, \"y\": {c.Y} }}";
                case CommandType.Swap: return $"{{ \"type\": \"swap\", \"x\": {c.X}, \"y\": {c.Y}, \"dir\": {c.Row} }}";
                default: throw new Exception("Çözümde beklenmeyen komut: " + c.Type);
            }
        }

        // ---- Oyuncular ------------------------------------------------------------------------------------------------

        private static int Stones(BoardState b)
        {
            int n = 0;
            for (int i = 0; i < b.Count; i++) if (b[i].Active) n += b[i].Layers.Count;
            return n;
        }

        private static int[] CountColors(BoardState b)
        {
            var a = new int[LayerColors.Count];
            for (int i = 0; i < b.Count; i++) if (b[i].Active) foreach (var c in b[i].Layers) a[(int)c]++;
            return a;
        }

        private static int MaxGroup(BoardState b)
        {
            int m = 0;
            foreach (var comp in GroupFinder.AllComponents(b)) m = Math.Max(m, comp.Count);
            return m;
        }

        private static int CountGroups(BoardState b) => GroupFinder.AllComponents(b).Count(c => c.Count >= GroupFinder.MinGroup);

        private static int GroupAt(BoardState b, int x, int y)
        {
            if (!b.InBounds(x, y) || !b[x, y].IsSelectable) return 0;
            return GroupFinder.Component(b, x, y).Count;
        }

        private static int GoalProgress(LevelState s, GoalType t)
        {
            int p = 0;
            foreach (var g in s.Goals) if (g.Type == t) p += g.Progress;
            return p;
        }

        /// <summary>Gelecek fırsat: geçerli grupların toplamı (büyük grup karesel) ve tepsideki özel taşlar.</summary>
        private static float Potential(LevelState s)
        {
            float p = 0f;
            foreach (var comp in GroupFinder.AllComponents(s.Board))
                if (comp.Count >= GroupFinder.MinGroup) p += comp.Count * comp.Count * 0.15f;
            return p + s.Tray.Count * 4f;
        }

        private static float ClearValue(LevelState s, int stones) =>
            (stones - Stones(s.Board)) * 10f + Potential(s) + GoalProgress(s, GoalType.CollectStars) * 30f + GoalProgress(s, GoalType.FillWater) * 12f + s.MovesLeft * 2f;

        private static float GoalValue(LevelState s)
        {
            float v = 0f;
            foreach (var g in s.Goals) v += Mathf.Min(g.Progress, g.Amount) / (float)Mathf.Max(1, g.Amount) * 1000f;
            return v + Potential(s) + s.MovesLeft * 6f;
        }

        /// <summary>Işın araması (genişlik <see cref="Beam"/>): kazanınca durur; kazanamazsa en iyi değerli yolu döner.</summary>
        private static List<Command> BeamSearch(LevelState start, Func<LevelState, float> value, int maxDepth, out bool won)
        {
            won = false;
            var beam = new List<(LevelState s, List<Command> p, float v)> { (start.Clone(), new List<Command>(), value(start)) };
            var bestPath = new List<Command>();
            float bestV = float.MinValue;
            for (int depth = 0; depth < maxDepth && beam.Count > 0; depth++)
            {
                var next = new List<(LevelState s, List<Command> p, float v)>();
                var seen = new HashSet<string>();
                foreach (var node in beam)
                foreach (var cmd in LevelSolver.Moves(node.s))
                {
                    var st = node.s.Clone();
                    var r = RulesEngine.TryApply(st, cmd);
                    if (r == null || !r.Accepted) continue;
                    var path = new List<Command>(node.p) { cmd };
                    if (st.Status == GameStatus.Won) { won = true; return path; }
                    if (!seen.Add(LevelSolver.StateKey(st))) continue;
                    float v = value(st);
                    if (v > bestV) { bestV = v; bestPath = path; }
                    if (!st.IsTerminal) next.Add((st, path, v));
                }
                beam = next.OrderByDescending(n => n.v).Take(Beam).ToList();
            }
            return bestPath;
        }

        /// <summary>Rastgele oyuncu: her hamlede geçerli hamlelerden biri (dokunuş ya da özel taş).</summary>
        private static float RandomRate(LevelState start, System.Random rng, int runs)
        {
            int wins = 0;
            for (int r = 0; r < runs; r++)
            {
                var s = start.Clone();
                for (int guard = 0; guard < 200 && !s.IsTerminal; guard++)
                {
                    var moves = LevelSolver.Moves(s);
                    if (moves.Count == 0) break;
                    RulesEngine.TryApply(s, moves[rng.Next(moves.Count)]);
                }
                if (s.Status == GameStatus.Won) wins++;
            }
            return wins / (float)runs;
        }

        /// <summary>Açgözlü oyuncu: her hamlede en büyük grup (eşitlikte hedef rengi).</summary>
        private static bool GreedyWins(LevelState start)
        {
            var s = start.Clone();
            for (int guard = 0; guard < 200 && !s.IsTerminal; guard++)
            {
                List<int> best = null;
                foreach (var comp in GroupFinder.AllComponents(s.Board))
                    if (comp.Count >= GroupFinder.MinGroup && (best == null || comp.Count > best.Count)) best = comp;
                Command cmd;
                if (best != null) cmd = Command.Tap(s.Board.X(best[0]), s.Board.Y(best[0]));
                else
                {
                    var moves = LevelSolver.Moves(s);
                    if (moves.Count == 0) break;
                    cmd = moves[0];
                }
                RulesEngine.TryApply(s, cmd);
            }
            return s.Status == GameStatus.Won;
        }
    }
}
