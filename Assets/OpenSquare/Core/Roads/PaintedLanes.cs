using System;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Where the lanes and turns of the traffic network are painted on the imported motorways and trunk roads (#1250): the roads
    /// are laid for drawing as ribbons (<see cref="MotorwayRibbons"/>), a little beside the lanes as they were built, so
    /// what drives on them is drawn on the painted lane. The simulation keeps its own lanes and never reads this: vehicles
    /// are as far along as ever, only drawn elsewhere across.
    /// <list type="bullet">
    /// <item><b>A lane</b> is followed in the middle of its strip, tapers applied. Where it narrows to nothing a vehicle moves
    /// over into the lane beside it before its own is too narrow to drive in (<see cref="Drivable"/>).</item>
    /// <item><b>A turn</b> at a node with no plate follows the lane it comes from up to the node and the lane it leads into from
    /// there; what the two lie apart at the node is made up over the next metres, and where those are too few from before the node (<see cref="PoseAt"/>).</item>
    /// <item><b>Any other turn</b> follows its built line, moved at each end as the lane there is.</item>
    /// </list>
    /// Worked out for each lane and turn the first time something on it is drawn. Plain maths, no Unity.
    /// </summary>
    public sealed class PaintedLanes
    {
        /// <summary>Where a lane of the traffic network lies on a piece of road.</summary>
        public struct Strip
        {
            /// <summary>The roads it was laid with, the piece among them (<see cref="MotorwayRibbons.Pieces"/>) and the strip of its cross-section.</summary>
            public MotorwayRibbons Ribbons;
            public int Piece, Index;

            /// <summary>Where the lane's path starts and ends along the piece's curve (0 at its Start, 1 at its End); the other way round for a lane that runs from End to Start.</summary>
            public float From, To;
        }

        /// <summary>Finds a lane's strip; false for a lane that is drawn where it was built.</summary>
        public delegate bool StripOf(int lane, out Strip strip);

        /// <summary>A lane at least this wide is driven in the middle, metres; from a narrower one vehicles are on their way to the lane beside it.</summary>
        public const float Drivable = 2.5f;

        /// <summary>What two lanes lie apart at a node is made up over this many metres along for each metre across, within the two bounds.</summary>
        const float JoinRatio = 14f, JoinLeast = 12f, JoinMost = 60f;

        /// <summary>Headings are taken over this many metres each way.</summary>
        const float HeadingReach = 0.75f;

        sealed class Path
        {
            /// <summary>Metres along the built path and the painted place there.</summary>
            public float[] Along;
            public float3[] At;

            /// <summary>A turn at a node with no plate: how far the two lanes' painted lines are apart there, where along the turn the node is, and over how many metres after and before it that is made up.</summary>
            public float2 Apart;
            public float Node, Over, Early;

            /// <summary>The last point on the lane it comes from.</summary>
            public int Last;

            public float3 PointAt(float d)
            {
                int last = Along.Length - 1;
                if (d <= 0f) return At[0];
                if (d >= Along[last]) return At[last];
                int lo = 0, hi = last - 1;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) >> 1;
                    if (Along[mid] <= d) lo = mid;
                    else hi = mid - 1;
                }

                float span = Along[lo + 1] - Along[lo];
                return math.lerp(At[lo], At[lo + 1], span > 0f ? (d - Along[lo]) / span : 0f);
            }

            /// <summary>How far beside its lane something is this many metres from the turn's start, or on past its end: beside the lane it comes from, or <paramref name="onward"/> from the node the one it leads into.</summary>
            public float2 AsideAt(float d, bool onward) => Apart * (Ease((d - Node + Early) / (Over + Early)) - (onward ? 0f : 1f));
        }

        readonly TrafficNetwork m_Network;
        readonly StripOf m_StripOf;
        readonly Path[] m_Paths;
        readonly bool[] m_Known;

        public PaintedLanes(TrafficNetwork network, StripOf stripOf)
        {
            m_Network = network;
            m_StripOf = stripOf;
            m_Paths = new Path[network.TraversableCount];
            m_Known = new bool[network.TraversableCount];
        }

        /// <summary>Whether a lane or turn is painted elsewhere than it was built, so that <see cref="PoseAt"/> has something to say.</summary>
        public bool Moves(int traversable) => PathOn(traversable) != null;

        /// <summary>
        /// The painted place and heading of something <paramref name="distance"/> metres along a lane or turn, from its start.
        /// <paramref name="cameBy"/> is the turn it came onto a lane by (its traversable number), -1 for none or when not known:
        /// it is then still on its way to the middle of the lane. False where the lane is drawn as built.
        /// </summary>
        public bool PoseAt(int traversable, float distance, int cameBy, out float3 position, out float3 direction)
        {
            position = direction = default;
            Path path = PathOn(traversable), before = null;
            if (!m_Network.IsTurnTraversable(traversable) && cameBy >= 0)
            {
                before = PathOn(cameBy);
                if (before != null && before.Over <= 0f) before = null;
            }

            if (path == null && before == null) return false;
            float length = m_Network.LengthOf(traversable), d = math.clamp(distance, 0f, length);
            position = Place(traversable, path, before, d);
            float3 on = Place(traversable, path, before, math.min(length, d + HeadingReach)), back = Place(traversable, path, before, math.max(0f, d - HeadingReach));
            direction = math.normalizesafe(on - back, m_Network.PathOf(traversable).DirectionAt(d));
            return true;
        }

        float3 Place(int traversable, Path path, Path before, float d)
        {
            float3 p = path != null ? path.PointAt(d) : m_Network.PathOf(traversable).PointAt(d);
            float2 aside = float2.zero;
            // A turn can count as a little longer than its line: not past the line's end, where the lane takes over.
            // At the node itself PointAt has the second lane's place, but for a turn that starts there the first one's.
            if (path != null && path.Over > 0f) aside = path.AsideAt(math.min(d, path.Along[path.Along.Length - 1]), d >= path.Node && d > 0f);
            else if (before != null) aside = before.AsideAt(before.Along[before.Along.Length - 1] + d, true);
            p.xz += aside;
            return p;
        }

        /// <summary>The painted line of a lane or turn, to draw a line or a band along it; the built one where that is where it is.</summary>
        public Polyline LineOf(int traversable)
        {
            Path path = PathOn(traversable);
            if (path == null) return m_Network.PathOf(traversable);
            var points = new float3[path.At.Length];
            float end = path.Along[path.Along.Length - 1];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = path.At[i];
                if (path.Over > 0f && i > path.Last) points[i].xz += path.Apart * Ease((path.Along[i] - path.Node) / math.max(0.01f, end - path.Node));
            }

            return new Polyline(points);
        }

        /// <summary>1 at 0, falling smoothly to 0 at 1.</summary>
        static float Ease(float x)
        {
            x = math.saturate(x);
            return 1f - x * x * (3f - 2f * x);
        }

        Path PathOn(int traversable)
        {
            if ((uint)traversable >= (uint)m_Known.Length) return null;
            if (m_Known[traversable]) return m_Paths[traversable];
            m_Known[traversable] = true;
            return m_Paths[traversable] = m_Network.IsTurnTraversable(traversable) ? OfTurn(traversable) : OfLane(traversable);
        }

        bool Painted(int lane, out Strip strip)
        {
            strip = default;
            return m_StripOf(lane, out strip) && strip.Ribbons.Ribbons[strip.Piece] != null;
        }

        Path OfLane(int lane)
        {
            if (!Painted(lane, out Strip strip)) return null;
            Polyline built = m_Network.PathOf(lane);
            int n = built.PointCount;
            var path = new Path { Along = new float[n], At = new float3[n] };
            for (int i = 0; i < n; i++)
            {
                if (i > 0) path.Along[i] = path.Along[i - 1] + math.distance(built[i - 1], built[i]);
                float2 at = strip.Ribbons.Driven(strip.Piece, strip.Index, math.lerp(strip.From, strip.To, i / (float)(n - 1)));
                path.At[i] = new float3(at.x, built[i].y, at.y);
            }

            return path;
        }

        Path OfTurn(int traversable)
        {
            Turn turn = m_Network.Turns[traversable - m_Network.Lanes.Count];
            bool a = Painted(turn.FromLane, out Strip from), b = Painted(turn.ToLane, out Strip to);
            if (!a && !b) return null;
            Polyline built = turn.Path;
            float length = built.Length;
            if (a && b && !m_Network.Lanes[turn.FromLane].IsWalkway && !m_Network.Lanes[turn.ToLane].IsWalkway)
            {
                float endA = from.To > from.From ? 1f : 0f, startB = to.To > to.From ? 0f : 1f;
                int node = endA > 0.5f ? from.Ribbons.Pieces[from.Piece].End : from.Ribbons.Pieces[from.Piece].Start;
                int same = startB > 0.5f ? to.Ribbons.Pieces[to.Piece].End : to.Ribbons.Pieces[to.Piece].Start;
                // The two pieces may have been laid at different times, each with its own numbers.
                if (from.Ribbons.Open[node] && math.distancesq(from.Ribbons.Nodes[node].Position, to.Ribbons.Nodes[same].Position) < 1e-4f)
                {
                    return Through(turn, built, from, endA, to, startB);
                }
            }

            // Its built line, moved at each end as the lane is.
            float2 first = a ? MovedAt(turn.FromLane, built.Start) : float2.zero, last = b ? MovedAt(turn.ToLane, built.End) : float2.zero;
            if (math.lengthsq(first) < 1e-6f && math.lengthsq(last) < 1e-6f) return null;
            int n = built.PointCount;
            var path = new Path { Along = new float[n], At = new float3[n] };
            for (int i = 0; i < n; i++)
            {
                if (i > 0) path.Along[i] = path.Along[i - 1] + math.distance(built[i - 1], built[i]);
                path.At[i] = built[i];
                path.At[i].xz += math.lerp(last, first, Ease(path.Along[i] / math.max(0.01f, length)));
            }

            return path;
        }

        /// <summary>How far a lane's painted end is from its built one, at the end nearer to a place.</summary>
        float2 MovedAt(int lane, float3 at)
        {
            Path path = PathOn(lane);
            Polyline built = m_Network.PathOf(lane);
            return math.distancesq(built.Start.xz, at.xz) < math.distancesq(built.End.xz, at.xz) ? path.At[0].xz - built.Start.xz : path.At[path.At.Length - 1].xz - built.End.xz;
        }

        /// <summary>A turn through a node with no plate: up to it on the one lane, on from it on the other.</summary>
        Path Through(Turn turn, Polyline built, in Strip from, float endA, in Strip to, float startB)
        {
            float before = math.abs(endA - from.To) * from.Ribbons.Pieces[from.Piece].Length, after = math.abs(to.From - startB) * to.Ribbons.Pieces[to.Piece].Length;
            float whole = math.max(0.01f, before + after), length = built.Length;
            int na = math.max(1, (int)math.ceil(before)), nb = math.max(1, (int)math.ceil(after));
            // The node is there twice: as the one lane's end and as the other's start.
            var path = new Path { Along = new float[na + nb + 2], At = new float3[na + nb + 2], Node = length * before / whole, Last = na };
            for (int i = 0; i <= na + nb + 1; i++)
            {
                bool first = i <= na;
                float share = first ? i / (float)na : (i - na - 1) / (float)nb;
                path.Along[i] = length * (first ? before * share : before + after * share) / whole;
                float2 at = first ? from.Ribbons.Driven(from.Piece, from.Index, math.lerp(from.To, endA, share)) : to.Ribbons.Driven(to.Piece, to.Index, math.lerp(startB, to.From, share));
                path.At[i] = new float3(at.x, built.PointAt(path.Along[i]).y, at.y);
            }

            path.Apart = path.At[na].xz - path.At[na + 1].xz;
            float apart = math.length(path.Apart);
            if (apart < 0.01f) return path;
            float wanted = math.clamp(apart * JoinRatio, JoinLeast, JoinMost);
            path.Over = math.max(0.1f, math.min(wanted, length - path.Node + 0.9f * m_Network.LengthOf(turn.ToLane)));
            path.Early = math.min(path.Node, math.max(0f, wanted - path.Over));
            return path;
        }
    }
}
