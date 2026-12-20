using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// The heights a batch of imported railways and road bridges stand at (issues #1101, #1104,
    /// #1105, #1113), worked out for the batch as a whole before its pieces are built.
    ///
    /// The ground of a real map is a surface model (Copernicus GLO-30): it rises and falls a few
    /// metres over buildings, trees and the bridges themselves. A railway climbs about 1 m in 100,
    /// so a piece whose ends were set on that ground as it is could not join them: its profile kept
    /// to its grade and then jumped at one end, which the road editor measured as grades of 44 to
    /// 355 %, and refused the piece. Here a railway on the ground gets one smooth line instead:
    /// the closest, in the worst place, to the ground under it (the median of the ground around
    /// each point, so a lone roof or deck does not lift it), with no stretch steeper than its grade
    /// allows (<see cref="Rules.GradeShare"/> of it). Its ends are where the ground is then set, so
    /// the editor finds them there.
    ///
    /// A bridge or a street lifted over others (OSM's <c>layer</c>) is no longer set a fixed height
    /// over the ground at each of its own ends. It clears what it crosses on one even grade between
    /// its ends, and the joins along a long viaduct stand on the line between where it lands, not
    /// over the valley under them. A railway that has to climb to a bridge does it on the approach,
    /// at its own grade, as far back as it needs.
    ///
    /// Motorways and trunk roads on the ground, and their slip roads (#1254), are planned too. The
    /// surface model lifts them over buildings and trees, and the first piece built at an end fixes it
    /// for the pieces after it, which then climbed to it at 20 % and more and were refused. Their
    /// ground is read along each connected stretch, leaving out what lies under or over a bridge,
    /// a lifted street or a tunnel; a low share of it over about 60 m, then the widest
    /// building or tree line (about 120 m) taken away, is their ground, and their heights keep to
    /// it no steeper than their grade allows, cut at most a few metres into ground steeper than that.
    /// A bridge or lifted street over one of them is raised until it clears it. Each of their pieces keeps to the
    /// planned heights between its ends too, not only at them (<see cref="Beds"/>): the ground is graded to its line
    /// before it is built, so the road editor, which follows the ground, finds the plan there. At a dead end (the map's
    /// edge, a bridge's end) the ground is read on one side only; the stretch's trend is carried on past it, so the
    /// filter does not set the end into a slope.
    ///
    /// Nodes already built (an earlier batch, a landmark's deck) keep their height. Free of Unity:
    /// the ground and the nodes come in as functions, and every machine works out the same heights.
    /// </summary>
    public sealed partial class ImportHeightPlan
    {
        /// <summary>What the plan reads from the map and the network.</summary>
        public sealed class Rules
        {
            /// <summary>The map's ground at (x, z), metres.</summary>
            public Func<double, double, double> Ground;

            /// <summary>The height of a node already built at (x, z), or null where there is none.</summary>
            public Func<double, double, double?> Existing;

            /// <summary>The steepest grade a piece may climb (0.0125 for 1.25 %).</summary>
            public Func<OsmStreetPiece, double> MaxGrade;

            /// <summary>How far over the ground a lifted piece stands per level where it crosses what is below, metres.</summary>
            public Func<OsmStreetPiece, double> LiftPerLevel;

            /// <summary>The water's surface at (x, z), metres, at its highest tide, or null where there is none (#1238); null for a map without water.</summary>
            public Func<double, double, double?> Water;

            /// <summary>The clear height a street asks under a deck over it, metres (#1238); null to plan no bridge over another.</summary>
            public Func<OsmStreetPiece, double> Clearance;

            /// <summary>The decks already built over a motorway or trunk road on the ground (#1238, an earlier batch's); null for none.</summary>
            public Func<OsmStreetPiece, IReadOnlyList<Overhead>> Overheads;

            /// <summary>The share of a piece's grade limit the plan uses: the rest is room for its curve being longer than its line.</summary>
            public double GradeShare = 0.85;

            /// <summary>How far apart the plan samples the ground along a railway on the ground, metres.</summary>
            public double Spacing = 8.0;

            /// <summary>How far around a point of a railway the ground is read for its median, metres.</summary>
            public double GroundReach = 16.0;

            /// <summary>The least a planned end must differ from the ground for the ground to be set to it, metres.</summary>
            public double PadTolerance = 0.02;

            /// <summary>The most the ground is raised or lowered at an end, metres: beyond it the end is left on the ground as it is.</summary>
            public double MostPad = 8.0;

            /// <summary>How far above the lowest line the grade allows a target may be and still be taken for the ground, metres.</summary>
            public double AboveGround = 3.0;

            /// <summary>A motorway's or trunk road's ground (#1254): how long a stretch of it a low share is read over, metres.</summary>
            public double RoadWindow = 60.0;

            /// <summary>The share of the ground in <see cref="RoadWindow"/> under its ground (0.2: a fifth of it is lower).</summary>
            public double RoadLowShare = 0.2;

            /// <summary>The widest object on its ground taken away (a block of buildings, a tree line), metres.</summary>
            public double RoadOpening = 120.0;

            /// <summary>How far past the side of a bridge, lifted street or tunnel its ground is not read, metres (the surface model's cells are 30 m).</summary>
            public double MaskMargin = 15.0;

            /// <summary>The most a motorway is set under its ground where the ground is steeper than its grade, metres; past it, it follows the ground.</summary>
            public double MostCut = 3.0;

            /// <summary>As <see cref="PadTolerance"/> and <see cref="MostPad"/> for the ends of a motorway or trunk road on the ground, metres.</summary>
            public double RoadPadTolerance = 0.25, RoadMostPad = 20.0;
        }

        /// <summary>The end of a railway piece on the ground, where the ground is set to the railway's height before the piece is built.</summary>
        public readonly struct Pad
        {
            public readonly double X, Z, Height, DirX, DirZ;

            /// <summary>The end of a motorway or trunk road, not a railway (#1254): a wider pad.</summary>
            public readonly bool Road;

            /// <summary>
            /// The end is where a bridge, lifted street or tunnel begins (#1254): the pad reaches along the piece only
            /// (<see cref="DirX"/>, <see cref="DirZ"/>), not past the end, so it lifts no ground under the deck.
            /// </summary>
            public readonly bool Abutment;

            public Pad(double x, double z, double height, double dirX, double dirZ, bool road = false, bool abutment = false)
            {
                X = x;
                Z = z;
                Height = height;
                DirX = dirX;
                DirZ = dirZ;
                Road = road;
                Abutment = abutment;
            }
        }

        /// <summary>
        /// The planned line of a motorway's or trunk road's piece on the ground (#1254): a point every
        /// <see cref="Rules.Spacing"/> or less from its start to its end, each at the height planned there.
        /// </summary>
        public sealed class Bed
        {
            /// <summary>The piece it is the line of.</summary>
            public OsmStreetPiece Piece;

            /// <summary>Where each point is (map metres) and its planned height; the first and last are the piece's ends.</summary>
            public double[] X, Z, Height;

            /// <summary>Whether a bridge, lifted street or tunnel goes on from its start, its end (#1207).</summary>
            public bool StructureAtStart, StructureAtEnd;

            public int Count => X?.Length ?? 0;
        }

        sealed class Vertex
        {
            public double X, Z;

            /// <summary>The height it would best stand at (the ground), NaN for none (a join in mid-viaduct).</summary>
            public double Target = double.NaN;

            /// <summary>An existing node's height, NaN when it is free.</summary>
            public double Pinned = double.NaN;

            /// <summary>The least it may stand at (a lifted piece clearing what it crosses), NaN for no limit.</summary>
            public double Least = double.NaN;

            /// <summary>The most it may stand at (a road under a deck already built, #1238), NaN for no limit.</summary>
            public double Most = double.NaN;

            /// <summary>On a road on the ground, in water (#1238): the ground there is never graded.</summary>
            public bool Wet;

            /// <summary>The height the whole import's plan gave it (#1207, <see cref="OsmStreetPiece.Heights"/>), NaN for none.</summary>
            public double Given = double.NaN;

            public double Height = double.NaN;
            public readonly List<(int To, double Cost)> Links = new List<(int, double)>();

            /// <summary>On a motorway or trunk road on the ground (#1254).</summary>
            public bool Road;

            /// <summary>A road's ground here, NaN where it is not read (under or over a bridge, a lifted street, a tunnel).</summary>
            public double Raw = double.NaN;

            /// <summary>Its neighbours along roads on the ground, and how far, metres; null off them.</summary>
            public List<(int To, double Length)> RoadLinks;

            /// <summary>
            /// A point past a dead end of a road on the ground (#1254), its ground the stretch's trend carried on: read by the
            /// filter only, so the end's ground is read both sides as everywhere else. Never planned, never built.
            /// </summary>
            public bool Ghost;
        }

        readonly List<Vertex> m_Vertices = new List<Vertex>();
        readonly Dictionary<(long, long), int> m_ByPlace = new Dictionary<(long, long), int>();
        readonly List<Pad> m_Pads = new List<Pad>();
        readonly List<StructureEdge> m_Structures = new List<StructureEdge>();
        readonly List<int> m_RoadVertices = new List<int>();
        readonly List<(OsmStreetPiece Piece, List<int> Line)> m_RoadPieces = new List<(OsmStreetPiece, List<int>)>();
        readonly List<Bed> m_Beds = new List<Bed>();
        readonly HashSet<(long, long)> m_OffGroundEnds = new HashSet<(long, long)>();
        Rules m_Rules;
        IReadOnlyList<OsmStreetPiece> m_Pieces;

        /// <summary>Where the ground is set before the batch is built: railway ends on the ground whose planned height is not the ground's.</summary>
        public IReadOnlyList<Pad> Pads => m_Pads;

        /// <summary>
        /// The planned line of every motorway's and trunk road's piece on the ground (#1254), in the pieces' order: the
        /// ground is graded to it (where <see cref="GradedRuns"/> says) before the batch is built, so the piece follows it
        /// between its ends as well as at them.
        /// </summary>
        public IReadOnlyList<Bed> Beds => m_Beds;

        /// <summary>The vertices planned (for tests).</summary>
        public int Vertices => m_Vertices.Count;

        /// <summary>Whether a piece's height comes from the plan: a railway, a road bridge or lifted street, or a motorway or trunk road (#1254), not sunk.</summary>
        public static bool Planned(OsmStreetPiece p)
        {
            if (p?.Profile == null || p.Tunnel || p.OnDeck) return false;
            if (p.StartLevel < 0 || p.EndLevel < 0 || p.EdgeStartLevel < 0 || p.EdgeEndLevel < 0) return false;
            if (p.Lifted && p.Profile.Level < 0) return false;
            return p.Profile.Rail != null || Structure(p) || GroundRoad(p);
        }

        /// <summary>A motorway or trunk road, or one of their slip roads, on the ground (#1254): its heights come from a filtered ground.</summary>
        public static bool GroundRoad(OsmStreetPiece p) =>
            p?.Profile != null && !p.OnDeck && p.Profile.Rail == null && !p.Bridge && !p.Tunnel && !p.Lifted &&
            (p.Profile.Class == RoadClass.Motorway || p.Profile.Class == RoadClass.Trunk);

        /// <summary>Whether a piece stands off the ground: what the surface model shows over it or under it is not the ground of a road beside it.</summary>
        static bool OffGround(OsmStreetPiece p) => p?.Profile != null && (p.Bridge || p.Tunnel || p.Lifted);

        /// <summary>Whether a piece is built at an even grade between its street's ends (a bridge, or lifted over the streets it crosses).</summary>
        static bool Structure(OsmStreetPiece p) => p.Bridge || p.Lifted;

        /// <summary>The planned height at (x, z) (a piece's end), false where the plan has none.</summary>
        public bool TryGet(double x, double z, out double height)
        {
            height = 0;
            if (!m_ByPlace.TryGetValue(Key(x, z), out int i)) return false;
            Vertex v = m_Vertices[i];
            if (double.IsNaN(v.Height)) return false;
            height = v.Height;
            return true;
        }

        /// <summary>Plans the heights of a batch's railways and road bridges.</summary>
        public static ImportHeightPlan Make(IReadOnlyList<OsmStreetPiece> pieces, Rules rules)
        {
            var plan = new ImportHeightPlan();
            if (pieces == null || rules?.Ground == null || rules.MaxGrade == null) return plan;
            plan.m_Rules = rules;
            plan.m_Pieces = pieces;
            plan.Build(pieces, rules);
            plan.Solve();
            // A bridge or lifted street over a motorway planned higher than the surface model put it clears it (#1254).
            if (plan.RaiseOverRoads(rules)) plan.Solve();
            // Motorway and trunk bridges over water and each other (#1238, ImportHeightPlan.Clearances.cs); their approaches may rise under others.
            if (plan.RaiseBridges(rules) && plan.RaiseOverRoads(rules)) plan.Solve();
            plan.MakePads(pieces, rules);
            plan.MakeBeds();
            return plan;
        }

        // ---------------------------------------------------------------- the graph

        static (long, long) Key(double x, double z) => ((long)Math.Round(x * 8.0), (long)Math.Round(z * 8.0));

        int At(double x, double z, Rules rules)
        {
            (long, long) key = Key(x, z);
            if (m_ByPlace.TryGetValue(key, out int i)) return i;
            i = Add(x, z, rules, nodeThere: true);
            m_ByPlace[key] = i;
            return i;
        }

        /// <summary>A new vertex; one where a piece ends (<paramref name="nodeThere"/>) keeps the height of a node already built there.</summary>
        int Add(double x, double z, Rules rules, bool nodeThere)
        {
            var v = new Vertex { X = x, Z = z };
            double? existing = nodeThere ? rules.Existing?.Invoke(x, z) : null;
            if (existing.HasValue) v.Pinned = existing.Value;
            m_Vertices.Add(v);
            return m_Vertices.Count - 1;
        }

        void Link(int a, int b, double cost)
        {
            if (a == b) return;
            m_Vertices[a].Links.Add((b, cost));
            m_Vertices[b].Links.Add((a, cost));
        }

        void Build(IReadOnlyList<OsmStreetPiece> pieces, Rules rules)
        {
            // The ends of every piece not planned: a street on the ground lands a road bridge there.
            var landings = new HashSet<(long, long)>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (p?.Profile == null || p.OnDeck || Planned(p)) continue;
                landings.Add(Key(p.A.X, p.A.Y));
                landings.Add(Key(p.D.X, p.D.Y));
            }

            // Where the surface model is no road's ground: around every bridge, lifted street and tunnel (#1254).
            Masks masks = null;
            foreach (OsmStreetPiece p in pieces)
            {
                if (!OffGround(p)) continue;
                m_OffGroundEnds.Add(Key(p.A.X, p.A.Y));
                m_OffGroundEnds.Add(Key(p.D.X, p.D.Y));
                masks ??= new Masks();
                masks.Add(Line(p), Math.Max(2.0, p.Profile.TotalWidth * 0.5) + rules.MaskMargin);
            }

            // Each bridge or lifted street once, end to end: its pieces lie on one even grade between its ends.
            var structures = new Dictionary<int, StructureEdge>();
            var order = new List<int>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (!Planned(p)) continue;
                double grade = Math.Max(1e-4, rules.MaxGrade(p) * rules.GradeShare);
                if (!Structure(p))
                {
                    if (p.Profile.Rail != null) AddRailOnGround(p, grade, rules);
                    else AddRoadOnGround(p, grade, rules, masks);
                    continue;
                }

                if (!structures.TryGetValue(p.Edge, out StructureEdge edge))
                {
                    edge = new StructureEdge { Piece = p, Grade = grade };
                    structures[p.Edge] = edge;
                    order.Add(p.Edge);
                }

                edge.Grade = Math.Min(edge.Grade, grade);
                edge.Sample(p, rules);
                if (p.Heights != null && p.Heights.Length == 2) edge.Heights = p.Heights;
            }

            // How many bridges and lifted streets meet at each end: where only one does, it lands there.
            var structureEnds = new Dictionary<(long, long), int>();
            foreach (int id in order)
            {
                OsmStreetPiece p = structures[id].Piece;
                foreach ((long, long) key in new[] { Key(p.EdgeStart.X, p.EdgeStart.Y), Key(p.EdgeEnd.X, p.EdgeEnd.Y) })
                {
                    structureEnds.TryGetValue(key, out int count);
                    structureEnds[key] = count + 1;
                }
            }

            // The roads' ground, now every stretch is joined up (#1254).
            RoadTargets(rules);
            LinkSideBySide();   // #1207, ImportHeightPlan.Whole.cs; not on two levels (#1205, ImportHeightPlan.Sides.cs)

            foreach (int id in order)
            {
                StructureEdge edge = structures[id];
                OsmStreetPiece p = edge.Piece;
                int a = At(p.EdgeStart.X, p.EdgeStart.Y, rules), b = At(p.EdgeEnd.X, p.EdgeEnd.Y, rules);
                edge.A = a;
                edge.B = b;
                m_Structures.Add(edge);
                Link(a, b, edge.Grade * Math.Max(p.EdgeLength, 0.01));
                if (edge.Heights != null)
                {
                    // Planned with the whole import (#1207): what it clears and where it lands are in its heights already.
                    Give(a, edge.Heights[0]);
                    Give(b, edge.Heights[1]);
                    continue;
                }

                bool rail = p.Profile.Rail != null;
                // Where a bridge lands (on a street, or where no other bridge goes on), the ground: a railway's the median
                // around it, as its track on the ground has. A join in mid-viaduct has none: it stands on the line between landings.
                for (int side = 0; side < 2; side++)
                {
                    Vector2 end = side == 0 ? p.EdgeStart : p.EdgeEnd;
                    (long, long) key = Key(end.X, end.Y);
                    if (!landings.Contains(key) && structureEnds[key] > 1) continue;
                    // On a motorway's end its filtered ground, from the road's side: the deck in the surface model is not it (#1254).
                    if (m_Vertices[side == 0 ? a : b].Road) continue;
                    SetTarget(side == 0 ? a : b, rail ? MedianGround(end.X, end.Y, rules) : rules.Ground(end.X, end.Y));
                }

                // A street lifted over others clears them on its even grade: its ends are raised together until it does.
                if (p.Lifted && (p.EdgeStartLevel > 0 || p.EdgeEndLevel > 0) && rules.LiftPerLevel != null)
                {
                    // Its end on a motorway on the ground is lifted from the road's filtered ground, not the surface model's (#1254).
                    (double start, double end) = edge.Least(rules.LiftPerLevel(p), m_Vertices[a].Road ? m_Vertices[a].Target : double.NaN,
                        m_Vertices[b].Road ? m_Vertices[b].Target : double.NaN);
                    SetLeast(a, start);
                    SetLeast(b, end);
                }
            }
        }

        void SetTarget(int i, double target)
        {
            Vertex v = m_Vertices[i];
            v.Target = double.IsNaN(v.Target) ? target : Math.Min(v.Target, target);
        }

        void SetLeast(int i, double least)
        {
            Vertex v = m_Vertices[i];
            v.Least = double.IsNaN(v.Least) ? least : Math.Max(v.Least, least);
        }

        /// <summary>A railway on the ground: its line, a vertex every <see cref="Rules.Spacing"/>, each wanting the median ground around it.</summary>
        void AddRailOnGround(OsmStreetPiece p, double grade, Rules rules)
        {
            List<Vector2> line = Line(p);
            int previous = At(line[0].X, line[0].Y, rules);
            SetTarget(previous, MedianGround(line[0].X, line[0].Y, rules));
            for (int i = 1; i < line.Count; i++)
            {
                Vector2 from = line[i - 1], to = line[i];
                double length = Vector2.Distance(from, to);
                int steps = Math.Max(1, (int)Math.Ceiling(length / rules.Spacing));
                for (int s = 1; s <= steps; s++)
                {
                    bool last = s == steps;
                    double t = s / (double)steps;
                    double x = from.X + (to.X - from.X) * t, z = from.Y + (to.Y - from.Y) * t;
                    // The line's own points join other pieces only at its ends; the samples between are the plan's.
                    int next = last && i == line.Count - 1 ? At(x, z, rules) : Add(x, z, rules, nodeThere: false);
                    SetTarget(next, MedianGround(x, z, rules));
                    Link(previous, next, grade * length / steps);
                    previous = next;
                }
            }
        }

        /// <summary>
        /// A motorway or trunk road on the ground (#1254): as a railway's, a vertex every <see cref="Rules.Spacing"/>, each
        /// with its ground read (none near a bridge, lifted street or tunnel); <see cref="RoadTargets"/> filters it once all are in.
        /// </summary>
        void AddRoadOnGround(OsmStreetPiece p, double grade, Rules rules, Masks masks)
        {
            List<Vector2> line = Line(p);
            int previous = RoadVertex(At(line[0].X, line[0].Y, rules), rules, masks);
            var own = new List<int> { previous };   // its line, for its bed (#1254)
            for (int i = 1; i < line.Count; i++)
            {
                Vector2 from = line[i - 1], to = line[i];
                double length = Vector2.Distance(from, to);
                int steps = Math.Max(1, (int)Math.Ceiling(length / rules.Spacing));
                for (int s = 1; s <= steps; s++)
                {
                    bool last = s == steps;
                    double t = s / (double)steps;
                    double x = from.X + (to.X - from.X) * t, z = from.Y + (to.Y - from.Y) * t;
                    int next = RoadVertex(last && i == line.Count - 1 ? At(x, z, rules) : Add(x, z, rules, nodeThere: false), rules, masks);
                    Link(previous, next, grade * length / steps);
                    if (previous != next)
                    {
                        m_Vertices[previous].RoadLinks.Add((next, length / steps));
                        m_Vertices[next].RoadLinks.Add((previous, length / steps));
                        own.Add(next);
                    }

                    previous = next;
                }
            }

            GiveLine(p, own);   // #1207, ImportHeightPlan.Whole.cs
            m_RoadPieces.Add((p, own));
            KeepUnderDecks(p, own, rules);   // #1238, ImportHeightPlan.Clearances.cs
        }

        /// <summary>Marks a vertex as on a road on the ground, its ground read once.</summary>
        int RoadVertex(int i, Rules rules, Masks masks)
        {
            Vertex v = m_Vertices[i];
            if (v.Road) return i;
            v.Road = true;
            v.RoadLinks = new List<(int, double)>();
            v.Raw = masks != null && masks.Covers(v.X, v.Z) ? double.NaN : rules.Ground(v.X, v.Z);
            StandOverWater(i, rules);   // #1238, ImportHeightPlan.Clearances.cs
            m_RoadVertices.Add(i);
            return i;
        }

        /// <summary>
        /// Each road vertex's ground (#1254): the low share (<see cref="Rules.RoadLowShare"/>) of the ground read within half
        /// <see cref="Rules.RoadWindow"/> along the roads, so a lone roof or tree is passed by; then what is narrower than
        /// <see cref="Rules.RoadOpening"/> and stands over the ground both sides of it (a block, a tree line) taken away: the
        /// least within half of it, then the most of those (an opening, which keeps a slope of any grade as it is).
        /// </summary>
        void RoadTargets(Rules rules)
        {
            if (m_RoadVertices.Count == 0) return;
            if (m_RoadVertices.TrueForAll(i => !double.IsNaN(m_Vertices[i].Given))) return;   // planned with the whole import (#1207)
            // The filter's vertices: the roads' own, then the ghosts past their dead ends, read but never planned.
            var filtered = new List<int>(m_RoadVertices);
            AddGhosts(rules, filtered);
            int n = filtered.Count;
            var low = new double[n];
            var eroded = new double[n];
            var index = new Dictionary<int, int>(n);
            for (int k = 0; k < n; k++) index[filtered[k]] = k;
            var near = new List<int>();
            var heights = new List<double>();
            var search = new RoadSearch(m_Vertices.Count);
            for (int k = 0; k < n; k++)
            {
                search.Near(m_Vertices, filtered[k], rules.RoadWindow * 0.5, near);
                heights.Clear();
                foreach (int j in near)
                {
                    if (!double.IsNaN(m_Vertices[j].Raw)) heights.Add(m_Vertices[j].Raw);
                }

                if (heights.Count == 0)
                {
                    low[k] = double.NaN;
                    continue;
                }

                heights.Sort();
                low[k] = heights[(int)Math.Floor(Math.Max(0.0, Math.Min(1.0, rules.RoadLowShare)) * (heights.Count - 1))];
            }

            double reach = rules.RoadOpening * 0.5;
            for (int k = 0; k < n; k++) eroded[k] = Extreme(search, filtered[k], reach, near, low, index, highest: false);
            for (int k = 0; k < m_RoadVertices.Count; k++)
            {
                double target = Extreme(search, m_RoadVertices[k], reach, near, eroded, index, highest: true);
                if (!double.IsNaN(target)) SetTarget(m_RoadVertices[k], target);
            }
        }

        /// <summary>
        /// Ghosts past each dead end of the roads on the ground (#1254): a vertex with one road neighbour (the map's edge,
        /// a bridge's or tunnel's end, a road that stops). The filter reads the ground both sides of a point; at a dead end it
        /// had one side only, and on a slope that set the end into the ground by the slope over the filter's reach (3 m in
        /// 60 m at 5 %). Here the ground's trend over the last <see cref="Rules.RoadOpening"/> before the end (a line through
        /// it, its slope the median of the slopes between its points, so a roof or a tree line does not tilt it) is carried on
        /// past the end, a ghost every <see cref="Rules.Spacing"/> as far as the filter reaches; level from as far past
        /// the end as the trend was read over, and from the last ground read where the end's own is not (by a bridge): the
        /// slope of the road 100 m back set a bridge's one end 8 m too high and its other 15 m too low (#1205).
        /// </summary>
        void AddGhosts(Rules rules, List<int> filtered)
        {
            // Every dead end first, so a short stretch's two ends do not read each other's ghosts.
            var ends = new List<(int End, double DirX, double DirZ, double Slope, double Height, double Read)>();
            var along = new List<double>();
            var heights = new List<double>();
            foreach (int e in m_RoadVertices)
            {
                Vertex end = m_Vertices[e];
                if (end.RoadLinks.Count != 1) continue;
                along.Clear();
                heights.Clear();
                if (!double.IsNaN(end.Raw))
                {
                    along.Add(0);
                    heights.Add(end.Raw);
                }

                // Back along the stretch, as far as the filter's opening or the first fork.
                int from = e, at = end.RoadLinks[0].To;
                double distance = end.RoadLinks[0].Length;
                while (distance <= rules.RoadOpening)
                {
                    Vertex v = m_Vertices[at];
                    if (!double.IsNaN(v.Raw))
                    {
                        along.Add(-distance);
                        heights.Add(v.Raw);
                    }

                    if (v.RoadLinks.Count != 2) break;
                    int next = v.RoadLinks[0].To == from ? 1 : 0;
                    from = at;
                    distance += v.RoadLinks[next].Length;
                    at = v.RoadLinks[next].To;
                    if (at == e) break;   // a loop
                }

                if (along.Count < 3) continue;
                Vertex inner = m_Vertices[end.RoadLinks[0].To];
                double dx = end.X - inner.X, dz = end.Z - inner.Z, l = Math.Sqrt(dx * dx + dz * dz);
                if (l < 1e-6) continue;
                (double slope, double height) = Trend(along, heights);
                ends.Add((e, dx / l, dz / l, slope, height, along[0] < 0 ? along[0] : -along[along.Count - 1]));
            }

            double reach = rules.RoadWindow * 0.5 + rules.RoadOpening;
            int steps = Math.Max(1, (int)Math.Ceiling(reach / rules.Spacing));
            foreach ((int e, double dirX, double dirZ, double slope, double height, double read) in ends)
            {
                int previous = e;
                for (int s = 1; s <= steps; s++)
                {
                    double d = s * rules.Spacing;
                    Vertex end = m_Vertices[e];
                    var ghost = new Vertex
                    {
                        X = end.X + dirX * d,
                        Z = end.Z + dirZ * d,
                        Ghost = true,
                        Raw = height + slope * Math.Min(d, read),
                        RoadLinks = new List<(int, double)>(),
                    };
                    m_Vertices.Add(ghost);
                    int g = m_Vertices.Count - 1;
                    m_Vertices[previous].RoadLinks.Add((g, rules.Spacing));
                    ghost.RoadLinks.Add((previous, rules.Spacing));
                    filtered.Add(g);
                    previous = g;
                }
            }
        }

        /// <summary>
        /// A line through (along, height) points that a few outliers do not move: its slope the median of the slopes
        /// between every two of them (Theil and Sen), its height at 0 the median of what each point gives there.
        /// </summary>
        static (double Slope, double Height) Trend(IReadOnlyList<double> along, IReadOnlyList<double> heights)
        {
            var slopes = new List<double>();
            for (int i = 0; i < along.Count; i++)
            {
                for (int j = i + 1; j < along.Count; j++)
                {
                    double run = along[j] - along[i];
                    if (Math.Abs(run) > 1e-6) slopes.Add((heights[j] - heights[i]) / run);
                }
            }

            double slope = Median(slopes);
            var at = new List<double>(along.Count);
            for (int i = 0; i < along.Count; i++) at.Add(heights[i] - slope * along[i]);
            return (slope, Median(at));
        }

        static double Median(List<double> values)
        {
            if (values.Count == 0) return 0;
            values.Sort();
            int m = values.Count / 2;
            return values.Count % 2 == 1 ? values[m] : (values[m - 1] + values[m]) * 0.5;
        }

        /// <summary>The least (or most) of <paramref name="values"/> within <paramref name="reach"/> of a road vertex along the roads, NaN for none.</summary>
        double Extreme(RoadSearch search, int from, double reach, List<int> near, double[] values, Dictionary<int, int> index, bool highest)
        {
            search.Near(m_Vertices, from, reach, near);
            double best = double.NaN;
            foreach (int j in near)
            {
                double value = values[index[j]];
                if (double.IsNaN(value)) continue;
                if (double.IsNaN(best) || (highest ? value > best : value < best)) best = value;
            }

            return best;
        }

        /// <summary>The road vertices within a distance of one along the roads on the ground: a Dijkstra cut short, its arrays kept between calls.</summary>
        sealed class RoadSearch
        {
            readonly double[] m_Distance;
            readonly List<int> m_Touched = new List<int>();
            readonly Heap m_Heap = new Heap(highest: false);

            public RoadSearch(int vertices)
            {
                m_Distance = new double[vertices];
                for (int i = 0; i < vertices; i++) m_Distance[i] = double.PositiveInfinity;
            }

            /// <summary>Fills <paramref name="near"/> with <paramref name="from"/> and every road vertex within <paramref name="reach"/> of it, in the order reached.</summary>
            public void Near(List<Vertex> vertices, int from, double reach, List<int> near)
            {
                near.Clear();
                foreach (int i in m_Touched) m_Distance[i] = double.PositiveInfinity;
                m_Touched.Clear();
                m_Distance[from] = 0;
                m_Touched.Add(from);
                m_Heap.Push(0, from);
                while (m_Heap.Count > 0)
                {
                    (double d, int i) = m_Heap.Pop();
                    if (d != m_Distance[i]) continue;
                    near.Add(i);
                    List<(int To, double Length)> links = vertices[i].RoadLinks;
                    if (links == null) continue;
                    foreach ((int to, double length) in links)
                    {
                        double candidate = d + length;
                        if (candidate > reach || candidate >= m_Distance[to]) continue;
                        if (double.IsPositiveInfinity(m_Distance[to])) m_Touched.Add(to);
                        m_Distance[to] = candidate;
                        m_Heap.Push(candidate, to);
                    }
                }
            }
        }

        /// <summary>The footprints of what stands off the ground, as lines with a reach each side, in cells for a quick look-up.</summary>
        sealed class Masks
        {
            const double Cell = 32.0;
            readonly List<(Vector2 A, Vector2 B, double Reach)> m_Segments = new List<(Vector2, Vector2, double)>();
            readonly Dictionary<(long, long), List<int>> m_Cells = new Dictionary<(long, long), List<int>>();

            public void Add(List<Vector2> line, double reach)
            {
                for (int i = 1; i < line.Count; i++)
                {
                    Vector2 a = line[i - 1], b = line[i];
                    int index = m_Segments.Count;
                    m_Segments.Add((a, b, reach));
                    long x0 = (long)Math.Floor((Math.Min(a.X, b.X) - reach) / Cell), x1 = (long)Math.Floor((Math.Max(a.X, b.X) + reach) / Cell);
                    long z0 = (long)Math.Floor((Math.Min(a.Y, b.Y) - reach) / Cell), z1 = (long)Math.Floor((Math.Max(a.Y, b.Y) + reach) / Cell);
                    for (long cx = x0; cx <= x1; cx++)
                    {
                        for (long cz = z0; cz <= z1; cz++)
                        {
                            if (!m_Cells.TryGetValue((cx, cz), out List<int> list))
                            {
                                list = new List<int>();
                                m_Cells[(cx, cz)] = list;
                            }

                            list.Add(index);
                        }
                    }
                }
            }

            /// <summary>Whether (x, z) is within the reach of any of them.</summary>
            public bool Covers(double x, double z)
            {
                if (!m_Cells.TryGetValue(((long)Math.Floor(x / Cell), (long)Math.Floor(z / Cell)), out List<int> list)) return false;
                foreach (int i in list)
                {
                    (Vector2 a, Vector2 b, double reach) = m_Segments[i];
                    if (Distance(x, z, a, b) <= reach) return true;
                }

                return false;
            }

            static double Distance(double x, double z, Vector2 a, Vector2 b)
            {
                double dx = b.X - a.X, dz = b.Y - a.Y, l2 = dx * dx + dz * dz;
                double t = l2 > 1e-12 ? Math.Max(0, Math.Min(1, ((x - a.X) * dx + (z - a.Y) * dz) / l2)) : 0;
                double ex = a.X + dx * t - x, ez = a.Y + dz * t - z;
                return Math.Sqrt(ex * ex + ez * ez);
            }
        }

        static List<Vector2> Line(OsmStreetPiece p)
        {
            var line = new List<Vector2>();
            if (p.Points != null && p.Points.Length >= 2) line.AddRange(p.Points);
            else
            {
                line.Add(p.A);
                line.Add(p.D);
            }

            // The piece's own ends, exactly: the editor joins pieces there.
            line[0] = p.A;
            line[line.Count - 1] = p.D;
            return line;
        }

        /// <summary>Directions around a point the ground is read in: the eight compass points.</summary>
        static readonly (double X, double Z)[] s_Around =
        {
            (1.0, 0.0), (0.7071067811865476, 0.7071067811865476), (0.0, 1.0), (-0.7071067811865476, 0.7071067811865476),
            (-1.0, 0.0), (-0.7071067811865476, -0.7071067811865476), (0.0, -1.0), (0.7071067811865476, -0.7071067811865476),
        };

        /// <summary>The median of the ground at a point and around it at half and all of <see cref="Rules.GroundReach"/>: a lone roof, tree or deck does not move it.</summary>
        public static double MedianGround(double x, double z, Rules rules)
        {
            var heights = new double[1 + 2 * s_Around.Length];
            int n = 0;
            heights[n++] = rules.Ground(x, z);
            foreach (double r in new[] { rules.GroundReach * 0.5, rules.GroundReach })
            {
                foreach ((double dx, double dz) in s_Around) heights[n++] = rules.Ground(x + dx * r, z + dz * r);
            }

            Array.Sort(heights);
            return heights[n / 2];
        }

        /// <summary>A bridge or lifted street, gathered from its pieces: its ground along it, as fractions of its length.</summary>
        sealed class StructureEdge
        {
            public OsmStreetPiece Piece;
            public double Grade;
            public readonly List<(double T, double Ground)> Ground = new List<(double, double)>();

            /// <summary>Where each of <see cref="Ground"/> was read (#1254: what passes under it there).</summary>
            public readonly List<Vector2> Where = new List<Vector2>();

            /// <summary>The heights the whole import's plan gave its ends (#1207), null for none.</summary>
            public float[] Heights;

            /// <summary>Its ends' vertices.</summary>
            public int A = -1, B = -1;

            (Vector2 Min, Vector2 Max)? m_Box;

            /// <summary>The bounds of its line (#1238), read once all its pieces are in.</summary>
            public (Vector2 Min, Vector2 Max) Box()
            {
                if (m_Box.HasValue) return m_Box.Value;
                var min = new Vector2(float.MaxValue, float.MaxValue);
                var max = new Vector2(float.MinValue, float.MinValue);
                foreach (Vector2 p in Where)
                {
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }

                m_Box = (min, max);
                return m_Box.Value;
            }

            public void Sample(OsmStreetPiece p, Rules rules)
            {
                List<Vector2> line = Line(p);
                double along = p.StartAlong, length = Math.Max(p.EdgeLength, 0.01);
                Ground.Add((along / length, rules.Ground(line[0].X, line[0].Y)));
                Where.Add(line[0]);
                for (int i = 1; i < line.Count; i++)
                {
                    double step = Vector2.Distance(line[i - 1], line[i]);
                    int steps = Math.Max(1, (int)Math.Ceiling(step / rules.Spacing));
                    for (int s = 1; s <= steps; s++)
                    {
                        double t = s / (double)steps;
                        double x = line[i - 1].X + (line[i].X - line[i - 1].X) * t, z = line[i - 1].Y + (line[i].Y - line[i - 1].Y) * t;
                        Ground.Add(((along + step * t) / length, rules.Ground(x, z)));
                        Where.Add(new Vector2((float)x, (float)z));
                    }

                    along += step;
                }
            }

            /// <summary>
            /// The least heights of its ends: each end's ground plus its level's lift (as it stood before),
            /// or the lift over it, both raised by as much as the even grade between them falls short of the lift over the ground anywhere along it.
            /// </summary>
            public (double Start, double End) Least(double liftPerLevel, double startGround = double.NaN, double endGround = double.NaN)
            {
                double start = Ground.Count > 0 ? Ground[0].Ground : 0, end = start;
                double first = double.MaxValue, last = double.MinValue;
                foreach ((double t, double g) in Ground)
                {
                    if (t < first)
                    {
                        first = t;
                        start = g;
                    }

                    if (t > last)
                    {
                        last = t;
                        end = g;
                    }
                }

                if (!double.IsNaN(startGround)) start = startGround;
                if (!double.IsNaN(endGround)) end = endGround;

                // A road keeps the lift of its levels at its ends, as before. A railway clears one level: what it crosses
                // is in the street below, and OSM's layer 3 of a railway bridge is no 22 m climb at 1 in 100 (#1101).
                bool rail = Piece.Profile.Rail != null;
                int startLevels = rail ? Math.Min(1, Math.Max(0, Piece.EdgeStartLevel)) : Math.Max(0, Piece.EdgeStartLevel);
                int endLevels = rail ? Math.Min(1, Math.Max(0, Piece.EdgeEndLevel)) : Math.Max(0, Piece.EdgeEndLevel);
                double lift = liftPerLevel * (rail ? 1 : Math.Max(Math.Max(startLevels, endLevels), Piece.Profile.Level));
                double h1 = start + liftPerLevel * startLevels, h2 = end + liftPerLevel * endLevels;
                // Each end over its own ground first: a bridge that lands at one end and is a level up at the other was raised whole, a
                // level too high at the end already up (#1205).
                h1 = Math.Max(h1, start + lift);
                h2 = Math.Max(h2, end + lift);
                // What a road's line is short of near one end raises that end; what is left, both. A road's filtered ground well under the
                // ground beside its end lifted the far end too, and the whole interchange with it (Lumiar, #1205).
                if (!rail)
                {
                    // From the ends inwards, so a sample is held against a line whose ends already clear what is beside them.
                    var samples = new List<(double T, double Under)>(Under());
                    samples.Sort((x, y) =>
                    {
                        int c = Math.Min(x.T, 1 - x.T).CompareTo(Math.Min(y.T, 1 - y.T));
                        return c != 0 ? c : x.T != y.T ? x.T.CompareTo(y.T) : x.Under.CompareTo(y.Under);
                    });
                    foreach ((double t, double under) in samples)
                    {
                        double s = under + lift - (h1 + (h2 - h1) * t);
                        if (s <= 0) continue;
                        if (t < NearOneEnd) h1 += s / (1 - t);
                        else if (t > 1 - NearOneEnd) h2 += s / t;
                    }
                }

                double raise = 0;
                foreach ((double t, double under) in Under()) raise = Math.Max(raise, under + lift - (h1 + (h2 - h1) * t));
                return (h1 + raise, h2 + raise);

                IEnumerable<(double T, double Under)> Under()
                {
                    foreach ((double t, double g) in Ground)
                    {
                        yield return (Math.Max(0, Math.Min(1, t)),
                            t == first && !double.IsNaN(startGround) ? startGround : t == last && !double.IsNaN(endGround) ? endGround : g);
                    }
                }
            }

            /// <summary>The share of a bridge's length from an end within which what its line is short of is made up at that end alone.</summary>
            const double NearOneEnd = 1.0 / 3;
        }

        /// <summary>
        /// Raises each bridge and lifted street whose line crosses a motorway or trunk road on the ground (#1254) until it
        /// clears the road as planned by a level (<see cref="Rules.LiftPerLevel"/>): the road may stand higher than the
        /// surface model put it, which the structure was planned from. The road within half a <see cref="Rules.RoadWindow"/>
        /// of the structure's own ends is where it lands, not under it. True when any was raised.
        /// </summary>
        bool RaiseOverRoads(Rules rules)
        {
            if (m_RoadVertices.Count == 0 || m_Structures.Count == 0 || rules.LiftPerLevel == null) return false;
            const double cell = 16.0;
            var cells = new Dictionary<(long, long), List<int>>();
            foreach (int i in m_RoadVertices)
            {
                Vertex v = m_Vertices[i];
                if (double.IsNaN(v.Height)) continue;
                (long, long) key = ((long)Math.Floor(v.X / cell), (long)Math.Floor(v.Z / cell));
                if (!cells.TryGetValue(key, out List<int> list))
                {
                    list = new List<int>();
                    cells[key] = list;
                }

                list.Add(i);
            }

            bool raised = false;
            var search = new RoadSearch(m_Vertices.Count);
            var landing = new HashSet<int>();
            var near = new List<int>();
            foreach (StructureEdge edge in m_Structures)
            {
                Vertex a = m_Vertices[edge.A], b = m_Vertices[edge.B];
                if (edge.Heights != null || double.IsNaN(a.Height) || double.IsNaN(b.Height)) continue;
                landing.Clear();
                foreach (int end in new[] { edge.A, edge.B })
                {
                    if (!m_Vertices[end].Road) continue;
                    search.Near(m_Vertices, end, rules.RoadWindow * 0.5, near);
                    foreach (int j in near) landing.Add(j);
                }

                double lift = rules.LiftPerLevel(edge.Piece), raise = 0;
                for (int k = 1; k < edge.Where.Count; k++)
                {
                    Vector2 p = edge.Where[k - 1], q = edge.Where[k];
                    if (Vector2.Distance(p, q) > 2 * rules.Spacing + 1) continue;   // two pieces apart, not one line
                    double tp = Math.Max(0, Math.Min(1, edge.Ground[k - 1].T)), tq = Math.Max(0, Math.Min(1, edge.Ground[k].T));
                    long x0 = (long)Math.Floor(Math.Min(p.X, q.X) / cell) - 1, x1 = (long)Math.Floor(Math.Max(p.X, q.X) / cell) + 1;
                    long z0 = (long)Math.Floor(Math.Min(p.Y, q.Y) / cell) - 1, z1 = (long)Math.Floor(Math.Max(p.Y, q.Y) / cell) + 1;
                    for (long x = x0; x <= x1; x++)
                    {
                        for (long z = z0; z <= z1; z++)
                        {
                            if (!cells.TryGetValue((x, z), out List<int> list)) continue;
                            foreach (int i in list)
                            {
                                if (landing.Contains(i)) continue;
                                Vertex v = m_Vertices[i];
                                foreach ((int j, double _) in v.RoadLinks)
                                {
                                    Vertex w = m_Vertices[j];
                                    if (landing.Contains(j) || double.IsNaN(w.Height)) continue;
                                    if (!Cross(p, q, v.X, v.Z, w.X, w.Z, out double s, out double u)) continue;
                                    double t = tp + (tq - tp) * s, line = a.Height + (b.Height - a.Height) * t;
                                    double road = v.Height + (w.Height - v.Height) * u;
                                    raise = Math.Max(raise, road + lift - line);
                                }
                            }
                        }
                    }
                }

                if (raise <= 1e-3) continue;
                SetLeast(edge.A, a.Height + raise);
                SetLeast(edge.B, b.Height + raise);
                raised = true;
            }

            return raised;
        }

        /// <summary>Whether the line p to q crosses the line (x1, z1) to (x2, z2), and where along each (0 to 1).</summary>
        static bool Cross(Vector2 p, Vector2 q, double x1, double z1, double x2, double z2, out double s, out double u)
        {
            s = u = 0;
            double rx = q.X - p.X, rz = q.Y - p.Y, ex = x2 - x1, ez = z2 - z1;
            double denominator = rx * ez - rz * ex;
            if (Math.Abs(denominator) < 1e-9) return false;
            double fx = x1 - p.X, fz = z1 - p.Y;
            s = (fx * ez - fz * ex) / denominator;
            u = (fx * rz - fz * rx) / denominator;
            return s >= 0 && s <= 1 && u >= 0 && u <= 1;
        }

        // ---------------------------------------------------------------- the heights

        /// <summary>
        /// Every vertex's height: half way between the highest and lowest lines of the grade that
        /// keep within the targets (the line closest to them all in the worst place), kept between
        /// what the nodes already built allow, and raised to what the lifted pieces need.
        /// </summary>
        void Solve()
        {
            int n = m_Vertices.Count;
            if (n == 0) return;
            var targets = new double[n];
            var pinned = new double[n];
            var least = new double[n];
            for (int i = 0; i < n; i++)
            {
                Vertex v = m_Vertices[i];
                pinned[i] = v.Pinned;
                targets[i] = !double.IsNaN(v.Pinned) ? v.Pinned : !double.IsNaN(v.Given) ? v.Given : v.Target;
                least[i] = double.IsNaN(v.Pinned) ? v.Least : double.NaN;   // a node already built is not lifted, nor the roads from it for its sake (#1205)
            }

            // What stands well above the lowest line the grade allows under the ground is not ground: a deck over
            // the line, a block of buildings wider than the median sees. Its targets are left out of the fit.
            double[] under = Spread(targets, highest: false);
            // A road's ground is filtered already (#1254): what is left over the line is a slope steeper than its grade.
            for (int i = 0; i < n; i++)
            {
                if (m_Vertices[i].Road || !double.IsNaN(m_Vertices[i].Given)) continue;
                if (double.IsNaN(pinned[i]) && !double.IsNaN(targets[i]) && targets[i] > under[i] + m_Rules.AboveGround) targets[i] = double.NaN;
            }

            double[] upper = Spread(targets, highest: true), lower = Spread(targets, highest: false);
            double[] floor = Spread(pinned, highest: true), ceiling = Spread(pinned, highest: false);
            double[] raised = Spread(least, highest: true);
            double[] steep = SteepRoads(targets, lower);   // #1207, ImportHeightPlan.Whole.cs
            double[] above = SpreadBend(up: true), below = SpreadBend(up: false);   // #1207, ImportHeightPlan.Whole.cs
            double[] decks = UnderDecks();   // #1238, ImportHeightPlan.Clearances.cs
            for (int i = 0; i < n; i++)
            {
                Vertex v = m_Vertices[i];
                if (!double.IsNaN(v.Pinned))
                {
                    v.Height = v.Pinned;
                    continue;
                }

                double h = double.IsNaN(upper[i]) ? double.NaN : (upper[i] + lower[i]) * 0.5;
                if (v.Road && !double.IsNaN(targets[i]))
                {
                    // A road on the ground (#1254) keeps to its ground and under it: the highest line of its grade under every
                    // ground near (a bump the filter left is cut through), but no more than MostCut under its own ground,
                    // where the ground is steeper than its grade for longer than that allows (the editor takes a road on the ground up any slope).
                    // Where its ground is not read (under a viaduct along it) it stands on the line between, as a join in mid-viaduct.
                    // Over the steepest ground it still climbs no more than SteepShare times its grade (#1207, SteepRoads).
                    h = steep[i];
                }

                if (!double.IsNaN(v.Given)) h = v.Given + Bend(above, below, i);   // #1207
                else if (!double.IsNaN(floor[i]))
                {
                    h = floor[i] <= ceiling[i]
                        ? (double.IsNaN(h) ? (floor[i] + ceiling[i]) * 0.5 : Math.Max(floor[i], Math.Min(ceiling[i], h)))
                        : (floor[i] + ceiling[i]) * 0.5;
                }

                if (decks != null && !double.IsNaN(decks[i]))
                {
                    // Under a deck already built (#1238), as far down as the nodes already built let its grade go.
                    h = double.IsNaN(h) ? decks[i] : Math.Min(h, decks[i]);
                    if (!double.IsNaN(floor[i])) h = Math.Max(h, Math.Min(floor[i], double.IsNaN(ceiling[i]) ? floor[i] : ceiling[i]));
                }

                if (!double.IsNaN(raised[i])) h = double.IsNaN(h) ? raised[i] : Math.Max(h, raised[i]);
                v.Height = h;
            }

            EvenToPins(pinned, least, ceiling);   // ImportHeightPlan.Sides.cs
        }

        /// <summary>
        /// From each vertex with a value, the line falling (<paramref name="highest"/>) or rising away from it at the
        /// grade, and at each vertex the highest (or lowest) of those lines: a Dijkstra over the grade costs. NaN where none reaches.
        /// </summary>
        double[] Spread(double[] values, bool highest, double share = 1)
        {
            int n = m_Vertices.Count;
            var best = new double[n];
            var done = new bool[n];
            var heap = new Heap(highest);
            for (int i = 0; i < n; i++)
            {
                best[i] = values[i];
                if (!double.IsNaN(values[i])) heap.Push(values[i], i);
            }

            while (heap.Count > 0)
            {
                (double value, int i) = heap.Pop();
                if (done[i] || value != best[i]) continue;
                done[i] = true;
                foreach ((int to, double cost) in m_Vertices[i].Links)
                {
                    if (done[to]) continue;
                    double candidate = highest ? value - cost * share : value + cost * share;
                    if (double.IsNaN(best[to]) || (highest ? candidate > best[to] : candidate < best[to]))
                    {
                        best[to] = candidate;
                        heap.Push(candidate, to);
                    }
                }
            }

            return best;
        }

        /// <summary>A binary heap of (value, vertex), the highest (or lowest) value first, ties by vertex: the same order on every machine.</summary>
        sealed class Heap
        {
            readonly List<(double Value, int Index)> m_Items = new List<(double, int)>();
            readonly bool m_Highest;

            public Heap(bool highest) => m_Highest = highest;

            public int Count => m_Items.Count;

            bool Before((double Value, int Index) a, (double Value, int Index) b)
            {
                if (a.Value != b.Value) return m_Highest ? a.Value > b.Value : a.Value < b.Value;
                return a.Index < b.Index;
            }

            public void Push(double value, int index)
            {
                m_Items.Add((value, index));
                int i = m_Items.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (!Before(m_Items[i], m_Items[parent])) break;
                    (m_Items[i], m_Items[parent]) = (m_Items[parent], m_Items[i]);
                    i = parent;
                }
            }

            public (double Value, int Index) Pop()
            {
                (double Value, int Index) top = m_Items[0];
                int last = m_Items.Count - 1;
                m_Items[0] = m_Items[last];
                m_Items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1, r = l + 1, first = i;
                    if (l < m_Items.Count && Before(m_Items[l], m_Items[first])) first = l;
                    if (r < m_Items.Count && Before(m_Items[r], m_Items[first])) first = r;
                    if (first == i) break;
                    (m_Items[i], m_Items[first]) = (m_Items[first], m_Items[i]);
                    i = first;
                }

                return top;
            }
        }

        /// <summary>The ends of railway pieces on the ground whose planned height is not the ground's, once each, in the pieces' order.</summary>
        void MakePads(IReadOnlyList<OsmStreetPiece> pieces, Rules rules)
        {
            var seen = new HashSet<(long, long)>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (!Planned(p) || Structure(p)) continue;
                List<Vector2> line = Line(p);
                bool road = p.Profile.Rail == null;
                AddPad(line[0], line[1], rules, seen, road);
                AddPad(line[line.Count - 1], line[line.Count - 2], rules, seen, road);
            }

            CutAtStructureEnds(rules, seen);   // #1207, ImportHeightPlan.Whole.cs
        }

        void AddPad(Vector2 end, Vector2 inward, Rules rules, HashSet<(long, long)> seen, bool road)
        {
            (long, long) key = Key(end.X, end.Y);
            if (!seen.Add(key) || !m_ByPlace.TryGetValue(key, out int i)) return;
            Vertex v = m_Vertices[i];
            if (!double.IsNaN(v.Pinned) || double.IsNaN(v.Height) || v.Wet) return;   // no mound in the water (#1238)
            double off = Math.Abs(v.Height - rules.Ground(end.X, end.Y));
            if (off <= (road ? rules.RoadPadTolerance : rules.PadTolerance) || off > (road ? rules.RoadMostPad : rules.MostPad)) return;
            Vector2 d = inward - end;
            float l = d.Length();
            d = l > 1e-6f ? d / l : Vector2.UnitX;
            // Where a bridge, lifted street or tunnel goes on from the end, the pad stops at it (#1254): no mound under its deck.
            m_Pads.Add(new Pad(end.X, end.Y, v.Height, d.X, d.Y, road, abutment: m_OffGroundEnds.Contains(key)));
        }

        /// <summary>Each motorway's or trunk road's piece on the ground, its planned line (#1254); none for a piece with a point not planned.</summary>
        void MakeBeds()
        {
            foreach ((OsmStreetPiece piece, List<int> line) in m_RoadPieces)
            {
                var bed = new Bed { Piece = piece, X = new double[line.Count], Z = new double[line.Count], Height = new double[line.Count] };
                bool planned = line.Count >= 2;
                for (int k = 0; k < line.Count && planned; k++)
                {
                    Vertex v = m_Vertices[line[k]];
                    bed.X[k] = v.X;
                    bed.Z[k] = v.Z;
                    bed.Height[k] = v.Height;
                    planned = !double.IsNaN(v.Height);
                }

                if (!planned) continue;
                bed.StructureAtStart = m_OffGroundEnds.Contains(Key(bed.X[0], bed.Z[0]));
                bed.StructureAtEnd = m_OffGroundEnds.Contains(Key(bed.X[line.Count - 1], bed.Z[line.Count - 1]));
                m_Beds.Add(bed);
            }
        }

        /// <summary>
        /// A bed without the places where its road passes over a sunk street in an open cutting (<see cref="ImportPasses.OverOpenCut"/>):
        /// a deck carries the road there, and its ground is the cutting's. Graded and kept as the road's bed it filled the
        /// cutting up, with the street under it buried. Itself where there is none; a structure goes on from each end at a cutting.
        /// </summary>
        public static List<Bed> WithoutCuts(Bed bed)
        {
            var beds = new List<Bed>();
            List<(double From, double To)> cuts = null;
            double[] along = null;
            foreach (OsmStreetPass pass in bed.Piece?.Passes ?? Array.Empty<OsmStreetPass>())
            {
                if (!ImportPasses.OverOpenCut(pass)) continue;
                if (along == null)
                {
                    along = new double[bed.Count];
                    for (int k = 1; k < along.Length; k++) along[k] = along[k - 1] + Math.Sqrt(Square(bed.X[k] - bed.X[k - 1]) + Square(bed.Z[k] - bed.Z[k - 1]));
                }

                double at = 0, best = double.MaxValue;
                for (int k = 1; k < along.Length; k++)
                {
                    double dx = bed.X[k] - bed.X[k - 1], dz = bed.Z[k] - bed.Z[k - 1], l = dx * dx + dz * dz;
                    double t = l < 1e-9 ? 0 : Math.Min(1, Math.Max(0, ((pass.At.X - bed.X[k - 1]) * dx + (pass.At.Y - bed.Z[k - 1]) * dz) / l));
                    double off = Square(bed.X[k - 1] + dx * t - pass.At.X) + Square(bed.Z[k - 1] + dz * t - pass.At.Y);
                    if (off >= best) continue;
                    best = off;
                    at = along[k - 1] + (along[k] - along[k - 1]) * t;
                }

                double reach = ImportPasses.CutReach(pass.Along, pass.Other, pass.OtherHalfWidth);
                (cuts ??= new List<(double, double)>()).Add((at - reach, at + reach));
            }

            if (cuts == null)
            {
                beds.Add(bed);
                return beds;
            }

            cuts.Sort();
            double done = 0, length = along[along.Length - 1];
            foreach ((double from, double to) in cuts)
            {
                Keep(done, from, true);
                done = Math.Max(done, to);
            }

            Keep(done, length, false);
            return beds;

            void Keep(double from, double to, bool cutAfter)
            {
                if (to - from < LeastBed) return;
                var points = new List<double> { from };
                foreach (double a in along)
                {
                    if (a > from + 0.5 && a < to - 0.5) points.Add(a);
                }

                points.Add(to);
                var part = new Bed
                {
                    Piece = bed.Piece, X = new double[points.Count], Z = new double[points.Count], Height = new double[points.Count],
                    StructureAtStart = from > 0 || bed.StructureAtStart, StructureAtEnd = cutAfter || bed.StructureAtEnd,
                };
                int k = 1;
                for (int i = 0; i < points.Count; i++)
                {
                    while (k < along.Length - 1 && along[k] < points[i]) k++;
                    double run = along[k] - along[k - 1], t = run < 1e-9 ? 0 : (points[i] - along[k - 1]) / run;
                    part.X[i] = bed.X[k - 1] + (bed.X[k] - bed.X[k - 1]) * t;
                    part.Z[i] = bed.Z[k - 1] + (bed.Z[k] - bed.Z[k - 1]) * t;
                    part.Height[i] = bed.Height[k - 1] + (bed.Height[k] - bed.Height[k - 1]) * t;
                }

                beds.Add(part);
            }
        }

        /// <summary>The shortest stretch of bed kept beside a cutting, metres.</summary>
        const double LeastBed = 2;

        static double Square(double v) => v * v;

        /// <summary>
        /// The stretches of a bed the ground is graded to before the batch is built (#1254), as first and last point:
        /// where the planned line stands off the ground by more than <see cref="Rules.RoadPadTolerance"/>, with a point either
        /// side so the graded ground meets the ground left as it is. A point off it by more than <see cref="Rules.RoadMostPad"/>
        /// is left as it is, as a pad there would be (the road editor carries the road there as it would without the plan).
        /// Elsewhere the ground is the plan's already.
        /// </summary>
        public static List<(int From, int To)> GradedRuns(Bed bed, Rules rules)
        {
            var runs = new List<(int, int)>();
            int n = bed?.Count ?? 0;
            if (n < 2 || rules?.Ground == null) return runs;
            var off = new double[n];
            // In water it is never graded (#1238): the road goes over it on a bridge, not on a dam.
            for (int k = 0; k < n; k++) off[k] = IsWet(rules, bed.X[k], bed.Z[k]) ? double.PositiveInfinity : Math.Abs(bed.Height[k] - rules.Ground(bed.X[k], bed.Z[k]));
            int start = -1, last = -1;
            for (int k = 0; k <= n; k++)
            {
                bool tooFar = k < n && off[k] > rules.RoadMostPad;
                bool graded = k < n && !tooFar && off[k] > rules.RoadPadTolerance;
                if (graded)
                {
                    // A point either side, unless it is one too far off to grade.
                    if (start < 0) start = k > 0 && off[k - 1] <= rules.RoadMostPad ? k - 1 : k;
                    last = k;
                    continue;
                }

                if (start < 0) continue;
                int to = k < n && !tooFar ? k : last;
                if (to > start) runs.Add((start, to));
                start = -1;
            }

            // Runs that touch or overlap are one.
            for (int i = runs.Count - 1; i > 0; i--)
            {
                if (runs[i].Item1 > runs[i - 1].Item2) continue;
                runs[i - 1] = (runs[i - 1].Item1, Math.Max(runs[i - 1].Item2, runs[i].Item2));
                runs.RemoveAt(i);
            }

            return runs;
        }
    }
}
