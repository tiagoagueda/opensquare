using System;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// A terminal joined to the line by a ground frame (#1363, #1378): its points are worked by hand, so each train in and
    /// each train out keeps the running line for <see cref="SignallingCosts.GroundFrameHoldSeconds"/>. One in: before it lets
    /// go of the line into the terminal's tracks. One out: it has claimed its way, and waits that long before it moves.
    /// </summary>
    public static class GroundFrame
    {
        /// <summary>Whether trains there hold the line: a drawn terminal worked by a ground frame. An old yard and a signalled terminal hold nothing.</summary>
        public static bool Holds(TerminalModel work) => work != null && work.Connection == YardConnection.GroundFrame && HoldTicks > 0;

        /// <summary>How long, in the trains' ticks.</summary>
        public static ulong HoldTicks => (ulong)Math.Ceiling(Math.Max(0f, SignallingCosts.Current.GroundFrameHoldSeconds) * SimConstants.TicksPerSecond);

        /// <summary>
        /// Whether a standing train's hold is the one of its arrival: that starts as it pulls in. The hold of its departure
        /// starts later, once it has been worked. Told from the saved ticks, so a loaded game goes on alike.
        /// </summary>
        public static bool OnTheWayIn(ulong heldUntil, ulong arrivedTick) => heldUntil != 0 && heldUntil <= arrivedTick + HoldTicks;
    }
}
