using System.Collections.Generic;
using UnityEngine;
using K = KatKat.UI.RunItemKind;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-03 tohumlu senaryo üreteci (teknik belge §22, §26, §28): parkur, segment türlerinden sırayla kurulur; tohum
    /// parametreleri (viraj yönü ve açısı, yokuş yüksekliği, açık şerit dizisi, rampa şeridi, güzergâh tarafı, orta bölüm sırası)
    /// seçer. Aynı tohum + sürüm aynı parkuru verir. Yeşil Tepe: düz başlangıç → S virajı → yokuş → zirve → iniş → nehir
    /// köprüsü → (hareketli engeller, küçük rampa, riskli alternatif güzergâh; tohuma göre sıralı) → büyük rampa ve vadi →
    /// bitiş. 35–45 sn. Üretilen parkur <see cref="RunCourseCheck"/> ile denetlenir; hatasız tohum editörde varlık olarak
    /// kaydedilir, oyun varlığı (yoksa doğrulanmış yedek tohumu) kullanır.
    /// </summary>
    public static class LaneRunScenario
    {
        public const int Version = 1;
        /// <summary>Editörde doğrulanmış yedek tohum (varlık bulunamazsa).</summary>
        public const int GreenHillSeed = 1;

        private sealed class B
        {
            public RunCourse C; public System.Random R; public float S;
            public float F(float a, float b) => a + (float)R.NextDouble() * (b - a);
            public int I(int a, int b) => R.Next(a, b);
            public int Side() => R.Next(2) == 0 ? 0 : 2;
            public B Seg(float len, float turn = 0f, float rise = 0f, RunSurf surf = RunSurf.Ground) { C.Seg(len, turn, rise, surf); S += len; return this; }
        }

        public static RunCourse GreenHill(int seed, int levelNumber = 1, bool mirror = false)
        {
            float d = Mathf.Clamp01((levelNumber - 22) / 280f);
            var b = new B { C = new RunCourse { Name = "Yeşil Tepe", Speed = Mathf.Lerp(9.4f, 10.6f, d), Seed = seed, Version = Version }, R = new System.Random(seed * 7349 + Version * 31) };
            Start(b);
            SCurve(b);
            Uphill(b);
            Downhill(b);
            Bridge(b);
            var mids = new List<System.Action<B>> { Movers, SmallRamp, Branch };
            for (int i = mids.Count - 1; i > 0; i--) { int j = b.I(0, i + 1); (mids[i], mids[j]) = (mids[j], mids[i]); }
            foreach (var m in mids) m(b);
            BigRamp(b);
            Finish(b);
            if (mirror) b.C.Mirror();
            return b.C;
        }

        // ---- Segment türleri -----------------------------------------------------------------------------

        private static void Start(B b)
        {
            float s = b.S; var c = b.C;
            b.Seg(28);
            c.Mark("baslangic", s + 18f);
            int side = b.Side();
            c.Pattern(RunStarPattern.StraightLine, s + 8f, 1, 6).Add(K.Block, s + 22f, 1).Pattern(RunStarPattern.StraightLine, s + 19.5f, side, 4);
            c.Add(K.Tree, s + 14f, 0, param: -5.6f).Add(K.Tree, s + 24f, 0, param: 5.4f);
        }

        private static void SCurve(B b)
        {
            float s = b.S; var c = b.C;
            float t = b.F(22f, 30f) * (b.R.Next(2) == 0 ? 1f : -1f);
            b.Seg(24, t).Seg(24, -t * b.F(0.9f, 1.1f)).Seg(10);
            c.Mark("s_viraji", s + 18f).Mark("dar_gecit", s + 49f);
            int a = b.Side(), o = 2 - a;
            c.ZigZag(s + 3f, a, o, 16, 2.4f);
            var kinds = new[] { K.Crate, K.Rock, K.Block, K.Mushroom, K.Ice };
            for (int i = 1; i <= 7; i++)
            {
                // Yıldız i. dörtlükte a/b şeridinde; engel karşı şeritte (orta şerit hep açık).
                int starLane = i % 2 == 1 ? o : a;
                c.Add(kinds[b.I(0, kinds.Length)], s + 3f + i * 4.8f, 2 - starLane);
            }
            c.Add(K.BigRock, s + 11f, 0, param: 6.5f * Mathf.Sign(t)).Add(K.Tree, s + 6f, 0, param: -5.5f).Add(K.Tree, s + 22f, 0, param: 5.3f)
             .Add(K.Tree, s + 36f, 0, param: -5.2f);
            // Dar geçit: iki blok arası +1 hamle.
            c.Add(K.Block, s + 50f, 1).Add(K.Block, s + 55.5f, 1).Add(K.Moves, s + 52.75f, 1, 0.9f).Stars(s + 47f, 0, 5).Stars(s + 47f, 2, 5);
        }

        private static void Uphill(B b)
        {
            float s = b.S; var c = b.C;
            float rise = b.F(4.5f, 5.5f);
            b.Seg(4).Seg(26, 0f, rise).Seg(9);
            c.Mark("yokus_duvar", s + 4.5f).Mark("yokus", s + 16f).Mark("zirve", s + 31f);
            c.Add(K.LowWall, s + 7f, 0, lane2: 2); LaneRunCourses.Jump(c, s + 7f, 1);
            int open = b.I(0, 3);
            for (int l = 0; l < 3; l++) if (l != open) c.Add(K.Column, s + 18f, l);
            c.Stars(s + 15.5f, open, 4);
            int bl = (open + 1 + b.I(0, 2)) % 3;
            c.Add(K.Block, s + 25f, bl).Stars(s + 23f, (bl + 1) % 3, 3);
            // Zirve: engel yok, manzara; yıldızlar orta şeritte.
            c.Stars(s + 31f, 1, 4);
        }

        private static void Downhill(B b)
        {
            float s = b.S; var c = b.C;
            b.Seg(30, b.F(-8f, 8f), -b.F(6f, 7f)).Seg(6);
            c.Mark("inis", s + 10f);
            // Sıra sıra engeller: her sırada bir şerit açık, açık şerit her sırada en çok bir şerit kayar.
            int open = b.I(0, 3), dir = b.R.Next(2) == 0 ? 1 : -1;
            var kinds = new[] { K.Block, K.Crate, K.Rock, K.Mushroom };
            for (int row = 0; row < 4; row++)
            {
                float rs = s + 7f + row * 6.5f;
                for (int l = 0; l < 3; l++) if (l != open) c.Add(kinds[b.I(0, kinds.Length)], rs, l);
                c.Pattern(RunStarPattern.DownhillChain, rs - 3.6f, open, 3);
                int next = open + dir;
                if (next < 0 || next > 2) { dir = -dir; next = open + dir; }
                open = next;
            }
            c.Add(K.Moves, s + 7f + 3f * 6.5f + 4.9f, open - dir, 0.9f);
        }

        private static void Bridge(B b)
        {
            float s = b.S; var c = b.C;
            b.Seg(38, 0f, 0f, RunSurf.Bridge).Seg(6);
            c.Mark("kopru_nehir", s + 4f).Mark("kopru_eksik_tahta", s + 9f).Mark("kopru_kutuk", s + 22.5f);
            int hole = b.Side();
            c.Add(K.Hole, s + 8f, hole, len: 6f).Add(K.Moves, s + 11f, hole, LaneRunCourses.JumpApex + 0.75f); LaneRunCourses.Jump(c, s + 11f, hole, skipMiddle: true);
            c.Pattern(RunStarPattern.BridgeLine, s + 3f, 1, 4);
            c.Add(K.Log, s + 24f, 0, lane2: 2); LaneRunCourses.Jump(c, s + 24f, 1);
            c.Add(K.Waterfall, s + 16f, 0, param: 24f * (hole == 0 ? 1f : -1f));
            c.Pattern(RunStarPattern.BridgeLine, s + 29f, 2 - hole, 5);
        }

        private static void Movers(B b)
        {
            float s = b.S; var c = b.C;
            float t = b.F(25f, 38f) * (b.R.Next(2) == 0 ? 1f : -1f);
            b.Seg(32, t).Seg(4);
            c.Mark("hareketli", s + 14f).Mark("kapi_kemer", s + 25f);
            c.Stars(s + 1f, 1, 4);
            c.Add(K.Mover, s + 8f, 0, lane2: 1, param: 2.4f).Stars(s + 10.5f, 2, 4);
            c.Add(K.Mover, s + 18f, 1, lane2: 2, param: 2.4f, phase: 0.5f).Add(K.Moves, s + 21.2f, 1, 0.9f);
            int g = b.Side();
            c.Add(K.Gate, s + 28f, g, param: 2.6f).Stars(s + 30.5f, g, 2, 1.4f);
            c.Add(K.Arch, s + 28f, 2 - g).Add(K.Arch, s + 28f, 1).Pattern(RunStarPattern.SlideLine, s + 26.6f, 1, 3);
            c.Add(K.Tree, s + 6f, 0, param: 5.6f * Mathf.Sign(t)).Add(K.Tree, s + 20f, 0, param: -5.8f * Mathf.Sign(t));
        }

        private static void SmallRamp(B b)
        {
            float s = b.S; var c = b.C;
            b.Seg(30, b.F(-10f, 10f));
            c.Mark("kucuk_rampa", s + 5f).Mark("rampa_ucus", s + 12f);
            int lane = b.I(0, 3);
            c.Stars(s + 1f, lane, 3);
            c.Add(K.Ramp, s + 6f, lane, 0.7f, 3f, LaneRunCourses.RampVy);
            LaneRunCourses.Flight(c, s + 9f, lane, c.Speed, LaneRunCourses.RampVy, 0.7f, 5, 0.15f, 0.75f);
            // +2 hamle: yalnız rampayla ulaşılan yükseklikte (uçuş tepesi).
            c.Add(K.Moves, s + 9f + c.Speed * (LaneRunCourses.RampVy / LaneRunCourses.Gravity), lane,
                0.7f + LaneRunCourses.RampVy * LaneRunCourses.RampVy / (2f * LaneRunCourses.Gravity) + 0.9f, param: 2f);
            for (int l = 0; l < 3; l++) if (l != lane) c.Add(l % 2 == 0 ? K.Crate : K.Rock, s + 9f, l);
            int other = lane == 1 ? b.Side() : 1;
            c.Pattern(RunStarPattern.LaneTransition, s + 12f, other, 6, lane);
            c.Add(K.Block, s + 25f, other).Stars(s + 23f, lane, 3);
        }

        /// <summary>Riskli alternatif güzergâh: yan şeritten ayrılan yükseltilmiş tahta yol; ana yolda düzenli engeller, güzergâhta
        /// zıplama ve eğilme, yoğun yıldız ve +3 hamle (belge §21).</summary>
        private static void Branch(B b)
        {
            float s = b.S; var c = b.C;
            float t = b.F(10f, 18f) * (b.R.Next(2) == 0 ? 1f : -1f);
            b.Seg(64, t).Seg(6);
            var br = new RunBranch { Id = c.Branches.Count + 1, Lane = 2, S0 = s + 4f, S1 = s + 62f, Offset = 4.4f, Height = 1.7f };
            c.Branches.Add(br);
            c.Mark("guzergah_catal", s + 1f).Mark("guzergah", s + 24f).Mark("guzergah_hamle", s + 36f).Mark("guzergah_birlesme", s + 60f);
            int id = br.Id;
            void On(K k, float at, float y = 0f, float param = 0f)
            {
                c.Add(k, at, br.Lane, y, param: param);
                var it = c.Items[c.Items.Count - 1]; it.Track = id; c.Items[c.Items.Count - 1] = it;
            }
            // Ana yol: güvenli, düzenli.
            c.Stars(s + 2f, 1, 4);
            c.Add(K.Block, s + 20f, 1).Add(K.Block, s + 20f, 2).Stars(s + 17f, 0, 4);
            c.Add(K.Arch, s + 32f, 0, lane2: 2).Pattern(RunStarPattern.SlideLine, s + 30.6f, 0, 3);
            c.Add(K.LowWall, s + 44f, 0, lane2: 2); LaneRunCourses.Jump(c, s + 44f, 1);
            c.Add(K.Mover, s + 56f, 0, lane2: 1, param: 2.4f, phase: 0.25f).Stars(s + 58f, 2, 3);
            // Güzergâh: riskli ama ödüllü.
            c.Pattern(RunStarPattern.RiskPath, s + 15f, br.Lane, 5, track: id);
            On(K.LowWall, s + 26f); LaneRunCourses.Jump(c, s + 26f, br.Lane);
            for (int i = c.Items.Count - 5; i < c.Items.Count; i++) { var it = c.Items[i]; it.Track = id; c.Items[i] = it; }
            c.Pattern(RunStarPattern.RiskPath, s + 31f, br.Lane, 4, track: id);
            On(K.Moves, s + 38f, 0.9f, 3f);
            On(K.Branch, s + 46f);
            c.Pattern(RunStarPattern.SlideLine, s + 44.6f, br.Lane, 3, track: id);
            c.Pattern(RunStarPattern.RiskPath, s + 50f, br.Lane, 5, track: id);
        }

        private static void BigRamp(B b)
        {
            float s = b.S; var c = b.C;
            b.Seg(20, 0f, -3.5f).Seg(3).Seg(7, 0f, 0f, RunSurf.Gap).Seg(14);
            c.Mark("buyuk_rampa", s + 14f).Mark("vadi_sicrama", s + 26.5f).Mark("inis_alani", s + 36f);
            c.Stars(s + 1f, 1, 8, 1.6f).Add(K.Rock, s + 8f, 0).Add(K.Rock, s + 12f, 2);
            c.Add(K.BigRamp, s + 17f, 0, 1.3f, 6f, LaneRunCourses.BigRampVy, lane2: 2);
            float vb = Mathf.Max(9.9f, c.Speed * 1.05f), ta = LaneRunCourses.BigRampVy / LaneRunCourses.Gravity;
            LaneRunCourses.Flight(c, s + 23f, 1, vb, LaneRunCourses.BigRampVy, 1.3f, 8, 0.08f, 1.0f);
            c.Add(K.Rocket, s + 23f + vb * ta, b.Side(), 1.3f + LaneRunCourses.BigRampVy * LaneRunCourses.BigRampVy / (2f * LaneRunCourses.Gravity) + 0.9f);
            c.Stars(s + 34f, 0, 5, 1.4f).Stars(s + 34f, 2, 5, 1.4f);
        }

        private static void Finish(B b)
        {
            float s = b.S; var c = b.C;
            b.Seg(24, b.F(-14f, 14f));
            c.Mark("bitis", s + 6f);
            c.Pattern(RunStarPattern.FinalStarCluster, s + 4f, 1, 5);
            c.Stars(s + 13f, 1, 4, 1.4f);
        }

        /// <summary>Tohumdan başlayarak denetimde hatasız ilk parkuru bulur (editör ve testler; oyun içinde çağrılmaz).</summary>
        public static int FindValidSeed(int from, int tries, out List<RunIssue> issues)
        {
            issues = null;
            for (int seed = from; seed < from + tries; seed++)
            {
                var c = GreenHill(seed);
                issues = RunCourseCheck.Run(c);
                if (RunCourseCheck.Errors(issues) == 0) return seed;
            }
            return -1;
        }
    }
}
