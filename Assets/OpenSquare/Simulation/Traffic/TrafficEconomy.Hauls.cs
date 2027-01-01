using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    // What a trip takes a haulier's vehicle on the roads and at the bays as they are now (issues #1694 and #1949, docs/ECONOMY.md
    // "Hauliers"). Only asked: nothing is booked, counted or saved.
    public sealed partial class TrafficFreightCarrier : IRoadTimes
    {
        // Ways asked for in this tick: every haulier that quotes for a shipment asks for its loaded leg.
        readonly Dictionary<(MapPoint from, MapPoint to, DeliveryVehicle vehicle), int> m_Ways = new();
        TrafficSim m_WaysOn;
        ulong m_WaysAt;

        public int DriveSeconds(MapPoint from, MapPoint to, DeliveryVehicle vehicle)
        {
            Bind();
            if (m_Bound == null || m_Locator == null || NoRoadFreight) return -1;
            ulong now = m_Tick();
            if (m_WaysOn != m_Bound || m_WaysAt != now)
            {
                m_Ways.Clear();
                m_WaysOn = m_Bound;
                m_WaysAt = now;
            }

            if (m_Ways.TryGetValue((from, to, vehicle), out int known)) return known;
            float seconds = m_Locator.TryNearest(new float2(from.X, from.Z), TravelMode.Car, MaxAccessMetres, out int fromLane, out float fromAlong, out _)
                && m_Locator.TryNearest(new float2(to.X, to.Z), TravelMode.Car, MaxAccessMetres, out int toLane, out float toAlong, out _)
                ? m_Bound.RouteSeconds(TravelMode.Car, fromLane, fromAlong, toLane, toAlong, ProfileOf(vehicle))
                : -1f;
            return m_Ways[(from, to, vehicle)] = seconds < 0f ? -1 : (int)math.ceil(seconds);
        }

        public int BaySeconds(in Shipment shipment, DeliveryLoad load, bool unloading, long inSeconds)
        {
            int firm = unloading ? shipment.ToFirm : shipment.FromFirm;
            BayKind kind = BayKindOf(firm, shipment.LinkId);
            double seconds = Deliveries.HandlingSeconds(load, CargoOf(shipment.Good), kind);
            // At the kerb nobody queues. A bay nobody has used yet is free. Nor does the queue at the map edge count: those docks stand
            // for all the places beyond the map, and no haulier waits there behind the lorries for every other one.
            if (firm >= 0 && kind != BayKind.Kerbside && m_Bays.TryGetValue(firm, out BaySchedule bays))
            {
                ulong free = bays.FreeAt(0), now = m_Tick();
                for (int i = 1; i < bays.Bays; i++) free = math.min(free, bays.FreeAt(i));
                // A bay works RoadPace times as fast as the vehicles drive, so a second of its queue is as many real ones.
                if (free > now) seconds += math.max(0.0, (free - now) / (double)SimConstants.TicksPerSecond * RoadPace - inSeconds);
            }

            return (int)math.ceil(math.min(seconds, int.MaxValue / 2));
        }
    }
}
