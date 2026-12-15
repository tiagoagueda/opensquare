using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The curve limits a city import holds railways to (issue #1116), beside the roads'
    /// (<see cref="WithImportCurve{T}"/>). Track that exists is not refused as the track tool
    /// refuses new open line: a station, yard or siding track, or one signed slow, keeps to
    /// what its speed needs (<see cref="ImportCurves.RailLeastRadius"/>), and a turnout's short
    /// piece is judged by its mean radius (<see cref="ImportCurves.MeanRadius"/>), not by the
    /// kink its few OSM points make. The player's track tool never does this. Also OSM's crossovers,
    /// laid as two-switch diagonals, and the room a junction gives a crossover's diagonal.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        // The least radius of the imported track being built, and whether it is a turnout's piece (issue #1116).
        static (float least, bool turnout)? s_ImportRail;

        /// <summary>Runs <paramref name="build"/> holding an imported piece of track to <paramref name="leastRadius"/>, read as a turnout's piece when <paramref name="turnout"/>.</summary>
        public static T WithImportRailCurve<T>(float leastRadius, bool turnout, System.Func<T> build)
        {
            (float, bool)? was = s_ImportRail;
            s_ImportRail = (leastRadius, turnout);
            try
            {
                return build();
            }
            finally
            {
                s_ImportRail = was;
            }
        }

        /// <summary>The import's limits on a railway curve (issue #1116), when one is being imported: a lower least radius, and a turnout's mean radius.</summary>
        static void ImportRailCurve(in Bezier3 curve, RoadPlan plan)
        {
            if (!s_ImportRail.HasValue) return;
            (float least, bool turnout) import = s_ImportRail.Value;
            plan.LeastRadius = System.Math.Min(plan.LeastRadius, import.least);
            if (!import.turnout) return;
            float mean = ImportCurves.MeanRadius(new System.Numerics.Vector2(curve.A.x, curve.A.z), new System.Numerics.Vector2(curve.B.x, curve.B.z),
                new System.Numerics.Vector2(curve.C.x, curve.C.z), new System.Numerics.Vector2(curve.D.x, curve.D.z));
            plan.Radius = System.Math.Max(plan.Radius, mean);
        }

        /// <summary>
        /// Lays the crossovers a batch of imported pieces marks (issue #1116,
        /// <see cref="Core.Roads.Osm.OsmStreetControl.Crossover"/>): at each such node, once the batch
        /// stands, the one diagonal its flags describe, from each track a train can arrive on to the
        /// track beside it on that side (<see cref="Core.Roads.Osm.ImportCrossovers"/>), as the lane
        /// connector joins them. The lane network lays it through two switches, and the node gets room
        /// for it (<see cref="CrossoverRoomAt"/>). The junction's own rules stay. Returns the crossovers laid.
        /// </summary>
        public static int LayImportedCrossovers(EntityManager em, IReadOnlyList<Core.Roads.Osm.OsmStreetPiece> pieces)
        {
            if (pieces == null) return 0;
            var places = new List<(float3 at, Core.Roads.Osm.OsmStreetControl flags)>();
            foreach (Core.Roads.Osm.OsmStreetPiece piece in pieces)
            {
                if (piece?.Profile?.Rail == null) continue;
                if ((piece.StartControl & Core.Roads.Osm.OsmStreetControl.Crossover) != 0) places.Add((new float3(piece.A.X, 0f, piece.A.Y), piece.StartControl));
                if ((piece.EndControl & Core.Roads.Osm.OsmStreetControl.Crossover) != 0) places.Add((new float3(piece.D.X, 0f, piece.D.Y), piece.EndControl));
            }

            if (places.Count == 0) return 0;
            var nodes = new List<Entity>();
            var flags = new List<Core.Roads.Osm.OsmStreetControl>();
            foreach ((float3 p, Core.Roads.Osm.OsmStreetControl f) in places)
            {
                Entity node = FindNode(em, p, 1f);
                if (node == Entity.Null) continue;
                int k = nodes.IndexOf(node);
                if (k < 0)
                {
                    nodes.Add(node);
                    flags.Add(f);
                }
                else
                {
                    flags[k] |= f;
                }
            }

            if (nodes.Count == 0) return 0;
            NetworkInput input = LaneNetworkSystem.ReadInput(em, out Entity[] segments, out Entity[] nodeEntities);
            var touched = new HashSet<Entity>();
            int laid = 0;
            var any = new[] { LaneRule.Connect(LaneRule.Any, LaneRule.Any, LaneRule.Any, LaneRule.Any) };
            for (int i = 0; i < nodes.Count; i++)
            {
                Entity node = nodes[i];
                int n = System.Array.IndexOf(nodeEntities, node);
                if (n < 0) continue;
                List<LaneRule> had = input.Nodes[n].Junction?.LaneRules;
                List<Core.Roads.Osm.TrackLink> possible = TrackLinksAt(input, n, any);
                List<Core.Roads.Osm.TrackLink> game = TrackLinksAt(input, n, had);
                List<LaneRule> added = Core.Roads.Osm.ImportCrossovers.Rules(possible, game, flags[i]);
                if (added.Count == 0) continue;
                var rules = new List<LaneRule>();
                if (had != null) rules.AddRange(had);
                foreach (LaneRule rule in added)
                {
                    if (!rules.Contains(rule)) rules.Add(rule);
                }

                if (rules.Count > LaneConnections.MaxRules) continue;
                if (em.HasBuffer<JunctionLaneRule>(node)) em.RemoveComponent<JunctionLaneRule>(node);
                DynamicBuffer<JunctionLaneRule> buffer = em.AddBuffer<JunctionLaneRule>(node);
                foreach (LaneRule rule in rules) buffer.Add(LaneConnectionEditor.ToElement(rule, segments));
                touched.Add(node);
                laid++;
            }

            if (touched.Count > 0) Touch(em, touched); // the junction shapes again: room for the diagonals
            return laid;
        }

        /// <summary>
        /// The railway track turns the lane network would lay at a node with these lane rules (issue
        /// #1116), each with where its tracks lie across the line, metres right of the train's travel,
        /// by <paramref name="input"/>'s segment indices.
        /// </summary>
        static List<Core.Roads.Osm.TrackLink> TrackLinksAt(NetworkInput input, int node, IReadOnlyList<LaneRule> rules)
        {
            var links = new List<Core.Roads.Osm.TrackLink>();
            NetworkInput local = LaneNetworkBuilder.JunctionOnly(input, node, rules, out int[] map);
            LaneNetwork network = LaneNetworkBuilder.Build(local);
            if (network.Junctions == null || network.Junctions.Length == 0) return links;
            NetJunction junction = network.Junctions[0];
            float3 centre = local.Nodes[0].Position;
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
            {
                NetTurn turn = network.Turns[t];
                NetLane from = network.Lanes[turn.From], to = network.Lanes[turn.To];
                if (from.Type != LaneType.Rail || to.Type != LaneType.Rail || from.Segment == to.Segment) continue;
                float2 d0 = math.normalizesafe(turn.Curve.Direction(0f).xz), d1 = math.normalizesafe(turn.Curve.Direction(1f).xz);
                links.Add(new Core.Roads.Osm.TrackLink
                {
                    FromSegment = map[from.Segment],
                    FromLane = from.Index,
                    ToSegment = map[to.Segment],
                    ToLane = to.Index,
                    FromLateral = math.dot(turn.Curve.A.xz - centre.xz, new float2(d0.y, -d0.x)),
                    ToLateral = math.dot(turn.Curve.D.xz - centre.xz, new float2(d1.y, -d1.x)),
                    Travel = new System.Numerics.Vector2(d0.x, d0.y),
                });
            }

            return links;
        }

        /// <summary>
        /// How far a railway arm at <paramref name="node"/> is cut back for a crossover's diagonal
        /// through it (#1116), metres; 0 for none. A lane rule joining a track to one beside it beyond
        /// the node (an imported crossover, or one the player lays with the lane connector) is laid by
        /// the lane network as an S between the tracks: half its length,
        /// <see cref="Core.Rail.RailSwitches.CrossoverLength"/>, on each side, for the junction's chosen
        /// switch or the line's own, so both switches keep their radius.
        /// </summary>
        static float CrossoverRoomAt(EntityManager em, Entity node, Entity segment)
        {
            if (!em.HasBuffer<JunctionLaneRule>(node) || TrackJunctionRoom.RadiusOf(em, segment) <= 0f)
            {
                return 0f;
            }

            float step = 0f, radius = 0f;
            DynamicBuffer<JunctionLaneRule> rules = em.GetBuffer<JunctionLaneRule>(node, isReadOnly: true);
            for (int i = 0; i < rules.Length; i++)
            {
                JunctionLaneRule rule = rules[i];
                if (rule.Kind != LaneRuleKind.Connect || rule.FromLane == JunctionLaneRule.AnyLane || rule.ToLane == JunctionLaneRule.AnyLane ||
                    rule.FromSegment == rule.ToSegment || (rule.FromSegment != segment && rule.ToSegment != segment) ||
                    !em.Exists(rule.FromSegment) || !em.Exists(rule.ToSegment) ||
                    !em.HasComponent<RoadSegment>(rule.FromSegment) || !em.HasComponent<RoadSegment>(rule.ToSegment))
                {
                    continue;
                }

                RoadSegment from = em.GetComponentData<RoadSegment>(rule.FromSegment), to = em.GetComponentData<RoadSegment>(rule.ToSegment);
                float s = LaneNetworkBuilder.TrackStep(SegmentCrossSection.Read(em, rule.FromSegment), rule.FromLane, from.End == node,
                    SegmentCrossSection.Read(em, rule.ToSegment), rule.ToLane, to.Start == node);
                if (s < 0.5f) continue;
                step = math.max(step, s);
                radius = math.max(radius, math.max(TrackJunctionRoom.SwitchRadiusOf(em, rule.FromSegment), TrackJunctionRoom.SwitchRadiusOf(em, rule.ToSegment)));
            }

            if (step <= 0f)
            {
                return 0f;
            }

            byte chosen = JunctionEditor.Get(em, node).SwitchSize;
            if (chosen > 0 && Core.Rail.RailSwitches.Of(chosen) is Core.Rail.SwitchSize size && !size.Tram) radius = size.Radius;
            return Core.Rail.RailSwitches.CrossoverLength(step, radius) * 0.5f;
        }

        /// <summary>
        /// Whether railway drawn to or from <paramref name="at"/> would branch off track there (#1147):
        /// it ends at a node where two or more railway arms already meet, or part-way along a railway.
        /// The track tool then sets the switch size the player chose on that junction.
        /// </summary>
        public static bool BranchesOffTrack(EntityManager em, float3 at)
        {
            Entity node = FindNode(em, at, s_EndpointSnap);
            if (node != Entity.Null)
            {
                if (!em.HasBuffer<NodeSegment>(node)) return false;
                int rail = 0;
                DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                for (int i = 0; i < arms.Length; i++)
                {
                    if (TrackJunctionRoom.RadiusOf(em, arms[i].Segment) > 0f) rail++;
                }

                return rail >= 2;
            }

            Entity segment = FindSegment(em, at, s_EndpointSnap, out float t);
            return segment != Entity.Null && t > 0.001f && t < 0.999f && TrackJunctionRoom.RadiusOf(em, segment) > 0f;
        }
    }
}
