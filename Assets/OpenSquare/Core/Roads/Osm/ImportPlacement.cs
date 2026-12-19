using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Where an imported road's lanes sit across its OSM line (issue #1252). A road segment's line is the middle
    /// of its whole width, shoulders and pavements included, but OSM's line runs along the middle of the driving
    /// lanes, or where the way's <c>placement</c> says. So each imported line is moved sideways by that difference
    /// (<see cref="OsmStreetProfile.PlacementOffset"/>), and so is each junction, where its roads meet:
    /// <list type="bullet">
    /// <item>a junction of two roads (a road running on, its lanes or placement changing there) moves by the mean
    /// of what the two want, and each road eases from there to its own offset (<see cref="Ramp"/>), so the
    /// pieces join without a step;</item>
    /// <item>a one-way carriageway splitting in two or two joining into one (a motorway's diverge or merge) moves
    /// as the single carriageway wants, so it runs on straight; the drawing lays the pair's outer edges on its
    /// edges (<see cref="RoadForks"/>), and the through lanes line up with the carriageway before and after;</item>
    /// <item>any other junction moves as its straightest pair of roads wants (links last), or stays put;</item>
    /// <item>a junction with a railway in it, and a road's end where nothing else meets it (a dead end, or a road
    /// cut at the map's edge, where the next map's may meet it), stay where OSM puts them.</item>
    /// </list>
    /// Plain maths on the ground plane (x east, y north); right of a direction d is (d.y, -d.x).
    /// Players' roads are not touched: only the importer calls this.
    /// </summary>
    public static class ImportPlacement
    {
        /// <summary>Over how many metres from a junction a road eases from where the junction puts it to its own offset.</summary>
        public const float Ramp = 40f;

        /// <summary>Offsets smaller than this, metres, leave a line as it is.</summary>
        public const float Least = 0.05f;

        /// <summary>Junctions joined by a road shorter than this, metres, move together, so the road keeps its length (three of the import's shortest pieces).</summary>
        public const float ShortRoad = 27f;

        /// <summary>A pair of roads at a junction is a through pair when it turns by no more than this, degrees.</summary>
        public const float ThroughDegrees = 45f;

        /// <summary>One road's end at a junction.</summary>
        public struct Arm
        {
            /// <summary>Unit direction the road leaves the junction in.</summary>
            public Vector2 Away;

            /// <summary>Where this road wants the junction moved: its offset, square to its line, to its own right looking along its way.</summary>
            public Vector2 Wants;

            /// <summary>A road (not a railway).</summary>
            public bool Road;

            /// <summary>A one-way road.</summary>
            public bool OneWay;

            /// <summary>A slip road (an OSM <c>*_link</c>).</summary>
            public bool Link;
        }

        /// <summary>The right of a direction on the ground plane.</summary>
        public static Vector2 Right(Vector2 d) => new Vector2(d.Y, -d.X);

        /// <summary>
        /// Metres to the right, looking along the way, from the middle of the driving lanes (the lanes a car, bus or
        /// turning car drives in, and anything between them) to the middle of the whole road: the offset of a way
        /// with no <c>placement</c>, or <c>placement=transition</c>. 0 for a road with no driving lanes.
        /// </summary>
        public static float DrivingMiddle(IReadOnlyList<OsmLane> lanes)
        {
            if (lanes == null || lanes.Count == 0) return 0f;
            float x = 0f, total = 0f, left = float.NaN, right = float.NaN;
            for (int i = 0; i < lanes.Count; i++)
            {
                OsmLane lane = lanes[i];
                if (IsCarriageway(lane.Type))
                {
                    if (float.IsNaN(left)) left = x;
                    right = x + lane.Width;
                }

                x += lane.Width;
                total += lane.Width;
            }

            return float.IsNaN(left) ? 0f : total * 0.5f - (left + right) * 0.5f;
        }

        /// <summary>A strip cars drive on: the ones OSM's <c>lanes</c> counts and <c>placement</c> numbers.</summary>
        public static bool IsCarriageway(LaneType type) => type == LaneType.Driving || type == LaneType.Bus || type == LaneType.SharedLeftTurn;

        /// <summary>A road whose driving lanes all run one way.</summary>
        public static bool IsOneWay(IReadOnlyList<OsmLane> lanes)
        {
            bool forward = false, backward = false;
            if (lanes == null) return false;
            foreach (OsmLane lane in lanes)
            {
                if (!IsCarriageway(lane.Type)) continue;
                if (lane.Direction == LaneDirection.Forward) forward = true;
                else if (lane.Direction == LaneDirection.Backward) backward = true;
                else return false;
            }

            return forward != backward;
        }

        /// <summary>How far a junction moves, from the roads that meet there (see the class).</summary>
        public static Vector2 JunctionShift(IReadOnlyList<Arm> arms)
        {
            if (arms == null || arms.Count == 0) return Vector2.Zero;
            for (int i = 0; i < arms.Count; i++)
            {
                if (!arms[i].Road) return Vector2.Zero;
            }

            if (arms.Count == 1) return Vector2.Zero;   // a dead end, or a road cut at the map's edge, where another may meet it
            if (arms.Count == 2) return (arms[0].Wants + arms[1].Wants) * 0.5f;
            if (Stem(arms) is int stem) return arms[stem].Wants;

            float least = (float)Math.Cos(ThroughDegrees * Math.PI / 180.0);
            int bestI = -1, bestJ = -1, bestRank = -1;
            float bestStraight = float.NegativeInfinity;
            for (int i = 0; i < arms.Count; i++)
            {
                for (int j = i + 1; j < arms.Count; j++)
                {
                    float straight = -Vector2.Dot(arms[i].Away, arms[j].Away);
                    if (straight < least) continue;
                    int rank = (arms[i].Link ? 0 : 1) + (arms[j].Link ? 0 : 1);
                    if (rank > bestRank || (rank == bestRank && straight > bestStraight))
                    {
                        bestI = i;
                        bestJ = j;
                        bestRank = rank;
                        bestStraight = straight;
                    }
                }
            }

            return bestI < 0 ? Vector2.Zero : (arms[bestI].Wants + arms[bestJ].Wants) * 0.5f;
        }

        /// <summary>
        /// The single carriageway of a split or a join: of three one-way roads, the one the other two leave the
        /// junction together away from, within <see cref="ThroughDegrees"/> of straight on from the line halving
        /// them. Null where the junction is not one.
        /// </summary>
        public static int? Stem(IReadOnlyList<Arm> arms)
        {
            if (arms == null || arms.Count != 3) return null;
            for (int i = 0; i < 3; i++)
            {
                if (!arms[i].Road || !arms[i].OneWay) return null;
            }

            float least = (float)Math.Cos(ThroughDegrees * Math.PI / 180.0);
            for (int s = 0; s < 3; s++)
            {
                Arm a = arms[(s + 1) % 3], b = arms[(s + 2) % 3];
                if (Vector2.Dot(a.Away, b.Away) <= 0f) continue;
                Vector2 halving = a.Away + b.Away;
                if (halving.LengthSquared() < 1e-9f) continue;
                if (-Vector2.Dot(arms[s].Away, Vector2.Normalize(halving)) >= least) return s;
            }

            return null;
        }

        /// <summary>
        /// A road's line laid on the ground: its two ends moved with their junctions (<paramref name="startShift"/>,
        /// <paramref name="endShift"/>), the points between <paramref name="offset"/> metres to its right, easing
        /// from where each end lies over <see cref="Ramp"/> metres (half the road where it is shorter). Where an end
        /// lies off the road's own offset, a point is added where the easing ends, unless that would leave a stretch
        /// shorter than <paramref name="shortest"/>, so a long straight road runs at its offset and not askew from
        /// end to end. The line itself when nothing moves.
        /// </summary>
        public static Vector2[] Lay(Vector2[] line, float offset, Vector2 startShift, Vector2 endShift, float shortest = 9f)
        {
            if (line == null || line.Length < 2) return line;
            if (Math.Abs(offset) < Least && startShift.LengthSquared() < Least * Least && endShift.LengthSquared() < Least * Least) return line;
            Vector2 first = Direction(line[1] - line[0]), last = Direction(line[line.Length - 1] - line[line.Length - 2]);
            float atStart = Vector2.Dot(startShift, Right(first)), atEnd = Vector2.Dot(endShift, Right(last));

            var points = new List<Vector2>(line);
            float length = Length(points);
            float ramp = Math.Min(Ramp, length * 0.5f);
            if (Math.Abs(atStart - offset) >= Least) AddPointAt(points, ramp, shortest);
            if (Math.Abs(atEnd - offset) >= Least) AddPointAt(points, length - ramp, shortest);

            int n = points.Count;
            var along = new float[n];
            for (int i = 1; i < n; i++) along[i] = along[i - 1] + Vector2.Distance(points[i - 1], points[i]);
            var laid = new Vector2[n];
            laid[0] = points[0] + startShift;
            laid[n - 1] = points[n - 1] + endShift;
            for (int i = 1; i < n - 1; i++)
            {
                Vector2 d = points[i + 1] - points[i - 1];
                if (d.LengthSquared() < 1e-9f)
                {
                    laid[i] = points[i];
                    continue;
                }

                float side = offset + (atStart - offset) * Ease(along[i], ramp) + (atEnd - offset) * Ease(length - along[i], ramp);
                laid[i] = points[i] + Right(Vector2.Normalize(d)) * side;
            }

            return laid;
        }

        /// <summary>Adds a point <paramref name="at"/> metres along the line, unless one is there or it would leave a stretch shorter than <paramref name="shortest"/>.</summary>
        static void AddPointAt(List<Vector2> points, float at, float shortest)
        {
            float run = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                float step = Vector2.Distance(points[i - 1], points[i]);
                if (run + step < at)
                {
                    run += step;
                    continue;
                }

                if (at - run < shortest || run + step - at < shortest) return;
                points.Insert(i, Vector2.Lerp(points[i - 1], points[i], (at - run) / step));
                return;
            }
        }

        static float Length(List<Vector2> points)
        {
            float length = 0f;
            for (int i = 1; i < points.Count; i++) length += Vector2.Distance(points[i - 1], points[i]);
            return length;
        }

        /// <summary>1 at a junction, falling smoothly to 0 at <paramref name="ramp"/> metres from it.</summary>
        public static float Ease(float distance, float ramp)
        {
            if (ramp <= 0f || distance >= ramp) return 0f;
            float t = Math.Max(0f, distance / ramp);
            return 1f - t * t * (3f - 2f * t);
        }

        static Vector2 Direction(Vector2 d) => d.LengthSquared() < 1e-9f ? Vector2.UnitX : Vector2.Normalize(d);
    }
}
