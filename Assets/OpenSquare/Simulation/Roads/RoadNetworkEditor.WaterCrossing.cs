using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// A bridge over wide water as one crossing (#1765): the pieces already built on past a joint with two arms, and, from
    /// an end in the air, the water straight ahead, count for the channel and headroom of a new piece; and a road drawn over
    /// it in one stroke may climb over the channel and come down again (<see cref="BridgeCrest"/>).
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>How far a crossing is followed past a new road's end, metres: three times the widest class of water (<see cref="BridgeRules.Navigation"/>), so its class is known.</summary>
        const float CrossingReach = 3000f;

        /// <summary>The crossing the pieces being planned or built are part of, or null: each then reads the water under it alone.</summary>
        static WaterCrossing s_Crossing;

        /// <summary>The water a new road crosses, with what is built past its ends; null where it crosses none, or for a city import (built as mapped, piece by piece).</summary>
        static WaterCrossing CrossingOf(EntityManager em, TerrainMap map, in Bezier3 curve, Entity startNode, Entity startSplit, Entity endNode, Entity endSplit)
        {
            if (map == null || ImportsAsMapped) return null;
            float3[] own = RoadGrading.CurveProfile(curve);
            bool wet = false;
            foreach (float3 p in own) wet |= map.IsWater(p.xz);
            if (!wet) return null;
            var points = new List<float3>();
            if (startSplit == Entity.Null) Onward(em, map, startNode, own[0], -curve.Direction(0f), points);
            points.Reverse();
            points.AddRange(own);
            if (endSplit == Entity.Null) Onward(em, map, endNode, own[own.Length - 1], curve.Direction(1f), points);

            // High over everything, so all the water under it counts whatever the road's own height.
            var line = new float3[points.Count];
            var at = new List<(float x, float z)>(points.Count);
            for (int i = 0; i < line.Length; i++)
            {
                line[i] = new float3(points[i].x, 1e5f, points[i].z);
                at.Add((points[i].x, points[i].z));
            }

            return new WaterCrossing(at, new BridgePath(line).Stations(map), BridgeRules.Current);
        }

        /// <summary>
        /// Adds the way a crossing goes on past a road's end that stands in water, outwards: along the bridges built there, through
        /// joints with two arms, and from a free end straight ahead, until it comes to land.
        /// </summary>
        static void Onward(EntityManager em, TerrainMap map, Entity node, float3 from, float3 direction, List<float3> points)
        {
            float gone = 0f;
            Entity came = Entity.Null;
            while (node != Entity.Null && map.IsWater(from.xz) && gone < CrossingReach)
            {
                Entity next = Entity.Null;
                int others = 0;
                foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
                {
                    if (s.Segment == came || !em.Exists(s.Segment)) continue;
                    others++;
                    next = s.Segment;
                }

                if (others > 1) return; // a junction: a support of its own
                if (others == 0) break;
                RoadSegment data = em.GetComponentData<RoadSegment>(next);
                if (!data.Vertical.Elevates()) return;
                float3[] along = RoadGrading.CurveProfile(data.Curve);
                bool forward = data.Start == node;
                for (int k = 1; k < along.Length; k++) points.Add(along[forward ? k : along.Length - 1 - k]);
                direction = forward ? data.Curve.Direction(1f) : -data.Curve.Direction(0f);
                from = forward ? data.Curve.D : data.Curve.A;
                node = forward ? data.End : data.Start;
                came = next;
                gone += data.Length;
            }

            float3 step = math.normalizesafe(new float3(direction.x, 0f, direction.z)) * RoadGrading.Step;
            if (math.lengthsq(step) == 0f) return;
            for (; map.IsWater(from.xz) && gone < CrossingReach && map.Definition.Contains((from + step).xz); gone += RoadGrading.Step)
            {
                from += step;
                points.Add(from);
            }
        }

        /// <summary>The water under a piece of the crossing being planned or built, or null for a piece on its own.</summary>
        static List<BridgeObstacle> WaterUnder(WaterCrossing crossing, BridgePath path)
        {
            if (crossing == null || path.Points.Length < 2) return null;
            float3 a = path.Points[0], b = path.Points[path.Points.Length - 1];
            return crossing.On(a.x, a.z, b.x, b.z, path.Length, BridgeRules.Current.PierMargin);
        }

        /// <summary>
        /// The bends that take a road over a channel its straight line is too low for (<see cref="RoadShape.Crest"/>), kept with a
        /// path's under a street (<see cref="RoadPlan.Underpass"/>), so its crossings are judged at the heights it really has.
        /// </summary>
        static void PlanCrest(RoadPlan plan, TerrainMap map, in Bezier3 curve, CrossSection section, RoadVerticalMode mode)
        {
            if (!plan.Shape.Crest || plan.Water == null || map == null || !Bridged(mode) || mode.Tunnels() || plan.Underpass.Count > 0) return;
            var path = new BridgePath(RoadGrading.CurveProfile(curve));
            var profile = new float3[path.Points.Length];
            for (int k = 0; k < profile.Length; k++)
            {
                profile[k] = path.Points[k];
                profile[k].y = math.lerp(curve.A.y, curve.D.y, path.Along[k] / math.max(1e-3f, path.Length));
            }

            path = new BridgePath(profile);
            float grade = math.min(plan.MaxGrade, MaxGradeOf(section, bridged: true));
            foreach ((float along, float height) in BridgeCrest.Plan(path.Stations(map), WaterUnder(plan.Water, path), section.HalfWidth * 2f, plan.Shape.Bridge, grade, RoadSpec.MinSegmentLength + 1f))
            {
                plan.Underpass.Add((path.TAt(along), height));
                plan.Crest = true;
            }
        }
    }
}
