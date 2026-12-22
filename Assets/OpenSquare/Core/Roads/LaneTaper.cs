using System;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Where an imported motorway or trunk road gains or drops a lane along the
    /// road (#1251), two pieces of it meet at a node with different numbers of
    /// lanes. Instead of a plate or a step at the node, the wider piece narrows
    /// over a taper whose length comes from the road's design speed: the lane
    /// that ends runs out to nothing, the lanes that go on move across to where
    /// the other piece has them, and at the node the wider piece has the other's
    /// strips exactly, so they run on through it one to one.
    ///
    /// <para>Both cross-sections are read in one frame: the wider piece's own,
    /// looking from its Start to its End (strips left to right, offsets to the
    /// right of its centre line), the other piece turned to match. The lanes that
    /// end are a run of moving-vehicle lanes next to each other, taken out where
    /// the rest lines up kind for kind with the other piece, nearest it across
    /// the road; on a tie at the kerb side (the right of the way the lanes run
    /// where traffic keeps right, mirrored where it keeps left), as the lane
    /// network lays the lanes (<c>LaneNetworkBuilder.InLinePairs</c>).</para>
    ///
    /// Plain maths, tested without Unity.
    /// </summary>
    public sealed class LaneTaper
    {
        /// <summary>A taper runs at least this many metres along for each metre an edge moves across.</summary>
        public const float MinRatio = JunctionPlate.TaperPerOffset;

        /// <summary>
        /// Metres along for each metre across, per km/h of design speed: 1 in 40 at
        /// 120 km/h, 1 in 30 at 90, 1 in 20 at 60 (a lane of 3.5 m tapers over 140 m on
        /// a motorway designed for 120 km/h).
        /// </summary>
        public const float RatioPerKmh = 1f / 3f;

        /// <summary>The taper takes at most this share of the piece's drawn length, so a taper at its other end has room too.</summary>
        public const float MaxShare = 0.45f;

        /// <summary>Lanes' summed distances across within this many metres count as a tie.</summary>
        const float Tie = 0.1f;

        /// <summary>Each strip of the wider piece: its edges (offsets to the right) at the node, where the taper ends.</summary>
        public float2[] Target;

        /// <summary>
        /// Each strip's edges at the other end of the taper (<see cref="Length"/> back from the node), where they are not its
        /// own: a taper that runs on over the next piece, or a piece whose extra lanes are never opened (#1250). Null for its own.
        /// </summary>
        public float2[] From;

        /// <summary>The first of the strips that run out to nothing, and how many (next to each other).</summary>
        public int EndsFrom, EndsCount;

        /// <summary>A second run that runs out, at the other side of the lanes that go on (<see cref="Meet"/> only).</summary>
        public int OthersFrom, OthersCount;

        /// <summary>The furthest any edge moves across over the taper, metres.</summary>
        public float Shift;

        /// <summary>The taper's length for the design speed (before it is fitted to the piece), metres.</summary>
        public float Length;

        /// <summary>Whether strip <paramref name="k"/> of the wider piece runs out to nothing.</summary>
        public bool Ends(int k) => k >= EndsFrom && k < EndsFrom + EndsCount || k >= OthersFrom && k < OthersFrom + OthersCount;

        /// <summary>
        /// Whether the line between strips <paramref name="k"/> - 1 and <paramref name="k"/> stops where the taper
        /// starts: a line beside a lane that ends, towards a lane that goes on or another that ends (the lane line
        /// ends; the edge line on its far side runs out along the taper instead).
        /// </summary>
        public bool LineEnds(int k)
        {
            if (k <= 0 || EndsCount == 0) return false;
            bool a = Ends(k - 1), b = Ends(k);
            if (a && b) return true;
            if (a) return IsMoving(k);
            if (b) return IsMoving(k - 1);
            return false;
        }

        // Which strips are lanes for moving vehicles, set by Plan (for LineEnds).
        bool[] m_Moving;

        bool IsMoving(int k) => m_Moving != null && k >= 0 && k < m_Moving.Length && m_Moving[k];

        /// <summary>Metres along a taper for each metre across, at a design speed in km/h.</summary>
        public static float Ratio(float designKmh) => Math.Max(MinRatio, designKmh * RatioPerKmh);

        /// <summary>The taper's length for an edge moving <paramref name="shift"/> metres across on a road designed for <paramref name="designKmh"/>.</summary>
        public static float LengthFor(float designKmh, float shift) => shift <= 0.05f ? 0f : shift * Ratio(designKmh);

        /// <summary>The taper fitted to a piece drawn <paramref name="drawnLength"/> metres long: never more than <see cref="MaxShare"/> of it.</summary>
        public float FittedLength(float drawnLength) => Math.Min(Length, Math.Max(0f, drawnLength) * MaxShare);

        /// <summary>
        /// Strip <paramref name="k"/>'s edges <paramref name="fromEnd"/> metres back from the node along a taper of
        /// <paramref name="length"/> metres: the other piece's at the node, its own at the taper's start, straight between.
        /// </summary>
        public static float2 EdgesAt(float2 own, float2 target, float fromEnd, float length) =>
            length <= 1e-3f ? own : math.lerp(target, own, math.saturate(fromEnd / length));

        /// <summary>Strip <paramref name="k"/>'s edges <paramref name="fromEnd"/> metres back from the node, within the taper's <paramref name="length"/>; <paramref name="own"/> its edges without it.</summary>
        public float2 At(int k, float2 own, float fromEnd, float length) => EdgesAt(From != null ? From[k] : own, Target[k], fromEnd, length);

        /// <summary>The taper over one piece of a longer stretch: from <paramref name="target"/> at the node to <paramref name="from"/> at its other end.</summary>
        public LaneTaper Over(float2[] target, float2[] from, float length) =>
            new LaneTaper { Target = target, From = from, EndsFrom = EndsFrom, EndsCount = EndsCount, OthersFrom = OthersFrom, OthersCount = OthersCount, m_Moving = m_Moving, Shift = Shift, Length = length };

        /// <summary>The narrowest a lane is drawn with its own line beside it, metres.</summary>
        public const float LineLeast = 1.4f;

        /// <summary>Whether the line between strips <paramref name="k"/> - 1 and <paramref name="k"/> is a lane line (a moving lane on either side), not the edge line of the road.</summary>
        public bool BetweenLanes(int k) => IsMoving(k - 1) && IsMoving(k);

        /// <summary>Whether two pieces of road are ones this applies to: both imported motorway or trunk road.</summary>
        public static bool Applies(CrossSection a, CrossSection b) => Imported(a) && Imported(b);

        static bool Imported(CrossSection s) =>
            s != null && s.Network == TrackNetwork.Road && s.Id == Osm.OsmStreetSections.Id &&
            (s.Class == RoadClass.Motorway || s.Class == RoadClass.Trunk);

        /// <summary>A strip cars and buses drive along.</summary>
        public static bool Moving(LaneType t) => t == LaneType.Driving || t == LaneType.Bus;

        /// <summary>
        /// The taper of <paramref name="wide"/> where it meets <paramref name="narrow"/> (already turned into
        /// <paramref name="wide"/>'s frame), or null where it has no more lanes, its other strips do not line up kind
        /// for kind with the other's, or nothing moves.
        /// </summary>
        public static LaneTaper Plan(CrossSection wide, CrossSection narrow, TrafficSide side)
        {
            if (wide == null || narrow == null) return null;
            int n = wide.Lanes.Count, m = narrow.Lanes.Count, d = n - m;
            if (d <= 0 || m == 0) return null;

            int best = -1;
            float bestCost = float.MaxValue;
            for (int r = 0; r <= m; r++)
            {
                if (!Fits(wide, narrow, r, d)) continue;
                float cost = 0f;
                for (int j = 0; j < m; j++)
                {
                    int i = j < r ? j : j + d;
                    cost += Math.Abs(Middle(wide.LaneEdges(i)) - Middle(narrow.LaneEdges(j)));
                }

                // Nearest across the road; on a tie, the run nearer the kerb of the lanes it belongs to.
                bool better = cost < bestCost - Tie ||
                              best >= 0 && cost <= bestCost + Tie && (KerbHigh(wide, side, r) ? r > best : r < best);
                if (better)
                {
                    bestCost = Math.Min(cost, bestCost);
                    best = r;
                }
            }

            if (best < 0) return null;
            var plan = new LaneTaper { EndsFrom = best, EndsCount = d, Target = new float2[n], m_Moving = new bool[n] };
            for (int i = 0; i < n; i++)
            {
                plan.m_Moving[i] = Moving(wide.Lanes[i].Type);
                float2 target;
                if (i < best) target = narrow.LaneEdges(i);
                else if (i >= best + d) target = narrow.LaneEdges(i - d);
                else
                {
                    // Runs out to nothing where its neighbours meet in the other piece.
                    float at = best < m ? narrow.LaneEdges(best).x : narrow.LaneEdges(m - 1).y;
                    target = new float2(at, at);
                }

                plan.Target[i] = target;
                float2 own = wide.LaneEdges(i);
                plan.Shift = Math.Max(plan.Shift, Math.Max(Math.Abs(own.x - target.x), Math.Abs(own.y - target.y)));
            }

            if (plan.Shift <= 0.05f) return null;
            plan.Length = LengthFor(RoadCurves.DesignSpeedKmh(wide.Class, wide.SpeedLimit * 3.6f, wide.Link), plan.Shift);
            return plan;
        }

        /// <summary>
        /// Whether the run of <paramref name="d"/> strips at <paramref name="r"/> are lanes for moving vehicles all
        /// going one way, the wider piece's other strips are the narrower's, kind for kind and way for way, and the
        /// narrower still has a lane that way.
        /// </summary>
        static bool Fits(CrossSection wide, CrossSection narrow, int r, int d)
        {
            LaneDirection way = wide.Lanes[r].Direction;
            for (int i = r; i < r + d; i++)
            {
                LaneSpec lane = wide.Lanes[i];
                if (!Moving(lane.Type) || lane.Direction != way || way == LaneDirection.Both) return false;
            }

            bool goesOn = false;
            for (int j = 0; j < narrow.Lanes.Count; j++)
            {
                LaneSpec a = wide.Lanes[j < r ? j : j + d], b = narrow.Lanes[j];
                if (a.Type != b.Type || a.Direction != b.Direction) return false;
                goesOn |= Moving(b.Type) && b.Direction == way;
            }

            // A lane ends beside lanes that go on its way: not the last lane of a way (a two-way road whose other way stops).
            return goesOn;
        }

        /// <summary>Whether the kerb of the lanes at <paramref name="r"/> lies at the high end of the strips (to their right, looking from Start to End).</summary>
        static bool KerbHigh(CrossSection wide, TrafficSide side, int r)
        {
            int i = Math.Max(0, Math.Min(wide.Lanes.Count - 1, r));
            bool forward = wide.Lanes[i].Direction != LaneDirection.Backward;
            return (side != TrafficSide.Left) == forward;
        }

        // ---------------------------------------------------------------- two pieces meeting in what they share

        /// <summary>The outer edges of a road's driving lanes, as offsets to the right of its centre line (0, 0 without any).</summary>
        public static float2 DrivingEdges(CrossSection section)
        {
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (!Moving(section.Lanes[i].Type)) continue;
                float2 e = section.LaneEdges(i);
                low = Math.Min(low, e.x);
                high = Math.Max(high, e.y);
            }

            return low <= high ? new float2(low, high) : new float2(0f, 0f);
        }

        /// <summary>The first and last of a road's driving lanes; false where it has none or other strips lie between them.</summary>
        static bool DrivingRun(CrossSection section, out int first, out int last)
        {
            first = last = -1;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (!Moving(section.Lanes[i].Type)) continue;
                if (first < 0) first = i;
                else if (last != i - 1) return false;
                last = i;
            }

            return first >= 0;
        }

        /// <summary>
        /// How two one-way pieces end to end both taper to one cross-section where they meet (both given in one frame): the
        /// driving lanes they share, half way between where each has them, and on each side the strips both have, outward from the lanes,
        /// kind for kind. Lanes and strips only one has run out to nothing along it. So their edges at the node
        /// are the same offsets. A taper is null where that piece ends as it is; false where the two do not go together.
        /// </summary>
        public static bool Meet(CrossSection a, CrossSection b, TrafficSide side, out LaneTaper forA, out LaneTaper forB)
        {
            forA = forB = null;
            if (a == null || b == null || !DrivingRun(a, out int a0, out int a1) || !DrivingRun(b, out int b0, out int b1)) return false;
            int na = a1 - a0 + 1, nb = b1 - b0 + 1, shared = Math.Min(na, nb), extra = Math.Abs(na - nb);
            CrossSection wide = na >= nb ? a : b, narrow = na >= nb ? b : a;
            int w0 = na >= nb ? a0 : b0, n0 = na >= nb ? b0 : a0;

            // The lanes that end: a run that leaves the others nearest the other piece's; on a tie the one at the kerb. Or some at
            // each side of those that go on, where that is nearer still, as the lane network runs the lanes on (InLinePairs).
            var onward = new int[shared];
            float best = float.MaxValue;
            for (int r = 0; r <= shared; r++)
            {
                var run = new int[shared];
                for (int j = 0; j < shared; j++) run[j] = w0 + (j < r ? j : j + extra);
                float cost = Apart(wide, narrow, run, n0);
                if (r > 0 && extra == 0) break;
                if (r > 0 && !(cost < best - Tie || cost <= best + Tie && KerbHigh(wide, side, w0 + r))) continue;
                best = Math.Min(best, cost);
                onward = run;
            }

            for (int low = 1; low < extra; low++)
            {
                var run = new int[shared];
                for (int j = 0; j < shared; j++) run[j] = w0 + low + j;
                float cost = Apart(wide, narrow, run, n0);
                if (cost >= best - Tie) continue;
                best = cost;
                onward = run;
            }

            var all = new int[shared];
            for (int j = 0; j < shared; j++) all[j] = n0 + j;
            var lines = new float[shared + 1];
            for (int j = 0; j <= shared; j++) lines[j] = 0.5f * (BoundaryOf(wide, onward, j) + BoundaryOf(narrow, all, j));

            float2[] ta = Targets(a, b, a0, a1, b0, b1, lines, na >= nb ? onward : all);
            float2[] tb = Targets(b, a, b0, b1, a0, a1, lines, na >= nb ? all : onward);
            forA = Make(a, ta, 0, 0);
            forB = Make(b, tb, 0, 0);
            LaneTaper forWide = na > nb ? forA : nb > na ? forB : null;
            if (forWide != null) forWide.EndAllBut(onward, w0, w0 + shared + extra - 1);
            return true;
        }

        /// <summary>
        /// How a road into a knot and the road out of it on the same side meet, beside the other two at their inner side
        /// <paramref name="inner"/> (+1 right, -1 left; both seen along the traffic, #1238: <c>MotorwayRibbons</c>' knots). Their driving
        /// lanes are matched from the inner edge, which neither moves: anything there that grew or shrank along a taper came nearer the
        /// other two, which lie against it, faster than the roads part, and lay over them. Lanes only one has run out at the outer side, and
        /// the strips beyond the lanes there are as wide as the mean of the two where both have them, else nothing; the strips at the inner
        /// side stay as they are. <paramref name="width"/> is how wide their lanes are where they meet. False where a road's lanes are not
        /// all together. A taper is null where that road ends as it is.
        /// </summary>
        public static bool FromInnerEdge(CrossSection into, CrossSection outOf, int inner, out LaneTaper forIn, out LaneTaper forOut, out float width)
        {
            forIn = forOut = null;
            width = 0f;
            if (into == null || outOf == null || inner == 0 || !DrivingRun(into, out int a0, out int a1) || !DrivingRun(outOf, out int b0, out int b1)) return false;
            int shared = Math.Min(a1 - a0, b1 - b0) + 1;
            // The lines between the lanes, from the inner edge outward, each lane as wide as the mean of the two.
            var lines = new float[shared + 1];
            for (int j = 0; j < shared; j++)
            {
                float2 ea = into.LaneEdges(inner > 0 ? a1 - j : a0 + j), eb = outOf.LaneEdges(inner > 0 ? b1 - j : b0 + j);
                lines[j + 1] = lines[j] - inner * 0.5f * ((ea.y - ea.x) + (eb.y - eb.x));
            }

            width = Math.Abs(lines[shared]);
            forIn = FromInner(into, outOf, a0, a1, b0, b1, inner, lines);
            forOut = FromInner(outOf, into, b0, b1, a0, a1, inner, lines);
            return true;
        }

        /// <summary>Where each strip of <paramref name="s"/> ends for <see cref="FromInnerEdge"/>: <paramref name="lines"/> are offsets from its inner driving edge.</summary>
        static LaneTaper FromInner(CrossSection s, CrossSection other, int s0, int s1, int o0, int o1, int inner, float[] lines)
        {
            int n = s.Lanes.Count, shared = lines.Length - 1, lanes = s1 - s0 + 1;
            var target = new float2[n];
            for (int i = 0; i < n; i++) target[i] = s.LaneEdges(i);
            float edge = inner > 0 ? target[s1].y : target[s0].x;
            for (int j = 0; j < lanes; j++)
            {
                int k = inner > 0 ? s1 - j : s0 + j;
                float a = edge + lines[Math.Min(j, shared)], b = edge + lines[Math.Min(j + 1, shared)];
                target[k] = new float2(Math.Min(a, b), Math.Max(a, b));
            }

            // Beyond the lanes at the outer side: the strips both have, as wide as the mean of the two.
            int step = -inner;
            float at = edge + lines[shared];
            bool same = true;
            for (int i = inner > 0 ? s0 - 1 : s1 + 1, o = inner > 0 ? o0 - 1 : o1 + 1; i >= 0 && i < n; i += step, o += step)
            {
                same &= o >= 0 && o < other.Lanes.Count && other.Lanes[o].Type == s.Lanes[i].Type;
                float width = same ? 0.5f * (s.Lanes[i].Width + other.Lanes[o].Width) : 0f;
                target[i] = step < 0 ? new float2(at - width, at) : new float2(at, at + width);
                at += step * width;
            }

            int ending = lanes - shared;
            return Make(s, target, ending > 0 ? (inner > 0 ? s0 : s1 - ending + 1) : 0, ending);
        }

        /// <summary>How far the lanes that go on are from the other piece's, all together.</summary>
        static float Apart(CrossSection wide, CrossSection narrow, int[] onward, int n0)
        {
            float cost = 0f;
            for (int j = 0; j < onward.Length; j++) cost += Math.Abs(Middle(wide.LaneEdges(onward[j])) - Middle(narrow.LaneEdges(n0 + j)));
            return cost;
        }

        /// <summary>Marks the lanes from <paramref name="first"/> to <paramref name="last"/> that are not among those that go on: one run of them, or one at each side.</summary>
        void EndAllBut(int[] onward, int first, int last)
        {
            EndsFrom = EndsCount = OthersFrom = OthersCount = 0;
            for (int k = first; k <= last; k++)
            {
                if (Array.IndexOf(onward, k) >= 0) continue;
                if (EndsCount == 0) EndsFrom = k;
                if (k == EndsFrom + EndsCount)
                {
                    EndsCount++;
                    continue;
                }

                if (OthersCount++ == 0) OthersFrom = k;
            }
        }

        /// <summary>The line before lane <paramref name="j"/> of those that go on (after the last for j = their number) in one piece, the mean of its two sides where ending lanes lie between.</summary>
        static float BoundaryOf(CrossSection s, int[] onward, int j)
        {
            float before = j > 0 ? s.LaneEdges(onward[j - 1]).y : float.NaN;
            float after = j < onward.Length ? s.LaneEdges(onward[j]).x : float.NaN;
            return float.IsNaN(before) ? after : float.IsNaN(after) ? before : 0.5f * (before + after);
        }

        /// <summary>Where each strip of <paramref name="s"/> ends: its lanes on <paramref name="lines"/>, its outer strips as wide as the mean of the two where the other piece has them too, else nothing.</summary>
        static float2[] Targets(CrossSection s, CrossSection other, int s0, int s1, int o0, int o1, float[] lines, int[] onward)
        {
            var target = new float2[s.Lanes.Count];
            for (int i = s0, j = 0; i <= s1; i++)
            {
                bool goesOn = j < onward.Length && onward[j] == i;
                target[i] = new float2(lines[j], lines[goesOn ? j + 1 : j]);
                if (goesOn) j++;
            }

            float at = lines[0];
            bool same = true;
            for (int i = s0 - 1, o = o0 - 1; i >= 0; i--, o--)
            {
                same &= o >= 0 && other.Lanes[o].Type == s.Lanes[i].Type;
                float width = same ? 0.5f * (s.Lanes[i].Width + other.Lanes[o].Width) : 0f;
                target[i] = new float2(at - width, at);
                at -= width;
            }

            at = lines[lines.Length - 1];
            same = true;
            for (int i = s1 + 1, o = o1 + 1; i < s.Lanes.Count; i++, o++)
            {
                same &= o < other.Lanes.Count && other.Lanes[o].Type == s.Lanes[i].Type;
                float width = same ? 0.5f * (s.Lanes[i].Width + other.Lanes[o].Width) : 0f;
                target[i] = new float2(at, at + width);
                at += width;
            }

            return target;
        }

        static LaneTaper Make(CrossSection s, float2[] target, int endsFrom, int endsCount)
        {
            var plan = new LaneTaper { Target = target, EndsFrom = endsFrom, EndsCount = endsCount, m_Moving = new bool[target.Length] };
            for (int i = 0; i < target.Length; i++)
            {
                float2 own = s.LaneEdges(i);
                plan.m_Moving[i] = Moving(s.Lanes[i].Type);
                plan.Shift = Math.Max(plan.Shift, Math.Max(Math.Abs(own.x - target[i].x), Math.Abs(own.y - target[i].y)));
            }

            if (plan.Shift < 0.005f) return null;
            plan.Length = Math.Max(plan.Shift, 0.25f) * Ratio(RoadCurves.DesignSpeedKmh(s.Class, s.SpeedLimit * 3.6f, s.Link));
            return plan;
        }

        /// <summary>
        /// How the carriageway's two pieces at a fork end, seen looking out along the one that goes on (<paramref name="main"/>,
        /// the single carriageway <paramref name="stem"/> turned to match) with the slip road on side
        /// <paramref name="linkSide"/> (+1 right): lanes the main has beyond the single carriageway's, and lanes the single
        /// carriageway has beyond the main's and the slip road's together, run out at the slip road's side; on the other side
        /// the strips beyond the lanes are those both have. False where a piece's lanes are not all together.
        /// </summary>
        public static bool MeetAtFork(CrossSection main, CrossSection stem, CrossSection link, int linkSide, out LaneTaper forMain, out LaneTaper forStem)
        {
            forMain = forStem = null;
            if (!DrivingRun(main, out int m0, out int m1) || !DrivingRun(stem, out int s0, out int s1) || !DrivingRun(link, out int l0, out int l1)) return false;
            int nm = m1 - m0 + 1, ns = s1 - s0 + 1, nl = l1 - l0 + 1;
            forMain = AtFork(main, stem, m0, m1, s0, s1, linkSide, Math.Max(0, nm - ns));
            forStem = AtFork(stem, main, s0, s1, m0, m1, linkSide, Math.Max(0, ns - nm - nl));
            return true;
        }

        static LaneTaper AtFork(CrossSection s, CrossSection other, int s0, int s1, int o0, int o1, int linkSide, int ending)
        {
            int n = s.Lanes.Count;
            var target = new float2[n];
            for (int i = 0; i < n; i++) target[i] = s.LaneEdges(i);

            // The far side's strips: those both pieces have, as wide as the mean of the two.
            bool same = true;
            int step = -linkSide;
            float at = linkSide > 0 ? target[s0].x : target[s1].y;
            for (int i = linkSide > 0 ? s0 - 1 : s1 + 1, o = linkSide > 0 ? o0 - 1 : o1 + 1; i >= 0 && i < n; i += step, o += step)
            {
                same &= o >= 0 && o < other.Lanes.Count && other.Lanes[o].Type == s.Lanes[i].Type;
                float width = same ? 0.5f * (s.Lanes[i].Width + other.Lanes[o].Width) : 0f;
                target[i] = step < 0 ? new float2(at - width, at) : new float2(at, at + width);
                at += step * width;
            }

            // The lanes that end lie at the slip road's side, the strips beyond them move in with them.
            int from = linkSide > 0 ? s1 - ending + 1 : s0;
            if (ending > 0)
            {
                float line = linkSide > 0 ? target[from].x : target[s0 + ending - 1].y;
                float moved = line - (linkSide > 0 ? target[s1].y : target[s0].x);
                for (int i = from; i < from + ending; i++) target[i] = new float2(line, line);
                for (int i = linkSide > 0 ? s1 + 1 : s0 - 1; i >= 0 && i < n; i += linkSide) target[i] = new float2(target[i].x + moved, target[i].y + moved);
            }

            return Make(s, target, ending > 0 ? from : 0, ending);
        }

        // ---------------------------------------------------------------- one-way roads into a two-way one

        /// <summary>The driving lanes of one way in a road whose lanes of one way lie side by side; false for none.</summary>
        static bool RunOf(CrossSection s, LaneDirection way, out int first, out int last)
        {
            first = last = -1;
            for (int i = 0; i < s.Lanes.Count; i++)
            {
                if (!Moving(s.Lanes[i].Type) || s.Lanes[i].Direction != way) continue;
                if (first < 0) first = i;
                last = i;
            }

            return first >= 0;
        }

        /// <summary>
        /// How a one-way road ends where it runs into one half of a two-way road (both seen along the two-way road, out of the
        /// node): its lanes as wide as that half's, its strips towards the other half gone, those on the outer side the mean of
        /// the two. A road with more lanes than the half keeps those next to the other half in line with the half's, and the rest run
        /// out at the half's outer edge (#1238: a UK trunk road that splits into one-way arms at a roundabout, one of two lanes).
        /// <paramref name="shift"/> is where its centre line then is, metres right of the two-way road's. False where the road has
        /// fewer lanes than the half.
        /// </summary>
        public static bool IntoHalf(CrossSection road, CrossSection twoWay, LaneDirection way, out LaneTaper plan, out float shift)
        {
            plan = null;
            shift = 0f;
            return RunOf(twoWay, way, out int h0, out int h1) && IntoLanes(road, twoWay, h0, h1, out plan, out shift);
        }

        /// <summary>
        /// How a one-way road ends where it runs into lanes <paramref name="h0"/> to <paramref name="h1"/> of a wider road (both seen
        /// along the wider one, out of the node), as <see cref="IntoHalf"/> does into one half: its strips towards the wider road's other
        /// driving lanes gone, those on an outer side the mean of the two (#1238: several roads that merge into one side by side).
        /// </summary>
        public static bool IntoLanes(CrossSection road, CrossSection twoWay, int h0, int h1, out LaneTaper plan, out float shift)
        {
            plan = null;
            shift = 0f;
            if (!DrivingRun(road, out int r0, out int r1)) return false;
            bool otherLeft = h0 > 0 && Moving(twoWay.Lanes[h0 - 1].Type), otherRight = h1 < twoWay.Lanes.Count - 1 && Moving(twoWay.Lanes[h1 + 1].Type);
            int more = (r1 - r0) - (h1 - h0);
            if (more < 0) return false;
            // The lanes that go on: next to the other half; those beyond run out at the half's outer edge (at its right where
            // there is other traffic on neither side or both, as off a dual carriageway's end: #1238, Kent).
            bool extraLeft = otherRight && !otherLeft;
            int k0 = extraLeft ? r0 + more : r0, k1 = k0 + h1 - h0;
            shift = 0.5f * (twoWay.LaneEdges(h0).x + twoWay.LaneEdges(h1).y - road.LaneEdges(k0).x - road.LaneEdges(k1).y);
            var target = new float2[road.Lanes.Count];
            for (int i = k0; i <= k1; i++) target[i] = twoWay.LaneEdges(h0 + i - k0) - shift;
            float outer = extraLeft ? target[k0].x : target[k1].y;
            for (int i = r0; i <= r1; i++)
            {
                if (i < k0 || i > k1) target[i] = new float2(outer, outer);
            }

            Beside(road, r0, -1, otherLeft ? null : twoWay, h0, target);
            Beside(road, r1, 1, otherRight ? null : twoWay, h1, target);
            float middle = extraLeft ? Middle(target[k0]) : Middle(target[k1]);
            for (int i = r0; i <= r1; i++)
            {
                if (i < k0 || i > k1) target[i] = new float2(middle, middle);
            }

            plan = Make(road, target, more > 0 ? (extraLeft ? r0 : k1 + 1) : 0, more);
            return true;
        }

        /// <summary>
        /// How a two-way road ends where each half goes on as a one-way road, given seen along it out of the node (null for a
        /// half no road goes on from: it runs out to the line between the two). Null where it ends as it is.
        /// </summary>
        public static LaneTaper ToHalves(CrossSection twoWay, CrossSection forward, CrossSection backward)
        {
            var target = new float2[twoWay.Lanes.Count];
            for (int i = 0; i < target.Length; i++) target[i] = twoWay.LaneEdges(i);
            RunOf(twoWay, LaneDirection.Forward, out int f0, out int f1);
            RunOf(twoWay, LaneDirection.Backward, out int b0, out int b1);
            float line = f0 > b0 ? target[f0].x : target[f1].y;
            int from = 0, count = 0;
            foreach (LaneDirection way in new[] { LaneDirection.Forward, LaneDirection.Backward })
            {
                bool ahead = way == LaneDirection.Forward, left = ahead == f0 < b0;
                int h0 = ahead ? f0 : b0, h1 = ahead ? f1 : b1;
                CrossSection road = ahead ? forward : backward;
                if (road != null)
                {
                    DrivingRun(road, out int r0, out int r1);
                    if (left) Beside(twoWay, h0, -1, road, r0, target);
                    else Beside(twoWay, h1, 1, road, r1, target);
                    continue;
                }

                for (int i = left ? 0 : h0; i <= (left ? h1 : target.Length - 1); i++) target[i] = new float2(line, line);
                from = h0;
                count = h1 - h0 + 1;
            }

            return Make(twoWay, target, from, count);
        }

        /// <summary>
        /// Sets the strips of <paramref name="s"/> beside its outermost lane <paramref name="lane"/> on one side (<paramref name="step"/>):
        /// as wide as the mean of the two where the other road has them too beside its lane <paramref name="otherLane"/>, else nothing.
        /// </summary>
        static void Beside(CrossSection s, int lane, int step, CrossSection other, int otherLane, float2[] target)
        {
            bool same = other != null;
            float at = step < 0 ? target[lane].x : target[lane].y;
            for (int i = lane + step, o = otherLane + step; i >= 0 && i < target.Length; i += step, o += step)
            {
                same = same && o >= 0 && o < other.Lanes.Count && other.Lanes[o].Type == s.Lanes[i].Type;
                float width = same ? 0.5f * (s.Lanes[i].Width + other.Lanes[o].Width) : 0f;
                target[i] = step < 0 ? new float2(at - width, at) : new float2(at, at + width);
                at += step * width;
            }
        }

        /// <summary>
        /// How a road ends where it opens out of nothing (a slip road leaving beside a carriageway with no room for it, #1238): every
        /// strip runs out to the line <paramref name="line"/> (an offset in its own frame) at the node.
        /// </summary>
        public static LaneTaper OutOf(CrossSection road, float line)
        {
            var target = new float2[road.Lanes.Count];
            for (int i = 0; i < target.Length; i++) target[i] = new float2(line, line);
            return Make(road, target, 0, target.Length);
        }

        /// <summary>The same taper of the same piece seen from its other end: the strips the other way round, left for right.</summary>
        public LaneTaper Reversed()
        {
            int n = Target.Length;
            var turned = new LaneTaper { Target = new float2[n], m_Moving = new bool[n], EndsFrom = EndsCount > 0 ? n - EndsFrom - EndsCount : 0, EndsCount = EndsCount, Shift = Shift, Length = Length };
            for (int i = 0; i < n; i++)
            {
                turned.Target[i] = new float2(-Target[n - 1 - i].y, -Target[n - 1 - i].x);
                turned.m_Moving[i] = m_Moving != null && m_Moving[n - 1 - i];
            }

            if (From != null)
            {
                turned.From = new float2[n];
                for (int i = 0; i < n; i++) turned.From[i] = new float2(-From[n - 1 - i].y, -From[n - 1 - i].x);
            }

            return turned;
        }

        static float Middle(float2 e) => (e.x + e.y) * 0.5f;
    }
}
