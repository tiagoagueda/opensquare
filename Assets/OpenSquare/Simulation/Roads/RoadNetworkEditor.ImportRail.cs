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
    /// kink its few OSM points make. The player's track tool never does this.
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
        /// stands, each track is joined to the track beside it beyond the node
        /// (<see cref="Core.Roads.Osm.ImportCrossovers"/>), as the lane connector joins them. The
        /// junction's own rules stay. Returns the crossovers laid.
        /// </summary>
        public static int LayImportedCrossovers(EntityManager em, IReadOnlyList<Core.Roads.Osm.OsmStreetPiece> pieces)
        {
            if (pieces == null) return 0;
            var places = new List<float3>();
            foreach (Core.Roads.Osm.OsmStreetPiece piece in pieces)
            {
                if (piece?.Profile?.Rail == null) continue;
                if ((piece.StartControl & Core.Roads.Osm.OsmStreetControl.Crossover) != 0) places.Add(new float3(piece.A.X, 0f, piece.A.Y));
                if ((piece.EndControl & Core.Roads.Osm.OsmStreetControl.Crossover) != 0) places.Add(new float3(piece.D.X, 0f, piece.D.Y));
            }

            if (places.Count == 0) return 0;
            var nodes = new List<Entity>();
            foreach (float3 p in places)
            {
                Entity node = FindNode(em, p, 1f);
                if (node != Entity.Null && !nodes.Contains(node)) nodes.Add(node);
            }

            if (nodes.Count == 0) return 0;
            NetworkInput input = LaneNetworkSystem.ReadInput(em, out Entity[] segments, out Entity[] nodeEntities);
            var touched = new HashSet<Entity>();
            int laid = 0;
            foreach (Entity node in nodes)
            {
                int n = System.Array.IndexOf(nodeEntities, node);
                if (n < 0) continue;
                List<LaneRule> had = input.Nodes[n].Junction?.LaneRules;
                List<LaneLink> possible = LaneNetworkBuilder.PossibleConnectionsAt(input, n);
                List<LaneLink> game = LaneNetworkBuilder.ConnectionsAt(input, n, had, out _);
                List<LaneRule> added = Core.Roads.Osm.ImportCrossovers.Rules(possible, game);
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

            if (touched.Count > 0) Touch(em, touched);
            return laid;
        }
    }
}
