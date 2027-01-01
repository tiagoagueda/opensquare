using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Economy
{
    /// <summary>One van or lorry of a haulier's fleet (issue #301).</summary>
    public struct HaulVehicle
    {
        public DeliveryVehicle Kind;

        /// <summary>When it is back at the depot from its last job and free for the next, calendar ms.</summary>
        public long FreeAtMs;
    }

    /// <summary>A haulier's fleet and what it has carried since the game started (issue #301).</summary>
    public sealed class HaulierFleet
    {
        internal readonly List<HaulVehicle> Vehicles = new List<HaulVehicle>();

        public int FirmId { get; internal set; }

        public IReadOnlyList<HaulVehicle> Fleet => Vehicles;

        /// <summary>Jobs taken, vehicle loads they took, thousandths of a tonne-km sold (kg-km), and milliseconds shipments waited for their vehicles all together.</summary>
        public long Jobs { get; internal set; }
        public long Loads { get; internal set; }
        public long KgKm { get; internal set; }
        public long WaitMs { get; internal set; }

        public int Count(DeliveryVehicle kind)
        {
            int n = 0;
            foreach (HaulVehicle v in Vehicles)
            {
                if (v.Kind == kind) n++;
            }

            return n;
        }

        /// <summary>Vehicles out on a job (or on their way back) at a calendar time.</summary>
        public int BusyAt(long calendarMs)
        {
            int n = 0;
            foreach (HaulVehicle v in Vehicles)
            {
                if (v.FreeAtMs > calendarMs) n++;
            }

            return n;
        }
    }

    /// <summary>
    /// Hauliers as agents (issue #301): freight firms whose industry has a
    /// fleet (<see cref="IndustryDef.FleetPerWorkerMilli"/>) carry the road
    /// shipments of the city's firms and sell <see cref="HaulageGoodId"/> by
    /// the tonne-km. A road shipment with a firm paying for it goes with the
    /// local haulier that quotes least (its price per thousand tonne-km times
    /// the route, plus handling) at no more than the outside rate, and can
    /// have its vans and lorries at the seller's door within
    /// <see cref="HaulBookingHorizonMs"/>. The haulier's vehicles each do the
    /// job's loads (<see cref="Deliveries.Split"/>) as round trips from its
    /// depot: out to the pickup, loaded to the delivery, back to the depot.
    /// The goods leave when the last vehicle is at the door; until then the
    /// shipment waits, so a busy fleet delays deliveries. When no local
    /// haulier can, outside hauliers carry it at the outside rate and the
    /// money leaves the city (counted as haulage imported, which is room for
    /// a new haulier). A vehicle is away for the seconds its trip takes on the
    /// roads and at the bays as they are when it is booked
    /// (<see cref="IRoadTimes"/>); with a carrier that has no roads, for the
    /// straight line at the road speed of <see cref="DirectFreight"/>. Routes
    /// cost time to search, so the hauliers are ranked by the straight line
    /// and the roads are asked for the chosen one only, and for the next when
    /// that one cannot be there in time (<see cref="HauliersTried"/>).
    /// Deterministic; saved with the economy.
    /// </summary>
    public sealed partial class EconomyWorld
    {
        /// <summary>The good hauliers sell, a thousand tonne-km a unit (so a milli-unit is a tonne-km).</summary>
        public const string HaulageGoodId = "haulage";

        /// <summary>Longest a haulier lets a shipment wait for its vehicles before it turns the job down.</summary>
        public const long HaulBookingHorizonMs = 12 * EconomyMath.MsPerHour;

        /// <summary>Most hauliers whose trip is looked up on the roads for one job, the best by the straight line first; then it goes with outside hauliers.</summary>
        public const int HauliersTried = 3;

        readonly SortedDictionary<int, HaulierFleet> m_Fleets = new SortedDictionary<int, HaulierFleet>();
        readonly SortedDictionary<(long pickupMs, long id), Shipment> m_WaitingForVehicles = new SortedDictionary<(long, long), Shipment>();
        readonly List<(int vehicle, long freeAtMs)> m_HaulPlan = new List<(int, long)>();
        readonly List<(Firm haulier, long charge, long pickupMs)> m_HaulQuotes = new List<(Firm, long, long)>();
        long[] m_FreeScratch = new long[16];
        readonly HaulLegs?[] m_LegsScratch = new HaulLegs?[3];

        /// <summary>Road shipments carried by the city's hauliers, and by outside hauliers, since the game started.</summary>
        public long HaulsByLocalHauliers { get; private set; }
        public long HaulsByOutsideHauliers { get; private set; }

        /// <summary>Shipments sold and waiting for a haulier's vehicles to come and collect them.</summary>
        public int ShipmentsWaitingForVehicles => m_WaitingForVehicles.Count;

        /// <summary>The fleet of a haulier, or null (not a haulier, or it has not been offered a job yet).</summary>
        public HaulierFleet FleetOf(int firmId) => m_Fleets.TryGetValue(firmId, out HaulierFleet f) ? f : null;

        /// <summary>Whether a shipment is still waiting for its haulier's vehicles, and until when.</summary>
        public bool IsWaitingForVehicles(long shipmentId, out long pickupMs)
        {
            foreach (KeyValuePair<(long pickupMs, long id), Shipment> kv in m_WaitingForVehicles)
            {
                if (kv.Key.id != shipmentId) continue;
                pickupMs = kv.Key.pickupMs;
                return true;
            }

            pickupMs = 0;
            return false;
        }

        long RoadMs(MapPoint a, MapPoint b) =>
            a.DistanceTo(b) * Tuning.DetourMilli / 1000 * 1000 / DirectFreight.SpeedMps[(int)TransportMode.Road];

        /// <summary>The vehicles a haulier's workers run, by kind: its fleet per worker, rounded, and at least one.</summary>
        public static int[] FleetFor(IndustryDef industry, int workers)
        {
            var target = new int[3];
            if (industry?.FleetPerWorkerMilli == null || workers <= 0) return target;
            int most = 0;
            for (int k = 0; k < 3; k++)
            {
                target[k] = (int)(((long)workers * industry.FleetPerWorkerMilli[k] + 500) / 1000);
                if (industry.FleetPerWorkerMilli[k] > industry.FleetPerWorkerMilli[most]) most = k;
            }

            if (target[0] + target[1] + target[2] == 0) target[most] = 1;
            return target;
        }

        /// <summary>The haulier's fleet, grown or shrunk to what its workers run now (new vehicles are free at once; the last of a kind goes first).</summary>
        HaulierFleet SyncFleet(Firm f)
        {
            if (!m_Fleets.TryGetValue(f.Id, out HaulierFleet fleet))
            {
                fleet = new HaulierFleet { FirmId = f.Id };
                m_Fleets.Add(f.Id, fleet);
            }

            int[] target = FleetFor(f.Industry, f.Workers);
            for (int k = 0; k < 3; k++)
            {
                var kind = (DeliveryVehicle)k;
                int have = fleet.Count(kind);
                for (; have < target[k]; have++) fleet.Vehicles.Add(new HaulVehicle { Kind = kind, FreeAtMs = NowMs });
                for (; have > target[k]; have--) fleet.Vehicles.RemoveAt(fleet.Vehicles.FindLastIndex(v => v.Kind == kind));
            }

            return fleet;
        }

        /// <summary>The three drives of a haulier's job, calendar ms, and whether the carrier's roads gave them: its bays are asked for too then.</summary>
        struct HaulLegs
        {
            public bool OnRoads;
            public long ToPickupMs, LoadedMs, BackMs;
        }

        HaulLegs LegsOf(IRoadTimes roads, Firm depot, in Shipment s, DeliveryVehicle kind)
        {
            int loaded = roads?.DriveSeconds(s.From, s.To, kind) ?? -1;
            var legs = new HaulLegs { OnRoads = loaded >= 0, ToPickupMs = RoadMs(depot.Position, s.From), BackMs = RoadMs(s.To, depot.Position) };
            if (!legs.OnRoads)
            {
                legs.LoadedMs = DirectFreight.LoadingMs + RoadMs(s.From, s.To);
                return legs;
            }

            legs.LoadedMs = loaded * 1000L;
            // Where only the depot is off the roads, the straight line stands for that drive.
            int to = roads.DriveSeconds(depot.Position, s.From, kind), back = roads.DriveSeconds(s.To, depot.Position, kind);
            if (to >= 0) legs.ToPickupMs = to * 1000L;
            if (back >= 0) legs.BackMs = back * 1000L;
            return legs;
        }

        /// <summary>
        /// When the fleet's vehicles could be at the pickup for all the loads, and
        /// which vehicle takes each (and is then free again); false when no
        /// vehicle of the fleet is big enough for a load, or none is free within
        /// <see cref="HaulBookingHorizonMs"/>. By the straight line without
        /// <paramref name="roads"/>. Changes nothing.
        /// </summary>
        bool PlanHaul(HaulierFleet fleet, Firm depot, in Shipment s, List<DeliveryLoad> loads, IRoadTimes roads, List<(int, long)> plan, out long pickupMs)
        {
            plan.Clear();
            pickupMs = NowMs;
            int n = fleet.Vehicles.Count;
            if (n == 0) return false;
            if (m_FreeScratch.Length < n) m_FreeScratch = new long[Math.Max(n, m_FreeScratch.Length * 2)];
            for (int v = 0; v < n; v++) m_FreeScratch[v] = fleet.Vehicles[v].FreeAtMs;

            Array.Clear(m_LegsScratch, 0, m_LegsScratch.Length);
            foreach (DeliveryLoad load in loads)
            {
                int best = -1;
                long bestStart = 0;
                for (int v = 0; v < n; v++)
                {
                    DeliveryVehicle kind = fleet.Vehicles[v].Kind;
                    if (Deliveries.PayloadKg(kind) < load.MassKg) continue;
                    long start = Math.Max(NowMs, m_FreeScratch[v]);
                    // The first free; on a tie the smallest vehicle that takes the load.
                    if (best < 0 || start < bestStart || start == bestStart && kind < fleet.Vehicles[best].Kind)
                    {
                        best = v;
                        bestStart = start;
                    }
                }

                if (best < 0 || bestStart - NowMs > HaulBookingHorizonMs) return false; // no route is looked for in vain
                DeliveryVehicle taken = fleet.Vehicles[best].Kind;
                HaulLegs legs = m_LegsScratch[(int)taken] ??= LegsOf(roads, depot, s, taken);
                long pickup = bestStart + legs.ToPickupMs, there = pickup + legs.LoadedMs;
                if (legs.OnRoads)
                {
                    var carried = new DeliveryLoad { Vehicle = taken, MassKg = load.MassKg };
                    there += roads.BaySeconds(s, carried, false, (pickup - NowMs) / 1000) * 1000L;
                    there += roads.BaySeconds(s, carried, true, (there - NowMs) / 1000) * 1000L;
                }

                long free = there + legs.BackMs;
                m_FreeScratch[best] = free;
                plan.Add((best, free));
                pickupMs = Math.Max(pickupMs, pickup);
            }

            return true;
        }

        /// <summary>
        /// Finds the haulier for a road shipment a firm pays <paramref name="outsideCharge"/>
        /// of freight for (at the outside rate), books its vehicles and moves the money:
        /// the haulier is paid its quote and the payer gets back what it saved. Returns
        /// true with the time its vehicles are at the door when a local haulier takes it;
        /// false when outside hauliers carry it (or the economy has no haulage good).
        /// </summary>
        bool ArrangeHaulage(in Shipment s, Firm payer, long outsideCharge, out long pickupMs)
        {
            pickupMs = NowMs;
            GoodDef haulage = Catalog.Good(HaulageGoodId);
            if (haulage == null || payer == null) return false;
            int g = haulage.Index;
            long kgKm = EconomyMath.MulDiv(s.MassKg, s.From.DistanceTo(s.To) * Tuning.DetourMilli / 1000, 1000);
            long handling = EconomyMath.MulDiv(Tuning.HandlingCentsPerTonne, s.MassKg, 1000);
            long outsideRate = Tuning.FreightCentsPerTonneKm[(int)TransportMode.Road] * 1000;
            if (m_OfferingDirty) RebuildOffering();

            // First by the straight line, with no route searched: the cheapest; at the same price the one at the
            // door first (then the older firm, by the order of the offers).
            var roads = Services.Freight as IRoadTimes;
            int most = roads == null ? 1 : HauliersTried;
            m_HaulQuotes.Clear();
            List<DeliveryLoad> loads = null;
            foreach (Firm h in m_Offering[g])
            {
                if (!h.Industry.IsHaulier || h == payer || h.State != FirmState.Active || h.Workers == 0 || h.WorkPermille == 0) continue;
                // Its price is per thousand tonne-km (a kilogram-kilometre is a millionth of that), and
                // never more than the outside rate; nor is the charge, whatever the rounding.
                if (h.Price[g] > outsideRate) continue;
                long charge = Math.Min(outsideCharge, handling + EconomyMath.MulDiv(kgKm, h.Price[g], 1_000_000));
                if (m_HaulQuotes.Count == most && charge > m_HaulQuotes[most - 1].charge) continue;
                loads ??= Deliveries.Split(s.MassKg);
                HaulierFleet fleet = SyncFleet(h);
                if (!PlanHaul(fleet, h, s, loads, null, m_HaulPlan, out long pickup) || pickup - NowMs > HaulBookingHorizonMs) continue;
                int at = m_HaulQuotes.Count;
                while (at > 0 && (charge < m_HaulQuotes[at - 1].charge || charge == m_HaulQuotes[at - 1].charge && pickup < m_HaulQuotes[at - 1].pickupMs)) at--;
                if (at == most) continue;
                if (m_HaulQuotes.Count == most) m_HaulQuotes.RemoveAt(most - 1);
                m_HaulQuotes.Insert(at, (h, charge, pickup));
            }

            // Then the roads, in that order: the first whose vehicles are there in time by them has the job.
            Firm best = null;
            long bestCharge = 0;
            foreach ((Firm haulier, long charge, _) in m_HaulQuotes)
            {
                if (!PlanHaul(m_Fleets[haulier.Id], haulier, s, loads, roads, m_HaulPlan, out pickupMs) || pickupMs - NowMs > HaulBookingHorizonMs) continue;
                best = haulier;
                bestCharge = charge;
                break;
            }

            if (best == null)
            {
                // Outside hauliers: the freight leaves the city, and shows as room for a haulier.
                HaulsByOutsideHauliers++;
                m_ThisMonth[g].ImportedMu += kgKm / 1000;
                m_ThisMonth[g].ImportValueCents += outsideCharge;
                m_ThisMonth[g].ImportCents += outsideCharge;
                pickupMs = NowMs;
                return false;
            }

            HaulierFleet booked = m_Fleets[best.Id];
            foreach ((int vehicle, long freeAtMs) in m_HaulPlan)
            {
                HaulVehicle v = booked.Vehicles[vehicle];
                v.FreeAtMs = freeAtMs;
                booked.Vehicles[vehicle] = v;
            }

            booked.Jobs++;
            booked.Loads += m_HaulPlan.Count;
            booked.KgKm += kgKm;
            booked.WaitMs += pickupMs - NowMs;
            HaulsByLocalHauliers++;

            long saved = outsideCharge - bestCharge;
            payer.Cash += saved;
            payer.ThisMonth.Freight -= saved;
            best.Cash += bestCharge;
            best.ThisMonth.Sales += bestCharge;
            long tkm = kgKm / 1000;
            best.SoldToday[g] += tkm;
            best.Stock[g] = Math.Max(0, best.Stock[g] - tkm);
            m_ThisMonth[g].ConsumedMu += tkm;
            m_ThisMonth[g].PriceSumCents += best.Price[g];
            m_ThisMonth[g].PriceCount++;
            return true;
        }

        /// <summary>
        /// Whether a shipment whose vehicles are at the door at <paramref name="pickupMs"/> leaves
        /// in the economy's hour that starts now: the vehicles are there before the half hour.
        /// </summary>
        bool CollectedThisHour(long pickupMs) => pickupMs < NowMs + EconomyMath.MsPerHour / 2;

        /// <summary>Holds a shipment until its haulier's vehicles are at the door, unless that is this hour.</summary>
        bool WaitForVehicles(in Shipment s, long pickupMs)
        {
            if (CollectedThisHour(pickupMs)) return false;
            m_WaitingForVehicles.Add((pickupMs, s.Id), s);
            return true;
        }

        /// <summary>Each hour: shipments whose vehicles are at the door this hour leave, in pickup order.</summary>
        void DispatchCollectedHauls()
        {
            while (m_WaitingForVehicles.Count > 0)
            {
                KeyValuePair<(long pickupMs, long id), Shipment> first = Min(m_WaitingForVehicles);
                if (!CollectedThisHour(first.Key.pickupMs)) break;
                m_WaitingForVehicles.Remove(first.Key);
                Shipment s = first.Value;
                s.DispatchedMs = NowMs;
                if (m_InTransit.ContainsKey(s.Id)) m_InTransit[s.Id] = s;
                Services.Freight.Dispatch(s);
                int days = DaysByCarrier(s); // as Order does with one that leaves at once (#1694)
                if (days >= 0) m_Firms[s.ToFirm].DeliveryDays[s.Good] = Math.Max(days, m_Firms[s.ToFirm].DeliveryDays[s.Good] / 2);
            }
        }

        static KeyValuePair<(long, long), Shipment> Min(SortedDictionary<(long, long), Shipment> d)
        {
            foreach (KeyValuePair<(long, long), Shipment> kv in d) return kv;
            throw new InvalidOperationException();
        }

        // ---------------- Saving (economy save version 11) ----------------

        void WriteHauliers(BinaryWriter w)
        {
            w.Write(HaulsByLocalHauliers);
            w.Write(HaulsByOutsideHauliers);
            w.Write(m_Fleets.Count);
            foreach (HaulierFleet f in m_Fleets.Values)
            {
                w.Write(f.FirmId);
                w.Write(f.Jobs);
                w.Write(f.Loads);
                w.Write(f.KgKm);
                w.Write(f.WaitMs);
                w.Write(f.Vehicles.Count);
                foreach (HaulVehicle v in f.Vehicles)
                {
                    w.Write((byte)v.Kind);
                    w.Write(v.FreeAtMs);
                }
            }

            w.Write(m_WaitingForVehicles.Count);
            foreach (KeyValuePair<(long pickupMs, long id), Shipment> kv in m_WaitingForVehicles)
            {
                w.Write(kv.Key.pickupMs);
                WriteShipment(w, kv.Value);
            }
        }

        void ReadHauliers(BinaryReader r)
        {
            ClearHauliers();
            HaulsByLocalHauliers = r.ReadInt64();
            HaulsByOutsideHauliers = r.ReadInt64();
            int fleets = r.ReadInt32();
            for (int i = 0; i < fleets; i++)
            {
                var f = new HaulierFleet
                {
                    FirmId = r.ReadInt32(),
                    Jobs = r.ReadInt64(),
                    Loads = r.ReadInt64(),
                    KgKm = r.ReadInt64(),
                    WaitMs = r.ReadInt64(),
                };
                int vehicles = r.ReadInt32();
                for (int v = 0; v < vehicles; v++)
                {
                    var kind = (DeliveryVehicle)r.ReadByte();
                    f.Vehicles.Add(new HaulVehicle { Kind = kind, FreeAtMs = r.ReadInt64() });
                }

                m_Fleets[f.FirmId] = f;
            }

            int waiting = r.ReadInt32();
            for (int i = 0; i < waiting; i++)
            {
                long pickup = r.ReadInt64();
                Shipment s = ReadShipment(r);
                m_WaitingForVehicles[(pickup, s.Id)] = s;
                if (s.ToFirm < 0) m_Leaving[s.Id] = s; // sold beyond the map: the goods lens shows it (#1358)
            }
        }

        /// <summary>Saves from before hauliers (economy version 10 and older): no fleets yet, nothing waiting.</summary>
        void ClearHauliers()
        {
            m_Fleets.Clear();
            m_WaitingForVehicles.Clear();
            HaulsByLocalHauliers = 0;
            HaulsByOutsideHauliers = 0;
        }
    }
}
