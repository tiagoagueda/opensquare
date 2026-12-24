using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Where a taxi route crosses a runway (issue #1446), or several with no
    /// room to wait between them: where the plane stops short of them, its nose
    /// at the runway-holding position, and where its tail is clear of them,
    /// metres along its path.
    /// </summary>
    public sealed class RunwayCrossing
    {
        public double Stop, Clear;

        /// <summary>The runways, by their place in <see cref="Airfield.Runways"/>.</summary>
        public readonly List<int> Runways = new List<int>();
    }

    public sealed partial class TaxiRoute
    {
        /// <summary>Over a taxiway network (issue #1427): the blocks a landed plane stands on while it waits at <see cref="ExitStop"/>, kept for it from before it lands.</summary>
        public readonly List<int> ExitBlocks = new List<int>();

        /// <summary>Over a network: the taxiways and stands it needs from where it waits, all taken at once (not the runways it crosses).</summary>
        public readonly List<int> WayBlocks = new List<int>();

        /// <summary>Leaving, over a network: the blocks it stands on at the holding position.</summary>
        internal readonly List<int> HoldBlocks = new List<int>();

        /// <summary>Over a network: the runways it crosses, in the order reached (issue #1446).</summary>
        public readonly List<RunwayCrossing> Crossings = new List<RunwayCrossing>();

        /// <summary>Over a network: runways it is so near from the start that it takes them with its way, and those its exit lies beside.</summary>
        internal readonly List<TaxiClaim> StartRunways = new List<TaxiClaim>(), ExitRunways = new List<TaxiClaim>();

        /// <summary>Landed, over a network: where it is clear of its runway, along its taxi-in path, and the speed it turns off at.</summary>
        public double ClearAt, ExitSpeed;

        /// <summary>Leaving, over a network: the line it queues in, whose blocks its planes share.</summary>
        internal TaxiBlocks.TaxiQueue Queue;

        /// <summary>Leaving, over a network: its pushback and its way to the holding position.</summary>
        internal FlightPath PushPath, OutPath;

        Dictionary<int, TaxiClaim> m_ByBlock;

        /// <summary>Its claim on a block, if its way passes it.</summary>
        internal bool ClaimOf(int block, out TaxiClaim claim)
        {
            if (m_ByBlock == null)
            {
                m_ByBlock = new Dictionary<int, TaxiClaim>();
                foreach (TaxiClaim c in Claims) m_ByBlock[c.Block] = c;
            }

            return m_ByBlock.TryGetValue(block, out claim);
        }
    }

    /// <summary>
    /// The taxi blocks of an airport of parts (issues #1427 and #1446;
    /// docs/AVIATION.md "Taxi routes"): each plane's own way over the taxiway
    /// network (<see cref="TaxiRouter"/>), every taxiway in pieces of at most
    /// <see cref="TaxiBlocks.BlockM"/>.
    /// <para>
    /// As on the old single taxiway a plane takes its whole way over taxiways at
    /// once, but the runways on it one at a time: it goes up to the
    /// runway-holding position and crosses when the runway is clear and no
    /// arrival is about to land on it, so a runway is kept only while a plane is
    /// on it. Departures for one runway end follow each other, each a place
    /// behind the one ahead, and wait in line on the last stretch of their
    /// common way; only as many leave their stands as that line has places clear
    /// of the stands, the landed planes' ways and the other runways.
    /// </para>
    /// <para>
    /// No deadlock. A plane that holds taxiways waits only for a runway or for
    /// the place ahead in a line, whose first plane waits only for its runway.
    /// Runways always come free: a plane on the approach has its exit kept for
    /// it or goes around (<see cref="ExitReady"/>), so a landed plane never
    /// waits on a runway. A landed plane waits at its exit for its way, and an
    /// exit is only given when the planes at the exits can still all leave, one
    /// after the other (<see cref="AllCanLeave"/>).
    /// </para>
    /// </summary>
    public sealed partial class TaxiBlocks
    {
        /// <summary>The line of departures for one runway end.</summary>
        internal sealed class TaxiQueue
        {
            public int Index, Places;
            public double Spacing;
        }

        /// <summary>A landed plane goes ahead of those that have waited at their stands less than this long more than it has at its exit, seconds.</summary>
        public const double LandedFirstS = 600;

        /// <summary>With a landed plane held up at its exit longer than this, no other starts its approach to that runway, seconds.</summary>
        public const double HeldUpS = 5;

        /// <summary>A plane has passed a stop once it is this far beyond it, metres.</summary>
        const double PassedM = 1;

        TaxiRouter m_Net;
        double[] m_Pieces; // per taxiway block: from x, z, to x, z
        int[] m_PieceEdge;
        int[] m_Shared; // per block: the line whose departures hold it and one, 0 for none
        bool[] m_In; // per block: a landed plane under way to its stand holds it
        TaxiQueue[] m_Queues;
        readonly Dictionary<(bool outbound, int runway, bool fromA, int stand, AircraftType type), TaxiRoute> m_Routes =
            new Dictionary<(bool, int, bool, int, AircraftType), TaxiRoute>();
        readonly List<Aircraft> m_Arriving = new List<Aircraft>();
        readonly List<Aircraft> m_AtExits = new List<Aircraft>();
        readonly HashSet<int> m_ExitKept = new HashSet<int>();
        readonly HashSet<int> m_Blocked = new HashSet<int>();
        readonly List<TaxiRoute> m_Waiting = new List<TaxiRoute>();

        /// <summary>Whether the planes go over a taxiway network, each its own way (an airport of parts).</summary>
        public bool IsNetwork => m_Net != null;

        /// <summary>Cuts the network's edges into blocks; how many.</summary>
        int CutNetwork()
        {
            var pieces = new List<double>();
            var edges = new List<int>();
            for (int e = 0; e < m_Net.EdgeCount; e++)
            {
                m_Net.EdgeAt(e, out double ax, out double az, out double bx, out double bz);
                double length = Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                int n = Math.Max(1, (int)Math.Ceiling(length / BlockM - 1e-9));
                for (int k = 0; k < n; k++)
                {
                    double t0 = k / (double)n, t1 = (k + 1) / (double)n;
                    pieces.Add(ax + (bx - ax) * t0);
                    pieces.Add(az + (bz - az) * t0);
                    pieces.Add(ax + (bx - ax) * t1);
                    pieces.Add(az + (bz - az) * t1);
                    edges.Add(e);
                }
            }

            m_Pieces = pieces.ToArray();
            m_PieceEdge = edges.ToArray();
            return edges.Count;
        }

        static double SegmentDistance(double[] s, int k, FlightPoint p)
        {
            double ax = s[k * 4], az = s[k * 4 + 1], dx = s[k * 4 + 2] - ax, dz = s[k * 4 + 3] - az, l2 = dx * dx + dz * dz;
            double u = l2 > 1e-12 ? Math.Max(0, Math.Min(1, ((p.X - ax) * dx + (p.Z - az) * dz) / l2)) : 0;
            double cx = ax + dx * u - p.X, cz = az + dz * u - p.Z;
            return Math.Sqrt(cx * cx + cz * cz);
        }

        /// <summary>The taxiway and stand blocks are looked up by squares this large; one lists those within <see cref="CellReachM"/> of it, metres.</summary>
        const double CellM = 100, CellReachM = 100;

        Dictionary<(int x, int z), List<int>> m_Cells;
        static readonly List<int> s_None = new List<int>();

        /// <summary>The taxiway and stand blocks that may be within <see cref="CellReachM"/> of a point.</summary>
        List<int> BlocksNear(FlightPoint p)
        {
            if (m_Cells == null)
            {
                m_Cells = new Dictionary<(int, int), List<int>>();
                for (int b = 0; b < TaxiwayBlocks + Airfield.Stands.Count; b++)
                {
                    double[] s = b < TaxiwayBlocks ? m_Pieces : m_Lanes;
                    int k = (b < TaxiwayBlocks ? b : b - TaxiwayBlocks) * 4;
                    int x0 = Cell(Math.Min(s[k], s[k + 2]) - CellReachM), x1 = Cell(Math.Max(s[k], s[k + 2]) + CellReachM);
                    int z0 = Cell(Math.Min(s[k + 1], s[k + 3]) - CellReachM), z1 = Cell(Math.Max(s[k + 1], s[k + 3]) + CellReachM);
                    for (int x = x0; x <= x1; x++)
                    {
                        for (int z = z0; z <= z1; z++)
                        {
                            if (!m_Cells.TryGetValue((x, z), out List<int> cell)) m_Cells[(x, z)] = cell = new List<int>();
                            cell.Add(b);
                        }
                    }
                }
            }

            return m_Cells.TryGetValue((Cell(p.X), Cell(p.Z)), out List<int> near) ? near : s_None;
        }

        static int Cell(double metres) => (int)Math.Floor(metres / CellM);

        // ---------------------------------------------------------------- after an edit

        /// <summary>The planes the airport takes on each runway, as when the blocks were made.</summary>
        List<AircraftType>[] m_Taken;

        List<AircraftType>[] TakenBy()
        {
            var taken = new List<AircraftType>[Airfield.Runways.Count];
            for (int r = 0; r < taken.Length; r++) taken[r] = new List<AircraftType>(TypesOf(r));
            return taken;
        }

        /// <summary>
        /// Takes over the airport as read again when nothing its blocks follow from
        /// has changed (another airport was edited): the same ways
        /// (<see cref="Air.Airfield.KeepWaysOf"/>) and the same planes on each
        /// runway. False when the blocks have to be made again.
        /// </summary>
        public bool Adopt(Airfield airfield, IReadOnlyList<AircraftType> types)
        {
            if (m_Net == null || airfield == null || !ReferenceEquals(types, Types) || !ReferenceEquals(airfield.Router, m_Net)) return false;
            Airfield was = Airfield;
            Airfield = airfield;
            List<AircraftType>[] now = TakenBy();
            for (int r = 0; r < now.Length; r++)
            {
                bool same = now[r].Count == m_Taken[r].Count;
                for (int i = 0; same && i < now[r].Count; i++) same = ReferenceEquals(now[r][i], m_Taken[r][i]);
                if (same) continue;
                Airfield = was;
                return false;
            }

            return true;
        }

        // ---------------------------------------------------------------- routes

        TaxiRoute NetworkRoute(Aircraft a)
        {
            bool outbound;
            switch (a.Phase)
            {
                case FlightPhase.Approach:
                case FlightPhase.Landing:
                case FlightPhase.TaxiIn:
                    outbound = false;
                    break;
                case FlightPhase.AtStand:
                case FlightPhase.Pushback:
                case FlightPhase.TaxiOut:
                case FlightPhase.Holding:
                    outbound = true;
                    break;
                default:
                    return null;
            }

            if (a.Taxi != null && a.Taxi.Fits(this, a, outbound)) return a.Taxi;
            if (a.Type == null || a.Runway < 0 || a.Runway >= Airfield.Runways.Count) return null;
            var key = (outbound, a.Runway, a.FromA, a.Stand, a.Type);
            if (!m_Routes.TryGetValue(key, out TaxiRoute route))
            {
                route = NewRoute(outbound, a.Runway, a.FromA, a.Stand, a.Type);
                int stand = Airfield.StandIndex(a.Stand);
                if (!(outbound ? MakeDeparture(route, stand) : MakeArrival(route, stand))) route = null;
                m_Routes[key] = route;
            }

            a.Taxi = route;
            return route;
        }

        TaxiRoute NewRoute(bool outbound, int runway, bool fromA, int stand, AircraftType type) =>
            new TaxiRoute { Blocks = this, Outbound = outbound, FromA = fromA, Stand = stand, Runway = runway, Type = type, Release = type.Length * 0.5 + ClearanceM };

        bool IsRunway(int block) => m_RunwayOf[block] >= 0;

        bool MakeDeparture(TaxiRoute route, int stand)
        {
            DepartureTaxi way = m_Net.Departure(route.Runway, route.FromA, route.Type, stand);
            if (way == null) return false;
            var swept = new List<TaxiClaim>();
            ClaimNetwork(way.Pushback, route.Type, -1, null, swept, out _, out _);
            foreach (TaxiClaim c in swept)
            {
                if (IsRunway(c.Block)) route.StartRunways.Add(new TaxiClaim(c.Block, 0, 0));
                else route.PushBlocks.Add(c.Block);
            }

            ClaimNetwork(way.TaxiOut, route.Type, -1, null, route.Claims, out _, out _);
            route.OutLength = way.TaxiOut.Length;
            route.PushPath = way.Pushback;
            route.OutPath = way.TaxiOut;
            // It ends at the holding position of its own runway, which it takes by lining up.
            int own = RunwayBlockIndex(route.Runway);
            route.Claims.RemoveAll(c => c.Block == own && c.To >= route.OutLength - 1e-6);
            SplitRunways(route, way.TaxiOut, 0);
            foreach (TaxiClaim c in route.Claims)
            {
                if (IsRunway(c.Block)) continue;
                route.WayBlocks.Add(c.Block);
                if (c.To >= route.OutLength - 1e-6) route.HoldBlocks.Add(c.Block);
            }

            route.Queue = QueueOf(route.Runway, route.FromA);
            route.Spacing = route.Queue.Spacing;
            route.BayPlaces = route.Queue.Places;
            while (route.BayPlaces > 0 && route.PlaceAt(route.BayPlaces) < PassedM) route.BayPlaces--;
            return true;
        }

        /// <summary>A landed plane's route; with <paramref name="exitOnly"/> only the blocks of its exit are worked out.</summary>
        bool MakeArrival(TaxiRoute route, int stand, bool exitOnly = false)
        {
            ArrivalTaxi way = m_Net.Arrival(route.Runway, route.FromA, route.Type, stand);
            if (way == null) return false;
            ClaimNetwork(way.TaxiIn, route.Type, route.Runway, way.ExitEdges, route.Claims, out double clear, out double junction, exitOnly ? way.PastHolding + 2 * SampleM : double.PositiveInfinity);
            route.ClearAt = clear;
            route.ExitSpeed = way.ExitSpeed;
            // Clear of the runway, past its holding position where that leaves the taxiway beyond free.
            route.ExitStop = Math.Max(Math.Min(1, way.TaxiIn.Length), Math.Max(clear, Math.Min(way.PastHolding, junction - SampleM)));
            if (!exitOnly) SplitRunways(route, way.TaxiIn, route.ExitStop);
            foreach (TaxiClaim c in route.Claims)
            {
                if (IsRunway(c.Block)) continue;
                if (c.From <= route.ExitStop) route.ExitBlocks.Add(c.Block);
                else route.WayBlocks.Add(c.Block);
            }

            return true;
        }

        /// <summary>
        /// Sorts out the runways on a route: those near where it waits
        /// (<paramref name="from"/>) or before it, and the others as crossings,
        /// each with its stop; two with no room to wait between them are one.
        /// </summary>
        void SplitRunways(TaxiRoute route, FlightPath path, double from)
        {
            double half = route.Type.Length * 0.5;
            RunwayCrossing last = null;
            foreach (TaxiClaim c in route.Claims)
            {
                int r = m_RunwayOf[c.Block];
                if (r < 0) continue;
                if (!route.Outbound && c.From <= from)
                {
                    route.ExitRunways.Add(c);
                    continue;
                }

                double stop = Math.Min(m_Net.LastBeyond(path, r, m_Net.HoldingOf(r), c.From) - half, c.From - PassedM), clear = c.To + route.Release;
                if (last != null && stop < last.Clear)
                {
                    last.Clear = Math.Max(last.Clear, clear);
                    last.Runways.Add(r);
                }
                else if (stop <= from + PassedM) route.StartRunways.Add(c);
                else route.Crossings.Add(last = new RunwayCrossing { Stop = stop, Clear = clear, Runways = { r } });
            }
        }

        /// <summary>
        /// As <see cref="Claim"/> over the network. A landed plane on the runway
        /// <paramref name="ownRunway"/> claims only the taxiways it takes itself
        /// until it is clear of it (the runway keeps the others away);
        /// <paramref name="junction"/> is where, clear of the runway, it first
        /// comes near another than those of its exit (<paramref name="exit"/>).
        /// Clear of it, only the way up to <paramref name="until"/> is looked at.
        /// </summary>
        void ClaimNetwork(FlightPath path, AircraftType type, int ownRunway, HashSet<int> exit, List<TaxiClaim> into, out double clear, out double junction,
            double until = double.PositiveInfinity)
        {
            clear = 0;
            junction = path.Length;
            double reach = Reach(type);
            var from = new Dictionary<int, double>();
            var to = new Dictionary<int, double>();
            var order = new List<int>();
            bool onOwn = ownRunway >= 0, seenJunction = false;
            int samples = Math.Max(1, (int)Math.Ceiling(path.Length / SampleM));
            for (int i = 0; i <= samples; i++)
            {
                double d = path.Length * i / samples;
                FlightPoint p = path.PointAt(d);
                if (onOwn && !OnRunway(Airfield.Runways[ownRunway], p, reach))
                {
                    onOwn = false;
                    clear = d;
                }

                if (!onOwn && d > until) break;
                m_Near.Clear();
                for (int r = 0; r < Airfield.Runways.Count; r++)
                {
                    if (!(onOwn && r == ownRunway) && OnRunway(Airfield.Runways[r], p, reach)) m_Near.Add(RunwayBlockIndex(r));
                }

                List<int> around = reach <= CellReachM ? BlocksNear(p) : null;
                int blocks = around != null ? around.Count : TaxiwayBlocks + Airfield.Stands.Count;
                for (int i0 = 0; i0 < blocks; i0++)
                {
                    int b = around != null ? around[i0] : i0;
                    if (b >= TaxiwayBlocks)
                    {
                        if (!onOwn && LaneDistance(b - TaxiwayBlocks, p) <= reach) m_Near.Add(b);
                        continue;
                    }

                    if (SegmentDistance(m_Pieces, b, p) > reach) continue;
                    bool ofExit = exit != null && exit.Contains(m_PieceEdge[b]);
                    if (onOwn && !ofExit) continue;
                    m_Near.Add(b);
                    if (exit == null || onOwn || ofExit || seenJunction) continue;
                    seenJunction = true;
                    junction = d;
                }

                foreach (int b in m_Near)
                {
                    if (!from.ContainsKey(b))
                    {
                        from[b] = d;
                        order.Add(b);
                    }

                    to[b] = d;
                }
            }

            if (onOwn) clear = path.Length;
            order.Sort((x, y) =>
            {
                int c = from[x].CompareTo(from[y]);
                return c != 0 ? c : x.CompareTo(y);
            });
            foreach (int b in order) into.Add(new TaxiClaim(b, from[b], to[b]));
        }

        // ---------------------------------------------------------------- the lines of departures

        /// <summary>The line of departures for one end of a runway, worked out when first asked for.</summary>
        TaxiQueue QueueOf(int r, bool fromA)
        {
            int index = r * 2 + (fromA ? 0 : 1);
            if (m_Queues[index] != null) return m_Queues[index];
            var queue = new TaxiQueue { Index = index };
            m_Queues[index] = queue;
            AircraftType longest = null;
            double reach = 0;
            foreach (AircraftType t in m_Taken[r])
            {
                if (longest == null || t.Length > longest.Length) longest = t;
                reach = Math.Max(reach, Reach(t));
            }

            if (longest == null) return queue;
            queue.Spacing = longest.Length + ClearanceM;
            var ways = new List<FlightPath>();
            for (int k = 0; k < Airfield.Stands.Count; k++)
            {
                FlightPath way = m_Net.Departure(r, fromA, longest, k)?.TaxiOut;
                if (way != null) ways.Add(way);
            }

            if (ways.Count == 0) return queue;
            FlightPath line = ways[0];
            // Room for two planes to pass, wherever they are in their places.
            double room = 2 * reach - ClearanceM;
            int places = 0;
            while (places < MaxBayPlaces && Common(ways, (places + 1) * queue.Spacing + longest.Length * 0.5)) places++;
            // A plane in line on a block of an exit would send the next to land around.
            List<InboundWays> inbound = places > 0 ? InboundBeside(r, fromA) : new List<InboundWays>();
            var exits = new HashSet<int>();
            foreach (InboundWays o in inbound) exits.UnionWith(o.ExitPieces);
            for (int place = 1; place <= places; place++)
            {
                double back = place * queue.Spacing;
                FlightPoint at = line.PointAt(line.Length - back);
                if (PlaceClear(at, back, room, r, fromA, longest, ways, inbound) && !NearAny(exits, at, reach) && !NearAny(exits, line.PointAt(line.Length - back - reach), reach)) continue;
                places = place - 1;
            }

            queue.Places = places;
            return queue;
        }

        /// <summary>Where landed planes go from one end of a runway: the stretches of taxiway (<see cref="TaxiRouter.Inbound"/>) and the taxiway blocks they stand on at its exits.</summary>
        sealed class InboundWays
        {
            public double[] Stretches;
            public readonly HashSet<int> ExitPieces = new HashSet<int>();
        }

        readonly Dictionary<(int runway, bool fromA), InboundWays> m_Inbound = new Dictionary<(int, bool), InboundWays>();

        InboundWays InboundOf(int o, bool from)
        {
            if (m_Inbound.TryGetValue((o, from), out InboundWays ways)) return ways;
            ways = new InboundWays();
            var stretches = new List<double>();
            var exits = new List<(AircraftType type, int stand)>();
            m_Net.Inbound(o, from, m_Taken[o], stretches, exits);
            ways.Stretches = stretches.ToArray();
            foreach ((AircraftType type, int stand) in exits)
            {
                TaxiRoute route = NewRoute(false, o, from, Airfield.StandId(stand), type);
                if (!MakeArrival(route, stand, true)) continue;
                foreach (int b in route.ExitBlocks)
                {
                    if (b < TaxiwayBlocks) ways.ExitPieces.Add(b);
                }
            }

            m_Inbound[(o, from)] = ways;
            return ways;
        }

        /// <summary>The landed planes' ways of every runway end used the way this one is: parallels the same way round, one at an angle either way.</summary>
        List<InboundWays> InboundBeside(int r, bool fromA)
        {
            var all = new List<InboundWays>();
            Runway own = Airfield.Runways[r];
            own.Direction(fromA, out double ux, out double uz);
            for (int o = 0; o < Airfield.Runways.Count; o++)
            {
                for (int end = 0; end < 2; end++)
                {
                    Airfield.Runways[o].Direction(end == 0, out double ox, out double oz);
                    if ((o == r || RunwayLayout.AreParallel(own, Airfield.Runways[o])) && ux * ox + uz * oz < 0) continue;
                    all.Add(InboundOf(o, end == 0));
                }
            }

            return all;
        }

        bool NearAny(HashSet<int> pieces, FlightPoint p, double metres)
        {
            foreach (int b in pieces)
            {
                if (SegmentDistance(m_Pieces, b, p) <= metres) return true;
            }

            return false;
        }

        /// <summary>The planes the airport takes on a runway.</summary>
        IEnumerable<AircraftType> TypesOf(int r)
        {
            if (Types == null) yield break;
            foreach (AircraftType t in Types)
            {
                if (t != null && t.Suits(Airfield.Runways[r]) && Airfield.Takes(t) && (Airfield.AdmitsOn == null || Airfield.AdmitsOn(t, r))) yield return t;
            }
        }

        /// <summary>Whether the last <paramref name="metres"/> of every way are the same.</summary>
        static bool Common(List<FlightPath> ways, double metres)
        {
            foreach (FlightPath way in ways)
            {
                if (way.Length < metres) return false;
                for (double back = 0; back <= metres; back += 10)
                {
                    if (way.PointAt(way.Length - back).GroundDistanceTo(ways[0].PointAt(ways[0].Length - back)) > 1) return false;
                }
            }

            return true;
        }

        /// <summary>Whether a plane waiting in line at <paramref name="p"/>, <paramref name="back"/> metres behind the first, is clear of the runways, of the planes pushed back and on their way to the line, and of the landed ones.</summary>
        bool PlaceClear(FlightPoint p, double back, double room, int r, bool fromA, AircraftType longest, List<FlightPath> ways, List<InboundWays> inbound)
        {
            for (int o = 0; o < Airfield.Runways.Count; o++)
            {
                if (m_Net.FromRunway(o, p) < m_Net.HoldingOf(o) + longest.Length * 0.5 - 1) return false;
            }

            foreach (FlightPath way in ways)
            {
                for (double d = 0; d <= way.Length; d += 20)
                {
                    // Near along the way itself is the line; near across the ground but not along it is another stretch.
                    if (Math.Abs(way.Length - d - back) > room * 1.6 && way.PointAt(d).GroundDistanceTo(p) < room) return false;
                }
            }

            for (int k = 0; k < Airfield.Stands.Count; k++)
            {
                FlightPath push = m_Net.Departure(r, fromA, longest, k)?.Pushback;
                if (push != null && Near(push, p, room)) return false;
            }

            foreach (InboundWays landed in inbound)
            {
                for (int k = 0; k < landed.Stretches.Length / 4; k++)
                {
                    if (SegmentDistance(landed.Stretches, k, p) < room) return false;
                }
            }

            return true;
        }

        static bool Near(FlightPath path, FlightPoint p, double metres)
        {
            for (double d = 0; d <= path.Length; d += 20)
            {
                if (path.PointAt(d).GroundDistanceTo(p) < metres) return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- who holds what

        /// <summary>As <see cref="Begin"/> over the network: what the planes on the ground hold, then the exits kept for those about to land, then who waits.</summary>
        void BeginNetwork(bool shut)
        {
            m_AtExits.Clear();
            m_Arriving.Clear();
            m_ExitKept.Clear();
            m_Blocked.Clear();
            foreach (Aircraft a in m_Planes)
            {
                TaxiRoute route;
                double d = a.Agent.Distance;
                switch (a.Phase)
                {
                    case FlightPhase.Approach:
                        if (GoAround.SecondsToTouchdown(a) <= FlightPlans.ArrivalGapS) m_Arriving.Add(a);
                        break;
                    case FlightPhase.Landing:
                        if ((route = NetworkRoute(a)) == null) break;
                        foreach (int b in route.ExitBlocks) HoldNetwork(b, a, route);
                        foreach (TaxiClaim c in route.ExitRunways) HoldNetwork(c.Block, a, route);
                        m_AtExits.Add(a);
                        break;
                    case FlightPhase.TaxiIn:
                        if ((route = NetworkRoute(a)) == null) break;
                        foreach (TaxiClaim c in route.ExitRunways)
                        {
                            if (c.To + route.Release > d) HoldNetwork(c.Block, a, route);
                        }

                        if (d <= route.ExitStop + PassedM)
                        {
                            foreach (int b in route.ExitBlocks) HoldNetwork(b, a, route);
                            m_AtExits.Add(a);
                            break;
                        }

                        HoldAhead(route, a, d);
                        foreach (TaxiClaim c in route.StartRunways)
                        {
                            if (c.To + route.Release > d) HoldNetwork(c.Block, a, route);
                        }

                        break;
                    case FlightPhase.Pushback:
                        if ((route = NetworkRoute(a)) == null) break;
                        foreach (int b in route.PushBlocks) HoldNetwork(b, a, route);
                        foreach (int b in route.WayBlocks) HoldNetwork(b, a, route);
                        foreach (TaxiClaim c in route.StartRunways) HoldNetwork(c.Block, a, route);
                        break;
                    case FlightPhase.TaxiOut:
                        if ((route = NetworkRoute(a)) == null) break;
                        HoldAhead(route, a, d);
                        foreach (TaxiClaim c in route.StartRunways)
                        {
                            if (c.To + route.Release > d) HoldNetwork(c.Block, a, route);
                        }

                        break;
                    case FlightPhase.Holding:
                        Hold(HoldBlock(a.Runway), a);
                        if ((route = NetworkRoute(a)) != null) HoldAhead(route, a, route.OutLength);
                        break;
                }
            }

            // The next to land first; planes the same time out by number.
            m_Arriving.Sort((x, y) =>
            {
                int c = GoAround.SecondsToTouchdown(x).CompareTo(GoAround.SecondsToTouchdown(y));
                return c != 0 ? c : x.Id.CompareTo(y.Id);
            });
            foreach (Aircraft a in m_Arriving)
            {
                TaxiRoute route = NetworkRoute(a);
                if (route == null)
                {
                    m_ExitKept.Add(a.Id);
                    continue;
                }

                bool free = true;
                foreach (int b in route.ExitBlocks) free &= m_Holder[b] == 0;
                if (!free || !AllCanLeave(route)) continue;
                foreach (int b in route.ExitBlocks) HoldNetwork(b, a, route);
                m_AtExits.Add(a);
                m_ExitKept.Add(a.Id);
            }

            // Waiting at an exit or ready to leave, in turn: the first keeps the blocks it needs from later ones; one leaving only once there is a place in its line for it.
            foreach (Aircraft a in m_AtExits)
            {
                if (a.Phase != FlightPhase.TaxiIn) continue;
                if (ExitInWay(a, a.Taxi)) m_Blocked.Add(a.Id);
                foreach (int b in a.Taxi.WayBlocks) Wait(b, a);
            }

            foreach (Aircraft a in m_Planes)
            {
                if (!Ready(a, shut)) continue;
                TaxiRoute route = NetworkRoute(a);
                if (route == null) continue;
                if (!HasPlace(route) || LandingFirst(route, a)) continue;
                if (ExitInWay(a, route)) m_Blocked.Add(a.Id);
                foreach (int b in route.PushBlocks) Wait(b, a);
                foreach (int b in route.WayBlocks) Wait(b, a);
            }
        }

        /// <summary>
        /// The turn of a waiting plane, the lowest first: by how long it has
        /// waited (<see cref="Aircraft.Wait"/>), the landed ones
        /// <see cref="LandedFirstS"/> ahead, so neither stream keeps the other
        /// for good; after them all those with another at an exit on their way
        /// (<see cref="ExitInWay"/>), as that one has to go first.
        /// </summary>
        long Turn(Aircraft a)
        {
            double waited = Math.Max(0, Math.Min(1e6, -a.Wait)) + (a.Phase == FlightPhase.TaxiIn ? LandedFirstS : 0);
            long tenths = (1L << 28) - (long)(waited * 10);
            return ((m_Blocked.Contains(a.Id) ? 1L << 29 : 0) + tenths) << 32 | (uint)a.Id;
        }

        /// <summary>Whether another plane stands, or is about to, at an exit on a plane's way.</summary>
        bool ExitInWay(Aircraft a, TaxiRoute route)
        {
            foreach (Aircraft o in m_AtExits)
            {
                TaxiRoute exit = o.Taxi;
                if (o != a && exit != null && (Meet(route.WayBlocks, exit.ExitBlocks) || Meet(route.PushBlocks, exit.ExitBlocks))) return true;
            }

            return false;
        }

        /// <summary>Holds the taxiways a plane under way has not left behind yet, and the runway it is crossing.</summary>
        void HoldAhead(TaxiRoute route, Aircraft a, double d)
        {
            foreach (TaxiClaim c in route.Claims)
            {
                if (!IsRunway(c.Block) && c.To + route.Release > d) HoldNetwork(c.Block, a, route);
            }

            foreach (RunwayCrossing x in route.Crossings)
            {
                if (d >= x.Clear || !Committed(a, x)) continue;
                foreach (int r in x.Runways) HoldNetwork(RunwayBlockIndex(r), a, route);
            }
        }

        /// <summary>
        /// Whether a plane goes on across: it is past the stop, or too fast to
        /// stop at it. Read from its place and speed, so a loaded game reads the
        /// same; a plane only gets there after it was given the runway.
        /// </summary>
        static bool Committed(Aircraft a, RunwayCrossing x)
        {
            double v = a.Agent.Speed, taxi = Math.Min(v, FlightPlans.TaxiSpeed);
            double stopping = taxi * taxi / (2 * FlightPlans.TaxiDecel) + (v * v - taxi * taxi) / (2 * TaxiRouter.ExitDecel);
            return a.Agent.Distance + stopping > x.Stop + PassedM;
        }

        void HoldNetwork(int block, Aircraft a, TaxiRoute route)
        {
            if (m_Holder[block] != 0) return;
            m_Holder[block] = a.Id;
            m_In[block] = UnderWayIn(a) != null;
            if (route.Queue != null) m_Shared[block] = route.Queue.Index + 1;
        }

        /// <summary>As <see cref="Free"/>; a block held by a departure for the same runway end is free to one that follows it (<see cref="CanFollow"/>).</summary>
        bool FreeNetwork(int block, Aircraft a, TaxiRoute route)
        {
            if (m_Holder[block] != 0 && m_Holder[block] != a.Id && m_Shared[block] != 0 && m_Shared[block] == (route.Queue?.Index ?? -1) + 1)
                return First(block, a);
            // A landed plane follows others on their way in (CanFollowIn has looked at each).
            if (!route.Outbound && m_Holder[block] != 0 && m_Holder[block] != a.Id && m_In[block]) return First(block, a);
            return Free(block, a);
        }

        bool First(int block, Aircraft a) => m_PendingId[block] == 0 || m_PendingId[block] == a.Id || m_Pending[block] >= Priority(a);

        bool TryTake(TaxiRoute route, Aircraft a, List<int> first, List<int> second)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                bool take = pass == 1;
                for (int k = 0; k < 2; k++)
                {
                    List<int> blocks = k == 0 ? first : second;
                    if (blocks == null) continue;
                    foreach (int b in blocks)
                    {
                        if (take) HoldNetwork(b, a, route);
                        else if (!FreeNetwork(b, a, route)) return false;
                    }
                }

                foreach (TaxiClaim c in route.StartRunways)
                {
                    if (take) HoldNetwork(c.Block, a, route);
                    else if (!Free(c.Block, a)) return false;
                }
            }

            return true;
        }

        bool TryPushbackNetwork(Aircraft a)
        {
            TaxiRoute route = NetworkRoute(a);
            if (route == null) return true;
            return HasPlace(route) && !LandingFirst(route, a) && CanFollow(route) && TryTake(route, a, route.PushBlocks, route.WayBlocks);
        }

        /// <summary>A departure for a line that has left its stand: its way, and how far its middle is from the holding position, metres (negative once it is lining up). Read live.</summary>
        bool InLine(Aircraft a, TaxiQueue queue, out TaxiRoute route, out double left)
        {
            route = null;
            left = 0;
            if (a.Runway * 2 + (a.FromA ? 0 : 1) != queue.Index) return false;
            double half = a.Type != null ? a.Type.Length * 0.5 : 0;
            if (a.Phase == FlightPhase.LineUp)
            {
                left = half - a.Agent.Distance;
                return true;
            }

            if (a.Phase != FlightPhase.Pushback && a.Phase != FlightPhase.TaxiOut && a.Phase != FlightPhase.Holding) return false;
            route = NetworkRoute(a);
            if (route == null) return false;
            left = half + (a.Phase == FlightPhase.Holding ? 0 : a.Phase == FlightPhase.Pushback ? route.OutLength : Math.Max(0, route.OutLength - a.Agent.Distance));
            return true;
        }

        /// <summary>Whether the line has room for one more: every plane on its way to it has a place to wait, clear of the others' ways.</summary>
        bool HasPlace(TaxiRoute route)
        {
            int planes = 0;
            foreach (Aircraft o in m_Planes)
            {
                if (o.Phase != FlightPhase.LineUp && InLine(o, route.Queue, out _, out _)) planes++;
            }

            return planes <= route.BayPlaces;
        }

        /// <summary>
        /// Whether a plane at its stand can follow those already on their way to
        /// its line: each is ahead of it on its own way, and clear of its
        /// pushback. One that has yet to come by, it lets pass.
        /// </summary>
        bool CanFollow(TaxiRoute route)
        {
            double half = route.Type.Length * 0.5;
            foreach (Aircraft o in m_Planes)
            {
                if (o.Phase == FlightPhase.LineUp || !InLine(o, route.Queue, out TaxiRoute ahead, out double left)) continue;
                if (o.Phase == FlightPhase.Pushback || route.OutLength + half < left + route.Spacing) return false;
                FlightPoint at = ahead.OutPath.PointAt(o.Phase == FlightPhase.Holding ? ahead.OutLength : o.Agent.Distance);
                if (route.OutPath.PointAt(route.OutLength - Math.Max(0, left - half)).GroundDistanceTo(at) > Math.Abs(half - ahead.Type.Length * 0.5) + 2) return false;
                if (Near(route.PushPath, at, route.Spacing)) return false;
            }

            return true;
        }

        /// <summary>
        /// How far a departure may go: a place behind the plane ahead of it in
        /// its line, wherever on their way the two are, and up to a runway it has
        /// not been given; it does not start across one until it has room beyond.
        /// </summary>
        double TaxiOutLimitNetwork(TaxiRoute route, Aircraft a)
        {
            double follow = double.PositiveInfinity;
            if (InLine(a, route.Queue, out _, out double mine))
            {
                foreach (Aircraft o in m_Planes)
                {
                    if (o == a || !InLine(o, route.Queue, out _, out double left)) continue;
                    if (left > mine || (left == mine && o.Id > a.Id)) continue;
                    follow = Math.Min(follow, route.OutLength + a.Type.Length * 0.5 - left - route.Spacing);
                }
            }

            if (follow >= route.OutLength) follow = double.PositiveInfinity;
            return Math.Min(follow, CrossingLimit(route, a, follow));
        }

        /// <summary>How far a plane may go for the runways ahead of it: up to the first it has not been given, which it asks for as it comes to its stop.</summary>
        double CrossingLimit(TaxiRoute route, Aircraft a, double room = double.PositiveInfinity)
        {
            double d = a.Agent.Distance, v = a.Agent.Speed;
            foreach (RunwayCrossing x in route.Crossings)
            {
                if (d >= x.Clear || Committed(a, x)) continue;
                if (x.Stop - d > v * v / (2 * FlightPlans.TaxiDecel) + v + 5) return x.Stop;
                if (room < x.Clear) return x.Stop;
                foreach (int r in x.Runways)
                {
                    if (!Free(RunwayBlockIndex(r), a)) return x.Stop;
                }

                foreach (int r in x.Runways) m_Holder[RunwayBlockIndex(r)] = a.Id;
            }

            return double.PositiveInfinity;
        }

        double TaxiInLimitNetwork(Aircraft a)
        {
            TaxiRoute route = NetworkRoute(a);
            if (route == null) return double.PositiveInfinity;
            // Always on to its exit, off the runway; from there when its whole way is free.
            if (a.Agent.Distance <= route.ExitStop + PassedM && !(CanFollowIn(route, a) && TryTake(route, a, route.WayBlocks, null))) return route.ExitStop;
            double behind = BehindIn(route, a);
            return Math.Min(behind, CrossingLimit(route, a, behind));
        }

        /// <summary>A landed plane on its way from its exit to its stand; its way.</summary>
        TaxiRoute UnderWayIn(Aircraft a)
        {
            if (a.Phase != FlightPhase.TaxiIn) return null;
            TaxiRoute route = NetworkRoute(a);
            return route != null && a.Agent.Distance > route.ExitStop + PassedM ? route : null;
        }

        /// <summary>
        /// Whether a landed plane can follow every other on its way to a stand
        /// whose way it shares: that one is on the shared part already and goes
        /// along it the same way.
        /// </summary>
        bool CanFollowIn(TaxiRoute route, Aircraft a)
        {
            foreach (Aircraft o in m_Planes)
            {
                TaxiRoute ahead;
                if (o == a || (ahead = UnderWayIn(o)) == null) continue;
                double d = o.Agent.Distance, reached = double.NegativeInfinity;
                bool first = true;
                foreach (TaxiClaim c in route.Claims)
                {
                    if (IsRunway(c.Block) || !ahead.ClaimOf(c.Block, out TaxiClaim his) || his.To + ahead.Release <= d) continue;
                    if (first && his.From > d) return false;
                    if (his.From < reached - 1e-6) return false;
                    first = false;
                    reached = his.From;
                }
            }

            return true;
        }

        /// <summary>How far a landed plane may go for those it follows: up to the first block one of them has not left yet.</summary>
        double BehindIn(TaxiRoute route, Aircraft a)
        {
            double limit = double.PositiveInfinity, d = a.Agent.Distance;
            foreach (Aircraft o in m_Planes)
            {
                TaxiRoute ahead;
                if (o == a || (ahead = UnderWayIn(o)) == null) continue;
                foreach (TaxiClaim c in route.Claims)
                {
                    if (c.From <= d || c.From - PassedM >= limit || IsRunway(c.Block)) continue;
                    if (ahead.ClaimOf(c.Block, out TaxiClaim his) && his.From <= o.Agent.Distance && his.To + ahead.Release > o.Agent.Distance) limit = c.From - PassedM;
                }
            }

            return limit;
        }

        // ---------------------------------------------------------------- landing

        /// <summary>
        /// Whether a plane about to land has its exit to itself, so it will not
        /// have to wait on the runway; always so at an airport of the old layout
        /// (there <see cref="RunwayBlock.FreeAtFor"/> says when).
        /// </summary>
        public bool ExitReady(Aircraft a) => m_Net == null || m_ExitKept.Contains(a.Id);

        /// <summary>
        /// Whether a plane may not start its approach yet because it would turn off
        /// by the very taxiway a departure holds on, or is on its way to (an airport
        /// with one way onto its runway): the two would send it around, again and
        /// again. It lets those that have left their stands go first, and those that
        /// have been ready for longer than <see cref="LandedFirstS"/>.
        /// </summary>
        public bool ExitIsAnEntryInUse(Aircraft a)
        {
            TaxiRoute exit = m_Net == null ? null : NetworkRoute(a);
            if (exit == null) return false;
            foreach (Aircraft o in m_Planes)
            {
                bool leaving = o.Phase == FlightPhase.Pushback || o.Phase == FlightPhase.TaxiOut || o.Phase == FlightPhase.Holding;
                if (!leaving && !(o.Phase == FlightPhase.AtStand && o.Wait < -LandedFirstS)) continue;
                TaxiRoute route = NetworkRoute(o);
                if (route != null && Meet(route.HoldBlocks, exit.ExitBlocks)) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether a departure stays at its stand for a plane on its way down, or
        /// landed and not yet past its exit: one that turns off where the departure
        /// would hold, or that touches down before the departure, which takes its
        /// whole way as it pushes back, has passed its exit. Once it has waited for
        /// <see cref="LandedFirstS"/> it lets only the first kind go before it.
        /// </summary>
        bool LandingFirst(TaxiRoute route, Aircraft a)
        {
            foreach (Aircraft o in m_Planes)
            {
                if (o.Phase != FlightPhase.Approach && o.Phase != FlightPhase.Landing && o.Phase != FlightPhase.TaxiIn) continue;
                TaxiRoute exit = NetworkRoute(o);
                if (exit == null || (o.Phase == FlightPhase.TaxiIn && o.Agent.Distance > exit.ExitStop + PassedM)) continue;
                if (Meet(route.HoldBlocks, exit.ExitBlocks)) return true;
                if (o.Phase != FlightPhase.Approach || a.Wait < -LandedFirstS) continue;
                double left = GoAround.SecondsToTouchdown(o), past = double.NegativeInfinity;
                if (left > MostTaxiS) continue;
                foreach (int b in exit.ExitBlocks)
                {
                    if (route.PushBlocks.Contains(b)) past = Math.Max(past, 0);
                    if (route.ClaimOf(b, out TaxiClaim c)) past = Math.Max(past, c.To + route.Release);
                }

                if (past >= 0 && left < route.PushPath.Length / FlightPlans.PushbackSpeed + past / FlightPlans.TaxiSpeed + 20) return true;
            }

            return false;
        }

        /// <summary>An arrival further off than this is not waited for at the stand, seconds.</summary>
        const double MostTaxiS = 600;

        /// <summary>Whether a plane landed on a runway has stood at its exit for longer than <see cref="HeldUpS"/>, always false at an airport of the old layout.</summary>
        public bool ExitHeldUp(int runway)
        {
            if (m_Net == null) return false;
            foreach (Aircraft a in m_Planes)
            {
                if (a.Phase == FlightPhase.TaxiIn && a.Runway == runway && a.Wait < -HeldUpS) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether, with one more plane at its exit, the planes at the exits can
        /// all still leave one after the other: again and again one whose way no
        /// other stands on, until none is left. If not, two of them would each
        /// stand in the other's way for good.
        /// </summary>
        bool AllCanLeave(TaxiRoute next)
        {
            m_Waiting.Clear();
            m_Waiting.Add(next);
            foreach (Aircraft a in m_AtExits)
            {
                if (a.Taxi != null) m_Waiting.Add(a.Taxi);
            }

            while (m_Waiting.Count > 1)
            {
                int leaves = -1;
                for (int i = 0; i < m_Waiting.Count && leaves < 0; i++)
                {
                    bool blocked = false;
                    for (int j = 0; j < m_Waiting.Count && !blocked; j++) blocked = j != i && Meet(m_Waiting[i].WayBlocks, m_Waiting[j].ExitBlocks);
                    if (!blocked) leaves = i;
                }

                if (leaves < 0) return false;
                m_Waiting.RemoveAt(leaves);
            }

            return true;
        }

        static bool Meet(List<int> a, List<int> b)
        {
            foreach (int x in a)
            {
                if (b.Contains(x)) return true;
            }

            return false;
        }

        /// <summary>Seconds a plane still on the approach will keep the runway from its touchdown, over the network.</summary>
        public double SecondsToLand(Aircraft a)
        {
            TaxiRoute route = NetworkRoute(a);
            if (route == null || a.Type == null) return 0;
            FlightPath landing = m_Net.Arrival(a.Runway, a.FromA, a.Type, Airfield.StandIndex(a.Stand))?.Landing;
            return TaxiRouter.LandingSeconds(landing?.Length ?? 0, a.Type.ApproachSpeed, route.ExitSpeed, a.Type.Braking) + route.ClearAt / (FlightPlans.TaxiSpeed * 0.8) + 1;
        }

        /// <summary>
        /// Seconds until a plane landing, turning off, lining up or rolling is
        /// off its runway (0 for any other), over the network: at the speeds it
        /// will have (<see cref="TaxiRouter.LandingSeconds"/>).
        /// </summary>
        public double SecondsOnRunway(Aircraft a)
        {
            if (a.Type == null) return 0;
            double left = a.Path != null ? Math.Max(0, a.Path.Length - a.Agent.Distance) : 0;
            switch (a.Phase)
            {
                case FlightPhase.Landing:
                {
                    TaxiRoute route = NetworkRoute(a);
                    if (route == null) return GoAround.SecondsToClear(a);
                    return TaxiRouter.LandingSeconds(left, Math.Max(a.Agent.Speed, route.ExitSpeed), route.ExitSpeed, a.Type.Braking) + route.ClearAt / (FlightPlans.TaxiSpeed * 0.8) + 1;
                }
                case FlightPhase.TaxiIn:
                {
                    TaxiRoute route = NetworkRoute(a);
                    return route == null || a.Agent.Distance >= route.ClearAt ? 0 : (route.ClearAt - a.Agent.Distance) / (FlightPlans.TaxiSpeed * 0.8) + 1;
                }
                case FlightPhase.LineUp:
                    return left / FlightPlans.LineUpSpeed(a.Path) + a.Type.RotationSpeed / Math.Max(0.5, a.Type.Acceleration);
                case FlightPhase.TakeOffRoll:
                    return Math.Max(0, a.Type.RotationSpeed - a.Agent.Speed) / Math.Max(0.5, a.Type.Acceleration) + 1e-3;
                default:
                    return 0;
            }
        }
    }
}
