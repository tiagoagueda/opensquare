using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// Pods in a vacuum tube (issue #1179, <see cref="TubeView"/>): a closed tube
    /// hides its pods (so does any tube in a tunnel: none there is glazed); a glass-topped tube shows them
    /// running, and a station shows them docked at its platform. They ride in
    /// the middle of the tube, not on its floor. Each lane's flags are set when
    /// the lanes are built (<see cref="Lane.InTube"/>, <see cref="Lane.ClosedTube"/>),
    /// so a vehicle costs one array read a frame here. The simulation runs the
    /// pods the same whether they are seen or not.
    /// </summary>
    public sealed partial class TrafficPresenter
    {
        /// <summary>How far over the formation a pod rides, metres: its middle at the tube's centre.</summary>
        static readonly float PodLift = TubeView.PodLift();

        /// <summary>
        /// Whether a vehicle on <paramref name="traversable"/> runs in a tube, and whether the tube hides it.
        /// A lane says so itself; a turn between two lanes is closed only when both are, so a pod is seen
        /// as long as either end of the curve is glass-topped.
        /// </summary>
        static bool InTube(TrafficNetwork network, int traversable, out bool closed)
        {
            closed = false;
            IReadOnlyList<Lane> lanes = network.Lanes;
            if (!network.IsTurnTraversable(traversable))
            {
                if ((uint)traversable >= (uint)lanes.Count) return false;
                Lane lane = lanes[traversable];
                closed = lane.ClosedTube;
                return lane.InTube;
            }

            int t = network.TurnOf(traversable);
            if ((uint)t >= (uint)network.Turns.Count) return false;
            Turn turn = network.Turns[t];
            if ((uint)turn.FromLane >= (uint)lanes.Count || (uint)turn.ToLane >= (uint)lanes.Count) return false;
            Lane from = lanes[turn.FromLane], to = lanes[turn.ToLane];
            if (!from.InTube && !to.InTube) return false;
            closed = from.ClosedTube && to.ClosedTube;
            return true;
        }

        /// <summary>A point on a tube's track raised to where its pods ride.</summary>
        static float3 Lifted(float3 p) => new float3(p.x, p.y + PodLift, p.z);
    }
}
