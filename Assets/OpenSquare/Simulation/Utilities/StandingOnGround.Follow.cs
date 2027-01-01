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

        /// <param name="standing">What <see cref="Near"/> gathered before the ground moved.</param>
        /// <param name="slopes">Whether ground beside a road is graded down to it; false for works whose own shape begins there (a canal's bank).</param>
        /// <param name="spared">Plots whose ground is not graded either, or null: then what stands there, without its plot.</param>
        public static void Follow(EntityManager em, GroundStanding standing, MovedGround moved, bool slopes = true, SparedGround spared = null)
        {
            if (moved == null || moved.None) return;
            // A pole goes as far as its ground really does: by the works, and by what is then graded back to a road.
            List<(Entity e, float ground)> poles = PolesNear(em, standing, moved);
            FollowRoads(em, standing, moved, slopes, spared);
            FollowPoles(em, poles, moved);
            FollowForest(moved);
        }

        static void FollowRoads(EntityManager em, GroundStanding standing, MovedGround moved, bool slopes, SparedGround spared)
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
            foreach (RoadOnGround road in beds) Level(standing, road, moved, slopes, spared);
            if (touched.Count == 0) return;

            // Only heights changed: the kept index of where roads lie is still right for the brush's next step.
            RoadNetworkEditor.WithSpatialIndex(em, () =>
            {
                RoadNetworkEditor.Touch(em, touched);
                return true;
            }, keep: true);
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
                if (RoadBed.Moved(r, k, moved)) return true;
            }

            return false;
        }

        /// <summary>
        /// Levels a road's bed again across its width, at its new height, and
        /// with <paramref name="slopes"/> the cutting or embankment beside it; not
        /// under what stands there. In stretches, so a long road costs its strip.
        /// </summary>
        static void Level(GroundStanding standing, RoadOnGround r, MovedGround moved, bool slopes, SparedGround spared)
        {
            TerrainMap map = MapSession.Current;
            int spacing = map != null ? Terraformer.GradingSpacing(map) : 0;
            if (spacing <= 0) return; // the map's own cells are as fine as a road is graded: it lies on them as they are
            var ys = new float[r.Xs.Length];
            for (int k = 0; k < ys.Length; k++) ys[k] = r.EvenGrade ? r.Ys[k] + GroundStanding.RoadMove(r, k, moved) : map.HeightAt(new float2(r.Xs[k], r.Zs[k]));
            float reach = r.HalfWidth + (slopes ? RoadBed.BesideM : 0f), margin = TerrainDetail.Metres(spacing);
            foreach (RoadBed.Piece piece in RoadBed.Pieces(r, moved, reach))
            {
                RoadBed.Piece at = piece;
                Terraformer.GradeDetail(map, new float4(at.MinX, at.MinZ, at.MaxX, at.MaxZ), spacing, (p, ground) =>
                {
                    float height = RoadBed.Height(r, ys, at, p.x, p.y, ground, reach);
                    return height == ground || standing.StandsNear(p.x, p.y, margin) || spared != null && spared.OnPlot(p.x, p.y, SparedGround.ReachOf(margin)) ? ground : height; // a sample beside a house moves some of its ground too
                }, TerraformContext.ScenarioEditor); // the price of the works was asked for the ground they move
            }
        }

        /// <summary>The poles and pipe ends where ground may move, with the ground's height once the works are done and no road is graded yet.</summary>
        static List<(Entity e, float ground)> PolesNear(EntityManager em, GroundStanding standing, MovedGround moved)
        {
            var poles = new List<(Entity, float)>();
            TerrainMap map = MapSession.Current;
            if (map == null) return poles;
            float4 area = Bounds(moved);
            foreach (RoadOnGround r in standing.Roads)
            {
                if (r.Fixed) continue;
                foreach (RoadBed.Piece p in RoadBed.Pieces(r, moved, r.HalfWidth + RoadBed.BesideM))
                {
                    area.xy = math.min(area.xy, new float2(p.MinX, p.MinZ));
                    area.zw = math.max(area.zw, new float2(p.MaxX, p.MaxZ));
                }
            }

            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<UtilityPoint>());
            using NativeArray<Entity> points = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in points) // each by itself, so in any order
            {
                UtilityPoint p = em.GetComponentData<UtilityPoint>(e);
                float2 at = p.Position.xz;
                if (at.x < area.x || at.y < area.y || at.x > area.z || at.y > area.w) continue;
                if (p.Facility != Entity.Null && em.Exists(p.Facility)) continue; // stands on its facility's ground, which stays
                poles.Add((e, map.HeightAt(at)));
            }

            return poles;
        }

        static void FollowPoles(EntityManager em, List<(Entity e, float ground)> poles, MovedGround moved)
        {
            bool any = false;
            foreach ((Entity e, float ground) in poles)
            {
                UtilityPoint p = em.GetComponentData<UtilityPoint>(e);
                float m = moved.At(p.Position.x, p.Position.z) + MapSession.Current.HeightAt(p.Position.xz) - ground;
                if (math.abs(m) <= GroundStanding.MovesM) continue;
                p.Position.y += m;
                em.SetComponentData(e, p);
                any = true;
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
