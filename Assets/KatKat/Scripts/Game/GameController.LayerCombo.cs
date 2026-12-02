using System.Collections.Generic;
using KatKat.Core;
using KatKat.UI;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-02 Katman kombosu (danışman belgesi "Layer Combo"; kullanıcı: "danışma belgesinde istediklerimi ana oyuna uyarla"):
    /// soyulan katman 5+ taşlık yeni bir grup oluşturursa tahta durunca o grup ışıldar ve kısa yazı çıkar ("Katman kombosu hazır!").
    /// Otomatik patlatma yok: oyuncu gruba kendisi dokununca tok ses, güçlü titreşim ve "Katman Kombosu!" övgüsü. İlk aşamada puan
    /// ya da ek güç yok. Ana bölümlerde ve Test listesinin ilk sürüm setinde (günlük, canlı maç, deneme setinde yok).
    /// </summary>
    public sealed partial class GameController
    {
        private HashSet<int> _comboGroup;
        private List<Coord> _comboPending;
        public int ComboReadyCount { get; private set; }
        public int ComboFiredCount { get; private set; }
        private bool _comboFiredNow;

        private bool LayerComboOn => _session != null && (_sessionKind == KatKat.Meta.SessionKind.Normal || _v1Test);

        /// <summary>TourOnAccepted'dan: önce bu hamle komboyu patlattı mı, sonra yeni kombo fırsatı oluştu mu.</summary>
        private void LayerComboOnAccepted(MoveResult r)
        {
            if (!LayerComboOn || r == null) return;
            var b = _session.State.Board;
            if (_comboGroup != null && r.Command.Type == CommandType.Tap)
            {
                bool hit = false; // kombo patlarsa kendi efekti oynar
                foreach (var c in r.TappedGroup) if (_comboGroup.Contains(b.Index(c.X, c.Y))) { hit = true; break; }
                if (hit)
                {
                    _comboFiredNow = true;
                    ComboFiredCount++;
                    _hud.ShowPraise(Loc.T("combo.fired"), 3);
                    ComboFiredFx(r.TappedGroup, r.Waves.Count > 0 && r.Waves[0].Cells.Count > 0 ? r.Waves[0].Cells[0].Removed : LayerColor.Coral);
                    if (!_sound.PlayV17("bomb-blast", -5f, 0.75f)) _sound.Play(Sfx.Boom);
                    Haptics.Strong();
                    GameAnalytics.Log("layer_combo", ("level_id", AnalyticsLevelId), ("group_size", r.TappedGroup.Count), ("move_index", _moveIndex));
                }
            }
            if (!_comboFiredNow) TapTierFx(r); // 2026-12-02 patlama tatmini kademeleri
            _comboFiredNow = false;
            if (_comboGroup != null) _board.HideIdleHint();
            _comboGroup = null;
            _comboPending = null;
            if (_session.State.IsTerminal) return;
            // Bu hamlede soyulan hücreler: yeni renk açıldı. Bunlardan birini içeren 5+ geçerli grup = kombo fırsatı.
            var peeled = new HashSet<int>();
            foreach (var w in r.Waves) foreach (var c in w.Cells) peeled.Add(b.Index(c.X, c.Y));
            List<int> best = null;
            foreach (var comp in GroupFinder.AllComponents(b))
            {
                if (comp.Count < RulesEngine.RocketGroupSize || (best != null && comp.Count <= best.Count)) continue;
                bool fresh = false;
                foreach (var i in comp) if (peeled.Contains(i)) { fresh = true; break; }
                if (!fresh) continue;
                if (RulesEngine.Validate(_session.State, Command.Tap(b.X(comp[0]), b.Y(comp[0])), out _) != RejectReason.None) continue;
                best = comp;
            }
            if (best == null) return;
            _comboGroup = new HashSet<int>(best);
            _comboPending = new List<Coord>();
            foreach (var i in best) _comboPending.Add(new Coord(b.X(i), b.Y(i)));
        }

        /// <summary>Tahta durunca (SetPhase Idle): fırsat varsa grup ışıldar (öğretici adımı sürerken değil).</summary>
        private void LayerComboOnIdle()
        {
            if (_comboPending == null || !LayerComboOn || _session.State.IsTerminal || Guiding) return;
            // 2026-12-02 (kullanıcı: "hatırlatıcıları kaldıralım … zevksiz oluyor"): grup ışıldamaz, yazı çıkmaz; oyuncu bulursa
            // patlatınca kombo kutlaması yine oynar (LayerComboOnAccepted).
            ComboReadyCount++;
            GameAnalytics.Log("layer_combo_ready", ("level_id", AnalyticsLevelId), ("group_size", _comboPending.Count));
            _comboPending = null;
        }
    }
}
