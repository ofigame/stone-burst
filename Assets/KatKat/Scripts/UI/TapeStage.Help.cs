using System;
using KatKat.Levels;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2027-01-01 oyuncu tutma (kullanıcı: "Evet, ekle"): aynı bölümde üst üste kaybedene karşılıksız yardım. 2. kayıptan sonra her
    /// denemenin başında ilk doğru hamle gösterilir; tam 3. kayıptan sonraki denemede bir kez +2 hamle. Tahta ve HUD değişmez:
    /// mevcut öğretici el ve araç yazı satırı kullanılır. Kayıp sayısını denetleyici tutar (<see cref="Losses"/>).
    /// </summary>
    public sealed partial class TapeStage
    {
        public const int HintAfter = 2, GiftAfter = 3, GiftMoves = 2;
        /// <summary>Henüz geçilmemiş bölümdeki kayıp sayısı.</summary>
        public Func<int, int> Losses;
        /// <summary>(bölüm, "hint" | "moves"): yardım verildi (ölçüm).</summary>
        public Action<int, string> Helped;
        /// <summary>Tek hamlede sökülen bant sayısı ≥ 3 / özel bant kullanıldı (true = Çapraz) (ölçüm).</summary>
        public Action<int, int> ComboMade;
        public Action<int, bool> SpecialUsed;

        private bool _helpDone, _helpHint;
        private string _helpText;

        /// <summary>Bölüm kurulunca (ilk bölümde bağlantılardan sonra denetleyici çağırır). Yinelenen çağrı etkisiz.</summary>
        public void ApplyHelp()
        {
            if (_helpDone || Losses == null || _lv == null) return;
            _helpDone = true;
            int n = Losses(_index);
            if (n < HintAfter) return;
            bool gift = n == GiftAfter && _lv.Limited && !_lv.Freeze;
            if (gift)
            {
                _st.GiftMoves = GiftMoves;
                RefreshHud(false);
                Sound?.Invoke("star-gain", 0f, 0.7f);
                Helped?.Invoke(_index, "moves");
            }
            _helpHint = _lv.Solution != null && _lv.Solution.Count > 0;
            if (_helpHint) Helped?.Invoke(_index, "hint");
            _helpText = gift ? "Hediye: +2 hamle" : _helpHint ? "İpucu: buradan başla" : null;
            if (_helpText != null) ToolSay(_helpText);
        }

        private void HelpReset() { _helpDone = _helpHint = false; _helpText = null; }

        /// <summary>İlk hamleyle biter; araç yazısı bu arada başka şey söylüyorsa ona dokunulmaz.</summary>
        private void HelpEnd()
        {
            _helpHint = false;
            if (_helpText == null) return;
            _helpText = null;
            if (!_cutMode && !_heatMode && !_extraArmed) ClearSay();
        }

        /// <summary>Çözümün ilk adımını gösterir (el + parlama; ters yönlü bantta ve fermuarda yalnız parlama/kıpırtı).</summary>
        private void HelpShow()
        {
            string id = _lv.Solution[0];
            if (id.StartsWith("ZIP:", StringComparison.Ordinal))
            {
                int z = _lv.Zippers.FindIndex(q => q.Id == id.Substring(4));
                if (z >= 0) ZipHintNudge(z);
                return;
            }
            int t = TapeRules.IndexOf(_lv, id);
            if (t < 0) return;
            if (!id.EndsWith("<", StringComparison.Ordinal)) ShowHand(t);
            Flash(t, 0.2f, 0.85f, 0.35f, 2);
        }

        /// <summary>Kayıp penceresinin açıklama satırı: sıradaki denemede verilecek yardım (yoksa null).</summary>
        private string NextHelpText()
        {
            if (Losses == null || _lv == null) return null;
            int n = Losses(_index) + (_lossPending ? 1 : 0);
            return n == GiftAfter && _lv.Limited ? "+2 hamle hediyen hazır!" : n == HintAfter ? "İpucun hazır!" : null;
        }

        /// <summary>Yakalama: hamle hakkı bitmiş gibi kayıp akışı.</summary>
        public void LoseForTest() { _st.Used = TapeRules.MoveCap(_lv, _st); LoseFlow(); }
        public bool HelpHintForTest => _helpHint;
        public int GiftForTest => _st.GiftMoves;
    }
}
