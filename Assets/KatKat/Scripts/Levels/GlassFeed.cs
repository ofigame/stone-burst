using System.Collections.Generic;
using StoneBurst.GlassAtlas.P0;

namespace KatKat.Levels
{
    /// <summary>
    /// 2026-12-21 Cam Atlas P0.1 (ChatGPT GlassAtlas_P0_001_020; kullanıcı: "Evet uygula"): Renk Şeridi ve belirlenimci dolum.
    /// <para>Her kabul edilen girdiden (D, S, A, M, T) sonra: sayaç (Tick) bir artar; girdinin başında gösterilen şerit renginden bütün
    /// dalgalarda kırılan NORMAL taş sayısı 3'ü bulursa şerit bir kutu ilerler (fazlası atılır); ardından tahta, ChatGPT'nin
    /// AtlasSupply yardımcısıyla taban yüksekliklerine dek doldurulur — aday tahtalardan, hamle kaldıkça hedefe ilerleten bir ücretli
    /// hamlesi olan seçilir, gerekirse tek taş onarılır. Bu sınıf yardımcının IProbe ucudur: aday tahtayı yalnız ilk dalgaya dek,
    /// sahne nesnesi ve analitik olmadan dener.</para>
    /// </summary>
    public static class GlassFeed
    {
        public struct Outcome
        {
            public bool SlotAdvanced;
            public int RibbonCount;
            public AtlasSupply.Result Supply;
            public bool Fed;
            public char[] PreFeed;
        }

        public static bool Uses(GlassLevel lv) => lv != null && !string.IsNullOrEmpty(lv.Ribbon) && lv.FloorHeights != null;

        public static char Current(GlassLevel lv, GlassState st) =>
            !Uses(lv) || st.Slot >= lv.Ribbon.Length ? '\0' : lv.Ribbon[st.Slot];

        /// <summary>Girdinin bütün dalgalarında kırılan, verilen renkteki normal taşlar (özel taşa dönüşen hücre eski rengiyle sayılır).</summary>
        public static int Count(GlassResult res, char want)
        {
            if (want == '\0' || res == null) return 0;
            int n = 0;
            foreach (var w in res.Waves) foreach (var r in w.Removed) if (r.was == want) n++;
            return n;
        }

        /// <summary>Sahnedeki Do ile aynı sıra (rules.py step): T stoktan düşer, ücretli girdi hamle öder; L07+ tepside yer varken taş
        /// kıran ücretli girdi zinciri ilerletir, üçüncüde roket; sonra şerit ve dolum. Yasal değilse null.</summary>
        public static GlassResult Step(GlassState st, GlassLevel lv, GlassAction act, out Outcome outcome)
        {
            outcome = default;
            if (act.Kind == 'T' ? st.TrayRockets <= 0 : st.MovesLeft <= 0) return null;
            if (act.Kind != 'T' && act.Kind != 'D' && act.Kind != 'S' && act.Kind != 'A' && act.Kind != 'M') return null;
            char want = Current(lv, st);
            var res = GlassRules.Advance(st, act, lv);
            if (res == null) return null;
            if (act.Kind == 'T') st.TrayRockets--;
            else
            {
                st.MovesLeft--; st.MovesUsed++;
                if (lv.Id >= 7)
                {
                    int stones = 0; foreach (var w in res.Waves) stones += w.Removed.Count;
                    if (st.TrayRockets < 2 && stones > 0) { st.TrayChain++; if (st.TrayChain >= 3) { st.TrayChain = 0; st.TrayRockets++; } }
                    else st.TrayChain = 0;
                }
            }
            outcome = Commit(st, lv, res, want);
            return res;
        }

        /// <summary>Girdi kabul edilip dalgalar, hamle bedeli ve tepsi işlendikten SONRA bir kez çağrılır.</summary>
        public static Outcome Commit(GlassState st, GlassLevel lv, GlassResult res, char wantAtAccept)
        {
            var o = new Outcome();
            if (!Uses(lv)) return o;
            st.Tick++;
            o.RibbonCount = Count(res, wantAtAccept);
            if (wantAtAccept != '\0' && o.RibbonCount >= 3) { st.Slot++; o.SlotAdvanced = true; }
            o.PreFeed = (char[])st.Board.Clone();
            if (GlassRules.Units(st, lv) == 0) return o;
            if (st.MovesLeft <= 0 && st.TrayRockets <= 0) return o;
            var sup = Supply(lv);
            ulong frames = 0, ice = 0;
            for (int i = 0; i < GlassRules.N; i++)
            {
                if (st.Frame[i]) frames |= 1UL << i;
                if (st.Ice[i]) ice |= 1UL << i;
            }
            var probe = new Probe(st, lv);
            o.Supply = sup.Resolve(st.Board, st.Origin, st.Tick, st.Slot, st.MovesLeft, st.TrayRockets, frames, ice,
                st.ColorLeft, st.ColorLeft > 0 ? lv.Color : '\0', probe);
            o.Fed = o.Supply.Lift >= 0;
            return o;
        }

