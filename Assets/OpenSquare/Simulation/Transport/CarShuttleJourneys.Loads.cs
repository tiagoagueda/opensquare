using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class CarShuttleJourneys
    {
        /// <summary>A lorry's load by car shuttle (#1197): from its loading place to the terminal, then on to where it is unloaded; or in the place it shares.</summary>
        public TrainForLorry TakeLorry(CarShuttles shuttles, in LorryForTrain lorry, in ShuttleQuote quote, float2 gate, ulong tick)
        {
            MapPoint from = lorry.Shipment.From, to = lorry.Shipment.To;
            TrainForLorry train = Take(shuttles, lorry, quote, new float2(from.X, from.Z), new float2(to.X, to.Z), gate, false, false, tick);
            if (train.Taken) Records?.Carry(ShuttleVehicle.Lorry, 1); // each real lorry, also one that shares a place (#1414)
            return train;
        }

        /// <summary>
        /// A lorry's load by rolling road (#1363): out, from its firm to the terminal's gate and past the map edge, where its trip
        /// ends; or in, booked beyond the map, and from the gate to its firm; or in the place it shares.
        /// </summary>
        public TrainForLorry TakeRollingRoad(CarShuttles shuttles, in LorryForTrain lorry, in ShuttleQuote quote, float2 gate, bool import, ulong tick)
        {
            MapPoint firm = import ? lorry.Shipment.To : lorry.Shipment.From;
            var at = new float2(firm.X, firm.Z);
            return Take(shuttles, lorry, quote, at, import ? at : gate, gate, import, !import, tick);
        }

        TrainForLorry Take(CarShuttles shuttles, in LorryForTrain lorry, in ShuttleQuote quote, float2 from, float2 to, float2 gate, bool fromBeyond, bool toBeyond, ulong tick)
        {
            var load = new ShuttleGoods { Shipment = lorry.Shipment.Id, Kg = Math.Max(0L, lorry.Load.MassKg), LoadSeconds = lorry.LoadSeconds, UnloadSeconds = lorry.UnloadSeconds };
            var train = new TrainForLorry { Taken = true, Seconds = quote.Seconds + lorry.LoadSeconds + lorry.UnloadSeconds };
            if (quote.Ticket != 0)
            {
                if (!m_Journeys.TryGetValue(quote.Ticket, out ShuttleJourney shared)) return default;
                shared.Loads.Add(load);
                shared.RoadSeconds = Math.Max(shared.RoadSeconds, lorry.RoadSeconds);
                List<ulong> done = HandledAfter(shared); // those before it have their turn first
                train.Seconds = quote.Seconds + done[done.Count - 1] / (float)SimConstants.TicksPerSecond;
                // From the terminal on, the lorry they share drives for all of them. To it, it set off before.
                train.Undrawn = !fromBeyond;
                return train;
            }

            Start(new ShuttleJourney
            {
                Rider = ShuttleRider.Lorry, Line = quote.Line, From = (byte)quote.From, Kind = ShuttleVehicle.Lorry, Count = 1, To = to, ToBeyond = toBeyond, Loads = { load },
                Vehicle = lorry.Load.Vehicle, RoadSeconds = lorry.RoadSeconds, Good = lorry.Good,
                FromFirm = lorry.Shipment.FromFirm, ToFirm = lorry.Shipment.ToFirm, Start = fromBeyond ? float2.zero : from,
            }, shuttles, from, gate, quote.DriveThereSeconds, fromBeyond, tick);
            return train;
        }

        /// <summary>
        /// The ticks after the way is done until each load is unloaded (#1694), in the order of the loads. The real lorries of a
        /// place are loaded and unloaded in turn at the firms' bays, side by side where there are several, as they would be had
        /// each come by road. So the first does not wait for the last.
        /// </summary>
        static List<ulong> HandledAfter(ShuttleJourney j)
        {
            BaySchedule seller = TrafficFreightCarrier.FreeBaysOf(j.FromFirm), buyer = TrafficFreightCarrier.FreeBaysOf(j.ToFirm);
            var done = new List<ulong>(j.Loads.Count);
            foreach (ShuttleGoods g in j.Loads)
            {
                ulong loaded = seller.Book(0, Ticks(g.LoadSeconds), out _, out _);
                done.Add(buyer.Book(loaded, Ticks(g.UnloadSeconds), out _, out _));
            }

            return done;
        }

        static ulong Ticks(float seconds) => (ulong)math.max(0L, (long)math.ceil(seconds * SimConstants.TicksPerSecond));

        /// <summary>
        /// The lorries booked before whose place one may share, for a quote (<see cref="CarShuttles.BestTrip"/>,
        /// <see cref="Core.Freight.RollingRoads.Best"/>), or null at a day an hour, where each real lorry takes its own (#1694).
        /// Where the calendar is fast a train comes once for many real ones, so a place takes as many lorries as there are days
        /// in an hour of play, with the same good from one sender to one receiver. They must still be on their way to the
        /// terminal or queueing there. The one booked first is taken.
        /// </summary>
        public Func<ShuttleLine, int, float, ShuttleQuote> PlaceToShare(CarShuttles shuttles, LorryForTrain lorry, ulong tick)
        {
            if (lorry.Most <= 1) return null;
            return (line, from, thereSeconds) =>
            {
                foreach (ShuttleJourney j in m_Journeys.Values)
                {
                    if (j.Rider != ShuttleRider.Lorry || j.Line != line.Number || j.From != from || j.Leg == ShuttleLeg.Onward || j.Loads.Count >= lorry.Most || !SameWay(j, lorry)) continue;
                    ShuttleQuote q = shuttles.QuoteWith(line, from, ShuttleVehicle.Lorry, j.Ticket, j.Leg == ShuttleLeg.Booked, thereSeconds, tick, SimConstants.TicksPerSecond);
                    if (q.Ok) return q;
                }

                return default;
            };
        }

        /// <summary>The lorry an agent drives to or from a train; null when it drives none.</summary>
        public ShuttleJourney LorryOf(int agent)
        {
            if (agent < 0) return null;
            foreach (ShuttleJourney j in m_Journeys.Values)
            {
                if (j.Agent == agent && j.Rider == ShuttleRider.Lorry) return j;
            }

            return null;
        }

        /// <summary>
        /// The real lorries with a ticket, for the cards (#1694): those that share its place, and the kilograms of all of them.
        /// Of a ticket nobody knows, as many as are drawn, without a weight.
        /// </summary>
        public (int lorries, long kg) Real(long ticket, int drawn) =>
            m_Journeys.TryGetValue(ticket, out ShuttleJourney j) && j.Rider == ShuttleRider.Lorry ? (Math.Max(drawn, j.Loads.Count), j.LoadKg) : (drawn, 0L);

        // Whether a lorry booked before has the same good from the same sender to the same receiver, at the same places on the map.
        static bool SameWay(ShuttleJourney j, in LorryForTrain lorry)
        {
            Shipment s = lorry.Shipment;
            if (j.Vehicle != lorry.Load.Vehicle || j.FromFirm != s.FromFirm || j.ToFirm != s.ToFirm || (j.GoodId ?? string.Empty) != (lorry.Good?.Id ?? string.Empty)) return false;
            bool rolling = RailFreight.IsFreightLine(j.Line); // beyond the map it does not matter which road the goods were priced for
            return (rolling && s.FromFirm < 0 || j.Start.Equals(new float2(s.From.X, s.From.Z))) && (j.ToBeyond || j.To.Equals(new float2(s.To.X, s.To.Z)));
        }

        // The good of the first shipment aboard that is still known: all are of one good.
        GoodDef GoodUnder(ShuttleJourney j)
        {
            foreach (ShuttleGoods g in j.Loads)
            {
                if (GoodOf?.Invoke(g.Shipment) is GoodDef good) return good;
            }

            return null;
        }

        /// <summary>
        /// The load of a lorry saved before its load was (#1695): one shipment, on one real lorry as full as it may be. The
        /// economy, read before this, has the shipment's good unless it is bound beyond the map.
        /// </summary>
        void LoadOfOld(ShuttleJourney j, long shipment, float handling)
        {
            j.Good = GoodOf?.Invoke(shipment);
            long kg = Deliveries.PayloadKg(j.Vehicle);
            if (EconomySession.Current != null && EconomySession.Current.TryGetShipment(shipment, out Shipment s)) kg = Math.Min(kg, Math.Max(0L, s.MassKg));
            j.Loads.Add(new ShuttleGoods { Shipment = shipment, Kg = kg, UnloadSeconds = handling });
        }
    }
}
