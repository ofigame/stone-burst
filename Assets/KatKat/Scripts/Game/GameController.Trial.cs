using System.Collections.Generic;
using KatKat.Levels;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Test listesi ve ana oyunun kural satırları, uzun basışla yığın görünümü.
    /// 2026-12-03 (kullanıcı: "test menümüzdeki tüm testleri ve oyunda olmayan yeniliklerin testlerini oyundan tamamen
    /// kaldırıyorsun"): eski Deneme seti, Konsept seti, Lab bölümleri ve 13 test silindi. Liste: yeni katmanlı taş dizilimi
    /// (10 bölüm, <see cref="V1Level"/>). Liste boşken haritada Test düğmesi görünmez.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Test listesindeki bölüm sayısı (0: düğme gizli).</summary>
        public static readonly int PilotCount = DropCount + PlatformLevels + GlassLevels + TideLevels; // + 2026-12-21 Home Tide (TideSlot…) // + 2026-12-20 Cam Atlas 1–10 (GlassSlot…) // + platform bölümleri (PlatformSlot…)
        private readonly LevelData[] _pilots = new LevelData[PilotCount];
        private int _trialIndex = -1;

        public int TrialIndex => _trialIndex;

        public LevelData Trial(int i)
        {
            if (i < 0 || i >= PilotCount) return null;
            return _pilots[i] ?? (_pilots[i] = V1Level(i));
        }

        public bool TrialDone(int i) => Trial(i) is LevelData d && _save.Data.meta.trialDone.Contains(d.Id + "#v1");

        /// <summary>Haritadaki Test düğmesi: test listesi (modal).</summary>
        public void ShowPilots() => ShowSet();

        private void ShowSet()
        {
            _bgPick = -1; // ui3: menüden yeni girişte oyun zemini yeniden seçilir
            var items = new List<MenuView.TrialItem>();
            // 2026-12-20 (kullanıcı: "testte sadece bu 20 bölüm olsun. Eski test bölümlerini kaldır"): listede yalnız Cam Atlas 1–20.
            // 2026-12-21 (kullanıcı: "hemen test etmek istiyorum"): Home Tide listenin başında, ardından Cam Atlas 1–20.
            var order = new List<int>();
            for (int i = TideSlot; i < PilotCount; i++) order.Add(i);
            for (int i = GlassSlot; i < TideSlot; i++) order.Add(i);
            foreach (int i in order)
            {
                var d = Trial(i);
                if (d == null) continue;
                items.Add(new MenuView.TrialItem
                {
                    Index = i, Title = TrialTitle(d), Intro = Loc.T(i >= TideSlot ? "trial.intro.tide" : i >= GlassSlot ? "trial.intro.glass" : i == PlatformSlot ? "trial.intro.platform" : i == PlatformSlot + 1 ? "trial.intro.platform.bridge" : i >= PlatformSlot + 2 ? "trial.intro.platform.escape" : "trial.intro." + d.TrialType), Rules = new List<string>(d.Rules), Done = TrialDone(i), Boss = d.TrialType == "boss",
                });
            }
            _menu.ShowTrials(items, StartV1);
        }

        public static string TrialTitle(LevelData d) => d.TrialType == "drop3d" ? Loc.T("board3d.title." + d.Title, d.Title) : d.TrialType == "line3d" ? d.Title : Loc.T("trial.type." + d.TrialType, d.Title);

        private List<HudView.RuleLine> RuleLines(LevelData d)
        {
            var list = new List<HudView.RuleLine>();
            foreach (var r in d.Rules)
            {
                string text = Loc.T("trial.rule." + r);
                if (r == "exact") text = Loc.F("trial.rule.exact", d.MoveLimit);
                list.Add(new HudView.RuleLine { Rule = r, Text = text });
            }
            return list;
        }

        // ---- Uzun basış: katman görünümü (v8: bütün oturumlarda; dokunuş bırakınca) --------------------------

        public const float PeekHoldSeconds = 0.42f;
        private bool _pressPending;
        private int _pressX, _pressY;
        private float _pressAt;
        private bool _peeking;

        /// <summary>Dokunuş bırakınca çalışır; basılı tutulursa katmanlar görünür ve dokunuş iptal olur.</summary>
        private bool TrialHandlePress(Vector2 screenPos, int x, int y)
        {
            // v8 (kullanıcı onayı 2026-11-08): ana oyunda ve günlükte de (dokunuş bırakınca çalışır).
            if (_session == null || CurrentPhase == Phase.Targeting || _traySlot >= 0) return false;
            _pressPending = true;
            _pressX = x; _pressY = y;
            _pressAt = Time.unscaledTime;
            _peeking = false;
            return true;
        }

        private void TrialTickPress()
        {
            if (!_pressPending) return;
            bool down = Input.touchCount > 0 ? Input.GetTouch(0).phase != TouchPhase.Ended && Input.GetTouch(0).phase != TouchPhase.Canceled : Input.GetMouseButton(0);
            if (down)
            {
                if (!_peeking && Time.unscaledTime - _pressAt >= PeekHoldSeconds)
                {
                    _peeking = true;
                    var cell = _session.State.Board[_pressX, _pressY];
                    var screen = _cam.WorldToScreenPoint(_board.CellCenter(_pressX, _pressY));
                    _hud.ShowStackPeek(screen, cell.Layers);
                }
                return;
            }
            _pressPending = false;
            if (_peeking) { _peeking = false; _hud.HideStackPeek(); return; }
            OnCellPressed(_pressX, _pressY);
        }

        /// <summary>Test: yığın görünümünü doğrudan aç/kapat.</summary>
        public void PeekForTest(int x, int y, bool on)
        {
            if (!on) { _hud.HideStackPeek(); return; }
            var screen = _cam.WorldToScreenPoint(_board.CellCenter(x, y));
            _hud.ShowStackPeek(screen, _session.State.Board[x, y].Layers);
        }
    }
}
