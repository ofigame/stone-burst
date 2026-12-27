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
