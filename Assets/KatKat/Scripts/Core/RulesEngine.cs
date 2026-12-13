using System;
using System.Collections.Generic;

namespace KatKat.Core
{
    /// <summary>
    /// Deterministik kural motoru (belge Bölüm 5, 6, 8, 9; v5 KURALLAR). Zaman, rastgelelik veya sunum bilgisi kullanmaz.
    /// Geçersiz komut durumu değiştirmez. Geçerli komut bütün dalgaları çözer ve olay planını döndürür.
    /// Ataş hasarı (Bölüm 7) ve dip yıldızı aynı dalga sisteminde işlenir; rulo için ayrı motor yoktur.
    /// v5: özel taşlar (rulo roketi, gökkuşağı, birleşimler) aynı dalga sırasına girer. v14: domino (zincir) yok.
    /// </summary>
    public static class RulesEngine
    {
        // v14 (kullanıcı 2026-11-16: zincir tamamen kaldırılsın): soyulmayla altından çıkan aynı renk grubu kendiliğinden
        // patlamaz. Her patlama oyuncunun dokunuşu ya da kullandığı özel taşın etkisidir; otomatik dalga (domino) yoktur.

        public const int RollGroupSize = 5;
        /// <summary>v5 §2: dokunulan grup bu boyuttaysa rulo roketi, <see cref="RainbowGroupSize"/> ve üstüyse gökkuşağı doğar.</summary>
        public const int RocketGroupSize = 5;
        /// <summary>2026-11-21 çakıl: tahtada çakıl varken bu boyuttaki dokunuş grubu (roket eşiğinin altı) Kürek doğurur.
        /// Özel taşlar kapalı bölümde (saf) çakıl varsa her 4+ grup Kürek verir.</summary>
        public const int ShovelGroupSize = 4;
        public const int RainbowGroupSize = 8;
        /// <summary>2026-12-06 blok indirme kaydırma: tek prizmanın patlattığı en çok taş (en yakından).</summary>
        // 2026-12-08 (kullanıcı: "6 taşa prizma verelim ve prizma mevcutta yok ettiğinin 2 katını yok etsin"): 8 → 16.
        public const int DropPrismMax = 16;
        /// <summary>2026-12-08 (kullanıcı: "5 taşa bomba … Çevresindeki 5 taşı patlatacak"): blok indirme bombasının kırdığı en yakın taş sayısı.</summary>
        public const int DropBombStones = 5;
        /// <summary>2026-12-06: blok indirmede prizma en yakın <see cref="DropPrismMax"/> taşla sınırlı mı (kullanıcı: "prizma tüm rengi yok etsin" → false).</summary>
        public static bool DropPrismLimited = true; // 2026-12-08 (kullanıcı: "Prizma yine eskisi gibi tüm taşları değilde belirli sayıda taşı patlatsın")

        /// <summary>2026-11-26 (kullanıcı: "Roket ve altın rulolar tıkladığımız taşın olduğu yere konacak ve 4 dibinde olan taşlardan birine sürüklediğimiz zaman o renkteki taşları patlatacak altın rulo. roket ise zaten o taştan yatayda veya dikeyde patlayacak. çift rokette getirelim. Çift roket 2 satır veya sütunu yok edecek. roketler veya altın rulolar. Tuzaklı bombaları imha edecekler"): 7'lik grup çift roket.</summary>
        public const int DoubleRocketGroupSize = 7;
        /// <summary>2026-11-21 (kullanıcı: "bir alanda belli sürede patlatma yapılmaz ise orası çakıl olur"; hamle sayısı, çakıla
        /// komşu hücre, yalnız çakıllı bölüm): bu kadar hamle dokunulmayan, çakıla komşu yığın çakıla döner.</summary>
        public const int GravelSpreadMoves = 3;

        public static MoveResult TryApply(LevelState state, Command cmd)
        {
            var reject = Validate(state, cmd, out var wave0);
            if (reject != RejectReason.None)
            {
                var r = MoveResult.Reject(cmd, reject);
                if (reject == RejectReason.GroupTooSmall)
                    foreach (var i in wave0) r.TappedGroup.Add(new Coord(state.Board.X(i), state.Board.Y(i)));
                return r;
            }

            var result = new MoveResult { Accepted = true, Command = cmd };
            int scoreBefore = state.Score;

            if (cmd.Type == CommandType.UseSpecial)
            {
                // 2026-11-26 tepsi üstte; 2026-11-27 (kullanıcı: "roket ve rulo kullanımında hamleden gitmesin"): roket ve Altın Rulo hamle harcamaz, Kürek bir hamle.
                // Özel taş hedef hücrede ateşlenir (Altın Rulo hedefin üst rengini toplar).
                var kind = state.Tray[cmd.Slot];
                if (kind.CostsMove() && (!state.DropMode || state.DropFilled)) state.MovesLeft--;
                state.Tray.RemoveAt(cmd.Slot);
                result.UsedSpecial = kind;
                result.UsedAt = new Coord(cmd.X, cmd.Y);
                var target = state.Board[cmd.X, cmd.Y];
                var resolver = new Resolver(state, result);
                resolver.EnqueueFromTray(state.Board.Index(cmd.X, cmd.Y), kind, target.IsSelectable ? target.Top : default);
                resolver.Run(null, WaveKind.Special, -1);
                Finish(state, result, scoreBefore);
                return result;
            }

            if (cmd.Type == CommandType.SendBucket && state.WaterCap > 0)
            {
                // 2026-11-26 su kovası: kovadaki su görevi ilerletir, kova boşalır; hamle harcamaz.
                result.WaterSent = state.WaterHave;
                foreach (var g in state.Goals)
                    if (g.Type == GoalType.FillWater && g.Stage == state.ActiveStage) g.Progress += state.WaterHave;
                state.WaterHave = 0;
                Finish(state, result, scoreBefore);
                return result;
            }

            if (cmd.Type == CommandType.SendBucket)
            {
                // 2026-11-23 kova kipi: içindeki kadarı teslim edilir, eksik kısım sıranın sonuna; hamle harcamaz.
                Deliver(state, result);
                Finish(state, result, scoreBefore);
                return result;
            }

            if (cmd.Type == CommandType.Bomb)
            {
                // 2026-11-20 Bomba güçlendiricisi (kullanıcı: "kullanıldığı alanda altlı üstlü toplam 9 hücredeki taşları
                // patlatır"): 3×3 alandaki her yığından bir kat soyulur, örtülere vurulur, alandaki özel taşlar ateşlenir. Hamle harcamaz.
                result.UsedSpecial = SpecialKind.Bomb;
                result.UsedAt = new Coord(cmd.X, cmd.Y);
                var resolver = new Resolver(state, result);
                resolver.EnqueueFromTray(state.Board.Index(cmd.X, cmd.Y), SpecialKind.Bomb, default);
                resolver.Run(null, WaveKind.Special, -1);
                Finish(state, result, scoreBefore);
                return result;
            }

            // 2026-12-04 blok indirme: dizme aşamasında patlatma yok; patlatma aşamasında her dokunuş bir hamle.
            if (!state.DropMode || state.DropFilled) state.MovesLeft--;

            if (cmd.Type == CommandType.Rotate)
            {
                // Döner taban (M08): alttan üste [a,b,c] → [c,a,b]; eski üst en alta iner. Soyulma, toplama,
                // otomatik zincir yok: oluşan grup bir sonraki hamlede seçilir.
                var layers = state.Board[cmd.X, cmd.Y].Layers;
                var top = layers[layers.Count - 1];
                layers.RemoveAt(layers.Count - 1);
                layers.Insert(0, top);
                result.Rotated = new Coord(cmd.X, cmd.Y);
                result.RotatedLayers.AddRange(layers);
                Finish(state, result, scoreBefore);
                return result;
            }

            if (cmd.Type == CommandType.Paint)
            {
                // M12: yalnızca üst renk değişir; toplama, hedef, kilit, zincir yok. Yeni grup ayrıca seçilir.
                var layers = state.Board[cmd.X, cmd.Y].Layers;
                result.Painted = new Coord(cmd.X, cmd.Y);
                result.PaintFrom = layers[layers.Count - 1];
                result.PaintTo = cmd.Color;
                layers[layers.Count - 1] = cmd.Color;
                state.PaintLeft--;
                Finish(state, result, scoreBefore);
                return result;
            }

            if (cmd.Type == CommandType.Tap && state.Board[cmd.X, cmd.Y].HasSpecial)
            {
                // Özel taşa dokunuş: tek başına ateşlenir (2026-11-26: birleşim yalnız sürüklemeyle). Bir hamle.
                result.TappedGroup.Add(new Coord(cmd.X, cmd.Y));
                var resolver = new Resolver(state, result);
                resolver.EnqueueTapped(state.Board.Index(cmd.X, cmd.Y)); // 2026-11-26: özel taşlar tepside; tahtadaki eski yol (birleşimli dokunuş) aynen
                resolver.Run(null, WaveKind.Special, -1);
                Finish(state, result, scoreBefore);
                return result;
            }

            if (cmd.Type == CommandType.Swap && state.Board[cmd.X, cmd.Y].HasSpecial)
            {
                // 2026-11-26 özel taş sürüklemesi: Altın Rulo komşu taşın rengini patlatır; roket komşu rokete çift roket olur.
                // Taş yer değiştirmez (sürükleme yalnız hedefi seçer): SwapFrom/SwapTo yazılmaz, tahta değiş tokuş animasyonu oynatmaz.
                result.TappedGroup.Add(new Coord(cmd.X, cmd.Y));
                var resolver = new Resolver(state, result);
                resolver.EnqueueDrag(state.Board.Index(cmd.X, cmd.Y), state.Board.Index(cmd.SwapX, cmd.SwapY));
                resolver.Run(null, WaveKind.Special, -1);
                Finish(state, result, scoreBefore);
                return result;
            }

            int tapped = -1;
            bool tapLike = cmd.Type == CommandType.Tap || cmd.Type == CommandType.Swap;
            if (cmd.Type == CommandType.Swap)
            {
                // 2026-11-21 sürükle-değiştir: kaynak üst taş komşunun aynı katındaki taşla yer değiştirir; oluşan 3+ grup
                // dokunulmuş gibi patlar (özel taş, rulo ve puan dokunuşla aynı).
                int k = state.Board[cmd.X, cmd.Y].Layers.Count - 1;
                int targetLayer = state.MatchTopLines ? state.Board[cmd.SwapX, cmd.SwapY].Layers.Count - 1 : k;
                result.SwapFrom = new Coord(cmd.X, cmd.Y);
                result.SwapTo = new Coord(cmd.SwapX, cmd.SwapY);
                result.SwapLayer = k;
                result.SwapFromColor = state.Board[cmd.X, cmd.Y].Layers[k];
                result.SwapToColor = state.Board[cmd.SwapX, cmd.SwapY].Layers[targetLayer];
                if (state.MatchTopLines)
                {
                    TopLineMatch.Swap(state.Board[cmd.X, cmd.Y], state.Board[cmd.SwapX, cmd.SwapY]);
                    tapped = state.Board.Index(cmd.SwapX, cmd.SwapY);
                    if (!wave0.Contains(tapped)) tapped = state.Board.Index(cmd.X, cmd.Y);
                }
                else
                {
                    SwapLayers(state.Board, cmd.X, cmd.Y, cmd.SwapX, cmd.SwapY, k);
                    wave0 = SwapGroup(state.Board, cmd.X, cmd.Y, cmd.SwapX, cmd.SwapY, k, out tapped, state.DropLineMatch);
                }
            }
            if (tapLike)
            {
                if (tapped < 0) tapped = state.Board.Index(cmd.X, cmd.Y);
                foreach (var i in wave0) result.TappedGroup.Add(new Coord(state.Board.X(i), state.Board.Y(i)));
                // Rulo yalnızca doğrudan dokunulan ilk gruptan; dolu yuva korunur, ikinci rulo yok.
                if (state.RollEnabled && wave0.Count >= RollGroupSize && !state.RollSlotFull)
                {
                    state.RollSlotFull = true;
                    result.RollAwarded = true;
                }
            }
            else
            {
                state.RollSlotFull = false;
                result.RollConsumed = true;
            }

            new Resolver(state, result).Run(wave0, tapLike ? WaveKind.Tap : WaveKind.Roll, tapped);
            Finish(state, result, scoreBefore);
            return result;
        }

