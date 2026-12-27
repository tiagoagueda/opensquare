using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// A railway tunnel read as a line (#1679): how far along it each place lies, and where trains can change
    /// tracks (<see cref="TunnelCrossovers"/>), below ground and on the open line near its entrances. Read from
    /// the network when asked for; nothing is saved.
    /// </summary>
    public sealed class TunnelLine
    {
        /// <summary>Two entrances this close to each other, metres, are the same end of the tunnel (a bore each way built as its own line).</summary>
        const float SameEnd = 250f;

        /// <summary>A track between two bores is this long at most, metres; a longer one is a line of its own.</summary>
        const float LongestLink = 500f;

        /// <summary>Metres from the first end to the furthest place in the tunnel.</summary>
        public float Length { get; private set; }

        /// <summary>The line has two or more tracks, side by side or in bores of their own with a link between them.</summary>
        public bool TwoTracks { get; private set; }

        /// <summary>The places where trains can change tracks, along the line.</summary>
        public readonly List<TunnelCrossover> Crossovers = new List<TunnelCrossover>();

        readonly Dictionary<Entity, float> m_At = new Dictionary<Entity, float>();

        /// <summary>Metres from the tunnel's first end to a share (0 to 1) of one of its segments; NaN for a segment that is not in it.</summary>
        public float At(EntityManager em, Entity segment, float share)
        {
            if (!em.HasComponent<RoadSegment>(segment)) return float.NaN;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            return m_At.TryGetValue(s.Start, out float a) && m_At.TryGetValue(s.End, out float b) ? math.lerp(a, b, share) : float.NaN;
        }

        /// <summary>
        /// Whether the other track can stay open when either one is closed <paramref name="at"/> metres along: trains
        /// then run both ways on it between the crossovers at <paramref name="from"/> and <paramref name="to"/>.
        /// </summary>
        public bool KeepsOneOpen(float at, out float from, out float to)
        {
            from = to = 0f;
            return TwoTracks && TunnelCrossovers.Section(Crossovers, at, out from, out to);
        }

        /// <summary>Reads the line a tunnel's segments make (as <see cref="TunnelOperationsSystem.Tunnels"/> lists them); a road tunnel has no crossovers.</summary>
        public static TunnelLine Of(EntityManager em, IReadOnlyList<Entity> segments)
        {
            var line = new TunnelLine();
            var inside = new HashSet<Entity>();
            var nodes = new List<Entity>();
            var seen = new HashSet<Entity>();
            foreach (Entity e in segments)
            {
                if (!em.HasComponent<RoadSegment>(e) || !inside.Add(e)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                if (seen.Add(s.Start)) nodes.Add(s.Start);
                if (seen.Add(s.End)) nodes.Add(s.End);
            }

            if (nodes.Count == 0) return line;

            // Its ends: where one of its segments stops. The first is the end of the lowest key, so every machine reads it the same way.
            var ends = nodes.FindAll(n => Arms(em, n, inside).Count == 1);
            ends.Sort((a, b) => RoadNetworkEditor.OrderKey(em, a).CompareTo(RoadNetworkEditor.OrderKey(em, b)));
            Entity first = ends.Count > 0 ? ends[0] : nodes[0];
            float3 origin = em.GetComponentData<RoadNode>(first).Position;
            var starts = ends.FindAll(n => math.distance(em.GetComponentData<RoadNode>(n).Position.xz, origin.xz) <= SameEnd);
            if (starts.Count == 0) starts.Add(first);
            foreach (Entity n in starts) line.m_At[n] = 0f;
            Walk(em, line.m_At, starts, inside.Contains, float.PositiveInfinity);
            foreach (Entity n in nodes) line.Length = math.max(line.Length, line.m_At.TryGetValue(n, out float d) ? d : 0f);

            foreach (Entity e in inside)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (Tracks(section) >= 2) line.TwoTracks = true;
            }

            foreach (Entity n in nodes)
            {
                if (line.m_At.TryGetValue(n, out float at)) line.Add(em, n, at);
            }

            foreach (Entity e in segments) line.AddLink(em, e, inside);

            // The open line outside each end.
            foreach (Entity end in ends)
            {
                bool before = starts.Contains(end);
                if (!before && line.m_At.TryGetValue(end, out float to) && line.Length - to > SameEnd) continue; // a branch's entrance, not the line's far end
                var outside = new Dictionary<Entity, float> { [end] = 0f };
                Walk(em, outside, new List<Entity> { end }, s => !inside.Contains(s), TunnelCrossovers.OutsideReach);
                var found = new List<(Entity node, float d)>();
                foreach (KeyValuePair<Entity, float> o in outside) found.Add((o.Key, o.Value));
                found.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : RoadNetworkEditor.OrderKey(em, a.node).CompareTo(RoadNetworkEditor.OrderKey(em, b.node)));
                foreach ((Entity node, float d) in found)
                {
                    if (node != end) line.Add(em, node, before ? -d : line.Length + d);
                }
            }

            TunnelCrossovers.Order(line.Crossovers);
            return line;
        }

        /// <summary>The diagonals between tracks laid at a node: lane rules that step from one railway track to one beside it, by side seen along the line.</summary>
        public static bool CrossoverAt(EntityManager em, Entity node, out bool toRight, out bool toLeft)
        {
            toRight = toLeft = false;
            if (!em.HasBuffer<JunctionLaneRule>(node)) return false;
            DynamicBuffer<JunctionLaneRule> rules = em.GetBuffer<JunctionLaneRule>(node, isReadOnly: true);
            for (int i = 0; i < rules.Length; i++)
            {
                if (!IsDiagonal(em, node, rules[i], out bool right)) continue;
                toRight |= right;
                toLeft |= !right;
            }

            return toRight || toLeft;
        }

        /// <summary>Whether a lane rule at a node takes trains from one railway track to one beside it, and to which side.</summary>
        public static bool IsDiagonal(EntityManager em, Entity node, in JunctionLaneRule rule, out bool toRight)
        {
            toRight = false;
            if (rule.Kind != LaneRuleKind.Connect || rule.FromLane == JunctionLaneRule.AnyLane || rule.ToLane == JunctionLaneRule.AnyLane ||
                rule.FromSegment == rule.ToSegment || !em.HasComponent<RoadSegment>(rule.FromSegment) || !em.HasComponent<RoadSegment>(rule.ToSegment))
            {
                return false;
            }

            RoadSegment from = em.GetComponentData<RoadSegment>(rule.FromSegment), to = em.GetComponentData<RoadSegment>(rule.ToSegment);
            float step = LaneNetworkBuilder.TrackStepRight(SegmentCrossSection.Read(em, rule.FromSegment), rule.FromLane, from.End == node,
                SegmentCrossSection.Read(em, rule.ToSegment), rule.ToLane, to.Start == node);
            toRight = step > 0f;
            return math.abs(step) >= 0.5f;
        }

        void Add(EntityManager em, Entity node, float at)
        {
            if (CrossoverAt(em, node, out bool right, out bool left)) Crossovers.Add(new TunnelCrossover { At = at, ToRight = right, ToLeft = left });
        }

        /// <summary>A short track from one bore to another beside it, below ground.</summary>
        void AddLink(EntityManager em, Entity e, HashSet<Entity> inside)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(e);
            if (s.Length > LongestLink || Tracks(SegmentCrossSection.Read(em, e)) == 0 || !m_At.TryGetValue(s.Start, out float a) || !m_At.TryGetValue(s.End, out float b)) return;
            if (!Through(em, s.Start, e, inside, out float2 da) || !Through(em, s.End, e, inside, out float2 db) || math.abs(math.dot(da, db)) < 0.9f) return;
            Entity low = a <= b ? s.Start : s.End, high = a <= b ? s.End : s.Start;
            float2 way = a <= b ? da : db;
            float2 across = em.GetComponentData<RoadNode>(high).Position.xz - em.GetComponentData<RoadNode>(low).Position.xz;
            bool right = math.dot(across, new float2(way.y, -way.x)) > 0f;
            TwoTracks = true;
            Crossovers.Add(new TunnelCrossover { At = (a + b) * 0.5f, ToRight = right, ToLeft = !right });
        }

        /// <summary>The way a line runs straight on through a node past the link that leaves it there, away from the tunnel's first end.</summary>
        bool Through(EntityManager em, Entity node, Entity link, HashSet<Entity> inside, out float2 way)
        {
            way = default;
            List<Entity> arms = Arms(em, node, inside);
            arms.Remove(link);
            if (arms.Count != 2) return false;
            float2 u = Direction(em, arms[0], node, out Entity farU), v = Direction(em, arms[1], node, out Entity farV);
            if (math.dot(u, v) > -0.9f) return false;
            float du = m_At.TryGetValue(farU, out float x) ? x : 0f, dv = m_At.TryGetValue(farV, out float y) ? y : 0f;
            way = du > dv ? u : v;
            return true;
        }

        static float2 Direction(EntityManager em, Entity segment, Entity node, out Entity far)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            bool atStart = s.Start == node;
            far = atStart ? s.End : s.Start;
            return math.normalizesafe(RoadGeometry.ArmDirection(s.Curve, atStart).xz);
        }

        static int Tracks(CrossSection section)
        {
            int tracks = 0;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Rail) tracks++;
            }

            return tracks;
        }

        static List<Entity> Arms(EntityManager em, Entity node, HashSet<Entity> inside)
        {
            var arms = new List<Entity>();
            if (!em.HasBuffer<NodeSegment>(node)) return arms;
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            for (int i = 0; i < buffer.Length; i++)
            {
                if (inside.Contains(buffer[i].Segment)) arms.Add(buffer[i].Segment);
            }

            return arms;
        }

        /// <summary>The shortest way along railways from the given nodes to every node within reach; <paramref name="at"/> holds the starts at 0.</summary>
        static void Walk(EntityManager em, Dictionary<Entity, float> at, List<Entity> from, System.Func<Entity, bool> allowed, float reach)
        {
            // Shorter ways found later put a node back in the queue, so the result does not hang on the order.
            var open = new Queue<Entity>(from);
            while (open.Count > 0)
            {
                Entity node = open.Dequeue();
                float d = at[node];
                if (!em.HasBuffer<NodeSegment>(node)) continue;
                DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                for (int i = 0; i < buffer.Length; i++)
                {
                    Entity e = buffer[i].Segment;
                    if (!allowed(e) || !em.HasComponent<RoadSegment>(e) || (!float.IsInfinity(reach) && Tracks(SegmentCrossSection.Read(em, e)) == 0)) continue;
                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    Entity next = s.Start == node ? s.End : s.Start;
                    float there = d + s.Length;
                    if (there > reach || (at.TryGetValue(next, out float had) && had <= there)) continue;
                    at[next] = there;
                    open.Enqueue(next);
                }
            }
        }
    }
}
