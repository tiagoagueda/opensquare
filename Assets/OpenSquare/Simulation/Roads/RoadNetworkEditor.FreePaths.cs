using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>One piece of a freehand path as the road command builds it.</summary>
    public struct FreePathRoad
    {
        public Bezier3 Curve;
        public RoadVerticalMode Vertical;
        public RoadShape Shape;
    }

    /// <summary>Paths drawn freehand over water, roads and railways (#1765, <see cref="FreePathOver"/>).</summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>How high over the ground a path is laid to see everything it crosses, metres.</summary>
        const float HighOver = 2000f;

        /// <summary>
        /// The pieces of a path of <paramref name="section"/>, drawn as <paramref name="pieces"/> end to end, as they are to be
        /// built: on the ground, and on a bridge with its ramps over water, and over a road or railway that it cannot meet on
        /// the level, or a motorway or expressway; over every road and railway with <paramref name="overAll"/>. Its bridges
        /// are of the design <paramref name="ask"/> wants. <paramref name="slope"/>, when given, is what its ramps are built as, steps for
        /// a footbridge. <paramref name="reason"/> says why it cannot be (translated), or is null.
        /// </summary>
        public static List<FreePathRoad> PlanFreePath(EntityManager em, IReadOnlyList<Bezier3> pieces, CrossSection section, in BridgeAsk ask, bool overAll, TerraformContext context, out string reason,
            CrossSection slope = null)
        {
            reason = null;
            var roads = new List<FreePathRoad>();
            FreePathPlan plan = null;
            if (MapSession.HasMap && pieces.Count > 0) plan = Over(em, pieces, section, slope ?? section, ask, overAll, context, ref reason);
            if (reason != null) return roads;
            if (plan == null)
            {
                foreach (Bezier3 piece in pieces) roads.Add(new FreePathRoad { Curve = piece, Vertical = RoadVerticalMode.FollowTerrain });
                return roads;
            }

            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                FreePathPiece piece = plan.Pieces[i];
                var road = new FreePathRoad { Curve = piece.Curve, Vertical = RoadVerticalMode.FollowTerrain };
                if (piece.Raised)
                {
                    road.Vertical = RoadVerticalMode.ConstantSlopeElevated;
                    road.Shape = new RoadShape(ask.Style, Rise(piece.Curve.A, piece.StartHeight), Rise(piece.Curve.D, piece.EndHeight))
                    {
                        BridgeForm = ask.Form, Piers = ask.Pier, StartLevel = piece.StartHeight, EndLevel = piece.EndHeight,
                        BridgeAtStart = !piece.Crossing && i > 0 && plan.Pieces[i - 1].Crossing,
                        BridgeAtEnd = !piece.Crossing && i + 1 < plan.Pieces.Count && plan.Pieces[i + 1].Crossing,
                    };
                }

                roads.Add(road);
            }

            return roads;
        }

        static float Rise(float3 at, float height) => math.max(0f, height - MapSession.Current.HeightAt(at.xz));

        static FreePathPlan Over(EntityManager em, IReadOnlyList<Bezier3> pieces, CrossSection section, CrossSection slope, in BridgeAsk ask, bool overAll, TerraformContext context,
            ref string reason)
        {
            TerrainMap map = MapSession.Current;
            var ground = new List<float3>();
            foreach (Bezier3 piece in pieces)
            {
                float3[] profile = RoadGrading.CurveProfile(piece);
                for (int k = ground.Count == 0 ? 0 : 1; k < profile.Length; k++) ground.Add(new float3(profile[k].x, map.HeightAt(profile[k].xz), profile[k].z));
            }

            var path = new BridgePath(ground.ToArray());
            if (path.Length <= 0f) return null;
            BridgeStation[] stations = path.Stations(map);
            var water = new List<BridgeObstacle>();
            BridgeDesigner.AddWater(stations, BridgeRules.Current, water);
            (List<BridgeObstacle> must, List<BridgeObstacle> may) = RoadsAcross(em, path, section, overAll);
            must.AddRange(water);
            if (must.Count + may.Count == 0) return null;
            int year = context == TerraformContext.ScenarioEditor ? 0 : Utilities.UtilityEditor.GameYear(em) ?? 0;
            BridgeWish wish = ask.Wish(BridgeTraffic.Of(section), year);
            float grade = MaxGradeOf(slope, bridged: true) * 0.98f, least = RoadSpec.MinSegmentLength + 1f; // a curve is a little shorter than the hand's line
            var all = new List<BridgeObstacle>(must);
            all.AddRange(may);
            FreePathPlan plan = FreePathOver.Plan(pieces, stations, all, section.HalfWidth * 2f, wish, grade, least);
            if (plan.Ok) return plan;

            // No room to climb: what it may meet on the level it meets there.
            if (may.Count > 0 && !overAll)
            {
                if (must.Count == 0) return null;
                FreePathPlan fewer = FreePathOver.Plan(pieces, stations, must, section.HalfWidth * 2f, wish, grade, least);
                if (fewer.Ok) return fewer;
                plan = fewer;
            }

            // TRANSLATORS: why a path drawn freehand cannot be built. {0} is a length: how much longer the path must be before or after what it crosses, for its ramp to climb
            reason = Translations.T("The path needs {0} more to climb over what it crosses: start or end it further away.", DisplayUnits.Length(plan.Short));
            return plan;
        }

        /// <summary>
        /// The roads and tracks a path on the ground crosses, in metres along it: those it must go over, and the motorways and
        /// expressways it goes over where there is room. Those at its two ends it joins; those it passes under are no matter.
        /// </summary>
        static (List<BridgeObstacle> must, List<BridgeObstacle> may) RoadsAcross(EntityManager em, BridgePath path, CrossSection section, bool overAll)
        {
            var must = new List<BridgeObstacle>();
            var may = new List<BridgeObstacle>();
            var points = (float3[])path.Points.Clone();
            for (int i = 0; i < points.Length; i++) points[i].y += HighOver;
            var high = new BridgePath(points);
            float half = section.HalfWidth;
            var none = new List<(int road, float from, float to)>();
            foreach (RoadNear road in NearLine(em, BoundsOf(path), half))
            {
                var found = new List<BridgeObstacle>();
                AddRoadsAlong(em, high, half, null, new List<RoadNear> { road }, none, found);
                if (found.Count == 0) continue;
                bool footway = road.Section != null && road.Section.Class == RoadClass.Footway && road.Section.Network == TrackNetwork.Road;
                foreach (BridgeObstacle o in found)
                {
                    if (o.From <= 1f || o.To >= path.Length - 1f) continue; // it starts or ends there
                    float along = (o.From + o.To) * 0.5f;
                    float3 at = path.PositionAt(along);
                    float t = road.Data.Curve.ClosestT(at);
                    CrossingKind kind = DecideCrossing(em, road.Entity, t, 0f, at, at.y, at.y, section, RoadVerticalMode.FollowTerrain, default, out _, path.DirectionAt(along));
                    if (kind == CrossingKind.Separate) continue;
                    bool fast = road.Section != null && road.Section.Network == TrackNetwork.Road && road.Section.Class is RoadClass.Motorway or RoadClass.Trunk;
                    if (kind != CrossingKind.Junction || (overAll && !footway)) must.Add(o);
                    else if (fast) may.Add(o);
                }
            }

            return (must, may);
        }
    }
}
