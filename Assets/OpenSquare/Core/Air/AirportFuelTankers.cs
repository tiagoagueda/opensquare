using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Air
{
    /// <summary>Where the road tankers drive: the traffic on the player's roads, or in tests anything.</summary>
    public interface IFuelRoads
    {
        /// <summary>Puts a tanker on the roads at <paramref name="tick"/>; its traffic agent, or -1 when no road leads there.</summary>
        int Drive(float fromX, float fromZ, float toX, float toZ, ulong tick);
    }

    /// <summary>Where a road tanker's trip is.</summary>
    public enum FuelTripPhase : byte
    {
        /// <summary>It leaves at <see cref="FuelTrip.At"/>.</summary>
        Waiting,

        /// <summary>On the roads, as <see cref="FuelTrip.Agent"/>.</summary>
        Driving,

        /// <summary>No road leads there: it arrives at <see cref="FuelTrip.At"/>, by an estimate.</summary>
        Estimated,

        /// <summary>At the rack, unloaded at <see cref="FuelTrip.At"/>.</summary>
        Unloading,
    }

    /// <summary>One road tanker's trip to a rack.</summary>
    public sealed class FuelTrip
    {
        /// <summary><see cref="Airport.Number"/> and the rack's part id.</summary>
        public int Airport, Rack;

        /// <summary>What it brings: one load, or several when the calendar runs faster than a tanker can drive.</summary>
        public long Litres;
        public int Loads;

        public FuelTripPhase Phase;
        public int Agent = -1;

        /// <summary>The movement-clock tick its phase ends (but <see cref="FuelTripPhase.Driving"/>'s, which the traffic ends).</summary>
        public ulong At;

        /// <summary>It drove in on the roads, so it drives back too.</summary>
        public bool Drove;
        public float FromX, FromZ, ToX, ToZ;
    }

    /// <summary>
    /// The road tankers that bring fuel to the airports' racks (issue #1442,
    /// docs/AVIATION.md "Fuel"). Each day a rack sends for whole loads, as many as
    /// the tanks have room for beside what is on its way and with what the planes
    /// will have used by the time they come, up to what it unloads and its tankers
    /// haul a day; each drives from the refinery, depot or road
    /// into the map nearest to it, unloads and drives back empty. The fuel is in
    /// the tanks only once it is unloaded, so a jam delays it. A tanker the
    /// traffic loses has arrived, and one that finds the tanks full waits at the
    /// rack: fuel never vanishes. The calendar may run far
    /// faster than traffic moves: a day's loads then go in as many drives as the
    /// tankers can make that day, each bringing several. Saved by <see cref="Write"/>.
    /// </summary>
    public sealed class AirportTankers
    {
        /// <summary>An estimated drive: 1.3 times the straight line at 50 km/h, at least a minute; 10 km when the source is not known.</summary>
        const double MetresPerSecond = 50 / 3.6, Detour = 1.3, UnknownM = 10_000;

        /// <summary>The least time a tanker stands at the rack, seconds of movement.</summary>
        const int MinUnloadSeconds = 10;

        /// <summary>How often a tanker at full tanks tries again, seconds of movement.</summary>
        const int FullRetrySeconds = 10;

        readonly List<FuelTrip> m_Trips = new List<FuelTrip>();

        /// <summary>The trips under way, in the order they were sent.</summary>
        public IReadOnlyList<FuelTrip> Trips => m_Trips;

        /// <summary>The litres on their way to an airport.</summary>
        public long OnTheWayL(int airport)
        {
            long sum = 0;
            foreach (FuelTrip t in m_Trips)
            {
                if (t.Airport == airport) sum += t.Litres;
            }

            return sum;
        }

        static ulong EstimateTicks(FuelTrip t)
        {
            double dx = t.ToX - t.FromX, dz = t.ToZ - t.FromZ, metres = Math.Sqrt(dx * dx + dz * dz);
            if (metres < 1) metres = UnknownM;
            return (ulong)Math.Ceiling(Math.Max(60, metres * Detour / MetresPerSecond) * SimConstants.TicksPerSecond);
        }

        static ulong UnloadTicks(int loads, long msPerTick, AerodromeRules r) =>
            (ulong)Math.Max(MinUnloadSeconds * SimConstants.TicksPerSecond, (long)(loads * r.FuelRackUnloadMin * 60_000 / Math.Max(1, msPerTick)));

        /// <summary>Sends an airport's road tankers for <paramref name="day"/>, leaving from <paramref name="tick"/> on.</summary>
        public void Send(Airport airport, long day, FuelMap map, ulong tick, long msPerTick, AerodromeRules rules)
        {
            AirportPlan plan = airport.Plan;
            if (AirportFuel.IsDown(plan, FuelReceiptMode.Road, day)) return;
            long capacity = AirportFuel.CapacityL(plan, day, rules);
            if (capacity <= 0) return;
            long stock = AirportFuel.StockL(plan, day, rules), way = OnTheWayL(airport.Number);
            long room = capacity - stock - way;
            // On a fast calendar the drive takes days: what the planes use until then beyond the pipelines' share is sent for too,
            // or a small farm far from its source could never be kept supplied.
            long piped = AirportFuel.IsDown(plan, FuelReceiptMode.Pipeline, day) ? 0 : AirportFuel.ReceiptLitresPerDay(plan, FuelReceiptMode.Pipeline, day, rules);
            piped += AirportFuel.ReceiptLitresPerDay(plan, FuelReceiptMode.Rail, day, rules);   // and by rail (issue #1421)
            long usePerDay = Math.Max(0, plan.Fuel.DemandAvgL - piped), ahead = 0;
            long full = Math.Max(1, (long)Math.Round(rules.FuelTankerM3 * AirportFuel.LitresPerM3));
            foreach (AirportPart rack in plan.Of(AirportPartKind.FuelRack))
            {
                int fleet = Math.Max(0, rack.Value);
                if (fleet == 0 || !rack.IsOpenOn(day) || !AirportFuel.Joins(plan, rack.At, day, rules)) continue;
                FuelTrip pattern = Pattern(rack, map);
                long used = (long)Math.Round(usePerDay * ((EstimateTicks(pattern) + UnloadTicks(1, msPerTick, rules)) / (double)TicksPerDay(msPerTick)));
                if (used > ahead)
                {
                    room += used - ahead;   // the racks share the planes' use: the furthest one's days count once
                    ahead = used;
                }

                if (room <= 0) continue;
                // Whole loads only; a tank too small for one takes what there is room for once it is half empty.
                long load = full;
                if (room < full)
                {
                    if ((stock + way) * 2 > capacity) continue;
                    load = room;
                }

                double perDay = AirportFuel.RoadLitresPerDay(rack, rules) / (double)full;
                long allowed = (long)Math.Floor((day + 1) * perDay) - (long)Math.Floor(day * perDay);   // a fraction of a load a day adds up over the days
                int loads = (int)Math.Min(100_000, Math.Min(allowed, room / load));
                if (loads <= 0) continue;
                room -= loads * load;
                way += loads * load;
                SendLoads(airport.Number, rack, pattern, fleet, loads, load, tick, msPerTick, rules);
            }
        }

        static long TicksPerDay(long msPerTick) => Math.Max(1, 86_400_000L / Math.Max(1, msPerTick));

        /// <summary>A drive to a rack: where from and where to.</summary>
        static FuelTrip Pattern(AirportPart rack, FuelMap map)
        {
            (float x, float z) = rack.At;
            var pattern = new FuelTrip { ToX = x, ToZ = z, FromX = x, FromZ = z };
            if (map != null && map.TankersFrom(rack.At, out MapPoint from))
            {
                pattern.FromX = from.X;
                pattern.FromZ = from.Z;
            }

            return pattern;
        }

        void SendLoads(int airport, AirportPart rack, FuelTrip pattern, int fleet, int loads, long load, ulong tick, long msPerTick, AerodromeRules rules)
        {
            long ticksPerDay = TicksPerDay(msPerTick);
            int vehicles = Math.Min(loads, fleet);
            long round = (long)(2 * EstimateTicks(pattern) + UnloadTicks(1, msPerTick, rules));
            int drives = (int)Math.Min(loads, vehicles * Math.Max(1, ticksPerDay / round));
            long gap = Math.Max(1, Math.Min(round, ticksPerDay) / vehicles);
            for (int i = 0; i < drives; i++)
            {
                int n = loads / drives + (i < loads % drives ? 1 : 0);
                m_Trips.Add(new FuelTrip
                {
                    Airport = airport, Rack = rack.Id, Loads = n, Litres = n * load, Phase = FuelTripPhase.Waiting,
                    At = tick + (ulong)(i / vehicles * round + i % vehicles * gap),
                    FromX = pattern.FromX, FromZ = pattern.FromZ, ToX = pattern.ToX, ToZ = pattern.ToZ,
                });
            }
        }

        /// <summary>The tankers of an airport that have not left yet stay at home (a strike).</summary>
        public void CancelWaiting(int airport) => m_Trips.RemoveAll(t => t.Airport == airport && t.Phase == FuelTripPhase.Waiting);

        /// <summary>Moves the trips on to <paramref name="tick"/>: tankers leave, those there unload into the tanks and drive back.</summary>
        public void Update(ulong tick, long msPerTick, AirportBook book, IFuelRoads roads, AerodromeRules rules = null)
        {
            if (m_Trips.Count == 0) return;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            bool done = false;
            foreach (FuelTrip t in m_Trips)
            {
                if (t.Phase == FuelTripPhase.Driving || tick < t.At) continue;
                switch (t.Phase)
                {
                    case FuelTripPhase.Waiting:
                        // At most twice the rack's tankers drive in at once: on a fast calendar the rest arrive by the estimate.
                        t.Agent = roads != null && Inbound(t) < 2 * (book.Find(t.Airport)?.Plan?.Find(t.Rack)?.Value ?? 0)
                            ? roads.Drive(t.FromX, t.FromZ, t.ToX, t.ToZ, tick) : -1;
                        t.Drove = t.Agent >= 0;
                        t.Phase = t.Drove ? FuelTripPhase.Driving : FuelTripPhase.Estimated;
                        t.At = tick + EstimateTicks(t);
                        break;
                    case FuelTripPhase.Estimated:
                        t.Phase = FuelTripPhase.Unloading;
                        t.At = tick + UnloadTicks(t.Loads, msPerTick, r);
                        break;
                    default:
                        t.Litres -= Unload(book.Find(t.Airport)?.Plan, book.Day, t.Litres, r);
                        if (t.Litres > 0)
                        {
                            t.At = tick + FullRetrySeconds * SimConstants.TicksPerSecond;   // the tanks are full: it waits with the rest
                            break;
                        }

                        if (t.Drove) roads?.Drive(t.ToX, t.ToZ, t.FromX, t.FromZ, tick);   // empty, not followed: the traffic keeps it as any other
                        done = true;
                        break;
                }
            }

            if (done) m_Trips.RemoveAll(t => t.Litres <= 0);
        }

        /// <summary>The tankers driving in to the same rack as a trip.</summary>
        int Inbound(FuelTrip to)
        {
            int n = 0;
            foreach (FuelTrip t in m_Trips)
            {
                if (t.Phase == FuelTripPhase.Driving && t.Airport == to.Airport && t.Rack == to.Rack) n++;
            }

            return n;
        }

        /// <summary>Puts a tanker's litres into the tanks; how many it is rid of (all of them when the airport or its farm is gone).</summary>
        static long Unload(AirportPlan plan, long day, long litres, AerodromeRules r)
        {
            if (plan == null || !AirportFuel.HasFarm(plan, day)) return litres;
            long stock = AirportFuel.StockL(plan, day, r);
            long add = Math.Max(0, Math.Min(litres, AirportFuel.CapacityL(plan, day, r) - stock));
            plan.Fuel.StockL = stock + add;
            plan.Fuel.DeliveredRoadL += add;
            if (plan.Fuel.StockL > 0) plan.Fuel.DryDays = 0;
            return add;
        }

        /// <summary>Whether a traffic agent is a tanker on its way to a rack.</summary>
        public bool Drives(int agent) => Find(agent) != null;

        FuelTrip Find(int agent)
        {
            foreach (FuelTrip t in m_Trips)
            {
                if (t.Phase == FuelTripPhase.Driving && t.Agent == agent) return t;
            }

            return null;
        }

        /// <summary>A tanker's trip on the traffic ended: it is at the rack.</summary>
        public void DriveEnded(int agent, ulong tick)
        {
            FuelTrip t = Find(agent);
            if (t != null) Arrive(t, tick);
        }

        /// <summary>The traffic changed: the tankers it no longer has (<paramref name="kept"/> says no; null: all of them) are at their racks.</summary>
        public void LoseAgents(Predicate<int> kept, ulong tick)
        {
            foreach (FuelTrip t in m_Trips)
            {
                if (t.Phase == FuelTripPhase.Driving && (kept == null || !kept(t.Agent))) Arrive(t, tick);
            }
        }

        /// <summary>There: it unloads from the next update on.</summary>
        static void Arrive(FuelTrip t, ulong tick)
        {
            t.Agent = -1;
            t.Phase = FuelTripPhase.Estimated;
            t.At = tick;
        }

        public void Clear() => m_Trips.Clear();

        public void Write(BinaryWriter w)
        {
            w.Write(m_Trips.Count);
            foreach (FuelTrip t in m_Trips)
            {
                w.Write(t.Airport);
                w.Write(t.Rack);
                w.Write(t.Litres);
                w.Write(t.Loads);
                w.Write((byte)t.Phase);
                w.Write(t.Agent);
                w.Write(t.At);
                w.Write(t.Drove);
                w.Write(t.FromX);
                w.Write(t.FromZ);
                w.Write(t.ToX);
                w.Write(t.ToZ);
            }
        }

        public void Read(BinaryReader r)
        {
            m_Trips.Clear();
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                m_Trips.Add(new FuelTrip
                {
                    Airport = r.ReadInt32(), Rack = r.ReadInt32(), Litres = r.ReadInt64(), Loads = r.ReadInt32(),
                    Phase = (FuelTripPhase)r.ReadByte(), Agent = r.ReadInt32(), At = r.ReadUInt64(), Drove = r.ReadBoolean(),
                    FromX = r.ReadSingle(), FromZ = r.ReadSingle(), ToX = r.ReadSingle(), ToZ = r.ReadSingle(),
                });
            }
        }
    }
}