        private static void Finish(LevelState state, MoveResult result, int scoreBefore)
        {
            // Konsept pilotu: hamle harcayan komuttan sonra tehdit bir adım (tepsi hamle harcamaz → ilerletmez; kazandıran hamlede yok).
            if (state.Hazard != null && result.Command.Type != CommandType.UseSpecial && result.Command.Type != CommandType.Bomb && result.Command.Type != CommandType.SendBucket && !state.ProtectedBroken && !state.AllGoalsComplete)
                HazardRules.Tick(state, result);
            if (result.Command.Type != CommandType.UseSpecial && result.Command.Type != CommandType.Bomb && result.Command.Type != CommandType.SendBucket && !state.ProtectedBroken && !state.AllGoalsComplete && HasGravel(state.Board))
                GravelSpread(state.Board, result);
            if (state.Refill != null) ApplyRefill(state, result);
            if (state.DropMode && !DropBlocks.DeferSettle) DropBlocks.Settle(state.Board); // blok indirme: patlayan taşların üstündekiler aşağı oturur
            state.Status = Evaluate(state);
            result.MovesLeftAfter = state.MovesLeft;
            result.StatusAfter = state.Status;
            result.ScoreGained = state.Score - scoreBefore;
        }

        /// <summary>
        /// Yukarıdan dolma (<see cref="RefillRun"/>): her sütun, kaymayan hücrelerle (örtülü, korumalı, düğmeli, geçitli, döner tabanlı,
        /// bağlı) bölümlere ayrılır; boş olmayan yığınlar bölümün dibine kayar (sıraları korunur, etkin olmayan hücreler atlanır).
        /// Sütunun en üst bölümünde kalan boşluklar, hak bitene dek alttan üste yeni yığınla dolar (sütunlar soldan sağa).
        /// </summary>
        private static void ApplyRefill(LevelState state, MoveResult result)
        {
            var b = state.Board;
            var seg = new List<int>();
            for (int x = 0; x < b.Width; x++)
            {
                bool top = true;
                seg.Clear();
                for (int y = 0; y <= b.Height; y++)
                {
                    if (y < b.Height)
                    {
                        var c = b[x, y];
                        if (!c.Active) continue;
                        if (Slides(c)) { seg.Add(y); continue; }
                    }
                    if (seg.Count > 0) Compact(state, result, x, seg, top);
                    seg.Clear();
                    top = false;
                }
            }
        }

        private static bool Slides(CellState c) => c.Active && !c.HasCover && !c.Protected && c.ButtonGate == 0 && c.GateId == 0 && !c.HasRotor && c.LinkId == 0;

        private static bool Filled(CellState c) => c.Layers.Count > 0 || c.HasSpecial;

        private static void Compact(LevelState state, MoveResult result, int x, List<int> seg, bool spawn)
        {
            var b = state.Board;
            int write = seg.Count - 1;
            for (int k = seg.Count - 1; k >= 0; k--)
            {
                var c = b[x, seg[k]];
                if (!Filled(c)) continue;
                if (k != write)
                {
                    var to = b[x, seg[write]];
                    to.Layers.Clear();
                    to.Layers.AddRange(c.Layers);
                    c.Layers.Clear();
                    to.Special = c.Special; c.Special = SpecialKind.None;
                    to.SpecialColor = c.SpecialColor;
                    to.HasBottomStar = c.HasBottomStar; c.HasBottomStar = false;
                    to.Water = c.Water; c.Water = 0; // 2026-11-26: su taşın oyuğunda, taşla birlikte kayar
                    to.Quiet = c.Quiet; c.Quiet = 0;
                    result.Falls.Add(new FallMove { From = new Coord(x, seg[k]), To = new Coord(x, seg[write]) });
                }
                write--;
            }
            var r = state.Refill;
            if (!spawn || r.Colors.Count == 0) return;
            for (int k = write, rank = 0; k >= 0 && r.Left > 0; k--, rank++)
            {
                var c = b[x, seg[k]];
                int n = r.MinLayers + r.Next(r.MaxLayers - r.MinLayers + 1);
                c.Layers.Clear();
                for (int i = 0; i < n; i++) c.Layers.Add(r.Colors[r.Next(r.Colors.Count)]);
                r.Left--;
                result.Falls.Add(new FallMove { From = new Coord(x, seg[0] - 1 - rank), To = new Coord(x, seg[k]), Spawned = true });
            }
        }

        /// <summary>
        /// Çakıl yayılması (hamle harcayan komuttan sonra, tahtada çakıl varken): bu hamlede soyulan/dokunulan yığınların sayacı
        /// sıfırlanır, diğerleri bir artar (<see cref="GravelSpreadMoves"/>'ta durur). Sayacı dolmuş, örtüsüz, dolu, özel taşsız,
        /// korumasız ve çakıla kenar komşusu ilk yığın (satır sırası) çakıla döner; hamle başına en çok bir hücre.
        /// </summary>
        private static void GravelSpread(BoardState b, MoveResult result)
        {
            var touched = new HashSet<int>();
            foreach (var w in result.Waves) foreach (var c in w.Cells) touched.Add(b.Index(c.X, c.Y));
            foreach (var c in result.TappedGroup) touched.Add(b.Index(c.X, c.Y));
            var t = result.Command.Type;
            if (t == CommandType.Rotate) touched.Add(b.Index(result.Rotated.X, result.Rotated.Y));
            if (t == CommandType.Paint) touched.Add(b.Index(result.Painted.X, result.Painted.Y));
            if (t == CommandType.Swap) { touched.Add(b.Index(result.SwapFrom.X, result.SwapFrom.Y)); touched.Add(b.Index(result.SwapTo.X, result.SwapTo.Y)); }
            for (int i = 0; i < b.Count; i++)
            {
                var c = b[i];
                if (!c.Active || c.Gravel || touched.Contains(i)) { c.Quiet = 0; continue; }
                c.Quiet = Math.Min(GravelSpreadMoves, c.Quiet + 1);
            }
            for (int i = 0; i < b.Count; i++)
            {
                var c = b[i];
                if (c.Quiet < GravelSpreadMoves || !c.Active || c.Gravel || c.HasCover || c.HasSpecial || c.Protected || c.Layers.Count == 0) continue;
                int x = b.X(i), y = b.Y(i);
                if (!GravelAt(b, x + 1, y) && !GravelAt(b, x - 1, y) && !GravelAt(b, x, y + 1) && !GravelAt(b, x, y - 1)) continue;
                c.Gravel = true;
                c.Quiet = 0;
                result.GravelGrew = true;
                result.GravelGrownAt = new Coord(x, y);
                return;
            }
        }

        private static bool GravelAt(BoardState b, int x, int y) => b.InBounds(x, y) && b[x, y].Active && b[x, y].Gravel;

        /// <summary>Komutu durumu değiştirmeden denetler; geçerliyse ilk dalganın hücrelerini verir.</summary>
        public static RejectReason Validate(LevelState state, Command cmd, out List<int> wave0)
        {
            wave0 = new List<int>();
            if (state.Status != GameStatus.Idle) return RejectReason.NotIdle;
            var board = state.Board;
            if (cmd.Type == CommandType.UseSpecial)
            {
                if (cmd.Slot < 0 || cmd.Slot >= state.Tray.Count) return RejectReason.TrayEmpty;
                if (state.MovesLeft <= 0 && state.Tray[cmd.Slot].CostsMove()) return RejectReason.NoMovesLeft; // Kürek hamle ister
                if (!board.InBounds(cmd.X, cmd.Y)) return RejectReason.OutOfBounds;
                return TrayHasEffect(board, state.Tray[cmd.Slot], cmd.X, cmd.Y) ? RejectReason.None : RejectReason.TrayNoEffect;
            }
            if (cmd.Type == CommandType.SendBucket && state.WaterCap > 0)
                return state.WaterHave > 0 ? RejectReason.None : RejectReason.BucketEmpty; // su kovası: boşken gönderilmez
            if (cmd.Type == CommandType.SendBucket)
                return state.Bucket != null && state.Bucket.Active ? RejectReason.None : RejectReason.BucketEmpty; // 2026-11-23: boş torba da gönderilir
            if (cmd.Type == CommandType.Bomb)
            {
                if (!board.InBounds(cmd.X, cmd.Y) || !board[cmd.X, cmd.Y].Active) return RejectReason.OutOfBounds;
                return BombHasEffect(board, cmd.X, cmd.Y) ? RejectReason.None : RejectReason.TrayNoEffect;
            }
            if (state.MovesLeft <= 0) return RejectReason.NoMovesLeft;
            if (cmd.Type == CommandType.Tap)
            {
                if (!board.InBounds(cmd.X, cmd.Y)) return RejectReason.OutOfBounds;
                var cell = board[cmd.X, cmd.Y];
                if (cell.Active && cell.HasSpecial)
                    return state.MatchTopLines && cell.Special == SpecialKind.Rainbow ? RejectReason.SpecialDragInvalid : RejectReason.None;
                if (state.MatchTopLines) return RejectReason.GroupTooSmall;
                if (!cell.IsSelectable) return RejectReason.NotSelectable;
                wave0 = state.DropLineMatch ? LineMatch.At(board, cmd.X, cmd.Y) : GroupFinder.Component(board, cmd.X, cmd.Y);
                return wave0.Count >= GroupFinder.MinGroup ? RejectReason.None : RejectReason.GroupTooSmall;
            }
            if (cmd.Type == CommandType.Rotate)
            {
                if (!board.InBounds(cmd.X, cmd.Y)) return RejectReason.OutOfBounds;
                return board[cmd.X, cmd.Y].IsRotatable ? RejectReason.None : RejectReason.NotRotatable;
            }
            if (cmd.Type == CommandType.Swap && board.InBounds(cmd.X, cmd.Y) && board[cmd.X, cmd.Y].Active && board[cmd.X, cmd.Y].HasSpecial)
                return ValidateSpecialDrag(board, cmd, state.DropLineMatch);
            if (cmd.Type == CommandType.Swap)
                return state.MatchTopLines ? TopLineMatch.ValidateSwap(board, cmd, out wave0) : ValidateSwap(board, cmd, out wave0, state.DropLineMatch);
            if (cmd.Type == CommandType.Paint)
            {
                if (state.PaintLeft <= 0) return RejectReason.PaintEmpty;
                if (!board.InBounds(cmd.X, cmd.Y)) return RejectReason.OutOfBounds;
                if (!board[cmd.X, cmd.Y].IsSelectable) return RejectReason.NotPaintable;
                return board[cmd.X, cmd.Y].Top == cmd.Color ? RejectReason.SameColor : RejectReason.None;
            }

            if (!state.RollSlotFull) return RejectReason.RollEmpty;
            if (cmd.Row < 0 || cmd.Row >= board.Height) return RejectReason.OutOfBounds;
            wave0 = RollTargets(board, cmd.Row);
            return wave0.Count > 0 ? RejectReason.None : RejectReason.RollNoEffect;
        }

