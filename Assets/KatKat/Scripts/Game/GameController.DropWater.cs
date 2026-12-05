using System.Collections.Generic;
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
            _hud.DropWaterShow(goal, goal > 0 && _level != null ? FlowKind(_level.DropFlow) : DropFlowKind.Water);
            if (goal <= 0 || _session == null) return;
            var b = _session.State.Board;
            int tank = _level.DropWaterTank > 0 ? _level.DropWaterTank : Mathf.CeilToInt(goal * TankScale);
            _water = new DropWater(b.Width, b.Height, tank, tank) { Endless = true };
            _water.Configure(FlowKind(_level.DropFlow));
            // 2026-12-05 (kullanıcı: "hamle sınırı olmayacak … Oyuncu tamamen dikkati ile suyu tahliye etmeye uğraşacak"): su bölümünde
            // hamle sınırsız (sayaç gizli). Sonra (kullanıcı: "roketlerden dikey roket olmasın yatay roket ve prizma olsun"): özel taşlar
            // açık, roket hep yatay.
            var st = _session.State;
            st.MovesLeft = KatKat.Levels.LevelLoader.UnlimitedMoves;
            st.RowRocketsOnly = true;
            _hud.SetDropWater(_water.GoalLeft, 1f, false, true);
        }

        private static DropFlowKind FlowKind(string id) =>
            id == "sand" ? DropFlowKind.Sand : id == "gravel" ? DropFlowKind.Gravel : id == "lava" ? DropFlowKind.Lava : DropFlowKind.Water;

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
                _hud.ShowToast(Loc.T(_water.Kind == DropFlowKind.Sand ? "drop.sand.start" : _water.Kind == DropFlowKind.Gravel ? "drop.gravel.start" : _water.Kind == DropFlowKind.Lava ? "drop.lava.start" : "drop.water.start"));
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
            // Lav soğudu: hücre kara taş olur (etkin değil: lav, taş ve blok giremez; zemin yerinde kalır, kara taşı lav çizer).
            foreach (int i in _water.NewRocks)
            {
                b[i].Active = false;
                _water.Rock[i] = true;
                _sound.Play(Sfx.ClipOpen, 0, 0.45f);
                Haptics.Light();
            }
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            r?.SetWater(_water);
            bool pouring = false;
            foreach (var p in _water.PourCol) pouring |= p > 0f;
            float tank0 = Mathf.Max(1f, _water.TankCap);
            _hud.SetDropWater(_water.GoalLeft, _water.Tank / tank0, pouring, false, _water.Draining);
            if (_water.GoalLeft < drainedBefore) Haptics.Light();
        }

        /// <summary>
        /// 2026-12-05 lav (onaylı tasarım: "Bu taş, bitişiğinde bir grup patlatılarak kırılır"): dokunuş patlamasından sonra, patlayan grubun
        /// bir hücresine yan yana ya da alt alta bitişik kara taşlar kırılır; hücre yeniden açılır, üstündeki taşlar düşer.
        /// </summary>
        private void DropLavaAfterPop(List<int> group)
        {
            if (_water == null || group == null || _water.Kind != DropFlowKind.Lava) return;
            var b = _session.State.Board;
            bool any = false;
            foreach (int g in group)
            {
                int gx = b.X(g), gy = b.Y(g);
                for (int d = 0; d < 4; d++)
                {
                    int x = gx + (d == 0 ? 1 : d == 1 ? -1 : 0), y = gy + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (!b.InBounds(x, y)) continue;
                    int i = b.Index(x, y);
                    if (!_water.Rock[i]) continue;
                    _water.Rock[i] = false;
                    b[i].Active = true;
                    any = true;
                    if (Board3DBridge.IsOn)
                    {
                        var at = Board3DBridge.Instance.CellWorld(x, y);
                        at.z = -1f;
                        KatKat.View.SnowFx.Puff(at, DropCellWorld());
                    }
                }
            }
            if (!any) return;
            _sound.Play(Sfx.ClipOpen, 0, 0.8f);
            Haptics.Light();
            DropLoosen();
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
