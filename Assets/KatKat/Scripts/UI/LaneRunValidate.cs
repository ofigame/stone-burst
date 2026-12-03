using System.Collections.Generic;
using UnityEngine;
using K = KatKat.UI.RunItemKind;

namespace KatKat.UI
{
    /// <summary>Parkur doğrulama sonucu.</summary>
    public sealed class RunValidation
    {
        /// <summary>Hiç çarpmadan ve düşmeden bitişe giden en az bir güzergâh var mı.</summary>
        public bool Solvable;
        /// <summary>Çözülemiyorsa ulaşılabilen en ileri nokta (m) — sorunlu bölüm burada.</summary>
        public float FurthestS;
        /// <summary>Temiz bir güzergâhta toplanabilecek en çok yıldız / toplam yıldız.</summary>
        public int BestStars, TotalStars;
        /// <summary>Nadir ödüller (hamle, roket): toplam ve temiz bir güzergâhta alınabilenler (S değerleri).</summary>
        public readonly List<float> RareAll = new List<float>(), RareReachable = new List<float>();
        public int States;

        public override string ToString() =>
            $"çözülebilir={Solvable} enİleri={FurthestS:0.0} yıldız={BestStars}/{TotalStars} nadir={RareReachable.Count}/{RareAll.Count} durum={States}";
    }

    /// <summary>
    /// Parkur çözülebilirlik doğrulayıcısı (2026-12-03, koşu motoru teknik belgesi §14: "Başlangıçtan bitişe kadar en az bir geçerli
    /// güzergâh bulunmalıdır … Nadir ödüller için ayrıca erişilebilirlik analizi"; kullanıcı daha önce: "o engelleri geçebilmek
    /// imkansız"). Oyunun kendi hareket kurallarıyla (<see cref="LaneRun"/>: hız yasası, SmoothDamp şerit geçişi, balistik zıplama,
    /// rampa fırlatma, kayma, eksik tahta ve boşluk, hareketli engel ve kapı zamanlaması, aynı çarpışma kutuları) kare kare
    /// simülasyon; her 0,1 sn'de bir karar (devam, sol, sağ, zıpla, kay; havada şerit değiştirme ve hızlı iniş dahil). Durumlar
    /// nicelenip katman katman ileri taşınır (dinamik programlama): bitişe temiz güzergâh var mı, en çok kaç yıldız, hangi
    /// nadir ödüller. Çarpma ya da düşme o güzergâhı geçersiz sayar (oyunda sendeletir; doğrulama katı).
    /// Hareketli engeller farklı başlangıç fazlarıyla ayrıca denenir (<paramref name="phaseShift"/>).
    /// </summary>
    public static class LaneRunValidate
    {
        private const float Dt = 1f / 60f;
        private const int Decide = 6; // kare başına değil, 0,1 sn'de bir karar
        private const float IntroClock = 2.3f; // LaneRun: koşu, giriş sahnesinden sonra başlar (hareketli saat işler)
        private const float SlideTime = 0.75f, StandTop = 1.65f, SlideTop = 0.85f;
        private const float LaneW = LaneRun.LaneW;

        private struct Ob { public RunItem It; public float X, Y0, Y1, HalfW; public bool Mover, Gate, High; }

        private struct St
        {
            public float S, X, Xv, Y, Vy, Speed, Slide, T, Buf, Ground, Gk, Ac;
            public int Lane, Br; // Br: alternatif güzergâh dizini, -1 ana yol
            public bool Air, Queued, Big, BrSplit;
            public int RampIdx; // -1 yok
        }

        private struct Res { public bool Ok; public int Stars; public int Rare; }

        private sealed class Ctx
        {
            public RunCourse C; public RunTrack Tr;
            public readonly List<Ob> Obs = new List<Ob>();
            public readonly List<RunItem> Holes = new List<RunItem>(), Ramps = new List<RunItem>(), Stars = new List<RunItem>(), Rare = new List<RunItem>();
            public float PhaseShift, SpeedK = 1f, Furthest;
            public int States;
        }

