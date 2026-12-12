using System;
using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-13 (kullanıcı: "taş kırma, roket ateşlemesi ve izi, yıldırım elektrik izi, bomba patlaması, kasa kırılması, buz
    /// görünümünün blok indirmedeki gibi olması ... eksiksiz ve kusursuz yap"): kaydırma modu blok indirmenin GERÇEK efekt
    /// sınıflarını kullanır. <see cref="StoneBlast"/> (taş yükselir, gerilir, kırılır; parçalar ve bütün taşlar hedefe uçar),
    /// <see cref="BoosterFx.Rocket"/> (yoğun alev izi, duman, kıvılcım), <see cref="LightningBolt"/> ve blok indirmenin bomba
    /// dalgası/patlaması, tuvalin önünde dünya uzayında (sıralama &gt; tuval) çizilir. Zaman çizgisi kaydırma ekranının hızıyla.
    /// </summary>
    public sealed class SwipeDropFxHost : MonoBehaviour, IFxBoard
    {
        public Func<float> Cell;
        public Func<Vector3> Center;
        public Action<float, float> Shake;
        public Func<bool> Paused;
        public float Pace = 1f;
        public StoneBlast Blast;
        public BoosterFx Booster;
        private FxParticles _particles;
        private readonly List<(LightningBolt B, float T, float Dur)> _bolts = new List<(LightningBolt, float, float)>();

        public const int Order = PeelDirector.PeelSortingOrder + 1100;

        public float WorldCell => Cell != null ? Cell() : 1f;
        public bool BlastOn => true;
        public Vector3 WorldCenter => Center != null ? Center() : transform.position;
        public void ShakeBoard(float amplitude, float ms) => Shake?.Invoke(amplitude, ms);
        public void ShakeBoard(float amplitude, float ms, Vector2 axis) => Shake?.Invoke(amplitude, ms);

        public FxParticles Particles
        {
            get
            {
                if (_particles == null)
                {
                    _particles = new GameObject("Particles").AddComponent<FxParticles>();
                    _particles.transform.SetParent(transform, false);
                }
                FxParticles.Active = _particles;
                return _particles;
            }
        }

        public bool Busy => Blast.StackBusy || Blast.Flying || Booster.Busy || _bolts.Count > 0;

        public static SwipeDropFxHost Create(Transform parent)
        {
            var go = new GameObject("DropFx");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one;
            var h = go.AddComponent<SwipeDropFxHost>();
            h.Blast = StoneBlast.Attach(h, go.transform);
            h.Booster = BoosterFx.Attach(h, go.transform);
            return h;
        }

        /// <summary>Blok indirmenin şimşeği (BoardView.BoltBetween): <paramref name="ms"/> uzanır, kısa süre daha söner.</summary>
        public void Bolt(Vector3 from, Vector3 to, Color color, float ms, int seed)
        {
            var _ = Particles; // çarpma ışıkları bu sistemde
            float pitch = WorldCell / Mathf.Max(1e-4f, Mathf.Abs(transform.lossyScale.x));
            var b = LightningBolt.Create(transform, from, to, pitch, PeelDirector.PeelSortingOrder + 1000, seed, color);
            _bolts.Add((b, 0f, ms + 220f));
        }

        private void Update()
        {
            if (Paused != null && Paused()) return;
            float ms = Mathf.Min(Time.deltaTime * 1000f, 50f) * Pace;
            if (ms <= 0f) return;
            Particles.Tick(ms);
            Booster.Tick(ms);
            Blast.Tick(ms);
            for (int i = _bolts.Count - 1; i >= 0; i--)
            {
                var (b, t, dur) = _bolts[i];
                t += ms;
                if (b == null || t >= dur) { if (b != null) Destroy(b.gameObject); _bolts.RemoveAt(i); continue; }
                b.Tick(t, Mathf.Clamp01(t / dur));
                _bolts[i] = (b, t, dur);
            }
        }

        /// <summary>BoardView.BombRipple: merkezden dışa yumuşak şok halkaları ve sıcak ışık.</summary>
        public void BombRipple(Vector3 pos)
        {
            if (Motion.Reduced) return;
            float wp = WorldCell, sz = wp * 3.4f, life = PeelSequence.BombRippleMs / 1000f;
            var p = Particles;
            p.Emit(FxKit.Ring, true, Order, pos, Vector3.zero, life * 1.3f, sz * 0.1f, sz * 1.25f, new Color(1f, 0.9f, 0.7f, 0.75f), new Color(1f, 0.6f, 0.3f, 0f));
            p.Emit(FxKit.Ring, true, Order, pos, Vector3.zero, life * 1.5f, sz * 0.05f, sz * 0.95f, new Color(1f, 1f, 1f, 0.55f), new Color(1f, 0.8f, 0.5f, 0f), delay: 0.09f);
            p.Emit(FxKit.Ring, true, Order, pos, Vector3.zero, life * 1.7f, sz * 0.05f, sz * 0.7f, new Color(1f, 0.85f, 0.55f, 0.45f), new Color(1f, 0.6f, 0.3f, 0f), delay: 0.18f);
            p.Emit(FxKit.Glow, true, Order - 1, pos, Vector3.zero, life * 1.2f, sz * 0.2f, sz * 0.9f, new Color(1f, 0.75f, 0.4f, 0.45f), new Color(1f, 0.5f, 0.2f, 0f));
        }

        /// <summary>Yük ışığı (yıldırım kaynağı): renkli halka ve parlama, kıvılcımlar.</summary>
        public void BombRippleColor(Vector3 pos, Color col)
        {
            if (Motion.Reduced) return;
            float wp = WorldCell;
            var p = Particles;
            p.Emit(FxKit.Glow, true, Order, pos, Vector3.zero, 0.36f, wp * 0.8f, wp * 2.6f, new Color(1f, 1f, 1f, 0.9f), new Color(col.r, col.g, col.b, 0f));
            p.Emit(FxKit.Ring, true, Order + 1, pos, Vector3.zero, 0.4f, wp * 0.3f, wp * 2.8f, new Color(col.r, col.g, col.b, 0.95f), new Color(col.r, col.g, col.b, 0f));
            for (int i = 0; i < 14; i++)
            {
                float a = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                p.Emit(FxKit.Dot, true, Order + 2, pos, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * wp * UnityEngine.Random.Range(2f, 4f), UnityEngine.Random.Range(0.2f, 0.35f),
                    wp * 0.14f, wp * 0.03f, new Color(0.9f, 0.97f, 1f, 1f), new Color(col.r, col.g, col.b, 0f), drag: 3f, stretch: 0.12f / Mathf.Max(0.01f, wp));
            }
        }

        /// <summary>BoardView.BombBlast: ışık patlaması, üç şok halkası, 48 kıvılcım/moloz, toz bulutu, sarsıntı.</summary>
        public void BombBlast(Vector3 pos)
        {
            ShakeBoard(0.085f, 560f);
            if (Motion.Reduced) return;
            float wp = WorldCell, sz = wp * 3.4f;
            var p = Particles;
            int order = Order;
            p.Emit(FxKit.Glow, true, order, pos, Vector3.zero, 0.32f, sz * 0.4f, sz * 1.25f, new Color(1f, 0.95f, 0.8f, 1f), new Color(1f, 0.45f, 0.1f, 0f));
            p.Emit(FxKit.Ring, true, order + 1, pos, Vector3.zero, 0.42f, sz * 0.15f, sz * 1.15f, new Color(1f, 0.85f, 0.45f, 1f), new Color(1f, 0.4f, 0.1f, 0f));
            p.Emit(FxKit.Ring, true, order + 1, pos, Vector3.zero, 0.55f, sz * 0.08f, sz * 0.9f, new Color(1f, 1f, 1f, 0.8f), new Color(1f, 0.7f, 0.3f, 0f), delay: 0.08f);
            p.Emit(FxKit.Ring, true, order + 1, pos, Vector3.zero, 0.7f, sz * 0.3f, sz * 2.2f, new Color(1f, 0.6f, 0.2f, 0.85f), new Color(1f, 0.3f, 0.05f, 0f), delay: 0.14f);
            for (int i = 0; i < 48; i++)
            {
                float a = i / 48f * Mathf.PI * 2f + UnityEngine.Random.Range(-0.1f, 0.1f);
                var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                bool spark = i % 2 == 0;
                var c = spark ? new Color(1f, UnityEngine.Random.Range(0.6f, 0.9f), 0.25f, 1f) : new Color(0.45f, 0.35f, 0.28f, 1f);
                p.Emit(spark ? FxKit.Star : FxKit.Dot, spark, order + 2, pos, dir * sz * UnityEngine.Random.Range(0.8f, 1.4f), UnityEngine.Random.Range(0.45f, 0.75f),
                    wp * (spark ? 0.45f : 0.22f), wp * 0.06f, c, new Color(c.r, c.g, c.b, 0f), drag: 1.8f, rot: UnityEngine.Random.Range(0f, 90f), rotVel: UnityEngine.Random.Range(-200f, 200f));
            }
            for (int i = 0; i < 6; i++)
            {
                var dir = new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-0.4f, 1f), 0f).normalized;
                p.Emit(FxKit.Puff, false, order, pos, dir * sz * 0.35f, UnityEngine.Random.Range(0.6f, 0.9f), wp * 0.8f, wp * 1.6f,
                    new Color(0.95f, 0.88f, 0.8f, 0.55f), new Color(0.9f, 0.85f, 0.8f, 0f), drag: 2.2f);
            }
        }
    }

    public sealed partial class SwipeScreen
    {
        /// <summary>Oynanış hızı (kullanıcı 2026-12-13: "oynayış hızını da biraz yavaşlatabilirsin"): bütün kaydırma animasyonları.</summary>
        public const float Pace = 0.8f;

        /// <summary>Taş boyu karo içinde: blok indirmede taş karo gövdesinin %80'i (eski kaydırma payı yüzün ≈%86'sı).</summary>
        public const float StoneInK = 0.8f * 147f / 127f;

        private SwipeDropFxHost _dfx;
        private GemProxy _gemProxy;

        private SwipeDropFxHost DFx
        {
            get
            {
                if (_dfx == null && _root != null)
                {
                    DropStatics();
                    _dfx = SwipeDropFxHost.Create(_root);
                    _dfx.Cell = () => Layout.Cell * Mathf.Abs(_root.lossyScale.x);
                    _dfx.Center = () => WorldOf(new Vector2(Layout.Grid.CenterX, Layout.Grid.CenterY));
                    _dfx.Shake = (a, ms) =>
                    {
                        // BoardView.ShakeBoard: en çok ≈%3,5 hücre, yaylı kısa titreme.
                        if (_shaking || ReducedMotion) return;
                        Go(ShakeFx(Layout.Cell * Mathf.Lerp(0.012f, 0.035f, Mathf.Clamp01(a / 0.06f)), Mathf.Clamp(ms, 160f, 340f) / 1000f));
                    };
                    _dfx.Paused = () => _pause != null;
                    _dfx.Pace = Pace;
                    _dfx.Blast.Arrived = DropArrived;
                    _dfx.Booster.Sound = (n, p, v) => Sfx?.Invoke(n);
                    _dfx.Booster.Haptic = HapticLevel;
                    _gemProxy = new GemProxy();
                }
                return _dfx;
            }
        }

        /// <summary>Blok indirmenin roket ölçüleri (GameController.Drop): yavaş, büyük, yoğun alev izi.</summary>
        private static void DropStatics()
        {
            BoosterFxConfig.RocketSlow = KatKat.Game.GameController.DropRocketSlow;
            BoosterFxConfig.RocketSize = KatKat.Game.GameController.DropRocketSize;
            BoosterFxConfig.RocketTrail = KatKat.Game.GameController.DropRocketTrail;
            BoosterFx.OverLayer = 0;
        }

        /// <summary>Uçuşlar ve blok indirme efektleri sürüyor mu (tur sonu ve kazanma bekler).</summary>
        private bool FxFlying => _flights > 0 || (_dfx != null && (_dfx.Blast.Flying || _dfx.Blast.StackBusy));

        /// <summary>Kök koordinatı (sol-alt köken) → dünya.</summary>
        private Vector3 WorldOf(Vector2 rootPos) => _root.TransformPoint(rootPos - _root.rect.size * 0.5f);

        private Vector3 WorldOfRect(RectTransform rt) => rt.TransformPoint(rt.rect.center);

        private static LayerColor ToLayer(char c) => c switch
        {
            'R' => LayerColor.Coral, 'W' => LayerColor.Yellow, 'B' => LayerColor.Navy, 'P' => LayerColor.Purple, 'T' => LayerColor.Blue, _ => LayerColor.Green,
        };

        private bool UseDropClear(SwClear c) => !ReducedMotion && c.Special == SwSpecial.None && c.Color != 'K' && "RWBPT".IndexOf(c.Color) >= 0;

        /// <summary>Kırılan taşın varışı: görev sayacı bir azalır (görev dışı taş yıldız çubuğuna).</summary>
        private bool DropArrived(int g)
        {
            if (E == null) return false;
            if (g >= 0 && g < _shownGoals.Length)
            {
                _shownGoals[g] = Mathf.Max(E.Goals[g].Remaining, _shownGoals[g] - 1);
                SetGoalCount(g, _shownGoals[g], true);
                Sfx?.Invoke("goal-collect");
                return _shownGoals[g] == 0;
            }
            Sfx?.Invoke("star-gain");
            return false;
        }

        private Vector3 ScoreWorld()
        {
            float p = E == null || E.Level.Stars[2] <= 0 ? 0f : Mathf.Clamp01(E.Progress);
            return WorldOf(new Vector2(Mathf.Lerp(_barTx0, _barTx1, p), _barY));
        }

        private bool IsRocket(SwFire f) => !f.IsCombo && (f.Kind == SwSpecial.RocketH || f.Kind == SwSpecial.RocketV);
        private bool IsPrism(SwFire f) => !f.IsCombo && f.Kind == SwSpecial.Prism;

        /// <summary>
        /// Dalganın taş kırılış planı (BoardView.BlastPlan, 3D tahta): eşleşmede taş 110 ms yükselir, 130 ms gerilir, kırılır; roket ve
        /// prizmada alandaki taşlar ateşle birlikte kısmen kalkar, roket/ışık vardığında kırılır; diğer ateşlerde darbe anında. Her taş
        /// uçar: görev rengi görev simgesine, kalanı yıldız çubuğuna; kalkışlar patlama sırasıyla 15–35 ms aralıklı.
        /// </summary>
        private Dictionary<SwClear, (float Start, StoneBlast.Args Args)> DropPlan(SwWave w, float[] start, int waveIndex)
        {
            var plan = new Dictionary<SwClear, (float, StoneBlast.Args)>();
            if (_root == null) return plan;
            var bc = BoosterFxConfig.Current.Blast;
            int matched = 0;
            foreach (var c in w.Clears) if (c.Fire < 0) matched++;
            int tier = matched >= 10 ? 3 : matched >= 6 ? 2 : matched >= 4 ? 1 : 0;
            var items = new List<(SwClear C, float StartMs, StoneBlast.Args A)>();
            foreach (var c in w.Clears)
            {
                if (!UseDropClear(c)) continue;
                var a = new StoneBlast.Args { Tier = tier };
                float startMs;
                if (c.Fire < 0)
                {
                    startMs = ((c.P.R + c.P.C) % 3) * 10f;
                    a.BurstAt = bc.BurstAtMs + 110f; // 3D tahtanın kalkış payı (BoardView.Rise3DMs)
                }
                else
                {
                    var f = w.Fires[c.Fire];
                    float hitMs = (c.Source ? start[c.Fire] : start[c.Fire] + HitTime(f, c.Delay)) * 1000f;
                    a.Special = true;
                    var src = WorldOf(RootPos(f.P.R, f.P.C));
                    var me = WorldOf(RootPos(c.P.R, c.P.C));
                    var d = me - src; d.z = 0f;
                    if (IsRocket(f))
                    {
                        bool h = f.Kind == SwSpecial.RocketH;
                        a.Nudge = h ? new Vector3(Mathf.Sign(c.P.C - f.P.C + 0.01f), 0f, 0f) : new Vector3(0f, Mathf.Sign(f.P.R - c.P.R + 0.01f), 0f);
                    }
                    else a.Nudge = d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.zero;
                    if (IsRocket(f) || IsPrism(f))
                    {
                        startMs = start[c.Fire] * 1000f;
                        a.BurstAt = bc.SpecialBurstAtMs + Mathf.Max(0f, hitMs - startMs);
                        a.RiseMs = IsRocket(f) ? BoardView.Wave3DRocketRiseMs : BoardView.Wave3DRiseMs;
                        a.Lift = IsRocket(f) ? BoardView.Wave3DRocketLift : BoardView.Wave3DPrismLift;
                    }
                    else { startMs = hitMs; a.BurstAt = bc.SpecialBurstAtMs; }
                }
                items.Add((c, startMs, a));
            }
            if (items.Count == 0) return plan;
            items.Sort((x, y) => (x.StartMs + x.A.BurstAt).CompareTo(y.StartMs + y.A.BurstAt));
            float stagger = Mathf.Clamp(bc.StaggerTotalMs / items.Count, bc.StaggerMinMs, bc.StaggerMaxMs);
            float prev = -1e6f, cell = Layout.Cell * Mathf.Abs(_root.lossyScale.x), far = Mathf.Max(1f, bc.FlightFarCells) * cell;
            foreach (var it in items)
            {
                var c = it.C; var a = it.A;
                float burst = it.StartMs + a.BurstAt;
                float launch = Mathf.Max(burst + bc.PopMs, prev + stagger);
                prev = launch;
                int goal = c.Goal >= 0 && c.Goal < _goalIcons.Length && _goalIcons[c.Goal] != null ? c.Goal : -1;
                var icon = goal >= 0 ? _goalIcons[goal] : null;
                Func<Vector3> aim = icon != null ? (() => icon != null ? WorldOfRect(icon) : ScoreWorld()) : (Func<Vector3>)ScoreWorld;
                var target = aim();
                var from = WorldOf(RootPos(c.P.R, c.P.C));
                float dist = Vector2.Distance(from, target);
                a.HasFlight = true;
                a.Flight = new StoneBlast.FlightPlan
                {
                    Goal = goal, Target = target, TargetFn = aim, HoldMs = launch - burst, FlyMs = Mathf.Lerp(bc.FlightMinMs, bc.FlightMaxMs, Mathf.Clamp01(dist / far)),
                    Seed = c.P.C * 31 + c.P.R * 17 + waveIndex * 7 + 1, Visible = true,
                };
                plan[c] = (it.StartMs / 1000f, a);
            }
            return plan;
        }

        /// <summary>Taşı blok indirme kırılışına verir: karo söner, taş arayüzde yükselir; çatlama, parçalar ve uçuş StoneBlast'ta.</summary>
        private IEnumerator DropClear(RectTransform v, SwClear c, float startSec, StoneBlast.Args a)
        {
            if (startSec > 0f) yield return Wait(startSec);
            if (v == null || DFx == null) yield break;
            var tileT = v.Find("Tile");
            if (tileT != null) { var ti = tileT.GetComponent<Image>(); tileT.SetParent(_fx, true); Go(FadeKill(ti, 0.12f)); }
            var shadow = v.Find("GemShadow");
            if (shadow != null) UiFactory.Kill(shadow.gameObject);
            ToFx(v);
            var g = new Gem { V = v, Base = v.anchoredPosition, Lift = Layout.Cell * 0.14f };
            float size = _stoneSize * StoneInK * Mathf.Abs(v.lossyScale.x);
            DFx.Blast.PlayAt(WorldOfRect(v), size, ToLayer(c.Color), a, _gemProxy, g);
        }

        private sealed class Gem
        {
            public RectTransform V;
            public Vector2 Base;
            public float Lift;
            public Vector3 Last;
        }

        /// <summary>3D taş yerine arayüz taşı: yükselirken büyür ve hafif kalkar, uçuşta 2B yolu izler.</summary>
        private sealed class GemProxy : StoneBlast.IStone3D
        {
            public object Begin(StackView stack) => null;

            public Vector3 Rise(object h, float lift, float scale, bool visible)
            {
                var g = (Gem)h;
                if (g.V == null) return g.Last;
                g.V.anchoredPosition = g.Base + Vector2.up * lift * g.Lift;
                g.V.localScale = Vector3.one * scale;
                if (g.V.gameObject.activeSelf != visible) g.V.gameObject.SetActive(visible);
                return g.Last = g.V.TransformPoint(g.V.rect.center);
            }

            public void Fly(object h, Vector3 world2D, float scale, float rotZ, float u)
            {
                var g = (Gem)h;
                if (g.V == null) return;
                if (!g.V.gameObject.activeSelf) g.V.gameObject.SetActive(true);
                var p = g.V.position;
                g.V.position = new Vector3(world2D.x, world2D.y, p.z);
                g.V.localScale = Vector3.one * scale;
                g.V.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            }

            public void End(object h)
            {
                var g = (Gem)h;
                if (g.V != null) UiFactory.Kill(g.V.gameObject);
                g.V = null;
            }
        }

        // ---- özel taş ateşleri (blok indirme) ------------------------------------------------------------------------------

        /// <summary>BoardView.RocketBlast → BoosterFx.Rocket: aktivasyon, iki yöne fırlatma, yoğun alev izi ve duman, varışta çarpma.</summary>
        private void DropRocket(SwFire f)
        {
            if (DFx == null) return;
            DropStatics();
            bool h = f.Kind == SwSpecial.RocketH;
            var kind = h ? SpecialKind.RocketRow : SpecialKind.RocketColumn;
            var src = WorldOf(RootPos(f.P.R, f.P.C));
            var axis = h ? Vector3.right : Vector3.up;
            float exit = BoosterFxConfig.Current.Rocket.ExitCells;
            float Reach(int stop, int idx) => stop >= 0 ? Mathf.Max(0f, Mathf.Abs(stop - idx) - 0.5f - exit) : -1f;
            // Geri (-eksen): yatayda sol, dikeyde aşağı; ileri: sağ / yukarı.
            float back = h ? f.P.C : E.Rows - 1 - f.P.R, fwd = h ? E.Cols - 1 - f.P.C : f.P.R;
            float rb = h ? Reach(f.StopLo, f.P.C) : Reach(f.StopHi, f.P.R), rf = h ? Reach(f.StopHi, f.P.C) : Reach(f.StopLo, f.P.R);
            if (rb >= 0f) back = rb;
            if (rf >= 0f) fwd = rf;
            var lanes = new List<(Vector3, float, float)> { (src, back, fwd) };
            var hits = new List<(Vector3, Color, float, int)>();
            foreach (var q in f.Area)
            {
                if (q.R == f.P.R && q.C == f.P.C) continue;
                int d = h ? q.C - f.P.C : f.P.R - q.R;
                var sh = _shown[q.R, q.C];
                StoneBlast.Palette(ToLayer(sh.Color), out var main, out _, out _);
                hits.Add((WorldOf(RootPos(q.R, q.C)), sh.HasStone ? main : new Color(1f, 0.85f, 0.6f), Mathf.Abs(d), d < 0 ? -1 : 1));
            }
            DFx.Booster.Rocket(SpecialArt.For(kind), SpecialArt.Angle(kind), src, axis, lanes, hits, new List<(Transform, float)>(),
                SpecialArt.HasV11 ? (s => SpecialArt.Half(kind, s)) : (Func<int, Sprite>)null, Layout.Cell * Mathf.Abs(_root.lossyScale.x));
        }

        /// <summary>Yıldırım: kaynaktan her hedefe blok indirmenin titreşen kırık şimşeği (hedef taşın renginde), kaynakta yük ışığı.</summary>
        private void DropLightning(SwFire f, Func<SwPos, float> hitAt)
        {
            if (DFx == null) return;
            var src = WorldOf(RootPos(f.P.R, f.P.C));
            DFx.BombRippleColor(src, new Color(0.55f, 0.8f, 1f));
            for (int i = 0; i < f.Targets.Count; i++)
            {
                var t = f.Targets[i];
                var sh = _shown[t.R, t.C];
                Color col;
                if (sh.HasStone) StoneBlast.Palette(ToLayer(sh.Color), out col, out _, out _);
                else col = new Color(0.55f, 0.8f, 1f);
                float ms = Mathf.Max(60f, hitAt(t) * 1000f);
                DFx.Bolt(src, WorldOf(RootPos(t.R, t.C)), col, ms, 1000 + i * 7919);
            }
        }

        /// <summary>Bomba: blok indirmenin dalgalanması, ardından patlaması (alan taşları darbe anında kırılır).</summary>
        private IEnumerator DropBomb(Vector2 o)
        {
            if (DFx == null) yield break;
            var w = WorldOf(o);
            Sfx?.Invoke("bomb-charge");
            DFx.BombRipple(w);
            yield return Wait(SpK * 0.12f);
            Sfx?.Invoke("bomb-blast");
            HapticLevel(2);
            DFx.BombBlast(w);
            yield return Wait(SpK * 0.2f);
        }
    }

    /// <summary>BoardRenderer3D.Sway'in arayüz karşılığı: düzlemde ±4° yalpalama, karo içinde küçük daire, süzülme ve gölge.</summary>
    public sealed class SwGemSway : MonoBehaviour
    {
        private RectTransform _stone, _shadow;
        private float _cell, _k;
        private Vector2 _phase;

        public static void Attach(RectTransform stone, RectTransform shadow, float cell, float k)
        {
            var s = stone.gameObject.AddComponent<SwGemSway>();
            s._stone = stone; s._shadow = shadow; s._cell = cell; s._k = k;
            s._phase = new Vector2(UnityEngine.Random.Range(0f, 6.28f), UnityEngine.Random.Range(0f, 6.28f));
            s.Pose(Time.time);
        }

        private void Update() => Pose(Time.time);

        private void Pose(float t)
        {
            if (_stone == null) return;
            var p = _phase;
            _stone.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.9f + p.y) * 4f);
            float dx = Mathf.Sin(t * 1.3f + p.y * 1.7f) * 0.018f * _cell, dy = Mathf.Cos(t * 1.1f + p.x * 1.4f) * 0.015f * _cell;
            _stone.anchoredPosition = new Vector2(dx, dy);
            float h = 0.5f + 0.5f * Mathf.Sin(t * 2.2f + p.x * 1.3f);
            _stone.localScale = Vector3.one * (_k * (1f + 0.04f * h));
            if (_shadow != null)
            {
                float o = 0.14f * (0.7f + 0.6f * h) * _cell;
                _shadow.anchoredPosition = new Vector2(o + dx, -o + dy);
                _shadow.localScale = Vector3.one * (_k * 0.8f * (1f - 0.08f * h));
            }
        }
    }
}
