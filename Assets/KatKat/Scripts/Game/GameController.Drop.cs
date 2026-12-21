using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-04 blok indirme testi (TrialType "drop3d"; kullanıcı: "Blok indirme oyunu yapıyoruz mevcut taşlarımız ile";
    /// "testeki 31. bölümün ışığını gölgelendirme tekniğini örnek alarak bu blok indirme test bölümünü yap"; "açı dik olacak").
    /// <para>Taş fiziği (kullanıcı: "o taşlardan herhangibiri sınıra geldiğinde bitişiğindeki taşlarda o alanda kalıyor taki üst
    /// kattaki taşlar yerine oturana kadar. Tam bir fizik kuralı olmalı her taş kendinden sorumlu davranmalı"; "bloklar inerken akıcı
    /// inmiyor ... akıcı ve doğal olmalı hareketler"): inen bloğun her taşı ayrı bir serbest taştır, kendi katında kesintisiz iner ve
    /// yalnız kendi engelinde (alttaki taş, zemin) durur. Kat 2 taşı durduğu hücrede kat 1 boşsa yumuşakça kat 1'e iner ve oradan
    /// düşmeye devam eder. Oturan taş tahtaya yazılır. Patlamadan sonra desteksiz kalan taşlar da serbest taş olup yerçekimiyle düşer.</para>
    /// <para>Girdi (kullanıcı: "İnen bloğun nereye gideceğini belirleyebilelim"; "grup olmasına rağmen bastım bastım patlamadı. Bu hata
    /// asla olmamalı"): yatay sürükleme inen bloğu sütun sütun kaydırır; sürüklemesiz dokunuş bırakınca grubu patlatır (basılı tutma
    /// görünümü yok); patlama oynarken gelen dokunuş sıraya alınır ve oyun boşa çıkınca uygulanır.</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>İlk iniş hızı (sn/satır), her blokla kısalır.</summary>
        /// <remarks>2026-12-04 (kullanıcı: "Blok biraz daha yavaş insin"): önce 0,5 / 0,22. 2026-12-05 (kullanıcı: "Bloklar çok yavaş
        /// iniyor, biraz hızlandıralım"): önce 0,7 / 0,32.</remarks>
        public const float DropStartInterval = 0.5f, DropMinInterval = 0.26f, DropSpeedUp = 0.006f;

        /// <summary>
        /// Blok içinde komşu taşın aynı renk gelme olasılığı: ilk bölümde <see cref="DropSameEasy"/>, 10. bölümde
        /// <see cref="DropSameHard"/> (kullanıcı: "renklerin denk gelişini seviyeye göre zorlaştıralım").
        /// </summary>
        public const float DropSameEasy = 0.3f, DropSameHard = 0.05f;

        /// <summary>Blok indirmede roket yavaşlığı ve boyu (kullanıcı: "Daha büyük ve birazda yavaş fırlasınlar").</summary>
        public const float DropRocketSlow = 1.5f, DropRocketSize = 1.45f;
        /// <summary>2026-12-08 (kullanıcı: "roket izleri daha yoğun ve daha geniş olsun"): iz genişliği ve kıvılcım yoğunluğu çarpanı.</summary>
        public const float DropRocketTrail = 1.6f;

        private float _dropSame = -1f;

        /// <summary>
        /// Sürüklemede bir sütun kayma için gereken parmak yolu (sütun genişliği cinsinden) ve sürüklemenin başladığı yol (kullanıcı:
        /// "bloğu kaydırma çok hassas olmasın daha kontrollü sağa sola kaydırılsın"; önce 0,45'te başlar, yarım sütunda kayardı).
        /// </summary>
        public const float DropSteerStep = 1.2f, DropSteerStart = 0.6f;
        /// <summary>2026-12-06: aşağı kaydırma kilidinin eşiği ve yana gidişle kilidin açılma eşiği (sütun).</summary>
        public const float DropDownLock = 0.55f, DropSteerUnlock = 1.0f;

        /// <summary>Serbest (patlama sonrası) taşların yerçekimi (satır/sn²), en yüksek hızı (satır/sn), kat inişi (kat/sn), bloklar arası bekleme (sn).</summary>
        public const float DropGravity = 40f, DropMaxSpeed = 14f, DropLayerSpeed = 6f, DropSpawnDelay = 0.2f;

        /// <summary>İnerken üst kat taşının boyu (alttaki taş kenarından görünsün; kullanıcı: "blokun alt katındaki taşları da görelim").</summary>
        public const float DropUpperScale = 0.72f;

        private sealed class Loose
        {
            public int X, Y, K;
            public float P, L, V, Scale = 1f;
            public LayerColor C;
            public bool Piece;
            /// <summary>Sürpriz taş (GameController.DropSwap).</summary>
            public bool Mystery;
            /// <summary>2026-12-08: blokta buzlu / kasalı taş (oturduğu hücre buzlanır / kasalanır).</summary>
            public bool Ice, Crate;
            /// <summary>2026-12-08: düşen buzlu tahta taşının buz kat sayısı (0 = 1) ve buzun bölümün kendi buzu olması.</summary>
            public int IceHits;
            public bool LevelIce;
            /// <summary>Kaydırma aşamasında kapsülden inen yeni bloğun taşı (GameController.DropRefill).</summary>
            public bool Refill;
            /// <summary>2026-12-11 buzlu kafes: kafesin altına kafesin içinden inen yeni taş (kafes hücrelerinden geçer).</summary>
            public bool Cage;
            public float RowF => Y + P;
        }

        private readonly List<Loose> _loose = new List<Loose>();
        private System.Random _dropRng;
        private readonly List<LayerColor> _dropPalette = new List<LayerColor>();
        private readonly List<BoardRenderer3D.FallingStone> _dropView = new List<BoardRenderer3D.FallingStone>();
        private float _dropWait, _nextBuildT;
        private DropBlocks.Piece _dropNext;
        private int _nextBuilt;
        private int _dropCount, _pieceLeft;
        private bool _dropLost, _dropDirty, _pieceTouched;

        // 2026-12-07 (kullanıcı: "Artık oyunumuz testlerdeki blok indirme olacak"): ana bölümler de blok indirme (Resources/Drop).
        private bool Drop3DActive => _level?.TrialType == "drop3d";

        private float DropInterval => Mathf.Max(DropMinInterval, DropStartInterval - DropSpeedUp * _dropCount);

        private void DropBegin()
        {
            KatKat.View.UiStoneArt.DropStones = Drop3DActive; // arayüz taş simgeleri tahtadaki taşlarla aynı
            KatKat.View.SpecialArt.RedRow = Drop3DActive; // 2026-12-08 yatay roket kırmızı (SpecialArt.RedRow)
            _loose.Clear();
            DropIceBegin();
            _dropWait = 0f;
            _dropCount = 0;
            _dropMade = 0;
            _pieceLeft = 0;
            _dropLost = false;
            _dropAdRockets = 0;
            _dropHeld = false;
            _dropQueued = false;
            _dropFast = false;
            _dropSettled = false;
            _dropGoalsSet = false;
            _specialMoving = false;
            DropRefillBegin();
            DropHelpReset();
            _hud.DropChevronOn = true;
            if (_session != null) _session.State.DropLineMatch = DropSwapPlay && Drop3DActive;
            DropBlocks.DeferSettle = Drop3DActive;
            KatKat.View.BoosterFxConfig.RocketSlow = Drop3DActive ? DropRocketSlow : 1f;
            KatKat.View.BoosterFxConfig.RocketSize = Drop3DActive ? DropRocketSize : 1f;
            KatKat.View.BoosterFxConfig.RocketTrail = Drop3DActive ? DropRocketTrail : 1f;
            DropShow();
            _hud.SetMovesLabel(null); // 2026-12-04 (kullanıcı: "hamle sayısını geri getirelim"): sayaç patlatma hamlesini gösterir
            _hud.DropHeader = Drop3DActive && _session != null;
            if (!Drop3DActive || _session == null) { DropWaterBegin(); CageBegin(); return; }
            _session.State.TrayLimit = HudView.DropSlotCount;
            _dropChain = 0;
            DropHookBreakSound();
            DropHookCrateSound();
            if (Board3DBridge.IsOn) Board3DBridge.Instance.Renderer.PrismSpark = DropPrismSpark;
            _dropRng = new System.Random(DropSeedOverride ?? (_level != null && _level.DropSeed > 0 ? _level.DropSeed : System.Environment.TickCount));
            _dropFixed = 0; // elle tasarlanan bölümün blok sırası (GameController.BurstFlow)
            // Renkler: hedef renkleri + açılış tahtasındaki renkler.
            _dropPalette.Clear();
            foreach (var g in _session.State.Goals)
                if (g.Type == GoalType.CollectColor && !_dropPalette.Contains(g.Color)) _dropPalette.Add(g.Color);
            var b = _session.State.Board;
            for (int i = 0; i < b.Count; i++)
                foreach (var c in b[i].Layers)
                    if (!_dropPalette.Contains(c)) _dropPalette.Add(c);
            // 2026-12-04 (kullanıcı: "bazı gruplar hala patlamıyor acaba taş ile renk aynı değil mi?"): 3D'de modeli olmayan renk başka
            // rengin modeliyle çizilir (yeşil → turkuaz); aynı görünen iki renk birlikte grup olmaz. Aynı modele düşen renkten biri alınır.
            DropWaterPalette();
            var seen = new HashSet<string>();
            _dropPalette.RemoveAll(c => !seen.Add(PlatformOn ? c.ToString() : BoardRenderer3D.PrefabName(c))); // platform tahtası düz taş görseli: yeşil ayrı renk
            if (_dropPalette.Count == 0) { _dropPalette.Add(LayerColor.Coral); _dropPalette.Add(LayerColor.Purple); _dropPalette.Add(LayerColor.Blue); }
            int lv = 1;
            if (_level != null && _level.DropLevel > 0) lv = _level.DropLevel;
            else if (_level != null && _level.Id != null && _level.Id.StartsWith("drop_")) int.TryParse(_level.Id.Substring(5), out lv);
            _dropLv = lv;
            _hud.DropLevelNo = _level != null && _level.Id != null && _level.Id.StartsWith("drop_") ? lv : PlatformOn ? PlatformSlot + PlatformIndex + 1 : 0; // rozet: bölüm numarası (platform: Test listesi satırı)
            DropLimitColors(lv);
            _dropTier = DropTier(lv);
            _dropSame = Mathf.Lerp(DropSameEasy, DropSameHard, Mathf.Clamp01((lv - 1) / (_level != null && _level.DropLevel > 0 ? 99f : DropCount - 1f)));
            DropCrateBegin(lv);
            DropScrollBegin(); // kayan tahta (dropView)
            // İlk blok pencerede hazır bekler, kısa süre sonra şişerek çıkar.
            _dropNext = DropMake();
            _dropAfter = DropMake(); // 2026-12-13 Burst Flow: sıradaki 2 blok görünür
            _nextBuilt = NextTotal;
            _nextBuildT = 0f;
            _hud.SetDropNext(_dropNext.Cells, _dropNext.Colors, _nextBuilt, _dropNext.MysteryMask, _dropNext.IceMask, _dropNext.CrateMask);
            _dropWait = 0.7f;
            DropProgress(false);
            DropWaterBegin();
            DropSnakeReset();
            DropWorkerReset();
            CageBegin(); // 2026-12-11 buzlu cam kafes (GameController.DropCage)
            BurstBegin(); // 2026-12-13 Burst Flow (GameController.BurstFlow)
            PlatformDropBegin(); // 2026-12-13 platform prototipi: dizme yok, sahne (GameController.Platform)
        }

        private int NextTotal => _dropNext == null ? 0 : _dropNext.Count * DropBlocks.Layers;

        /// <summary>Tamamlanma: patlatma aşamasında temizlenen taş oranı (havadaki taşlar kalan sayılır); dizme aşamasında 0.</summary>
        // Kazanılan bölümde çubuk tam dolar, üç yıldız yanar (kutlamadaki otomatik kırılışlar sırasında da öyle kalır).
        private void DropProgress(bool animate) => _hud.SetDropProgress(_session.State.Status == GameStatus.Won ? 1f : CageOn ? CageProgress : PlatformOn ? PlatformProgress() : DropClearedNow, animate);

        private float DropClearedNow
        {
            get
            {
                var s = _session.State;
                return DropBlocks.Cleared(s.DropTotal, DropBlocks.Stones(s.Board) + _loose.Count);
            }
        }

        /// <summary>
        /// 2026-12-04 (kullanıcı: "bir sıra satır olarak en üste varırsa diğer boşluklar rasgele dolacak hızlıca"): dizme biter; her
        /// sütunun boş üst kısmı tahtanın üstünden düşen rastgele renkli taşlarla hızla dolar. Sıradaki blok kapsülden çıkar.
        /// </summary>
        private void DropFill()
        {
            var s = _session.State;
            if (s.DropFilled) return;
            s.DropFilled = true;
            _hud.DropChevronOn = false; // 2026-12-08 kullanıcı: "Blok inme bittikten sonra ok ortadan kalksın"
            _dropNext = null;
            _dropAfter = null;
            BurstShowNext();
            _hud.DropNextEmerge();
            var b = s.Board;
            // 2026-12-05 (kullanıcı: "rasgele inen taşlar mümkün olduğunca gruplar oluşturmasın"): taşların oturacağı yer bilinir
            // (sütunun boş üst kısmı; i. taş i. satıra); her taş oturacağı yerin komşularından farklı renk alır (olmazsa en az eşleşen).
            var fin = new LayerColor?[b.Width, b.Height];
            for (int x = 0; x < b.Width; x++)
                for (int y = 0; y < b.Height; y++)
                    if (b[x, y].Active && b[x, y].Layers.Count > 0) fin[x, y] = b[x, y].Layers[b[x, y].Layers.Count - 1];
            var empties = new int[b.Width];
            for (int x = 0; x < b.Width; x++)
                for (int y = 0; y < b.Height; y++) if (b[x, y].Active && b[x, y].Layers.Count == 0 && !DropBlocks.Solid(b[x, y]) && !LooseAt(x, y, 0, null)) empties[x]++;
            var pool = new List<LayerColor>();
            for (int x = 0; x < b.Width; x++)
            {
                int empty = empties[x];
                // Sütunlar biraz kademeli başlar (soldan sağa dalga).
                float lead = 0.35f * x / Mathf.Max(1, b.Width - 1);
                var cols = new LayerColor[empty];
                for (int i = empty - 1; i >= 0; i--)
                {
                    int best = int.MaxValue;
                    pool.Clear();
                    foreach (var c in _dropPalette)
                    {
                        int m = 0;
                        if (x > 0 && fin[x - 1, i] == c) m++;
                        if (x + 1 < b.Width && fin[x + 1, i] == c) m++;
                        if (i + 1 < b.Height && fin[x, i + 1] == c) m++;
                        if (i > 0 && fin[x, i - 1] == c) m++;
                        if (m < best) { best = m; pool.Clear(); }
                        if (m == best) pool.Add(c);
                    }
                    cols[i] = pool[_dropRng.Next(pool.Count)];
                    fin[x, i] = cols[i];
                }
                for (int i = 0; i < empty; i++)
                    _loose.Add(new Loose { X = x, Y = i - empty - Mathf.RoundToInt(lead * 3f), K = 0, L = 0, V = 0f, C = cols[i] });
            }
            _sound.Play(Sfx.Peel, 0, 0.6f);
            _hud.ShowToast(Loc.T("drop.pop.start"));
        }

        /// <summary>
        /// Patlatma aşamasında taşlar oturunca sonuç: hepsi temizlendiyse kazanç; hamle bittiyse ya da grup kalmadıysa (tepside özel taş
        /// yoksa) görevler tamamsa kazanç (yıldız temizlenen orana göre, en az bir), değilse kayıp. Görevsiz bölümde eski kural: ilk
        /// yıldız eşiği.
        /// </summary>
        private bool DropJudge()
        {
            var s = _session.State;
            if (!s.DropFilled || s.DropTotal <= 0 || _loose.Count > 0 || _iceFlying > 0) return true;
            float p = DropClearedNow;
            // 2026-12-05 kaydırma oyunu: hamle kalmadı ya da kaydırmayla grup kurulamıyor (tepside özel taş yoksa).
            bool stuck = s.MovesLeft <= 0 || !(DropSwapMode ? DropHasSwap(s.Board) : GroupFinder.HasValidGroup(s.Board));
            bool over = stuck && s.Tray.Count == 0;
            var cj = CageJudge(!(DropSwapMode ? DropHasSwap(s.Board) : GroupFinder.HasValidGroup(s.Board))); // buzlu kafes bölümü
            if (cj.HasValue) return cj.Value;
            // 2026-12-06: alt taraf (her sütunda en çok iki taş) kilitlendiyse kapsülden yeni blok (bkz. DropRefillTry). Kullanıcı: "Oyun
            // tıkandığında blok inmiyor" — yuvada roket varken de kaydırma kalmadıysa blok iner (roket sonra da kullanılabilir).
            // 2026-12-13 Burst Flow: kaydırma kalmadı, tepsi boş, hamle var → erken dalga, takviye ya da kurtarma bloğu.
            if (stuck && s.MovesLeft > 0 && s.Tray.Count == 0 && BurstRescue()) return true;
            if (stuck && DropRefillTry()) return true;
            // Su bölümü: görev su tahliyesi (taşların hepsi bitse de su akıp bitene kadar beklenir).
            var wj = DropWaterJudge(over, Time.deltaTime);
            if (wj.HasValue) return wj.Value;
            if (p >= 0.999f) { DropWin(); return false; }
            // 2026-12-06 (kullanıcı: "görev yerine geldiğinde bölüm bitsin otomatik patlamalara geçsin ardından sonraki bölüm"): görevler
            // (ve buz) bitince tahta tıkanmayı beklemeden bölüm kazanılır; kutlama kalan hamleleri otomatik patlatır, sonra zafer kartı.
            // Platform prototipi: bütün kasalar kırılıp parçalar yuvaya varınca silah kurulur.
            if (PlatformOn && _platCrateTotal > 0 && PlatformCratesLeft == 0)
            {
                if (_plat != null && _plat.PartsFlying) return true;
                DropWin();
                return false;
            }
            if (s.Goals.Count > 0 && DropGoalsDone && DropClearDone)
            {
                // Yılan bölümü: renk görevi bitince kazanç yerine kafes açılır, mama görevi başlar (GameController.DropSnake).
                if (DropSnakeKind > 0) { DropSnakeBegin(); return false; }
                if (DropWorkerKind > 0) { DropWorkerBegin(); return false; } // işçi bölümü: kafes açılır, kasa itme başlar
                DropWin();
                return false;
            }
            if (!over) return true;
            // 2026-12-05 (kullanıcı: "tüm buzu çözmek zorunlu olacak").
            bool ok = (s.Goals.Count > 0 ? DropGoalsDone : DropBlocks.StarsFor(p) >= 1) && DropClearDone;
            if (ok) DropWin(); else DropLose();
            return false;
        }

        private bool DropGoalsDone
        {
            get
            {
                foreach (var g in _session.State.Goals) if (!g.IsComplete) return false;
                return true;
            }
        }

        /// <summary>Bekleme penceresinde sıradaki blok taş taş üretilir (alt kat, sonra üst kat); blok inişi bitmeden tamamlanır.</summary>
        private void DropBuildTick(float dt)
        {
            if (_dropNext == null || _nextBuilt >= NextTotal) return;
            float est = _session.State.Board.Height * DropInterval * 0.5f;
            float step = Mathf.Clamp(est / (NextTotal + 1), 0.1f, 0.4f);
            _nextBuildT += dt * (_loose.Count == 0 || _dropFast ? 4f : 1f);
            int built = Mathf.Min(NextTotal, Mathf.FloorToInt(_nextBuildT / step));
            if (built == _nextBuilt) return;
            _nextBuilt = built;
            _hud.SetDropNext(_dropNext.Cells, _dropNext.Colors, _nextBuilt, _dropNext.MysteryMask, _dropNext.IceMask, _dropNext.CrateMask);
        }

        /// <summary>Testler ve yakalama: sabit tohum (null: zamana göre).</summary>
        public static int? DropSeedOverride;

        private void DropTick(float dt)
        {
            CageTick(dt);
            if (!Drop3DActive || _session == null || _dropLost) return;
            var s = _session.State;
            if (s.Status == GameStatus.Won) { DropWaterSettleTick(Mathf.Min(dt, 0.05f)); return; } // kutlamada kalan akış dibe çöker
            if (s.Status != GameStatus.Idle) return;
            if (_hud.PanelOpen || _menu.IsOpen || _hud.RuleCardOpen || _celebrating || PlatformHold) return;
            DropHelpTick(dt);
            DropScrollTick(dt);
            DropClearHud(); // 2026-12-08 görev şeridinde buz ve kasa sayısı
            // Yılan aşaması: taşlar donuk; yalnız yılan ilerler.
            if (_snakeOn || _snakeWon) { if (CurrentPhase == Phase.Idle) DropSnakeTick(dt); return; }
            if (_workOn || _workWon) { if (CurrentPhase == Phase.Idle) DropWorkerTick(dt); return; }
            // Patlama oynarken de taşlar iner (akış durmaz); tahtaya oturma ve yeni blok patlama bitince.
            if (CurrentPhase == Phase.Animating) { DropSim(Mathf.Min(dt, 0.05f), false); DropShow(); return; }
            if (CurrentPhase != Phase.Idle) return;
            if (!DropSim(Mathf.Min(dt, 0.05f))) return;
            DropShow();
            if (DropScrollBusy) return; // pencere dibe dönerken kırılış beklenir
            if (CageTopUp()) return; // kafes bölümü: boşalan hücrelere yeni taşlar (kafesin altına kafesin içinden)
            if (DropAutoPop()) return;
            if (BurstTick(Mathf.Min(dt, 0.05f))) return; // takviye dalgası / kurtarma bloğu
            DropJudge();
        }


        /// <summary>Fizik adımı: blok doğumu, serbest taşların inişi, oturma; kayıp/kazançta false.</summary>
        private bool DropSim(float dt, bool canLand = true)
        {
            var s = _session.State;
            if (_cratePicking) return true; // kasa dizilimi seçilene dek bloklar inmez
            DropSnowTick(dt);
            DropWaterTick(dt);
            DropWaterFlushTick(dt);
            DropBuildTick(dt);
            if (_loose.Count == 0 && canLand)
            {
                if (_dropWait > 0f) { _dropWait -= dt; return true; }
                if (_nextBuilt < NextTotal) return true;
                if (s.DropFilled)
                {
                    // Dolum bitti: patlatma aşaması başlar (taş sayısı yüzdenin tabanı).
                    if (s.DropTotal <= 0) { DropSnowEnd(); DropCratesUnfix(s.Board); s.DropTotal = Mathf.Max(1, DropBlocks.Stones(s.Board)); DropProgress(false); }
                }
                else if (!DropSpawn()) DropFill(); // blok sığmıyor: tahta dolu sayılır
            }
            // Alttan üste: alttaki taş önce ilerler, üstündeki yer açılınca kesintisiz izler.
            _loose.Sort((a, b) => b.RowF != a.RowF ? b.RowF.CompareTo(a.RowF) : a.K.CompareTo(b.K));
            float pieceSpeed = _dropFast ? DropFastSpeed : 1f / DropInterval;
            for (int i = 0; i < _loose.Count; i++)
            {
                var o = _loose[i];
                if (o.L > o.K + 1e-4f) { o.L = Mathf.Max(o.K, o.L - DropLayerSpeed * dt); continue; }
                o.L = o.K;
                o.V = o.Piece ? pieceSpeed : Mathf.Min(DropMaxSpeed, o.V + DropGravity * dt);
                // Hedef: hız kadar ileri; tahta engelinin üstündeki satırda ve aynı sütun/kattaki öndeki taşın bir satır arkasında
                // durur (öndeki taşı boşluk bırakmadan kesintisiz izler).
                float target = o.RowF + o.V * dt;
                int rest = o.Y;
                while (rest + 1 <= Mathf.CeilToInt(target) + 1)
                {
                    if (BoardFree(o.X, rest + 1, o.K) || o.Cage && CageCell(o.X, rest + 1)) { rest++; continue; }
                    // 2026-12-07 (kullanıcı: "Kasanın içinden geçer"): ortadaki sabit kasanın içinden geçip altındaki boş hücreye iner.
                    int exit = o.K == 0 && o.Piece ? FixedCrateExit(o.X, rest + 1) : -1; // yalnız inen blok geçer
                    if (exit > 0 && BoardFree(o.X, exit, 0)) { rest = exit; continue; }
                    break;
                }
                target = Mathf.Min(target, rest, LooseLimit(o));
                if (target <= o.RowF + 1e-5f)
                {
                    if (o.P > 0f || o.Y != rest || !canLand) { if (!o.Piece) o.V = 0f; continue; } // öndeki serbest taşı bekler
                    if (o.K == 1 && !DropBlocks.Occupied(s.Board, o.X, o.Y, 0))
                    {
                        if (!LooseAt(o.X, o.Y, 0, o)) o.K = 0; // kat 2 desteksiz: kat 1'e iner, oradan düşmeye devam eder
                        continue;
                    }
                    if (s.Board.InBounds(o.X, o.Y) && !s.Board[o.X, o.Y].Active) { _loose.RemoveAt(i); i--; continue; } // kafesin içinde kalmaz
                    Land(o);
                    i--;
                    continue;
                }
                o.Y = Mathf.FloorToInt(target + 1e-4f);
                o.P = Mathf.Max(0f, target - o.Y);
            }
            for (int i = 0; i < _loose.Count; i++)
            {
                var o = _loose[i];
                float want = o.K == 1 && o.L >= 0.999f && OverLowerLoose(o) ? DropUpperScale : 1f;
                o.Scale = Mathf.MoveTowards(o.Scale, want, 3f * dt);
            }
            if (_dropDirty)
            {
                _dropDirty = false;
                _board.Sync(s);
                if (!_pieceTouched) _sound.Play(Sfx.Peel, 0, 0.45f);
                _pieceTouched = false;
                Haptics.Light();
            }
            return true;
        }

        private bool DropSpawn()
        {
            var s = _session.State;
            var p = _dropNext ?? DropMake();
            if (!DropBlocks.PlaceCentered(s.Board, p, DropTopRow)) { if (DropScrollMakeRoom()) { _dropWait = 0.15f; return true; } return false; }
            // Bekleyen blok pencereden şişerek çıkar; yerine yenisi üretilmeye başlar.
            _hud.DropNextEmerge();
            // 2026-12-06 (kullanıcı: "blok çıkma sesi olmasın"): blok pencereden çıkarken ses yok (yalnız yerine oturunca).
            _dropNext = _dropAfter ?? DropMake();
            _dropAfter = DropMake();
            _nextBuilt = 0;
            _nextBuildT = 0f;
            if (_dropNext != null) _hud.SetDropNext(_dropNext.Cells, _dropNext.Colors, 0, _dropNext.MysteryMask, _dropNext.IceMask, _dropNext.CrateMask);
            BurstShowNext();
            float v = 1f / DropInterval;
            for (int k = 0; k < DropBlocks.Layers; k++)
                for (int i = 0; i < p.Count; i++)
                    _loose.Add(new Loose { X = p.Column + p.Dx(i), Y = DropTopRow + p.Dy(i), K = k, L = k, V = v, C = p.Colors[k][i], Piece = true, Mystery = p.IsMystery(i), Ice = p.IsIce(i), Crate = p.IsCrate(i) });
            _pieceLeft = p.Count * DropBlocks.Layers;
            if (_dropCount == 0) BurstTip("place");
            _dropCount++;
            _dropFast = false;
            return true;
        }

        /// <summary>2026-12-07 (kullanıcı: "bu sadece blok inişi için geçerli. Tüm taşlar yerleştiğinde normal kasa gibi ... altlarında hücre
        /// boşalırsa alta konumlanacak"): dolum bitince ortadaki kasalar normal kasaya döner (üstünde taş durur, altı boşalınca iner).</summary>
        private static void DropCratesUnfix(BoardState b)
        {
            for (int i = 0; i < b.Count; i++) b[i].CrateFixed = false;
        }

        /// <summary>(x,y)'den başlayan sabit kasa dizisinin altındaki ilk satır; (x,y) sabit kasa değilse -1.</summary>
        private int FixedCrateExit(int x, int y)
        {
            var b = _session.State.Board;
            if (!b.InBounds(x, y) || b[x, y].Crate <= 0 || !b[x, y].CrateFixed) return -1;
            while (b.InBounds(x, y) && b[x, y].Crate > 0 && b[x, y].CrateFixed) y++;
            return b.InBounds(x, y) ? y : -1;
        }

        /// <summary>(x,y) hücresinin k. katı tahtada boş mu (sınır içi, etkin, dolu değil).</summary>
        private bool BoardFree(int x, int y, int k)
        {
            var b = _session.State.Board;
            if (y < 0) return x >= 0 && x < b.Width; // tahtanın üstü (dolum taşları buradan düşer)
            return b.InBounds(x, y) && b[x, y].Active && !DropBlocks.Occupied(b, x, y, k);
        }

        /// <summary>Aynı sütun ve kattaki öndeki (aşağıdaki) serbest taşın bir satır gerisi; yoksa sınırsız.</summary>
        private float LooseLimit(Loose o)
        {
            float lim = float.MaxValue;
            foreach (var q in _loose)
            {
                if (q == o || q.X != o.X || q.RowF <= o.RowF + 1e-4f) continue;
                bool layer = q.K == o.K || (o.K == 1 && q.L > q.K + 1e-4f);
                if (layer) lim = Mathf.Min(lim, q.RowF - 1f);
            }
            return lim;
        }

        /// <summary>(x,y) hücresinin k. katında başka serbest taş var mı (inen taş iki satırı, kat inişindeki taş iki katı tutar).</summary>
        private bool LooseAt(int x, int y, int k, Loose except, bool skipPiece = false)
        {
            foreach (var q in _loose)
            {
                if (q == except || q.X != x || (skipPiece && q.Piece)) continue;
                bool layer = q.K == k || (q.L > q.K + 1e-4f && k == 1);
                if (layer && (q.Y == y || (q.P > 0f && q.Y + 1 == y))) return true;
            }
            return false;
        }

        private bool OverLowerLoose(Loose o)
        {
            foreach (var q in _loose)
                if (q != o && q.K == 0 && q.X == o.X && Mathf.Abs(q.RowF - o.RowF) < 0.6f) return true;
            return false;
        }

        private void Land(Loose o)
        {
            var s = _session.State;
            if (o.Y < 0) { _loose.Remove(o); return; } // sütun dolu: tahtanın üstünde kalan taş atılır
            var ls = s.Board[o.X, o.Y].Layers;
            if (ls.Count < DropBlocks.Layers)
            {
                ls.Add(o.C); s.Board[o.X, o.Y].Mystery = o.Mystery;
                // 2026-12-08: buzlu/kasalı taş oturduğu yerde donar (düşmez, kendiliğinden gruba girmez).
                if (o.Ice) { var ic = s.Board[o.X, o.Y]; ic.IceHitsRemaining = Mathf.Max(1, o.IceHits); ic.BlockIce = !o.LevelIce; DropIceShow(); }
                if (o.Crate) { s.Board[o.X, o.Y].Crate = 1; s.Board[o.X, o.Y].CrateKind = 0; _board.Sync(s); }
            }
            _loose.Remove(o);
            _dropDirty = true;
            DropSnowLanded(o.X, o.Y);
            if (!o.Piece) return;
            BurstLanded(o.X, o.Y);
            _pieceTouched = true; // bloğun taşları otururken jöle sesi çalmaz; blok bütünüyle oturunca tuğla sesi
            if (--_pieceLeft > 0) return;
            HeartOnMove(); // 2026-12-07: oyuncunun yönlendirdiği ilk blok oturunca deneme başlamış sayılır (bırakılırsa can gider)
            // 2026-12-06 (kullanıcı: "Blokların yerine oturmasında kullanacağımız ses … sanki bir tuğla yerine oturmuş gibi").
            if (!_sound.PlayV18("block-land")) _sound.Play(Sfx.Peel, 0, 0.45f);
            // Blok tamamen oturdu: bir taş en üst sıraya vardıysa dizme biter, boşluklar dolar.
            _dropWait = DropSpawnDelay;
            DropIceCheck();
            if (!s.DropFilled) BurstPlaced(); // yerleşim ustalığı
            for (int x = 0; x < s.Board.Width; x++)
                if (s.Board[x, 0].Layers.Count > 0) { DropFill(); break; }
        }

        /// <summary>Patlamadan sonra: desteksiz kalan tahta taşları (alttan üste) serbest taş olur ve yerçekimiyle düşer.</summary>
        private void DropLoosen()
        {
            if (!Drop3DActive || _session == null) return;
            var b = _session.State.Board;
            var br = Board3DBridge.IsOn ? Board3DBridge.Instance : null;
            bool any = false;
            for (int y = b.Height - 2; y >= 0; y--)
                for (int x = 0; x < b.Width; x++)
                {
                    var ls = b[x, y].Layers;
                    if (DropCrateFall(b, br, x, y)) { any = true; continue; }
                    if (ls.Count == 0 && DropSpecialFall(b, br, x, y)) { any = true; continue; }
                    if (!b[x, y].Active || ls.Count == 0 || !b.InBounds(x, y + 1) || !b[x, y + 1].Active) continue;
                    if (b[x, y].Crate > 0) continue; // kasa yerinde kalır
                    int from = DropBlocks.Occupied(b, x, y + 1, 0) ? (DropBlocks.Occupied(b, x, y + 1, 1) ? ls.Count : 1) : 0;
                    if (from >= ls.Count) continue;
                    // 2026-12-08 (kullanıcı: "Buzlu taşların altı boşalırsa aşağıya doğru konumlansınlar"): buzlu taş buzuyla birlikte
                    // iner (yığın bölünmez); oturduğu hücre yeniden buzlanır.
                    int iceN = b[x, y].IceHitsRemaining;
                    if (iceN > 0 && from > 0) continue;
                    bool lvIce = iceN > 0 && !b[x, y].BlockIce;
                    for (int k = from; k < ls.Count; k++)
                        _loose.Add(new Loose { X = x, Y = y, K = k, L = k, V = 0f, C = ls[k], Mystery = b[x, y].Mystery, Ice = iceN > 0, IceHits = iceN, LevelIce = lvIce });
                    if (iceN > 0) { b[x, y].IceHitsRemaining = 0; b[x, y].BlockIce = false; DropIceShow(); }
                    b[x, y].Mystery = false;
                    ls.RemoveRange(from, ls.Count - from);
                    br?.QuietCell(x, y);
                    any = true;
                }
            if (any) DropShow();
            if (_session.State.DropFilled) DropProgress(true); // patlatma aşaması: temizlenen yüzde
        }

        /// <summary>
        /// 2026-12-06 (kullanıcı: "prizma oluştuğu yerde altı boş olsa bile aşağı inmiyor. aşağıya doğru konumlansın"): taşsız hücrede
        /// duran özel taş, altı boşsa sütunda inebileceği en alt hücreye (altına düşmekte olan taşlar hesaba katılarak) kayar.
        /// </summary>
        private bool DropSpecialFall(BoardState b, Board3DBridge br, int x, int y)
        {
            var c = b[x, y];
            if (!c.Active || !c.HasSpecial || c.Crate > 0 || c.IceHitsRemaining > 0) return false;
            int ty = y;
            while (b.InBounds(x, ty + 1) && b[x, ty + 1].Active && !DropBlocks.Occupied(b, x, ty + 1, 0)) ty++;
            if (ty == y) return false;
            // Altında hâlâ düşen taş varsa beklenir (taşların içinden geçmesin); taşlar oturunca DropSpecialsSettle indirir.
            foreach (var l in _loose) if (l.X == x && l.Y >= y) return false;
            var t = b[x, ty];
            t.Special = c.Special; t.SpecialColor = c.SpecialColor;
            c.Special = SpecialKind.None;
            br?.Renderer?.ShiftSpecial(b.Index(x, y), b.Index(x, ty), 0.08f + 0.06f * (ty - y));
            return true;
        }

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Kasaların altı boşaldığında kasalar aşağıya doğru konumlansın"): altı boş kasa (içindeki taşla) sütunda
        /// inebileceği en alt hücreye kayar; altına düşmekte olan taş varsa bekler. Yılan bölümünün sabit engelleri inmez.
        /// </summary>
        private bool DropCrateFall(BoardState b, Board3DBridge br, int x, int y)
        {
            var c = b[x, y];
            if (!c.Active || c.Crate <= 0 || c.CrateFixed || c.IceHitsRemaining > 0 || DropPhase2) return false;
            int ty = y;
            while (b.InBounds(x, ty + 1) && b[x, ty + 1].Active && !DropBlocks.Occupied(b, x, ty + 1, 0) && !b[x, ty + 1].HasSpecial) ty++;
            if (ty == y) return false;
            foreach (var l in _loose) if (l.X == x && l.Y >= y) return false;
            var t = b[x, ty];
            t.Crate = c.Crate; c.Crate = 0;
            t.CrateKind = c.CrateKind; c.CrateKind = 0;
            t.Layers.Clear(); t.Layers.AddRange(c.Layers); c.Layers.Clear();
            t.Mystery = c.Mystery; c.Mystery = false;
            br?.Renderer?.ShiftCrate(b.Index(x, y), b.Index(x, ty), 0.1f + 0.07f * (ty - y));
            return true;
        }

        /// <summary>Taşlar oturduktan sonra altı boş kalan özel taş varsa indirir (üstündeki taşlar da düşer).</summary>
        private bool DropSpecialsSettle(BoardState b)
        {
            for (int y = b.Height - 2; y >= 0; y--)
                for (int x = 0; x < b.Width; x++)
                {
                    var c = b[x, y];
                    bool crate = c.Active && c.Crate > 0 && !c.CrateFixed && c.IceHitsRemaining <= 0 && !DropPhase2;
                    if (!crate && (c.Layers.Count > 0 || !c.Active || !c.HasSpecial || c.Crate > 0 || c.IceHitsRemaining > 0)) continue;
                    if (!b[x, y + 1].Active || DropBlocks.Occupied(b, x, y + 1, 0) || crate && b[x, y + 1].HasSpecial) continue;
                    DropLoosen();
                    return true;
                }
            return false;
        }

        // ---- Girdi: sürükleyerek yönlendirme, bırakınca patlatma ----------------------------------------------------

        private bool _dropHeld, _dropSteer, _dropQueued, _dropFast, _dropDownSwipe;

        /// <summary>
        /// 2026-12-05 hızlı indirme (kullanıcı: "blokların konumunu ayarladıktan sonra çok beklememek için direkt hızlıca indirebileceğimiz
        /// bir yöntem geliştirelim"): inen bloğu aşağı doğru kaydırmak (parmak en az <see cref="DropFastStart"/> sütun aşağı, yandan çok
        /// aşağı) bloğu <see cref="DropFastSpeed"/> satır/sn hızla indirir; sıradaki blok da hemen hazırlanır.
        /// </summary>
        public const float DropFastStart = 0.9f, DropFastSpeed = 24f;

        /// <summary>İnen bloğu hızlı indirir (dizme aşamasında, havada blok varken).</summary>
        public bool DropFastDrop()
        {
            if (_dropFast || _pieceLeft <= 0 || _session == null || (_session.State.DropFilled && !DropRefillFalling)) return false;
            _dropFast = true;
            _dropFastCount++; // parmak öğretimi (DropHelp)
            _sound.Play(Sfx.Peel, 0, 0.5f);
            Haptics.Light();
            return true;
        }

        public bool DropFastActive => _dropFast;
        private Vector2 _dropPressScreen, _dropQueuedScreen;
        private int _dropSteerShift;
        private float _dropQueuedAt;

        /// <summary>Blok indirmede tahta girdisi; işlediyse true (öbür dokunuş yolları çalışmaz).</summary>
        private bool DropInputTick()
        {
            if (!Drop3DActive || _session == null || _traySlot >= 0 || _celebrating || _hud.PanelOpen || _menu.IsOpen)
            {
                _dropHeld = false;
                return false;
            }
            if (_snakeOn || _snakeWon) return DropSnakeInput();
            if (_workOn || _workWon) return DropWorkerInput();
            if (_waterFlushT >= 0f) { _dropHeld = false; return true; } // %80 sonrası boşaltma: hamle yok
            if (_dropQueued && CurrentPhase == Phase.Idle)
            {
                _dropQueued = false;
                if (Time.unscaledTime - _dropQueuedAt < 1.5f) DropTapAt(_dropQueuedScreen);
            }
            if (DropSwapMode && !DropRefillFalling) { _dropHeld = false; return DropSwapInput(); }
            _swHeld = false;
            if (!_dropHeld)
            {
                if (!TryGetPress(out var sp)) return true;
                _dropHeld = true;
                _dropSteer = false;
                _dropSteerShift = 0;
                _dropDownSwipe = false;
                _dropPressScreen = sp;
                return true;
            }
            bool touch = Input.touchCount > 0;
            bool down = touch ? Input.GetTouch(0).phase != TouchPhase.Ended && Input.GetTouch(0).phase != TouchPhase.Canceled : Input.GetMouseButton(0);
            Vector2 cur = touch ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
            float pitch = DropColumnPixels();
            float dx = (cur.x - _dropPressScreen.x) / Mathf.Max(1f, pitch);
            float dy = (_dropPressScreen.y - cur.y) / Mathf.Max(1f, pitch); // aşağı +
            // 2026-12-05 (kullanıcı: "aşağı hızlı insin diye ekranda kaydırma yaptığımda … blok sağa sola hareket edebiliyor. aşağı kaydırma
            // hareketimizde bloğun sağa sola kaymasını engelleyelim"): hareket önce aşağı yönlüyse (yana kaymadan) ya da hızlı indirme
            // başladıysa o dokunuşta blok yana kaymaz; parmağın yana sapması yok sayılır.
            // 2026-12-06 (kullanıcı: "blokları sağa sola kaydırmada sorun var kaymıyor bazen. parmağı aşağı hareket algılıyor olabilir mi"):
            // yana kaydırırken parmağın doğal aşağı sapması dokunuşu kilitliyordu. Kilit artık belirgin aşağı harekette (DropDownLock
            // sütun, yatayın iki katı); hızlı indirme başlamadıysa parmak sonradan belirgin yana giderse (DropSteerUnlock) kilit açılır.
            if (!_dropSteer && dy > DropDownLock && dy > Mathf.Abs(dx) * 2f) _dropDownSwipe = true;
            if (_dropDownSwipe && !_dropFast && Mathf.Abs(dx) > DropSteerUnlock && Mathf.Abs(dx) > dy * 0.6f) { _dropDownSwipe = false; _dropSteer = false; }
            if (dy > DropFastStart && dy > Mathf.Abs(dx) * 1.3f && DropFastDrop()) { _dropSteer = true; _dropDownSwipe = true; } // aşağı kaydırma: hızlı indir
            if (!_dropSteer && !_dropDownSwipe && Mathf.Abs(dx) > DropSteerStart && _pieceLeft > 0) _dropSteer = true;
            if (_dropDownSwipe) _dropSteer = true; // dokunuş döndürme sayılmaz
            if (_dropSteer && !_dropDownSwipe && !_dropFast)
            {
                // İlk sütun ~0,9 sütunluk yolda, sonra her DropSteerStep sütunda bir (titreme yapmaz).
                int want = (int)(dx / DropSteerStep + Mathf.Sign(dx) * 0.25f);
                while (_dropSteerShift < want && DropSteer(1)) _dropSteerShift++;
                while (_dropSteerShift > want && DropSteer(-1)) _dropSteerShift--;
                DropShow();
            }
            if (down) return true;
            _dropHeld = false;
            if (!_dropSteer) DropTapAt(_dropPressScreen);
            return true;
        }

        private void DropTapAt(Vector2 screen)
        {
            // 2026-12-04 (kullanıcı: "boşluğa tıklandığında inen blok yön dönsün her bastığında aynı yönde bir tur dönsün"): taşsız
            // hücreye ya da tahta dışına dokunuş inen bloğu saat yönünde çeyrek tur döndürür (patlama oynarken de hemen).
            // 2026-12-04 (kullanıcı: "Bloklar tamamen inene kadar patlatma olmayacak"): dizme aşamasında her dokunuş bloğu döndürür;
            // patlatma aşamasında (dolum bitince) yalnız gruba dokunuş patlatır.
            var st = _session.State;
            if (!st.DropFilled || DropRefillFalling) { if (DropRotate()) { DropShow(); Haptics.Light(); } return; } // 2026-12-06 (kullanıcı: "blok çevirirken" grup sesi çıkmasın): döndürmede ses yok
            if (st.DropTotal <= 0) return;
            var w0 = _cam.ScreenToWorldPoint(screen);
            if (!_board.TryCellAt(w0, out int cx, out int cy) || GroupFinder.Component(st.Board, cx, cy).Count < GroupFinder.MinGroup) return;
            if (CurrentPhase != Phase.Idle)
            {
                // Patlama oynarken: dokunuş kaybolmaz, oyun boşa çıkınca uygulanır.
                _dropQueued = true;
                _dropQueuedScreen = screen;
                _dropQueuedAt = Time.unscaledTime;
                return;
            }
            var world = _cam.ScreenToWorldPoint(screen);
            if (!_board.TryCellAt(world, out int x, out int y)) return;
            var group = GroupFinder.Component(st.Board, x, y);
            int moves = st.MovesLeft;
            OnCellPressed(x, y);
            if (st.MovesLeft < moves) { DropIceAfterPop(group); DropLavaAfterPop(group); }
        }

        private float DropColumnPixels()
        {
            if (!Board3DBridge.IsOn) return 100f;
            var br = Board3DBridge.Instance;
            return Mathf.Abs(_cam.WorldToScreenPoint(br.CellWorld(1, 0)).x - _cam.WorldToScreenPoint(br.CellWorld(0, 0)).x);
        }

        /// <summary>İnen bloğun havadaki taşlarını bir sütun kaydırır (hepsi sığarsa).</summary>
        public bool DropSteer(int dir)
        {
            if (_session == null || _pieceLeft <= 0) return false;
            var b = _session.State.Board;
            foreach (var o in _loose)
            {
                if (!o.Piece) continue;
                int x = o.X + dir;
                for (int y = o.Y; y <= o.Y + (o.P > 0f ? 1 : 0); y++)
                {
                    if (!b.InBounds(x, y) || !b[x, y].Active) return false;
                    if (DropBlocks.Occupied(b, x, y, o.K) || (o.L > o.K + 1e-4f && DropBlocks.Occupied(b, x, y, 1))) return false;
                    if (LooseAt(x, y, o.K, o, true)) return false;
                }
            }
            foreach (var o in _loose) if (o.Piece) o.X += dir;
            return true;
        }

        /// <summary>
        /// İnen bloğu saat yönünde çeyrek tur döndürür (ekranda satır aşağı artar: (dx, dy) → (-dy, dx)); dönmüş biçim bloğun kutusunun
        /// ortasına oturur, sığmazsa yanlara/aşağı bir-iki hücre itilir. Bloğun bir taşı oturduysa ya da hiçbir yere sığmıyorsa false.
        /// </summary>
        public bool DropRotate()
        {
            if (_session == null || _pieceLeft <= 0) return false;
            var piece = new List<Loose>();
            foreach (var o in _loose) if (o.Piece) piece.Add(o);
            if (piece.Count != _pieceLeft || piece.Count < 2) return false;
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            foreach (var o in piece) { minX = Mathf.Min(minX, o.X); maxX = Mathf.Max(maxX, o.X); minY = Mathf.Min(minY, o.Y); maxY = Mathf.Max(maxY, o.Y); }
            // Döndürülmüş göreli konumlar ve kutusu.
            var rx = new int[piece.Count];
            var ry = new int[piece.Count];
            int rMinX = int.MaxValue, rMaxX = int.MinValue, rMinY = int.MaxValue, rMaxY = int.MinValue;
            for (int i = 0; i < piece.Count; i++)
            {
                rx[i] = -(piece[i].Y - minY);
                ry[i] = piece[i].X - minX;
                rMinX = Mathf.Min(rMinX, rx[i]); rMaxX = Mathf.Max(rMaxX, rx[i]); rMinY = Mathf.Min(rMinY, ry[i]); rMaxY = Mathf.Max(rMaxY, ry[i]);
            }
            int ox = Mathf.FloorToInt((minX + maxX) * 0.5f - (rMinX + rMaxX) * 0.5f + 0.5f);
            int oy = Mathf.FloorToInt((minY + maxY) * 0.5f - (rMinY + rMaxY) * 0.5f + 0.5f);
            var b = _session.State.Board;
            int[] kx = { 0, -1, 1, -2, 2 };
            int[] ky = { 0, 1 };
            foreach (int dy in ky)
                foreach (int dx in kx)
                {
                    bool ok = true;
                    for (int i = 0; i < piece.Count && ok; i++)
                    {
                        var o = piece[i];
                        int x = rx[i] + ox + dx, y0 = ry[i] + oy + dy;
                        for (int y = y0; y <= y0 + (o.P > 0f ? 1 : 0) && ok; y++)
                            ok = b.InBounds(x, y) && b[x, y].Active && !DropBlocks.Occupied(b, x, y, o.K) && !LooseAt(x, y, o.K, o, true);
                    }
                    if (!ok) continue;
                    for (int i = 0; i < piece.Count; i++) { piece[i].X = rx[i] + ox + dx; piece[i].Y = ry[i] + oy + dy; }
                    return true;
                }
            return false;
        }

        /// <summary>Bölümdeki en çok renk sayısı.</summary>
        public const int DropMaxColors = 4; // 2026-12-06 (kullanıcı: "taş çeşidini 4 e çıkartalım")
        // 2026-12-07 (kullanıcı: "İlk 10 bölümün taş renkleri turkuaz mor kırmızı olsun. Renkler hep 10 bölüm devam etsin"): renk penceresi
        // bölümden bölüme değil 10'luktan 10'luğa kayar. Sıra: 1–10 mor-turkuaz-kırmızı, 11–20 turkuaz-kırmızı-mavi, 21–30 kırmızı-mavi-inci …
        // (tools/drop-levels.js COLORS ile aynı sıra).
        private static readonly LayerColor[] DropColorCycle = { LayerColor.Purple, LayerColor.Blue, LayerColor.Coral, LayerColor.Navy, LayerColor.Yellow };
        public static int DropColorDecade(int lv) => (Mathf.Max(1, lv) - 1) / 10;

        // 2026-12-08 (kullanıcı: "Kırmızı taş ile beyaz taş aynı anda olsunlar. Taş kombinasyonları 10 bölümde bir değişsin ama kırmızı ve
        // beyaz hep beraber olsunlar"): kırmızı (Coral) ve beyaz inci (Yellow) ya ikisi birden ya hiç; 10 bölümde bir sıradaki kombinasyon.
        // tools/drop-levels.js COMBOS ile aynı.
        private static readonly LayerColor C_ = LayerColor.Coral, Y_ = LayerColor.Yellow, P_ = LayerColor.Purple, B_ = LayerColor.Blue, N_ = LayerColor.Navy;
        private static readonly LayerColor[][] DropCombos3 = { new[] { C_, Y_, P_ }, new[] { P_, B_, N_ }, new[] { C_, Y_, B_ }, new[] { C_, Y_, N_ } };
        private static readonly LayerColor[][] DropCombos4 = { new[] { C_, Y_, P_, B_ }, new[] { C_, Y_, B_, N_ }, new[] { C_, Y_, P_, N_ } };
        private static readonly LayerColor[][] DropCombos5 = { new[] { C_, Y_, P_, B_, N_ } };

        public static LayerColor[] DropDecadePalette(int lv)
        {
            int n = DropColorsFor(lv);
            var list = n <= 3 ? DropCombos3 : n == 4 ? DropCombos4 : DropCombos5;
            return list[DropColorDecade(lv) % list.Length];
        }

        /// <summary>
        /// 2026-12-05 (kullanıcı: "5 rengi de kullanalım ama bölüm içerisinde 3 renk olsun max. Böyle deneyelim bakalım"): bölümde en çok
        /// <see cref="DropMaxColors"/> renk; beş renk bölümden bölüme kayan pencereyle sırayla gelir (1: kırmızı-mor-turkuaz, 2: mor-turkuaz-inci,
        /// 3: turkuaz-inci-mavi …). Görev renkleri her zaman içindedir. Açılış tahtasında dışarıda kalan renkteki taşlar bölümün renklerine
        /// çevrilir. "dropColors" veren bölüm kendi renklerini korur.
        /// </summary>
        /// <summary>Bölümün seviyesi: her kolon sayısında üç bölüm, 0 kolay, 1 orta, 2 zor.</summary>
        public static int DropTier(int lv) => (Mathf.Max(1, lv) - 1) % 3;

        /// <summary>
        /// Görev taşı oranı (tahta yerleşince o renkteki taşların bu kadarı): kolay %60, orta %70, zor %65 (zorda sürpriz taş da var).
        /// </summary>
        public static float DropGoalShareFor(int tier) => tier <= 0 ? 0.6f : tier == 1 ? 0.7f : 0.65f;

        /// <summary>Blokta sürpriz (soru işaretli) taş yalnız zor bölümde.</summary>
        public static bool DropTierMystery(int tier) => tier >= 2;

        /// <summary>İlk bölümler: kolon sayısının ilk üçlüsü (7 kolon, 1–3. bölüm).</summary>
        public const int DropFirstLevels = 3;

        /// <summary>
        /// 2026-12-06 (kullanıcı: "ilk bölümler 3 renk taş olsun. Bloklardan biri soru işareti olsun"): 1–3. bölümde 3 renk ve her blokta
        /// bir sürpriz taş; sonraki bölümlerde <see cref="DropMaxColors"/> renk, sürpriz taş yalnız zor bölümde.
        /// </summary>
        /// <summary>2026-12-07 (kullanıcı: "3 taş 25. bölüme kadar olsun soru işaretli bloklar ile zorlaştırırız"): 25. bölüme kadar 3 renk.</summary>
        public const int DropThreeColorLevels = 30; // 10'luk renk grubu bölünmesin diye 25 → 30

        /// <summary>2026-12-07 (kullanıcı: "maks 11 kolon olsun zorluğu 5 taşa çıkararak yaparsın"): bu bölümden itibaren 5 renk.</summary>
        public const int DropFiveColorLevel = 651; // 10'luk başı
        public static int DropColorsFor(int lv) => lv <= DropThreeColorLevels ? 3 : lv >= DropFiveColorLevel ? 5 : DropMaxColors;

        /// <summary>Blokta sürpriz taş var mı (bkz. <see cref="DropColorsFor"/>).</summary>
        /// <remarks>2026-12-08 (kullanıcı: "Soru işareti olmayacak buz olacak"): sürpriz taş kapalı; yerine blokta buzlu taş.</remarks>
        public static bool DropLevelMystery(int lv) => DropMysteryOn && (lv <= DropFirstLevels || DropTierMystery(DropTier(lv)));
        public const bool DropMysteryOn = false;

        /// <summary>2026-12-08: bu bölümden sonra (4. bölümden) inen her blokta bir buzlu taş.</summary>
        public const int DropBlockIceFrom = 3;
        /// <summary>2026-12-08 (kullanıcı: "bloklardaki buz her blokta olmasın bir blok atlayarak olsun"): buzlu/kasalı taş bu kadar blokta bir.</summary>
        public const int DropBlockIceEvery = 2; // 2026-12-08 kullanıcı önce "Buz 3 blokta bir olsun", sonra "Buz 2 blokta bir olsun tekrar"
        /// <summary>2026-12-08: tahtadaki buz + kasa hedefe ulaşmışken blokta buz/kasa sıklığı (5 blokta bir).</summary>
        public const int DropBlockIceCrowdedEvery = 5;
        private int _dropMade;
        /// <summary>2026-12-08: dar tahta (bu kadar sütun ve altı) 3 taşlık bloklar (ve kare).</summary>
        public const int DropSmallBoardWidth = 7;
        /// <summary>2026-12-08 ("İleri bölümlerde kasa olacak"): blokta buz yerine kasa olasılığı — 40. bölüme dek yok, sonra %35, 150'den %50.</summary>
        public static double DropBlockCrateChance(int lv) => lv <= 40 ? 0.0 : lv <= 150 ? 0.35 : 0.5;

        private int _dropLv = 1;

        private int _dropTier;
        public int DropLevelTier => _dropTier;

        private void DropLimitColors(int lv)
        {
            if (_level != null && _level.DropColors.Count > 0) return;
            var keep = new List<LayerColor>();
            var seen = new HashSet<string>();
            foreach (var g in _session.State.Goals)
                if (g.Type == GoalType.CollectColor && keep.Count < DropColorsFor(lv) && seen.Add(BoardRenderer3D.PrefabName(g.Color))) keep.Add(g.Color);
            foreach (var c in DropDecadePalette(lv))
                if (keep.Count < DropColorsFor(lv) && seen.Add(BoardRenderer3D.PrefabName(c))) keep.Add(c);
            // Kırmızı ile beyaz birlikte: biri varsa öbürü de (görev rengi paletin dışındaysa bir renk fazla olabilir).
            if (keep.Contains(C_) != keep.Contains(Y_))
            {
                var other = keep.Contains(C_) ? Y_ : C_;
                if (seen.Add(BoardRenderer3D.PrefabName(other))) keep.Add(other);
            }
            _dropPalette.Clear();
            _dropPalette.AddRange(keep);
            var b = _session.State.Board;
            bool changed = false;
            for (int i = 0; i < b.Count; i++)
            {
                var layers = b[i].Layers;
                for (int j = 0; j < layers.Count; j++)
                {
                    if (seen.Contains(BoardRenderer3D.PrefabName(layers[j])) && keep.Contains(layers[j])) continue;
                    layers[j] = keep[(i * 7 + j * 3 + (int)layers[j]) % keep.Count];
                    changed = true;
                }
            }
            if (changed) _board.Sync(_session.State);
        }

        private void DropShow()
        {
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            if (r == null) return;
            _dropView.Clear();
            if (Drop3DActive && _session != null)
                foreach (var o in _loose)
                    _dropView.Add(new BoardRenderer3D.FallingStone { Row = o.RowF, Column = o.X, Layer = o.L, Scale = o.Scale, Color = o.C, Mystery = o.Mystery, Ice = o.Ice, Crate = o.Crate });
            r.SetFalling(_dropView);
            if (Drop3DActive && _session != null) r.SyncMystery(_session.State.Board);
        }

        private void DropWin()
        {
            // 2026-12-07 (kullanıcı: "yılan kafesi olmasına rağmen yılan çıkmadan bölüm başarılı oldu"): yılan bölümünde kazanç yalnız
            // yılanın mama görevinden gelir; tahta temizlenince ya da başka bir yoldan gelen kazanç yerine kafes açılır.
            if (DropSnakeKind > 0 && !_snakeWon)
            {
                if (!_snakeOn && !SnakeBurnedOut) DropSnakeBegin();
                return;
            }
            if (DropWorkerKind > 0 && !_workWon)
            {
                if (!_workOn && !_workLost) DropWorkerBegin();
                return;
            }
            if (PlatformWin()) return; // platform prototipi: kutlama yerine silah sahnesi
            var s = _session.State;
            s.Status = GameStatus.Won;
            DropShow();
            DropProgress(true); // kazanınca çubuk tam, üç yıldız yanar
            _session.MarkVictoryRecorded();
            SetPhase(Phase.Ended);
            _celebrationScore = s.Score;
            StartCelebration();
        }

        private void DropLose()
        {
            _dropLost = true;
            _loose.Clear();
            DropShow();
            // Patlatma aşaması bitti, ilk yıldız eşiğine ulaşılamadı.
            _session.State.Status = GameStatus.LostOutOfMoves;
            CancelBoosterMode();
            SetPhase(Phase.Ended);
            Haptics.Strong();
            _board.Later(450f, () => ShowLost(GameStatus.LostOutOfMoves));
        }

        private int _dropAdRockets;
        public const int DropAdRocketCount = 2;

        private bool DropAdRocketsOffer => _dropAdRockets < 1 && !SnakeBurnedOut && !WorkerOutOfMoves
            && !(_water != null && _water.Kind == DropFlowKind.Snow && DropSnowFrozen >= _snowLimit)
            && (_sessionKind == KatKat.Meta.SessionKind.Normal || _v1Test);

        private void OnDropAdRockets()
        {
            if (CurrentPhase != Phase.Ended || _session == null || !_dropLost) return;
            Ads.Show(KatKat.Meta.AdPlacements.ExtraMoves, (o, token) =>
            {
                if (o == KatKat.Meta.AdOutcome.Rewarded && _session != null && _dropLost) { DropAdRevive(); return; }
                if (o == KatKat.Meta.AdOutcome.Failed) _hud.ShowToast(Loc.T("ad.nofill"), 2.4f);
                if (CurrentPhase == Phase.Ended) _hud.PanelUnlock();
            });
        }

        /// <summary>Reklam ödülü: tepsiye iki yatay roket, bölüm kaldığı yerden sürer.</summary>
        public void DropAdRevive()
        {
            var s = _session.State;
            _dropAdRockets++;
            s.Tray.Clear();
            for (int i = 0; i < DropAdRocketCount && s.Tray.Count < Mathf.Max(DropAdRocketCount, s.TrayLimit); i++) s.Tray.Add(SpecialKind.RocketRow);
            if (s.MovesLeft <= 0) s.MovesLeft = 1;
            s.Status = GameStatus.Idle;
            _dropLost = false;
            CageRevive();
            OutcomeAssist(KatKat.Meta.AssistFlags.RewardedAd);
            OutcomeReopen();
            _hud.HidePanel();
            _hud.SetTray(s.Tray, _traySlot = -1);
            _hud.PulseTray();
            _board.Sync(s);
            SetPhase(Phase.Idle);
        }

        /// <summary>Kayıp kartı: yeterince taş temizlenmedi; reklamla iki roket ya da yeniden oyna.</summary>
        private string DropLoseTitle => Loc.T(SnakeBurnedOut ? "lose.drop.snake.title" : WorkerOutOfMoves ? "lose.drop.worker.title" : "lose.drop.title");
        private string DropLoseBody => Loc.T(SnakeBurnedOut ? "lose.drop.snake" : WorkerOutOfMoves ? "lose.drop.worker" : _water != null ? (_water.Kind == DropFlowKind.Sand ? "lose.drop.sand" : _water.Kind == DropFlowKind.Gravel ? "lose.drop.gravel" : _water.Kind == DropFlowKind.Lava ? "lose.drop.lava" : _water.Kind == DropFlowKind.Snow ? "lose.drop.snow" : "lose.drop.water") : !DropClearDone && DropGoalsDone ? (DropCrateNeed > 0 ? "lose.drop.clear" : "lose.drop.ice") : "lose.drop.body");

        private void ShowDropLost()
        {
            // 2026-12-07 (kullanıcı: "yanınca reklam ile artı hamleyi kaldıralım reklam ile 2 roket verelim"): kayıpta reklamla iki roket
            // (tepsiye), bölüm sürer; bölüm başına bir kez. Yılan yanınca ya da kar buz sınırına varınca roket kurtaramaz: teklif yok.
            bool offer = DropAdRocketsOffer;
            var buttons = new List<HudView.PanelButton>();
            if (offer) buttons.Add(new HudView.PanelButton(Loc.T("ad.drop.rockets"), UiIcon.Play, true, OnDropAdRockets, true));
            buttons.Add(new HudView.PanelButton(Loc.T("btn.retry"), UiIcon.Restart, !offer, Restart));
            KatKat.UI.ResultPanel.SatinNext = true; // Crystal Satin kayıp kartı (maket 04)
            KatKat.UI.ResultPanel.SatinLoseGoalsNext = _session.State.Goals;
            _hud.ShowPanel(DropLoseTitle, DropLoseBody, buttons.ToArray());
            _hud.PanelGoals(_session.State.Goals); // kalan görevler satırı
        }

        /// <summary>Testler: n iniş aralığı kadar fiziği oyun akışı koşulları olmadan ilerletir (kayıp/kazançta durur).</summary>
        public void DropStepsForTest(int n)
        {
            float total = 0f, end = 0f;
            for (int i = 0; i < n; i++) end += DropInterval;
            while (total < end && !_dropLost && Drop3DActive && _session.State.Status == GameStatus.Idle)
            {
                if (!DropSim(0.02f)) break;
                total += 0.02f;
            }
            DropShow();
            _hud.FinishDropAnims();
        }

        /// <summary>Testler: havadaki taşlar bitene dek ilerletir (yeni blok doğmaz).</summary>
        public void DropSettleForTest()
        {
            for (int g = 0; g < 2000 && _loose.Count > 0 && !_dropLost && _session.State.Status == GameStatus.Idle; g++)
            {
                _dropWait = 1f;
                if (!DropSim(0.02f)) break;
            }
            DropShow();
        }

        /// <summary>Test: hücre merkezine dokunuş tahtaya ulaşır mı (null) ya da neye takılır (arayüz adı / seçim hatası).</summary>
        public string DropTapProbe(int x, int y)
        {
            var w = Board3DBridge.Instance.CellWorld(x, y);
            var sp = _cam.WorldToScreenPoint(w);
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null)
            {
                var hits = new List<UnityEngine.EventSystems.RaycastResult>();
                es.RaycastAll(new UnityEngine.EventSystems.PointerEventData(es) { position = sp }, hits);
                if (hits.Count > 0) return "UI:" + hits[0].gameObject.name + "/" + (hits[0].gameObject.transform.parent != null ? hits[0].gameObject.transform.parent.name : "");
            }
            if (!_board.TryCellAt(w, out int px, out int py)) return "seçilemedi";
            return px == x && py == y ? null : $"yanlış({px},{py})";
        }

        public bool DropPieceActive => _pieceLeft > 0;
        public int DropBlockCount => _dropCount;
        public int DropLooseCount => _loose.Count;
        public int DropPieceColumnMin { get { int m = int.MaxValue; foreach (var o in _loose) if (o.Piece) m = Mathf.Min(m, o.X); return m; } }
    }
}
