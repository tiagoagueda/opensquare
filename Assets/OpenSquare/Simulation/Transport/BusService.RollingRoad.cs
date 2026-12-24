using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;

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

            return closed + RollingRoadLines.Figures(AssetCatalog.Current, yard.Work, line.TypeOf(run), TransitRules.Current.CarShuttles ?? ShuttleRules.Default).StandSeconds;
        }
    }
}
