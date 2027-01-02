using System.Collections.Generic;
using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using AgentMode = OpenSquare.Core.Traffic.TravelMode;
using PeopleMode = OpenSquare.Core.People.TravelMode;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>Who rides a car shuttle (#1197): a car trip of people, a lorry's load of a shipment, a coach of a line, or a vehicle of the through traffic (#1414).</summary>
    public enum ShuttleRider : byte
    {
        Trip = 1,
        Lorry = 2,
        Coach = 3,

        /// <summary>From beyond the map to beyond it, over the crossing (issue #1414, <see cref="CrossingDemand"/>).</summary>
        Crossing = 4,
    }

    /// <summary>Where a shuttle journey is (#1197): driving to the terminal, booked there (queueing or aboard), driving on from the other end.</summary>
    public enum ShuttleLeg : byte
    {
        ToTerminal = 1,
        Booked = 2,
        Onward = 3,
    }

    /// <summary>One real lorry's load on a shuttle: what it has of its shipment (#1695).</summary>
    public struct ShuttleGoods
    {
        public long Shipment;

        /// <summary>Kilograms on this real lorry.</summary>
        public long Kg;

        /// <summary>Seconds of its own loading and unloading.</summary>
        public float LoadSeconds, UnloadSeconds;
    }

    /// <summary>One journey with a car shuttle (#1197): its ticket on the shuttle, where it is, and what to do when it ends.</summary>
    public sealed class ShuttleJourney
    {
        public long Ticket;
        public ShuttleRider Rider;
        public ShuttleLeg Leg;

        /// <summary>The shuttle line and the end it boards at.</summary>
        public int Line;
        public byte From;
        public ShuttleVehicle Kind;

        /// <summary>
        /// The places it takes on a train. 0 (#1581): its vehicles are among the many real ones that a place stands for
        /// (<see cref="CarriedVehicles.Places"/>). It drives to the terminal and on like the others, and in between takes the
        /// time quoted there, without a booking.
        /// </summary>
        public int Count = 1;

        /// <summary>Movement-clock tick a journey without a place is across (<see cref="Count"/> 0, booked); 0 before.</summary>
        public ulong AcrossTick;

        /// <summary>The traffic agent driving its leg now, or -1.</summary>
        public int Agent = -1;

        /// <summary>Movement-clock tick it set off.</summary>
        public ulong StartTick;

        /// <summary>Where it ends on the map, and whether it ends beyond the map edge instead (it left by the shuttle).</summary>
        public float2 To;
        public bool ToBeyond;

        /// <summary>A people's trip: the trip it stands for.</summary>
        public TripRequest Trip;

        /// <summary>
        /// A lorry: the load of each real lorry it is drawn for, in the order they came (#1694). All of one good; one at a day an
        /// hour, later those that share its place, of its own shipment or of others.
        /// </summary>
        public readonly List<ShuttleGoods> Loads = new List<ShuttleGoods>(1);

        /// <summary>A lorry: the kind of vehicle.</summary>
        public DeliveryVehicle Vehicle;

        /// <summary>A lorry: the seconds its way takes by road, for when it is left behind; 0: its goods are there at once then (at a day an hour).</summary>
        public float RoadSeconds;

        /// <summary>A lorry of a save that did not say whose goods it has: nobody shares its place.</summary>
        public const int NotKnown = -2;

        /// <summary>A lorry: the firm its goods are from and the one they go to, each -1 for beyond the map; and where it set off on the map (the origin for one that comes in by rolling road).</summary>
        public int FromFirm = NotKnown, ToFirm = NotKnown;
        public float2 Start;

        /// <summary>A coach: its line and its place in the line's runs.</summary>
        public int CoachLine, CoachRun;

        /// <summary>
        /// A lorry: its good, for its card (#1363) and for the vehicle it drives as: a rolling road's has it from the start.
        /// Saved by its id since version 3 (#1695); from an older save its shipment's, or null when nobody knows the shipment.
        /// </summary>
        public GoodDef Good
        {
            // Looked up when asked: a loaded game has its goods only once its economy is read.
            get => m_Good ??= string.IsNullOrEmpty(GoodId) ? null : EconomySession.Catalog?.Good(GoodId);
            set
            {
                m_Good = value;
                GoodId = value?.Id;
            }
        }

        GoodDef m_Good;

        /// <summary>The good's id, kept also when the game no longer has the good (a mod taken away).</summary>
        public string GoodId { get; internal set; }

        /// <summary>A lorry: the kilograms on the real lorry that is drawn, the first that took the place. Those that share it have their own.</summary>
        public long OwnKg => Loads.Count > 0 ? Loads[0].Kg : 0;

        /// <summary>A lorry: the kilograms of all that share its place.</summary>
        public long LoadKg
        {
            get
            {
                long kg = 0;
                foreach (ShuttleGoods g in Loads) kg += g.Kg;
                return kg;
            }
        }
    }

    /// <summary>A shipment's load that crossed by shuttle and was unloaded (for the freight carrier).</summary>
    public struct ShuttleFreightArrival
    {
        public long Shipment;
        public ulong Tick;
    }

    /// <summary>
    /// The journeys with car shuttles (#1197, docs/TRANSIT.md "Car shuttles"): each drives through
    /// traffic to its terminal (a car trip as a car, a lorry as a lorry), is booked there with a
    /// ticket (<see cref="ShuttleArrival.Ticket"/>), rides, and when its last vehicle drives off at
    /// the other end (<see cref="CarShuttles.TakeReleased"/>) drives on to where it goes. A coach
    /// of a line drives as its line's run (BusService.Shuttles.cs); here it is only booked and
    /// released. Agents follow road edits as the taxis' do: those the rebuilt traffic kept drive on,
    /// the others' legs end at once. Saved with the shuttles (<see cref="CarShuttleSaveSection"/>).
    /// </summary>
    public sealed partial class CarShuttleJourneys
    {
        /// <summary>How far from a place the nearest lane may be, metres.</summary>
        const float MaxAccessMetres = 2000f;

        readonly SortedDictionary<long, ShuttleJourney> m_Journeys = new SortedDictionary<long, ShuttleJourney>();
        readonly Dictionary<int, long> m_ByAgent = new Dictionary<int, long>();
        readonly List<(int agent, bool arrived)> m_Ended = new List<(int, bool)>();
        readonly List<ShuttleRelease> m_Released = new List<ShuttleRelease>();
        readonly List<ShuttleJourney> m_Across = new List<ShuttleJourney>();
        readonly List<TripOutcome> m_Outcomes = new List<TripOutcome>();
        readonly List<ShuttleFreightArrival> m_Freight = new List<ShuttleFreightArrival>();
        readonly List<(int line, int run, int end, bool lost)> m_Coaches = new List<(int, int, int, bool)>();
        readonly List<(int line, ShuttleVehicle kind, bool booked)> m_AtGate = new List<(int, ShuttleVehicle, bool)>();
        TrafficSim m_Bound;
        LaneLocator m_Locator;
        long m_NextTicket = 1;

        /// <summary>Journeys under way, by ticket.</summary>
        public IReadOnlyDictionary<long, ShuttleJourney> Journeys => m_Journeys;

        /// <summary>Where the real vehicles that take a shuttle are counted (issue #1414); null: nowhere.</summary>
        public ShuttleRecords Records { get; set; }

        /// <summary>The traffic the agents drive on now.</summary>
        public TrafficSim Bound => m_Bound;

        /// <summary>Journeys by who rides, for the panel: car trips, lorries, coaches.</summary>
        public int CountOf(ShuttleRider rider)
        {
            int n = 0;
            foreach (ShuttleJourney j in m_Journeys.Values)
            {
                if (j.Rider == rider) n++;
            }

            return n;
        }

        // ---------------------------------------------------------------- traffic

        public void Follow(TrafficSim sim, ulong tick)
        {
            if (sim == m_Bound) return;
            bool followed = sim != null && m_Bound != null && sim.Predecessor == m_Bound;
            Bind(sim, followed, tick);
        }

        /// <summary>After a loaded game: drives on <paramref name="sim"/>, keeping the agents it still has when <paramref name="sameTraffic"/>.</summary>
        public void Adopt(TrafficSim sim, bool sameTraffic, ulong tick)
        {
            m_Ended.Clear();
            Bind(sim, sim != null && sameTraffic, tick);
        }

        void Bind(TrafficSim sim, bool keep, ulong tick)
        {
            if (m_Bound != null) m_Bound.TripEnded -= OnTripEnded;
            m_Bound = sim;
            m_Locator = sim == null ? null : new LaneLocator(sim.Network);
            if (sim != null) sim.TripEnded += OnTripEnded;

            // Legs whose agent the new traffic does not have end at once, as if driven.
            var lost = new List<int>();
            foreach (KeyValuePair<int, long> kv in m_ByAgent)
            {
                bool kept = keep && kv.Key >= 0 && kv.Key < sim.Agents.Count && !sim.Agents[kv.Key].Finished;
                if (!kept) lost.Add(kv.Key);
            }

            lost.Sort();
            foreach (int agent in lost) m_Ended.Add((agent, true));
        }

        void OnTripEnded(TrafficAgent agent)
        {
            if (m_ByAgent.ContainsKey(agent.Id)) m_Ended.Add((agent.Id, agent.Arrived));
        }

        int Drive(float2 from, float2 to, ulong tick, AgentProfile profile, int standsFor)
        {
            if (m_Bound == null || m_Locator == null || profile == null) return -1;
            if (!m_Locator.TryNearest(from, AgentMode.Car, MaxAccessMetres, out int fromLane, out float fromAlong, out _)
                || !m_Locator.TryNearest(to, AgentMode.Car, MaxAccessMetres, out int toLane, out float toAlong, out _))
            {
                return -1;
            }

            if (m_Bound.Pathfinder.Find(AgentMode.Car, profile.MaxSpeed, fromLane, fromAlong, toLane, toAlong, null, profile.LaneFilter) == null) return -1;
            return m_Bound.AddTrip(AgentMode.Car, fromLane, fromAlong, toLane, toAlong, tick, profile, standsFor: standsFor);
        }

        // A lorry of a rolling road drives as its good asks; one of a car shuttle as a plain lorry. The through traffic as what it is (#1414).
        AgentProfile ProfileOf(ShuttleJourney j) => j.Rider switch
        {
            ShuttleRider.Lorry => RailFreight.IsFreightLine(j.Line) ? TrafficFreightCarrier.ProfileOf(j.Good ?? GoodUnder(j), j.Vehicle) : TrafficFreightCarrier.ProfileOf(j.Vehicle),
            ShuttleRider.Crossing when j.Kind == ShuttleVehicle.Coach => AgentProfile.Bus,
            ShuttleRider.Crossing when j.Kind == ShuttleVehicle.Lorry => TrafficFreightCarrier.ProfileOf(DeliveryVehicle.ArticulatedLorry),
            _ => AgentProfile.Car,
        };

        // How many real vehicles a drawn one stands for as it sets off. A car trip's are not counted yet: its weight is its outcome's.
        static int StandsFor(ShuttleJourney j) => math.max(1, j.Loads.Count);

        /// <summary>The good of a shipment under way, for a lorry that comes off a rolling road (#1363): asked only then, so that a loaded game gets the same answer.</summary>
        public System.Func<long, GoodDef> GoodOf { get; set; } = TrafficFreightCarrier.GoodUnderWay;

        // ---------------------------------------------------------------- starting

        long NewTicket() => m_NextTicket++;

        /// <summary>
        /// A journey starts: it drives from <paramref name="from"/> to the terminal of end
        /// <paramref name="fromEnd"/> of the line (<paramref name="gate"/>), or, when
        /// <paramref name="fromBeyond"/>, it is booked at once at the end beyond the map. With no road
        /// it is booked as reaching the terminal after <paramref name="driveSeconds"/>.
        /// </summary>
        ShuttleJourney Start(ShuttleJourney j, CarShuttles shuttles, float2 from, float2 gate, float driveSeconds, bool fromBeyond, ulong tick)
        {
            j.Ticket = NewTicket();
            j.StartTick = tick;
            m_Journeys[j.Ticket] = j;
            if (!fromBeyond)
            {
                int agent = Drive(from, gate, tick, ProfileOf(j), StandsFor(j));
                if (agent >= 0)
                {
                    j.Leg = ShuttleLeg.ToTerminal;
                    j.Agent = agent;
                    m_ByAgent[agent] = j.Ticket;
                    return j;
                }
            }

            ulong arrives = tick + (ulong)math.max(0L, (long)math.round((fromBeyond ? 0f : driveSeconds) * SimConstants.TicksPerSecond));
            j.Leg = ShuttleLeg.Booked;
            bool aboard = Board(j, shuttles, arrives);
            NoteCrossing(j, aboard);
            if (!aboard)
            {
                // No room after all: the queue filled since the quote.
                Finish(j, tick, arrived: false);
            }

            return j;
        }

        // A vehicle of the through traffic got to its terminal: checked in, or turned away.
        void NoteCrossing(ShuttleJourney j, bool booked)
        {
            if (j.Rider == ShuttleRider.Crossing) m_AtGate.Add((j.Line, j.Kind, booked));
        }

        // Books it at its terminal; one without a place (#1581) takes the time quoted there instead. False: no room, or the shuttle does not run.
        static bool Board(ShuttleJourney j, CarShuttles shuttles, ulong arrives)
        {
            if (j.Count > 0) return shuttles.Book(j.Line, j.From, j.Kind, j.Count, arrives, SimConstants.TicksPerSecond, j.Ticket);
            ShuttleQuote q = shuttles.Quote(shuttles.Find(j.Line), j.From, j.Kind, 1, arrives, SimConstants.TicksPerSecond);
            if (!q.Ok) return false;
            j.AcrossTick = arrives + (ulong)math.max(1L, (long)math.round((double)q.Seconds * SimConstants.TicksPerSecond));
            return true;
        }

        /// <summary>
        /// A car trip by shuttle (on the map at both ends, or into or out of the map at an end beyond it).
        /// <paramref name="places"/>: the places it takes (<see cref="CarriedVehicles.Places"/>, #1581); -1 for one a car.
        /// </summary>
        public void StartTrip(CarShuttles shuttles, in TripRequest trip, int line, int fromEnd, float2 from, float2 gate, float2 to, bool fromBeyond, bool toBeyond,
            float driveSeconds, ulong tick, int places = -1)
        {
            Records?.Carry(ShuttleVehicle.Car, math.max(1, (int)trip.Weight));
            Start(new ShuttleJourney
            {
                Rider = ShuttleRider.Trip, Line = line, From = (byte)fromEnd, Kind = ShuttleVehicle.Car,
                Count = places >= 0 ? places : math.max(1, (int)trip.Weight),
                To = to, ToBeyond = toBeyond, Trip = trip,
            }, shuttles, from, gate, driveSeconds, fromBeyond, tick);
        }

        /// <summary>
        /// A vehicle of the through traffic (issue #1414), one place on a train: from the map edge at <paramref name="from"/>
        /// to the terminal's <paramref name="gate"/>, over, and on to the edge at <paramref name="to"/>. Without
        /// <paramref name="from"/>, or when that end is beyond the map (<paramref name="fromBeyond"/>), it is at the terminal at
        /// once; without <paramref name="to"/> it is gone when it drives off. How it went at the terminal: <see cref="TakeCrossings"/>.
        /// </summary>
        public void StartCrossing(CarShuttles shuttles, ShuttleVehicle kind, int line, int fromEnd, float2? from, float2 gate, bool fromBeyond, float2? to, ulong tick)
        {
            Start(new ShuttleJourney
            {
                Rider = ShuttleRider.Crossing, Line = line, From = (byte)fromEnd, Kind = kind, Count = 1,
                To = to ?? float2.zero, ToBeyond = !to.HasValue,
            }, shuttles, from ?? gate, gate, 0f, fromBeyond || !from.HasValue, tick);
        }

        /// <summary>The through traffic that got to a terminal since the last take: the line, the kind of vehicle, and whether it checked in or was turned away.</summary>
        public void TakeCrossings(List<(int line, ShuttleVehicle kind, bool booked)> into)
        {
            into?.AddRange(m_AtGate);
            m_AtGate.Clear();
        }

        /// <summary>A coach of a line booked at the terminal it has driven to (it drives as its line's run): its ticket.</summary>
        public long BookCoach(CarShuttles shuttles, int line, int fromEnd, int coachLine, int coachRun, ulong tick)
        {
            var j = new ShuttleJourney
            {
                Ticket = NewTicket(), Rider = ShuttleRider.Coach, Leg = ShuttleLeg.Booked, Line = line, From = (byte)fromEnd, Kind = ShuttleVehicle.Coach,
                Count = 1, StartTick = tick, CoachLine = coachLine, CoachRun = coachRun,
            };
            if (!shuttles.Book(line, fromEnd, ShuttleVehicle.Coach, 1, tick, SimConstants.TicksPerSecond, j.Ticket)) return 0;
            m_Journeys[j.Ticket] = j;
            return j.Ticket;
        }

        /// <summary>Forgets a coach's booking (its line was rebuilt or the run is gone); the shuttle's own count stays.</summary>
        public void ForgetCoach(int coachLine, int coachRun)
        {
            var gone = new List<long>();
            foreach (ShuttleJourney j in m_Journeys.Values)
            {
                if (j.Rider == ShuttleRider.Coach && j.CoachLine == coachLine && j.CoachRun == coachRun) gone.Add(j.Ticket);
            }

            foreach (long t in gone) m_Journeys.Remove(t);
        }

        /// <summary>Whether a coach of a line is booked on a shuttle now.</summary>
        public bool CoachBooked(int coachLine, int coachRun)
        {
            foreach (ShuttleJourney j in m_Journeys.Values)
            {
                if (j.Rider == ShuttleRider.Coach && j.CoachLine == coachLine && j.CoachRun == coachRun) return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- each step

        /// <summary>
        /// After the shuttles worked: legs that ended (at the terminal: booked; at the end: done),
        /// then bookings released at the other end (on: a drive from there; beyond the map: done;
        /// left behind: given up). <paramref name="gateOf"/> gives where the vehicles drive off at an
        /// end of a line.
        /// </summary>
        public void Step(CarShuttles shuttles, ulong tick, System.Func<int, int, float2?> gateOf)
        {
            foreach ((int agent, bool arrived) in m_Ended)
            {
                if (!m_ByAgent.TryGetValue(agent, out long ticket)) continue;
                m_ByAgent.Remove(agent);
                if (!m_Journeys.TryGetValue(ticket, out ShuttleJourney j)) continue;
                j.Agent = -1;
                if (j.Leg == ShuttleLeg.ToTerminal)
                {
                    j.Leg = ShuttleLeg.Booked;
                    bool aboard = arrived && Board(j, shuttles, tick);
                    NoteCrossing(j, aboard);
                    if (!aboard)
                    {
                        Finish(j, tick, arrived: false);
                    }
                }
                else if (j.Leg == ShuttleLeg.Onward)
                {
                    Finish(j, tick, arrived);
                }
            }

            m_Ended.Clear();
            m_Released.Clear();
            shuttles.TakeReleased(m_Released);
            foreach (ShuttleRelease off in m_Released)
            {
                if (!m_Journeys.TryGetValue(off.Ticket, out ShuttleJourney j)) continue;
                if (j.Rider == ShuttleRider.Coach)
                {
                    m_Journeys.Remove(j.Ticket);
                    m_Coaches.Add((j.CoachLine, j.CoachRun, off.End, off.Lost));
                    continue;
                }

                if (off.Lost)
                {
                    Finish(j, off.Tick, arrived: false);
                    continue;
                }

                DriveOn(j, off.End, off.Beyond, off.Tick, tick, gateOf);
            }

            // Those without a place of their own (#1581), across once the time quoted at the terminal is over.
            m_Across.Clear();
            foreach (ShuttleJourney j in m_Journeys.Values)
            {
                if (j.Count == 0 && j.Leg == ShuttleLeg.Booked && tick >= j.AcrossTick) m_Across.Add(j);
            }

            foreach (ShuttleJourney j in m_Across)
            {
                ShuttleLine line = shuttles.Find(j.Line);
                int end = 1 - j.From;
                if (line == null) Finish(j, tick, arrived: false); // the shuttle closed: left behind, as those with a place are
                else DriveOn(j, end, end == line.Beyond, tick, tick, gateOf);
            }
        }

        // Off the train at an end of the line at `off`: done when that is beyond the map, else a drive on from the terminal's gate.
        void DriveOn(ShuttleJourney j, int end, bool beyond, ulong off, ulong tick, System.Func<int, int, float2?> gateOf)
        {
            if (beyond || j.ToBeyond)
            {
                Finish(j, off, arrived: true);
                return;
            }

            j.Leg = ShuttleLeg.Onward;
            float2? gate = gateOf?.Invoke(j.Line, end);
            int agent = gate.HasValue ? Drive(gate.Value, j.To, tick, ProfileOf(j), StandsFor(j)) : -1;
            if (agent < 0)
            {
                // No road on from the terminal: it gets there by estimate (#1197 reports the time so far).
                Finish(j, tick, arrived: true);
                return;
            }

            j.Agent = agent;
            m_ByAgent[agent] = j.Ticket;
        }

        void Finish(ShuttleJourney j, ulong tick, bool arrived)
        {
            m_Journeys.Remove(j.Ticket);
            if (j.Agent >= 0) m_ByAgent.Remove(j.Agent);
            j.Agent = -1;
            int travelled = (int)math.max(0L, ((long)tick - (long)j.StartTick) / SimConstants.TicksPerSecond);
            if (j.Rider == ShuttleRider.Trip)
            {
                TripRequest t = j.Trip;
                m_Outcomes.Add(new TripOutcome
                {
                    TripId = t.TripId,
                    Household = t.Household,
                    HouseholdId = t.HouseholdId,
                    PersonId = t.PersonId,
                    Purpose = t.Purpose,
                    Mode = PeopleMode.Car,
                    TravelSeconds = travelled,
                    Arrived = (byte)(arrived ? 1 : 0),
                    Weight = t.Weight,
                });
            }
            else if (j.Rider == ShuttleRider.Lorry)
            {
                // Lost or not, the goods are delivered in the end: a lorry left behind goes the long way, as an estimate would.
                // Where it may be for many real lorries that takes its time (#1694), or losing a train would be the quickest way.
                ulong there = tick + (arrived ? 0UL : Ticks(j.RoadSeconds));
                List<ulong> done = HandledAfter(j);
                for (int i = 0; i < done.Count; i++) m_Freight.Add(new ShuttleFreightArrival { Shipment = j.Loads[i].Shipment, Tick = there + done[i] });
            }
        }

        /// <summary>The trips that ended since the last take, for the people model.</summary>
        public void TakeOutcomes(List<TripOutcome> into)
        {
            into?.AddRange(m_Outcomes);
            m_Outcomes.Clear();
        }

        /// <summary>The lorries' loads unloaded since the last take, for the freight carrier.</summary>
        public void TakeFreight(List<ShuttleFreightArrival> into)
        {
            into?.AddRange(m_Freight);
            m_Freight.Clear();
        }

        /// <summary>The coaches released since the last take: their line, run, the end they drove off at, and whether they were left behind instead.</summary>
        public void TakeCoaches(List<(int line, int run, int end, bool lost)> into)
        {
            into?.AddRange(m_Coaches);
            m_Coaches.Clear();
        }

        public void Clear()
        {
            m_Journeys.Clear();
            m_ByAgent.Clear();
            m_Ended.Clear();
            m_Released.Clear();
            m_Across.Clear();
            m_Outcomes.Clear();
            m_Freight.Clear();
            m_Coaches.Clear();
            m_AtGate.Clear();
            m_NextTicket = 1;
        }

        // ---------------------------------------------------------------- saves

        /// <summary>
        /// The journeys: the next ticket, then each by ticket: rider, leg, line, end, kind, count, agent,
        /// start tick, destination, beyond, since version 5 of the section the tick one without a place is across (#1581), then the rider's own (a trip as the taxis' section writes it;
        /// a lorry's vehicle, its good's id and its loads, each a shipment, its kilograms and its seconds of loading and of
        /// unloading, then the two firms, where it set off and its seconds by road (all since version 4); until version 3 the seconds of
        /// loading and unloading of all its loads together stood after the vehicle, and until version 2 it was its shipment,
        /// vehicle and those seconds alone; a coach's line and run; nothing for the through traffic,
        /// #1414, there since version 5).
        /// </summary>
        public void Write(SaveWriter w)
        {
            BinaryWriter o = w.Out;
            o.Write(m_NextTicket);
            o.Write(m_Journeys.Count);
            foreach (ShuttleJourney j in m_Journeys.Values)
            {
                o.Write(j.Ticket);
                o.Write((byte)j.Rider);
                o.Write((byte)j.Leg);
                o.Write(j.Line);
                o.Write(j.From);
                o.Write((byte)j.Kind);
                o.Write(j.Count);
                o.Write(j.Agent);
                o.Write(j.StartTick);
                o.Write(j.To.x);
                o.Write(j.To.y);
                o.Write(j.ToBeyond);
                o.Write(j.AcrossTick);
                switch (j.Rider)
                {
                    case ShuttleRider.Trip:
                        TripRequest t = j.Trip;
                        o.Write(t.TripId);
                        w.WriteEntityOrGone(t.Household);
                        o.Write(t.HouseholdId);
                        o.Write(t.PersonId);
                        o.Write(t.DepartCalendarMs);
                        WritePlace(w, t.From);
                        WritePlace(w, t.To);
                        o.Write((int)t.Purpose);
                        o.Write(t.CarAvailable);
                        o.Write((int)t.Mode);
                        o.Write(t.Weight);
                        break;
                    case ShuttleRider.Lorry:
                        o.Write((byte)j.Vehicle);
                        o.Write(j.GoodId ?? string.Empty);
                        o.Write(j.Loads.Count);
                        foreach (ShuttleGoods g in j.Loads)
                        {
                            o.Write(g.Shipment);
                            o.Write(g.Kg);
                            o.Write(g.LoadSeconds);
                            o.Write(g.UnloadSeconds);
                        }

                        o.Write(j.FromFirm);
                        o.Write(j.ToFirm);
                        o.Write(j.Start.x);
                        o.Write(j.Start.y);
                        o.Write(j.RoadSeconds);
                        break;
                    case ShuttleRider.Crossing:
                        break;
                    default:
                        o.Write(j.CoachLine);
                        o.Write(j.CoachRun);
                        break;
                }
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote, as untrusted bytes, in place of what it holds; the agents are adopted afterwards (<see cref="Adopt"/>).</summary>
        public void Read(SaveReader r)
        {
            BinaryReader i = r.In;
            Clear();
            long next = i.ReadInt64();
            int count = r.ReadCount(8 + 1 + 1 + 4 + 1 + 1 + 4 + 4 + 8 + 4 + 4 + 1 + (r.Version >= 5 ? 8 : 0), what: "the car shuttle journeys");
            for (int k = 0; k < count; k++)
            {
                var j = new ShuttleJourney
                {
                    Ticket = i.ReadInt64(),
                    Rider = (ShuttleRider)i.ReadByte(),
                    Leg = (ShuttleLeg)i.ReadByte(),
                    Line = i.ReadInt32(),
                    From = i.ReadByte(),
                    Kind = (ShuttleVehicle)i.ReadByte(),
                    Count = i.ReadInt32(),
                    Agent = i.ReadInt32(),
                    StartTick = i.ReadUInt64(),
                };
                j.To = new float2(i.ReadSingle(), i.ReadSingle());
                j.ToBeyond = i.ReadBoolean();
                bool placeless = r.Version >= 5 && j.Count == 0 && j.Rider == ShuttleRider.Trip; // #1581
                if (r.Version >= 5) j.AcrossTick = i.ReadUInt64();
                if (j.Ticket <= 0 || j.Ticket >= next || j.Rider < ShuttleRider.Trip || j.Rider > (r.Version >= 5 ? ShuttleRider.Crossing : ShuttleRider.Coach) || j.Leg < ShuttleLeg.ToTerminal || j.Leg > ShuttleLeg.Onward
                    || j.From > 1 || j.Kind < ShuttleVehicle.Car || j.Kind > ShuttleVehicle.Lorry || (j.Count < 1 && !placeless) || m_Journeys.ContainsKey(j.Ticket))
                {
                    throw new InvalidDataException("The save is damaged (a car shuttle journey).");
                }

                switch (j.Rider)
                {
                    case ShuttleRider.Trip:
                        j.Trip = new TripRequest
                        {
                            TripId = i.ReadUInt64(),
                            Household = r.ReadEntity(),
                            HouseholdId = i.ReadUInt32(),
                            PersonId = i.ReadUInt64(),
                            DepartCalendarMs = i.ReadInt64(),
                            From = ReadPlace(r),
                            To = ReadPlace(r),
                            Purpose = (TripPurpose)i.ReadInt32(),
                            CarAvailable = i.ReadByte(),
                            Mode = (PeopleMode)i.ReadInt32(),
                            Weight = i.ReadUInt16(),
                        };
                        break;
                    case ShuttleRider.Lorry:
                        long alone = r.Version < 3 ? i.ReadInt64() : 0;
                        j.Vehicle = (DeliveryVehicle)i.ReadByte();
                        float together = r.Version < 4 ? i.ReadSingle() : 0f;
                        if (j.Vehicle > DeliveryVehicle.ArticulatedLorry || !IsTime(together)) throw new InvalidDataException("The save is damaged (a lorry on a car shuttle).");
                        if (r.Version < 3)
                        {
                            LoadOfOld(j, alone, together);
                            break;
                        }

                        j.GoodId = i.ReadString();
                        int loads = r.ReadCount(r.Version < 4 ? 8 + 8 : 8 + 8 + 4 + 4, what: "a lorry's loads on a car shuttle");
                        for (int l = 0; l < loads; l++)
                        {
                            var g = new ShuttleGoods { Shipment = i.ReadInt64(), Kg = i.ReadInt64() };
                            if (r.Version >= 4)
                            {
                                g.LoadSeconds = i.ReadSingle();
                                g.UnloadSeconds = i.ReadSingle();
                            }
                            else
                            {
                                g.UnloadSeconds = together / loads;
                            }

                            if (g.Kg < 0 || !IsTime(g.LoadSeconds) || !IsTime(g.UnloadSeconds)) throw new InvalidDataException("The save is damaged (a lorry's load on a car shuttle).");
                            j.Loads.Add(g);
                        }

                        if (loads == 0) throw new InvalidDataException("The save is damaged (a lorry with no load on a car shuttle).");
                        if (r.Version < 4) break; // nobody joins it
                        j.FromFirm = i.ReadInt32();
                        j.ToFirm = i.ReadInt32();
                        j.Start = new float2(i.ReadSingle(), i.ReadSingle());
                        j.RoadSeconds = i.ReadSingle();
                        if (j.FromFirm < ShuttleJourney.NotKnown || j.ToFirm < ShuttleJourney.NotKnown || !IsTime(j.RoadSeconds))
                            throw new InvalidDataException("The save is damaged (whose goods a lorry on a car shuttle has).");
                        break;
                    case ShuttleRider.Crossing:
                        break;
                    default:
                        j.CoachLine = i.ReadInt32();
                        j.CoachRun = i.ReadInt32();
                        break;
                }

                if (j.Agent >= 0)
                {
                    if (m_ByAgent.ContainsKey(j.Agent)) throw new InvalidDataException("The save is damaged (two car shuttle journeys drive one vehicle).");
                    m_ByAgent[j.Agent] = j.Ticket;
                }

                m_Journeys[j.Ticket] = j;
            }

            m_NextTicket = next;
        }

        static bool IsTime(float seconds) => seconds >= 0f && !float.IsInfinity(seconds);

        static void WritePlace(SaveWriter w, PlaceRef p)
        {
            w.Out.Write((int)p.Kind);
            w.Out.Write(p.Id);
            w.Write(p.Position);
        }

        static PlaceRef ReadPlace(SaveReader r)
        {
            var kind = (PlaceKind)r.In.ReadInt32();
            int id = r.In.ReadInt32();
            return new PlaceRef(kind, id, r.ReadFloat3());
        }
    }
}
