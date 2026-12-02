using System.Collections.Generic;
using KatKat.Core;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-02 (kullanıcı: "kutlamayı falan güzel animasyon efektleriyle yap. hiçbir şey basit görünümlü olmayacak"): katman
    /// kombosu ve bölüm sonu kutlaması için dünya uzayında hafif parçacık katmanı (FxKit dokuları, eklemeli karışım).
    /// <list type="bullet">
    /// <item>Kombo hazır: grubun taşları ilk taştan uzaklık sırasıyla tek tek parlar (ışık dalgası), her taştan yıldızcıklar yükselir.</item>
    /// <item>Kombo patlar: grubun ortasında iki şok halkası, parlama, çevreye saçılan kıvılcım ve iz çizgileri, taşlarda flaş,
    /// tahta sarsıntısı.</item>
    /// <item>Bölüm kazanılınca: tahtanın üstünden renkli konfeti yağmuru.</item>
    /// </list>
    /// </summary>
    public sealed partial class GameController
    {
        private sealed class FxP
        {
            public SpriteRenderer R;
            public Vector3 Pos, Vel;
            public float T, Life, Delay, Size0, Size1, Spin, Gravity, Drag, Alpha = 1f;
            public bool Stretch;
            public Color Col;
        }

        private readonly List<FxP> _fx = new List<FxP>();
        private Transform _fxRoot;
        private const int FxOrder = 940;

        private Transform FxRoot
        {
            get
            {
                if (_fxRoot == null) { _fxRoot = new GameObject("ComboFx").transform; _fxRoot.SetParent(transform, false); }
                return _fxRoot;
            }
        }

        private FxP Fx(Sprite s, Vector3 pos, Color col, float life, float size0, float size1, float delay = 0f, bool additive = true)
        {
            var sr = new GameObject("fx").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(FxRoot, false);
            sr.sprite = s;
            sr.sortingOrder = FxOrder;
            if (additive) FxKit.MakeAdditive(sr);
            sr.enabled = delay <= 0f;
            var p = new FxP { R = sr, Pos = pos, Col = col, Life = life, Size0 = size0, Size1 = size1, Delay = delay };
            _fx.Add(p);
            FxApply(p, 0f);
            return p;
        }

        private static float SpriteW(SpriteRenderer r) => r.sprite != null ? Mathf.Max(1e-4f, r.sprite.bounds.size.x) : 1f;

        private void FxApply(FxP p, float u)
        {
            float size = Mathf.Lerp(p.Size0, p.Size1, Ease.OutCubic(u));
            float k = size / SpriteW(p.R);
            p.R.transform.position = p.Pos;
            if (p.Stretch && p.Vel.sqrMagnitude > 1e-6f)
            {
                float ang = Mathf.Atan2(p.Vel.y, p.Vel.x) * Mathf.Rad2Deg;
                p.R.transform.rotation = Quaternion.Euler(0f, 0f, ang);
                p.R.transform.localScale = new Vector3(k * 1.6f, k * 0.35f, 1f);
            }
            else
            {
                p.R.transform.rotation = Quaternion.Euler(0f, 0f, p.Spin * p.T);
                p.R.transform.localScale = new Vector3(k, k, 1f);
            }
            var c = p.Col;
            c.a = p.Col.a * p.Alpha * (1f - Ease.InOutQuad(u));
            p.R.color = c;
        }

        /// <summary>Her kare (Update).</summary>
        private void ComboFxTick(float dt)
        {
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                var p = _fx[i];
                if (p.R == null) { _fx.RemoveAt(i); continue; }
                if (p.Delay > 0f) { p.Delay -= dt; if (p.Delay > 0f) continue; p.R.enabled = true; }
                p.T += dt;
                p.Vel *= Mathf.Exp(-p.Drag * dt);
                p.Vel += new Vector3(0f, -p.Gravity * dt, 0f);
                p.Pos += p.Vel * dt;
                float u = Mathf.Clamp01(p.T / p.Life);
                FxApply(p, u);
                if (u >= 1f) { if (Application.isPlaying) Destroy(p.R.gameObject); else DestroyImmediate(p.R.gameObject); _fx.RemoveAt(i); }
            }
        }

        private Vector3 CellWorld(Coord c) => _board.transform.TransformPoint(_board.CellCenter(c.X, c.Y)) + new Vector3(0f, 0f, -1f);

        private static Color Bright(Color c, float k) => new Color(Mathf.Min(1f, c.r * k), Mathf.Min(1f, c.g * k), Mathf.Min(1f, c.b * k), 1f);

        /// <summary>Kombo hazır: ışık dalgası grubun üstünden geçer, yıldızcıklar yükselir.</summary>
        private void ComboReadyFx(List<Coord> cells)
        {
            if (cells == null || cells.Count == 0 || KatKat.UI.Motion.Reduced) return;
            float cell = _board.WorldCell;
            var b = _session.State.Board;
            Color col = (Color)LayerPalette.FrontColor(b[cells[0].X, cells[0].Y].Top);
            var start = CellWorld(cells[0]);
            var order = new List<Coord>(cells);
            order.Sort((a, c) => (CellWorld(a) - start).sqrMagnitude.CompareTo((CellWorld(c) - start).sqrMagnitude));
            for (int i = 0; i < order.Count; i++)
            {
                var w = CellWorld(order[i]);
                float d = i * 0.07f;
                Fx(FxKit.Glow, w, Bright(col, 1.5f), 0.55f, cell * 0.4f, cell * 1.6f, d).Alpha = 0.9f;
                Fx(FxKit.Ring, w, new Color(1f, 0.95f, 0.75f, 1f), 0.45f, cell * 0.3f, cell * 1.2f, d + 0.03f).Alpha = 0.8f;
                for (int k = 0; k < 3; k++)
                {
                    var p = Fx(FxKit.Star, w + new Vector3(Random.Range(-0.3f, 0.3f) * cell, Random.Range(-0.2f, 0.2f) * cell, 0f),
                        Color.Lerp(Color.white, new Color(1f, 0.85f, 0.4f), Random.value), Random.Range(0.6f, 0.9f), cell * 0.22f, cell * 0.08f, d + k * 0.05f);
                    p.Vel = new Vector3(Random.Range(-0.4f, 0.4f), Random.Range(1.2f, 2f), 0f) * cell;
                    p.Spin = Random.Range(-200f, 200f);
                    p.Drag = 1.5f;
                }
            }
        }

        /// <summary>Kombo patlar: şok halkaları, parlama, kıvılcım ve iz çizgileri, sarsıntı.</summary>
        private void ComboFiredFx(List<Coord> group, LayerColor color)
        {
            if (group == null || group.Count == 0) return;
            float cell = _board.WorldCell;
            var center = Vector3.zero;
            foreach (var c in group) center += CellWorld(c);
            center /= group.Count;
            Color col = LayerPalette.FrontColor(color);
            bool calm = KatKat.UI.Motion.Reduced;
            Fx(FxKit.Glow, center, new Color(1f, 0.96f, 0.8f, 1f), 0.45f, cell * 1.2f, cell * 5.5f).Alpha = 0.95f;
            Fx(FxKit.Ring, center, Bright(col, 1.6f), 0.6f, cell * 0.5f, cell * 6.5f);
            Fx(FxKit.Ring, center, new Color(1f, 0.85f, 0.35f, 1f), 0.7f, cell * 0.3f, cell * 5f, 0.1f);
            foreach (var c in group)
            {
                var w = CellWorld(c);
                Fx(FxKit.Glow, w, Color.white, 0.35f, cell * 1.4f, cell * 0.5f).Alpha = 0.9f;
                Fx(FxKit.Puff, w, Bright(col, 1.2f), 0.6f, cell * 0.5f, cell * 1.4f, 0.05f, false).Alpha = 0.45f;
            }
            int n = calm ? 10 : 36;
            for (int i = 0; i < n; i++)
            {
                float a = Random.value * Mathf.PI * 2f, sp = Random.Range(3f, 8f) * cell;
                var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                bool streak = i % 3 == 0;
                var p = Fx(streak ? FxKit.Streak : (i % 3 == 1 ? FxKit.Star : FxKit.Dot), center + dir * cell * 0.4f,
                    i % 2 == 0 ? Bright(col, 1.4f) : new Color(1f, 0.9f, 0.5f, 1f), Random.Range(0.55f, 1.05f),
                    cell * (streak ? 0.5f : 0.28f), cell * 0.05f, Random.Range(0f, 0.08f));
                p.Vel = dir * sp;
                p.Gravity = streak ? 0f : cell * 6f;
                p.Drag = 2.2f;
                p.Spin = Random.Range(-360f, 360f);
                p.Stretch = streak;
            }
            if (!calm) _board.ShakeBoard(cell * 0.12f, 380f);
        }

        /// <summary>
        /// Patlama tatmini kademeleri (danışman belgesi: "3 taş kısa, yumuşak; 4 daha dolgun; 5–6 güçlü roket kazanımı; 7 belirgin çift
        /// roket; 8+ nadir ve güçlü Prizma anı"): tahtanın kendi patlamasının üstüne grup büyüklüğüne göre artan ışık, halka, kıvılcım.
        /// </summary>
        private void TapTierFx(MoveResult r)
        {
            if (r == null || r.Command.Type != CommandType.Tap || r.TappedGroup.Count == 0 || KatKat.UI.Motion.Reduced) return;
            int n = r.TappedGroup.Count;
            float cell = _board.WorldCell;
            var center = Vector3.zero;
            foreach (var c in r.TappedGroup) center += CellWorld(c);
            center /= n;
            var color = r.Waves.Count > 0 && r.Waves[0].Cells.Count > 0 ? r.Waves[0].Cells[0].Removed : LayerColor.Coral;
            Color col = LayerPalette.FrontColor(color);
            // 3: yumuşak parıltı
            Fx(FxKit.Glow, center, Bright(col, 1.4f), 0.35f, cell * 0.8f, cell * (1.6f + n * 0.25f)).Alpha = n >= 4 ? 0.75f : 0.5f;
            if (n >= 4) Fx(FxKit.Ring, center, Bright(col, 1.5f), 0.45f, cell * 0.4f, cell * (2f + n * 0.3f));
            if (n >= RulesEngine.RocketGroupSize)
            {
                int sparks = n >= RulesEngine.RainbowGroupSize ? 34 : n >= RulesEngine.DoubleRocketGroupSize ? 24 : 14;
                for (int i = 0; i < sparks; i++)
                {
                    float a = Random.value * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    bool streak = n >= RulesEngine.DoubleRocketGroupSize && i % 2 == 0;
                    var c = n >= RulesEngine.RainbowGroupSize ? Color.HSVToRGB(Random.value, 0.6f, 1f) : (i % 2 == 0 ? Bright(col, 1.5f) : new Color(1f, 0.9f, 0.55f));
                    var p = Fx(streak ? FxKit.Streak : FxKit.Star, center + dir * cell * 0.3f, c, Random.Range(0.45f, 0.85f), cell * (streak ? 0.45f : 0.24f), cell * 0.05f, Random.Range(0f, 0.06f));
                    p.Vel = dir * Random.Range(3f, 6.5f) * cell;
                    p.Drag = 2.4f;
                    p.Gravity = streak ? 0f : cell * 5f;
                    p.Spin = Random.Range(-300f, 300f);
                    p.Stretch = streak;
                }
            }
            if (n >= RulesEngine.DoubleRocketGroupSize) Fx(FxKit.Ring, center, new Color(1f, 0.85f, 0.35f), 0.6f, cell * 0.3f, cell * 5f, 0.08f);
            if (n >= RulesEngine.RainbowGroupSize)
            {
                // Prizma anı: gökkuşağı halkaları ve güçlü parlama, kısa sarsıntı
                for (int k = 0; k < 3; k++) Fx(FxKit.Ring, center, Color.HSVToRGB(k / 3f, 0.55f, 1f), 0.75f, cell * 0.4f, cell * (5f + k), 0.06f * k);
                Fx(FxKit.Glow, center, Color.white, 0.4f, cell * 2f, cell * 6f).Alpha = 0.8f;
                _board.ShakeBoard(cell * 0.1f, 320f);
            }
        }

        /// <summary>Bölüm kazanılınca: tahtanın üstünden renkli konfeti yağmuru.</summary>
        private void WinConfettiFx()
        {
            if (_board == null || KatKat.UI.Motion.Reduced) return;
            float cell = _board.WorldCell;
            var b = _session.State.Board;
            var tl = _board.transform.TransformPoint(_board.CellCenter(0, 0));
            var br = _board.transform.TransformPoint(_board.CellCenter(b.Width - 1, b.Height - 1));
            float top = tl.y + cell * 1.5f;
            Color[] cols = { LayerPalette.FrontColor(LayerColor.Coral), LayerPalette.FrontColor(LayerColor.Blue), LayerPalette.FrontColor(LayerColor.Purple), new Color(1f, 0.85f, 0.3f), Color.white };
            for (int i = 0; i < 60; i++)
            {
                var pos = new Vector3(Random.Range(tl.x - cell, br.x + cell), top + Random.Range(0f, cell * 2f), tl.z - 1f);
                var p = Fx(i % 4 == 0 ? FxKit.Star : FxKit.Dot, pos, cols[i % cols.Length], Random.Range(1.4f, 2.2f), cell * Random.Range(0.16f, 0.26f), cell * 0.12f, Random.Range(0f, 0.6f), i % 4 == 0);
                p.Vel = new Vector3(Random.Range(-1f, 1f) * cell, Random.Range(-2.5f, -1f) * cell, 0f);
                p.Gravity = cell * 2.5f;
                p.Drag = 0.6f;
                p.Spin = Random.Range(-540f, 540f);
            }
            for (int i = 0; i < 3; i++)
            {
                var w = new Vector3(Mathf.Lerp(tl.x, br.x, 0.2f + 0.3f * i), Mathf.Lerp(tl.y, br.y, 0.35f + 0.1f * i), tl.z - 1f);
                Fx(FxKit.Ring, w, new Color(1f, 0.88f, 0.45f, 1f), 0.7f, cell * 0.4f, cell * 4f, 0.15f * i);
                Fx(FxKit.Glow, w, new Color(1f, 0.95f, 0.8f, 1f), 0.5f, cell * 1f, cell * 3f, 0.15f * i).Alpha = 0.6f;
            }
        }

        /// <summary>Yakalama: efektleri belirli süre ilerletir.</summary>
        public void FxStepForTest(float seconds) { for (float t = 0f; t < seconds; t += 1f / 60f) ComboFxTick(1f / 60f); }
    }
}
