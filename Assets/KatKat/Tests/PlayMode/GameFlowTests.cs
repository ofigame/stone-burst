using System.Collections;
using System.Collections.Generic;
using System.Linq;
using KatKat.Core;
using KatKat.Game;
using KatKat.Levels;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace KatKat.Tests
{
    /// <summary>Gerçek GameController, BoardView ve HUD ile oynanış akışı.</summary>
    public class GameFlowTests
    {
        private GameController _gc;

        [UnitySetUp]
        public IEnumerator LoadGame()
        {
            GameController.RequestedLevel = 0;
            // 2026-11-30: 1–20. bölümdeki bedava +5 hamle teklifi kayıp kartından önce çıkar; buradaki kayıp kartı testleri onu
            // beklemez (teklif EarlyHelpFlowTests'te sınanır).
            GameController.FreeMovesEnabled = false;
            GameController.SaveDirectoryOverride = System.IO.Path.Combine(Application.temporaryCachePath, "katkat_test_save");
            if (System.IO.Directory.Exists(GameController.SaveDirectoryOverride)) System.IO.Directory.Delete(GameController.SaveDirectoryOverride, true);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            yield return null;
            _gc = Object.FindAnyObjectByType<GameController>();
            Assert.IsNotNull(_gc);
            Assert.GreaterOrEqual(_gc.Catalog.Count, 5);
            CollectionAssert.IsEmpty(_gc.Catalog.ParseAll(), "bütün bölümler okunur, kimlik = dosya adı");
        }

        /// <summary>2026-11-22 çevrimdışı kuralları: internetsiz 5 zaferden sonra bölüm açılmaz, kazanım sayılır ve dönüş reklamı
        /// borcu yazılır; reklamsız paket sahibi sınırsız; çevrimiçi girişte sayaç sıfırlanır.</summary>
        [Test]
        public void Offline_LimitAfterFiveWins_NoAdsExempt_OnlineResets()
        {
            var m = _gc.SaveService.Data.meta;
            try
            {
                GameController.OnlineOverride = () => false;
                m.noAds = false;
                _gc.StartLevel(0); // 2026-12-08: önceki testin açık bıraktığı bölüm sonucu etkilemesin
                m.offlineWins = GameController.OfflineLevelLimit;
                _gc.StartLevel(3);
                Assert.AreNotEqual(_gc.Catalog.Levels[3].Id, _gc.CurrentLevel?.Id, "çevrimdışı sınır dolu: bölüm açılmaz");
                m.noAds = true;
                _gc.StartLevel(3);
                Assert.AreEqual(_gc.Catalog.Levels[3].Id, _gc.CurrentLevel.Id, "reklamsız paket: çevrimdışı sınırsız");
                m.noAds = false;
                GameController.OnlineOverride = () => true;
                _gc.StartLevel(4);
                Assert.AreEqual(_gc.Catalog.Levels[4].Id, _gc.CurrentLevel.Id);
                Assert.AreEqual(0, m.offlineWins, "çevrimiçi girişte sayaç sıfır");
            }
            finally { GameController.OnlineOverride = null; m.noAds = false; m.offlineWins = 0; }
        }

        private IEnumerator WaitStable()
        {
            float limit = Time.realtimeSinceStartup + 10f * Mathf.Max(1f, 10f / Speed);
            while (_gc.CurrentPhase == GameController.Phase.Animating && Time.realtimeSinceStartup < limit) yield return null;
            Assert.AreNotEqual(GameController.Phase.Animating, _gc.CurrentPhase, "Animasyon bitmedi");
        }

        /// <summary>Kazanınca bitiş kutlaması (v5 §4) oynar; zafer kartı sonunda açılır.</summary>
        private IEnumerator WaitCelebration()
        {
            float limit = Time.realtimeSinceStartup + 60f;
            while (_gc.IsCelebrating && Time.realtimeSinceStartup < limit) yield return null;
            Assert.IsFalse(_gc.IsCelebrating, "Kutlama bitmedi");
        }

        private void AssertViewMatchesState()
        {
            var b = _gc.Session.State.Board;
            for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++)
            {
                var s = _gc.Board.StackAt(x, y);
                // M11: açılmamış geçit hücresi görünümde soluk önizleme olarak etkindir.
                Assert.AreEqual(b[x, y].Active || b[x, y].GateId > 0, s.gameObject.activeSelf, $"({x},{y}) etkinlik");
                if (b[x, y].Active) CollectionAssert.AreEqual(b[x, y].Layers, s.Layers, $"({x},{y}) katmanlar");
            }
        }

        // ---- v14 (2026-11-16): bölümler yeniden üretildi; sabit koordinat yerine kayıtlı çözüm ve motor araması ----------------

        /// <summary>Bölümün kayıtlı çözümünün ilk adımı (geçerli, kazandırmayan bir dokunuş).</summary>
        private Command FirstStep(int index) => LevelLoader.ToCommand(_gc.Catalog.Levels[index].Solution[0]);

        /// <summary>
        /// Hamle israf eden oyun: her adımda hedefi en az ilerleten küçük grubu (özel taş doğurmayan, kazandırmayan) soyar; hamle
        /// bitince LostOutOfMoves. Tepside taş kalırsa oyun sürer, o yüzden yol tepsisiz bitmeli. Döner: dokunuşlar ya da null.
        /// </summary>
        private static List<Command> WastePath(LevelData d)
        {
            var s = LevelLoader.ToState(d);
            var path = new List<Command>();
            for (int guard = 0; guard < 40 && !s.IsTerminal; guard++)
            {
                Command? pick = null;
                int best = int.MaxValue;
                foreach (var comp in GroupFinder.AllComponents(s.Board))
                {
                    if (comp.Count < GroupFinder.MinGroup || comp.Count >= RulesEngine.RocketGroupSize) continue;
                    var c = Command.Tap(s.Board.X(comp[0]), s.Board.Y(comp[0]));
                    var p = s.Clone();
                    if (!RulesEngine.TryApply(p, c).Accepted || p.Status == GameStatus.Won || p.Status == GameStatus.LostProtected || p.Status == GameStatus.LostNoLegalMoves) continue;
                    int progress = p.Goals.Sum(g => g.DisplayProgress);
                    if (progress < best) { best = progress; pick = c; }
                }
                if (pick == null) return null;
                RulesEngine.TryApply(s, pick.Value);
                path.Add(pick.Value);
            }
            return s.Status == GameStatus.LostOutOfMoves && s.Tray.Count == 0 ? path : null;
        }

        /// <summary>İsrafla kısa yoldan kaybedilen ilk normal bölüm (turlu 1–3 ve kural kartlı tür bölümleri hariç; kalpsiz 1–20).</summary>
        private int LossLevel(out List<Command> path)
        {
            for (int i = 3; i < 20; i++)
            {
                var d = _gc.Catalog.Levels[i];
                if (!string.IsNullOrEmpty(d.TrialType)) continue;
                path = WastePath(d);
                if (path != null && path.Count <= 12) return i;
            }
            // 2026-11-22: hamle payı arttı (kullanıcı: "hamle payını biraz arttırabiliriz"); israfla kaybetmek için bu oturumdaki
            // katalog kopyasında hamle sınırı düşürülür (sahne her testte yeniden yüklenir, dosya değişmez).
            for (int i = 3; i < 20; i++)
            {
                var d = _gc.Catalog.Levels[i];
                if (!string.IsNullOrEmpty(d.TrialType) || d.TimeLimit > 0) continue;
                int keep = d.MoveLimit;
                for (int lim = 3; lim < keep; lim++)
                {
                    d.MoveLimit = lim;
                    path = WastePath(d);
                    if (path != null && path.Count <= 12) return i;
                }
                d.MoveLimit = keep;
            }
            Assert.Fail("israfla kaybedilen kısa bölüm bulunamadı (4–20)");
            path = null;
            return -1;
        }

        /// <summary>Kaybettiren yolu oyuncu dokunuşu gibi oynar; son dokunuş hamleyi bitirir.</summary>
        private IEnumerator PlayPath(List<Command> path)
        {
            foreach (var c in path)
            {
                _gc.OnCellPressed(c.X, c.Y);
                yield return WaitStable();
            }
        }

        /// <summary>Başlangıçta grubu 3'ten küçük (geçersiz dokunuş) seçilebilir bir hücre.</summary>
        private (int x, int y) InvalidCell()
        {
            var b = _gc.Session.State.Board;
            for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++)
                if (b[x, y].IsSelectable && GroupFinder.Component(b, x, y).Count < GroupFinder.MinGroup) return (x, y);
            Assert.Fail("küçük grup yok");
            return (-1, -1);
        }


        /// <summary>Döner taban (M08): düğmenin dokunma alanı hücreden ayrı; tek katmanlı taban hamle harcamaz; dönüş görünümle eşleşir.</summary>
        [UnityTest]
        public IEnumerator Rotor_ButtonHitArea_InvalidRotateCostsNothing_ValidRotateMatchesView()
        {
            var d = new LevelData { SchemaVersion = 2, Id = "test_rotor", Width = 4, Height = 4, MoveLimit = 5 };
            d.Capabilities.Add("rotor");
            d.Goals.Add(new GoalData { Type = "collectColor", Color = "blue", Amount = 3, Kind = "" });
            string[][] layers = { new[] { "blue", "coral" }, new[] { "blue" }, new[] { "blue" }, new[] { "yellow" } };
            for (int x = 0; x < 4; x++)
            {
                var c = new CellData { X = x, Y = 0, Active = true, HasRotor = x == 0 };
                c.Layers.AddRange(layers[x]);
                d.Cells.Add(c);
                var below = new CellData { X = x, Y = 1, Active = true, HasRotor = x == 3 };
                below.Layers.AddRange(x == 3 ? new[] { "yellow", "coral" } : new[] { "purple" });
                d.Cells.Add(below);
            }
            _gc.StartCustom(d, 0);
            var stack = _gc.Board.StackAt(0, 0);
            Assert.IsTrue(_gc.Board.TryRotorAt(stack.transform.position + stack.RotorLocal, out int rx, out int ry));
            Assert.AreEqual((0, 0), (rx, ry));
            Assert.IsFalse(_gc.Board.TryRotorAt(stack.transform.position, out _, out _), "Yığının ortası grup dokunuşudur.");

            int moves = _gc.Session.State.MovesLeft;
            _gc.OnRotorPressed(1, 0); // tabansız
            Assert.AreEqual(moves, _gc.Session.State.MovesLeft);

            _gc.OnRotorPressed(0, 0);
            Assert.AreEqual(moves - 1, _gc.Session.State.MovesLeft);
            yield return WaitStable();
            AssertViewMatchesState();
            Assert.AreEqual(LayerColor.Blue, _gc.Session.State.Board[0, 0].Top);
            Assert.AreEqual(GameStatus.Idle, _gc.Session.State.Status, "Döndürme otomatik soyma başlatmaz.");
            _gc.OnCellPressed(0, 0);
            yield return WaitStable();
            Assert.AreEqual(GameStatus.Won, _gc.Session.State.Status);
        }

        /// <summary>
        /// Animasyon hızı: varsayılan 10x (toplu çalıştırma). İzlemek için ortam değişkeni KATKAT_TEST_SPEED
        /// (ör. 1 gerçek hız, 2 iki kat) — tools/unity.ps1 test-play-visible bunu ayarlar.
        /// </summary>
        private static float Speed
        {
            get
            {
                var v = System.Environment.GetEnvironmentVariable("KATKAT_TEST_SPEED");
                return float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0f ? s : 10f;
            }
        }

        /// <summary>İzleme modunda bölüm başında ve sonunda kısa duraklama (gerçek zaman); toplu çalıştırmada yok.</summary>
        private static IEnumerator Breather()
        {
            if (Speed < 10f) yield return new WaitForSecondsRealtime(0.6f);
        }



        /// <summary>
        /// 2026-11-26 (kullanıcı: "Kürek de yukarıya eski yerine gelsin. Kürek tek tek temizlesin ama temizlemeden çakıl yok olmasın"):
        /// test bölümü lab_06'da Kürek açılışta tepside; tepsi görünür, simge yuvada. Yuva + çakıl: bir hamle; çakıllar kürek varana
        /// dek yerinde görünür, sonunda hepsi kalkar; geri alma Küreği tepsiye geri getirir.
        /// </summary>
        [UnityTest]
        public IEnumerator Gravel_ShovelFromTray_ClearsGravelOneByOne_CostsMove_Undo()
        {
            _gc.StartCustom(Lab("lab_06"), 0);
            _gc.Board.Director.TimeScale = Speed;
            yield return null;
            var st = _gc.Session.State;
            Assert.IsTrue(_gc.Hud.TrayVisible, "tepsi görünür");
            int slot = st.Tray.IndexOf(SpecialKind.Shovel);
            Assert.GreaterOrEqual(slot, 0, "Kürek tepside");
            Assert.IsTrue(_gc.Hud.TrayIcon(slot).gameObject.activeSelf, "Kürek simgesi yuvada");
            Assert.AreSame(KatKat.View.SpecialArt.For(SpecialKind.Shovel), _gc.Hud.TrayIcon(slot).sprite);
            var gravel = new List<Coord>();
            for (int y = 0; y < st.Board.Height; y++)
            for (int x = 0; x < st.Board.Width; x++)
                if (st.Board[x, y].Active && st.Board[x, y].Gravel) gravel.Add(new Coord(x, y));
            Assert.Greater(gravel.Count, 2, "çakıllı test bölümü");
            var before = st.Clone();
            var target = gravel[0];
            _gc.PressTraySlot(slot);
            _gc.OnCellPressed(target.X, target.Y);
            Assert.AreEqual(before.MovesLeft - 1, _gc.Session.State.MovesLeft, "tepsiden kullanım bir hamle");
            Assert.AreEqual(before.Tray.Count - 1, _gc.Session.State.Tray.Count, "Kürek tepsiden çıktı");
            for (int q = 0; q < _gc.Session.State.Board.Count; q++) Assert.IsFalse(_gc.Session.State.Board[q].Active && _gc.Session.State.Board[q].Gravel, "mantıkta bütün çakıl kalktı");
            // Görünüm: en uzak çakıl kürek varana dek yerinde.
            var far = gravel.OrderByDescending(g => Mathf.Abs(g.X - target.X) + Mathf.Abs(g.Y - target.Y)).First();
            Assert.IsTrue(_gc.Board.StackAt(far.X, far.Y).HasGravel, "uzak çakıl hamlenin başında görünür");
            yield return WaitStable();
            foreach (var g in gravel) Assert.IsFalse(_gc.Board.StackAt(g.X, g.Y).HasGravel, $"({g.X},{g.Y}) çakılı kazındı");
            if (_gc.Session.CanUndo)
            {
                _gc.Undo();
                Assert.IsTrue(_gc.Session.State.ContentEquals(before), "geri alma Küreği ve çakılı geri getirir");
                Assert.IsTrue(_gc.Hud.TrayIcon(slot).gameObject.activeSelf, "Kürek simgesi yuvaya döndü");
                Assert.IsTrue(_gc.Board.StackAt(far.X, far.Y).HasGravel);
                AssertViewMatchesState();
            }
        }

        /// <summary>2026-12-03: eski Lab test bölümlerinden testlerin kullandığı ikisi test verisinde (oyun derlemesine girmez).</summary>
        private static LevelData Lab(string id) => LevelParser.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "KatKat/Tests/PlayMode/Data", id + ".json")), id);

        /// <summary>
        /// 2026-11-26 (kullanıcı: "Roket ve rulo yine tahtanın üst kısmında olsun"): büyük grup özel taşı tepsiye verir (yeni simge
        /// yuvada); tepsiden sürükle-bırak önizlemeyi gösterir ve bir hamleyle ateşler; geri alma tepsiyi geri getirir.
        /// </summary>
        [UnityTest]
        public IEnumerator V11_Special_CreatedToTray_DraggedFromTray_Undone_WithNewIcons()
        {
            Assert.IsTrue(KatKat.View.SpecialArt.HasV11, "v11 simgeleri yüklü");
            _gc.StartCustom(Lab("lab_02"), 0); // 2026-12-02: lab_01 artık ilk sürüm testinin yeni 1. bölümü (büyük grup yok)
            _gc.Board.Director.TimeScale = Speed;
            yield return null;
            var st = _gc.Session.State;
            Assert.IsTrue(_gc.Hud.TrayVisible, "özel taşlı bölümde tepsi görünür");
            st.Tray.Clear();
            _gc.Hud.SetTray(st.Tray, -1);
            var big = GroupFinder.AllComponents(st.Board).Where(c => RulesEngine.Validate(st, Command.Tap(st.Board.X(c[0]), st.Board.Y(c[0])), out _) == RejectReason.None)
                .OrderByDescending(c => c.Count).First();
            Assert.GreaterOrEqual(big.Count, 5, "özel taş veren grup");
            _gc.OnCellPressed(st.Board.X(big[0]), st.Board.Y(big[0]));
            yield return WaitStable();
            for (float until = Time.realtimeSinceStartup + 10f; _gc.Board.IsPlaying && Time.realtimeSinceStartup < until;) yield return null;
            st = _gc.Session.State;
            Assert.AreEqual(1, st.Tray.Count, "özel taş tepsiye geldi");
            var kind = st.Tray[0];
            for (int q = 0; q < st.Board.Count; q++) Assert.IsFalse(st.Board[q].HasSpecial, "tahtada özel taş yok");
            Assert.IsTrue(_gc.Hud.TrayIcon(0).gameObject.activeSelf, "simge yuvada");
            Assert.AreSame(KatKat.View.SpecialArt.For(kind), _gc.Hud.TrayIcon(0).sprite, "yeni simge");
            if (_gc.Session.State.Status != GameStatus.Idle) Assert.Inconclusive("hamle bölümü bitirdi");
            // Sürükle: hedef önizlenir, bırakınca kullanılır.
            int tx = -1, ty = -1;
            for (int y = 0; y < st.Board.Height && tx < 0; y++)
            for (int x = 0; x < st.Board.Width && tx < 0; x++)
                if (RulesEngine.Validate(st, Command.UseSpecial(0, x, y), out _) == RejectReason.None) { tx = x; ty = y; }
            Assert.GreaterOrEqual(tx, 0, "geçerli hedef");
            var before = st.Clone();
            _gc.TrayDragBegin(0, _gc.TraySlotScreenPoint(0));
            Assert.IsTrue(_gc.TrayDragging && _gc.Hud.TrayGhostShown, "sürükleme hayaleti");
            _gc.TrayDragMove(_gc.CellScreenPoint(tx, ty));
            Assert.IsTrue(_gc.TrayAimValid, "geçerli hedef önizlemesi");
            Assert.AreNotEqual(KatKat.View.BoardView.AimStyle.None, _gc.Board.AimShown);
            Assert.Greater(_gc.Board.AimCellCount, 0, "vurulacak hücreler gösterilir");
            _gc.TrayDragEnd(_gc.CellScreenPoint(tx, ty));
            Assert.IsFalse(_gc.Hud.TrayGhostShown, "hayalet simge uçuşuna geçti");
            Assert.AreEqual(KatKat.View.BoardView.AimStyle.None, _gc.Board.AimShown, "önizleme kalktı");
            Assert.AreEqual(before.MovesLeft, _gc.Session.State.MovesLeft, "2026-11-27: roket tepsiden hamlesiz");
            Assert.AreEqual(0, _gc.Session.State.Tray.Count, "tepsi boşaldı");
            yield return WaitStable();
            if (_gc.Session.CanUndo)
            {
                _gc.Undo();
                Assert.IsTrue(_gc.Session.State.ContentEquals(before), "geri alma özel taşı tepsiye geri getirir");
                Assert.IsTrue(_gc.Hud.TrayIcon(0).gameObject.activeSelf, "simge yuvaya döndü");
                AssertViewMatchesState();
            }
        }

        /// <summary>2026-11-26: tahta dışına bırakılan sürükleme iptal edilir (hamle harcanmaz, hayalet yuvaya döner, seçim kalkar).</summary>
        [UnityTest]
        public IEnumerator Tray_DragReleasedOffBoard_Cancels()
        {
            _gc.StartCustom(Lab("lab_02"), 0);
            yield return null;
            var st = _gc.Session.State;
            Assert.Greater(st.Tray.Count, 0);
            var before = st.Clone();
            _gc.TrayDragBegin(0, _gc.TraySlotScreenPoint(0));
            var off = _gc.TraySlotScreenPoint(0) + new Vector2(0f, 40f);
            _gc.TrayDragMove(off);
            Assert.AreEqual(KatKat.View.BoardView.AimStyle.None, _gc.Board.AimShown, "tahta dışında önizleme yok");
            _gc.TrayDragEnd(off);
            Assert.IsTrue(_gc.Session.State.ContentEquals(before), "hamle harcanmadı");
            Assert.IsFalse(_gc.TrayDragging);
            for (int i = 0; i < 40 && _gc.Hud.TrayGhostShown; i++) { _gc.Hud.AdvanceEffects(50f); yield return null; }
            Assert.IsFalse(_gc.Hud.TrayGhostShown, "hayalet yuvaya döndü");
        }

        /// <summary>Katalogda koşulu sağlayan ilk bölüm ve kayıtlı çözümünde aranan adımın sırası (yoksa -1).</summary>
        private (int idx, int step) FindSolutionStep(System.Func<LevelData, bool> level, System.Func<LevelState, Command, bool> pick)
        {
            for (int i = 0; i < _gc.Catalog.Count; i++)
            {
                var d = _gc.Catalog.Levels[i];
                if (!level(d)) continue;
                var st = LevelLoader.ToState(d);
                for (int k = 0; k < d.Solution.Count; k++)
                {
                    var c = LevelLoader.ToCommand(d.Solution[k]);
                    if (pick(st, c)) return (i, k);
                    RulesEngine.TryApply(st, c);
                }
            }
            return (-1, -1);
        }



        [Test]
        public void V11_SpecialIcons_SingleSource_CenteredBoxes_HalvesSplit()
        {
            foreach (var k in new[] { SpecialKind.Rainbow, SpecialKind.RocketRow, SpecialKind.RocketColumn })
            {
                Assert.IsNotNull(KatKat.View.SpecialArt.For(k), k.ToString());
                Assert.AreSame(KatKat.View.SpecialArt.For(k), KatKat.View.SpecialArt.For(k), "önbellek");
                Assert.AreEqual(0f, KatKat.View.TileSkin.SpecialAngle(k), "yön görselde");
                Assert.AreEqual(Vector2.zero, KatKat.View.TileSkin.SpecialOffset(k), "yüz merkezinde");
            }
            Assert.AreEqual(new Vector2(0.85f, 0.30f), KatKat.View.TileSkin.SpecialBox(SpecialKind.RocketRow));
            Assert.AreEqual(new Vector2(0.30f, 0.85f), KatKat.View.TileSkin.SpecialBox(SpecialKind.RocketColumn));
            Assert.AreEqual(new Vector2(0.70f, 0.70f), KatKat.View.TileSkin.SpecialBox(SpecialKind.Rainbow));
            var row = KatKat.View.SpecialArt.For(SpecialKind.RocketRow);
            Assert.Greater(row.rect.width, row.rect.height * 3f, "yatay simge yatay");
            var col = KatKat.View.SpecialArt.For(SpecialKind.RocketColumn);
            Assert.Greater(col.rect.height, col.rect.width * 3f, "dikey simge dikey (döndürülmemiş kaynak)");
            var l = KatKat.View.SpecialArt.Half(SpecialKind.RocketRow, -1);
            var r = KatKat.View.SpecialArt.Half(SpecialKind.RocketRow, 1);
            Assert.AreEqual(row.rect.width * 0.5f, l.rect.width, 0.6f);
            Assert.Less(l.rect.x, r.rect.x, "sol yarı solda");
            var down = KatKat.View.SpecialArt.Half(SpecialKind.RocketColumn, -1);
            var up = KatKat.View.SpecialArt.Half(SpecialKind.RocketColumn, 1);
            Assert.AreEqual(col.rect.height * 0.5f, up.rect.height, 0.6f);
            Assert.Less(down.rect.y, up.rect.y, "alt yarı altta");
            // v11 rulo simgesi (docs/v11/skiller/04-rulo.png): HUD rulo yuvası aynı kaynağı kullanır.
            Assert.IsTrue(KatKat.View.SpecialArt.HasRollIcon);
            Assert.AreSame(Resources.Load<Sprite>("PremiumV6/skills/special-roll"), KatKat.View.SpecialArt.RollIcon);
            Assert.AreSame(KatKat.View.SpecialArt.RollIcon, _gc.Hud.RollIconSprite, "rulo yuvası yeni simgeyi kullanır");
        }





        [UnityTest]
        public IEnumerator Notify_AskOnceOnFirstHeartsOut_YesEnables_PauseSchedules_ResumeCancels()
        {
            // 2026-11-13 bildirimler: izin ilk kalp bitişinde bir kez sorulur; evet → planlar arka planda kurulur.
            const long now = 1_800_000_000;
            GameController.HeartClock = () => now;
            GameController.NotifyAskInBatch = true;
            GameNotifications.Asked = false;
            GameNotifications.Enabled = false;
            try
            {
                var meta = _gc.SaveService.Data.meta;
                meta.heartsMissing = 5; meta.heartsStamp = now;
                _gc.StartLevel(25);
                Assert.IsTrue(_gc.Menu.IsHeartsCardShown, "kalp kartı");
                Assert.IsTrue(_gc.Menu.NotifyAskShown, "ilk kalp bitişinde izin kartı");
                var yes = GameObject.Find("NotifyAskCard")?.GetComponentsInChildren<UnityEngine.UI.Button>(true).FirstOrDefault(b => b.name == "Yes");
                Assert.IsNotNull(yes, "Evet düğmesi");
                yes.onClick.Invoke();
                yield return null; yield return null;
                Assert.IsFalse(_gc.Menu.NotifyAskShown);
                Assert.IsTrue(GameNotifications.Enabled, "editörde izin verilmiş sayılır");
                _gc.Menu.CloseHeartsCard();

                // İkinci kalp bitişinde sorulmaz.
                _gc.StartLevel(25);
                Assert.IsFalse(_gc.Menu.NotifyAskShown, "bir kez sorulur");
                _gc.Menu.CloseHeartsCard();

                _gc.PauseForTest();
                var plan = GameNotifications.ScheduledForTest;
                Assert.IsTrue(plan.Any(p => p.Kind == KatKat.Meta.NotifyKind.Daily), "günlük");
                Assert.IsTrue(plan.Any(p => p.Kind == KatKat.Meta.NotifyKind.Miss3) && plan.Any(p => p.Kind == KatKat.Meta.NotifyKind.Miss7), "özledik");
                int cancels = GameNotifications.CancelCountForTest;
                _gc.ResumeForTest();
                Assert.AreEqual(cancels + 1, GameNotifications.CancelCountForTest, "öne gelince iptal");
                Assert.IsEmpty(GameNotifications.ScheduledForTest);

                // Kapalıyken planlanmaz.
                GameNotifications.Enabled = false;
                _gc.PauseForTest();
                Assert.IsEmpty(GameNotifications.ScheduledForTest, "kapalı: plan yok");
            }
            finally
            {
                GameController.HeartClock = null;
                GameController.NotifyAskInBatch = false;
                GameNotifications.Asked = false;
                GameNotifications.Enabled = false;
                GameNotifications.ScheduledForTest.Clear();
            }
        }

        [UnityTest]
        public IEnumerator Analytics_AccountKindAndUserId_FollowSignIn()
        {
            // 2026-12-01: panelde üye / üye olmayan ayrımı → "account" kullanıcı özelliği ve üyede Firebase uid.
            var sink = new RecordingAnalytics();
            GameAnalytics.Sink = sink;
            GameController.FirebaseUid = () => "uid-123";
            try
            {
                yield return null;
                Assert.AreEqual("none", sink.Properties["account"]);
                Assert.IsNull(sink.UserIdValue);
                Assert.IsTrue(sink.Properties.ContainsKey("highest_level"), "her oyuncu için en yüksek bölüm bildirilir");
                bool ok = false;
                _gc.Account.SignIn(false, r => ok = r);
                Assert.IsTrue(ok);
                yield return null;
                Assert.AreEqual("test", sink.Properties["account"]);
                Assert.AreEqual("uid-123", sink.UserIdValue);
            }
            finally
            {
                GameController.FirebaseUid = null;
                GameAnalytics.Sink = null;
                PlayerPrefs.DeleteKey("katkat.account.test.id");
            }
        }


        /// <summary>Bellekte bulut: giriş her zaman başarılı, kayıtlar sayılır.</summary>
        private sealed class FakeCloudAccount : IAccountService
        {
            public string Cloud;
            public int Saves;
            public AccountState State { get; private set; }
            public string PlayerName => "Test";
            public string PlayerId => "test";
            public bool IsTest => true;
            public void SignIn(bool silent, System.Action<bool> done) { State = AccountState.SignedIn; done?.Invoke(true); }
            public void SaveProgress(string json, System.Action<bool> done) { Cloud = json; Saves++; done?.Invoke(true); }
            public void LoadProgress(System.Action<bool, string> done) => done?.Invoke(true, Cloud);
            public int Deletes;
            public bool DeleteOk = true;
            public void DeleteAccount(System.Action<bool> done)
            {
                Deletes++;
                if (DeleteOk) { Cloud = null; State = AccountState.SignedOut; }
                done?.Invoke(DeleteOk);
            }
        }

        private sealed class FakeWriter : KatKat.Meta.ILeaderboardProvider, KatKat.Meta.ILeaderboardWriter
        {
            public int Submits;
            public void Fetch(KatKat.Meta.LeaderboardScope scope, string country, KatKat.Meta.LeaderboardEntry self, System.Action<KatKat.Meta.LeaderboardResult> done) =>
                done?.Invoke(new KatKat.Meta.LeaderboardResult { Status = KatKat.Meta.LeaderboardStatus.Empty, Self = self });
            public void Submit(KatKat.Meta.LeaderboardEntry self, System.Action<bool> done) { Submits++; done?.Invoke(true); }
        }

        private sealed class FakeRenamableAccount : IAccountService, IRenamableAccount
        {
            public AccountState State { get; private set; }
            public string PlayerName { get; private set; } = "Oyuncu 1234";
            public string PlayerId => "rest";
            public bool IsTest => false;
            public bool HasChosenName { get; private set; }
            public void Rename(string name) { PlayerName = name; HasChosenName = true; }
            public void SignIn(bool silent, System.Action<bool> done) { State = AccountState.SignedIn; done?.Invoke(true); }
            public void SaveProgress(string json, System.Action<bool> done) => done?.Invoke(false);
            public void LoadProgress(System.Action<bool, string> done) => done?.Invoke(true, null);
            public void DeleteAccount(System.Action<bool> done) { State = AccountState.SignedOut; done?.Invoke(true); }
        }

        [UnityTest]
        public IEnumerator RankSignIn_RenamableAccount_AsksName_RejectsShort_SavesAndSubmits()
        {
            // 2026-11-19 (kullanıcı: "huaweide sıralamaya üye olduğunda ismini kendi versin").
            GameController.ClearAccountDeletedForTest();
            GameController.ClearRemindForTest();
            GameController.RemindInBatchForTest = true;
            var keepProvider = GameController.LeaderboardProvider;
            var writer = new FakeWriter();
            GameController.LeaderboardProvider = writer;
            try
            {
                var acct = new FakeRenamableAccount();
                _gc.SetAccountForTest(acct);
                for (int i = 0; i < KatKat.Meta.RankScore.MinLevels; i++) { _gc.SaveService.MarkCompleted(_gc.Catalog.IdAt(i), i, _gc.Catalog.Count); KatKat.Meta.RankStars.Record(_gc.SaveService.Data.meta, _gc.Catalog.IdAt(i), 3); } // puan = yıldız + ZPE (2026-11-19): yıldızsız puan 0, gönderilmez
                _gc.ShowLevels();
                yield return null;
                _gc.MaybeRemindSignInForTest();
                GameObject.Find("RankRemindCard").transform.Find("Card/SignIn").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Assert.IsTrue(_gc.Menu.NameEditorShown, "ad soruldu");
                Assert.AreEqual(0, writer.Submits, "ad seçilmeden puan gitmez");

                _gc.Menu.SubmitNameForTest(" ab ");
                Assert.IsTrue(_gc.Menu.NameEditorShown, "kısa ad: pencere açık kalır");
                Assert.IsFalse(string.IsNullOrEmpty(_gc.Menu.NameErrorText), "hata yazıldı");

                _gc.Menu.SubmitNameForTest("  Ayşe   42 ");
                Assert.IsFalse(_gc.Menu.NameEditorShown);
                Assert.AreEqual("Ayşe 42", acct.PlayerName);
                Assert.AreEqual(1, writer.Submits, "puan yeni adla yazıldı");
            }
            finally
            {
                GameController.LeaderboardProvider = keepProvider;
                GameController.RemindInBatchForTest = false;
                GameController.ClearRemindForTest();
            }
        }


        [UnityTest]
        public IEnumerator Cloud_AheadRestoresOnMap_NotMidLevel_NeverOverwritesBeforeCheck()
        {
            // 2026-11-09: yeni kurulumda buluttaki ilerleme geri gelir; boş yerel kayıt buluttakini ezmez.
            var ahead = new KatKat.Save.SaveData { highestUnlocked = 30, sound = false };
            for (int i = 0; i < 30; i++) { ahead.completed.Add(_gc.Catalog.IdAt(i)); ahead.starIds.Add(_gc.Catalog.IdAt(i)); ahead.starCounts.Add(3); }
            var fake = new FakeCloudAccount { Cloud = JsonUtility.ToJson(ahead) };
            _gc.SetAccountForTest(fake);
            var local = _gc.SaveService.Data;
            Assert.AreEqual(0, local.completed.Count);
            Assert.IsTrue(local.sound);

            // Bölüm oynanırken gelen bulut kaydı bekler; o sırada buluta yazılmaz.
            _gc.StartLevel(0);
            yield return null;
            Assert.AreNotEqual(GameController.Phase.Loading, _gc.CurrentPhase);
            _gc.CloudSignInForTest(null);
            Assert.IsTrue(_gc.CloudChecked);
            Assert.IsTrue(_gc.CloudRestorePending, "bölüm sırasında geri yükleme bekler");
            Assert.AreEqual(0, _gc.SaveService.Data.completed.Count);
            _gc.PauseForTest();
            Assert.AreEqual(0, fake.Saves, "geride kalan yerel kayıt buluta yazılmadı");

            // Haritaya dönünce uygulanır; ses ayarı cihazda kalır.
            _gc.ShowLevels();
            Assert.IsFalse(_gc.CloudRestorePending);
            Assert.AreEqual(30, _gc.SaveService.Data.completed.Count);
            Assert.AreEqual(30, _gc.SaveService.Data.highestUnlocked);
            Assert.AreEqual(90, _gc.SaveService.Data.LevelStars);
            Assert.IsTrue(_gc.SaveService.Data.sound, "ses ayarı yerelden");
            Assert.AreEqual(0, fake.Saves);

            // Arka plana geçince güncel kayıt buluta gider.
            _gc.PauseForTest();
            Assert.AreEqual(1, fake.Saves);
            Assert.AreEqual(30, KatKat.Save.CloudSync.Parse(fake.Cloud).completed.Count);
        }

        [UnityTest]
        public IEnumerator Cloud_BehindOrEmpty_LocalKept_UploadedAfterCheck()
        {
            var fake = new FakeCloudAccount();
            _gc.SetAccountForTest(fake);
            _gc.SaveService.Data.completed.Add(_gc.Catalog.IdAt(0));
            _gc.SaveService.Data.highestUnlocked = 1;
            _gc.PauseForTest();
            Assert.AreEqual(0, fake.Saves, "giriş ve kontrol yokken yazılmaz");
            _gc.ShowLevels();
            yield return null;
            _gc.CloudSignInForTest(null);
            Assert.IsFalse(_gc.CloudRestorePending);
            Assert.AreEqual(1, _gc.SaveService.Data.completed.Count);
            Assert.AreEqual(1, fake.Saves, "kontrolden sonra yerel kayıt buluta gitti");
            Assert.AreEqual(1, KatKat.Save.CloudSync.Parse(fake.Cloud).completed.Count);
        }

        [UnityTest]
        public IEnumerator DeleteAccount_SettingsRowConfirm_DeletesCloud_KeepsLocal_NoAutoReupload()
        {
            // 2026-11-13 (Apple 5.1.1(v)): Ayarlar → Hesabı sil → onay. Sunucu verisi silinir, yerel ilerleme kalır,
            // silmeden sonra kayıt kendiliğinden buluta geri yazılmaz; başarısızlıkta bildirim.
            GameController.ClearAccountDeletedForTest();
            try
            {
                var fake = new FakeCloudAccount();
                _gc.SetAccountForTest(fake);
                _gc.SaveService.Data.completed.Add(_gc.Catalog.IdAt(0));
                _gc.SaveService.Data.highestUnlocked = 1;
                _gc.ShowLevels();
                yield return null;
                _gc.CloudSignInForTest(null);
                Assert.AreEqual(1, fake.Saves);

                _gc.ShowSettingsForCapture();
                yield return null;
                var row = GameObject.Find("DeleteAccount");
                Assert.IsNotNull(row, "Ayarlar'da Hesabı sil satırı");
                row.transform.Find("Delete").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Assert.IsTrue(_gc.Menu.DeleteConfirmShown, "önce onay penceresi");
                Assert.AreEqual(0, fake.Deletes, "onaysız silinmez");
                GameObject.Find("DeleteAccountCard").transform.Find("Card/Confirm").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Assert.IsFalse(_gc.Menu.DeleteConfirmShown);
                Assert.AreEqual(1, fake.Deletes);
                Assert.IsNull(fake.Cloud, "bulut kaydı silindi");
                Assert.AreEqual(AccountState.SignedOut, fake.State);
                Assert.IsTrue(GameController.AccountDeletedByPlayer, "açılışta sessiz giriş yapılmaz");
                Assert.AreEqual(1, _gc.SaveService.Data.completed.Count, "cihazdaki ilerleme kaldı");
                Assert.AreEqual(KatKat.UI.Loc.T("acct.deleted") + " (test)", _gc.Menu.ToastText);

                _gc.SaveService.Data.completed.Add(_gc.Catalog.IdAt(1));
                _gc.PauseForTest();
                Assert.AreEqual(1, fake.Saves, "silmeden sonra kendiliğinden buluta yazılmadı");

                // Başarısız silme: bildirim, işaret değişmez.
                GameController.ClearAccountDeletedForTest();
                fake.DeleteOk = false;
                _gc.DeleteAccountForTest();
                Assert.AreEqual(KatKat.UI.Loc.T("acct.delete.fail"), _gc.Menu.ToastText);
                Assert.IsFalse(GameController.AccountDeletedByPlayer);
            }
            finally { GameController.ClearAccountDeletedForTest(); }
        }


        [UnityTest]
        public IEnumerator InvalidTap_SpendsNoMove()
        {
            _gc.StartLevel(3);
            int moves = _gc.Session.State.MovesLeft;
            // 2026-12-08: her bölümde kasa var; küçük grup yoksa taşsız etkin hücre (o da geçersiz dokunuş).
            int ix = -1, iy = -1;
            var bb = _gc.Session.State.Board;
            for (int y = 0; y < bb.Height && ix < 0; y++) for (int x = 0; x < bb.Width && ix < 0; x++) if (bb[x, y].IsSelectable && GroupFinder.Component(bb, x, y).Count < GroupFinder.MinGroup) { ix = x; iy = y; }
            for (int y = 0; y < bb.Height && ix < 0; y++) for (int x = 0; x < bb.Width && ix < 0; x++) if (bb[x, y].Active && bb[x, y].Layers.Count == 0 && !bb[x, y].HasCover && !bb[x, y].HasSpecial) { ix = x; iy = y; }
            Assert.GreaterOrEqual(ix, 0, "geçersiz hücre");
            _gc.OnCellPressed(ix, iy);
            yield return null;
            Assert.AreEqual(moves, _gc.Session.State.MovesLeft);
            Assert.AreEqual(GameController.Phase.Idle, _gc.CurrentPhase);
        }


        /// <summary>Bir komutu oyuncu girdisi gibi uygular (tepsi: yuva → hücre; boya ve rulo: PlayStep).</summary>
        private void ApplyAsPlayer(Command c)
        {
            switch (c.Type)
            {
                case CommandType.Tap: _gc.OnCellPressed(c.X, c.Y); break;
                case CommandType.Rotate: _gc.OnRotorPressed(c.X, c.Y); break;
                case CommandType.UseSpecial: _gc.PressTraySlot(c.Slot); _gc.OnCellPressed(c.X, c.Y); break;
                default:
                    _gc.PlayStep(new StepData { Type = c.Type == CommandType.Paint ? "paint" : "roll", X = c.X, Y = c.Y, Row = c.Row,
                        Color = c.Type == CommandType.Paint ? ColorIds.ToId(c.Color) : null });
                    break;
            }
        }




        /// <summary>H04/H06: güvenilir plan bulunamazsa reklam açılmaz; hak, yıldız ve yardım değişmez.</summary>
        [UnityTest]
        public IEnumerator PaidHint_NoPlan_NoAd()
        {
            // Renk açılış sırasıyla (2026-11-16) 1–200 yeniden üretildi; 1 düğümle plan bulunamayan ilk aday bölüm kullanılır.
            foreach (int level in new[] { 40, 44, 52, 64, 72, 84, 104, 152, 250, 400 })
            {
                _gc.StartLevel(level);
                _gc.Board.Director.TimeScale = Speed;
                yield return WaitStable();
                // Kayıtlı çözümden sap (kayıtlı yol aday olarak doğrulanamasın): son kabul edilen dokunuş.
                Command? dev = null;
                foreach (var c in LevelSolver.Moves(_gc.Session.State))
                {
                    if (c.Type != CommandType.Tap) continue;
                    var probe = _gc.Session.State.Clone();
                    if (RulesEngine.TryApply(probe, c).Accepted && !probe.IsTerminal) dev = c;
                }
                if (!dev.HasValue) continue;
                _gc.OnCellPressed(dev.Value.X, dev.Value.Y);
                yield return WaitStable();
                int nodes = GameController.HintNodeBudget;
                GameController.HintNodeBudget = 1;
                try
                {
                    var fake = GameController.FakeAds;
                    int shown = fake.Shown;
                    _gc.PressHintForTest();
                    _gc.CompleteHintJobForTest(); _gc.ConfirmHintAdForTest();
                    if (_gc.PaidHintCommand.HasValue) continue;
                    Assert.AreEqual(shown, fake.Shown, "plan yoksa reklam yok");
                    Assert.IsFalse(_gc.PaidHintUsed);
                    Assert.IsFalse(_gc.HintCreditOpen);
                    yield break;
                }
                finally { GameController.HintNodeBudget = nodes; }
            }
            Assert.Inconclusive("1 düğümle de doğrulanmış yol bulundu (bütün aday bölümlerde)");
        }


        /// <summary>
        /// Kullanıcı (2026-11-09): "geri al ve durdur butonları tıklandığında iç iconları yok oluyor". HUD düğme yüzü
        /// sonradan simgeli görselle değişir; basıp bırakınca görsel aynı kalmalı.
        /// </summary>
        [UnityTest]
        public IEnumerator HudRoundButtons_KeepIconSpriteAfterPress()
        {
            _gc.StartLevel(5);
            yield return null;
            foreach (var name in new[] { "Pause", "Undo" })
            {
                var t = FindDeep(_gc.Hud.transform, name);
                Assert.IsNotNull(t, name);
                var img = t.GetComponent<UnityEngine.UI.Image>();
                var before = img.sprite;
                var ev = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
                UnityEngine.EventSystems.ExecuteEvents.Execute(t.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.pointerDownHandler);
                yield return null;
                UnityEngine.EventSystems.ExecuteEvents.Execute(t.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.pointerUpHandler);
                yield return null;
                Assert.AreSame(before, img.sprite, name + ": bırakınca düğme yüzü değişmemeli");
            }
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root) { var f = FindDeep(c, name); if (f != null) return f; }
            return null;
        }
    }
}
