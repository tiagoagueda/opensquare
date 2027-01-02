using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Applies what is ordered while this machine's own game is paused (<see cref="PausedOrders"/>). Nothing runs
    /// while nothing is queued, and a shared pause is the multiplayer runtime's. A city that has not run a tick
    /// since it was opened runs one whole tick for the player's first order, once, and the order applies in it:
    /// much is set up only there (a new game's economy and scenario locks, the households, firm sites and road
    /// links the economy asks, the traffic a line's way is checked against). What the game queues by itself waits.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(SimulationTickGroup))]
    public partial class PausedOrdersSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<Core.SimClock>();

        protected override void OnUpdate()
        {
            if (!GameSpeed.Paused || GameSpeed.Shared || CommandQueue.PendingCount == 0 || PausedOrders.Held?.Invoke() == true)
            {
                return;
            }

            FirstTickSystem first = World.GetExistingSystemManaged<FirstTickSystem>();
            if (first == null)
            {
                return;
            }

            if (!first.Ran)
            {
                SimulationTickGroup ticks = World.GetExistingSystemManaged<SimulationTickGroup>();
                if (CommandQueue.HasPlayerOrder && ticks?.RateManager is SimTickRateManager rate)
                {
                    rate.RunOneWhilePaused(ticks);
                }

                return;
            }

            PausedOrders.ApplyOnly(World.GetExistingSystemManaged<ApplyCommandsSystem>());
        }
    }
}
