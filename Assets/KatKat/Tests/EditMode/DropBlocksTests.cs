using KatKat.Core;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>2026-12-04 blok indirme testi kuralları (DropBlocks): tek kat, taşlar aşağı oturur.</summary>
    public class DropBlocksTests
    {
        private static BoardState Board(int w, int h)
        {
            var b = new BoardState(w, h);
            for (int i = 0; i < b.Count; i++) b[i].Active = true;
            return b;
        }

        private static DropBlocks.Piece Single(int col, LayerColor c)
        {
            var p = new DropBlocks.Piece { Cells = new[,] { { 0, 0 } }, Column = col };
            p.Colors[0] = new[] { c };
            return p;
        }

        /// <summary>2026-12-04 (kullanıcı: "tek kat olsun blok indirme"): blok tek kat; taş engelin önünde durur.</summary>
        [Test]
        public void SingleLayer_StoneStopsOnStone()
        {
            Assert.AreEqual(1, DropBlocks.Layers);
            var b = Board(3, 5);
            b[1, 4].Layers.Add(LayerColor.Blue);
            var p = Single(1, LayerColor.Coral);
            int guard = 0;
            while (!DropBlocks.Step(b, p) && guard++ < 20) { }
            CollectionAssert.AreEqual(new[] { LayerColor.Blue }, b[1, 4].Layers, "alttaki taş yerinde");
            CollectionAssert.AreEqual(new[] { LayerColor.Coral }, b[1, 3].Layers, "inen taş üstünde durur");
        }

        [Test]
        public void Settle_StonesFall()
        {
            var b = Board(2, 4);
            b[0, 0].Layers.Add(LayerColor.Coral);
            Assert.IsTrue(DropBlocks.Settle(b));
            CollectionAssert.AreEqual(new[] { LayerColor.Coral }, b[0, 3].Layers);
            Assert.AreEqual(0, b[0, 0].Layers.Count);
            Assert.IsFalse(DropBlocks.Settle(b), "kararlı");
        }

        [Test]
        public void Spawn_NullWhenTopIsFull()
        {
            var b = Board(4, 4);
            for (int x = 0; x < 4; x++)
                for (int y = 0; y < 4; y++) b[x, y].Layers.Add(LayerColor.Blue);
            Assert.IsNull(DropBlocks.Spawn(b, new System.Random(1), new[] { LayerColor.Coral }));
            var e = Board(4, 6);
            var p = DropBlocks.Spawn(e, new System.Random(1), new[] { LayerColor.Coral, LayerColor.Purple });
            Assert.IsNotNull(p);
            Assert.AreEqual(p.Count, p.Colors[0].Length);
        }

        [Test]
        public void DropMode_NoGroupIsNotALoss()
        {
            var b = Board(3, 3);
            b[0, 2].Layers.Add(LayerColor.Coral);
            var s = new LevelState { Board = b, MovesLeft = 10, DropMode = true };
            s.Goals.Add(new GoalState { Type = GoalType.CollectColor, Color = LayerColor.Coral, Amount = 5 });
            Assert.AreEqual(GameStatus.Idle, RulesEngine.Evaluate(s));
        }

        /// <summary>2026-12-04 Test listesi: 10 blok indirme bölümü, kolon 7'den 11'e artar, oyun içi denetimden geçer.</summary>
        /// <summary>Akış/kar bölümleri; ardından 2026-12-06 yılan bölümleri (16 engelsiz, 17 engelli).</summary>
        private const int MainDropLevels = 15;

        /// <summary>2026-12-06 yılan bölümleri: 16 engelsiz, 17 engelli; akış yok, renk görevi var, mama hedefi.</summary>
        [Test]
        public void DropLevels_Snake()
        {
            Assert.AreEqual(19, KatKat.Game.GameController.DropCount); // 18–19 akvaryum kurtarma
            for (int i = 16; i <= 17; i++)
            {
                string id = $"drop_{i:00}";
                string path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "KatKat/Resources/Test3D", id + ".json");
                var d = KatKat.Levels.LevelParser.Parse(System.IO.File.ReadAllText(path), id);
                Assert.AreEqual(i - 15, d.DropSnake, id + " yılan türü");
                Assert.Greater(d.DropSnakeFood, 0, id + " mama hedefi");
                Assert.AreEqual(0, d.DropWater, id + " akış yok");
                Assert.Greater(d.Goals.Count, 0, id + " renk görevi");
            }
        }

        /// <summary>2026-12-11 buzlu kafes: 18 ve 19 kurulu tahta (dropMap tam boy), kafes vuruşu, tam bir dikdörtgen G kafesi, kasa, hamle sınırı; akış ve yılan yok.</summary>
        [Test]
        public void DropLevels_IceCage()
        {
            for (int i = 18; i <= 19; i++)
            {
                string id = $"drop_{i:00}";
                string path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "KatKat/Resources/Test3D", id + ".json");
                var d = KatKat.Levels.LevelParser.Parse(System.IO.File.ReadAllText(path), id);
                Assert.Greater(d.DropCage, 0, id + " kafes vuruşu");
                Assert.Greater(d.MoveLimit, 0, id + " hamle sınırı");
                Assert.AreEqual(d.Height, d.DropMap.Length, id + " tahta kurulu gelir (dizilim tam boy)");
                Assert.AreEqual(0, d.DropWater, id + " akış yok");
                Assert.AreEqual(0, d.DropSnake + d.DropWorker, id + " yılan/işçi yok");
                Assert.AreEqual(0, d.DropView, id + " kayan tahta yok");
                int crates = 0;
                foreach (var row in d.DropMap) { Assert.AreEqual(d.Width, row.Length, id); foreach (var ch in row) if ("wsWSck".IndexOf(ch) >= 0) crates++; }
                Assert.Greater(crates, 0, id + " kasa var");
                int gx0 = 99, gy0 = 99, gx1 = -1, gy1 = -1, gn = 0;
                for (int y = 0; y < d.DropMap.Length; y++) for (int x = 0; x < d.DropMap[y].Length; x++) if (d.DropMap[y][x] == 'G') { gn++; gx0 = System.Math.Min(gx0, x); gy0 = System.Math.Min(gy0, y); gx1 = System.Math.Max(gx1, x); gy1 = System.Math.Max(gy1, y); }
                Assert.AreEqual(4, gn, id + " 2×2 kafes");
                Assert.AreEqual(4, (gx1 - gx0 + 1) * (gy1 - gy0 + 1), id + " kafes dikdörtgen");
            }
        }

        /// <summary>2026-12-08 mağaza denetimi: 1000 ana bölüm ve tüm günlük bulmacalar oyunun doğrulayıcısından geçer
        /// (kayan tahta 2× satır 20 sınırını aşıyordu; 290 bölüm + 398 günlük "yüklenemedi" diyordu).</summary>
        [Test]
        public void DropLevels_AllMainAndDaily_PassValidator()
        {
            var bad = new System.Collections.Generic.List<string>();
            var files = new System.Collections.Generic.List<string>();
            files.AddRange(System.IO.Directory.GetFiles(System.IO.Path.Combine(UnityEngine.Application.dataPath, "KatKat/Resources/Drop"), "drop_*.json"));
            files.AddRange(System.IO.Directory.GetFiles(System.IO.Path.Combine(UnityEngine.Application.dataPath, "KatKat/Resources/Daily"), "daily_d*.json"));
            Assert.GreaterOrEqual(files.Count, 1000);
            foreach (var f in files)
            {
                string id = System.IO.Path.GetFileNameWithoutExtension(f);
                var d = KatKat.Levels.LevelParser.Parse(System.IO.File.ReadAllText(f), id);
                var errors = KatKat.Levels.LevelValidator.ValidateStatic(d, KatKat.Levels.LevelValidator.ScopeFor(d));
                if (errors.Count > 0) bad.Add(id + ": " + errors[0]);
            }
            Assert.IsEmpty(bad, bad.Count + " bölüm geçmedi: " + string.Join("; ", bad.GetRange(0, System.Math.Min(5, bad.Count))));
        }

        [Test]
        public void DropLevels_ColumnsGrow_7To11_AndValidate()
        {
            int prev = 0;
            for (int i = 1; i <= KatKat.Game.GameController.DropCount; i++)
            {
                string id = $"drop_{i:00}";
                string path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "KatKat/Resources/Test3D", id + ".json");
                var d = KatKat.Levels.LevelParser.Parse(System.IO.File.ReadAllText(path), id);
                d.TrialType = "drop3d";
                if (i <= MainDropLevels)
                {
                    Assert.GreaterOrEqual(d.Width, prev, id + " kolon artar");
                    prev = d.Width;
                    if (i == 1) Assert.AreEqual(7, d.Width);
                    if (i == MainDropLevels) Assert.AreEqual(11, d.Width);
                }
                var errors = KatKat.Levels.LevelValidator.ValidateStatic(d, KatKat.Levels.LevelValidator.ScopeFor(d));
                Assert.IsEmpty(errors, id + ": " + string.Join("; ", errors));
                var s = KatKat.Levels.LevelLoader.ToState(d);
                Assert.IsTrue(s.DropMode);
                Assert.IsFalse(DropBlocks.Settle(s.Board), id + " açılışta havada taş yok");
                for (int c = 0; c < s.Board.Count; c++) Assert.LessOrEqual(s.Board[c].Layers.Count, 1, id + " tek kat");
                // Her renk 3D'de ayrı modelle çizilir (aynı görünen iki renk grup olmaz; yeşilin modeli yok).
                var models = new System.Collections.Generic.Dictionary<string, LayerColor>();
                for (int c = 0; c < s.Board.Count; c++)
                    foreach (var col in s.Board[c].Layers)
                    {
                        string m = KatKat.Board3D.BoardRenderer3D.PrefabName(col);
                        if (models.TryGetValue(m, out var other)) Assert.AreEqual(other, col, id + ": " + col + " ve " + other + " aynı görünür (" + m + ")");
                        else models[m] = col;
                    }
            }
        }

        /// <summary>
        /// 2026-12-05 blok indirme buzu (kullanıcı: "grup buzlu alanda içe doğru uzuyorsa o grubun bütün buzu çözülür. Grubun devamı
        /// buzun içinde değilse sadece bitişikteki buzlar çözülür"): bitişik buz bir kat kırılır; aynı renk buz zinciri bütünüyle kırılır.
        /// </summary>
        [Test]
        public void DropIce_AdjacentAndSameColorChain()
        {
            // y0: C  C  C  B
            // y1: C* B* Y* Y*
            // y2: C* Y* Y* B*
            var b = Board(4, 3);
            var C = LayerColor.Coral; var B = LayerColor.Blue; var Y = LayerColor.Yellow;
            LayerColor[,] g = { { C, C, C, B }, { C, B, Y, Y }, { C, Y, Y, B } };
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 4; x++)
                {
                    b[x, y].Layers.Add(g[y, x]);
                    if (y > 0) b[x, y].IceHitsRemaining = 1;
                }
            var s = new LevelState { Board = b, MovesLeft = 10, DropMode = true, DropFilled = true, DropTotal = 12 };
            bool defer = DropBlocks.DeferSettle;
            DropBlocks.DeferSettle = true;
            try
            {
                Assert.IsFalse(b[0, 1].IsSelectable, "buzlu taşa dokunulmaz");
                var r = RulesEngine.TryApply(s, Command.Tap(1, 0));
                Assert.IsTrue(r.Accepted, "grup patlar");
                Assert.AreEqual(0, b[0, 1].IceHitsRemaining, "bitişik, aynı renk");
                Assert.AreEqual(0, b[0, 2].IceHitsRemaining, "aynı renk zincirin devamı");
                Assert.AreEqual(0, b[1, 1].IceHitsRemaining, "bitişik, başka renk");
                Assert.AreEqual(0, b[2, 1].IceHitsRemaining, "bitişik, başka renk");
                Assert.AreEqual(1, b[1, 2].IceHitsRemaining, "başka rengin devamı kırılmaz");
                Assert.AreEqual(1, b[2, 2].IceHitsRemaining);
                Assert.AreEqual(1, b[3, 1].IceHitsRemaining, "bitişik değil");
                Assert.AreEqual(1, b[3, 2].IceHitsRemaining);
            }
            finally { DropBlocks.DeferSettle = defer; }
        }

        /// <summary>2026-12-08 (kullanıcı: "Buzlar tıpkı kasalar gibi olacak roket eritir bitişiğindeki taşlar roket işe patlarsa buz
        /// çözülür"): roketin satırındaki buz ve roketin kırdığı taşa bitişik buz bir kat çözülür; uzaktaki buz kalır.</summary>
        [Test]
        public void DropIce_RocketMeltsLikeCrate()
        {
            bool defer = DropBlocks.DeferSettle;
            DropBlocks.DeferSettle = true;
            try
            {
                var b = Plain(6, 6);
                b[1, 4].Layers.Clear(); b[1, 4].Special = SpecialKind.RocketRow;
                b[4, 4].IceHitsRemaining = 1; // roketin satırında
                b[3, 3].IceHitsRemaining = 1; // roketin kırdığı taşın üstünde
                b[4, 1].IceHitsRemaining = 1; // uzakta
                Assert.IsTrue(RulesEngine.TryApply(SwapLevel(b), Command.Tap(1, 4)).Accepted);
                Assert.AreEqual(0, b[4, 4].IceHitsRemaining, "roket buzu eritir");
                Assert.AreEqual(0, b[3, 3].IceHitsRemaining, "roketle kırılan taşa bitişik buz çözülür");
                Assert.AreEqual(1, b[4, 1].IceHitsRemaining, "uzaktaki buz kalır");
            }
            finally { DropBlocks.DeferSettle = defer; }
        }

        /// <summary>2026-12-08 (kullanıcı: "Buzlu kasalarda yap önce buz erir sonra kasa kırılır 2 vuruş yani").</summary>
        [Test]
        public void DropIce_IcedCrateTwoHits()
        {
            bool defer = DropBlocks.DeferSettle;
            DropBlocks.DeferSettle = true;
            try
            {
                var b = Plain(6, 6);
                b[1, 4].Layers.Clear(); b[1, 4].Special = SpecialKind.RocketRow;
                b[4, 4].Crate = 1; b[4, 4].IceHitsRemaining = 1;
                Assert.IsTrue(RulesEngine.TryApply(SwapLevel(b), Command.Tap(1, 4)).Accepted);
                Assert.AreEqual(0, b[4, 4].IceHitsRemaining, "ilk vuruş buzu eritir");
                Assert.AreEqual(1, b[4, 4].Crate, "kasa duruyor");
            }
            finally { DropBlocks.DeferSettle = defer; }
        }

        /// <summary>2026-12-05 (kullanıcı: "4 grup taşta 1 hücre buz 5-6 grup taşta 4 buz kırar 7-8 taşta 5 buz kırar 9 ve üstünde 7 buz
        /// kırar. tabi bu 8 kolonlu tahta için"): geniş tahtada kolonla orantılı.</summary>
        [Test]
        public void DropIce_SkillHitsScaleWithColumns()
        {
            int[] sizes = { 3, 4, 5, 6, 7, 8, 9, 14 };
            int[] at8 = { 0, 1, 4, 4, 5, 5, 7, 7 };
            int[] at12 = { 0, 2, 6, 6, 8, 8, 11, 11 };
            for (int i = 0; i < sizes.Length; i++)
            {
                Assert.AreEqual(at8[i], KatKat.Game.GameController.DropIceSkillHits(sizes[i], 8), sizes[i] + " taş, 8 kolon");
                Assert.AreEqual(at12[i], KatKat.Game.GameController.DropIceSkillHits(sizes[i], 12), sizes[i] + " taş, 12 kolon");
            }
        }

        /// <summary>
        /// 2026-12-06 (kullanıcı: "7 kolonlu kolay bölümde blokta soru işareti olmasın. Görev taşı 1 tane olsun ve %60 ... orta %70 ... zor
        /// blokta soru işareti ve görev taşı %65"): 15 bölüm, 7–11 kolonun her birinde kolay/orta/zor. Renk görevi yalnız kar
        /// bölümlerinde (1–3 ve 15): kolay 1, orta ve zor 2 renk.
        /// </summary>
        [Test]
        public void DropLevels_TiersAndSnow()
        {
            for (int i = 1; i <= KatKat.Game.GameController.DropCount; i++)
            {
                string id = $"drop_{i:00}";
                string path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "KatKat/Resources/Test3D", id + ".json");
                var d = KatKat.Levels.LevelParser.Parse(System.IO.File.ReadAllText(path), id);
                if (i > MainDropLevels) continue;
                int tier = KatKat.Game.GameController.DropTier(i);
                Assert.AreEqual((i - 1) % 3, tier, id);
                Assert.AreEqual(7 + (i - 1) / 3, d.Width, id + " kolon");
                bool snow = i <= 3 || i == 15;
                Assert.IsNull(d.DropIce, id + " buz satırı yok");
                Assert.AreEqual(snow, d.DropFlow == "snow", id);
                Assert.AreEqual(snow ? (tier == 0 ? 1 : 2) : 0, d.Goals.Count, id + " görev taşı sayısı");
            }
            Assert.AreEqual(0.6f, KatKat.Game.GameController.DropGoalShareFor(0), 1e-4f);
            Assert.AreEqual(0.7f, KatKat.Game.GameController.DropGoalShareFor(1), 1e-4f);
            Assert.AreEqual(0.65f, KatKat.Game.GameController.DropGoalShareFor(2), 1e-4f);
            Assert.IsFalse(KatKat.Game.GameController.DropTierMystery(0));
            Assert.IsFalse(KatKat.Game.GameController.DropTierMystery(1));
            Assert.IsTrue(KatKat.Game.GameController.DropTierMystery(2));
            // 2026-12-06: ilk üç bölüm 3 renk ve blokta sürpriz taş; sonra 4 renk, sürpriz yalnız zorda.
            Assert.AreEqual(5, KatKat.Game.GameController.DropColorsFor(KatKat.Game.GameController.DropFiveColorLevel), "ileri bölüm 5 renk");
            for (int lv = 1; lv <= 15; lv++)
            {
                Assert.AreEqual(lv <= KatKat.Game.GameController.DropThreeColorLevels ? 3 : lv >= KatKat.Game.GameController.DropFiveColorLevel ? 5 : 4, KatKat.Game.GameController.DropColorsFor(lv), "renk " + lv);
                // 2026-12-08: soru işaretli taş kalktı (yerine blokta buzlu taş).
                Assert.IsFalse(KatKat.Game.GameController.DropLevelMystery(lv), "sürpriz " + lv);
            }
        }

        /// <summary>2026-12-08: dar tahtanın blokları 3 taş (ya da 4 taşlık kare); buz 4. bölümden, kasa 40. bölümden sonra.</summary>
        [Test]
        public void DropBlocks_SmallBoardShapesAndIce()
        {
            var rng = new System.Random(5);
            var pal = new System.Collections.Generic.List<LayerColor> { LayerColor.Coral, LayerColor.Purple, LayerColor.Blue };
            for (int n = 0; n < 200; n++)
            {
                var p = DropBlocks.Make(rng, pal, 0.3f, true);
                bool square = p.Count == 4;
                Assert.IsTrue(p.Count == 3 || square, "3 taş ya da kare");
                if (square) { int w = 0, h = 0; for (int i = 0; i < 4; i++) { w = System.Math.Max(w, p.Dx(i) + 1); h = System.Math.Max(h, p.Dy(i) + 1); } Assert.AreEqual(2, w); Assert.AreEqual(2, h); }
            }
            Assert.AreEqual(3, KatKat.Game.GameController.DropBlockIceFrom);
            Assert.AreEqual(0.0, KatKat.Game.GameController.DropBlockCrateChance(40));
            Assert.Greater(KatKat.Game.GameController.DropBlockCrateChance(41), 0.0);
        }

        /// <summary>2026-12-08 (kullanıcı: "Prizma bazen yer değişmiyor"): prizma blok indirmede buzlu taşa da sürüklenir.</summary>
        [Test]
        public void DropPrism_DragsOntoIcedStone()
        {
            var b = new BoardState(2, 1);
            b[0, 0].Active = b[1, 0].Active = true;
            b[0, 0].Special = SpecialKind.Rainbow;
            b[1, 0].Layers.Add(LayerColor.Coral); b[1, 0].IceHitsRemaining = 1;
            Assert.AreEqual(RejectReason.None, RulesEngine.ValidateSpecialDrag(b, Command.Swap(0, 0, 0), true));
            Assert.AreEqual(RejectReason.SpecialDragInvalid, RulesEngine.ValidateSpecialDrag(b, Command.Swap(0, 0, 0), false));
            Assert.IsTrue(RulesEngine.DropPrismLimited, "prizma en yakın taşlarla sınırlı");
        }

        /// <summary>2026-12-05 kaydırma: hızlı takas denetimi kopyalı denetimle aynı; sürpriz taş seçilemez ve gruba girmez.</summary>
        [Test]
        public void DropSwap_FastValidateAndMystery()
        {
            var b = new BoardState(3, 2);
            LayerColor A = LayerColor.Coral, B = LayerColor.Purple;
            LayerColor[,] g = { { A, B, A }, { B, A, B } };
            for (int y = 0; y < 2; y++)
                for (int x = 0; x < 3; x++) { b[x, y].Active = true; b[x, y].Layers.Add(g[y, x]); }
            // (1,0) B ile (1,1) A yer değişince üst satır A A A olur.
            Assert.IsTrue(RulesEngine.ValidateSwapFast(b, 1, 0, 1, 1));
            Assert.AreEqual(RejectReason.None, RulesEngine.ValidateSwap(b, Command.Swap(1, 0, 1), out _));
            Assert.AreEqual(B, b[1, 0].Top, "hızlı denetim tahtayı geri alır");
            Assert.IsFalse(RulesEngine.ValidateSwapFast(b, 0, 0, 0, 1), "grup kurmayan takas");
            b[1, 1].Mystery = true;
            Assert.IsFalse(b[1, 1].IsSelectable, "sürpriz taş seçilemez");
            Assert.IsFalse(RulesEngine.ValidateSwapFast(b, 1, 0, 1, 1), "sürpriz taşla takas yok");
            Assert.IsTrue(b[1, 1].Clone().Mystery);
        }

        /// <summary>
        /// 2026-12-06 sıra/kare kuralı (kullanıcı: "alt 3lü patlar üsteki aynı renk dahi olsa patlamaz. mutlaka ya dikeyde yada yatayda
        /// 3lemesi lazım kare hariç"): L üçlü patlamaz; yatay 3 + üstündeki taş → yalnız alttaki 3; 2x2 kare patlar.
        /// </summary>
        [Test]
        public void DropLineMatch_RowsColumnsSquare()
        {
            LayerColor A = LayerColor.Coral, B = LayerColor.Purple, C = LayerColor.Blue;
            BoardState Make(LayerColor[,] g)
            {
                var bb = new BoardState(g.GetLength(1), g.GetLength(0));
                for (int y = 0; y < g.GetLength(0); y++)
                    for (int x = 0; x < g.GetLength(1); x++) { bb[x, y].Active = true; bb[x, y].Layers.Add(g[y, x]); }
                return bb;
            }
            var l = Make(new[,] { { B, A }, { A, A } });
            Assert.IsFalse(LineMatch.Any(l), "L üçlü patlamaz");
            Assert.AreEqual(0, LineMatch.At(l, 1, 1).Count);
            var t = Make(new[,] { { B, C, A }, { A, A, A } });
            var g0 = LineMatch.At(t, 0, 1);
            CollectionAssert.AreEquivalent(new[] { t.Index(0, 1), t.Index(1, 1), t.Index(2, 1) }, g0, "yalnız alttaki 3");
            Assert.AreEqual(0, LineMatch.At(t, 2, 0).Count, "üstteki aynı renk patlamaz");
            var v = Make(new[,] { { A, B }, { A, C }, { A, B } });
            Assert.AreEqual(3, LineMatch.At(v, 0, 0).Count, "dikey 3");
            var sq = Make(new[,] { { A, A, B }, { A, A, C } });
            Assert.AreEqual(4, LineMatch.At(sq, 1, 1).Count, "2x2 kare");
            Assert.AreEqual(1, LineMatch.Groups(sq).Count);
            // Kaydırma: L'yi tamamlayan değişim geçersiz, sırayı tamamlayan geçerli.
            var s = Make(new[,] { { B, B, A }, { A, A, C } });
            Assert.IsFalse(RulesEngine.ValidateSwapFast(s, 1, 0, 2, 0, true), "L kuran değişim geçmez");
            Assert.IsTrue(RulesEngine.ValidateSwapFast(s, 2, 0, 2, 1, true), "alt satırı A A A yapan değişim");
            Assert.IsTrue(RulesEngine.ValidateSwapFast(s, 1, 0, 2, 0), "bitişik kuralda L geçerdi");
        }

        /// <summary>
        /// 2026-12-06 kasa ve tahta özel taşı: düz 4'lü sıra kaydırılan hücrede yatay roket bırakır (tepsiye gitmez), 5'li sıra prizma;
        /// yandaki ahşap kasa kırılır ve altındaki taş açılır, çelik kasa ahşaba döner; kasalı taş seçilemez.
        /// </summary>
        [Test]
        public void DropCrate_HitsAndBoardSpecials()
        {
            LayerColor A = LayerColor.Coral, B = LayerColor.Purple, C = LayerColor.Blue, D = LayerColor.Yellow;
            var b = new BoardState(5, 3);
            LayerColor?[,] g = { { C, D, C, D, C }, { A, A, B, A, D }, { B, D, A, B, D } };
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 5; x++) { b[x, y].Active = true; if (g[y, x].HasValue) b[x, y].Layers.Add(g[y, x].Value); }
            b[0, 2].Crate = 1;
            b[3, 2].Crate = 2;
            Assert.IsTrue(DropBlocks.Occupied(b, 0, 2, 0), "kasa dolu sayılır");
            Assert.IsFalse(b[0, 2].IsSelectable);
            var s = new LevelState { Board = b, MovesLeft = 10, DropMode = true, DropFilled = true, DropTotal = 12, DropLineMatch = true, SpecialsEnabled = true, RowRocketsOnly = true, TrayLimit = 0 };
            bool defer = DropBlocks.DeferSettle;
            DropBlocks.DeferSettle = true;
            try
            {
                var r = RulesEngine.TryApply(s, Command.Swap(2, 1, 1)); // (2,1) B ile (2,2) A: orta satır A A A A
                Assert.IsTrue(r.Accepted, "4'lü sıra");
                Assert.AreEqual(SpecialKind.RocketRow, b[2, 1].Special, "roket kaydırılan hücrede");
                Assert.AreEqual(0, b[2, 1].Layers.Count, "roket hücresinde taş yok");
                Assert.AreEqual(0, s.Tray.Count, "tepsiye gitmez");
                Assert.AreEqual(0, b[0, 2].Crate, "yandaki ahşap kasa kırıldı");
                Assert.AreEqual(1, b[0, 2].Layers.Count, "kasanın altındaki taş açıldı");
                Assert.IsTrue(b[0, 2].IsSelectable);
                Assert.AreEqual(1, b[3, 2].Crate, "çelik kasa ahşaba döndü");
                Assert.IsTrue(DropBlocks.Occupied(b, 2, 1, 0), "tahtadaki özel taş dolu sayılır");
            }
            finally { DropBlocks.DeferSettle = defer; }
            var p = new BoardState(5, 2);
            LayerColor[,] h = { { A, A, B, A, A }, { C, D, A, D, C } };
            for (int y = 0; y < 2; y++) for (int x = 0; x < 5; x++) { p[x, y].Active = true; p[x, y].Layers.Add(h[y, x]); }
            var ps = new LevelState { Board = p, MovesLeft = 10, DropMode = true, DropFilled = true, DropTotal = 10, DropLineMatch = true, SpecialsEnabled = true, RowRocketsOnly = true, TrayLimit = 0 };
            DropBlocks.DeferSettle = true;
            try
            {
                Assert.IsTrue(RulesEngine.TryApply(ps, Command.Swap(2, 0, 1)).Accepted);
                // 2026-12-08 (kullanıcı: "4 taşa roket, 5 taşa bomba, 6 taşa prizma").
                Assert.AreEqual(SpecialKind.Bomb, p[2, 0].Special, "5'li sıra bomba");
            }
            finally { DropBlocks.DeferSettle = defer; }
            var p6 = new BoardState(6, 2);
            LayerColor[,] h6 = { { A, A, B, A, A, A }, { C, D, A, D, C, D } };
            for (int y = 0; y < 2; y++) for (int x = 0; x < 6; x++) { p6[x, y].Active = true; p6[x, y].Layers.Add(h6[y, x]); }
            var ps6 = new LevelState { Board = p6, MovesLeft = 10, DropMode = true, DropFilled = true, DropTotal = 12, DropLineMatch = true, SpecialsEnabled = true, RowRocketsOnly = true, TrayLimit = 0 };
            DropBlocks.DeferSettle = true;
            try
            {
                Assert.IsTrue(RulesEngine.TryApply(ps6, Command.Swap(2, 0, 1)).Accepted);
                Assert.AreEqual(SpecialKind.Rainbow, p6[2, 0].Special, "6'lı sıra prizma");
            }
            finally { DropBlocks.DeferSettle = defer; }
            // 2026-12-06 (kullanıcı: "Birde 3 e 3 L şeklinde de prizma vermeli"): yatay 3'lü ile dikey 3'lü köşede birleşince prizma.
            var lb = new BoardState(4, 3);
            LayerColor[,] lh = { { A, A, C, B }, { A, B, A, D }, { A, D, B, D } };
            for (int y = 0; y < 3; y++) for (int x = 0; x < 4; x++) { lb[x, y].Active = true; lb[x, y].Layers.Add(lh[y, x]); }
            var ls = new LevelState { Board = lb, MovesLeft = 10, DropMode = true, DropFilled = true, DropTotal = 12, DropLineMatch = true, SpecialsEnabled = true, RowRocketsOnly = true, TrayLimit = 0 };
            DropBlocks.DeferSettle = true;
            try
            {
                Assert.IsTrue(RulesEngine.TryApply(ls, Command.Swap(2, 0, 1)).Accepted);
                Assert.AreEqual(SpecialKind.Bomb, lb[2, 0].Special, "3+3 L (5 taş) bomba");
            }
            finally { DropBlocks.DeferSettle = defer; }
            // 2026-12-08 (kullanıcı: "4 lü küptede roket oluşurken"): 2x2 kare roket verir.
            var sq = new BoardState(4, 3);
            LayerColor[,] sh = { { A, A, C, D }, { A, B, D, C }, { C, A, B, D } };
            for (int y = 0; y < 3; y++) for (int x = 0; x < 4; x++) { sq[x, y].Active = true; sq[x, y].Layers.Add(sh[y, x]); }
            var ss = new LevelState { Board = sq, MovesLeft = 10, DropMode = true, DropFilled = true, DropTotal = 12, DropLineMatch = true, SpecialsEnabled = true, RowRocketsOnly = true, TrayLimit = 0 };
            DropBlocks.DeferSettle = true;
            try
            {
                var rq = RulesEngine.TryApply(ss, Command.Swap(1, 1, 1));
                Assert.IsTrue(rq.Accepted, "2x2 kare");
                Assert.AreEqual(SpecialKind.RocketRow, sq[1, 1].Special, "2x2 kare roket");
                Assert.AreEqual(SpecialKind.RocketRow, rq.SpecialCreated, "kare roketi kasaya yarım roket gönderir (SpecialCreated)");
            }
            finally { DropBlocks.DeferSettle = defer; }
            Assert.AreEqual(5, KatKat.Game.GameController.CrateHeight(1, 0, 9));
            Assert.AreEqual(4, KatKat.Game.GameController.CrateHeight(1, 0, 7), "7 kolonda bir sıra alçak");
            Assert.AreEqual(0, KatKat.Game.GameController.CrateHeight(1, 3, 7), "7 kolon V ortası boş");
            Assert.AreEqual(1, KatKat.Game.GameController.CrateHeight(1, 4, 9));
            Assert.AreEqual(3, KatKat.Game.GameController.CrateHeight(4, 4, 9), "piramit tepesi");
            // 10 kolon en yüksek 7, 12 kolon 9 satır.
            foreach (var (w, top) in new[] { (10, 7), (12, 9) })
                for (int layout = 1; layout <= 4; layout++)
                {
                    int max = 0;
                    for (int x = 0; x < w; x++) max = System.Math.Max(max, KatKat.Game.GameController.CrateHeight(layout, x, w));
                    Assert.AreEqual(top, max, w + " kolon, dizilim " + layout);
                }
            Assert.AreEqual(1, KatKat.Game.GameController.CrateHeight(1, 4, 10), "V ortası 1");
        }

        /// <summary>2026-12-06 kaydırma prizması: tek prizma en yakın 8 taşı patlatır; iki prizma tahtayı (kasalar dahil) temizler.</summary>
        [Test]
        public void DropPrism_LimitAndDouble()
        {
            LayerColor A = LayerColor.Coral, B = LayerColor.Purple;
            System.Func<BoardState> make = () =>
            {
                var bb = new BoardState(8, 6);
                for (int y = 0; y < 6; y++) for (int x = 0; x < 8; x++) { bb[x, y].Active = true; bb[x, y].Layers.Add((x + y) % 2 == 0 ? A : B); }
                return bb;
            };
            System.Func<BoardState, LevelState> state = bb => new LevelState { Board = bb, MovesLeft = 10, DropMode = true, DropFilled = true, DropTotal = 48, DropLineMatch = true, SpecialsEnabled = true, RowRocketsOnly = true, TrayLimit = 0 };
            System.Func<BoardState, LayerColor, int> count = (bb, c) => { int n = 0; for (int i = 0; i < bb.Count; i++) if (bb[i].Layers.Count > 0 && bb[i].Top == c) n++; return n; };
            bool defer = DropBlocks.DeferSettle;
            DropBlocks.DeferSettle = true;
            try
            {
                var b = make();
                b[0, 0].Layers.Clear(); b[0, 0].Special = SpecialKind.Rainbow;
                Assert.Greater(count(b, B), RulesEngine.DropPrismMax, "kurulumda sınırdan çok mor");
                Assert.IsTrue(RulesEngine.TryApply(state(b), Command.Swap(0, 0, 0)).Accepted, "prizma taşa sürüklenir");
                int before = 24;
                // 2026-12-08 (kullanıcı: "Prizma yine eskisi gibi tüm taşları değilde belirli sayıda taşı patlatsın"): en yakın DropPrismMax taş.
                Assert.AreEqual(before - RulesEngine.DropPrismMax, count(b, B), "prizma yalnız en yakın 16 taşı kırar");
                Assert.AreEqual(23, count(b, A), "başka renk dokunulmaz");

                var d = make();
                d[0, 0].Layers.Clear(); d[0, 0].Special = SpecialKind.Rainbow;
                d[1, 0].Layers.Clear(); d[1, 0].Special = SpecialKind.Rainbow;
                d[4, 3].Crate = 2; // öbür rengin (mor) taşı üstünde
                Assert.IsTrue(RulesEngine.TryApply(state(d), Command.Swap(0, 0, 0)).Accepted, "prizma + prizma");
                // 2026-12-06 (kullanıcı: "prizma ile prizma çarpıştığında tahtadaki bir rengin bütün taşlarını patlatsın o renk tahtada
                // en çok olan taş olsun"): açıkta en çok mercan (11, mor 10 + kasa altında 1) biter; öbür renk yerinde, kasa yalnız yan patlamadan vuruş alır.
                Assert.AreEqual(0, count(d, A), "en çok olan renk bitti");
                Assert.AreEqual(23, count(d, B), "öbür renk yerinde");
                Assert.AreEqual(1, d[4, 3].Crate, "kasa kırılmaz, yanındaki patlamadan bir vuruş");
            }
            finally { DropBlocks.DeferSettle = defer; }
        }

        /// <summary>2026-12-08 (kullanıcı: "5 taşa bomba … Çevresindeki 5 taşı patlatacak"): dokunulan bomba en yakın 5 taşı kırar.</summary>
        [Test]
        public void DropBomb_BreaksNearestFive()
        {
            LayerColor A = LayerColor.Coral, B = LayerColor.Purple;
            var b = new BoardState(6, 5);
            for (int y = 0; y < 5; y++) for (int x = 0; x < 6; x++) { b[x, y].Active = true; b[x, y].Layers.Add((x + y) % 2 == 0 ? A : B); }
            b[2, 2].Layers.Clear(); b[2, 2].Special = SpecialKind.Bomb;
            var s = new LevelState { Board = b, MovesLeft = 10, DropMode = true, DropFilled = true, DropTotal = 30, DropLineMatch = true, SpecialsEnabled = true, RowRocketsOnly = true, TrayLimit = 0 };
            int stones() { int n = 0; for (int i = 0; i < b.Count; i++) if (b[i].Layers.Count > 0) n++; return n; }
            Assert.AreEqual(29, stones());
            bool defer = DropBlocks.DeferSettle;
            DropBlocks.DeferSettle = true;
            try
            {
                Assert.IsTrue(RulesEngine.TryApply(s, Command.Tap(2, 2)).Accepted, "bombaya dokunulur");
                Assert.AreEqual(29 - RulesEngine.DropBombStones, stones(), "en yakın 5 taş kırıldı");
                Assert.AreEqual(SpecialKind.None, b[2, 2].Special, "bomba gitti");
                foreach (var (x, y) in new[] { (1, 2), (3, 2), (2, 1), (2, 3) }) Assert.AreEqual(0, b[x, y].Layers.Count, "bitişik taş kırıldı " + x + "," + y);
                Assert.AreEqual(1, b[5, 4].Layers.Count, "uzak taş yerinde");
            }
            finally { DropBlocks.DeferSettle = defer; }
        }

        /// <summary>2026-12-05 buz biçimleri: merdiven, piramit, dağınık (8 kolon, 3 satır).</summary>
        [Test]
        public void DropIce_Shapes()
        {
            System.Func<string, int, int[]> heights = (shape, seed) =>
            {
                var h = new int[8];
                for (int x = 0; x < 8; x++)
                    for (int k = 0; k < 3; k++)
                        if (KatKat.Game.GameController.DropIceMask(shape, x, k, 8, 3, seed)) h[x]++;
                return h;
            };
            CollectionAssert.AreEqual(new[] { 3, 3, 3, 3, 3, 3, 3, 3 }, heights(null, 1), "varsayılan: üç satır");
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 2, 2, 2, 3, 3 }, heights("stairs", 1), "merdiven soldan yükselir");
            CollectionAssert.AreEqual(new[] { 3, 3, 2, 2, 2, 1, 1, 1 }, heights("stairsR", 1), "merdiven sağdan yükselir");
            CollectionAssert.AreEqual(new[] { 1, 2, 2, 3, 3, 2, 2, 1 }, heights("pyramid", 1), "piramit");
            for (int seed = 0; seed < 50; seed++)
            {
                int total = 0;
                for (int k = 0; k < 3; k++)
                {
                    int row = 0;
                    for (int x = 0; x < 8; x++) if (KatKat.Game.GameController.DropIceMask("scatter", x, k, 8, 3, seed)) row++;
                    Assert.That(row, Is.InRange(2, 7), "dağınık: her satırda en az iki, hepsi değil (seed " + seed + ")");
                    total += row;
                }
                Assert.That(total, Is.LessThan(20), "dağınık: alanın bir kısmı");
            }
        }

        // ---- 2026-12-05 su: tahliye yalnız dibe kadar açık sütundan, akış tepe dolunca durur, kayıp yok ----

        private static void Run(DropWater w, System.Func<int, int, bool> open, float seconds)
        {
            for (float t = 0f; t < seconds; t += 0.02f) w.Step(0.02f, open);
        }

        [Test]
        public void DropWater_NoFlowBeforeStart_ThenFillsOpenTop()
        {
            var w = new DropWater(4, 4, 5f, 6f);
            // Yalnız üst sıra açık (altı taş).
            System.Func<int, int, bool> open = (x, y) => y == 0;
            Run(w, open, 1f);
            Assert.AreEqual(0f, w.OnBoard, 1e-4f, "ilk patlamadan önce akış yok");
            w.Started = true;
            Run(w, open, 5f);
            Assert.AreEqual(4f, w.OnBoard, 0.01f, "üst sıra doldu");
            Assert.AreEqual(2f, w.Tank, 0.01f, "tepe dolunca akış durdu, su tankta kaldı");
            Assert.AreEqual(0f, w.Drained, 1e-4f, "kapalı dipten tahliye yok");
            Assert.IsFalse(w.Moving, "su durdu");
        }

        [Test]
        public void DropWater_DrainsOnlyThroughOpenColumn()
        {
            var w = new DropWater(4, 4, 5f, 6f) { Started = true };
            // Sütun 2 dibe kadar açık; diğerlerinde yalnız üst sıra.
            System.Func<int, int, bool> open = (x, y) => y == 0 || x == 2;
            Run(w, open, 20f);
            Assert.IsTrue(w.Done, "açık sütundan görev kadar tahliye");
            Assert.AreEqual(6f, w.Drained + w.Tank + w.OnBoard, 0.01f, "kayıp yok");
            Assert.AreEqual(6f, w.Drained, 0.05f, "tankın hepsi aktı");
        }

        [Test]
        public void DropWater_StoneDisplacesWaterUp()
        {
            var w = new DropWater(1, 3, 1f, 2f) { Started = true };
            bool stone = false;
            System.Func<int, int, bool> open = (x, y) => y < 2 && !(stone && y == 1);
            Run(w, open, 3f);
            Assert.AreEqual(2f, w.OnBoard, 0.01f, "iki hücre doldu");
            stone = true;
            w.Step(0.02f, open);
            Assert.AreEqual(1f, w[0, 0], 0.01f, "üst hücre dolu");
            Assert.AreEqual(0f, w[0, 1], 1e-4f, "taşın hücresinde su yok");
            Assert.AreEqual(2f, w.Tank + w.OnBoard, 0.01f, "sığmayan su tanka döndü");
        }

        [Test]
        public void DropWater_FlowKinds()
        {
            for (int i = 1; i <= KatKat.Game.GameController.DropCount; i++)
            {
                string id = $"drop_{i:00}";
                string path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "KatKat/Resources/Test3D", id + ".json");
                var d = KatKat.Levels.LevelParser.Parse(System.IO.File.ReadAllText(path), id);
                if (i > MainDropLevels) { Assert.AreEqual(0, d.DropWater, id + " yılan bölümünde akış yok"); continue; }
                // 2026-12-06 akış türleri (15 bölüm): 7 kolon kar, 8 su, 9 kum, 10 çakıl, 11 kolon lav, lav, kar; görev yalnız akış.
                string kind = i <= 3 || i == 15 ? "snow" : i <= 6 ? "" : i <= 9 ? "sand" : i <= 12 ? "gravel" : "lava";
                bool want = kind != null;
                Assert.AreEqual(want, d.DropWater > 0, id);
                if (!want) continue;
                if (kind != "snow") Assert.AreEqual(0, d.Goals.Count, id + " görev yalnız akış");
                Assert.AreEqual(kind, d.DropFlow ?? "", id + " akış türü");
            }
        }

        private static LevelState SwapLevel(BoardState b) =>
            new LevelState { Board = b, MovesLeft = 10, DropMode = true, DropFilled = true, DropTotal = b.Count, DropLineMatch = true, SpecialsEnabled = true, RowRocketsOnly = true, TrayLimit = 0 };

        /// <summary>Eşleşmesiz dolgu: 4 renk, satırda ardışık, sütunda iki adım kayık (3'lü sıra ve 2x2 kare yok).</summary>
        private static BoardState Plain(int w, int h)
        {
            var cs = new[] { LayerColor.Coral, LayerColor.Purple, LayerColor.Blue, LayerColor.Yellow };
            var b = Board(w, h);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) b[x, y].Layers.Add(cs[(x + 2 * y) % 4]);
            return b;
        }

        [Test]
        public void DropSwap_DifferentColorL_NoSpecial()
        {
            // 2026-12-06 (kullanıcı: "Farklı renklerde 3'lü L olunca da prizma veriyor. Tek renk L oluşturduğunda vermeli").
            LayerColor R = LayerColor.Coral, B = LayerColor.Blue, C = LayerColor.Purple, D = LayerColor.Yellow;
            var b = Board(4, 4);
            LayerColor[,] g = { { R, R, B, D }, { D, C, R, C }, { C, D, B, D }, { D, C, B, C } };
            for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) b[x, y].Layers.Add(g[y, x]);
            var s = SwapLevel(b);
            bool defer = DropBlocks.DeferSettle;
            DropBlocks.DeferSettle = true;
            try
            {
                Assert.IsTrue(RulesEngine.TryApply(s, Command.Swap(2, 0, 1)).Accepted, "kırmızı yatay 3 + mavi dikey 3");
                for (int i = 0; i < b.Count; i++) Assert.IsFalse(b[i].HasSpecial, "iki renkli L özel taş vermez");
                Assert.AreEqual(0, b[0, 0].Layers.Count);
                Assert.AreEqual(0, b[2, 3].Layers.Count);
            }
            finally { DropBlocks.DeferSettle = defer; }
        }

        [Test]
        public void DropSwap_SpecialCollisions()
        {
            bool defer = DropBlocks.DeferSettle;
            DropBlocks.DeferSettle = true;
            try
            {
                // Roket + prizma: çarpışma (2,2); satır 1-3 ve sütun 2 ile kaynağın sütunu 1 temizlenir.
                var b = Plain(6, 6);
                b[1, 2].Layers.Clear(); b[1, 2].Special = SpecialKind.RocketRow;
                b[2, 2].Layers.Clear(); b[2, 2].Special = SpecialKind.Rainbow; b[2, 2].SpecialColor = LayerColor.Coral;
                var r = RulesEngine.TryApply(SwapLevel(b), Command.Swap(1, 2, 0));
                Assert.IsTrue(r.Accepted, "roket prizmaya");
                for (int y = 0; y < 6; y++)
                    for (int x = 0; x < 6; x++)
                    {
                        bool hit = (y >= 1 && y <= 3) || x == 1 || x == 2;
                        Assert.AreEqual(hit ? 0 : 1, b[x, y].Layers.Count, $"roket+prizma ({x},{y})");
                        Assert.IsFalse(b[x, y].HasSpecial);
                    }
                // Roket + roket: çarpışma satırı ve altı (2 yatay sıra).
                b = Plain(6, 6);
                b[1, 2].Layers.Clear(); b[1, 2].Special = SpecialKind.RocketRow;
                b[2, 2].Layers.Clear(); b[2, 2].Special = SpecialKind.RocketRow;
                Assert.IsTrue(RulesEngine.TryApply(SwapLevel(b), Command.Swap(1, 2, 0)).Accepted, "roket rokete");
                for (int y = 0; y < 6; y++)
                    for (int x = 0; x < 6; x++)
                        Assert.AreEqual(y == 2 || y == 3 ? 0 : 1, b[x, y].Layers.Count, $"roket+roket ({x},{y})");
                // Prizma + prizma: tahtada en çok olan rengin bütün taşları (diğer renkler kalır).
                b = Plain(6, 6);
                b[0, 0].Layers[0] = LayerColor.Blue; // mavi en çok
                b[1, 2].Layers.Clear(); b[1, 2].Special = SpecialKind.Rainbow; b[1, 2].SpecialColor = LayerColor.Coral;
                b[2, 2].Layers.Clear(); b[2, 2].Special = SpecialKind.Rainbow; b[2, 2].SpecialColor = LayerColor.Coral;
                int others = 0;
                for (int i = 0; i < b.Count; i++) if (b[i].Layers.Count > 0 && b[i].Top != LayerColor.Blue) others++;
                Assert.IsTrue(RulesEngine.TryApply(SwapLevel(b), Command.Swap(1, 2, 0)).Accepted, "prizma prizmaya");
                int left = 0;
                for (int i = 0; i < b.Count; i++)
                {
                    if (b[i].Layers.Count == 0) continue;
                    Assert.AreNotEqual(LayerColor.Blue, b[i].Top, "en çok olan renk bitti");
                    left++;
                }
                Assert.AreEqual(others, left, "diğer renkler yerinde");
                // Dokunuş: yandaki özel taşla birleşmez (roket tek başına ateşlenir).
                b = Plain(6, 6);
                b[1, 4].Layers.Clear(); b[1, 4].Special = SpecialKind.RocketRow;
                b[1, 5].Layers.Clear(); b[1, 5].Special = SpecialKind.RocketRow;
                var t = RulesEngine.TryApply(SwapLevel(b), Command.Tap(1, 4));
                Assert.IsTrue(t.Accepted);
                Assert.AreEqual(SpecialKind.None, t.Waves[0].ComboWith);
                Assert.IsFalse(t.Waves[0].MergedFrom.HasValue, "dokunuşta birleşim yok");
                Assert.AreEqual(SpecialKind.RocketRow, b[1, 5].Special, "alttaki roket yerinde");
                Assert.AreEqual(1, b[0, 3].Layers.Count, "yalnız roketin satırı");
            }
            finally { DropBlocks.DeferSettle = defer; }
        }

        /// <summary>
        /// 2026-12-08 (kullanıcı: "Roket prizma ve bomba birbirlerini kapsayan alanda etkileşime girerse daha büyük etki etmeli"):
        /// satır roketinin vurduğu sütun roketi çift şerit (iki sütun) ateşlenir.
        /// </summary>
        [Test]
        public void DropChainedSpecial_IsStronger()
        {
            var cols = new[] { LayerColor.Coral, LayerColor.Purple, LayerColor.Blue, LayerColor.Yellow };
            var b = new BoardState(5, 5);
            for (int y = 0; y < 5; y++)
                for (int x = 0; x < 5; x++) { b[x, y].Active = true; b[x, y].Layers.Add(cols[(x + 2 * y) % 4]); }
            b[0, 2].Layers.Clear(); b[0, 2].Special = SpecialKind.RocketRow;
            b[2, 2].Layers.Clear(); b[2, 2].Special = SpecialKind.RocketColumn;
            var s = new LevelState { Board = b, MovesLeft = 10, DropMode = true, DropFilled = true, DropTotal = 20, DropLineMatch = true, SpecialsEnabled = true, RowRocketsOnly = true, TrayLimit = 0 };
            bool defer = DropBlocks.DeferSettle;
            DropBlocks.DeferSettle = true;
            try
            {
                var r = RulesEngine.TryApply(s, Command.Tap(0, 2));
                Assert.IsTrue(r.Accepted, "roket ateşlenir");
                bool doubled = false;
                foreach (var w in r.Waves) if (w.Fired == SpecialKind.RocketColumn2) doubled = true;
                Assert.IsTrue(doubled, "zincirle tetiklenen sütun roketi çift şerit");
                for (int y = 0; y < 5; y++)
                {
                    Assert.AreEqual(0, b[2, y].Layers.Count, "sütun 2 temiz (y=" + y + ")");
                    Assert.AreEqual(0, b[3, y].Layers.Count, "yan sütun 3 de temiz (y=" + y + ")");
                }
            }
            finally { DropBlocks.DeferSettle = defer; }
        }
    
        /// <summary>2026-12-13 Burst Flow yerleşim puanı: 3'lü 1, 4'lü/kare 2, 5'li 3, 6+ 4; eşikler 10/20/30 (ilk 10 bölüm 5/10/16).</summary>
        [Test]
        public void Burst_GroupScoreAndSteps()
        {
            Assert.AreEqual(0, KatKat.Game.GameController.BurstGroupScore(2));
            Assert.AreEqual(1, KatKat.Game.GameController.BurstGroupScore(3));
            Assert.AreEqual(2, KatKat.Game.GameController.BurstGroupScore(4));
            Assert.AreEqual(3, KatKat.Game.GameController.BurstGroupScore(5));
            Assert.AreEqual(4, KatKat.Game.GameController.BurstGroupScore(8));
            CollectionAssert.AreEqual(new[] { 10, 20, 30 }, KatKat.Game.GameController.BurstSteps);
            CollectionAssert.AreEqual(new[] { 5, 10, 16 }, KatKat.Game.GameController.BurstStepsEarly);
        }
}
}
