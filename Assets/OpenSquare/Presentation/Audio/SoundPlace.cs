using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Presentation.Underground;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// Whether the camera hears a vehicle, as to tunnels (#1932; the rules are
    /// <see cref="HeardUnderground"/>). Ask only for vehicles already within
    /// earshot: it looks up the ground and the bores.
    /// </summary>
    static class SoundPlace
    {
        /// <param name="position">The vehicle's place on its path, as <see cref="TrafficSim.GetDrawPose"/> gives it.</param>
        public static bool Heard(TrafficSim sim, TrafficAgent agent, float3 position)
        {
            // Where it is drawn: a long road's line may run metres under the hill it lies on.
            float3 p = TrafficPresenter.OnLane(sim.Network, agent.CurrentStep.Traversable, position, agent.Mode);
            bool inBore = TunnelBoreRegistry.TryLocate(new System.Numerics.Vector3(p.x, p.y + 0.5f, p.z), 0.5f, out BoreSpot spot);
            float toDaylight = inBore ? TunnelBoreRegistry.ToDaylight(spot.Bore, spot.Along) : 0f;
            SoundWhere where = HeardUnderground.Where(p.y, MapSession.GroundHeight(p.x, p.z), inBore, toDaylight, TrafficPresenter.BelowGroundFrom);
            return HeardUnderground.Heard(TunnelPresenter.CameraInside, where);
        }

        /// <summary>
        /// Whether a vehicle or a walker is under the ground, so not part of the streets' hum. Cheap enough for
        /// everybody in view: on a road that lies on the ground it is one look at the lane.
        /// </summary>
        public static bool UnderTheStreets(TrafficSim sim, TrafficAgent agent, float3 position) =>
            !sim.Network.OnSurface(agent.CurrentStep.Traversable)
            && HeardUnderground.OutOfTheStreets(position.y, MapSession.GroundHeight(position.x, position.z), TrafficPresenter.BelowGroundFrom);
    }
}
