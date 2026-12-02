using System.Collections.Generic;
using KatKat.Meta;
using KatKat.UI;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-03 rakip yarışı testi (Test listesi 13; kullanıcı: "o bölümü diğer oyuncuların ortalama performansını koyalım ve
    /// ortalamayı geçerse ödül alacağını bilsin. Ve sıralamasınıda gösterelim. Anlık dinamik … Kendisini ve önünde olan 2 kişiyi
    /// gösterelim"; "en doğru kararları ver ve başla"). Kararlar (docs/KARARLAR.md):
    /// <list type="bullet">
    /// <item>Ölçü bölüm puanı; tablo o bölümü kazananların puanları; ortalama kırpılmış ortalama (<see cref="RivalBoard"/>).</item>
    /// <item>Ana bölümler 11'den başlayarak sırayla (sıralamaya giriş eşiği 10); ana ilerlemeye, yıldıza, sıralamaya yazılmaz.</item>
    /// <item>Açılışta "ortalama X, geçersen +2 SB Gold" bilgisi; yıldız çubuğunda ortalama işareti; tahtanın üstünde canlı
    /// şerit (ortalama + öndeki iki kişi + oyuncu). Geçişte titreşim; ortalama geçilince işaret yeşil ve bilgi.</item>
    /// <item>Kazanınca: bölüm sırası rozeti, ortalama geçildiyse ödül satırında +2 SB Gold (testte verilmez, gösterilir).</item>
    /// <item>Sunucuda bölüm tablosu yok: örnek veri, ekranda "örnek veri" etiketli. Gerçek veri sonraki adım.</item>
    /// </list>
    /// </summary>
    public sealed partial class GameController
    {
        public const int RivalSlot = 12;
        public const int RivalFirstIndex = 10; // 11. bölüm
        private bool _rivalOn, _rivalPending;
        private RivalBoard _rival;
        private RivalStrip _rivalStrip;

        public RivalStrip RivalStripForTest => _rivalStrip;
        public RivalBoard RivalBoardForTest => _rival;
        /// <summary>Yakalama: zafer kartını doğrudan açar.</summary>
        public void RivalWonForTest() => RivalWon();

        /// <summary>Test listesinden ya da Devam ile: ana <paramref name="idx"/>. bölüm rakip yarışıyla.</summary>
        public void RivalPlay(int idx)
        {
            if (idx < 0 || idx >= _catalog.Count || _catalog.Levels[idx] == null) { ShowLevels(); ShowSet(); return; }
            _trialIndex = RivalSlot;
            _v1Slot = RivalSlot;
            _menu.Hide();
            _music.Leave();
            _hud.HidePanel();
            _levelIndex = idx;
            _nextKind = SessionKind.Custom;
            _v1Pending = true;
            _rivalPending = true;
            Begin(_catalog.Levels[idx], idx);
        }

        /// <summary>Begin başında (V1Prepare içinden).</summary>
        private void RivalPrepare()
        {
            _rivalOn = _rivalPending;
            _rivalPending = false;
            if (!_rivalOn) RivalClear();
        }

        /// <summary>Tahta kurulmadan: şeride yer (TankPrepare'den sonra).</summary>
        private void RivalReserve()
        {
            if (_rivalOn) _hud.ExtraTopReserve += RivalStrip.Height + 14f;
        }

        private void RivalClear()
        {
            if (_rivalStrip != null) UiFactory.Kill(_rivalStrip.gameObject);
            _rivalStrip = null;
            _rival = null;
            _hud.ClearScoreMarker();
        }

        /// <summary>Tahta kurulduktan sonra: tablo, çubuk işareti, şerit ve açılış bilgisi.</summary>
        private void RivalBegin()
        {
            if (!_rivalOn || _session == null) return;
            RivalClear();
            _rival = RivalBoard.Sample(_level.Id, _levelIndex + 1, _session.State.StarThresholds);
            if (!_rival.Usable) { _rival = null; return; }
            _hud.SetScoreMarker(_rival.Average, Loc.T("rival.avg.short"));
            _rivalStrip = RivalStrip.Create(_hud.SafeRoot, _rival, () => _hud.ScoreShown, () => _hud.TopReserveRef + 6f);
            _rivalStrip.Passed += n => { Haptics.Light(); };
            _rivalStrip.AverageCrossed += on =>
            {
                _hud.ScoreMarkerReached(on);
                if (!on) return;
                Haptics.Medium();
                _sound.Play(Sfx.Star);
                _hud.ShowToast(Loc.F("rival.beat", RivalBoard.BeatGold), 2.4f);
            };
            _hud.ShowToast(Loc.F("rival.intro", Num(_rival.Average), RivalBoard.BeatGold), 3.2f);
        }

        /// <summary>Yeniden başlatma: şerit baştan.</summary>
        private void RivalRestart()
        {
            if (!_rivalOn || _rivalStrip == null) return;
            _rivalStrip.ResetLive();
        }

        private static string Num(int v) => v.ToString("N0", new System.Globalization.CultureInfo("tr-TR"));

        /// <summary>Kazanınca: sıra rozeti, ödül satırı; Devam sıradaki ana bölüm.</summary>
        private void RivalWon()
        {
            int idx = _levelIndex;
            int score = _session.State.Score;
            int nextIdx = idx + 1;
            NextLevelPreviewView.Data? preview = null;
            if (nextIdx < _catalog.Count && _catalog.Levels[nextIdx] != null)
                preview = new NextLevelPreviewView.Data(_catalog.Levels[nextIdx], ThemeDefinition.ForLevel(nextIdx), nextIdx + 1, false);
            _hud.ShowVictory(Loc.T("win.title"), _session.State.Goals, preview, EarnedStars,
                new HudView.PanelButton(Loc.T("btn.continue"), UiIcon.Play, true, () => RivalPlay(nextIdx)),
                new HudView.PanelButton(Loc.T("btn.replay"), UiIcon.Restart, false, () => RivalPlay(idx)));
            if (_rival == null) return;
            int rank = _rival.RankFor(score);
            bool beat = score >= _rival.Average;
            // Sıra: kazananlar arasında (kendisi dahil) kaçıncı.
            string badge = Loc.F("rival.result.rank", Num(rank), Num(_rival.Players + 1));
            if (beat) badge += " · +" + RivalBoard.BeatGold + " SB Gold"; // ui3 zafer kartında ödül satırı yok: rozette de
            _hud.SetResultBadge(badge);
            var items = new List<ResultPanel.Reward>();
            var star = PremiumArt.Get("icon_star") ?? ProceduralArt.StarSprite;
            if (star != null) items.Add(new ResultPanel.Reward(star, Num(score)));
            if (beat)
            {
                var ingot = MenuView.ShopArt("ingot");
                if (ingot != null) items.Add(new ResultPanel.Reward(ingot, "+" + RivalBoard.BeatGold));
            }
            _hud.PanelRewards(items);
        }
    }
}
