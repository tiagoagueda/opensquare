using System.Collections.Generic;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// What goes along when the ground is moved on purpose (issue #1808), once
    /// <see cref="GroundStanding.Judge"/> allowed it: roads and tracks, poles,
    /// and trees that do not survive it. Free, like the settling after a
    /// disaster (<see cref="GroundSettling"/>); unlike it nothing is wrecked,
    /// for what would be is refused.
    /// </summary>
    public static partial class StandingOnGround
    {
        /// <summary>A tree is uprooted or buried where one step moves its ground further than this, metres.</summary>
        const float TreeTakesM = GroundMoveRules.TreeM;

        /// <summary>How uneven a road's bed may lie before it is levelled again, metres.</summary>
        const float BedM = 0.05f;

        /// <param name="standing">What <see cref="Near"/> gathered before the ground moved.</param>
        /// <param name="slopes">Whether ground beside a road is graded down to it; false for works whose own shape begins there (a canal's bank).</param>
        public static void Follow(EntityManager em, GroundStanding standing, MovedGround moved, bool slopes = true)
        {
            if (moved == null || moved.None) return;
            FollowRoads(em, standing, moved, slopes);
            FollowPoles(em, moved);
            FollowForest(moved);
        }

        static void FollowRoads(EntityManager em, GroundStanding standing, MovedGround moved, bool slopes)
        {
            var touched = new HashSet<Entity>();
            var nodes = new HashSet<Entity>();
            var beds = new List<RoadOnGround>();
            foreach (RoadOnGround road in standing.Roads)
            {
                if (road.Fixed || !(road.Owner is Entity e) || !em.Exists(e)) continue;
                if (UnderMoved(road, moved)) beds.Add(road);
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                bool ends = Raise(em, s.Start, moved, nodes) | Raise(em, s.End, moved, nodes);
                Bezier3 curve = s.Curve;
                float b = road.EvenGrade ? 0f : moved.At(curve.B.x, curve.B.z), c = road.EvenGrade ? 0f : moved.At(curve.C.x, curve.C.z);
                if (!ends && math.abs(b) <= GroundStanding.MovesM && math.abs(c) <= GroundStanding.MovesM) continue;
                if (road.EvenGrade)
                {
                    float a = moved.At(curve.A.x, curve.A.z), d = moved.At(curve.D.x, curve.D.z);
                    b = a + (d - a) / 3f; // an even grade stays one
                    c = a + (d - a) * 2f / 3f;
                }

                if (em.Exists(s.Start)) curve.A = em.GetComponentData<RoadNode>(s.Start).Position;
                if (em.Exists(s.End)) curve.D = em.GetComponentData<RoadNode>(s.End).Position;
                curve.B.y += b;
                curve.C.y += c;
                s.Curve = curve;
                s.Length = curve.Length();
                em.SetComponentData(e, s);
                touched.Add(s.Start);
                touched.Add(s.End);
            }

            touched.Remove(Entity.Null);
            foreach (RoadOnGround road in beds) Level(standing, road, moved, slopes);
            if (touched.Count > 0) RoadNetworkEditor.Touch(em, touched);
        }

        /// <summary>Moves a node with its ground, once; true when it moved.</summary>
        static bool Raise(EntityManager em, Entity node, MovedGround moved, HashSet<Entity> done)
        {
            if (node == Entity.Null || !em.Exists(node)) return false;
            RoadNode n = em.GetComponentData<RoadNode>(node);
            float m = moved.At(n.Position.x, n.Position.z);
            if (math.abs(m) <= GroundStanding.MovesM) return false;
            if (!done.Add(node)) return true;
            n.Position.y += m;
            em.SetComponentData(node, n);
            return true;
        }

        static bool UnderMoved(RoadOnGround r, MovedGround moved)
        {
            for (int k = 0; k < r.Xs.Length; k++)
            {
                if (Moved(r, k, moved)) return true;
            }

            return false;
        }

        static bool Moved(RoadOnGround r, int k, MovedGround moved)
        {
            float2 side = Side(r, k) * r.HalfWidth;
            float x = r.Xs[k], z = r.Zs[k];
            return math.abs(moved.At(x, z)) > GroundStanding.MovesM || math.abs(moved.At(x + side.x, z + side.y)) > GroundStanding.MovesM ||
                   math.abs(moved.At(x - side.x, z - side.y)) > GroundStanding.MovesM || math.abs(GroundStanding.RoadMove(r, k, moved)) > GroundStanding.MovesM;
        }

        static float2 Side(RoadOnGround r, int k)
        {
            int p = math.max(0, k - 1), q = math.min(r.Xs.Length - 1, k + 1);
            float2 d = math.normalizesafe(new float2(r.Xs[q] - r.Xs[p], r.Zs[q] - r.Zs[p]), new float2(0f, 1f));
            return new float2(-d.y, d.x);
        }

        /// <summary>
        /// Levels a road's bed again across its width, at its new height, and
        /// with <paramref name="slopes"/> the cutting or embankment beside it; not
        /// under what stands there. In stretches, so a long road costs its strip.
        /// </summary>
        static void Level(GroundStanding standing, RoadOnGround r, MovedGround moved, bool slopes)
        {
            const int stretch = 8;
            const float besideM = 12f;
            TerrainMap map = MapSession.Current;
            int spacing = map != null ? Terraformer.GradingSpacing(map) : 0;
            if (spacing <= 0) return; // the map's own cells are as fine as a road is graded: it lies on them as they are
            int last = r.Xs.Length - 1;
            var ys = new float[last + 1];
            for (int k = 0; k <= last; k++) ys[k] = r.EvenGrade ? r.Ys[k] + GroundStanding.RoadMove(r, k, moved) : map.HeightAt(new float2(r.Xs[k], r.Zs[k]));
            float reach = r.HalfWidth + (slopes ? besideM : 0f);
            for (int from = 0; from < last; from += stretch)
            {
                int to = math.min(last, from + stretch);
                bool any = false;
                var area = new float4(r.Xs[from], r.Zs[from], r.Xs[from], r.Zs[from]);
                for (int k = from; k <= to; k++)
                {
                    any |= Moved(r, k, moved);
                    area.xy = math.min(area.xy, new float2(r.Xs[k], r.Zs[k]));
                    area.zw = math.max(area.zw, new float2(r.Xs[k], r.Zs[k]));
                }

                if (!any) continue;
                area += new float4(-reach, -reach, reach, reach);
                int first = from, end = to;
                Terraformer.GradeDetail(map, area, spacing, (p, ground) =>
                {
                    float best = float.MaxValue, level = 0f, past = 0f;
                    for (int k = first + 1; k <= end; k++)
                    {
                        float d = CorridorShape.Locate(p.x, p.y, r.Xs[k - 1], r.Zs[k - 1], r.Xs[k], r.Zs[k], k == 1, k == last, out float t, out float beyond, out _);
                        if (d >= best) continue;
                        best = d;
                        past = beyond;
                        level = math.lerp(ys[k - 1], ys[k], t);
                    }

                    if (best > reach || past > 0f) return ground;
                    float slack = BedM + CorridorShape.Slack(best, best, 0f, r.HalfWidth);
                    return math.abs(ground - level) <= slack || standing.StandsAt(p.x, p.y) ? ground : CorridorShape.Height(ground, level, slack - BedM, false, 0f);
                }, TerraformContext.ScenarioEditor); // the price of the works was asked for the ground they move
            }
        }

        static void FollowPoles(EntityManager em, MovedGround moved)
        {
            bool any = false;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<UtilityPoint>()))
            using (NativeArray<Entity> points = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in points) // each by itself, so in any order
                {
                    UtilityPoint p = em.GetComponentData<UtilityPoint>(e);
                    if (p.Facility != Entity.Null && em.Exists(p.Facility)) continue; // stands on its facility's ground, which stays
                    float m = moved.At(p.Position.x, p.Position.z);
                    if (math.abs(m) <= GroundStanding.MovesM) continue;
                    p.Position.y += m;
                    em.SetComponentData(e, p);
                    any = true;
                }
            }

            if (any) GroundSettling.BumpUtilities(em);
        }

        static void FollowForest(MovedGround moved)
        {
            ForestStands stands = ForestrySession.Current;
            if (stands == null) return;
            bool any = false;
            for (int j = 0; j < stands.CellsZ; j++)
            {
                float z = stands.CentreZ(j);
                if (z < moved.MinZ || z > moved.MaxZ) continue;
                for (int i = 0; i < stands.CellsX; i++)
                {
                    float x = stands.CentreX(i);
                    if (math.abs(moved.At(x, z)) > TreeTakesM && stands.BurnAt(x, z, 1.0) > 0) any = true;
                }
            }

            if (any) stands.CanopyChanged();
        }
    }
}
