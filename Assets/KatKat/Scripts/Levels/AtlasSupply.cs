// Glass Atlas P0 • Locked ice, Test levels 01..20 only. Plain C#, no Unity assemblies.
// Run once AFTER every accepted input's complete settlement, including T.
// The model owns the board, move count, queue, ink, tray, goals and snapshots.
// Use one instance per board. Reuse one probe adapter. Do not call reentrantly.
using System;

namespace StoneBurst.GlassAtlas.P0
{
    public sealed class AtlasSupply
    {
        // All 63-cell arrays start at bottom left, index = row * 7 + column.
        // Both indexes are zero based here. Empty '.', ordinary CBYPQG, wood W,
        // specials HVOX. Only W in the bottom row is supported. No T or D steel.
        public enum Patch { None, One, Rescue }

        public struct Result
        {
            // Lift = Index = -1 for skipped supply. Otherwise [lift,index] is feedChoice.
            public int Lift, Index;
            public ulong Fresh, Changed; // feed cells, then repair edits. Can overlap.
            public Patch Repair;
            // Tip is '\0' when no repair. S from -> to, A at from. Unused indexes -1.
            public char Tip;
            public int From, To;
        }

        public struct Census
        {
            private bool paid, hit, drop, direct;
            private int big;

            // Call once per legal paid action. For S report lower index -> higher
            // only. Include BOTH directions of M. Exclude all tray shots.
            // Inspect the first wave, including its triggered blasts, only.
            // Count ordinary faces of currentRibbon removed pre-conversion.
            // When currentRibbon is zero pass zero as currentColorRemoved.
            // A same-wave special birth counts its original face. Do not use the
            // stored creation hue of a fired special. boardUnits = frame, wood,
            // ice and outstanding color quota units actually removed in wave 1.
            // bigGroups counts merged match components of 5+ in this action.
            public void Add(char op, int removed, int boardUnits,
                            int currentColorRemoved, int bigGroups)
            {
                bool ink = currentColorRemoved >= 3;
                bool improves = ink || boardUnits > 0;
                paid |= improves;
                hit |= ink;
                big += bigGroups;
                if (op == 'D')
                {
                    drop |= removed > 0;
                    direct |= improves;
                }
            }

            public int Score
            {
                get
                {
                    return (paid ? 10000 : 0) + (hit ? 1000 : 0)
                         + (direct ? 390 : 0) + (drop ? 25 : 0)
                         - 420 * Math.Min(4, big);
                }
            }
        }

        public interface IProbe
        {
            // Bind this adapter to the AFTER-action goal state and next active
            // pair. The ice parameter is the surviving lock mask for THIS call.
            // For both callbacks exclude S and M if either endpoint is locked.
            // Exclude A on a locked cell. Locked faces still participate in
            // lines, squares and direct blasts. Only direct removal breaks ice.
            // An adjacent break affects W as before but never a film.
            // Drop above the highest occupant, ignoring cavities below locks.
            // Clear broken locks before gravity. Surviving locks are fixed
            // supports. If a simulation uses a copy of the lock mask, reset it
            // between actions. Never edit the supplied candidate in place.
            // Evaluate the supplied stable scratch board without mutation,
            // recursive supply, scoring, sounds, UI, RNG, or analytics. Return
            // a new zero-initialized Census populated via Add for each option.
            // currentRibbon is the shown face, or zero when the ribbon has finished.
            Census Inspect(char[] candidate, char currentRibbon, ulong ice);

            // Return the first productive ordinary swap. Enumerate from = 0..62,
            // testing right, then up, each undirected edge once, from < to.
            // Same first-wave criterion as Add. No previews or tray shots.
            bool FirstUsefulSwap(char[] candidate, char currentRibbon, ulong ice,
                                 out int from, out int to);
        }

        private readonly string palette, ribbon;
        private readonly int[] floors;
        private readonly uint seed;
        private readonly char[] candidate = new char[63];
        private readonly char[] picked = new char[63];

        public AtlasSupply(string palette, string ribbon, int[] floorHeights, uint feedSeed)
        {
            if (String.IsNullOrEmpty(palette) || palette.Length < 4 ||
                String.IsNullOrEmpty(ribbon) || floorHeights == null || floorHeights.Length != 7)
                throw new ArgumentException("Missing or incompatible Test data.");
            for (int i = 0; i < palette.Length; i++)
                if (!Ordinary(palette[i]) || palette.IndexOf(palette[i]) != i)
                    throw new ArgumentException("Invalid palette.");
            for (int i = 0; i < ribbon.Length; i++)
                if (palette.IndexOf(ribbon[i]) < 0) throw new ArgumentException("Invalid ribbon.");
            for (int i = 0; i < 7; i++)
                if (floorHeights[i] < 4 || floorHeights[i] > 7)
                    throw new ArgumentException("Unexpected floor height.");
            this.palette = palette;
            this.ribbon = ribbon;
            floors = (int[])floorHeights.Clone();
            seed = feedSeed;
        }

