using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-05 blok indirme suyu (kullanıcı: "taşlar dizildikten sonra yukarıda blokların geldiği yerden tahtamıza su dolacak. İlk
    /// dolmaya başlaması ise taşların patlatılmaya başlaması. … blok üretme merkezi su tankı olacak ve oyun tahtamızın üst border kısmı
    /// tıpkı bir şelale gibi su boşaltacak … Boşalan alanlar su dolacak. Bitişik taşların arasına su girmeyecek. Ve görevimiz taşları
    /// patlatarak alt taraftan suyu tahliye etmek"; "Kayıp olmayacak su tepeye ulaşınca akma o an duracak / Görev su tahliyesi olsun").
    /// <para>Kural <see cref="DropWater"/>'da. Burada: bölüm kurulumu (görev, tank), ilk patlamada akışın başlaması, tahta ve HUD'a
    /// aktarım, kazanç (görev kadar tahliye) ve kayıp (hamle bitti, su durdu, görev eksik).</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Tank = görev (2026-12-05, kullanıcı: "görev olarak suyun tamamı boşaltılmalı"): tanktaki suyun hepsi tahliye edilir.</summary>
        public const float TankScale = 1f;
        private DropWater _water;
        private float _waterSettle;

        /// <summary>Su bölümü mü (test: 2, 6, 9).</summary>
        public bool DropWaterOn => _water != null;
        public DropWater DropWaterState => _water;

        private void DropWaterBegin()
        {
            _water = null;
            _waterSettle = 0f;
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            r?.ClearWater();
            int goal = Drop3DActive && _level != null ? _level.DropWater : 0;
            _hud.DropWaterShow(goal);
            if (goal <= 0 || _session == null) return;
            var b = _session.State.Board;
            int tank = _level.DropWaterTank > 0 ? _level.DropWaterTank : Mathf.CeilToInt(goal * TankScale);
            _water = new DropWater(b.Width, b.Height, tank, tank) { Endless = true };
            // 2026-12-05 (kullanıcı: "hamle sınırı olmayacak … Oyuncu tamamen dikkati ile suyu tahliye etmeye uğraşacak"): su bölümünde
            // hamle sınırsız (sayaç gizli). Sonra (kullanıcı: "roketlerden dikey roket olmasın yatay roket ve prizma olsun"): özel taşlar
            // açık, roket hep yatay.
            var st = _session.State;
            st.MovesLeft = KatKat.Levels.LevelLoader.UnlimitedMoves;
            st.RowRocketsOnly = true;
            _hud.SetDropWater(_water.GoalLeft, 1f, false, true);
        }

        /// <summary>Su bölümünde taş renkleri görevden değil "dropColors"tan.</summary>
        private void DropWaterPalette()
        {
            if (_level == null || _level.DropColors.Count == 0) return;
            _dropPalette.Clear();
            foreach (var id in _level.DropColors)
                if (KatKat.Levels.ColorIds.TryParse(id, out var c) && !_dropPalette.Contains(c)) _dropPalette.Add(c);
        }

        /// <summary>Su adımı (patlatma aşamasında; ilk taş patlayınca akış başlar).</summary>
        private void DropWaterTick(float dt)
        {
            if (_water == null || _session == null) return;
            var s = _session.State;
            if (!s.DropFilled || s.DropTotal <= 0) return;
            if (!_water.Started && DropBlocks.Stones(s.Board) + _loose.Count < s.DropTotal)
            {
                _water.Started = true;
                _hud.ShowToast(Loc.T("drop.water.start"));
            }
            var b = s.Board;
            int w = b.Width, h = b.Height;
            var blocked = new bool[w * h];
            foreach (var o in _loose)
            {
                if (o.Y >= 0 && o.Y < h) blocked[o.Y * w + o.X] = true;
                if (o.P > 0f && o.Y + 1 >= 0 && o.Y + 1 < h) blocked[(o.Y + 1) * w + o.X] = true;
            }
            int drainedBefore = _water.GoalLeft;
            _water.Step(dt, (x, y) => b[x, y].Active && b[x, y].Layers.Count == 0 && !blocked[y * w + x]);
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            r?.SetWater(_water);
            bool pouring = false;
            foreach (var p in _water.PourCol) pouring |= p > 0f;
            float tank0 = Mathf.Max(1f, _water.TankCap);
            _hud.SetDropWater(_water.GoalLeft, _water.Tank / tank0, pouring, false, _water.Draining);
            if (_water.GoalLeft < drainedBefore) Haptics.Light();
        }

        /// <summary>
        /// Yargı: görev kadar su tahliye olunca kazanç; hamle bitince su durana kadar beklenir (en çok birkaç saniye), görev eksikse kayıp.
        /// null: su bölümü değil (normal yargı).
        /// </summary>
        private bool? DropWaterJudge(bool over, float dt)
        {
            if (_water == null) return null;
            if (_water.Done) { DropWin(); return false; }
            if (!over) { _waterSettle = 0f; return true; }
            _waterSettle += dt;
            if (_water.Draining || (_water.Moving && _waterSettle < 8f)) return true;
            DropLose();
            return false;
        }
    }
}
