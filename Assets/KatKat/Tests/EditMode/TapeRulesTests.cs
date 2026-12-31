using System.Collections.Generic;
using KatKat.Game;
using KatKat.Levels;
using KatKat.UI;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>2026-12-22 Bant Kurtarma: ChatGPT Tasarım Belgesi V0.1 kuralları, L01–L10 doğrulaması (minimum hamleler belgedekiyle aynı) ve ekran.</summary>
    public class TapeRulesTests
    {

        /// <summary>2026-12-23 yapımcı: "henüz bölümlere karar vermediğimiz için komple test yapma, sadece ilgili bölümleri test et".
        /// KATKAT_TEST_LEVELS=121,154,... verilirse yalnız o bölümler denetlenir; yoksa hepsi.</summary>
        private static List<TapeLevel> Levels
        {
            get
            {
                string env = System.Environment.GetEnvironmentVariable("KATKAT_TEST_LEVELS");
                if (string.IsNullOrEmpty(env)) return TapeStage.Levels;
                var ids = new HashSet<int>();
                foreach (var p in env.Split(',')) if (int.TryParse(p.Trim(), out int v)) ids.Add(v);
                return TapeStage.Levels.FindAll(l => ids.Contains(l.Id));
            }
        }

        /// <summary>V4.0 (2026-12-23): bütün bölümlerde üreticinin çözücüyle bulduğu en kısa çözüm uzunluğu.</summary>
        private static int Expected(TapeLevel lv) => lv.Solution.Count;

        private static TapeLevel One(params (string id, string color, int x, int y, int len, string dir, int layer)[] tapes)
        {
            var lv = new TapeLevel();
            // Bölüm hemen kazanılmış sayılmasın: köşede ayrı bir bandın altında penguen.
            lv.Animals.Add(new TCell(5, 7));
            lv.Tapes.Add(new TapeDef { Id = "z", Color = "yellow", X = 5, Y = 6, Len = 2, DirName = "up", Dir = TCell.Up, Layer = 1 });
            foreach (var t in tapes)
                lv.Tapes.Add(new TapeDef { Id = t.id, Color = t.color, X = t.x, Y = t.y, Len = t.len, DirName = t.dir, Dir = TapeRules.DirOf(t.dir), Layer = t.layer });
            return lv;
        }

        [Test]
        public void LevelFileHasTenValidLevels()
        {
            Assert.GreaterOrEqual(TapeStage.Levels.Count, 10);
            Assert.LessOrEqual(TapeStage.Levels.Count, GameController.TapeCount);
            foreach (var lv in Levels)
            {
                var st = TapeRules.NewGame(lv);
                foreach (var t in lv.Tapes)
                {
                    Assert.GreaterOrEqual(t.Len, 2, $"L{lv.Id} {t.Id}");
                    for (int k = 0; k < t.Len; k++)
                    {
                        var c = t.Cell(k);
                        Assert.IsTrue(lv.CellOn(c), $"L{lv.Id} {t.Id} sınır/su dışı {c}");
                    }
                    foreach (var o in lv.Tapes)
                        if (o != t && o.Layer == t.Layer)
                            for (int k = 0; k < t.Len; k++) Assert.IsFalse(TapeRules.Covers(o, t.Cell(k)), $"L{lv.Id} {t.Id}/{o.Id} aynı katmanda çakışma");
                }
                foreach (var a in lv.Animals) Assert.GreaterOrEqual(TapeRules.Top(lv, st, a), 0, $"L{lv.Id} örtülmemiş penguen {a}");
                for (int y = 0; y < lv.Rows; y++)
                for (int x = 0; x < lv.Cols; x++)
                    if (lv.CellOn(new TCell(x, y))) Assert.GreaterOrEqual(TapeRules.Top(lv, st, new TCell(x, y)), 0, $"L{lv.Id} boş hücre ({x},{y})");
                Assert.AreEqual(lv.Animals.Count, lv.Kinds.Count, $"L{lv.Id} canlı türleri");
                if (lv.Id <= 10) Assert.AreEqual(lv.Id <= 6, !lv.Limited, $"L{lv.Id} hamle sınırı"); // V4.0 Paket 1: L1–L6 sınırsız
                Assert.AreEqual(TapeStage.Levels.IndexOf(lv) + 1, lv.Id, "bölüm sırası");
            }
        }

        /// <summary>R3 Makas: hamle harcamaz, zincir başlatmaz, tek bant çıkar; yasaklı türler ve engelli bantlar reddedilir.</summary>
        [Test]
        public void ScissorsCutRules()
        {
            int checkedCuts = 0;
            foreach (var lv in Levels)
            {
                var st = TapeRules.NewGame(lv);
                for (int t = 0; t < lv.Tapes.Count; t++)
                {
                    var d = lv.Tapes[t];
                    bool ok = TapeRules.CanCut(lv, st, t);
                    if (d.Folded || d.Bidir || d.Color2 != null || !string.IsNullOrEmpty(d.Split) || st.Ice[t] > 0) // A3.1: kapalı bant kesilebilir
                        Assert.IsFalse(ok, $"L{lv.Id} {d.Id} makasla kesilmemeli");
                    if (!ok) continue;
                    var s2 = st.Clone();
                    var turn = TapeRules.Cut(lv, s2, t);
                    Assert.IsNotNull(turn, $"L{lv.Id} {d.Id}");
                    Assert.AreEqual(st.Used, s2.Used, $"L{lv.Id} makas hamle harcadı");
                    Assert.AreEqual(1, turn.Peeled.Count, $"L{lv.Id} makas zincir başlattı");
                    Assert.AreEqual(st.Cuts + 1, s2.Cuts);
                    Assert.IsFalse(s2.Active[t]);
                    for (int i = 0; i < lv.Tapes.Count; i++) if (i != t) Assert.AreEqual(st.Active[i], s2.Active[i], $"L{lv.Id} başka bant çıktı");
                    checkedCuts++;
                }
            }
            Assert.Greater(checkedCuts, 0);
        }

        /// <summary>A3.1 combo pilot tahtası: üç kırmızı zincir combo verir; yeşil buzlu bant yalnız özel bant patlamasıyla erir.</summary>
        private static TapeLevel ComboBoard()
        {
            var lv = new TapeLevel { Cols = 4, Rows = 3 };
            void Add(string id, string col, int x, int y, int len, string dir, int ice = 0) =>
                lv.Tapes.Add(new TapeDef { Id = id, Color = col, X = x, Y = y, Len = len, DirName = dir, Dir = TapeRules.DirOf(dir), Layer = 1, Ice = ice });
            Add("a", "red", 0, 0, 1, "right"); Add("b", "red", 1, 0, 1, "right"); Add("c", "red", 2, 0, 1, "right");
            Add("d", "yellow", 3, 0, 3, "up");
            Add("e", "teal", 0, 1, 3, "right");
            Add("g", "green", 0, 2, 3, "right", 1);
            lv.Animals.Add(new TCell(0, 2)); lv.Kinds.Add("penguin");
            return lv;
        }

        [Test]
        public void ComboMakesSpecialAndBlastClears()
        {
            var lv = ComboBoard();
            var st = TapeRules.NewGame(lv);
            var t1 = TapeRules.Tap(lv, st, 0);
            Assert.AreEqual(3, t1.Combo);
            CollectionAssert.AreEqual(new[] { 3 }, t1.Converted, "deterministik seçim: eşit komşu, eşit uzaklık → küçük kimlik d");
            Assert.IsTrue(st.Special[3]);
            Assert.IsNull(TapeRules.Tap(lv, st, 5), "buzlu bant soyulamaz");
            var t2 = TapeRules.Tap(lv, st, 3);
            Assert.IsTrue(t2.Blast);
            CollectionAssert.AreEquivalent(new[] { 3, 4 }, t2.Peeled);
            CollectionAssert.AreEqual(new[] { 5 }, t2.IceHit);
            Assert.AreEqual(0, st.Ice[5]);
            Assert.AreEqual(0, t2.Converted.Count, "patlama combo üretmez");
            var t3 = TapeRules.Tap(lv, st, 5);
            Assert.IsTrue(t3.Won);
            Assert.AreEqual(3, st.Used);
            Assert.IsFalse(TapeRules.CanCut(lv, TapeRules.NewGame(lv), 5), "buzlu bant kesilmez");
        }

        /// <summary>P10: 4'lü zincir altın Çapraz Bant verir; Çapraz, oklu ucunun satır ve sütununu katman katman söker; buzlu ve
        /// özel bantta o kol durur, ikisi de yerinde kalır. Çözücü aynı kuralı kullanır.</summary>
        [Test]
        public void FourChainMakesCrossThatClearsRowAndColumn()
        {
            Assert.IsFalse(TapeRules.RewardCross(3, 0)); Assert.IsTrue(TapeRules.RewardCross(4, 0));
            Assert.IsTrue(TapeRules.RewardCross(5, 0)); Assert.IsFalse(TapeRules.RewardCross(5, 1));
            var lv = new TapeLevel { Cols = 5, Rows = 4 };
            void Add(string id, string col, int x, int y, int len, string dir, int ice = 0) =>
                lv.Tapes.Add(new TapeDef { Id = id, Color = col, X = x, Y = y, Len = len, DirName = dir, Dir = TapeRules.DirOf(dir), Layer = 1, Ice = ice });
            Add("a", "red", 0, 0, 1, "right"); Add("b", "red", 1, 0, 1, "right"); Add("c", "red", 2, 0, 1, "right"); Add("d", "red", 3, 0, 1, "right");
            Add("e", "yellow", 0, 1, 3, "right"); // ucu (2,1): satırda f; sütunda g ve h
            Add("f", "mint", 3, 1, 2, "right"); Add("g", "purple", 2, 2, 1, "up"); Add("h", "mint", 2, 3, 1, "up", 1);
            Add("k", "purple", 0, 2, 2, "left"); Add("m", "yellow", 3, 2, 2, "right"); Add("n", "purple", 0, 3, 2, "left"); Add("o", "purple", 3, 3, 2, "right");
            lv.Tapes.Add(new TapeDef { Id = "u", Color = "mint", X = 2, Y = 2, Len = 2, DirName = "right", Dir = TapeRules.DirOf("right"), Layer = 0 }); // g'nin altında, m örtüyor
            lv.Animals.Add(new TCell(0, 3)); lv.Kinds.Add("penguin");
            var st = TapeRules.NewGame(lv);
            var t1 = TapeRules.Tap(lv, st, 0);
            Assert.AreEqual(4, t1.Combo);
            Assert.AreEqual(1, t1.Converted.Count);
            Assert.IsTrue(st.IsCross(t1.Converted[0]));
            var s2 = TapeRules.NewGame(lv);
            int e = TapeRules.IndexOf(lv, "e"), f = TapeRules.IndexOf(lv, "f"), g = TapeRules.IndexOf(lv, "g"), h = TapeRules.IndexOf(lv, "h");
            for (int i = 0; i < 4; i++) s2.Active[i] = false;
            s2.Special[e] = s2.Cross[e] = true; s2.Special[f] = true;
            var copy = s2.Clone();
            Assert.IsTrue(copy.IsCross(e), "kopya özel türü taşır");
            var path = TapeRules.Solve(lv, s2.Clone());
            Assert.IsNotNull(path);
            foreach (int p in path) TapeRules.Tap(lv, copy, p < 0 ? ~p : p, p < 0);
            Assert.IsTrue(TapeRules.Won(lv, copy), "çözücünün yolu gerçek kuralda bölümü bitirir");
            var t2 = TapeRules.Tap(lv, s2, e);
            Assert.IsTrue(t2.Blast && t2.Cross);
            CollectionAssert.AreEqual(new[] { e, g, TapeRules.IndexOf(lv, "u") }, t2.Peeled, "g kalkınca altındaki u da ikinci taramada kalkar");
            Assert.IsTrue(s2.Active[f] && s2.Special[f], "yoldaki özel bant yerinde kalır");
            CollectionAssert.AreEqual(new[] { e }, t2.Triggered, "yoldaki özel bant patlamaz");
            Assert.IsTrue(s2.Active[h], "buzlu bant kalır");
            Assert.AreEqual(0, t2.Converted.Count);
        }

        /// <summary>P12: Elektrik iki dalgada komşudan komşuya sıçrar (dalga başına en çok 2 bant), uzağa ve üçüncü halkaya gitmez.</summary>
        [Test]
        public void ElectricJumpsTwiceToNeighbours()
        {
            var lv = new TapeLevel { Cols = 6, Rows = 3 };
            for (int x = 0; x < 6; x++) lv.Tapes.Add(new TapeDef { Id = "t" + x, Color = "red", X = x, Y = 0, Len = 3, DirName = "up", Dir = TCell.Up, Layer = 1 });
            lv.Animals.Add(new TCell(5, 0)); lv.Kinds.Add("penguin");
            var st = TapeRules.NewGame(lv);
            st.Special[0] = true;
            var plan = TapeRules.PlanOf(lv, st, 0, false);
            CollectionAssert.AreEqual(new[] { 1, 2 }, plan.Tapes);
            CollectionAssert.AreEqual(new[] { 0, 1 }, plan.Wave);
            var turn = TapeRules.Tap(lv, st, 0);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, turn.Peeled);
            var mid = TapeRules.NewGame(lv);
            mid.Special[2] = mid.Cross[2] = true;
            Assert.AreEqual(5, TapeRules.PlanOf(lv, mid, 2, true).Count, "Çapraz bütün satırı alır");
        }

        private static TapeLevel StoneBoard(int cols, int rows, params (string id, int x, int y, string dir)[] tapes)
        {
            var lv = new TapeLevel { Cols = cols, Rows = rows };
            foreach (var t in tapes) lv.Tapes.Add(new TapeDef { Id = t.id, Color = "red", X = t.x, Y = t.y, Len = 1, DirName = t.dir, Dir = TapeRules.DirOf(t.dir), Layer = 1 });
            return lv;
        }

        [Test]
        public void StoneHitsBreakAndGateRescue()
        {
            // Bağımsız safir (3 HP): üç farklı komşu bant birer darbe, sonra kazanma.
            var lv = StoneBoard(3, 3, ("n", 1, 2, "up"), ("s", 1, 0, "down"), ("e", 2, 1, "right"), ("w", 0, 1, "left"));
            lv.Stones.Add(new TapeStone { Id = "x", Kind = "sapphire", Cell = new TCell(1, 1) });
            var st = TapeRules.NewGame(lv);
            Assert.AreEqual(3, st.StoneHp[0]);
            var t1 = TapeRules.Tap(lv, st, 0);
            CollectionAssert.AreEqual(new[] { 0 }, t1.StoneHit[0]);
            Assert.AreEqual(2, st.StoneHp[0]);
            Assert.IsFalse(t1.Won, "gerekli taş kırılmadan kazanılmaz");
            TapeRules.Tap(lv, st, 1);
            var t3 = TapeRules.Tap(lv, st, 2);
            Assert.AreEqual(0, st.StoneHp[0]);
            Assert.IsTrue(t3.Won);
            var path = TapeRules.Solve(lv, TapeRules.NewGame(lv));
            Assert.AreEqual(3, path.Count, "taşlı çözücü en kısa yol");

            // Canlılı zümrüt (2 HP): örtü önce kalkarsa canlı taşta bekler; kendi hücresini örtmek darbe değildir.
            lv = StoneBoard(3, 2, ("c", 1, 0, "down"), ("l", 0, 0, "left"), ("u", 1, 1, "up"));
            lv.Animals.Add(new TCell(1, 0)); lv.Kinds.Add("penguin");
            lv.Stones.Add(new TapeStone { Id = "p", Kind = "emerald", Cell = new TCell(1, 0), Animal = 0 });
            st = TapeRules.NewGame(lv);
            var c1 = TapeRules.Tap(lv, st, 0);
            Assert.AreEqual(0, c1.StoneHit[0].Count);
            Assert.AreEqual(0, c1.Rescued[0].Count, "taş kırılmadan kurtulmaz");
            TapeRules.Tap(lv, st, 1);
            var c3 = TapeRules.Tap(lv, st, 2);
            CollectionAssert.AreEqual(new[] { 0 }, c3.Rescued[0]);
            Assert.IsTrue(c3.Won);
            // Kırılma önce: örtü kalkınca kurtulur.
            st = TapeRules.NewGame(lv);
            TapeRules.Tap(lv, st, 1); var d2 = TapeRules.Tap(lv, st, 2);
            Assert.AreEqual(0, st.StoneHp[0]);
            Assert.AreEqual(0, d2.Rescued[0].Count, "örtü sürüyor");
            Assert.IsTrue(TapeRules.Tap(lv, st, 0).Won);

            // Özel bandın komşusu pembe taş ilk darbede kırılır.
            lv = StoneBoard(3, 1, ("k", 0, 0, "left"), ("m", 2, 0, "right"));
            lv.Stones.Add(new TapeStone { Id = "q", Kind = "pink", Cell = new TCell(1, 0) });
            st = TapeRules.NewGame(lv);
            st.Special[0] = true;
            var b = TapeRules.Tap(lv, st, 0);
            Assert.IsTrue(b.Blast);
            Assert.AreEqual(0, st.StoneHp[0]);

            // Isı tabancası: sonradan açılan bantları ikinci kez eritmez, taşa vurur.
            lv = StoneBoard(3, 1, ("k", 0, 0, "left"), ("m", 2, 0, "right"));
            lv.Stones.Add(new TapeStone { Id = "q", Kind = "sapphire", Cell = new TCell(1, 0) });
            st = TapeRules.NewGame(lv);
            var h = TapeRules.Heat(lv, st, "red");
            Assert.AreEqual(2, h.Peeled.Count);
            Assert.AreEqual(1, st.StoneHp[0]);
            Assert.AreEqual(0, st.Used, "ısı hamle harcamaz");
            Assert.IsNull(TapeRules.Heat(lv, st, "red"));
        }

        [Test]
        public void ExtraAddsMovesOnce()
        {
            var lv = StoneBoard(3, 1, ("k", 0, 0, "left"), ("m", 2, 0, "right"));
            lv.Moves = 1; lv.Animals.Add(new TCell(2, 0)); lv.Kinds.Add("penguin");
            var st = TapeRules.NewGame(lv);
            Assert.IsTrue(TapeRules.Extra(lv, st));
            Assert.AreEqual(4, TapeRules.MoveCap(lv, st));
            Assert.IsFalse(TapeRules.Extra(lv, st), "denemede bir kez");
            TapeRules.Tap(lv, st, 0);
            Assert.IsFalse(TapeRules.Lost(lv, st), "ekstra hakla devam");
        }

        [Test]
        public void SolverUsesSpecialsAndMatchesRules()
        {
            var lv = ComboBoard();
            var path = TapeRules.Solve(lv, TapeRules.NewGame(lv));
            Assert.IsNotNull(path, "özel bantla çözülebilir");
            Assert.AreEqual(3, path.Count);
            foreach (var l in new List<TapeLevel>(Levels) { lv })
            {
                var st = TapeRules.NewGame(l);
                var p2 = TapeRules.Solve(l, st);
                if (p2 == null) continue;
                foreach (int a in p2)
                {
                    if (a >= 20000) { Assert.GreaterOrEqual(TapeRules.Wind(l, st, a - 20000), 0, $"L{l.Id}"); continue; }
                    if (a >= 10000) { Assert.IsTrue(TapeRules.Unzip(l, st, a - 10000), $"L{l.Id}"); continue; }
                    Assert.IsNotNull(TapeRules.Tap(l, st, a < 0 ? ~a : a, a < 0), $"L{l.Id} çözücü adımı kurallarda geçersiz");
                }
                Assert.IsTrue(TapeRules.Won(l, st), $"L{l.Id} çözücü yolu kurallarda kazanmadı");
            }
        }

        [Test]
        public void DesignerSolutionsWinWithinMoves()
        {
            foreach (var lv in Levels)
            {
                var st = TapeRules.NewGame(lv);
                foreach (var id in lv.Solution)
                {
                    if (id.StartsWith("ZIP:")) { Assert.IsTrue(TapeRules.Unzip(lv, st, lv.Zippers.FindIndex(z => z.Id == id.Substring(4))), $"L{lv.Id} {id}"); continue; }
                    if (id.StartsWith("SPOOL:")) { Assert.GreaterOrEqual(TapeRules.Wind(lv, st, lv.Spools.FindIndex(z => z.Id == id.Substring(6))), 0, $"L{lv.Id} {id}"); continue; }
                    int t = TapeRules.IndexOf(lv, id);
                    Assert.IsNotNull(TapeRules.Tap(lv, st, t, id.EndsWith("<")), $"L{lv.Id} {id} sarılamadı");
                }
                Assert.IsTrue(TapeRules.Won(lv, st), "L" + lv.Id);
                Assert.IsFalse(TapeRules.Lost(lv, st), "L" + lv.Id);
            }
        }

        [Test]
        public void SolverMinimumMatchesDesign()
        {
            for (int i = 0; i < Levels.Count; i++)
            {
                var lv = Levels[i];
                var path = TapeRules.Solve(lv, TapeRules.NewGame(lv));
                Assert.IsNotNull(path, "L" + lv.Id);
                Assert.AreEqual(Expected(lv), path.Count, "L" + lv.Id);
                Assert.GreaterOrEqual(path.Count, 2, "tek hamlede biten bölüm L" + lv.Id);
                if (lv.Limited) Assert.LessOrEqual(path.Count, lv.Moves, "L" + lv.Id);
            }
        }

        [Test]
        public void CoveredTapeIsBlockedAndTapIsFree()
        {
            var lv = Levels[1];
            var st = TapeRules.NewGame(lv);
            int free = -1, covered = -1;
            for (int i = 0; i < lv.Tapes.Count; i++)
                if (TapeRules.CanPeel(lv, st, i)) free = i;
                else if (covered < 0) covered = i;
            Assert.GreaterOrEqual(free, 0);
            Assert.GreaterOrEqual(covered, 0);
            Assert.IsNull(TapeRules.Tap(lv, st, covered));
            Assert.AreEqual(0, st.Used);
            Assert.IsNotEmpty(TapeRules.Blockers(lv, st, covered));
            Assert.IsNotNull(TapeRules.Tap(lv, st, free));
            Assert.AreEqual(1, st.Used);
        }

        [Test]
        public void SameColorChainRollsInOneMoveButNotBackwards()
        {
            var lv = One(("a", "red", 0, 0, 2, "right", 1), ("b", "red", 2, 0, 2, "right", 1));
            var st = TapeRules.NewGame(lv);
            var turn = TapeRules.Tap(lv, st, TapeRules.IndexOf(lv, "a"));
            Assert.AreEqual(2, turn.Peeled.Count);
            Assert.AreEqual(1, st.Used);
            var st2 = TapeRules.NewGame(lv);
            Assert.AreEqual(1, TapeRules.Tap(lv, st2, TapeRules.IndexOf(lv, "b")).Peeled.Count);
            Assert.IsTrue(st2.Active[TapeRules.IndexOf(lv, "a")]);
        }

        [Test]
        public void ChainStopsOnOtherColorBlockedOrGap()
        {
            var diff = One(("a", "red", 0, 0, 2, "right", 1), ("b", "mint", 2, 0, 2, "right", 1));
            Assert.AreEqual(1, TapeRules.Tap(diff, TapeRules.NewGame(diff), 1).Peeled.Count);
            var gap = One(("a", "red", 0, 0, 2, "right", 1), ("b", "red", 3, 0, 2, "right", 1));
            Assert.AreEqual(1, TapeRules.Tap(gap, TapeRules.NewGame(gap), 1).Peeled.Count);
            var blocked = One(("a", "red", 0, 0, 2, "right", 1), ("b", "red", 2, 0, 3, "right", 1), ("c", "mint", 4, 0, 2, "up", 2));
            Assert.AreEqual(1, TapeRules.Tap(blocked, TapeRules.NewGame(blocked), 1).Peeled.Count);
            var turn = One(("a", "red", 0, 0, 2, "right", 1), ("b", "red", 2, 0, 3, "up", 1), ("c", "red", 2, 3, 2, "up", 1));
            Assert.AreEqual(3, TapeRules.Tap(turn, TapeRules.NewGame(turn), 1).Peeled.Count, "yön değiştiren zincir");
        }

        [Test]
        public void IceThawsOnSameColorAndJoinsChain()
        {
            // Şartname A3: b sarı buzlu (2); a ve c sarı. a soyulunca buz 1, c soyulunca 0 ve c'nin ok ucundaki b aynı zincirde kalkar.
            var lv = One(("a", "yellow", 0, 0, 2, "right", 1), ("c", "yellow", 0, 1, 2, "right", 1), ("b", "yellow", 2, 1, 2, "right", 1), ("r", "red", 0, 3, 2, "right", 1));
            lv.Tapes[TapeRules.IndexOf(lv, "b")].Ice = 2;
            var st = TapeRules.NewGame(lv);
            int b = TapeRules.IndexOf(lv, "b");
            Assert.IsFalse(TapeRules.CanPeel(lv, st, b), "buzlu bant soyulmaz");
            TapeRules.Tap(lv, st, TapeRules.IndexOf(lv, "r"));
            Assert.AreEqual(2, st.Ice[b], "farklı renk etkisiz");
            TapeRules.Tap(lv, st, TapeRules.IndexOf(lv, "a"));
            Assert.AreEqual(1, st.Ice[b]);
            var turn = TapeRules.Tap(lv, st, TapeRules.IndexOf(lv, "c"));
            Assert.AreEqual(2, turn.Peeled.Count, "çözülen buzlu bant aynı zincirde");
            Assert.IsFalse(st.Active[b]);
            var path = TapeRules.Solve(lv, TapeRules.NewGame(lv));
            Assert.IsNotNull(path);
        }

        [Test]
        public void BidirPeelsEitherWayAndChainsFromChosenEnd()
        {
            // b kırmızı çift yönlü (0..2, y0) sağa; c kırmızı (3,0) yukarı; z kırmızı (0,1) aşağı değil — sol uçta zincir yok.
            var lv = One(("b", "red", 0, 0, 3, "right", 1), ("c", "red", 3, 0, 2, "up", 1), ("d", "mint", 4, 0, 2, "right", 1));
            int b = TapeRules.IndexOf(lv, "b");
            lv.Tapes[b].Bidir = true;
            Assert.AreEqual(2, TapeRules.Tap(lv, TapeRules.NewGame(lv), b).Peeled.Count, "ileri yön zincir");
            var rt = TapeRules.Tap(lv, TapeRules.NewGame(lv), b, true);
            Assert.AreEqual(1, rt.Peeled.Count, "ters yönde zincir yok");
            Assert.IsTrue(rt.Reversed[0]);
            // c'den aşağı... dik giriş: a mavi değil; c ters tanımlı (aşağı) olsa paralel giriş yön çevirir
            var lv2 = One(("a", "red", 0, 0, 3, "right", 1), ("c", "red", 4, 0, 2, "left", 1), ("e", "red", 5, 0, 2, "up", 1));
            int c = TapeRules.IndexOf(lv2, "c");
            lv2.Tapes[c].Bidir = true;
            var t2 = TapeRules.Tap(lv2, TapeRules.NewGame(lv2), TapeRules.IndexOf(lv2, "a"));
            Assert.AreEqual(3, t2.Peeled.Count, "paralel giriş aynı yönde sürer");
            Assert.IsTrue(t2.Reversed[1]);
        }

        [Test]
        public void GlueHoldsUntilTargetGone()
        {
            var lv = One(("f", "red", 0, 0, 3, "right", 1), ("g", "mint", 0, 1, 3, "right", 1));
            int f = TapeRules.IndexOf(lv, "f"), g = TapeRules.IndexOf(lv, "g");
            lv.Tapes[f].Glue = "g";
            var st = TapeRules.NewGame(lv);
            Assert.IsFalse(TapeRules.CanPeel(lv, st, f), "hedef dururken yapışık");
            CollectionAssert.Contains(TapeRules.Blockers(lv, st, f), g);
            TapeRules.Tap(lv, st, g);
            Assert.IsTrue(TapeRules.CanPeel(lv, st, f));
        }

        [Test]
        public void Color2ChainsWithOutputColor()
        {
            var lv = One(("a", "mint", 0, 0, 3, "right", 1), ("b", "red", 3, 0, 2, "right", 1), ("c", "mint", 0, 2, 2, "right", 1));
            int a = TapeRules.IndexOf(lv, "a");
            lv.Tapes[a].Color2 = "red";
            Assert.AreEqual(2, TapeRules.Tap(lv, TapeRules.NewGame(lv), a).Peeled.Count, "turkuaz→kırmızı geçiş kırmızıya zincirlenir");
            lv.Tapes[TapeRules.IndexOf(lv, "b")].Ice = 1;
            var st = TapeRules.NewGame(lv);
            TapeRules.Tap(lv, st, a);
            Assert.AreEqual(0, st.Ice[TapeRules.IndexOf(lv, "b")], "çıkış rengi buzu da çözer");
        }

        [Test]
        public void FoldedOnlyByChain()
        {
            var lv = One(("a", "mint", 0, 0, 2, "right", 1), ("b", "mint", 2, 0, 3, "right", 1));
            int a = TapeRules.IndexOf(lv, "a"), b = TapeRules.IndexOf(lv, "b");
            lv.Tapes[b].Folded = true;
            var st = TapeRules.NewGame(lv);
            Assert.IsNull(TapeRules.Tap(lv, st, b), "kıvrık bant elle soyulmaz");
            Assert.AreEqual(0, st.Used);
            Assert.AreEqual(2, TapeRules.Tap(lv, st, a).Peeled.Count, "zincir kıvrığı açıp soyar");
            CollectionAssert.DoesNotContain(TapeRules.Solve(lv, TapeRules.NewGame(lv)), b);
            var lv2 = One(("c", "mint", 3, 2, 2, "down", 1), ("b", "mint", 2, 0, 3, "right", 1));
            lv2.Tapes[TapeRules.IndexOf(lv2, "b")].Folded = true;
            Assert.AreEqual(1, TapeRules.Tap(lv2, TapeRules.NewGame(lv2), TapeRules.IndexOf(lv2, "c")).Peeled.Count, "giriş dışından gelen zincir kıvrıkta durur");
        }

        [Test]
        public void MovesRunOutLoses()
        {
            // Penguen (5,7) "z" altında; "y" onu örter: iki hamle gerekir, sınır 1.
            var lv = One(("y", "mint", 4, 7, 2, "right", 2), ("x", "purple", 0, 0, 2, "up", 1));
            lv.Moves = 1;
            var st = TapeRules.NewGame(lv);
            var turn = TapeRules.Tap(lv, st, TapeRules.IndexOf(lv, "x"));
            Assert.IsTrue(turn.Lost);
            Assert.IsFalse(TapeRules.Won(lv, st));
            Assert.IsTrue(TapeRules.Over(lv, st));
            Assert.IsNull(TapeRules.Tap(lv, st, TapeRules.IndexOf(lv, "y")));
        }

        [Test, Timeout(3600000)]
        public void HintIsFirstStepOfShortestSolution()
        {
            foreach (var lv in Levels)
            {
                var st = TapeRules.NewGame(lv);
                for (int guard = 0; guard < 40 && !TapeRules.Won(lv, st); guard++)
                {
                    int h = TapeRules.Hint(lv, st);
                    Assert.GreaterOrEqual(h, 0, "L" + lv.Id);
                    int a0 = TapeRules.Solve(lv, st)[0]; // çift yönlüde ters eylem ~t
                    Assert.AreEqual(h, a0 < 0 ? ~a0 : a0);
                    if (h >= 20000) { Assert.GreaterOrEqual(TapeRules.Wind(lv, st, h - 20000), 0); continue; }
                    if (h >= 10000) { Assert.IsTrue(TapeRules.Unzip(lv, st, h - 10000)); continue; }
                    Assert.IsNotNull(TapeRules.Tap(lv, st, h, a0 < 0));
                }
                Assert.IsTrue(TapeRules.Won(lv, st), "L" + lv.Id);
                int idx = lv.Id - 1;
                Assert.AreEqual(Expected(lv), st.Used, "ipucuyla L" + lv.Id);
            }
        }

        /// <summary>V3.1 M01: kilitli bant anahtar kurtulana dek sökülmez; anahtarı örten bant kalkınca kilit hamlesiz açılır.</summary>
        [Test]
        public void LockOpensWhenKeyIsFreed()
        {
            var lv = One(("f", "red", 0, 0, 3, "right", 1), ("g", "mint", 4, 1, 2, "up", 1));
            int f = TapeRules.IndexOf(lv, "f"), g = TapeRules.IndexOf(lv, "g");
            lv.Locks.Add(new TapeLock { Id = "L1", Tape = f, At = new TCell(1, 0), Key = new TCell(4, 1) });
            var st = TapeRules.NewGame(lv);
            Assert.IsFalse(TapeRules.CanPeel(lv, st, f), "kilitli");
            Assert.IsNull(TapeRules.Tap(lv, st, f), "kilitli bant hamle harcamaz");
            Assert.AreEqual(0, st.Used);
            var turn = TapeRules.Tap(lv, st, g);
            Assert.IsNotNull(turn);
            CollectionAssert.AreEqual(new[] { 0 }, turn.Unlocked[0]);
            Assert.IsTrue(TapeRules.CanPeel(lv, st, f), "anahtar kurtuldu, kilit açık");
            Assert.AreEqual(1, st.Used, "kilit açılması hamle harcamaz");
            // Çözücü: önce anahtar, sonra kilitli bant
            var lv2 = One(("f", "red", 0, 0, 3, "right", 1), ("g", "mint", 4, 1, 2, "up", 1));
            lv2.Animals[0] = new TCell(1, 0);
            lv2.Locks.Add(new TapeLock { Id = "L1", Tape = TapeRules.IndexOf(lv2, "f"), At = new TCell(2, 0), Key = new TCell(4, 1) });
            var path = TapeRules.Solve(lv2, TapeRules.NewGame(lv2));
            Assert.AreEqual(2, path.Count);
            Assert.AreEqual(TapeRules.IndexOf(lv2, "g"), path[0]);
        }

        [Test]
        public void ZipperHoldsBothTapesUntilOpened()
        {
            var lv = One(("a", "red", 0, 0, 3, "right", 1), ("b", "mint", 0, 1, 3, "right", 1), ("c", "purple", 1, 0, 2, "up", 2));
            int A = TapeRules.IndexOf(lv, "a"), B = TapeRules.IndexOf(lv, "b"), C = TapeRules.IndexOf(lv, "c");
            lv.Animals[0] = new TCell(2, 0);
            lv.Zippers.Add(new TapeZipper { Id = "Z1", A = A, B = B, Dir = TCell.Right, DirName = "right" });
            var st = TapeRules.NewGame(lv);
            Assert.IsFalse(TapeRules.CanPeel(lv, st, A), "fermuarlı bant");
            Assert.IsFalse(TapeRules.CanUnzip(lv, st, 0), "mor bant yolu örtüyor");
            Assert.IsFalse(TapeRules.Unzip(lv, st, 0));
            Assert.AreEqual(0, st.Used);
            CollectionAssert.AreEqual(new[] { C }, TapeRules.ZipBlockers(lv, st, 0));
            var path = TapeRules.Solve(lv, st);
            CollectionAssert.AreEqual(new[] { C, 10000, A }, path);
            Assert.IsNotNull(TapeRules.Tap(lv, st, C));
            Assert.IsTrue(TapeRules.Unzip(lv, st, 0));
            Assert.AreEqual(2, st.Used, "fermuar 1 hamle");
            Assert.IsTrue(st.Active[A] && st.Active[B], "fermuar bantları sökmez");
            Assert.IsNotNull(TapeRules.Tap(lv, st, A));
            Assert.IsTrue(TapeRules.Won(lv, st));
        }

        [Test]
        public void SpoolOpensReachableStitchesInOrder()
        {
            var lv = One(("a", "red", 0, 0, 3, "right", 1), ("b", "mint", 0, 1, 3, "right", 1), ("c", "purple", 0, 0, 2, "right", 2));
            int A = TapeRules.IndexOf(lv, "a"), B = TapeRules.IndexOf(lv, "b"), C = TapeRules.IndexOf(lv, "c");
            lv.Animals[0] = new TCell(1, 1);
            var sp = new TapeSpool { Id = "S1", Layer = 1, Dock = new TCell(0, 2) };
            sp.Path.Add(new TCell(0, 1)); sp.Path.Add(new TCell(0, 0));
            sp.StitchAt.Add(0); sp.StitchTape.Add(B);
            sp.StitchAt.Add(1); sp.StitchTape.Add(A);
            lv.Spools.Add(sp);
            var st = TapeRules.NewGame(lv);
            Assert.IsFalse(TapeRules.CanPeel(lv, st, B), "dikişli bant");
            Assert.AreEqual(1, TapeRules.SpoolReach(lv, st, 0), "mor bant ikinci dikişi kapatıyor");
            CollectionAssert.AreEqual(new[] { 20000, B }, TapeRules.Solve(lv, st));
            Assert.AreEqual(0, TapeRules.Wind(lv, st, 0));
            Assert.AreEqual(1, st.Spool[0]);
            Assert.AreEqual(1, st.Used);
            Assert.IsTrue(TapeRules.CanPeel(lv, st, B));
            Assert.AreEqual((0, 1), TapeRules.StitchedBy(lv, st, A));
            Assert.IsFalse(TapeRules.CanWind(lv, st, 0), "yeni dikiş yok: eylem yok");
            Assert.IsNotNull(TapeRules.Tap(lv, st, C));
            Assert.AreEqual(1, TapeRules.Wind(lv, st, 0));
            Assert.AreEqual(2, st.Spool[0]);
            Assert.IsTrue(TapeRules.CanPeel(lv, st, A));
        }

        [Test]
        public void StagePlaysEveryLevelToVictoryAndUndo()
        {
            var canvas = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var rt = (RectTransform)canvas.transform;
                rt.sizeDelta = new Vector2(1080f, 2340f);
                var stage = TapeStage.Create(rt, 1);
                for (int n = 1; n <= TapeStage.Levels.Count; n++)
                {
                    if (n > 10 && n % 25 != 0) continue; // 1000 bölüm: ilk 10 + her 25'te bir
                    stage.LoadForTest(n);
                    stage.Tick(0.1f);
                    var lv = stage.LevelForTest;
                    Assert.IsTrue(stage.TapForTest(lv.Solution[0]), "L" + n);
                    stage.FastForward();
                    Assert.AreEqual(1, stage.StateForTest.Used);
                    stage.UndoForTest();
                    Assert.AreEqual(0, stage.StateForTest.Used);
                    foreach (var id in lv.Solution) { Assert.IsTrue(stage.TapForTest(id), $"L{n} {id}"); stage.FastForward(); }
                    Assert.IsTrue(TapeRules.Won(lv, stage.StateForTest), "L" + n);
                    Assert.IsTrue(stage.SheetOpenForTest, "zafer kartı L" + n);
                }
            }
            finally { Object.DestroyImmediate(canvas); }
        }
    }
}