        public static RunValidation Check(RunCourse c, float phaseShift = 0f, float speedK = 1f)
        {
            var x = new Ctx { C = c, Tr = new RunTrack(c.Segs), PhaseShift = phaseShift, SpeedK = speedK };
            foreach (var it in c.Items)
            {
                switch (it.Kind)
                {
                    case K.Star: x.Stars.Add(it); break;
                    case K.Moves: case K.Rocket: x.Rare.Add(it); break;
                    case K.Hole: x.Holes.Add(it); break;
                    case K.Ramp: case K.BigRamp: x.Ramps.Add(it); break;
                    case K.Tree: case K.BigRock: case K.Waterfall: break;
                    default: x.Obs.Add(Geo(c, it)); break;
                }
            }
            x.Obs.Sort((a, b) => a.It.S.CompareTo(b.It.S));
            x.Stars.Sort((a, b) => a.S.CompareTo(b.S));
            x.Rare.Sort((a, b) => a.S.CompareTo(b.S));
            var s0 = new St { S = 0f, X = LX(1), Lane = 1, Y = x.Tr.H(0f), Speed = 0f, RampIdx = -1, Gk = 1f, Ac = 1f, Br = -1 };
            var r = Search(x, s0);
            var v = new RunValidation { Solvable = r.Ok, FurthestS = x.Furthest, BestStars = r.Stars, TotalStars = x.Stars.Count, States = x.States };
            for (int i = 0; i < x.Rare.Count; i++)
            {
                v.RareAll.Add(x.Rare[i].S);
                if ((r.Rare & (1 << i)) != 0) v.RareReachable.Add(x.Rare[i].S);
            }
            return v;
        }

        /// <summary>Engel çarpışma kutusu: <see cref="LaneRun"/> AddObstacle/Collide ile aynı ölçüler.</summary>
        private static Ob Geo(RunCourse c, RunItem it)
        {
            var o = new Ob { It = it, X = c.ItemX(it, LaneW), Y0 = 0f, Y1 = LaneRunCourses.BlockTop };
            switch (it.Kind)
            {
                case K.LowWall: case K.Log: o.Y1 = 0.6f; break;
                case K.Arch: case K.Branch: o.Y0 = 1.0f; o.Y1 = 3.2f; o.High = true; break;
                case K.Mover: o.Mover = true; break;
                case K.Gate: o.Gate = true; break;
            }
            o.HalfW = it.Lane2 > it.Lane && !o.Mover ? (it.Lane2 - it.Lane + 1) * LaneW * 0.5f : 0.55f;
            return o;
        }

        private static float LX(int lane) => (lane - 1) * LaneW;

        private static float Clock(Ctx x, float t) => IntroClock + t;

        private static float MoverX(Ctx x, Ob o, float t)
        {
            float ph = Mathf.Repeat(Clock(x, t) / Mathf.Max(0.5f, o.It.Param) + o.It.Phase + x.PhaseShift, 1f);
            float w = 0.5f - 0.5f * Mathf.Cos(ph * Mathf.PI * 2f);
            return Mathf.Lerp(LX(o.It.Lane), LX(o.It.Lane2), w);
        }

        private static float GateLift(Ctx x, Ob o, float t)
        {
            float ph = Mathf.Repeat(Clock(x, t) / Mathf.Max(0.5f, o.It.Param) + o.It.Phase + x.PhaseShift, 1f);
            return Mathf.Clamp01(Mathf.Min((ph - 0.25f) / 0.12f, (0.95f - ph) / 0.12f));
        }

        private static bool HoleAt(Ctx x, int lane, float s)
        {
            foreach (var h in x.Holes) if (h.Lane == lane && s >= h.S && s <= h.S + h.Len) return true;
            return false;
        }

        private static RunBranch Br(Ctx x, in St st) => st.Br >= 0 ? x.C.Branches[st.Br] : null;
        private static int TrackId(Ctx x, in St st) => st.Br >= 0 ? x.C.Branches[st.Br].Id : 0;
        private static float BaseH(Ctx x, in St st, float s) => x.Tr.H(s) + (st.Br >= 0 ? x.C.Branches[st.Br].Rise(s) : 0f);

