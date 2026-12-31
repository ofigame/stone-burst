using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KatKat.Game;
using KatKat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-28 kaynak denetimi (kullanıcı: "ios boyutu çok yüksek, eski oyundan kalıntılar mı var" → "önce temizle"):
    /// bant oyununun bütün sayfalarını, pencerelerini ve 500 bölümün açılışını (her 10 bölümde bir zafer akışıyla) kurar; her
    /// adımda bellekteki Resources varlıklarını toplar. Çıktı Logs/kaynak_kullanilan.txt ve Logs/kaynak_kullanilmayan.txt
    /// (Resources altında hiç yüklenmeyen dosyalar, boyutlarıyla).
    /// Komut: Unity -batchmode -executeMethod KatKat.EditorTools.ResourceAudit.RunBatch
    /// </summary>
    public static class ResourceAudit
    {
        private static readonly HashSet<string> Used = new HashSet<string>();

        public static void RunBatch()
        {
            int code = 0;
            try { Run(); }
            catch (Exception e) { Debug.LogError("[KatKat] kaynak denetimi hata: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        private static void Collect()
        {
            foreach (var o in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
            {
                if (!o) continue;
                string p = AssetDatabase.GetAssetPath(o);
                if (!string.IsNullOrEmpty(p) && p.Contains("/Resources/")) Used.Add(p);
            }
        }

        private static TapeStage Open(GameController gc, int n)
        {
            GameController.ToursOverride = false;
            gc.StartV1(GameController.TapeSlot + n - 1);
            var st = gc.TapeStageForTest;
            st.Tick(0.1f);
            st.FastForward();
            return st;
        }

        private static void Run(TapeStage st, float sec) { for (int k = 0; k < Mathf.CeilToInt(sec * 30f); k++) st.Tick(1f / 30f); }

        private static void Win(TapeStage st)
        {
            foreach (var id in st.LevelForTest.Solution) { st.TapForTest(id); st.FastForward(); }
            Run(st, 4f);
        }

        private static void S(string name, Action<GameController> act)
            => GameCapture.ShotPublic("denetim/" + name + ".png", 216, 468, gc => { Collect(); act(gc); Collect(); });

        private static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory("Logs/captures/denetim");
            var aq = new Dictionary<string, int> { { "penguin", 24 }, { "seal", 15 }, { "otter", 12 }, { "turtle", 18 }, { "clownfish", 9 }, { "puffin", 7 }, { "seahorse", 6 }, { "dolphin", 4 }, { "octopus", 3 }, { "axolotl", 2 }, { "pufferfish", 2 }, { "manta", 1 }, { "whale", 1 } };
            S("harita", gc => { gc.ShowTapeMapForTest(23); gc.TapeMapForTest.Tick(1f); });
            S("akvaryum", gc => { gc.ShowTapeMapForTest(60); gc.ShowAquariumForTest(aq); gc.AquariumForTest.Tick(1.2f); });
            S("akvaryum_bos", gc => { gc.ShowTapeMapForTest(1); gc.ShowAquariumForTest(new Dictionary<string, int>()); gc.AquariumForTest.Tick(1.2f); });
            S("bolumler", gc => { gc.ShowTapeMapForTest(6); gc.TapeMapForTest.Tick(0.4f); for (int p = 0; p < 5; p++) gc.ShowTapeLevelsForTest(p); });
            foreach (var w in new[] { "kalp", "kalp_yok", "kalp_kapi", "ayarlar", "bolgeler", "paket", "magaza", "siralama", "dil", "hesap_sil", "ad" })
            {
                string ww = w;
                S("pop_" + ww, gc => { gc.ShowTapeMapForTest(260); gc.TapeMapForTest.Tick(0.4f); gc.TapePopupForTest(ww); });
            }
            S("duraklat", gc => { var st = Open(gc, 6); st.PauseForTest(); Run(st, 0.6f); });
            foreach (var key in new[] { "heat", "scissors", "extra" })
            {
                string kk = key;
                S("al_" + kk, gc => { var st = Open(gc, 6); st.GoldNow = () => 999; st.ShowBuyForTest(kk); Run(st, 0.6f); });
            }
            S("kaybet", gc =>
            {
                var st = Open(gc, 10);
                var lv = st.LevelForTest;
                for (int guard = 0; guard < 30 && !st.SheetOpenForTest; guard++)
                {
                    var state = st.StateForTest;
                    if (KatKat.Levels.TapeRules.Over(lv, state)) break;
                    int pick = -1;
                    for (int i = lv.Tapes.Count - 1; i >= 0 && pick < 0; i--)
                        if (KatKat.Levels.TapeRules.CanPeel(lv, state, i) && !lv.Solution.Contains(lv.Tapes[i].Id)) pick = i;
                    for (int i = 0; i < lv.Tapes.Count && pick < 0; i++) if (KatKat.Levels.TapeRules.CanPeel(lv, state, i)) pick = i;
                    if (pick < 0) break;
                    st.TapForTest(lv.Tapes[pick].Id);
                    st.FastForward();
                }
                Run(st, 2.5f);
            });
            // 2026-12-31: Kurtarma Merkezi (adalar, şehir, kurulum), patron, günlük sandık, sıralama, akvaryumdan dönüş.
            void Map(RescueHome h, float sec) { for (float q = 0f; q < sec; q += 1f / 30f) h.Tick(1f / 30f); }
            foreach (int m in new[] { 0, 3, 7, 12, 15, 16, 24, 38, 48, MapArt.Order.Length - 1 })
            {
                int q = m;
                S("merkez_" + q, gc => { var h = gc.MapForTest(q); Map(h, 0.6f); h.TapForTest(MapArt.Order[q]); Map(h, 0.3f); h.PressBuildForTest(); Map(h, 6f); });
            }
            S("merkez_bitti", gc => Map(gc.MapForTest(MapArt.Order.Length), 4f));
            foreach (int b in new[] { 25, 50 })
            {
                int bb = b;
                S("patron_" + bb, gc => { var st = Open(gc, bb); st.WinAutoAd = false; var sol = st.LevelForTest.Solution; for (int q = 0; q < sol.Count; q++) { st.TapForTest(sol[q]); if (q < sol.Count - 1) st.FastForward(); } Run(st, 9f); });
            }
            for (int d = 1; d <= 7; d++) { int dd = d; S("gunluk_" + dd, gc => { gc.ShowTapeMapForTest(60); gc.DailyForCapture(dd, false); Collect(); gc.DailyForCapture(dd, true); }); }
            foreach (int n in new[] { 6, 30, 70, 420, 470 }) { int nn = n; S("sira_" + nn, gc => { GameController.DevLeaderboardSample = true; GameController.CountryOverride = "TR"; gc.RescueSeedForTest(); gc.ShowRanking(); gc.RankPageForTest(nn, true); }); }
            int fz = -1;
            for (int k = 0; k < TapeStage.Levels.Count && fz < 0; k++) if (TapeStage.Levels[k].Freeze) fz = k + 1;
            if (fz > 0) S("sure_doldu", gc => { var st = Open(gc, fz); st.FreezeOutForTest(); Run(st, 2.5f); });
            // 500 bölüm: her bölümün açılışı; her 10 bölümde bir ve taşlı/canlılı ilk bölümlerde zafer akışı.
            int total = TapeStage.Levels.Count;
            for (int b = 1; b <= total; b += 50)
            {
                int b0 = b;
                S("bolum_" + b0.ToString("000"), gc =>
                {
                    for (int n = b0; n < b0 + 50 && n <= total; n++)
                    {
                        var st = Open(gc, n);
                        Run(st, 0.5f);
                        if (n % 10 == 3 || TapeStage.Levels[n - 1].Stones.Count > 0 && n % 5 == 0) Win(st);
                        Collect();
                    }
                });
            }
            Report();
        }

        private static void Report()
        {
            var used = Used.OrderBy(p => p).ToList();
            File.WriteAllLines("Logs/kaynak_kullanilan.txt", used);
            var usedSet = new HashSet<string>(used.Select(p => p.Replace('\\', '/')));
            var lines = new List<string>();
            long sum = 0;
            foreach (var f in Directory.GetFiles("Assets/KatKat/Resources", "*", SearchOption.AllDirectories))
            {
                string p = f.Replace('\\', '/');
                if (p.EndsWith(".meta")) continue;
                if (usedSet.Contains(p)) continue;
                long len = new FileInfo(f).Length;
                sum += len;
                lines.Add(len + "\t" + p);
            }
            lines.Sort((a, b) => long.Parse(b.Split('\t')[0]).CompareTo(long.Parse(a.Split('\t')[0])));
            lines.Insert(0, "# hiç yüklenmeyen: " + (lines.Count) + " dosya, " + (sum / 1048576) + " MB (kaynak dosya boyutu)");
            File.WriteAllLines("Logs/kaynak_kullanilmayan.txt", lines);
            Debug.Log("[KatKat] kaynak denetimi: kullanılan " + used.Count + ", kullanılmayan " + (lines.Count - 1));
        }
    }
}
