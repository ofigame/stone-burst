using System.Collections.Generic;
using UnityEngine;
using K = KatKat.UI.RunItemKind;

namespace KatKat.UI
{
    public enum RunIssueLevel { Warning, Error }

    /// <summary>Parkur denetim bulgusu: nerede (S, şerit, yol), ne kadar ciddi, ne.</summary>
    public struct RunIssue
    {
        public float S; public int Lane, Track; public RunIssueLevel Level; public string Code, Msg;
        public override string ToString() => $"{(Level == RunIssueLevel.Error ? "HATA" : "uyarı")} {S:0.0} m [{Code}] {Msg}";
    }

    /// <summary>
    /// 2026-12-03 parkur denetimi (teknik belge §14, §15, §19, §22): çözülebilirliğin yanında tasarım kuralları —
    /// eğim ≤ 20°, viraj yarıçapı ≥ 15 m, engel boşlukta / eksik tahtada değil, yıldız engelin içinde değil, engel uyarı
    /// mesafesinden (hız × (0,8 sn tepki + hareket + 0,3 sn pay)) kamerada görünür (görüş açısı ve tepe arkası örtmesi; oyunun
    /// kamerası <see cref="RunCamera"/> ile), ardışık engeller arasında hareket payı, rampa inişi güvenli ve inişte engel yok,
    /// alternatif güzergâh boşluk üstünde değil. Editör aracı ve testler bunu kullanır.
    /// </summary>
    public static class RunCourseCheck
    {
        public const float MaxSlopeDeg = 20f, MinRadius = 15f;
        /// <summary>Görünürlük denetiminde varsayılan ekran oranı (dikey telefon 9:16).</summary>
        public const float Aspect = 0.5625f;

        public static List<RunIssue> Run(RunCourse c, bool solve = true)
        {
            var list = new List<RunIssue>();
            var tr = new RunTrack(c.Segs);
            Geometry(c, tr, list);
            Placement(c, tr, list);
            Visibility(c, tr, list);
            Spacing(c, list);
            Ramps(c, tr, list);
            Branches(c, tr, list);
            if (solve)
            {
                var v = LaneRunValidate.Check(c);
                if (!v.Solvable) Add(list, v.FurthestS, -1, 0, RunIssueLevel.Error, "çözüm", $"bitişe temiz güzergâh yok; en ileri {v.FurthestS:0.0} m");
                foreach (float s in v.RareAll) if (!v.RareReachable.Contains(s)) Add(list, s, -1, 0, RunIssueLevel.Warning, "ödül", "nadir ödüle temiz güzergâhtan ulaşılamıyor");
                if (v.Solvable && v.BestStars < v.TotalStars * 0.6f) Add(list, 0f, -1, 0, RunIssueLevel.Warning, "yıldız", $"tek güzergâhta yıldızların ancak {v.BestStars}/{v.TotalStars}'i");
            }
            list.Sort((a, b) => a.S.CompareTo(b.S));
            return list;
        }

        public static int Errors(List<RunIssue> l) { int n = 0; foreach (var i in l) if (i.Level == RunIssueLevel.Error) n++; return n; }

        private static void Add(List<RunIssue> l, float s, int lane, int track, RunIssueLevel lv, string code, string msg) =>
            l.Add(new RunIssue { S = s, Lane = lane, Track = track, Level = lv, Code = code, Msg = msg });

        private static void Geometry(RunCourse c, RunTrack tr, List<RunIssue> l)
        {
            float slopeFrom = -1f, slopeMax = 0f, curvFrom = -1f, rMin = 1e9f;
            for (float s = 0.5f; s < tr.Length - 0.5f; s += 0.5f)
            {
                float d = Mathf.Abs(tr.SlopeDeg(s));
                if (d > MaxSlopeDeg) { if (slopeFrom < 0f) slopeFrom = s; slopeMax = Mathf.Max(slopeMax, d); }
                else if (slopeFrom >= 0f) { Add(l, slopeFrom, -1, 0, RunIssueLevel.Error, "eğim", $"eğim {slopeMax:0}° (en çok {MaxSlopeDeg:0}°), {slopeFrom:0}–{s:0} m"); slopeFrom = -1f; slopeMax = 0f; }
                float k = Mathf.Abs(tr.Curvature(s));
                float r = k > 1e-5f ? 1f / k : 1e9f;
                if (r < MinRadius) { if (curvFrom < 0f) curvFrom = s; rMin = Mathf.Min(rMin, r); }
                else if (curvFrom >= 0f) { Add(l, curvFrom, -1, 0, RunIssueLevel.Error, "viraj", $"viraj yarıçapı {rMin:0.0} m (en az {MinRadius:0} m), {curvFrom:0}–{s:0} m"); curvFrom = -1f; rMin = 1e9f; }
            }
        }

