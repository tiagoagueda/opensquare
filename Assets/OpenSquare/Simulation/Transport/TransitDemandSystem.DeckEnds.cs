using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class TransitDemandSystem
    {
        /// <summary>
        /// The height of a trip's end when it stands on a deck or in a tunnel (issue #824), so the planner walks to it
        /// from the walkways at that height, not the nearest ones; NaN for the ground, or with no map.
        /// </summary>
        static float DeckHeight(float3 at) =>
            MapSession.HasMap && Core.Transport.BusStopRules.OffGround(at.y, MapSession.GroundHeight(at.x, at.z), MapSession.Current.IsWater(at.xz))
                ? at.y
                : float.NaN;
    }
}