        private static readonly Dictionary<GlassLevel, AtlasSupply> _supply = new Dictionary<GlassLevel, AtlasSupply>();

        private static AtlasSupply Supply(GlassLevel lv)
        {
            if (!_supply.TryGetValue(lv, out var s))
                _supply[lv] = s = new AtlasSupply(lv.Palette, lv.Ribbon, lv.FloorHeights, lv.FeedSeed);
            return s;
        }

        /// <summary>Aday tahtanın ilk dalga sayımı: ücretli her yasal girdi (S yalnız küçük→büyük, M iki yön), tepsi hariç.</summary>
        private sealed class Probe : AtlasSupply.IProbe
        {
            private readonly GlassState _base;
            private readonly GlassLevel _lv;

            public Probe(GlassState after, GlassLevel lv) { _base = after; _lv = lv; }

            private GlassState Scratch(char[] candidate, ulong ice)
            {
                var s = _base.Clone();
                System.Array.Copy(candidate, s.Board, GlassRules.N);
                for (int i = 0; i < GlassRules.N; i++) s.Ice[i] = (ice & (1UL << i)) != 0;
                return s;
            }

            private static void FirstWave(GlassResult r, char want, out int removed, out int units, out int cur, out int big)
            {
                removed = units = cur = big = 0;
                if (r == null || r.Waves.Count == 0) return;
                var w = r.Waves[0];
                removed = w.Removed.Count;
                units = w.Frames.Count + w.IceBroken.Count + w.CrateHits.Count + w.ColorCollected;
                if (want != '\0') foreach (var x in w.Removed) if (x.was == want) cur++;
                foreach (var g in w.Groups) if (g.Count >= 5) big++;
            }

            public AtlasSupply.Census Inspect(char[] candidate, char currentRibbon, ulong ice)
            {
                var census = new AtlasSupply.Census();
                var view = Scratch(candidate, ice);
                foreach (var a in GlassRules.Actions(view, _lv))
                {
                    if (a.Kind == 'S' && GlassRules.Pos(a.A, a.B) > GlassRules.Pos(a.C, a.D)) continue;
                    var s = Scratch(candidate, ice);
                    var r = GlassRules.Advance(s, a, _lv);
                    if (r == null) continue;
                    FirstWave(r, currentRibbon, out int removed, out int units, out int cur, out int big);
                    if (a.Kind == 'A' || a.Kind == 'M') big = 0;
                    census.Add(a.Kind, removed, units, cur, big);
                }
                return census;
            }

            public bool FirstUsefulSwap(char[] candidate, char currentRibbon, ulong ice, out int from, out int to)
            {
                from = to = -1;
                for (int i = 0; i < GlassRules.N; i++)
                {
                    if (!GlassRules.IsColor(candidate[i])) continue;
                    for (int k = 0; k < 2; k++)
                    {
                        int j = k == 0 ? (GlassRules.X(i) < GlassRules.W ? i + 1 : -1) : (i + GlassRules.W < GlassRules.N ? i + GlassRules.W : -1);
                        if (j < 0) continue;
                        if (GlassRules.IceLocks && (ice & ((1UL << i) | (1UL << j))) != 0) continue;
                        if (!GlassRules.SwapMatches(candidate, i, j)) continue;
                        var s = Scratch(candidate, ice);
                        var r = GlassRules.Advance(s, GlassAction.Swap(GlassRules.X(i), GlassRules.Y(i), GlassRules.X(j), GlassRules.Y(j)), _lv);
                        FirstWave(r, currentRibbon, out _, out int units, out int cur, out _);
                        if (units > 0 || cur >= 3) { from = i; to = j; return true; }
                    }
                }
                return false;
            }
        }
    }
}
