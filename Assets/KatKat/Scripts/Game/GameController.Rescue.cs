using KatKat.Meta;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Ana sayfa: Kurtarma Merkezi takımadalar haritası (yapımcı onayı 2026-12-31; ChatGPT P04). Yapılar gerçek SB Gold ile, yalnız
    /// KUR'a basınca kurulur; önce kayıt yazılır, sonra animasyon oynar. Zaferde ana sayfaya yalnız kurulabilecek yapı varsa dönülür.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>false: önceki ana sayfa (Kurtarma Panosu) geri gelir; kayıt etkilenmez.</summary>
        public static bool RescueHomeOn = true;

        /// <summary>Yakalama: geçilmiş sayılan bölüm (-1: gerçek kayıt).</summary>
        private int _mapTest = -1;
        /// <summary>Zafer penceresindeki KUR'a basıldı: harita onay kartı açık gelir.</summary>
        private bool _mapConfirm;

        /// <summary>Bölümün yıldızı: puan kaydından; kaydı olmayan (eski sürümde geçilmiş) bölüm 1.</summary>
        private int TapeStarsOf(int k)
        {
            if (!_save.Data.meta.trialDone.Contains(TapeId(k) + "#v1")) return 0;
            return Mathf.Max(1, BurstScore.StarsFor(BurstScore.Best(_save.Data.meta.burstBest, k)));
        }

        public int TapeStarTotal()
        {
            if (_mapTest >= 0) return _mapTest * 5 / 2;
            int n = 0;
            for (int k = 1; k <= TapeLevelCount; k++) n += TapeStarsOf(k);
            return n;
        }

        /// <summary>Kurulmuş projeler. Koy sahnesinde kurulmuş n parça, haritaya ilk geçişte sıranın ilk n projesi olarak ücretsiz taşınır.</summary>
        private bool[] MapBuilt()
        {
            var m = _save.Data.meta;
            if (!m.mapMoved)
            {
                for (int i = 0; i < Mathf.Min(m.rescueBuilt, 10); i++)
                {
                    string id = MapArt.Projects[MapArt.Order[i]].id;
                    if (!m.mapBuilt.Contains(id)) m.mapBuilt.Add(id);
                }
                m.mapMoved = true;
                _save.Save();
            }
            var built = new bool[MapArt.Projects.Length];
            for (int i = 0; i < built.Length; i++) built[i] = m.mapBuilt.Contains(MapArt.Projects[i].id);
            return built;
        }

        /// <summary>Şimdi kurulabilecek proje (sıradaki, eşiği açılmış, SB Gold yeten); yoksa -1.</summary>
        private int MapReady()
        {
            if (!RescueHomeOn || !TapeIsMain) return -1;
            int i = MapArt.Next(MapBuilt());
            return i >= 0 && TapeStreak() >= MapArt.Projects[i].level && Meta.ingots >= MapArt.Projects[i].gold ? i : -1;
        }

        /// <summary>KUR: sıra, eşik ve bakiye yeniden denetlenir; bedel ve kurulum aynı kayıtta yazılır (iki kez alınmaz).</summary>
        private bool MapBuy(int i)
        {
            if (i < 0 || i != MapReady()) return false;
            var p = MapArt.Projects[i];
            var m = Meta;
            m.ingots -= p.gold;
            m.mapBuilt.Add(p.id);
            m.mapGuided = true;
            m.mapSkip = "";
            _save.Save();
            GameAnalytics.Log("piece_built", ("piece", p.id), ("count", m.mapBuilt.Count), ("cost", p.gold), ("ingots_left", m.ingots));
            TopUpTestGold();
            return true;
        }

        /// <summary>Kazanılan denemeyi puanlar ve en iyi sonucu yazar (kaydı çağıran yapar). Dönen: denemenin yıldızı.</summary>
        private int RescueScore(int k, BurstScore.Run run, bool first)
        {
            var log = _save.Data.meta.burstBest;
            var res = BurstScore.Evaluate(run);
            var d = BurstScore.Merge(BurstScore.Best(log, k), first ? 0 : 1, res);
            if (d.PointsAdded > 0) BurstScore.SetBest(log, k, d.NewBest);
            GameAnalytics.Log("attempt_end", ("version", BurstScore.Version), ("level_number", k), ("m", run.Minimum), ("h", run.Budget), ("u", run.Used),
                ("active_ms", run.ActiveMs), ("target_ms", run.TargetMs), ("assisted", run.Assisted ? 1 : 0), ("total", res.Total),
                ("delta", d.PointsAdded), ("stars_delta", d.StarsAdded));
            return res.Stars;
        }

        /// <summary>Zafer penceresinin verisi: denemenin yıldızı, haritada sıradaki yapı ve kurulabilir mi (kayıttan ve ödülden sonra çağrılır).</summary>
        private void RescueWinInfo(TapeStage tape, int stars, bool first)
        {
            _mapConfirm = false;
            if (!RescueHomeOn || !TapeIsMain) return;
            tape.WinStars = stars;
            tape.WinPiece = MapArt.Next(MapBuilt());
            tape.WinLevel = TapeStreak();
            tape.BuildReady = () =>
            {
                int i = first ? MapReady() : -1;
                return i >= 0 && Meta.mapSkip != MapArt.Projects[i].id;
            };
            tape.BuildPressed = () => _mapConfirm = true;
            if (!tape.BuildReady()) return;
            GameAnalytics.Log("piece_ready", ("piece", MapArt.Projects[tape.WinPiece].id), ("level_number", tape.WinLevel), ("ingots", Meta.ingots));
            MapArt.Preload(MapBuilt());
        }

        private void WireRescue(RescueHome h)
        {
            h.Sound = _sound.Enabled;
            h.Buy = MapBuy;
            h.GoldNow = () => Meta.ingots;
            h.Play = () =>
            {
                // Kurulabilecek yapı varken oynamayı seçti: aynı yapı için zaferlerde yeniden yönlendirilmez.
                int i = MapReady();
                if (i >= 0 && Meta.mapSkip != MapArt.Projects[i].id) { Meta.mapSkip = MapArt.Projects[i].id; _save.Save(); }
                TapePlay(TapeCurrent());
            };
            h.Aquarium = ShowAquarium;
            h.Regions = () => { TapeMapKill(); _tapeFromMap = false; ShowTapeRegions(); };
            h.Settings = ShowSettings;
            h.Lives = () => ShowHeartsCard(null);
            h.Gold = ShowShop;
            h.Ranking = ShowRanking;
        }

        private RescueHome.State RescueState(int current)
        {
            var built = MapBuilt();
            if (_mapTest >= 0) // yakalama: o bölüme dek açılan yapılar kurulmuş, sırası gelen hazır
            {
                built = new bool[built.Length];
                foreach (int i in MapArt.Order) { if (MapArt.Projects[i].level >= _mapTest) break; built[i] = true; }
            }
            return new RescueHome.State
            {
                Lives = HeartCount, Gold = Meta.ingots, Stars = TapeStarTotal(), Built = built, Next = current,
                Completed = _mapTest >= 0 ? _mapTest : TapeStreak(), Confirm = _mapConfirm, Guide = !Meta.mapGuided && _mapTest < 0,
                AquaGold = _tapeMapAllResidents ? _tapeMapAquaGoldForTest : AquaGoldWaiting(),
            };
        }

        private void ShowRescueAt(RectTransform host, int current)
        {
            var h = RescueHome.Create(host);
            WireRescue(h);
            _tapeMap = h;
            h.Finished = () =>
            {
                // 2027-01-01: bildirim izni ilk kurulum sevincinden sonra bir kez; o girişte sandık açılmaz (tek pencere).
                if (Meta.mapBuilt.Count > 0 && AskNotifyOnce()) return;
                if (!_chest) TryDailyChest(); // günün sandığı kurulumdan sonra
            };
            h.Show(RescueState(current));
            _mapConfirm = false;
            RescueRankRefresh(h);
        }

        // ---- Sıralama (Burst Score) ----------------------------------------------------------------------------------------------------
        private static bool RescueRankOn => RescueHomeOn && TapeIsMain;

        /// <summary>Oyuncunun bant sonucu: puan = bölümlerin en iyi puanlarının toplamı (kaydı olmayan eski bölüm 400, 1 yıldız).</summary>
        private LeaderboardEntry RescueSelfEntry()
        {
            int score = 0, stars = 0, done = 0;
            for (int k = 1; k <= TapeLevelCount; k++)
            {
                int st = TapeStarsOf(k);
                if (st <= 0) continue;
                done++; stars += st; score += Mathf.Max(400, BurstScore.Best(_save.Data.meta.burstBest, k));
            }
            return new LeaderboardEntry { Name = Loc.T("rank.you"), IsSelf = true, Level = done, Stars = stars, Score = RankScore.Eligible(done) ? score : 0 };
        }

        private static int _rescueRank, _rescueRankScore = -1;
        private static float _rescueRankAt = -999f;

        /// <summary>Ana sayfadaki kupa: gerçek dünya sırası. Puan değişmediyse en çok dakikada bir sorulur; arada son bilinen sıra.</summary>
        private void RescueRankRefresh(RescueHome h)
        {
            if (_mapTest >= 0) return;
            h.SetRank(_rescueRank);
            if (_save.Data.rankResetPending) return;
            var self = RescueSelfEntry();
            if (self.Score <= 0 || self.Score == _rescueRankScore && Time.realtimeSinceStartup - _rescueRankAt < 60f) return;
            _rescueRankScore = self.Score; _rescueRankAt = Time.realtimeSinceStartup;
            Provider.Fetch(LeaderboardScope.World, DeviceCountry(), self, r =>
            {
                if (r == null || r.Status != LeaderboardStatus.Ready && r.Status != LeaderboardStatus.Empty) return;
                _rescueRank = (r.Self ?? self).Rank;
                if (_tapeMap is RescueHome now && now) now.SetRank(_rescueRank);
            });
        }

        // ---- Yakalama / test --------------------------------------------------------------------------------------------------------
        /// <summary>Yakalama: sıranın n. yapısı (0 tabanlı) kurulmaya hazır, öncekiler yerinde; n = Order.Length: hepsi kurulu.</summary>
        public RescueHome MapForTest(int n, int gold = 240, bool levelOpen = true)
        {
            _tapeMapAllResidents = true; _tapeMapAquaGoldForTest = 0;
            var m = Meta;
            m.mapMoved = true; m.mapBuilt.Clear(); m.ingots = gold; m.dailyChestLast = DailyToday; m.trialDone.Clear();
            for (int i = 0; i < n; i++) m.mapBuilt.Add(MapArt.Projects[MapArt.Order[i]].id);
            int need = n < MapArt.Order.Length ? MapArt.Projects[MapArt.Order[n]].level - (levelOpen ? 0 : 1) : MapArt.Projects[MapArt.Order[n - 1]].level;
            for (int k = 1; k <= need; k++) m.trialDone.Add(TapeId(k) + "#v1");
            ShowLevels();
            return (RescueHome)_tapeMap;
        }

        /// <summary>Kayıt örneği: 1. bölüm geçilmiş, 5 SB Gold; 2. bölüm gerçek akışla kazanılınca ilk iskele kurulabilir.</summary>
        public void RescueSeedForTest()
        {
            var m = _save.Data.meta;
            m.trialDone.Add(TapeId(1) + "#v1"); BurstScore.SetBest(m.burstBest, 1, 900);
            m.ingots = 5; m.rescueBuilt = 0; m.dailyChestLast = DailyToday;
        }

        public RescueHome RescueNowForTest => _tapeMap as RescueHome;
    }
}
