using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Orders given while the game is paused apply at once (issue #1720), in a tick that only applies commands:
    /// neither clock moves and no other system runs, so the simulation stays where it was. A multiplayer game does
    /// the same with its shared pause (<c>MultiplayerRuntime.RunPausedTicks</c>), at the pace of its turns; this
    /// machine's own pause runs one when there is something to apply (<see cref="PausedOrdersSystem"/>); a city
    /// that has not run yet gets one whole tick first (<see cref="FirstTickSystem"/>).
    /// </summary>
    public static class PausedOrders
    {
        /// <summary>
        /// True while orders must wait although the game is paused: the HUD's pause menu or a scenario's end screen
        /// is open. Null: they never wait.
        /// </summary>
        public static System.Func<bool> Held;

        /// <summary>One tick that only applies the queued commands, at the clock's present tick.</summary>
        public static void ApplyOnly(ApplyCommandsSystem apply)
        {
            bool inTick = SimTickGate.InTick;
            SimTickGate.InTick = true; // what the commands queue is the simulation's own
            try
            {
                apply?.Update();
            }
            finally
            {
                SimTickGate.InTick = inTick;
            }
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Held = null;
    }
}
