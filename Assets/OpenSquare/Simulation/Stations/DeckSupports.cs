using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// The room for the trestles under the middle of a long footbridge or concourse (#1525): the roads and tracks its
    /// deck crosses, and whether a trestle would stand on one. For drawing only: nothing is refused or priced by it.
    /// </summary>
    public static class DeckSupports
    {
        /// <summary>A trestle keeps this far from a road's or track's side, m.</summary>
        public const float Clear = 0.4f;

        /// <summary>A road or track at least this far under the ground runs in a tunnel and is in nobody's way, m.</summary>
        const float TunnelBelow = 3f;

        /// <summary>The roads and tracks whose bounds meet a deck from <paramref name="a"/> to <paramref name="b"/>, <paramref name="width"/> m wide.</summary>
        public static List<Entity> Crossed(EntityManager em, float3 a, float3 b, float width)
        {
            float reach = width * 0.5f + 1f;
            var box = new float4(math.min(a.xz, b.xz) - reach, math.max(a.xz, b.xz) + reach);
            var found = new List<Entity>();
            if (RoadNetworkEditor.NearSegments(em, box, found)) return found;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) found.Add(e);
            return found;
        }

        /// <summary>
        /// Whether a trestle at <paramref name="at"/>, across a deck running <paramref name="forward"/>, would stand on one of
        /// <paramref name="roads"/>. <paramref name="ground"/> gives the ground's height (a tunnel under it does not count).
        /// </summary>
        public static bool Blocked(EntityManager em, List<Entity> roads, float3 at, float3 forward, float width, Func<float, float, float> ground)
        {
            var right = new float3(forward.z, 0f, -forward.x);
            int n = math.max(2, (int)math.ceil(width / 2f));
            foreach (Entity e in roads)
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(e).Curve;
                CrossSection section = SegmentCrossSection.Read(em, e);
                float half = (section?.HalfWidth ?? 2f) + Clear;
                for (int i = 0; i <= n; i++)
                {
                    float3 p = at + right * (width * (i / (float)n - 0.5f));
                    float3 on = curve.Position(curve.ClosestT(p));
                    if (math.distance(on.xz, p.xz) < half && on.y > ground(on.x, on.z) - TunnelBelow) return true;
                }
            }

            return false;
        }
    }
}
