using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-04 blok indirme testi (Test 33, TrialType "drop3d"; kullanıcı: "Blok indirme oyunu yapıyoruz mevcut taşlarımız ile";
    /// tarayıcı demosu onaylandı: "tam olarak böyle"; "testeki 31. bölümün ışığını gölgelendirme tekniğini örnek alarak bu blok indirme
    /// test bölümünü yap"; "açı dik olacak").
    /// <para>Kurallar <see cref="DropBlocks"/>'ta. Oyun akarken (boşta, kart/menü kapalı) iki katlı şekilli blok belli aralıkla bir satır
    /// iner; her kat kendi engelinde durur. Blok oturunca tahta eşitlenir (3D tahta 2B yığınları aynalar). Oyuncu aynı renkte 3+ komşu
    /// üst taşı patlatır; üstteki taşlar aşağı oturur (kural motoru, LevelState.DropMode). Yeni blok sığmazsa kayıp.</para>
    /// <para>İnen taşlar tahtada değil, 3D çizicide ayrı taşlar (<see cref="BoardRenderer3D.SetFalling"/>); adımlar arası yumuşak iner.</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>İlk iniş aralığı (sn/satır), her blokla kısalır.</summary>
        public const float DropStartInterval = 0.5f, DropMinInterval = 0.22f, DropSpeedUp = 0.006f;

        private DropBlocks.Piece _dropPiece;
        private System.Random _dropRng;
        private readonly List<LayerColor> _dropPalette = new List<LayerColor>();
        private readonly List<BoardRenderer3D.FallingStone> _dropView = new List<BoardRenderer3D.FallingStone>();
        private float _dropT;
        private int _dropCount;
        private bool _dropLost;

        private bool Drop3DActive => _v1Test && _level?.TrialType == "drop3d";

        private float DropInterval => Mathf.Max(DropMinInterval, DropStartInterval - DropSpeedUp * _dropCount);

        private void DropBegin()
        {
            _dropPiece = null;
            _dropT = 0f;
            _dropCount = 0;
            _dropLost = false;
            DropShow();
            _hud.SetMovesLabel(Drop3DActive ? Loc.T("hud.blocks") : null);
            if (!Drop3DActive || _session == null) return;
            _dropRng = new System.Random(DropSeedOverride ?? System.Environment.TickCount);
            // Renkler: hedef renkleri + açılış tahtasındaki renkler.
            _dropPalette.Clear();
            foreach (var g in _session.State.Goals)
                if (g.Type == GoalType.CollectColor && !_dropPalette.Contains(g.Color)) _dropPalette.Add(g.Color);
            var b = _session.State.Board;
            for (int i = 0; i < b.Count; i++)
                foreach (var c in b[i].Layers)
                    if (!_dropPalette.Contains(c)) _dropPalette.Add(c);
            if (_dropPalette.Count == 0) { _dropPalette.Add(LayerColor.Coral); _dropPalette.Add(LayerColor.Purple); _dropPalette.Add(LayerColor.Blue); }
        }

        /// <summary>Testler ve yakalama: sabit tohum (null: zamana göre).</summary>
        public static int? DropSeedOverride;

        private void DropTick(float dt)
        {
            if (!Drop3DActive || _session == null || _dropLost) return;
            var s = _session.State;
            if (s.Status != GameStatus.Idle) { if (_dropPiece != null) { _dropPiece = null; DropShow(); } return; }
            if (CurrentPhase != Phase.Idle || _hud.PanelOpen || _menu.IsOpen || _hud.RuleCardOpen || _celebrating) return;
            _dropT += dt;
            float interval = DropInterval;
            while (_dropT >= interval)
            {
                _dropT -= interval;
                if (!DropStep()) return;
            }
            DropShow();
        }

        /// <summary>Bir iniş adımı; kayıpta false.</summary>
        private bool DropStep()
        {
            var s = _session.State;
            if (_dropPiece == null)
            {
                _dropPiece = DropBlocks.Spawn(s.Board, _dropRng, _dropPalette);
                if (_dropPiece == null) { DropLose(); return false; }
                _dropCount++;
                return true;
            }
            if (!DropBlocks.Step(s.Board, _dropPiece)) return true;
            _dropPiece = null;
            _board.Sync(s);
            _sound.Play(Sfx.Peel, 0, 0.55f);
            Haptics.Light();
            // Sayaç kalan bloğu sayar; son blok oturunca bölüm kazanılır.
            s.MovesLeft = Mathf.Max(0, s.MovesLeft - 1);
            _hud.SetMoves(s.MovesLeft);
            if (s.MovesLeft <= 0) { DropWin(); return false; }
            return true;
        }

        private void DropShow()
        {
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            if (r == null) return;
            _dropView.Clear();
            var p = _dropPiece;
            if (p != null && Drop3DActive && _session != null)
            {
                float frac = Mathf.Clamp01(_dropT / Mathf.Max(0.01f, DropInterval));
                frac = frac * frac * (3f - 2f * frac);
                for (int k = 0; k < DropBlocks.Layers; k++)
                {
                    float off = DropBlocks.CanFall(_session.State.Board, p, k) ? frac : 0f;
                    for (int i = 0; i < p.Count; i++)
                        _dropView.Add(new BoardRenderer3D.FallingStone { Row = p.Row[k] + p.Dy(i) + off, Column = p.Column + p.Dx(i), Layer = k, Color = p.Colors[k][i] });
                }
            }
            r.SetFalling(_dropView);
        }

        private void DropWin()
        {
            var s = _session.State;
            s.Status = GameStatus.Won;
            DropShow();
            _session.MarkVictoryRecorded();
            SetPhase(Phase.Ended);
            _celebrationScore = s.Score;
            StartCelebration();
        }

        private void DropLose()
        {
            _dropLost = true;
            _dropPiece = null;
            DropShow();
            _session.State.Status = GameStatus.LostNoLegalMoves;
            CancelBoosterMode();
            SetPhase(Phase.Ended);
            _sound.Play(Sfx.Boom);
            Haptics.Strong();
            _board.ShakeBoard(0.12f, 420f);
            _board.Later(450f, () => ShowLost(GameStatus.LostNoLegalMoves));
        }

        /// <summary>Kayıp kartı: bloklar en üste ulaştı; yalnız yeniden oyna.</summary>
        private void ShowDropLost()
        {
            var buttons = new List<HudView.PanelButton>
            {
                new HudView.PanelButton(Loc.T("btn.retry"), UiIcon.Restart, true, Restart),
            };
            _hud.ShowPanel(Loc.T("lose.drop.title"), Loc.T("lose.drop.body"), buttons.ToArray());
        }

        /// <summary>Testler: iniş adımlarını oyun akışı koşulları olmadan ilerletir (kayıpta durur).</summary>
        public void DropStepsForTest(int n)
        {
            for (int i = 0; i < n && !_dropLost && Drop3DActive && _session.State.Status == GameStatus.Idle; i++)
            {
                _dropT = 0f;
                if (!DropStep()) break;
            }
            DropShow();
        }

        public bool DropPieceActive => _dropPiece != null;
        public int DropBlockCount => _dropCount;
    }
}
