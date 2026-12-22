using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// One way a railway track can be joined through a node to a track beyond it (issue #1116), as
    /// the lane network would lay it: the lanes (by the import's segment indices), where each lies
    /// across the line at the node, metres to the right of the train's travel, and that travel.
    /// </summary>
    public struct TrackLink
    {
        public int FromSegment, FromLane, ToSegment, ToLane;

        /// <summary>Across the line at the node, metres right of travel (negative: left), the track arrived on and the one left on.</summary>
        public float FromLateral, ToLateral;

        /// <summary>The train's heading through the node, on the ground (x, z), unit length.</summary>
        public Vector2 Travel;

        /// <summary>The train runs the track it arrives on, or the one it leaves on, against that track's way (wrong-line running, #1116).</summary>
        public bool FromAgainst, ToAgainst;
    }

    /// <summary>
    /// OSM's crossovers laid as two-switch diagonals (issue #1116, decided 15 Dec 2026). A crossover
    /// along a folded formation is a node at its middle (<see cref="OsmStreetControl.Crossover"/>);
    /// its shape rides on the node's flags (<see cref="Describe"/>): which way a train through it
    /// steps (left or right of its travel) and where the diagonal lies across the formation (on the
    /// line's middle, or off it to one side). At the node the import then joins, for each track a
    /// train can arrive on, the track beside it on that side, where the tracks run so that a train
    /// may (<see cref="Rules"/>): one diagonal, not both (a scissors). Between tracks that run opposite
    /// ways (most double-track crossovers) a train through it runs one of them against its way:
    /// signalled wrong-line running (decided 15 Dec 2026). Where the diagonal's switches face the
    /// trains, it takes them off their track onto the other against its way; where they trail, it
    /// brings a train back from running against its way (one that reversed at a stop beyond it). The
    /// lane network lets trains run that track the other way (<c>LaneNetworkBuilder.WrongLineTracks</c>). The lane network lays it as an
    /// S from one track to the other, through a facing switch where it leaves the first track and a
    /// trailing one where it joins the second, each drawn and sized as any switch (#1147), and gives
    /// the node room for it (<c>RailSwitches.CrossoverLength</c>). Free of Unity.
    /// </summary>
    public static class ImportCrossovers
    {
        /// <summary>A train through the crossover steps to the track on its left (else on its right).</summary>
        public const OsmStreetControl StepsLeft = (OsmStreetControl)16;

        /// <summary>The diagonal lies off the line's middle (on a four-track line, between two of its outer tracks).</summary>
        public const OsmStreetControl OffMiddle = (OsmStreetControl)32;

        /// <summary>Off the middle on the positive side of the line's normal (<see cref="PositiveNormal"/>); with neither side flag, on either.</summary>
        public const OsmStreetControl PositiveSide = (OsmStreetControl)64;

        /// <summary>Off the middle on the negative side of the line's normal.</summary>
        public const OsmStreetControl NegativeSide = (OsmStreetControl)128;

        /// <summary>Least sideways step from one track to another, metres: a smaller one is the same track.</summary>
        const float LeastStep = 0.5f;

        /// <summary>A diagonal whose middle lies within this of the line's, metres, is on the middle.</summary>
        const float MiddleReach = 1f;

        /// <summary>A line this close (the cosine) to running north and south has no side told: two readings of it could differ.</summary>
        const float SideDoubt = 0.05f;

        /// <summary>
        /// A node's crossover flags (with <see cref="OsmStreetControl.Crossover"/>) for a crossover from
        /// <paramref name="a"/> to <paramref name="b"/> laid at <paramref name="node"/> on a line running
        /// along <paramref name="line"/> (either way). The step is the same seen from either end; the side
        /// is told against <see cref="PositiveNormal"/>, the same whichever way the line is read.
        /// </summary>
        public static OsmStreetControl Describe(Vector2 node, Vector2 line, Vector2 a, Vector2 b)
        {
            OsmStreetControl flags = OsmStreetControl.Crossover;
            float length = line.Length();
            if (length < 1e-6f) return flags;
            Vector2 d = line / length;
            Vector2 right = new Vector2(d.Y, -d.X);
            float la = Vector2.Dot(a - node, right), lb = Vector2.Dot(b - node, right);
            bool aFirst = Vector2.Dot(a, d) <= Vector2.Dot(b, d);
            float step = aFirst ? lb - la : la - lb;
            if (step < 0f) flags |= StepsLeft;
            float middle = (la + lb) * 0.5f;
            if (Math.Abs(middle) < MiddleReach) return flags;
            flags |= OffMiddle;
            if (Math.Abs(d.X) < SideDoubt) return flags;
            return flags | (Vector2.Dot(right * middle, PositiveNormal(d)) > 0f ? PositiveSide : NegativeSide);
        }

        /// <summary>The normal of a line along <paramref name="direction"/> that is the same whichever way the line is read: the right of the way heading towards +x.</summary>
        public static Vector2 PositiveNormal(Vector2 direction)
        {
            Vector2 d = direction.X < 0f || (direction.X == 0f && direction.Y < 0f) ? -direction : direction;
            return new Vector2(d.Y, -d.X);
        }

        /// <summary>
        /// The connections that lay the crossover a node's <paramref name="flags"/> describe
        /// (<see cref="Describe"/>): for each track a train can arrive on, the link to the nearest
        /// track beyond the node on the side its train steps to, where the diagonal lies, that the
        /// junction does not have yet (<paramref name="game"/>). Between tracks that run opposite ways
        /// a train runs one of the two against its way (wrong-line running); never both (that is a
        /// crossover between tracks that run the same way, taken backwards). In the order of the
        /// links, so every machine adds the same rules. Empty with no crossover.
        /// </summary>
        public static List<LaneRule> Rules(IReadOnlyList<TrackLink> possible, IReadOnlyList<TrackLink> game, OsmStreetControl flags)
        {
            var rules = new List<LaneRule>();
            if (possible == null || (flags & OsmStreetControl.Crossover) == 0) return rules;
            bool left = (flags & StepsLeft) != 0, off = (flags & OffMiddle) != 0;
            bool positive = (flags & PositiveSide) != 0, negative = (flags & NegativeSide) != 0;
            var picked = new Dictionary<(int segment, int lane), int>();
            var order = new List<(int segment, int lane)>();
            for (int i = 0; i < possible.Count; i++)
            {
                TrackLink link = possible[i];
                if (link.FromSegment == link.ToSegment || (link.FromAgainst && link.ToAgainst) || Has(game, link)) continue;
                float step = link.ToLateral - link.FromLateral;
                if (Math.Abs(step) < LeastStep || step < 0f != left) continue;
                float middle = (link.FromLateral + link.ToLateral) * 0.5f;
                if (off != Math.Abs(middle) >= MiddleReach) continue;
                if (off && (positive || negative) && Math.Abs(link.Travel.X) >= SideDoubt * 0.5f)
                {
                    Vector2 right = new Vector2(link.Travel.Y, -link.Travel.X);
                    bool onPositive = Vector2.Dot(right * middle, PositiveNormal(link.Travel)) > 0f;
                    if (onPositive ? !positive : !negative) continue;
                }

                var key = (link.FromSegment, link.FromLane);
                if (picked.TryGetValue(key, out int had))
                {
                    if (Math.Abs(step) < Math.Abs(possible[had].ToLateral - possible[had].FromLateral)) picked[key] = i;
                    continue;
                }

                picked[key] = i;
                order.Add(key);
            }

            foreach (var key in order)
            {
                TrackLink link = possible[picked[key]];
                rules.Add(LaneRule.Connect(link.FromSegment, link.FromLane, link.ToSegment, link.ToLane));
            }

            return rules;
        }

        static bool Has(IReadOnlyList<TrackLink> links, in TrackLink link)
        {
            if (links == null) return false;
            foreach (TrackLink l in links)
            {
                if (l.FromSegment == link.FromSegment && l.FromLane == link.FromLane && l.ToSegment == link.ToSegment && l.ToLane == link.ToLane) return true;
            }

            return false;
        }
    }
}
