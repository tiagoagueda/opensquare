using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Rendering
{
    /// <summary>
    /// <see cref="GroundWatch"/> on the map the city is built on (issue #1028): views that stand on the
    /// ground build again only when it moved under what they drew, not on every change of the ground.
    /// </summary>
    public static class GroundWatches
    {
        /// <summary>Whether the ground of <paramref name="map"/> moved under what the view drew since it was built.</summary>
        public static bool Moved(this GroundWatch watch, TerrainMap map) =>
            watch.Moved(map, map?.DeltaRevision ?? 0u, map?.Changes);

        /// <summary>Starts a build on <paramref name="map"/>'s ground as it is now.</summary>
        public static void Building(this GroundWatch watch, TerrainMap map) => watch.Building(map, map?.DeltaRevision ?? 0u);

        /// <summary>
        /// Starts a build on <paramref name="map"/>'s ground and notes, until the scope ends, every place the build
        /// reads the ground: <c>using (m_Ground.Watching(map)) Build();</c>.
        /// </summary>
        public static ReadScope Watching(this GroundWatch watch, TerrainMap map)
        {
            watch.Building(map);
            return new ReadScope(map, map?.BeginReading(watch.Footprint));
        }

        public readonly struct ReadScope : System.IDisposable
        {
            readonly TerrainMap m_Map;
            readonly GroundFootprint m_Before;

            public ReadScope(TerrainMap map, GroundFootprint before)
            {
                m_Map = map;
                m_Before = before;
            }

            public void Dispose() => m_Map?.EndReading(m_Before);
        }

        /// <summary>Adds the ground under a road's curve, <paramref name="halfWidth"/> to each side.</summary>
        public static void AddCurve(this GroundFootprint footprint, in Bezier3 curve, float halfWidth)
        {
            const int Pieces = 8;
            float3 from = curve.Position(0f);
            for (int k = 1; k <= Pieces; k++)
            {
                float3 to = curve.Position((float)k / Pieces);
                footprint.AddLine(from.x, from.z, to.x, to.z, halfWidth);
                from = to;
            }
        }
    }
}