        /// <summary>
        /// 2026-11-26 özel taş sürüklemesi: hedef kenar komşusu ve aynı alanda. Altın Rulo → renkli seçilebilir taş ya da özel taş;
        /// roket (tek/çift) → roket. Kürek sürüklenmez (dokununca çakılları temizler).
        /// </summary>
        /// <param name="drop">Blok indirme kaydırması: roket her özel taşa (roket ya da prizma) sürüklenebilir (çarpışma).</param>
        public static RejectReason ValidateSpecialDrag(BoardState board, Command cmd, bool drop = false)
        {
            if (!board.InBounds(cmd.SwapX, cmd.SwapY)) return RejectReason.OutOfBounds;
            if (Math.Abs(cmd.SwapX - cmd.X) + Math.Abs(cmd.SwapY - cmd.Y) != 1) return RejectReason.SpecialDragInvalid;
            var a = board[cmd.X, cmd.Y];
            var b = board[cmd.SwapX, cmd.SwapY];
            if (!b.Active || a.Area != b.Area) return RejectReason.SpecialDragInvalid;
            if (a.Special == SpecialKind.Rainbow)
            {
                if (b.HasSpecial && b.Special != SpecialKind.Shovel) return RejectReason.None;
                // 2026-12-08 (kullanıcı: "Prizma bazen yer değişmiyor işlevsiz kalıyor"): blok indirmede buzlu taşa da sürüklenir (taş donuk,
                // yer değiştirmez; prizma onun rengini kırar, buz o dalgada çözülür).
                if (drop && b.Active && b.Layers.Count > 0 && b.IceHitsRemaining > 0 && b.Crate <= 0 && !b.HasSpecial) return RejectReason.None;
                return b.IsSelectable ? RejectReason.None : RejectReason.SpecialDragInvalid;
            }
            if (a.Special.IsRocket()) return b.HasSpecial && (b.Special.IsRocket() || drop && (b.Special == SpecialKind.Rainbow || b.Special == SpecialKind.Bomb)) ? RejectReason.None : RejectReason.SpecialDragInvalid;
            // 2026-12-08 blok indirme bombası: dokununca patlar; başka özel taşa sürüklenince çarpışır.
            if (drop && a.Special == SpecialKind.Bomb) return b.HasSpecial && b.Special != SpecialKind.Shovel ? RejectReason.None : RejectReason.SpecialDragInvalid;
            return RejectReason.SpecialDragInvalid;
        }

        /// <summary>
        /// Sürükle-değiştir denetimi (2026-11-21): kaynak seçilebilir ve korumasız; komşu etkin, örtüsüz, özel taşsız, korumasız,
        /// aynı alanda ve kaynağın üst katı yüksekliğinde taşı var; renkler farklı; değişim 3+ grup oluşturur.
        /// </summary>
        public static RejectReason ValidateSwap(BoardState board, Command cmd, out List<int> wave0, bool lines = false)
        {
            wave0 = new List<int>();
            int x = cmd.X, y = cmd.Y, nx = cmd.SwapX, ny = cmd.SwapY;
            if (cmd.Row < 0 || cmd.Row > 3 || !board.InBounds(x, y) || !board.InBounds(nx, ny)) return RejectReason.OutOfBounds;
            var a = board[x, y];
            var b = board[nx, ny];
            if (!a.IsSelectable || a.Protected) return RejectReason.SwapInvalid;
            if (!b.Active || b.HasCover || b.HasSpecial || b.Mystery || b.Protected || a.Area != b.Area) return RejectReason.SwapInvalid;
            int k = a.Layers.Count - 1;
            if (b.Layers.Count <= k) return RejectReason.SwapInvalid;
            if (a.Layers[k] == b.Layers[k]) return RejectReason.SameColor;
            var copy = board.Clone();
            SwapLayers(copy, x, y, nx, ny, k);
            wave0 = SwapGroup(copy, x, y, nx, ny, k, out _, lines);
            return wave0.Count >= GroupFinder.MinGroup ? RejectReason.None : RejectReason.SwapNoMatch;
        }

        private static void SwapLayers(BoardState board, int x, int y, int nx, int ny, int k)
        {
            var la = board[x, y].Layers;
            var lb = board[nx, ny].Layers;
            var t = la[k];
            la[k] = lb[k];
            lb[k] = t;
        }

        /// <summary>Değişimden sonra patlayacak grup: kaynağın ve (aynı kat üstteyse) komşunun grubundan büyüğü (eşitse kaynak).
        /// 3'ten küçükse dönen liste patlamaz.</summary>
        /// <summary>
        /// 2026-12-05 blok indirme kaydırma: <see cref="ValidateSwap"/> ile aynı denetim, tahtayı kopyalamadan (yerinde değiştirip geri
        /// alır); "kaydırarak grup kurulabilir mi" taraması için. Özel taş kaynağı sayılmaz.
        /// </summary>
        public static bool ValidateSwapFast(BoardState board, int x, int y, int nx, int ny, bool lines = false)
        {
            var a = board[x, y];
            var b = board[nx, ny];
            if (!a.IsSelectable || a.Protected || a.HasSpecial) return false;
            if (!b.Active || b.HasCover || b.HasSpecial || b.Mystery || b.Protected || a.Area != b.Area) return false;
            int k = a.Layers.Count - 1;
            if (k < 0 || b.Layers.Count <= k || a.Layers[k] == b.Layers[k]) return false;
            SwapLayers(board, x, y, nx, ny, k);
            int n = SwapGroup(board, x, y, nx, ny, k, out _, lines).Count;
            SwapLayers(board, x, y, nx, ny, k);
            return n >= GroupFinder.MinGroup;
        }

        /// <summary>(x,y)'deki taş (nx,ny)'ye kaydırılınca onun kuracağı grup (yer değiştirmeden sonraki konumlarla); kaydırma geçersizse ya da
        /// grubu taşın kendisi kurmuyorsa null. Tahta değişmez (blok indirme ipucu; kullanıcı çizimi: yalnız kaydırılan taşın grubu).</summary>
        public static List<int> SwapGroupPreview(BoardState board, int x, int y, int nx, int ny, bool lines = false)
        {
            if (!ValidateSwapFast(board, x, y, nx, ny, lines)) return null;
            int k = board[x, y].Layers.Count - 1;
            SwapLayers(board, x, y, nx, ny, k);
            var g = lines ? LineMatch.At(board, nx, ny) : GroupFinder.Component(board, nx, ny);
            SwapLayers(board, x, y, nx, ny, k);
            return g != null && g.Count >= GroupFinder.MinGroup ? g : null;
        }

        private static List<int> SwapGroup(BoardState board, int x, int y, int nx, int ny, int k, out int tapped, bool lines = false)
        {
            if (lines)
            {
                // 2026-12-06: yalnız sıra/kare; iki taşın grupları ayrıysa ikisi birden patlar.
                var la = LineMatch.At(board, x, y);
                var lb = board[nx, ny].Layers.Count - 1 == k ? LineMatch.At(board, nx, ny) : new List<int>();
                tapped = lb.Count > la.Count ? board.Index(nx, ny) : board.Index(x, y);
                if (la.Count == 0) return lb;
                foreach (int i in lb) if (!la.Contains(i)) la.Add(i);
                la.Sort();
                return la;
            }
            var ga = GroupFinder.Component(board, x, y);
            tapped = board.Index(x, y);
            if (board[nx, ny].Layers.Count - 1 == k)
            {
                var gb = GroupFinder.Component(board, nx, ny);
                if (gb.Count > ga.Count) { tapped = board.Index(nx, ny); return gb; }
            }
            return ga;
        }

        /// <summary>Satırdaki dolu ve örtüsüz aktif hücreler; boşluklar ve örtülü yığınlar atlanır.</summary>
        public static List<int> RollTargets(BoardState board, int row)
        {
            var list = new List<int>();
            for (int x = 0; x < board.Width; x++)
                if (board[x, row].IsSelectable) list.Add(board.Index(x, row));
            return list;
        }

        /// <summary>
        /// Tepsi taşının (x, y) hedefinde etkisi var mı: roket satırında/sütununda soyulacak ya da vurulacak bir şey;
        /// Altın Rulo için hedef örtüsüz dolu yığın (rengi toplanır).
        /// </summary>
        /// <summary>vr1 P3: tahta iki alana bölünmüş mü (herhangi bir hücrenin alanı 0 değil).</summary>
        public static bool HasAreas(BoardState board)
        {
            for (int i = 0; i < board.Count; i++) if (board[i].Area != 0) return true;
            return false;
        }

        /// <summary>Bomba alanı: (x, y) merkezli 3×3, tahta içindeki hücreler (iki alanlı tahtada yalnız merkezin alanı).</summary>
        public static List<int> BombArea(BoardState board, int x, int y)
        {
            var list = new List<int>();
            bool areas = HasAreas(board);
            int a = board[x, y].Area;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (!board.InBounds(nx, ny)) continue;
                if (areas && board[nx, ny].Area != a) continue;
                list.Add(board.Index(nx, ny));
            }
            return list;
        }

        /// <summary>Bomba alanında soyulacak, vurulacak ya da ateşlenecek bir şey var mı.</summary>
        public static bool BombHasEffect(BoardState board, int x, int y)
        {
            foreach (var i in BombArea(board, x, y))
                if (Hittable(board[i])) return true;
            return false;
        }

        /// <summary>Roket, Altın Rulo ve bombanın işleyebileceği hücre: etkin ve çakılsız; soyulacak katman, vurulacak örtü ya da
        /// ateşlenecek özel taş var (çakıla yalnız Kürek işler).</summary>
        public static bool Hittable(CellState o) => o.Active && !o.Gravel && (o.Layers.Count > 0 || o.HasCover || o.HasSpecial);

        /// <summary>Tahtada çakıl kaldı mı (Kürek doğumu bunu ister).</summary>
        public static bool HasGravel(BoardState board)
        {
            for (int i = 0; i < board.Count; i++) if (board[i].Active && board[i].Gravel) return true;
            return false;
        }

        /// <summary>Kürek bir çakıla vurulmalı (kullanıcı, 2026-11-21: "kürek herhangi bir çakıla vurulursa tüm çakıllar kalkar").</summary>
        public static bool ShovelHasEffect(BoardState board, int x, int y)
            => board.InBounds(x, y) && board[x, y].Active && board[x, y].Gravel;

        public static bool TrayHasEffect(BoardState board, SpecialKind kind, int x, int y)
        {
            var c = board[x, y];
            if (!c.Active) return false;
            if (kind == SpecialKind.Shovel) return ShovelHasEffect(board, x, y);
            if (kind == SpecialKind.Rainbow) return c.IsSelectable;
            bool areas = HasAreas(board);
            bool row = kind.IsRowRocket();
            // Çift roket (2026-11-26): kendi şeridi ve yanındaki (altı / sağı; kenarda üstü / solu).
            int lanes = kind.IsDoubleRocket() ? 2 : 1;
            for (int l = 0; l < lanes; l++)
            {
                int ly = row ? (l == 0 ? y : (y + 1 < board.Height ? y + 1 : y - 1)) : y;
                int lx = row ? x : (l == 0 ? x : (x + 1 < board.Width ? x + 1 : x - 1));
                for (int k = 0; k < (row ? board.Width : board.Height); k++)
                {
                    var o = row ? board[k, ly] : board[lx, k];
                    if (areas && o.Area != c.Area) continue;
                    if (Hittable(o)) return true;
                }
            }
            return false;
        }

        /// <summary>Tepsideki herhangi bir taşın etkili bir hedefi var mı.</summary>
        public static bool TrayUsable(LevelState state) => TrayUsable(state, false);

        /// <summary><paramref name="freeOnly"/>: yalnız hamle harcamayan taşlar (hamle bitince oyun bunlarla sürer).</summary>
        public static bool TrayUsable(LevelState state, bool freeOnly)
        {
            if (state.Tray.Count == 0) return false;
            var b = state.Board;
            foreach (var kind in state.Tray)
                if (!freeOnly || !kind.CostsMove())
                for (int i = 0; i < b.Count; i++)
                    if (TrayHasEffect(b, kind, b.X(i), b.Y(i))) return true;
            return false;
        }

