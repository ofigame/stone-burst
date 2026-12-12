using System;
using System.Collections.Generic;

namespace KatKat.Core.Swipe
{
    /// <summary>
    /// Kenar borusu (kullanıcı 2026-12-13: "su boruları taşların altından değil, tahtanın kenarlarından borular ile gitsin").
    /// Boru tahtanın dışında; vananın yanındaki kenar hücrelerinde (tetik) kırılan taş ya da darbe alan engel vanaya dalga
    /// başına bir vuruş verir. Su kaynaktan ilk kapalı vanaya kadar dolar ve orada bekler; bütün vanalar açılınca her hamle
    /// RateWater birim su tahliyeye ulaşır ve su hedefine sayılır (vanayı açan hamle dahil).
    /// </summary>
    public sealed partial class SwEngine
    {
        private int[] _tapHp;
        private SwPos[][] _tapTrig;
        private SwPos[] _tapCell;
        private float[] _tapDist;
        private SwTap[] _tapLevel;

        public bool HasPipe => _tapHp != null;
        public int TapCount => _tapHp?.Length ?? 0;
        public int TapHp(int i) => _tapHp[i];
        public int TapMaxHp(int i) => _tapLevel[i].Hp;
        public SwTap TapAt(int i) => _tapLevel[i];
        public SwPos TapCell(int i) => _tapCell[i];
        public IReadOnlyList<SwPos> TapTriggers(int i) => _tapTrig[i];
        /// <summary>Kaynaktan boru boyunca uzaklık (kenar hücresi adımı); vananın yeri.</summary>
        public float TapDistance(int i) => _tapDist[i];
        /// <summary>Kaynaktan tahliyeye boru uzunluğu (kenar adımı).</summary>
        public float PipeLength { get; private set; }

        /// <summary>Su cephesi: ilk kapalı vananın sırası; hepsi açıksa TapCount.</summary>
        public int PipeFront
        {
            get
            {
                if (_tapHp == null) return 0;
                for (int i = 0; i < _tapHp.Length; i++) if (_tapHp[i] > 0) return i;
                return _tapHp.Length;
            }
        }

        public bool PipeOpen => _tapHp != null && PipeFront >= _tapHp.Length;

        /// <summary>Kenar yeri → çevre konumu (sol-üst köşeden saat yönünde, kenar adımı).</summary>
        public float PerimeterPos(char side, int idx) => side switch
        {
            'T' => idx + 0.5f,
            'R' => Cols + idx + 0.5f,
            'B' => Cols + Rows + (Cols - 1 - idx) + 0.5f,
            _ => 2 * Cols + Rows + (Rows - 1 - idx) + 0.5f,
        };

        /// <summary>Kaynaktan boru yönünde uzaklık.</summary>
        public float PipeDistance(char side, int idx)
        {
            var p = Level.Pipe;
            float per = 2f * (Rows + Cols);
            float d = p.Ccw ? PerimeterPos(p.SrcSide, p.SrcIdx) - PerimeterPos(side, idx) : PerimeterPos(side, idx) - PerimeterPos(p.SrcSide, p.SrcIdx);
            d %= per; if (d < 0) d += per;
            return d;
        }

        public SwPos EdgeCell(char side, int idx) => side switch
        {
            'T' => new SwPos(0, idx),
            'R' => new SwPos(idx, Cols - 1),
            'B' => new SwPos(Rows - 1, idx),
            _ => new SwPos(idx, 0),
        };

        private void InitPipe(SwLevel lv)
        {
            if (lv.Pipe == null || lv.Pipe.Taps.Count == 0) return;
            var p = lv.Pipe;
            PipeLength = PipeDistance(p.OutSide, p.OutIdx);
            var taps = new List<SwTap>(p.Taps);
            taps.Sort((a, b) => PipeDistance(a.Side, a.Idx).CompareTo(PipeDistance(b.Side, b.Idx)));
            int n = taps.Count;
            _tapLevel = taps.ToArray();
            _tapHp = new int[n]; _tapTrig = new SwPos[n][]; _tapCell = new SwPos[n]; _tapDist = new float[n];
            for (int i = 0; i < n; i++)
            {
                var t = taps[i];
                _tapHp[i] = Math.Max(1, t.Hp);
                _tapDist[i] = PipeDistance(t.Side, t.Idx);
                if (_tapDist[i] >= PipeLength) throw new FormatException($"vana {t.Side}{t.Idx} kaynakla tahliye arasında değil");
                var c = EdgeCell(t.Side, t.Idx);
                if (!InBounds(c) || IsVoid(c.R, c.C)) throw new FormatException($"vana {t.Side}{t.Idx} tahtada değil");
                _tapCell[i] = c;
                var trig = new List<SwPos> { c };
                bool alongCols = t.Side == 'T' || t.Side == 'B';
                foreach (int d in new[] { -1, 1 })
                {
                    var q = alongCols ? new SwPos(c.R, c.C + d) : new SwPos(c.R + d, c.C);
                    if (InBounds(q) && !IsVoid(q.R, q.C)) trig.Add(q);
                }
                _tapTrig[i] = trig.ToArray();
            }
        }

