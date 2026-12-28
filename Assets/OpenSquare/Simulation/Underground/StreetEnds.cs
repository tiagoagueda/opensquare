using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// Whether a new tram track or bus road goes down in a street (#1679): then its entrance is a ramp in the middle of the
    /// street, between its lanes, not a portal in a cutting (<see cref="PortalSite.InStreet"/>).
    /// </summary>
    public static class StreetEnds
    {
        /// <summary>The farthest beside the track the street's middle may be, metres; and how nearly alike they must run (some 25°).</summary>
        const float Beside = 12f, Alike = 0.9f;

        /// <summary>For each end of a new line, whether it lies in a street that carries cars on the surface and runs the same way.</summary>
        public static (bool start, bool end) Of(EntityManager em, in Bezier3 curve, CrossSection section)
        {
            TunnelUse use = UndergroundTunnels.UseOf(section);
            if (use != TunnelUse.Tram && use != TunnelUse.LightRail && use != TunnelUse.BusRoad) return (false, false);
            return (InStreet(em, curve.Position(0f), curve.Direction(0f)), InStreet(em, curve.Position(1f), -curve.Direction(1f)));
        }

        // Looked for just outside the end and just inside it, on both sides: the street the line leaves, or one it runs along.
        static bool InStreet(EntityManager em, float3 end, float3 inwards)
        {
            float2 way = math.normalizesafe(inwards.xz);
            if (math.lengthsq(way) < 0.5f) return false;
            var right = new float3(way.y, 0f, -way.x);
            var along = new float3(way.x, 0f, way.y);
            for (int step = -1; step <= 1; step += 2)
            {
                for (int side = -2; side <= 2; side++)
                {
                    float3 p = end + along * (5f * step) + right * (Beside * 0.5f * side);
                    Entity e = RoadNetworkEditor.FindSegment(em, p, 3f, out float t, TrackNetwork.Road);
                    if (e == Entity.Null || !em.HasBuffer<SegmentLane>(e) || UndergroundTunnels.IsTunnel(em, e)) continue;
                    CrossSection street = SegmentCrossSection.Read(em, e);
                    if (street.Class == RoadClass.Motorway || !Cars(street)) continue;
                    Bezier3 curve = em.GetComponentData<RoadSegment>(e).Curve;
                    if (math.abs(math.dot(math.normalizesafe(curve.Direction(t).xz), way)) >= Alike && math.abs(curve.Position(t).y - end.y) < 2f) return true;
                }
            }

            return false;
        }

        static bool Cars(CrossSection section)
        {
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Driving) return true;
            }

            return false;
        }
    }
}
