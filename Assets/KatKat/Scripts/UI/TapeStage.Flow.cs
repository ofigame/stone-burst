using System;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-24 (yapımcı: "can sistemini aktif et … ilk reklam 8. bölümde"): bölüm geçişleri denetleyiciden geçer. Gate hedef
    /// bölümü açmadan önce can ve reklam kontrolü yapar; Lost kayıpta, Abandon hamle yapılmış bölüm yarıda bırakılınca çağrılır.
    /// </summary>
    public sealed partial class TapeStage
    {
        /// <summary>(hedef bölüm, devam): denetleyici uygun görürse devam'ı çağırır.</summary>
        public Action<int, Action> Gate;
        public Action<int> Lost, Abandon;

        private bool _ended;

        private bool MidLevel => !_ended && _history.Count > 0;

        private void Go(int index)
        {
            CommitLoss();
            if (MidLevel) Abandon?.Invoke(_index);
            _ended = true; // ikinci kez cezalandırılmasın
            if (Gate != null) Gate(index, () => Load(index)); else Load(index);
        }

        private void Leave()
        {
            CommitLoss();
            if (MidLevel) Abandon?.Invoke(_index);
            Exit?.Invoke();
        }

        /// <summary>Yakalama: duraklatma ve süre doldu pencereleri.</summary>
        public void FreezeOutForTest() => FreezeOut();
    }
}