        /// <summary>Yasal komut: geçerli grup, özel taş, etkili rulo veya döndürülebilir taban (rehber §9); tepsi.</summary>
        public static bool HasLegalMove(LevelState state)
        {
            if (TrayUsable(state, state.MovesLeft <= 0)) return true; // 2026-11-27: hamle bitse de roket/rulo kullanılabilir
            if (state.Bucket != null && state.Bucket.Active) return true; // torba (boş da) gönderilebilir
            if (state.WaterCap > 0 && state.WaterHave > 0) return true; // su kovası gönderilebilir
            if (state.MovesLeft <= 0) return false;
            if (!state.MatchTopLines && GroupFinder.HasValidGroup(state.Board)) return true;
            for (int i = 0; i < state.Board.Count; i++)
            {
                var c = state.Board[i];
                if (c.IsRotatable || (c.Active && c.HasSpecial && (!state.MatchTopLines || c.Special != SpecialKind.Rainbow))) return true;
                if (state.MatchTopLines && (c.IsSelectable || c.Special == SpecialKind.Rainbow))
                    for (int dir = 0; dir < 4; dir++)
                        if (Validate(state, Command.Swap(state.Board.X(i), state.Board.Y(i), dir), out _) == RejectReason.None) return true;
                if (state.PaintLeft > 0 && c.IsSelectable) return true;
            }
            if (!state.RollSlotFull) return false;
            for (int y = 0; y < state.Board.Height; y++)
                if (RollTargets(state.Board, y).Count > 0) return true;
            return false;
        }

        /// <summary>Sonuç sırası: Won → OutOfMoves → NoLegalMoves → Idle.</summary>
        public static GameStatus Evaluate(LevelState state)
        {
            if (state.ProtectedBroken) return GameStatus.LostProtected; // kristal kuralı kazanmadan önce
            // 2026-12-04 blok indirme: sonuç taşlar oturduktan sonra GameController.Drop'ta (temizlenen orana göre yıldız/kayıp).
            if (state.DropMode) return GameStatus.Idle;
            if (state.AllGoalsComplete) return GameStatus.Won;
            if (state.Hazard != null && state.Hazard.Lost) return GameStatus.LostHazard;
            // 2026-11-27 (kullanıcı: "roket ve rulo kullanımında hamleden gitmesin"): hamle bitse de tepside etkili roket / Altın Rulo varsa oyun sürer.
            if (state.MovesLeft <= 0 && !TrayUsable(state, true)) return GameStatus.LostOutOfMoves;
            if (!state.DropMode && !HasLegalMove(state)) return GameStatus.LostNoLegalMoves; // blok indirmede yeni bloklar gelir
            return GameStatus.Idle;
        }

        // ---- Bitiş kutlaması (v5 §4) ------------------------------------------------------------------

        /// <summary>
        /// Kazanılmış bölümde: önce tahtadaki özel taşlar ateşlenir, sonra kalan her hamle için sabit tohumla seçilen dolu
        /// hücreye rulo roketi düşer (satır/sütun sırayla) ve ateşlenir. Yalnızca puan ve gösteri; durum Won kalır.
        /// Her adım ayrı bir sonuç (sunum sırayla oynatır).
        /// </summary>
        public static List<MoveResult> Celebrate(LevelState state, int seed)
        {
            var steps = new List<MoveResult>();
            if (state.Status != GameStatus.Won) return steps;
            var board = state.Board;
            // 1) Kalan özel taşlar.
            for (int i = 0; i < board.Count; i++)
            {
                if (!board[i].Active || !board[i].HasSpecial) continue;
                var r = new MoveResult { Accepted = true, Command = Command.Tap(board.X(i), board.Y(i)) };
                int before = state.Score;
                var res = new Resolver(state, r);
                res.EnqueueSingle(i);
                res.Run(null, WaveKind.Special, -1);
                r.ScoreGained = state.Score - before;
                r.MovesLeftAfter = state.MovesLeft;
                r.StatusAfter = state.Status;
                steps.Add(r);
            }
            uint rng = (uint)seed * 2654435761u + 0x9E3779B9u;
            // 1b) v6: tepside kalan özel taşlar sabit tohumla seçilen dolu hücrede ateşlenir.
            while (state.Tray.Count > 0)
            {
                var kind = state.Tray[0];
                state.Tray.RemoveAt(0);
                if (kind == SpecialKind.Shovel) continue; // Kürek taş soymaz: kutlamada ateşlenmez
                var candidates = new List<int>();
                for (int i = 0; i < board.Count; i++)
                    if (board[i].IsSelectable) candidates.Add(i);
                if (candidates.Count == 0) { state.Tray.Clear(); break; }
                rng = rng * 1664525u + 1013904223u;
                int pick = candidates[(int)(rng >> 8) % candidates.Count];
                var r = new MoveResult { Accepted = true, Command = Command.UseSpecial(0, board.X(pick), board.Y(pick)) };
                r.UsedSpecial = kind;
                r.UsedAt = new Coord(board.X(pick), board.Y(pick));
                int before = state.Score;
                var res = new Resolver(state, r);
                res.EnqueueFromTray(pick, kind, board[pick].Top);
                res.Run(null, WaveKind.Special, -1);
                r.ScoreGained = state.Score - before;
                r.MovesLeftAfter = state.MovesLeft;
                r.StatusAfter = state.Status;
                steps.Add(r);
            }
            // 2) Kalan hamleler rokete dönüşür.
            int n = 0;
            while (state.MovesLeft > 0)
            {
                var candidates = new List<int>();
                for (int i = 0; i < board.Count; i++)
                    if (board[i].IsSelectable) candidates.Add(i);
                if (candidates.Count == 0) break;
                rng = rng * 1664525u + 1013904223u;
                int pick = candidates[(int)(rng >> 8) % candidates.Count];
                state.MovesLeft--;
                board[pick].Special = n++ % 2 == 0 ? SpecialKind.RocketRow : SpecialKind.RocketColumn;
                var r = new MoveResult { Accepted = true, Command = Command.Tap(board.X(pick), board.Y(pick)) };
                r.SpecialCreated = board[pick].Special;
                r.SpecialCreatedAt = new Coord(board.X(pick), board.Y(pick));
                int before = state.Score;
                var res = new Resolver(state, r);
                res.EnqueueSingle(pick);
                res.Run(null, WaveKind.Special, -1);
                r.ScoreGained = state.Score - before;
                r.MovesLeftAfter = state.MovesLeft;
                r.StatusAfter = state.Status;
                steps.Add(r);
            }
            return steps;
        }

        // ---- Dalga çözümü --------------------------------------------------------------------------------

        private struct Pending
        {
            public int Cell;
            public SpecialKind Kind;
            public LayerColor Color;
            public int ComboCell;          // -1: birleşim yok
            public SpecialKind ComboKind;
            public LayerColor ComboColor;
            /// <summary>Tepsiden: hedef hücrede tahta özel taşı yoktur, hücre temizlenmez.</summary>
            public bool FromTray;
            /// <summary>2026-11-26: iki roket birleşti (ComboCell kaynak roket; Kind çift roket, Cell hedef).</summary>
            public bool MergedRockets;
            /// <summary>2026-12-06 blok indirme roket + prizma: 3 yatay, 2 dikey sıra (<see cref="Resolver.DropComboLines"/>).</summary>
            public bool DropCombo;
            /// <summary>2026-12-06 blok indirme prizma + prizma: rengin bütün taşları (en yakın sınırı yok).</summary>
            public bool AllColor;
            /// <summary>2026-12-08 blok indirme bombası birleşimi: 1 bomba + bomba, 2 bomba + roket (ComboKind roket), 3 bomba + prizma.</summary>
            public int BombMix;
            /// <summary>2026-12-08 blok indirme: başka özel taşın alanında tetiklendi (güçlenmiş etki).</summary>
            public bool Chained;
        }

        /// <summary>Bir hamlenin bütün dalgaları: ilk dalga ve sıraya giren özel taşlar (v14: domino yok).</summary>
        private sealed class Resolver
        {
            private readonly LevelState _state;
            private readonly BoardState _board;
            private readonly MoveResult _result;
            private readonly Queue<Pending> _queue = new Queue<Pending>();
            private readonly bool[] _queued;
            private readonly bool[] _peeled, _direct;
            private readonly LayerColor[] _removedColor;

            public Resolver(LevelState state, MoveResult result)
            {
                _state = state;
                _board = state.Board;
                _result = result;
                int n = _board.Count;
                _queued = new bool[n];
                _peeled = new bool[n];
                _direct = new bool[n];
                _removedColor = new LayerColor[n];
            }

            /// <summary>Oyuncunun dokunduğu özel taş; kenar komşusunda özel taş varsa birleşim (sağ, sol, alt, üst).</summary>
            public void EnqueueTapped(int cell)
            {
                var c = _board[cell];
                var p = new Pending { Cell = cell, Kind = c.Special, Color = c.SpecialColor, ComboCell = -1 };
                int x = _board.X(cell), y = _board.Y(cell);
                int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };
                // 2026-12-06 blok indirme (kullanıcı: "yan yana veya alt alta geldiğinde otomatik patlamasın. Oyuncu onları birbirine
                // sürüklediğinde …"): dokunuşta komşu özel taşla birleşim yok; birleşim yalnız sürüklemede.
                for (int d = _state.DropLineMatch ? 4 : 0; d < 4; d++)
                {
                    int nx = x + dx[d], ny = y + dy[d];
                    if (!_board.InBounds(nx, ny)) continue;
                    var o = _board[nx, ny];
                    if (!o.Active || !o.HasSpecial) continue;
                    p.ComboCell = _board.Index(nx, ny);
                    p.ComboKind = o.Special;
                    p.ComboColor = o.SpecialColor;
                    _queued[p.ComboCell] = true;
                    break;
                }
                _queued[cell] = true;
                _queue.Enqueue(p);
            }

            /// <summary>
            /// 2026-11-26 sürükleme: Altın Rulo renkli taşa → o renk; Altın Rulo özel taşa → eski birleşimler; roket rokete → çift roket
            /// hedef hücrede (sürüklenen roketin yönü).
            /// </summary>
            public void EnqueueDrag(int from, int to)
            {
                var a = _board[from];
                var b = _board[to];
                _queued[from] = true;
                // 2026-12-06 blok indirme çarpışmaları (kullanıcı: "roket ile prizma çarpıştığında 3 sıra yatay, 2 sıra dikey taşları
                // patlatsınlar. prizma ile prizma çarpıştığında tahtadaki bir rengin bütün taşlarını patlatsın o renk tahtada en çok olan
                // taş olsun. Roket ile roket çarpıştığında 2 sıra yatay temizlesin"): çarpışma hedef hücrede; kaynak boşalır.
                if (_state.DropLineMatch && b.HasSpecial)
                {
                    _queued[to] = true;
                    bool ar = a.Special.IsRocket(), brk = b.Special.IsRocket();
                    bool ab = a.Special == SpecialKind.Bomb, bb = b.Special == SpecialKind.Bomb;
                    if (ab || bb)
                    {
                        // 2026-12-08 bomba çarpışmaları (benim seçimim): bomba + bomba en yakın 15 taş, bomba + roket roketin yönünde 3 sıra,
                        // bomba + prizma en çok olan rengin en yakın taşları ve bombanın 5 taşı.
                        var other = ab ? b : a;
                        int mix = ab && bb ? 1 : other.Special.IsRocket() ? 2 : 3;
                        _queue.Enqueue(new Pending { Cell = to, Kind = SpecialKind.Bomb, Color = MostColor(), ComboCell = from, MergedRockets = true, BombMix = mix, ComboKind = other.Special });
                        return;
                    }
                    if (ar && brk)
                        _queue.Enqueue(new Pending { Cell = to, Kind = SpecialKind.RocketRow2, Color = b.SpecialColor, ComboCell = from, MergedRockets = true });
                    else if (!ar && !brk)
                        _queue.Enqueue(new Pending { Cell = to, Kind = SpecialKind.Rainbow, Color = MostColor(), ComboCell = from, MergedRockets = true, AllColor = true });
                    else
                        _queue.Enqueue(new Pending { Cell = to, Kind = SpecialKind.RocketRow, Color = b.SpecialColor, ComboCell = from, MergedRockets = true, DropCombo = true });
                    return;
                }
                if (a.Special.IsRocket())
                {
                    // İki roket birleşir: kaynak ve hedef boşalır, çift roket hedefte ateşlenir.
                    _queued[to] = true;
                    _queue.Enqueue(new Pending { Cell = to, Kind = a.Special.Doubled(), Color = b.SpecialColor, ComboCell = from, ComboKind = SpecialKind.None, MergedRockets = true });
                    return;
                }
                if (b.HasSpecial)
                {
                    _queued[to] = true;
                    _queue.Enqueue(new Pending { Cell = from, Kind = a.Special, Color = a.SpecialColor, ComboCell = to, ComboKind = b.Special, ComboColor = b.SpecialColor });
                    return;
                }
                _queue.Enqueue(new Pending { Cell = from, Kind = a.Special, Color = b.Top, ComboCell = -1 });
            }

