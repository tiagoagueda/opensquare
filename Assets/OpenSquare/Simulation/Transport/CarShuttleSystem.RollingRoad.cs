using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Rolling roads (#1363, 2.18) as car shuttles: the end on the map is a freight terminal's gate, lorry park and ramps, not
    /// a building, and only lorries with goods to or from beyond the map ride, chosen by <see cref="RollingRoads.Best"/>.
    /// The railway keeps the fare: it only weighs in that choice, so no line and no budget is charged.
    /// </summary>
    public sealed partial class CarShuttleSystem
    {
        /// <summary>
        /// The end of a rolling road at its terminal: where lorries drive on and off, and its booths, lanes and loading lanes.
        /// False when the terminals no longer have it. Notes whether it is closed now: its lanes stay as they are, for a night
        /// is under a minute of the lorries' clock and trains are an hour apart, so to clear them would send nearly all away.
        /// </summary>
        bool RollingRoadEnd(BusService buses, BusService.Line line, out float2 gate, out (int booths, int laneMetres, int loadingLanes) figures)
        {
            gate = default;
            figures = default;
            foreach ((RollingRoadSite site, RollingRoadFigures f) in RollingRoadSites)
            {
                if (site.Line != line.Number) continue;
                gate = new float2(site.Gate.X, site.Gate.Z);
                figures = (f.Booths, f.LaneMetres, f.LoadingLanes);
                if (buses.RollingRoadOpen(line)) m_ClosedRoads.Remove(line.Number);
                else m_ClosedRoads.Add(line.Number);
                return true;
            }

            return false;
        }

        /// <summary>Gives a rolling road another number (#2123: its terminal became part of another), with the lorries that wait, ride or are on their way to it; false when that one has a line.</summary>
        internal bool Renumber(int from, int to)
        {
            if (!Shuttles.Renumber(from, to)) return false;
            Journeys.Renumber(from, to);
            return true;
        }

        // The rolling roads whose terminal is outside its hours, by line, as the last step found them.
        readonly HashSet<int> m_ClosedRoads = new HashSet<int>();

        /// <summary>Whether a rolling road's terminal is outside its hours: no lorry sets out for it or boards; those queueing wait, and trains that come in are unloaded.</summary>
        public bool RollingRoadClosed(int lineNumber) => m_ClosedRoads.Contains(lineNumber);

        /// <summary>
        /// The rolling road of the terminal with this key, its end there and its figures with all its staff, as the card
        /// and the view show them; false when none runs there.
        /// </summary>
        public bool RollingRoadOf(long terminalKey, out ShuttleLine line, out int end, out RollingRoadFigures figures)
        {
            foreach ((RollingRoadSite site, RollingRoadFigures f) in RollingRoadSites)
            {
                line = Shuttles.Find(site.Line);
                if (line == null || !m_Ends.TryGetValue(site.Line, out var e) || (e.key0 != terminalKey && e.key1 != terminalKey)) continue;
                end = e.key0 == terminalKey ? 0 : 1;
                figures = f;
                return true;
            }

            line = null;
            end = 0;
            figures = default;
            return false;
        }

        /// <summary>Whether a line is a rolling road that runs, by its number.</summary>
        public bool IsRollingRoad(int lineNumber)
        {
            foreach ((RollingRoadSite site, RollingRoadFigures _) in RollingRoadSites)
            {
                if (site.Line == lineNumber) return true;
            }

            return false;
        }

        /// <summary>
        /// A lorry's load to or from beyond the map (#1363): when a rolling road beats the way by road, the lorry drives to its
        /// terminal and rides past the map edge, or comes in on the train and drives from there. Not taken: it goes as before,
        /// as every lorry does while no rolling road runs or all are closed. Vans and motorcycles never ride, dangerous goods
        /// only where the terminal takes them, and explosives nowhere (<see cref="RollingRoads.MayRide"/>). Where the calendar
        /// is fast it may share the place of one booked before (<see cref="CarShuttleJourneys.PlaceToShare"/>, #1694).
        /// </summary>
        public TrainForLorry TakeRollingRoad(in LorryForTrain lorry, TrafficTravelTimes driving, ulong now)
        {
            GoodDef good = lorry.Good;
            if (RollingRoadSites.Count == 0 || driving == null || good == null || !RollingRoadLines.MayRide(lorry.Load.Vehicle)) return default;
            bool import = lorry.Shipment.FromFirm < 0;
            MapPoint firm = import ? lorry.Shipment.To : lorry.Shipment.From, gateway = import ? lorry.Shipment.From : lorry.Shipment.To;
            var sites = new List<RollingRoadSite>(RollingRoadSites.Count);
            foreach ((RollingRoadSite site, RollingRoadFigures _) in RollingRoadSites)
            {
                if (!RollingRoads.MayRide(good, site)) Shuttles.Find(site.Line)?.Note(RollingRoads.TooDangerous);
                else if (RollingRoadClosed(site.Line)) Shuttles.Find(site.Line)?.Note(RollingRoads.ClosedNow);
                else sites.Add(site);
            }

            if (sites.Count == 0) return default;
            System.Func<float, float, float, float, float> seconds = DriveTimes(driving);
            var reasons = new Dictionary<int, string>(sites.Count);
            ShuttleQuote q = RollingRoads.Best(Shuttles, sites, firm, gateway, import ? FreightDirection.Import : FreightDirection.Export, good.UnClass, (a, b) => (int)seconds(a.X, a.Z, b.X, b.Z),
                null, now, SimConstants.TicksPerSecond, Journeys.PlaceToShare(Shuttles, lorry, now), reasons);
            ShuttleLine line = q.Ok ? Shuttles.Find(q.Line) : null;
            TrainForLorry train = default;
            if (line != null && line.Beyond >= 0 && GateOf(q.Line, 1 - line.Beyond) is float2 gate) train = Journeys.TakeRollingRoad(Shuttles, lorry, q, gate, import, now);
            if (!train.Taken && q.Ok) reasons[q.Line] = RollingRoads.NoneBetter;
            foreach (RollingRoadSite site in sites) Shuttles.Find(site.Line)?.Note(reasons[site.Line]);
            return train;
        }
    }
}