        /// <summary>Hamle sonu boru adımı: tetik hücrelerine dokunan her dalga kapalı vanaya bir vuruş; açıksa su toplanır.</summary>
        private void PipeStep(SwTurn t)
        {
            if (_tapHp == null) return;
            var st = new SwPipeStep { HpBefore = (int[])_tapHp.Clone(), FrontBefore = PipeFront };
            for (int i = 0; i < _tapHp.Length; i++)
            {
                if (_tapHp[i] <= 0) continue;
                int hits = 0;
                foreach (var w in t.Waves)
                {
                    bool touched = false;
                    foreach (var c in w.Clears) if (IsTrig(i, c.P)) { touched = true; break; }
                    if (!touched) foreach (var h in w.Hits) if (IsTrig(i, h.P)) { touched = true; break; }
                    if (touched) hits++;
                }
                if (hits == 0) continue;
                _tapHp[i] = Math.Max(0, _tapHp[i] - hits);
                Score += ScoreObstacle;
            }
            st.HpAfter = (int[])_tapHp.Clone();
            st.FrontAfter = PipeFront;
            if (PipeOpen)
                for (int u = 0; u < Level.RateWater; u++)
                {
                    int g = TakeGoal(SwGoalKind.Water);
                    if (g < 0) break;
                    st.Units++; st.Goal = g;
                }
            st.GoalsAfter = new int[Goals.Count];
            for (int i = 0; i < Goals.Count; i++) st.GoalsAfter[i] = Goals[i].Remaining;
            t.Pipe = st;
        }

        private bool IsTrig(int i, SwPos p)
        {
            foreach (var q in _tapTrig[i]) if (q == p) return true;
            return false;
        }

        /// <summary>Sıradaki kapalı vananın tetik hücresine değen eşleşme mi (ipucu önceliği).</summary>
        private bool TapRunTouch(SwPos p)
        {
            if (_tapHp == null) return false;
            int f = PipeFront;
            if (f >= _tapHp.Length) return false;
            char ch = ColorAt(p.R, p.C);
            if (ch == '\0') return false;
            int c0 = p.C, c1 = p.C, r0 = p.R, r1 = p.R;
            while (ColorAt(p.R, c0 - 1) == ch) c0--;
            while (ColorAt(p.R, c1 + 1) == ch) c1++;
            while (ColorAt(r0 - 1, p.C) == ch) r0--;
            while (ColorAt(r1 + 1, p.C) == ch) r1++;
            foreach (var q in _tapTrig[f])
            {
                if (c1 - c0 >= 2 && q.R == p.R && q.C >= c0 && q.C <= c1) return true;
                if (r1 - r0 >= 2 && q.C == p.C && q.R >= r0 && q.R <= r1) return true;
            }
            return false;
        }

        /// <summary>Sıradaki vanayı açan bir hamle (öğretici el için); yoksa false.</summary>
        public bool FindTapHint(out SwPos a, out SwPos b)
        {
            a = b = default;
            if (_tapHp == null || PipeOpen) return false;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var p = new SwPos(r, c);
                    if (!Movable(p) || Cells[r, c].IsSpecial) continue;
                    for (int d = 0; d < 2; d++)
                    {
                        var q = d == 0 ? new SwPos(r, c + 1) : new SwPos(r + 1, c);
                        if (!Movable(q) || Cells[q.R, q.C].IsSpecial || Cells[r, c].Color == Cells[q.R, q.C].Color) continue;
                        SwapCells(p, q);
                        bool hit = (MatchAt(p) && TapRunTouch(p)) || (MatchAt(q) && TapRunTouch(q));
                        SwapCells(p, q);
                        if (hit) { a = p; b = q; return true; }
                    }
                }
            return false;
        }
    }
}
