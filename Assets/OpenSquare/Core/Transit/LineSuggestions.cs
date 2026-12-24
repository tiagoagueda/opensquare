using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>A stop of an open line, as the suggestions see it (issue #716): who lives or works within its reach is served.</summary>
    public struct ServedStop
    {
        public int Line;
        public float2 At;
        public float Reach;
    }

    /// <summary>People who go from one part of the city to another for work, and no line takes them (issue #716).</summary>
    public struct CommuterFlow
    {
        /// <summary>The middle of their homes and of their workplaces.</summary>
        public float2 Home, Work;
        public int People;

        /// <summary>Of them, those whose household has a car.</summary>
        public int WithCar;
    }

    /// <summary>A stretch of the city where many commuters go the same way with no line (issue #716).</summary>
    public sealed class SuggestedCorridor
    {
        public float2 From, To;
        public int People;
        public readonly List<CommuterFlow> Flows = new List<CommuterFlow>();
    }

    /// <summary>
    /// Suggested lines (issue #716). Everyone's home and workplace go into cells of <see cref="CellMetres"/>; the trips
    /// between two cells that no open line serves (one with stops within a walk of both ends) are gathered into
    /// corridors: from the largest flow, those that go the same way beside it join it and make it longer. The
    /// largest corridors are the suggestions. Plain logic from the people, lines and stops of the moment: nothing is
    /// saved, and the same city gives the same suggestions.
    /// </summary>
    public sealed class LineSuggestions
    {
        public const float CellMetres = 400f;

        /// <summary>Shorter trips are walked or cycled.</summary>
        public const float ShortestMetres = 1500f;

        /// <summary>Flows this near a corridor, and turned no more than this from it, join it.</summary>
        public const float JoinMetres = 800f;
        public const float JoinDegrees = 30f;

        /// <summary>The longest corridor, metres.</summary>
        public const float LongestMetres = 15_000f;

        /// <summary>Fewer commuters are not worth a line; and the most suggestions there are.</summary>
        public const int FewestCommuters = 40, Most = 5;

        /// <summary>The largest flows a corridor is tried from.</summary>
        const int MostSeeds = 60;

        struct Flow
        {
            public (int hx, int hz, int wx, int wz) Key;
            public double HomeX, HomeZ, WorkX, WorkZ;
            public int People, WithCar;
        }

        readonly Dictionary<(int hx, int hz, int wx, int wz), Flow> m_Cells = new Dictionary<(int, int, int, int), Flow>();
        readonly List<CommuterFlow> m_Flows = new List<CommuterFlow>();
        readonly List<bool> m_Used = new List<bool>();
        int m_Seed, m_Found;
        bool m_Ready;

        /// <summary>Whether <see cref="Next"/> has no more corridors to look for.</summary>
        public bool Done => m_Ready && (m_Seed >= m_Flows.Count || m_Seed >= MostSeeds || m_Found >= Most);

        /// <summary>The flows no line serves, the largest first; after <see cref="Leave"/>.</summary>
        public IReadOnlyList<CommuterFlow> Unserved => m_Flows;

        /// <summary>One person's way to work.</summary>
        public void Add(float2 home, float2 work, bool car)
        {
            var key = (Cell(home.x), Cell(home.y), Cell(work.x), Cell(work.y));
            m_Cells.TryGetValue(key, out Flow f);
            f.Key = key;
            f.HomeX += home.x;
            f.HomeZ += home.y;
            f.WorkX += work.x;
            f.WorkZ += work.y;
            f.People++;
            if (car) f.WithCar++;
            m_Cells[key] = f;
        }

        static int Cell(float metres) => (int)math.floor(metres / CellMetres);

        /// <summary>Leaves the flows a line already serves, and the short ones, out: what is left is looked at by <see cref="Next"/>.</summary>
        public void Leave(IReadOnlyList<ServedStop> stops)
        {
            var near = new StopsNear(stops);
            var flows = new List<Flow>(m_Cells.Values);
            // Positions summed in another order after a load round differently; people and cells do not.
            flows.Sort((a, b) => a.People != b.People ? b.People.CompareTo(a.People) : a.Key.CompareTo(b.Key));
            m_Flows.Clear();
            foreach (Flow f in flows)
            {
                var flow = new CommuterFlow
                {
                    Home = new float2((float)(f.HomeX / f.People), (float)(f.HomeZ / f.People)), Work = new float2((float)(f.WorkX / f.People), (float)(f.WorkZ / f.People)),
                    People = f.People, WithCar = f.WithCar,
                };
                if (math.distance(flow.Home, flow.Work) < ShortestMetres || near.SameLine(flow.Home, flow.Work)) continue;
                m_Flows.Add(flow);
            }

            m_Used.Clear();
            foreach (CommuterFlow _ in m_Flows) m_Used.Add(false);
            m_Seed = m_Found = 0;
            m_Ready = true;
        }

        /// <summary>
        /// Looks at one more flow: the corridor grown from it, or null when it is too small or already in one (see
        /// <see cref="Done"/>). One a call, so a large city is looked at over several frames. With
        /// <see cref="Refuse"/> a corridor no line can run along does not count.
        /// </summary>
        public SuggestedCorridor Next()
        {
            if (!m_Ready || Done) return null;
            int seed = m_Seed++;
            if (m_Used[seed]) return null;
            var corridor = new SuggestedCorridor { From = m_Flows[seed].Home, To = m_Flows[seed].Work };
            var members = new List<int> { seed };
            var joined = new HashSet<int> { seed };
            float cos = math.cos(math.radians(JoinDegrees));
            // Each round looks from the corridor the last one made.
            for (int round = 0; round < 3; round++)
            {
                int had = members.Count;
                for (int i = 0; i < m_Flows.Count; i++)
                {
                    if (m_Used[i] || joined.Contains(i)) continue;
                    CommuterFlow f = m_Flows[i];
                    float2 axis = math.normalizesafe(corridor.To - corridor.From);
                    float2 way = math.normalizesafe(f.Work - f.Home);
                    float turned = math.dot(axis, way);
                    if (math.abs(turned) < cos) continue;
                    float2 a = turned > 0f ? f.Home : f.Work, b = turned > 0f ? f.Work : f.Home;
                    if (Away(corridor, a) > JoinMetres || Away(corridor, b) > JoinMetres) continue;
                    joined.Add(i);
                    members.Add(i);
                    Stretch(corridor, axis, a);
                    Stretch(corridor, axis, b);
                }

                if (members.Count == had) break;
            }

            foreach (int i in members)
            {
                corridor.Flows.Add(m_Flows[i]);
                corridor.People += m_Flows[i].People;
            }

            if (corridor.People < FewestCommuters) return null;
            foreach (int i in members) m_Used[i] = true;
            m_Found++;
            return corridor;
        }

        /// <summary>The corridor <see cref="Next"/> gave last can have no line: another may take its place.</summary>
        public void Refuse() => m_Found = Math.Max(0, m_Found - 1);

        static float Away(SuggestedCorridor c, float2 p)
        {
            float2 d = c.To - c.From;
            float t = math.saturate(math.dot(p - c.From, d) / math.max(1f, math.lengthsq(d)));
            return math.distance(p, c.From + d * t);
        }

        /// <summary>Makes a corridor reach a flow's end that lies beyond its own, up to <see cref="LongestMetres"/>.</summary>
        static void Stretch(SuggestedCorridor c, float2 axis, float2 p)
        {
            if (math.distance(c.From, c.To) >= LongestMetres) return;
            if (math.dot(p - c.From, axis) < 0f) c.From = p;
            else if (math.dot(p - c.To, axis) > 0f) c.To = p;
        }

        /// <summary>Which lines have a stop within reach of a place.</summary>
        sealed class StopsNear
        {
            readonly Dictionary<(int, int), List<ServedStop>> m_Grid = new Dictionary<(int, int), List<ServedStop>>();
            readonly float m_Cell = CellMetres;

            public StopsNear(IReadOnlyList<ServedStop> stops)
            {
                foreach (ServedStop s in stops ?? Array.Empty<ServedStop>()) m_Cell = math.max(m_Cell, s.Reach);
                foreach (ServedStop s in stops ?? Array.Empty<ServedStop>())
                {
                    (int, int) key = Key(s.At);
                    if (!m_Grid.TryGetValue(key, out List<ServedStop> list)) m_Grid[key] = list = new List<ServedStop>();
                    list.Add(s);
                }
            }

            (int, int) Key(float2 p) => ((int)math.floor(p.x / m_Cell), (int)math.floor(p.y / m_Cell));

            readonly HashSet<int> m_Lines = new HashSet<int>();

            public bool SameLine(float2 a, float2 b)
            {
                m_Lines.Clear();
                foreach (ServedStop s in Around(a)) m_Lines.Add(s.Line);
                if (m_Lines.Count == 0) return false;
                foreach (ServedStop s in Around(b)) if (m_Lines.Contains(s.Line)) return true;
                return false;
            }

            IEnumerable<ServedStop> Around(float2 p)
            {
                (int x, int z) = Key(p);
                for (int i = -1; i <= 1; i++)
                {
                    for (int k = -1; k <= 1; k++)
                    {
                        if (!m_Grid.TryGetValue((x + i, z + k), out List<ServedStop> list)) continue;
                        foreach (ServedStop s in list) if (math.distance(s.At, p) <= s.Reach) yield return s;
                    }
                }
            }
        }

        /// <summary>
        /// Riders a weekday a proposed line would have from its corridor's commuters (there and back): those within a walk of
        /// a stop at both ends, by the share of them who would take it over walking, cycling and their own car
        /// (<see cref="ModeChoice"/>), on the walk, the wait at the busiest headway and the ride.
        /// </summary>
        public static double RidersPerDay(IReadOnlyList<CommuterFlow> flows, IReadOnlyList<WizardStop> stops, float reach, double metresPerSecond, int headwaySeconds, FareRules fares, ModeChoiceParams choice)
        {
            double riders = 0;
            foreach (CommuterFlow f in flows)
            {
                if (!Nearest(stops, f.Home, reach, out WizardStop home, out float walkHome) || !Nearest(stops, f.Work, reach, out WizardStop work, out float walkWork)) continue;
                float ride = math.abs(home.Along - work.Along);
                if (ride < 1f) continue;
                var journey = new Journey
                {
                    AccessSeconds = JourneyPlanner.WalkSeconds(walkHome), EgressSeconds = JourneyPlanner.WalkSeconds(walkWork), WaitSeconds = headwaySeconds * 0.5f,
                    InVehicleSeconds = (float)(ride / Math.Max(1.0, metresPerSecond)), InVehicleMetres = ride,
                };
                journey.GeneralisedSeconds = (journey.AccessSeconds + journey.EgressSeconds) * JourneyPlanner.WalkWeight + journey.WaitSeconds * JourneyPlanner.WaitWeight + journey.InVehicleSeconds;
                long fare = fares.SingleFor(ride);
                if (fares.MonthlyPassCents > 0) fare = Math.Min(fare, fares.MonthlyPassCents / FareRules.CommuteTripsPerMonth);
                double Share(bool car)
                {
                    double share = 0;
                    foreach (bool bike in new[] { true, false })
                    {
                        var o = new TripOptions { Metres = math.distance(f.Home, f.Work), CarAvailable = car, Transit = journey, FareCents = fare, NoOwnBike = !bike };
                        share += ModeChoice.Choose(o, choice, 0.5).Probability(TripMode.PublicTransport) * (bike ? choice.OwnBikeShare : 1f - choice.OwnBikeShare);
                    }

                    return share;
                }

                riders += 2.0 * (f.WithCar * Share(true) + (f.People - f.WithCar) * Share(false));
            }

            return riders;
        }

        static bool Nearest(IReadOnlyList<WizardStop> stops, float2 p, float reach, out WizardStop stop, out float walk)
        {
            stop = default;
            walk = float.MaxValue;
            foreach (WizardStop s in stops)
            {
                float metres = math.distance(s.At.xz, p);
                if (metres >= walk) continue;
                walk = metres;
                stop = s;
            }

            return walk <= reach;
        }
    }
}
