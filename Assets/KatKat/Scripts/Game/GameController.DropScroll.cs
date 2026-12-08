using KatKat.Board3D;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-08 kayan tahta (kullanıcı: "görünen satır kadar birde kayarak gelen satır olacak hani görünen satırın 2 katı olacak toplam
    /// satır. Hazır gelen satırların üzerine dolan her satırdan sonra ekran 1 satır aşağıya kayacak. En son satır dolunca ekran aşağıya
    /// kayıp ilk dolan satırlara konumlanacak ve patlatmalar oldukça yukarıdan taşlar aşağıya inecek"; "tıpkı animasyondaki gibi").
    /// <para>Bölüm dosyasında <c>dropView</c> varsa tahta o kadar satır görünür, toplam yükseklik iki katıdır. Dizme aşamasında alttan
    /// tamamen dolan her yeni satırda pencere bir satır yukarı kayar (taşlar ekranda aşağı iner); en yüksek taşın üstünde blok için yer
    /// kalmazsa da kayar. Bloklar pencerenin tepesinden doğar. Tahtanın en üst satırına taş varınca dolum biter, boşluklar dolar, taşlar
    /// oturunca pencere dibe döner. Patlatma aşamasında pencere dipte sabit; kırılan taşların yerine üstteki (görünmeyen) taşlar iner.
    /// Kendiliğinden kırılış, roket ateşi ve "kaydırma kaldı mı" yalnız görünen satırlara bakar.</para>
    /// </summary>
    public sealed partial class GameController
    {
        public const float DropScrollSpeed = 3f, DropScrollBackSpeed = 9f;

        private int _viewT, _viewFull0;
        private float _viewF;
        private bool _stacksPlaced;

        /// <summary>Görünen satır sayısı (0: kayan tahta değil).</summary>
        private int DropViewRows
        {
            get
            {
                if (!Drop3DActive || _level == null || _session == null) return 0;
                int v = _level.DropView, h = _session.State.Board.Height;
                return v > 0 && v < h ? v : 0;
            }
        }

        /// <summary>Pencerenin en üst satırı (hedef); kayan tahta değilse 0. Blok buradan doğar, kırılış buradan aşağısına bakar.</summary>
        private int DropTopRow => DropViewRows > 0 ? _viewT : 0;

        /// <summary>Pencere hedefine varmadı (dönüşte kırılış bekler).</summary>
        private bool DropScrollBusy => DropViewRows > 0 && Mathf.Abs(_viewF - _viewT) > 0.01f;

        /// <summary>Testler: pencerenin üst satırı (kesirli) ve hedefi.</summary>
        public float DropViewTopForTest => _viewF;
        public int DropViewTargetForTest => _viewT;

        private void DropScrollBegin()
        {
            int vr = DropViewRows;
            var b = _session.State.Board;
            _viewT = vr > 0 ? b.Height - vr : 0;
            _viewF = _viewT;
            _stacksPlaced = false;
            _board.VisRowTop = 0; _board.VisRowBottom = -1;
            _viewFull0 = DropFullRows(b);
            var br = Board3DBridge.IsOn ? Board3DBridge.Instance : null;
            if (br == null || br.Renderer == null) return;
            br.Renderer.ViewRows = vr;
            br.Renderer.ViewTop = _viewF;
            br.RefitNow();
        }

        /// <summary>Oturmuş en yüksek taşın / kasanın satırı (yoksa tahta yüksekliği).</summary>
        private static int DropStackTop(BoardState b)
        {
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    var c = b[x, y];
                    if (c.Active && !c.CrateFixed && (c.Layers.Count > 0 || DropBlocks.Solid(c))) return y; // ortadaki sabit kasa adası yığın sayılmaz
                }
            return b.Height;
        }

        /// <summary>Alttan art arda tamamen dolu satır sayısı (taş ya da kasa; etkin olmayan hücre dolu sayılır).</summary>
        private static int DropFullRows(BoardState b)
        {
            int n = 0;
            for (int y = b.Height - 1; y >= 0; y--)
            {
                for (int x = 0; x < b.Width; x++)
                {
                    var c = b[x, y];
                    if (c.Active && c.Layers.Count == 0 && !DropBlocks.Solid(c)) return n;
                }
                n++;
            }
            return n;
        }

        private void DropScrollTick(float dt)
        {
            int vr = DropViewRows;
            if (vr <= 0) return;
            var s = _session.State;
            var b = s.Board;
            int bottom = b.Height - vr;
            if (s.DropFilled)
            {
                // Son satır doldu: boşlukları dolduran taşlar oturunca pencere dibe (ilk dolan satırlara) döner.
                if (_loose.Count == 0) _viewT = bottom;
            }
            else
            {
                // 2026-12-08 (kullanıcı: "Bloklar sırasında ekranın aşağı inmesi bir sıranın dolması ile oluyordu onun yerine eğer herhangi
                // bir yığın ekranın yarısını geçerse o zaman insin satır"): en yüksek yığının tepesi pencerenin orta çizgisini geçtikçe pencere
                // satır satır kayar (blok tepeye sığmazsa DropScrollMakeRoom da kaydırır).
                int top = DropStackTop(b);
                int want = top < b.Height ? Mathf.Clamp(top - vr / 2, 0, bottom) : bottom;
                if (want < _viewT) _viewT = want;
            }
            s.DropViewTop = s.DropFilled ? _viewT : 0;
            _board.VisRowTop = _viewT; _board.VisRowBottom = _viewT + vr - 1;
            float was = _viewF;
            _viewF = Mathf.MoveTowards(_viewF, _viewT, (s.DropFilled ? DropScrollBackSpeed : DropScrollSpeed) * dt);
            if (Board3DBridge.IsOn && Board3DBridge.Instance.Renderer != null) Board3DBridge.Instance.Renderer.ViewTop = _viewF;
            if (_viewF != was || !_stacksPlaced) { _stacksPlaced = true; _board.ReplaceStacks(); }
        }

        /// <summary>Blok pencerenin tepesine sığmadı: pencere bir satır kayabiliyorsa kayar (true), dolum sürer.</summary>
        private bool DropScrollMakeRoom()
        {
            if (DropViewRows <= 0 || _viewT <= 0) return false;
            _viewT--;
            return true;
        }
    }
}
