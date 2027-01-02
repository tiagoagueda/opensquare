using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Applies what is ordered while this machine's own game is paused (<see cref="PausedOrders"/>). Nothing runs
    /// while nothing is queued, and a shared pause is the multiplayer runtime's. A city that has not run a tick
    /// keeps its orders for the first one: much is set up only there (a new game's economy and scenario locks, the
    /// households, firm sites and road links the economy asks, the traffic a line's way is checked against).
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(SimulationTickGroup))]
    public partial class PausedOrdersSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<Core.SimClock>();

        protected override void OnUpdate()
        {
            if (!GameSpeed.Paused || GameSpeed.Shared || CommandQueue.PendingCount == 0 || PausedOrders.Held?.Invoke() == true ||
                World.GetExistingSystemManaged<FirstTickSystem>()?.Ran != true)
            {
                return;
            }

            PausedOrders.ApplyOnly(World.GetExistingSystemManaged<ApplyCommandsSystem>());
        }
    }
}
