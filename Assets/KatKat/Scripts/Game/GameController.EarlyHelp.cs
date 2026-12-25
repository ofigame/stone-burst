using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using KatKat.Core;
using KatKat.Levels;
using KatKat.Meta;
using KatKat.Save;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// İlk bölüm yardımları (kullanıcı, 2026-11-30: reklamla gelen yeni oyuncuların yarısı ilk gün siliyor; ilk bölümler daha
    /// eğlenceli ve tutucu olsun). Kurallar <see cref="EarlyHelp"/>; yalnız normal ana bölümler (günlük, canlı maç, deneme,
    /// özel, torba ve su bölümleri hariç).
    /// <list type="number">
    /// <item>Bedava +5 hamle: 1–20'de hamle bitip kaybedilince kayıp kartından (reklam/altın teklifinden) ÖNCE, denemede bir kez.
    ///   Kabul: hamle eklenir, oyun sürer. Ret: mevcut kayıp kartı aynen.</item>
    /// <item>Ödül sandığı: 3, 5, 7, 10. bölüm ilk kez kazanılınca zafer kartının üstünde sandık; güçlendiriciler cüzdana,
    ///   bölüm kayıtta (<see cref="MetaSave.rewardChests"/>) işaretlenir.</item>
    /// <item>Otomatik ipucu: 1–20'de 8 sn dokunulmazsa ipucu planlayıcısının önerdiği grup ışıltılı nabızla gösterilir; ipucu
    ///   hakkı harcanmaz. Dokununca söner, yeniden 8 sn boşta kalınca tekrar. Öğretici tur, öğretici halka, açık kart ve gösterilen
    ///   ücretli/kayıp ipucu varken çalışmaz. Bu bölümlerde eski 5 sn'lik "en büyük grup" hatırlatmasının yerini alır.</item>
    /// </list>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Testler/yakalama kapatabilir (varsayılan açık).</summary>
        public static bool FreeMovesEnabled = true, RewardChestEnabled = true, AutoHintEnabled = true;

        private bool _freeMovesUsed;

        /// <summary>Normal ana bölüm (katalogdan; torba ve su bölümü değil).</summary>
        private bool MainLevel => _sessionKind == SessionKind.Normal && _session != null && !BucketLevel && !WaterLevel;

        public bool FreeMovesOfferShown => _hud.FreeMovesOfferShown;
        public bool FreeMovesUsedThisAttempt => _freeMovesUsed;

        /// <summary>Yeni deneme (Begin, Restart): teklif hakkı, kartlar ve otomatik ipucu sıfırlanır.</summary>
        private void EarlyHelpReset()
        {
            _freeMovesUsed = false;
            _hud.CloseFreeMovesOffer();
            _hud.CloseRewardChest();
            AutoHintReset();
        }

        /// <summary>Bölümden çıkış: açık kartlar kapanır.</summary>
        private void EarlyHelpLeave()
        {
            _hud.CloseFreeMovesOffer();
            _hud.CloseRewardChest();
            AutoHintReset();
        }

        // ---- 1) Bedava +5 hamle -------------------------------------------------------------------------------------

        /// <summary>Kayıp anında (kayıp kartından önce): teklif çıktıysa true (kart sonra, ret ile açılır).</summary>
        private bool TryOfferFreeMoves(GameStatus status)
        {
            if (!FreeMovesEnabled || !EarlyHelp.CanOfferFreeMoves(MainLevel, _levelIndex + 1, status == GameStatus.LostOutOfMoves, _freeMovesUsed)) return false;
            _freeMovesUsed = true;
            ResetIdleHint();
            if (!_sound.PlayV17("booster-moves")) _sound.Play(Sfx.CoinFinal);
            Haptics.Light();
            _hud.ShowFreeMovesOffer(EarlyHelp.FreeMoves, AcceptFreeMoves, DeclineFreeMoves);
            return true;
        }

        private void AcceptFreeMoves()
        {
            _hud.CloseFreeMovesOffer();
            if (_session == null || _session.State.Status != GameStatus.LostOutOfMoves) return;
            int n = EarlyHelp.FreeMoves;
            if (!_session.GrantMoves(n)) { ShowLost(GameStatus.LostOutOfMoves); return; }
            // Reklamsız ve bedelsiz: yardım bayrağı yok; ZPE/sonuç kaydı genişleyen hamle sınırını bilir.
            if (_outcome != null) _outcome.MoveBonus += n;
            GameAnalytics.Log("free_moves", ("level_number", AnalyticsLevelNumber));
            _hud.SetMoves(0);
            SetPhase(Phase.Idle);
            _hud.PlayFreeMovesGain(n, () => { if (_session != null) _hud.SetMoves(_session.State.MovesLeft); });
            _board.RimSweep(new Color(1f, 0.85f, 0.35f), new Color(1f, 0.98f, 0.75f), 1.1f);
            _hud.ShowToast(Loc.F("booster.moves.done", n), 1.6f);
            Haptics.Medium();
            RefreshHint();
        }

        private void DeclineFreeMoves()
        {
            _hud.CloseFreeMovesOffer();
            if (_session == null || _session.State.Status != GameStatus.LostOutOfMoves) return;
            ShowLost(GameStatus.LostOutOfMoves); // mevcut akış: reklamla/altınla devam, geri al, yeniden dene
        }

        /// <summary>Testler: teklif kartında kabul/ret.</summary>
        public void PressFreeMovesForTest(bool accept) => _hud.PressFreeMovesForTest(accept);

        /// <summary>Yakalama: bölüm açıkken teklif kartını doğrudan gösterir.</summary>
        public void ShowFreeMovesForCapture()
        {
            SetPhase(Phase.Ended);
            _hud.ShowFreeMovesOffer(EarlyHelp.FreeMoves, AcceptFreeMoves, DeclineFreeMoves);
        }

        // ---- 2) Ödül sandığı ----------------------------------------------------------------------------------------

        private List<Booster> _chestPending;
        public bool RewardChestShown => _hud.RewardChestShown;

        // 2026-12-01: 5. bölüm torba bölümü oldu; sandık ana yoldaki bütün katalog bölümlerinde (torba/su dahil) verilir.
        /// <summary>Zafer kaydından hemen sonra: sandık verilecekse cüzdana yazar, kartı sonra gösterilmek üzere saklar.</summary>
        private void GrantRewardChest(bool completedBefore, bool inCatalog)
        {
            _chestPending = null;
            int n = _levelIndex + 1;
            if (Drop3DActive) return; // 2026-12-07: sandık güçlendirici verir; blok indirmede güçlendirici yok
            if (!RewardChestEnabled || !EarlyHelp.ChestDue(_save.Data.meta, _sessionKind == SessionKind.Normal && inCatalog, n, completedBefore)) return;
            var got = EarlyHelp.GrantChest(_save.Data.meta, n);
            if (got.Count == 0) return;
            _save.Save();
            GameAnalytics.Log("reward_chest", ("level_number", n), ("items", EarlyHelp.ItemsKey(got)));
            _chestPending = got;
        }

        /// <summary>Zafer kartı açıldıktan sonra: sandık kartı üstte açılır.</summary>
        private void ShowPendingChest()
        {
            var got = _chestPending;
            _chestPending = null;
            if (got == null || got.Count == 0) return;
            bool locked = false;
            foreach (var b in got) if (!BoosterOpen(b)) locked = true;
            if (!_sound.PlayV17("goal-collect")) _sound.Play(Sfx.CoinFinal);
            Haptics.Medium();
            _hud.ShowRewardChest(_levelIndex + 1, got, locked, () => { _sound.Play(Sfx.Tap); RefreshBoosters(); });
        }

        public void PressChestCollectForTest() => _hud.PressChestCollectForTest();

        // ---- 3) Takılınca otomatik ipucu ----------------------------------------------------------------------------

        /// <summary>Planlayıcı işinin başladığı boşta süre (sn): gösterimden önce sonuç hazır olsun.</summary>
        public const float AutoHintPlanAt = 4f;
        /// <summary>Plan gecikirse en çok bu kadar daha beklenir, sonra en büyük gruba düşülür.</summary>
        public const float AutoHintPlanWait = 2f;

        private Task<HintPlan> _autoJob;
        private CancellationTokenSource _autoCts;
        private string _autoKey;
        /// <summary>Testler: gösterilen otomatik ipucu sayısı ve son gösterimin kaynağı (plan/yedek).</summary>
        public int AutoHintsShown { get; private set; }
        public bool AutoHintFromPlan { get; private set; }
        public bool AutoHintVisible => _idleShown && _autoShown;
        private bool _autoShown;

        /// <summary>Bu bölümde otomatik ipucu kipi (eski 5 sn hatırlatmasının yerine).</summary>
        private bool AutoHintMode => AutoHintEnabled && _session != null && EarlyHelp.AutoHintOn(MainLevel, _levelIndex + 1);

        /// <summary>Otomatik ipucunun ek koşulları: öğretici/ücretli ipucu/kart yokken.</summary>
        private bool AutoHintCalm => !_tourOn && !_hintActive && !_hud.EarlyCardOpen && !PlanCurrent(_hintPlan) && !PlanCurrent(_freePlan)
            && _hintStage == HintStage.Idle && _placeColors == null && !_celebrating;

        private void AutoHintReset()
        {
            _autoCts?.Cancel();
            _autoCts = null;
            _autoJob = null;
            _autoKey = null;
            _autoShown = false;
        }

        /// <summary>IdleHintTick'ten (otomatik kipte, sakin karede): süre ilerler, plan hazırlanır, 8 sn'de gösterilir.</summary>
        private void AutoHintStep(float dt)
        {
            if (_idleShown) return; // dokunulana kadar sürer (dokunuş ResetIdleHint ile söndürür)
            _idleSec += dt;
            // 2026-12-01 koçluk: 4–15'in ilk hamlelerinde hatırlatma hemen (plan da hemen başlar).
            bool lead = CoachLeadDue;
            float delay = lead ? EarlyHelp.CoachLeadDelay : EarlyHelp.AutoHintDelay;
            if (lead || _idleSec >= AutoHintPlanAt) EnsureAutoPlan();
            if (_idleSec < delay) return;
            var cells = AutoHintCells(_idleSec >= delay + AutoHintPlanWait);
            if (cells == null || cells.Count == 0) return;
            _idleShown = true;
            _autoShown = true;
            _idleShownSec = 0f;
            AutoHintsShown++;
            _board.ShowIdleHint(cells, glow: true);
            if (lead && !_coachLeadToast && CoachLevel <= EarlyHelp.CoachLeadToastUntil)
            {
                _coachLeadToast = true;
                _hud.ShowToast(Loc.T("coach.lead"), 2f);
            }
            GameAnalytics.Log("auto_hint", ("level_number", AnalyticsLevelNumber));
        }

        /// <summary>Tahtanın bu durumu için planlayıcı işini (arka planda, tahta kopyasında) bir kez başlatır.</summary>
        private void EnsureAutoPlan()
        {
            string key = LevelSolver.StateKey(_session.State);
            if (_autoKey == key) return;
            _autoCts?.Cancel();
            _autoKey = key;
            var snapshot = _session.State.Clone();
            var candidates = new List<IList<Command>>();
            if (_level != null && _level.Solution.Count > 0)
            {
                var saved = new List<Command>();
                try { foreach (var st in _level.Solution) saved.Add(LevelLoader.ToCommand(st)); candidates.Add(saved); }
                catch (System.FormatException) { }
            }
            int nodes = HintNodeBudget;
            long ms = HintMillisBudget;
            var cts = _autoCts = new CancellationTokenSource();
            _autoJob = Task.Run(() => HintPlanner.Plan(snapshot, nodes, ms, candidates, cts.Token));
        }

        /// <summary>
        /// Gösterilecek grup: planlayıcının doğruladığı yolun ilk dokunuşunun grubu. Plan hazır değilse null (bekle);
        /// <paramref name="giveUp"/> ya da plan dokunuş değilse/doğrulanamadıysa en büyük patlatılabilir grup.
        /// </summary>
        private List<Coord> AutoHintCells(bool giveUp)
        {
            var s = _session.State;
            string key = LevelSolver.StateKey(s);
            if (_autoKey != key) EnsureAutoPlan();
            var job = _autoJob;
            if (job != null && !job.IsCompleted && !giveUp) return null;
            var plan = job != null && job.Status == TaskStatus.RanToCompletion ? job.Result : null;
            if (plan != null && plan.IsVerified && plan.StateHash == key && plan.Command.Type == CommandType.Tap)
            {
                var g = GroupCells(s, plan.Command.X, plan.Command.Y);
                if (g.Count > 0) { AutoHintFromPlan = true; return g; }
            }
            // 2026-12-01: plan tepsideki gücü kullanmaksa hedef taş parlar, tepsi nabız atar (roket/Prizma unutulmasın).
            if (plan != null && plan.IsVerified && plan.StateHash == key && plan.Command.Type == CommandType.UseSpecial && s.Board.InBounds(plan.Command.X, plan.Command.Y))
            {
                AutoHintFromPlan = true;
                _hud.PulseTray();
                return new List<Coord> { new Coord(plan.Command.X, plan.Command.Y) };
            }
            AutoHintFromPlan = false;
            return IdleHintCells();
        }

        /// <summary>Testler/yakalama: girdisiz boşta süreyi ilerletir (planlayıcı işi beklenir).</summary>
        public void AdvanceAutoHintForTest(float sec)
        {
            const float step = 0.25f;
            for (float t = 0f; t < sec - 1e-4f; t += step)
            {
                IdleHintStep(Mathf.Min(step, sec - t), false);
                var job = _autoJob;
                if (job != null && !job.IsCompleted) { try { job.Wait(10000); } catch (System.AggregateException) { } }
            }
        }

        /// <summary>Testler: oyuncu dokunuşu (otomatik ipucu söner, süre sıfırlanır).</summary>
        public void SimulateTouchForTest() => IdleHintStep(0f, true);

        // ---- 4) Yeni oyuncu doğrudan 1. bölüme (kullanıcı onayı 2026-12-01) ---------------------------------------

        /// <summary>
        /// Açılışta (yükleme ekranından sonra) 1. bölümü bitirmemiş oyuncu ana sayfa yerine doğrudan 1. bölüme (öğretici tur)
        /// girer; yarıda bırakıp çıkan da her açılışta yine oraya. 1. bölümü bitirmiş (eski oyuncular dahil) ana sayfaya gider.
        /// Zafer kartındaki Devam zaten sonraki bölümü (2) açar. Toplu çalıştırma ve test kaydında (SaveDirectoryOverride)
        /// kapalı; testler <see cref="FtueDirectForce"/> ile açar.
        /// </summary>
        public static bool FtueDirectEnabled = true, FtueDirectForce;

        public static bool FtueDirectDue(SaveData d, int levelCount) =>
            d != null && levelCount > 0 && d.completed.Count == 0 && d.highestUnlocked <= 0;

        private bool TryFtueDirectStart()
        {
            if (!FtueDirectEnabled) return false;
            if (!FtueDirectForce && (Application.isBatchMode || SaveDirectoryOverride != null)) return false;
            if (TapeIsMain) return TapeFtueStart();
            if (!FtueDirectDue(_save.Data, _catalog.Count)) return false;
            GameAnalytics.Log("ftue_direct_level", ("level_number", 1));
            StartLevel(0); // kalp/çevrimdışı kapısı geçmezse StartLevel haritayı kendisi açar
            return true;
        }
    }
}
