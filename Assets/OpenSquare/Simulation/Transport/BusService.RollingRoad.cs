using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using Unity.Mathematics;
using SimConstants = OpenSquare.Core.SimConstants;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The rolling roads' trains (#1363, 2.18): freight trains that carry lorries with their drivers. They run, wait and stand in the
    /// sidings as the other freight trains do, but no goods are worked: a call only sets how long the train stands, and
    /// the lorries drive off and on meanwhile (<see cref="CarShuttleSystem"/>).
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>Whether a line is a terminal's rolling road: never in the freight book.</summary>
        public static bool IsRollingRoad(Line line) => line.Freight && line.Service == TerminalServiceKind.RollingRoad;

        /// <summary>
        /// Whether lorries may set out for a rolling road's terminal and board there now: it is there, and within its hours.
        /// Trains that come in at night are unloaded, but nobody boards.
        /// </summary>
        public bool RollingRoadOpen(Line line)
        {
            if (line.Suspended || line.Round.Count == 0 || !m_Yards.TryGetValue(line.Round[0].Key, out FreightYard yard) || yard.Work == null) return false;
            return DutyOf == null || DutyOf(yard.Work).ClosedSeconds <= 0;
        }

        /// <summary>
        /// Seconds a rolling road's train stands at its terminal: until that opens, then its stand (<see cref="RollingRoads.Figures"/>),
        /// longer when short of staff. Beyond the map edge it becomes the line's train again, should its tracks have changed.
        /// </summary>
        int ServeRollingRoad(Line line, Run run, int index)
        {
            if (index == line.OutsideIndex && run.Type != null)
            {
                run.Type = null;
                run.TrainLength = line.ProfileFor(run)?.Length ?? run.TrainLength;
            }

            if (index != 0 || !m_Yards.TryGetValue(line.Round[0].Key, out FreightYard yard) || yard.Work == null) return 0;
            int closed = 0;
            if (DutyOf != null)
            {
                TerminalDuty duty = DutyOf(yard.Work);
                yard.Work.Staffing = duty.Staffing;
                closed = ClosedSeconds(line, run, duty);
            }

            return closed + FiguresOf(line, run, yard.Work).StandSeconds;
        }

        static RollingRoadFigures FiguresOf(Line line, Run run, TerminalModel work) =>
            RollingRoadLines.Figures(AssetCatalog.Current, work, line.TypeOf(run), TransitRules.Current.CarShuttles ?? ShuttleRules.Default);

        /// <summary>
        /// How long a terminal was still closed so many ticks ago, in seconds, as <see cref="TerminalDuty.ClosedSeconds"/> was then:
        /// worked out from the calendar, so nothing of it is saved. Null: never.
        /// </summary>
        public System.Func<TerminalModel, ulong, int> ClosedAgo { get; set; }

        /// <summary>
        /// Once a second: a rolling road's train that stands at its terminal leaves sooner when staff have come since
        /// (<see cref="RollingRoads.StandEnds"/>, #2126). What it stands was reckoned as it came, and one that came to a
        /// terminal just opened, with nobody hired yet, would stand four times as long for hours after the last had come.
        /// Not while the terminal is closed, and never before its lorries have had the time to drive off and on.
        /// </summary>
        void HastenRollingRoads(ulong tick)
        {
            if (DutyOf == null) return;
            foreach (Line line in m_Lines)
            {
                if (!IsRollingRoad(line) || line.Round.Count == 0) continue;
                foreach (Run run in line.Runs)
                {
                    if (run.Agent >= 0 || run.At != 0 || run.RestedTick <= tick || run.ReadyTick == ulong.MaxValue || !m_Yards.TryGetValue(line.Round[0].Key, out FreightYard yard) || yard.Work == null) continue;
                    TerminalDuty duty = DutyOf(yard.Work);
                    yard.Work.Staffing = duty.Staffing;
                    RollingRoadFigures figures = FiguresOf(line, run, yard.Work);
                    int closed = ClosedAgo?.Invoke(yard.Work, tick - run.ArrivedTick) ?? 0;
                    ulong rest = run.ArrivedTick + (ulong)((LeavesOnceWorked(line, run, 0) ? 0 : line.Plan.LayoverSeconds) + line.RunRoundSecondsAt(0, run)) * (ulong)SimConstants.TicksPerSecond;
                    ulong ends = RollingRoads.StandEnds(run.RestedTick, run.ArrivedTick, closed, figures.StandSeconds, math.max(rest, run.HeldUntil), duty.ClosedSeconds > 0, figures.BoardingSeconds, tick, SimConstants.TicksPerSecond);
                    if (ends >= run.RestedTick) continue;
                    run.RestedTick = ends;
                    run.ReadyTick = math.min(run.ReadyTick, ends);
                    run.DwellSeconds = math.min(run.DwellSeconds, (ends - run.ArrivedTick) / (float)SimConstants.TicksPerSecond);
                }
            }
        }
    }
}