        private static float Surface(Ctx x, in St st, float s, float px, out bool solid, out int ramp)
        {
            ramp = -1;
            var br = Br(x, st);
            if (br != null && s >= br.S0 && s < br.S1) { solid = true; return x.Tr.H(s) + br.Rise(s); }
            int lane = Mathf.Clamp(Mathf.RoundToInt(px / LaneW) + 1, 0, 2);
            solid = s > x.Tr.Length || x.Tr.Surf(s) != RunSurf.Gap;
            if (solid && HoleAt(x, lane, s)) solid = false;
            float h = x.Tr.H(s);
            for (int i = 0; i < x.Ramps.Count; i++)
            {
                var r = x.Ramps[i];
                if (lane < r.Lane || lane > r.Lane2 || s < r.S || s > r.S + r.Len) continue;
                h += r.Y * (s - r.S) / r.Len;
                solid = true;
                ramp = i;
            }
            return h;
        }

        /// <summary>Kararı uygular (<see cref="LaneRun"/> Act ile aynı).</summary>
        private static bool Act(ref St st, int dir, bool jump, bool down)
        {
            int lane = Mathf.Clamp(st.Lane + dir, 0, 2);
            if (dir != 0 && lane == st.Lane) return false; // anlamsız dal
            if (dir != 0 && st.BrSplit) return false; // ayrılmış güzergâhta şerit değişmez
            st.Lane = lane;
            if (jump)
            {
                if (st.Air) return false;
                st.Air = true; st.Vy = LaneRunCourses.JumpV; st.Slide = 0f; st.RampIdx = -1; st.Gk = 1f; st.Ac = 1f;
            }
            if (down)
            {
                if (st.Air) { if (st.Vy <= -14f) return false; st.Vy = Mathf.Min(st.Vy, -14f); st.Queued = true; }
                else { if (st.Slide > 0.3f) return false; st.Slide = SlideTime; }
            }
            return true;
        }

        /// <summary>Bir kare (<see cref="LaneRun"/> RunStep ile aynı). false: çarptı ya da düştü.</summary>
        private static int Lower(List<Ob> l, float s) { int lo = 0, hi = l.Count; while (lo < hi) { int m = (lo + hi) >> 1; if (l[m].It.S < s) lo = m + 1; else hi = m; } return lo; }
        private static int Lower(List<RunItem> l, float s) { int lo = 0, hi = l.Count; while (lo < hi) { int m = (lo + hi) >> 1; if (l[m].S < s) lo = m + 1; else hi = m; } return lo; }

