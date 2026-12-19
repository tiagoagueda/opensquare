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

        /// <summary>The first of the strips that run out to nothing, and how many (next to each other).</summary>
        public int EndsFrom, EndsCount;

        /// <summary>The furthest any edge moves across over the taper, metres.</summary>
        public float Shift;

        /// <summary>The taper's length for the design speed (before it is fitted to the piece), metres.</summary>
        public float Length;

        /// <summary>Whether strip <paramref name="k"/> of the wider piece runs out to nothing.</summary>
        public bool Ends(int k) => k >= EndsFrom && k < EndsFrom + EndsCount;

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
            if (a) return k == EndsFrom + EndsCount && IsMoving(k);
            if (b) return k == EndsFrom && IsMoving(k - 1);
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

        /// <summary>Whether two pieces of road are ones this applies to: both imported motorway or trunk road.</summary>
        public static bool Applies(CrossSection a, CrossSection b) => Imported(a) && Imported(b);

        static bool Imported(CrossSection s) =>
            s != null && s.Network == TrackNetwork.Road && s.Id == Osm.OsmStreetSections.Id &&
            (s.Class == RoadClass.Motorway || s.Class == RoadClass.Trunk);

        static bool Moving(LaneType t) => t == LaneType.Driving || t == LaneType.Bus;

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

        static float Middle(float2 e) => (e.x + e.y) * 0.5f;
    }
}
