using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The rolling roads among the freight lines (#1363, 2.18): each open terminal with a lorry ramp sends a train of its own
    /// to the nearest railway end that reaches the ramp, beside its goods trains. It carries lorries of the road network, so
    /// the car shuttles (<see cref="CarShuttleSystem"/>) load it and the freight book never hears of it.
    /// </summary>
    public sealed partial class TransportSystem
    {
        /// <summary>A terminal lorries can board at: its train, where that stops, and its figures with all its staff.</summary>
        sealed class RollingRoadTerminal
        {
            public TerminalModel Work;
            public TransitVehicleType Train;
            public float2 At;
            public RollingRoadFigures Figures;
        }

        /// <summary>
        /// The terminals whose rolling road can run, by key: open for it, with a train for its track. What the terminal holds
        /// (<paramref name="info"/>) is counted with the longer of its trains.
        /// </summary>
        static Dictionary<long, RollingRoadTerminal> RollingRoadTerminals(EntityManager em, TrafficSim sim, Dictionary<long, TerminalModel> terminals, Dictionary<long, FreightYard> info)
        {
            var found = new Dictionary<long, RollingRoadTerminal>();
            if (sim?.Network == null) return found;
            FreightTrackRules rules = FreightTrackRules.Current;
            long? year = TerminalTrains.YearStart(CalendarMsOf(em));
            foreach (KeyValuePair<long, TerminalModel> kv in terminals)
            {
                TerminalModel t = kv.Value;
                if (!t.RollingRoadOpen || t.Firm != 0 || t.Parcels) continue;
                float2 at = t.HasRampStop ? new float2(t.RampX, t.RampZ) : t.HasStop ? new float2(t.StopX, t.StopZ) : new float2(t.Gate.X, t.Gate.Z);
                TransitVehicleType train = RollingRoadLines.Train(AssetCatalog.Current, TrackNear(sim.Network, at), t, rules, year);
                if (train == null) continue;
                found[kv.Key] = new RollingRoadTerminal
                {
                    Work = t, Train = train, At = at, Figures = RollingRoadLines.Figures(AssetCatalog.Current, t, train, TransitRules.Current.CarShuttles ?? ShuttleRules.Default),
                };
                BarWaiting(em, sim, t, at, train.Id, TerminalServiceKind.RollingRoad);
                FreightYard yard = info[kv.Key];
                int held = t.Holds(rules, train.LengthMetres, true);
                yard.TrainsHeld = FreightServicePlan.OpenForGoods(t) ? math.min(yard.TrainsHeld, held) : held;
                info[kv.Key] = yard;
            }

            return found;
        }

        /// <summary>A freight line's input made a rolling road's: its own train, stopping at the ramp's track.</summary>
        static BusLineInput AsRollingRoad(BusLineInput input, RollingRoadTerminal terminal, int headwaySeconds)
        {
            long yard = input.Depot.key;
            input.Service = TerminalServiceKind.RollingRoad;
            input.VehicleType = terminal.Train.Id;
            input.Timetable = RailFreight.Timetable(headwaySeconds);
            input.Depot = (yard, terminal.At);
            if (input.Outside is not null) input.OutsideKm = FreightPlaceRules.Current.RollingRoad.BeyondKm;
            input.Stops.Clear();
            input.Stops.Add((yard, terminal.At));
            return input;
        }

        static int RollingRoadHeadway(in FreightLinePlan plan, RollingRoadTerminal terminal, float2 edge) => RollingRoadLines.HeadwaySeconds(plan.Trains, math.distance(terminal.At, edge),
            OutsideLinks.OutsideSeconds(TransitMode.Freight, FreightPlaceRules.Current.RollingRoad.BeyondKm), terminal.Figures.StandSeconds);

        /// <summary>Tells the car shuttles which rolling roads run, for the lorries that choose one.</summary>
        void PublishRollingRoads(List<FreightLinePlan> plan, Dictionary<long, RollingRoadTerminal> rolling, Dictionary<long, float2> edges)
        {
            var sites = new List<(RollingRoadSite, RollingRoadFigures)>();
            foreach (FreightLinePlan p in plan)
            {
                if (p.Service != TerminalServiceKind.RollingRoad || !rolling.TryGetValue(p.Yard, out RollingRoadTerminal t)) continue;
                float2 edge = edges[p.End];
                sites.Add((new RollingRoadSite
                {
                    Line = p.Number, Gate = t.Work.Gate, RailwayEnd = new MapPoint((int)math.round(edge.x), (int)math.round(edge.y)), DangerousGoods = t.Work.RollingRoadTakesDangerous,
                }, t.Figures));
            }

            CarShuttleSystem.Of(World)?.SetRollingRoads(sites);
        }
    }
}