        private static bool Frame(Ctx x, ref St st, ref int stars, ref int rare)
        {
            var tr = x.Tr;
            st.T += Dt;
            bool wasSliding = st.Slide > 0f;
            st.Slide = Mathf.Max(0f, st.Slide - Dt);
            if (wasSliding && st.Slide <= 0f && !st.Air && Overhead(x, st)) st.Slide = LaneRun.OverheadHold;
            float start = Mathf.Clamp01(0.4f + st.T * 1.2f);
            float progress = Mathf.Clamp01(st.S / tr.Length);
            if (!st.Air)
            {
                float slope = tr.Slope(st.S);
                float target = x.C.Speed * x.SpeedK * Mathf.Lerp(0.95f, 1.07f, progress) * (1f + Mathf.Clamp(-slope * 0.9f, -0.12f, 0.22f)) * start;
                st.Speed = Mathf.MoveTowards(st.Speed, target, Dt * 7f);
            }
            float prevS = st.S;
            st.S += st.Speed * Dt * (st.Air ? 1f : RunTrack.HorizK(tr.Slope(st.S) + (st.RampIdx >= 0 ? x.Ramps[st.RampIdx].Y / x.Ramps[st.RampIdx].Len : 0f)));
            if (st.Br < 0) { for (int bi = 0; bi < x.C.Branches.Count; bi++) { var b = x.C.Branches[bi]; if (prevS < b.S0 && st.S >= b.S0 && st.Lane == b.Lane && !st.Air) { st.Br = bi; break; } } }
            else if (st.S >= x.C.Branches[st.Br].S1) st.Br = -1;
            var brn = Br(x, st);
            st.BrSplit = brn != null && brn.Split(st.S);
            if (st.BrSplit) st.Lane = brn.Lane;
            float tx = LX(st.Lane) + (brn != null ? brn.Off(st.S) : 0f);
            st.X = Mathf.SmoothDamp(st.X, tx, ref st.Xv, LaneRun.LaneTime / (st.Air ? st.Ac : 1f), 24f, Dt);
            if (Mathf.Abs(st.X - tx) < 0.004f) { st.X = tx; st.Xv = 0f; }
            float surf = Surface(x, st, st.S, st.X, out bool solid, out int ramp);
            st.Ground = BaseH(x, st, st.S);
            if (!st.Air)
            {
                if (st.RampIdx >= 0 && ramp < 0)
                {
                    var r = x.Ramps[st.RampIdx];
                    if (prevS <= r.S + r.Len + 0.01f && st.S > r.S + r.Len - 0.01f)
                    {
                        st.Air = true; st.Vy = r.Param; st.Big = r.Kind == K.BigRamp; st.Gk = RunRamp.GravityScale(r); st.Ac = RunRamp.AirControl(r);
                        if (st.Big) st.Speed = Mathf.Max(st.Speed, Mathf.Max(9.9f, x.C.Speed * 1.05f));
                        st.Y = tr.H(r.S + r.Len) + r.Y;
                        st.Slide = 0f;
                    }
                    else if (!solid) { st.Air = true; st.Vy = Mathf.Max(0f, tr.Slope(st.S) * st.Speed); st.Gk = 1f; st.Ac = 1f; }
                    else st.Y = surf;
                }
                else if (!solid) { st.Air = true; st.Vy = Mathf.Max(0f, tr.Slope(st.S) * st.Speed); st.Gk = 1f; st.Ac = 1f; }
                else st.Y = surf;
                st.RampIdx = ramp;
            }
            if (st.Air)
            {
                st.Vy -= LaneRunCourses.Gravity * st.Gk * Dt;
                st.Y += st.Vy * Dt;
                if (st.Vy <= 0f && solid && st.Y <= surf && st.Y >= surf - 0.7f)
                {
                    st.Y = surf; st.Air = false; st.Big = false; st.RampIdx = ramp; st.Gk = 1f; st.Ac = 1f;
                    if (st.Queued) { st.Queued = false; st.Slide = SlideTime; }
                }
                else if (st.Y < BaseH(x, st, st.S) - 2.4f) return false; // düştü
            }
            // Çarpışma.
            float rel = st.Y - st.Ground;
            int trk = TrackId(x, st);
            bool sliding = st.Slide > 0f && !st.Air;
            float top = rel + (sliding ? SlideTop : StandTop);
            for (int oi = Lower(x.Obs, st.S - 0.7f); oi < x.Obs.Count && x.Obs[oi].It.S <= st.S + 0.7f; oi++)
            {
                var o = x.Obs[oi];
                if (o.It.Track != trk) continue;
                float ox = o.Mover ? MoverX(x, o, st.T) : o.X, y0 = o.Y0, y1 = o.Y1;
                if (o.Gate) { y0 = GateLift(x, o, st.T) * 2.35f; y1 = y0 + 2.3f; }
                if (Mathf.Abs(ox - st.X) > o.HalfW + 0.22f) continue;
                if (top <= y0 + 0.02f || rel >= y1 - 0.02f) continue;
                return false;
            }
            // Toplama: ödülün hizasından geçilen karede (oyunda ±0,75 m pencere; burada tek sayım için geçiş anı).
            float center = rel + (sliding ? 0.45f : 0.9f);
            for (int i = Lower(x.Stars, prevS); i < x.Stars.Count && x.Stars[i].S < st.S; i++)
            {
                var it = x.Stars[i];
                if (it.Track != trk || Mathf.Abs(x.C.ItemX(it, LaneW) - st.X) > 0.75f || Mathf.Abs(center - it.Y) > 0.8f) continue;
                stars++;
            }
            for (int i = Lower(x.Rare, prevS); i < x.Rare.Count && x.Rare[i].S < st.S && i < 31; i++)
            {
                var it = x.Rare[i];
                if (it.Track != trk || Mathf.Abs(x.C.ItemX(it, LaneW) - st.X) > 0.75f || Mathf.Abs(center - it.Y) > 0.7f) continue;
                rare |= 1 << i;
            }
            return true;
        }

        /// <summary>Ayakta durulursa çarpılacak üst engelin altında mı (<see cref="LaneRun"/> UnderOverhead ile aynı).</summary>
        private static bool Overhead(Ctx x, in St st)
        {
            float rel = st.Y - BaseH(x, st, st.S);
            int trk = TrackId(x, st);
            for (int oi = Lower(x.Obs, st.S - 0.7f); oi < x.Obs.Count && x.Obs[oi].It.S <= st.S + 0.7f; oi++)
            {
                var o = x.Obs[oi];
                if (!o.High || o.It.Track != trk || Mathf.Abs(o.X - st.X) > o.HalfW + 0.22f) continue;
                if (rel + StandTop > o.Y0 + 0.02f && rel < o.Y1 - 0.02f) return true;
            }
            return false;
        }