        private static bool Ordinary(char c) { return "CBYPQG".IndexOf(c) >= 0; }
        public char CurrentColor(int slot)
        {
            if (slot < 0 || slot > ribbon.Length) throw new ArgumentOutOfRangeException("slot");
            return slot == ribbon.Length ? '\0' : ribbon[slot];
        }

        // Sample CurrentColor once BEFORE resolving. Sum removals matching this
        // one ordinary face over ALL waves of this input, including a tray shot.
        // Advance once after settlement. No carry into the next input or slot.
        public int AdvanceSlot(int oldSlot, int currentColorRemoved)
        {
            return CurrentColor(oldSlot) != '\0' && currentColorRemoved >= 3
                ? oldSlot + 1 : oldSlot;
        }

        // Read after Resolve, before the next Resolve. On a fresh cell this
        // gives the original feed face before any patch, matching expected.feed.
        public char BeforeRepair(int i) { return picked[i]; }

        // Inputs reflect the settled move and all its waves. tick starts at 1
        // after the first input and also increments for free T. Snapshot it.
        // frames/ice are masks of remaining goals. quotaColor may be '\0' when
        // quotaLeft is zero. origins uses '\0' for non-specials and the issuing
        // ordinary face for each existing special after gravity. No frame ink
        // is changed. Apply board/origins to a scratch state before committing.
        public Result Resolve(char[] board, char[] origins, int tick, int slot,
                              int movesLeft, int trayCount, ulong frames, ulong ice,
                              int quotaLeft, char quotaColor, IProbe probe)
        {
            if (board == null || board.Length != 63 || origins == null || origins.Length != 63 ||
                ReferenceEquals(board, origins) || tick < 1 || slot < 0 || slot > ribbon.Length ||
                movesLeft < 0 || trayCount < 0 || trayCount > 2 || quotaLeft < 0 ||
                (quotaLeft > 0 && !Ordinary(quotaColor)) || ((frames | ice) >> 63) != 0)
                throw new ArgumentException("Invalid post-action snapshot.");

            Result result = new Result { Lift = -1, Index = -1, From = -1, To = -1 };
            int wood = Array.IndexOf(board, 'W');
            ulong spatial = frames | ice;
            // Each ice bit pins the occupant of that cell. Neither the pinned
            // cell nor any cavity under it can accept supply from the rail.
            ulong closedToFeed = 0;
            for (ulong mask = ice; mask != 0; mask >>= 7) closedToFeed |= mask;
            for (int i = 0; i < 63; ++i)
                if ((ice & (1UL << i)) != 0 && (board[i] == '.' || board[i] == 'W'))
                    throw new ArgumentException("Missing ice occupant after gravity.");
            char wanted = CurrentColor(slot);
            if ((spatial == 0 && wood < 0 && quotaLeft == 0 && wanted == '\0') ||
                (movesLeft == 0 && trayCount == 0)) return result;
            if (movesLeft > 0 && probe == null) throw new ArgumentNullException("probe");

            for (int lift = 0; lift <= 2; lift++)
            {
                int best = Int32.MinValue;
                for (int j = 0; j < 12; j++)
                {
                    Array.Copy(board, candidate, 63);
                    ulong added = Fill(tick, lift, j, closedToFeed);
                    int score = movesLeft == 0 ? 0 : probe.Inspect(candidate, wanted, ice).Score;
                    if (score > best)
                    {
                        best = score;
                        Array.Copy(candidate, picked, 63);
                        result.Lift = lift;
                        result.Index = j;
                        result.Fresh = added;
                    }
                    if (movesLeft == 0 || score == 11415 || added == 0) break;
                }
                if (movesLeft == 0 || best >= 8000)
                {
                    Commit(board, origins, picked, ref result);
                    return result;
                }
            }

            // No productive paid action at any height. Start with the best of
            // lift 2. Try fresh faces, then older faces in row-major order.
            Array.Copy(picked, candidate, 63);
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < 63; i++)
            {
                if (((result.Fresh & (1UL << i)) != 0) != (pass == 0)) continue;
                if ((ice & (1UL << i)) != 0) continue;
                char old = picked[i];
                if (!Ordinary(old)) continue;
                for (int p = 0; p < palette.Length; p++)
                {
                    if (palette[p] == old) continue;
                    candidate[i] = palette[p];
                    int from, to;
                    if (!Local(i) && probe.FirstUsefulSwap(candidate, wanted, ice, out from, out to))
                    {
                        if (from < 0 || from >= 63 || to < 0 || to >= 63 ||
                            (ice & ((1UL << from) | (1UL << to))) != 0)
                            throw new InvalidOperationException("Invalid swap tip from probe.");
                        result.Repair = Patch.One;
                        result.Tip = 'S';
                        result.From = from;
                        result.To = to;
                        Commit(board, origins, candidate, ref result);
                        return result;
                    }
                }
                candidate[i] = old;
            }

