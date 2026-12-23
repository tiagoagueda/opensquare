using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TrafficLane = OpenSquare.Core.Traffic.Lane;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;
using TrafficTurn = OpenSquare.Core.Traffic.Turn;
using TrafficTurnKind = OpenSquare.Core.Traffic.TurnKind;
using TravelMode = OpenSquare.Core.Traffic.TravelMode;
using VehicleClasses = OpenSquare.Core.Traffic.VehicleClasses;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>
    /// Follows lanes away from a junction, for the junction pass's routes (#1188): upstream from an arm's
    /// lane coming in, or downstream from one going out, keeping straight on where it can, until it has
    /// gone far enough, runs out of lanes or comes back to a lane it has seen.
    /// </summary>
    public static class LaneWalk
    {
        /// <summary>
        /// Walks from <paramref name="start"/>: <paramref name="next"/> gives the lane after (or, upstream, before)
        /// one, -1 for none. Stops once the lanes walked add up to <paramref name="metres"/> or more, after at most
        /// <paramref name="maxLanes"/> lanes. <paramref name="path"/> gets the lanes from the start on; returns the metres walked.
        /// </summary>
        public static float Walk(int start, float metres, Func<int, float> length, Func<int, int> next, int maxLanes, List<int> path) =>
            Walk(start, metres, length, next, maxLanes, path, out _);

        /// <summary>
        /// The lane a car goes on to from <paramref name="lane"/> or, <paramref name="upstream"/>, comes from: through a turn a
        /// car may take that is not at intersection <paramref name="notAt"/> (the junction walked away from), straight on first;
        /// a turn pocket counts as the lane it opens from. -1 for none. A turn or a lane closed to cars
        /// (<see cref="TrafficTurn.ClosedTo"/>, <see cref="TrafficLane.ClosedTo"/>: a bus-only link) is not a car's way on
        /// (#1238): the walk went straight on into a bus link at a fork, and the pathfinder, which keeps cars off it, found no
        /// route to where the walk ended (<c>junction-route-none</c>).
        /// </summary>
        public static int NextCarLane(TrafficNetwork traffic, int lane, int notAt, bool upstream)
        {
            TrafficLane from = traffic.Lanes[lane];
            IReadOnlyList<int> attached = upstream ? from.TurnsAtStart : from.TurnsAtEnd;
            int best = -1;
            bool bestStraight = false;
            for (int i = 0; i < attached.Count; i++)
            {
                TrafficTurn turn = traffic.Turns[attached[i]];
                if (turn.Intersection == notAt || turn.IsWalking || !traffic.Allows(turn, TravelMode.Car, VehicleClasses.None)) continue;
                if (upstream ? turn.ToLane != lane : turn.FromLane != lane) continue;
                int other = upstream ? turn.FromLane : turn.ToLane;
                if (other == lane || (traffic.Lanes[other].ClosedTo & VehicleClasses.Car) != 0) continue;
                int parent = traffic.Lanes[other].PocketOf;
                if (parent >= 0) other = parent;
                bool straight = turn.Kind == TrafficTurnKind.Straight;
                if (best < 0 || (straight && !bestStraight))
                {
                    best = other;
                    bestStraight = straight;
                }
            }

            return best;
        }

        /// <summary>
        /// As <see cref="Walk(int, float, Func{int, float}, Func{int, int}, int, List{int})"/>, saying why it stopped
        /// (#1240): far enough, or short of the distance at a dead end, a loop or the most lanes it may walk.
        /// </summary>
        public static float Walk(int start, float metres, Func<int, float> length, Func<int, int> next, int maxLanes, List<int> path, out WalkStop stop)
        {
            path.Clear();
            stop = WalkStop.DeadEnd;
            if (start < 0) return 0f;
            var seen = new HashSet<int>();
            int lane = start;
            float walked = 0f;
            while (true)
            {
                if (lane < 0)
                {
                    stop = WalkStop.DeadEnd;
                    break;
                }

                if (path.Count >= maxLanes)
                {
                    stop = WalkStop.MaxLanes;
                    break;
                }

                if (!seen.Add(lane))
                {
                    stop = WalkStop.Loop;
                    break;
                }

                path.Add(lane);
                walked += Math.Max(0f, length(lane));
                if (walked >= metres)
                {
                    stop = WalkStop.Far;
                    break;
                }

                lane = next(lane);
            }

            return walked;
        }

        /// <summary>The words for why a walk stopped short, for a finding's detail.</summary>
        public static string Why(WalkStop stop) => stop switch
        {
            WalkStop.DeadEnd => "no lane on (a dead end or a cut)",
            WalkStop.Loop => "it came back to a lane it had walked",
            WalkStop.MaxLanes => "too many short lanes",
            _ => "far enough",
        };

        /// <summary>
        /// Where on the last lane of an upstream walk a route starts so it is <paramref name="metres"/> from the
        /// junction: metres along that lane from its start (0 when the walk fell short).
        /// </summary>
        public static float StartAlong(float walked, float lastLength, float metres) =>
            walked <= metres ? 0f : Math.Min(lastLength, walked - metres);

        /// <summary>Where on the last lane of a downstream walk a route ends: metres along it from its start.</summary>
        public static float EndAlong(float walked, float lastLength, float metres) =>
            walked <= metres ? lastLength : Math.Max(0f, lastLength - (walked - metres));
    }

    /// <summary>Why a <see cref="LaneWalk"/> stopped.</summary>
    public enum WalkStop
    {
        /// <summary>It went as far as it was asked.</summary>
        Far,

        /// <summary>No lane on: a dead end, or the arm is cut.</summary>
        DeadEnd,

        /// <summary>It came back to a lane it had walked.</summary>
        Loop,

        /// <summary>It walked the most lanes it may.</summary>
        MaxLanes,
    }

    /// <summary>What the junction pass makes of the routes the game's pathfinder finds (#1188).</summary>
    public static class JunctionRoutes
    {
        public const string None = "junction-route-none";
        public const string Detour = "junction-route-detour";
        public const string Loops = "junction-route-loops";
        public const string SampleNone = "junction-sample-no-route";
        public const string SampleDetour = "junction-sample-detour";
        public const string WalkShort = "junction-walk-short";

        /// <summary>A route longer than this many times the way it should take is a detour.</summary>
        public const double DetourFactor = 3.0;

        /// <summary>Exits and entries nearer each other than this, metres, are not judged for detours: a short way across is long by any road.</summary>
        public const double SampleMinStraight = 500.0;

        /// <summary>
        /// The verdict on a route from one arm of a junction to another: none found, through the junction more than once
        /// (it leaves and comes back), or over <see cref="DetourFactor"/> times the along-the-arms distance. Null when fine.
        /// </summary>
        public static string Judge(bool found, double routeMetres, double alongArms, int timesThrough)
        {
            if (!found) return None;
            if (timesThrough >= 2) return Loops;
            if (alongArms > 0 && routeMetres > DetourFactor * alongArms) return Detour;
            return null;
        }

        /// <summary>
        /// The verdict on a route between two motorway exits or entries: none where OpenStreetMap's own roads join
        /// them (none where OSM has none either is how the map is), or over <see cref="DetourFactor"/> times the
        /// straight line. Null when fine.
        /// </summary>
        public static string JudgeSample(bool found, double routeMetres, double straight, bool osmConnects)
        {
            if (!found) return osmConnects ? SampleNone : null;
            if (straight >= SampleMinStraight && routeMetres > DetourFactor * straight) return SampleDetour;
            return null;
        }

        /// <summary><paramref name="count"/> of <paramref name="total"/> items, spread evenly, in order; all of them when there are no more.</summary>
        public static List<int> Spread(int total, int count)
        {
            var picked = new List<int>();
            if (total <= 0 || count <= 0) return picked;
            if (count >= total)
            {
                for (int i = 0; i < total; i++) picked.Add(i);
                return picked;
            }

            for (int i = 0; i < count; i++) picked.Add((int)((long)i * total / count));
            return picked;
        }

        /// <summary>
        /// Every ordered pair of <paramref name="n"/> points (a to b, a not b), in an order that spreads over all of
        /// them, so a run cut short by its time limit has still tried pairs from every point. The same every run.
        /// </summary>
        public static IEnumerable<(int from, int to)> PairOrder(int n)
        {
            if (n < 2) yield break;
            long total = (long)n * (n - 1);
            long step = Stride(total);
            long k = 0;
            for (long i = 0; i < total; i++)
            {
                long from = k / (n - 1), rest = k % (n - 1);
                yield return ((int)from, (int)(rest >= from ? rest + 1 : rest));
                k = (k + step) % total;
            }
        }

        /// <summary>A step about 0.618 of the way round that shares no factor with <paramref name="total"/>: every pair once.</summary>
        static long Stride(long total)
        {
            if (total <= 2) return 1;
            long step = Math.Max(1, (long)(total * 0.6180339887));
            while (Gcd(step, total) != 1) step++;
            return step;
        }

        static long Gcd(long a, long b)
        {
            while (b != 0) (a, b) = (b, a % b);
            return a;
        }
    }

    /// <summary>Where the junction pass's camera stands (#1188): framed to the junction and 60 m round it.</summary>
    public static class JunctionFraming
    {
        /// <summary>The margin round a junction's extent in its pictures, metres.</summary>
        public const float Margin = 60f;

        /// <summary>
        /// How far above a junction a camera looking straight down stands so a circle of <paramref name="radius"/> metres
        /// fills the picture's height (the narrower side, landscape), at a vertical field of view of <paramref name="fovDegrees"/>.
        /// </summary>
        public static float DistanceFor(float radius, float fovDegrees)
        {
            double half = Math.Max(1.0, Math.Min(170.0, fovDegrees)) * 0.5 * Math.PI / 180.0;
            return (float)(Math.Max(1f, radius) / Math.Tan(half));
        }

        /// <summary>The yaw (degrees, Unity's: 0 looks along +z) of a camera standing out along the arm (x, z, away from the node) and looking back at it.</summary>
        public static float YawLookingBack(float x, float z) => (float)(Math.Atan2(-x, -z) * 180.0 / Math.PI);

        /// <summary>The picture's file name, without the view: <c>0001-1234_-567</c>.</summary>
        public static string Name(int index, float x, float z) =>
            string.Format(CultureInfo.InvariantCulture, "{0:0000}-{1:0}_{2:0}", index, x, z);

        /// <summary>Reads <c>WxH</c> (each 64 to 8192); false for anything else. <c>0</c> or <c>0x0</c> asks for no pictures.</summary>
        public static bool TryParseSize(string text, out int width, out int height)
        {
            width = height = 0;
            if (string.IsNullOrEmpty(text)) return false;
            text = text.Trim();
            if (text == "0" || text == "0x0") return true;
            int x = text.IndexOfAny(new[] { 'x', 'X' });
            if (x <= 0) return false;
            if (!int.TryParse(text.Substring(0, x), NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) ||
                !int.TryParse(text.Substring(x + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int h)) return false;
            if (w < 64 || h < 64 || w > 8192 || h > 8192) return false;
            width = w;
            height = h;
            return true;
        }
    }

    /// <summary>The junction pass's own table, junctions.tsv: one junction a line (#1188).</summary>
    public static class JunctionTsv
    {
        public const string Header = "index\tnode\tx\ty\tz\tarms\tarm_roads\tstructure\tcoverage\troutes\tfindings";

        /// <summary>One arm, for the arm_roads column: <c>preset/class/lanes in+out/oneway</c>.</summary>
        public static string Arm(string preset, string roadClass, int lanesIn, int lanesOut) =>
            string.Format(CultureInfo.InvariantCulture, "{0}/{1}/{2}+{3}/{4}", preset, roadClass, lanesIn, lanesOut,
                lanesIn == 0 || lanesOut == 0 ? "oneway" : "twoway");

        /// <summary>The route checks: pairs tried, found, none, detours, loops; <c>-</c> when none were tried.</summary>
        public static string Routes(int tried, int found, int none, int detours, int loops) =>
            tried == 0 ? "-" : string.Format(CultureInfo.InvariantCulture, "{0} tried, {1} found, {2} none, {3} detour, {4} loop", tried, found, none, detours, loops);

        public static string Line(int index, int node, float x, float y, float z, IReadOnlyList<string> arms, string structure, string coverage, string routes,
            IReadOnlyCollection<string> findings)
        {
            var kinds = new SortedSet<string>(findings ?? Array.Empty<string>(), StringComparer.Ordinal);
            var text = new StringBuilder();
            text.Append(index.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(node.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(x.ToString("0.0", CultureInfo.InvariantCulture)).Append('\t')
                .Append(y.ToString("0.0", CultureInfo.InvariantCulture)).Append('\t')
                .Append(z.ToString("0.0", CultureInfo.InvariantCulture)).Append('\t')
                .Append(arms.Count.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(AuditTsv.Clean(string.Join(" | ", arms))).Append('\t')
                .Append(AuditTsv.Clean(structure)).Append('\t')
                .Append(AuditTsv.Clean(coverage)).Append('\t')
                .Append(AuditTsv.Clean(routes)).Append('\t')
                .Append(kinds.Count == 0 ? "-" : AuditTsv.Clean(string.Join(";", kinds)));
            return text.ToString();
        }
    }
}
