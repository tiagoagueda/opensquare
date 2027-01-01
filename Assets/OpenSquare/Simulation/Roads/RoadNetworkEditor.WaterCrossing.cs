using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// A bridge over wide water as one crossing (#1765): the pieces already built on past a joint with two arms, and, from
    /// an end in the air, the water straight ahead, count for the channel and headroom of a new piece; and a road drawn over
    /// it in one stroke may climb over the channel, or over a road, a railway or a building, and come down again (<see cref="BridgeCrest"/>).
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>How far a crossing is followed past a new road's end, metres: three times the widest class of water (<see cref="BridgeRules.Navigation"/>), so its class is known.</summary>
        const float CrossingReach = 3000f;

        /// <summary>The crossing the pieces being planned or built are part of, or null: each then reads the water under it alone.</summary>
        static WaterCrossing s_Crossing;

        /// <summary>
        /// The water a new road crosses, with what is built past its ends; null where it crosses none, or for a city import (built as
        /// mapped, piece by piece). The bridges it goes on from are added to <paramref name="built"/>. For a road that stands,
        /// <paramref name="self"/> is that road: the crossing goes on past its ends, not back along it.
        /// </summary>
        static WaterCrossing CrossingOf(EntityManager em, TerrainMap map, in Bezier3 curve, Entity startNode, Entity startSplit, Entity endNode, Entity endSplit,
            List<Entity> built = null, Entity self = default)
        {
            if (map == null || ImportsAsMapped) return null;
            float3[] own = RoadGrading.CurveProfile(curve);
            bool wet = false;
            foreach (float3 p in own) wet |= map.IsWater(p.xz);
            if (!wet) return null;
            var points = new List<float3>();
            if (startSplit == Entity.Null) Onward(em, map, startNode, own[0], -curve.Direction(0f), points, built, self);
            points.Reverse();
            points.AddRange(own);
            if (endSplit == Entity.Null) Onward(em, map, endNode, own[own.Length - 1], curve.Direction(1f), points, built, self);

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
        /// joints with two arms, and from a free end straight ahead, until it comes to land. <paramref name="came"/> is the road it comes from, when that stands already.
        /// </summary>
        static void Onward(EntityManager em, TerrainMap map, Entity node, float3 from, float3 direction, List<float3> points, List<Entity> built, Entity came)
        {
            float gone = 0f;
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
                built?.Add(next);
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

        /// <summary>
        /// Whether a crossing asks more of the bridges it goes on from than they were built for (#1765): each is looked at
        /// under the water as it was and under the whole crossing, and only what is new counts. Nothing built is changed or billed.
        /// </summary>
        static bool RaisesRiver(EntityManager em, TerrainMap map, WaterCrossing whole, List<Entity> built)
        {
            if (whole == null || built == null) return false;
            foreach (Entity segment in built)
            {
                if (KeptBridges.Of(em, segment) is var spans && (!spans.IsCreated || spans.Length == 0)) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                var path = new BridgePath(RoadGrading.CurveProfile(data.Curve));
                BridgeStation[] stations = path.Stations(map);
                BridgeDesign design = BuiltDesign(em, segment, path);
                WaterCrossing was = CrossingOf(em, map, data.Curve, data.Start, Entity.Null, data.End, Entity.Null, self: segment);
                List<BridgeIssue> now = BridgeDesigner.Recheck(stations, WaterUnder(was, path) ?? new List<BridgeObstacle>(), design);
                foreach (BridgeIssue issue in BridgeDesigner.Recheck(stations, WaterUnder(whole, path), design))
                {
                    if (!now.Exists(o => o.Kind == issue.Kind && o.Over == issue.Over && o.Short >= issue.Short - OverheadClearance.Tolerance)) return true;
                }
            }

            return false;
        }

        /// <summary>The water under a piece of the crossing being planned or built, or null for a piece on its own.</summary>
        static List<BridgeObstacle> WaterUnder(WaterCrossing crossing, BridgePath path)
        {
            if (crossing == null || path.Points.Length < 2) return null;
            float3 a = path.Points[0], b = path.Points[path.Points.Length - 1];
            return crossing.On(a.x, a.z, b.x, b.z, path.Length, BridgeRules.Current.PierMargin);
        }

        /// <summary>Times the line of a crest is looked at again for what lies under it at its new height.</summary>
        const int CrestRounds = 5;

        /// <summary>
        /// The bends that take a road, railway or path over what its straight line is too low for (<see cref="RoadShape.Crest"/>): a
        /// channel, a building or a line under its bridge, and the roads and railways it may neither meet on the level nor pass
        /// at its height. Roads on its level are still met there. Kept with a path's under a street
        /// (<see cref="RoadPlan.Underpass"/>), so its crossings are judged at the heights it really has.
        /// </summary>
        static void PlanCrest(EntityManager em, RoadPlan plan, TerrainMap map, in Bezier3 curve, CrossSection section, RoadVerticalMode mode,
            List<(Entity segment, float tOnSegment, float tOnRoad, float3 point)> crossings)
        {
            if (!plan.Shape.Crest || map == null || !Bridged(mode) || mode.Tunnels() || plan.Underpass.Count > 0) return;
            float3[] drawn = RoadGrading.CurveProfile(curve);
            BridgePath straight = Risen(drawn, new List<(float along, float height)>(), curve.A.y, curve.D.y), path = straight;
            BridgeStation[] stations = straight.Stations(map);
            GradeLimits limits = BridgeGrades(plan, section);
            float grade = plan.Shape.Tunnel.Ramps == RampSlope.Gentle ? limits.Gentle : limits.Normal, least = RoadSpec.MinSegmentLength + 1f;
            var over = new HashSet<int>(); // the crossings it must pass over
            var bends = new List<(float along, float height)>();
            for (int round = 0; round < CrestRounds; round++)
            {
                var joints = new List<float>();
                for (int i = 0; i < crossings.Count; i++)
                {
                    if (over.Contains(i)) continue;
                    var c = crossings[i];
                    float along = straight.AlongAt(c.tOnRoad), mine = path.PositionAt(along).y;
                    CrossingKind kind = DecideCrossing(em, c.segment, c.tOnSegment, c.tOnRoad, c.point, mine, mine, section, mode, plan.Shape.Tunnel, out float height, curve.Direction(c.tOnRoad));
                    if (kind == CrossingKind.Junction) joints.Add(along);
                    else if (kind != CrossingKind.Separate && mine >= height - RoadEngineering.JoinTolerance) over.Add(i); // one far above it is passed under, or not at all
                }

                float deckHalf = plan.BridgeWish.DeckHalf(section.HalfWidth, BridgeRules.Current);
                List<BridgeObstacle> obstacles = Obstacles(em, curve, path, deckHalf, Entity.Null, null, new List<RoadNear>());
                for (int i = 0; i < crossings.Count; i++)
                {
                    if (!over.Contains(i)) continue;
                    var c = crossings[i];
                    RoadSegment other = em.GetComponentData<RoadSegment>(c.segment);
                    CrossSection below = SegmentCrossSection.Read(em, c.segment);
                    float along = straight.AlongAt(c.tOnRoad), sine = math.max(0.3f, Sine(curve.Direction(c.tOnRoad), other.Curve.Direction(c.tOnSegment)));
                    float half = (KeptBridges.DeckHalf(em, c.segment, below.HalfWidth) + deckHalf * math.sqrt(math.max(0f, 1f - sine * sine))) / sine;
                    float top = RoadHeight(em, c.segment, other, c.tOnSegment) + math.max(ClearanceUnderNew(em, c.segment, below), StandsOver(em, c.segment, other, c.tOnSegment));
                    obstacles.Add(new BridgeObstacle(KindOf(below), along - half, along + half, top, noPiers: true));
                }

                if (WaterUnder(plan.Water, straight) is List<BridgeObstacle> water) obstacles.AddRange(water);

                // Over a channel by a fixed bridge first: one that opens for ships is the answer where it has no room to climb.
                BridgeWish still = plan.BridgeWish;
                still.MayOpen = false;
                List<(float along, float height)> next = BridgeCrest.Plan(stations, obstacles, deckHalf * 2f, still, grade, least, BridgeRules.Current, joints);
                if (next.Count == 0 && plan.BridgeWish.MayOpen) next = BridgeCrest.Plan(stations, obstacles, deckHalf * 2f, plan.BridgeWish, grade, least, BridgeRules.Current, joints);
                bool same = next.Count == bends.Count;
                for (int i = 0; same && i < next.Count; i++) same = math.abs(next[i].along - bends[i].along) < 0.05f && math.abs(next[i].height - bends[i].height) < 0.05f;
                bends = next;
                if (same || bends.Count == 0) break;
                path = Risen(drawn, bends, curve.A.y, curve.D.y);
            }

            foreach ((float along, float height) in bends)
            {
                plan.Underpass.Add((straight.TAt(along), height));
                plan.Crest = true;
            }
        }

        /// <summary>How steep the ramps to this line's bridges may be, and the gentle slope of what runs on it.</summary>
        static GradeLimits BridgeGrades(RoadPlan plan, CrossSection section) =>
            TunnelGrades.OnBridge(plan.Grades, math.min(plan.MaxGrade, MaxGradeOf(section, bridged: true)));

        /// <summary>
        /// A line drawn between the ground and a height, with a slope chosen (<see cref="TunnelWish.Ramps"/>, as for a tunnel's
        /// ramps): up at that slope, then level. Nothing where it climbs over something already (<see cref="PlanCrest"/>).
        /// </summary>
        static void PlanRise(RoadPlan plan, TerrainMap map, in Bezier3 curve, CrossSection section, RoadVerticalMode mode,
            List<(Entity segment, float tOnSegment, float tOnRoad, float3 point)> crossings)
        {
            if (plan.Shape.Tunnel.Ramps == RampSlope.Auto || map == null || !Bridged(mode) || mode.Tunnels() || plan.Underpass.Count > 0
                || ImportsAsMapped || s_AsItStood || s_AllowSystemLinks) return;
            float start = curve.A.y - map.HeightAt(curve.A.xz), end = curve.D.y - map.HeightAt(curve.D.xz);
            bool up = math.abs(start) < RoadEngineering.JoinTolerance && end >= RampFoot && curve.D.y > curve.A.y;
            bool down = math.abs(end) < RoadEngineering.JoinTolerance && start >= RampFoot && curve.A.y > curve.D.y;
            if (!up && !down) return;
            var arc = new ArcLength(curve);
            var joints = new List<float>();
            foreach (var c in crossings) joints.Add(arc.DistanceAt(c.tOnRoad));
            if (!TunnelGrades.RiseBend(BridgeGrades(plan, section), plan.Shape.Tunnel.Ramps, arc.Length, curve.A.y, curve.D.y, RoadSpec.MinSegmentLength + 1f, joints, out (float s, float height) bend)) return;
            plan.Underpass.Add((arc.TAt(bend.s), bend.height));
            plan.Crest = true;
        }

        /// <summary>A road's line at the heights its ends and the bends between them give it.</summary>
        static BridgePath Risen(float3[] line, List<(float along, float height)> bends, float startHeight, float endHeight)
        {
            float[] along = new BridgePath(line).Along;
            var points = new float3[line.Length];
            float length = along[along.Length - 1];
            int next = 0;
            (float s, float h) from = (0f, startHeight);
            for (int k = 0; k < points.Length; k++)
            {
                while (next < bends.Count && along[k] > bends[next].along)
                {
                    from = bends[next];
                    next++;
                }

                (float s, float h) to = next < bends.Count ? bends[next] : (length, endHeight);
                points[k] = line[k];
                points[k].y = math.lerp(from.h, to.h, math.saturate((along[k] - from.s) / math.max(1e-3f, to.s - from.s)));
            }

            return new BridgePath(points);
        }
    }
}