            /// <summary>v6 tepsi: tahtada olmayan özel taş hedef hücrede ateşlenir (birleşim yok).</summary>
            public void EnqueueFromTray(int cell, SpecialKind kind, LayerColor color)
            {
                _queue.Enqueue(new Pending { Cell = cell, Kind = kind, Color = color, ComboCell = -1, FromTray = true });
            }

            /// <summary>Tek özel taş (birleşimsiz): bitiş kutlaması ve tetiklenen taşlar.</summary>
            public void EnqueueSingle(int cell)
            {
                if (_queued[cell]) return;
                var c = _board[cell];
                _queued[cell] = true;
                _queue.Enqueue(new Pending { Cell = cell, Kind = c.Special, Color = c.SpecialColor, ComboCell = -1 });
            }

            /// <summary>
            /// 2026-12-08 (kullanıcı: "Roket prizma ve bomba birbirlerini kapsayan alanda etkileşime girerse daha büyük etki etmeli"):
            /// blok indirmede başka özel taşın alanında kalan özel taş güçlenerek ateşlenir: roket çift şerit, bomba üç kat taş,
            /// prizma kendi rengiyle birlikte tahtada en çok bulunan ikinci rengi de kırar.
            /// </summary>
            public void EnqueueChained(int cell)
            {
                if (_queued[cell]) return;
                var c = _board[cell];
                _queued[cell] = true;
                var p = new Pending { Cell = cell, Kind = c.Special, Color = c.SpecialColor, ComboCell = -1, Chained = true };
                if (c.Special.IsRocket() && !c.Special.IsDoubleRocket()) p.Kind = c.Special.Doubled();
                else if (c.Special == SpecialKind.Bomb) p.BombMix = 1;
                else if (c.Special == SpecialKind.Rainbow) p.AllColor = true;
                _queue.Enqueue(p);
            }

            public void Run(List<int> first, WaveKind firstKind, int tappedCell)
            {
                int limit = _board.TotalLayers() + _board.Count * 4 + 16;
                List<int> wave = first;
                var kind = firstKind;
                Pending? fired = null;
                bool firstWave = true;

                while (true)
                {
                    if (wave == null || (wave.Count == 0 && fired == null))
                    {
                        if (_queue.Count == 0) break;
                        var p = _queue.Dequeue();
                        wave = Fire(p, out var hits);
                        fired = p;
                        kind = WaveKind.Special;
                        Array.Clear(_direct, 0, _direct.Length);
                        foreach (var h in hits) _direct[h] = true;
                    }
                    if (_result.Waves.Count > limit)
                        throw new InvalidOperationException($"Dalga güvenlik sınırı aşıldı ({limit}). Kural hatası.");

                    var powerGroup = _state.MatchTopLines && firstWave && kind == WaveKind.Tap && tappedCell >= 0
                        ? TopLineMatch.At(_board, tappedCell) : null;
                    var pw = ApplyWave(wave, kind, fired);
                    // v5 §2: özel taş yalnızca doğrudan dokunulan ilk gruptan doğar.
                    // Çakıllı tahtada Kürek özel taşlar kapalıyken de doğar.
                    if (firstWave && kind == WaveKind.Tap && tappedCell >= 0 && (_state.SpecialsEnabled || HasGravel(_board)))
                        Create(powerGroup ?? first, tappedCell, pw);
                    firstWave = false;

                    // v14 (kullanıcı 2026-11-16: zincir tamamen kaldırılsın): dalgadan sonra yalnız sıradaki özel taş ateşlenir.
                    Array.Clear(_direct, 0, _direct.Length);
                    fired = null;
                    wave = _state.MatchTopLines && _queue.Count == 0 ? TopLineMatch.Find(_board) : null;
                    if (_state.CrystalDig && _queue.Count == 0)
                        wave = FindDigCascade(pw);
                    kind = WaveKind.Tap;
                }
            }

            private List<int> FindDigCascade(PeelWave previous)
            {
                var next = new SortedSet<int>();
                var checkedCells = new HashSet<int>();
                // Only a group touching a newly exposed stone continues the cascade.
                foreach (var peeled in previous.Cells)
                {
                    int index = _board.Index(peeled.X, peeled.Y);
                    if (!_board[index].IsSelectable || !checkedCells.Add(index)) continue;
                    var group = GroupFinder.Component(_board, peeled.X, peeled.Y);
                    checkedCells.UnionWith(group);
                    if (group.Count >= GroupFinder.MinGroup) next.UnionWith(group);
                }
                return new List<int>(next);
            }

            /// <summary>Özel taşın etki alanı: soyulacak hücreler ve doğrudan vuruş alan örtülü hücreler.</summary>
            private List<int> Fire(Pending p, out List<int> hits)
            {
                hits = new List<int>();
                var peel = new List<int>();
                if (!p.FromTray) Clear(p.Cell);
                if (p.ComboCell >= 0) Clear(p.ComboCell);

                if (p.Kind == SpecialKind.Shovel)
                {
                    // Kürek (2026-11-21): vurduğu çakılla birlikte tahtadaki bütün çakıl kalkar (alttaki yığınlar açılır); taş
                    // soyulmaz, başka örtüye işlemez.
                    // 2026-11-26 (kullanıcı: "Kürekte tahtada olsun ve üzerine basıldığında kendisi tek tek gidip çakılları temizlesin"):
                    // en yakından uzağa sıralı (görünüm bu sırayla gezer).
                    int sx0 = _board.X(p.Cell), sy0 = _board.Y(p.Cell);
                    var gr = new List<int>();
                    for (int i = 0; i < _board.Count; i++)
                        if (_board[i].Active && _board[i].Gravel) gr.Add(i);
                    gr.Sort((u, v) =>
                    {
                        int du = Math.Abs(_board.X(u) - sx0) + Math.Abs(_board.Y(u) - sy0), dv = Math.Abs(_board.X(v) - sx0) + Math.Abs(_board.Y(v) - sy0);
                        return du != dv ? du.CompareTo(dv) : u.CompareTo(v);
                    });
                    _shovelled.AddRange(gr);
                    return peel;
                }

                var area = new List<int>();
                bool aRocket = p.Kind.IsRocket(), bRocket = p.ComboKind.IsRocket();
                bool aRain = p.Kind == SpecialKind.Rainbow, bRain = p.ComboKind == SpecialKind.Rainbow;
                int x = _board.X(p.Cell), y = _board.Y(p.Cell);

                if (_state.DropLineMatch && p.Kind == SpecialKind.Bomb && !p.FromTray)
                    DropBombArea(p, x, y, area);
                else if (p.DropCombo)
                {
                    DropComboLines(p, out var rows, out var cols);
                    foreach (int r in rows) Row(r, area);
                    foreach (int c in cols) Column(c, area);
                }
                else if (p.ComboCell < 0 || p.MergedRockets)
                {
                    if (p.Kind == SpecialKind.RocketRow) Row(y, area);
                    else if (p.Kind == SpecialKind.RocketColumn) Column(x, area);
                    else if (p.Kind == SpecialKind.RocketRow2) { Row(y, area); Row(y + 1 < _board.Height ? y + 1 : y - 1, area); }
                    else if (p.Kind == SpecialKind.RocketColumn2) { Column(x, area); Column(x + 1 < _board.Width ? x + 1 : x - 1, area); }
                    else if (aRain)
                    {
                        ColorCells(p.Color, area);
                        if (p.Chained && _state.DropLineMatch)
                        {
                            var second = MostColorExcept(p.Color);
                            if (second.HasValue) ColorCells(second.Value, area);
                        }
                        Visible(area);
                        // 2026-12-06 blok indirme kaydırma: önce "en yakın DropPrismMax taş" sınırı vardı; aynı gün kullanıcı "prizma tüm
                        // rengi yok etsin" dedi — sınır kapalı (DropPrismLimited = false). Geri açmak için true.
                        if (DropPrismLimited && _state.DropLineMatch && !p.AllColor && area.Count > DropPrismMax)
                        {
                            area.Sort((u, v) =>
                            {
                                int du = Math.Abs(_board.X(u) - x) + Math.Abs(_board.Y(u) - y), dv = Math.Abs(_board.X(v) - x) + Math.Abs(_board.Y(v) - y);
                                return du != dv ? du.CompareTo(dv) : u.CompareTo(v);
                            });
                            area.RemoveRange(DropPrismMax, area.Count - DropPrismMax);
                        }
                    }
                    else if (p.Kind == SpecialKind.Bomb) area.AddRange(BombArea(_board, x, y));
                }
                else if (aRocket && bRocket)
                {
                    Row(y, area);
                    Column(x, area);
                }
                else if (aRain && bRain)
                {
                    for (int i = 0; i < _board.Count; i++) area.Add(i);
                    // 2026-12-06 (kullanıcı: "İki prizma birbirine sürüklenirse tüm tahtayı görsel şölenle temizlesin"): blok indirmede
                    // kasalar da tek seferde kırılır, altlarındaki taş aynı dalgada patlar.
                    if (_state.DropLineMatch)
                        for (int i = 0; i < _board.Count; i++)
                        {
                            if (_board[i].Crate <= 0 || _board[i].Dmm != 0) continue;
                            if (_board[i].IceHitsRemaining > 0) continue; // 2026-12-08 buzlu kasa: önce buz (dalganın doğrudan vuruşu eritir)
                            _board[i].Crate = 0;
                            _state.Score += Scoring.CoverHit;
                        }
                }
                else
                {
                    // Rulo + gökkuşağı: gökkuşağı rengindeki açık yığınlar sırayla rokete dönüşür.
                    var color = aRain ? p.Color : p.ComboColor;
                    var targets = new List<int>();
                    ColorCells(color, targets);
                    Visible(targets);
                    if (HasAreas(_board)) { int ta = _board[p.Cell].Area; targets.RemoveAll(t => _board[t].Area != ta); }
                    int n = 0;
                    foreach (var t in targets)
                    {
                        _board[t].Special = n++ % 2 == 0 ? SpecialKind.RocketRow : SpecialKind.RocketColumn;
                        EnqueueSingle(t);
                        _pendingTriggered.Add(t);
                    }
                    return peel; // bu dalga yalnızca dönüşümdür; roketler sırayla ateşlenir.
                }

                // 2026-12-08 (kullanıcı: "Prizma ve roketin vuruş efektlerinde ciddi sorunlar var"): kayan tahtada görünmeyen üst
                // satırlardaki taşlar vurulmaz (çerçevenin üstünde kırılıyordu).
                Visible(area);
                // vr1 P3 iki alan: roket ve Altın Rulo yalnız ateşlendiği hücrenin alanında işler.
                if (HasAreas(_board)) { int a = _board[p.Cell].Area; area.RemoveAll(i => _board[i].Area != a); }
                var seen = new HashSet<int>();
                foreach (var i in area)
                {
                    if (!seen.Add(i)) continue;
                    var c = _board[i];
                    if (_state.DropSpecialMeltsIce) _state.DropSpecialArea.Add(i);
                    if (!c.Active || c.Gravel) continue; // çakıla yalnız Kürek işler
                    if (c.HasSpecial)
                    {
                        if (!_queued[i]) { if (_state.DropLineMatch && c.Special != SpecialKind.Shovel) EnqueueChained(i); else EnqueueSingle(i); _pendingTriggered.Add(i); }
                        continue;
                    }
                    // 2026-12-08 blok indirme buzu (kullanıcı: "Buzlar tıpkı kasalar gibi olacak roket eritir"): özel taş buzu da vurur
                    // (önceki kural "Roket ve prizma buzu kırmayacak" kaldırıldı).
                    if (c.HasCover) hits.Add(i);
                    else if (c.Layers.Count > 0) peel.Add(i);
                }
                return peel;
            }

