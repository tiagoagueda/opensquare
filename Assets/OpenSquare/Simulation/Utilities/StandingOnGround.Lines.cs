using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Power lines, pipes and cables (issue #1811). Earthworks take them along
    /// (<see cref="Follow"/>), so <see cref="Near"/> leaves them out; an open pit
    /// moves none of them, so it keeps off their ground.
    /// </summary>
    public static partial class StandingOnGround
    {
        // TRANSLATORS: Why the ground may not be dug at a place. Short and kind
        static string UtilityLineThere => Translations.Mark("A power line, pipe or cable runs there.");

        /// <summary>
        /// Half the ground kept under a line, metres. A pit asks about points
        /// 4 m apart: narrower than this, a line could pass between them.
        /// </summary>
        const float LineHalfM = 3f;

        /// <summary><see cref="Near"/>, and the lines and poles of the utilities as things that stand there, for works that ask point by point.</summary>
        public static GroundStanding NearWithLines(EntityManager em, float4 bounds)
        {
            GroundStanding standing = Near(em, bounds);
            var near = new Gathering { Into = standing, Bounds = bounds };
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>()))
            using (NativeArray<UtilityLine> lines = q.ToComponentDataArray<UtilityLine>(Allocator.Temp))
            {
                foreach (UtilityLine line in lines)
                {
                    if (!em.HasComponent<UtilityPoint>(line.A) || !em.HasComponent<UtilityPoint>(line.B)) continue;
                    float3 a = em.GetComponentData<UtilityPoint>(line.A).Position, b = em.GetComponentData<UtilityPoint>(line.B).Position;
                    near.AddLine(UtilityLineThere, new[] { a.x, b.x }, new[] { a.z, b.z }, LineHalfM);
                }
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityPoint>()))
            using (NativeArray<UtilityPoint> points = q.ToComponentDataArray<UtilityPoint>(Allocator.Temp))
            {
                foreach (UtilityPoint p in points)
                {
                    // One on a road's junction stands in the road.
                    if (p.RoadNode == Entity.Null) near.Add(UtilityLineThere, new Rect2(p.Position.xz, new float2(0f, 1f), new float2(LineHalfM, LineHalfM)));
                }
            }

            // Walls are thinner still.
            if (WaterworksSession.Current is Waterworks built)
            {
                foreach (WaterWall w in built.Walls) near.AddLine(WallThere, w.Xs, w.Zs, LineHalfM);
            }

            return standing;
        }
    }
}
