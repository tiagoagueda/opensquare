using System;
using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Which sides a road or track drawn over several administrative areas has along its line, and where it is cut for it
    /// (issue #1729). Pure, and the same on every machine for the same line and areas.
    /// </summary>
    public static class SideRuns
    {
        /// <summary>A stretch of the line, by curve parameter, and the sides traffic keeps to on it.</summary>
        public readonly struct Run
        {
            public readonly float From, To;
            public readonly TrafficSides Sides;

            public Run(float from, float to, TrafficSides sides)
            {
                From = from;
                To = to;
                Sides = sides;
            }
        }

        /// <summary>
        /// A stretch between two boundaries shorter than this keeps its neighbour's sides, metres: a boundary drawn in cells of
        /// 16 m has steps, and a road along it would change sides at each of them.
        /// </summary>
        public const float ShortestBetween = 48f;

        /// <summary>Metres between two looks at the areas along the line: a quarter of a cell.</summary>
        const float Step = 4f;

        /// <summary>
        /// The sides that count for a kind of road or track where the map has <paramref name="map"/> and the place
        /// <paramref name="there"/>: a railway's its own kind's, a street's its road's and its trams'. The rest stay the
        /// map's, so a road is not cut where only the railways change.
        /// </summary>
        public static TrafficSides For(CrossSection section, TrafficSides map, TrafficSides there)
        {
            if (!(RailSections.RailOf(section) is RailCrossSection rail))
            {
                map.Road = there.Road;
                map.Tram = there.Tram;
                return map;
            }

            switch (rail.Kind)
            {
                case RailKind.LightRail: map.LightRail = there.LightRail; break;
                case RailKind.Metro: map.Metro = there.Metro; break;
                default: map.HeavyRail = there.HeavyRail; break;
            }

            return map;
        }

        /// <summary>The side a cross-section is laid out for (<c>SegmentSides.LaidFor</c>): a railway's its kind's, everything else's the road's.</summary>
        public static TrafficSide LaidFor(CrossSection section, TrafficSides sides) =>
            RailSections.RailOf(section) is RailCrossSection rail ? RailRules.SideOf(rail.Kind, sides) : sides.Road;

        /// <summary>
        /// A cross-section laid out for some sides, laid out for others: mirrored where its side changes, else the same one.
        /// Its noise walls stay on the side they are on, between the road and what stands there. Tram tracks that all run
        /// one way keep that way: the lane network turns tracks round where trams and road keep to different sides
        /// (<see cref="LaneNetworkBuilder"/>), which changes sides for a pair but the way for a single one.
        /// </summary>
        public static CrossSection Relaid(CrossSection section, TrafficSides from, TrafficSides to)
        {
            if (section == null) return null;
            bool mirrored = LaidFor(section, from) != LaidFor(section, to);
            bool turned = (from.Tram == from.Road) != (to.Tram == to.Road) && TramsAllOneWay(section);
            if (!mirrored && !turned) return section;
            CrossSection relaid = mirrored ? section.Mirrored() : section.Clone();
            relaid.NoiseWalls = section.NoiseWalls;
            for (int i = 0; turned && i < relaid.Lanes.Count; i++)
            {
                LaneSpec lane = relaid.Lanes[i];
                if (lane.Type != LaneType.LightRail) continue;
                lane.Direction = lane.Direction == LaneDirection.Forward ? LaneDirection.Backward : LaneDirection.Forward;
                relaid.Lanes[i] = lane;
            }

            return relaid;
        }

        static bool TramsAllOneWay(CrossSection section)
        {
            if (RailSections.RailOf(section) != null) return false;
            LaneDirection? way = null;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type != LaneType.LightRail) continue;
                if (lane.Direction == LaneDirection.Both || (way.HasValue && way != lane.Direction)) return false;
                way = lane.Direction;
            }

            return way.HasValue;
        }

        /// <summary>
        /// The stretches of a line by the sides at each place (<paramref name="at"/>, by x and z), in order from its start to its
        /// end. At least one; more only where a cut leaves every piece long enough.
        /// </summary>
        public static List<Run> Along(in Bezier3 line, Func<float2, TrafficSides> at)
        {
            var arc = new ArcLength(line);
            var runs = new List<Run>();
            int steps = math.max(2, (int)math.ceil(arc.Length / Step));
            float from = 0f, last = 0f;
            TrafficSides sides = at(line.Position(0f).xz);
            for (int i = 1; i <= steps; i++)
            {
                float t = i == steps ? 1f : arc.TAt(arc.Length * i / steps);
                TrafficSides here = at(line.Position(t).xz);
                if (!here.Equals(sides))
                {
                    // Between the two looks: halved until it is known to a centimetre or so.
                    float lo = last, hi = t;
                    for (int k = 0; k < 9; k++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        TrafficSides there = at(line.Position(mid).xz);
                        if (there.Equals(sides)) lo = mid;
                        else
                        {
                            hi = mid;
                            here = there;
                        }
                    }

                    if (hi > from) runs.Add(new Run(from, hi, sides));
                    from = hi;
                    sides = here;
                }

                last = t;
            }

            if (from < 1f || runs.Count == 0) runs.Add(new Run(from, 1f, sides));
            Settle(runs, arc);
            return runs;
        }

        /// <summary>The stretches of a piece of the line, between <paramref name="from"/> and <paramref name="to"/>, by parameters of the whole line.</summary>
        public static List<Run> Within(IReadOnlyList<Run> runs, in Bezier3 line, float from, float to)
        {
            var within = new List<Run>();
            foreach (Run r in runs)
            {
                float a = math.max(r.From, from), b = math.min(r.To, to);
                if (b > a) within.Add(new Run(a, b, r.Sides));
            }

            if (within.Count > 1) Settle(within, new ArcLength(line));
            return within;
        }

        /// <summary>The sides most of the stretches have, by length: those of a road that is not to be cut.</summary>
        public static TrafficSides Most(IReadOnlyList<Run> runs, in Bezier3 line)
        {
            var arc = new ArcLength(line);
            TrafficSides most = runs[0].Sides;
            float longest = 0f;
            foreach (Run one in runs)
            {
                float metres = 0f;
                foreach (Run r in runs)
                {
                    if (r.Sides.Equals(one.Sides)) metres += arc.DistanceAt(r.To) - arc.DistanceAt(r.From);
                }

                if (metres <= longest) continue;   // a tie stays with the first along the line
                longest = metres;
                most = one.Sides;
            }

            return most;
        }

        /// <summary>Gives each stretch too short to stand alone to the longer of its neighbours, the shortest first.</summary>
        static void Settle(List<Run> runs, ArcLength arc)
        {
            float Metres(Run r) => arc.DistanceAt(r.To) - arc.DistanceAt(r.From);
            while (runs.Count > 1)
            {
                int shortest = -1;
                float least = 0f;
                for (int i = 0; i < runs.Count; i++)
                {
                    float metres = Metres(runs[i]);
                    bool atEnd = i == 0 || i == runs.Count - 1;
                    if (metres >= (atEnd ? RoadSpec.MinSegmentLength : ShortestBetween) || (shortest >= 0 && metres >= least)) continue;
                    shortest = i;
                    least = metres;
                }

                if (shortest < 0) return;
                bool before = shortest == runs.Count - 1 || (shortest > 0 && Metres(runs[shortest - 1]) >= Metres(runs[shortest + 1]));
                if (before) Join(runs, shortest - 1, runs[shortest - 1].Sides);
                else Join(runs, shortest, runs[shortest + 1].Sides);

                // Its neighbour on the other side may now have the same sides.
                for (int i = runs.Count - 2; i >= 0; i--)
                {
                    if (runs[i].Sides.Equals(runs[i + 1].Sides)) Join(runs, i, runs[i].Sides);
                }
            }
        }

        static void Join(List<Run> runs, int first, TrafficSides sides)
        {
            runs[first] = new Run(runs[first].From, runs[first + 1].To, sides);
            runs.RemoveAt(first + 1);
        }
    }
}
