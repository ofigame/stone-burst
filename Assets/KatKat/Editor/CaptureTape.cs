using System.Collections.Generic;
using System;
using System.IO;
using KatKat.Game;
using KatKat.UI;
using UnityEditor;
using UnityEngine;
using UnityEditor.SceneManagement;

namespace KatKat.EditorTools
{
    /// <summary>2026-12-22 Bant Kurtarma (Test listesi): her bölümün açılışı, L04 zincir anları, L10 ara durum, zafer ve kaybetme kartı.
    /// Komut: Unity -batchmode -executeMethod KatKat.EditorTools.CaptureTape.RunBatch → Logs/captures/bant/*.png</summary>
    public static class CaptureTape
    {
        private const int W = 1080, H = 2340;

        public static void RunBatch()
        {
            int code = 0;
            try { Run(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[KatKat] bant yakalama hata: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        internal static TapeStage Open(GameController gc, int n)
        {
            GameController.ToursOverride = false;
            gc.StartV1(GameController.TapeSlot + n - 1);
            var st = gc.TapeStageForTest;
            st.Tick(0.1f);
            st.FastForward();
            return st;
        }

        /// <summary>Tam kareler + son kısmi adım (F17: kayan nokta birikimi bir kare fazla ilerletiyordu).</summary>
        private static void MapRun(RescueHome h, float sec) { for (float z = 0f; z < sec; z += 1f / 60f) h.Tick(1f / 60f); }

        private static void Run(TapeStage st, float sec)
        {
            int n = Mathf.FloorToInt(sec * 60f + 1e-4f);
            for (int k = 0; k < n; k++) st.Tick(1f / 60f);
            float rest = sec - n / 60f;
            if (rest > 1e-5f) st.Tick(rest);
        }

        private static void G(string name, Action<GameController> act) => GameCapture.ShotPublic("bant/" + name + ".png", W, H, act);

        private static float PullAt(TapeStage st, string id)
        {
            var lv = st.LevelForTest;
            var t = lv.Tapes[KatKat.Levels.TapeRules.IndexOf(lv, id)];
            return (6f + 2f * t.Len) / 60f;
        }

        /// <summary>Fiziksel sarılma oranı f için çekiş süresinin oranı (Bezier .32,.02,.22,1 tersi; 14 px gerilim payı).</summary>
        private static float PhysT(TapeStage st, string id, float f)
        {
            var lv = st.LevelForTest;
            var t = lv.Tapes[KatKat.Levels.TapeRules.IndexOf(lv, id)];
            float L = 150f * t.Len - 15f, e = Mathf.Clamp01((f * L - 14f) / (L - 14f));
            float lo = 0f, hi = 1f;
            for (int k = 0; k < 30; k++)
            {
                float m = (lo + hi) / 2f;
                if (KatKat.UI.GlassArt.Bezier(0.32f, 0.02f, 0.22f, 1f, m) < e) lo = m; else hi = m;
            }
            return (lo + hi) / 2f;
        }

        /// <summary>Mağaza görselleri (2026-12-25): KATKAT_TAPE_STORE=1080x1920,1290x2796 …; KATKAT_TAPE_STORE_LV=bölüm listesi (oyun anı).
        /// Oyun anı: çözümde en uzun zincire kadar hızlı geçer, o bandı çeker, 0,45 s sonra çeker.</summary>
        private static void Store()
        {
            string sizes = System.Environment.GetEnvironmentVariable("KATKAT_TAPE_STORE");
            string lvs = System.Environment.GetEnvironmentVariable("KATKAT_TAPE_STORE_LV") ?? "";
            string extra = System.Environment.GetEnvironmentVariable("KATKAT_TAPE_STORE_EXTRA") ?? "harita,akvaryum,kazan,bolgeler";
            float at = float.TryParse(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_STORE_AT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float av) ? av : 0.45f;
            foreach (var sz in sizes.Split(','))
            {
                var wh = sz.Split('x');
                int w = int.Parse(wh[0]), h = int.Parse(wh[1]);
                // KATKAT_TAPE_SAFE=x,y,w,h (0..1, alttan): cihaz güvenli alanı (ör. iPhone çentiği) taklidi.
                Rect? safe = null;
                var sf = System.Environment.GetEnvironmentVariable("KATKAT_TAPE_SAFE");
                if (!string.IsNullOrEmpty(sf))
                {
                    var q = Array.ConvertAll(sf.Split(','), x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture));
                    safe = new Rect(q[0], q[1], q[2], q[3]);
                }
                void S(string name, Action<GameController> act) => GameCapture.ShotPublic("magaza/" + sz + "/" + name + ".png", w, h, safe, act);
                foreach (var l in lvs.Split(','))
                {
                    if (!int.TryParse(l, out int n)) continue;
                    int nn = n;
                    S("oyun_" + nn.ToString("000"), gc =>
                    {
                        var st = Open(gc, nn);
                        var lv = st.LevelForTest;
                        var sol = lv.Solution;
                        var sim = st.StateForTest.Clone();
                        int best = 0, bestN = -1;
                        for (int i = 0; i < sol.Count; i++)
                        {
                            string id = sol[i].TrimEnd('<');
                            var tr = KatKat.Levels.TapeRules.Tap(lv, sim, KatKat.Levels.TapeRules.IndexOf(lv, id), sol[i].EndsWith("<"));
                            if (tr == null) break;
                            if (tr.Peeled.Count > bestN && i < sol.Count - 1) { bestN = tr.Peeled.Count; best = i; }
                        }
                        for (int i = 0; i < best; i++) { st.TapForTest(sol[i]); st.FastForward(); }
                        Run(st, 0.6f);
                        st.TapForTest(sol[best]);
                        Run(st, at);
                    });
                }
                foreach (var e in extra.Split(','))
                {
                    switch (e)
                    {
                        case "merkez": // Takımadalar: her yapının kurulumu (iniş, toz, sihir, ada geçişi), hedef kartının dört durumu, onay kartı
                            for (int pc = 0; pc < 16; pc++)
                            {
                                int q = pc;
                                float tt = new[] { 1.05f, 2.1f, 2.75f, 4.7f }[q % 4];
                                S("merkez_" + (q + 1).ToString("00"), gc => { var rh = gc.MapForTest(q); MapRun(rh, 0.6f); rh.TapForTest(KatKat.UI.MapArt.Order[q]); MapRun(rh, 0.3f); rh.PressBuildForTest(); MapRun(rh, tt); });
                            }
                            goto case "hedef";
                        case "sehir": // Adalardan şehre yolculuk, semtlerin aşamaları, kurulum ve gezinme
                            foreach (var v in new[] { 0.5f, 1.4f, 2.1f, 2.7f, 3.4f }) { var q = v; S("sehir_gecis_" + Mathf.RoundToInt(q * 10f).ToString("00"), gc => { var rh = gc.MapForTest(15); MapRun(rh, 0.6f); rh.TapForTest(KatKat.UI.MapArt.Order[15]); MapRun(rh, 0.3f); rh.PressBuildForTest(); MapRun(rh, 3.4f + q); }); }
                            foreach (var dd in KatKat.UI.MapArt.City)
                            {
                                int a = dd.First, n = dd.Rows.Length;
                                foreach (int k in new[] { 0, n / 2, n }) { int q = a + k; S("sehir_" + dd.Id + "_" + k.ToString("00"), gc => MapRun(gc.MapForTest(q), 1.2f)); }
                                foreach (int k in new[] { 0, 1, n - 1 }) { int q = a + k; float when = k == 0 ? 1.05f : k == 1 ? 2.75f : 2.1f; S("sehir_" + dd.Id + "_kur" + k, gc => { var rh = gc.MapForTest(q); MapRun(rh, 0.6f); rh.TapForTest(KatKat.UI.MapArt.Order[q]); MapRun(rh, 0.3f); rh.PressBuildForTest(); MapRun(rh, when); }); }
                                if (a > 16) foreach (var v in new[] { 0.2f, 0.9f, 1.5f, 2.2f }) { var q = v; S("sehir_" + dd.Id + "_gecis" + Mathf.RoundToInt(q * 10f).ToString("00"), gc => { var rh = gc.MapForTest(a - 1); MapRun(rh, 0.6f); rh.TapForTest(KatKat.UI.MapArt.Order[a - 1]); MapRun(rh, 0.3f); rh.PressBuildForTest(); MapRun(rh, 3.4f + q); }); }
                                S("sehir_" + dd.Id + "_uzak", gc => { var rh = gc.MapForTest(a + n); MapRun(rh, 0.6f); rh.Map.LookForTest(new Vector2(0f, -1900f), 0.24f); MapRun(rh, 0.2f); });
                                S("sehir_" + dd.Id + "_yakin", gc => { var rh = gc.MapForTest(a + n); MapRun(rh, 0.6f); rh.Map.LookForTest(new Vector2(-250f, dd.Ground[0].y + 50f), 0.8f); MapRun(rh, 0.2f); });
                            }
                            break;
                        case "final": // Son yapıdan sonraki gösteri
                            foreach (var v in new[] { 0.6f, 1.4f, 2.6f, 5f, 7f, 9.6f }) { var q = v; S("final_" + Mathf.RoundToInt(q * 10f).ToString("00"), gc => { int z = KatKat.UI.MapArt.Order.Length - 1; var rh = gc.MapForTest(z); MapRun(rh, 0.6f); rh.TapForTest(KatKat.UI.MapArt.Order[z]); MapRun(rh, 0.3f); rh.PressBuildForTest(); MapRun(rh, 3.42f + q); }); }
                            break;
                        case "gezinme": // açık adalara bakış, dış pay ve en uzak görünüm
                            foreach (var q in new[] { (0, 0, 0f), (0, 9, 0.38f), (5, 0, 0f), (5, 1, 0f), (5, 9, 0.38f), (9, 0, 0f), (9, 2, 0f), (9, 9, 0.3f), (14, 0, 0f), (14, 9, 0.29f) })
                            {
                                var t = q;
                                S("gez_" + t.Item1.ToString("00") + "_" + t.Item2, gc =>
                                {
                                    var rh = gc.MapForTest(t.Item1); MapRun(rh, 0.6f);
                                    var at = t.Item2 == 9 ? new Vector2(-2000f, -4000f) : new Vector2(KatKat.UI.MapArt.Cam.rows[t.Item2].x, KatKat.UI.MapArt.Cam.rows[t.Item2].y);
                                    rh.Map.LookForTest(at, t.Item3); MapRun(rh, 0.2f);
                                });
                            }
                            break;
                        case "hedef":
                            foreach (int n in new[] { 0, 3, 7, 12 }) { int q = n; S("hedef_hazir_" + q.ToString("00"), gc => MapRun(gc.MapForTest(q), 0.9f)); }
                            S("hedef_eksik", gc => MapRun(gc.MapForTest(1, 3), 0.9f));
                            S("hedef_kilitli", gc => { var rh = gc.MapForTest(8, 240, false); MapRun(rh, 0.6f); rh.TapForTest(KatKat.UI.MapArt.Order[8]); MapRun(rh, 0.6f); });
                            S("kart_sehir", gc => { var rh = gc.MapForTest(48, 155); MapRun(rh, 0.6f); rh.TapForTest(KatKat.UI.MapArt.Order[48]); MapRun(rh, 0.9f); });
                            S("kart_alt", gc => { var rh = gc.MapForTest(38, 155); MapRun(rh, 0.6f); rh.TapForTest(KatKat.UI.MapArt.Order[38]); MapRun(rh, 0.9f); });
                            S("hedef_bitti", gc => MapRun(gc.MapForTest(KatKat.UI.MapArt.Order.Length), 0.9f));
                            S("onay_acik", gc => { var rh = gc.MapForTest(5); MapRun(rh, 0.6f); rh.TapForTest(KatKat.UI.MapArt.Order[5]); MapRun(rh, 0.5f); });
                            S("onay_eksik", gc => { var rh = gc.MapForTest(8, 7); MapRun(rh, 0.6f); rh.TapForTest(KatKat.UI.MapArt.Order[8]); MapRun(rh, 0.5f); });
                            S("onay_el", gc => { var rh = gc.MapForTest(0); MapRun(rh, 1.75f); });
                            break;
                        case "sira": // Sıralama: liste, sırasız, yükleniyor, hata, boş, giriş gerekli (yalnız düzen; örnek kayıtlar)
                            foreach (var sw in new[] { "liste", "sirasiz", "yukleniyor", "hata", "bos", "giris", "kilit", "yuksel" })
                            {
                                string ww = sw;
                                S("sira_" + ww, gc =>
                                {
                                    GameController.DevLeaderboardSample = false; GameController.CountryOverride = "TR";
                                    GameController.LeaderboardProvider = new RankStub { Mode = ww };
                                    gc.RescueSeedForTest();
                                    gc.Menu.NeedsSignIn = () => ww == "giris";
                                    GameController.RankIdentity = new RankStubIdentity();
                                    GameController.RankDoneForTest = 30;
                                    gc.ShowRanking();
                                    GameController.RankDoneForTest = 0;
                                    if (ww == "kilit" || ww == "yuksel") gc.RankPageForTest(ww == "kilit" ? 6 : 30, ww == "yuksel");
                                    GameController.RankIdentity = null;
                                    GameController.LeaderboardProvider = null;
                                });
                            }
                            break;
                        // 2027-01-01 mağaza seti: adalar, şehir ve reklam teklifsiz çok canlılı zafer.
                        case "vitrin":
                            foreach (var z in new[] { 34, 44 }) { int q = z; S("adalar" + q, gc => { var rh = gc.MapForTest(14); MapRun(rh, 0.6f); rh.Map.LookForTest(new Vector2(0f, -330f), q / 100f); MapRun(rh, 0.2f); }); }
                            S("sehir", gc => { var dd = KatKat.UI.MapArt.City[KatKat.UI.MapArt.City.Length - 1]; var rh = gc.MapForTest(dd.First + dd.Rows.Length); MapRun(rh, 0.6f); rh.Map.LookForTest(new Vector2(-250f, dd.Ground[0].y + 50f), 0.8f); MapRun(rh, 0.2f); });
                            S("zafer", gc =>
                            {
                                var st = Open(gc, 30); st.Rewarded = null;
                                foreach (var id in st.LevelForTest.Solution) { st.TapForTest(id); st.FastForward(); }
                                for (int g = 0; g < 900 && !st.WinOpenForTest; g++) st.Tick(1f / 60f);
                                Run(st, 2.6f);
                            });
                            break;
                        case "harita": S("harita", gc => { gc.ShowTapeMapForTest(23); gc.TapeMapForTest.Tick(0.4f); }); break;
                        case "gunluk": S("gunluk_kapali", gc => { gc.ShowTapeMapForTest(60); gc.DailyForCapture(3, false); }); S("gunluk_acik", gc => { gc.ShowTapeMapForTest(60); gc.DailyForCapture(3, true); }); break;
                        case "akvaryum": S("akvaryum", gc => { gc.ShowTapeMapForTest(60); gc.ShowAquariumForTest(new System.Collections.Generic.Dictionary<string, int> { { "penguin", 24 }, { "seal", 15 }, { "otter", 12 }, { "turtle", 18 }, { "clownfish", 9 }, { "puffin", 7 }, { "seahorse", 6 }, { "dolphin", 4 }, { "octopus", 3 }, { "axolotl", 2 } }); gc.AquariumForTest.Tick(1.2f); }); break;
                        case "kazan": S("kazan", gc => { var st = Open(gc, 3); st.Rewarded = null; foreach (var id in st.LevelForTest.Solution) { st.TapForTest(id); st.FastForward(); } Run(st, 3.5f); }); break;
                        // 2026-12-28 ödüllü geçiş reklamı geri sayımı (7. bölüm: geçiş reklamından sonraki sıra).
                        case "kazan_ri": S("kazan_ri", gc =>
                        {
                            var st = Open(gc, 7);
                            var sol = st.LevelForTest.Solution;
                            for (int q = 0; q < sol.Count; q++) { st.TapForTest(sol[q]); if (q < sol.Count - 1) st.FastForward(); }
                            for (int g = 0; g < 900 && !st.SheetOpenForTest; g++) st.Tick(1f / 60f);
                            Run(st, float.Parse(System.Environment.GetEnvironmentVariable("KATKAT_RI_AT") ?? "1.2", System.Globalization.CultureInfo.InvariantCulture));
                        }); break;
                        // 2026-12-29 Okyanus panosu: 0–4 durağan, 4 ve 5 geçiş anları, 5 kurtulma sonu (KATKAT_PANO_BASE: döngü başı bölümü - 1).
                        case "pano":
                        {
                            int b0 = int.Parse(System.Environment.GetEnvironmentVariable("KATKAT_PANO_BASE") ?? "0");
                            for (int q = 0; q <= 4; q++) { int cq = b0 + q + 1; S("pano_" + q, gc => { gc.ShowTapeMapPanoForTest(cq, false); gc.TapeMapForTest.Tick(0.4f); }); }
                            foreach (var (nm, nn, pat) in new[] { ("pano_1a", 1, 0.2f), ("pano_4a", 4, 0.45f), ("pano_5a", 5, 0.35f), ("pano_5", 5, 1.3f), ("pano_5b", 5, 1.85f), ("pano_6", 5, 2.6f) })
                            {
                                int cn = b0 + nn + 1; float ta = pat;
                                S(nm, gc => { gc.ShowTapeMapPanoForTest(cn, true); var m = gc.TapeMapForTest; for (float z = 0f; z < ta; z += 1f / 60f) m.Tick(1f / 60f); });
                            }
                        }
                        break;
                        // 2026-12-29 kutlama penceresinde küçük pano (KATKAT_WIN_PANO: N listesi; KATKAT_WIN_AT saniye).
                        case "kazan_pano":
                            foreach (var ns in (System.Environment.GetEnvironmentVariable("KATKAT_WIN_PANO") ?? "2,4,5").Split(','))
                            {
                                int pn = int.Parse(ns);
                                S("kazan_pano_" + pn, gc =>
                                {
                                    KatKat.UI.TapeStage.PanoTestN = pn;
                                    var st = Open(gc, 3); st.Rewarded = null;
                                    foreach (var id in st.LevelForTest.Solution) { st.TapForTest(id); st.FastForward(); }
                                    for (int g = 0; g < 900 && !st.WinOpenForTest; g++) st.Tick(1f / 60f);
                                    Run(st, float.Parse(System.Environment.GetEnvironmentVariable("KATKAT_WIN_AT") ?? "1.45", System.Globalization.CultureInfo.InvariantCulture));
                                    KatKat.UI.TapeStage.PanoTestN = -1;
                                });
                            }
                            break;
                        case "magaza": S("magaza", gc => { gc.ShowTapeMapForTest(60); gc.ShowShop(); }); break;
                        // 2026-12-28 Okyanus kutlaması: çok canlılı, reklam teklifli bölüm (KATKAT_WIN_LV, varsayılan 30).
                        case "kazan_cok": S("kazan_cok", gc =>
                        {
                            int lv = int.Parse(System.Environment.GetEnvironmentVariable("KATKAT_WIN_LV") ?? "30");
                            var st = Open(gc, lv);
                            var sol = st.LevelForTest.Solution;
                            for (int q = 0; q < sol.Count; q++) { st.TapForTest(sol[q]); st.FastForward(); }
                            for (int g = 0; g < 900 && !st.WinOpenForTest; g++) st.Tick(1f / 60f);
                            Run(st, float.Parse(System.Environment.GetEnvironmentVariable("KATKAT_WIN_AT") ?? "2.6", System.Globalization.CultureInfo.InvariantCulture));
                        }); break;
                        // 2026-12-28 Okyanus patron zaferi (25. bölüm; KATKAT_BOSS_AT saniye, varsayılan 3,2).
                        case "patron": S("patron", gc =>
                        {
                            var st = Open(gc, int.Parse(System.Environment.GetEnvironmentVariable("KATKAT_BOSS_LV") ?? "25"));
                            var sol = st.LevelForTest.Solution;
                            st.WinAutoAd = false; for (int q = 0; q < sol.Count; q++) { st.TapForTest(sol[q]); if (q < sol.Count - 1) st.FastForward(); }
                            for (int g = 0; g < 900 && !st.WinOpenForTest; g++) st.Tick(1f / 60f);
                            Run(st, float.Parse(System.Environment.GetEnvironmentVariable("KATKAT_BOSS_AT") ?? "3.2", System.Globalization.CultureInfo.InvariantCulture));
                        }); break;
                        case "bolgeler": S("bolgeler", gc => { gc.ShowTapeMapForTest(260); gc.TapeMapForTest.Tick(0.4f); gc.TapePopupForTest("bolgeler"); }); break;
                        case "bolumler": S("bolumler", gc => { gc.ShowTapeMapForTest(6); gc.TapeMapForTest.Tick(0.4f); gc.ShowTapeLevelsForTest(0); }); break;
                    }
                }
            }
        }

        private sealed class RankStubIdentity : IRankIdentity
        {
            public bool Joined => false;
            public string Name => "";
            public void Join(string name, System.Action<bool> done) => done?.Invoke(false);
            public void Rename(string name) { }
        }

        private sealed class RankStub : KatKat.Meta.ILeaderboardProvider
        {
            public string Mode;
            public void Fetch(KatKat.Meta.LeaderboardScope scope, string country, KatKat.Meta.LeaderboardEntry self, System.Action<KatKat.Meta.LeaderboardResult> done)
            {
                if (Mode == "yukleniyor") return;
                var r = new KatKat.Meta.LeaderboardResult { Scope = scope, Country = country, Self = self };
                r.Status = Mode == "hata" ? KatKat.Meta.LeaderboardStatus.Error : Mode == "bos" ? KatKat.Meta.LeaderboardStatus.Empty : KatKat.Meta.LeaderboardStatus.Ready;
                if (Mode == "liste" || Mode == "yuksel") { self.Rank = 284; self.Score = 41250; self.Stars = 118; self.Level = 47; }
                var names = new[] { "Örnek Oyuncu 1", "Çok Uzun Bir Oyuncu Adı Örneği", "Örnek 3", "أحمد", "さくら", "Örnek 6", "Örnek 7" };
                if (r.Status == KatKat.Meta.LeaderboardStatus.Ready)
                    for (int i = 0; i < names.Length; i++) r.Top.Add(new KatKat.Meta.LeaderboardEntry { Rank = i + 1, Name = names[i], Score = 486200 - 31750 * i, Stars = 1480 - 97 * i, Level = 500 - 31 * i });
                done(r);
            }
        }

        private static void Popups()
        {
            foreach (var w in new[] { "izin", "kalp", "kalp_yok", "kalp_kapi", "ayarlar", "bolgeler", "paket", "magaza", "siralama", "dil", "hesap_sil", "ad" })
            {
                string ww = w;
                G("pop_" + ww, gc => { gc.ShowTapeMapForTest(6); gc.TapeMapForTest.Tick(0.4f); gc.TapePopupForTest(ww); });
            }
            // 2027-01-01 kayıp yardımı: hediyeli deneme, kayıp penceresindeki söz, zaferde yapıya kalan bölüm.
            G("yardim_hediye", gc => { var st = Open(gc, 40); st.Losses = _ => 3; st.LoadForTest(40); Run(st, 2.1f); });
            foreach (int ls in new[] { 1, 2 })
                foreach (bool ad in new[] { false, true })
                {
                    int l = ls; bool a = ad;
                    G("yardim_kayip" + (l + 1) + (a ? "_reklam" : ""), gc =>
                    {
                        var st = Open(gc, 40); st.Losses = _ => l;
                        if (a) { st.Rewarded = (w, d) => { }; st.AdAllowed = _ => true; } else st.Rewarded = null;
                        st.LoseForTest(); Run(st, 2.5f);
                    });
                }
            G("pop_duraklat", gc => { var st = Open(gc, 6); st.PauseForTest(); Run(st, 0.6f); });
            G("pop_kazan", gc => { var st = Open(gc, 3); foreach (var id in st.LevelForTest.Solution) { st.TapForTest(id); st.FastForward(); } Run(st, 3.5f); });
            G("pop_kaybet", gc =>
            {
                var st = Open(gc, 10);
                var lv = st.LevelForTest;
                for (int guard = 0; guard < 20 && !st.SheetOpenForTest; guard++)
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
            int fz = -1;
            for (int k = 0; k < TapeStage.Levels.Count && fz < 0; k++) if (TapeStage.Levels[k].Freeze) fz = k + 1;
            if (fz > 0) G("pop_sure_doldu", gc => { var st = Open(gc, fz); st.FreezeOutForTest(); Run(st, 2.5f); });
            // Saten mağaza: araç satın alma (yeterli / kısmi / yetersiz bakiye).
            foreach (var (key, gold) in new[] { ("heat", 180), ("scissors", 40), ("extra", 20) })
            {
                string kk = key; int gg = gold;
                G("pop_al_" + kk, gc => { var st = Open(gc, 6); st.GoldNow = () => gg; st.SpendGold = (c, w) => false; st.ShowBuyForTest(kk); Run(st, 0.6f); });
            }
        }

        private static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, "bant"));
            TapeStage.UseCleanFloor = true;
            // KATKAT_TAPE_ONLY: yalnız KATKAT_TAPE_SHOTS bölümlerinin açılışları (1000 bölüm denetimi).
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_ONLY"))) { Openings(); return; }
            // KATKAT_TAPE_MAP=6: ana sayfa haritası (güncel bölüm 6) → bant/harita_*.png (telefon 1080×2340 ve referans 1080×1920).
            string map = System.Environment.GetEnvironmentVariable("KATKAT_TAPE_MAP");
            // KATKAT_TAPE_ROLL=1: küre dönüş kareleri (bant/roll/kNNN.png, 540×1170) → video.
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_ROLL")))
            {
                Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, "bant/roll"));
                var ps = new System.Collections.Generic.List<float>();
                for (float q = 6f; q <= 14f; q += 0.2f) ps.Add(q);
                for (float q = 97f; q <= 105f; q += 0.2f) ps.Add(q);
                for (int i = 0; i < ps.Count; i++)
                {
                    float pp = ps[i]; int cc = pp < 50f ? 6 : 103;
                    GameCapture.ShotPublic($"bant/roll/k{i:000}.png", 540, 1170, gc => { gc.ShowTapeMapForTest(cc); gc.TapeMapForTest.Tick(0.4f); gc.TapeMapForTest.SetPosition(pp); });
                }
                return;
            }
            if (!string.IsNullOrEmpty(map) && int.TryParse(map, out int cur))
            {
                G("harita_" + cur, gc => { gc.ShowTapeMapForTest(cur); gc.TapeMapForTest.Tick(0.4f); });
                if (cur == 6)
                {
                    G("harita_130", gc => { gc.ShowTapeMapForTest(130); gc.TapeMapForTest.Tick(0.4f); });
                    var demo = new System.Collections.Generic.Dictionary<string, int> { { "penguin", 31 }, { "seal", 12 }, { "otter", 9 }, { "turtle", 18 }, { "clownfish", 4 }, { "puffin", 2 }, { "seahorse", 1 } };
                    G("akvaryum", gc => { gc.ShowTapeMapForTest(cur); gc.ShowAquariumForTest(demo); gc.AquariumForTest.Tick(1.2f); });
                    for (int rg = 1; rg < 5; rg++) { int rr = rg; G("harita_bolge" + (rr + 1), gc => { gc.ShowTapeMapForTest(rr * 100 + 6); gc.TapeMapForTest.Tick(0.4f); }); }
                    // Küre: kaydırma ortası ve bölge sınırı geçişi.
                    G("harita_kayan", gc => { gc.ShowTapeMapForTest(cur); gc.TapeMapForTest.Tick(0.4f); gc.TapeMapForTest.SetPosition(8.45f); });
                    G("harita_sinir", gc => { gc.ShowTapeMapForTest(103); gc.TapeMapForTest.Tick(0.4f); gc.TapeMapForTest.SetPosition(100.5f); });
                }
                GameCapture.ShotPublic("bant/harita_" + cur + "_ref.png", 1080, 1920, gc => { gc.ShowTapeMapForTest(cur); gc.TapeMapForTest.Tick(0.4f); });
                return;
            }
            // KATKAT_TAPE_DRAG=1: bırakma eşiği denetimi — eşiğin 5 puan altında geri yapışır, 3 puan üstünde sökülür.
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_DRAG")))
            {
                foreach (int ln in new[] { 1, 5, 12, 40, 150, 300 })
                    foreach (float off in new[] { -0.05f, 0.03f })
                    {
                        int n = ln; float o = off;
                        G("esik_" + n + (o < 0f ? "_geri" : "_soy"), gc =>
                        {
                            var st = Open(gc, n); var lv = st.LevelForTest; int t = -1;
                            for (int i = 0; i < lv.Tapes.Count && t < 0; i++) if (!lv.Tapes[i].Bidir && !lv.Tapes[i].Folded && KatKat.Levels.TapeRules.CanPeel(lv, st.StateForTest, i)) t = i;
                            st.DragBeginForTest(lv.Tapes[t].Id); Run(st, 0.2f);
                            for (int k = 1; k <= 30; k++) { st.DragToForTest((TapeStage.DragCommit + o) * k / 30f); Run(st, 1f / 60f); }
                            Run(st, 0.3f); st.DragEndForTest(); Run(st, 1.5f);
                            UnityEngine.Debug.Log($"[esik] bölüm {n} oran {TapeStage.DragCommit + o:0.00} bant {lv.Tapes[t].Id} boy {lv.Tapes[t].Len} söküldü={!st.StateForTest.Active[t]}");
                        });
                    }
                return;
            }
            // KATKAT_TAPE_POPUPS=1: bütün açılır pencereler → bant/pop_*.png
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_STORE"))) { Store(); return; }
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_POPUPS"))) { Popups(); return; }
            // KATKAT_TAPE_FILM=4,701: çözümü oynatır, KATKAT_TAPE_FPS (12) karede, KATKAT_TAPE_DUR (9 s) boyunca → bant/film_L{n}/f###.png
            string film = System.Environment.GetEnvironmentVariable("KATKAT_TAPE_FILM");
            if (!string.IsNullOrEmpty(film))
            {
                int fps = int.TryParse(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_FPS"), out int fv) ? fv : 12;
                float dur = float.TryParse(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_DUR"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float dv) ? dv : 9f;
                foreach (var tok in film.Split(','))
                {
                    if (!int.TryParse(tok, out int ln)) continue;
                    Directory.CreateDirectory(Path.Combine(PeelCapture.OutDir, "bant", "film_L" + ln));
                    int frames = Mathf.CeilToInt(dur * fps);
                    float from = float.TryParse(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_FROM"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fr) ? fr : 0f;
                    for (int f = Mathf.CeilToInt(from * fps); f <= frames; f++)
                    {
                        float tEnd = f / (float)fps;
                        int nn = ln;
                        G($"film_L{nn}/f{f:000}", gc => Play(Open(gc, nn), tEnd));
                    }
                }
                return;
            }
            // ChatGPT Revizyon 01 kontrol listesi (12 kare) + tüm bölüm açılışları.
            G("01_L01_baslangic", gc => Open(gc, 1));
            G("02_L01_100ms", gc => { var st = Open(gc, 1); st.TapForTest("m"); Run(st, 0.10f); });
            foreach (var (name, frac) in new[] { ("03_L01_yuzde25", 0.25f), ("04_L01_yuzde50", 0.5f), ("05_L01_yuzde90", 0.9f) })
            {
                float f = frac;
                G(name, gc => { var st = Open(gc, 1); float pull = PullAt(st, "j"); st.TapForTest("m"); st.FastForward(); st.TapForTest("j"); TapeStage.DebugPeel = true; Run(st, 10f / 60f + pull * PhysT(st, "j", f)); UnityEngine.Debug.Log("[KatKat] soyulma " + name + " " + TapeStage.PeelDebug); TapeStage.DebugPeel = false; });
            }
            G("06_L01_kurtarma", gc => { var st = Open(gc, 1); float pull = PullAt(st, "j"); st.TapForTest("m"); st.FastForward(); st.TapForTest("j"); Run(st, 10f / 60f + pull + 0.22f); });
            G("D1_surukle_40", gc => { var st = Open(gc, 1); st.DragBeginForTest("m"); Run(st, 0.2f); for (int k = 1; k <= 8; k++) { st.DragToForTest(0.05f * k); Run(st, 1f / 60f); } Run(st, 0.1f); });
            G("D2_engel", gc => { var st = Open(gc, 1); st.DragBeginForTest("j"); Run(st, 0.2f); for (int k = 1; k <= 10; k++) { st.DragToForTest(0.1f * k); Run(st, 1f / 60f); } Run(st, 0.05f); });
            G("D3_birak_geri", gc => { var st = Open(gc, 1); st.DragBeginForTest("m"); Run(st, 0.2f); st.DragToForTest(0.3f); Run(st, 0.05f); st.DragEndForTest(); Run(st, 0.4f); });
            G("D4_birak_soy", gc => { var st = Open(gc, 1); st.DragBeginForTest("m"); Run(st, 0.2f); st.DragToForTest(0.7f); Run(st, 0.05f); st.DragEndForTest(); Run(st, 0.8f); });
            G("D5_ikinci_bant", gc => { var st = Open(gc, 1); st.TapForTest("m"); st.FastForward(); Run(st, 0.5f); st.DragBeginForTest("j"); Run(st, 0.2f); st.DragToForTest(0.7f); Run(st, 0.05f); st.DragEndForTest(); Run(st, 0.25f); });
            G("D6_egitim_eli", gc => { var st = Open(gc, 1); Run(st, 0.8f + 0.9f); });
            G("D7_yari_esigi", gc => { var st = Open(gc, 1); st.DragBeginForTest("m"); Run(st, 0.2f); for (int k = 1; k <= 11; k++) { st.DragToForTest(0.05f * k); Run(st, 1f / 60f); } Run(st, 0.07f); });
            G("07_L04_baslangic", gc => Open(gc, 4));
            G("08_L04_zincir", gc =>
            {
                var st = Open(gc, 4);
                st.TapForTest("k");
                Run(st, 10f / 60f + PullAt(st, "k") + 4f / 60f + 0.06f);
            });
            G("09_L09_baslangic", gc => Open(gc, 9));
            G("10_L10_baslangic", gc => Open(gc, 10));
            G("11_kaybetme", gc =>
            {
                var st = Open(gc, 10);
                var lv = st.LevelForTest;
                for (int guard = 0; guard < 20 && !st.SheetOpenForTest; guard++)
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
                Run(st, 0.6f);
            });
            G("12_kazanma", gc =>
            {
                var st = Open(gc, 3);
                foreach (var id in st.LevelForTest.Solution) { st.TapForTest(id); st.FastForward(); }
                Run(st, 0.6f);
            });
            G("13_L09_bekleme_2sn", gc => { var st = Open(gc, 9); Run(st, 2.0f); });
            // Dört yön kontrolü: her bölümün ilk çözüm bandı çekişin yarısında.
            // 2026-12-23: 1000 bölüm — yarı çekiş ve açılış yalnız KATKAT_TAPE_SHOTS listesindeki bölümlerde (yoksa 2–10).
            var pick = Pick();
            foreach (int n in pick)
            {
                if (n < 2) continue;
                int nn = n;
                G($"Y{nn:00}_yari", gc =>
                {
                    var st = Open(gc, nn);
                    string id = st.LevelForTest.Solution[0];
                    float pull = PullAt(st, id);
                    st.TapForTest(id);
                    Run(st, 10f / 60f + pull * PhysT(st, id, 0.5f));
                });
            }
            Openings();
        }

        /// <summary>Film: 0,4 s bekler, sonra her bant işi bitince 0,5 s sonra sıradaki çözüm bandına dokunur; tEnd'e kadar 1/60 adım.</summary>
        private static void Play(TapeStage st, float tEnd)
        {
            var sol = new List<string>(st.LevelForTest.Solution);
            string ov = System.Environment.GetEnvironmentVariable("KATKAT_TAPE_SOL");
            if (!string.IsNullOrEmpty(ov)) sol = new List<string>(ov.Split(','));
            int next = 0;
            // KATKAT_TAPE_CHAIN: çözümdeki en uzun zincire kadar hızlı geç, filmi oradan başlat.
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_CHAIN")))
            {
                var lv = st.LevelForTest;
                var sim = st.StateForTest.Clone();
                int best = 0, bestN = 0;
                for (int i = 0; i < sol.Count; i++)
                {
                    string id = sol[i].TrimEnd('<');
                    var tr = KatKat.Levels.TapeRules.Tap(lv, sim, KatKat.Levels.TapeRules.IndexOf(lv, id), sol[i].EndsWith("<"));
                    if (tr == null) break;
                    if (tr.Peeled.Count > bestN) { bestN = tr.Peeled.Count; best = i; }
                }
                UnityEngine.Debug.Log("[KatKat] film en uzun zincir: adım " + best + " halka " + bestN);
                for (int i = 0; i < best; i++) { st.TapForTest(sol[i]); st.FastForward(); }
                next = best;
            }
            // KATKAT_TAPE_MECH=ZIP: | SPOOL: — çözümde o eyleme kadar hızlı geç (V3.1 fermuar/makara filmi).
            string mech = System.Environment.GetEnvironmentVariable("KATKAT_TAPE_MECH");
            if (!string.IsNullOrEmpty(mech))
            {
                int at = sol.FindIndex(x => x.StartsWith(mech));
                for (int i = next; i < at; i++) { st.TapForTest(sol[i]); st.FastForward(); }
                if (at > next) next = at;
            }
            float t = 0f, idle = 0.1f - (float.TryParse(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_WAIT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float wv) ? wv : 0f);
            while (t < tEnd - 1e-4f)
            {
                float dt = Mathf.Min(1f / 60f, tEnd - t);
                if (!st.BusyForTest && !st.SheetOpenForTest && next < sol.Count)
                {
                    idle += dt;
                    if (idle >= 0.5f) { st.TapForTest(sol[next++]); idle = 0f; }
                }
                st.Tick(dt);
                t += dt;
            }
        }

        private static List<int> Pick()
        {
            var pick = new List<int>();
            string env = System.Environment.GetEnvironmentVariable("KATKAT_TAPE_SHOTS");
            if (!string.IsNullOrEmpty(env)) { foreach (var s in env.Split(',')) if (int.TryParse(s, out int v)) pick.Add(v); }
            else for (int v = 1; v <= 10; v++) pick.Add(v);
            return pick;
        }

        private static void Openings()
        {
            foreach (int n in Pick())
            {
                int nn = n;
                // A3.1 KATKAT_TAPE_STONE=1: bölüme deneme taşları ekler (canlı 0'a zümrüt, ilk çözüm bandının komşusuna bağımsız akuamarin)
                // → _acilis taşlı, _tas1..3 ilk hamlede darbe, _tas4..6 çözüm sonunda kırılma.
                if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_STONE")))
                {
                    var lvS = KatKat.UI.TapeStage.Levels[nn - 1];
                    if (lvS.Stones.Count == 0)
                    {
                        if (lvS.Animals.Count > 0) lvS.Stones.Add(new KatKat.Levels.TapeStone { Id = "sa", Kind = "emerald", Cell = lvS.Animals[0], Animal = 0 });
                        int ft = KatKat.Levels.TapeRules.IndexOf(lvS, lvS.Solution[0]);
                        var fd = lvS.Tapes[ft];
                        KatKat.Levels.TCell[] nb = { new KatKat.Levels.TCell(1, 0), new KatKat.Levels.TCell(-1, 0), new KatKat.Levels.TCell(0, 1), new KatKat.Levels.TCell(0, -1) };
                        bool placed = false;
                        for (int q = 0; q < fd.Len && !placed; q++)
                            foreach (var o in nb)
                            {
                                var cc = fd.Cell(q) + o;
                                if (!lvS.CellOn(cc) || KatKat.Levels.TapeRules.Covers(fd, cc) || lvS.Animals.Contains(cc)) continue;
                                lvS.Stones.Add(new KatKat.Levels.TapeStone { Id = "sb", Kind = "aqua", Cell = cc, Required = false });
                                placed = true; break;
                            }
                    }
                    float[] hs = { 0.45f, 0.62f, 0.85f };
                    for (int q = 0; q < hs.Length; q++) { float sec = hs[q]; G($"B{nn:000}_tas{q + 1}", gc => { var st = Open(gc, nn); st.TapForTest(lvS.Solution[0]); Run(st, sec); }); }
                    for (int m = 1; m < lvS.Solution.Count; m++)
                    {
                        int mm = m;
                        G($"B{nn:000}_tasH{mm + 1}", gc => { var st = Open(gc, nn); for (int k = 0; k < mm; k++) { st.TapForTest(lvS.Solution[k]); st.FastForward(); } st.TapForTest(lvS.Solution[mm]); Run(st, 0.7f); });
                    }
                }
                G($"B{nn:000}_acilis", gc => Open(gc, nn));
                // KATKAT_TAPE_CUT=1: makas modu, seçim ve kesim anı (B121_makas1 / _makas2 / _makas3).
                if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_CUT")))
                {
                    TapeStage.CutStock = 3;
                    G($"B{nn:000}_makas1", gc => { var st = Open(gc, nn); st.CutForTest(false, false); Run(st, 0.6f); });
                    G($"B{nn:000}_makas2", gc => { var st = Open(gc, nn); st.CutForTest(true, false); Run(st, 0.6f); });
                    G($"B{nn:000}_makas3", gc => { var st = Open(gc, nn); st.CutForTest(true, true); Run(st, 0.29f); });
                    G($"B{nn:000}_makas4", gc => { var st = Open(gc, nn); st.CutForTest(true, true); Run(st, 0.5f); });
                    G($"B{nn:000}_makas5", gc => { var st = Open(gc, nn); st.CutForTest(true, true); Run(st, 0.62f); });
                }
                // A3.1 KATKAT_TAPE_COMBO=1: çözümü combo hamlesine dek oynatır → _combo (dönüşüm anı), _ozel (oturmuş özel bant), _patlama.
                if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_COMBO")))
                {
                    var lv0 = KatKat.UI.TapeStage.Levels[nn - 1];
                    int kc = -1, kb = -1;
                    var rs = KatKat.Levels.TapeRules.NewGame(lv0);
                    for (int k = 0; k < lv0.Solution.Count; k++)
                    {
                        var id = lv0.Solution[k];
                        if (id.Contains(":")) break;
                        var tr = KatKat.Levels.TapeRules.Tap(lv0, rs, KatKat.Levels.TapeRules.IndexOf(lv0, id), id.EndsWith("<"));
                        if (tr == null) break;
                        if (kc < 0 && tr.Converted.Count > 0) kc = k;
                        if (kb < 0 && tr.Blast) kb = k;
                    }
                    void Upto(TapeStage st, int m) { for (int k = 0; k < m; k++) { st.TapForTest(lv0.Solution[k]); st.FastForward(); } }
                    if (kc >= 0)
                    {
                        float[] cs = { 1.6f, 2.0f, 2.4f };
                        for (int q = 0; q < cs.Length; q++) { float sec = cs[q]; G($"B{nn:000}_combo{q + 1}", gc => { var st = Open(gc, nn); Upto(st, kc); st.TapForTest(lv0.Solution[kc]); Run(st, sec); }); }
                        G($"B{nn:000}_ozel", gc => { var st = Open(gc, nn); Upto(st, kc + 1); Run(st, 0.9f); });
                    }
                    if (kb >= 0)
                    {
                        float[] bs = { 0.3f, 0.55f, 0.85f };
                        for (int q = 0; q < bs.Length; q++) { float sec = bs[q]; G($"B{nn:000}_patlama{q + 1}", gc => { var st = Open(gc, nn); Upto(st, kb); st.TapForTest(lv0.Solution[kb]); Run(st, sec); }); }
                    }
                    Debug.Log($"[CaptureTape] L{nn} combo hamlesi {kc}, patlama {kb}");
                }
                // A3.1 KATKAT_TAPE_TOOLS=1: ısı tabancası seçimi/erime, ekstra, son hamlede kristal kurtarma kareleri.
                if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("KATKAT_TAPE_TOOLS")))
                {
                    TapeStage.HeatStock = 3; TapeStage.ExtraStock = 3;
                    G($"B{nn:000}_isi1", gc => { var st = Open(gc, nn); st.HeatForTest(true, false); Run(st, 0.6f); });
                    G($"B{nn:000}_isi0", gc => { var st = Open(gc, nn); st.HeatForTest(false, false); Run(st, 0.6f); });
                    G($"B{nn:000}_isi2", gc => { var st = Open(gc, nn); st.HeatForTest(true, true); Run(st, 0.5f); });
                    G($"B{nn:000}_isi25", gc => { var st = Open(gc, nn); st.HeatForTest(true, true); Run(st, 0.85f); });
                    G($"B{nn:000}_isi3", gc => { var st = Open(gc, nn); st.HeatForTest(true, true); Run(st, 1.6f); });
                    G($"B{nn:000}_ekstra", gc => { var st = Open(gc, nn); st.ExtraForTest(); Run(st, 0.4f); });
                    var lvT = KatKat.UI.TapeStage.Levels[nn - 1];
                    float[] ks = { 0.75f, 0.95f, 1.2f, 1.6f };
                    for (int q = 0; q < ks.Length; q++)
                    {
                        float sec = ks[q];
                        G($"B{nn:000}_kristal{q + 1}", gc =>
                        {
                            var st = Open(gc, nn);
                            for (int k = 0; k < lvT.Solution.Count - 1; k++) { st.TapForTest(lvT.Solution[k]); st.FastForward(); }
                            st.TapForTest(lvT.Solution[lvT.Solution.Count - 1]); Run(st, sec);
                        });
                    }
                }
                // KATKAT_TAPE_FROST=20,40,60: donma bölümünde süreyi ileri sarıp aşama görüntüleri (B361_buz20 ...).
                string fz = System.Environment.GetEnvironmentVariable("KATKAT_TAPE_FROST");
                if (!string.IsNullOrEmpty(fz))
                    foreach (var part in fz.Split(','))
                    {
                        float sec = float.Parse(part, System.Globalization.CultureInfo.InvariantCulture);
                        G($"B{nn:000}_buz{part}", gc => { var st = Open(gc, nn); st.FreezeSkipForTest(sec); Run(st, 1.6f); });
                    }
            }
        }
    }
}
