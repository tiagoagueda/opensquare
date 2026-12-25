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
    /// what lies between them (a river, a built-up street) and come up again; the stations stay above ground. Both beams
    /// share one bore where the dig method allows it.
    /// </summary>
    public static class MonorailTunnels
    {
        /// <summary>The deepest a dive may be asked for, metres under the lowest ground between the stations (an estimate).</summary>
        public const float DeepestDive = 60f;

        /// <summary>Metres of ground dug out under the running surface in an open cutting: the beam and its foot, or a hanging car and the room under it (estimates).</summary>
        public static float CuttingUnder(MonorailType type) => type.Suspended ? 5f : 2f;

        /// <summary>Where the beam runs lower than this over the ground it lies on a footing, with no piers and no way under it.</summary>
        public static float PiersFrom(MonorailType type) => type.BeamHeightM * 0.5f;

        public static TunnelDesigner.SectionFor Bore(MonorailType type) =>
            (shape, ground) => TunnelLineProfiles.Monorail(type.Suspended, type.BeamGaugeM, shape, TunnelLayout.SingleBore, ground);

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

        /// <summary>Why it cannot go down, and between which stations; null when it can.</summary>
        public string Problem;
        public int ProblemSection = -1;

        /// <param name="depths">For each pair of stations: NaN stays above ground, 0 straight on through a hill, more dives so far under the lowest ground between them. The last counts for the rest.</param>
        /// <param name="stations">Metres along the line of each station.</param>
        public static MonorailDive Of(MonorailType type, IReadOnlyList<float> depths, IReadOnlyList<float> stations, Func<float, float> ground, float tunnelFrom)
        {
            var dive = new MonorailDive { m_Grade = type.MaxGradient * GradeShare };
            const float step = 5f;
            for (int k = 0; k + 1 < stations.Count; k++)
            {
                float depth = depths[Math.Min(k, depths.Count - 1)];
                if (float.IsNaN(depth)) continue;
                float s0 = stations[k], s1 = stations[k + 1];
                // The spans that reach into a station's platforms run nearly level.
                float level = type.StationLength * 0.5f + type.MaxSpanM;
                if (2f * level > 0.6f * (s1 - s0)) level = Math.Min(type.StationLength * 0.5f, 0.3f * (s1 - s0));
                var c = new Section
                {
                    From = s0, To = s1, A = s0 + level, B = s1 - level, Straight = depth <= 0f,
                    YA = ground(s0) + type.BeamHeightM, YB = ground(s1) + type.BeamHeightM, Floor = float.MaxValue,
                };
                bool climbs = Math.Abs(c.YB - c.YA) <= dive.m_Grade * (c.B - c.A);
                if (depth > 0f)
                {
                    float lowest = float.MaxValue;
                    for (float s = c.A; s <= c.B; s += step) lowest = Math.Min(lowest, ground(s));
                    c.Floor = lowest - Math.Min(MonorailTunnels.DeepestDive, depth);
                }

                float deepest = float.MinValue;
                if (climbs)
                {
                    for (float s = c.A; s <= c.B; s += step) deepest = Math.Max(deepest, ground(s) - dive.At(c, s));
                }

                if (deepest >= tunnelFrom)
                {
                    dive.m_Sections.Add(c);
                }
                else if (depth > 0f && dive.Problem == null)
                {
                    // TRANSLATORS: Why a monorail cannot go into a tunnel between two of its stations.
                    dive.Problem = Translations.Mark("The stations are too close together to get down into a tunnel between them.");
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
