using System.Collections.Generic;
using KatKat.Meta;
using KatKat.UI;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Rakip yarışı. 2026-12-03 önce test (Test listesi 13; kullanıcı: "o bölümü diğer oyuncuların ortalama performansını koyalım ve
    /// ortalamayı geçerse ödül alacağını bilsin. Ve sıralamasınıda gösterelim. Anlık dinamik … Kendisini ve önünde olan 2 kişiyi
    /// gösterelim"), aynı gün ana oyunda ("Rakip yarışını oyunun içine sokalım"; kararlar "Gerçek veri + geçiş", "+2 SB Gold
    /// verilsin"). Kararlar (docs/KARARLAR.md):
    /// <list type="bullet">
    /// <item>Ölçü bölüm puanı; tablo o bölümü kazananların en iyi puanları (Firestore <c>levels/{id}/scores/{uid}</c>); ortalama
    /// kırpılmış ortalama (<see cref="RivalBoard"/>).</item>
    /// <item>Ana oyunda 11. bölümden itibaren her normal bölümde. Bölümde 20 gerçek kazanan yoksa "Hedef" (bölüm tasarımından;
    /// ad ve sıra yok). Sunucu verisi bölüm başlarken arka planda okunur; gelince şerit gerçek tabloya geçer.</item>
    /// <item>Açılışta "ortalama/hedef X, geçersen +2 SB Gold"; yıldız çubuğunda işaret; tahtanın üstünde canlı şerit. Kazanınca
    /// ortalama/hedef geçildiyse bölüm başına bir kez +2 SB Gold; en iyi puan artınca sunucuya yazılır.</item>
    /// </list>
    /// </summary>
    public sealed partial class GameController
    {
        public const int RivalFirstIndex = 10; // 11. bölüm

        /// <summary>Gerçek hizmet (Firestore SDK ya da REST) bağlanınca atanır; null: yalnız hedef.</summary>
        public static ILevelScoreService LevelScoreService;
        /// <summary>Bu açılışta okunmuş gerçek tablolar (bölüm kimliği).</summary>
        private static readonly Dictionary<string, RivalBoard> RivalCache = new Dictionary<string, RivalBoard>();

        private bool _rivalOn;
        private int _rivalSerial;
        private RivalBoard _rival;
        private RivalStrip _rivalStrip;
        private string _rivalBadge;

        public RivalStrip RivalStripForTest => _rivalStrip;
        public RivalBoard RivalBoardForTest => _rival;
        public bool RivalOnForTest => _rivalOn;
        /// <summary>Test: sunucudan gelmiş gibi tablo verir (oynanan bölüm ise şerit gerçek tabloya geçer).</summary>
        public void RivalReceiveForTest(string levelId, LevelScoreList list) => RivalReceive(levelId, list, _rivalSerial);
        public static void RivalCacheClearForTest() => RivalCache.Clear();

        /// <summary>Begin başında (V1Prepare içinden).</summary>
        private void RivalPrepare()
        {
            _rivalOn = false;
            RivalClear();
        }

        /// <summary>Ana oyunda rakip yarışı: 11. bölümden itibaren katalogdaki normal bölüm.</summary>
        private bool RivalMainHere =>
            !_v1Test && !Drop3DActive && _sessionKind == SessionKind.Normal && _level != null && _levelIndex >= RivalFirstIndex
            && _levelIndex < _catalog.Count && _catalog.Levels[_levelIndex] == _level;

        /// <summary>Tahta kurulmadan: şeride yer.</summary>
        private void RivalReserve()
        {
            _rivalOn = RivalMainHere;
            if (_rivalOn) _hud.ExtraTopReserve += RivalStrip.Height + 14f;
        }

        private void RivalClear()
        {
            _rivalSerial++;
            if (_rivalStrip != null) UiFactory.Kill(_rivalStrip.gameObject);
            _rivalStrip = null;
            _rival = null;
            _rivalBadge = null;
            _hud.ClearScoreMarker();
        }

        /// <summary>Haritaya dönüş: şerit ve çubuk işareti kalkar (tablo sessiz kazanım için durur).</summary>
        private void RivalHide()
        {
            if (_rivalStrip != null) UiFactory.Kill(_rivalStrip.gameObject);
            _rivalStrip = null;
            _hud.ClearScoreMarker();
        }

        /// <summary>Ödül bu bölümde hâlâ alınabilir mi.</summary>
        private bool RivalRewardOpen => (_level != null && !_save.Data.meta.rivalBeat.Contains(_level.Id));

        /// <summary>Tahta kurulduktan sonra: tablo, çubuk işareti, şerit ve açılış bilgisi.</summary>
        private void RivalBegin()
        {
            if (PeerMainHere && !RivalCache.ContainsKey(_level.Id)) PeerFetch();
            if (!_rivalOn || _session == null) return;
            RivalClear();
            var th = _session.State.StarThresholds;
            var board = RivalCache.TryGetValue(_level.Id, out var cached) ? cached : RivalBoard.Target(_level.Id, th);
            if (!board.Usable) return;
            RivalShow(board);
            // Zor bölümün ilk açılışında kendi duyurusu var; iki bilgi üst üste binmesin.
            bool hardToast = IsHard(_level) && !_save.Data.IsCompleted(_level.Id);
            if (!hardToast) _hud.ShowToast(RivalIntroText(), 3.2f);
            if (!RivalCache.ContainsKey(_level.Id)) RivalFetch();
        }

        private string RivalIntroText()
        {
            string avg = Num(_rival.Average);
            if (_rival.IsTarget) return RivalRewardOpen ? Loc.F("rival.target.intro", avg, RivalBoard.BeatGold) : Loc.F("rival.target.plain", avg);
            return RivalRewardOpen ? Loc.F("rival.intro", avg, RivalBoard.BeatGold) : Loc.F("rival.intro.plain", avg);
        }

        /// <summary>Şeridi ve çubuk işaretini <paramref name="board"/> ile (yeniden) kurar.</summary>
        private void RivalShow(RivalBoard board)
        {
            if (_rivalStrip != null) UiFactory.Kill(_rivalStrip.gameObject);
            _rival = board;
            _hud.SetScoreMarker(board.Average, Loc.T(board.IsTarget ? "rival.target.short" : "rival.avg.short"));
            _rivalStrip = RivalStrip.Create(_hud.SafeRoot, board, () => _hud.ScoreShown, () => _hud.TopReserveRef + 6f);
            _rivalStrip.Passed += n => { Haptics.Light(); };
            _rivalStrip.AverageCrossed += on =>
            {
                _hud.ScoreMarkerReached(on);
                if (!on) return;
                Haptics.Medium();
                _sound.Play(Sfx.Star);
                bool t = _rival != null && _rival.IsTarget;
                _hud.ShowToast(RivalRewardOpen ? Loc.F(t ? "rival.target.beat" : "rival.beat", RivalBoard.BeatGold)
                                               : Loc.T(t ? "rival.target.beat.plain" : "rival.beat.plain"), 2.4f);
            };
            if (_rivalStrip.AverageReached) _hud.ScoreMarkerReached(true);
        }

        /// <summary>Sunucudan bölüm tablosu (arka planda; gelince şerit gerçek tabloya geçer).</summary>
        private void RivalFetch()
        {
            var svc = LevelScoreService;
            if (svc == null || Application.isBatchMode) return;
            string id = _level.Id;
            int serial = _rivalSerial;
            svc.Fetch(id, list => RivalReceive(id, list, serial));
        }

        private void RivalReceive(string levelId, LevelScoreList list, int serial)
        {
            if (list == null) return;
            var board = list.ToBoard(levelId);
            if (!board.Usable) return; // 20 kazanan yok: hedef kalır
            RivalCache[levelId] = board;
            if (serial != _rivalSerial || !_rivalOn || _level == null || _level.Id != levelId || _session == null) return;
            if (CurrentPhase == Phase.Ended) return;
            RivalShow(board);
        }

        // ---- 2026-12-08 dinamik puan (blok indirme ana bölümleri) ------------------------------------------------------------
        // Kullanıcı: "Oyuncuların oynayışına göre her bölümün performans ortalaması olsun. ortalamayı geçenlerin puanı daha yüksek
        // olsun. Yani dinamik bir puanlama sistemi olacak." Rakip şeridi blok indirmede gösterilmez; bölüm puanları aynı Firestore
        // tablosuna (levels/{id}/scores) yazılır ve arka planda okunur; ZPE bölüm puanı ortalamaya oranla çarpılır (Zpe.PeerFactor).

        /// <summary>Ana oyunda blok indirme bölümü (katalogdan, normal oturum).</summary>
        private bool PeerMainHere =>
            !_v1Test && Drop3DActive && _sessionKind == SessionKind.Normal && _level != null
            && _levelIndex < _catalog.Count && _catalog.Levels[_levelIndex] == _level;

        /// <summary>Hamle sayısı başka oyuncularınkiyle karşılaştırılabilir mi (akış, yılan ve işçi bölümünde değil).</summary>
        private bool DropMovesComparable => _water == null && !_snakeOn && !_snakeWon && !_workOn && !_workWon;

        private void PeerFetch()
        {
            var svc = LevelScoreService;
            if (svc == null || Application.isBatchMode || _level == null) return;
            string id = _level.Id;
            svc.Fetch(id, list =>
            {
                if (list == null) return;
                var board = list.ToBoard(id);
                if (board.Usable) RivalCache[id] = board;
            });
        }

        /// <summary>Bölüm puanı / oyuncu ortalaması (en az 20 gerçek kazanan); veri yoksa 0.</summary>
        private double PeerRatio()
        {
            if (!PeerMainHere || _session == null || !RivalCache.TryGetValue(_level.Id, out var b) || b == null || b.IsTarget || !b.Usable || b.Average <= 0) return 0;
            return _session.State.Score / (double)b.Average;
        }

        /// <summary>Yeniden başlatma: şerit baştan.</summary>
        private void RivalRestart()
        {
            if (!_rivalOn || _rivalStrip == null) return;
            _rivalStrip.ResetLive();
        }

        private static string Num(int v) => v.ToString("N0", new System.Globalization.CultureInfo("tr-TR"));

        /// <summary>Ana oyun, OnLevelWon'dan (sessiz kazanımda da): ödül, en iyi puan, sonuç rozeti metni.</summary>
        private void RivalMainOnWon()
        {
            _rivalBadge = null;
            if (PeerMainHere && _session != null) RivalSubmit(_level.Id, Mathf.Min(_session.State.Score, LevelScores.MaxScore));
            if (!_rivalOn || _rival == null || _session == null || _level == null) return;
            string id = _level.Id;
            int score = Mathf.Min(_session.State.Score, LevelScores.MaxScore);
            var m = _save.Data.meta;
            bool beat = score >= _rival.Average;
            bool paid = false;
            if (beat && !m.rivalBeat.Contains(id))
            {
                m.rivalBeat.Add(id);
                m.ingots += RivalBoard.BeatGold;
                _save.Save();
                paid = true;
                GameAnalytics.Log("rival_beat", ("level_id", id), ("score", score), ("average", _rival.Average), ("target", _rival.IsTarget ? 1 : 0));
            }
            RivalSubmit(id, score);
            // Zafer kartı rozeti ZPE ve taş ilerlemesiyle dolu: rakip sonucu ayrı bildirim (ödül + bölüm sırası).
            string rank = _rival.IsTarget ? null : Loc.F("rival.result.rank", Num(_rival.RankFor(score)), Num(_rival.Players + 1));
            string won = paid ? Loc.F(_rival.IsTarget ? "rival.target.won" : "rival.won", RivalBoard.BeatGold) : null;
            _rivalBadge = won == null ? rank : rank == null ? won : won + " " + rank;
            if (_rivalBadge != null && !_silentWin) _hud.ShowToast(_rivalBadge, 3.4f);
        }

        /// <summary>En iyi puan arttıysa sunucuya; yazılınca kayda (girişsiz/çevrimdışı sonraki kazanımda yeniden denenir).</summary>
        private void RivalSubmit(string id, int score)
        {
            var svc = LevelScoreService;
            if (svc == null || score <= RivalBoard.BestOf(_save.Data.meta.rivalBest, id)) return;
            svc.Submit(id, score, ok =>
            {
                if (!ok || !RivalBoard.SetBest(_save.Data.meta.rivalBest, id, score)) return;
                _save.Save();
                if (RivalCache.TryGetValue(id, out var b) && b != null) RivalCache.Remove(id); // sonraki açılışta taze tablo
            });
        }

        /// <summary>Hesap silinirken sunucudan silinecek bölüm kayıtları (bölüm kimlikleri; silme kodu okur).</summary>
        public static List<string> RivalAccountLevels = new List<string>();

        private void RivalBeforeAccountDelete()
        {
            var ids = new List<string>();
            foreach (var s in _save.Data.meta.rivalBest)
            {
                int bar = s == null ? -1 : s.IndexOf('|');
                if (bar > 0) ids.Add(s.Substring(0, bar));
            }
            RivalAccountLevels = ids;
        }

        private void RivalAfterAccountDelete()
        {
            _save.Data.meta.rivalBest.Clear(); // yeni hesapla yeniden yazılsın
            _save.Save();
            RivalCache.Clear();
            RivalAccountLevels = new List<string>();
        }
    }
}
