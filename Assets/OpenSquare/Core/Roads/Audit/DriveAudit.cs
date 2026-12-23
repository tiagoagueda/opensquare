using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>How a car of the audit's drive pass (#1240) ended, or where it was when the time ran out.</summary>
    public enum DriveOutcome
    {
        /// <summary>The pathfinder found no route between the two lanes: the car never left.</summary>
        NoRoute,

        /// <summary>It reached its destination.</summary>
        Arrived,

        /// <summary>Still on the road at the end, and not moving for at least the stuck time.</summary>
        Stuck,

        /// <summary>Taken off the network by the traffic (see <see cref="DriveCar.Reason"/>).</summary>
        Removed,

        /// <summary>Still on the road at the end, moving.</summary>
        Moving,

        /// <summary>Its departure time did not come before the end.</summary>
        NotLeft,
    }

    /// <summary>One origin, destination and departure the drive pass puts a car on.</summary>
    public readonly struct DrivePair
    {
        public readonly int Origin, Destination;

        /// <summary>Ticks after the pass begins that the car leaves.</summary>
        public readonly int DepartTicks;

        /// <summary>The rank in breaks.tsv of the break the route pass found on this pair's route; 0 when it has none (#1240).</summary>
        public readonly int BreakRank;

        public DrivePair(int origin, int destination, int departTicks, int breakRank = 0)
        {
            Origin = origin;
            Destination = destination;
            DepartTicks = departTicks;
            BreakRank = breakRank;
        }
    }

    /// <summary>What the drive pass learned of one car; one line of drive.tsv.</summary>
    public sealed class DriveCar
    {
        public int Index;
        public int OriginLane, DestinationLane;

        /// <summary>Rank in breaks.tsv of the break the route pass named for this pair; 0 for none.</summary>
        public int BreakRank;

        public float OriginX, OriginZ, DestinationX, DestinationZ;
        public bool RouteFound;
        public DriveOutcome Outcome;

        /// <summary>For a removed car, why: the counter of the traffic that rose (<see cref="DriveReasons"/>).</summary>
        public string Reason = string.Empty;

        /// <summary>Seconds after the pass began that it left (as asked).</summary>
        public double DepartSeconds;

        /// <summary>Game seconds from setting off to arriving; 0 unless it arrived.</summary>
        public double Seconds;

        /// <summary>The pathfinder's estimate for the route as first found, in seconds: free-flow, before any queue.</summary>
        public double FreeFlowSeconds;

        public double RouteMetres;

        /// <summary>
        /// For a car still on the road at the end: where it is, how far along which lane or turn (a turn's lane is the one it goes
        /// to), and that road segment's number as audit.tsv and segments.tsv have it (-1 for none).
        /// </summary>
        public bool OnRoad, OnTurn;
        public float LastX, LastY, LastZ;
        public int LastLane = -1, LastSegment = -1;

        /// <summary>The longest time it stood still on the road, in game seconds.</summary>
        public double StillSeconds;

        /// <summary>Time taken over the free-flow time; 0 unless it arrived and the estimate is known.</summary>
        public double DelayRatio => Outcome == DriveOutcome.Arrived && FreeFlowSeconds > 0 ? Seconds / FreeFlowSeconds : 0;
    }

    /// <summary>
    /// One exit-to-entry route the route pass asked for (#1240): the lanes it started and ended on, whether the game found
    /// it, whether OSM joins the two places, and, for one the lanes do not join, the break it was cut at.
    /// </summary>
    public sealed class DriveRouteSample
    {
        public int FromLane, ToLane;
        public bool Found;

        /// <summary>OSM has a way between the two places (true for every route the game found).</summary>
        public bool OsmJoins;

        /// <summary>Where the route breaks, once the route pass named it; its <see cref="RouteBreak.Rank"/> is set when breaks.tsv is written.</summary>
        public RouteBreak Break;
    }

    /// <summary>The pairs of lanes the drive pass sends cars between, drawn from a seed so the same game gives the same pairs.</summary>
    public static class DrivePairs
    {
        /// <summary>
        /// <paramref name="count"/> pairs of an origin from <paramref name="origins"/> and a different destination from
        /// <paramref name="destinations"/> (lane ids, in the lists' order), each leaving within <paramref name="spreadTicks"/>.
        /// Fewer when the lists cannot make a pair (an empty list, or one lane only).
        /// </summary>
        public static List<DrivePair> Sample(IReadOnlyList<int> origins, IReadOnlyList<int> destinations, int count, uint seed, int spreadTicks)
        {
            var pairs = new List<DrivePair>();
            if (origins == null || destinations == null || origins.Count == 0 || destinations.Count == 0 || count <= 0) return pairs;
            ulong state = seed ^ 0x9E3779B97F4A7C15UL;
            int guard = count * 20 + 20;
            while (pairs.Count < count && guard-- > 0)
            {
                int from = origins[(int)(Next(ref state) % (ulong)origins.Count)];
                int to = destinations[(int)(Next(ref state) % (ulong)destinations.Count)];
                int depart = spreadTicks > 0 ? (int)(Next(ref state) % (ulong)spreadTicks) : 0;
                if (from == to) continue;
                pairs.Add(new DrivePair(from, to, depart));
            }

            return pairs;
        }

        /// <summary>
        /// <paramref name="count"/> pairs drawn from the routes the audit sampled and found OSM joins (#1240), without
        /// repeating one until all have been used, then from a fresh shuffle; each leaving within <paramref name="spreadTicks"/>.
        /// A pair the game cannot route stays (that is a finding), with its break's rank. Fewer when no sample qualifies.
        /// The same samples and seed give the same pairs.
        /// </summary>
        public static List<DrivePair> FromRoutes(IReadOnlyList<DriveRouteSample> samples, int count, uint seed, int spreadTicks)
        {
            var pairs = new List<DrivePair>();
            var pool = new List<DriveRouteSample>();
            if (samples != null)
            {
                foreach (DriveRouteSample s in samples)
                {
                    if (s != null && s.OsmJoins && s.FromLane != s.ToLane) pool.Add(s);
                }
            }

            if (pool.Count == 0 || count <= 0) return pairs;
            ulong state = seed ^ 0x9E3779B97F4A7C15UL;
            var order = new int[pool.Count];
            int at = order.Length;
            while (pairs.Count < count)
            {
                if (at >= order.Length)
                {
                    for (int i = 0; i < order.Length; i++) order[i] = i;
                    for (int i = order.Length - 1; i > 0; i--)
                    {
                        int j = (int)(Next(ref state) % (ulong)(i + 1));
                        (order[i], order[j]) = (order[j], order[i]);
                    }

                    at = 0;
                }

                DriveRouteSample sample = pool[order[at++]];
                int depart = spreadTicks > 0 ? (int)(Next(ref state) % (ulong)spreadTicks) : 0;
                pairs.Add(new DrivePair(sample.FromLane, sample.ToLane, depart, sample.Break != null ? sample.Break.Rank : 0));
            }

            return pairs;
        }

        /// <summary>SplitMix64: a small generator that gives the same numbers on every machine.</summary>
        static ulong Next(ref ulong state)
        {
            ulong z = state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>What the drive pass does on a frame (<see cref="DrivePace"/>).</summary>
    public enum DriveStep
    {
        /// <summary>Nothing: too few ticks have run since it last looked at the cars.</summary>
        Wait,

        /// <summary>It looks at the cars.</summary>
        Look,

        /// <summary>It looks at the cars one last time and ends: the game time asked has run, or the real time allowed.</summary>
        End,
    }

    /// <summary>
    /// When the drive pass looks at its cars, when it ends and when it writes a line to the log. The real time allowed
    /// is asked before the ticks, on every frame: a simulation that stalls runs no ticks, and a limit asked only when
    /// enough ticks had run never ended the pass (#1238: over two hours on a 78 km map, the PC swapping).
    /// </summary>
    public sealed class DrivePace
    {
        readonly ulong m_LimitTicks, m_LookTicks;
        readonly double m_RealMinutes, m_ReportMinutes;
        ulong m_LastLook;
        double m_LastReport;

        /// <summary>Whether the pass ended for the real time allowed, with game time still to run.</summary>
        public bool OutOfRealTime { get; private set; }

        /// <param name="limitTicks">The game time to drive, in ticks.</param>
        /// <param name="lookTicks">The cars are looked at this often, in ticks.</param>
        /// <param name="realMinutes">The pass ends after this many minutes of real time, whatever the ticks reached.</param>
        /// <param name="reportMinutes">A line goes to the log this often, in minutes of real time.</param>
        public DrivePace(ulong limitTicks, int lookTicks, double realMinutes, double reportMinutes)
        {
            m_LimitTicks = limitTicks;
            m_LookTicks = (ulong)Math.Max(1, lookTicks);
            m_RealMinutes = realMinutes;
            m_ReportMinutes = reportMinutes;
        }

        /// <summary>What to do on this frame, the ticks run since the start and the minutes of real time given.</summary>
        public DriveStep Next(ulong ticksRun, double realMinutes)
        {
            if (ticksRun >= m_LimitTicks) return DriveStep.End;
            if (realMinutes > m_RealMinutes)
            {
                OutOfRealTime = true;
                return DriveStep.End;
            }

            if (ticksRun < m_LastLook + m_LookTicks) return DriveStep.Wait;
            m_LastLook = ticksRun;
            return DriveStep.Look;
        }

        /// <summary>Whether a line is due in the log: once every so many minutes of real time, ticks or none.</summary>
        public bool ReportDue(double realMinutes)
        {
            if (realMinutes < m_LastReport + m_ReportMinutes) return false;
            m_LastReport = realMinutes;
            return true;
        }
    }

    /// <summary>
    /// Tells which cars stand still: one that has not moved (the same step of its route, less than half a metre
    /// along it) for at least the threshold, in game seconds. Tracks each car's longest standstill too.
    /// </summary>
    public sealed class DriveStuckWatch
    {
        /// <summary>Metres a car must move along its step to count as moving.</summary>
        public const double MovedMetres = 0.5;

        readonly Dictionary<int, (int key, double metres, double since, double longest)> m_Cars = new Dictionary<int, (int, double, double, double)>();

        public double ThresholdSeconds { get; }

        public DriveStuckWatch(double thresholdSeconds)
        {
            ThresholdSeconds = thresholdSeconds;
        }

        /// <summary>
        /// A car seen at <paramref name="now"/> (game seconds): <paramref name="key"/> names its place on the route
        /// (its step, and which route it has: a new key is movement), <paramref name="metres"/> how far along the step.
        /// </summary>
        public void Update(int car, int key, double metres, double now)
        {
            if (!m_Cars.TryGetValue(car, out var seen))
            {
                m_Cars[car] = (key, metres, now, 0);
                return;
            }

            if (key != seen.key || Math.Abs(metres - seen.metres) >= MovedMetres)
            {
                m_Cars[car] = (key, metres, now, seen.longest);
                return;
            }

            m_Cars[car] = (seen.key, seen.metres, seen.since, Math.Max(seen.longest, now - seen.since));
        }

        /// <summary>How long it has stood still as of its last <see cref="Update"/>, seconds.</summary>
        public double StillFor(int car) => m_Cars.TryGetValue(car, out var seen) ? Math.Max(seen.longest, 0) : 0;

        /// <summary>How long it has stood still up to <paramref name="now"/>; the current standstill, not the longest.</summary>
        public double StillSince(int car, double now) => m_Cars.TryGetValue(car, out var seen) ? now - seen.since : 0;

        /// <summary>Not moving for the threshold or more up to <paramref name="now"/>.</summary>
        public bool IsStuck(int car, double now) => StillSince(car, now) >= ThresholdSeconds;
    }

    /// <summary>Why the traffic took cars off, from how far each of its removal counters rose.</summary>
    public static class DriveReasons
    {
        public const string Stuck = "traffic-stuck-removal";
        public const string Gridlock = "gridlock-removal";
        public const string RoadEdit = "road-edit-removal";
        public const string Flood = "flood-removal";
        public const string Unknown = "unknown";

        /// <summary>
        /// A reason for each of <paramref name="removed"/> cars: the counters' rises in a fixed order, then
        /// <see cref="Unknown"/> for any left over. Which car got which is a guess when counters of two kinds rose at once; the counts are right.
        /// </summary>
        public static List<string> Assign(int removed, int stuckRise, int gridlockRise, int editRise, int floodRise)
        {
            var reasons = new List<string>(Math.Max(0, removed));
            Add(reasons, removed, stuckRise, Stuck);
            Add(reasons, removed, gridlockRise, Gridlock);
            Add(reasons, removed, editRise, RoadEdit);
            Add(reasons, removed, floodRise, Flood);
            while (reasons.Count < removed) reasons.Add(Unknown);
            return reasons;
        }

        static void Add(List<string> reasons, int removed, int rise, string reason)
        {
            for (int i = 0; i < rise && reasons.Count < removed; i++) reasons.Add(reason);
        }
    }

    /// <summary>drive.tsv: one row a car.</summary>
    public static class DriveTsv
    {
        public const string Header = "car\torigin_lane\torigin_x\torigin_z\tdestination_lane\tdestination_x\tdestination_z\troute\toutcome\treason\tdepart_s\tseconds\tfree_flow_s\tdelay_ratio\troute_m\tstill_s\tbreak\tlast_x\tlast_y\tlast_z\tlast_on\tlast_lane\tlast_segment";

        public static string OutcomeName(DriveOutcome outcome) => outcome switch
        {
            DriveOutcome.NoRoute => "no-route",
            DriveOutcome.Arrived => "arrived",
            DriveOutcome.Stuck => "stuck",
            DriveOutcome.Removed => "removed",
            DriveOutcome.Moving => "moving",
            _ => "not-left",
        };

        public static string Line(DriveCar car)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            bool arrived = car.Outcome == DriveOutcome.Arrived;
            var text = new StringBuilder();
            text.Append(car.Index.ToString(c)).Append('\t')
                .Append(car.OriginLane.ToString(c)).Append('\t')
                .Append(car.OriginX.ToString("0.0", c)).Append('\t')
                .Append(car.OriginZ.ToString("0.0", c)).Append('\t')
                .Append(car.DestinationLane.ToString(c)).Append('\t')
                .Append(car.DestinationX.ToString("0.0", c)).Append('\t')
                .Append(car.DestinationZ.ToString("0.0", c)).Append('\t')
                .Append(car.RouteFound ? "found" : "none").Append('\t')
                .Append(OutcomeName(car.Outcome)).Append('\t')
                .Append(string.IsNullOrEmpty(car.Reason) ? "-" : AuditTsv.Clean(car.Reason)).Append('\t')
                .Append(car.DepartSeconds.ToString("0.0", c)).Append('\t')
                .Append(arrived ? car.Seconds.ToString("0.0", c) : "-").Append('\t')
                .Append(car.RouteFound ? car.FreeFlowSeconds.ToString("0.0", c) : "-").Append('\t')
                .Append(arrived && car.FreeFlowSeconds > 0 ? car.DelayRatio.ToString("0.00", c) : "-").Append('\t')
                .Append(car.RouteFound ? car.RouteMetres.ToString("0", c) : "-").Append('\t')
                .Append(car.StillSeconds.ToString("0", c)).Append('\t')
                .Append(car.BreakRank > 0 ? car.BreakRank.ToString(c) : "-").Append('\t')
                .Append(car.OnRoad ? car.LastX.ToString("0.0", c) : "-").Append('\t')
                .Append(car.OnRoad ? car.LastY.ToString("0.0", c) : "-").Append('\t')
                .Append(car.OnRoad ? car.LastZ.ToString("0.0", c) : "-").Append('\t')
                .Append(car.OnRoad ? car.OnTurn ? "turn" : "lane" : "-").Append('\t')
                .Append(car.OnRoad && car.LastLane >= 0 ? car.LastLane.ToString(c) : "-").Append('\t')
                .Append(car.OnRoad && car.LastSegment >= 0 ? car.LastSegment.ToString(c) : "-");
            return text.ToString();
        }
    }

    /// <summary>The drive pass's lines of summary.txt.</summary>
    public static class DriveSummary
    {
        /// <summary>The value at fraction <paramref name="p"/> (0 to 1) of an ascending list, between neighbours; 0 for an empty list.</summary>
        public static double Percentile(IReadOnlyList<double> sorted, double p)
        {
            if (sorted == null || sorted.Count == 0) return 0;
            double at = Math.Min(1, Math.Max(0, p)) * (sorted.Count - 1);
            int low = (int)Math.Floor(at);
            int high = Math.Min(sorted.Count - 1, low + 1);
            return sorted[low] + (sorted[high] - sorted[low]) * (at - low);
        }

        /// <summary>The lines, plain English, for developers.</summary>
        public static List<string> Lines(IReadOnlyList<DriveCar> cars, double gameSeconds, double stuckSeconds)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            int asked = cars.Count;
            int[] counts = new int[6];
            var delays = new List<double>();
            var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int found = 0;
            foreach (DriveCar car in cars)
            {
                counts[(int)car.Outcome]++;
                if (car.RouteFound) found++;
                if (car.Outcome == DriveOutcome.Arrived && car.FreeFlowSeconds > 0) delays.Add(car.DelayRatio);
                if (car.Outcome == DriveOutcome.Removed)
                {
                    string reason = string.IsNullOrEmpty(car.Reason) ? DriveReasons.Unknown : car.Reason;
                    reasons[reason] = reasons.TryGetValue(reason, out int n) ? n + 1 : 1;
                }
            }

            delays.Sort();
            int arrived = counts[(int)DriveOutcome.Arrived];
            var lines = new List<string>
            {
                string.Format(c, "Drive pass (#1240): {0} cars on sampled pairs of lanes, {1} with a route, driven {2:0} game seconds ({3:0.0} min)",
                    asked, found, gameSeconds, gameSeconds / 60.0),
                string.Format(c, "  arrivals: {0:0.0} % ({1} of {2}); of the cars with a route: {3:0.0} % ({1} of {4})",
                    asked == 0 ? 0.0 : 100.0 * arrived / asked, arrived, asked, found == 0 ? 0.0 : 100.0 * arrived / found, found),
                string.Format(c, "  stuck: {0} (still on the road at the end, not moving for {1:0} s or more)", counts[(int)DriveOutcome.Stuck], stuckSeconds),
            };

            var removed = new StringBuilder();
            foreach (KeyValuePair<string, int> reason in reasons)
            {
                removed.Append(removed.Length == 0 ? " (" : ", ").Append(reason.Key).Append(' ').Append(reason.Value.ToString(c));
            }

            if (removed.Length > 0) removed.Append(')');
            lines.Add(string.Format(c, "  removed: {0}{1}", counts[(int)DriveOutcome.Removed], removed));
            lines.Add(string.Format(c, "  no route: {0}; still moving at the end: {1}; not yet left: {2}",
                counts[(int)DriveOutcome.NoRoute], counts[(int)DriveOutcome.Moving], counts[(int)DriveOutcome.NotLeft]));
            lines.Add(delays.Count == 0
                ? "  delay ratio (time taken over the free-flow time): none arrived"
                : string.Format(c, "  delay ratio (time taken over the pathfinder's free-flow time), {0} arrived: median {1:0.00}, 95th percentile {2:0.00}",
                    delays.Count, Percentile(delays, 0.5), Percentile(delays, 0.95)));
            return lines;
        }
    }
}