        private static long Key(in St s)
        {
            unchecked
            {
                long k = s.Lane;
                k = k * 64 + Mathf.Clamp(Mathf.RoundToInt((s.X + 8f) * 4f), 0, 63);
                k = k * 2 + (s.Air ? 1 : 0);
                k = k * 64 + Mathf.Clamp(Mathf.RoundToInt(s.Vy) + 32, 0, 63);
                k = k * 64 + Mathf.Clamp(Mathf.RoundToInt((s.Y - s.Ground) * 4f) + 8, 0, 63);
                k = k * 8 + Mathf.Clamp(Mathf.RoundToInt(s.Slide * 8f), 0, 7);
                k = k * 2 + (s.Queued ? 1 : 0);
                k = k * 64 + Mathf.Clamp(Mathf.RoundToInt(s.Speed * 2f), 0, 63);
                k = k * 4 + Mathf.Clamp(s.RampIdx + 1, 0, 3);
                k = k * 4 + Mathf.Clamp(s.Br + 1, 0, 3);
                return k;
            }
        }

        private static readonly (int dir, bool jump, bool down)[] GroundActs =
        {
            (0, false, false), (-1, false, false), (1, false, false), (0, true, false), (0, false, true),
        };
        private static readonly (int dir, bool jump, bool down)[] AirActs =
        {
            (0, false, false), (-1, false, false), (1, false, false), (0, false, true),
        };

        private struct Node { public St S; public int Stars, Rare; }

        /// <summary>
        /// Katmanlı ileri arama: her katman bir karar anı; her düğümden bütün eylemler simüle edilir, aynı nicelenmiş durumdaki
        /// düğümler birleşir (en çok yıldız, nadir ödüllerin birleşimi). Katman başına üst sınır (en çok yıldız tutulur) aramayı
        /// sınırlı tutar. Bitişe ulaşan düğüm varsa çözülebilir.
        /// </summary>
        private static Res Search(Ctx x, St start)
        {
            var layer = new Dictionary<long, Node> { [Key(start)] = new Node { S = start } };
            var res = new Res();
            int guard = (int)(x.Tr.Length / 2f / (Dt * Decide)) + 400;
            for (int step = 0; step < guard && layer.Count > 0; step++)
            {
                var next = new Dictionary<long, Node>(layer.Count * 2);
                foreach (var node in layer.Values)
                {
                    var acts = node.S.Air ? AirActs : GroundActs;
                    foreach (var a in acts)
                    {
                        var n = node.S;
                        if (!(a.dir == 0 && !a.jump && !a.down) && !Act(ref n, a.dir, a.jump, a.down)) continue;
                        int stars = node.Stars, rare = node.Rare;
                        bool alive = true, done = false;
                        for (int f = 0; f < Decide && alive; f++)
                        {
                            alive = Frame(x, ref n, ref stars, ref rare);
                            if (n.S >= x.Tr.Length - 14f && !n.Air) { done = true; break; }
                        }
                        if (n.S > x.Furthest && alive) x.Furthest = n.S;
                        if (!alive) continue;
                        if (done)
                        {
                            res.Ok = true;
                            if (stars > res.Stars) res.Stars = stars;
                            res.Rare |= rare;
                            continue;
                        }
                        long k = Key(n);
                        if (next.TryGetValue(k, out var old))
                        {
                            old.Rare |= rare;
                            if (stars > old.Stars) { old.Stars = stars; old.S = n; }
                            next[k] = old;
                        }
                        else next[k] = new Node { S = n, Stars = stars, Rare = rare };
                    }
                }
                x.States += next.Count;
                if (next.Count > MaxLayer)
                {
                    var list = new List<KeyValuePair<long, Node>>(next);
                    list.Sort((p, q) => q.Value.Stars.CompareTo(p.Value.Stars));
                    next = new Dictionary<long, Node>(MaxLayer);
                    for (int i = 0; i < MaxLayer; i++) next[list[i].Key] = list[i].Value;
                }
                layer = next;
            }
            return res;
        }

        private const int MaxLayer = 1500;
    }
}
