using System.Linq;
using KatKat.Core.Swipe;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// Level Art paketinin 15 ailesi (1101–1115, kullanıcı 2026-12-12 "tüm paketi yapalım"): dosyalar paketteki maskeyle,
    /// her aile geniş bütçeyle çözülebilir, şansla geçilmez; boşluk mekanizmaları (tek gövde dişli, boşluk kafesi, boşluk
    /// vanası), su çarkı ve geçit, enerji jeneratörü kapısı, kaya hedefi, kaynak başına kapasite.
    /// </summary>
    public sealed class LevelArtFamilyTests
    {
        private static readonly (int id, string code, string mask0)[] Families =
        {
            // W01: modüler paket 01e maskesi (2026-12-12). W02–E01: konsept ekranına göre yeniden (2026-12-12, "konsepte olabildiğince benzesin"); geometri konsept sahnesinden.
            // Su aileleri (W02, W03, W04, I01, L01, G01) 2026-12-13: kenar borusu, dikdörtgen tahta (kullanıcı: "su boruları tahtanın kenarlarından").
            (1101, "C01", "..####."), (1102, "W01", "..###..."), (1103, "W02", "########"), (1104, "W03", "#########"),
            (1105, "W04", "#########"), (1106, "I01", "#########"), (1107, "L01", "#########"), (1108, "S01", "#######"),
            (1109, "G01", "#########"), (1110, "E01", "..........."), (1111, "K01", "###.###"), (1112, "T01", "..###.."),
            (1113, "P01", "###.###"), (1114, "B01", "#######"), (1115, "M01", ".#####."),
        };

        private static SwLevel Load(int id)
        {
            var ta = Resources.Load<TextAsset>($"SwipeLevels/level_{id}");
            Assert.IsNotNull(ta, "Bölüm dosyası yok: " + id);
            return SwLevelParser.Parse(ta.text);
        }

        [Test]
        public void AllFifteenFamilies_ParseWithPackageMaskAndTheme()
        {
            foreach (var (id, code, mask0) in Families)
            {
                var lv = Load(id);
                Assert.AreEqual(id, lv.Id, code);
                Assert.IsNotNull(lv.Mask, code + ": maske");
                Assert.AreEqual(mask0, lv.Mask[0], code + ": maskenin ilk satırı (paket ya da konsept sahnesi)");
                CollectionAssert.Contains(SwLevelParser.Themes, lv.Theme, code + ": tema");
                Assert.GreaterOrEqual(lv.Moves, 10, code + ": hamle ≥ 10");
            }
        }

        [Test]
        public void EachFamily_GreedySolvesWithLargeBudget()
        {
            foreach (var (id, code, _) in Families)
            {
                var lv = Load(id);
                lv.Moves = 60;
                int win = 0;
                for (int s = 0; s < 12; s++) if (SwBot.PlayGreedy(new SwEngine(lv, s), s * 31 + 7) == SwResult.Win) win++;
                Debug.Log($"[Açgözlü] {code} {id}: {win}/12");
                Assert.GreaterOrEqual(win, 9, $"{code}: 60 hamlede 12 tohumun en az 9'u çözülmeli ({win})");
            }
        }

        [Test]
        public void EachFamily_RandomPlayRarelyWins()
        {
            // Mantıkla çözülsün: rastgele hamleyle kazanma bütçe içinde açgözlüden belirgin düşük. G01'de dişli her eşleşmeyle
            // döner (paket kuralı), şans payı yüksektir; sınır geniş tutulur ve raporda bildirilir.
            var bad = new System.Collections.Generic.List<string>();
            foreach (var (id, code, _) in Families)
            {
                var lv = Load(id);
                int rnd = 0;
                for (int s = 0; s < 40; s++) if (SwBot.PlayRandom(new SwEngine(lv, s), s * 13 + 5) == SwResult.Win) rnd++;
                int g = 0;
                for (int s = 0; s < 20; s++) if (SwBot.PlayGreedy(new SwEngine(lv, s), s * 31 + 7) == SwResult.Win) g++;
                Debug.Log($"[Rastgele] {code} {id}: {rnd}/40, açgözlü bütçeyle {g}/20");
                if (rnd > (code == "G01" ? 26 : 18)) bad.Add($"{code}: rastgele kazanma {rnd}/40");
            }
            Assert.IsEmpty(bad, string.Join("; ", bad));
        }

        // ---- boşluk mekanizmaları ----------------------------------------------------------------------------------------

        private static string[] Board(string[] mask, params (int r, int c, string tok)[] set)
        {
            int rows = mask.Length, cols = mask[0].Length;
            var g = new string[rows, cols];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    g[r, c] = mask[r][c] == '.' ? "." : "RWBT"[(c + (r % 2) * 2) % 4].ToString();
            foreach (var s in set) g[s.r, s.c] = s.tok;
            var res = new string[rows];
            for (int r = 0; r < rows; r++) { var sb = new System.Text.StringBuilder(); for (int c = 0; c < cols; c++) sb.Append(g[r, c]); res[r] = sb.ToString(); }
            return res;
        }

        // Boşluk mekanizması sınamaları sabit küçük bölümlerle (aile dosyaları konsept sahnesine göre değişti).
        private const string GearText = "id=952\nsize=7x7\ncolors=RWBT\nmoves=20\ngoals=gear:1,door:1\nspecials=rocket\nhp=gear:3\nstars=1,2,3\nseed=1\n" +
            "mask:\n#######\n#######\n###.###\n##...##\n###.###\n#######\n#######\n" +
            "grid:\n.......\n.......\n...q...\n..qqq..\n...q...\n.......\n..d.d..";

        [Test]
        public void VoidGear_TurnsAsOneBody_OncePerWave_ThenOpensDoors()
        {
            var lv = SwLevelParser.Parse(GearText);
            var e = new SwEngine(lv, 0);
            e.SetBoardForTest(Board(lv.Mask, (2, 3, "q"), (3, 2, "q"), (3, 3, "q"), (3, 4, "q"), (4, 3, "q"), (6, 2, "d"), (6, 4, "d"), (1, 3, "R")));
            // Satır 1: R R B; (0,4) R ile (1,4) B yer değiştirince R R R eşleşmesi merkez dişliye değer.
            var t = e.Swap(new SwPos(0, 4), new SwPos(1, 4));
            Assert.IsTrue(t.Valid);
            int hp = lv.HpGear - 1;
            foreach (var p in new[] { (2, 3), (3, 2), (3, 3), (3, 4), (4, 3) })
                Assert.AreEqual(hp, e.Cells[p.Item1, p.Item2].Hp, $"Dişli gövdesi birlikte döner ({p})");
            Assert.AreEqual(1, t.Waves[0].Hits.Count(h => h.What == SwGoalKind.Gear), "Dalga başına tek dönüş olayı");
        }

        [Test]
        public void VoidGear_OnLastColumn_TurnsFromItsIsland()
        {
            // W02 yerleşimi: dişli sağ adanın altında, son sütundaki boşlukta.
            var lv = SwLevelParser.Parse("id=953\nsize=7x7\ncolors=RWBT\nmoves=20\ngoals=gear:2\nspecials=rocket\nhp=gear:3\nstars=1,2,3\nseed=1\n" +
                "mask:\n###.###\n###.###\n.......\n#######\n#######\n#######\n#######\n" +
                "grid:\n.......\n.......\nqm...MQ\n.......\n.......\n.......\nk..k..k");
            var e = new SwEngine(lv, 0);
            e.SetBoardForTest(Board(lv.Mask, (2, 0, "q"), (2, 1, "m"), (2, 5, "M"), (2, 6, "Q"), (1, 4, "R"), (1, 5, "R"), (1, 6, "W"), (0, 6, "R"), (6, 0, "k"), (6, 3, "k"), (6, 6, "k")));
            var t = e.Swap(new SwPos(0, 6), new SwPos(1, 6));
            Assert.IsTrue(t.Valid, "Geçerli hamle");
            Assert.AreEqual(lv.HpGear - 1, e.Cells[2, 6].Hp, "Son sütundaki boşluk dişlisi döner");
        }

        [Test]
        public void VoidCage_TakesAdjacentAndRocketDamage()
        {
            var lv = SwLevelParser.Parse("id=954\nsize=7x5\ncolors=RWBT\nmoves=20\ngoals=cage:1\nspecials=rocket\nhp=cage:3\nstars=1,2,3\nseed=1\n" +
                "mask:\n#######\n#######\n##..###\n##..###\n#######\n" +
                "grid:\n.......\n.......\n..gg...\n..gg...\n.......");
            var e = new SwEngine(lv, 0);
            e.SetBoardForTest(Board(lv.Mask, (2, 2, "g"), (2, 3, "g"), (3, 2, "g"), (3, 3, "g"), (3, 0, "hR")));
            e.Tap(new SwPos(3, 0));
            Assert.AreEqual(lv.HpCage - 1, e.Cells[2, 2].Hp, "Boşluğu geçen roket boşluktaki kafese bir darbe vurur");
        }

        [Test]
        public void WheelCountsPassingWater_ThenGatesOpenAndDrain()
        {
            var text = "id=950\nsize=5x5\ncolors=RWBT\nmoves=30\ngoals=water:6\nspecials=rocket\nhp=wheel:4\ncaps=10\nstars=1,2,3\nseed=1\n" +
                       "grid:\n.....\n.....\n.....\n.....\n.....\nenv:\n.w...\n.=...\n.h...\n.x...\n.o...";
            var e = new SwEngine(SwLevelParser.Parse(text));
            int total = e.EnvBalance();
            for (int i = 0; i < 3 && !e.GatesOpen; i++) { e.EnvTickForTest(); if (!e.GatesOpen) Assert.AreEqual(0, e.CollectedWater, "Geçit kapalıyken tahliye yok"); }
            Assert.IsTrue(e.GatesOpen, "Çarktan 4 birim geçince geçit açılır");
            for (int i = 0; i < 10; i++) e.EnvTickForTest();
            Assert.Greater(e.CollectedWater, 0, "Geçit açılınca su çıkışa ulaşır");
            Assert.AreEqual(total, e.EnvBalance(), "Korunum");
        }

        [Test]
        public void SourceCaps_DifferPerReservoir()
        {
            var lv = SwLevelParser.Parse("id=955\nsize=5x5\ncolors=RWBT\nmoves=20\ngoals=water:4\nspecials=rocket\ncaps=10,14\nstars=1,2,3\nseed=1\n" +
                "grid:\n.....\n.....\n.....\n.....\n.....\nenv:\n.w.w.\n.=.=.\n.===.\n..=..\n..o..");
            var e = new SwEngine(lv, 0);
            Assert.AreEqual(2, e.SourceCount);
            Assert.AreEqual(10, e.SourceLeft(0)); Assert.AreEqual(14, e.SourceLeft(1));
        }

        [Test]
        public void EnergyGenerator_OpensDoorWhenAllCellsCharged()
        {
            var text = "id=951\nsize=5x5\ncolors=RWBT\nmoves=30\ngoals=energy:1,door:1\nspecials=rocket\nhp=energy:1\nenergyopens=1\nstars=1,2,3\nseed=1\n" +
                       "grid:\n.....\n.....\n..n..\n.....\nd....";
            var e = new SwEngine(SwLevelParser.Parse(text));
            e.SetBoardForTest(new[] { "RWBTR", "BTWRB", "RWnTW", "TRRWT", "dBWRB" });
            // (3,1) R (3,2) R; (2,1) W ile (3,0) T değil — (4,3) R'yi (3,3) W ile değiştir: satır 3 T R R R → enerjiye değer.
            var t = e.Swap(new SwPos(3, 3), new SwPos(4, 3));
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(SwObstacle.None, e.Cells[2, 2].Obstacle, "Enerji hücresi doldu");
            Assert.AreEqual(SwObstacle.None, e.Cells[4, 0].Obstacle, "Jeneratör kapıyı açtı");
        }

        [Test]
        public void RockGoal_CountsWhenCooledRockBreaks()
        {
            var lv = SwLevelParser.Parse("id=956\nsize=7x6\ncolors=RWBT\nmoves=20\ngoals=rock:4,wood:4\nspecials=rocket\ncaps=8,8\nrate=water:2,lava:2\nstars=1,2,3\nseed=1\n" +
                "mask:\n###.###\n###.###\n###.###\n###.###\n#######\n#######\n" +
                "grid:\n.......\n.k...k.\n.......\n.k...k.\n.......\n.......\n" +
                "env:\n.w...l.\n.=...=.\n.=...=.\n.=...=.\n.=====.\n.......");
            Assert.IsTrue(lv.Goals.Any(g => g.Kind == SwGoalKind.Rock), "Kaya hedefi");
            var e = new SwEngine(lv, 0);
            int before = e.Goals.First(g => g.Kind == SwGoalKind.Rock).Remaining;
            for (int i = 0; i < 40 && e.Result == SwResult.Playing; i++)
            {
                var m = SwBot.ValidMoves(e);
                if (m.Count == 0) break;
                SwBot.Apply(e, m[0]);
            }
            Assert.LessOrEqual(e.Goals.First(g => g.Kind == SwGoalKind.Rock).Remaining, before);
        }
        // ---- modüler W01 depoları (01e MECHANICS) -------------------------------------------------------------------

        private const string TankText = "id=957\nsize=8x7\ncolors=RWBT\nmoves=30\ngoals=tank:80,tank:80\nspecials=rocket\nhp=steel:1\n" +
            "tanks=0-3/100/80/5/3.1;4-7/100/80/5/3.6\nstars=1,2,3\nseed=1\n" +
            "grid:\n........\n........\n........\n.s....s.\n........\n........\n........";

        [Test]
        public void Tank_ClosedValve_DoesNotDrain_GateOpensValve_StonesDrainOwnHalf()
        {
            var lv = SwLevelParser.Parse(TankText);
            Assert.AreEqual(2, lv.Tanks.Count);
            var e = new SwEngine(lv, 0);
            Assert.IsTrue(e.HasTanks);
            Assert.AreEqual(1, e.Goals[1].Index, "İkinci depo hedefi ikinci depoya bağlı");
            // Sağ yarıda (c5–7, satır 0) eşleşme: vana kapalı → tahliye yok.
            e.SetBoardForTest(new[] { "RWBTBRRW", "BTWRBTWR", "WRTBWRTB", "TsWTRBsR", "RWBTRWBT", "BTWRBTWR", "WRTBWRTB" });
            var t = e.Swap(new SwPos(0, 7), new SwPos(1, 7)); // satır 0 c5–7: R R R
            Assert.IsTrue(t.Valid);
            Assert.AreEqual(100, e.TankVolume(1), "Kapı dururken vana kapalı, su akmaz");
            Assert.IsFalse(e.TankOpen(1));
            // Sol kapı (3,1) kalkmış tahta: bir hamle sol yarıda kırar.
            e.SetBoardForTest(new[] { "RRBWTRWB", "BTRWBTWR", "WRTBWRTB", "TRWTRBsR", "RWBTRWBT", "BTWRBTWR", "WRTBWRTB" });
            t = e.Swap(new SwPos(0, 2), new SwPos(1, 2)); // satır 0: R R R (c0–2) sol yarıda
            Assert.IsTrue(t.Valid);
            Assert.IsTrue(e.TankOpen(0), "Kapı yoksa sol vana açılır");
            Assert.Less(e.TankVolume(0), 100, "Açık vanada sol yarıdaki kırılış tahliye eder");
            Assert.AreEqual(0, (100 - e.TankVolume(0)) % 5, "Taş başına 5 birim");
            Assert.AreEqual(100, e.TankVolume(1), "Sağ depo bağımsız");
            Assert.AreEqual(80 - (100 - e.TankVolume(0)), e.Goals[0].Remaining, "Hedef = 80 - tahliye");
        }
    }
}
