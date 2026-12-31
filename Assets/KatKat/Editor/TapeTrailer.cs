using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using KatKat.Game;
using KatKat.Levels;
using KatKat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// Bant Kurtarma tanıtım videosu kareleri (2026-12-25, kullanıcı: "Reklam videosu oluştur. Parmağı kullanmayı unutma.").
    /// Gerçek oyun sürüklemesi + sahne parmağı; 30 kare/sn, 1080×1920. Çıktı Logs/captures/trailer_bant/&lt;sahne&gt;/f_NNNN.jpg,
    /// sesler &lt;sahne&gt;/sfx.tsv (sn, ad, ses), bitiş karesi &lt;sahne&gt;/end.txt. Kurgu: tools/trailer-bant.ps1.
    /// Komut: Unity -batchmode -executeMethod KatKat.EditorTools.TapeTrailer.RunBatch
    /// KATKAT_TRAILER_ONLY=s1_kanca,... yalnız bu sahneler; KATKAT_TRAILER_HOOK/FLOW/THINK bölüm numarası.
    /// </summary>
    public static class TapeTrailer
    {
        private static int W = 1080, H = 1920;
        /// <summary>KATKAT_TRAILER_FPS=60: Instagram kayıtları (varsayılan 30).</summary>
        private static readonly float Fps = EnvInt("KATKAT_TRAILER_FPS", 30) == 60 ? 60f : 30f;

        public static void RunBatch()
        {
            int code = 0;
            try { Run(); }
            catch (Exception e) { Debug.LogError("[KatKat] tanıtım hata: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        private static string Sub => "trailer_bant" + (Environment.GetEnvironmentVariable("KATKAT_TRAILER_TAG") ?? "");
        private static string Root => Path.Combine(PeelCapture.OutDir, Sub);

        private static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TapeStage.UseCleanFloor = true;
            Directory.CreateDirectory(Root);
            string only = Environment.GetEnvironmentVariable("KATKAT_TRAILER_ONLY");
            bool Want(string s) => string.IsNullOrEmpty(only) || Array.IndexOf(only.Split(','), s) >= 0;
            if (only == "s0_ana") { HomeScene(); return; } // ana sayfa canlılık önizlemesi (yalnız istenince)

            // 2026-12-30 Instagram Reels 1 "Can you save me?" (docs/yayin/INSTAGRAM_BANT.md): yalnız istenince.
            if (!string.IsNullOrEmpty(only) && only.StartsWith("ig"))
            {
                int ig = EnvInt("KATKAT_TRAILER_IG", 4);
                if (Want("ig_bekle")) { W = 2160; H = 3840; try { Level("ig_bekle", ig, 9f, IdleScript); } finally { W = 1080; H = 1920; } }
                if (Want("ig_kurtar")) Level("ig_kurtar", ig, 45f, RescueScript);
                if (Want("ig_asmr"))
                {
                    int al = EnvInt("KATKAT_TRAILER_ASMR", PickAsmr(5, 200));
                    W = 1080; H = 2340; // telefon ekranı (19,5:9); masa üstü sahneye yerleştirilir
                    try { Level("ig_asmr", al, 25f, AsmrScript); } finally { W = 1080; H = 1920; }
                }
                if (Want("merkez"))
                {
                    // Kurtarma Merkezi uçtan uca: 2. bölüm gerçekten kazanılır (5 → 10 SB Gold), pencerede KUR, haritada onay kartı ve ilk iskelenin kurulumu.
                    TapeStage mst = null;
                    GameCapture.FramesPublic(Sub + "/merkez/f", 1080, 2340, gc =>
                    {
                        gc.RescueSeedForTest();
                        mst = CaptureTape.Open(gc, 2);
                        var sol = mst.LevelForTest.Solution;
                        for (int i = 0; i < sol.Count - 1; i++) { mst.TapForTest(sol[i]); mst.FastForward(); }
                    }, (int)Fps * 15, (gc, f) =>
                    {
                        if (f == (int)Fps / 2) { var sol = mst.LevelForTest.Solution; mst.TapForTest(sol[sol.Count - 1]); }
                        if (mst) mst.Tick(1f / Fps);
                        if (f == (int)(Fps * 7f) && mst) { Debug.Log("[KatKat] merkez pencere=" + mst.WinOpenForTest); mst.PressWinForTest("next"); }
                        var rh = gc.RescueNowForTest;
                        if (rh) rh.Tick(1f / Fps);
                        if (rh && f == (int)(Fps * 9f)) rh.PressBuildForTest();
                        if (f == (int)Fps * 15 - 1) { var md = gc.SaveService.Data.meta; Debug.Log($"[KatKat] merkez son: yıldız={gc.TapeStarTotal()} yapı={string.Join(",", md.mapBuilt)} altın={md.ingots} süren={(rh ? rh.Running : false)} kayıt={string.Join(",", md.burstBest)}"); }
                    });
                }
                if (Want("sehir"))
                {
                    // Şehir: adalardan limana yolculuk (15. yapı) ve son yapıdan sonraki gösteri.
                    foreach (var part in new[] { (15, 9, "a"), (UI.MapArt.Order.Length - 1, 15, "b") })
                    {
                        var pt = part; UI.RescueHome rh = null;
                        System.IO.Directory.CreateDirectory("Logs/captures/" + Sub + "/sehir_" + pt.Item3);
                        GameCapture.FramesPublic(Sub + "/sehir_" + pt.Item3 + "/f", 1080, 2340, gc => rh = gc.MapForTest(pt.Item1), (int)Fps * pt.Item2, (gc, f) =>
                        {
                            rh.Tick(1f / Fps);
                            if (f == (int)(Fps * 0.8f)) rh.TapForTest(UI.MapArt.Order[pt.Item1]);
                            if (f == (int)(Fps * 1.8f)) rh.PressBuildForTest();
                        });
                    }
                }
                if (Want("ig_soru"))
                {
                    var q = PickQuiz(5, 250);
                    int ql = EnvInt("KATKAT_TRAILER_SORU", q.level);
                    _quizFrom = EnvInt("KATKAT_TRAILER_SORU_FROM", q.from);
                    W = 1080; H = 2340;
                    try { Level("ig_soru", ql, 32f, QuizScript); } finally { W = 1080; H = 1920; }
                }
                return;
            }

            int hook = EnvInt("KATKAT_TRAILER_HOOK", PickHook(12, 160));
            int flow = EnvInt("KATKAT_TRAILER_FLOW", PickFlow(5, 40));
            int think = EnvInt("KATKAT_TRAILER_THINK", PickThink(80, 300));
            Debug.Log($"[KatKat] tanıtım bölümleri: kanca={hook} akış={flow} düşün={think}");
            File.WriteAllText(Path.Combine(Root, "levels.txt"), $"hook={hook}\nflow={flow}\nthink={think}\n");

            if (Want("s1_kanca")) Level("s1_kanca", hook, 6f, HookScript);
            if (Want("s2_akis")) Level("s2_akis", flow, 11f, FlowScript);
            if (Want("s3_dusun")) Level("s3_dusun", think, 11f, ThinkScript);
            if (Want("s4_harita")) MapScene();
            if (Want("s5_akvaryum")) AquariumScene();
            if (Want("s6_kilit"))
            {
                int lk = EnvInt("KATKAT_TRAILER_LOCK", PickLock(200, 500));
                Debug.Log($"[KatKat] tanıtım kilit bölümü: {lk}");
                File.AppendAllText(Path.Combine(Root, "levels.txt"), $"lock={lk}\n");
                Level("s6_kilit", lk, 45f, LockScript);
            }
        }

        /// <summary>İleri bölüm: buzlu bant + kilit; çözüm sürüklenebilir, 6–10 adım; başta görünen kilitli bant var.</summary>
        private static int PickLock(int a, int b)
        {
            int best = -1, score = -1;
            for (int k = a; k <= Mathf.Min(b, TapeStage.Levels.Count); k++)
            {
                var lv = TapeStage.Levels[k - 1];
                if (lv.Locks.Count == 0 || lv.Freeze) continue;
                bool ice = false; foreach (var t in lv.Tapes) if (t.Ice > 0) ice = true;
                if (!ice) continue;
                var rs = new List<int>();
                var ch = Chains(lv, out bool all, rs);
                if (!all || ch.Count < 5 || ch.Count > 7) continue;
                if (LockedTape(lv, TapeRules.NewGame(lv)) < 0) continue;
                int sc = lv.Animals.Count * 3 + lv.Locks.Count * 4; foreach (var c in ch) sc += c;
                if (sc > score) { score = sc; best = k; }
            }
            return best > 0 ? best : a;
        }

        /// <summary>Kilitli, üstte görünen, en uzun bant.</summary>
        private static int LockedTape(TapeLevel lv, TapeState s)
        {
            int pick = -1, len = 0;
            for (int i = 0; i < lv.Tapes.Count; i++)
            {
                var t = lv.Tapes[i];
                if (!s.Active[i] || t.Folded || TapeRules.LockedBy(lv, s, i) < 0) continue;
                if (TapeRules.Top(lv, s, t.Start) != i) continue;
                if (t.Len > len) { len = t.Len; pick = i; }
            }
            return pick;
        }

        /// <summary>Kilit: parmak kilitli bandı dener (gerilir, geri yapışır, kilit sallanır), durur, sonra bölümü sakin tempoda çözer.</summary>
        private static IEnumerable<int> LockScript(Ctx c)
        {
            var lv = c.St.LevelForTest;
            int wrong = LockedTape(lv, c.St.StateForTest);
            c.Pos = new Vector2(880f, 1560f);
            foreach (var x in Hold(c, 0.6f)) yield return x;
            if (wrong >= 0)
            {
                var td = lv.Tapes[wrong];
                var g = c.St.GrabForTest(td.Id);
                var dir = new Vector2(td.Dir.x, -td.Dir.y);
                foreach (var x in MoveTo(c, g, 0.7f)) yield return x;
                foreach (var x in PressDown(c, 0.15f)) yield return x;
                c.St.TapForTest(td.Id);
                // Parmak çekmeye çalışır: 34 px ileri, geri.
                int n = Mathf.RoundToInt(0.5f * Fps);
                for (int i = 1; i <= n; i++) { float p = i / (float)n; c.Pos = g + dir * (34f * Mathf.Sin(p * Mathf.PI)); c.Step(); yield return 0; }
                foreach (var x in Hold(c, 0.25f)) yield return x;
                // İkinci deneme (inat): yine olmuyor.
                c.St.TapForTest(td.Id);
                for (int i = 1; i <= n; i++) { float p = i / (float)n; c.Pos = g + dir * (26f * Mathf.Sin(p * Mathf.PI)); c.Step(); yield return 0; }
                foreach (var x in Release(c, 0.15f)) yield return x;
                // Düşünür: biraz geri çekilir, bekler.
                foreach (var x in MoveTo(c, g + new Vector2(70f, 160f), 0.55f, 0.85f)) yield return x;
                foreach (var x in Hold(c, 0.9f)) yield return x;
            }
            c.Mark("solve");
            int head = EnvInt("KATKAT_TRAILER_HEAD", 6), tail = EnvInt("KATKAT_TRAILER_TAIL", 2);
            for (int i = 0; i < lv.Solution.Count; i++)
            {
                // Orta hamleler kesilir (kurguda geçişle atlanır): sessizce oynat.
                if (i >= head && i < lv.Solution.Count - tail)
                {
                    if (i == head) { c.Mark("cut"); c.Alpha = 0f; }
                    c.St.TapForTest(lv.Solution[i]);
                    c.St.FastForward();
                    c.Clock += 5f;
                    if (i == lv.Solution.Count - tail - 1)
                    {
                        // saat atlamasını ses dosyasında geri al: kesilen bölüm sessiz
                        c.Pos = c.St.GrabForTest(lv.Solution[i + 1]) + new Vector2(200f, 300f);
                        c.Sfx.Append("#shift\t").Append((5f * (lv.Solution.Count - tail - head)).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
                    }
                    continue;
                }
                foreach (var x in Drag(c, lv.Solution[i], 0.8f, 0.65f, 0.5f)) yield return x;
                foreach (var x in Hold(c, 0.45f)) yield return x;
                for (int gq = 0; gq < 150 && c.St.BusyForTest; gq++) { c.Step(); yield return 0; }
                foreach (var x in Hold(c, 0.2f)) yield return x;
            }
            c.Mark("win");
            foreach (var x in Exit(c, 0.4f)) yield return x;
            foreach (var x in Hold(c, 3.6f)) yield return x;
        }

        private static int _quizFrom;

        /// <summary>Soru anındaki kapalı ama tutulabilen iki bant (uzun olan önce).</summary>
        private static List<int> QuizWrong(TapeLevel lv, TapeState s)
        {
            var w = new List<int>();
            for (int i = 0; i < lv.Tapes.Count; i++)
            {
                var t = lv.Tapes[i];
                if (!s.Active[i] || t.Bidir || t.Folded || s.IsSpecial(i) || TapeRules.CanPeel(lv, s, i)) continue;
                if (TapeRules.Top(lv, s, t.Start) != i || TapeRules.Blockers(lv, s, i).Count == 0) continue;
                w.Add(i);
            }
            w.Sort((x, y) => lv.Tapes[y].Len.CompareTo(lv.Tapes[x].Len));
            return w;
        }

        /// <summary>Reels 3 "Which tape first?": tahtada yalnız TEK bant açılabilir, en az iki bant kapalı; kalan çözüm 3–5 hamle.</summary>
        private static (int level, int from) PickQuiz(int a, int b)
        {
            var list = new List<(int score, int level, int from, string info)>();
            for (int k = a; k <= Mathf.Min(b, TapeStage.Levels.Count); k++)
            {
                var lv = TapeStage.Levels[k - 1];
                if (lv.Freeze || lv.Locks.Count > 0 || lv.Zippers.Count > 0 || lv.Spools.Count > 0 || lv.Stones.Count > 0) continue;
                bool ice = false; foreach (var t in lv.Tapes) if (t.Ice > 0) ice = true;
                if (ice) continue;
                var s = TapeRules.NewGame(lv);
                for (int i = 0; i < lv.Solution.Count; i++)
                {
                    int left = lv.Solution.Count - i, t = TapeRules.IndexOf(lv, lv.Solution[i]);
                    if (left >= 3 && left <= 5 && t >= 0)
                    {
                        int free = 0, act = 0;
                        for (int j = 0; j < lv.Tapes.Count; j++) if (s.Active[j]) { act++; if (TapeRules.CanPeel(lv, s, j)) free++; }
                        bool drag = true; for (int j = i; j < lv.Solution.Count; j++) if (!Draggable(lv, s, lv.Solution[j])) drag = false;
                        if (free == 1 && drag && TapeRules.CanPeel(lv, s, t) && QuizWrong(lv, s).Count >= 2)
                            list.Add((act * 3 + (i == 0 ? 12 : 0) - left * 2, k, i, $"açık bant={act} kalan={left}"));
                    }
                    if (t < 0 || TapeRules.Tap(lv, s, t, lv.Solution[i].EndsWith("<")) == null) break;
                }
            }
            list.Sort((x, y) => y.score.CompareTo(x.score));
            for (int i = 0; i < Mathf.Min(8, list.Count); i++) Debug.Log($"[KatKat] tanıtım soru aday {list[i].level}@{list[i].from}: {list[i].score} {list[i].info}");
            return list.Count > 0 ? (list[0].level, list[0].from) : (a, 0);
        }

        /// <summary>8 sn soru beklemesi (kurguda baştan kırpılır), sonra doğru bant ve kurtarmaya kadar çözüm.</summary>
        private static IEnumerable<int> QuizScript(Ctx c)
        {
            var lv = c.St.LevelForTest;
            c.Clock = -1000f;
            for (int i = 0; i < _quizFrom; i++) { c.St.TapForTest(lv.Solution[i]); c.St.FastForward(); c.Clock += 5f; }
            c.Sfx.Clear();
            c.Clock = 0f;
            int right = TapeRules.IndexOf(lv, lv.Solution[_quizFrom]);
            var w = QuizWrong(lv, c.St.StateForTest);
            void Pos(string n, int t)
            {
                var g = c.St.GrabForTest(lv.Tapes[t].Id);
                c.Marks.Append(n).Append('\t').Append(Mathf.RoundToInt(g.x)).Append('\t').Append(Mathf.RoundToInt(g.y)).Append('\t').Append(lv.Tapes[t].Color).Append(':').Append(lv.Tapes[t].Len).Append('\n');
            }
            Pos("dogru", right); Pos("yanlis1", w[0]); Pos("yanlis2", w[1]);
            c.Pos = new Vector2(900f, 1960f); c.Alpha = 1f;
            foreach (var x in Hold(c, 8f)) yield return x;
            c.Mark("cevap");
            for (int i = _quizFrom; i < lv.Solution.Count; i++)
            {
                foreach (var x in Drag(c, lv.Solution[i], 0.9f, 0.8f, i == _quizFrom ? 0.6f : 0.4f)) yield return x;
                if (i == lv.Solution.Count - 1) break;
                for (int g = 0; g < 300 && c.St.BusyForTest; g++) { c.Step(); yield return 0; }
            }
            c.Mark("win");
            foreach (var x in Exit(c, 0.35f)) yield return x;
            foreach (var x in Hold(c, 5f)) yield return x;
        }

        private const int AsmrMoves = 5;

        /// <summary>Reels 2 "Sound ON": son 5 hamlesi uzun ve farklı renkte, son hamlede fok ya da kaplumbağa kurtaran bölüm.</summary>
        private static int PickAsmr(int a, int b)
        {
            var list = new List<(int score, int level, string info)>();
            for (int k = a; k <= Mathf.Min(b, TapeStage.Levels.Count); k++)
            {
                var lv = TapeStage.Levels[k - 1];
                if (lv.Freeze || lv.Locks.Count > 0 || lv.Zippers.Count > 0 || lv.Spools.Count > 0 || lv.Stones.Count > 0 || lv.Solution.Count < AsmrMoves) continue;
                bool ice = false; foreach (var t in lv.Tapes) if (t.Ice > 0) ice = true;
                if (ice) continue;
                var s = TapeRules.NewGame(lv);
                int from = lv.Solution.Count - AsmrMoves, len = 0;
                bool ok = true, friend = false;
                var colors = new HashSet<string>();
                string info = "";
                for (int i = 0; i < lv.Solution.Count && ok; i++)
                {
                    int t = TapeRules.IndexOf(lv, lv.Solution[i]);
                    if (i >= from)
                    {
                        if (!Draggable(lv, s, lv.Solution[i])) { ok = false; break; }
                        len += Mathf.Min(lv.Tapes[t].Len, 7);
                        colors.Add(lv.Tapes[t].Color.ToString());
                        info += lv.Tapes[t].Color + ":" + lv.Tapes[t].Len + " ";
                    }
                    var tr = TapeRules.Tap(lv, s, t, lv.Solution[i].EndsWith("<"));
                    if (tr == null) { ok = false; break; }
                    if (i == lv.Solution.Count - 1)
                        foreach (var l in tr.Rescued) foreach (var an in l) if (lv.Kinds[an] == "seal" || lv.Kinds[an] == "turtle") friend = true;
                }
                if (ok && friend) list.Add((len * 2 + colors.Count * 6, k, info));
            }
            list.Sort((x, y) => y.score.CompareTo(x.score));
            for (int i = 0; i < Mathf.Min(6, list.Count); i++) Debug.Log($"[KatKat] tanıtım asmr aday {list[i].level}: {list[i].score} {list[i].info}");
            return list.Count > 0 ? list[0].level : a;
        }

        /// <summary>Son 5 hamle yavaş ve ritimli; parmak hep görünür; kurtarmadan sonra 3 sn pay.</summary>
        private static IEnumerable<int> AsmrScript(Ctx c)
        {
            var lv = c.St.LevelForTest;
            int from = lv.Solution.Count - AsmrMoves;
            c.Clock = -1000f;
            for (int i = 0; i < from; i++) { c.St.TapForTest(lv.Solution[i]); c.St.FastForward(); c.Clock += 5f; }
            c.Sfx.Clear();
            c.Clock = 0f;
            c.Pos = c.St.GrabForTest(lv.Solution[from]) + new Vector2(120f, 190f);
            for (int i = from; i < lv.Solution.Count; i++)
            {
                c.Mark("move" + (i - from + 1));
                foreach (var x in Drag(c, lv.Solution[i], 0.9f, 0.85f, i == from ? 0.25f : 0.4f)) yield return x;
                if (i == lv.Solution.Count - 1) break;
                for (int g = 0; g < 300 && c.St.BusyForTest; g++) { c.Step(); yield return 0; }
            }
            c.Mark("win");
            foreach (var x in Exit(c, 0.35f)) yield return x;
            foreach (var x in Hold(c, 3f)) yield return x;
        }

        /// <summary>Yakın çekim kaynağı: parmak yok, canlı bantların arasında bekler (2160×3840).</summary>
        private static IEnumerable<int> IdleScript(Ctx c)
        {
            c.Alpha = 0f;
            foreach (var x in Hold(c, 9f)) yield return x;
        }

        /// <summary>Bölümün tamamı sakin tempoda; başta ve sonda 2 sn kurgu payı.</summary>
        private static IEnumerable<int> RescueScript(Ctx c)
        {
            var lv = c.St.LevelForTest;
            foreach (var x in Hold(c, 2f)) yield return x;
            c.Pos = c.St.GrabForTest(lv.Solution[0]) + new Vector2(240f, 380f);
            for (int i = 0; i < lv.Solution.Count; i++)
            {
                c.Mark("move" + (i + 1));
                foreach (var x in Drag(c, lv.Solution[i], 0.8f, 0.6f, i == 0 ? 0.6f : 0.45f)) yield return x;
                if (i == lv.Solution.Count - 1) { c.Mark("win"); foreach (var x in Exit(c, 0.35f)) yield return x; break; }
                foreach (var x in Hold(c, 0.3f)) yield return x;
                for (int g = 0; g < 300 && c.St.BusyForTest; g++) { c.Step(); yield return 0; }
            }
            foreach (var x in Hold(c, 9f)) yield return x;
        }

        private static int EnvInt(string k, int d) => int.TryParse(Environment.GetEnvironmentVariable(k), out int v) ? v : d;

        // ---- Bölüm seçimi --------------------------------------------------------------------------------------------------------
        private static bool Draggable(TapeLevel lv, TapeState s, string step)
        {
            if (step.Contains(":") || step.EndsWith("<")) return false;
            int t = TapeRules.IndexOf(lv, step);
            return t >= 0 && !lv.Tapes[t].Bidir && !lv.Tapes[t].Folded && !s.IsSpecial(t);
        }

        /// <summary>Çözümü sürükleyerek oynanabilir mi; her adımın soyduğu bant sayısı.</summary>
        private static List<int> Chains(TapeLevel lv, out bool allDrag) => Chains(lv, out allDrag, null);

        private static List<int> Chains(TapeLevel lv, out bool allDrag, List<int> rescued)
        {
            var s = TapeRules.NewGame(lv);
            var res = new List<int>();
            allDrag = true;
            foreach (var step in lv.Solution)
            {
                if (!Draggable(lv, s, step)) allDrag = false;
                var tr = TapeRules.Tap(lv, s, TapeRules.IndexOf(lv, step), step.EndsWith("<"));
                if (tr == null) { allDrag = false; break; }
                res.Add(tr.Peeled.Count);
                if (rescued != null) { int r = 0; foreach (var l in tr.Rescued) r += l.Count; rescued.Add(r); }
            }
            return res;
        }

        private static int PickHook(int a, int b)
        {
            int best = a, score = -1;
            for (int k = a; k <= Mathf.Min(b, TapeStage.Levels.Count); k++)
            {
                var lv = TapeStage.Levels[k - 1];
                var rs = new List<int>();
                var ch = Chains(lv, out bool all, rs);
                if (!all || ch.Count < 3 || lv.Freeze) continue;
                // Zincir uzunluğu + o adımda kurtarılan dost (kanca: zincir ve kurtarma birlikte).
                int m = 0; for (int i = 0; i < ch.Count - 1; i++) m = Mathf.Max(m, ch[i] * 2 + rs[i] * 3);
                if (m > score) { score = m; best = k; }
            }
            return best;
        }

        private static int PickFlow(int a, int b)
        {
            int best = a, score = -1;
            for (int k = a; k <= Mathf.Min(b, TapeStage.Levels.Count); k++)
            {
                var lv = TapeStage.Levels[k - 1];
                var ch = Chains(lv, out bool all);
                if (!all || ch.Count < 4 || ch.Count > 6 || lv.Freeze) continue;
                int sum = 0; foreach (var c in ch) sum += c;
                int sc = sum * 10 + lv.Animals.Count;
                if (sc > score) { score = sc; best = k; }
            }
            return best;
        }

        private static int PickThink(int a, int b)
        {
            for (int k = a; k <= Mathf.Min(b, TapeStage.Levels.Count); k++)
            {
                var lv = TapeStage.Levels[k - 1];
                var ch = Chains(lv, out bool all);
                if (!all || ch.Count < 4 || lv.Freeze) continue;
                if (Blocked(lv, TapeRules.NewGame(lv)) >= 0) return k;
            }
            return a;
        }

        /// <summary>Şu an soyulamayan, sürüklenebilir, uzun bir bant (yanlış deneme için).</summary>
        private static int Blocked(TapeLevel lv, TapeState s)
        {
            int pick = -1, len = 0;
            for (int i = 0; i < lv.Tapes.Count; i++)
            {
                var t = lv.Tapes[i];
                if (!s.Active[i] || t.Bidir || t.Folded || s.IsSpecial(i) || TapeRules.CanPeel(lv, s, i)) continue;
                if (lv.Locks.Count > 0 && TapeRules.LockedBy(lv, s, i) >= 0) continue;
                if (TapeRules.Top(lv, s, t.Start) != i) continue;
                if (t.Len > len) { len = t.Len; pick = i; }
            }
            return pick;
        }

        // ---- Sahne düzeni ----------------------------------------------------------------------------------------------------------
        private sealed class Ctx
        {
            public TapeStage St;
            public GameController Gc;
            public Vector2 Pos = new Vector2(900f, 1500f);
            public float Press, Alpha, Ring = -1f;
            public float Clock;
            public int Frame;
            public readonly StringBuilder Sfx = new StringBuilder();
            public readonly StringBuilder Marks = new StringBuilder();
            public void Mark(string name) => Marks.Append(name).Append('\t').Append(Frame).Append('\n');

            public void Step()
            {
                St.TrailerFingerForTest(Pos, Press, Alpha, Ring < 0f ? 0f : Ring);
                St.Tick(1f / 60f);
                if (Fps < 60f) St.Tick(1f / 60f);
                Clock += 1f / Fps;
                Frame++;
            }
        }

        private static TapeStage Open(GameController gc, int n)
        {
            GameController.ToursOverride = false;
            gc.StartV1(GameController.TapeSlot + n - 1);
            var st = gc.TapeStageForTest;
            st.TrailerModeForTest();
            st.Tick(0.1f);
            st.FastForward();
            return st;
        }

        private static void Level(string name, int n, float maxSec, Func<Ctx, IEnumerable<int>> script)
        {
            string dir = Path.Combine(Root, name);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            var ctx = new Ctx();
            TapeStage.SoundClockForTest = () => ctx.Clock;
            IEnumerator<int> it = null;
            bool done = false;
            int frames = Mathf.CeilToInt(maxSec * Fps);
            GameCapture.FramesPublic(Sub + "/" + name + "/f", W, H, gc =>
            {
                ctx.Gc = gc;
                ctx.St = Open(gc, n);
                ctx.St.Sound = (s, a, v) => ctx.Sfx.Append(ctx.Clock.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append('\t').Append(s).Append('\t').Append(v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
                it = script(ctx).GetEnumerator();
            }, frames, (gc, f) =>
            {
                if (!done && !it.MoveNext())
                {
                    done = true;
                    File.WriteAllText(Path.Combine(dir, "end.txt"), ctx.Frame.ToString());
                    Debug.Log($"[KatKat] tanıtım {name}: bitti kare {ctx.Frame}");
                }
                if (done) { ctx.Alpha = 0f; ctx.Step(); }
            });
            TapeStage.SoundClockForTest = null;
            if (!done) File.WriteAllText(Path.Combine(dir, "end.txt"), frames.ToString());
            File.WriteAllText(Path.Combine(dir, "sfx.tsv"), ctx.Sfx.ToString());
            File.WriteAllText(Path.Combine(dir, "marks.tsv"), ctx.Marks.ToString());
        }

        // ---- Parmak hareketleri ------------------------------------------------------------------------------------------------------
        private static float ES(float p) => p < 0.5f ? 4f * p * p * p : 1f - Mathf.Pow(-2f * p + 2f, 3f) / 2f;

        private static IEnumerable<int> Hold(Ctx c, float sec)
        {
            int n = Mathf.RoundToInt(sec * Fps);
            for (int i = 0; i < n; i++)
            {
                if (c.Ring >= 0f) { c.Ring += 1f / (0.35f * Fps); if (c.Ring > 1f) c.Ring = -1f; }
                c.Step();
                yield return 0;
            }
        }

        private static IEnumerable<int> MoveTo(Ctx c, Vector2 to, float sec, float alphaTo = 1f)
        {
            var from = c.Pos;
            float a0 = c.Alpha;
            int n = Mathf.Max(1, Mathf.RoundToInt(sec * Fps));
            // Hafif yay: düz çizgi yerine elin kavisli gelişi.
            var mid = (from + to) / 2f + new Vector2(0f, -Mathf.Min(120f, (to - from).magnitude * 0.18f));
            for (int i = 1; i <= n; i++)
            {
                float p = ES(i / (float)n);
                var q1 = Vector2.Lerp(from, mid, p);
                var q2 = Vector2.Lerp(mid, to, p);
                c.Pos = Vector2.Lerp(q1, q2, p);
                c.Alpha = Mathf.Lerp(a0, alphaTo, Mathf.Clamp01(i / (n * 0.6f)));
                c.Press = 0f;
                c.Step();
                yield return 0;
            }
        }

        private static IEnumerable<int> PressDown(Ctx c, float sec = 0.12f)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(sec * Fps));
            c.Ring = 0f;
            for (int i = 1; i <= n; i++) { c.Press = i / (float)n; c.Step(); yield return 0; }
        }

        private static IEnumerable<int> Release(Ctx c, float sec = 0.12f)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(sec * Fps));
            for (int i = 1; i <= n; i++) { c.Press = 1f - i / (float)n; c.Step(); yield return 0; }
        }

        /// <summary>Bandı tutup sürükler; <paramref name="frac"/> yarıyı geçerse soyulur, geçmezse geri yapışır.</summary>
        private static IEnumerable<int> Drag(Ctx c, string id, float frac, float sec, float moveSec = 0.38f)
        {
            foreach (var x in MoveTo(c, c.St.GrabForTest(id), moveSec)) yield return x;
            foreach (var x in PressDown(c)) yield return x;
            string before = Sig(c.St);
            c.St.DragBeginForTest(id);
            int n = Mathf.Max(1, Mathf.RoundToInt(sec * Fps));
            for (int i = 1; i <= n; i++)
            {
                float p = i / (float)n;
                float f = frac * (1f - Mathf.Pow(1f - p, 2.2f));
                c.St.DragToForTest(f);
                var fp = c.St.DragFingerForTest(f);
                if (fp.HasValue) c.Pos = fp.Value;
                if (c.Ring >= 0f) { c.Ring += 1f / (0.35f * Fps); if (c.Ring > 1f) c.Ring = -1f; }
                c.Step();
                yield return 0;
            }
            c.St.DragEndForTest();
            foreach (var x in Release(c)) yield return x;
            // Sürükleme kabul edilmediyse (ör. buzlu bant) aynı banda dokun.
            if (Sig(c.St) == before && !c.St.BusyForTest)
            {
                Debug.Log("[KatKat] tanıtım: sürükleme tutmadı, dokunuş " + id);
                foreach (var x in PressDown(c, 0.1f)) yield return x;
                c.St.TapForTest(id);
                foreach (var x in Release(c, 0.1f)) yield return x;
            }
        }

        private static string Sig(TapeStage st)
        {
            var s = st.StateForTest;
            var b = new StringBuilder();
            foreach (var a in s.Active) b.Append(a ? '1' : '0');
            foreach (var i in s.Ice) b.Append(i);
            return b.ToString();
        }

        private static IEnumerable<int> Exit(Ctx c, float sec = 0.3f)
        {
            foreach (var x in MoveTo(c, c.Pos + new Vector2(140f, 260f), sec, 0f)) yield return x;
        }

        // ---- Senaryolar ----------------------------------------------------------------------------------------------------------------
        /// <summary>Kanca: en uzun zincire kadar sessizce geç; parmak girer, bandı soyar, zincir.</summary>
        private static IEnumerable<int> HookScript(Ctx c)
        {
            var lv = c.St.LevelForTest;
            var rs = new List<int>();
            var ch = Chains(lv, out _, rs);
            int best = 0;
            for (int i = 0; i < ch.Count - 1; i++) if (ch[i] * 2 + rs[i] * 3 > ch[best] * 2 + rs[best] * 3) best = i;
            c.Clock = -1000f;
            for (int i = 0; i < best; i++) { c.St.TapForTest(lv.Solution[i]); c.St.FastForward(); c.Clock += 5f; }
            c.Sfx.Clear();
            c.Clock = 0f;
            c.Pos = c.St.GrabForTest(lv.Solution[best]) + new Vector2(260f, 420f);
            foreach (var x in Hold(c, 0.25f)) yield return x;
            foreach (var x in Drag(c, lv.Solution[best], 0.85f, 0.55f, 0.45f)) yield return x;
            foreach (var x in Exit(c)) yield return x;
            foreach (var x in Hold(c, 2.2f)) yield return x;
        }

        /// <summary>Akış: kolay bölümün tamamı, ritimli soymalar, zafer kartı.</summary>
        private static IEnumerable<int> FlowScript(Ctx c)
        {
            var lv = c.St.LevelForTest;
            c.Pos = c.St.GrabForTest(lv.Solution[0]) + new Vector2(240f, 380f);
            foreach (var x in Hold(c, 0.2f)) yield return x;
            for (int i = 0; i < lv.Solution.Count; i++)
            {
                foreach (var x in Drag(c, lv.Solution[i], 0.8f, 0.42f, i == 0 ? 0.4f : 0.3f)) yield return x;
                foreach (var x in Hold(c, 0.32f)) yield return x;
                // Zincir sürerken bekle (meşgulken yeni sürükleme alınmaz).
                for (int g = 0; g < 90 && c.St.BusyForTest; g++) { c.Step(); yield return 0; }
            }
            foreach (var x in Exit(c)) yield return x;
            foreach (var x in Hold(c, 3.4f)) yield return x;
        }

        /// <summary>Düşün: yanlış bant engele takılır, geri yapışır; parmak durur, doğru sırayı bulur.</summary>
        private static IEnumerable<int> ThinkScript(Ctx c)
        {
            var lv = c.St.LevelForTest;
            int wrong = Environment.GetEnvironmentVariable("KATKAT_TRAILER_WRONG") == "1" ? Blocked(lv, c.St.StateForTest) : -1;
            c.Pos = new Vector2(860f, 1550f);
            foreach (var x in Hold(c, 0.2f)) yield return x;
            if (wrong >= 0)
            {
                foreach (var x in Drag(c, lv.Tapes[wrong].Id, 0.45f, 0.45f, 0.45f)) yield return x;
                foreach (var x in Hold(c, 0.5f)) yield return x;
                foreach (var x in MoveTo(c, c.Pos + new Vector2(30f, 90f), 0.35f)) yield return x;
                foreach (var x in Hold(c, 0.25f)) yield return x;
            }
            int steps = Mathf.Min(lv.Solution.Count, 3);
            for (int i = 0; i < steps; i++)
            {
                foreach (var x in Drag(c, lv.Solution[i], 0.8f, 0.42f, 0.32f)) yield return x;
                foreach (var x in Hold(c, 0.3f)) yield return x;
                for (int g = 0; g < 90 && c.St.BusyForTest; g++) { c.Step(); yield return 0; }
            }
            foreach (var x in Exit(c)) yield return x;
            foreach (var x in Hold(c, 0.6f)) yield return x;
        }

        // ---- Harita ve akvaryum ------------------------------------------------------------------------------------------------------
        private static void MapScene()
        {
            string dir = Path.Combine(Root, "s4_harita");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            int frames = Mathf.RoundToInt(3.2f * Fps);
            GameCapture.FramesPublic(Sub + "/s4_harita/f", W, H, gc => { gc.ShowTapeMapForTest(6); gc.TapeMapForTest.Tick(0.4f); }, frames, (gc, f) =>
            {
                float p = ES(Mathf.Clamp01(f / (frames - 1f)));
                gc.TapeMapForTest.SetPosition(Mathf.Lerp(4f, 128f, p));
                gc.TapeMapForTest.Tick(1f / Fps);
            });
            File.WriteAllText(Path.Combine(dir, "end.txt"), frames.ToString());
            File.WriteAllText(Path.Combine(dir, "sfx.tsv"), "");
        }

        /// <summary>Ana sayfa canlılık önizlemesi: baloncuk, göz kırpan penguen, ışıltılı taş ve altın, kalp atışı (6 sn).</summary>
        private static void HomeScene()
        {
            string dir = Path.Combine(Root, "s0_ana");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            int frames = Mathf.RoundToInt(6f * Fps);
            GameCapture.FramesPublic(Sub + "/s0_ana/f", W, H, gc => { gc.ShowTapeMapForTest(23); gc.TapeMapForTest.Tick(0.4f); }, frames, (gc, f) => gc.TapeMapForTest.Tick(1f / Fps));
            File.WriteAllText(Path.Combine(dir, "end.txt"), frames.ToString());
        }

        private static void AquariumScene()
        {
            string dir = Path.Combine(Root, "s5_akvaryum");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            int frames = Mathf.RoundToInt(2.6f * Fps);
            var demo = new Dictionary<string, int> { { "penguin", 24 }, { "seal", 15 }, { "otter", 12 }, { "turtle", 18 }, { "clownfish", 9 }, { "puffin", 7 }, { "seahorse", 6 }, { "dolphin", 4 }, { "octopus", 3 }, { "axolotl", 2 } };
            GameCapture.FramesPublic(Sub + "/s5_akvaryum/f", W, H, gc => { gc.ShowTapeMapForTest(60); gc.ShowAquariumForTest(demo); }, frames, (gc, f) => gc.AquariumForTest.Tick(1f / Fps));
            File.WriteAllText(Path.Combine(dir, "end.txt"), frames.ToString());
            File.WriteAllText(Path.Combine(dir, "sfx.tsv"), "");
        }
    }
}