            private void Visible(List<int> cells)
            {
                int top = _state.DropViewTop;
                if (top > 0) cells.RemoveAll(i => _board.Y(i) < top);
            }

            /// <summary>
            /// 2026-12-08 (kullanıcı: "5 taşa bomba … Çevresindeki 5 taşı patlatacak"): blok indirme bombası görünen satırlarda kendisine en
            /// yakın <see cref="DropBombStones"/> taşı (kasa ve buz dahil) kırar. Birleşimler: <see cref="Pending.BombMix"/>.
            /// </summary>
            private void DropBombArea(Pending p, int x, int y, List<int> area)
            {
                area.Add(p.Cell);
                if (p.BombMix == 2)
                {
                    // Bomba + roket: roketin yönünde 3 sıra (satır roketiyse 3 satır, sütun roketiyse 3 sütun).
                    bool row = p.ComboKind.IsRowRocket();
                    for (int k = -1; k <= 1; k++)
                    {
                        if (row) { if (y + k >= 0 && y + k < _board.Height) Row(y + k, area); }
                        else if (x + k >= 0 && x + k < _board.Width) Column(x + k, area);
                    }
                    return;
                }
                if (p.BombMix == 3)
                {
                    var col = new List<int>();
                    ColorCells(p.Color, col);
                    Visible(col);
                    Nearest(col, x, y, DropPrismMax);
                    area.AddRange(col);
                }
                var cand = new List<int>();
                for (int i = 0; i < _board.Count; i++)
                {
                    if (i == p.Cell || i == p.ComboCell) continue;
                    var c = _board[i];
                    if (!c.Active || c.Gravel || c.Dmm != 0) continue;
                    if (c.Layers.Count > 0 || c.Crate > 0 || c.IceHitsRemaining > 0) cand.Add(i);
                }
                Visible(cand);
                Nearest(cand, x, y, p.BombMix == 1 ? DropBombStones * 3 : DropBombStones);
                area.AddRange(cand);
            }

            /// <summary>Listeyi (x, y)'ye en yakın <paramref name="n"/> hücreyle sınırlar (kuş uçuşu uzaklık, eşitlikte dizin).</summary>
            private void Nearest(List<int> cells, int x, int y, int n)
            {
                cells.Sort((u, v) =>
                {
                    int ux = _board.X(u) - x, uy = _board.Y(u) - y, vx = _board.X(v) - x, vy = _board.Y(v) - y;
                    int du = ux * ux + uy * uy, dv = vx * vx + vy * vy;
                    return du != dv ? du.CompareTo(dv) : u.CompareTo(v);
                });
                if (cells.Count > n) cells.RemoveRange(n, cells.Count - n);
            }

            /// <summary>Roket + prizma çarpışması: çarpışma satırı ve üstü/altı (3 yatay), çarpışma sütunu ve kaynağın sütunu (aynıysa yanı).</summary>
            private void DropComboLines(Pending p, out List<int> rows, out List<int> cols)
            {
                int x = _board.X(p.Cell), y = _board.Y(p.Cell);
                int ox = p.ComboCell >= 0 ? _board.X(p.ComboCell) : x;
                rows = new List<int>();
                cols = new List<int>();
                for (int r = y - 1; r <= y + 1; r++) if (r >= 0 && r < _board.Height) rows.Add(r);
                if (rows.Count < 3) { int extra = y - 1 < 0 ? y + 2 : y - 2; if (extra >= 0 && extra < _board.Height) rows.Add(extra); }
                cols.Add(x);
                int c2 = ox != x ? ox : (x + 1 < _board.Width ? x + 1 : x - 1);
                if (c2 >= 0 && c2 < _board.Width && c2 != x) cols.Add(c2);
            }

            /// <summary>Tahtada en çok bulunan, <paramref name="skip"/> dışındaki seçilebilir taş rengi; yoksa null.</summary>
            private LayerColor? MostColorExcept(LayerColor skip)
            {
                var n = new int[LayerColors.Count];
                for (int i = 0; i < _board.Count; i++)
                {
                    var c = _board[i];
                    if (c.Active && c.Layers.Count > 0 && c.IsSelectable && c.Top != skip) n[(int)c.Top]++;
                }
                int best = -1;
                for (int k = 0; k < n.Length; k++) if (n[k] > 0 && (best < 0 || n[k] > n[best])) best = k;
                return best < 0 ? (LayerColor?)null : (LayerColor)best;
            }

            /// <summary>Tahtada en çok bulunan taş rengi (eşitlikte küçük renk).</summary>
            private LayerColor MostColor()
            {
                var n = new int[LayerColors.Count];
                for (int i = 0; i < _board.Count; i++)
                {
                    var c = _board[i];
                    if (c.Active && c.Layers.Count > 0 && c.IsSelectable) n[(int)c.Top]++;
                }
                int best = 0;
                for (int k = 1; k < n.Length; k++) if (n[k] > n[best]) best = k;
                return (LayerColor)best;
            }

            private readonly List<int> _pendingTriggered = new List<int>();
            private readonly List<int> _shovelled = new List<int>();

            private void Clear(int cell)
            {
                _board[cell].Special = SpecialKind.None;
                _board[cell].SpecialColor = default;
            }

            private void Row(int y, List<int> area)
            {
                for (int x = 0; x < _board.Width; x++) area.Add(_board.Index(x, y));
            }

            private void Column(int x, List<int> area)
            {
                for (int y = 0; y < _board.Height; y++) area.Add(_board.Index(x, y));
            }

            private void ColorCells(LayerColor color, List<int> area)
            {
                for (int i = 0; i < _board.Count; i++)
                    if (_board[i].IsSelectable && _board[i].Top == color) area.Add(i);
            }