            // Reserve makes a tap available. It never fires itself.
            if (ice != 0)
            {
                // All shipped locks are in row 2 with refill floor >= 4.
                // A vertical beam from ABOVE the lock breaks it on a paid
                // tap. Prefer an ordinary face over replacing another special.
                int k = 0;
                while ((ice & (1UL << k)) == 0) k++;
                int i = k + 7;
                while (i < 63 && (!Ordinary(picked[i]) || (ice & (1UL << i)) != 0))
                    i += 7;
                if (i >= 63) i = k + 7;
                if (i >= 63 || (ice & (1UL << i)) != 0 || picked[i] == '.' || picked[i] == 'W')
                    throw new InvalidOperationException("No accessible ice reserve site.");
                candidate[i] = 'V';
                result.From = i;
            }
            else if (spatial != 0 || wood >= 0)
            {
                int i = wood + 7;
                if (spatial != 0)
                {
                    i = 0;
                    while ((spatial & (1UL << i)) == 0) i++;
                }
                if (i >= 63 || !Ordinary(picked[i])) throw new InvalidOperationException("Invalid reserve site.");
                candidate[i] = 'H';
                result.From = i;
            }
            else
            {
                char c = wanted == '\0' ? quotaColor : wanted;
                candidate[8] = 'H';
                candidate[7] = candidate[9] = candidate[11] = c;
                if (candidate[10] == c) candidate[10] = 'H';
                if (candidate[12] == c) candidate[12] = 'H';
                for (int i = 7; i <= 11; i += 2)
                    if (Local(i)) candidate[i + 7] = 'H';
                result.From = 8;
            }
            if (probe.Inspect(candidate, wanted, ice).Score < 8000)
                throw new InvalidOperationException("Check the first-wave adapter and content revision.");
            result.Repair = Patch.Rescue;
            result.Tip = 'A';
            Commit(board, origins, candidate, ref result);
            return result;
        }

        private void Commit(char[] board, char[] origins, char[] final, ref Result r)
        {
            for (int i = 0; i < 63; i++)
            {
                ulong flag = 1UL << i;
                if ((r.Fresh & flag) != 0) origins[i] = '\0';
                if (picked[i] == final[i]) continue;
                r.Changed |= flag;
                origins[i] = final[i] == 'H' || final[i] == 'V'
                    ? (Ordinary(picked[i]) ? picked[i] : origins[i]) : '\0';
            }
            Array.Copy(final, board, 63);
        }

        private static uint Mix(uint x)
        {
            // Wrap modulo 2^32, including on a project built with checked arithmetic.
            unchecked
            {
                x ^= x >> 16; x *= 0x7feb352du;
                x ^= x >> 15; x *= 0x846ca68bu;
                return x ^ (x >> 16);
            }
        }

        private ulong Fill(int tick, int lift, int index, ulong closedToFeed)
        {
            ulong made = 0;
            for (int i = 0; i < 49; i++)
            {
                if (i / 7 >= floors[i % 7] + lift || candidate[i] != '.' ||
                    (closedToFeed & (1UL << i)) != 0) continue;
                uint x = unchecked(seed + (uint)tick * 131u + (uint)i + (uint)(index + 12 * lift) * 65537u);
                int start = (int)(Mix(x) % (uint)palette.Length);
                int offset = 0;
                for (; offset < palette.Length; offset++)
                {
                    candidate[i] = palette[(start + offset) % palette.Length];
                    if (!Local(i)) break;
                }
                if (offset == palette.Length) throw new InvalidOperationException("No stable feed face.");
                made |= 1UL << i;
            }
            return made;
        }

        private bool Local(int i)
        {
            char c = candidate[i];
            int x = i % 7;
            bool l = x > 0 && candidate[i - 1] == c, r = x < 6 && candidate[i + 1] == c;
            bool d = i >= 7 && candidate[i - 7] == c, u = i < 56 && candidate[i + 7] == c;
            return (l && r) || (u && d) ||
                (l && x > 1 && candidate[i - 2] == c) || (r && x < 5 && candidate[i + 2] == c) ||
                (d && i >= 14 && candidate[i - 14] == c) || (u && i < 49 && candidate[i + 14] == c) ||
                (l && d && candidate[i - 8] == c) || (r && d && candidate[i - 6] == c) ||
                (l && u && candidate[i + 6] == c) || (r && u && candidate[i + 8] == c);
        }
    }
}
