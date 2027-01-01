using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Underpasses of foot and cycle paths (#1679): a path drawn in tunnel mode, its ends on the ground,
    /// dips under every road and railway it would meet on the level (<see cref="PathUnderpass"/>).
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>Metres kept beyond the crossed road's edge before the ramp starts, so its cutting stays clear of it.</summary>
        const float UnderpassMargin = 2f;

        /// <summary>Extra depth, so rounding never leaves the box a hand too shallow.</summary>
        const float UnderpassSlack = 0.1f;

        /// <summary>Works out <see cref="RoadPlan.Underpass"/>: nothing for a road, a path not in tunnel mode, or one with no room for its ramps.</summary>
        static void PlanUnderpass(EntityManager em, RoadPlan plan, in Bezier3 curve, CrossSection section, RoadVerticalMode mode,
            List<(Entity segment, float tOnSegment, float tOnRoad, float3 point)> crossings)
        {
            plan.Underpass.Clear();
            if (!mode.Tunnels() || crossings.Count == 0 || !MapSession.HasMap || UndergroundTunnels.UseOf(section) != TunnelUse.FootCycle)
            {
                return;
            }

            var arc = new ArcLength(curve);
            float from = UndergroundTunnels.TunnelFrom(section) + UnderpassSlack;
            var under = new List<PathUnderpass.Under>();
            foreach ((Entity segment, float tOnSegment, float tOnRoad, float3 point) in crossings)
            {
                CrossSection other = SegmentCrossSection.Read(em, segment);
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                float ground = MapSession.Current.HeightAt(point.xz);
                float height = RoadHeight(em, segment, data, tOnSegment);
                // Another path is met on the level; what is on a bridge or in a tunnel is not on the ground.
                if (other.Class == RoadClass.Footway || math.abs(height - ground) > RoadEngineering.JoinTolerance)
                {
                    continue;
                }

                float2 a = math.normalizesafe(curve.Direction(tOnRoad).xz), b = math.normalizesafe(data.Curve.Direction(tOnSegment).xz);
                float sin = math.max(0.35f, math.abs(a.x * b.y - a.y * b.x));
                under.Add(new PathUnderpass.Under
                {
                    S = arc.DistanceAt(tOnRoad),
                    Reach = (other.HalfWidth + section.HalfWidth * math.sqrt(math.max(0f, 1f - sin * sin))) / sin + UnderpassMargin,
                    Level = math.min(height, ground) - from,
                });
            }

            float inside = TunnelRules.Current.For(TunnelUse.FootCycle).MaxGrade;
            float grade = (inside > 0f ? math.min(plan.MaxGrade, inside) : plan.MaxGrade) * 0.95f;
            var bends = new List<(float s, float height)>();
            if (!PathUnderpass.Bends(under, arc.Length, curve.A.y, curve.D.y, grade, RoadSpec.MinSegmentLength, bends))
            {
                return;
            }

            foreach ((float s, float height) in bends) plan.Underpass.Add((arc.TAt(s), height));
        }

        /// <summary>The ends of the even slope the path is on at <paramref name="t"/>, as <see cref="DecideCrossing"/> reads them: the drawn ones without an underpass.</summary>
        static (float start, float end) UnderpassEnds(RoadPlan plan, float t, float start, float end)
        {
            if (plan == null || plan.Underpass.Count == 0) return (start, end);
            float at = TunnelDive.HeightAt(plan.Underpass, t, start, end, 1f);
            return (at, at);
        }

        /// <summary>Why the road may not run across a drawn platform or a loading place on its way, null when it may; a path with an underpass piece by piece.</summary>
        static string AcrossRefusal(EntityManager em, RoadPlan plan, in Bezier3 curve, float start, float end, bool separate, CrossSection section)
        {
            float t0 = 0f, y0 = start;
            for (int i = 0; i <= plan.Underpass.Count; i++)
            {
                (float t1, float y1) = i < plan.Underpass.Count ? plan.Underpass[i] : (1f, end);
                Bezier3 piece = plan.Underpass.Count > 0 ? curve.Sub(t0, t1) : curve;
                string refusal = Stations.PlatformGuard.CrossingRefusal(em, piece, y0, y1, separate) ??
                                 Freight.FreightGuard.CrossingRefusal(em, piece, y0, y1, separate, section) ??
                                 (section.Network == TrackNetwork.Road ? Freight.FreightZones.RoadRefusal(em, piece, y0, y1, separate, section.HalfWidth, s_AsItStood || ImportsAsMapped) : null);
                if (refusal != null) return refusal;
                (t0, y0) = (t1, y1);
            }

            return null;
        }
    }
}
