using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The mouths of the tunnels on a planned road between two junctions (#1763): the profile of its pieces, which of its points are in
    /// a tunnel once each mouth stands where <see cref="TunnelMouthPlacing"/> puts it, and the mouths by the point next to them.
    /// </summary>
    public sealed class TunnelMouthPlan
    {
        readonly List<float3> m_Points = new List<float3>();
        readonly List<bool> m_Tunnel = new List<bool>();
        readonly List<(bool[] tunnel, int from)> m_Pieces = new List<(bool[] tunnel, int from)>();
        readonly Dictionary<int, MouthPlace> m_Starts = new Dictionary<int, MouthPlace>(), m_Ends = new Dictionary<int, MouthPlace>();
        float[] m_Along;

        /// <summary>The hillsides over its mouths that go straight in.</summary>
        public readonly List<HillOverMouth> Hills = new List<HillOverMouth>();

        /// <summary>Adds a piece of the road, joining the one before it at its first point; <paramref name="tunnel"/> is changed when the mouths are placed.</summary>
        public void Add(float3[] profile, bool[] tunnel)
        {
            int first = m_Points.Count > 0 ? 1 : 0;
            m_Pieces.Add((tunnel, m_Points.Count - first));
            for (int k = first; k < profile.Length; k++)
            {
                m_Points.Add(profile[k]);
                m_Tunnel.Add(tunnel[k]);
            }
        }

        /// <summary>
        /// Places the mouths of its tunnels, and corrects which points are in them. <paramref name="openStart"/> and
        /// <paramref name="openEnd"/>: the road ends there and at most one other goes on from it.
        /// <paramref name="depth"/>, when over 0, is how deep it starts instead of the bores' own depth.
        /// </summary>
        public void Place(TerrainMap map, CrossSection section, DigMethod? dig, in TunnelWish wish, bool openStart, bool openEnd, float depth = 0f)
        {
            m_Starts.Clear();
            m_Ends.Clear();
            Hills.Clear();
            if (map == null || m_Points.Count < 2) return;
            float from = depth > 0f ? depth : UndergroundTunnels.TunnelFrom(section, wish);
            var route = new List<Vector3>(m_Points.Count);
            foreach (float3 p in m_Points) route.Add(new Vector3(p.x, p.y, p.z));
            m_Along = LineTunnelPlanner.Along(route);
            var points = new List<(int first, int last)>();
            var runs = new List<(float from, float to)>();
            for (int k = 0; k < m_Tunnel.Count; k++)
            {
                if (!m_Tunnel[k]) continue;
                int first = k;
                while (k + 1 < m_Tunnel.Count && m_Tunnel[k + 1]) k++;
                points.Add((first, k));
                runs.Add((first > 0 ? Cross(map, first - 1, first, from) : 0f, k < m_Tunnel.Count - 1 ? Cross(map, k + 1, k, from) : m_Along[m_Along.Length - 1]));
            }

            if (runs.Count == 0) return;
            MouthApproach start = TunnelPortals.ApproachFor(wish.ApproachStart, wish.PortalStart, wish.InStreetStart);
            MouthApproach end = TunnelPortals.ApproachFor(wish.ApproachEnd, wish.PortalEnd, wish.InStreetEnd);
            List<MouthedRun> placed = TunnelMouthPlacing.PlaceAll(route, m_Along, runs, from, start, end, dig,
                (x, z) => map.HeightAt(new float2(x, z)), UndergroundTunnels.WaterAt, TunnelRules.Current.Mouths, openStart, openEnd);
            for (int i = 0; i < placed.Count; i++)
            {
                MouthedRun run = placed[i];
                (int first, int last) = points[i];
                int a = first, b = last;
                if (run.Start.Approach == MouthApproach.Straight)
                {
                    a = 0;
                    while (a < m_Along.Length - 1 && m_Along[a] < run.From - 1e-3f) a++;
                }

                if (run.End.Approach == MouthApproach.Straight)
                {
                    b = m_Along.Length - 1;
                    while (b > 0 && m_Along[b] > run.To + 1e-3f) b--;
                }

                // A tunnel is at least from one point of the profile to the next; one too short for that stays as it was found.
                if (b <= a) (a, b, run.Start, run.End) = (first, last, default, default);
                for (int k = math.min(a, first); k <= math.max(b, last); k++) m_Tunnel[k] = k >= a && k <= b;
                m_Starts[a] = run.Start;
                m_Ends[b] = run.End;
                if (run.Start.Approach == MouthApproach.Straight) Hills.Add(LineTunnels.HillOver(route, m_Along, run.From, 1));
                if (run.End.Approach == MouthApproach.Straight) Hills.Add(LineTunnels.HillOver(route, m_Along, run.To, -1));
            }

            foreach ((bool[] tunnel, int at) in m_Pieces)
            {
                for (int k = 0; k < tunnel.Length; k++) tunnel[k] = m_Tunnel[at + k];
            }
        }

        /// <summary>The mouth of the tunnel that begins, or ends, at a point of the profile; Auto where none was placed.</summary>
        public MouthPlace StartAt(int first) => m_Starts.TryGetValue(first, out MouthPlace m) ? m : default;
        public MouthPlace EndAt(int last) => m_Ends.TryGetValue(last, out MouthPlace m) ? m : default;

        /// <summary>How far between two points of the profile next to each other a place along it lies.</summary>
        public float ShareBetween(int a, int b, float along) => math.saturate((along - m_Along[a]) / math.max(1e-4f, m_Along[b] - m_Along[a]));

        /// <summary>Metres along to where, between a point outside and one inside, the road is exactly deep enough for the tunnel.</summary>
        float Cross(TerrainMap map, int outside, int inside, float from)
        {
            float3 a = m_Points[outside], b = m_Points[inside];
            return math.lerp(m_Along[outside], m_Along[inside], TunnelDives.DeepEnough(map, a, b, from));
        }
    }
}
