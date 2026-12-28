using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The levels a new road's end can take where roads lie over each other (#1765). The road tool lists them, takes the
    /// one at the height it draws at and lets a key step through the others; what it chose goes with the road
    /// (<see cref="RoadShape.StartLevel"/>), and the end joins only what lies at that level. Roads built without one, by an
    /// import or a command, join the nearest in plan as before.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// The levels at <paramref name="p"/>, lowest first: the junctions and roads within the snap distance, one for each
        /// height, and a new end <paramref name="above"/> metres over the ground where none lies at that height.
        /// </summary>
        public static void LevelsAt(EntityManager em, float3 p, float above, List<RoadLevel> into)
        {
            into.Clear();
            var nearest = new List<float>();
            void Add(float3 at, float distance, bool ends)
            {
                int i = RoadLevels.At(into, at.y);
                var level = new RoadLevel { Height = at.y, X = at.x, Z = at.z, Joins = true, RoadEnds = ends };
                if (i < 0)
                {
                    into.Add(level);
                    nearest.Add(distance);
                }
                else if (distance < nearest[i])
                {
                    into[i] = level;
                    nearest[i] = distance;
                }
            }

            // Junctions before the roads between them, as an end snaps.
            foreach ((Entity _, float3 at, float distance, int arms) in NodesNear(em, p, RoadSpec.SnapRadius)) Add(at, distance, arms == 1);
            foreach ((Entity e, RoadSegment data) in SegmentsNear(em, new float4(p.x, p.z, p.x, p.z) + new float4(-1f, -1f, 1f, 1f) * RoadSpec.SnapRadius))
            {
                float t = data.Curve.ClosestT(p);
                float3 at = data.Curve.Position(t);
                float distance = math.sqrt(Bezier3.DistanceSqXZ(at, p));
                if (distance > RoadSpec.SnapRadius) continue;
                at.y = RoadHeight(em, e, data, t);
                bool start = t * data.Length < RoadSpec.SnapRadius, end = data.Length - t * data.Length < RoadSpec.SnapRadius;
                Entity node = start ? data.Start : end ? data.End : Entity.Null;
                if (node != Entity.Null) at = Position(em, node);
                Add(at, distance + RoadSpec.SnapRadius, node != Entity.Null && em.HasBuffer<NodeSegment>(node) && em.GetBuffer<NodeSegment>(node, isReadOnly: true).Length == 1);
            }

            float wanted = OnGround(p).y + above;
            if (RoadLevels.At(into, wanted) < 0) into.Add(new RoadLevel { Height = wanted, X = p.x, Z = p.z });
            into.Sort((x, y) => x.Height.CompareTo(y.Height));
        }

        /// <summary>The nodes within <paramref name="radius"/> of a point, in the city's order, with how many roads meet there.</summary>
        static List<(Entity node, float3 at, float distance, int arms)> NodesNear(EntityManager em, float3 p, float radius)
        {
            var near = new List<(Entity node, float3 at, float distance, int arms)>();
            void Try(Entity e)
            {
                float3 at = Position(em, e);
                float distance = math.sqrt(Bezier3.DistanceSqXZ(at, p));
                if (distance <= radius) near.Add((e, at, distance, em.HasBuffer<NodeSegment>(e) ? em.GetBuffer<NodeSegment>(e, isReadOnly: true).Length : 0));
            }

            if (Indexed(em))
            {
                var keys = new List<int>();
                s_NodeGrid.Query(p.x - radius - IndexPad, p.z - radius - IndexPad, p.x + radius + IndexPad, p.z + radius + IndexPad, keys);
                foreach (int key in keys)
                {
                    Entity e = s_NodeOf[key];
                    if (em.Exists(e) && em.HasComponent<RoadNode>(e)) Try(e);
                }
            }
            else
            {
                using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>());
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                foreach (Entity e in entities) Try(e);
            }

            near.Sort((x, y) => CompareOrder(em, x.node, y.node));
            return near;
        }

        /// <summary>The nearest node to <paramref name="p"/> at a level the player chose, or none.</summary>
        static Entity NodeAtLevel(EntityManager em, float3 p, float radius, float level)
        {
            Entity best = Entity.Null;
            float least = float.MaxValue;
            foreach ((Entity node, float3 at, float distance, int _) in NodesNear(em, p, radius))
            {
                if (math.abs(at.y - level) > RoadLevels.Apart || distance >= least) continue;
                least = distance;
                best = node;
            }

            return best;
        }

        /// <summary>The nearest road to <paramref name="p"/> at a level the player chose, or none.</summary>
        static Entity SegmentAtLevel(EntityManager em, float3 p, float radius, float level, out float t)
        {
            Entity best = Entity.Null;
            float least = float.MaxValue;
            t = 0f;
            foreach ((Entity e, RoadSegment data) in SegmentsNear(em, new float4(p.x - radius, p.z - radius, p.x + radius, p.z + radius)))
            {
                float at = data.Curve.ClosestT(p), distance = math.sqrt(Bezier3.DistanceSqXZ(data.Curve.Position(at), p));
                if (distance > radius || distance >= least || math.abs(RoadHeight(em, e, data, at) - level) > RoadLevels.Apart) continue;
                least = distance;
                best = e;
                t = at;
            }

            return best;
        }
    }
}
