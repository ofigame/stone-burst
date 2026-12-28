using System;
using KatKat.Levels;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-28 ödüllü reklam yerleşimleri (kullanıcı: "daha çok reklam izlemeliyiz ama bıktırmadan"; hepsi oyuncunun seçimi):
    /// hamle bitince +5 hamle (denemede bir kez, kayıp ve kalp ancak oyuncu vazgeçince yazılır), stok 0 araç penceresinde 1 ücretsiz
    /// araç (günlük sınır denetleyicide), ilk kazanmada +SB Gold. Reklam yoksa pencere açık kalır, açıklama satırı bilgi verir.
    /// </summary>
    public sealed partial class TapeStage
    {
        /// <summary>(yer, sonuç): ödüllü reklam; true = ödül hak edildi (GameController bağlar).</summary>
        public Action<string, Action<bool>> Rewarded;
        /// <summary>Yerleşimin bugünkü sınırı dolmadı mı.</summary>
        public Func<string, bool> AdAllowed;
        /// <summary>(miktar, neden): SB Gold ekle ve kaydet.</summary>
        public Action<int, string> GrantGold;
        /// <summary>Bu kazanmada reklamla verilecek SB Gold (0: teklif yok). Won çağrısında denetleyici belirler.</summary>
        public int WinGoldOffer;
        /// <summary>(yer, sonuç): ödüllü geçiş reklamı; true = ödül hak edildi. Yoksa <see cref="Rewarded"/> kullanılır.</summary>
        public Action<string, Action<bool>> RewardedInterstitial;
        /// <summary>Bu kazanmada ödüllü geçiş reklamı: kazanma penceresinde geri sayım, süre dolunca kendiliğinden başlar.</summary>
        public bool WinAutoAd;
        public const int AutoAdSeconds = 5;

        public const int AdReviveMoves = 5;
        private bool _lossPending, _adBusy;

        /// <summary>Hamle hakkı bitti (kilitlenme değil), bu denemede reklamla devam edilmedi, reklam bağlı.</summary>
        private bool CanAdRevive => Rewarded != null && _lv != null && _lv.Limited && !_lv.Freeze && _st.AdMoves == 0
            && _st.Used >= TapeRules.MoveCap(_lv, _st) && !TapeRules.Won(_lv, _st) && (AdAllowed == null || AdAllowed("tape_moves"));

        /// <summary>Bekleyen kaybı yazar (kayıt + kalp); ikinci çağrı etkisiz.</summary>
        private void CommitLoss()
        {
            if (!_lossPending) return;
            _lossPending = false;
            LogEnd("kaybetti");
            Lost?.Invoke(_index);
        }

        /// <summary>Ödüllü reklam düğmesi: çift dokunuş korumalı; reklam yoksa info satırına bilgi.</summary>
        private void AdOffer(SatinPanel p, string placement, string infoId, Action reward)
        {
            if (_adBusy || Rewarded == null) return;
            _adBusy = true;
            Rewarded(placement, ok =>
            {
                _adBusy = false;
                if (ok) { reward(); return; }
                if (p != null) p.SetText(infoId, Loc.Auto("Reklam şu an hazır değil. Biraz sonra dene."));
            });
        }

        /// <summary>
        /// Ödüllü geçiş reklamı geri sayımı (2026-12-28): açıklama satırında "Bonus reklam N sn sonra · Geç". Satıra dokunmak
        /// vazgeçer; reklam düğmesi hemen izletir; pencere kapanırsa (Sonraki/Harita) iptal. Süre dolunca reklam başlar, izlenirse
        /// <paramref name="reward"/>. Reklam yoksa sessizce eski satıra döner, isteğe bağlı reklam düğmesi kalır.
        /// </summary>
        private void AutoAdCountdown(SatinPanel p, string infoId, string infoBack, string placement, Action reward)
        {
            bool live = true;
            int left = AutoAdSeconds;
            void Show() => p.SetText(infoId, Loc.AutoF("Bonus reklam {0} sn sonra · Geç", left.ToString()));
            void Stop() { if (!live) return; live = false; if (p && _satin == p) p.SetText(infoId, infoBack); }
            bool Alive() => live && p && _satin == p && !_adBusy && WinGoldOffer > 0;
            Show();
            p.Click(infoId, () => { Sound?.Invoke("ui-button", 0f, 1f); Stop(); }, null, 90f);
            _autoAdStop = Stop;
            void Step()
            {
                if (!Alive()) { live = false; return; }
                left--;
                if (left > 0) { Show(); After(1f, Step); return; }
                Stop();
                var run = RewardedInterstitial ?? Rewarded;
                if (run == null) return;
                _adBusy = true;
                run(placement, ok =>
                {
                    _adBusy = false;
                    if (ok && p && _satin == p) reward();
                });
            }
            After(1f, Step);
        }

        private Action _autoAdStop;

        private void AdRevive()
        {
            if (!_lossPending) return;
            _lossPending = false;
            _st.AdMoves = AdReviveMoves;
            _ended = false;
            if (_satin != null) _satin.Close(CloseSheet); else CloseSheet();
            if (_peek != null) foreach (var pc in _peek) pc?.Hold("normal", "calm");
            Sound?.Invoke("star-gain", 0f, 0.8f);
            Haptic?.Invoke(1);
            PlusFlight();
            RefreshHud(true);
            LogAct("AD_MOVES");
        }

        public bool AdReviveForTest() { if (!CanAdRevive || !_lossPending) return false; AdRevive(); return true; }
        public bool LossPendingForTest => _lossPending;
    }
}
