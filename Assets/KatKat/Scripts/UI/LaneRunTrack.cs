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
    public struct RunSeg
    {
        public float Len, Turn, Rise;
        public RunSurf Surf;
        public RunSeg(float len, float turn = 0f, float rise = 0f, RunSurf surf = RunSurf.Ground) { Len = len; Turn = turn; Rise = rise; Surf = surf; }
    }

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
    public struct RunItem
    {
        public RunItemKind Kind;
        public float S, Y, Len, Param, Phase;
        public int Lane, Lane2;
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
        public float Length { get; }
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

        public Quaternion Rot(float s, float pitchK = 0f)
        {
            float pitch = -Mathf.Atan(Slope(s)) * Mathf.Rad2Deg * pitchK;
            return Quaternion.Euler(pitch, Yaw(s), 0f);
        }
    }
}