            private PeelWave ApplyWave(List<int> wave, WaveKind kind, Pending? fired)
            {
                var board = _board;
                Array.Clear(_peeled, 0, _peeled.Length);

                var pw = new PeelWave { Kind = kind, Index = _result.Waves.Count };
                if (fired.HasValue)
                {
                    var f = fired.Value;
                    pw.Fired = f.Kind;
                    pw.FiredAt = new Coord(board.X(f.Cell), board.Y(f.Cell));
                    if (f.MergedRockets) pw.MergedFrom = new Coord(board.X(f.ComboCell), board.Y(f.ComboCell));
                    if (f.DropCombo) { DropComboLines(f, out var rws, out var cls); pw.ComboRows.AddRange(rws); pw.ComboCols.AddRange(cls); }
                    else if (f.ComboCell >= 0)
                    {
                        pw.ComboWith = f.ComboKind;
                        pw.ComboAt = new Coord(board.X(f.ComboCell), board.Y(f.ComboCell));
                    }
                }
                foreach (var t in _pendingTriggered) pw.Triggered.Add(new Coord(board.X(t), board.Y(t)));
                _pendingTriggered.Clear();

                int score = 0;
                // Eşzamanlı soyulma: her hücreden tam bir katman.
                var removedByColor = new int[LayerColors.Count];
                wave.Sort();
                foreach (var i in wave)
                {
                    var cell = board[i];
                    var removed = cell.Top;
                    removedByColor[(int)removed]++;
                    _removedColor[i] = removed;
                    cell.Layers.RemoveAt(cell.Layers.Count - 1);
                    _peeled[i] = true;
                    // v12 deneme: kristal soyuldu → kayıp. 2026-11-25 su kipi (kullanıcı: "Sulu bölümde yasaklı taşlar patlatılır ise tepsi
                    // delinsin ve su boşalsın"): kayıp yok; bombalı yığın gider, tepsi o sütunun altından yarılır (sızıntı görünümde).
                    if (cell.Protected && fired.HasValue && (fired.Value.Kind.IsRocket() || fired.Value.Kind == SpecialKind.Rainbow || fired.Value.ComboKind.IsRocket() || fired.Value.ComboKind == SpecialKind.Rainbow))
                    {
                        // 2026-11-26: roket ve Altın Rulo tuzaklı bombayı imha eder (kayıp ya da kova çatlağı yok).
                        cell.Protected = false;
                        pw.Defused.Add(new Coord(board.X(i), board.Y(i)));
                    }
                    if (cell.Protected)
                    {
                        if (WaterMode(_state))
                        {
                            cell.Protected = false;
                            if (!_result.Cracks.Contains(board.X(i))) _result.Cracks.Add(board.X(i));
                        }
                        else _state.ProtectedBroken = true;
                    }
                    if (_state.Bucket != null) { if (BucketTake(_state, _result, removed)) pw.BucketCells.Add(pw.Cells.Count); }
                    else AddGoal(_state, removed);
                    score += Scoring.Layer(pw.Index);
                    // Dip yıldızı: hücre bu soyulmayla boşaldıysa bir kez.
                    bool star = cell.Layers.Count == 0 && cell.HasBottomStar;
                    if (star)
                    {
                        cell.HasBottomStar = false;
                        AddStar(_state);
                        score += Scoring.BottomStar;
                    }
                    // Su kipi (2026-11-25): hücre dibine kadar boşaldıysa dipteki su bir kez kovaya akar.
                    int water = cell.Layers.Count == 0 ? cell.Water : 0;
                    if (water > 0)
                    {
                        cell.Water = 0;
                        AddWater(_state, water);
                        score += Scoring.Water * water;
                    }
                    pw.Cells.Add(new CellPeel(board.X(i), board.Y(i), removed, cell.Layers.Count,
                        cell.Layers.Count > 0 ? cell.Top : default, star, water));
                }

                // Örtü etkileri (Bölüm 7; Premium-v2 §9 adım 5–6; v5 doğrudan vuruş). Dalga öncesi örtü durumundan
                // bütün etkiler önce toplanır, sonra birlikte uygulanır.
                // Ataş ve buz: kenar komşusu soyulduysa ya da doğrudan vurulduysa dalga başına tek hasar.
                // Renk kilidi: dalgada kaldırılan kendi rengindeki katman kadar (+ doğrudan vuruş 1); sıfırda durur.
                // Zarf: kenar komşusundan mühür renginde katman kalktıysa ya da doğrudan vurulduysa açılır.
                var clipHits = new List<int>();
                var iceHits = new List<int>();
                var lockHits = new List<int>();
                var envelopes = new List<int>();
                var crateHits = new List<int>();
                for (int i = 0; i < board.Count; i++)
                {
                    var c = board[i];
                    bool d = _direct[i];
                    if (d) pw.DirectHits.Add(new Coord(board.X(i), board.Y(i)));
                    // 2026-12-06 kasa: yanında patlama (her dalga) ya da doğrudan vuruş (roket) dalga başına bir vuruş.
                    // 2026-12-08 buzlu kasa (kullanıcı: "Buzlu kasalarda yap önce buz erir sonra kasa kırılır 2 vuruş yani"): vuruş önce buzu eritir.
                    if (c.Crate > 0 && c.Dmm == 0 && (d || NextToPeeled(board, i, _peeled))) { if (c.IceHitsRemaining > 0) iceHits.Add(i); else crateHits.Add(i); continue; }
                    if (c.ClipHitsRemaining > 0 && (d || NextToPeeled(board, i, _peeled))) clipHits.Add(i);
                    else if (c.IceHitsRemaining > 0 && (d || NextToPeeled(board, i, _peeled))) iceHits.Add(i); // 2026-12-08 blok indirmede de kasa gibi: doğrudan vuruş ya da bitişik kırılış (roket dalgası dahil)
                    else if (c.LockRemaining > 0 && (d || removedByColor[(int)c.LockColor] > 0)) lockHits.Add(i);
                    else if (c.HasEnvelope && (d || NextToPeeledColor(board, i, _peeled, _removedColor, c.EnvelopeColor))) envelopes.Add(i);
                }
                // Konsept pilotu "Yayılan Yosun": kenar komşusu soyulan ya da doğrudan vurulan yosun temizlenir.
                for (int i = 0; i < board.Count; i++)
                {
                    if (!board[i].Moss || !(_direct[i] || NextToPeeled(board, i, _peeled))) continue;
                    board[i].Moss = false;
                    score += Scoring.CoverHit;
                    pw.MossCleared.Add(new Coord(board.X(i), board.Y(i)));
                }
                foreach (var i in _shovelled)
                {
                    board[i].Gravel = false;
                    score += Scoring.CoverHit;
                    pw.GravelCleared.Add(new Coord(board.X(i), board.Y(i)));
                }
                _shovelled.Clear();
                foreach (var i in envelopes)
                {
                    board[i].HasEnvelope = false;
                    AddEnvelope(_state);
                    score += Scoring.Envelope;
                    pw.EnvelopeOpens.Add(new Coord(board.X(i), board.Y(i)));
                }
                foreach (var i in crateHits)
                {
                    board[i].Crate--;
                    score += Scoring.CoverHit;
                    pw.CrateHits.Add(new ClipHit(board.X(i), board.Y(i), board[i].Crate));
                }
                foreach (var i in clipHits)
                {
                    board[i].ClipHitsRemaining--;
                    score += Scoring.CoverHit;
                    pw.ClipHits.Add(new ClipHit(board.X(i), board.Y(i), board[i].ClipHitsRemaining));
                }
                if (_state.DropMode && kind == WaveKind.Tap && iceHits.Count > 0) DropIceChain(board, iceHits); // zincir yalnız dokunuş kırılışında; roket yalnız bitişiği çözer
                foreach (var i in iceHits)
                {
                    board[i].IceHitsRemaining--;
                    score += Scoring.CoverHit;
                    pw.IceHits.Add(new ClipHit(board.X(i), board.Y(i), board[i].IceHitsRemaining));
                }
                foreach (var i in lockHits)
                {
                    var c = board[i];
                    int amount = Math.Min(c.LockRemaining, removedByColor[(int)c.LockColor] + (_direct[i] ? 1 : 0));
                    c.LockRemaining -= amount;
                    score += Scoring.CoverHit;
                    pw.LockHits.Add(new LockHit(board.X(i), board.Y(i), c.LockColor, amount, c.LockRemaining));
                }
                // M09 sünger: kenar komşularından kalkan renkler gereken yuvaları doldurur (renk başına bir yuva,
                // dalgalar arası kalıcı); doğrudan vuruş eksik ilk yuvayı doldurur. Hepsi dolunca açılır, bir sünger toplanır.
                for (int i = 0; i < board.Count; i++)
                {
                    var c = board[i];
                    if (c.SpongeNeed == 0) continue;
                    int missing = c.SpongeNeed & ~c.SpongeHave;
                    int gain = NeighbourColors(board, i, _peeled, _removedColor) & missing;
                    if (gain == 0 && _direct[i]) gain = missing & -missing;
                    if (gain == 0) continue;
                    c.SpongeHave |= gain;
                    score += Scoring.CoverHit;
                    pw.SpongeHits.Add(new SpongeHit(board.X(i), board.Y(i), c.SpongeHave, c.SpongeNeed));
                    if (c.SpongeHave == c.SpongeNeed)
                    {
                        c.SpongeNeed = 0;
                        c.SpongeHave = 0;
                        AddToken(_state, GoalType.CollectSponges);
                        score += Scoring.Envelope;
                        pw.SpongeOpens.Add(new Coord(board.X(i), board.Y(i)));
                    }
                }

                // M10 bağlı ataş: grubun herhangi bir üyesine komşu soyulma (ya da doğrudan vuruş) gruba dalgada TEK hasar.
                var linkIds = new SortedSet<int>();
                for (int i = 0; i < board.Count; i++)
                {
                    var c = board[i];
                    if (c.LinkHits > 0 && (_direct[i] || NextToPeeled(board, i, _peeled))) linkIds.Add(c.LinkId);
                }
                foreach (var id in linkIds)
                {
                    score += Scoring.CoverHit;
                    for (int i = 0; i < board.Count; i++)
                    {
                        var c = board[i];
                        if (c.LinkId != id || c.LinkHits <= 0) continue;
                        c.LinkHits--;
                        pw.LinkHits.Add(new ClipHit(board.X(i), board.Y(i), c.LinkHits));
                    }
                }

                // M11 düğme: dibinde düğme olan yığın bu dalgada boşaldıysa basılır, bağlı geçit bir kez etkinleşir.
                foreach (var i in wave)
                {
                    var c = board[i];
                    if (c.ButtonGate <= 0 || c.Layers.Count > 0) continue;
                    int gate = c.ButtonGate;
                    c.ButtonGate = 0;
                    pw.ButtonPresses.Add(new Coord(board.X(i), board.Y(i)));
                    OpenGate(gate, pw);
                    score += Scoring.Envelope;
                }

                // v14 (kullanıcı 2026-11-16: zincir tamamen kaldırılsın): vr1 P3 zincir mührü de kalktı (otomatik dalga yok);
                // eski veri doğrulayıcıda reddedilir.

                // vr1 P3 aşamalı hedef: etkin aşama dalga sonunda tamamlandıysa sonrakine geçilir (fazla aktarılmaz).
                if (_state.ActiveStage < _state.StageCount - 1)
                {
                    bool done = true;
                    foreach (var g in _state.Goals) if (g.Stage == _state.ActiveStage && !g.IsComplete) { done = false; break; }
                    if (done) { _state.ActiveStage++; pw.StageAdvanced = true; }
                }
                pw.StageAfter = _state.ActiveStage;

                _state.Score += score;
                pw.Score = score;
                pw.GoalProgressAfter = new int[_state.Goals.Count];
                for (int g = 0; g < _state.Goals.Count; g++) pw.GoalProgressAfter[g] = _state.Goals[g].Progress;
                _result.Waves.Add(pw);
                return pw;
            }

            /// <summary>Geçidi açar (düğme): bekleyen hücreler katmanlarıyla etkinleşir.</summary>
            private void OpenGate(int gate, PeelWave pw)
            {
                if (gate <= 0) return;
                var board = _state.Board;
                for (int j = 0; j < board.Count; j++)
                {
                    var g = board[j];
                    if (g.GateId != gate || g.Active) continue;
                    g.Active = true;
                    g.Layers.AddRange(g.GateLayers);
                    g.GateLayers.Clear();
                    g.GateId = 0;
                    pw.GateOpens.Add(new Coord(board.X(j), board.Y(j)));
                }
            }

            /// <summary>
            /// v5 §2: dokunulan grupta 5–7 → roket (geniş grup satır, değilse sütun), 8+ → Altın Rulo.
            /// v6: özel taş tahtaya değil tepsiye girer (tepsi doluysa yalnızca puan).
            /// </summary>
            /// <summary><see cref="LevelState.RowRocketsOnly"/>: dikey roket yatay olur.</summary>
            private SpecialKind Horizontal(SpecialKind k) => !_state.RowRocketsOnly ? k
                : k == SpecialKind.RocketColumn ? SpecialKind.RocketRow : k == SpecialKind.RocketColumn2 ? SpecialKind.RocketRow2 : k;

            private void Create(List<int> group, int tapped, PeelWave pw)
            {
                if (_state.DropLineMatch)
                {
                    // 2026-12-06 (kullanıcı: önerim "4'lü sıra roket, 5'li sıra prizma"; "roket ve prizma oluştuğu noktada hücrede dursun"):
                    // düz 4'lü sıra yatay roket, 5+ sıra prizma; tepsiye gitmez, kaydırılan taşın hücresinde durur (taşsız, düşmez).
                    if (!_state.SpecialsEnabled || group == null) return;
                    // 2026-12-06 (kullanıcı: "Farklı renklerde 3'lü L olunca da prizma veriyor. Tek renk L oluşturduğunda vermeli"): kaydırmada
                    // iki ayrı rengin sırası birlikte gelir; sıra ve L yalnız kaydırılan taşın rengindeki hücrelerle ölçülür.
                    // Her renk ayrı ölçülür; en güçlü özel taş (prizma > roket) o rengin hücresinde doğar (kaydırılan taşınki önce).
                    int bestRank = 0, bestAt = -1;
                    List<int> bestGroup = null;
                    var tones = new List<LayerColor>();
                    tones.Add(_removedColor[tapped]);
                    foreach (int gi in group) if (_peeled[gi] && !tones.Contains(_removedColor[gi])) tones.Add(_removedColor[gi]);
                    var same = new List<int>(group.Count);
                    foreach (var tone in tones)
                    {
                        same.Clear();
                        foreach (int gi in group) if (_peeled[gi] && _removedColor[gi] == tone) same.Add(gi);
                        if (same.Count < 4) continue;
                        int run = LineMatch.LongestRun(_board, same);
                        // 3+3 L/T kesişen (aynı renk) sıralar da prizma.
                        bool cross = LineMatch.Crossing(_board, same);
                        // 2026-12-08 (kullanıcı: "4 taşa roket, 5 taşa bomba, 6 taşa prizma"): 4'lü sıra roket, 5'li sıra ya da L/T bomba,
                        // 6+ sıra ya da 6+ taşlı L/T prizma.
                        // 2026-12-08 (kullanıcı: "4 lü küptede roket oluşurken"): 2x2 kare de roket.
                        int rank = run >= 6 || (cross && same.Count >= 6) ? 3 : run >= 5 || cross ? 2 : run >= 4 || LineMatch.Square(_board, same) ? 1 : 0;
                        if (rank <= bestRank) continue;
                        bestRank = rank;
                        bestGroup = new List<int>(same); // same her renkte yeniden doldurulur
                        if (same.Contains(tapped)) bestAt = tapped;
                        else
                        {
                            int tx = _board.X(tapped), ty = _board.Y(tapped), bd = int.MaxValue;
                            foreach (int gi in same)
                            {
                                int dd = Math.Abs(_board.X(gi) - tx) + Math.Abs(_board.Y(gi) - ty);
                                if (dd < bd) { bd = dd; bestAt = gi; }
                            }
                        }
                    }
                    if (bestRank == 0 || bestAt < 0) return;
                    tapped = bestAt;
                    var dk = bestRank == 3 ? SpecialKind.Rainbow : bestRank == 2 ? SpecialKind.Bomb : SpecialKind.RocketRow;
                    // 2026-12-13 prototip (ChatGPT kuralları): 4'lü dikey sıra dikey roket.
                    if (dk == SpecialKind.RocketRow && _state.DmmRules && bestGroup != null && LineMatch.LongestRun(_board, bestGroup) >= 4 && LineMatch.LongestIsVertical(_board, bestGroup)) dk = SpecialKind.RocketColumn;
                    var dc = _board[tapped];
                    if (dc.Layers.Count > 0 || dc.HasSpecial) return;
                    dc.Special = dk;
                    dc.SpecialColor = _removedColor[tapped];
                    int pts = dk == SpecialKind.Rainbow ? Scoring.RainbowCreated : dk == SpecialKind.Bomb ? Scoring.RocketCreated * 2 : Scoring.RocketCreated;
                    _state.Score += pts;
                    pw.Score += pts;
                    _result.SpecialCreated = dk;
                    _result.SpecialCreatedAt = new Coord(_board.X(tapped), _board.Y(tapped));
                    _result.SpecialCreatedColor = dc.SpecialColor;
                    return;
                }
                if (_state.MatchTopLines)
                {
                    if (!_state.SpecialsEnabled || group.Count < 4) return;
                    bool row = WideGroup(group);
                    var power = Horizontal(group.Count >= 6 ? SpecialKind.Rainbow : group.Count == 5
                        ? (row ? SpecialKind.RocketRow2 : SpecialKind.RocketColumn2)
                        : (row ? SpecialKind.RocketRow : SpecialKind.RocketColumn));
                    var cell = _board[tapped];
                    cell.Special = power;
                    cell.SpecialColor = _removedColor[tapped];
                    _result.SpecialCreated = power;
                    _result.SpecialCreatedAt = new Coord(_board.X(tapped), _board.Y(tapped));
                    _result.SpecialCreatedColor = cell.SpecialColor;
                    return;
                }
                if (group == null || group.Count < ShovelGroupSize) return;
                SpecialKind kind;
                bool gravel = HasGravel(_board);
                if (gravel && (group.Count < RocketGroupSize || !_state.SpecialsEnabled))
                {
                    kind = SpecialKind.Shovel;
                    _state.Score += Scoring.ShovelCreated;
                    pw.Score += Scoring.ShovelCreated;
                }
                else if (group.Count < RocketGroupSize || !_state.SpecialsEnabled) return;
                else if (group.Count >= DoubleRocketGroupSize && group.Count < RainbowGroupSize)
                {
                    kind = WideGroup(group) ? SpecialKind.RocketRow2 : SpecialKind.RocketColumn2;
                    _state.Score += Scoring.RocketCreated * 2;
                    pw.Score += Scoring.RocketCreated * 2;
                }
                else if (group.Count >= RainbowGroupSize)
                {
                    kind = SpecialKind.Rainbow;
                    _state.Score += Scoring.RainbowCreated;
                    pw.Score += Scoring.RainbowCreated;
                }
                else
                {
                    kind = WideGroup(group) ? SpecialKind.RocketRow : SpecialKind.RocketColumn;
                    _state.Score += Scoring.RocketCreated;
                    pw.Score += Scoring.RocketCreated;
                }
                kind = Horizontal(kind);
                _result.SpecialCreated = kind;
                _result.SpecialCreatedAt = new Coord(_board.X(tapped), _board.Y(tapped));
                _result.SpecialCreatedColor = _removedColor[tapped];
                // 2026-11-26 (kullanıcı: "Roket ve rulo yine tahtanın üst kısmında olsun"; "Tepsiden 1 hamle götürsün"): özel taş yine tepsiye; tepsi doluysa yalnız puan.
                if (TrayAccepts(_state, kind))
                {
                    _state.Tray.Add(kind);
                    _result.SpecialToTray = true;
                }
            }

