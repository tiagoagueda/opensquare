using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Names one of an airport's protected flight paths (issue #955): the
    /// approach or the climb of a runway used one way, to or from one air
    /// route. The bearing is kept to a thousandth of a degree, so a plane's
    /// <see cref="Aircraft.RouteBearing"/> finds the path it flies.
    /// </summary>
    public readonly struct AirspacePathKey : IEquatable<AirspacePathKey>, IComparable<AirspacePathKey>
    {
        public readonly long AirfieldId;
        public readonly int Runway;
        public readonly bool FromA;

        /// <summary>The climb (a departure); false for the approach.</summary>
        public readonly bool Departure;

        /// <summary>The air route's bearing, thousandths of a degree.</summary>
        public readonly long Bearing;

        public AirspacePathKey(long airfieldId, int runway, bool fromA, bool departure, double bearingDegrees)
        {
            AirfieldId = airfieldId;
            Runway = runway;
            FromA = fromA;
            Departure = departure;
            Bearing = (long)Math.Round(bearingDegrees * 1000.0);
        }

        /// <summary>The path a plane flies now: its approach, or its climb from the holding point on.</summary>
        public static AirspacePathKey Of(Aircraft a) =>
            new AirspacePathKey(a.AirfieldId, a.Runway, a.FromA, a.Phase != FlightPhase.Approach, a.RouteBearing);

        public bool Equals(AirspacePathKey o) =>
            AirfieldId == o.AirfieldId && Runway == o.Runway && FromA == o.FromA && Departure == o.Departure && Bearing == o.Bearing;

        public override bool Equals(object obj) => obj is AirspacePathKey o && Equals(o);

        public override int GetHashCode() =>
            (((AirfieldId.GetHashCode() * 31 + Runway) * 31 + (FromA ? 1 : 0)) * 31 + (Departure ? 1 : 0)) * 31 + Bearing.GetHashCode();

        public int CompareTo(AirspacePathKey o)
        {
            int c = AirfieldId.CompareTo(o.AirfieldId);
            if (c != 0) return c;
            c = Runway.CompareTo(o.Runway);
            if (c != 0) return c;
            c = o.FromA.CompareTo(FromA); // from A first
            if (c != 0) return c;
            c = Departure.CompareTo(o.Departure); // the approach first
            return c != 0 ? c : Bearing.CompareTo(o.Bearing);
        }

        public override string ToString() => $"{AirfieldId}/{Runway}{(FromA ? "A" : "B")} {(Departure ? "climb" : "approach")} {Bearing / 1000.0:0.###}°";
    }

    /// <summary>How two airports' paths that cross are kept apart (<see cref="AirspaceBook"/>).</summary>
    public enum AirspaceSeparation : byte
    {
        /// <summary>By height: at least <see cref="AirspaceBook.LevelStepM"/> between them where they cross.</summary>
        Height,

        /// <summary>By time: each plane books a slot at the crossing; a departure waits at the holding point, an arrival at the map's edge.</summary>
        Timed,
    }

    /// <summary>Where two airports' protected paths cross on the ground (<see cref="AirspaceBook"/>).</summary>
    public sealed class AirspaceCrossing
    {
        /// <summary>The two paths, by index in <see cref="AirspaceBook.Paths"/>, <see cref="P"/> first in key order.</summary>
        public int P, Q;

        /// <summary>Where they cross, map metres.</summary>
        public double X, Z;

        /// <summary>The crossing's distance from the runway on each path (<see cref="AirspacePath.RAt"/>).</summary>
        public double RP, RQ;

        public AirspaceSeparation Separation;

        /// <summary>The paths' heights there, metres above sea level, as levelled.</summary>
        public double HeightP, HeightQ;

        public override string ToString() => $"{P}x{Q} at ({X:0}, {Z:0}) {Separation} {HeightP:0}/{HeightQ:0} m";
    }

    /// <summary>
    /// One airport's approach or climb as the airspace book keeps it (issue
    /// #955): the typical airliner's path, the height levels put on it, and
    /// the crossings it books slots at. Places on it are told by
    /// <c>r</c>, the distance along it from the runway's threshold (a climb:
    /// the lining up and take-off run before lift-off, then along the path;
    /// an approach: what is left to the aiming point), the same for every
    /// type of plane.
    /// </summary>
    public sealed class AirspacePath
    {
        public AirspacePathKey Key;

        /// <summary>The runway's elevation, metres above sea level.</summary>
        public double Elevation;

        /// <summary>A climb: <c>r</c> at lift-off for the typical airliner. An approach: <c>r</c> at the final approach fix, below which it is never changed.</summary>
        public double RLift, RFix;

        /// <summary>The typical airliner's path as <see cref="FlightPlans"/> builds it, and as levelled.</summary>
        public FlightPath Raw, Path;

        /// <summary>The height levels on it, in the order they were set.</summary>
        internal readonly List<AirspaceLevel> Levels = new List<AirspaceLevel>();

        /// <summary>Its timed crossings (indices in <see cref="AirspaceBook.Crossings"/>), nearest the runway first.</summary>
        public readonly List<int> Timed = new List<int>();

        /// <summary>Every crossing it is in.</summary>
        internal readonly List<int> Crossings = new List<int>();

        public bool Departure => Key.Departure;

        public int LevelCount => Levels.Count;

        /// <summary><c>r</c> of the point <paramref name="s"/> metres along a path of length <paramref name="length"/> lifting off at <paramref name="rLift"/>.</summary>
        public double RAt(double s, double length, double rLift) => Departure ? rLift + s : length - s;

        /// <summary>Whether this height there must stay as it is: the final approach, or a climb still below <see cref="AirspaceBook.MinLevelM"/>.</summary>
        bool Fixed(double r, double y) => Departure ? y < Elevation + AirspaceBook.MinLevelM - 1e-9 : r <= RFix + 1e-9;

        /// <summary>
        /// The height at <paramref name="r"/> of a point first at <paramref name="y"/>,
        /// with the levels put on: below each cap, above each floor, joined to
        /// the path at <see cref="AirspaceBook.LevelGradient"/> either side of
        /// its stretch. False when a cap and a floor disagree, or a fixed part
        /// would have to move.
        /// </summary>
        public bool Level(double r, double y, out double levelled)
        {
            double low = double.NegativeInfinity, high = double.PositiveInfinity;
            foreach (AirspaceLevel l in Levels)
            {
                double d = r < l.R0 ? l.R0 - r : r > l.R1 ? r - l.R1 : 0;
                if (l.Above) low = Math.Max(low, l.Height - AirspaceBook.LevelGradient * d);
                else high = Math.Min(high, l.Height + AirspaceBook.LevelGradient * d);
            }

            levelled = y;
            if (low > high + 1e-9) return false;
            if (Fixed(r, y)) return !(y < low - 1e-6) && !(y > high + 1e-6);
            if (levelled < low) levelled = low;
            if (levelled > high) levelled = high;
            return true;
        }

        /// <summary>The typical airliner's height at <paramref name="r"/>, levelled.</summary>
        public double HeightAt(double r)
        {
            double s = Departure ? r - RLift : Raw.Length - r;
            Level(r, Raw.PointAt(s).Y, out double y);
            return y;
        }

        /// <summary>
        /// <paramref name="raw"/> (this path as flown by some type, lifting off
        /// at <paramref name="rLift"/>) with the levels put on: itself when
        /// there are none, else cut into pieces of at most
        /// <see cref="AirspaceBook.PieceM"/> with their heights levelled.
        /// </summary>
        public FlightPath Levelled(FlightPath raw, double rLift)
        {
            if (raw == null || Levels.Count == 0) return raw;
            var points = new List<FlightPoint>(raw.Count * 4);
            for (int i = 0; i < raw.Count; i++)
            {
                FlightPoint a = raw[i];
                int pieces = 1;
                double piece = 0;
                if (i + 1 < raw.Count)
                {
                    piece = raw.DistanceAt(i + 1) - raw.DistanceAt(i);
                    pieces = Math.Max(1, (int)Math.Ceiling(piece / AirspaceBook.PieceM));
                }

                for (int k = 0; k < pieces; k++)
                {
                    double t = k / (double)pieces;
                    FlightPoint p = i + 1 < raw.Count ? FlightPoint.Lerp(a, raw[i + 1], t) : a;
                    double r = RAt(raw.DistanceAt(i) + piece * t, raw.Length, rLift);
                    Level(r, p.Y, out double y);
                    points.Add(p.WithY(y));
                    if (i + 1 >= raw.Count) break;
                }
            }

            return new FlightPath(points);
        }

        public override string ToString() => Key.ToString();
    }

    /// <summary>A height level on a stretch of a path: below or above <see cref="Height"/> from <see cref="R0"/> to <see cref="R1"/>.</summary>
    internal struct AirspaceLevel
    {
        public double R0, R1, Height;
        public bool Above;
    }

    /// <summary>
    /// The airspace between airports (issue #955, docs/AVIATION.md "Between
    /// airports"): every airport's approach and climb paths, for the runway
    /// its planes use (the longest), either way and each air route, as a
    /// typical airliner flies them; where two
    /// airports' paths cross on the ground, they are kept apart by height
    /// (<see cref="LevelStepM"/>, putting a cap on a climb or the approach
    /// that crosses under, or a floor on one that crosses over, without
    /// touching the final approach or the first <see cref="MinLevelM"/> of a
    /// climb), and where no height works, by time: each plane books a slot of
    /// <see cref="SlotHalfS"/> either side of its time there; a departure
    /// waits at the holding point and an arrival at the map's edge until its
    /// slots are free (<see cref="DepartureClear"/>, <see cref="ArrivalClear"/>).
    /// Helicopters, balloons and airships ask <see cref="HeightsNear"/> and
    /// keep out or fly at another height.
    /// Built again only when an airport changes (<see cref="Update"/>); the
    /// slots are booked afresh every step from where the planes are, so
    /// nothing of it is saved. Deterministic: paths by key, crossings in key
    /// order, no dictionary is walked. Plain C#.
    /// </summary>
    public sealed class AirspaceBook
    {
        /// <summary>Height between two paths where they cross, metres (1 000 ft).</summary>
        public const double LevelStepM = 300;

        /// <summary>How far along a path either side of a crossing a level holds, metres.</summary>
        public const double SeparationM = 1000;

        /// <summary>How near a craft's way must pass a path to count as crossing it, metres.</summary>
        public const double LateralM = 500;

        /// <summary>Steepest climb or descent onto and off a level, rise per metre (the climb's own).</summary>
        public const double LevelGradient = FlightPlans.ClimbGradient;

        /// <summary>A level is never put lower than this above the runway, metres; a climb below it is left alone.</summary>
        public const double MinLevelM = 300;

        /// <summary>A level is never put higher than this above the air route's height, metres.</summary>
        public const double MaxRaiseM = 600;

        /// <summary>A plane's slot at a timed crossing, seconds either side of its time there.</summary>
        public const double SlotHalfS = 25;

        /// <summary>An arrival kept off the map by a booked slot looks again this much later, seconds.</summary>
        public const double RetryS = 20;

        /// <summary>Longest piece of a levelled path, metres.</summary>
        public const double PieceM = 100;

        const double CellM = 500;
        const int MaxCells = 1 << 20;

        struct Slot
        {
            public double From, To;
            public long Airfield;
            public int Owner;
        }

        readonly List<AirspacePath> m_Paths = new List<AirspacePath>();
        readonly Dictionary<AirspacePathKey, int> m_Index = new Dictionary<AirspacePathKey, int>();
        readonly List<AirspaceCrossing> m_Crossings = new List<AirspaceCrossing>();
        readonly List<List<Slot>> m_Slots = new List<List<Slot>>();
        readonly List<Airfield> m_Sorted = new List<Airfield>();
        ulong m_Signature;
        bool m_Built;

        // The levelled paths' pieces by cell, for HeightsNear.
        List<int>[] m_Cells;
        int m_CellsW, m_CellsH;
        double m_CellsX, m_CellsZ;
        readonly List<(int path, int piece)> m_Pieces = new List<(int, int)>();

        /// <summary>Every protected path, by key.</summary>
        public IReadOnlyList<AirspacePath> Paths => m_Paths;

        /// <summary>Every crossing of two airports' paths, in key order.</summary>
        public IReadOnlyList<AirspaceCrossing> Crossings => m_Crossings;

        /// <summary>How many times the book has been built (for tests and the cost check).</summary>
        public int Builds { get; private set; }

        /// <summary>The path with that key, or null (an airport not in the book).</summary>
        public AirspacePath Find(AirspacePathKey key) => m_Index.TryGetValue(key, out int i) ? m_Paths[i] : null;

        /// <summary>Forgets everything (a new game).</summary>
        public void Reset()
        {
            m_Paths.Clear();
            m_Index.Clear();
            m_Crossings.Clear();
            m_Slots.Clear();
            m_Pieces.Clear();
            m_Cells = null;
            m_Built = false;
            m_Signature = 0;
        }

        /// <summary>Builds the book again when the airports' runways, air routes or the map's edge changed; true when it did.</summary>
        public bool Update(IReadOnlyList<Airfield> airfields, FlightBounds bounds)
        {
            ulong signature = Signature(airfields, bounds);
            if (m_Built && signature == m_Signature) return false;
            Build(airfields, bounds);
            m_Signature = signature;
            return true;
        }

        static ulong Mix(ulong h, ulong v)
        {
            h ^= v + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2);
            return h * 0x100000001B3UL;
        }

        static ulong Mix(ulong h, double v) => Mix(h, (ulong)BitConverter.DoubleToInt64Bits(v));

        /// <summary>What the paths follow from: the airports' runways and air routes, and the map's edge (order-free over airports).</summary>
        static ulong Signature(IReadOnlyList<Airfield> airfields, FlightBounds bounds)
        {
            ulong h = 1469598103934665603UL;
            h = Mix(Mix(Mix(Mix(h, bounds.MinX), bounds.MinZ), bounds.MaxX), bounds.MaxZ);
            ulong sum = 0, count = 0;
            if (airfields != null)
            {
                foreach (Airfield f in airfields)
                {
                    if (f == null || f.Runways.Count == 0) continue;
                    ulong a = Mix(1UL, (ulong)f.Id);
                    foreach (Runway r in f.Runways) a = Mix(Mix(Mix(Mix(Mix(Mix(a, r.X0), r.Z0), r.X1), r.Z1), r.Elevation), r.Width);
                    foreach (double b in f.RouteBearings) a = Mix(a, b);
                    sum += a;
                    count++;
                }
            }

            return Mix(Mix(h, sum), count);
        }

        // ------------------------------------------------------------ building

        void Build(IReadOnlyList<Airfield> airfields, FlightBounds bounds)
        {
            Reset();
            m_Built = true;
            Builds++;
            m_Sorted.Clear();
            if (airfields != null)
            {
                foreach (Airfield f in airfields)
                {
                    if (f != null && f.Runways.Count > 0) m_Sorted.Add(f);
                }
            }

            m_Sorted.Sort((a, b) => a.Id.CompareTo(b.Id));
            AircraftType typical = AircraftType.Typical;
            double rLift = LiftOffR(typical);
            var keys = new HashSet<AirspacePathKey>();
            var bearings = new List<double>();
            foreach (Airfield f in m_Sorted)
            {
                bearings.Clear();
                if (f.RouteBearings.Count > 0) bearings.AddRange(f.RouteBearings);
                else
                {
                    // No air routes: planes leave along their runway, either way (the way it was used when they came).
                    Runway longest = f.Runways[f.LongestRunway];
                    longest.Direction(true, out double ax, out double az);
                    bearings.Add(FlightPlans.BearingOf(ax, az));
                    longest.Direction(false, out ax, out az);
                    bearings.Add(FlightPlans.BearingOf(ax, az));
                }

                // The runway the planes fly (AirTraffic flies the longest; the others are kept for later).
                int ri = f.LongestRunway;
                Runway r = f.Runways[ri];
                for (int way = 0; way < 2; way++)
                {
                    bool fromA = way == 0;
                    foreach (double b in bearings)
                    {
                        for (int dep = 0; dep < 2; dep++)
                        {
                            var key = new AirspacePathKey(f.Id, ri, fromA, dep == 1, b);
                            if (!keys.Add(key)) continue;
                            FlightPath raw = dep == 1 ? FlightPlans.Climb(r, fromA, typical, b, bounds) : FlightPlans.Approach(f, r, fromA, b, bounds);
                            if (raw == null || raw.Count < 2) continue;
                            var p = new AirspacePath { Key = key, Elevation = r.Elevation, RLift = rLift, Raw = raw, Path = raw };
                            if (dep == 0)
                            {
                                r.Direction(fromA, out double ux, out double uz);
                                FlightPoint start = r.Start(fromA);
                                FlightPoint aim = start.Moved(ux, uz, FlightPlans.AimPointM);
                                FlightPoint fix = start.Moved(ux, uz, -FlightPlans.FinalApproachM,
                                    (FlightPlans.FinalApproachM + FlightPlans.AimPointM) * Math.Tan(FlightPlans.GlideSlopeDegrees * Math.PI / 180));
                                p.RFix = fix.DistanceTo(aim);
                            }

                            m_Paths.Add(p);
                        }
                    }
                }
            }

            m_Paths.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < m_Paths.Count; i++) m_Index[m_Paths[i].Key] = i;
            FindCrossings();
            Separate();
            foreach (AirspacePath p in m_Paths) p.Path = p.Levelled(p.Raw, p.RLift);
            for (int i = 0; i < m_Crossings.Count; i++)
            {
                AirspaceCrossing c = m_Crossings[i];
                c.HeightP = m_Paths[c.P].HeightAt(c.RP);
                c.HeightQ = m_Paths[c.Q].HeightAt(c.RQ);
                m_Slots.Add(new List<Slot>());
                if (c.Separation != AirspaceSeparation.Timed) continue;
                m_Paths[c.P].Timed.Add(i);
                m_Paths[c.Q].Timed.Add(i);
            }

            foreach (AirspacePath p in m_Paths)
            {
                AirspacePath path = p;
                p.Timed.Sort((a, b) =>
                {
                    double ra = RAtCrossing(path, a), rb = RAtCrossing(path, b);
                    int c = ra.CompareTo(rb);
                    return c != 0 ? c : a.CompareTo(b);
                });
            }

            IndexPieces();
        }

        /// <summary>Where crossing <paramref name="crossing"/> is on <paramref name="path"/>, as <c>r</c>.</summary>
        public double RAtCrossing(AirspacePath path, int crossing)
        {
            AirspaceCrossing c = m_Crossings[crossing];
            return ReferenceEquals(m_Paths[c.P], path) ? c.RP : c.RQ;
        }

        /// <summary><c>r</c> at lift-off for a type: the lining up and its take-off run.</summary>
        public static double LiftOffR(AircraftType type) => FlightPlans.LineUpM + FlightPlans.LineUpRunM + type.TakeOffRun;

        /// <summary>Puts every piece of the paths in <paramref name="levelled"/> or raw form into cells; returns the grid's pieces list.</summary>
        List<int>[] Grid(bool levelled, out int w, out int h, out double x0, out double z0, List<(int path, int piece)> pieces)
        {
            pieces.Clear();
            double minX = double.PositiveInfinity, minZ = double.PositiveInfinity, maxX = double.NegativeInfinity, maxZ = double.NegativeInfinity;
            foreach (AirspacePath p in m_Paths)
            {
                FlightPath path = levelled ? p.Path : p.Raw;
                for (int i = 0; i < path.Count; i++)
                {
                    minX = Math.Min(minX, path[i].X);
                    maxX = Math.Max(maxX, path[i].X);
                    minZ = Math.Min(minZ, path[i].Z);
                    maxZ = Math.Max(maxZ, path[i].Z);
                }
            }

            w = h = 0;
            x0 = z0 = 0;
            if (double.IsInfinity(minX)) return null;
            double cell = CellM;
            w = (int)Math.Ceiling((maxX - minX) / cell) + 1;
            h = (int)Math.Ceiling((maxZ - minZ) / cell) + 1;
            while ((long)w * h > MaxCells)
            {
                cell *= 2;
                w = (int)Math.Ceiling((maxX - minX) / cell) + 1;
                h = (int)Math.Ceiling((maxZ - minZ) / cell) + 1;
            }

            x0 = minX;
            z0 = minZ;
            var cells = new List<int>[w * h];
            for (int pi = 0; pi < m_Paths.Count; pi++)
            {
                FlightPath path = levelled ? m_Paths[pi].Path : m_Paths[pi].Raw;
                for (int k = 0; k + 1 < path.Count; k++)
                {
                    FlightPoint a = path[k], b = path[k + 1];
                    int cx0 = (int)Math.Floor((Math.Min(a.X, b.X) - minX) / cell), cx1 = (int)Math.Floor((Math.Max(a.X, b.X) - minX) / cell);
                    int cz0 = (int)Math.Floor((Math.Min(a.Z, b.Z) - minZ) / cell), cz1 = (int)Math.Floor((Math.Max(a.Z, b.Z) - minZ) / cell);
                    int id = pieces.Count;
                    pieces.Add((pi, k));
                    for (int cz = Math.Max(0, cz0); cz <= Math.Min(h - 1, cz1); cz++)
                    {
                        for (int cx = Math.Max(0, cx0); cx <= Math.Min(w - 1, cx1); cx++)
                        {
                            int c = cz * w + cx;
                            (cells[c] ??= new List<int>()).Add(id);
                        }
                    }
                }
            }

            m_GridCell = cell;
            return cells;
        }

        double m_GridCell = CellM;

        /// <summary>Every place two airports' raw paths cross on the ground, near ones on the same two paths merged.</summary>
        void FindCrossings()
        {
            var pieces = new List<(int path, int piece)>();
            List<int>[] cells = Grid(false, out int w, out int h, out double x0, out double z0, pieces);
            if (cells == null) return;
            double cell = m_GridCell;
            var found = new List<AirspaceCrossing>();
            for (int c = 0; c < cells.Length; c++)
            {
                List<int> list = cells[c];
                if (list == null) continue;
                int cx = c % w, cz = c / w;
                for (int i = 0; i < list.Count; i++)
                {
                    (int pa, int ka) = pieces[list[i]];
                    for (int j = i + 1; j < list.Count; j++)
                    {
                        (int pb, int kb) = pieces[list[j]];
                        if (m_Paths[pa].Key.AirfieldId == m_Paths[pb].Key.AirfieldId) continue;
                        int p = Math.Min(pa, pb), q = Math.Max(pa, pb);
                        int kp = p == pa ? ka : kb, kq = p == pa ? kb : ka;
                        FlightPath fp = m_Paths[p].Raw, fq = m_Paths[q].Raw;
                        if (!Intersect(fp[kp], fp[kp + 1], fq[kq], fq[kq + 1], out double t, out double u)) continue;
                        double x = fp[kp].X + (fp[kp + 1].X - fp[kp].X) * t, z = fp[kp].Z + (fp[kp + 1].Z - fp[kp].Z) * t;
                        // Counted once: in the cell the point is in.
                        int px = Math.Max(0, Math.Min(w - 1, (int)Math.Floor((x - x0) / cell)));
                        int pz = Math.Max(0, Math.Min(h - 1, (int)Math.Floor((z - z0) / cell)));
                        if (px != cx || pz != cz) continue;
                        double sp = fp.DistanceAt(kp) + (fp.DistanceAt(kp + 1) - fp.DistanceAt(kp)) * t;
                        double sq = fq.DistanceAt(kq) + (fq.DistanceAt(kq + 1) - fq.DistanceAt(kq)) * u;
                        found.Add(new AirspaceCrossing
                        {
                            P = p, Q = q, X = x, Z = z,
                            RP = m_Paths[p].RAt(sp, fp.Length, m_Paths[p].RLift),
                            RQ = m_Paths[q].RAt(sq, fq.Length, m_Paths[q].RLift),
                        });
                    }
                }
            }

            found.Sort((a, b) =>
            {
                int k = a.P.CompareTo(b.P);
                if (k != 0) return k;
                k = a.Q.CompareTo(b.Q);
                if (k != 0) return k;
                k = a.RP.CompareTo(b.RP);
                return k != 0 ? k : a.RQ.CompareTo(b.RQ);
            });
            AirspaceCrossing last = null;
            foreach (AirspaceCrossing c in found)
            {
                if (last != null && last.P == c.P && last.Q == c.Q && Math.Abs(c.RP - last.RP) < SeparationM) continue;
                m_Crossings.Add(c);
                last = c;
            }

            for (int i = 0; i < m_Crossings.Count; i++)
            {
                m_Paths[m_Crossings[i].P].Crossings.Add(i);
                m_Paths[m_Crossings[i].Q].Crossings.Add(i);
            }
        }

        /// <summary>Whether ground pieces a0-a1 and b0-b1 cross, and where along each (0 to 1).</summary>
        static bool Intersect(FlightPoint a0, FlightPoint a1, FlightPoint b0, FlightPoint b1, out double t, out double u)
        {
            t = u = 0;
            double rx = a1.X - a0.X, rz = a1.Z - a0.Z, sx = b1.X - b0.X, sz = b1.Z - b0.Z;
            double den = rx * sz - rz * sx;
            if (Math.Abs(den) < 1e-9) return false;
            double qx = b0.X - a0.X, qz = b0.Z - a0.Z;
            t = (qx * sz - qz * sx) / den;
            u = (qx * rz - qz * rx) / den;
            return t >= 0 && t <= 1 && u >= 0 && u <= 1;
        }

        bool Apart(int crossing)
        {
            AirspaceCrossing c = m_Crossings[crossing];
            return Math.Abs(m_Paths[c.P].HeightAt(c.RP) - m_Paths[c.Q].HeightAt(c.RQ)) >= LevelStepM - 1e-6;
        }

        /// <summary>
        /// Keeps every crossing apart by height where it can, in key order: a
        /// climb capped under the other path, an approach kept over it, an
        /// approach brought down under it, a climb kept over it, the first
        /// that leaves the path flyable and every crossing already apart still
        /// apart. The rest are timed.
        /// </summary>
        void Separate()
        {
            var apart = new List<bool>(m_Crossings.Count);
            for (int i = 0; i < m_Crossings.Count; i++) apart.Add(false);
            for (int i = 0; i < m_Crossings.Count; i++)
            {
                AirspaceCrossing c = m_Crossings[i];
                if (Apart(i))
                {
                    apart[i] = true;
                    continue;
                }

                c.Separation = AirspaceSeparation.Timed;
                AirspacePath p = m_Paths[c.P], q = m_Paths[c.Q];
                double hp = p.HeightAt(c.RP), hq = q.HeightAt(c.RQ);
                bool done = false;
                for (int option = 0; option < 8 && !done; option++)
                {
                    // Options 0-1: a climb under; 2-3: an approach over; 4-5: an approach under; 6-7: a climb over.
                    bool first = (option & 1) == 0;
                    AirspacePath x = first ? p : q;
                    double rx = first ? c.RP : c.RQ, other = first ? hq : hp;
                    int kind = option >> 1;
                    bool departure = kind == 0 || kind == 3, above = kind == 1 || kind == 3;
                    if (x.Departure != departure) continue;
                    double height = above ? other + LevelStepM : other - LevelStepM;
                    if (!above && height < x.Elevation + MinLevelM) continue;
                    if (above && height > x.Elevation + FlightPlans.RouteHeightM + MaxRaiseM) continue;
                    x.Levels.Add(new AirspaceLevel { R0 = rx - SeparationM, R1 = rx + SeparationM, Height = height, Above = above });
                    bool ok = Flyable(x) && Apart(i);
                    if (ok)
                    {
                        foreach (int k in x.Crossings)
                        {
                            if (k < apart.Count && apart[k] && !Apart(k))
                            {
                                ok = false;
                                break;
                            }
                        }
                    }

                    if (ok)
                    {
                        done = true;
                        apart[i] = true;
                        c.Separation = AirspaceSeparation.Height;
                    }
                    else x.Levels.RemoveAt(x.Levels.Count - 1);
                }
            }

            // A timed crossing a later level happened to lift apart needs no slots.
            for (int i = 0; i < m_Crossings.Count; i++)
            {
                if (m_Crossings[i].Separation == AirspaceSeparation.Timed && Apart(i)) m_Crossings[i].Separation = AirspaceSeparation.Height;
            }
        }

        /// <summary>Whether the levels on a path leave it flyable: no cap under a floor, the fixed parts as they were, nothing above the highest level.</summary>
        static bool Flyable(AirspacePath p)
        {
            FlightPath raw = p.Raw;
            double ceiling = p.Elevation + FlightPlans.RouteHeightM + MaxRaiseM + 1e-6;
            for (int i = 0; i < raw.Count; i++)
            {
                int pieces = 1;
                double piece = 0;
                if (i + 1 < raw.Count)
                {
                    piece = raw.DistanceAt(i + 1) - raw.DistanceAt(i);
                    pieces = Math.Max(1, (int)Math.Ceiling(piece / PieceM));
                }

                for (int k = 0; k < pieces; k++)
                {
                    double t = k / (double)pieces;
                    FlightPoint pt = i + 1 < raw.Count ? FlightPoint.Lerp(raw[i], raw[i + 1], t) : raw[i];
                    double r = p.RAt(raw.DistanceAt(i) + piece * t, raw.Length, p.RLift);
                    if (!p.Level(r, pt.Y, out double y) || y > ceiling) return false;
                    if (i + 1 >= raw.Count) break;
                }
            }

            return true;
        }

        void IndexPieces()
        {
            m_Cells = Grid(true, out m_CellsW, out m_CellsH, out m_CellsX, out m_CellsZ, m_Pieces);
        }

        // ------------------------------------------------------------ what flies near

        /// <summary>
        /// Adds the height (metres above sea level) of every protected path
        /// passing within <paramref name="radius"/> of (<paramref name="x"/>,
        /// <paramref name="z"/>) on the ground, at its nearest point; a path
        /// may be added more than once.
        /// </summary>
        public void HeightsNear(double x, double z, double radius, List<double> into)
        {
            if (m_Cells == null) return;
            double cell = m_GridCell;
            int cx0 = (int)Math.Floor((x - radius - m_CellsX) / cell), cx1 = (int)Math.Floor((x + radius - m_CellsX) / cell);
            int cz0 = (int)Math.Floor((z - radius - m_CellsZ) / cell), cz1 = (int)Math.Floor((z + radius - m_CellsZ) / cell);
            for (int cz = Math.Max(0, cz0); cz <= Math.Min(m_CellsH - 1, cz1); cz++)
            {
                for (int cx = Math.Max(0, cx0); cx <= Math.Min(m_CellsW - 1, cx1); cx++)
                {
                    List<int> list = m_Cells[cz * m_CellsW + cx];
                    if (list == null) continue;
                    foreach (int id in list)
                    {
                        (int pi, int k) = m_Pieces[id];
                        FlightPath path = m_Paths[pi].Path;
                        FlightPoint a = path[k], b = path[k + 1];
                        double dx = b.X - a.X, dz = b.Z - a.Z, l2 = dx * dx + dz * dz;
                        double t = l2 > 1e-12 ? Math.Max(0, Math.Min(1, ((x - a.X) * dx + (z - a.Z) * dz) / l2)) : 0;
                        double px = a.X + dx * t - x, pz = a.Z + dz * t - z;
                        if (px * px + pz * pz <= radius * radius) into.Add(a.Y + (b.Y - a.Y) * t);
                    }
                }
            }
        }

        /// <summary>
        /// The cruising height above the ground a slow craft (a balloon, an
        /// airship, a sightseeing helicopter) flies its way at, kept
        /// <see cref="LevelStepM"/> from every path it passes within
        /// <see cref="LateralM"/> of: each point of the way is where it is on
        /// the ground (<c>x</c>, <c>z</c>, the ground's height) and the share
        /// of the cruising height it is at there (climbing, cruising, coming
        /// down). <paramref name="preferred"/> when that is clear; else the
        /// height between <paramref name="min"/> and <paramref name="max"/>
        /// nearest it that is; false when none is (it waits).
        /// </summary>
        public bool CruiseClear(IReadOnlyList<(double x, double z, double ground, double share)> way, double preferred, double min, double max, out double cruise)
        {
            cruise = preferred;
            var heights = new List<double>();
            var near = new List<(double ground, double share, double h)>();
            foreach ((double x, double z, double ground, double share) in way)
            {
                if (!(share > 0)) continue;
                heights.Clear();
                HeightsNear(x, z, LateralM, heights);
                foreach (double h in heights) near.Add((ground, share, h));
            }

            if (near.Count == 0) return true;
            bool Clear(double c)
            {
                foreach ((double ground, double share, double h) in near)
                {
                    if (Math.Abs(ground + c * share - h) < LevelStepM - 1e-6) return false;
                }

                return true;
            }

            if (Clear(preferred)) return true;
            var candidates = new List<double>();
            foreach ((double ground, double share, double h) in near)
            {
                candidates.Add((h - ground - LevelStepM) / share);
                candidates.Add((h - ground + LevelStepM) / share);
            }

            candidates.Sort((a, b) =>
            {
                int k = Math.Abs(a - preferred).CompareTo(Math.Abs(b - preferred));
                return k != 0 ? k : a.CompareTo(b);
            });
            foreach (double c in candidates)
            {
                if (c < min - 1e-9 || c > max + 1e-9 || !Clear(c)) continue;
                cruise = c;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Marks the cells of a helicopter airspace that a protected path
        /// passes within <see cref="LateralM"/> of, with the path's height over
        /// the ground there (<paramref name="groundAt"/>), so lines keep out of
        /// them or cross at another height (<see cref="Transit.HeliCorridors.Plan"/>).
        /// </summary>
        public void MarkPlanePaths(Transit.HeliAirspace space, Func<float, float, float> groundAt)
        {
            if (space == null || m_Cells == null) return;
            float cellM = Transit.HeliAirspace.CellMetres;
            int reach = (int)Math.Ceiling(LateralM / cellM) + 1;
            double within = LateralM + cellM * 0.7072;
            foreach (AirspacePath p in m_Paths)
            {
                FlightPath path = p.Path;
                for (int k = 0; k + 1 < path.Count; k++)
                {
                    FlightPoint a = path[k], b = path[k + 1];
                    double length = a.GroundDistanceTo(b);
                    int steps = Math.Max(1, (int)Math.Ceiling(length / (cellM / 4f)));
                    for (int s = 0; s <= steps; s++)
                    {
                        FlightPoint pt = FlightPoint.Lerp(a, b, s / (double)steps);
                        space.Cell((float)pt.X, (float)pt.Z, out int ccx, out int ccz);
                        for (int dz = -reach; dz <= reach; dz++)
                        {
                            for (int dx = -reach; dx <= reach; dx++)
                            {
                                int cx = ccx + dx, cz = ccz + dz;
                                if (cx < 0 || cz < 0 || cx >= space.Width || cz >= space.Height) continue;
                                (float mx, float mz) = space.Centre(cx, cz);
                                double ex = mx - pt.X, ez = mz - pt.Z;
                                if (ex * ex + ez * ez > within * within) continue;
                                float ground = groundAt?.Invoke(mx, mz) ?? 0f;
                                space.AddPlanePath(cx, cz, (float)(pt.Y - ground));
                            }
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------ slots

        /// <summary>Forgets every slot (the planes book theirs again each step).</summary>
        public void ClearSlots()
        {
            foreach (List<Slot> s in m_Slots) s.Clear();
        }

        /// <summary>How many slots are booked now, over every crossing.</summary>
        public int SlotCount
        {
            get
            {
                int n = 0;
                foreach (List<Slot> s in m_Slots) n += s.Count;
                return n;
            }
        }

        /// <summary>
        /// Seconds to fly <paramref name="metres"/> starting at
        /// <paramref name="v0"/> m/s and speeding up at <paramref name="accel"/>
        /// m/s² to <paramref name="v1"/> (a climb, as <see cref="FlyingAgent.Step"/> flies it).
        /// </summary>
        public static double ClimbSeconds(double metres, double v0, double v1, double accel)
        {
            v0 = Math.Max(1, v0);
            if (!(metres > 0)) return metres / v0;
            if (v1 <= v0 || !(accel > 0)) return metres / v0;
            double speeding = (v1 * v1 - v0 * v0) / (2 * accel);
            if (metres >= speeding) return (v1 - v0) / accel + (metres - speeding) / v1;
            return (-v0 + Math.Sqrt(v0 * v0 + 2 * accel * metres)) / accel;
        }

        /// <summary>
        /// When a plane on <paramref name="p"/> at <paramref name="rNow"/>
        /// (going at <paramref name="speed"/>) is at <paramref name="r"/>,
        /// seconds from now; NaN when it is past it by more than <see cref="SeparationM"/>.
        /// </summary>
        static double SecondsTo(AirspacePath p, double rNow, double speed, double r, AircraftType type)
        {
            double ahead = p.Departure ? r - rNow : rNow - r;
            if (ahead < -SeparationM) return double.NaN;
            if (ahead <= 0) return ahead / Math.Max(1, speed);
            if (p.Departure) return ClimbSeconds(ahead, speed, type.ClimbSpeed, FlightPlans.AirAccel);
            return AirTraffic.ApproachSeconds(rNow, type) - AirTraffic.ApproachSeconds(r, type);
        }

        /// <summary>
        /// Whether a plane of <paramref name="type"/> on <paramref name="key"/>,
        /// at <paramref name="rNow"/> at the time <paramref name="now"/> and
        /// going at <paramref name="speed"/>, finds every timed crossing ahead
        /// free of another airport's slot; with <paramref name="owner"/> &gt; 0
        /// it books them as well (whether free or not).
        /// </summary>
        public bool Clear(AirspacePathKey key, double now, double rNow, double speed, AircraftType type, int owner = 0)
        {
            if (type == null || !m_Index.TryGetValue(key, out int index)) return true;
            AirspacePath p = m_Paths[index];
            bool free = true;
            foreach (int c in p.Timed)
            {
                double t = SecondsTo(p, rNow, speed, RAtCrossing(p, c), type);
                if (double.IsNaN(t)) continue;
                double from = now + t - SlotHalfS, to = now + t + SlotHalfS;
                List<Slot> slots = m_Slots[c];
                if (free)
                {
                    foreach (Slot s in slots)
                    {
                        if (s.Airfield != key.AirfieldId && s.From < to && from < s.To)
                        {
                            free = false;
                            break;
                        }
                    }
                }

                if (owner > 0) slots.Add(new Slot { From = from, To = to, Airfield = key.AirfieldId, Owner = owner });
            }

            return free;
        }

        /// <summary>Whether a departure lifting off at <paramref name="liftOffAt"/> (seconds of the movement clock) finds its climb's timed crossings free.</summary>
        public bool DepartureClear(AirspacePathKey path, double liftOffAt, AircraftType type) =>
            type == null || Clear(path, liftOffAt, LiftOffR(type), type.RotationSpeed, type);

        /// <summary>Whether an arrival starting its approach now, <paramref name="metres"/> from touchdown, finds its timed crossings free.</summary>
        public bool ArrivalClear(AirspacePathKey path, double now, double metres, AircraftType type) =>
            type == null || Clear(path, now, metres, type.ClimbSpeed, type);
    }
}
