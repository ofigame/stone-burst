using System.Collections.Generic;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Tıkanma ipucu (kullanıcı 2026-12-13: "su boşaltma bölümlerinde suyun hangi noktada tıkandığı anlaşılmıyor"):
    /// akışın ulaşabildiği kanal bölgesinin sınırındaki tıkayan hücre (kasa, kaya, kapalı geçit) ya da kapalı deponun çelik
    /// kapısı nabız gibi atan halka ile işaretlenir; su damlaları tıkayan hücreye doğru vurur, engel arada sarsılır.
    /// Çıkışa yol açıksa ipucu yoktur. Tur bitince yeniden hesaplanır.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private sealed class BlockMark
        {
            public SwPos P;
            public Vector2 At, From;   // tıkayan hücre ve suyun geldiği yön (kök koordinat)
            public Image Ring, Glow;
            public float Next, NextLink;
            public readonly List<SwPos> Levers = new List<SwPos>();  // vanayı açan ok düzenekleri (W03)
        }

        /// <summary>Su yolu açık: kaynaktan çıkışa ulaşan kanal hücreleri; akış sürekli görünür (kullanıcı 2026-12-13).</summary>
        private bool[,] _flowPath;
        private char _flowPathMat = 'w';

        private bool OnFlowPath(int r, int c) => _flowPath != null && r < _flowPath.GetLength(0) && c < _flowPath.GetLength(1) && _flowPath[r, c];

        private readonly List<BlockMark> _blocks = new List<BlockMark>();
        private int _blockTurn = -1;
        private SwEngine _blockEngine;
        private float _blockT;

        private void BlockClear()
        {
            foreach (var b in _blocks) { if (b.Ring) UiFactory.Kill(b.Ring.gameObject); if (b.Glow) UiFactory.Kill(b.Glow.gameObject); }
            _blocks.Clear();
        }

        private void BlockTick(float dt)
        {
            if (E == null || _fx == null) { BlockClear(); return; }
            if (_busy) { foreach (var b in _blocks) { if (b.Ring) b.Ring.enabled = false; if (b.Glow) b.Glow.enabled = false; } return; }
            if (!ReferenceEquals(_blockEngine, E) || _blockTurn != E.Turns || (_blocks.Count > 0 && _blocks[0].Ring == null))
            {
                _blockEngine = E; _blockTurn = E.Turns;
                BlockClear();
                var oldPath = _flowPath;
                foreach (var (p, from) in FindBlocks()) _blocks.Add(MakeBlock(p, from));
                // Yol yeni açıldıysa kanal hemen dolu görünür.
                if (_flowPath != null && _liquid != null)
                    for (int r = 0; r < E.Rows; r++)
                        for (int c = 0; c < E.Cols; c++)
                            if (_flowPath[r, c] && (oldPath == null || !oldPath[r, c])) SetLiquid(r, c, E.AmountAt(r, c), '\0');
            }
            if (_blocks.Count == 0 || ReducedMotion) return;
            _blockT += dt;
            float k = 0.5f + 0.5f * Mathf.Sin(_blockT * 5f);
            foreach (var b in _blocks)
            {
                if (!b.Ring) continue;
                b.Ring.enabled = true; b.Glow.enabled = true;
                b.Ring.rectTransform.localScale = Vector3.one * (1f + 0.12f * k);
                b.Ring.color = new Color(1f, 0.55f, 0.2f, 0.55f + 0.45f * k);
                b.Glow.color = new Color(0.35f, 0.75f, 1f, 0.15f + 0.2f * k);
                b.Next -= dt;
                if (b.Next > 0f) continue;
                b.Next = 0.45f;
                // Su damlası tıkayan hücreye doğru vurur ve sıçrar.
                var dir = (b.At - b.From).normalized;
                var start = b.At - dir * Layout.Cell * 0.95f;
                Puff(start, new Color(0.45f, 0.8f, 1f, 0.9f), _stoneSize * 0.26f, 0.4f, dir * Layout.Cell * 0.55f);
                Puff(b.At - dir * Layout.Cell * 0.45f, new Color(0.8f, 0.95f, 1f, 0.6f), _stoneSize * 0.2f, 0.3f,
                    new Vector2(-dir.y, dir.x) * Layout.Cell * Random.Range(-0.4f, 0.4f) - dir * Layout.Cell * 0.2f);
                var v = _views != null ? _views[b.P.R, b.P.C] : null;
                if (v != null && Random.value < 0.35f) Go(ShakeX(v));
            }
            // Vanayı açan ok düzeneği: altın ışık noktaları düzenekten vanaya akar, düzenek nabız gibi atar.
            foreach (var b in _blocks)
                foreach (var lp in b.Levers)
                {
                    var lv = _views != null ? _views[lp.R, lp.C] : null;
                    if (lv != null) lv.localScale = Vector3.one * (1f + 0.07f * k);
                    if (b.NextLink > 0f) continue;
                    var from = RootPos(lp.R, lp.C);
                    Puff(from, new Color(1f, 0.85f, 0.3f, 0.95f), _stoneSize * 0.2f, 0.9f, b.At - from);
                }
            foreach (var b in _blocks) { b.NextLink -= dt; if (b.NextLink <= 0f) b.NextLink = 0.3f; }
        }

        private BlockMark MakeBlock(SwPos p, Vector2 from)
        {
            var at = RootPos(p.R, p.C);
            var glow = UiFactory.Image("BlockGlow", _fx, UiArt.Circle, new Color(0.35f, 0.75f, 1f, 0.2f));
            glow.raycastTarget = false;
            Place(glow.rectTransform, at.x, at.y, Layout.Cell * 1.5f, Layout.Cell * 1.5f);
            glow.transform.SetAsFirstSibling();
            var ring = UiFactory.Image("BlockRing", _fx, UiArt.Ring, new Color(1f, 0.55f, 0.2f, 1f));
            ring.raycastTarget = false;
            Place(ring.rectTransform, at.x, at.y, Layout.Cell * 1.15f, Layout.Cell * 1.15f);
            var m = new BlockMark { P = p, At = at, From = from, Ring = ring, Glow = glow };
            var cell = E.Cells[p.R, p.C];
            if (cell.Obstacle == SwObstacle.Valve)
                for (int r = 0; r < E.Rows; r++)
                    for (int c = 0; c < E.Cols; c++)
                        if (E.Cells[r, c].Obstacle == SwObstacle.Gear && E.Cells[r, c].Key == cell.Key) m.Levers.Add(new SwPos(r, c));
            return m;
        }

        /// <summary>Tıkayan hücreler ve suyun geldiği komşu (kök koordinat).</summary>
        private List<(SwPos, Vector2)> FindBlocks()
        {
            var list = new List<(SwPos, Vector2)>();
            if (E.Result != SwResult.Playing) return list;
            // W01 depoları: kapalı deponun çelik kapısı (kırılınca vana açılır).
            if (E.HasTanks)
                for (int i = 0; i < E.Level.Tanks.Count; i++)
                    if (!E.TankOpen(i))
                    {
                        var g = E.Level.Tanks[i].Gate;
                        list.Add((g, RootPos(g.R, g.C) + new Vector2(0f, Layout.Cell)));
                    }
            _flowPath = null;
            if (!E.HasEnv || E.SourceCount == 0) return list;
            int rows = E.Rows, cols = E.Cols;
            var reach = new bool[rows, cols];
            var q = new Queue<SwPos>();
            for (int i = 0; i < E.SourceCount; i++)
            {
                var s = E.SourcePos(i);
                if (E.SourceLeft(i) > 0 && E.ChannelOpen(s.R, s.C) && !reach[s.R, s.C]) { reach[s.R, s.C] = true; q.Enqueue(s); }
            }
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    if (E.AmountAt(r, c) > 0 && E.ChannelOpen(r, c) && !reach[r, c]) { reach[r, c] = true; q.Enqueue(new SwPos(r, c)); }
            bool outlet = false;
            var blocked = new Dictionary<SwPos, SwPos>();
            while (q.Count > 0)
            {
                var p = q.Dequeue();
                if (E.OutletAt(p.R, p.C) || (E.WheelAt(p.R, p.C) && !E.GatesOpen)) outlet = true; // W03: kapalı geçitte çark hedef
                foreach (var n in new[] { new SwPos(p.R + 1, p.C), new SwPos(p.R, p.C - 1), new SwPos(p.R, p.C + 1) })
                {
                    if (n.R < 0 || n.R >= rows || n.C < 0 || n.C >= cols || reach[n.R, n.C] || !E.ChannelAt(n.R, n.C)) continue;
                    if (E.ChannelOpen(n.R, n.C)) { reach[n.R, n.C] = true; q.Enqueue(n); }
                    else if (!blocked.ContainsKey(n)) blocked[n] = p;
                }
            }
            if (outlet)
            {
                // Yol açık: su sürekli akar (kaynakta su kaldıkça ya da kanalda su varken).
                bool any = false;
                for (int i = 0; i < E.SourceCount; i++) if (E.SourceLeft(i) > 0) { any = true; _flowPathMat = E.SourceMat(i); }
                for (int r = 0; r < rows && !any; r++) for (int c = 0; c < cols; c++) if (reach[r, c] && E.AmountAt(r, c) > 0) { any = true; break; }
                if (any) _flowPath = reach;
                return list;
            }
            foreach (var kv in blocked) list.Add((kv.Key, RootPos(kv.Value.R, kv.Value.C)));
            return list;
        }
    }
}
