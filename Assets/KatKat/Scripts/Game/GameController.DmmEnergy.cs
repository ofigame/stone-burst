using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-13 Drop, Match &amp; Move prototipi (kullanıcı: "Sen karar ver"; ChatGPT özel taş ve enerji kuralları v1.0,
    /// Logs/oyun_yazarligi/ozel_tas_kurallari.md). Yalnız anında eşleşme bölümlerinde (LevelState.DmmRules; Test 20–22).
    /// <para>Enerji 2 ile başlar, en çok 6. Blok indirerek kurulan eşleşme: 3'lü +1, 4'lü ya da 2×2 +2, 5'li/L/T/artı +3, 6+ +4; aynı
    /// inişte ardından gelen her zincir eşleşmesi +1. Elle (kaydırarak) eşleşme +1, 6+ ise +2. Özel taş: roket +1, bomba +2, prizma +3;
    /// birleşimler roket+roket +2, roket+bomba +3, bomba+bomba +3, prizma+roket +4, prizma+bomba +4, prizma+prizma +6.</para>
    /// <para>Dizme aşamasında tahtadaki özel taşa dokunulabilir (blok hakkı harcamaz; patlama sürerken inen blok oturmaz).</para>
    /// <para>İşçi/yılan enerji harcaması henüz yok (prototip B).</para>
    /// </summary>
    public sealed partial class GameController
    {
        private int _dmmEnergy, _dmmChain;

        /// <summary>Testler: prototip enerjisi.</summary>
        public int DmmEnergy => _dmmEnergy;

        private bool DmmOn => _session != null && _session.State.DmmRules;

        private void DmmBegin()
        {
            _dmmChain = 0;
            _dmmEnergy = DmmOn ? (_level != null && _level.DmmEnergy > 0 ? Mathf.Min(_level.DmmEnergy, KatKat.UI.HudView.ProtoEnergyMax) : KatKat.UI.HudView.ProtoEnergyStart) : 0;
            if (DmmOn) _hud.SetDropEnergy(_dmmEnergy);
        }

        private void DmmEnergyAdd(int n)
        {
            if (!DmmOn || n <= 0) return;
            _dmmEnergy = Mathf.Min(KatKat.UI.HudView.ProtoEnergyMax, _dmmEnergy + n);
            _hud.SetDropEnergy(_dmmEnergy);
        }

        /// <summary>Blok indirerek kurulan eşleşmenin enerjisi (biçime göre); aynı inişte sonraki zincirler +1.</summary>
        private void DmmEnergyDropMatch(BoardState b, List<int> group)
        {
            if (!DmmOn) return;
            int run = LineMatch.LongestRun(b, group);
            bool cross = LineMatch.Crossing(b, group);
            int e = run >= 6 || group.Count >= 6 ? 4 : run >= 5 || cross ? 3 : run >= 4 || LineMatch.Square(b, group) ? 2 : 1;
            DmmEnergyAdd(_dmmChain > 0 ? 1 : e);
            _dmmChain++;
        }

        private static int DmmSpecialEnergy(SpecialKind k)
        {
            k = k.Single();
            return k == SpecialKind.Rainbow ? 3 : k == SpecialKind.Bomb ? 2 : k.IsRocket() ? 1 : 0;
        }

        private static int DmmComboEnergy(SpecialKind a, SpecialKind b)
        {
            a = a.Single(); b = b.Single();
            bool ra = a.IsRocket(), rb = b.IsRocket(), pa = a == SpecialKind.Rainbow, pb = b == SpecialKind.Rainbow;
            if (pa && pb) return 6;
            if (pa || pb) return 4;
            if (ra && rb) return 2;
            return 3; // roket+bomba, bomba+bomba
        }

        private SpecialKind DmmKindAt(int x, int y)
        {
            var b = _session?.State.Board;
            return b != null && b.InBounds(x, y) && b[x, y].Active ? b[x, y].Special : SpecialKind.None;
        }

        /// <summary>Dokunuş kabul edildi: özel taşsa enerjisi.</summary>
        private void DmmEnergyOnTap(SpecialKind pressed)
        {
            if (!DmmOn || pressed == SpecialKind.None || pressed == SpecialKind.Shovel) return;
            DmmEnergyAdd(DmmSpecialEnergy(pressed));
        }

        /// <summary>Kaydırma kabul edildi: özel taş(lar) varsa onların, yoksa elle eşleşmenin enerjisi.</summary>
        private void DmmEnergyOnSwap(SpecialKind a, SpecialKind b, MoveResult r)
        {
            if (!DmmOn) return;
            bool sa = a != SpecialKind.None && a != SpecialKind.Shovel, sb = b != SpecialKind.None && b != SpecialKind.Shovel;
            if (sa && sb) DmmEnergyAdd(DmmComboEnergy(a, b));
            else if (sa || sb) DmmEnergyAdd(DmmSpecialEnergy(sa ? a : b));
            else DmmEnergyAdd(r.TappedGroup.Count >= 6 ? 2 : 1);
        }

        private static void DmmNeighbor(int x, int y, int dir, out int nx, out int ny)
        {
            nx = x + (dir == 0 ? 1 : dir == 2 ? -1 : 0);
            ny = y + (dir == 1 ? 1 : dir == 3 ? -1 : 0);
        }

        /// <summary>Dizme aşamasında tahtadaki özel taşa dokunuş: ateşlenir (blok hakkı ve hamle harcamaz). Ateşlendiyse true.</summary>
        private bool DmmTapSpecialWhileDropping(int x, int y)
        {
            if (!DropInstantOn) return false;
            var s = _session.State;
            var k = DmmKindAt(x, y);
            if (k == SpecialKind.None || k == SpecialKind.Shovel || s.Board[x, y].HasCover) return false;
            if (_specialMoving || _bombPending || _crateStrikes > 0) return false;
            bool popped;
            s.DropFilled = true;
            try { popped = DropFreePress(x, y); }
            finally { s.DropFilled = false; }
            _hud.SetMoves(_instantLeft);
            if (!popped) return false;
            DmmEnergyOnTap(k);
            if (KatKat.Board3D.Board3DBridge.IsOn) KatKat.Board3D.Board3DBridge.Instance.Renderer.HideDropPreview();
            _pvKey = null;
            return true;
        }

        /// <summary>Testler: dizme aşamasında tahtadaki ilk özel taşın hücresi (yoksa -1).</summary>
        public int DmmFirstSpecialCell()
        {
            var b = _session.State.Board;
            for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].HasSpecial && b[i].Special != SpecialKind.Shovel) return i;
            return -1;
        }
    }
}
