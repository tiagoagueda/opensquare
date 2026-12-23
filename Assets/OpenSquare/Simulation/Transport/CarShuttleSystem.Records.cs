using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class CarShuttleSystem
    {
        /// <summary>How the shuttles did, month by month for a year (issue #1414, saved with <see cref="CrossingSaveSection"/>).</summary>
        public ShuttleRecords Records { get; } = new ShuttleRecords();

        readonly List<(int line, int end, int headway)> m_Departures = new List<(int, int, int)>();

        // Every tick, so none is left over for a save: the month, and the trains that left a terminal in this tick.
        void KeepDepartures(in SimClock clock, BusService buses)
        {
            Records.Keep(GameCalendar.MonthNumber(clock.CalendarMs));
            if (buses == null) return;
            m_Departures.Clear();
            buses.TakeShuttleDepartures(m_Departures);
            foreach ((int line, int end, int headway) in m_Departures)
            {
                if (Shuttles.Find(line) != null) Records.Departed(line, end, clock.Tick, headway, SimConstants.TicksPerSecond);
            }
        }

        // After the trains worked at the terminals: how long those that drove on had waited, and which lines stand still.
        void KeepWaits(ulong now)
        {
            (int vehicles, long ticks) = Shuttles.TakeWaits();
            Records.Waited(vehicles, ticks / SimConstants.TicksPerSecond);
            foreach (ShuttleLine line in Shuttles.Lines)
            {
                // Only as it was looked up just now: after a load its headway is not known yet.
                if (line.Train != null && line.SeenTick == now && line.HeadwaySeconds <= 0) Records.Stopped(line.Number);
            }

            Records.KeepLines(Shuttles);
        }
    }
}
