using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using Unity.Mathematics;
using Consignment = OpenSquare.Core.Transit.Consignment;
using FreightRoute = OpenSquare.Core.Transit.FreightRoute;
using FreightUnloaded = OpenSquare.Core.Transit.FreightUnloaded;
using RailFreightBook = OpenSquare.Core.Transit.RailFreightBook;
using CargoPort = OpenSquare.Core.Transit.CargoPort;
using SeaFreight = OpenSquare.Core.Transit.SeaFreight;
using SeaFreightFleet = OpenSquare.Core.Transit.SeaFreightFleet;
using SeaFreightBoats = OpenSquare.Core.Transit.SeaFreightBoats;
using AirFreightBook = OpenSquare.Core.Transit.AirFreightBook;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>What deliveries have done since the game started (saved with the traffic).</summary>
    public sealed class FreightStats
    {
        /// <summary>Vehicles sent, by <see cref="DeliveryVehicle"/>.</summary>
        public readonly SentVehicles Vehicles = new SentVehicles();

        /// <summary>
        /// Counts by <see cref="DeliveryVehicle"/>. A game saves the <see cref="Length"/> first, the vans and
        /// lorries; couriers' motorcycles (issue #935) are counted since the game was opened.
        /// </summary>
        public sealed class SentVehicles
        {
            readonly int[] m_Counts = new int[(int)DeliveryVehicle.Motorcycle + 1];

            /// <summary>The counts a game saves: vans, rigid and articulated lorries.</summary>
            public int Length => (int)DeliveryVehicle.ArticulatedLorry + 1;

            public int this[int vehicle]
            {
                get => m_Counts[vehicle];
                set => m_Counts[vehicle] = value;
            }
        }

        /// <summary>Loadings and unloadings at each kind of bay, by <see cref="BayKind"/>.</summary>
        public readonly int[] Handled = new int[3];

        /// <summary>Vehicles that found the kerbside loading zone taken and stood in the street.</summary>
        public int DoubleParked;

        /// <summary>Kerbside loadings and unloadings at a painted loading zone (kerb bays reserved for loading), and those with none near.</summary>
        public int AtLoadingZones;
        public int NoLoadingZone;

        /// <summary>Seconds vehicles queued for a free bay, all together.</summary>
        public double BayWaitSeconds;

        /// <summary>
        /// Vehicles that stood in the traffic lane to load or unload at the kerb (no loading bay
        /// near, or it was taken: issue #182), and their seconds standing there, all together.
        /// </summary>
        public int KerbStands;
        public double KerbStandSeconds;

        /// <summary>Lorries that waited for a district's delivery window to open (issue #182), and their seconds waiting, all together.</summary>
        public int WindowWaits;
        public double WindowWaitSeconds;

        /// <summary>Shipments delivered, and those that went by an estimate (no road, or another mode).</summary>
        public int Delivered;
        public int Estimated;

        /// <summary>Loads that took their road without being drawn (#1694): a vehicle on the road stands for them. Not among those <see cref="Estimated"/>.</summary>
        public int Reckoned;
    }

    /// <summary>
    /// Freight for the economy: road shipments become vans and lorries driving
    /// on the traffic network (see docs/TRANSIT.md, "Freight"). A shipment is
    /// split into vehicles by weight (<see cref="Deliveries.Split"/>); each is
    /// loaded at the seller's bays, drives, and is unloaded at the buyer's,
    /// queuing when the bays are busy (a firm's bays come from what it does and
    /// its floor area; small shops unload at the kerb and double-park when the
    /// loading zone is taken). A vehicle unloading at the kerb with no loading bay
    /// (none near, or all taken) stands in the traffic lane while it does, and the
    /// traffic behind queues or changes lanes round it (issue #182,
    /// <see cref="TrafficSim.StandAtEnd"/>). Lorries keep to the delivery windows of
    /// the districts they load and unload in: they set off to arrive when the window
    /// opens, and wait off the street when they get there with it shut. The goods
    /// are delivered when the last vehicle is unloaded. Rail shipments go by freight train (issue #207, <see cref="Rail"/>):
    /// an import waits at the railway's end at the map edge for the next train
    /// of its freight service, comes off at the yard and goes on by lorry to
    /// the buyer; an export goes by lorry to the yard and out on the next
    /// train. Shipments the networks can't carry (no network yet, no route, a
    /// railway with no freight service, or sea, air and pipelines) arrive
    /// after an estimate. Times run on the movement clock, like the vehicles.
    /// </summary>
    public sealed partial class TrafficFreightCarrier : IFreightCarrier, IDeliveryDays
    {
        /// <summary>Furthest a firm may be from the road it ships from, in metres.</summary>
        public const float MaxAccessMetres = 2000f;

        /// <summary>Docks at the gate of a port, an airport or a railway whose own number is not known (<see cref="YardGatesAt"/>): many, with forklifts. A road link has no queue (<see cref="IsRoadLink"/>).</summary>
        public const int LinkDocks = 8;

        // The docks where a road leaves the map (#2119): those of every firm beyond it, so nobody waits for another there. What
        // limits the trade is the road.
        static readonly BaySchedule s_BeyondTheMap = BaySchedule.Open(BayKind.Dock);

        /// <summary>Furthest a kerbside delivery walks its goods from a loading zone, in metres.</summary>
        public const float LoadingZoneMetres = 80f;

        /// <summary>A 3.5 t panel van: drives as a car (<see cref="VehicleClasses.Car"/>), drawn as a van (role "van").</summary>
        public static readonly AgentProfile Van = new() { Length = 6f, MaxSpeed = 25f, Accel = 1.2f, Decel = 2.5f, MinGap = 2f, Headway = 1.3f, Class = VehicleClasses.Car, Role = "van" };

        /// <summary>The model lorries carrying liquids and gases are drawn as; the ordinary lorries while the catalog has none.</summary>
        public const string TankLorryAsset = "core.europe-vehicles/tank-lorry";

        /// <summary>A 40 t articulated lorry (<see cref="VehicleClasses.Lorry"/>, issue #166).</summary>
        public static readonly AgentProfile Articulated = new() { Length = 16.5f, MaxSpeed = 22.2f, Accel = 0.6f, Decel = 2f, MinGap = 3f, Headway = 1.8f, Class = VehicleClasses.Lorry };

        public static AgentProfile ProfileOf(DeliveryVehicle v) => v switch
        {
            DeliveryVehicle.Van => Van,
            DeliveryVehicle.RigidLorry => AgentProfile.Truck,
            DeliveryVehicle.Motorcycle => AgentProfile.Motorcycle,
            _ => Articulated,
        };

        /// <summary>Profiles of vehicles carrying timber (#943), by vehicle: drawn as a timber lorry (<see cref="LorryLoads.TimberAsset"/>).</summary>
        static readonly Dictionary<DeliveryVehicle, AgentProfile> s_Timber = new Dictionary<DeliveryVehicle, AgentProfile>();

        /// <summary>Profiles of vehicles carrying dangerous goods or in tanks, by vehicle, code and tank (built once each, so every run shares them).</summary>
        static readonly Dictionary<(DeliveryVehicle, Core.Underground.AdrTunnelCode, bool), AgentProfile> s_Dangerous =
            new Dictionary<(DeliveryVehicle, Core.Underground.AdrTunnelCode, bool), AgentProfile>();

        /// <summary>
        /// The profile of a vehicle carrying a load with tunnel restriction code <paramref name="adr"/>
        /// (issue #235): <see cref="ProfileOf(DeliveryVehicle)"/> with the code's class bit
        /// (<see cref="DangerousGoodsClasses.Of"/>), so its routes keep out of tunnels that forbid it.
        /// A rigid lorry with dangerous goods is drawn as a tank lorry (<see cref="TankLorryAsset"/>).
        /// </summary>
        public static AgentProfile ProfileOf(DeliveryVehicle v, Core.Underground.AdrTunnelCode adr) => ProfileOf(v, adr, CargoClass.General);

        /// <summary>
        /// Whether a vehicle is drawn as a tank lorry: a rigid lorry (the 10 m tank-lorry model's size; vans and articulated lorries keep their own models)
        /// with liquids, gases or dangerous goods (every load with a tunnel code is a liquid or a gas, goods.lua).
        /// </summary>
        public static bool InTank(DeliveryVehicle v, Core.Underground.AdrTunnelCode adr, CargoClass cargo) =>
            v == DeliveryVehicle.RigidLorry && (cargo == CargoClass.Liquid || cargo == CargoClass.Gas || adr != Core.Underground.AdrTunnelCode.None);

        /// <summary>
        /// The profile of a vehicle carrying <paramref name="cargo"/> with tunnel restriction code
        /// <paramref name="adr"/>: <see cref="ProfileOf(DeliveryVehicle, Core.Underground.AdrTunnelCode)"/>'s
        /// class, drawn as a tank lorry (<see cref="TankLorryAsset"/>, by its exact key) when it goes
        /// <see cref="InTank"/>. It drives as the plain vehicle does.
        /// </summary>
        public static AgentProfile ProfileOf(DeliveryVehicle v, Core.Underground.AdrTunnelCode adr, CargoClass cargo) => ProfileOf(v, adr, cargo, false);

        /// <summary>
        /// The same for goods that may be <paramref name="packed"/> in drums and boxes, as everything that flies is (#1421): never in a
        /// tank, but kept out of the same tunnels.
        /// </summary>
        public static AgentProfile ProfileOf(DeliveryVehicle v, Core.Underground.AdrTunnelCode adr, CargoClass cargo, bool packed)
        {
            AgentProfile plain = ProfileOf(v);
            VehicleClasses bit = DangerousGoodsClasses.Of(adr);
            bool tank = !packed && InTank(v, adr, cargo);
            string timber = bit == VehicleClasses.None && !tank ? LorryLoads.TimberAsset(v, cargo) : null;
            if (timber != null)
            {
                // Logs go on a timber lorry with its own crane (#943): it drives as the plain vehicle does.
                lock (s_Timber)
                {
                    if (!s_Timber.TryGetValue(v, out AgentProfile t))
                    {
                        t = plain.Clone();
                        t.AssetKey = timber;
                        s_Timber[v] = t;
                    }

                    return t;
                }
            }

            if (bit == VehicleClasses.None && !tank)
            {
                return plain;
            }

            lock (s_Dangerous)
            {
                if (!s_Dangerous.TryGetValue((v, adr, tank), out AgentProfile p))
                {
                    p = plain.Clone();
                    if (bit != VehicleClasses.None)
                    {
                        p.Class = (plain.Class == VehicleClasses.None ? VehicleClasses.Lorry : plain.Class) | bit;
                    }

                    if (tank)
                    {
                        p.AssetKey = TankLorryAsset;
                    }

                    s_Dangerous[(v, adr, tank)] = p;
                }

                return p;
            }
        }

        /// <summary>Profiles drawn as one model of the loaded packages, by model, vehicle and code (built once each, so every run shares them).</summary>
        static readonly Dictionary<(string, DeliveryVehicle, Core.Underground.AdrTunnelCode), AgentProfile> s_DrawnAs = new Dictionary<(string, DeliveryVehicle, Core.Underground.AdrTunnelCode), AgentProfile>();

        /// <summary>
        /// The profile of a vehicle with a known good (#1363): food liquids go in a food-grade tank lorry
        /// (<see cref="LorryLoads.FoodTankAsset"/>), or while no such model is loaded in a plain one, never in the fuel tanker;
        /// live animals (#1365) in a livestock lorry (<see cref="LorryLoads.LivestockAsset"/>, one of several by <paramref name="seed"/>),
        /// or while none is loaded in a plain one; everything else as <see cref="ProfileOf(DeliveryVehicle, Core.Underground.AdrTunnelCode, CargoClass)"/> says.
        /// </summary>
        static AgentProfile ProfileWith(GoodDef good, DeliveryVehicle v, Core.Underground.AdrTunnelCode adr, CargoClass cargo, bool packed = false, long seed = 0)
        {
            if (packed) return ProfileOf(v, adr, cargo, true);
            if (cargo == CargoClass.Livestock)
            {
                string animals = LorryLoads.LivestockAsset(Core.Assets.AssetCatalog.Current, v, Core.Setup.GameSetup.Current?.TrafficSides.Road ?? Core.Setup.TrafficSide.Right, seed);
                return animals == null ? ProfileOf(v, adr, cargo) : DrawnAs(animals, v, adr, cargo);
            }

            if (good == null || !good.FoodGrade || !InTank(v, Core.Underground.AdrTunnelCode.None, cargo)) return ProfileOf(v, adr, cargo);
            string tank = LorryLoads.FoodTankAsset(Core.Assets.AssetCatalog.Current);
            if (tank == null) return adr == Core.Underground.AdrTunnelCode.None ? ProfileOf(v) : ProfileOf(v, adr, cargo);
            return DrawnAs(tank, v, adr, cargo);
        }

        static AgentProfile DrawnAs(string asset, DeliveryVehicle v, Core.Underground.AdrTunnelCode adr, CargoClass cargo)
        {
            lock (s_DrawnAs)
            {
                if (!s_DrawnAs.TryGetValue((asset, v, adr), out AgentProfile p))
                {
                    p = ProfileOf(v, adr, cargo).Clone();
                    p.AssetKey = asset;
                    s_DrawnAs[(asset, v, adr)] = p;
                }

                return p;
            }
        }

        /// <summary>A good's tunnel restriction code by road (<see cref="GoodDef.Adr"/>; none when unknown).</summary>
        static Core.Underground.AdrTunnelCode AdrOf(int good) => GoodOf(good)?.Adr ?? Core.Underground.AdrTunnelCode.None;

        /// <summary>A good by its place in the economy's list, or null.</summary>
        static GoodDef GoodOf(int good)
        {
            IReadOnlyList<GoodDef> goods = EconomySession.Current?.Catalog?.Goods;
            return goods != null && good >= 0 && good < goods.Count ? goods[good] : null;
        }

        sealed class Vehicle
        {
            public long Shipment;
            public DeliveryLoad Load;
            public CargoClass Cargo;
            public int ToFirm;
            public int LinkId;
            public MapPoint To;

            /// <summary>The good's id (#1363); empty when it is not known.</summary>
            public string Good = string.Empty;

            /// <summary>The freight terminal it fetches an import from (#1363; its key), and what the goods came by train as: they lie there until it leaves.</summary>
            public long Terminal;
            public Core.Freight.StockClass Stock;

            /// <summary>Where it loaded, and the ticks its loading ran from and to (#943); 0 for a vehicle of a loaded game (display only, not saved).</summary>
            public MapPoint Origin;
            public ulong LoadFrom, LoadTo;

            /// <summary>Its place beside the road while it loads (<see cref="LorryLoads.SlotAlong"/>), -1 when it is not shown there, and the tick it leaves it (#1358; display only, not saved).</summary>
            public int BaySlot = -1;

            /// <summary>The model it stands there as (<see cref="StandsAs"/>); null when it is not shown.</summary>
            public string Asset;
            public ulong Leaves;

            /// <summary>The ticks its unloading in its lane ran from and to (#943), 0 when it has not stood to unload.</summary>
            public ulong UnloadFrom, UnloadTo;
        }

        readonly Func<TrafficSim> m_Sim;
        readonly Func<ulong> m_Tick;
        readonly Dictionary<int, Vehicle> m_InTransit = new();
        readonly Dictionary<long, int> m_Remaining = new();
        readonly List<(ulong tick, long sequence, long id)> m_Arrivals = new();
        readonly Dictionary<long, BaySchedule> m_Bays = new();
        readonly Dictionary<long, BaySchedule> m_Zones = new();
        ParkingSupply m_ZonesOf;
        TrafficSim m_Bound;
        LaneLocator m_Locator;
        long m_Sequence;

        // The vehicle whose unloading was just booked as it reached its destination, and when it is
        // done: its trip ends in the same call when it does not stand in the lane, so never saved.
        int m_HandledAgent = -1;
        ulong m_HandledDone;

        /// <summary>Loaded games: the zone bookings were those of the kerbs as saved, so the first kerbs seen take them over.</summary>
        bool m_AdoptZones;

        /// <summary>
        /// Loaded games: the carrier had not yet followed the last road edit when the game was
        /// saved; its vehicles stay on the road only if the traffic it next sees is <see cref="m_FollowTo"/>.
        /// </summary>
        bool m_Stale;
        TrafficSim m_FollowTo;

        public TrafficFreightCarrier(Func<TrafficSim> sim, Func<ulong> tick)
        {
            m_Sim = sim;
            m_Tick = tick;
            Rail.Goods = GoodOf; // #1363: explosives keep their distance in a train; a ship has holds, not wagons
            Rooms = new Freight.FreightTerminalRooms(this);
            Air.Clock = tick; // #1421
            Air.AddOnTheWay = AddReckonedForAir;
        }

        /// <summary>The city's freight terminals as the economy asks them (#1363): what they take and have room for. Counted again each time the economy collects.</summary>
        public Freight.FreightTerminalRooms Rooms { get; }

        /// <summary>Adds the goods that wait at a freight terminal for a lorry still to leave (#1363): their train brought them, and the lorry is loading.</summary>
        internal void AddToFetch(Core.Freight.TerminalStock into, ulong now)
        {
            if (m_Bound == null) return;
            foreach (KeyValuePair<int, Vehicle> kv in m_InTransit)
            {
                Vehicle v = kv.Value;
                if (v.Terminal != 0 && kv.Key < m_Bound.Agents.Count && m_Bound.Agents[kv.Key].DepartTick > now) into.AddStock(v.Terminal, v.Stock, v.Good, v.Load.MassKg);
            }
        }

        /// <summary>A good by its id, or null when the economy has none of that name.</summary>
        static GoodDef GoodOf(string id) => string.IsNullOrEmpty(id) ? null : EconomySession.Current?.Catalog?.Good(id);

        /// <summary>Vans and lorries of shipments on the road (or loading to leave) right now.</summary>
        public int TrucksOnTheRoad => m_InTransit.Count;

        /// <summary>What a van or lorry on the road carries, for the vehicle inspect panel (read only).</summary>
        public readonly struct OnBoard
        {
            public readonly long Shipment;
            public readonly DeliveryLoad Load;
            public readonly CargoClass Cargo;

            /// <summary>The buying firm, or -1; the external link it leaves the map by, or -1; where it unloads.</summary>
            public readonly int ToFirm;
            public readonly int LinkId;
            public readonly MapPoint To;

            public OnBoard(long shipment, DeliveryLoad load, CargoClass cargo, int toFirm, int linkId, MapPoint to)
            {
                Shipment = shipment;
                Load = load;
                Cargo = cargo;
                ToFirm = toFirm;
                LinkId = linkId;
                To = to;
            }
        }

        /// <summary>What the delivery vehicle driven by a traffic agent carries; false when the agent is not one.</summary>
        public bool TryOnBoard(int agent, out OnBoard load)
        {
            if (m_InTransit.TryGetValue(agent, out Vehicle v))
            {
                load = new OnBoard(v.Shipment, v.Load, v.Cargo, v.ToFirm, v.LinkId, v.To);
                return true;
            }

            load = default;
            return false;
        }

        /// <summary>A lorry at its bay while it is loaded (#943, #1365): it is not on the road yet, so the view draws it beside it.</summary>
        public readonly struct Loading
        {
            /// <summary>The traffic agent it will be, where it loads, how far through the loading it is (0 to 1), the model it is drawn as and its share of a full load.</summary>
            public readonly int Agent;
            public readonly MapPoint At;
            public readonly float Progress;
            public readonly string Asset;
            public readonly float Share;

            /// <summary>Its place among the lorries at the same firm (<see cref="LorryLoads.SlotAlong"/>).</summary>
            public readonly int Slot;

            public Loading(int agent, MapPoint at, float progress, string asset, float share, int slot)
            {
                Slot = slot;
                Agent = agent;
                At = at;
                Progress = progress;
                Asset = asset;
                Share = share;
            }
        }

        /// <summary>
        /// The lorries that show their work, loading at their bays at <paramref name="tick"/> (#943): from the start of their loading to the tick they set
        /// off, whether still loading or waiting to go. Display only: a loaded game has none until its next loadings.
        /// </summary>
        public void LoadingLorries(ulong tick, List<Loading> into)
        {
            foreach (KeyValuePair<int, Vehicle> pair in m_InTransit)
            {
                Vehicle v = pair.Value;
                if (v.LoadTo == 0 || v.BaySlot < 0 || v.Asset == null || tick < v.LoadFrom) continue;
                into.Add(new Loading(pair.Key, v.Origin, LorryLoads.Progress(tick, v.LoadFrom, v.LoadTo), v.Asset, LorryLoads.Share(v.Load.Vehicle, v.Load.MassKg), v.BaySlot));
            }
        }

        /// <summary>How far through unloading in its lane the delivery vehicle of <paramref name="agent"/> is at <paramref name="tick"/>, 0 to 1; false when it is not unloading there (#943).</summary>
        public bool TryUnloading(int agent, ulong tick, out float progress)
        {
            progress = 0f;
            if (!m_InTransit.TryGetValue(agent, out Vehicle v) || v.UnloadTo == 0 || tick < v.UnloadFrom || tick >= v.UnloadTo) return false;
            progress = LorryLoads.Progress(tick, v.UnloadFrom, v.UnloadTo);
            return true;
        }

        public FreightStats Stats { get; } = new FreightStats();

        /// <summary>
        /// The kerb parking, whose loading bays (<see cref="BayUse.Loading"/>) serve
        /// kerbside deliveries: a van or lorry uses the nearest loading zone within
        /// <see cref="LoadingZoneMetres"/>, as many at once as it has bays, and
        /// double-parks when they are all taken. With no zone near, it stops at the
        /// shop's own frontage. Null (no parking yet) means every shop has its frontage.
        /// </summary>
        public Func<ParkingSupply> Parking { get; set; }

        /// <summary>
        /// The delivery window where a vehicle loads or unloads (issue #182): the district's
        /// (<see cref="Core.Districts.District.LorryWindow"/>). Null: none anywhere.
        /// </summary>
        public Func<MapPoint, DeliveryWindow> WindowAt { get; set; }

        /// <summary>
        /// The calendar as of a movement-clock tick, for delivery windows: that tick, the calendar
        /// time then and how far the calendar moves each tick. Null: no windows are kept.
        /// </summary>
        public Func<(ulong tick, long calendarMs, int msPerTick)> Calendar { get; set; }

        /// <summary>
        /// Movement-clock ticks a vehicle of this kind at <paramref name="at"/> on <paramref name="tick"/>
        /// waits for the delivery window there to open: 0 for vans, with no window, or when it is open.
        /// </summary>
        public ulong WindowWaitTicks(DeliveryVehicle vehicle, MapPoint at, ulong tick)
        {
            if (WindowAt == null || Calendar == null || !DeliveryWindow.Applies(vehicle))
            {
                return 0;
            }

            DeliveryWindow window = WindowAt(at);
            if (!window.Limited)
            {
                return 0;
            }

            (ulong clockTick, long calendarMs, int msPerTick) = Calendar();
            if (msPerTick <= 0)
            {
                return 0;
            }

            long then = calendarMs + ((long)tick - (long)clockTick) * msPerTick;
            long waitMs = window.WaitMs(vehicle, then);
            return waitMs <= 0 ? 0 : (ulong)((waitMs + msPerTick - 1) / msPerTick);
        }

        /// <summary>When a lorry may start loading or unloading at <paramref name="at"/>, arriving at <paramref name="arrive"/>: then, or when the window opens (counted).</summary>
        ulong InWindow(DeliveryVehicle vehicle, MapPoint at, ulong arrive)
        {
            ulong wait = WindowWaitTicks(vehicle, at, arrive);
            if (wait > 0)
            {
                Stats.WindowWaits++;
                Stats.WindowWaitSeconds += wait / (double)SimConstants.TicksPerSecond;
            }

            return arrive + wait;
        }

        /// <summary>
        /// When a loaded vehicle sets off: once ready, or later so as to reach a district with a
        /// delivery window when it opens (by the door-to-door estimate); <paramref name="wait"/> is
        /// that wait, counted by <see cref="CountDepartWait"/> once the vehicle does set off (#541).
        /// </summary>
        ulong DepartFor(DeliveryVehicle vehicle, MapPoint from, MapPoint to, ulong ready, out ulong wait)
        {
            ulong drive = (ulong)math.ceil(EstimateSeconds(from, to, TransportMode.Road) * SimConstants.TicksPerSecond);
            wait = WindowWaitTicks(vehicle, to, ready + drive);
            return ready + wait;
        }

        void CountDepartWait(ulong wait)
        {
            if (wait > 0)
            {
                Stats.WindowWaits++;
                Stats.WindowWaitSeconds += wait / (double)SimConstants.TicksPerSecond;
            }
        }

        public void Dispatch(in Shipment shipment)
        {
            Bind();
            ulong now = m_Tick();
            CargoClass cargo = CargoOf(shipment.Good);
            if (shipment.Mode == TransportMode.Rail && Core.Freight.RailDispatch.InTown(shipment))
            {
                DispatchBetween(shipment, cargo, now);
                return;
            }

            if (shipment.Mode == TransportMode.Rail && Core.Freight.RailDispatch.TryRoute(Rail, shipment, GoodOf(shipment.Good), out FreightRoute route))
            {
                DispatchByRail(shipment, route, cargo, now);
                return;
            }

            // Liquids and gases by sea go by tanker to a jetty that handles them (issue #428): voyage and pumping, no container ship.
            // The tank farm holds the cargo between the ship and the land: the firm's end goes by tank lorry to or from the jetty's gate.
            if (shipment.Mode == TransportMode.Sea && (cargo == CargoClass.Liquid || cargo == CargoClass.Gas)
                && OpenSquare.Simulation.Transport.TankerSession.TryShip(cargo, GoodOf(shipment.Good)?.FoodGrade ?? false, shipment.MassKg, out double _, out MapPoint jettyGate))
            {
                Shipment landLeg = shipment;
                landLeg.Mode = TransportMode.Road;
                if (shipment.FromFirm < 0) landLeg.From = jettyGate;
                else landLeg.To = jettyGate;
                // An oil pipeline joining the tank farm to the firm carries it instead, as far as its pipes have room today;
                // the rest goes by tank lorry, and the shipment is delivered when both parts are in.
                EconomyWorld economy = EconomySession.Current;
                IPipelines pipes = economy?.Services?.Pipelines;
                IReadOnlyList<GoodDef> goods = economy?.Catalog?.Goods;
                GoodDef good = goods != null && shipment.Good >= 0 && shipment.Good < goods.Count ? goods[shipment.Good] : null;
                long day = OpenSquare.Core.Calendar.GameCalendar.DayNumber(economy?.NowMs ?? 0);
                long piped = TankFarmPipelines.PipedKg(pipes, good, jettyGate, shipment.FromFirm < 0 ? shipment.To : shipment.From, shipment.MassKg, day, out int network);
                if (piped > 0)
                {
                    pipes.Carry(network, piped, day);
                    OpenSquare.Simulation.Transport.TankerSession.Trade.Piped(piped);
                }

                if (piped >= shipment.MassKg)
                {
                    landLeg.Mode = TransportMode.Pipeline;
                    Dispatch(landLeg);
                    return;
                }

                landLeg.MassKg = shipment.MassKg - piped;
                Dispatch(landLeg);
                if (piped > 0)
                {
                    // The piped part: one more part of the shipment, arriving at pipeline speed.
                    Stats.Estimated++;
                    m_ByEstimate.Add(shipment.Id);
                    m_Remaining[shipment.Id] = (m_Remaining.TryGetValue(shipment.Id, out int parts) ? parts : 0) + 1;
                    m_Arrivals.Add((now + (ulong)math.ceil(PipelineSeconds(landLeg.From, landLeg.To) * SimConstants.TicksPerSecond), m_Sequence++, shipment.Id));
                }

                return;
            }

            // Sea shipments by cargo ship (issue #216): the same, between the sea link and its port.
            if (shipment.Mode == TransportMode.Sea && TrySeaRoute(shipment.FromFirm < 0 ? shipment.From : shipment.To, now, out FreightRoute byShip))
            {
                if (shipment.ToFirm >= 0) NoteSeaWay(shipment, byShip);
                DispatchByRail(shipment, byShip, cargo, now);
                return;
            }

            // By air from an airport with a cargo shed (issue #1421): lorries at its truck docks and its planes; from any other, the estimate below.
            if (shipment.Mode == TransportMode.Air && shipment.ByAir != null && DispatchByAir(shipment, now)) return;

            // Oil pipelines (issue #255): nothing drives; the oil flows through at pipeline speed by the calendar, in one part.
            if (shipment.Mode == TransportMode.Pipeline)
            {
                Stats.Estimated++;
                m_ByEstimate.Add(shipment.Id);
                m_Remaining[shipment.Id] = 1;
                m_Arrivals.Add((now + (ulong)math.ceil(PipelineSeconds(shipment.From, shipment.To) * SimConstants.TicksPerSecond), m_Sequence++, shipment.Id));
                return;
            }

            int roadPace = RoadPace;
            List<DeliveryLoad> loads = LoadsFor(shipment.MassKg, shipment.From, shipment.To);
            m_Remaining[shipment.Id] = loads.Count;
            foreach (DeliveryLoad load in loads)
            {
                Stats.Vehicles[(int)load.Vehicle]++;
            }

            if (shipment.Mode == TransportMode.Road && (Shuttle != null || RollingRoad != null) && !NoRoadFreight)
            {
                // Lorries that cross by car shuttle (#1197): to the terminal, on the train, and on from the other end.
                // Not under the no-traffic cheat (#894): no lorries drive, so none board the shuttle either.
                var byRoad = new List<DeliveryLoad>(loads.Count);
                foreach (DeliveryLoad load in loads)
                {
                    // A rolling road (#1363) for a lorry to or from beyond the map, by the good it carries; vans never.
                    // Real road links only: the lorry that brings a ship's oil in comes from the port, not from beyond the map.
                    var lorry = new LorryForTrain { Shipment = shipment, Load = load, Good = GoodOf(shipment.Good), Most = roadPace,
                        LoadSeconds = Deliveries.HandlingSeconds(load, cargo, BayKindOf(shipment.FromFirm, shipment.LinkId), roadPace),
                        UnloadSeconds = Deliveries.HandlingSeconds(load, cargo, BayKindOf(shipment.ToFirm, shipment.LinkId), roadPace),
                        RoadSeconds = TakesDays ? EstimateSeconds(shipment.From, shipment.To, TransportMode.Road) : 0f };
                    TrainForLorry train = default;
                    if (load.Vehicle != DeliveryVehicle.Van && shipment.LinkId >= 0 && shipment.LinkId < RoadExternalConnections.RailIdBase && RollingRoad != null) train = RollingRoad(lorry, now);
                    if (!train.Taken && Shuttle != null) train = Shuttle(lorry, now);
                    if (!train.Taken)
                    {
                        byRoad.Add(load);
                        continue;
                    }

                    if (train.Undrawn) Sampling.Count(load.Vehicle, 0);
                    NoteWay(shipment.Id, (ulong)math.ceil(math.max(0f, train.Seconds) * SimConstants.TicksPerSecond));
                }

                if (byRoad.Count == 0) return;
                loads = byRoad;
            }

            if (shipment.Mode == TransportMode.Road && m_Bound != null && m_Locator != null && !NoRoadFreight)
            {
                float2 from = new(shipment.From.X, shipment.From.Z);
                float2 to = new(shipment.To.X, shipment.To.Z);
                if (m_Locator.TryNearest(from, TravelMode.Car, MaxAccessMetres, out int fromLane, out float fromAlong, out _)
                    && m_Locator.TryNearest(to, TravelMode.Car, MaxAccessMetres, out int toLane, out float toAlong, out _))
                {
                    int sent = 0, realPerDrawn = RealPerDrawn;
                    foreach (DeliveryLoad load in loads)
                    {
                        ulong loaded = Handle(SiteOf(shipment.FromFirm, shipment.LinkId, shipment.From), shipment.From, load, cargo, InWindow(load.Vehicle, shipment.From, now), out _,
                            out Booked booked, pace: roadPace);
                        ulong handling = m_LastHandling;
                        ulong depart = DepartFor(load.Vehicle, shipment.From, shipment.To, loaded, out ulong windowWait);
                        AgentProfile profile = ProfileWith(GoodOf(shipment.Good), load.Vehicle, AdrOf(shipment.Good), cargo, seed: shipment.Id);
                        int standsFor = Sampling.StandsFor(load.Vehicle, realPerDrawn);
                        if (standsFor == 0)
                        {
                            // Not drawn (#1694): one on the road stands for it, and it is there when its own route would bring it.
                            float seconds = m_Bound.RouteSeconds(TravelMode.Car, fromLane, fromAlong, toLane, toAlong, profile);
                            if (seconds < 0f)
                            {
                                Unbook(booked);
                                break;
                            }

                            CountDepartWait(windowWait);
                            Sampling.Count(load.Vehicle, 0);
                            Stats.Reckoned++;
                            ulong there = depart + (ulong)math.ceil(seconds * SimConstants.TicksPerSecond);
                            NoteWay(shipment, load, cargo, there - now);
                            AddReckoned(new ReckonedLoad { Tick = there, Sequence = m_Sequence++, Shipment = shipment.Id, Load = load,
                                Cargo = cargo, ToFirm = shipment.ToFirm, LinkId = shipment.LinkId, To = shipment.To });
                            sent++;
                            continue;
                        }

                        int agent = m_Bound.AddTrip(TravelMode.Car, fromLane, fromAlong, toLane, toAlong, depart, profile, standsFor: standsFor);
                        if (agent < 0)
                        {
                            Unbook(booked); // it does not set off: its bay is free for the next one (#541)
                            break;
                        }

                        CountDepartWait(windowWait);
                        Sampling.Count(load.Vehicle, standsFor);
                        NoteWay(shipment, load, cargo, depart - now + (ulong)math.ceil(m_Bound.DrivingSeconds(agent) * SimConstants.TicksPerSecond));
                        sent++;
                        m_InTransit[agent] = new Vehicle { Shipment = shipment.Id, Load = load, Cargo = cargo, ToFirm = shipment.ToFirm, LinkId = shipment.LinkId, To = shipment.To,
                            Good = GoodOf(shipment.Good)?.Id ?? string.Empty, Origin = shipment.From, LoadFrom = loaded - handling, LoadTo = loaded };
                        StandToLoad(agent, m_InTransit[agent], fromLane, fromAlong);
                    }

                    // No route after all: those already on their way go on; the rest go by estimate.
                    for (int i = sent; i < loads.Count; i++)
                    {
                        Estimate(shipment, loads[i], cargo, now);
                    }

                    return;
                }
            }

            foreach (DeliveryLoad load in loads)
            {
                Estimate(shipment, load, cargo, now);
            }
        }

        /// <summary>The no-traffic cheat (issue #894): no lorry or van is driven; road legs go by estimate, as with no road.</summary>
        static bool NoRoadFreight => Core.Setup.GameSetup.Current?.Has(Core.Setup.Cheats.NoTraffic) ?? false;

        void Estimate(in Shipment shipment, DeliveryLoad load, CargoClass cargo, ulong now)
        {
            Stats.Estimated++;
            m_ByEstimate.Add(shipment.Id);
            float seconds = EstimateSeconds(shipment.From, shipment.To, shipment.Mode);
            if (shipment.Mode == TransportMode.Road)
            {
                // Loading and unloading still take their time, at the firms' own bays.
                seconds += Deliveries.HandlingSeconds(load, cargo, BayKindOf(shipment.FromFirm, shipment.LinkId), RoadPace) + Deliveries.HandlingSeconds(load, cargo, BayKindOf(shipment.ToFirm, shipment.LinkId), RoadPace);
            }

            ulong ticks = (ulong)math.ceil(seconds * SimConstants.TicksPerSecond);
            if (shipment.Mode == TransportMode.Road || shipment.Mode == TransportMode.Sea) NoteWay(shipment.Id, ticks);
            m_Arrivals.Add((now + ticks, m_Sequence++, shipment.Id));
        }

        // ---------------------------------------------------------------- freight trains (#207)

        /// <summary>
        /// The goods waiting for and aboard freight trains, the freight services
        /// they go by (from the lines, BusService.Freight.cs) and what the trains
        /// have done. Saved with the transit runs (TransitRunsSaveSection, version 4).
        /// </summary>
        public RailFreightBook Rail { get; } = new RailFreightBook();

        readonly List<FreightUnloaded> m_RailOff = new();
        readonly List<long> m_RailSplits = new();

        /// <summary>
        /// A rail shipment by its freight service: an import is handed in at the
        /// railway's end at the map edge for the next train in, to the yard; an
        /// export goes by lorry from the seller to the yard, each load handed in
        /// there for the next train out as its lorry is unloaded. At the seller's own
        /// siding (#1363) no lorry drives: the goods are loaded where they are.
        /// </summary>
        void DispatchByRail(in Shipment shipment, FreightRoute route, CargoClass cargo, ulong now)
        {
            BookFor(route.Line).Stats.Shipments++;
            GoodDef good = GoodOf(shipment.Good);
            Consignment goods = Core.Freight.RailDispatch.Goods(shipment, good, cargo, route, now);
            if (shipment.FromFirm < 0 || goods.AtSiding)
            {
                m_Remaining[shipment.Id] = 1;
                BookFor(goods.Line).Consign(goods);
                return;
            }

            m_Remaining[shipment.Id] = Drive(shipment.Id, shipment.From, shipment.FromFirm, shipment.LinkId, route.Yard, -1, shipment.LinkId, cargo, goods.MassKg, now, goods,
                good?.Adr ?? Core.Underground.AdrTunnelCode.None, good, goods.Stock);
        }

        /// <summary>From one firm's own siding to another's (#1364): no lorry drives, unless their trains no longer run.</summary>
        void DispatchBetween(in Shipment shipment, CargoClass cargo, ulong now)
        {
            if (Core.Freight.RailDispatch.TryBetween(Rail, shipment, GoodOf(shipment.Good), cargo, now, out Consignment goods))
            {
                Rail.Stats.Shipments++;
                m_Remaining[shipment.Id] = 1;
                Rail.Consign(goods);
                return;
            }

            Shipment byRoad = shipment;
            byRoad.Mode = TransportMode.Road;
            Dispatch(byRoad);
        }

        /// <summary>
        /// Goods by van and lorry from <paramref name="from"/> (a firm's, or the link's
        /// yard when <paramref name="fromFirm"/> is -1) to <paramref name="to"/>: loaded
        /// there from <paramref name="start"/>, driven, unloaded at the end; by an
        /// estimate when there is no road. With <paramref name="thenByRail"/>, each
        /// vehicle's load is handed to the freight trains when unloaded at the yard,
        /// instead of being delivered. <paramref name="stock"/>: what the goods ride the train as, for lorries that leave or
        /// fetch a trailer at the yard (#1363). <paramref name="packed"/>: air cargo, in no tank (#1421). To and from a railway's yard
        /// each stands for several (<see cref="Pace"/>, #1694); of the others some are drawn and the rest reckoned, at bays that work by the calendar
        /// (<see cref="RoadPace"/>), as straight by road. Returns the vehicles sent.
        /// </summary>
        int Drive(long id, MapPoint from, int fromFirm, int fromLink, MapPoint to, int toFirm, int toLink, CargoClass cargo, long massKg, ulong start, Consignment? thenByRail,
            Core.Underground.AdrTunnelCode adr, GoodDef good, Core.Freight.StockClass stock, long terminal = 0, bool packed = false)
        {
            bool byYard = terminal != 0 || (thenByRail.HasValue && BookFor(thenByRail.Value.Line) == Rail);
            int pace = byYard ? Pace : RoadPace;
            m_LastLorry = -1;
            List<DeliveryLoad> loads = LoadsFor(massKg, from, to, byYard ? pace : 1);
            foreach (DeliveryLoad load in loads)
            {
                Stats.Vehicles[(int)load.Vehicle]++;
            }

            int sent = 0, realPerDrawn = byYard ? 1 : RealPerDrawn;
            if (m_Bound != null && m_Locator != null && !NoRoadFreight
                && m_Locator.TryNearest(new float2(from.X, from.Z), TravelMode.Car, MaxAccessMetres, out int fromLane, out float fromAlong, out _)
                && m_Locator.TryNearest(new float2(to.X, to.Z), TravelMode.Car, MaxAccessMetres, out int toLane, out float toAlong, out _))
            {
                foreach (DeliveryLoad load in loads)
                {
                    ulong loaded = Handle(SiteOf(fromFirm, fromLink, from), from, load, cargo, InWindow(load.Vehicle, from, start), out _, out Booked booked, stock, pace);
                    ulong handling = m_LastHandling;
                    ulong depart = DepartFor(load.Vehicle, from, to, loaded, out ulong windowWait);
                    AgentProfile profile = ProfileWith(good, load.Vehicle, adr, cargo, packed, id);
                    int standsFor = byYard ? (int)math.min(int.MaxValue, load.StandsFor) : Sampling.StandsFor(load.Vehicle, realPerDrawn);
                    if (standsFor == 0)
                    {
                        // Not drawn (#1694), as straight by road: what it hands in for a ship or a plane goes with it.
                        float drive = m_Bound.RouteSeconds(TravelMode.Car, fromLane, fromAlong, toLane, toAlong, profile);
                        if (drive < 0f)
                        {
                            Unbook(booked);
                            break;
                        }

                        CountDepartWait(windowWait);
                        Sampling.Count(load.Vehicle, 0);
                        Stats.Reckoned++;
                        m_LastLorry = -1;
                        m_LastAt = depart + (ulong)math.ceil(drive * SimConstants.TicksPerSecond);
                        AddReckoned(new ReckonedLoad { Tick = m_LastAt, Sequence = m_Sequence++, Shipment = id, Load = load, Cargo = cargo, ToFirm = toFirm, LinkId = toLink, To = to,
                            Goods = thenByRail.HasValue ? RailFreightBook.Classed(Part(thenByRail.Value, load.MassKg)) : (Consignment?)null });
                        sent++;
                        continue;
                    }

                    int agent = m_Bound.AddTrip(TravelMode.Car, fromLane, fromAlong, toLane, toAlong, depart, profile, standsFor: standsFor);
                    m_LastLorry = agent;
                    if (agent < 0)
                    {
                        Unbook(booked); // it does not set off: its bay is free for the next one (#541)
                        break;
                    }

                    CountDepartWait(windowWait);
                    if (!byYard) Sampling.Count(load.Vehicle, standsFor);
                    m_InTransit[agent] = new Vehicle { Shipment = id, Load = load, Cargo = cargo, ToFirm = toFirm, LinkId = toLink, To = to, Good = good?.Id ?? string.Empty, Origin = from, LoadFrom = loaded - handling, LoadTo = loaded, Terminal = terminal, Stock = stock };
                    StandToLoad(agent, m_InTransit[agent], fromLane, fromAlong);
                    if (thenByRail.HasValue)
                    {
                        BookFor(thenByRail.Value.Line).AddLorry(agent, Part(thenByRail.Value, load.MassKg));
                    }

                    sent++;
                }
            }

            for (int i = sent; i < loads.Count; i++)
            {
                Stats.Estimated++;
                m_ByEstimate.Add(id);
                float seconds = EstimateSeconds(from, to, TransportMode.Road)
                    + Core.Freight.TrailerLorries.HandlingSeconds(loads[i], cargo, BayKindOf(fromFirm, fromLink), fromFirm < 0, stock, pace)
                    + Core.Freight.TrailerLorries.HandlingSeconds(loads[i], cargo, BayKindOf(toFirm, toLink), toFirm < 0, stock, pace);
                ulong at = m_LastAt = start + (ulong)math.ceil(seconds * SimConstants.TicksPerSecond);
                Finish(id, thenByRail.HasValue ? Part(thenByRail.Value, loads[i].MassKg) : (Consignment?)null, at);
            }

            return loads.Count;
        }

        /// <summary>
        /// The vehicles a shipment goes in (<see cref="Deliveries.Split"/>): vans only where a
        /// heavy-traffic ban keeps lorries off the road at either end (issue #167,
        /// <see cref="Deliveries.SplitInVans"/>), since no lorry route reaches it. Of the smallest,
        /// the country's share goes by a courier's motorcycle (issue #935, <see cref="Deliveries.ByMotorcycle"/>).
        /// </summary>
        List<DeliveryLoad> LoadsFor(long massKg, MapPoint from, MapPoint to, int pace = 1)
        {
            if (Deliveries.ByMotorcycle(massKg, from, to, MotorcycleRules.CourierSharePermille))
            {
                return new List<DeliveryLoad> { new DeliveryLoad { Vehicle = DeliveryVehicle.Motorcycle, MassKg = math.max(1L, massKg) } };
            }

            return LorriesKeptOff(from) || LorriesKeptOff(to) ? Deliveries.SplitInVans(massKg, pace) : Deliveries.Split(massKg, pace);
        }

        /// <summary>
        /// Whether lorries may not reach a place by road: the road it is reached from is closed to
        /// them on every lane its nearest lane runs beside (a ban on the road or its district),
        /// not just one (a motorway's overtaking lane, issue #166).
        /// </summary>
        bool LorriesKeptOff(MapPoint at)
        {
            TrafficNetwork network = m_Locator?.Network;
            if (m_Bound == null || network == null || (network.ClosedClasses & VehicleClasses.Lorry) == 0
                || !m_Locator.TryNearest(new float2(at.X, at.Z), TravelMode.Car, MaxAccessMetres, out int lane, out _, out _))
            {
                return false;
            }

            Lane l = network.Lanes[lane];
            return (l.ClosedTo & VehicleClasses.Lorry) != 0
                && (l.LeftLane < 0 || (network.Lanes[l.LeftLane].ClosedTo & VehicleClasses.Lorry) != 0)
                && (l.RightLane < 0 || (network.Lanes[l.RightLane].ClosedTo & VehicleClasses.Lorry) != 0);
        }

        static Consignment Part(Consignment goods, long massKg)
        {
            goods.MassKg = massKg;
            return goods;
        }

        /// <summary>A vehicle's goods are unloaded at <paramref name="tick"/>: delivered, or handed to the freight trains at the yard.</summary>
        void Finish(long shipment, Consignment? thenByRail, ulong tick)
        {
            if (thenByRail.HasValue)
            {
                Consignment goods = thenByRail.Value;
                goods.ReadyTick = tick;
                if (AirFreightBook.IsAirLine(goods.Line)) Air.HandIn(goods);
                else BookFor(goods.Line).Consign(goods);
                return;
            }

            m_Arrivals.Add((tick, m_Sequence++, shipment));
        }

        /// <summary>What a lorry's goods for a train ride it as; none for every other lorry.</summary>
        Core.Freight.StockClass StockAboard(int agent) => Rail.TryLorry(agent, out Consignment goods) ? goods.Stock : Core.Freight.StockClass.None;

        Consignment? LorryGoods(int agent) =>
            Rail.TakeLorry(agent, out Consignment goods) || Sea.Book.TakeLorry(agent, out goods) || Air.Landside.TakeLorry(agent, out goods) ? goods : (Consignment?)null;

        /// <summary>The book a freight service's goods are in: the cargo ships' for a sea service (#216), the lorries' to an airport's docks (#1421), else the freight trains'.</summary>
        RailFreightBook BookFor(int line) => SeaFreight.IsSeaLine(line) ? Sea.Book : AirFreightBook.IsAirLine(line) ? Air.Landside : Rail;

        /// <summary>
        /// What came off the freight trains: exports at the map edge are delivered
        /// (they left the map), imports at the yard go on by lorry to the buyer,
        /// and goods whose service went are delivered now. A load split between
        /// two trains arrives in one more part.
        /// </summary>
        void TakeFromTrains(ulong now)
        {
            TakeOff(Rail, now);
            TakeOff(Sea.Book, now);
        }

        /// <summary>What came off one book's trains or ships (see <see cref="TakeFromTrains"/>).</summary>
        void TakeOff(RailFreightBook book, ulong now)
        {
            m_RailOff.Clear();
            m_RailSplits.Clear();
            book.TakeUnloaded(m_RailOff, m_RailSplits);
            foreach (long id in m_RailSplits)
            {
                m_Remaining[id] = (m_Remaining.TryGetValue(id, out int left) ? left : 1) + 1;
            }

            for (int i = 0; i < m_RailOff.Count; i++)
            {
                FreightUnloaded off = m_RailOff[i];
                Consignment goods = off.Goods;
                if (book == Rail && goods.AtSiding && TakeOffSiding(off, now)) continue;
                if (off.Released || !goods.IsImport)
                {
                    m_Arrivals.Add((off.Released ? now : off.Tick, m_Sequence++, goods.Shipment));
                    continue;
                }

                int left = m_Remaining.TryGetValue(goods.Shipment, out int l) ? l : 1;
                long kg = goods.MassKg;
                ulong start = math.max(now, off.Tick);
                List<(long, long)> with = book == Rail ? TakeWith(i, ref kg, ref start) : null;
                // Handed on from a train: of a save from before #1363 only the kind of cargo is known (issue #235).
                GoodDef good = GoodOf(goods.Good);
                int vehicles = Drive(goods.Shipment, goods.Yard, -1, goods.LinkId, goods.To, goods.ToFirm, goods.LinkId, goods.Cargo, kg, start, null,
                    good?.Adr ?? Core.Underground.TunnelDangerousGoods.ForCargo(goods.Cargo), good, goods.Stock, book == Rail ? goods.AlightKey : 0);
                m_Remaining[goods.Shipment] = left + vehicles - 1;
                SendWith(with);
            }
        }

        /// <summary>
        /// Goods of a firm's own siding (#1363). Off a train there they are at the buyer's door, or go on by lorry to where it
        /// has moved. Released because the siding closed or went, they go by another terminal of the same railway end, with a
        /// lorry as other goods do; with none there, an estimate brings them. Those between two sidings (#1364) go by road from
        /// the seller. False: nothing special, as any other goods.
        /// </summary>
        bool TakeOffSiding(in FreightUnloaded off, ulong now)
        {
            Consignment goods = off.Goods;
            if (!off.Released && !goods.IsImport) return false;
            EconomyWorld economy = EconomySession.Current;
            GoodDef good = GoodOf(goods.Good);
            Core.Underground.AdrTunnelCode adr = good?.Adr ?? Core.Underground.TunnelDangerousGoods.ForCargo(goods.Cargo);
            int left = m_Remaining.TryGetValue(goods.Shipment, out int l) ? l : 1;
            if (!off.Released)
            {
                ulong at = math.max(now, off.Tick);
                Firm buyer = economy != null && goods.Firm < economy.Firms.Count ? economy.Firms[goods.Firm] : null;
                if (buyer == null || Core.Freight.RailDispatch.AtItsDoor(Rail, goods, buyer.SiteId))
                {
                    m_Arrivals.Add((at, m_Sequence++, goods.Shipment));
                    return true;
                }

                int lorries = Drive(goods.Shipment, goods.Yard, -1, goods.LinkId, buyer.Position, goods.ToFirm, goods.LinkId, goods.Cargo, goods.MassKg, at, null, adr, good, goods.Stock, goods.AlightKey);
                m_Remaining[goods.Shipment] = left + lorries - 1;
                return true;
            }

            if (!Core.Freight.RailDispatch.TryEnds(economy, goods, out MapPoint firm, out MapPoint link)) return false;
            if (goods.Between)
            {
                int seller = economy.TryGetShipment(goods.Shipment, out Shipment sold) ? sold.FromFirm : -1;
                int byRoad = Drive(goods.Shipment, link, seller, -1, firm, goods.ToFirm, -1, goods.Cargo, goods.MassKg, now, null, adr, good, Core.Freight.StockClass.None);
                m_Remaining[goods.Shipment] = left + byRoad - 1;
                return true;
            }

            if (!Core.Freight.RailDispatch.TryOnward(Rail, goods, good, firm, link, now, out Consignment onward))
            {
                Stats.Estimated++;
                m_ByEstimate.Add(goods.Shipment);
                m_Arrivals.Add((now + (ulong)math.ceil(EstimateSeconds(firm, link, TransportMode.Rail) * SimConstants.TicksPerSecond), m_Sequence++, goods.Shipment));
                return true;
            }

            if (onward.IsImport)
            {
                Rail.Consign(onward);
                return true;
            }

            int sent = Drive(goods.Shipment, firm, goods.Firm, goods.LinkId, onward.Yard, -1, goods.LinkId, goods.Cargo, goods.MassKg, now, onward, adr, good, onward.Stock);
            m_Remaining[goods.Shipment] = left + sent - 1;
            return true;
        }

        /// <summary>Writes the freight trains' goods (TransitRunsSaveSection, after the lines in motion).</summary>
        internal void WriteRail(System.IO.BinaryWriter w) => Rail.Write(w, RailFreightBook.BookLayout);

        /// <summary>Reads what <see cref="WriteRail"/> wrote, in the save's layout; lorries to a yard the traffic no longer has already delivered their goods.</summary>
        internal void ReadRail(System.IO.BinaryReader r, byte layout)
        {
            Rail.Read(r, layout);
            Rail.KeepLorries(agent => m_InTransit.ContainsKey(agent));
        }

        // ---------------------------------------------------------------- cargo ships (#216)

        /// <summary>
        /// The cargo ships of the sea services, the goods waiting for and aboard
        /// them, and what they have done (docs/TRANSIT.md, "Cargo ships"). The
        /// services follow the economy's sea links (#223: one at each port that
        /// reaches the open sea) and the ports (<see cref="CargoPorts"/>); saved
        /// in their own section (freight.sea, SeaFreightSaveSection).
        /// </summary>
        public SeaFreightFleet Sea { get; } = new SeaFreightFleet();

        /// <summary>
        /// The cargo ports with what they say of themselves (#213: berths, cranes, depth alongside, the lorry
        /// gate). Null: a port at each sea link that carries freight, worked as ports are (<see cref="CargoPort.FromLinks"/>).
        /// </summary>
        public Func<IReadOnlyList<CargoPort>> CargoPorts { get; set; }

        /// <summary>
        /// Metres ships sail inside the map between a sea link and its port (#223: from where the lane leaves the
        /// map; #214: along the shipping lanes); 0 or null for the estimate (<see cref="SeaFreight.Services"/>).
        /// </summary>
        public Func<ExternalLinkView, CargoPort, long> SeaMetres { get; set; }

        readonly List<ExternalLinkView> m_SeaLinks = new();

        /// <summary>Brings the sea services up to the economy's sea links and the ports, and the ships up to <paramref name="now"/>.</summary>
        public void UpdateSea(ulong now)
        {
            m_SeaLinks.Clear();
            EconomyWorld economy = EconomySession.Current;
            if (economy != null)
            {
                foreach (ExternalLink l in economy.Links)
                {
                    if (l.View.Mode == TransportMode.Sea) m_SeaLinks.Add(l.View);
                }
            }

            IReadOnlyList<CargoPort> ports = CargoPorts?.Invoke() ?? CargoPort.FromLinks(m_SeaLinks);
            Sea.SetPace(RoadPace, now);
            Sea.SetServices(SeaFreight.Services(ports, m_SeaLinks, SeaMetres), now);
            Sea.Advance(now);
        }

        /// <summary>Where a sea link's lane leaves the map (#223), by the link's id, or null: the cargo ships come in and go out there as boats (#955).</summary>
        public Func<int, System.Numerics.Vector2?> SeaExit { get; set; }

        /// <summary>
        /// Each movement tick, after the boats moved (issue #955): the cargo
        /// ships are boats on the water (<see cref="SeaFreightBoats"/>) and
        /// their fleet hears where they got to and sends them on.
        /// </summary>
        public void StepSeaBoats(ulong now)
        {
            Core.Shipping.BoatTraffic traffic = Shipping.ShippingSession.Traffic;
            if (Sea.Boats == null || Sea.Boats.Traffic != traffic)
            {
                Sea.Boats = new SeaFreightBoats(traffic);
            }

            Sea.Boats.ExitOf = SeaExit;
            Sea.SetPace(RoadPace, now);
            Sea.Advance(now);
        }

        bool TrySeaRoute(MapPoint link, ulong now, out FreightRoute route)
        {
            UpdateSea(now);
            m_SeaAsked = now;
            return Sea.Book.TryRoute(link, out route);
        }

        /// <summary>Writes the cargo ships and their goods (SeaFreightSaveSection).</summary>
        internal void WriteSea(System.IO.BinaryWriter w) => Sea.Write(w);

        /// <summary>Reads what <see cref="WriteSea"/> wrote; lorries to a port the traffic no longer has already delivered their goods.</summary>
        internal void ReadSea(System.IO.BinaryReader r)
        {
            Sea.Read(r);
            Sea.Book.KeepLorries(agent => m_InTransit.ContainsKey(agent));
        }

        /// <summary>
        /// Car shuttles (#1197): asked for each lorry's load of a road shipment, with the tick; when one
        /// takes the load, its part is delivered through <see cref="ShuttleArrivals"/>. Null: none.
        /// </summary>
        public Func<LorryForTrain, ulong, TrainForLorry> Shuttle { get; set; }

        /// <summary>
        /// Rolling roads (#1363): asked for each lorry's load of a road shipment to or from beyond the map, with the tick, before
        /// <see cref="Shuttle"/> is; when a train takes the lorry past the city's roads, its part is delivered through
        /// <see cref="ShuttleArrivals"/>. Null: none.
        /// </summary>
        public Func<LorryForTrain, ulong, TrainForLorry> RollingRoad { get; set; }

        /// <summary>Loads that crossed by car shuttle and were unloaded (#1197): each is a part of its shipment, delivered at its tick.</summary>
        public void ShuttleArrivals(List<OpenSquare.Simulation.Transport.ShuttleFreightArrival> arrivals)
        {
            foreach (OpenSquare.Simulation.Transport.ShuttleFreightArrival a in arrivals)
            {
                if (!m_Remaining.ContainsKey(a.Shipment)) continue; // the shipment was settled already (a load or a new game)
                m_Arrivals.Add((a.Tick, m_Sequence++, a.Shipment));
            }
        }

        public void CollectDelivered(long calendarMs, List<long> deliveredIds)
        {
            Bind();
            ulong now = m_Tick();
            SettleReckoned(now);
            UpdateSea(now);
            TakeFromTrains(now);
            UpdateAir();
            TakeOffPlanes(now);
            m_Arrivals.Sort((a, b) => a.tick != b.tick ? a.tick.CompareTo(b.tick) : a.sequence.CompareTo(b.sequence));
            int count = 0;
            while (count < m_Arrivals.Count && m_Arrivals[count].tick <= now)
            {
                long id = m_Arrivals[count].id;
                if (!m_Remaining.TryGetValue(id, out int left) || left <= 1)
                {
                    m_Remaining.Remove(id);
                    m_ByEstimate.Remove(id);
                    deliveredIds.Add(id);
                    Stats.Delivered++;
                }
                else
                {
                    m_Remaining[id] = left - 1;
                }

                count++;
            }

            m_Arrivals.RemoveRange(0, count);
            Rooms.Pace = Pace;
            Rooms.Refresh(now); // what lies at the terminals now, before the firms buy and sell
        }

        /// <summary>
        /// Books a bay at a site for a vehicle arriving at <paramref name="arrive"/>; returns when it is
        /// loaded or unloaded. <paramref name="inLane"/>: it does so standing in the traffic lane, at
        /// the kerb with no loading bay near or double-parked by a full one (issue #182).
        /// </summary>
        ulong Handle(long site, MapPoint at, DeliveryLoad load, CargoClass cargo, ulong arrive, out bool inLane) =>
            Handle(site, at, load, cargo, arrive, out inLane, out _);

        /// <summary>A bay booked by <see cref="Handle(long, MapPoint, DeliveryLoad, CargoClass, ulong, out bool, out Booked)"/>, with what it counted, to give back.</summary>
        readonly struct Booked
        {
            public readonly BaySchedule Bays;
            public readonly BayBooking Booking;
            public readonly ulong Waited;
            public readonly bool DoubleParked;

            public Booked(BaySchedule bays, BayBooking booking, ulong waited, bool doubleParked)
            {
                Bays = bays;
                Booking = booking;
                Waited = waited;
                DoubleParked = doubleParked;
            }
        }

        /// <summary>A loading booked for a vehicle that could not set off after all (no route for it: bans, access-only roads, tunnels): the bay given back and the loading not counted (#541).</summary>
        void Unbook(in Booked booked)
        {
            if (booked.Bays == null)
            {
                return;
            }

            booked.Bays.Cancel(booked.Booking);
            Stats.Handled[(int)booked.Bays.Kind]--;
            Stats.BayWaitSeconds -= booked.Waited / (double)SimConstants.TicksPerSecond;
            if (booked.DoubleParked)
            {
                Stats.DoubleParked--;
            }
        }

        /// <summary>The ticks the handling <see cref="Handle(long, MapPoint, DeliveryLoad, CargoClass, ulong, out bool, out Booked)"/> booked last takes (#943), for where a vehicle shows its loading.</summary>
        ulong m_LastHandling;

        ulong Handle(long site, MapPoint at, DeliveryLoad load, CargoClass cargo, ulong arrive, out bool inLane, out Booked booked, Core.Freight.StockClass stock = Core.Freight.StockClass.None, int pace = 1)
        {
            BaySchedule gates = YardGatesAt(site, at), bays = gates ?? BaysAt(site);
            bool atZone = false;
            if (bays.Kind == BayKind.Kerbside)
            {
                BaySchedule zone = LoadingZoneAt(at);
                atZone = zone != null;
                bays = zone ?? bays;
            }

            ulong ticks = (ulong)math.ceil(Core.Freight.TrailerLorries.HandlingSeconds(load, cargo, bays.Kind, gates != null, stock, pace) * SimConstants.TicksPerSecond);
            ulong done = bays.Book(arrive, ticks, out ulong waited, out bool doubleParked, out BayBooking booking);
            m_LastHandling = ticks;
            booked = new Booked(bays, booking, waited, doubleParked);
            Stats.Handled[(int)bays.Kind]++;
            Stats.BayWaitSeconds += waited / (double)SimConstants.TicksPerSecond;
            if (doubleParked)
            {
                Stats.DoubleParked++;
            }

            inLane = load.Vehicle != DeliveryVehicle.Motorcycle // a courier stops at the door, off the lane (#935)
                && Deliveries.StandsInLane(bays.Kind, atZone, doubleParked);
            return done;
        }

        /// <summary>A firm's site is its id; an external link's is below zero; anything else a place on the map.</summary>
        static long SiteOf(int firm, int link, MapPoint at) =>
            firm >= 0 ? firm : link >= 0 ? -1 - link : long.MinValue + ((long)at.X << 24) + at.Z;

        /// <summary>Whether a site (<see cref="SiteOf"/>) is a road's end at the edge of the map, not a railway's, a port's or an airport's.</summary>
        static bool IsRoadLink(long site) => site < 0 && site >= -RoadExternalConnections.RailIdBase;

        /// <summary>
        /// A lorry at a freight yard's gate (#208): the link's goods handled there
        /// at the yard's own gates, as many at once as it has (<see cref="FreightRoute.LorryGates"/>),
        /// booked as a site of their own (the gate's place). Null anywhere else.
        /// </summary>
        BaySchedule YardGatesAt(long site, MapPoint at)
        {
            if (site >= 0 || site <= long.MinValue / 2)
            {
                return null;
            }

            int gates = math.max(math.max(Rail.LorryGatesAt(at), Sea.Book.LorryGatesAt(at)), Air.Landside.LorryGatesAt(at));
            if (gates <= 0)
            {
                return null;
            }

            long key = SiteOf(-1, -1, at);
            if (!m_Bays.TryGetValue(key, out BaySchedule bays) || bays.Kind != BayKind.Dock || bays.Bays != gates)
            {
                m_Bays[key] = bays = new BaySchedule(BayKind.Dock, gates);
            }

            return bays;
        }

        BaySchedule BaysAt(long site)
        {
            if (IsRoadLink(site))
            {
                return s_BeyondTheMap;
            }

            if (m_Bays.TryGetValue(site, out BaySchedule bays))
            {
                return bays;
            }

            (BayKind kind, int count) = site >= 0 ? BaysOfFirm((int)site) : site > long.MinValue / 2 ? (BayKind.Dock, LinkDocks) : (BayKind.Kerbside, 1);
            m_Bays[site] = bays = new BaySchedule(kind, count);
            return bays;
        }

        /// <summary>The bays of the nearest loading zone to a kerbside site, or null when there is none near (or no parking).</summary>
        BaySchedule LoadingZoneAt(MapPoint at)
        {
            ParkingSupply supply = Parking?.Invoke();
            if (supply == null)
            {
                return null;
            }

            if (supply != m_ZonesOf)
            {
                // The kerbs were rebuilt: zones may have moved, so their bookings start afresh (unless just loaded).
                if (!m_AdoptZones)
                {
                    m_Zones.Clear();
                }

                m_AdoptZones = false;
                m_ZonesOf = supply;
            }

            ParkingPlace zone = supply.Nearest(at.X, at.Z, LoadingZoneMetres, p => p.Use == BayUse.Loading && p.Reachable && p.Capacity > 0);
            if (zone == null)
            {
                Stats.NoLoadingZone++;
                return null;
            }

            Stats.AtLoadingZones++;
            if (!m_Zones.TryGetValue(zone.Key, out BaySchedule bays))
            {
                m_Zones[zone.Key] = bays = new BaySchedule(BayKind.Kerbside, zone.Capacity);
            }

            return bays;
        }

        static BayKind BayKindOf(int firm, int link) => firm >= 0 ? BaysOfFirm(firm).kind : link >= 0 ? BayKind.Dock : BayKind.Kerbside;

        static (BayKind kind, int count) BaysOfFirm(int id)
        {
            EconomyWorld economy = EconomySession.Current;
            if (economy == null || id < 0 || id >= economy.Firms.Count)
            {
                return (BayKind.Yard, 1);
            }

            Firm f = economy.Firms[id];
            return Deliveries.BaysFor(f.Industry.Kind, f.FloorAreaM2);
        }

        static CargoClass CargoOf(int good)
        {
            EconomyWorld economy = EconomySession.Current;
            IReadOnlyList<GoodDef> goods = economy?.Catalog?.Goods;
            return goods != null && good >= 0 && good < goods.Count ? goods[good].Cargo : CargoClass.General;
        }

        /// <summary>Door-to-door estimate when no truck drives it: 1.3 times the straight line at a typical speed per mode.</summary>
        public static float EstimateSeconds(MapPoint from, MapPoint to, TransportMode mode)
        {
            float kmh = mode switch
            {
                TransportMode.Rail => 70f,
                TransportMode.Sea => 25f,
                TransportMode.Air => 500f,
                TransportMode.Pipeline => 8f,
                _ => 40f,
            };
            return math.max(60f, from.DistanceTo(to) * 1.3f / (kmh / 3.6f));
        }

        /// <summary>How long oil is in the pipes: as many calendar hours at every pace (#1694), for nobody sees it flow.</summary>
        float PipelineSeconds(MapPoint from, MapPoint to) => EstimateSeconds(from, to, TransportMode.Pipeline) / RoadPace;

        /// <summary>
        /// Follows the traffic now (#540): called by the traffic right after a road edit replaced it
        /// (<see cref="TrafficSim.Rebuild"/>), so the vans and lorries on their way keep their kerb
        /// stands, bays and delivery windows on the new traffic from its first step, instead of
        /// only from the next hourly dispatch. As every other binding: the vehicles keep their ids.
        /// </summary>
        public void FollowTraffic() => Bind();

        void Bind()
        {
            TrafficSim sim = m_Sim();
            if (sim == m_Bound && !m_Stale)
            {
                return;
            }

            // The network was replaced. After a road edit the vehicles keep their ids in the new
            // traffic and stay on the road; goods on vehicles that no longer exist arrive now.
            ulong now = m_Tick();
            if (m_Bound != null || m_Stale)
            {
                if (m_Bound != null)
                {
                    Detach(m_Bound);
                }

                bool followed = sim != null && (m_Stale ? sim == m_FollowTo : sim.Predecessor == m_Bound);
                m_Stale = false;
                m_FollowTo = null;
                var agents = new List<int>(m_InTransit.Keys);
                agents.Sort();
                foreach (int agent in agents)
                {
                    if (followed && agent < sim.Agents.Count && !sim.Agents[agent].Finished)
                    {
                        continue;
                    }

                    Finish(m_InTransit[agent].Shipment, LorryGoods(agent), now);
                    FinishWith(agent, now);
                    m_InTransit.Remove(agent);
                }

                if (!followed)
                {
                    m_InTransit.Clear();
                    m_AtBays.Clear();
                }
            }

            m_Bound = sim;
            m_Locator = sim == null ? null : new LaneLocator(sim.Network);
            if (sim != null)
            {
                Attach(sim);
                MoveBays(); // #1358
            }
        }

        // A vehicle taken off in a gridlock still delivers: goods never vanish. Arrivals are unloaded at the buyer's bays:
        // booked as they got there (StandAt), or now, once a delivery window that was shut opens.
        void OnTripEnded(TrafficAgent agent)
        {
            bool handled = m_HandledAgent == agent.Id;
            m_HandledAgent = -1;
            if (m_InTransit.TryGetValue(agent.Id, out Vehicle v))
            {
                m_InTransit.Remove(agent.Id);
                ulong now = m_Bound.Tick;
                if (agent.StandingUntil == 0 && !handled && agent.Arrived) SettleReckoned(now); // those there before it take their bays first
                ulong done = agent.StandingUntil != 0 ? math.max(agent.StandingUntil, now) // stood in the lane while it unloaded
                    : handled ? m_HandledDone
                    : agent.Arrived ? Handle(SiteOf(v.ToFirm, v.LinkId, v.To), v.To, v.Load, v.Cargo, InWindow(v.Load.Vehicle, v.To, now), out _, out _, StockAboard(agent.Id), PaceOf(agent.Id, v))
                    : now;
                // At a bay, not in the lane: m_LastHandling is that of the booking above, or of StandAt's in this same call (#1358).
                if (agent.StandingUntil == 0 && (handled || agent.Arrived)) StandToUnload(v, agent.Profile, done - m_LastHandling, done);
                Finish(v.Shipment, LorryGoods(agent.Id), done);
                FinishWith(agent.Id, done);
            }
        }

        /// <summary>
        /// A van or lorry of a shipment reaching its destination (<see cref="TrafficSim.StandAtEnd"/>):
        /// its unloading is booked now, and with no loading bay to use it stands in its lane till it
        /// is done (issue #182). A lorry finding the delivery window shut waits off the street
        /// instead, and is booked when its trip ends.
        /// </summary>
        ulong StandAt(TrafficAgent agent)
        {
            m_HandledAgent = -1;
            if (m_Bound == null || !m_InTransit.TryGetValue(agent.Id, out Vehicle v))
            {
                return 0;
            }

            ulong now = m_Bound.Tick;
            if (WindowWaitTicks(v.Load.Vehicle, v.To, now) > 0)
            {
                return 0;
            }

            SettleReckoned(now); // those there before it take their bays first
            ulong done = Handle(SiteOf(v.ToFirm, v.LinkId, v.To), v.To, v.Load, v.Cargo, now, out bool inLane, out _, StockAboard(agent.Id), PaceOf(agent.Id, v));
            m_HandledAgent = agent.Id;
            m_HandledDone = done;
            if (!inLane || done <= now)
            {
                return 0;
            }

            v.UnloadFrom = now; // stands in its lane while it unloads: a timber lorry's crane works (#943), a livestock lorry's ramp is down (#1365)
            v.UnloadTo = done;

            Stats.KerbStands++;
            Stats.KerbStandSeconds += (done - now) / (double)SimConstants.TicksPerSecond;
            return done;
        }

        void Attach(TrafficSim sim)
        {
            sim.TripEnded += OnTripEnded;
            sim.StandAtEnd = StandAt;
        }

        void Detach(TrafficSim sim)
        {
            sim.TripEnded -= OnTripEnded;
            if (sim.StandAtEnd == (Func<TrafficAgent, ulong>)StandAt)
            {
                sim.StandAtEnd = null;
            }
        }

        // ---------------------------------------------------------------- saved games

        /// <summary>
        /// Writes the vehicles on the road and the goods still to arrive, the bays' bookings and
        /// the totals, in a fixed order. <paramref name="current"/> is the traffic being saved.
        /// </summary>
        internal void WriteState(System.IO.BinaryWriter w, TrafficSim current)
        {
            // 0 not following any traffic, 1 following the saved one, 2 one road edit behind it, 3 further behind.
            byte binding = m_Stale
                ? (byte)(current != null && m_FollowTo == current ? 2 : 3)
                : m_Bound == null ? (byte)0 : m_Bound == current ? (byte)1 : (byte)(current != null && current.Predecessor == m_Bound ? 2 : 3);
            w.Write(binding);
            for (int i = 0; i < Stats.Vehicles.Length; i++) w.Write(Stats.Vehicles[i]);
            for (int i = 0; i < Stats.Handled.Length; i++) w.Write(Stats.Handled[i]);
            w.Write(Stats.DoubleParked);
            w.Write(Stats.AtLoadingZones);
            w.Write(Stats.NoLoadingZone);
            w.Write(Stats.BayWaitSeconds);
            w.Write(Stats.Delivered);
            w.Write(Stats.Estimated);
            w.Write(m_Sequence);

            var agents = new List<int>(m_InTransit.Keys);
            agents.Sort();
            w.Write(agents.Count);
            foreach (int agent in agents)
            {
                Vehicle v = m_InTransit[agent];
                new Core.Freight.FreightLorryRecord
                {
                    Agent = agent, Shipment = v.Shipment, Vehicle = v.Load.Vehicle, MassKg = v.Load.MassKg, Cargo = v.Cargo,
                    ToFirm = v.ToFirm, LinkId = v.LinkId, To = v.To, Good = v.Good, Terminal = v.Terminal, Stock = v.Stock, // since version 15 (#1363)
                }.Write(w);
            }

            var shipments = new List<long>(m_Remaining.Keys);
            shipments.Sort();
            w.Write(shipments.Count);
            foreach (long id in shipments)
            {
                w.Write(id);
                w.Write(m_Remaining[id]);
            }

            w.Write(m_Arrivals.Count);
            foreach ((ulong tick, long sequence, long id) a in m_Arrivals)
            {
                w.Write(a.tick);
                w.Write(a.sequence);
                w.Write(a.id);
            }

            WriteBays(w, m_Bays);
            bool zones = m_AdoptZones || (m_ZonesOf != null && m_ZonesOf == Parking?.Invoke());
            w.Write(zones);
            if (zones)
            {
                WriteBays(w, m_Zones);
            }

            // Since traffic.agents version 10 (issue #182): standing at the kerb and waiting for delivery windows.
            w.Write(Stats.KerbStands);
            w.Write(Stats.KerbStandSeconds);
            w.Write(Stats.WindowWaits);
            w.Write(Stats.WindowWaitSeconds);
        }

        static void WriteBays(System.IO.BinaryWriter w, Dictionary<long, BaySchedule> bays)
        {
            var keys = new List<long>(bays.Keys);
            keys.Sort();
            w.Write(keys.Count);
            foreach (long key in keys)
            {
                BaySchedule s = bays[key];
                w.Write(key);
                w.Write((int)s.Kind);
                w.Write(s.Bays);
                for (int i = 0; i < s.Bays; i++) w.Write(s.FreeAt(i));
            }
        }

        static void ReadBays(System.IO.BinaryReader r, Dictionary<long, BaySchedule> into)
        {
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                long key = r.ReadInt64();
                var kind = (BayKind)r.ReadInt32();
                int n = r.ReadInt32();
                var s = new BaySchedule(kind, n);
                for (int b = 0; b < n; b++) s.SetFreeAt(b, r.ReadUInt64());
                into[key] = s;
            }
        }

        /// <summary>
        /// Reads what <see cref="WriteState"/> wrote, onto the loaded traffic <paramref name="sim"/>
        /// (null when none was saved or could be put back). Vehicles the traffic no longer has
        /// deliver their goods now, as after a road edit.
        /// </summary>
        internal void ReadState(System.IO.BinaryReader r, TrafficSim sim, int version = TrafficSim.StateVersion)
        {
            if (m_Bound != null)
            {
                Detach(m_Bound);
            }

            m_Bound = null;
            m_Locator = null;
            m_InTransit.Clear();
            m_AtBays.Clear();
            m_Remaining.Clear();
            m_Arrivals.Clear();
            m_ByEstimate.Clear();
            ForgetSupply(); // its own section comes later (#1694)
            Air.Clear(); // its own section comes later, and an older save has none (#1421)
            m_Bays.Clear();
            m_Zones.Clear();
            m_ZonesOf = null;

            byte binding = r.ReadByte();
            for (int i = 0; i < Stats.Vehicles.Length; i++) Stats.Vehicles[i] = r.ReadInt32();
            for (int i = 0; i < Stats.Handled.Length; i++) Stats.Handled[i] = r.ReadInt32();
            Stats.DoubleParked = r.ReadInt32();
            Stats.AtLoadingZones = r.ReadInt32();
            Stats.NoLoadingZone = r.ReadInt32();
            Stats.BayWaitSeconds = r.ReadDouble();
            Stats.Delivered = r.ReadInt32();
            Stats.Estimated = r.ReadInt32();
            m_Sequence = r.ReadInt64();

            int vehicles = r.ReadInt32();
            for (int i = 0; i < vehicles; i++)
            {
                Core.Freight.FreightLorryRecord v = Core.Freight.FreightLorryRecord.Read(r, version);
                m_InTransit[v.Agent] = new Vehicle
                {
                    Shipment = v.Shipment,
                    Load = new DeliveryLoad { Vehicle = v.Vehicle, MassKg = v.MassKg },
                    Cargo = v.Cargo,
                    ToFirm = v.ToFirm,
                    LinkId = v.LinkId,
                    To = v.To,
                    Good = v.Good,
                    Terminal = v.Terminal,
                    Stock = v.Stock,
                };
            }

            int shipments = r.ReadInt32();
            for (int i = 0; i < shipments; i++)
            {
                long id = r.ReadInt64();
                m_Remaining[id] = r.ReadInt32();
            }

            int arrivals = r.ReadInt32();
            for (int i = 0; i < arrivals; i++)
            {
                m_Arrivals.Add((r.ReadUInt64(), r.ReadInt64(), r.ReadInt64()));
            }

            ReadBays(r, m_Bays);
            // Saves from before #2119 have a queue where a road leaves the map. Lorries that had their turn in it keep it: their trips
            // and arrivals are saved with its times.
            foreach (long site in new List<long>(m_Bays.Keys))
            {
                if (IsRoadLink(site)) m_Bays.Remove(site);
            }

            m_AdoptZones = r.ReadBoolean();
            if (m_AdoptZones)
            {
                ReadBays(r, m_Zones);
            }

            // Version 10 (issue #182): nobody stood at the kerb or waited for a window in older saves.
            Stats.KerbStands = version >= 10 ? r.ReadInt32() : 0;
            Stats.KerbStandSeconds = version >= 10 ? r.ReadDouble() : 0;
            Stats.WindowWaits = version >= 10 ? r.ReadInt32() : 0;
            Stats.WindowWaitSeconds = version >= 10 ? r.ReadDouble() : 0;

            if (binding == 1 && sim != null)
            {
                // Following the loaded traffic from its first step, as the saved carrier was.
                ulong now = m_Tick();
                var agents = new List<int>(m_InTransit.Keys);
                agents.Sort();
                foreach (int agent in agents)
                {
                    if (agent >= sim.Agents.Count || sim.Agents[agent].Finished)
                    {
                        m_Arrivals.Add((now, m_Sequence++, m_InTransit[agent].Shipment));
                        m_InTransit.Remove(agent);
                    }
                }

                m_Bound = sim;
                m_Locator = new LaneLocator(sim.Network);
                Attach(sim);
                m_Stale = false;
                m_FollowTo = null;
            }
            else if (binding != 0)
            {
                m_Stale = true;
                m_FollowTo = binding == 2 ? sim : null;
            }
            else
            {
                m_Stale = false;
                m_FollowTo = null;
            }
        }
    }

    /// <summary>
    /// Commute times for the economy and mode choice (issue #179), door to door:
    /// <see cref="DriveSeconds"/> walks to the nearest driving lane, drives the
    /// quickest route at the congestion commuters expect
    /// (<see cref="TrafficSim.CommuteCongestion"/>) and walks from the lane to the
    /// door; <see cref="CommuteSeconds"/> is the better of that and public transport
    /// with its waits and changes (<see cref="TransitSeconds"/>, from the route
    /// graph). Without a network, the drive is an estimate from the straight line.
    ///
    /// Drives are cached per pair of (lane, 25 m stretch of it) and routed from the
    /// stretches' middles, so a cached time depends only on where the ends are and
    /// on the saved state (the expected congestion, the water, snow and junction
    /// controls), never on which query came first: a loaded game gets the same
    /// times. The cache empties when any of those changes or grows too big; the
    /// commutes route at the traffic's daily copy of the expected congestion (issue #550), so the five-minute folds
    /// that move it no longer empty it: it lasts a day of the movement clock.
    /// Drives between roads not joined at all are answered without a search.
    /// </summary>
    public sealed class TrafficTravelTimes : ITravelTimes, ICommutesTo
    {
        const float WalkSpeed = 1.4f;
        const float AccessMetres = 1000f;

        /// <summary>Metres of lane a cached drive stands for (it starts and ends in their middle).</summary>
        public const float StretchMetres = 25f;

        /// <summary>Cached drives kept at most; past it the cache starts again.</summary>
        public const int MaxCached = 200_000;

        readonly Func<TrafficSim> m_Sim;
        readonly Dictionary<(int, int, int, int), float> m_Cache = new();
        TrafficSim m_Bound;
        LaneLocator m_Locator;
        Pathfinder m_Commute;
        (uint congestion, uint water, uint snow, uint control) m_Stamp;

        public TrafficTravelTimes(Func<TrafficSim> sim)
        {
            m_Sim = sim;
        }

        /// <summary>
        /// Door-to-door seconds by public transport (walks, waits at the morning
        /// peak's headways, rides and changes), or -1 when there is none; set by
        /// the public transport demand (TransitDemandSystem.CommuteTransitSeconds).
        /// </summary>
        public Func<MapPoint, MapPoint, int> TransitSeconds { get; set; }

        /// <summary>Drives routed so far (for tests and profiling).</summary>
        public int Searches { get; private set; }

        /// <summary>The better of driving and public transport, door to door; -1 when neither goes.</summary>
        public int CommuteSeconds(MapPoint from, MapPoint to) => Best(DriveSeconds(from, to), TransitSeconds?.Invoke(from, to) ?? -1);

        /// <summary>The quicker of two door-to-door times, either of which may be -1 (no way).</summary>
        public static int Best(int a, int b) => a < 0 ? b : b < 0 ? a : Math.Min(a, b);

        /// <summary>
        /// Door-to-door seconds by car at the congestion commuters expect: the walk
        /// to the nearest driving lane, the drive, the walk to the door; -1 when
        /// either end is more than 1 km from a road or there is no route.
        /// </summary>
        public int DriveSeconds(MapPoint from, MapPoint to)
        {
            TrafficSim sim = Bind();
            if (sim == null)
            {
                return (int)math.ceil(TrafficFreightCarrier.EstimateSeconds(from, to, TransportMode.Road));
            }

            float2 a = new(from.X, from.Z);
            float2 b = new(to.X, to.Z);
            if (!m_Locator.TryNearest(a, TravelMode.Car, AccessMetres, out int fromLane, out float fromAlong, out float fromAway)
                || !m_Locator.TryNearest(b, TravelMode.Car, AccessMetres, out int toLane, out float toAlong, out float toAway))
            {
                return -1;
            }

            TrafficNetwork network = Refresh(sim);
            float drive;
            if (fromLane == toLane)
            {
                // On the same lane the exact places decide between a few metres and a drive round the block.
                drive = Drive(fromLane, fromAlong, toLane, toAlong);
            }
            else if (!MayConnect(network, fromLane, toLane))
            {
                // Roads not joined to each other at all: no search (one would settle the whole of the start's roads, issue #441).
                drive = -1f;
            }
            else
            {
                int fromStretch = (int)(fromAlong / StretchMetres), toStretch = (int)(toAlong / StretchMetres);
                var key = (fromLane, fromStretch, toLane, toStretch);
                if (!m_Cache.TryGetValue(key, out drive))
                {
                    drive = Drive(fromLane, Middle(network, fromLane, fromStretch), toLane, Middle(network, toLane, toStretch));
                    m_Cache[key] = drive;
                }
            }

            return drive < 0f ? -1 : (int)math.ceil(drive + (fromAway + toAway) / WalkSpeed);
        }

        /// <summary>
        /// The way the drive <see cref="DriveSeconds"/> times goes, along its lanes and
        /// turns, for drawing it (the journey planner, #717); null when there is none.
        /// </summary>
        public List<float3> DrivePath(MapPoint from, MapPoint to)
        {
            TrafficSim sim = Bind();
            if (sim == null
                || !m_Locator.TryNearest(new float2(from.X, from.Z), TravelMode.Car, AccessMetres, out int fromLane, out float fromAlong, out _)
                || !m_Locator.TryNearest(new float2(to.X, to.Z), TravelMode.Car, AccessMetres, out int toLane, out float toAlong, out _))
            {
                return null;
            }

            TrafficNetwork network = Refresh(sim);
            if (fromLane != toLane && !MayConnect(network, fromLane, toLane))
            {
                return null;
            }

            Route route = m_Commute.Find(TravelMode.Car, AgentProfile.Car.MaxSpeed, fromLane, fromAlong, toLane, toAlong);
            if (route == null)
            {
                return null;
            }

            var points = new List<float3>();
            for (int s = 0; s < route.Steps.Count; s++)
            {
                Polyline path = network.PathOf(route.Steps[s].Traversable);
                float a = s == 0 ? math.clamp(route.StartOffset, 0f, path.Length) : 0f;
                float b = s == route.Steps.Count - 1 ? math.clamp(route.EndOffset, 0f, path.Length) : path.Length;
                points.Add(path.PointAt(a));
                float along = 0f;
                for (int k = 1; k < path.PointCount; k++)
                {
                    along += math.distance(path[k - 1], path[k]);
                    if (along > a && along < b) points.Add(path[k]);
                }

                points.Add(path.PointAt(b));
            }

            return points;
        }

        /// <summary>The sim now, with the locator and pathfinder bound to it (a loaded or rebuilt traffic is a new sim).</summary>
        TrafficSim Bind()
        {
            TrafficSim sim = m_Sim();
            if (sim != m_Bound)
            {
                m_Bound = sim;
                m_Locator = sim == null ? null : new LaneLocator(sim.Network);
                m_Commute = sim == null ? null : new Pathfinder(sim.Network) { Congestion = sim.CommuteCongestion };
                m_Cache.Clear();
            }

            return sim;
        }

        /// <summary>The day's expected congestion (issue #550) for the pathfinder; empties the cache when it or the network's state changed.</summary>
        TrafficNetwork Refresh(TrafficSim sim)
        {
            TrafficNetwork network = sim.Network;
            TakeSnapshot(sim.DailyCommuteCongestion);
            m_Commute.Congestion = m_Snapshot;
            var stamp = (m_SnapshotVersion, network.WaterRevision, network.SnowRevision, network.ControlRevision);
            if (stamp != m_Stamp || m_Cache.Count >= MaxCached)
            {
                m_Stamp = stamp;
                m_Cache.Clear();
            }

            return network;
        }

        /// <summary>Searches backwards from a place for many commutes at once (<see cref="CommuteSecondsTo"/>; for tests and profiling).</summary>
        public int ReachSearches { get; private set; }

        /// <summary>
        /// Many commutes to one place (issue #550, <see cref="ICommutesTo"/>): the
        /// drives from every home in one search backwards from the place's lane
        /// (<see cref="Pathfinder.ReachTo"/>, cut off at <paramref name="maxSeconds"/>),
        /// between the same 25 m stretches' middles as <see cref="DriveSeconds"/>, with
        /// the same walks at both ends; public transport as <see cref="CommuteSeconds"/>,
        /// one home at a time (cached by 200 m squares). The drives are the plain
        /// search's, so they may differ a little from <see cref="DriveSeconds"/>'s on a
        /// large network (whose long drives cross the route hierarchy's cells); they are
        /// not cached, so nothing depends on which question came first.
        /// </summary>
        public void CommuteSecondsTo(MapPoint to, IReadOnlyList<MapPoint> froms, int maxSeconds, int[] seconds)
        {
            TrafficSim sim = Bind();
            if (sim == null)
            {
                for (int i = 0; i < froms.Count; i++) seconds[i] = CommuteSeconds(froms[i], to);
                return;
            }

            LaneReach reach = null;
            int toLane = -1;
            float toAlong = 0f, toAway = 0f;
            bool located = m_Locator.TryNearest(new float2(to.X, to.Z), TravelMode.Car, AccessMetres, out toLane, out toAlong, out toAway);
            TrafficNetwork network = Refresh(sim);
            if (located)
            {
                ReachSearches++;
                reach = m_Commute.ReachTo(TravelMode.Car, AgentProfile.Car.MaxSpeed, toLane, Middle(network, toLane, (int)(toAlong / StretchMetres)), maxSeconds);
            }

            for (int i = 0; i < froms.Count; i++)
            {
                int drive = -1;
                if (reach != null && m_Locator.TryNearest(new float2(froms[i].X, froms[i].Z), TravelMode.Car, AccessMetres, out int fromLane, out float fromAlong, out float fromAway))
                {
                    if (fromLane == toLane)
                    {
                        drive = DriveSeconds(froms[i], to); // the exact places decide, as one by one
                    }
                    else if (MayConnect(network, fromLane, toLane))
                    {
                        float s = reach.SecondsFrom(fromLane, Middle(network, fromLane, (int)(fromAlong / StretchMetres)));
                        drive = float.IsPositiveInfinity(s) ? -1 : (int)math.ceil(s + (fromAway + toAway) / WalkSpeed);
                    }
                }

                seconds[i] = Best(drive, TransitSeconds?.Invoke(froms[i], to) ?? -1);
            }
        }

        float Drive(int fromLane, float fromAlong, int toLane, float toAlong)
        {
            Searches++;
            Route route = m_Commute.Find(TravelMode.Car, AgentProfile.Car.MaxSpeed, fromLane, fromAlong, toLane, toAlong);
            return route?.Seconds ?? -1f;
        }

        static float Middle(TrafficNetwork network, int lane, int stretch) =>
            math.min(network.Lanes[lane].Length, (stretch + 0.5f) * StretchMetres);

        // ---- The day's expected congestion (issue #550) ----

        /// <summary>
        /// The congestion commutes are routed at: the traffic's daily copy of the
        /// expected congestion (<see cref="TrafficSim.DailyCommuteCongestion"/>, taken
        /// once a day of the movement clock and saved), so the cached drives last a
        /// day; before the first copy, the expected congestion itself. The expected
        /// congestion moves at every fold, every five minutes; rounding it to steps
        /// was tried first and still changed some lane's step at about 200 of a
        /// day's 288 folds in a large city (CoreBenchmarks.ExpectedCongestionInStepsOverDaysOfTraffic).
        /// </summary>
        LaneCongestion m_Snapshot;
        uint m_SnapshotOf;
        uint m_SnapshotVersion;

        /// <summary>Times the congestion commutes route at changed (for tests and profiling).</summary>
        public uint SnapshotVersion => m_SnapshotVersion;

        void TakeSnapshot(LaneCongestion daily)
        {
            if (daily == m_Snapshot && daily.Revision == m_SnapshotOf)
            {
                return;
            }

            m_Snapshot = daily;
            m_SnapshotOf = daily.Revision;
            m_SnapshotVersion++;
        }

        // ---- Roads joined to each other (issue #441) ----

        /// <summary>
        /// Each lane's group of lanes joined by turns, lane changes or a road in
        /// common: a drive between two groups has no route, so it is not
        /// searched. Generous on purpose (a road's lanes are one group whatever
        /// its markings, closed or flooded lanes still join), so two lanes in one
        /// group may still have no route; then the search finds that out.
        /// Worked out again when the network gains lanes or turns or a junction
        /// control changes.
        /// </summary>
        int[] m_Group;
        TrafficNetwork m_GroupNetwork;
        (int lanes, int turns, uint control) m_GroupOf;

        /// <summary>Drives answered without a search because their ends are not joined (for tests and profiling).</summary>
        public int Unjoined { get; private set; }

        bool MayConnect(TrafficNetwork network, int fromLane, int toLane)
        {
            var of = (network.Lanes.Count, network.Turns.Count, network.ControlRevision);
            if (m_Group == null || network != m_GroupNetwork || of != m_GroupOf)
            {
                m_GroupNetwork = network;
                m_GroupOf = of;
                m_Group = Groups(network);
            }

            if ((uint)fromLane >= (uint)m_Group.Length || (uint)toLane >= (uint)m_Group.Length || m_Group[fromLane] == m_Group[toLane])
            {
                return true;
            }

            Unjoined++;
            return false;
        }

        static int[] Groups(TrafficNetwork network)
        {
            int n = network.Lanes.Count;
            var parent = new int[n];
            for (int i = 0; i < n; i++)
            {
                parent[i] = i;
            }

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }

                return x;
            }

            void Join(int a, int b)
            {
                if ((uint)a >= (uint)n || (uint)b >= (uint)n)
                {
                    return;
                }

                a = Find(a);
                b = Find(b);
                if (a != b)
                {
                    parent[math.max(a, b)] = math.min(a, b);
                }
            }

            var firstOfRoad = new Dictionary<long, int>();
            for (int i = 0; i < n; i++)
            {
                var lane = network.Lanes[i];
                Join(i, lane.LeftLane);
                Join(i, lane.RightLane);
                Join(i, lane.PocketOf);
                if (lane.RoadId >= 0)
                {
                    if (firstOfRoad.TryGetValue(lane.RoadId, out int first)) Join(i, first);
                    else firstOfRoad[lane.RoadId] = i;
                }
            }

            foreach (var turn in network.Turns)
            {
                Join(turn.FromLane, turn.ToLane);
            }

            var group = new int[n];
            for (int i = 0; i < n; i++)
            {
                group[i] = Find(i);
            }

            return group;
        }
    }

    /// <summary>A road leaving the map as the economy sees it, with the road it is (for the map).</summary>
    public struct RoadLinkInfo
    {
        /// <summary>The economy's link id (<see cref="ExternalLinkView.Id"/>).</summary>
        public int Id;
        public MapPoint Position;
        public OpenSquare.Core.Roads.Lanes.RoadClass Class;

        /// <summary>Driving lanes coming into the map and leaving it.</summary>
        public int LanesIn;
        public int LanesOut;

        public long CapacityKgPerDay;
        public int CommutersPerDay;
    }

    /// <summary>A railway leaving the map as the economy sees it (#211), with the railway it is (for the map).</summary>
    public struct RailLinkInfo
    {
        /// <summary>The economy's link id (<see cref="ExternalLinkView.Id"/>): <see cref="RoadExternalConnections.RailIdBase"/> and up.</summary>
        public int Id;
        public MapPoint Position;
        public OpenSquare.Core.Rail.RailKind Kind;
        public int Tracks;

        /// <summary>Passenger lines that leave the map by it (<see cref="OpenSquare.Core.Transit.OutsideLinks"/>).</summary>
        public int Lines;

        /// <summary>Below 0: it carries no freight (high-speed track).</summary>
        public long CapacityKgPerDay;
        public int CommutersPerDay;
    }

    /// <summary>
    /// Where roads leave the map, for the economy's external trade: every road
    /// node within <see cref="EdgeMetres"/> of the map edge with a road that has
    /// driving lanes is a link to the outside world (region 0). What it carries
    /// comes from that road's class and lanes (<see cref="RoadLinkCapacity"/>):
    /// freight a day both ways over all its driving lanes, in-commuters over the
    /// lanes coming in. Where several roads meet at the node, the one that
    /// carries most counts. Tram-only track is no link. Railway track is a
    /// rail link (#211, <see cref="RailLinkCapacity"/>): commuter, main-line
    /// and high-speed railways, freight by their tracks, in-commuters by the
    /// passenger lines that leave the map there; their ids start at
    /// <see cref="RailIdBase"/>, so road links keep theirs. Ports' sea lanes
    /// and airports' air routes follow (#223, SeaAirConnections.cs).
    /// </summary>
    public sealed partial class RoadExternalConnections : IExternalConnections
    {
        public const float EdgeMetres = 40f;

        /// <summary>The first rail link's id; road links are numbered from 0.</summary>
        public const int RailIdBase = 1 << 20;

        readonly Unity.Entities.World m_World;
        readonly List<RoadLinkInfo> m_Links = new();
        readonly List<RailLinkInfo> m_RailLinks = new();

        /// <summary>The links as the economy last read them, in id order (for the map).</summary>
        public IReadOnlyList<RoadLinkInfo> Links => m_Links;

        /// <summary>The railways leaving the map as the economy last read them, in id order (#211).</summary>
        public IReadOnlyList<RailLinkInfo> RailLinks => m_RailLinks;

        public RoadExternalConnections(Unity.Entities.World world)
        {
            m_World = world;
        }

        public int Version
        {
            get
            {
                if (m_World == null || !m_World.IsCreated)
                {
                    return 0;
                }

                using var query = m_World.EntityManager.CreateEntityQuery(typeof(OpenSquare.Core.Roads.RoadNetwork));
                int map = OpenSquare.Core.Terrain.MapSession.Current == null ? 0 : OpenSquare.Core.Terrain.MapSession.Current.GetHashCode();
                int version = query.TryGetSingleton(out OpenSquare.Core.Roads.RoadNetwork network) ? (int)network.Version * 31 + map : map;

                // The lines (rail links carry the in-commuters of the trains that leave the map by them, #211).
                using var lines = m_World.EntityManager.CreateEntityQuery(typeof(OpenSquare.Simulation.Transport.TransportNetworks));
                version = lines.TryGetSingleton(out OpenSquare.Simulation.Transport.TransportNetworks transport) ? version * 31 + (int)transport.Version : version;

                // The ports and airports (#223).
                return Sites == null ? version : version * 31 + SitesVersion + 1;
            }
        }

        public void GetLinks(List<ExternalLinkView> into)
        {
            if (m_World == null || !m_World.IsCreated)
            {
                return;
            }

            float2 min;
            float2 max;
            var map = OpenSquare.Core.Terrain.MapSession.Current;
            if (map != null)
            {
                min = map.Definition.Min;
                max = map.Definition.Max;
            }
            else
            {
                min = new float2(-SimConstants.MapHalfSize);
                max = new float2(SimConstants.MapHalfSize);
            }

            Unity.Entities.EntityManager em = m_World.EntityManager;
            using var query = em.CreateEntityQuery(typeof(OpenSquare.Core.Roads.RoadNode));
            using var entities = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            using var nodes = query.ToComponentDataArray<OpenSquare.Core.Roads.RoadNode>(Unity.Collections.Allocator.Temp);
            var found = new List<RoadLinkInfo>();
            var rails = new List<RailLinkInfo>();
            for (int i = 0; i < nodes.Length; i++)
            {
                float2 p = nodes[i].Position.xz;
                float edge = math.cmin(new float4(p - min, max - p));
                if (edge > EdgeMetres)
                {
                    continue;
                }

                var at = new MapPoint((int)math.round(p.x), (int)math.round(p.y));
                if (TryRoadAt(em, entities[i], out RoadLinkInfo link))
                {
                    link.Position = at;
                    found.Add(link);
                }

                if (TryRailAt(em, entities[i], out RailLinkInfo rail))
                {
                    rail.Position = at;
                    rails.Add(rail);
                }
            }

            // Entity order isn't stable across edits; position order is (then the road, for two nodes on one point).
            found.Sort((a, b) =>
                a.Position.X != b.Position.X ? a.Position.X.CompareTo(b.Position.X)
                : a.Position.Z != b.Position.Z ? a.Position.Z.CompareTo(b.Position.Z)
                : a.Class != b.Class ? a.Class.CompareTo(b.Class)
                : a.LanesIn != b.LanesIn ? a.LanesIn.CompareTo(b.LanesIn)
                : a.LanesOut.CompareTo(b.LanesOut));
            m_Links.Clear();
            for (int i = 0; i < found.Count; i++)
            {
                RoadLinkInfo link = found[i];
                var view = new ExternalLinkView { Id = i, Mode = TransportMode.Road, Position = link.Position, RegionId = 0 };
                RoadLinkCapacity.Apply(ref view, link.Class, link.LanesIn, link.LanesOut);
                link.Id = i;
                link.CapacityKgPerDay = view.CapacityKgPerDay;
                link.CommutersPerDay = view.CommutersPerDay;
                m_Links.Add(link);
                into.Add(view);
            }

            AddRailLinks(em, rails, into);
            AddSeaAirLinks(min, max, into);
        }

        /// <summary>
        /// The railways leaving the map, in position order, as rail links: freight by
        /// their kind and tracks, in-commuters by the passenger lines that leave the map
        /// there (each line counts at the railway end it snaps to, <see cref="OpenSquare.Simulation.Transport.TransportEditor.OutsidePoint"/>).
        /// </summary>
        void AddRailLinks(Unity.Entities.EntityManager em, List<RailLinkInfo> rails, List<ExternalLinkView> into)
        {
            rails.Sort((a, b) =>
                a.Position.X != b.Position.X ? a.Position.X.CompareTo(b.Position.X)
                : a.Position.Z != b.Position.Z ? a.Position.Z.CompareTo(b.Position.Z)
                : a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind)
                : a.Tracks.CompareTo(b.Tracks));
            m_RailLinks.Clear();
            if (rails.Count == 0)
            {
                return;
            }

            // The passenger lines out of the map by railway, at the end each leaves by.
            var lineEnds = new List<(float2 at, OpenSquare.Core.Transit.Timetable timetable, int places)>();
            foreach ((Unity.Entities.Entity e, OpenSquare.Simulation.Transport.BusLine line) in OpenSquare.Simulation.Transport.TransportEditor.Lines(em))
            {
                if (!line.LeavesMap || !OpenSquare.Core.Transit.OutsideLinks.ByRail(line.Mode))
                {
                    continue;
                }

                float2? at = OpenSquare.Simulation.Transport.TransportEditor.OutsidePoint(em, line);
                OpenSquare.Core.Transit.TransitVehicleType type = OpenSquare.Core.Transit.TransitVehicleCatalog.Type(line.VehicleTypeId);
                if (at.HasValue && type != null)
                {
                    int places = type.Capacity;
                    if (line.IsThrough)
                    {
                        // Half its passengers go through, and nobody in town uses one that does not call here (#1414).
                        if (em.GetBuffer<OpenSquare.Simulation.Transport.BusLineStop>(e, true).Length == 0) continue;
                        places /= 2;
                        if (OpenSquare.Simulation.Transport.TransportEditor.NearPoint(em, line) is float2 near)
                        {
                            lineEnds.Add((near, OpenSquare.Simulation.Transport.TransportEditor.TimetableOf(em, e, line), places));
                        }
                    }

                    lineEnds.Add((at.Value, OpenSquare.Simulation.Transport.TransportEditor.TimetableOf(em, e, line), places));
                }
            }

            for (int i = 0; i < rails.Count; i++)
            {
                RailLinkInfo rail = rails[i];
                var lines = new List<(OpenSquare.Core.Transit.Timetable timetable, int places)>();
                foreach ((float2 at, OpenSquare.Core.Transit.Timetable timetable, int places) in lineEnds)
                {
                    if (math.abs(at.x - rail.Position.X) <= 1f && math.abs(at.y - rail.Position.Z) <= 1f)
                    {
                        lines.Add((timetable, places));
                    }
                }

                var view = new ExternalLinkView { Id = RailIdBase + i, Mode = TransportMode.Rail, Position = rail.Position, RegionId = 0 };
                RailLinkCapacity.Apply(ref view, rail.Kind, rail.Tracks, lines);
                rail.Id = view.Id;
                rail.Lines = lines.Count;
                rail.CapacityKgPerDay = view.CapacityKgPerDay;
                rail.CommutersPerDay = view.CommutersPerDay;
                m_RailLinks.Add(rail);

                // A railway that carries neither freight nor passengers to or from outside is no link for the economy.
                if (view.CapacityKgPerDay > 0 || view.CommutersPerDay >= 0)
                {
                    into.Add(view);
                }
            }
        }

        /// <summary>
        /// The railway at a node that carries most freight (then has most tracks): its kind
        /// and tracks. False when no commuter, main-line or high-speed railway meets the node.
        /// </summary>
        static bool TryRailAt(Unity.Entities.EntityManager em, Unity.Entities.Entity node, out RailLinkInfo link)
        {
            link = default;
            if (!em.HasBuffer<OpenSquare.Core.Roads.NodeSegment>(node))
            {
                return false;
            }

            using var segments = em.GetBuffer<OpenSquare.Core.Roads.NodeSegment>(node, isReadOnly: true).ToNativeArray(Unity.Collections.Allocator.Temp);
            bool any = false;
            long bestKg = -1;
            foreach (OpenSquare.Core.Roads.NodeSegment s in segments)
            {
                if (!em.HasComponent<OpenSquare.Core.Roads.RoadSegment>(s.Segment))
                {
                    continue;
                }

                OpenSquare.Core.Roads.Lanes.CrossSection section = OpenSquare.Core.Roads.SegmentCrossSection.Read(em, s.Segment);
                if (section.Network != OpenSquare.Core.Roads.Lanes.TrackNetwork.Rail)
                {
                    continue;
                }

                // A railway of no known preset counts as a main line.
                OpenSquare.Core.Rail.RailKind kind = OpenSquare.Core.Roads.Lanes.RailSections.RailOf(section)?.Kind ?? OpenSquare.Core.Rail.RailKind.Heavy;
                if (!RailLinkCapacity.IsLink(kind))
                {
                    continue;
                }

                int tracks = 0;
                foreach (OpenSquare.Core.Roads.Lanes.LaneSpec lane in section.Lanes)
                {
                    if (lane.Type == OpenSquare.Core.Roads.Lanes.LaneType.Rail) tracks++;
                }

                long kg = RailLinkCapacity.FreightKgPerDay(kind, tracks);
                if (!any || kg > bestKg || (kg == bestKg && tracks > link.Tracks))
                {
                    any = true;
                    bestKg = kg;
                    link = new RailLinkInfo { Kind = kind, Tracks = tracks };
                }
            }

            return any;
        }

        /// <summary>
        /// The road at a node that carries most freight (then most commuters): its class and
        /// its driving lanes coming in from the node and going out to it. False when no road
        /// with driving lanes meets the node (only railway or tram track, or footways).
        /// </summary>
        static bool TryRoadAt(Unity.Entities.EntityManager em, Unity.Entities.Entity node, out RoadLinkInfo link)
        {
            link = default;
            if (!em.HasBuffer<OpenSquare.Core.Roads.NodeSegment>(node))
            {
                return false;
            }

            using var segments = em.GetBuffer<OpenSquare.Core.Roads.NodeSegment>(node, isReadOnly: true).ToNativeArray(Unity.Collections.Allocator.Temp);
            bool any = false;
            long bestKg = 0;
            int bestCommuters = int.MinValue;
            foreach (OpenSquare.Core.Roads.NodeSegment s in segments)
            {
                if (!em.HasComponent<OpenSquare.Core.Roads.RoadSegment>(s.Segment))
                {
                    continue;
                }

                OpenSquare.Core.Roads.RoadSegment segment = em.GetComponentData<OpenSquare.Core.Roads.RoadSegment>(s.Segment);
                OpenSquare.Core.Roads.Lanes.CrossSection section = OpenSquare.Core.Roads.SegmentCrossSection.Read(em, s.Segment);
                if (section.Network != OpenSquare.Core.Roads.Lanes.TrackNetwork.Road)
                {
                    continue;
                }

                int forward = section.Count(OpenSquare.Core.Roads.Lanes.LaneType.Driving, OpenSquare.Core.Roads.Lanes.LaneDirection.Forward);
                int backward = section.Count(OpenSquare.Core.Roads.Lanes.LaneType.Driving, OpenSquare.Core.Roads.Lanes.LaneDirection.Backward);

                // Forward lanes run from the segment's Start to its End: away from the edge when it starts here.
                bool startsHere = segment.Start == node;
                int lanesIn = startsHere ? forward : backward;
                int lanesOut = startsHere ? backward : forward;
                long kg = RoadLinkCapacity.FreightKgPerDay(section.Class, lanesIn + lanesOut);
                if (kg <= 0)
                {
                    continue;
                }

                int commuters = RoadLinkCapacity.CommutersPerDay(section.Class, lanesIn);
                if (!any || kg > bestKg || (kg == bestKg && commuters > bestCommuters))
                {
                    any = true;
                    bestKg = kg;
                    bestCommuters = commuters;
                    link = new RoadLinkInfo { Class = section.Class, LanesIn = lanesIn, LanesOut = lanesOut };
                }
            }

            return any;
        }
    }
}
