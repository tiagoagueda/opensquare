using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Shipping;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Cargo ships (issue #216; docs/TRANSIT.md, "Cargo ships"). The economy's
    /// sea shipments go by container feeder ship between the map's sea link and
    /// a cargo port in town, as rail shipments go by freight train: each sea
    /// link gets a sea freight service (<see cref="SeaService"/>) to the nearest
    /// cargo port deep enough for the ship (<see cref="DraughtMetres"/>), run by
    /// a few ships (<see cref="ShipsFor"/>) of the container-feeder model
    /// (core.europe-vehicles). Ships sail in from the far port beyond the map,
    /// queue at anchor for a free berth, are worked there by the port's cranes
    /// in a time set by the containers moved (<see cref="BerthSeconds"/>), and
    /// sail out again. The goods themselves are kept in the same book as the
    /// freight trains' (<see cref="RailFreightBook"/>, one for the ships):
    /// handed in at the sea link (imports) or at the port's gate (exports, by
    /// lorry from the seller), loaded first come first served up to
    /// <see cref="ShipKg"/>, split when a ship is full, released when their
    /// service goes. Whole-number bookkeeping in fixed orders, so runs replay the same.
    /// </summary>
    public static class SeaFreight
    {
        /// <summary>The ship's model.</summary>
        public const string AssetId = TransitVehicleCatalog.VehiclesPack + "/container-feeder";

        /// <summary>What a ship carries (the model's cargo_t), and the containers that makes: 1 000 TEU of 12 t on average.</summary>
        public const long ShipKg = 12_000_000;
        public const long KgPerTeu = 12_000;

        /// <summary>The ship's length (the model's depth_m), metres.</summary>
        public const float LengthMetres = 140f;

        /// <summary>
        /// A loaded feeder's draught, and the water it needs under its keel, metres:
        /// a port shallower than the two together cannot take it (<see cref="CargoPort.Takes"/>).
        /// Boats on the shipping lanes (#214) check the same draught, and their height, on their way.
        /// </summary>
        public const float DraughtMetres = 8.5f;
        public const float UnderKeelMetres = 1f;

        /// <summary>Service speed, metres an hour (14 knots, below the model's 33 km/h top speed).</summary>
        public const int SpeedMetresPerHour = 26_000;

        /// <summary>The far port beyond the map, km: ships sail out to it and back, and lie there <see cref="FarPortHours"/>.</summary>
        public const int OutsideKm = 300;
        public const int FarPortHours = 12;

        /// <summary>The voyage inside the map when the sea link is at the port itself (it says nothing of where the lane leaves the map), metres.</summary>
        public const int InMapMetres = 5_000;

        /// <summary>A sea link this near a port is at it, metres.</summary>
        public const int AtPortMetres = 100;

        /// <summary>A straight line over water is this much shorter than the way ships go, thousandths.</summary>
        public const int DetourMilli = 1300;

        /// <summary>Minutes to come alongside (pilot, tugs, mooring) and, again, to leave.</summary>
        public const int MooringMinutes = 30;

        /// <summary>Where a port does not say: seconds a crane takes per container (40 moves an hour), cranes at each berth, lorry gates.</summary>
        public const int SecondsPerMove = 90;
        public const int CranesPerBerth = 2;
        public const int LorryGates = 6;

        /// <summary>Ships a service runs for each of its port's cargo berths, and at most.</summary>
        public const int ShipsPerBerth = 2;
        public const int MaxShips = 8;

        /// <summary>Sea services' line numbers start here, above the freight trains' (<see cref="RailFreight.LineNumberBase"/>).</summary>
        public const int LineNumberBase = 1 << 25;

        /// <summary>Whether a line number is a sea service's: planes' begin at twice the base (#1421).</summary>
        public static bool IsSeaLine(int number) => number >= LineNumberBase && number < 1 << 26;

        /// <summary>The service's line number for a sea link: stable over saves and edits elsewhere.</summary>
        public static int LineNumberFor(int linkId) => LineNumberBase + (int)((uint)linkId % (1u << 23));

        /// <summary>The book's key for a service's sea link (the stop the ships take goods on and off at, off the port).</summary>
        public static long LinkKeyFor(int line) => -(1L << 41) - line;

        /// <summary>Containers a load fills.</summary>
        public static int MovesFor(long kg) => kg <= 0 ? 0 : (int)Math.Min(int.MaxValue, (kg + KgPerTeu - 1) / KgPerTeu);

        /// <summary>Seconds the cranes at a berth take to lift <paramref name="kg"/> off or on; nothing to handle takes none.</summary>
        public static int HandlingSeconds(long kg, int cranes, int secondsPerMove)
        {
            int moves = MovesFor(kg);
            if (moves == 0) return 0;
            int c = Math.Max(1, cranes);
            long rounds = (moves + c - 1) / c;
            return (int)Math.Min(int.MaxValue, rounds * Math.Max(1, secondsPerMove));
        }

        /// <summary>Seconds a ship lies at the berth of <paramref name="port"/>: coming alongside, unloading, loading, leaving.</summary>
        public static int BerthSeconds(long offKg, long onKg, CargoPort port) =>
            2 * MooringMinutes * 60 + HandlingSeconds(offKg, port.CranesPerBerth, port.SecondsPerMove) + HandlingSeconds(onKg, port.CranesPerBerth, port.SecondsPerMove);

        /// <summary>Seconds to sail <paramref name="metres"/> at service speed (at least a minute).</summary>
        public static int VoyageSeconds(long metres) =>
            (int)Math.Max(60, Math.Min(int.MaxValue, (Math.Max(0, metres) * 3600 + SpeedMetresPerHour - 1) / SpeedMetresPerHour));

        /// <summary>Seconds from leaving the map to coming back: out to the far port, lying there, and in again.</summary>
        public static int AwaySeconds => VoyageSeconds(2L * OutsideKm * 1000) + FarPortHours * 3600;

        /// <summary>
        /// Seconds of a ship's round where an hour of play is <paramref name="pace"/> days of the calendar (#1694). Nobody sees a
        /// ship beyond the map, so its time there goes by the calendar: the round is as many calendar days as at a day an hour, and
        /// what the voyage of <paramref name="voyageSeconds"/> in the map, which is sailed as it is seen, takes more of them comes
        /// off the time beyond it. Of that at least <see cref="LeastAwaySeconds"/> is left, and some time for boats in the way.
        /// </summary>
        public static int RoundSecondsAt(int voyageSeconds, int pace)
        {
            pace = Math.Max(1, pace);
            return (int)((RoundByCalendar(voyageSeconds, pace) + pace - 1) / pace);
        }

        // The round's seconds times the pace.
        static long RoundByCalendar(int voyageSeconds, int pace)
        {
            long sailing = 2L * voyageSeconds, usual = AwaySeconds + sailing + 2 * MooringMinutes * 60;
            return pace <= 1 ? usual : Math.Max(usual, LeastAwaySeconds(1) + (sailing + sailing / 8) * pace + 2 * MooringMinutes * 60);
        }

        /// <summary>The least seconds a ship is beyond the map at a pace: <see cref="AwaySeconds"/> by the calendar itself, in which a day an hour has 24.</summary>
        public static int LeastAwaySeconds(int pace) => (AwaySeconds + 24 * Math.Max(1, pace) - 1) / (24 * Math.Max(1, pace));

        /// <summary>
        /// Shiploads a ship carries where an hour of play is <paramref name="pace"/> days (#1694): as many as a ship would bring at a
        /// day an hour in the days its round takes, rounded up so that none are left over. 1 but where the voyage in the map is long.
        /// </summary>
        public static int ShiploadsAt(int voyageSeconds, int pace)
        {
            long usual = RoundByCalendar(voyageSeconds, 1);
            // An eighth more days are no second ship.
            return (int)Math.Max(1, Math.Min(1_000, (RoundByCalendar(voyageSeconds, Math.Max(1, pace)) + usual * 7 / 8 - 1) / usual));
        }

        /// <summary>
        /// Real calls that one call of a ship stands for where an hour of play is <paramref name="pace"/> days (#1694), to the
        /// nearest: <see cref="CallsAtADayAnHour"/>, times the days its round takes over those it takes at a day an hour. So a
        /// calendar month has as many at every pace.
        /// </summary>
        public static int CallsAt(int voyageSeconds, int pace)
        {
            long usual = RoundByCalendar(voyageSeconds, 1);
            return (int)Math.Min(int.MaxValue, (CallsAtADayAnHour * RoundByCalendar(voyageSeconds, Math.Max(1, pace)) + usual / 2) / usual);
        }

        /// <summary>Real calls that one stands for at a day an hour (#1782): the ships keep to the movement clock there, which has an hour while the calendar has a day.</summary>
        public const int CallsAtADayAnHour = 24;

        /// <summary>Metres ships sail between two places over water: the straight line with <see cref="DetourMilli"/>, at least <see cref="AtPortMetres"/>.</summary>
        public static long LaneMetres(MapPoint from, MapPoint to) => Math.Max(AtPortMetres, from.DistanceTo(to) * DetourMilli / 1000);

        /// <summary>Ships a service to a port with <paramref name="berths"/> cargo berths runs.</summary>
        public static int ShipsFor(int berths) => Math.Max(1, Math.Min(MaxShips, Math.Max(1, berths) * ShipsPerBerth));

        /// <summary>
        /// The sea services for these sea links and cargo ports: each sea link
        /// (by id; those that carry no freight, below 0 capacity, and tanker jetties alone are passed over)
        /// to the nearest port that takes the ship (by whole metres, then key).
        /// The voyage inside the map is <paramref name="inMapMetres"/> for the
        /// link and its port when that gives more than 0 (where the sea lane
        /// leaves the map, #223, or the shipping lanes' length, #214), else the
        /// straight line from the link to the quay with <see cref="DetourMilli"/>,
        /// or <see cref="InMapMetres"/> when the link is at the port. Links of
        /// other modes are ignored.
        /// </summary>
        public static List<SeaService> Services(IReadOnlyList<CargoPort> ports, IReadOnlyList<ExternalLinkView> links, Func<ExternalLinkView, CargoPort, long> inMapMetres = null)
        {
            var services = new List<SeaService>();
            if (ports == null || links == null || ports.Count == 0) return services;

            var usable = new List<(long key, MapPoint at)>();
            var index = new List<int>();
            for (int i = 0; i < ports.Count; i++)
            {
                if (ports[i].Berths <= 0 || !ports[i].Takes(DraughtMetres)) continue;
                usable.Add((ports[i].Key, ports[i].Quay));
                index.Add(i);
            }

            if (usable.Count == 0) return services;

            var sorted = new List<ExternalLinkView>();
            foreach (ExternalLinkView l in links)
            {
                if (l.Mode == TransportMode.Sea && l.CapacityKgPerDay >= 0 && !Transport.SeaCargo.TankersOnly(l.PortHandles)) sorted.Add(l);
            }

            sorted.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (ExternalLinkView l in sorted)
            {
                List<int> order = RailFreight.NearestFirst(usable, l.Position);
                CargoPort port = ports[index[order[0]]];
                long straight = l.Position.DistanceTo(port.Quay);
                long given = inMapMetres?.Invoke(l, port) ?? 0;
                long metres = given > 0 ? given : straight <= AtPortMetres ? InMapMetres : LaneMetres(l.Position, port.Quay);
                services.Add(new SeaService
                {
                    Line = LineNumberFor(l.Id),
                    LinkId = l.Id,
                    Link = l.Position,
                    Port = port,
                    Ships = ShipsFor(port.Berths),
                    VoyageSeconds = VoyageSeconds(metres),
                });
            }

            services.Sort((a, b) => a.Line.CompareTo(b.Line));
            return services;
        }
    }

    /// <summary>
    /// A cargo port as the ships know it (issue #216): its quay, where ships
    /// berth; its gate, where lorries load and unload; its cargo berths and
    /// how each is worked; and the depth alongside. Ports (#213) report theirs;
    /// <see cref="Of(PortSite)"/> makes one from what the sea links know.
    /// </summary>
    public struct CargoPort
    {
        /// <summary>Its key in the freight book (from its quay, <see cref="KeyOf"/>), never below 0.</summary>
        public long Key;

        public MapPoint Quay;
        public MapPoint Gate;

        /// <summary>Ships worked at once.</summary>
        public int Berths;

        /// <summary>Ship-to-shore cranes at each berth, and the seconds each takes per container.</summary>
        public int CranesPerBerth;
        public int SecondsPerMove;

        /// <summary>Water depth alongside at low tide, metres; 0 when not surveyed (taken as deep enough).</summary>
        public float DepthMetres;

        /// <summary>Lorries loaded or unloaded at once at its gate.</summary>
        public int LorryGates;

        /// <summary>It works containers and neither general nor bulk goods, so only goods that go in containers use it (#1363, <see cref="GoodDef.Containerised"/>).</summary>
        public bool ContainersOnly;

        /// <summary>Whether a ship of <paramref name="draughtMetres"/> can come alongside.</summary>
        public bool Takes(float draughtMetres) => DepthMetres <= 0f || DepthMetres >= draughtMetres + SeaFreight.UnderKeelMetres;

        /// <summary>The key of a port with its quay there.</summary>
        public static long KeyOf(MapPoint quay) => ((long)(quay.X + (1 << 30)) << 31) | (uint)(quay.Z + (1 << 30));

        /// <summary>A port with its quay and gate at <paramref name="at"/> and <paramref name="berths"/> cargo berths, worked as ports are where they do not say.</summary>
        public static CargoPort At(MapPoint at, int berths) => new CargoPort
        {
            Key = KeyOf(at),
            Quay = at,
            Gate = at,
            Berths = berths,
            CranesPerBerth = SeaFreight.CranesPerBerth,
            SecondsPerMove = SeaFreight.SecondsPerMove,
            LorryGates = SeaFreight.LorryGates,
        };

        /// <summary>A port as the external connections report it (#223).</summary>
        public static CargoPort Of(PortSite site) => At(site.Position, site.CargoBerths);

        /// <summary>
        /// The ports behind the sea links when no port says more (#223: a sea
        /// link stands at its port's quay, its freight a day by cargo berths,
        /// <see cref="SeaLinkCapacity.KgPerCargoBerthPerDay"/>): one at each sea
        /// link that carries freight, by link id, but for jetties that take tankers only.
        /// </summary>
        public static List<CargoPort> FromLinks(IReadOnlyList<ExternalLinkView> links)
        {
            var ports = new List<CargoPort>();
            if (links == null) return ports;
            var sorted = new List<ExternalLinkView>();
            foreach (ExternalLinkView l in links)
            {
                if (l.Mode == TransportMode.Sea && l.CapacityKgPerDay >= 0 && !Transport.SeaCargo.TankersOnly(l.PortHandles)) sorted.Add(l);
            }

            sorted.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (ExternalLinkView l in sorted)
            {
                int berths = l.CapacityKgPerDay == 0 ? 1 : (int)Math.Max(1, Math.Min(64, l.CapacityKgPerDay / SeaLinkCapacity.KgPerCargoBerthPerDay));
                ports.Add(At(l.Position, berths));
            }

            return ports;
        }
    }

    /// <summary>A sea freight service: the ships between one sea link and its cargo port.</summary>
    public struct SeaService
    {
        public int Line;

        /// <summary>The economy's sea link, and where it is.</summary>
        public int LinkId;
        public MapPoint Link;

        public CargoPort Port;

        /// <summary>Its ships (ship indices are below this).</summary>
        public int Ships;

        /// <summary>Seconds from the sea link to the port's berths, and back.</summary>
        public int VoyageSeconds;

        /// <summary>
        /// Seconds its ships' boats need for that voyage at the speed limits on their way (#1694,
        /// <see cref="SeaFreightBoats.SailSeconds"/>), or 0 till one has sailed it. The fleet learns it, so it does not make a
        /// service another one (<see cref="SameAs"/>).
        /// </summary>
        public int SailedSeconds;

        /// <summary>Seconds to reckon the voyage in the map at: on a river or a canal it takes longer than at service speed.</summary>
        public int ReckonedSeconds => Math.Max(VoyageSeconds, SailedSeconds);

        /// <summary>The service as the freight book knows it: the port is its yard, the sea link its end.</summary>
        public FreightRoute Route => new FreightRoute
        {
            Line = Line,
            YardKey = Port.Key,
            Yard = Port.Gate,
            EdgeKey = SeaFreight.LinkKeyFor(Line),
            Edge = Link,
            Trains = Ships,
            LorryGates = Math.Max(1, Port.LorryGates),
        };

        public bool SameAs(in SeaService o) =>
            Line == o.Line && LinkId == o.LinkId && Link.Equals(o.Link) && Port.Key == o.Port.Key && Port.Gate.Equals(o.Port.Gate)
            && Port.Berths == o.Port.Berths && Port.CranesPerBerth == o.Port.CranesPerBerth && Port.SecondsPerMove == o.Port.SecondsPerMove
            && Port.DepthMetres == o.Port.DepthMetres && Port.LorryGates == o.Port.LorryGates && Ships == o.Ships && VoyageSeconds == o.VoyageSeconds;
    }

    /// <summary>Where a cargo ship is in its round. Part of the save format.</summary>
    public enum ShipPhase : byte
    {
        /// <summary>Beyond the map: out to the far port, lying there, and back.</summary>
        Away,
        /// <summary>From the sea link to the port.</summary>
        Inbound,
        /// <summary>At anchor off the port, waiting for a free berth.</summary>
        AtAnchor,
        /// <summary>Alongside a berth, being worked.</summary>
        Berthed,
        /// <summary>From the port to the sea link.</summary>
        Outbound,
        /// <summary>
        /// On the water (issue #955): from its approach or its anchorage to the
        /// berth it holds; it comes alongside when its boat gets there.
        /// </summary>
        Approach,
    }

    /// <summary>A cargo ship of a sea service: what it is doing since <see cref="SinceTick"/> until <see cref="UntilTick"/> (movement-clock ticks).</summary>
    public struct CargoShip
    {
        public int Line;
        public int Index;
        public ShipPhase Phase;
        public ulong SinceTick;

        /// <summary>When its phase ends; <see cref="ulong.MaxValue"/> at anchor, till a berth frees, and on the water till its boat gets there.</summary>
        public ulong UntilTick;

        /// <summary>
        /// Its boat on the water (issue #955, <see cref="SeaFreightBoats"/>):
        /// 0 none yet (it takes one when boats are in play), -1 none this phase
        /// (no way across the water or too many boats: the fleet's own timing).
        /// </summary>
        public int BoatId;

        /// <summary>Its berth, or its place at anchor, at the port: 0 the first.</summary>
        public int Slot;

        /// <summary>How far through its voyage, 0 to 1 (inbound and outbound; for the boats on the water, #214).</summary>
        public float Progress(ulong now) => UntilTick == ulong.MaxValue || UntilTick <= SinceTick ? 0f
            : now <= SinceTick ? 0f : now >= UntilTick ? 1f : (float)((now - SinceTick) / (double)(UntilTick - SinceTick));
    }

    /// <summary>What cargo ships have done since the game started (saved).</summary>
    public sealed class SeaFreightStats
    {
        /// <summary>Calls at a port's berths, and kilograms lifted off and on there.</summary>
        public int PortCalls;
        public long KgOff;
        public long KgOn;

        /// <summary>Ships that had to wait at anchor for a berth, and their seconds waiting, all together.</summary>
        public int AnchorWaits;
        public long AnchorSeconds;

        /// <summary>Voyages out of the map.</summary>
        public int Voyages;
    }

    /// <summary>
    /// The cargo ships of the sea services and the goods they carry (issue
    /// #216): <see cref="SetServices"/> says which services run,
    /// <see cref="Advance"/> moves the ships on to a tick, event by event in
    /// tick order (then line, then ship), so the same calls give the same
    /// rounds. At the sea link a ship coming in takes the imports waiting there
    /// and one going out leaves the exports (they are off the map); at the port
    /// it waits at anchor while every berth is taken (first come first served),
    /// then unloads, loads what is waiting and ready, and stands for the
    /// cranes' time (<see cref="SeaFreight.BerthSeconds"/>), taking goods
    /// handed in meanwhile as far as it has room when it leaves. Pure and
    /// deterministic; saved by the carrier (freight.sea).
    ///
    /// <para>Where the calendar runs faster than a day an hour (<see cref="Pace"/>, #1694) a ship is away and alongside by the
    /// calendar, and sails in the map as it is seen. The ships of a service then come in at even times (<see cref="ComesIn"/>): the
    /// time beyond the map, in which they would spread, may be short.</para>
    ///
    /// <para>With <see cref="Boats"/> set (issue #955) each ship is a boat
    /// on the water: the fleet still says when it sails and where to, but the
    /// boats' traffic moves it, so its voyages in and out last as long as its
    /// boat takes, giving way to the others; a ship gets its berth, or its
    /// place at anchor, as it nears the port, and comes alongside when its
    /// boat is there (<see cref="ShipPhase.Approach"/>). Away, at the berth
    /// and at anchor the timetable is the fleet's own, as before. A ship whose
    /// boat cannot sail keeps the fleet's own timing for that phase.</para>
    /// </summary>
    public sealed class SeaFreightFleet
    {
        /// <summary>Layout of <see cref="Write"/>: 2 adds each ship's boat and place (#955), 3 the goods' ids and classes (#1363, <see cref="RailFreightBook.BookLayout"/> 2), 4 the pace and the services' <see cref="SeaService.SailedSeconds"/> (#1694).</summary>
        public const byte SaveVersion = 4;

        readonly List<SeaService> m_Services = new List<SeaService>();
        readonly List<CargoShip> m_Ships = new List<CargoShip>();

        /// <summary>The goods waiting for, aboard and off the ships (<see cref="RailFreightBook"/>: services are its routes, ships its trains).</summary>
        public RailFreightBook Book { get; } = new RailFreightBook();

        public SeaFreightStats Stats { get; } = new SeaFreightStats();

        /// <summary>
        /// Called as a ship comes alongside, with its service and the
        /// kilograms it lifts off and on there, or null: the port's harbour
        /// dues are booked then (issue #570, <c>PortBudget.CargoCallDues</c>).
        /// Not saved: whoever sets it does so before each advance.
        /// </summary>
        public Action<SeaService, long, long> Called;

        /// <summary>
        /// Called with the kilograms by <see cref="StockClass"/> a ship lifts at the port, or null: what comes off (true) as it comes
        /// alongside, what it takes as it leaves (#2124, the port's month). Not saved, as <see cref="Called"/>.
        /// </summary>
        public Action<SeaService, long[], bool> Lifted;

        /// <summary>
        /// Calendar days in an hour of play, at least 1 (#1694): what a ship's time beyond the map and alongside is divided by.
        /// Saved, as the ships' times are.
        /// </summary>
        public int Pace { get; private set; } = 1;

        /// <summary>
        /// How many real ships' calls one call of this service stands for (#1782, <see cref="SeaFreight.CallsAt"/>), at the pace the
        /// ships' times are at. What a ship itself pays (its dues for a call) goes by it, its goods do not.
        /// </summary>
        public int CallsOf(in SeaService s) => SeaFreight.CallsAt(s.ReckonedSeconds, Pace);

        /// <summary>
        /// The pace from <paramref name="now"/> on. What a ship has left alongside becomes as much longer or shorter as the whole of
        /// it does; the ships beyond the map come in one after the other, in the order they would have: at even times, or, at a day an
        /// hour, as far apart as they were by the calendar, all of a service closer where the last would be away for longer than
        /// <see cref="SeaFreight.AwaySeconds"/>. Goods already put on the quay keep their time.
        /// </summary>
        public void SetPace(int pace, ulong now)
        {
            pace = Math.Max(1, pace);
            if (pace == Pace) return;
            Advance(now);
            ulong old = (ulong)Pace;
            Pace = pace;
            var away = new List<(ulong until, int ship)>();
            for (int i = 0; i < m_Ships.Count; i++)
            {
                CargoShip c = m_Ships[i];
                if (c.UntilTick <= now || c.UntilTick == ulong.MaxValue) continue;
                if (c.Phase == ShipPhase.Away) away.Add((c.UntilTick, i));
                else if (c.Phase == ShipPhase.Berthed) Set(i, c.Phase, c.SinceTick, now + Math.Max(1, (c.UntilTick - now) * old / (ulong)pace));
            }

            away.Sort((a, b) => a.until != b.until ? a.until.CompareTo(b.until) : a.ship.CompareTo(b.ship));
            foreach ((ulong _, int i) in away) Set(i, ShipPhase.Away, m_Ships[i].SinceTick, ulong.MaxValue);
            ulong most = Ticks(SeaFreight.AwaySeconds);
            var longest = new Dictionary<int, ulong>();
            foreach ((ulong until, int i) in away) longest[m_Ships[i].Line] = until - now;
            foreach ((ulong until, int i) in away)
            {
                CargoShip c = m_Ships[i];
                ulong last = longest[c.Line];
                if (!TryService(c.Line, out SeaService s)) Set(i, c.Phase, c.SinceTick, now + 1);
                else Set(i, c.Phase, c.SinceTick, pace > 1 ? ComesIn(s, now + 1) : now + (last * old > most ? Math.Max(1, (until - now) * most / last) : (until - now) * old));
            }
        }

        /// <summary>
        /// When a ship of a service beyond the map comes in, at <paramref name="from"/> or later, at a pace above a day an hour: the
        /// service's ships at even times, and no other within half the time between two. So they stay apart whatever held one up, also
        /// where the others still come at the times of a voyage reckoned before (<see cref="SeaService.SailedSeconds"/>).
        /// </summary>
        ulong ComesIn(in SeaService s, ulong from)
        {
            ulong apart = Math.Max(1, Ticks(SeaFreight.RoundSecondsAt(s.ReckonedSeconds, Pace)) / (ulong)Math.Max(1, s.Ships));
            ulong at = (from + apart - 1) / apart * apart;
            for (int i = 0; i < m_Ships.Count; i++)
            {
                if (m_Ships[i].Line != s.Line || m_Ships[i].Phase != ShipPhase.Away) continue;
                ulong other = m_Ships[i].UntilTick;
                if ((other > at ? other - at : at - other) >= (apart + 1) / 2) continue;
                at += apart;
                i = -1;
            }

            return at;
        }

        /// <summary>Ticks that so many seconds alongside take at the pace.</summary>
        ulong Alongside(long seconds) => (Ticks(seconds) + (ulong)(Pace - 1)) / (ulong)Pace;

        static long HoldKg(in SeaService s, int pace) => SeaFreight.ShipKg * SeaFreight.ShiploadsAt(s.ReckonedSeconds, pace);

        /// <summary>
        /// The ships as boats on the water (issue #955), or null for the
        /// fleet's own timing alone. Not saved: whoever runs the boats sets it
        /// before each advance (each ship's boat id is saved).
        /// </summary>
        public SeaFreightBoats Boats;

        readonly HashSet<int> m_Kept = new HashSet<int>();

        bool BoatsReady => Boats != null && Boats.Ready;

        public IReadOnlyList<SeaService> Services => m_Services;

        /// <summary>Every ship, by line then index.</summary>
        public IReadOnlyList<CargoShip> Ships => m_Ships;

        /// <summary>The service of a line.</summary>
        public bool TryService(int line, out SeaService service)
        {
            foreach (SeaService s in m_Services)
            {
                if (s.Line == line)
                {
                    service = s;
                    return true;
                }
            }

            service = default;
            return false;
        }

        /// <summary>Notes the seconds a service's boats need for the voyage in the map.</summary>
        void Sailed(int line, int seconds)
        {
            for (int i = 0; i < m_Services.Count; i++)
            {
                SeaService s = m_Services[i];
                if (s.Line != line) continue;
                s.SailedSeconds = seconds;
                m_Services[i] = s;
                return;
            }
        }

        /// <summary>
        /// The services now, from <paramref name="now"/>. A service unchanged
        /// keeps its ships where they are; a new or changed one starts its ships
        /// beyond the map, spread over the round so they come in one after
        /// another. Goods the services no longer carry are released. Returns
        /// whether anything changed.
        /// </summary>
        public bool SetServices(IEnumerable<SeaService> services, ulong now)
        {
            var next = new List<SeaService>();
            if (services != null) next.AddRange(services);
            next.Sort((a, b) => a.Line.CompareTo(b.Line));
            if (Same(next)) return false;

            var keep = new HashSet<int>();
            for (int i = 0; i < next.Count; i++)
            {
                SeaService s = next[i];
                bool same = TryService(s.Line, out SeaService old) && old.SameAs(s);
                if (same) keep.Add(s.Line);
                s.SailedSeconds = same ? old.SailedSeconds : 0;
                next[i] = s;
            }

            foreach (CargoShip ship in m_Ships)
            {
                if (!keep.Contains(ship.Line)) Boats?.Remove(ship.BoatId, ship.Line, ship.Index);
            }

            m_Ships.RemoveAll(ship => !keep.Contains(ship.Line));
            m_Services.Clear();
            m_Services.AddRange(next);
            foreach (SeaService s in m_Services)
            {
                if (keep.Contains(s.Line)) continue;
                ulong away = Ticks(SeaFreight.AwaySeconds);
                for (int k = 0; k < s.Ships; k++)
                {
                    m_Ships.Add(new CargoShip
                    {
                        Line = s.Line, Index = k, Phase = ShipPhase.Away, SinceTick = now,
                        UntilTick = Pace > 1 ? ComesIn(s, now + 1) : now + 1 + away * (ulong)(2 * k + 1) / (ulong)(2 * s.Ships),
                    });
                }
            }

            SortShips();
            PublishRoutes();
            foreach (SeaService s in m_Services) FillBerths(s.Port.Key, now);
            return true;
        }

        bool Same(List<SeaService> next)
        {
            if (next.Count != m_Services.Count) return false;
            for (int i = 0; i < next.Count; i++)
            {
                if (!next[i].SameAs(m_Services[i])) return false;
            }

            return true;
        }

        void PublishRoutes()
        {
            var routes = new List<FreightRoute>(m_Services.Count);
            foreach (SeaService s in m_Services) routes.Add(s.Route);
            Book.SetRoutes(routes);
        }

        void SortShips() => m_Ships.Sort((a, b) => a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Index.CompareTo(b.Index));

        static ulong Ticks(long seconds) => (ulong)Math.Max(0, seconds) * SimConstants.TicksPerSecond;

        /// <summary>Ships alongside the berths of the port with <paramref name="portKey"/>.</summary>
        public int Berthed(long portKey) => Count(portKey, ShipPhase.Berthed);

        /// <summary>Berths of the port taken: ships alongside and ships on their way to a berth they hold.</summary>
        int Occupied(long portKey) => Count(portKey, ShipPhase.Berthed) + Count(portKey, ShipPhase.Approach);

        /// <summary>The first place (berth or anchorage) at the port no ship in <paramref name="phase"/> (or, for berths, on its way to one) has.</summary>
        int FreeSlot(long portKey, ShipPhase phase)
        {
            for (int slot = 0; ; slot++)
            {
                bool taken = false;
                foreach (CargoShip c in m_Ships)
                {
                    bool here = c.Phase == phase || (phase == ShipPhase.Berthed && c.Phase == ShipPhase.Approach);
                    if (here && c.Slot == slot && TryService(c.Line, out SeaService s) && s.Port.Key == portKey)
                    {
                        taken = true;
                        break;
                    }
                }

                if (!taken) return slot;
            }
        }

        /// <summary>
        /// After a load: a ship whose place another of its port has before it, or that is at a berth the port has not, gets the first
        /// free one, in ship order. Ships saved before they were boats had their numbers for places, whatever other service called
        /// there; of any other game nothing changes.
        /// </summary>
        void OneShipAPlace()
        {
            var taken = new HashSet<(long port, bool berth, int slot)>();
            var without = new List<int>();
            for (int i = 0; i < m_Ships.Count; i++)
            {
                CargoShip c = m_Ships[i];
                bool berth = c.Phase == ShipPhase.Berthed || c.Phase == ShipPhase.Approach;
                if ((!berth && c.Phase != ShipPhase.AtAnchor) || !TryService(c.Line, out SeaService s)) continue;
                if (c.Slot >= 0 && !(berth && c.Slot >= s.Port.Berths) && taken.Add((s.Port.Key, berth, c.Slot))) continue;
                SetSlot(i, -1);
                without.Add(i);
            }

            foreach (int i in without)
            {
                TryService(m_Ships[i].Line, out SeaService s);
                SetSlot(i, FreeSlot(s.Port.Key, m_Ships[i].Phase == ShipPhase.AtAnchor ? ShipPhase.AtAnchor : ShipPhase.Berthed));
            }
        }

        /// <summary>Ships at anchor off the port with <paramref name="portKey"/>.</summary>
        public int AtAnchor(long portKey) => Count(portKey, ShipPhase.AtAnchor);

        int Count(long portKey, ShipPhase phase)
        {
            int n = 0;
            foreach (CargoShip ship in m_Ships)
            {
                if (ship.Phase == phase && TryService(ship.Line, out SeaService s) && s.Port.Key == portKey) n++;
            }

            return n;
        }

        /// <summary>Moves every ship on through the events up to <paramref name="now"/>, earliest first (with boats, after hearing where they are).</summary>
        public void Advance(ulong now)
        {
            if (BoatsReady) Poll(now);
            while (true)
            {
                int next = -1;
                for (int i = 0; i < m_Ships.Count; i++)
                {
                    CargoShip c = m_Ships[i];
                    if (c.UntilTick > now) continue;
                    if (next < 0 || c.UntilTick < m_Ships[next].UntilTick) next = i;
                }

                if (next < 0) return;
                Step(next);
            }
        }

        void Step(int i)
        {
            CargoShip ship = m_Ships[i];
            if (!TryService(ship.Line, out SeaService s))
            {
                Boats?.Remove(ship.BoatId, ship.Line, ship.Index);
                m_Ships.RemoveAt(i);
                return;
            }

            ulong t = ship.UntilTick;
            long linkKey = SeaFreight.LinkKeyFor(s.Line);
            switch (ship.Phase)
            {
                case ShipPhase.Away:
                    // In at the sea link with the imports handed in there (loaded at the far port).
                    {
                        // As a boat (#955) the voyage lasts till it nears the port; otherwise the fleet's own time.
                        int boat = BoatsReady ? Boats.SailIn(s, ship.Index) : 0;
                        if (boat > 0)
                        {
                            s.SailedSeconds = SeaFreightBoats.SailSeconds(Boats.Find(boat, s.Line, ship.Index));
                            Sailed(s.Line, s.SailedSeconds);
                        }

                        Book.Load(s.Line, ship.Index, linkKey, t, HoldKg(s, Pace));
                        Set(i, ShipPhase.Inbound, t, boat > 0 ? ulong.MaxValue : t + Ticks(s.VoyageSeconds));
                        SetBoat(i, boat > 0 ? boat : BoatsReady ? -1 : 0);
                    }

                    break;

                case ShipPhase.Inbound:
                    if (Occupied(s.Port.Key) < s.Port.Berths)
                    {
                        SetSlot(i, FreeSlot(s.Port.Key, ShipPhase.Berthed));
                        StartBerth(i, s, t);
                    }
                    else
                    {
                        Stats.AnchorWaits++;
                        int slot = FreeSlot(s.Port.Key, ShipPhase.AtAnchor);
                        Set(i, ShipPhase.AtAnchor, t, ulong.MaxValue);
                        SetSlot(i, slot);
                        if (ship.BoatId > 0 && !(BoatsReady && Boats.ToAnchor(Boats.Find(ship.BoatId, ship.Line, ship.Index), s, slot))) DropBoat(i);
                    }

                    break;

                case ShipPhase.Approach:
                    // Its boat is alongside the berth it holds.
                    StartBerth(i, s, t);
                    break;

                case ShipPhase.Berthed:
                    // Goods handed in while it was worked go too, as far as it has room.
                    Book.Load(s.Line, ship.Index, s.Port.Key, t, HoldKg(s, Pace));
                    Lifted?.Invoke(s, Book.AboardByClass(s.Line, ship.Index), false);
                    if (ship.BoatId > 0 && BoatsReady && Boats.SailOut(Boats.Find(ship.BoatId, ship.Line, ship.Index), s))
                    {
                        Set(i, ShipPhase.Outbound, t, ulong.MaxValue);
                    }
                    else
                    {
                        if (ship.BoatId > 0) DropBoat(i);
                        Set(i, ShipPhase.Outbound, t, t + Ticks(s.VoyageSeconds));
                    }

                    FillBerths(s.Port.Key, t);
                    break;

                case ShipPhase.Outbound:
                    // The exports leave the map, and the ship's boat with them.
                    Book.Unload(s.Line, ship.Index, linkKey, t);
                    Stats.Voyages++;
                    Boats?.Remove(ship.BoatId, ship.Line, ship.Index);
                    Set(i, ShipPhase.Away, t, Pace > 1 ? ComesIn(s, t + Ticks(SeaFreight.LeastAwaySeconds(Pace))) : t + Ticks(SeaFreight.AwaySeconds));
                    SetBoat(i, 0);
                    break;

                default:
                    // At anchor with no berth yet: nothing is due.
                    Set(i, ShipPhase.AtAnchor, ship.SinceTick, ulong.MaxValue);
                    break;
            }
        }

        void Set(int i, ShipPhase phase, ulong since, ulong until)
        {
            CargoShip ship = m_Ships[i];
            ship.Phase = phase;
            ship.SinceTick = since;
            ship.UntilTick = until;
            m_Ships[i] = ship;
        }

        void SetBoat(int i, int boat)
        {
            CargoShip ship = m_Ships[i];
            ship.BoatId = boat;
            m_Ships[i] = ship;
        }

        void SetSlot(int i, int slot)
        {
            CargoShip ship = m_Ships[i];
            ship.Slot = slot;
            m_Ships[i] = ship;
        }

        /// <summary>The ship's boat could not go on: it leaves the water and the ship keeps the fleet's own timing this phase.</summary>
        void DropBoat(int i)
        {
            CargoShip ship = m_Ships[i];
            Boats?.Remove(ship.BoatId, ship.Line, ship.Index);
            SetBoat(i, -1);
        }

        /// <summary>
        /// What the boats did since the last advance (issue #955): a ship
        /// without a boat takes one where its phase puts it; a ship's boat
        /// that got where it was going ends its phase now; a ship coming in
        /// within <see cref="SeaFreightBoats.DecideMetres"/> of the port takes
        /// a free berth (and sails on to it) or a place at anchor (and stops
        /// there); a boat lost from the water leaves its ship to the fleet's
        /// own timing; boats no ship has are taken out (once a second). In ship order.
        /// </summary>
        void Poll(ulong now)
        {
            Boats.Listen();
            HashSet<int> kept = m_Kept;
            kept.Clear();
            for (int i = 0; i < m_Ships.Count; i++)
            {
                CargoShip c = m_Ships[i];
                if (c.Phase == ShipPhase.Away || !TryService(c.Line, out SeaService s))
                {
                    continue;
                }

                bool sailing = c.Phase == ShipPhase.Inbound || c.Phase == ShipPhase.Outbound || c.Phase == ShipPhase.Approach;
                if (c.BoatId == 0)
                {
                    int id = Boats.Adopt(c, s, now);
                    SetBoat(i, id > 0 ? id : -1);
                    if (id > 0)
                    {
                        kept.Add(id);
                        if (sailing) Set(i, c.Phase, c.SinceTick, ulong.MaxValue);
                    }

                    continue;
                }

                if (c.BoatId < 0)
                {
                    continue;
                }

                Boat boat = Boats.Find(c.BoatId, c.Line, c.Index);
                if (boat == null)
                {
                    // Taken off the water: it is where it was going now.
                    SetBoat(i, -1);
                    if (sailing && c.UntilTick == ulong.MaxValue) Set(i, c.Phase, c.SinceTick, Math.Max(c.SinceTick, now));
                    continue;
                }

                kept.Add(boat.Id);
                bool there = boat.State == BoatState.Docked;
                if (sailing && there)
                {
                    if (c.UntilTick == ulong.MaxValue) Set(i, c.Phase, c.SinceTick, Math.Max(c.SinceTick, now));
                }
                else if (c.Phase == ShipPhase.Inbound && boat.Remaining <= SeaFreightBoats.DecideMetres)
                {
                    Decide(i, s, now, boat);
                }
            }

            // Boats no ship has (its service ended while no one was listening) leave the water; looked for once a second.
            if (now % SimConstants.TicksPerSecond == 0) Boats.Sweep(kept);
        }

        /// <summary>A ship nearing the port takes a free berth and sails on to it, or a place at anchor and stops there.</summary>
        void Decide(int i, SeaService s, ulong now, Boat boat)
        {
            if (Occupied(s.Port.Key) < s.Port.Berths)
            {
                int slot = FreeSlot(s.Port.Key, ShipPhase.Berthed);
                Set(i, ShipPhase.Approach, now, ulong.MaxValue);
                SetSlot(i, slot);
                Boats.ToBerth(boat, s, slot);
                return;
            }

            Stats.AnchorWaits++;
            int place = FreeSlot(s.Port.Key, ShipPhase.AtAnchor);
            Set(i, ShipPhase.AtAnchor, now, ulong.MaxValue);
            SetSlot(i, place);
            Boats.ToAnchor(boat, s, place);
        }

        /// <summary>Comes alongside at <paramref name="t"/>: unloads the goods for the port, loads those waiting and ready, and stands for the time it takes.</summary>
        void StartBerth(int i, SeaService s, ulong t)
        {
            CargoShip ship = m_Ships[i];
            long off = Book.KgToUnload(s.Line, ship.Index, s.Port.Key);
            ulong unloaded = t + Alongside(SeaFreight.MooringMinutes * 60 + SeaFreight.HandlingSeconds(off, s.Port.CranesPerBerth, s.Port.SecondsPerMove));
            Lifted?.Invoke(s, Book.ToUnloadByClass(s.Line, ship.Index, s.Port.Key), true);
            Book.Unload(s.Line, ship.Index, s.Port.Key, unloaded);
            long on = Book.Load(s.Line, ship.Index, s.Port.Key, t, HoldKg(s, Pace));
            Stats.PortCalls++;
            Stats.KgOff += off;
            Stats.KgOn += on;
            Called?.Invoke(s, off, on);
            Set(i, ShipPhase.Berthed, t, t + Alongside(SeaFreight.BerthSeconds(off, on, s.Port)));
        }

        /// <summary>Ships at anchor off a port take the berths free at <paramref name="t"/>, the longest waiting first (then line, then ship).</summary>
        void FillBerths(long portKey, ulong t)
        {
            while (true)
            {
                int berths = 0;
                foreach (SeaService s in m_Services)
                {
                    if (s.Port.Key == portKey) berths = Math.Max(berths, s.Port.Berths);
                }

                if (Occupied(portKey) >= berths) return;
                int next = -1;
                for (int i = 0; i < m_Ships.Count; i++)
                {
                    CargoShip c = m_Ships[i];
                    if (c.Phase != ShipPhase.AtAnchor || !TryService(c.Line, out SeaService s) || s.Port.Key != portKey) continue;
                    if (next < 0 || c.SinceTick < m_Ships[next].SinceTick) next = i;
                }

                if (next < 0) return;
                CargoShip waiting = m_Ships[next];
                Stats.AnchorSeconds += (long)((t - Math.Min(t, waiting.SinceTick)) / SimConstants.TicksPerSecond);
                TryService(waiting.Line, out SeaService service);
                int slot = FreeSlot(portKey, ShipPhase.Berthed);
                SetSlot(next, slot);
                if (waiting.BoatId > 0)
                {
                    // Its boat weighs anchor and sails to the berth; it comes alongside when it is there (#955).
                    if (BoatsReady && Boats.ToBerth(Boats.Find(waiting.BoatId, waiting.Line, waiting.Index), service, slot))
                    {
                        Set(next, ShipPhase.Approach, t, ulong.MaxValue);
                        continue;
                    }

                    DropBoat(next);
                }

                StartBerth(next, service, t);
            }
        }

        /// <summary>Everything gone (a new game).</summary>
        public void Clear()
        {
            m_Services.Clear();
            m_Ships.Clear();
            Book.Clear();
            Pace = 1;
            Stats.PortCalls = Stats.AnchorWaits = Stats.Voyages = 0;
            Stats.KgOff = Stats.KgOn = Stats.AnchorSeconds = 0;
        }

        // ------------------------------------------------------------ saved games

        /// <summary>Writes the services, the ships, the totals and the goods (<see cref="RailFreightBook.Write(BinaryWriter, byte)"/>), in a fixed order.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(SaveVersion);
            w.Write(Stats.PortCalls);
            w.Write(Stats.KgOff);
            w.Write(Stats.KgOn);
            w.Write(Stats.AnchorWaits);
            w.Write(Stats.AnchorSeconds);
            w.Write(Stats.Voyages);

            w.Write(m_Services.Count);
            foreach (SeaService s in m_Services)
            {
                w.Write(s.Line);
                w.Write(s.LinkId);
                w.Write(s.Link.X);
                w.Write(s.Link.Z);
                w.Write(s.Port.Key);
                w.Write(s.Port.Quay.X);
                w.Write(s.Port.Quay.Z);
                w.Write(s.Port.Gate.X);
                w.Write(s.Port.Gate.Z);
                w.Write(s.Port.Berths);
                w.Write(s.Port.CranesPerBerth);
                w.Write(s.Port.SecondsPerMove);
                w.Write(s.Port.DepthMetres);
                w.Write(s.Port.LorryGates);
                w.Write(s.Ships);
                w.Write(s.VoyageSeconds);
            }

            w.Write(m_Ships.Count);
            foreach (CargoShip c in m_Ships)
            {
                w.Write(c.Line);
                w.Write(c.Index);
                w.Write((byte)c.Phase);
                w.Write(c.SinceTick);
                w.Write(c.UntilTick);
                w.Write(c.BoatId);
                w.Write(c.Slot);
            }

            Book.Write(w, 2);
            w.Write(Pace);
            foreach (SeaService s in m_Services) w.Write(s.SailedSeconds);
        }

        /// <summary>Reads what <see cref="Write"/> wrote, in place of what there was.</summary>
        public void Read(BinaryReader r)
        {
            Clear();
            byte version = r.ReadByte();
            if (version < 1 || version > SaveVersion) throw new InvalidDataException($"Sea freight layout {version} is newer than this game ({SaveVersion}).");
            Stats.PortCalls = r.ReadInt32();
            Stats.KgOff = r.ReadInt64();
            Stats.KgOn = r.ReadInt64();
            Stats.AnchorWaits = r.ReadInt32();
            Stats.AnchorSeconds = r.ReadInt64();
            Stats.Voyages = r.ReadInt32();

            int services = r.ReadInt32();
            for (int i = 0; i < services; i++)
            {
                var s = new SeaService { Line = r.ReadInt32(), LinkId = r.ReadInt32() };
                int lx = r.ReadInt32();
                s.Link = new MapPoint(lx, r.ReadInt32());
                var p = new CargoPort { Key = r.ReadInt64() };
                int qx = r.ReadInt32();
                p.Quay = new MapPoint(qx, r.ReadInt32());
                int gx = r.ReadInt32();
                p.Gate = new MapPoint(gx, r.ReadInt32());
                p.Berths = r.ReadInt32();
                p.CranesPerBerth = r.ReadInt32();
                p.SecondsPerMove = r.ReadInt32();
                p.DepthMetres = r.ReadSingle();
                p.LorryGates = r.ReadInt32();
                s.Port = p;
                s.Ships = r.ReadInt32();
                s.VoyageSeconds = r.ReadInt32();
                m_Services.Add(s);
            }

            int ships = r.ReadInt32();
            for (int i = 0; i < ships; i++)
            {
                var c = new CargoShip
                {
                    Line = r.ReadInt32(), Index = r.ReadInt32(), Phase = (ShipPhase)r.ReadByte(), SinceTick = r.ReadUInt64(), UntilTick = r.ReadUInt64(),
                };
                if (version >= 2)
                {
                    // Layout 2 (#955): its boat and its place at the port. Older games' ships take a boat where they are once boats are in play.
                    c.BoatId = r.ReadInt32();
                    c.Slot = r.ReadInt32();
                }
                else if (c.Phase == ShipPhase.Berthed || c.Phase == ShipPhase.AtAnchor)
                {
                    // Their places were their ship numbers, as they were drawn.
                    c.Slot = c.Index;
                }

                m_Ships.Add(c);
            }

            SortShips();
            OneShipAPlace();
            PublishRoutes();
            Book.Read(r, version >= 3 ? (byte)2 : (byte)1);

            // Before layout 4 the ships kept the times of a day an hour at every pace.
            if (version < 4) return;
            Pace = Math.Max(1, r.ReadInt32());
            for (int i = 0; i < m_Services.Count; i++)
            {
                SeaService s = m_Services[i];
                s.SailedSeconds = Math.Max(0, r.ReadInt32());
                m_Services[i] = s;
            }
        }
    }
}