        private static void Placement(RunCourse c, RunTrack tr, List<RunIssue> l)
        {
            foreach (var it in c.Items)
            {
                if (!RunObstacles.IsObstacle(it.Kind) || it.Kind == K.Hole) continue;
                if (it.Track == 0 && tr.Surf(it.S) == RunSurf.Gap) Add(l, it.S, it.Lane, 0, RunIssueLevel.Error, "boşluk", $"{it.Kind} boşluğun üstünde");
                if (it.Track == 0)
                    foreach (var h in c.Items)
                        if (h.Kind == K.Hole && it.S >= h.S - 0.5f && it.S <= h.S + h.Len + 0.5f && h.Lane >= it.Lane && h.Lane <= it.Lane2)
                            Add(l, it.S, h.Lane, 0, RunIssueLevel.Error, "boşluk", $"{it.Kind} eksik tahtanın üstünde");
            }
            foreach (var p in c.Items)
            {
                if (p.Kind != K.Star && p.Kind != K.Moves && p.Kind != K.Rocket) continue;
                foreach (var o in c.Items)
                {
                    if (!RunObstacles.IsObstacle(o.Kind) || o.Kind == K.Hole || o.Track != p.Track) continue;
                    if (p.Lane < o.Lane || p.Lane > o.Lane2) continue;
                    var d = RunObstacles.Def(o, c.Speed);
                    if (Mathf.Abs(p.S - o.S) > d.Depth * 0.5f + 0.35f) continue;
                    float y0 = d.Y0, y1 = d.Y0 + d.Height;
                    if (o.Kind == K.Gate || o.Kind == K.Mover) { Add(l, p.S, p.Lane, p.Track, RunIssueLevel.Warning, "yıldız", $"{p.Kind} hareketli engelin hizasında"); continue; }
                    if (p.Y + 0.35f > y0 && p.Y - 0.35f < y1) Add(l, p.S, p.Lane, p.Track, RunIssueLevel.Error, "yıldız", $"{p.Kind} {o.Kind} engelinin içinde");
                }
            }
        }

        /// <summary>Engel, uyarı mesafesindeyken oyunun kamerasından görünüyor mu (görüş açısı ve yol profilinin örtmesi).</summary>
        public static bool Visible(RunCourse c, RunTrack tr, RunItem it, float speed, out string why)
        {
            why = null;
            var d = RunObstacles.Def(it, speed);
            float sr = it.S - d.WarningDistance;
            if (sr < 4f) return true; // başlangıçta görünürlük giriş sahnesinde
            float ox = c.ItemX(it, LaneRun.LaneW), baseY = c.ItemBase(it);
            float ry = tr.H(sr);
            var brn = it.Track > 0 ? c.BranchById(it.Track) : null;
            var pose = RunCamera.Pose(tr, sr, ox + (brn != null ? brn.Off(sr) : 0f), ry + (brn != null ? brn.Rise(sr) : 0f), speed, 0f, 0f);
            float top = it.Kind == K.Hole ? 0.05f : d.Y0 + d.Height * 0.5f;
            var target = tr.Point(it.S, ox, baseY + Mathf.Min(top, 1.6f));
            var rot = Quaternion.LookRotation(pose.Look - pose.Pos, Vector3.up);
            var loc = Quaternion.Inverse(rot) * (target - pose.Pos);
            if (loc.z <= 0.5f) { why = "kameranın arkasında"; return false; }
            float vfov = Mathf.Clamp(2f * Mathf.Atan(0.4f / Aspect) * Mathf.Rad2Deg, 50f, 82f);
            float hfov = 2f * Mathf.Atan(Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad) * Aspect) * Mathf.Rad2Deg;
            float ax = Mathf.Atan2(loc.x, loc.z) * Mathf.Rad2Deg, ay = Mathf.Atan2(loc.y, loc.z) * Mathf.Rad2Deg;
            if (Mathf.Abs(ax) > hfov * 0.5f) { why = $"görüş açısı dışında (yatay {ax:0}°)"; return false; }
            if (Mathf.Abs(ay) > vfov * 0.5f) { why = $"görüş açısı dışında (dikey {ay:0}°)"; return false; }
            // Tepe örtmesi: kamera–engel doğrusu yol yüzeyinin altına iniyor mu.
            float sc = sr - RunCamera.Back;
            for (int k = 2; k < 30; k++)
            {
                float t = k / 30f;
                var p = Vector3.Lerp(pose.Pos, target, t);
                float s = Mathf.Lerp(sc, it.S, t);
                if (p.y < tr.H(s) - 0.02f) { why = $"tepe arkasında ({s:0} m'deki yüzey örtüyor)"; return false; }
            }
            return true;
        }

