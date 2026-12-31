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
    /// A3.1 P0-7: bölümleri combo/özel bant kurallarıyla yeniden çözer. Kayıtlı çözüm kurallarda hâlâ kazanıyor mu, yeni en kısa
    /// çözüm kaç hamle, hamle sınırına sığıyor mu, en kısa yolda combo/özel bant var mı. Logs/bant_yeniden_cozum.csv yazar.
    /// KATKAT_RESOLVE=7-12 (aralık; yoksa hepsi). KATKAT_RESOLVE_WRITE=1 ise geçersiz ya da kısalan çözümler Levels.json'a yazılır.
    /// </summary>
    public static class TapeResolve
    {
        public static void RunBatch()
        {
            int lo = 1, hi = int.MaxValue;
            var env = System.Environment.GetEnvironmentVariable("KATKAT_RESOLVE");
            if (!string.IsNullOrEmpty(env))
            {
                var p = env.Split('-');
                int.TryParse(p[0], out lo);
                hi = p.Length > 1 && int.TryParse(p[1], out int h) ? h : lo;
            }
            bool write = System.Environment.GetEnvironmentVariable("KATKAT_RESOLVE_WRITE") == "1";
            var levels = TapeStage.Levels;
            var csv = new StringBuilder("bolum,bant,hamle,eski_uzunluk,eski_gecerli,yeni_uzunluk,yol_combo,yol_ozel_kazanilan,yol_ozel_kullanilan,combo_firsati,ilk_max_zincir,sigiyor,cozum\n");
            var newSol = new Dictionary<int, List<string>>();
            int bad = 0, changed = 0, unsolved = 0;
            var t0 = System.DateTime.Now;
            foreach (var lv in levels)
            {
                if (lv.Id < lo || lv.Id > hi) continue;
                bool oldOk = Replay(lv, lv.Solution, out _, out _, out _);
                var path = TapeRules.Solve(lv, TapeRules.NewGame(lv), 1500000);
                List<string> ids = null;
                int combos = 0, earned = 0, used = 0;
                if (path != null)
                {
                    ids = new List<string>();
                    foreach (int a in path) ids.Add(Name(lv, a));
                    Replay(lv, ids, out combos, out earned, out used);
                }
                else unsolved++;
                if (!oldOk) bad++;
                int nl = ids?.Count ?? -1;
                bool fits = !lv.Limited || (nl > 0 && nl <= lv.Moves);
                if (ids != null && (!oldOk || nl < lv.Solution.Count)) { newSol[lv.Id] = ids; changed++; }
                csv.Append($"{lv.Id},{lv.Tapes.Count},{(lv.Limited ? lv.Moves : -1)},{lv.Solution.Count},{(oldOk ? 1 : 0)},{nl},{combos},{earned},{used},{Opp(lv, ids, out int mx0)},{mx0},{(fits ? 1 : 0)},{(ids == null ? "" : string.Join(" ", ids))}\n");
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/bant_yeniden_cozum.csv", csv.ToString(), new UTF8Encoding(false));
            Debug.Log($"[TapeResolve] {lo}-{hi}: eski çözümü bozulan {bad}, değişecek {changed}, çözümsüz {unsolved}, süre {(System.DateTime.Now - t0).TotalSeconds:0} sn");
            if (write && newSol.Count > 0) Write(newSol);
        }

        /// <summary>
        /// A3.1 combo pilotu (KATKAT_PILOT=7-12): geometri aynı kalır, yalnız 1–2 bandın rengi değişir. Açılışta serbest bir A bandının
        /// zinciri X ve Y'ye ulaşacak şekilde X ve Y A'nın rengine boyanır; aday çözücüyle değerlendirilir. Hedef: en kısa yolda combo
        /// (L8+: özel bant kullanımı), hamle sınırına sığma, en kısa çözümün eskisinden en çok 1 kısa olması. En az boyama tercih edilir.
        /// KATKAT_RESOLVE_WRITE=1 ise renkler ve çözüm Levels.json'a yazılır.
        /// </summary>
        public static void ComboPilot()
        {
            var env = System.Environment.GetEnvironmentVariable("KATKAT_PILOT") ?? "7-12";
            var pr = env.Split('-');
            int lo = int.Parse(pr[0]), hi = pr.Length > 1 ? int.Parse(pr[1]) : lo;
            bool write = System.Environment.GetEnvironmentVariable("KATKAT_RESOLVE_WRITE") == "1";
            var rep = new StringBuilder();
            var colorEdits = new Dictionary<int, Dictionary<string, string>>();
            var sols = new Dictionary<int, List<string>>();
            foreach (var lv in TapeStage.Levels)
            {
                if (lv.Id < lo || lv.Id > hi) continue;
                int oldLen = lv.Solution.Count;
                bool wantUse = lv.Id >= 8;
                // Üçlü zincir açılışta ya da kayıtlı çözümün k. hamlesinden sonraki durumda aranır (combo bölüm ortasında da öğretilebilir).
                var states = new List<TapeState> { TapeRules.NewGame(lv) };
                foreach (var id in lv.Solution)
                {
                    var sx = states[states.Count - 1].Clone();
                    if (id.StartsWith("ZIP:") || id.StartsWith("SPOOL:")) break;
                    if (TapeRules.Tap(lv, sx, TapeRules.IndexOf(lv, id), id.EndsWith("<")) == null || TapeRules.Won(lv, sx)) break;
                    states.Add(sx);
                }
                var seen = new HashSet<string>();
                (int score, string a, string x, string y, string xc, string yc, List<string> sol, int combos, int used)? best = null;
                int tried = 0, triples = 0;
                foreach (var st0 in states)
                for (int A = 0; A < lv.Tapes.Count; A++)
                {
                    var da = lv.Tapes[A];
                    if (!Plain(lv, A) || !TapeRules.CanPeel(lv, st0, A)) continue;
                    var st = st0.Clone(); st.Active[A] = false;
                    int X = lv.CellOn(da.Next) ? TapeRules.Top(lv, st, da.Next) : -1;
                    if (X < 0 || !Plain(lv, X) || !TapeRules.CanPeel(lv, st, X)) continue;
                    st.Active[X] = false;
                    var dx = lv.Tapes[X];
                    int Y = lv.CellOn(dx.Next) ? TapeRules.Top(lv, st, dx.Next) : -1;
                    if (Y < 0 || !Plain(lv, Y) || !TapeRules.CanPeel(lv, st, Y)) continue;
                    string xc = dx.Color, yc = lv.Tapes[Y].Color;
                    if (!seen.Add(A + "/" + X + "/" + Y)) continue;
                    triples++;
                    dx.Color = da.Color; lv.Tapes[Y].Color = da.Color;
                    var path = TapeRules.Solve(lv, TapeRules.NewGame(lv), 600000);
                    if (path != null)
                    {
                        var ids = new List<string>();
                        foreach (int q in path) ids.Add(Name(lv, q));
                        Replay(lv, ids, out int combos, out _, out int used);
                        bool ok = (!lv.Limited || ids.Count <= lv.Moves - 2) && ids.Count >= oldLen - 1;
                        tried++;
                        if (ok)
                        {
                            int painted = (xc != da.Color ? 1 : 0) + (yc != da.Color ? 1 : 0);
                            int score = painted * 10 + System.Math.Abs(ids.Count - oldLen) * 3 - (combos > 0 ? 8 : 0) - (wantUse && used > 0 ? 12 : 0);
                            if (best == null || score < best.Value.score) best = (score, da.Id, dx.Id, lv.Tapes[Y].Id, xc, yc, ids, combos, used);
                        }
                    }
                    dx.Color = xc; lv.Tapes[Y].Color = yc;
                }
                if (best == null) { rep.AppendLine($"L{lv.Id}: aday yok (üçlü {triples}, çözülen {tried})"); continue; }
                var b = best.Value;
                var col = lv.Tapes[TapeRules.IndexOf(lv, b.a)].Color;
                var ed = new Dictionary<string, string>();
                if (b.xc != col) ed[b.x] = col;
                if (b.yc != col) ed[b.y] = col;
                colorEdits[lv.Id] = ed; sols[lv.Id] = b.sol;
                rep.AppendLine($"L{lv.Id}: zincir {b.a}→{b.x}→{b.y} ({col}); boyanan {string.Join(",", ed.Keys)} (eski {b.xc}/{b.yc}); en kısa {oldLen}→{b.sol.Count}, hamle {lv.Moves}, combo {b.combos}, özel kullanım {b.used}; çözüm {string.Join(" ", b.sol)}");
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/bant_combo_pilot.txt", rep.ToString(), new UTF8Encoding(false));
            Debug.Log("[ComboPilot]\n" + rep);
            if (!write) return;
            const string path2 = "Assets/KatKat/Resources/Tape/Levels.json";
            var lines = File.ReadAllLines(path2);
            for (int i = 0; i < lines.Length; i++)
            {
                var m = System.Text.RegularExpressions.Regex.Match(lines[i], "^\\{\"id\":(\\d+),");
                if (!m.Success || !colorEdits.TryGetValue(int.Parse(m.Groups[1].Value), out var ed)) continue;
                foreach (var kv in ed)
                    lines[i] = System.Text.RegularExpressions.Regex.Replace(lines[i], "\\{\"id\":\"" + kv.Key + "\",\"color\":\"[a-z]+\"", "{\"id\":\"" + kv.Key + "\",\"color\":\"" + kv.Value + "\"");
            }
            File.WriteAllText(path2, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
            Write(sols);
        }

        /// <summary>
        /// Oyuncu deneyimi ölçümü (KATKAT_RESOLVE=1-10): her bölüm iki tür oyuncuyla 400 kez oynanır (rastgele: her serbest bant eşit; combo:
        /// %70 en uzun zinciri seçer). Satır: kazanma %, ortalama hamle, tur başına söküm, 2'li/3'lü/4'lü/5+ zincir ve özel bant kullanımı sayısı.
        /// </summary>
        public static void Feel()
        {
            var p = (System.Environment.GetEnvironmentVariable("KATKAT_RESOLVE") ?? "1-10").Split('-');
            int lo = int.Parse(p[0]), hi = int.Parse(p[p.Length - 1]);
            var sb = new StringBuilder("bölüm oyuncu kazanma hamle söküm/tur x2 x3 x4 x5+ özel\n");
            foreach (var lv in TapeStage.Levels)
            {
                if (lv.Id < lo || lv.Id > hi) continue;
                foreach (float love in new[] { 0f, 0.7f })
                {
                    var rnd = new System.Random(lv.Id * 7 + 1);
                    int n = 400, win = 0, turns = 0, peeled = 0, blast = 0; var c = new int[6];
                    for (int g = 0; g < n; g++)
                    {
                        var st = TapeRules.NewGame(lv);
                        for (int guard = 0; guard < 80; guard++)
                        {
                            var opt = new List<(int t, int k)>();
                            for (int t = 0; t < lv.Tapes.Count; t++)
                            {
                                var s2 = st.Clone();
                                var tr = TapeRules.Tap(lv, s2, t);
                                if (tr != null) opt.Add((t, tr.Peeled.Count));
                            }
                            if (opt.Count == 0) break;
                            int pick = rnd.Next(opt.Count);
                            if (rnd.NextDouble() < love) for (int q = 0; q < opt.Count; q++) if (opt[q].k > opt[pick].k) pick = q;
                            var r = TapeRules.Tap(lv, st, opt[pick].t);
                            turns++; peeled += r.Peeled.Count;
                            if (r.Blast) blast++; else c[Mathf.Min(5, r.Peeled.Count)]++;
                            if (r.Won) { win++; break; }
                            if (r.Lost) break;
                        }
                    }
                    sb.Append($"{lv.Id} {(love > 0f ? "combo" : "rastgele")} %{100f * win / n:0} {turns / (float)n:0.0} {peeled / (float)turns:0.00} {c[2] / (float)n:0.0} {c[3] / (float)n:0.0} {c[4] / (float)n:0.0} {c[5] / (float)n:0.0} {blast / (float)n:0.0}\n");
                }
            }
            File.WriteAllText("Logs/bant_his.txt", sb.ToString(), new UTF8Encoding(false));
        }

        private static bool Plain(TapeLevel lv, int t)
        {
            var d = lv.Tapes[t];
            if (d.Folded || d.Bidir || d.Color2 != null || !string.IsNullOrEmpty(d.Split) || d.Glue != null || d.Ice > 0 || d.Under) return false;
            foreach (var lk in lv.Locks) if (lk.Tape == t) return false;
            foreach (var z in lv.Zippers) if (z.A == t || z.B == t) return false;
            foreach (var sp in lv.Spools) if (sp.StitchTape.Contains(t)) return false;
            return true;
        }

        /// <summary>Çözüm yolu boyunca herhangi bir durumda ≥3 söküm veren dokunuş sayısı (durum başına en çok 1) ve açılıştaki en uzun söküm.</summary>
        private static int Opp(TapeLevel lv, List<string> sol, out int max0)
        {
            max0 = 0;
            if (sol == null) return 0;
            var st = TapeRules.NewGame(lv);
            int opp = 0;
            for (int k = 0; k <= sol.Count; k++)
            {
                int best = 0;
                for (int t = 0; t < lv.Tapes.Count; t++)
                {
                    if (!st.Active[t] || st.IsSpecial(t)) continue;
                    var s2 = st.Clone();
                    var tr = TapeRules.Tap(lv, s2, t);
                    if (tr != null && tr.Peeled.Count > best) best = tr.Peeled.Count;
                }
                if (k == 0) max0 = best;
                if (best >= 3) opp++;
                if (k == sol.Count) break;
                var id = sol[k];
                if (id.StartsWith("ZIP:")) TapeRules.Unzip(lv, st, lv.Zippers.FindIndex(z => z.Id == id.Substring(4)));
                else if (id.StartsWith("SPOOL:")) TapeRules.Wind(lv, st, lv.Spools.FindIndex(z => z.Id == id.Substring(6)));
                else TapeRules.Tap(lv, st, TapeRules.IndexOf(lv, id), id.EndsWith("<"));
            }
            return opp;
        }

        private static string Name(TapeLevel lv, int a)
        {
            if (a >= 20000) return "SPOOL:" + lv.Spools[a - 20000].Id;
            if (a >= 10000) return "ZIP:" + lv.Zippers[a - 10000].Id;
            return a < 0 ? lv.Tapes[~a].Id + "<" : lv.Tapes[a].Id;
        }

        private static bool Replay(TapeLevel lv, List<string> sol, out int combos, out int earned, out int used)
        {
            combos = earned = used = 0;
            var st = TapeRules.NewGame(lv);
            // Çift yönlü bantlar Flip ile kalıcı çevrilebildiği için kopya tanım üzerinde oynanmaz; yön bayrağı reverse ile verilir.
            foreach (var id in sol)
            {
                if (id.StartsWith("ZIP:")) { if (!TapeRules.Unzip(lv, st, lv.Zippers.FindIndex(z => z.Id == id.Substring(4)))) return false; continue; }
                if (id.StartsWith("SPOOL:")) { if (TapeRules.Wind(lv, st, lv.Spools.FindIndex(z => z.Id == id.Substring(6))) < 0) return false; continue; }
                int t = TapeRules.IndexOf(lv, id);
                var turn = TapeRules.Tap(lv, st, t, id.EndsWith("<"));
                if (turn == null) return false;
                if (turn.Blast) used++;
                if (turn.Combo >= 3) combos++;
                earned += turn.Converted.Count;
            }
            return TapeRules.Won(lv, st);
        }

        private static void Write(Dictionary<int, List<string>> sol)
        {
            const string path = "Assets/KatKat/Resources/Tape/Levels.json";
            var lines = File.ReadAllLines(path);
            var rx = new System.Text.RegularExpressions.Regex("\"solution\":\\[[^\\]]*\\]");
            for (int i = 0; i < lines.Length; i++)
            {
                var m = System.Text.RegularExpressions.Regex.Match(lines[i], "^\\{\"id\":(\\d+),");
                if (!m.Success || !sol.TryGetValue(int.Parse(m.Groups[1].Value), out var ids)) continue;
                var js = "\"solution\":[" + string.Join(",", ids.ConvertAll(s => "\"" + s + "\"")) + "]";
                lines[i] = rx.Replace(lines[i], js, 1);
            }
            File.WriteAllText(path, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
            AssetDatabase.Refresh();
            Debug.Log($"[TapeResolve] Levels.json güncellendi: {sol.Count} bölüm");
        }
    }
}
