using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Transit
{
    /// <summary>A road vehicle a car shuttle carries (#1197), and the kind of place a carrier wagon has for one.</summary>
    public enum ShuttleVehicle : byte
    {
        None = 0,
        Car = 1,
        Coach = 2,
        Lorry = 3,
    }

    /// <summary>The places of car-shuttle wagons (#1197): what each takes.</summary>
    public static class ShuttlePlaces
    {
        /// <summary>The kind a word of <c>carries_vehicles</c> names (<see cref="VehicleSpec.CarriedVehicleWords"/>); None for any other.</summary>
        public static ShuttleVehicle Parse(string word) => word switch
        {
            "car" => ShuttleVehicle.Car,
            "coach" => ShuttleVehicle.Coach,
            "lorry" => ShuttleVehicle.Lorry,
            _ => ShuttleVehicle.None,
        };

        /// <summary>Whether a place of this kind takes this vehicle: its own kind, and a coach's place also a car.</summary>
        public static bool Takes(ShuttleVehicle place, ShuttleVehicle vehicle) =>
            vehicle != ShuttleVehicle.None && (place == vehicle || (place == ShuttleVehicle.Coach && vehicle == ShuttleVehicle.Car));
    }

    /// <summary>
    /// The vehicle carriers of a shuttle train (#1197): each carrier wagon of its formation,
    /// front to back, with its places (<see cref="VehicleSpec.CarriesVehicles"/>). Built from
    /// the assets, so any pack's wagons with <c>carries_vehicles</c> make a car shuttle.
    /// </summary>
    public sealed class ShuttleTrain
    {
        readonly ShuttleVehicle[][] m_Carriers;
        readonly int[] m_Car, m_Coach, m_Lorry;

        public ShuttleTrain(IReadOnlyList<ShuttleVehicle[]> carriers)
        {
            int n = carriers?.Count ?? 0;
            m_Carriers = new ShuttleVehicle[n][];
            m_Car = new int[n];
            m_Coach = new int[n];
            m_Lorry = new int[n];
            for (int c = 0; c < n; c++)
            {
                m_Carriers[c] = carriers[c] ?? Array.Empty<ShuttleVehicle>();
                foreach (ShuttleVehicle p in m_Carriers[c])
                {
                    if (p == ShuttleVehicle.Car) m_Car[c]++;
                    else if (p == ShuttleVehicle.Coach) m_Coach[c]++;
                    else if (p == ShuttleVehicle.Lorry) m_Lorry[c]++;
                }

                Places += m_Carriers[c].Length;
            }
        }

        /// <summary>A rolling road's train (#1363): <paramref name="wagons"/> alike, each with the places its <c>carries_vehicles</c> says; null for a wagon without.</summary>
        public static ShuttleTrain Of(VehicleSpec wagon, int wagons)
        {
            if (wagon?.CarriesVehicles == null || wagon.CarriesVehicles.Length == 0 || wagons <= 0) return null;
            return Of(System.Linq.Enumerable.Repeat(wagon, wagons));
        }

        /// <summary>Carrier wagons, front to back of the formation.</summary>
        public int Carriers => m_Carriers.Length;

        /// <summary>Every place of every carrier.</summary>
        public int Places { get; }

        /// <summary>The places of carrier <paramref name="carrier"/>.</summary>
        public int PlacesOf(int carrier) => (uint)carrier < (uint)m_Carriers.Length ? m_Carriers[carrier].Length : 0;

        /// <summary>How many vehicles of a kind the train takes when it carries only that kind.</summary>
        public int PlacesFor(ShuttleVehicle kind)
        {
            int n = 0;
            for (int c = 0; c < m_Carriers.Length; c++)
            {
                n += kind switch
                {
                    ShuttleVehicle.Car => m_Car[c] + m_Coach[c],
                    ShuttleVehicle.Coach => m_Coach[c],
                    ShuttleVehicle.Lorry => m_Lorry[c],
                    _ => 0,
                };
            }

            return n;
        }

        /// <summary>
        /// Whether carrier <paramref name="carrier"/>, holding these vehicles, has a place for one
        /// more of <paramref name="kind"/>: cars go on the cars' places, then on coaches' places
        /// no coach holds; a coach needs a coach's place no car holds.
        /// </summary>
        public bool HasRoom(int carrier, int cars, int coaches, int lorries, ShuttleVehicle kind)
        {
            if ((uint)carrier >= (uint)m_Carriers.Length) return false;
            int carPlaces = m_Car[carrier], coachPlaces = m_Coach[carrier];
            return kind switch
            {
                ShuttleVehicle.Car => cars + 1 <= carPlaces + coachPlaces - coaches,
                ShuttleVehicle.Coach => coaches + 1 + Math.Max(0, cars - carPlaces) <= coachPlaces,
                ShuttleVehicle.Lorry => lorries + 1 <= m_Lorry[carrier],
                _ => false,
            };
        }

        /// <summary>The carriers of these cars, front to back (cars without <c>carries_vehicles</c> are not carriers); null when none is.</summary>
        public static ShuttleTrain Of(IEnumerable<VehicleSpec> cars)
        {
            if (cars == null) return null;
            var carriers = new List<ShuttleVehicle[]>();
            foreach (VehicleSpec s in cars)
            {
                if (s == null || s.CarriesVehicles.Length == 0) continue;
                var places = new List<ShuttleVehicle>(s.CarriesVehicles.Length);
                foreach (string w in s.CarriesVehicles)
                {
                    ShuttleVehicle kind = ShuttlePlaces.Parse(w);
                    if (kind != ShuttleVehicle.None) places.Add(kind);
                }

                if (places.Count > 0) carriers.Add(places.ToArray());
            }

            return carriers.Count == 0 ? null : new ShuttleTrain(carriers);
        }

        /// <summary>
        /// The carriers of a train type of the catalogue: the cars of its formation (or its
        /// middle cars), unit after unit when units run coupled; null when it has none, or its
        /// assets are not in the catalogue.
        /// </summary>
        public static ShuttleTrain Of(AssetCatalog catalog, TransitVehicleType type)
        {
            if (catalog == null || type == null || type.AssetId == null) return null;
            CatalogAsset unit = catalog.Find(type.AssetId);
            if (unit == null) return null;
            var cars = new List<VehicleSpec>();
            List<AssetDefinition> formation = TransitVehicleCatalog.FormationOf(catalog, unit);
            int units = Math.Max(1, type.Units);
            for (int u = 0; u < units; u++)
            {
                if (formation != null)
                {
                    foreach (AssetDefinition car in formation) cars.Add(car.Spec);
                }
                else if (type.MiddleAssetId != null && catalog.Find(type.MiddleAssetId) is CatalogAsset middle)
                {
                    for (int k = 0; k < type.CarsPerUnit - Math.Min(type.CarsPerUnit, type.EndCars); k++) cars.Add(middle.Definition.Spec);
                }
            }

            return Of(cars);
        }
    }

    /// <summary>
    /// How car-shuttle terminals and their trains work (#1197): the ruleset's <c>car_shuttles</c>
    /// table (<see cref="TransitRules.CarShuttles"/>) over these defaults. A terminal's own
    /// booths, lanes and loading lanes are its building's (<see cref="ShuttleTerminal.Set"/>); the
    /// figures here stand for a terminal beyond the map edge, and for lines made without one (tests).
    /// </summary>
    public sealed class ShuttleRules
    {
        /// <summary>Check-in booths at each terminal, and the seconds a booth takes for a vehicle.</summary>
        public int CheckInBooths = 6;
        public int CheckInSeconds = 30;

        /// <summary>Metres of queueing lanes at each terminal (ten lanes of 250 m), and the metres a car, a coach and a lorry take there.</summary>
        public int QueueMetres = 2500;
        public int CarMetres = 7, CoachMetres = 16, LorryMetres = 20;

        /// <summary>Vehicles driving on or off a train at once (a lane up each half), and the seconds each move takes.</summary>
        public int LoadingLanes = 2;
        public int DriveOnSeconds = 8;
        public int DriveOffSeconds = 5;

        /// <summary>
        /// Seconds before a train's departure that boarding closes (#1197): no vehicle starts to drive
        /// on later, so the train leaves on time with whoever is aboard, as the real shuttles do.
        /// </summary>
        public int BoardingClosesSeconds = 120;

        /// <summary>Fares a vehicle, cents, its people included.</summary>
        public long CarFareCents = 3_000, CoachFareCents = 15_000, LorryFareCents = 12_000;

        /// <summary>The through traffic from beyond the map that the shuttles compete for with a ferry (issue #1414); none by default.</summary>
        public CrossingDemandRules Crossing = new CrossingDemandRules();

        public static ShuttleRules Default { get; } = new ShuttleRules();

        public int MetresOf(ShuttleVehicle kind) => kind switch
        {
            ShuttleVehicle.Coach => CoachMetres,
            ShuttleVehicle.Lorry => LorryMetres,
            _ => CarMetres,
        };

        public long FareOf(ShuttleVehicle kind) => kind switch
        {
            ShuttleVehicle.Coach => CoachFareCents,
            ShuttleVehicle.Lorry => LorryFareCents,
            ShuttleVehicle.Car => CarFareCents,
            _ => 0,
        };
    }

    /// <summary>Vehicles booked onto a shuttle (#1197): of one kind, as many as a sampled trip stands for, driving up to the terminal and through check-in.</summary>
    public struct ShuttleArrival
    {
        public ShuttleVehicle Kind;

        /// <summary>How many places they take (<see cref="CarriedVehicles.Places"/>); boarding takes them one by one.</summary>
        public int Count;

        /// <summary>Movement-clock tick they reach the check-in, and the tick they are through it, in the queueing lanes.</summary>
        public ulong ArrivesTick;
        public ulong ReadyTick;

        /// <summary>
        /// Who they are (#1197): a number the caller keeps (a car trip, a lorry's load, a coach of a line),
        /// handed back when they drive off at the other end (<see cref="ShuttleRelease"/>); 0 for vehicles
        /// nobody follows (games saved before tickets).
        /// </summary>
        public long Ticket;
    }

    /// <summary>Vehicles of one booking on one carrier of a train (#1197), so they are known again when they drive off.</summary>
    public struct ShuttleLoad
    {
        public long Ticket;
        public ShuttleVehicle Kind;
        public int Carrier;
        public int Count;
    }

    /// <summary>
    /// The last vehicles of a booking driving off a train (#1197), or left behind: its ticket, the
    /// line and the end they drove off at (or were left at), and when. Taken by the caller with
    /// <see cref="CarShuttles.TakeReleased"/> after each step.
    /// </summary>
    public struct ShuttleRelease
    {
        public int Line;
        public int End;
        public long Ticket;
        public ShuttleVehicle Kind;
        public ulong Tick;

        /// <summary>They drove off at an end beyond the map edge (<see cref="ShuttleLine.Beyond"/>): they left the map.</summary>
        public bool Beyond;

        /// <summary>They never got there: the service ended, or the train no longer has their carrier.</summary>
        public bool Lost;
    }

    /// <summary>One end of a car-shuttle line (#1197): its check-in and the vehicles in its queueing lanes, first come first served.</summary>
    public sealed class ShuttleTerminal
    {
        /// <summary>Tick the check-in is free for the next vehicles.</summary>
        public ulong CheckInFreeTick;

        /// <summary>
        /// Its building as it stands now (#1197, not saved: from the station at the line's end): check-in
        /// booths, metres of queueing lane and loading lanes. No booths: the line ends at an ordinary
        /// station, where road vehicles cannot board, so the shuttle takes no bookings.
        /// </summary>
        public int Booths, LaneMetres, LoadingLanes;

        /// <summary>Whether road vehicles may check in here: a shuttle terminal, or the end beyond the map.</summary>
        public bool IsTerminal => Booths > 0 && LaneMetres > 0 && LoadingLanes > 0;

        /// <summary>Sets its building's figures (none: no terminal).</summary>
        public void Set(int booths, int laneMetres, int loadingLanes)
        {
            Booths = Math.Max(0, booths);
            LaneMetres = Math.Max(0, laneMetres);
            LoadingLanes = Math.Max(0, loadingLanes);
        }

        /// <summary>Sets the figures a terminal has by the rules (one beyond the map edge).</summary>
        public void Set(ShuttleRules rules) => Set(rules.CheckInBooths, rules.QueueMetres, rules.LoadingLanes);

        public readonly List<ShuttleArrival> Waiting = new List<ShuttleArrival>();

        /// <summary>Vehicles booked here, on their way or in the lanes.</summary>
        public int Vehicles
        {
            get
            {
                int n = 0;
                foreach (ShuttleArrival a in Waiting) n += a.Count;
                return n;
            }
        }

        /// <summary>Metres of queueing lane the vehicles booked here take.</summary>
        public long QueueMetres(ShuttleRules rules)
        {
            long m = 0;
            foreach (ShuttleArrival a in Waiting) m += (long)a.Count * rules.MetresOf(a.Kind);
            return m;
        }
    }

    /// <summary>
    /// One train of a car-shuttle line (#1197), by its place in the line's runs: the vehicles on
    /// each of its carriers, the end they are bound for, and when the next ones drive off or on.
    /// </summary>
    public sealed class ShuttleRun
    {
        public int Run;

        /// <summary>The end of the line (0 the first, 1 the far one) the vehicles aboard are bound for.</summary>
        public byte BoundFor;

        /// <summary>Movement-clock tick the next vehicles may drive off or on.</summary>
        public ulong NextMoveTick;

        /// <summary>Cars, coaches and lorries on each carrier, front to back.</summary>
        public int[] Cars = Array.Empty<int>(), Coaches = Array.Empty<int>(), Lorries = Array.Empty<int>();

        /// <summary>The bookings aboard with a ticket, by carrier, in the order they drove on (#1197); vehicles without one are only counted above.</summary>
        public readonly List<ShuttleLoad> Tickets = new List<ShuttleLoad>();

        /// <summary>Takes one vehicle of a kind off a carrier's tickets; gives the ticket whose last vehicle it was, or 0.</summary>
        internal long Unload(int carrier, ShuttleVehicle kind)
        {
            for (int i = 0; i < Tickets.Count; i++)
            {
                ShuttleLoad t = Tickets[i];
                if (t.Carrier != carrier || t.Kind != kind) continue;
                t.Count--;
                if (t.Count > 0)
                {
                    Tickets[i] = t;
                    return 0;
                }

                Tickets.RemoveAt(i);
                return t.Ticket;
            }

            return 0;
        }

        /// <summary>Adds one vehicle of a booking to a carrier's tickets (none for ticket 0).</summary>
        internal void Load(long ticket, int carrier, ShuttleVehicle kind)
        {
            if (ticket == 0) return;
            for (int i = Tickets.Count - 1; i >= 0; i--)
            {
                ShuttleLoad t = Tickets[i];
                if (t.Ticket != ticket || t.Carrier != carrier || t.Kind != kind) continue;
                t.Count++;
                Tickets[i] = t;
                return;
            }

            Tickets.Add(new ShuttleLoad { Ticket = ticket, Kind = kind, Carrier = carrier, Count = 1 });
        }

        /// <summary>Vehicles aboard.</summary>
        public int Aboard
        {
            get
            {
                int n = 0;
                for (int c = 0; c < Cars.Length; c++) n += Cars[c] + Coaches[c] + Lorries[c];
                return n;
            }
        }

        /// <summary>
        /// Sizes it for a train of <paramref name="carriers"/> carriers; gives the vehicles that
        /// no longer fit (a train of another type now does the run), which leave it.
        /// </summary>
        public int Fit(int carriers)
        {
            if (Cars.Length == carriers) return 0;
            int lost = 0;
            for (int c = carriers; c < Cars.Length; c++) lost += Cars[c] + Coaches[c] + Lorries[c];
            LostTickets.Clear();
            for (int i = Tickets.Count - 1; i >= 0; i--)
            {
                if (Tickets[i].Carrier < carriers) continue;
                if (!LostTickets.Contains(Tickets[i].Ticket)) LostTickets.Add(Tickets[i].Ticket);
                Tickets.RemoveAt(i);
            }

            Array.Resize(ref Cars, carriers);
            Array.Resize(ref Coaches, carriers);
            Array.Resize(ref Lorries, carriers);
            return lost;
        }

        /// <summary>Tickets whose vehicles the last <see cref="Fit"/> took off (reused).</summary>
        internal readonly List<long> LostTickets = new List<long>();

        /// <summary>
        /// How full each carrier is, 0 to 1, front to back, in <paramref name="into"/> (from the
        /// first); the share shows the carrier's <c>load-*</c> parts (<see cref="ModelMotion.LoadShown"/>)
        /// for the vehicles really aboard. Gives how many carriers there are.
        /// </summary>
        public int Fill(ShuttleTrain train, float[] into)
        {
            if (train == null || into == null) return 0;
            int n = Math.Min(train.Carriers, into.Length);
            for (int c = 0; c < n; c++)
            {
                int places = train.PlacesOf(c);
                int used = c < Cars.Length ? Cars[c] + Coaches[c] + Lorries[c] : 0;
                into[c] = places <= 0 ? 0f : Math.Min(1f, used / (float)places);
            }

            return n;
        }
    }

    /// <summary>
    /// A car-shuttle line (#1197): a rail line whose trains have vehicle carriers, between two
    /// terminals at its ends. Its train, ends, run times and headway come from the line as it
    /// runs (not saved); the queues, the vehicles aboard and the totals are saved.
    /// </summary>
    public sealed class ShuttleLine
    {
        public int Number;

        /// <summary>The terminals at its first (0) and far (1) end.</summary>
        public readonly ShuttleTerminal[] Ends = { new ShuttleTerminal(), new ShuttleTerminal() };

        /// <summary>Its trains, by their place in the line's runs, in that order.</summary>
        public readonly List<ShuttleRun> Runs = new List<ShuttleRun>();

        /// <summary>Vehicles driven on, driven off at the far end, and left behind when the service ended.</summary>
        public long Boarded, DrivenOff, Stranded;

        /// <summary>
        /// The end beyond the map edge (#1197: 0 or 1), or -1 when both are on the map. Its terminal
        /// is the rules' (<see cref="ShuttleTerminal.Set(ShuttleRules)"/>); the trains are away there, so
        /// what they carry there drives off and what waits there drives on all at once
        /// (<see cref="CarShuttles.CarryBeyond"/>). Not saved: from the line as it runs.
        /// </summary>
        public int Beyond = -1;

        /// <summary>The fares its operator set (issue #1414, saved); null for the ruleset's.</summary>
        public ShuttleFares? Fares;

        // Real vehicles that came to an end but do not make up a place yet, by end and kind (#1581, saved).
        internal readonly long[] Parts = new long[2 * PartKinds];
        internal const int PartKinds = 3;

        /// <summary>
        /// The real vehicles of a kind that came to end <paramref name="end"/> (0 or 1) and do not make up a place
        /// on a train yet: what <see cref="CarriedVehicles.Places"/> keeps between calls (#1581).
        /// </summary>
        public ref long PartOf(int end, ShuttleVehicle kind) => ref Parts[end * PartKinds + (int)kind - (int)ShuttleVehicle.Car];

        // As the line runs now (not saved).
        public ShuttleTrain Train;
        public float X0, Z0, X1, Z1;

        /// <summary>Seconds from the first end to the far one, and back.</summary>
        public float SecondsOut, SecondsBack;

        /// <summary>Seconds between trains now; 0 while it does not run.</summary>
        public int HeadwaySeconds;

        /// <summary>Movement-clock tick it was last found among the lines.</summary>
        public ulong SeenTick;

        /// <summary>Whether it can take bookings now: a train with carriers, running.</summary>
        public bool Running => Train != null && Train.Places > 0 && HeadwaySeconds > 0;

        /// <summary>The train at this place in the line's runs, made when first asked for.</summary>
        public ShuttleRun RunOf(int run)
        {
            int lo = 0, hi = Runs.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (Runs[mid].Run < run) lo = mid + 1;
                else hi = mid;
            }

            if (lo < Runs.Count && Runs[lo].Run == run) return Runs[lo];
            var r = new ShuttleRun { Run = run };
            Runs.Insert(lo, r);
            return r;
        }

        /// <summary>The train at this place in the line's runs, or null when it has none.</summary>
        public ShuttleRun FindRun(int run)
        {
            foreach (ShuttleRun r in Runs)
            {
                if (r.Run == run) return r;
            }

            return null;
        }

        /// <summary>Takes off the runs from <paramref name="count"/> on (the line runs fewer trains); their vehicles are left behind (their tickets in <paramref name="lost"/>).</summary>
        public void TrimRuns(int count, List<long> lost = null)
        {
            for (int i = Runs.Count - 1; i >= 0; i--)
            {
                if (Runs[i].Run < count) break;
                Stranded += Runs[i].Aboard;
                if (lost != null)
                {
                    foreach (ShuttleLoad t in Runs[i].Tickets)
                    {
                        if (!lost.Contains(t.Ticket)) lost.Add(t.Ticket);
                    }
                }

                Runs.RemoveAt(i);
            }
        }

        /// <summary>Vehicles waiting at both ends and aboard its trains.</summary>
        public int Vehicles
        {
            get
            {
                int n = Ends[0].Vehicles + Ends[1].Vehicles;
                foreach (ShuttleRun r in Runs) n += r.Aboard;
                return n;
            }
        }
    }

    /// <summary>The best way by car with a car shuttle: which line, from which end, door to door seconds, the fare.</summary>
    public struct ShuttleQuote
    {
        public bool Ok;
        public int Line;

        /// <summary>The end it is boarded at (0 the line's first, 1 its far end); it drives off at the other.</summary>
        public int From;

        /// <summary>Seconds of the drive to the terminal: the booking's arrival there.</summary>
        public float DriveThereSeconds;

        /// <summary>Door to door: the drive there, check-in, the wait for a train with room, the run, driving off, the drive on.</summary>
        public float Seconds;

        /// <summary>Of those, the wait for a train with room once through the check-in.</summary>
        public float WaitSeconds;

        /// <summary>The booking it joins (<see cref="CarShuttles.QuoteWith"/>, #1694), or 0 for one of its own.</summary>
        public long Ticket;

        /// <summary>The fare a vehicle, on the line today (<see cref="CarShuttles.FareOf"/>); not in <see cref="Seconds"/>.</summary>
        public long FareCents;

        /// <summary>Seconds with the fare at the value of time.</summary>
        public float GeneralisedSeconds;

        /// <summary>Why there is no quote (empty when Ok): shown where a shuttle is refused.</summary>
        public string Reason;
    }

    /// <summary>
    /// Car shuttles (#1197): road vehicles booked onto rail lines whose trains carry them,
    /// checked in at a terminal, queued in its lanes, driven onto a train standing there, carried
    /// to the other end and driven off. Pure and from simulation state only, in a fixed order,
    /// so every machine of a multiplayer game does the same; saved with <see cref="Write"/>.
    /// </summary>
    public sealed class CarShuttles
    {
        /// <summary>
        /// Layout of <see cref="Write"/>: 2 adds each booking's ticket and the tickets aboard each train (#1197),
        /// 3 the vehicles that do not make up a place yet (#1581),
        /// each line's fares and whether it is the peak season (#1414).
        /// </summary>
        public const byte SaveVersion = 3;

        /// <summary>A line not found among the running lines for this long is closed and its vehicles left behind (lines are rebuilt now and then).</summary>
        public const int GoneSeconds = 30;

        public ShuttleRules Rules = ShuttleRules.Default;

        /// <summary>Whether today is in the peak season (<see cref="ShuttleFares.IsPeak"/>), when the lines' peak fares are charged; set by the caller each day (saved).</summary>
        public bool Peak;

        /// <summary>A line's fares: its operator's, else the ruleset's.</summary>
        public ShuttleFares FaresOf(ShuttleLine line) => line?.Fares ?? ShuttleFares.From(Rules);

        /// <summary>What a vehicle of a kind pays on a line today.</summary>
        public long FareOf(ShuttleLine line, ShuttleVehicle kind) => line?.Fares?.FareOf(kind, Peak) ?? Rules.FareOf(kind);

        readonly List<ShuttleLine> m_Lines = new List<ShuttleLine>();

        /// <summary>The lines, by number.</summary>
        public IReadOnlyList<ShuttleLine> Lines => m_Lines;

        /// <summary>Vehicles left behind by lines that closed, all told.</summary>
        public long Stranded;

        readonly List<ShuttleRelease> m_Released = new List<ShuttleRelease>();

        /// <summary>Bookings whose last vehicles drove off (or were left behind) since the last take, in the order it happened.</summary>
        public IReadOnlyList<ShuttleRelease> Released => m_Released;

        /// <summary>Moves the bookings released so far into <paramref name="into"/> and forgets them.</summary>
        public void TakeReleased(List<ShuttleRelease> into)
        {
            into?.AddRange(m_Released);
            m_Released.Clear();
        }

        void Release(ShuttleLine line, int end, long ticket, ShuttleVehicle kind, ulong tick, bool lost)
        {
            if (ticket == 0) return;
            m_Released.Add(new ShuttleRelease
            {
                Line = line.Number, End = end, Ticket = ticket, Kind = kind, Tick = tick,
                Beyond = !lost && end == line.Beyond, Lost = lost,
            });
        }

        // Every ticket of a line, waiting or aboard, left behind.
        void LoseAll(ShuttleLine line, ulong tick)
        {
            var seen = new HashSet<long>();
            for (int e = 0; e < 2; e++)
            {
                foreach (ShuttleArrival a in line.Ends[e].Waiting)
                {
                    if (a.Ticket != 0 && seen.Add(a.Ticket)) Release(line, e, a.Ticket, a.Kind, tick, true);
                }
            }

            foreach (ShuttleRun r in line.Runs)
            {
                foreach (ShuttleLoad t in r.Tickets)
                {
                    if (seen.Add(t.Ticket)) Release(line, r.BoundFor, t.Ticket, t.Kind, tick, true);
                }
            }
        }

        /// <summary>
        /// The line runs <paramref name="count"/> trains now: the runs beyond are taken off and their
        /// vehicles left behind (their bookings released as lost).
        /// </summary>
        public void TrimRuns(ShuttleLine line, int count, ulong nowTick)
        {
            if (line == null) return;
            var lost = new List<long>();
            line.TrimRuns(count, lost);
            foreach (long ticket in lost) Release(line, 0, ticket, ShuttleVehicle.None, nowTick, true);
        }

        /// <summary>
        /// Sets the buildings at the line's two ends (#1197): each end's booths, lane metres and loading
        /// lanes (0: an ordinary station, where nobody boards), and which end is beyond the map edge
        /// (-1 none; that end's terminal is the rules'). Bookings waiting at an end that is no longer
        /// a terminal are left behind.
        /// </summary>
        public void SetEnds(ShuttleLine line, (int booths, int laneMetres, int loadingLanes) first, (int booths, int laneMetres, int loadingLanes) far, int beyond, ulong nowTick)
        {
            if (line == null) return;
            line.Beyond = beyond == 0 || beyond == 1 ? beyond : -1;
            var ends = new[] { first, far };
            for (int e = 0; e < 2; e++)
            {
                if (e == line.Beyond) line.Ends[e].Set(Rules);
                else line.Ends[e].Set(ends[e].booths, ends[e].laneMetres, ends[e].loadingLanes);
                if (line.Ends[e].IsTerminal || line.Ends[e].Waiting.Count == 0) continue;
                foreach (ShuttleArrival a in line.Ends[e].Waiting)
                {
                    line.Stranded += a.Count;
                    Release(line, e, a.Ticket, a.Kind, nowTick, true);
                }

                line.Ends[e].Waiting.Clear();
            }
        }

        public ShuttleLine Find(int number)
        {
            int i = IndexOf(number);
            return i >= 0 ? m_Lines[i] : null;
        }

        int IndexOf(int number)
        {
            int lo = 0, hi = m_Lines.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                int n = m_Lines[mid].Number;
                if (n == number) return mid;
                if (n < number) lo = mid + 1;
                else hi = mid - 1;
            }

            return ~lo;
        }

        /// <summary>
        /// The line of this number as it runs now: made when new, its train, ends, run times
        /// and headway set, and marked seen at <paramref name="nowTick"/>.
        /// </summary>
        public ShuttleLine Keep(int number, ShuttleTrain train, float x0, float z0, float x1, float z1, float secondsOut, float secondsBack, int headwaySeconds, ulong nowTick)
        {
            int i = IndexOf(number);
            ShuttleLine line;
            if (i >= 0) line = m_Lines[i];
            else
            {
                line = new ShuttleLine { Number = number };
                // Terminals by the rules until the line's buildings are set (SetEnds).
                line.Ends[0].Set(Rules);
                line.Ends[1].Set(Rules);
                m_Lines.Insert(~i, line);
            }

            line.Train = train;
            line.X0 = x0;
            line.Z0 = z0;
            line.X1 = x1;
            line.Z1 = z1;
            line.SecondsOut = Math.Max(0f, secondsOut);
            line.SecondsBack = Math.Max(0f, secondsBack);
            line.HeadwaySeconds = Math.Max(0, headwaySeconds);
            line.SeenTick = nowTick;
            return line;
        }

        /// <summary>
        /// Closes the lines not seen for <see cref="GoneSeconds"/> (the line was taken away or
        /// no longer runs shuttle trains): the vehicles waiting and aboard are left behind. A line
        /// read from a save counts from the tick it was read at (<see cref="Read"/>, <see cref="SeeAll"/>).
        /// </summary>
        public int CloseGone(ulong nowTick, int ticksPerSecond)
        {
            ulong grace = (ulong)GoneSeconds * (ulong)Math.Max(1, ticksPerSecond);
            int closed = 0;
            for (int i = m_Lines.Count - 1; i >= 0; i--)
            {
                ShuttleLine l = m_Lines[i];
                if (nowTick < l.SeenTick + grace) continue;
                CloseAt(i);
                closed++;
            }

            return closed;
        }

        /// <summary>Closes line <paramref name="number"/> now: its vehicles are left behind.</summary>
        public bool Close(int number)
        {
            int i = IndexOf(number);
            if (i < 0) return false;
            CloseAt(i);
            return true;
        }

        void CloseAt(int index)
        {
            ShuttleLine l = m_Lines[index];
            long left = l.Vehicles;
            Stranded += left;
            LoseAll(l, l.SeenTick);
            m_Lines.RemoveAt(index);
        }

        // Why a line takes nobody of a kind from an end, in the quote's reason.
        static bool Refuses(ShuttleLine line, int from, ShuttleVehicle kind, out ShuttleQuote q)
        {
            q = new ShuttleQuote { Line = line?.Number ?? 0, From = from, GeneralisedSeconds = float.PositiveInfinity };
            if (line == null || (uint)from > 1)
            {
                // TRANSLATORS: why a car trip cannot take a car shuttle (a train that carries road vehicles between two terminals), shown where the shuttle is refused.
                q.Reason = Translations.Mark("No such car shuttle.");
                return true;
            }

            if (!line.Running)
            {
                // TRANSLATORS: why a car trip cannot take a car shuttle (a train that carries road vehicles between two terminals), shown where the shuttle is refused.
                q.Reason = Translations.Mark("The car shuttle does not run now.");
                return true;
            }

            if (line.Train.PlacesFor(kind) <= 0)
            {
                q.Reason = kind == ShuttleVehicle.Lorry
                    // TRANSLATORS: why a car trip cannot take a car shuttle (a train that carries road vehicles between two terminals), shown where the shuttle is refused.
                    ? Translations.Mark("This shuttle carries no lorries.")
                    // TRANSLATORS: why a car trip cannot take a car shuttle (a train that carries road vehicles between two terminals), shown where the shuttle is refused.
                    : Translations.Mark("This shuttle carries only lorries.");
                return true;
            }

            if (!line.Ends[from].IsTerminal || !line.Ends[1 - from].IsTerminal)
            {
                // TRANSLATORS: why a road vehicle cannot take a car shuttle (a train that carries road vehicles between two terminals): one of its ends is an ordinary station.
                q.Reason = Translations.Mark("Road vehicles board car shuttles only at shuttle terminals.");
                return true;
            }

            return false;
        }

        /// <summary>
        /// A booking for <paramref name="count"/> vehicles of <paramref name="kind"/> reaching end
        /// <paramref name="from"/> of a line at <paramref name="arrivesTick"/>: whether it runs,
        /// takes them and has room in the lanes, and the seconds from reaching the terminal to
        /// driving off at the other end (check-in, the trains ahead full of the vehicles already
        /// queued, half a headway, the run, driving off). Not Ok with the reason otherwise.
        /// </summary>
        public ShuttleQuote Quote(ShuttleLine line, int from, ShuttleVehicle kind, int count, ulong arrivesTick, int ticksPerSecond)
        {
            if (Refuses(line, from, kind, out ShuttleQuote q)) return q;
            count = Math.Max(1, count);
            ShuttleTerminal end = line.Ends[from];
            if (end.QueueMetres(Rules) + (long)count * Rules.MetresOf(kind) > end.LaneMetres)
            {
                // TRANSLATORS: why a car trip cannot take a car shuttle (a train that carries road vehicles between two terminals), shown where the shuttle is refused.
                q.Reason = Translations.Mark("The shuttle terminal's queueing lanes are full.");
                return q;
            }

            int tps = Math.Max(1, ticksPerSecond);
            ulong ready = ReadyTick(end, count, arrivesTick, tps);
            return Ride(line, from, kind, q, (ready - arrivesTick) / (float)tps, Ahead(line, end, end.Waiting.Count));
        }

        /// <summary>
        /// The same for a lorry that joins one booked before, in whose place it rides (#1694): it takes no lane of its own, so
        /// full lanes do not stop it, and only those ahead of that booking are ahead of it. <paramref name="queued"/>: the
        /// booking is at the terminal (false: it is still driving there). Not Ok when it has gone aboard already, and when a
        /// lorry that is there in <paramref name="thereSeconds"/> would come after its train; without a reason then, for it may book a place.
        /// </summary>
        public ShuttleQuote QuoteWith(ShuttleLine line, int from, ShuttleVehicle kind, long ticket, bool queued, float thereSeconds, ulong nowTick, int ticksPerSecond)
        {
            if (Refuses(line, from, kind, out ShuttleQuote q)) return q;
            ShuttleTerminal end = line.Ends[from];
            int at = queued ? end.Waiting.FindIndex(a => a.Ticket == ticket) : end.Waiting.Count;
            if (ticket == 0 || at < 0) return q;

            int tps = Math.Max(1, ticksPerSecond);
            ulong arrives = nowTick + (ulong)Math.Round(Math.Max(0f, thereSeconds) * tps);
            float checkIn = !queued ? (ReadyTick(end, 1, arrives, tps) - arrives) / (float)tps
                : end.Waiting[at].ReadyTick > nowTick ? (end.Waiting[at].ReadyTick - nowTick) / (float)tps : 0f;
            ShuttleQuote own = Ride(line, from, kind, q, checkIn, Ahead(line, end, at));
            if (thereSeconds > (queued ? checkIn : 0f) + own.WaitSeconds) return q;

            // The wait of one at the terminal runs while this one drives there.
            if (queued) own.Seconds -= thereSeconds;
            own.Ticket = ticket;
            return own;
        }

        // The vehicles of the first bookings of a queue that take places of the line's train.
        static int Ahead(ShuttleLine line, ShuttleTerminal end, int bookings)
        {
            int ahead = 0;
            for (int i = 0; i < bookings; i++)
            {
                if (line.Train.PlacesFor(end.Waiting[i].Kind) > 0) ahead += end.Waiting[i].Count;
            }

            return ahead;
        }

        // The quote of one through the check-in in so many seconds, with so many vehicles before it: the wait, the run, driving off.
        ShuttleQuote Ride(ShuttleLine line, int from, ShuttleVehicle kind, ShuttleQuote q, float checkIn, int ahead)
        {
            int places = line.Train.PlacesFor(kind);
            int trainsAhead = ahead / places;
            float wait = (trainsAhead + 0.5f) * line.HeadwaySeconds;
            float run = from == 0 ? line.SecondsOut : line.SecondsBack;
            int lanes = Math.Max(1, line.Ends[1 - from].LoadingLanes);
            // Half a train's vehicles drive off ahead of it, on average.
            float off = 0.5f * places / lanes * Rules.DriveOffSeconds;
            q.Ok = true;
            q.WaitSeconds = wait;
            q.Seconds = checkIn + wait + run + off;
            q.FareCents = FareOf(line, kind);
            q.Reason = string.Empty;
            return q;
        }

        // Through the check-in: its booths in turn, after the vehicles booked before.
        ulong ReadyTick(ShuttleTerminal end, int count, ulong arrivesTick, int tps)
        {
            ulong start = Math.Max(arrivesTick, end.CheckInFreeTick);
            int booths = Math.Max(1, end.Booths);
            long ticks = ((long)count * Rules.CheckInSeconds * tps + booths - 1) / booths;
            return start + (ulong)Math.Max(0L, ticks);
        }

        /// <summary>
        /// Books <paramref name="count"/> vehicles of <paramref name="kind"/> onto line
        /// <paramref name="number"/> from end <paramref name="from"/>, reaching it at
        /// <paramref name="arrivesTick"/>: they queue at the check-in and then in the lanes. False,
        /// booking nothing, when <see cref="Quote"/> refuses.
        /// </summary>
        public bool Book(int number, int from, ShuttleVehicle kind, int count, ulong arrivesTick, int ticksPerSecond, long ticket = 0)
        {
            ShuttleLine line = Find(number);
            if (!Quote(line, from, kind, count, arrivesTick, ticksPerSecond).Ok) return false;
            count = Math.Max(1, count);
            ShuttleTerminal end = line.Ends[from];
            ulong ready = ReadyTick(end, count, arrivesTick, Math.Max(1, ticksPerSecond));
            end.CheckInFreeTick = ready;
            end.Waiting.Add(new ShuttleArrival { Kind = kind, Count = count, ArrivesTick = arrivesTick, ReadyTick = ready, Ticket = ticket });
            return true;
        }

        /// <summary>
        /// A train of the line standing at end <paramref name="end"/>, at <paramref name="nowTick"/>:
        /// the vehicles aboard bound here drive off, a lane's worth a move from the front carrier
        /// back; once it is empty of them, the vehicles through check-in drive on, first come
        /// first served (one that finds no place of its kind waits for the next train), each onto
        /// the front-most carrier with a place for it. Gives the vehicles moved.
        /// </summary>
        public int Work(ShuttleLine line, int run, int end, ulong nowTick, int ticksPerSecond, ulong departsTick = ulong.MaxValue)
        {
            if (line?.Train == null || (uint)end > 1) return 0;
            ShuttleTrain train = line.Train;
            ShuttleRun r = line.RunOf(run);
            Fit(line, r, train.Carriers, nowTick);
            if (nowTick < r.NextMoveTick) return 0;
            int tps = Math.Max(1, ticksPerSecond);
            ShuttleTerminal at = line.Ends[end];
            int lanes = Math.Max(1, at.LoadingLanes);
            int moved = 0;
            if (r.BoundFor == end && r.Aboard > 0)
            {
                for (int c = 0; c < r.Cars.Length && moved < lanes; c++)
                {
                    while (moved < lanes && (r.Lorries[c] > 0 || r.Coaches[c] > 0 || r.Cars[c] > 0))
                    {
                        ShuttleVehicle kind = r.Lorries[c] > 0 ? ShuttleVehicle.Lorry : r.Coaches[c] > 0 ? ShuttleVehicle.Coach : ShuttleVehicle.Car;
                        if (kind == ShuttleVehicle.Lorry) r.Lorries[c]--;
                        else if (kind == ShuttleVehicle.Coach) r.Coaches[c]--;
                        else r.Cars[c]--;
                        Release(line, end, r.Unload(c, kind), kind, nowTick, false);
                        moved++;
                    }
                }

                line.DrivenOff += moved;
                r.NextMoveTick = nowTick + (ulong)(Rules.DriveOffSeconds * tps);
                return moved;
            }

            // Boarding has closed: the train leaves on time with whoever is aboard.
            ulong closes = (ulong)Math.Max(0, Rules.BoardingClosesSeconds) * (ulong)tps;
            if (departsTick != ulong.MaxValue && (departsTick <= closes || nowTick + (ulong)(Rules.DriveOnSeconds * tps) > departsTick - closes))
            {
                return 0;
            }

            if (!at.IsTerminal || !line.Ends[1 - end].IsTerminal) return 0;
            for (int i = 0; i < at.Waiting.Count && moved < lanes;)
            {
                ShuttleArrival a = at.Waiting[i];
                if (a.ReadyTick > nowTick)
                {
                    i++;
                    continue;
                }

                int carrier = -1;
                for (int c = 0; c < train.Carriers; c++)
                {
                    if (train.HasRoom(c, r.Cars[c], r.Coaches[c], r.Lorries[c], a.Kind))
                    {
                        carrier = c;
                        break;
                    }
                }

                if (carrier < 0)
                {
                    i++;
                    continue;
                }

                if (a.Kind == ShuttleVehicle.Lorry) r.Lorries[carrier]++;
                else if (a.Kind == ShuttleVehicle.Coach) r.Coaches[carrier]++;
                else r.Cars[carrier]++;
                r.Load(a.Ticket, carrier, a.Kind);
                r.BoundFor = (byte)(1 - end);
                m_Waited++;
                m_WaitTicks += nowTick > a.ArrivesTick ? (long)(nowTick - a.ArrivesTick) : 0;
                moved++;
                a.Count--;
                if (a.Count <= 0) at.Waiting.RemoveAt(i);
                else at.Waiting[i] = a;
            }

            if (moved > 0)
            {
                line.Boarded += moved;
                r.NextMoveTick = nowTick + (ulong)(Rules.DriveOnSeconds * tps);
            }

            return moved;
        }

        // Vehicles that drove on at a terminal on the map since the last take, and the ticks they had waited there (#1414).
        int m_Waited;
        long m_WaitTicks;

        /// <summary>
        /// The vehicles that drove onto trains (<see cref="Work"/>) since the last take, and the ticks they had waited since
        /// they came to the check-in, together (issue #1414). Taken after each step, so there are none to save.
        /// </summary>
        public (int vehicles, long ticks) TakeWaits()
        {
            (int, long) waits = (m_Waited, m_WaitTicks);
            m_Waited = 0;
            m_WaitTicks = 0;
            return waits;
        }

        // Sizes a run for its train; the vehicles that no longer fit are left behind.
        void Fit(ShuttleLine line, ShuttleRun r, int carriers, ulong nowTick)
        {
            int lost = r.Fit(carriers);
            if (lost > 0) line.Stranded += lost;
            foreach (long ticket in r.LostTickets) Release(line, r.BoundFor, ticket, ShuttleVehicle.None, nowTick, true);
            r.LostTickets.Clear();
        }

        /// <summary>
        /// A train of the line away beyond the map edge (#1197, <see cref="ShuttleLine.Beyond"/>), at
        /// <paramref name="nowTick"/>: everything aboard bound there drives off at once (it has left the
        /// map), then everything waiting there and through check-in drives on, as far as the train
        /// takes it, bound for the end on the map. Gives the vehicles moved.
        /// </summary>
        public int CarryBeyond(ShuttleLine line, int run, ulong nowTick)
        {
            if (line?.Train == null || line.Beyond < 0) return 0;
            int end = line.Beyond;
            ShuttleTrain train = line.Train;
            ShuttleRun r = line.RunOf(run);
            Fit(line, r, train.Carriers, nowTick);
            int moved = 0;
            if (r.BoundFor == end)
            {
                foreach (ShuttleLoad t in r.Tickets) Release(line, end, t.Ticket, t.Kind, nowTick, false);
                r.Tickets.Clear();
                int off = r.Aboard;
                for (int c = 0; c < r.Cars.Length; c++) r.Cars[c] = r.Coaches[c] = r.Lorries[c] = 0;
                line.DrivenOff += off;
                moved += off;
                r.BoundFor = (byte)(1 - end);
            }

            if (!line.Ends[1 - end].IsTerminal) return moved;
            ShuttleTerminal at = line.Ends[end];
            for (int i = 0; i < at.Waiting.Count;)
            {
                ShuttleArrival a = at.Waiting[i];
                int carrier = -1;
                if (a.ReadyTick <= nowTick)
                {
                    for (int c = 0; c < train.Carriers; c++)
                    {
                        if (train.HasRoom(c, r.Cars[c], r.Coaches[c], r.Lorries[c], a.Kind))
                        {
                            carrier = c;
                            break;
                        }
                    }
                }

                if (carrier < 0)
                {
                    i++;
                    continue;
                }

                if (a.Kind == ShuttleVehicle.Lorry) r.Lorries[carrier]++;
                else if (a.Kind == ShuttleVehicle.Coach) r.Coaches[carrier]++;
                else r.Cars[carrier]++;
                r.Load(a.Ticket, carrier, a.Kind);
                r.BoundFor = (byte)(1 - end);
                line.Boarded++;
                moved++;
                a.Count--;
                if (a.Count <= 0) at.Waiting.RemoveAt(i);
                else at.Waiting[i] = a;
            }

            return moved;
        }

        // TRANSLATORS: why a car trip cannot take a car shuttle (a train that carries road vehicles between two terminals): none is running.
        static readonly string NoneRuns = Translations.Mark("No car shuttle runs now.");

        /// <summary>
        /// The best car-shuttle trip from (fromX, fromZ) to (toX, toZ) for <paramref name="count"/>
        /// vehicles of <paramref name="kind"/> leaving at <paramref name="nowTick"/>:
        /// <paramref name="driveSeconds"/> gives the seconds of a drive between two points
        /// (negative where there is no way by road). Every running line both ways, in number
        /// order; the fewest generalised seconds (the fare at <paramref name="valueOfTimeCentsPerHour"/>)
        /// wins, the first among equals. Not Ok when none takes the trip. With
        /// <paramref name="onTheWay"/>, only terminals on the way: the straight lines to the
        /// first and from the other at most twice the trip's and 3 km more (no road searches
        /// for a shuttle far out of the way). <paramref name="join"/>: a booking it may join on a line, from an end, that is so
        /// many seconds away (#1694), asked before a place of its own; not Ok when there is none.
        /// </summary>
        public ShuttleQuote BestTrip(float fromX, float fromZ, float toX, float toZ, ShuttleVehicle kind, int count,
            Func<float, float, float, float, float> driveSeconds, long valueOfTimeCentsPerHour, ulong nowTick, int ticksPerSecond, bool onTheWay = false, Func<ShuttleLine, int, float, ShuttleQuote> join = null)
        {
            double direct = Math.Sqrt((toX - fromX) * (double)(toX - fromX) + (toZ - fromZ) * (double)(toZ - fromZ));
            var best = new ShuttleQuote { Line = 0, From = -1, GeneralisedSeconds = float.PositiveInfinity, Reason = NoneRuns };
            if (driveSeconds == null) return best;
            double centsPerSecond = Math.Max(1, valueOfTimeCentsPerHour) / 3600.0;
            int tps = Math.Max(1, ticksPerSecond);
            foreach (ShuttleLine line in m_Lines)
            {
                // A line to beyond the map edge takes trips out of the map and in, not across it (#1197).
                if (!line.Running || line.Beyond >= 0) continue;
                for (int from = 0; from < 2; from++)
                {
                    float ax = from == 0 ? line.X0 : line.X1, az = from == 0 ? line.Z0 : line.Z1;
                    float bx = from == 0 ? line.X1 : line.X0, bz = from == 0 ? line.Z1 : line.Z0;
                    if (onTheWay && Math.Sqrt((ax - fromX) * (double)(ax - fromX) + (az - fromZ) * (double)(az - fromZ))
                        + Math.Sqrt((toX - bx) * (double)(toX - bx) + (toZ - bz) * (double)(toZ - bz)) > 2.0 * direct + 3000.0)
                    {
                        continue;
                    }

                    float there = driveSeconds(fromX, fromZ, ax, az);
                    if (there < 0f) continue;
                    float on = driveSeconds(bx, bz, toX, toZ);
                    if (on < 0f) continue;
                    ShuttleQuote q = join?.Invoke(line, from, there) ?? default;
                    if (!q.Ok) q = Quote(line, from, kind, count, nowTick + (ulong)Math.Round(there * tps), tps);
                    if (!q.Ok)
                    {
                        if (!best.Ok) best.Reason = q.Reason;
                        continue;
                    }

                    q.DriveThereSeconds = there;
                    q.Seconds += there + on;
                    q.GeneralisedSeconds = q.Seconds + (float)(q.FareCents / centsPerSecond);
                    if (q.GeneralisedSeconds < best.GeneralisedSeconds) best = q;
                }
            }

            return best;
        }

        /// <summary>
        /// Whether a trip should take the shuttle rather than the road: when there is no way by
        /// road (<paramref name="roadSeconds"/> 0 or less), or the shuttle's generalised seconds are
        /// fewer than the road's (<paramref name="roadCents"/> at the value of time).
        /// </summary>
        public static bool BeatsRoad(in ShuttleQuote shuttle, float roadSeconds, long roadCents, long valueOfTimeCentsPerHour)
        {
            if (!shuttle.Ok) return false;
            if (roadSeconds <= 0f) return true;
            double centsPerSecond = Math.Max(1, valueOfTimeCentsPerHour) / 3600.0;
            return shuttle.GeneralisedSeconds < roadSeconds + roadCents / centsPerSecond;
        }

        /// <summary>
        /// The lines' queues, the vehicles on their trains and their totals: the layout byte
        /// (<see cref="SaveVersion"/>), the vehicles left behind all told, then each line in number
        /// order: number, boarded, driven off, left behind; each end (check-in free tick, then each
        /// booking: kind, count, arrival and ready ticks, and since layout 2 its ticket); each train by
        /// run (run, bound for, next move tick, carriers, then each carrier's cars, coaches and lorries,
        /// and since layout 2 the bookings aboard: ticket, kind, carrier, count); and since layout 3 the
        /// vehicles that do not make up a place yet, for each end cars, coaches and lorries, and whether the line
        /// has its own fares (then cars', coaches' and lorries', and the same for the peak season). After the
        /// lines, since layout 3, whether it is the peak season.
        /// </summary>
        public void Write(BinaryWriter w)
        {
            w.Write(SaveVersion);
            w.Write(Stranded);
            w.Write(m_Lines.Count);
            foreach (ShuttleLine l in m_Lines)
            {
                w.Write(l.Number);
                w.Write(l.Boarded);
                w.Write(l.DrivenOff);
                w.Write(l.Stranded);
                foreach (ShuttleTerminal t in l.Ends)
                {
                    w.Write(t.CheckInFreeTick);
                    w.Write(t.Waiting.Count);
                    foreach (ShuttleArrival a in t.Waiting)
                    {
                        w.Write((byte)a.Kind);
                        w.Write(a.Count);
                        w.Write(a.ArrivesTick);
                        w.Write(a.ReadyTick);
                        w.Write(a.Ticket);
                    }
                }

                w.Write(l.Runs.Count);
                foreach (ShuttleRun r in l.Runs)
                {
                    w.Write(r.Run);
                    w.Write(r.BoundFor);
                    w.Write(r.NextMoveTick);
                    w.Write(r.Cars.Length);
                    for (int c = 0; c < r.Cars.Length; c++)
                    {
                        w.Write(r.Cars[c]);
                        w.Write(r.Coaches[c]);
                        w.Write(r.Lorries[c]);
                    }

                    w.Write(r.Tickets.Count);
                    foreach (ShuttleLoad t in r.Tickets)
                    {
                        w.Write(t.Ticket);
                        w.Write((byte)t.Kind);
                        w.Write(t.Carrier);
                        w.Write(t.Count);
                    }
                }

                foreach (long part in l.Parts) w.Write(part);
                w.Write(l.Fares.HasValue);
                if (l.Fares is ShuttleFares f)
                {
                    w.Write(f.Car);
                    w.Write(f.Coach);
                    w.Write(f.Lorry);
                    w.Write(f.PeakCar);
                    w.Write(f.PeakCoach);
                    w.Write(f.PeakLorry);
                }
            }

            w.Write(Peak);
        }

        /// <summary>
        /// Reads what <see cref="Write"/> wrote, in place of what it holds, as untrusted bytes:
        /// counts checked against the bytes left, kinds, ends and numbers checked, so a damaged
        /// or hostile save throws <see cref="InvalidDataException"/>. Each line is seen at
        /// <paramref name="nowTick"/>, so it is kept while the lines are built again.
        /// </summary>
        public void Read(BinaryReader r, ulong nowTick)
        {
            byte layout = r.ReadByte();
            if (layout < 1 || layout > SaveVersion) throw new InvalidDataException($"The save is damaged (car shuttles layout {layout}).");
            var lines = new List<ShuttleLine>();
            long stranded = r.ReadInt64();
            int count = BoundedRead.Count(r, 4 + 24 + 2 * 12 + 4, what: "the car shuttle lines");
            for (int i = 0; i < count; i++)
            {
                var l = new ShuttleLine { Number = r.ReadInt32(), Boarded = r.ReadInt64(), DrivenOff = r.ReadInt64(), Stranded = r.ReadInt64(), SeenTick = nowTick };
                l.Ends[0].Set(Rules);
                l.Ends[1].Set(Rules);
                if (lines.Count > 0 && lines[lines.Count - 1].Number >= l.Number) throw new InvalidDataException("The save is damaged (car shuttle lines out of order).");
                foreach (ShuttleTerminal t in l.Ends)
                {
                    t.CheckInFreeTick = r.ReadUInt64();
                    int waiting = BoundedRead.Count(r, 1 + 4 + 8 + 8 + (layout >= 2 ? 8 : 0), what: "a car shuttle queue");
                    for (int k = 0; k < waiting; k++)
                    {
                        var a = new ShuttleArrival { Kind = (ShuttleVehicle)r.ReadByte(), Count = r.ReadInt32(), ArrivesTick = r.ReadUInt64(), ReadyTick = r.ReadUInt64() };
                        if (layout >= 2) a.Ticket = r.ReadInt64();
                        if (a.Kind < ShuttleVehicle.Car || a.Kind > ShuttleVehicle.Lorry || a.Count < 1) throw new InvalidDataException("The save is damaged (a car shuttle booking).");
                        t.Waiting.Add(a);
                    }
                }

                int runs = BoundedRead.Count(r, 4 + 1 + 8 + 4, what: "a car shuttle's trains");
                for (int k = 0; k < runs; k++)
                {
                    var run = new ShuttleRun { Run = r.ReadInt32(), BoundFor = r.ReadByte(), NextMoveTick = r.ReadUInt64() };
                    if (run.Run < 0 || run.BoundFor > 1 || (l.Runs.Count > 0 && l.Runs[l.Runs.Count - 1].Run >= run.Run))
                        throw new InvalidDataException("The save is damaged (a car shuttle train).");
                    int carriers = BoundedRead.Count(r, 12, what: "a car shuttle train's carriers");
                    run.Fit(carriers);
                    for (int c = 0; c < carriers; c++)
                    {
                        run.Cars[c] = r.ReadInt32();
                        run.Coaches[c] = r.ReadInt32();
                        run.Lorries[c] = r.ReadInt32();
                        if (run.Cars[c] < 0 || run.Coaches[c] < 0 || run.Lorries[c] < 0) throw new InvalidDataException("The save is damaged (a car shuttle carrier).");
                    }

                    if (layout >= 2)
                    {
                        int tickets = BoundedRead.Count(r, 8 + 1 + 4 + 4, what: "a car shuttle train's bookings");
                        for (int t = 0; t < tickets; t++)
                        {
                            var load = new ShuttleLoad { Ticket = r.ReadInt64(), Kind = (ShuttleVehicle)r.ReadByte(), Carrier = r.ReadInt32(), Count = r.ReadInt32() };
                            if (load.Ticket == 0 || load.Kind < ShuttleVehicle.Car || load.Kind > ShuttleVehicle.Lorry || load.Carrier < 0 || load.Carrier >= carriers || load.Count < 1)
                                throw new InvalidDataException("The save is damaged (a car shuttle booking aboard).");
                            run.Tickets.Add(load);
                        }
                    }

                    l.Runs.Add(run);
                }

                if (layout >= 3)
                {
                    for (int p = 0; p < l.Parts.Length; p++)
                    {
                        l.Parts[p] = r.ReadInt64();
                        if (l.Parts[p] < 0) throw new InvalidDataException("The save is damaged (a car shuttle's vehicles short of a place).");
                    }

                    if (r.ReadBoolean())
                    {
                        var fares = new ShuttleFares(r.ReadInt64(), r.ReadInt64(), r.ReadInt64(), r.ReadInt64(), r.ReadInt64(), r.ReadInt64());
                        if (!fares.IsValid) throw new InvalidDataException("The save is damaged (a car shuttle's fares).");
                        l.Fares = fares;
                    }
                }

                lines.Add(l);
            }

            bool peak = layout >= 3 && r.ReadBoolean();

            m_Lines.Clear();
            m_Lines.AddRange(lines);
            m_Released.Clear();
            Stranded = stranded;
            Peak = peak;
        }

        /// <summary>Marks every line seen at <paramref name="nowTick"/> (a game was loaded: its lines are kept while they are built again).</summary>
        public void SeeAll(ulong nowTick)
        {
            foreach (ShuttleLine l in m_Lines) l.SeenTick = nowTick;
        }

        /// <summary>Forgets every line (a new game, or a save without car shuttles).</summary>
        public void Clear()
        {
            m_Lines.Clear();
            m_Released.Clear();
            Stranded = 0;
            Peak = false;
        }
    }
}
