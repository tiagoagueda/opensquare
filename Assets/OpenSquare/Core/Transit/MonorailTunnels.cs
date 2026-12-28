using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A monorail in the ground (#1679). Between two stations the beam may run straight on through a hill, or dive under
    /// what lies between them (a river, a built-up street) and come up again. A station may lie below ground too, in a
    /// wider hall with a platform outside each beam, stairs and a lift to the street. Both beams share one bore.
    /// </summary>
    public static class MonorailTunnels
    {
        /// <summary>The deepest a dive may be asked for, metres under the lowest ground between the stations (an estimate).</summary>
        public const float DeepestDive = 60f;

        /// <summary>Metres of ground dug out under the running surface in an open cutting: the beam and its foot, or a hanging car and the room under it (estimates).</summary>
        public static float CuttingUnder(MonorailType type) => type.Suspended ? 5f : 2f;

        /// <summary>Where the beam runs lower than this over the ground it lies on a footing, with no piers and no way under it.</summary>
        public static float PiersFrom(MonorailType type) => type.BeamHeightM * 0.5f;

        /// <summary>The deepest a station may lie, metres from the ground to the running surface (as a funicular's, an estimate).</summary>
        public const float DeepestStation = FunicularTunnels.DeepestStation;

        /// <summary>A station's hall reaches this far past its platforms at either end, metres (an estimate).</summary>
        public const float StationEnd = 2f;

        /// <summary>A station's hall below ground.</summary>
        public static TunnelDesigner.SectionFor Station(MonorailType type) =>
            (shape, ground) => TunnelLineProfiles.MonorailStation(type.Suspended, type.BeamGaugeM, type.StationWidth, shape);

        /// <summary>Metres the running surface of a station below ground must lie under the lowest ground over it at least: its hall and the cover over it, as a box or a cavern.</summary>
        public static float StationFrom(MonorailType type) => TunnelDesigner.TunnelFrom(RoadEngineering.TunnelMinCover, Station(type),
            (shape, ground) => TunnelLineProfiles.MonorailStation(type.Suspended, type.BeamGaugeM, type.StationWidth, TunnelShape.FlatArch));

        /// <summary>Whether a station whose running surface is at <paramref name="y"/> lies below ground: one above it stands a beam's height over it.</summary>
        public static bool IsBelow(float y, float ground) => y < ground - 1f;

        /// <summary>
        /// Metres a station is asked to lie below the ground, or NaN for one above it. <paramref name="depths"/>, one for each
        /// station, the last for the rest: NaN stays above ground; less than <see cref="StationFrom"/> is as deep as it must.
        /// </summary>
        public static float StationDepth(MonorailType type, IReadOnlyList<float> depths, int station)
        {
            if (depths == null || depths.Count == 0) return float.NaN;
            float d = depths[Math.Min(station, depths.Count - 1)];
            return float.IsNaN(d) ? d : Math.Max(StationFrom(type), Math.Min(DeepestStation, d));
        }

        /// <summary>
        /// What the tunnels of a line laid out are planned from: its running surface, carried on by half a station at an end
        /// that lies below ground (<paramref name="before"/> metres at the start), and the halls, in metres along that route.
        /// </summary>
        public static List<Vector3> TunnelRoute(MonorailType type, IReadOnlyList<MonorailSupport> s, float step, Func<float, float, float> ground,
            out float before, out List<LineTunnelPlanner.Wide> halls)
        {
            List<Vector3> route = Route(s, step);
            halls = new List<LineTunnelPlanner.Wide>();
            before = 0f;
            if (route.Count < 2) return route;
            float half = type.StationLength * 0.5f + StationEnd;
            bool Below(int i) => s[i].Station && IsBelow(s[i].Y, ground(s[i].X, s[i].Z));
            if (Below(s.Count - 1)) route.Add(On(route[route.Count - 2], route[route.Count - 1], half));
            if (Below(0))
            {
                route.Insert(0, On(route[1], route[0], half));
                before = half;
            }

            float along = before;
            for (int i = 0; i < s.Count; i++)
            {
                if (i > 0)
                {
                    float dx = s[i].X - s[i - 1].X, dz = s[i].Z - s[i - 1].Z;
                    along += (float)Math.Sqrt(dx * dx + dz * dz);
                }

                if (Below(i)) halls.Add(new LineTunnelPlanner.Wide { From = along - half, To = along + half, Sections = Station(type) });
            }

            return route;
        }

        /// <summary>The stations above ground, metres along the route that begins <paramref name="before"/> metres before the line: the line stays in the open there (#1763).</summary>
        public static List<(float from, float to)> InTheOpen(MonorailType type, IReadOnlyList<MonorailSupport> s, float before, Func<float, float, float> ground)
        {
            var open = new List<(float from, float to)>();
            float half = type.StationLength * 0.5f + StationEnd, along = before;
            for (int i = 0; i < s.Count; i++)
            {
                if (i > 0)
                {
                    float dx = s[i].X - s[i - 1].X, dz = s[i].Z - s[i - 1].Z;
                    along += (float)Math.Sqrt(dx * dx + dz * dz);
                }

                if (s[i].Station && !IsBelow(s[i].Y, ground(s[i].X, s[i].Z))) open.Add((along - half, along + half));
            }

            return open;
        }

        // On past b, level, the way it came from a.
        static Vector3 On(Vector3 a, Vector3 b, float metres)
        {
            float dx = b.X - a.X, dz = b.Z - a.Z, l = (float)Math.Sqrt(dx * dx + dz * dz);
            return l < 1e-3f ? b : new Vector3(b.X + dx / l * metres, b.Y, b.Z + dz / l * metres);
        }

        /// <summary>A plan made on a route carried on at its start, told in metres along the line itself: what lies before the first station is below 0.</summary>
        public static void Shift(LineTunnelPlan plan, float before)
        {
            foreach (LineTunnelPiece p in plan.Pieces)
            {
                p.From -= before;
                p.To -= before;
            }
        }

        /// <summary>The ways down to a line's stations below ground: stairs and a lift each (<see cref="FunicularTunnels.AccessCents"/>), cents.</summary>
        public static long AccessCents(IReadOnlyList<MonorailSupport> s, Func<float, float, float> ground, TunnelRules rules = null)
        {
            long cents = 0;
            foreach (MonorailSupport p in s)
            {
                float g = p.Station ? ground(p.X, p.Z) : 0f;
                if (p.Station && IsBelow(p.Y, g)) cents += FunicularTunnels.AccessCents(g - p.Y, rules ?? TunnelRules.Current);
            }

            return cents;
        }

        /// <summary>Both beams in one bore, or a bore for each with <see cref="TunnelLayout.TwinBore"/> (#1763).</summary>
        public static TunnelDesigner.SectionFor Bore(MonorailType type, TunnelLayout layout = TunnelLayout.SingleBore) =>
            (shape, ground) => TunnelLineProfiles.Monorail(type.Suspended, type.BeamGaugeM, shape, layout == TunnelLayout.TwinBore ? layout : TunnelLayout.SingleBore, ground);

        /// <summary>Metres the running surface must lie below the ground for the beam to be in a tunnel.</summary>
        public static float TunnelFrom(MonorailType type) => TunnelDesigner.TunnelFrom(RoadEngineering.TunnelMinCover, Bore(type));

        /// <summary>The running surface of a line laid out, with a point at most every <paramref name="step"/> metres.</summary>
        public static List<Vector3> Route(IReadOnlyList<MonorailSupport> s, float step)
        {
            var route = new List<Vector3>();
            for (int i = 0; i < s.Count; i++)
            {
                var at = new Vector3(s[i].X, s[i].Y, s[i].Z);
                if (i > 0)
                {
                    Vector3 before = route[route.Count - 1];
                    float dx = at.X - before.X, dz = at.Z - before.Z, length = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (length < 0.01f) continue;
                    int n = Math.Max(1, (int)Math.Ceiling(length / step));
                    for (int k = 1; k < n; k++) route.Add(Vector3.Lerp(before, at, k / (float)n));
                }

                route.Add(at);
            }

            return route;
        }
    }

    /// <summary>The heights a monorail's beam aims for where it goes into the ground, by distance along the line (<see cref="MonorailTunnels"/>).</summary>
    sealed class MonorailDive
    {
        /// <summary>Of the steepest the trains climb, what the way down takes: the beam is eased up a little afterwards.</summary>
        const float GradeShare = 0.95f;

        struct Section
        {
            public float From, To;       // the stations
            public float A, B;           // where the level by each station ends
            public float YA, YB, Floor;
            public bool Straight;
        }

        readonly List<Section> m_Sections = new List<Section>();
        float m_Grade;

        // TRANSLATORS: Why a monorail cannot run between two stations, one or both of which may lie below ground: one lies too far below the other.
        static readonly string TooFarBelow = Translations.Mark("Too steep for the trains between these stations: one lies too far below the other.");

        /// <summary>Why it cannot go down, and between which stations; null when it can.</summary>
        public string Problem;
        public int ProblemSection = -1;

        /// <param name="depths">For each pair of stations: NaN stays above ground, 0 straight on through a hill, more dives so far under the lowest ground between them. The last counts for the rest.</param>
        /// <param name="stations">Metres along the line of each station.</param>
        /// <param name="stationDepths">For each station: NaN stands above ground, else metres below it (<see cref="MonorailTunnels.StationDepth"/>).</param>
        /// <param name="ramp">How steep the ways down are, of the steepest the type climbs.</param>
        public static MonorailDive Of(MonorailType type, IReadOnlyList<float> depths, IReadOnlyList<float> stations, Func<float, float> ground, float tunnelFrom,
            IReadOnlyList<float> stationDepths = null, float ramp = 1f)
        {
            var dive = new MonorailDive { m_Grade = type.MaxGradient * Math.Min(GradeShare, ramp) };
            const float step = 5f;
            var level0 = new float[stations.Count];
            var below = new bool[stations.Count];
            for (int k = 0; k < stations.Count; k++)
            {
                level0[k] = ground(stations[k]) + type.BeamHeightM;
                float depth = MonorailTunnels.StationDepth(type, stationDepths, k);
                if (float.IsNaN(depth)) continue;
                below[k] = true;
                if (type.Suspended && (k == 0 || k == stations.Count - 1) && dive.Problem == null)
                {
                    // TRANSLATORS: Why a monorail whose cars hang from the beam cannot have its first or last station below ground.
                    dive.Problem = Translations.Mark("A suspended monorail turns on a loop beyond its end stations: those stay above ground.");
                    dive.ProblemSection = k == 0 ? 0 : k - 1;
                }

                // Deep enough under the lowest ground over the whole hall.
                float half = type.StationLength * 0.5f + MonorailTunnels.StationEnd, lowest = ground(stations[k]);
                for (float s = -half; s <= half; s += Math.Min(step, half)) lowest = Math.Min(lowest, ground(stations[k] + s));
                level0[k] = lowest - depth;
            }

            for (int k = 0; k + 1 < stations.Count; k++)
            {
                float depth = depths == null || depths.Count == 0 ? float.NaN : depths[Math.Min(k, depths.Count - 1)];
                bool station = below[k] || below[k + 1];   // straight from one to the other unless it is to dive between them
                if (float.IsNaN(depth) && !station) continue;
                float s0 = stations[k], s1 = stations[k + 1];
                // The spans that reach into a station's platforms run nearly level.
                float level = type.StationLength * 0.5f + type.MaxSpanM;
                if (2f * level > 0.6f * (s1 - s0)) level = Math.Min(type.StationLength * 0.5f, 0.3f * (s1 - s0));
                var c = new Section
                {
                    From = s0, To = s1, A = s0 + level, B = s1 - level, Straight = !(depth > 0f),
                    YA = level0[k], YB = level0[k + 1], Floor = float.MaxValue,
                };
                bool climbs = Math.Abs(c.YB - c.YA) <= dive.m_Grade * (c.B - c.A);
                if (depth > 0f)
                {
                    float lowest = float.MaxValue;
                    for (float s = c.A; s <= c.B; s += step) lowest = Math.Min(lowest, ground(s));
                    c.Floor = lowest - Math.Min(MonorailTunnels.DeepestDive, depth);
                }

                float deepest = float.MinValue;
                if (climbs || c.Straight)
                {
                    for (float s = c.A; s <= c.B; s += step) deepest = Math.Max(deepest, ground(s) - dive.At(c, s));
                }

                bool hill = deepest >= tunnelFrom;
                if (climbs && (station || hill))
                {
                    dive.m_Sections.Add(c);
                }
                else if ((station || depth > 0f || hill) && dive.Problem == null)
                {
                    // Straight on through the hill, at a slope the trains climb but not the one picked (#1763).
                    bool picked = !climbs && Math.Abs(c.YB - c.YA) <= type.MaxGradient * GradeShare * (c.B - c.A);
                    dive.Problem = !station && !(depth > 0f)
                        ? picked
                            // TRANSLATORS: Why a monorail cannot go into a tunnel between two of its stations: the player picked a gentle slope for its tunnels, and one station lies too high above the other for it.
                            ? Translations.Mark("The way through the hill is steeper than the slope you picked. Pick a steeper one.")
                            : TooFarBelow
                        : station
                        ? TooFarBelow
                        // TRANSLATORS: Why a monorail cannot go into a tunnel between two of its stations.
                        : Translations.Mark("The stations are too close together to get down into a tunnel between them.");
                    dive.ProblemSection = k;
                }
            }

            return dive;
        }

        float At(in Section c, float s)
        {
            if (s <= c.A) return c.YA;
            if (s >= c.B) return c.YB;
            float line = c.YA + (c.YB - c.YA) * (s - c.A) / (c.B - c.A);
            return c.Straight ? line : Math.Min(line, Math.Max(c.Floor, Math.Max(c.YA - m_Grade * (s - c.A), c.YB - m_Grade * (c.B - s))));
        }

        /// <summary>The highest the beam needs to be at <paramref name="s"/> metres along the line; the greatest number where the ground decides.</summary>
        public float At(float s)
        {
            foreach (Section c in m_Sections)
            {
                if (s >= c.From && s <= c.To) return At(c, s);
            }

            return float.MaxValue;
        }
    }
}
