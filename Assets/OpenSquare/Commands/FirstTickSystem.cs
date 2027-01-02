using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Says whether the city now open has run a whole tick (<see cref="PausedOrdersSystem"/> waits for it).
    /// Opening a city, new or saved, clears the command queue, and with it the answer.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup), OrderLast = true)]
    [UpdateAfter(typeof(SimClockSystem))]
    public partial class FirstTickSystem : SystemBase
    {
        public bool Ran { get; private set; }

        protected override void OnCreate()
        {
            RequireForUpdate<Core.SimClock>();
            CommandQueue.Cleared += Forget;
        }

        protected override void OnDestroy() => CommandQueue.Cleared -= Forget;

        protected override void OnUpdate() => Ran = true;

        void Forget() => Ran = false;
    }
}
