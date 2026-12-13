using KatKat.Core;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-08 (kullanıcı: "İlk 10 bölümde zorunlu olmasın ama sonrasında buz ve kasa varsa onları temizlemek zorunlu olsun ama görev
    /// alanında bunlarda gösterilsinki oyuncu bilsin"): <see cref="DropClearFrom"/>. bölümden sonra (yılan ve işçi bölümleri hariç) tahtadaki
    /// bütün buz (bölümün kendi buzu ve inen bloklardan gelen) ve bütün kasalar kırılmadan bölüm kazanılmaz. İlk bölümlerde ikisi de
    /// zorunlu değil. Kayan tahtada yalnız görünen satırlar sayılır (gizli satırlara roket/prizma işlemez; inip görününce sayaca katılır).
    /// Kalan sayılar görev şeridinde renk görevlerinin yanında buz ve kasa kutusu olarak görünür.
    /// </summary>
    public sealed partial class GameController
    {
        public const int DropClearFrom = 10;

        private int _clearIceShown = -2, _clearCrateShown = -2;

        /// <summary>Bu bölümde buz ve kasa temizliği zorunlu mu.</summary>
        /// Akışlı bölümler (su, kum, çakıl, lav, kar) hariç: onlarda kazanç akış görevine bağlı (DropWaterJudge).
        public bool DropClearRule => Drop3DActive && _session != null && _dropLv > DropClearFrom && DropSnakeKind == 0 && DropWorkerKind == 0 && _water == null && (_level == null || _level.DropWater <= 0 && _level.DropCage <= 0);

        /// <summary>Kırılması gereken buzlu hücre sayısı (zorunlu değilse 0).</summary>
        public int DropIceNeed
        {
            get
            {
                if (!DropClearRule) return 0;
                var b = _session.State.Board;
                int n = 0;
                int top = _session.State.DropViewTop;
                for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].IceHitsRemaining > 0 && b.Y(i) >= top) n++;
                return n;
            }
        }

        /// <summary>Kırılması gereken kasa sayısı (zorunlu değilse 0).</summary>
        public int DropCrateNeed
        {
            get
            {
                if (!DropClearRule) return 0;
                var b = _session.State.Board;
                int n = 0;
                int top = _session.State.DropViewTop;
                for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].Crate > 0 && b[i].Dmm == 0 && b.Y(i) >= top) n++;
                return n;
            }
        }

        /// <summary>2026-12-08 dengeli buz: tahtada (inen taşlar dahil) aynı anda bulunacak buz + kasa hedefi; tools/drop-levels.js
        /// obstacleBudget ile aynı: görünen pencere hücrelerinin %30'u (1–10. bölüm) / %40'ı, en çok hamlenin %80'i, en az 4
        /// (kullanıcı: "Çokta azaltma ama").</summary>
        private int DropObstacleBudget()
        {
            if (_session == null) return 0;
            var s = _session.State;
            var b = s.Board;
            int view = DropViewRows > 0 ? DropViewRows : b.Height;
            float share = _dropLv <= DropClearFrom ? 0.3f : 0.4f;
            int budget = Mathf.RoundToInt(b.Width * view * share);
            int moves = s.DropTotal > 0 ? s.MovesLeft : _level != null ? _level.MoveLimit : 0;
            if (moves > 0 && moves < 9000) budget = Mathf.Min(budget, Mathf.RoundToInt(moves * 0.8f));
            return Mathf.Max(4, budget);
        }

        /// <summary>Tahtadaki buzlu ya da kasalı hücreler ve inmekte olan buzlu/kasalı taşlar.</summary>
        private int DropObstacleCount()
        {
            if (_session == null) return 0;
            var b = _session.State.Board;
            int n = 0;
            for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].Dmm == 0 && (b[i].IceHitsRemaining > 0 || b[i].Crate > 0)) n++;
            foreach (var o in _loose) if (o.Ice || o.Crate) n++;
            return n;
        }

        private bool DropClearDone => DropIceNeed == 0 && DropCrateNeed == 0;

        /// <summary>Görev şeridindeki buz ve kasa kutuları (kare başına; sayı değişince güncellenir).</summary>
        private void DropClearHud()
        {
            if (_hud == null) return;
            bool on = DropClearRule && _session.State.DropTotal > 0;
            int ice = on ? DropIceNeed : -1, crate = on ? DropCrateNeed : -1;
            if (DmmWorkerOn) crate = Mathf.Max(0, crate) + (_dmmCrateDone ? 0 : 1); // 2026-12-13 prototip B: görev kasası kutusu
            if (ice == _clearIceShown && crate == _clearCrateShown && _hud.DropClearChipsAlive) return;
            _clearIceShown = ice;
            _clearCrateShown = crate;
            _hud.DropClearGoals(ice, crate);
        }
    }
}