            /// <summary>Grup yatayda dikeyden genişse satır roketi.</summary>
            private bool WideGroup(List<int> group)
            {
                int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
                foreach (var i in group)
                {
                    int x = _board.X(i), y = _board.Y(i);
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                }
                return maxX - minX > maxY - minY;
            }

            /// <summary>
            /// 2026-12-05 blok indirme buzu (kullanıcı: "grup buzlu alanda içe doğru uzuyorsa o grubun bütün buzu çözülür. Grubun devamı
            /// buzun içinde değilse sadece bitişikteki buzlar çözülür"): patlayan taşın rengiyle aynı renkte bitişik buzlu taştan başlayıp
            /// aynı renkli buzlu taşlarla kenardan bağlı zincirin hepsi bu dalgada bir kat kırılır.
            /// </summary>
            private void DropIceChain(BoardState board, List<int> iceHits)
            {
                var inList = new HashSet<int>(iceHits);
                var stack = new Stack<int>();
                foreach (int i in iceHits)
                {
                    var c = board[i];
                    if (c.Crate <= 0 && c.Layers.Count > 0 && NextToPeeledColor(board, i, _peeled, _removedColor, c.Top)) stack.Push(i);
                }
                var seen = new HashSet<int>();
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    if (!seen.Add(i)) continue;
                    var col = board[i].Top;
                    int x = board.X(i), y = board.Y(i);
                    for (int dir = 0; dir < 4; dir++)
                    {
                        int nx = x + (dir == 0 ? -1 : dir == 1 ? 1 : 0), ny = y + (dir == 2 ? -1 : dir == 3 ? 1 : 0);
                        if (!board.InBounds(nx, ny)) continue;
                        int j = board.Index(nx, ny);
                        var n = board[j];
                        if (n.IceHitsRemaining <= 0 || n.Crate > 0 || n.Layers.Count == 0 || n.Top != col || seen.Contains(j)) continue; // buzlu kasa zincire katılmaz
                        if (inList.Add(j)) iceHits.Add(j);
                        stack.Push(j);
                    }
                }
            }
        }

        private static bool NextToPeeled(BoardState board, int i, bool[] peeled)
        {
            int x = board.X(i), y = board.Y(i);
            return (x > 0 && peeled[i - 1]) || (x < board.Width - 1 && peeled[i + 1])
                || (y > 0 && peeled[i - board.Width]) || (y < board.Height - 1 && peeled[i + board.Width]);
        }

        private static bool NextToPeeledColor(BoardState board, int i, bool[] peeled, LayerColor[] removed, LayerColor color)
        {
            int x = board.X(i), y = board.Y(i);
            return (x > 0 && peeled[i - 1] && removed[i - 1] == color)
                || (x < board.Width - 1 && peeled[i + 1] && removed[i + 1] == color)
                || (y > 0 && peeled[i - board.Width] && removed[i - board.Width] == color)
                || (y < board.Height - 1 && peeled[i + board.Width] && removed[i + board.Width] == color);
        }

        /// <summary>Kenar komşularından bu dalgada kalkan renklerin maskesi.</summary>
        private static int NeighbourColors(BoardState board, int i, bool[] peeled, LayerColor[] removed)
        {
            int x = board.X(i), y = board.Y(i), m = 0;
            if (x > 0 && peeled[i - 1]) m |= CellState.Bit(removed[i - 1]);
            if (x < board.Width - 1 && peeled[i + 1]) m |= CellState.Bit(removed[i + 1]);
            if (y > 0 && peeled[i - board.Width]) m |= CellState.Bit(removed[i - board.Width]);
            if (y < board.Height - 1 && peeled[i + board.Width]) m |= CellState.Bit(removed[i + board.Width]);
            return m;
        }

        private static void AddToken(LevelState state, GoalType type)
        {
            foreach (var g in state.Goals)
                if (g.Type == type && g.Stage == state.ActiveStage) g.Progress++;
        }

        private static void AddEnvelope(LevelState state)
        {
            foreach (var g in state.Goals)
                if (g.Type == GoalType.CollectEnvelopes && g.Stage == state.ActiveStage) g.Progress++;
        }

        /// <summary>
        /// Tepsi yeni özel taşı alır mı. Torba bölümlerinde de normal dört yuva (kullanıcı 2026-11-23: "altın rulo ve roket yine
        /// normal düzeninde 4 tane olsun").
        /// </summary>
        public static bool TrayAccepts(LevelState state, SpecialKind kind) => state.Tray.Count < Math.Min(state.TrayLimit, LevelState.TrayCapacity);

        /// <summary>
        /// Kova kipi: taş etkin torbanın rengindeyse torbaya girer (en çok rengin kalan görevi kadar). Torba kendiliğinden gitmez
        /// (kullanıcı 2026-11-23: "Torbayı gönder demeden gitmesin otomatik gitmesin"); dolunca o rengin taşı artık girmez.
        /// </summary>
        private static bool BucketTake(LevelState state, MoveResult result, LayerColor color)
        {
            var b = state.Bucket;
            if (!b.Active || b.Color != color || b.Have >= b.Need) return false;
            b.Have++;
            return true;
        }

        /// <summary>Kova kipi: rengin teslimle kalan görevi.</summary>
        private static int BucketRemaining(LevelState state, LayerColor color)
        {
            int rem = 0;
            foreach (var g in state.Goals)
                if (g.Type == GoalType.CollectColor && g.Color == color) rem += Math.Max(0, g.Amount - g.Progress);
            return rem;
        }

        /// <summary>Kova kipi: sıradaki görevi bitmemiş rengin kovası gelir (sıra biterse görevi kalan renkler yeniden sıralanır).</summary>
        public static void NextBucket(LevelState state)
        {
            var b = state.Bucket;
            b.Have = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                while (b.Queue.Count > 0)
                {
                    var o = b.Queue[0];
                    b.Queue.RemoveAt(0);
                    int rem = BucketRemaining(state, o.Color);
                    if (rem <= 0) continue;
                    b.Active = true;
                    b.Color = o.Color;
                    b.Need = rem;
                    return;
                }
                foreach (var g in state.Goals)
                    if (g.Type == GoalType.CollectColor && !g.IsComplete) b.Queue.Add(new BucketOrder(g.Color, g.Amount - g.Progress));
            }
            b.Active = false;
            b.Need = 0;
        }

        /// <summary>Kova kipi: etkin kovayı teslim eder (renk hedefi kovadaki kadar ilerler); eksikse kalan sıranın sonuna eklenir.</summary>
        private static void Deliver(LevelState state, MoveResult result)
        {
            var b = state.Bucket;
            var send = new BucketSend { Color = b.Color, Have = b.Have, Need = b.Need, Partial = b.Have < b.Need };
            int left = b.Have;
            foreach (var g in state.Goals)
            {
                if (left <= 0) break;
                if (g.Type != GoalType.CollectColor || g.Color != b.Color || g.IsComplete) continue;
                int add = Math.Min(left, g.Amount - g.Progress);
                g.Progress += add;
                left -= add;
            }
            if (BucketRemaining(state, b.Color) > 0) b.Queue.Add(new BucketOrder(b.Color, BucketRemaining(state, b.Color))); // renk yine gelir
            b.Sent++;
            NextBucket(state);
            send.NextActive = b.Active;
            send.NextColor = b.Color;
            send.NextNeed = b.Need;
            result.BucketSends.Add(send);
        }

        private static void AddGoal(LevelState state, LayerColor color)
        {
            if (!HazardRules.Counts(state, color)) return; // Dönen Hedef: yalnız etkin renk
            foreach (var g in state.Goals)
                if (g.Type == GoalType.CollectColor && g.Color == color && g.Stage == state.ActiveStage) g.Progress++;
        }

        /// <summary>Su kipi: görevde tepsiyi doldurma var.</summary>
        public static bool WaterMode(LevelState state)
        {
            foreach (var g in state.Goals) if (g.Type == GoalType.FillWater) return true;
            return false;
        }

        private static void AddWater(LevelState state, int units)
        {
            if (state.WaterCap > 0)
            {
                // Su kovası: kova kapasitesine kadar; fazlası taşar (görev yalnız gönderimle ilerler).
                int room = Math.Max(0, state.WaterCap - state.WaterHave);
                state.WaterHave += Math.Min(room, units);
                return;
            }
            foreach (var g in state.Goals)
                if (g.Type == GoalType.FillWater && g.Stage == state.ActiveStage) g.Progress += units;
        }

        private static void AddStar(LevelState state)
        {
            foreach (var g in state.Goals)
                if (g.Type == GoalType.CollectStars && g.Stage == state.ActiveStage) g.Progress++;
        }
    }
}
