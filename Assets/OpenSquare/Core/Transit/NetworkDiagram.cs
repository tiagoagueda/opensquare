using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>A stop as the diagram is given it: where it is, and the hub it belongs to (0 for none).</summary>
    public struct DiagramStop
    {
        public long Key;
        public float X;
        public float Z;
        public int Hub;

        public DiagramStop(long key, float x, float z, int hub = 0)
        {
            Key = key;
            X = x;
            Z = z;
            Hub = hub;
        }
    }

    /// <summary>A line as the diagram is given it: its stops over one round, the last followed by the first again.</summary>
    public sealed class DiagramLine
    {
        public int Id;
        public readonly List<long> Round = new List<long>();

        public DiagramLine(int id, IEnumerable<long> round)
        {
            Id = id;
            if (round != null) Round.AddRange(round);
        }
    }

    /// <summary>A station on the diagram: one stop, the stops on both sides of a street, or a whole hub.</summary>
    public sealed class DiagramStation
    {
        /// <summary>The stops it stands for, lowest key first.</summary>
        public readonly List<long> Keys = new List<long>();

        /// <summary>The hub it is, or 0.</summary>
        public int Hub;

        /// <summary>Where it is on the map: the middle of its stops, metres.</summary>
        public float MapX, MapZ;

        /// <summary>Where it is on the diagram, in cells (east and north).</summary>
        public float X, Y;

        /// <summary>The lines calling there, by id.</summary>
        public readonly List<int> Lines = new List<int>();

        /// <summary>Two lines or more to change between that do not simply share the way through.</summary>
        public bool Interchange;

        /// <summary>The player put it where it is.</summary>
        public bool Pinned;
    }

    /// <summary>A stretch of the diagram between two stations where lines part, end or turn: one or two straight pieces, and the lines along it.</summary>
    public sealed class DiagramChain
    {
        /// <summary>Indices into <see cref="NetworkDiagram.Stations"/>: the two ends and those between, in order.</summary>
        public readonly List<int> Stations = new List<int>();

        /// <summary>Its way in cells: two points, or three with a bend.</summary>
        public readonly List<(float x, float y)> Points = new List<(float x, float y)>();

        /// <summary>The lines along it, from left to right going from the first station to the last.</summary>
        public readonly List<int> Lines = new List<int>();
    }

    /// <summary>
    /// The network as a metro map (issue #675; docs/TRANSIT.md, "Network
    /// diagram"): stations on a square grid, and between them only level,
    /// upright and 45-degree lines, roughly where they are on the map. Stops
    /// facing each other across a street, and the stops of a hub, are one
    /// station. The stations where lines part, end or meet are placed on grid
    /// cells and moved about, a cell at a time for a fixed number of passes,
    /// while that makes the drawing better (fewer bends, crossings and sharp
    /// turns, less of a distortion); the stations between them are spaced
    /// evenly. A station the player dragged stays in its place. Unity-free,
    /// in a fixed order throughout, so the same network and places always give
    /// the same diagram.
    /// </summary>
    public sealed class NetworkDiagram
    {
        /// <summary>Stops this close together are one station, metres.</summary>
        public const float SameStationMetres = 80f;

        /// <summary>A line that runs past a station this near its way is drawn through it, metres.</summary>
        public const float PassingMetres = 120f;

        /// <summary>Most cells across the map: a big network gets bigger cells, not a bigger grid.</summary>
        public const int MaxCells = 160;

        const float MinCellMetres = 50f;
        const int Passes = 14;

        readonly List<DiagramStation> m_Stations = new List<DiagramStation>();
        readonly List<DiagramChain> m_Chains = new List<DiagramChain>();

        public IReadOnlyList<DiagramStation> Stations => m_Stations;
        public IReadOnlyList<DiagramChain> Chains => m_Chains;

        /// <summary>Metres on the map a cell stands for.</summary>
        public float CellMetres { get; private set; } = 1f;

        /// <summary>The corners of the drawing, in cells; all 0 when empty.</summary>
        public float MinX { get; private set; }
        public float MinY { get; private set; }
        public float MaxX { get; private set; }
        public float MaxY { get; private set; }

        NetworkDiagram()
        {
        }

        /// <summary>The diagram of these lines. A stop no line calls at is left out.</summary>
        /// <param name="places">Where the player put stations: by a stop's key, the place on the map (metres) whose cell it stands in. Null for none.</param>
        public static NetworkDiagram Build(IEnumerable<DiagramStop> stops, IEnumerable<DiagramLine> lines, IReadOnlyDictionary<long, (float x, float z)> places = null)
        {
            var d = new NetworkDiagram();
            var layout = new Layout(d);
            layout.Run(stops ?? Array.Empty<DiagramStop>(), lines ?? Array.Empty<DiagramLine>(), places);
            return d;
        }

        /// <summary>The place on the map (metres) that keeps a station at the cell nearest (x, y): what a drag saves.</summary>
        public (float x, float z) PlaceOf(float x, float y) =>
            ((float)Math.Round(x) * CellMetres, (float)Math.Round(y) * CellMetres);

        /// <summary>
        /// A chain's way shifted <paramref name="offset"/> cells to the left (below 0: right), the bend kept sharp:
        /// lines side by side.
        /// </summary>
        public static List<(float x, float y)> Shifted(IReadOnlyList<(float x, float y)> way, float offset)
        {
            var shifted = new List<(float x, float y)>(way.Count);
            for (int i = 0; i < way.Count; i++)
            {
                (float x, float y) before = i > 0 ? Left(way[i - 1], way[i]) : Left(way[i], way[Math.Min(i + 1, way.Count - 1)]);
                (float x, float y) after = i + 1 < way.Count ? Left(way[i], way[i + 1]) : before;
                float mx = before.x + after.x, my = before.y + after.y;
                // The mitre: along the two sides' mean, as far out as keeps both sides at the offset.
                float square = mx * mx + my * my;
                float k = square > 1e-4f ? 2f * offset / square : 0f;
                shifted.Add((way[i].x + mx * k, way[i].y + my * k));
            }

            return shifted;
        }

        static (float x, float y) Left((float x, float y) a, (float x, float y) b)
        {
            float dx = b.x - a.x, dy = b.y - a.y;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            return length > 1e-6f ? (-dy / length, dx / length) : (0f, 0f);
        }

        /// <summary>The widest a bundle of lines gets, cells between its outer two.</summary>
        public const float WidestBundle = 0.8f;

        /// <summary>How far apart <paramref name="lines"/> lines sharing a way are drawn, cells.</summary>
        public static float Gap(int lines, float spacing) => lines > 1 ? Math.Min(spacing, WidestBundle / (lines - 1)) : 0f;

        /// <summary>
        /// Each line's strokes with lines sharing a way <paramref name="spacing"/> cells apart (less where so many share it
        /// that they would spread over the next way, <see cref="Gap"/>): a stroke per chain it runs along, and a short one
        /// wherever two of them do not quite meet at a station.
        /// </summary>
        public Dictionary<int, List<List<(float x, float y)>>> Strokes(float spacing)
        {
            var strokes = new Dictionary<int, List<List<(float x, float y)>>>();
            var ends = new Dictionary<(int line, int station), List<(float x, float y)>>();
            foreach (DiagramChain chain in m_Chains)
            {
                int n = chain.Lines.Count;
                for (int i = 0; i < n; i++)
                {
                    int line = chain.Lines[i];
                    List<(float x, float y)> way = Shifted(chain.Points, ((n - 1) * 0.5f - i) * Gap(n, spacing));
                    if (!strokes.TryGetValue(line, out List<List<(float x, float y)>> own)) strokes[line] = own = new List<List<(float x, float y)>>();
                    own.Add(way);
                    Meet(line, chain.Stations[0], way[0], own);
                    Meet(line, chain.Stations[chain.Stations.Count - 1], way[way.Count - 1], own);
                }
            }

            return strokes;

            void Meet(int line, int station, (float x, float y) end, List<List<(float x, float y)>> own)
            {
                if (!ends.TryGetValue((line, station), out List<(float x, float y)> met))
                {
                    ends[(line, station)] = new List<(float x, float y)> { end };
                    return;
                }

                (float x, float y) first = met[0];
                if (Math.Abs(first.x - end.x) + Math.Abs(first.y - end.y) > 1e-4f) own.Add(new List<(float x, float y)> { first, end });
                met.Add(end);
            }
        }

        // ---------------------------------------------------------------- the layout

        /// <summary>The work of one <see cref="Build"/>.</summary>
        sealed class Layout
        {
            // The eight ways out of a cell, anticlockwise from east.
            static readonly int[] s_Dx = { 1, 1, 0, -1, -1, -1, 0, 1 };
            static readonly int[] s_Dy = { 0, 1, 1, 1, 0, -1, -1, -1 };

            // What a line pays to turn at a station, by eighths of a turn from straight on.
            static readonly float[] s_Turn = { 0f, 2f, 7f, 16f, 40f };

            const float LengthCost = 0.5f, BendCost = 1.6f, ShortCost = 4f, SkewCost = 4f, AwayCost = 0.18f;
            const float CrossCost = 12f, OverlapCost = 40f, ThroughStationCost = 40f, SameWayOutCost = 60f, NarrowCost = 1.5f;

            /// <summary>Cells a station on a chain wants.</summary>
            const float StationRoom = 0.8f;

            sealed class Chain
            {
                public readonly List<int> Stations = new List<int>();
                public SortedSet<int> Lines;
                public bool DiagonalFirst;
                public int A => Stations[0];
                public int B => Stations[Stations.Count - 1];
                public bool Laid;
            }

            readonly NetworkDiagram m_Out;
            readonly List<DiagramStation> m_Stations;
            readonly List<Chain> m_Chains = new List<Chain>();
            float m_Cell;

            // Stations joined, the lower index first: the lines between them.
            readonly SortedDictionary<(int a, int b), SortedSet<int>> m_Edges = new SortedDictionary<(int a, int b), SortedSet<int>>();
            readonly List<SortedSet<int>> m_Next = new List<SortedSet<int>>();

            bool[] m_Anchor;
            int[] m_X, m_Y;
            List<int>[] m_Ends;   // the chains at each anchor

            // What the drawing uses of the grid: the station on a cell, the ways through it, its unit steps, and the diagonals of its squares.
            readonly Dictionary<(int x, int y), int> m_At = new Dictionary<(int x, int y), int>();
            readonly Dictionary<(int x, int y), int> m_Through = new Dictionary<(int x, int y), int>();
            readonly Dictionary<(int x, int y, int way), int> m_Steps = new Dictionary<(int x, int y, int way), int>();

            public Layout(NetworkDiagram result)
            {
                m_Out = result;
                m_Stations = result.m_Stations;
            }

            public void Run(IEnumerable<DiagramStop> stops, IEnumerable<DiagramLine> lines, IReadOnlyDictionary<long, (float x, float z)> places)
            {
                Join(stops, lines);
                if (m_Stations.Count == 0) return;
                DrawThroughStationsPassed();
                m_Cell = CellFor();
                m_Out.CellMetres = m_Cell;
                Anchors(places);
                BuildChains();
                Place(places);
                Improve();
                Finish();
            }

            // ---- stations and edges ----

            void Join(IEnumerable<DiagramStop> stops, IEnumerable<DiagramLine> lines)
            {
                var ordered = new List<DiagramLine>();
                foreach (DiagramLine l in lines) if (l != null) ordered.Add(l);
                ordered.Sort((a, b) => a.Id.CompareTo(b.Id));
                var called = new HashSet<long>();
                foreach (DiagramLine l in ordered) foreach (long key in l.Round) called.Add(key);

                var used = new List<DiagramStop>();
                var seen = new HashSet<long>();
                foreach (DiagramStop s in stops) if (called.Contains(s.Key) && seen.Add(s.Key)) used.Add(s);
                used.Sort((a, b) => a.Key.CompareTo(b.Key));

                // A hub is a station; other stops join the first station seeded within reach, by key.
                var station = new Dictionary<long, int>();
                var hubs = new Dictionary<int, int>();
                var seeds = new Dictionary<(int x, int z), List<int>>();
                var seedAt = new List<(float x, float z)>();
                foreach (DiagramStop s in used)
                {
                    int at = -1;
                    if (s.Hub != 0)
                    {
                        if (!hubs.TryGetValue(s.Hub, out at)) hubs[s.Hub] = at = NewStation(s, seedAt);
                    }
                    else
                    {
                        int cx = Square(s.X), cz = Square(s.Z);
                        float best = SameStationMetres * SameStationMetres;
                        for (int x = cx - 1; x <= cx + 1; x++)
                        {
                            for (int z = cz - 1; z <= cz + 1; z++)
                            {
                                if (!seeds.TryGetValue((x, z), out List<int> near)) continue;
                                foreach (int i in near)
                                {
                                    float dx = seedAt[i].x - s.X, dz = seedAt[i].z - s.Z, d = dx * dx + dz * dz;
                                    if (d < best || d == best && at >= 0 && i < at)
                                    {
                                        best = d;
                                        at = i;
                                    }
                                }
                            }
                        }

                        if (at < 0)
                        {
                            at = NewStation(s, seedAt);
                            if (!seeds.TryGetValue((cx, cz), out List<int> list)) seeds[(cx, cz)] = list = new List<int>();
                            list.Add(at);
                        }
                    }

                    DiagramStation joined = m_Stations[at];
                    joined.Keys.Add(s.Key);
                    joined.MapX += s.X;
                    joined.MapZ += s.Z;
                    station[s.Key] = at;
                }

                foreach (DiagramStation s in m_Stations)
                {
                    s.MapX /= s.Keys.Count;
                    s.MapZ /= s.Keys.Count;
                }

                foreach (DiagramLine l in ordered)
                {
                    var round = new List<int>();
                    foreach (long key in l.Round)
                    {
                        if (station.TryGetValue(key, out int at) && (round.Count == 0 || round[round.Count - 1] != at)) round.Add(at);
                    }

                    foreach (int at in round)
                    {
                        List<int> calling = m_Stations[at].Lines;
                        if (calling.Count == 0 || calling[calling.Count - 1] != l.Id) calling.Add(l.Id);
                    }

                    for (int i = 0; i < round.Count; i++) Link(round[i], round[(i + 1) % round.Count], l.Id);
                }
            }

            static int Square(float metres) => (int)Math.Floor(metres / SameStationMetres);

            int NewStation(in DiagramStop s, List<(float x, float z)> seedAt)
            {
                m_Stations.Add(new DiagramStation { Hub = s.Hub });
                m_Next.Add(new SortedSet<int>());
                seedAt.Add((s.X, s.Z));
                return m_Stations.Count - 1;
            }

            static (int a, int b) Pair(int a, int b) => a < b ? (a, b) : (b, a);

            void Link(int a, int b, int line)
            {
                if (a == b) return;
                if (!m_Edges.TryGetValue(Pair(a, b), out SortedSet<int> on)) m_Edges[Pair(a, b)] = on = new SortedSet<int>();
                on.Add(line);
                m_Next[a].Add(b);
                m_Next[b].Add(a);
            }

            /// <summary>An express runs through the stations it passes, not beside them: its edge goes over the ones between.</summary>
            void DrawThroughStationsPassed()
            {
                for (int pass = 0; pass < 64; pass++)
                {
                    bool any = false;
                    foreach ((int a, int b) edge in new List<(int a, int b)>(m_Edges.Keys))
                    {
                        int between = -1;
                        float best = PassingMetres;
                        foreach (int c in m_Next[edge.a])
                        {
                            if (c == edge.b || !m_Next[edge.b].Contains(c)) continue;
                            float away = AwayFrom(edge.a, edge.b, c);
                            if (away < best)
                            {
                                best = away;
                                between = c;
                            }
                        }

                        // Or the next stop along: a neighbour of one end lying on the way (the other end is linked to it then).
                        if (between < 0)
                        {
                            foreach (int end in new[] { edge.a, edge.b })
                            {
                                int far = end == edge.a ? edge.b : edge.a;
                                foreach (int c in m_Next[end])
                                {
                                    if (c == far || !Reaches(c, far, edge)) continue;
                                    float away = AwayFrom(edge.a, edge.b, c);
                                    if (away < best)
                                    {
                                        best = away;
                                        between = c;
                                    }
                                }

                                if (between >= 0) break;
                            }
                        }

                        if (between < 0) continue;
                        any = true;
                        SortedSet<int> lines = m_Edges[edge];
                        m_Edges.Remove(edge);
                        m_Next[edge.a].Remove(edge.b);
                        m_Next[edge.b].Remove(edge.a);
                        foreach (int line in lines)
                        {
                            Link(edge.a, between, line);
                            Link(between, edge.b, line);
                        }
                    }

                    if (!any) break;
                }
            }

            /// <summary>Whether stations lying along an edge lead from one place to its far end, so the express follows the stopping line.</summary>
            bool Reaches(int from, int far, (int a, int b) edge)
            {
                int at = from, before = -1;
                for (int steps = 0; steps < 64; steps++)
                {
                    int next = -1;
                    float best = PassingMetres;
                    foreach (int c in m_Next[at])
                    {
                        if (c == far) return true;
                        if (c == before || c == edge.a || c == edge.b) continue;
                        if (Along(edge.a, edge.b, c) <= Along(edge.a, edge.b, at) == (far == edge.b)) continue;
                        float away = AwayFrom(edge.a, edge.b, c);
                        if (away < best)
                        {
                            best = away;
                            next = c;
                        }
                    }

                    if (next < 0) return false;
                    before = at;
                    at = next;
                }

                return false;
            }

            float Along(int a, int b, int c)
            {
                DiagramStation p = m_Stations[a], q = m_Stations[b], s = m_Stations[c];
                float dx = q.MapX - p.MapX, dz = q.MapZ - p.MapZ, square = dx * dx + dz * dz;
                return square <= 0f ? 0f : ((s.MapX - p.MapX) * dx + (s.MapZ - p.MapZ) * dz) / square;
            }

            /// <summary>Metres from station c to the straight way from a to b; infinite when it is not between them.</summary>
            float AwayFrom(int a, int b, int c)
            {
                float t = Along(a, b, c);
                if (t <= 0.02f || t >= 0.98f) return float.PositiveInfinity;
                DiagramStation p = m_Stations[a], q = m_Stations[b], s = m_Stations[c];
                float x = p.MapX + (q.MapX - p.MapX) * t - s.MapX, z = p.MapZ + (q.MapZ - p.MapZ) * t - s.MapZ;
                return (float)Math.Sqrt(x * x + z * z);
            }

            float Metres(int a, int b)
            {
                float dx = m_Stations[a].MapX - m_Stations[b].MapX, dz = m_Stations[a].MapZ - m_Stations[b].MapZ;
                return (float)Math.Sqrt(dx * dx + dz * dz);
            }

            /// <summary>A cell is the usual distance between stations, unless the network would not fit the grid.</summary>
            float CellFor()
            {
                var lengths = new List<float>(m_Edges.Count);
                foreach ((int a, int b) e in m_Edges.Keys) lengths.Add(Metres(e.a, e.b));
                lengths.Sort();
                float usual = lengths.Count > 0 ? lengths[lengths.Count / 2] : MinCellMetres;
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (DiagramStation s in m_Stations)
                {
                    minX = Math.Min(minX, s.MapX);
                    maxX = Math.Max(maxX, s.MapX);
                    minZ = Math.Min(minZ, s.MapZ);
                    maxZ = Math.Max(maxZ, s.MapZ);
                }

                return Math.Max(Math.Max(MinCellMetres, usual), Math.Max(maxX - minX, maxZ - minZ) / MaxCells);
            }

            // ---- chains ----

            void Anchors(IReadOnlyDictionary<long, (float x, float z)> places)
            {
                int n = m_Stations.Count;
                m_Anchor = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    DiagramStation s = m_Stations[i];
                    if (places != null)
                    {
                        foreach (long key in s.Keys) s.Pinned |= places.ContainsKey(key);
                    }

                    bool plain = m_Next[i].Count == 2;
                    if (plain)
                    {
                        SortedSet<int> first = null;
                        foreach (int next in m_Next[i])
                        {
                            SortedSet<int> on = m_Edges[Pair(i, next)];
                            if (first == null) first = on;
                            else plain = first.SetEquals(on);
                        }
                    }

                    s.Interchange = s.Lines.Count > 1 && (!plain && m_Next[i].Count != 1 || s.Hub != 0);
                    m_Anchor[i] = !plain || s.Pinned;
                }

                // A ring no line leaves: one of its stations starts it.
                var reached = new bool[n];
                for (int i = 0; i < n; i++) if (m_Anchor[i]) Reach(i, reached);
                for (int i = 0; i < n; i++)
                {
                    if (reached[i]) continue;
                    m_Anchor[i] = true;
                    Reach(i, reached);
                }
            }

            void Reach(int from, bool[] reached)
            {
                var open = new Stack<int>();
                open.Push(from);
                while (open.Count > 0)
                {
                    int at = open.Pop();
                    if (reached[at]) continue;
                    reached[at] = true;
                    foreach (int next in m_Next[at]) open.Push(next);
                }
            }

            List<List<int>> Runs()
            {
                var runs = new List<List<int>>();
                var done = new HashSet<(int a, int b)>();
                for (int i = 0; i < m_Stations.Count; i++)
                {
                    if (!m_Anchor[i]) continue;
                    foreach (int first in m_Next[i])
                    {
                        if (!done.Add(Pair(i, first))) continue;
                        var run = new List<int> { i, first };
                        while (!m_Anchor[run[run.Count - 1]])
                        {
                            int at = run[run.Count - 1], before = run[run.Count - 2], next = -1;
                            foreach (int c in m_Next[at]) if (c != before) next = c;
                            done.Add(Pair(at, next));
                            run.Add(next);
                        }

                        runs.Add(run);
                    }
                }

                return runs;
            }

            void BuildChains()
            {
                // Stations are made ends until every run may be drawn with one bend: no run back to where it starts,
                // no two runs between the same ends, none that strays far from the straight way.
                List<List<int>> runs = Runs();
                for (int pass = 0; pass < 16; pass++)
                {
                    bool any = false;
                    var between = new HashSet<(int a, int b)>();
                    foreach (List<int> run in runs) if (run.Count == 2) between.Add(Pair(run[0], run[1]));
                    foreach (List<int> run in runs)
                    {
                        if (run.Count == 2) continue;
                        int last = run.Count - 1;
                        int split = -1;
                        if (run[0] == run[last]) split = Furthest(run, out _);
                        else if (!between.Add(Pair(run[0], run[last]))) split = run.Count / 2;
                        else
                        {
                            int far = Furthest(run, out float away);
                            if (away > Math.Max(1.6f * m_Cell, 0.22f * Metres(run[0], run[last]))) split = far;
                        }

                        if (split <= 0 || split >= last) continue;
                        m_Anchor[run[split]] = true;
                        any = true;
                    }

                    if (!any) break;
                    runs = Runs();
                }

                m_Ends = new List<int>[m_Stations.Count];
                for (int i = 0; i < m_Ends.Length; i++) m_Ends[i] = new List<int>();
                foreach (List<int> run in runs)
                {
                    var chain = new Chain { Lines = m_Edges[Pair(run[0], run[1])] };
                    chain.Stations.AddRange(run);
                    m_Ends[chain.A].Add(m_Chains.Count);
                    if (chain.B != chain.A) m_Ends[chain.B].Add(m_Chains.Count);
                    m_Chains.Add(chain);
                }
            }

            /// <summary>The station of a run furthest from the straight way between its ends (from its start, when it comes back there).</summary>
            int Furthest(List<int> run, out float away)
            {
                DiagramStation a = m_Stations[run[0]], b = m_Stations[run[run.Count - 1]];
                float dx = b.MapX - a.MapX, dz = b.MapZ - a.MapZ, square = dx * dx + dz * dz;
                int far = 1;
                away = -1f;
                for (int i = 1; i + 1 < run.Count; i++)
                {
                    DiagramStation s = m_Stations[run[i]];
                    float t = square <= 0f ? 0f : Math.Max(0f, Math.Min(1f, ((s.MapX - a.MapX) * dx + (s.MapZ - a.MapZ) * dz) / square));
                    float x = a.MapX + dx * t - s.MapX, z = a.MapZ + dz * t - s.MapZ;
                    float d = (float)Math.Sqrt(x * x + z * z);
                    if (d > away)
                    {
                        away = d;
                        far = i;
                    }
                }

                return far;
            }

            // ---- places on the grid ----

            void Place(IReadOnlyDictionary<long, (float x, float z)> places)
            {
                int n = m_Stations.Count;
                m_X = new int[n];
                m_Y = new int[n];
                var order = new List<int>();
                for (int i = 0; i < n; i++) if (m_Anchor[i]) order.Add(i);
                order.Sort((a, b) =>
                {
                    if (m_Stations[a].Pinned != m_Stations[b].Pinned) return m_Stations[a].Pinned ? -1 : 1;
                    int c = m_Next[b].Count.CompareTo(m_Next[a].Count);
                    return c != 0 ? c : a.CompareTo(b);
                });
                foreach (int i in order)
                {
                    DiagramStation s = m_Stations[i];
                    float x = s.MapX / m_Cell, y = s.MapZ / m_Cell;
                    if (s.Pinned)
                    {
                        foreach (long key in s.Keys)
                        {
                            if (!places.TryGetValue(key, out (float x, float z) place)) continue;
                            x = place.x / m_Cell;
                            y = place.z / m_Cell;
                            break;
                        }
                    }

                    (m_X[i], m_Y[i]) = FreeCell(x, y);
                    m_At[(m_X[i], m_Y[i])] = i;
                }

                for (int c = 0; c < m_Chains.Count; c++) Lay(c);
            }

            /// <summary>The free cell nearest a place; of two as near, the one found first going round.</summary>
            (int x, int y) FreeCell(float x, float y)
            {
                int cx = (int)Math.Round(x), cy = (int)Math.Round(y);
                if (!m_At.ContainsKey((cx, cy))) return (cx, cy);
                for (int ring = 1; ; ring++)
                {
                    float best = float.PositiveInfinity;
                    (int x, int y) found = (cx, cy);
                    for (int dy = -ring; dy <= ring; dy++)
                    {
                        for (int dx = -ring; dx <= ring; dx++)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring || m_At.ContainsKey((cx + dx, cy + dy))) continue;
                            float ax = cx + dx - x, ay = cy + dy - y, d = ax * ax + ay * ay;
                            if (d < best)
                            {
                                best = d;
                                found = (cx + dx, cy + dy);
                            }
                        }
                    }

                    if (!float.IsPositiveInfinity(best)) return found;
                }
            }

            // ---- what the drawing costs ----

            /// <summary>The unit steps of a chain's way: a diagonal part and a straight part, in the order it has them.</summary>
            void WayOf(Chain c, out int firstWay, out int firstSteps, out int secondWay, out int secondSteps)
            {
                int dx = m_X[c.B] - m_X[c.A], dy = m_Y[c.B] - m_Y[c.A];
                int ax = Math.Abs(dx), ay = Math.Abs(dy), diagonal = Math.Min(ax, ay), straight = Math.Max(ax, ay) - diagonal;
                int diagonalWay = WayTo(Math.Sign(dx), Math.Sign(dy));
                int straightWay = ax >= ay ? WayTo(Math.Sign(dx), 0) : WayTo(0, Math.Sign(dy));
                bool first = c.DiagonalFirst && diagonal > 0 || straight == 0;
                firstWay = first ? diagonalWay : straightWay;
                firstSteps = first ? diagonal : straight;
                secondWay = first ? straightWay : diagonalWay;
                secondSteps = first ? straight : diagonal;
            }

            static int WayTo(int dx, int dy)
            {
                for (int i = 0; i < 8; i++) if (s_Dx[i] == dx && s_Dy[i] == dy) return i;
                return 0;
            }

            /// <summary>The way a chain leaves the anchor at one of its ends.</summary>
            int WayOut(Chain c, int anchor)
            {
                WayOf(c, out int firstWay, out int firstSteps, out int secondWay, out int secondSteps);
                if (anchor == c.A) return firstSteps > 0 ? firstWay : secondWay;
                return ((secondSteps > 0 ? secondWay : firstWay) + 4) % 8;
            }

            void Lay(int chain) => Use(chain, 1);

            void Lift(int chain) => Use(chain, -1);

            void Use(int index, int by)
            {
                Chain c = m_Chains[index];
                if (c.Laid == by > 0) return;
                c.Laid = by > 0;
                WayOf(c, out int way1, out int steps1, out int way2, out int steps2);
                int x = m_X[c.A], y = m_Y[c.A], total = steps1 + steps2;
                for (int i = 0; i < total; i++)
                {
                    int way = i < steps1 ? way1 : way2;
                    Count(m_Steps, StepKey(x, y, way), by);
                    x += s_Dx[way];
                    y += s_Dy[way];
                    if (i + 1 < total) Count(m_Through, (x, y), by);
                }
            }

            static void Count<TKey>(Dictionary<TKey, int> uses, TKey key, int by)
            {
                uses.TryGetValue(key, out int n);
                if (n + by == 0) uses.Remove(key);
                else uses[key] = n + by;
            }

            /// <summary>A unit step whichever way it is walked: from its western (or southern) end.</summary>
            static (int x, int y, int way) StepKey(int x, int y, int way) =>
                way >= 4 ? (x + s_Dx[way], y + s_Dy[way], way - 4) : (x, y, way);

            /// <summary>What a chain, lifted, would cost where it now goes.</summary>
            float ChainCost(Chain c)
            {
                WayOf(c, out int way1, out int steps1, out int way2, out int steps2);
                int x = m_X[c.A], y = m_Y[c.A], total = steps1 + steps2;
                float length = 0f, cost = 0f;
                for (int i = 0; i < total; i++)
                {
                    int way = i < steps1 ? way1 : way2;
                    bool diagonal = (way & 1) == 1;
                    length += diagonal ? 1.41421356f : 1f;
                    (int x, int y, int way) step = StepKey(x, y, way);
                    if (m_Steps.TryGetValue(step, out int same)) cost += OverlapCost * same;
                    if (diagonal)
                    {
                        // The other diagonal of the same square: way 1 runs from (x, y), way 3 from (x + 1, y).
                        (int x, int y, int way) other = step.way == 1 ? (step.x + 1, step.y, 3) : (step.x - 1, step.y, 1);
                        if (m_Steps.TryGetValue(other, out int crossed)) cost += CrossCost * crossed;
                    }

                    x += s_Dx[way];
                    y += s_Dy[way];
                    if (i + 1 >= total) continue;
                    if (m_At.ContainsKey((x, y))) cost += ThroughStationCost;
                    if (m_Through.TryGetValue((x, y), out int through)) cost += CrossCost * through;
                }

                cost += LengthCost * length;
                if (steps1 > 0 && steps2 > 0) cost += BendCost;
                float missing = StationRoom * (c.Stations.Count - 1) - length;
                if (missing > 0f) cost += ShortCost * missing * missing;

                // How far it points away from where it goes on the map.
                DiagramStation a = m_Stations[c.A], b = m_Stations[c.B];
                float mx = b.MapX - a.MapX, my = b.MapZ - a.MapZ, gx = m_X[c.B] - m_X[c.A], gy = m_Y[c.B] - m_Y[c.A];
                float both = (float)Math.Sqrt((mx * mx + my * my) * (gx * gx + gy * gy));
                if (both > 0f) cost += SkewCost * (1f - (mx * gx + my * gy) / both) * 2f;
                return cost;
            }

            /// <summary>What an anchor costs where it stands: how its chains leave it, and how far it is from its place on the map.</summary>
            float AnchorCost(int anchor)
            {
                DiagramStation s = m_Stations[anchor];
                float ax = m_X[anchor] - s.MapX / m_Cell, ay = m_Y[anchor] - s.MapZ / m_Cell;
                float cost = s.Pinned ? 0f : AwayCost * (ax * ax + ay * ay);
                if (m_Through.TryGetValue((m_X[anchor], m_Y[anchor]), out int through)) cost += ThroughStationCost * through;
                List<int> ends = m_Ends[anchor];
                for (int i = 0; i < ends.Count; i++)
                {
                    int wayI = WayOut(m_Chains[ends[i]], anchor);
                    for (int j = i + 1; j < ends.Count; j++)
                    {
                        int apart = Math.Abs(wayI - WayOut(m_Chains[ends[j]], anchor));
                        apart = Math.Min(apart, 8 - apart);
                        if (apart == 0) cost += SameWayOutCost;
                        else if (apart == 1) cost += NarrowCost;
                        int shared = Shared(m_Chains[ends[i]].Lines, m_Chains[ends[j]].Lines);
                        if (shared > 0) cost += s_Turn[4 - apart] * (1f + 0.25f * (shared - 1));
                    }
                }

                return cost;
            }

            static int Shared(SortedSet<int> a, SortedSet<int> b)
            {
                int n = 0;
                foreach (int line in a) if (b.Contains(line)) n++;
                return n;
            }

            /// <summary>The cost of an anchor, its chains and the anchors at their other ends; the chains are lifted, and laid again as they are costed.</summary>
            float CostRound(int anchor)
            {
                float cost = 0f;
                foreach (int c in m_Ends[anchor])
                {
                    cost += ChainCost(m_Chains[c]);
                    Lay(c);
                }

                cost += AnchorCost(anchor);
                foreach (int c in m_Ends[anchor])
                {
                    Chain chain = m_Chains[c];
                    cost += AnchorCost(chain.A == anchor ? chain.B : chain.A);
                }

                return cost;
            }

            void LiftRound(int anchor)
            {
                foreach (int c in m_Ends[anchor]) Lift(c);
            }

            void Improve()
            {
                for (int pass = 0; pass < Passes; pass++)
                {
                    bool any = false;
                    for (int c = 0; c < m_Chains.Count; c++) any |= TurnChain(c);
                    for (int i = 0; i < m_Stations.Count; i++)
                    {
                        if (m_Anchor[i] && !m_Stations[i].Pinned) any |= MoveAnchor(i);
                    }

                    if (!any) break;
                }

                for (int c = 0; c < m_Chains.Count; c++) TurnChain(c);
            }

            /// <summary>Puts a chain's bend at its other end when that is better.</summary>
            bool TurnChain(int index)
            {
                Chain c = m_Chains[index];
                WayOf(c, out _, out int steps1, out _, out int steps2);
                if (steps1 == 0 || steps2 == 0) return false;
                Lift(index);
                float now = ChainCost(c) + AnchorCost(c.A) + AnchorCost(c.B);
                c.DiagonalFirst = !c.DiagonalFirst;
                float turned = ChainCost(c) + AnchorCost(c.A) + AnchorCost(c.B);
                bool better = turned < now - 1e-3f;
                if (!better) c.DiagonalFirst = !c.DiagonalFirst;
                Lay(index);
                return better;
            }

            /// <summary>Moves an anchor to the free cell beside it that makes the drawing best, if any makes it better.</summary>
            bool MoveAnchor(int anchor)
            {
                int x = m_X[anchor], y = m_Y[anchor];
                LiftRound(anchor);
                float best = CostRound(anchor);
                int to = -1;
                for (int way = 0; way < 8; way++)
                {
                    int tx = x + s_Dx[way], ty = y + s_Dy[way];
                    if (m_At.ContainsKey((tx, ty))) continue;
                    MoveTo(anchor, tx, ty);
                    float cost = CostRound(anchor);
                    if (cost < best - 1e-3f)
                    {
                        best = cost;
                        to = way;
                    }
                }

                if (to >= 0) MoveTo(anchor, x + s_Dx[to], y + s_Dy[to]);
                else MoveTo(anchor, x, y);
                foreach (int c in m_Ends[anchor]) Lay(c);
                return to >= 0;
            }

            void MoveTo(int anchor, int x, int y)
            {
                LiftRound(anchor);
                m_At.Remove((m_X[anchor], m_Y[anchor]));
                m_X[anchor] = x;
                m_Y[anchor] = y;
                m_At[(x, y)] = anchor;
            }

            // ---- the result ----

            void Finish()
            {
                for (int i = 0; i < m_Stations.Count; i++)
                {
                    m_Stations[i].X = m_X[i];
                    m_Stations[i].Y = m_Y[i];
                }

                for (int index = 0; index < m_Chains.Count; index++)
                {
                    Chain c = m_Chains[index];
                    var chain = new DiagramChain();
                    chain.Stations.AddRange(c.Stations);
                    WayOf(c, out int way1, out int steps1, out _, out int steps2);
                    chain.Points.Add((m_X[c.A], m_Y[c.A]));
                    if (steps1 > 0 && steps2 > 0) chain.Points.Add((m_X[c.A] + s_Dx[way1] * steps1, m_Y[c.A] + s_Dy[way1] * steps1));
                    chain.Points.Add((m_X[c.B], m_Y[c.B]));
                    Space(chain);
                    chain.Lines.AddRange(OrderOf(index));
                    m_Out.m_Chains.Add(chain);
                }

                bool first = true;
                foreach (DiagramChain chain in m_Out.m_Chains) foreach ((float x, float y) p in chain.Points) Cover(p.x, p.y, ref first);
                foreach (DiagramStation s in m_Stations) Cover(s.X, s.Y, ref first);
            }

            void Cover(float x, float y, ref bool first)
            {
                m_Out.MinX = first ? x : Math.Min(m_Out.MinX, x);
                m_Out.MaxX = first ? x : Math.Max(m_Out.MaxX, x);
                m_Out.MinY = first ? y : Math.Min(m_Out.MinY, y);
                m_Out.MaxY = first ? y : Math.Max(m_Out.MaxY, y);
                first = false;
            }

            /// <summary>The stations between a chain's ends, as far from each other along its way.</summary>
            void Space(DiagramChain chain)
            {
                float whole = 0f;
                for (int i = 1; i < chain.Points.Count; i++) whole += Length(chain.Points[i - 1], chain.Points[i]);
                int last = chain.Stations.Count - 1;
                for (int k = 1; k < last; k++)
                {
                    float along = whole * k / last;
                    for (int i = 1; i < chain.Points.Count; i++)
                    {
                        (float x, float y) a = chain.Points[i - 1], b = chain.Points[i];
                        float length = Length(a, b);
                        if (along > length && i + 1 < chain.Points.Count)
                        {
                            along -= length;
                            continue;
                        }

                        float t = length > 0f ? Math.Min(1f, along / length) : 0f;
                        DiagramStation s = m_Stations[chain.Stations[k]];
                        s.X = a.x + (b.x - a.x) * t;
                        s.Y = a.y + (b.y - a.y) * t;
                        break;
                    }
                }
            }

            static float Length((float x, float y) a, (float x, float y) b)
            {
                float dx = b.x - a.x, dy = b.y - a.y;
                return (float)Math.Sqrt(dx * dx + dy * dy);
            }

            // ---- which line lies beside which ----

            /// <summary>
            /// The lines of a chain from left to right: of two, the one that turns off to the left further on lies on the
            /// left, so they cross as little as may be. Two that never part keep one order all along.
            /// </summary>
            List<int> OrderOf(int chain)
            {
                var lines = new List<int>(m_Chains[chain].Lines);
                if (lines.Count < 2) return lines;
                var leftOf = new Dictionary<int, int>();
                foreach (int line in lines) leftOf[line] = 0;
                for (int i = 0; i < lines.Count; i++)
                {
                    for (int j = i + 1; j < lines.Count; j++)
                    {
                        leftOf[Before(chain, lines[i], lines[j]) ? lines[i] : lines[j]]++;
                    }
                }

                lines.Sort((a, b) => leftOf[a] != leftOf[b] ? leftOf[b].CompareTo(leftOf[a]) : a.CompareTo(b));
                return lines;
            }

            /// <summary>Whether line a lies to the left of line b (a the lower id) going along a chain from its first station.</summary>
            bool Before(int chain, int a, int b)
            {
                int lowest = chain;
                bool lowestForward = true;
                int ahead = Parting(chain, true, a, b, ref lowest, ref lowestForward);
                int behind = Parting(chain, false, a, b, ref lowest, ref lowestForward);
                // Looking back, left and right change places.
                int side = ahead != 0 ? ahead : -behind;
                if (side != 0) return side > 0;
                // They never part: by id along the way's lowest chain, so the order is the same on all of it.
                return lowestForward;
            }

            /// <summary>Follows two lines together from a chain: 1 when a leaves to the left of b where they part, -1 to the right, 0 when one ends or they never do.</summary>
            int Parting(int from, bool forward, int a, int b, ref int lowest, ref bool lowestForward)
            {
                int chain = from;
                bool along = forward;
                for (int steps = 0; steps < m_Chains.Count; steps++)
                {
                    Chain c = m_Chains[chain];
                    int at = along ? c.B : c.A;
                    int nextA = Continues(a, chain, at), nextB = Continues(b, chain, at);
                    if (nextA < 0 || nextB < 0) return 0;
                    if (nextA != nextB)
                    {
                        int cameIn = (WayOut(c, at) + 4) % 8;
                        int turnA = Turn(cameIn, WayOut(m_Chains[nextA], at)), turnB = Turn(cameIn, WayOut(m_Chains[nextB], at));
                        return turnA == turnB ? 0 : turnA > turnB ? 1 : -1;
                    }

                    chain = nextA;
                    if (chain == from) return 0;
                    along = m_Chains[chain].A == at;
                    if (chain < lowest)
                    {
                        lowest = chain;
                        // Whether the lowest chain runs the way the first one does.
                        lowestForward = along == forward;
                    }
                }

                return 0;
            }

            /// <summary>Eighths of a turn from going one way to going another, left above 0.</summary>
            static int Turn(int from, int to)
            {
                int turn = (to - from + 8) % 8;
                return turn > 4 ? turn - 8 : turn;
            }

            /// <summary>The one chain a line goes on by past an anchor; -1 when it ends there or has a choice.</summary>
            int Continues(int line, int chain, int anchor)
            {
                int next = -1;
                foreach (int c in m_Ends[anchor])
                {
                    if (c == chain || !m_Chains[c].Lines.Contains(line)) continue;
                    if (next >= 0) return -1;
                    next = c;
                }

                return next;
            }
        }
    }
}
