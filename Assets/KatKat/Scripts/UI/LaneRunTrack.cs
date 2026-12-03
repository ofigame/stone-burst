using System.Collections.Generic;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>Yol parçasının yüzeyi: kara, köprü ya da boşluk (hendek, vadi; sıçrayarak geçilir).</summary>
    public enum RunSurf { Ground, Bridge, Gap }

    /// <summary>
    /// Yol parçası: uzunluk (m), toplam dönüş (derece, + sağa), toplam yükseklik değişimi (m). Dönüş ve yükselme parça boyunca
    /// yumuşak adımla (smoothstep) dağılır: parça uçlarında eğrilik ve eğim sıfır, birleşimler keskin köşe yapmaz.
    /// </summary>
    [System.Serializable]
    public struct RunSeg
    {
        public float Len, Turn, Rise;
        public RunSurf Surf;
        public RunSeg(float len, float turn = 0f, float rise = 0f, RunSurf surf = RunSurf.Ground) { Len = len; Turn = turn; Rise = rise; Surf = surf; }
    }

    /// <summary>Koşucu hareket durumu (teknik belge §7). Tek bir değer: çelişkili durumlar (zıplarken kayma vb.) oluşamaz.</summary>
    public enum RunState { Running, Jumping, Sliding, RampLaunch, Airborne, Landing, Stumbling, Recovering, Falling, Finished }

    public enum RunItemKind
    {
        // Toplananlar
        Star, Moves, Rocket,
        // Şerit değiştir
        Block, Crate, Rock, Column, Mushroom, Ice,
        // Zıpla
        LowWall, Log,
        // Eğil / kay
        Arch, Branch,
        // Hareketli
        Mover, Gate,
        // Yol geometrisi
        Hole, Ramp, BigRamp,
        // Süs
        Tree, BigRock, Waterfall,
    }

    /// <summary>
    /// Parkur öğesi (yolun yerel koordinatı: S = yol boyu metre, Lane 0 sol 1 orta 2 sağ). Lane2: birden çok şerit kaplayan öğede
    /// son şerit. Y: yüzeyden yükseklik (toplananlar), rampa yüksekliği. Len: rampa ve eksik tahta uzunluğu. Param: rampa fırlatma
    /// hızı, hareketlinin periyodu, süsün yan uzaklığı. Phase: hareketlinin faz kayması (0–1).
    /// </summary>
    [System.Serializable]
    public struct RunItem
    {
        public RunItemKind Kind;
        public float S, Y, Len, Param, Phase;
        public int Lane, Lane2;
        /// <summary>Hangi yolda: 0 ana yol, &gt;0 alternatif güzergâh kimliği (<see cref="RunBranch.Id"/>).</summary>
        public int Track;
        /// <summary>Rampa yerçekimi çarpanı (0 = 1; belge §8: Kristal Ay için uzun havada kalma rampası). Normal zıplama her gezegende aynı.</summary>
        public float Grav;
    }

    [System.Serializable]
    public struct RunMark { public string Name; public float S; }

    /// <summary>Yıldız desenleri (belge §17).</summary>
    public enum RunStarPattern { StraightLine, ZigZag, JumpArc, RampArc, LaneTransition, BridgeLine, DownhillChain, SlideLine, RiskPath, FinalStarCluster }

    /// <summary>
    /// Alternatif güzergâh (belge §21): ana yolun bir şeridinden (Lane) ayrılan, kendi kimliği olan ayrı yol. Yanal kayma ve
    /// yükselme yumuşak adımla başlar ve biter (konum, yön ve hız sürekliliği; ayrıldığı ve birleştiği yerde ana şeritle aynı
    /// nokta). Çatalda o şeritte olan güzergâha girer; ayrıldıktan sonra iki yol arasında şerit değiştirerek geçilemez.
    /// </summary>
    [System.Serializable]
    public sealed class RunBranch
    {
        public int Id = 1, Lane = 2;
        public float S0, S1, Offset = 4.2f, Height = 1.6f, Blend = 11f;
        public float Len => S1 - S0;
        private float W(float s)
        {
            if (s <= S0 || s >= S1) return 0f;
            float a = Mathf.Clamp01((s - S0) / Blend), b = Mathf.Clamp01((S1 - s) / Blend);
            float k = Mathf.Min(a, b);
            return k * k * (3f - 2f * k);
        }
        /// <summary>Ana şeride göre yanal kayma (m).</summary>
        public float Off(float s) => Offset * W(s);
        /// <summary>Ana yola göre yükseklik (m).</summary>
        public float Rise(float s) => Height * W(s);
        /// <summary>Bu noktada güzergâh ana şeritten ayrılmış mı (şerit değiştirme kilitli).</summary>
        public bool Split(float s) => Mathf.Abs(Off(s)) > 0.35f;
        public RunBranch Clone() => (RunBranch)MemberwiseClone();
    }

    /// <summary>Engelin geçilmesi için gereken hareket.</summary>
    public enum RunAction { None, ChangeLane, Jump, Slide, Timing, Geometry }
    /// <summary>Hareket deseni (belirlenimli).</summary>
    public enum RunMove { None, LaneShuttle, VerticalGate }

    /// <summary>Engel tanımı (belge §12): şerit maskesi (bit 0 sol, 1 orta, 2 sağ), ölçüler, gereken hareket, uyarı mesafesi.</summary>
    public struct RunObstacleDef
    {
        public RunItemKind Type; public int TrackId; public float Distance; public int LaneMask;
        public float Width, Height, Depth, Y0; public RunAction Required; public RunMove Pattern; public float Period, Phase, WarningDistance;
        public override string ToString() => $"{Type} {Distance:0.#} m şerit {System.Convert.ToString(LaneMask, 2).PadLeft(3, '0')} {Required}";
    }

    public static class RunObstacles
    {
        /// <summary>Belge §15: tepki 0,8 sn, güvenlik payı 0,3 sn.</summary>
        public const float Reaction = 0.8f, Margin = 0.3f;

        public static bool IsObstacle(RunItemKind k) =>
            k != RunItemKind.Star && k != RunItemKind.Moves && k != RunItemKind.Rocket && k != RunItemKind.Ramp && k != RunItemKind.BigRamp &&
            k != RunItemKind.Tree && k != RunItemKind.BigRock && k != RunItemKind.Waterfall;

        public static float ActionTime(RunAction a) => a == RunAction.ChangeLane ? 0.2f : a == RunAction.Jump ? 0.15f : a == RunAction.Slide ? 0.15f : a == RunAction.Timing ? 0.5f : 0.2f;

        public static RunObstacleDef Def(RunItem it, float speed)
        {
            var d = new RunObstacleDef { Type = it.Kind, TrackId = it.Track, Distance = it.S, Period = it.Param, Phase = it.Phase, Depth = 0.9f };
            for (int l = it.Lane; l <= it.Lane2; l++) d.LaneMask |= 1 << l;
            int lanes = it.Lane2 - it.Lane + 1;
            d.Width = lanes > 1 ? lanes * LaneRun.LaneW - 0.12f : 1.1f;
            d.Height = LaneRunCourses.BlockTop;
            switch (it.Kind)
            {
                case RunItemKind.LowWall: case RunItemKind.Log: d.Height = 0.6f; d.Depth = 0.5f; d.Required = RunAction.Jump; break;
                case RunItemKind.Arch: case RunItemKind.Branch: d.Y0 = 1f; d.Height = 3.2f; d.Required = RunAction.Slide; break;
                case RunItemKind.Mover: d.Required = RunAction.Timing; d.Pattern = RunMove.LaneShuttle; d.Width = 1.1f; for (int l = it.Lane; l <= it.Lane2; l++) d.LaneMask |= 1 << l; break;
                case RunItemKind.Gate: d.Required = RunAction.Timing; d.Pattern = RunMove.VerticalGate; d.Height = 2.3f; break;
                case RunItemKind.Hole: d.Required = RunAction.Jump; d.Height = 0f; d.Depth = it.Len; break;
                default: d.Required = RunAction.ChangeLane; break;
            }
            d.WarningDistance = speed * (Reaction + ActionTime(d.Required) + Margin);
            return d;
        }
    }

    /// <summary>Rampa teknik bilgisi (belge §8).</summary>
    public struct RunRampInfo
    {
        public float EntryDistance, LaunchDistance, RampLength, LaunchAngle, LaunchSpeed, GravityScale, LandingDistance, AirControlMultiplier, FlightTime, Apex;
        public int LandingLane0, LandingLane1;
        /// <summary>İniş sağlam yüzeyde mi (boşluk, eksik tahta değil).</summary>
        public bool SafeLanding;
        public override string ToString() =>
            $"rampa {EntryDistance:0.#}–{LaunchDistance:0.#} m açı {LaunchAngle:0}° hız {LaunchSpeed:0.0} m/sn → iniş {LandingDistance:0.#} m (uçuş {FlightTime:0.00} sn, tepe {Apex:0.0} m) {(SafeLanding ? "güvenli" : "GÜVENSİZ")}";
    }

    /// <summary>Rampa fizik parametreleri ve önceden örneklenen sıçrama eğrisi (oyun, doğrulayıcı ve editör aynı değerleri kullanır).</summary>
    public static class RunRamp
    {
        public static float GravityScale(RunItem r) => r.Grav > 0f ? r.Grav : 1f;
        /// <summary>Havada şerit kontrol çarpanı: büyük rampada biraz azalır (uçuş daha ağır hissedilsin, kontrol korunur).</summary>
        public static float AirControl(RunItem r) => r.Kind == RunItemKind.BigRamp ? 0.85f : 1f;
        /// <summary>Fırlatma yatay hızı: büyük rampada en az 9,9 m/sn (vadi sıçraması tutarlı olsun).</summary>
        public static float LaunchVx(RunItem r, float speed, float courseSpeed) => r.Kind == RunItemKind.BigRamp ? Mathf.Max(speed, Mathf.Max(9.9f, courseSpeed * 1.05f)) : speed;

        /// <summary>Sıçrama eğrisini gerçek yüzey yüksekliğiyle örnekler (0,02 sn adım). İniş noktası, uçuş süresi ve tepe.</summary>
        public static RunRampInfo Info(RunCourse c, RunTrack tr, RunItem r, float speed)
        {
            float vx = LaunchVx(r, speed, c.Speed), vy = r.Param, g = LaneRunCourses.Gravity * GravityScale(r);
            float s0 = r.S + r.Len;
            var info = new RunRampInfo
            {
                EntryDistance = r.S, LaunchDistance = s0, RampLength = r.Len, GravityScale = GravityScale(r), AirControlMultiplier = AirControl(r),
                LaunchAngle = Mathf.Atan2(vy, vx) * Mathf.Rad2Deg, LaunchSpeed = Mathf.Sqrt(vx * vx + vy * vy), LandingLane0 = r.Lane, LandingLane1 = r.Lane2,
            };
            float y = tr.H(s0) + r.Y, s = s0, t = 0f, top = y;
            for (int i = 0; i < 1000; i++)
            {
                t += 0.02f; vy -= g * 0.02f; s += vx * 0.02f; y += vy * 0.02f;
                top = Mathf.Max(top, y);
                bool solid = s > tr.Length || tr.Surf(s) != RunSurf.Gap;
                if (vy <= 0f && y <= tr.H(s))
                {
                    if (solid)
                        foreach (var h in c.Items)
                            if (h.Kind == RunItemKind.Hole && s >= h.S && s <= h.S + h.Len && h.Lane >= r.Lane && h.Lane <= r.Lane2) solid = false;
                    info.LandingDistance = s; info.FlightTime = t; info.SafeLanding = solid;
                    break;
                }
            }
            info.Apex = top - (tr.H(s0) + r.Y) + r.Y;
            return info;
        }
    }

    /// <summary>
    /// Önceden tasarlanmış parkur tanımı (kullanıcı, madde 13: "tamamen rastgele oluşturulmamalı … önceden tasarlanmış ve çözülebilir
    /// parkur parçaları"; "ScriptableObject tabanlı parkur tanımları"). Şimdilik kodda veri; parkur sayısı artınca aynı alanlarla
    /// ScriptableObject'e taşınır.
    /// </summary>
    public sealed class RunCourse
    {
        public string Name;
        public float Speed = 9.4f;
        public readonly List<RunSeg> Segs = new List<RunSeg>();
        public readonly List<RunItem> Items = new List<RunItem>();
        /// <summary>Alternatif güzergâhlar (belge §21).</summary>
        public readonly List<RunBranch> Branches = new List<RunBranch>();
        /// <summary>Senaryo üretiminde kullanılan tohum ve tanım sürümü (belge §26: aynı tohum aynı parkur, sürümlü).</summary>
        public int Seed, Version = 1;
        /// <summary>Önemli anlar (bölüm adı ve S): editör, ekran yakalama.</summary>
        public readonly List<RunMark> Marks = new List<RunMark>();
        public RunCourse Mark(string name, float s) { Marks.Add(new RunMark { Name = name, S = s }); return this; }

        public RunBranch BranchById(int id) { foreach (var b in Branches) if (b.Id == id) return b; return null; }

        /// <summary>Öğenin yol çerçevesindeki yanal konumu (alternatif güzergâh kayması dahil).</summary>
        public float ItemX(RunItem it, float laneW)
        {
            float x = ((it.Lane - 1) + (it.Lane2 - 1)) * 0.5f * laneW;
            var b = it.Track > 0 ? BranchById(it.Track) : null;
            return b != null ? x + b.Off(it.S) : x;
        }

        /// <summary>Öğenin bulunduğu yüzeyin ana yola göre yüksekliği.</summary>
        public float ItemBase(RunItem it)
        {
            var b = it.Track > 0 ? BranchById(it.Track) : null;
            return b != null ? b.Rise(it.S) : 0f;
        }

        public float Length { get { float l = 0f; foreach (var s in Segs) l += s.Len; return l; } }

        public RunCourse Seg(float len, float turn = 0f, float rise = 0f, RunSurf surf = RunSurf.Ground) { Segs.Add(new RunSeg(len, turn, rise, surf)); return this; }

        public RunCourse Add(RunItemKind k, float s, int lane, float y = 0f, float len = 0f, float param = 0f, int lane2 = -1, float phase = 0f)
        {
            Items.Add(new RunItem { Kind = k, S = s, Lane = lane, Lane2 = lane2 < 0 ? lane : lane2, Y = y, Len = len, Param = param, Phase = phase });
            return this;
        }

        /// <summary>Aynalama: virajlar ters yöne, şeritler sağ-sol, yan süsler karşı tarafa.</summary>
        public RunCourse Mirror()
        {
            for (int i = 0; i < Segs.Count; i++) { var s = Segs[i]; s.Turn = -s.Turn; Segs[i] = s; }
            foreach (var br in Branches) { br.Lane = 2 - br.Lane; br.Offset = -br.Offset; }
            for (int i = 0; i < Items.Count; i++)
            {
                var it = Items[i];
                int a = 2 - it.Lane2, b = 2 - it.Lane;
                it.Lane = a; it.Lane2 = b;
                if (it.Kind == RunItemKind.Tree || it.Kind == RunItemKind.BigRock || it.Kind == RunItemKind.Waterfall) it.Param = -it.Param;
                Items[i] = it;
            }
            return this;
        }

        /// <summary>
        /// Yıldız deseni (belge §17). Zıplama ve rampa yayı gerçek fizikten (<see cref="LaneRunCourses.JumpV"/>, yerçekimi) hesaplanır.
        /// lane2: geçiş desenlerinde hedef şerit. track: alternatif güzergâh.
        /// </summary>
        public RunCourse Pattern(RunStarPattern p, float s, int lane, int n = 5, int lane2 = -1, int track = 0)
        {
            int first = Items.Count;
            switch (p)
            {
                case RunStarPattern.StraightLine: Stars(s, lane, n); break;
                case RunStarPattern.BridgeLine: Stars(s, lane, n, 1.3f); break;
                case RunStarPattern.SlideLine: Stars(s, lane, n, 1.4f, 0.45f); break;
                case RunStarPattern.ZigZag: ZigZag(s, lane, lane2 < 0 ? 2 - lane : lane2, n, 2.4f); break;
                case RunStarPattern.DownhillChain: for (int i = 0; i < n; i++) Add(RunItemKind.Star, s + i * Speed * 0.17f, lane, 0.9f); break;
                case RunStarPattern.LaneTransition:
                {
                    // Şerit değiştirme anı: önce mevcut şeritte, sonra hedef şeritte (geçiş ≈0,2 sn = ≈2 m).
                    int to = lane2 < 0 ? 1 : lane2;
                    for (int i = 0; i < n; i++) Add(RunItemKind.Star, s + i * 1.6f, i < n / 2 ? lane : to, 0.9f);
                    break;
                }
                case RunStarPattern.JumpArc:
                {
                    float len = Speed * LaneRunCourses.JumpAir;
                    for (int i = 0; i < n; i++) { float t = 0.1f + 0.8f * i / Mathf.Max(1, n - 1); Add(RunItemKind.Star, s - len * 0.5f + t * len, lane, 0.9f + 4f * LaneRunCourses.JumpApex * t * (1f - t)); }
                    break;
                }
                case RunStarPattern.RiskPath: Stars(s, lane, n, 1.5f); break;
                case RunStarPattern.FinalStarCluster: for (int l = 0; l < 3; l++) Stars(s, l, n, 1.4f); break;
                case RunStarPattern.RampArc: break; // LaneRunCourses.Flight (rampa hızına bağlı)
            }
            if (track != 0) for (int i = first; i < Items.Count; i++) { var it = Items[i]; it.Track = track; Items[i] = it; }
            return this;
        }

        /// <summary>Düz yıldız dizisi.</summary>
        public RunCourse Stars(float s, int lane, int n, float gap = 1.6f, float y = 0.9f)
        {
            for (int i = 0; i < n; i++) Add(RunItemKind.Star, s + i * gap, lane, y);
            return this;
        }

        /// <summary>Zikzak: şeritler arasında gidip gelen yıldızlar (a → b → a …).</summary>
        public RunCourse ZigZag(float s, int a, int b, int n, float gap = 2.2f, float y = 0.9f)
        {
            for (int i = 0; i < n; i++)
            {
                int phase = i % 4; // a, orta, b, orta
                int lane = phase == 0 ? a : phase == 2 ? b : (a + b) / 2;
                Add(RunItemKind.Star, s + i * gap, lane, y);
            }
            return this;
        }

        /// <summary>Yay: zıplama ya da sıçrama yolunu gösteren yıldızlar (parabol).</summary>
        public RunCourse Arc(float s, int lane, int n, float len, float peak, float y0 = 0.9f)
        {
            for (int i = 0; i < n; i++)
            {
                float t = n == 1 ? 0.5f : i / (float)(n - 1);
                Add(RunItemKind.Star, s + t * len, lane, y0 + 4f * peak * t * (1f - t));
            }
            return this;
        }
    }

    /// <summary>
    /// Spline yol: parçalardan örneklenmiş merkez çizgisi (0,5 m aralık). Şerit ve yükseklik yolun yerel çerçevesinde:
    /// Point(s, x, y) = merkez + sağ × x + yukarı × y. Sağ vektör yatay kalır (şeritler virajda da yatay).
    /// </summary>
    public sealed class RunTrack
    {
        public const float Ds = 0.5f;
        private readonly List<Vector3> _p = new List<Vector3>();
        private readonly List<float> _yaw = new List<float>();
        private readonly List<RunSurf> _surf = new List<RunSurf>();
        /// <summary>Yay uzunluğu tablosu (belge §3 "Arc Length Lookup Table"): başlangıçtan itibaren gerçek 3B yol mesafesi (m).</summary>
        private readonly List<float> _arc = new List<float>();
        /// <summary>Üç şerit toplam genişliği (belge §4: 3 × 1,45 m).</summary>
        public const float Width = 4.35f;
        public float Length { get; }
        /// <summary>Gerçek (eğimli) yol uzunluğu, m.</summary>
        public float ArcLength => _arc.Count > 0 ? _arc[_arc.Count - 1] : 0f;
        public float MinY { get; private set; } = float.MaxValue;
        public float MaxY { get; private set; } = float.MinValue;
        public Vector3 Centroid { get; }

        public RunTrack(IList<RunSeg> segs)
        {
            float total = 0f;
            foreach (var s in segs) total += s.Len;
            Length = total;
            int n = Mathf.CeilToInt(total / Ds) + 1;
            float yaw0 = 0f, h0 = 0f, segStart = 0f;
            int si = 0;
            Vector3 pos = Vector3.zero;
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                float s = Mathf.Min(i * Ds, total);
                while (si < segs.Count - 1 && s > segStart + segs[si].Len)
                {
                    yaw0 += segs[si].Turn; h0 += segs[si].Rise; segStart += segs[si].Len; si++;
                }
                var seg = segs[si];
                float t = seg.Len <= 0f ? 1f : Mathf.Clamp01((s - segStart) / seg.Len);
                float sm = t * t * (3f - 2f * t);
                float yaw = yaw0 + seg.Turn * sm;
                float h = h0 + seg.Rise * sm;
                if (i > 0)
                {
                    float mid = (_yaw[i - 1] + yaw) * 0.5f * Mathf.Deg2Rad;
                    pos += new Vector3(Mathf.Sin(mid), 0f, Mathf.Cos(mid)) * Ds;
                }
                var p = new Vector3(pos.x, h, pos.z);
                _arc.Add(i == 0 ? 0f : _arc[i - 1] + Vector3.Distance(_p[i - 1], p));
                _p.Add(p);
                _yaw.Add(yaw);
                _surf.Add(seg.Surf);
                MinY = Mathf.Min(MinY, h); MaxY = Mathf.Max(MaxY, h);
                sum += p;
            }
            Centroid = sum / Mathf.Max(1, _p.Count);
        }

        private void Idx(float s, out int i, out float f)
        {
            float u = Mathf.Clamp(s, 0f, Length) / Ds;
            i = Mathf.Min(_p.Count - 2, Mathf.FloorToInt(u));
            if (i < 0) i = 0;
            f = Mathf.Clamp01(u - i);
        }

        public Vector3 Center(float s)
        {
            if (s > Length) return Center(Length) + Forward(Length) * (s - Length);
            if (s < 0f) return Center(0f) + Forward(0f) * s;
            Idx(s, out int i, out float f);
            return Vector3.Lerp(_p[i], _p[i + 1], f);
        }

        public float H(float s) => Center(s).y;

        public float Yaw(float s)
        {
            Idx(s, out int i, out float f);
            return Mathf.Lerp(_yaw[i], _yaw[i + 1], f);
        }

        /// <summary>Yatay ileri yön.</summary>
        public Vector3 Forward(float s) { float y = Yaw(s) * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(y), 0f, Mathf.Cos(y)); }
        public Vector3 Right(float s) { float y = Yaw(s) * Mathf.Deg2Rad; return new Vector3(Mathf.Cos(y), 0f, -Mathf.Sin(y)); }

        /// <summary>Eğim (dh/ds).</summary>
        public float Slope(float s) => (H(s + 0.5f) - H(s - 0.5f)) / 1f;

        public RunSurf Surf(float s)
        {
            if (s < 0f || s > Length) return RunSurf.Ground;
            Idx(s, out int i, out float f);
            return f < 0.5f ? _surf[i] : _surf[i + 1];
        }

        public Vector3 Point(float s, float x, float y) => Center(s) + Right(s) * x + Vector3.up * y;

        /// <summary>Yatay mesafe s'ye kadar gerçek 3B yol mesafesi (UV ve ölçümler bu değeri kullanır).</summary>
        public float Arc(float s)
        {
            if (s <= 0f) return s;
            if (s >= Length) return ArcLength + (s - Length);
            Idx(s, out int i, out float f);
            return Mathf.Lerp(_arc[i], _arc[i + 1], f);
        }

        /// <summary>Gerçek yol mesafesinden (Arc) yatay mesafeye (S) dönüşüm (ikili arama).</summary>
        public float SAtArc(float a)
        {
            if (a <= 0f) return a;
            if (a >= ArcLength) return Length + (a - ArcLength);
            int lo = 0, hi = _arc.Count - 1;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (_arc[m] <= a) lo = m; else hi = m; }
            float d = _arc[hi] - _arc[lo];
            return Mathf.Min(Length, (lo + (d > 1e-5f ? (a - _arc[lo]) / d : 0f)) * Ds);
        }

        /// <summary>Yatay ilerleme katsayısı: yüzey boyunca v hızla koşan, eğimde yatayda v/√(1+eğim²) ilerler (belge §3: hareket metre cinsinden).</summary>
        public static float HorizK(float slope) => 1f / Mathf.Sqrt(1f + slope * slope);

        /// <summary>Yerel eğrilik (1/m, + sağa). Yarıçap = 1/|eğrilik|.</summary>
        public float Curvature(float s) => (Yaw(s + 0.5f) - Yaw(s - 0.5f)) * Mathf.Deg2Rad;

        /// <summary>Eğim açısı (derece).</summary>
        public float SlopeDeg(float s) => Mathf.Atan(Slope(s)) * Mathf.Rad2Deg;

        /// <summary>3B teğet (eğimi içeren ileri yön).</summary>
        public Vector3 Tangent(float s) => (Forward(s) + Vector3.up * Slope(s)).normalized;

        /// <summary>Yol yüzeyinin yukarı yönü. Sağ vektör yatay kalır → yol kendi ekseni etrafında burulmaz (paralel taşıma ile aynı).</summary>
        public Vector3 Up(float s) => Vector3.Cross(Tangent(s), Right(s)).normalized;

        public Quaternion Rot(float s, float pitchK = 0f)
        {
            float pitch = -Mathf.Atan(Slope(s)) * Mathf.Rad2Deg * pitchK;
            return Quaternion.Euler(pitch, Yaw(s), 0f);
        }
    }
}