        private static void Visibility(RunCourse c, RunTrack tr, List<RunIssue> l)
        {
            foreach (var it in c.Items)
            {
                if (!RunObstacles.IsObstacle(it.Kind)) continue;
                if (!Visible(c, tr, it, c.Speed, out string why))
                    Add(l, it.S, it.Lane, it.Track, RunIssueLevel.Error, "görüş", $"{it.Kind} uyarı mesafesinde ({RunObstacles.Def(it, c.Speed).WarningDistance:0.0} m) görünmüyor: {why}");
            }
        }

        private static void Spacing(RunCourse c, List<RunIssue> l)
        {
            var obs = c.Items.FindAll(i => RunObstacles.IsObstacle(i.Kind));
            obs.Sort((a, b) => a.S.CompareTo(b.S));
            for (int i = 1; i < obs.Count; i++)
            {
                var b = obs[i];
                var db = RunObstacles.Def(b, c.Speed);
                for (int j = i - 1; j >= 0; j--)
                {
                    var a = obs[j];
                    float gap = b.S - a.S;
                    if (gap > c.Speed * 2f) break;
                    if (a.Track != b.Track || gap < 0.3f) continue;
                    var da = RunObstacles.Def(a, c.Speed);
                    if ((da.LaneMask & db.LaneMask) == 0 || da.Required == db.Required) continue;
                    float need = c.Speed * (RunObstacles.ActionTime(db.Required) + RunObstacles.Margin);
                    if (gap < need) Add(l, b.S, b.Lane, b.Track, RunIssueLevel.Warning, "aralık", $"{a.Kind}→{b.Kind} arası {gap:0.0} m (hareket payı {need:0.0} m)");
                }
            }
        }

        private static void Ramps(RunCourse c, RunTrack tr, List<RunIssue> l)
        {
            foreach (var r in c.Items)
            {
                if (r.Kind != K.Ramp && r.Kind != K.BigRamp) continue;
                var info = RunRamp.Info(c, tr, r, c.Speed);
                if (!info.SafeLanding) Add(l, info.LandingDistance, r.Lane, 0, RunIssueLevel.Error, "rampa", $"rampa ({r.S:0} m) inişi güvensiz: {info.LandingDistance:0.0} m");
                foreach (var o in c.Items)
                {
                    if (!RunObstacles.IsObstacle(o.Kind) || o.Kind == K.Hole || o.Track != 0) continue;
                    if (o.Lane2 < r.Lane || o.Lane > r.Lane2) continue;
                    if (o.S > info.LaunchDistance && Mathf.Abs(o.S - info.LandingDistance) < 3f)
                        Add(l, o.S, o.Lane, 0, RunIssueLevel.Error, "rampa", $"rampa inişinde ({info.LandingDistance:0.0} m) {o.Kind}");
                }
            }
        }

        private static void Branches(RunCourse c, RunTrack tr, List<RunIssue> l)
        {
            foreach (var b in c.Branches)
            {
                if (b.S1 - b.S0 < b.Blend * 2f + 5f) Add(l, b.S0, b.Lane, b.Id, RunIssueLevel.Error, "güzergâh", $"güzergâh çok kısa ({b.Len:0} m)");
                for (float s = b.S0; s <= b.S1; s += 1f)
                    if (tr.Surf(s) != RunSurf.Ground) { Add(l, s, b.Lane, b.Id, RunIssueLevel.Error, "güzergâh", "güzergâh kara dışında (köprü/boşluk)"); break; }
                foreach (var it in c.Items)
                {
                    if (it.Track != b.Id) continue;
                    if (!b.Split(it.S)) Add(l, it.S, it.Lane, b.Id, RunIssueLevel.Error, "güzergâh", $"{it.Kind} güzergâhın ayrılma/birleşme bölgesinde");
                    if (it.Lane != b.Lane || it.Lane2 != b.Lane) Add(l, it.S, it.Lane, b.Id, RunIssueLevel.Error, "güzergâh", $"{it.Kind} güzergâh şeridinde değil");
                }
                foreach (var o in c.Items)
                    if (o.Track == 0 && RunObstacles.IsObstacle(o.Kind) && o.Lane2 >= b.Lane && o.Lane <= b.Lane && o.S > b.S0 - 1f && o.S < b.S0 + b.Blend)
                        Add(l, o.S, b.Lane, 0, RunIssueLevel.Warning, "güzergâh", $"çatal ağzında ana yol engeli ({o.Kind})");
            }
        }
    }
}
