using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What a runway is used for (issue #1419, decision AC1): both arrivals and
    /// departures (mixed), or one of them only, as at a pair of parallel runways
    /// in segregated use. Part of the save format (by value, a runway part's
    /// <see cref="AirportPart.Value"/>: 0 mixed, so every older runway is mixed).
    /// </summary>
    public enum RunwayUse : byte
    {
        Mixed = 0,
        Arrivals = 1,
        Departures = 2,
    }

    /// <summary>
    /// How two runways of one airport work together (issue #1419, decision
    /// AC11: ICAO's spacing everywhere), as <see cref="RunwayLayout.Pair"/> finds
    /// it from where they lie and what each is used for. Never saved.
    /// </summary>
    public enum RunwayLink : byte
    {
        /// <summary>Far enough apart to work as two airports: parallels from 1 035 m, or runways that neither cross nor come within that.</summary>
        Independent,

        /// <summary>Parallels, one for arrivals and the other for departures, at least the stagger-adjusted 760 m apart: each works on its own.</summary>
        Segregated,

        /// <summary>Parallels 915 m to 1 035 m apart: arrivals staggered across the two (<see cref="RunwayRules.DependentArrivalGapS"/>), departures independent.</summary>
        Dependent,

        /// <summary>Parallels 760 m to 915 m apart: departures independent, arrivals spaced as on one runway.</summary>
        Departures,

        /// <summary>Parallels closer than 760 m (but at least the visual spacing): as one runway in instrument weather; neither waits for planes on the other.</summary>
        Close,

        /// <summary>Parallels closer than the visual spacing: refused as a layout; flown as one runway.</summary>
        TooClose,

        /// <summary>The centre lines cross (or meet): a plane on one keeps the other, arrivals across them <see cref="RunwayRules.CrossingArrivalGapS"/> apart, departures as on one runway.</summary>
        Crossing,

        /// <summary>Not parallel and not crossing, but within 1 035 m (an open V): arrivals across them spaced as dependent ones.</summary>
        Converging,
    }

    /// <summary>Two runways' relation (<see cref="RunwayLayout.Pair"/>): how they work together, and for parallels their spacing, the stagger of the arrival threshold and the spacing segregated use needs.</summary>
    public readonly struct RunwayPair
    {
        public readonly RunwayLink Link;
        public readonly bool Parallel;

        /// <summary>Parallels: between the centre lines, metres. Others: the nearest the two centre lines come.</summary>
        public readonly double SeparationM;

        /// <summary>Segregated use: how far the arrival runway's threshold stands nearer the arriving planes than the departure runway's, metres (negative: farther); 0 otherwise.</summary>
        public readonly double StaggerM;

        /// <summary>Segregated use: the spacing it needs with that stagger, metres; 0 otherwise.</summary>
        public readonly double SegregatedNeedM;

        public RunwayPair(RunwayLink link, bool parallel, double separationM, double staggerM, double segregatedNeedM)
        {
            Link = link;
            Parallel = parallel;
            SeparationM = separationM;
            StaggerM = staggerM;
            SegregatedNeedM = segregatedNeedM;
        }

        public override string ToString() => $"{Link} {(Parallel ? "parallel" : "")} {SeparationM:0} m";
    }

    /// <summary>
    /// The geometry of several runways (issue #1419; docs/AVIATION.md "Several
    /// runways"): whether two are parallel, cross or converge, how far apart
    /// parallels are and how much their thresholds are staggered, and from that
    /// and their uses how they work together (<see cref="RunwayLink"/>): what the
    /// flights keep apart across them and what a runway adds to the airport's
    /// movements. Works on the flights' runways (<see cref="Runway"/>), so the
    /// airport's checks and capacity and the flights read the same. Plain
    /// arithmetic, the same on every machine.
    /// </summary>
    public static class RunwayLayout
    {
        /// <summary>The angle between two runways' centre lines, degrees from 0 to 90 (a runway is used either way).</summary>
        public static double AngleBetween(in Runway a, in Runway b)
        {
            a.Direction(true, out double ax, out double az);
            b.Direction(true, out double bx, out double bz);
            double cos = Math.Abs(ax * bx + az * bz);
            return Math.Acos(Math.Max(-1, Math.Min(1, cos))) * 180 / Math.PI;
        }

        /// <summary>Whether two runways count as parallel (<see cref="RunwayRules.ParallelWithinDeg"/>).</summary>
        public static bool AreParallel(in Runway a, in Runway b, RunwayRules rules = null) =>
            AngleBetween(a, b) <= (rules ?? AerodromeRules.Current.Runways).ParallelWithinDeg + 1e-9;

        /// <summary>
        /// How runway <paramref name="b"/> works with runway <paramref name="a"/>
        /// while <paramref name="a"/> is used from its end A (<paramref name="aFromA"/>;
        /// <paramref name="b"/> the same way round). Parallels by their spacing
        /// (decision AC11): from <see cref="RunwayRules.IndependentApproachesM"/>
        /// independent; one for arrivals and the other for departures at least the
        /// stagger-adjusted <see cref="RunwayRules.SegregatedM"/> segregated; from
        /// <see cref="RunwayRules.DependentApproachesM"/> dependent; from
        /// <see cref="RunwayRules.IndependentDeparturesM"/> independent departures;
        /// from the visual spacing close; nearer too close. Others: crossing when
        /// their centre lines meet (within half the wider runway), converging when
        /// they come within the independent spacing, else independent.
        /// </summary>
        public static RunwayPair Pair(in Runway a, in Runway b, bool aFromA = true, RunwayRules rules = null)
        {
            RunwayRules r = rules ?? AerodromeRules.Current.Runways;
            if (!AreParallel(a, b, r))
            {
                double near = SegmentDistance(a, b);
                if (near <= Math.Max(a.Width, b.Width) * 0.5 + 1e-6) return new RunwayPair(RunwayLink.Crossing, false, near, 0, 0);
                return new RunwayPair(near < r.IndependentApproachesM ? RunwayLink.Converging : RunwayLink.Independent, false, near, 0, 0);
            }

            // The spacing: b's middle from a's centre line.
            a.Direction(true, out double ux, out double uz);
            FlightPoint am = a.Middle, bm = b.Middle;
            double sep = Math.Abs((bm.X - am.X) * -uz + (bm.Z - am.Z) * ux);
            int code = Math.Min(AerodromeCode.NumberOfLength(a.Length), AerodromeCode.NumberOfLength(b.Length));
            if (sep < r.VisualM(code) - 1e-6) return new RunwayPair(RunwayLink.TooClose, true, sep, 0, 0);
            if (sep >= r.IndependentApproachesM - 1e-6) return new RunwayPair(RunwayLink.Independent, true, sep, 0, 0);

            // Segregated: the arrival threshold's stagger towards the arriving planes, for the way they are used now.
            bool segregated = (a.Use == RunwayUse.Arrivals && b.Use == RunwayUse.Departures) || (a.Use == RunwayUse.Departures && b.Use == RunwayUse.Arrivals);
            if (segregated)
            {
                a.Direction(aFromA, out double dx, out double dz);
                b.Direction(true, out double bx, out double bz);
                bool bFromA = bx * dx + bz * dz >= 0;
                bool aArrives = a.Use == RunwayUse.Arrivals;
                FlightPoint arr = aArrives ? a.Start(aFromA) : b.Start(bFromA), dep = aArrives ? b.Start(bFromA) : a.Start(aFromA);
                double stagger = (dep.X - arr.X) * dx + (dep.Z - arr.Z) * dz;
                double need = r.SegregatedM(stagger);
                if (sep >= need - 1e-6) return new RunwayPair(RunwayLink.Segregated, true, sep, stagger, need);
            }

            RunwayLink link = sep >= r.DependentApproachesM - 1e-6 ? RunwayLink.Dependent
                : sep >= r.IndependentDeparturesM - 1e-6 ? RunwayLink.Departures
                : RunwayLink.Close;
            return new RunwayPair(link, true, sep, 0, 0);
        }

        /// <summary>
        /// The least time between an arrival on one runway and one on the other,
        /// seconds: -1 for none (independent, segregated), 0 for as on one
        /// runway (the wake pair's gap: close, too close, independent departures
        /// only), else the rules' dependent or crossing gap.
        /// </summary>
        public static double ArrivalGapAcrossS(RunwayLink link, RunwayRules rules = null)
        {
            RunwayRules r = rules ?? AerodromeRules.Current.Runways;
            switch (link)
            {
                case RunwayLink.Independent:
                case RunwayLink.Segregated:
                    return -1;
                case RunwayLink.Dependent:
                case RunwayLink.Converging:
                    return r.DependentArrivalGapS;
                case RunwayLink.Crossing:
                    return r.CrossingArrivalGapS;
                default:
                    return 0;
            }
        }

        /// <summary>Whether departures from the two are spaced as from one runway (close, too close, crossing).</summary>
        public static bool SharesDepartures(RunwayLink link) => link == RunwayLink.Close || link == RunwayLink.TooClose || link == RunwayLink.Crossing;

        /// <summary>Whether a plane on one keeps the other (crossing; too close).</summary>
        public static bool SharesGround(RunwayLink link) => link == RunwayLink.Crossing || link == RunwayLink.TooClose;

        /// <summary>Whether a departure from one waits for an arrival about to land on the other (crossing, close, too close).</summary>
        public static bool DepartureWaitsForArrival(RunwayLink link) => link == RunwayLink.Crossing || link == RunwayLink.Close || link == RunwayLink.TooClose;

        /// <summary>What a runway adds to the airport's movements, percent of its own, worked with another in this way (<see cref="RunwayRules"/>' gains, decision AC1).</summary>
        public static int GainPct(RunwayLink link, RunwayRules rules = null)
        {
            RunwayRules r = rules ?? AerodromeRules.Current.Runways;
            return link switch
            {
                RunwayLink.Independent => r.GainIndependentPct,
                RunwayLink.Segregated => r.GainSegregatedPct,
                RunwayLink.Dependent => r.GainDependentPct,
                RunwayLink.Departures => r.GainDeparturesPct,
                RunwayLink.Close => r.GainClosePct,
                RunwayLink.Crossing => r.GainCrossingPct,
                RunwayLink.Converging => r.GainConvergingPct,
                _ => 0,
            };
        }

        /// <summary>
        /// The airport's movements an hour from each runway's own
        /// (<paramref name="own"/>, in the order of <paramref name="runways"/>):
        /// the best runway's all, then each other in turn, best first (the lower
        /// index on a tie), adds its own times its gain with the runway it works
        /// with worst among those before it (decision AC1), the mean of the two
        /// ways the runways are used. <paramref name="gains"/> gets each runway's
        /// share in percent (100 for the first).
        /// </summary>
        public static double Movements(IReadOnlyList<Runway> runways, IReadOnlyList<double> own, int[] gains = null, RunwayRules rules = null)
        {
            RunwayRules r = rules ?? AerodromeRules.Current.Runways;
            int n = Math.Min(runways?.Count ?? 0, own?.Count ?? 0);
            if (n == 0) return 0;
            var order = new List<int>();
            for (int i = 0; i < n; i++) order.Add(i);
            order.Sort((x, y) => own[y].CompareTo(own[x]) != 0 ? own[y].CompareTo(own[x]) : x.CompareTo(y));
            double total = 0;
            for (int k = 0; k < order.Count; k++)
            {
                int i = order[k];
                double gain = 100;
                for (int m = 0; m < k; m++)
                {
                    int j = order[m];
                    double g = (GainPct(Pair(runways[j], runways[i], true, r).Link, r) + GainPct(Pair(runways[j], runways[i], false, r).Link, r)) * 0.5;
                    gain = Math.Min(gain, g);
                }

                if (gains != null && i < gains.Length) gains[i] = (int)Math.Round(gain);
                total += Math.Max(0, own[i]) * gain / 100;
            }

            return total;
        }

        /// <summary>The nearest two runways' centre lines come, metres (0 when they cross).</summary>
        public static double SegmentDistance(in Runway a, in Runway b)
        {
            (double x, double z) p0 = (a.X0, a.Z0), p1 = (a.X1, a.Z1), q0 = (b.X0, b.Z0), q1 = (b.X1, b.Z1);
            if (Cross(p0, p1, q0, q1)) return 0;
            return Math.Min(Math.Min(PointSegment(p0, q0, q1), PointSegment(p1, q0, q1)), Math.Min(PointSegment(q0, p0, p1), PointSegment(q1, p0, p1)));
        }

        static bool Cross((double x, double z) a, (double x, double z) b, (double x, double z) c, (double x, double z) d)
        {
            double rx = b.x - a.x, rz = b.z - a.z, sx = d.x - c.x, sz = d.z - c.z;
            double den = rx * sz - rz * sx;
            if (Math.Abs(den) < 1e-9) return false;
            double qx = c.x - a.x, qz = c.z - a.z;
            double u = (qx * sz - qz * sx) / den, v = (qx * rz - qz * rx) / den;
            return u >= 0 && u <= 1 && v >= 0 && v <= 1;
        }

        static double PointSegment((double x, double z) p, (double x, double z) a, (double x, double z) b)
        {
            double dx = b.x - a.x, dz = b.z - a.z, l2 = dx * dx + dz * dz;
            double t = l2 > 1e-12 ? Math.Max(0, Math.Min(1, ((p.x - a.x) * dx + (p.z - a.z) * dz) / l2)) : 0;
            double cx = a.x + dx * t - p.x, cz = a.z + dz * t - p.z;
            return Math.Sqrt(cx * cx + cz * cz);
        }

        // ---------------------------------------------------------------- designators

        /// <summary>
        /// Each runway's two designators, as "09L" and "27R": the heading in tens
        /// of degrees (<see cref="AirportRunway.Designator"/>), and where two or
        /// three runways share it, L, C and R from left to right as their planes
        /// see them landing. Four or more of one heading keep the bare number.
        /// [i, 0] is end A's, [i, 1] end B's.
        /// </summary>
        public static string[,] Designators(IReadOnlyList<AirportRunway> runways)
        {
            int n = runways?.Count ?? 0;
            var names = new string[n, 2];
            for (int i = 0; i < n; i++)
            {
                for (int end = 0; end < 2; end++) names[i, end] = AirportRunway.Designator(runways[i].HeadingFrom(end));
            }

            for (int i = 0; i < n; i++)
            {
                for (int end = 0; end < 2; end++)
                {
                    if (names[i, end].Length != 2) continue;   // done with its group
                    string number = names[i, end];
                    var group = new List<(int runway, int end)>();
                    for (int j = 0; j < n; j++)
                    {
                        for (int e = 0; e < 2; e++)
                        {
                            if (names[j, e] == number) group.Add((j, e));
                        }
                    }

                    if (group.Count < 2 || group.Count > 3)
                    {
                        foreach ((int j, int e) in group) names[j, e] = number + " ";   // marked done; trimmed below
                        continue;
                    }

                    // Left to right looking along the landing heading from this end.
                    double h = runways[i].HeadingFrom(end) * Math.PI / 180;
                    double rx = Math.Cos(h), rz = -Math.Sin(h);
                    group.Sort((p, q) =>
                    {
                        double pr = runways[p.runway].CentreX * rx + runways[p.runway].CentreZ * rz;
                        double qr = runways[q.runway].CentreX * rx + runways[q.runway].CentreZ * rz;
                        return pr != qr ? pr.CompareTo(qr) : p.runway.CompareTo(q.runway);
                    });
                    string[] marks = group.Count == 2 ? new[] { "L", "R" } : new[] { "L", "C", "R" };
                    for (int k = 0; k < group.Count; k++) names[group[k].runway, group[k].end] = number + marks[k];
                }
            }

            for (int i = 0; i < n; i++)
            {
                for (int end = 0; end < 2; end++) names[i, end] = names[i, end].TrimEnd();
            }

            return names;
        }
    }
}
