using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads
{
    public static partial class CentralReserve
    {
        /// <summary>Some of a section's slices: from each sample in [<see cref="From"/>, <see cref="To"/>) to the next.</summary>
        public struct Run
        {
            public Section Section;
            public int From, To;
        }

        /// <summary>
        /// The reserves of a whole map, kept up to date road by road: an edit works out again only what lies beside it.
        /// <list type="bullet">
        /// <item>What lies across each piece of a carriageway (its cross-sections) depends only on the surfaces within
        /// reach of it and the pieces next to it. It is kept, and worked out again when one of those changes.</item>
        /// <item>The sections are put together again for a chain of pieces only when one of its pieces was worked out
        /// again, or the chain or one it lies beside is strung together otherwise.</item>
        /// <item>The sections are handed out by square of the map (<see cref="TileMetres"/>): only the squares where
        /// something changed are to be drawn again (<see cref="TakeChangedTiles"/>).</item>
        /// </list>
        /// The result is the same as building everything anew, in whatever order the changes came.
        /// </summary>
        public sealed class Book
        {
            /// <summary>The side of a square the sections are handed out by, metres.</summary>
            public const float TileMetres = 256f;

            /// <summary>With more surfaces than this changed at once, every piece is worked out again.</summary>
            const int ManyChanges = 512;

            /// <summary>One piece of a carriageway in its chain.</summary>
            sealed class Strand
            {
                public Carriageway Road;
                public float[] Along;
                public float MinX, MinZ, MaxX, MaxZ;
                public Strand Before, After;
                public Chain Chain;

                /// <summary>The cross-sections to its right and left; null when to be worked out.</summary>
                public List<Station> Right, Left;
                public bool Queued;

                public float Length => Along[Along.Length - 1];

                public bool Meets(float minX, float minZ, float maxX, float maxZ) => MaxX >= minX && MinX <= maxX && MaxZ >= minZ && MinZ <= maxZ;

                /// <summary>The direction of travel at a vertex, over the next piece where it ends there.</summary>
                public Vector2 Tangent(int k)
                {
                    Vector3[] line = Road.Line;
                    Vector3 from = k > 0 ? line[k - 1] : Before != null ? Before.Road.Line[Before.Road.Line.Length - 2] : line[0];
                    Vector3 to = k + 1 < line.Length ? line[k + 1] : After != null ? After.Road.Line[1] : line[line.Length - 1];
                    Vector2 d = Flat(to - from);
                    float length = d.Length();
                    return length > 1e-4f ? d / length : Vector2.Zero;
                }

                public bool DeckAt(int k) => Road.Deck != null && k < Road.Deck.Length && Road.Deck[k];
                public bool HiddenAt(int k) => Road.Hidden != null && k < Road.Hidden.Length && Road.Hidden[k];
            }

            /// <summary>A carriageway strung together from its pieces. Never changed: strung otherwise, it is another one.</summary>
            sealed class Chain
            {
                public long Id = long.MaxValue;
                public readonly List<Strand> Strands = new List<Strand>();
                public readonly HashSet<string> Names = new HashSet<string>(StringComparer.Ordinal);

                /// <summary>Its sections are to be put together again.</summary>
                public bool Stale = true;
                public bool Alive = true;
                public readonly List<Section> Sections = new List<Section>();

                /// <summary>The chains its sections were decided against.</summary>
                public readonly HashSet<Chain> Faces = new HashSet<Chain>();
                public readonly HashSet<(int, int)> Tiles = new HashSet<(int, int)>();
            }

            enum State : byte
            {
                /// <summary>Nothing at a reserve's distance across.</summary>
                None,

                /// <summary>A gap a reserve could fill, to another surface.</summary>
                Gap,

                /// <summary>The carriageway itself is not drawn here (a hole at a node).</summary>
                Hole,
            }

            /// <summary>What lies square across a carriageway at one place along a piece of it.</summary>
            struct Station
            {
                public State State;

                /// <summary>Metres along the piece (along the chain, once put together).</summary>
                public float At;

                /// <summary>The carriageway's middle, its way, and the direction across.</summary>
                public Vector2 Middle, Heading, Across;

                /// <summary>The edges, metres across from the middle, and their heights.</summary>
                public float Near, Far, NearY, FarY;

                /// <summary>Whose surface ends at the near edge, and whose begin at the far one (the second the same as the first for one alone).</summary>
                public long Edge, Over, Over2;
                public bool Deck, Link;

                /// <summary>The chain across, once put together.</summary>
                public Chain Other;

                public readonly Sample Sample() => new Sample { Left = Point(Near + EdgeMargin, NearY), Right = Point(Far - EdgeMargin, FarY), Deck = Deck };

                readonly Vector3 Point(float across, float y) => new Vector3(Middle.X + Across.X * across, y, Middle.Y + Across.Y * across);
            }

            /// <summary>The pieces that end and that start at a node.</summary>
            sealed class NodeEnds
            {
                public readonly List<Strand> In = new List<Strand>(), Out = new List<Strand>();
                public bool Changed;
            }

            readonly DrawnSurfaces m_Drawn;
            readonly Dictionary<long, Strand> m_Strands = new Dictionary<long, Strand>();
            readonly Dictionary<long, NodeEnds> m_Nodes = new Dictionary<long, NodeEnds>();
            readonly Dictionary<long, DrawnSurfaces.Piece> m_Surfaces = new Dictionary<long, DrawnSurfaces.Piece>();
            readonly HashSet<Chain> m_Chains = new HashSet<Chain>();
            readonly HashSet<long> m_ChangedNodes = new HashSet<long>();
            readonly List<Strand> m_Unstrung = new List<Strand>(); // whose chain is to be made
            readonly List<(float MinX, float MinZ, float MaxX, float MaxZ)> m_Changed = new List<(float, float, float, float)>();
            readonly Queue<Strand> m_Queue = new Queue<Strand>();
            readonly Dictionary<(int, int), List<Run>> m_Tiles = new Dictionary<(int, int), List<Run>>();
            readonly HashSet<(int, int)> m_ChangedTiles = new HashSet<(int, int)>();
            readonly List<Chain> m_Dead = new List<Chain>();
            bool m_AnyStale;
            readonly Queue<Chain> m_Collect = new Queue<Chain>();

            /// <summary>The squares touched since the last time the work was done, as they were then.</summary>
            readonly Dictionary<(int, int), List<Run>> m_Before = new Dictionary<(int, int), List<Run>>();

            readonly List<DrawnSurfaces.Span> m_Spans = new List<DrawnSurfaces.Span>();
            static readonly float s_Opposite = -(float)Math.Cos(MaxAngleDegrees * Math.PI / 180.0);

            public Book() : this(new DrawnSurfaces()) { }

            /// <summary>On surfaces already drawn; later changes to them go through <see cref="SetSurface"/>.</summary>
            public Book(DrawnSurfaces drawn) => m_Drawn = drawn;

            /// <summary>The pieces whose cross-sections were worked out again, and the chains whose sections were put together again, since <see cref="ResetCounts"/>.</summary>
            public int PiecesWorked { get; private set; }
            public int ChainsWorked { get; private set; }

            /// <summary>The pieces still to be worked out.</summary>
            public int Waiting => m_Queue.Count + m_Changed.Count;

            public int PieceCount => m_Strands.Count;
            public int ChainCount => m_Chains.Count;

            public void ResetCounts() => PiecesWorked = ChainsWorked = 0;

            // -------------------------------------------------------------- what changed

            /// <summary>A carriageway new, or otherwise than before.</summary>
            public void SetRoad(Carriageway road)
            {
                RemoveRoad(road.Id);
                if (road.Line == null || road.Line.Length < 2 || !(road.HalfWidth > 0f)) return;
                var strand = new Strand { Road = road, Along = new float[road.Line.Length] };
                strand.MinX = strand.MaxX = road.Line[0].X;
                strand.MinZ = strand.MaxZ = road.Line[0].Z;
                for (int k = 1; k < road.Line.Length; k++)
                {
                    strand.Along[k] = strand.Along[k - 1] + Flat(road.Line[k] - road.Line[k - 1]).Length();
                    strand.MinX = Math.Min(strand.MinX, road.Line[k].X);
                    strand.MaxX = Math.Max(strand.MaxX, road.Line[k].X);
                    strand.MinZ = Math.Min(strand.MinZ, road.Line[k].Z);
                    strand.MaxZ = Math.Max(strand.MaxZ, road.Line[k].Z);
                }

                // As far as it looks for surfaces.
                float reach = road.HalfWidth + Reach + MaxGapMetres;
                strand.MinX -= reach;
                strand.MinZ -= reach;
                strand.MaxX += reach;
                strand.MaxZ += reach;
                m_Strands[road.Id] = strand;
                End(road.FromNode)?.Out.Add(strand);
                End(road.ToNode)?.In.Add(strand);
                m_Unstrung.Add(strand);
                Enqueue(strand);
            }

            public void RemoveRoad(long id)
            {
                if (!m_Strands.TryGetValue(id, out Strand strand)) return;
                m_Strands.Remove(id);
                End(strand.Road.FromNode)?.Out.Remove(strand);
                End(strand.Road.ToNode)?.In.Remove(strand);
                Kill(strand.Chain);
                strand.Chain = null;
            }

            /// <summary>A road's or junction's surface new, or drawn otherwise than before.</summary>
            public void SetSurface(DrawnSurfaces.Piece piece)
            {
                RemoveSurface(piece.Owner);
                m_Surfaces[piece.Owner] = piece;
                m_Drawn.Add(piece);
                m_Changed.Add((piece.MinX, piece.MinZ, piece.MaxX, piece.MaxZ));
            }

            public void RemoveSurface(long owner)
            {
                if (!m_Surfaces.TryGetValue(owner, out DrawnSurfaces.Piece piece)) return;
                m_Surfaces.Remove(owner);
                m_Drawn.Remove(piece);
                m_Changed.Add((piece.MinX, piece.MinZ, piece.MaxX, piece.MaxZ));
            }

            NodeEnds End(long node)
            {
                if (node < 0) return null;
                if (!m_Nodes.TryGetValue(node, out NodeEnds ends)) m_Nodes[node] = ends = new NodeEnds();
                m_ChangedNodes.Add(node);
                return ends;
            }

            void Enqueue(Strand strand)
            {
                strand.Right = strand.Left = null;
                if (strand.Chain != null) strand.Chain.Stale = true;
                m_AnyStale = true;
                if (strand.Queued) return;
                strand.Queued = true;
                m_Queue.Enqueue(strand);
            }

            /// <summary>Takes a chain apart: its pieces are strung together anew.</summary>
            void Kill(Chain chain)
            {
                if (chain == null || !chain.Alive) return;
                chain.Alive = false;
                m_Chains.Remove(chain);
                m_Dead.Add(chain);
                foreach (Strand s in chain.Strands)
                {
                    s.Chain = null;
                    m_Unstrung.Add(s);
                }
            }

            // -------------------------------------------------------------- the work

            /// <summary>
            /// Takes in the changes so far, as long as <paramref name="goOn"/> (asked after each piece; null for to the
            /// end) says so. True when done: until then <see cref="Sections"/> and the squares are half old, half new, not to be drawn.
            /// </summary>
            public bool Work(Func<bool> goOn = null)
            {
                String();
                if (m_Changed.Count > 0)
                {
                    bool all = m_Changed.Count > ManyChanges;
                    foreach (Strand s in m_Strands.Values)
                    {
                        if (s.Right == null) continue;
                        bool meets = all;
                        for (int i = 0; i < m_Changed.Count && !meets; i++) meets = s.Meets(m_Changed[i].MinX, m_Changed[i].MinZ, m_Changed[i].MaxX, m_Changed[i].MaxZ);
                        if (meets) Enqueue(s);
                    }

                    m_Changed.Clear();
                }

                while (m_Queue.Count > 0)
                {
                    Strand s = m_Queue.Dequeue();
                    s.Queued = false;
                    if (!m_Strands.TryGetValue(s.Road.Id, out Strand now) || now != s) continue; // gone since
                    s.Right = Across(s, 1f);
                    s.Left = Across(s, -1f);
                    PiecesWorked++;
                    if (goOn != null && m_Queue.Count > 0 && !goOn()) return false;
                }

                return Finish(goOn);
            }

            /// <summary>Every section, in a fixed order (by the first carriageway's lowest id, then along it).</summary>
            public List<Section> Sections()
            {
                var chains = new List<Chain>(m_Chains);
                chains.Sort((a, b) => a.Id.CompareTo(b.Id));
                var all = new List<Section>();
                foreach (Chain c in chains) all.AddRange(c.Sections);
                return all;
            }

            /// <summary>The squares of the map whose slices changed since this was last asked, added to <paramref name="into"/>.</summary>
            public void TakeChangedTiles(ICollection<(int X, int Z)> into)
            {
                foreach ((int, int) tile in m_ChangedTiles) into.Add(tile);
                m_ChangedTiles.Clear();
            }

            static readonly List<Run> s_None = new List<Run>();

            /// <summary>The slices to draw in a square of the map.</summary>
            public IReadOnlyList<Run> Tile((int X, int Z) tile) => m_Tiles.TryGetValue(tile, out List<Run> runs) ? runs : s_None;

            static (int, int) TileOf(Vector3 p) => ((int)Math.Floor(p.X / TileMetres), (int)Math.Floor(p.Z / TileMetres));

            // -------------------------------------------------------------- chains

            /// <summary>
            /// Strings the pieces together anew at the nodes that changed: the piece that comes in goes on in the one out
            /// of it that is most nearly its own road straight on. Which goes on in which is a matter of one node alone.
            /// </summary>
            void String()
            {
                foreach (long node in m_ChangedNodes)
                {
                    NodeEnds ends = m_Nodes[node];
                    if (ends.In.Count == 0 && ends.Out.Count == 0)
                    {
                        m_Nodes.Remove(node);
                        continue;
                    }

                    Join(ends);
                }

                m_ChangedNodes.Clear();
                for (int i = 0; i < m_Unstrung.Count; i++)
                {
                    Strand first = m_Unstrung[i];
                    if (first.Chain != null || !m_Strands.TryGetValue(first.Road.Id, out Strand now) || now != first) continue;
                    Strand start = first;
                    while (first.Before != null && first.Before != start) first = first.Before;
                    if (first.Before == start)
                    {
                        // A ring: from its lowest id on.
                        for (Strand s = start.After; s != start; s = s.After)
                        {
                            if (s.Road.Id < first.Road.Id) first = s;
                        }

                        if (start.Road.Id < first.Road.Id) first = start;
                    }

                    var chain = new Chain();
                    for (Strand s = first; s != null && s.Chain != chain; s = s.After)
                    {
                        Kill(s.Chain);
                        s.Chain = chain;
                        chain.Strands.Add(s);
                        chain.Id = Math.Min(chain.Id, s.Road.Id);
                        chain.Names.Add(s.Road.Name ?? string.Empty);
                    }

                    m_Chains.Add(chain);
                    m_AnyStale = true;
                }

                m_Unstrung.Clear();
            }

            readonly List<(float Cost, Strand In, Strand Out)> m_Joins = new List<(float, Strand, Strand)>();
            readonly List<Strand> m_Was = new List<Strand>();

            void Join(NodeEnds ends)
            {
                m_Joins.Clear();
                foreach (Strand a in ends.In)
                {
                    Vector2 d0 = Heading(a.Road.Line, a.Road.Line.Length - 2);
                    foreach (Strand b in ends.Out)
                    {
                        if (a == b) continue;
                        float angle = (float)(Math.Acos(Math.Max(-1f, Math.Min(1f, Vector2.Dot(d0, Heading(b.Road.Line, 0))))) * 180.0 / Math.PI);
                        if (angle > MaxBendDegrees) continue;
                        // The carriageway itself before a slip road, the same street before another, then the straightest.
                        m_Joins.Add((angle + (a.Road.Link != b.Road.Link ? 1000f : 0f) + (string.Equals(a.Road.Name, b.Road.Name, StringComparison.Ordinal) ? 0f : 100f), a, b));
                    }
                }

                m_Joins.Sort((p, q) => p.Cost != q.Cost ? p.Cost.CompareTo(q.Cost) : p.In != q.In ? p.In.Road.Id.CompareTo(q.In.Road.Id) : p.Out.Road.Id.CompareTo(q.Out.Road.Id));
                // The pieces at the node whose neighbour there becomes another are worked out again, and their chains strung anew.
                m_Was.Clear();
                foreach (Strand a in ends.In)
                {
                    m_Was.Add(a.After);
                    a.After = null;
                }

                foreach (Strand b in ends.Out)
                {
                    m_Was.Add(b.Before);
                    b.Before = null;
                }

                foreach ((float _, Strand a, Strand b) in m_Joins)
                {
                    if (a.After != null || b.Before != null) continue;
                    a.After = b;
                    b.Before = a;
                }

                int was = 0;
                foreach (Strand a in ends.In) Rejoined(a, a.After, m_Was[was++]);
                foreach (Strand b in ends.Out) Rejoined(b, b.Before, m_Was[was++]);
            }

            void Rejoined(Strand strand, Strand now, Strand before)
            {
                if (now == before) return;
                Kill(strand.Chain);
                Enqueue(strand);
            }

            /// <summary>The pieces a surface belongs to where it lies along chain(s), with the vertices it covers; a node's is the chain's that runs through it, or where none does every one's that ends there.</summary>
            void OwnersOf(long owner, List<(Strand Strand, int From, int To)> into)
            {
                into.Clear();
                if (owner >= 0)
                {
                    if (m_Strands.TryGetValue(owner, out Strand s)) into.Add((s, 0, s.Road.Line.Length - 1));
                    return;
                }

                if (!m_Nodes.TryGetValue(NodeOwner(owner), out NodeEnds ends)) return;
                foreach (Strand a in ends.In)
                {
                    if (a.After != null) into.Add((a, a.Road.Line.Length - 1, a.Road.Line.Length - 1));
                }

                if (into.Count > 0)
                {
                    into.Sort(s_ById);
                    return;
                }

                foreach (Strand a in ends.In) into.Add((a, a.Road.Line.Length - 1, a.Road.Line.Length - 1));
                foreach (Strand b in ends.Out) into.Add((b, 0, 0));
                into.Sort(s_ById);
            }

            static readonly Comparison<(Strand Strand, int From, int To)> s_ById = (p, q) =>
                p.Strand != q.Strand ? p.Strand.Road.Id.CompareTo(q.Strand.Road.Id) : p.From.CompareTo(q.From);

            // -------------------------------------------------------------- cross-sections

            /// <summary>The cross-sections of one piece on one side (+1 its right, -1 its left).</summary>
            List<Station> Across(Strand strand, float side)
            {
                var stations = new List<Station>();
                float length = strand.Length;
                int steps = Math.Max(1, (int)Math.Ceiling(length / StationMetres)), vertex = 0;
                Station last = At(strand, side, 0f, ref vertex);
                stations.Add(last);
                for (int k = 1; k <= steps; k++)
                {
                    Station next = At(strand, side, length * k / steps, ref vertex);
                    Between(strand, side, last, next, vertex, stations);
                    last = next;
                }

                return stations;
            }

            static bool Alike(in Station a, in Station b) => a.State == b.State && a.Edge == b.Edge && a.Over == b.Over && a.Over2 == b.Over2;

            /// <summary>Adds the cross-sections after <paramref name="a"/> up to <paramref name="b"/>, closer together where an edge moves or what lies across changes between them.</summary>
            void Between(Strand strand, float side, in Station a, in Station b, int vertex, List<Station> into)
            {
                bool same = Alike(a, b);
                if (b.At - a.At > FinestMetres && !(same && a.State != State.Gap))
                {
                    Station middle = At(strand, side, (a.At + b.At) * 0.5f, ref vertex);
                    bool straight = same && Alike(middle, a) &&
                                    Math.Abs(middle.Near - (a.Near + b.Near) * 0.5f) <= Straightness && Math.Abs(middle.Far - (a.Far + b.Far) * 0.5f) <= Straightness;
                    if (!straight)
                    {
                        Between(strand, side, a, middle, vertex, into);
                        Between(strand, side, middle, b, vertex, into);
                        return;
                    }
                }

                into.Add(b);
            }

            /// <summary>Whether a surface is a piece's own or one joined to it: what its middle stands on.</summary>
            static bool Local(long owner, Strand s)
            {
                if (owner >= 0) return owner == s.Road.Id || s.Before != null && owner == s.Before.Road.Id || s.After != null && owner == s.After.Road.Id;
                long node = NodeOwner(owner);
                return node == s.Road.FromNode || node == s.Road.ToNode ||
                       s.Before != null && node == s.Before.Road.FromNode || s.After != null && node == s.After.Road.ToNode;
            }

            Station At(Strand strand, float side, float at, ref int vertex)
            {
                Vector3[] line = strand.Road.Line;
                float[] along = strand.Along;
                while (vertex > 0 && along[vertex] > at) vertex--;
                while (vertex + 2 < line.Length && along[vertex + 1] < at) vertex++;
                int i = vertex;
                float span = along[i + 1] - along[i];
                float f = span > 1e-4f ? Math.Max(0f, Math.Min(1f, (at - along[i]) / span)) : 0f;
                Vector2 heading = Vector2.Lerp(strand.Tangent(i), strand.Tangent(i + 1), f);
                float size = heading.Length();
                var station = new Station { State = State.None, At = at };
                if (size < 1e-3f || strand.HiddenAt(i) || strand.HiddenAt(i + 1)) return station;
                heading /= size;
                Vector2 middle = Flat(Vector3.Lerp(line[i], line[i + 1], f)), across = new Vector2(heading.Y, -heading.X) * side;
                float half = strand.Road.HalfWidth;
                m_Drawn.Cross(middle, middle + across * (half + Reach + MaxGapMetres), m_Spans);

                // The surface it stands on: its own nearest the middle.
                int own = -1;
                for (int k = 0; k < m_Spans.Count; k++)
                {
                    DrawnSurfaces.Span s = m_Spans[k];
                    if (s.From > half || !Local(s.Owner, strand)) continue;
                    if (own < 0 || s.From < m_Spans[own].From || s.From == m_Spans[own].From && s.Owner < m_Spans[own].Owner) own = k;
                }

                if (own < 0)
                {
                    station.State = State.Hole;
                    return station;
                }

                float level = m_Spans[own].FromY;
                m_Spans.RemoveAll(s => Math.Abs((s.FromY + s.ToY) * 0.5f - level) > LevelMetres);
                m_Spans.Sort((p, q) => p.From != q.From ? p.From.CompareTo(q.From) : p.To != q.To ? p.To.CompareTo(q.To) : p.Owner.CompareTo(q.Owner));

                // As far as surfaces go on from it without a gap, whoever draws them.
                int next = 0;
                DrawnSurfaces.Span edge = default;
                bool any = false;
                for (; next < m_Spans.Count; next++)
                {
                    DrawnSurfaces.Span s = m_Spans[next];
                    if (any && s.From > edge.To + Hairline) break;
                    if (!any || s.To > edge.To) edge = s;
                    any = true;
                }

                if (next >= m_Spans.Count) return station;
                DrawnSurfaces.Span far = m_Spans[next];
                float gap = far.From - edge.To;
                if (gap < MinGapMetres || gap > MaxGapMetres) return station;
                station.State = State.Gap;
                station.Middle = middle;
                station.Heading = heading;
                station.Across = across;
                station.Near = edge.To;
                station.NearY = edge.ToY;
                station.Far = far.From;
                station.FarY = far.FromY;
                station.Edge = edge.Owner;
                station.Over = station.Over2 = far.Owner;
                for (int k = next + 1; k < m_Spans.Count && m_Spans[k].From <= far.From + Straightness; k++)
                {
                    if (m_Spans[k].Owner == far.Owner) continue;
                    station.Over2 = m_Spans[k].Owner;
                    break;
                }

                station.Deck = strand.DeckAt(i) && strand.DeckAt(i + 1);
                station.Link = strand.Road.Link;
                return station;
            }

            // -------------------------------------------------------------- sections

            readonly List<(Strand Strand, int From, int To)> m_Owners = new List<(Strand, int, int)>();

            bool Of(long owner, Chain chain)
            {
                OwnersOf(owner, m_Owners);
                foreach ((Strand s, int _, int _) in m_Owners)
                {
                    if (s.Chain == chain) return true;
                }

                return false;
            }

            /// <summary>Whether there is a reserve at a cross-section: across is another carriageway that runs the opposite way there, of a road with a name in common, and this is the one of the two that draws it.</summary>
            bool Reserve(Chain chain, ref Station station)
            {
                if (station.State != State.Gap) return false;
                // Another road's surface runs on beside it: the gap beyond is that road's.
                if (!Of(station.Edge, chain)) return false;
                Vector2 at = station.Middle + station.Across * station.Far;
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1 && station.Over2 == station.Over) break;
                    OwnersOf(pass == 0 ? station.Over : station.Over2, m_Owners);
                    foreach ((Strand s, int from, int to) in m_Owners)
                    {
                        if (s.Chain == chain) continue;
                        chain.Faces.Add(s.Chain);
                        int there = from;
                        float best = float.MaxValue;
                        for (int k = from; k <= to; k++)
                        {
                            float d = Vector2.DistanceSquared(at, Flat(s.Road.Line[k]));
                            if (d >= best) continue;
                            best = d;
                            there = k;
                        }

                        if (s.HiddenAt(there) || Vector2.Dot(station.Heading, s.Tangent(there)) > s_Opposite || !s.Chain.Names.Overlaps(chain.Names)) continue;
                        if (chain.Id > s.Chain.Id) return false; // drawn from the other one
                        if (station.Far - station.Near > MaxLinkGapMetres && (station.Link || s.Road.Link)) return false;
                        station.Other = s.Chain;
                        station.Deck &= s.DeckAt(there);
                        return true;
                    }
                }

                return false;
            }

            /// <summary>Puts the sections together again where something changed, then notes the squares of the map they differ in. True when done.</summary>
            bool Finish(Func<bool> goOn)
            {
                if (m_AnyStale || m_Dead.Count > 0)
                {
                    m_AnyStale = false;
                    foreach (Chain c in m_Dead) TakeOut(c);
                    m_Dead.Clear();
                    foreach (Chain c in m_Chains)
                    {
                        foreach (Chain face in c.Faces)
                        {
                            if (c.Stale) break;
                            c.Stale = !face.Alive;
                        }

                        if (c.Stale) m_Collect.Enqueue(c);
                    }
                }

                while (m_Collect.Count > 0)
                {
                    Chain c = m_Collect.Dequeue();
                    if (!c.Alive || !c.Stale) continue; // taken apart since, or done already
                    TakeOut(c);
                    c.Stale = false;
                    c.Faces.Clear();
                    c.Sections.Clear();
                    Collect(c, right: true);
                    Collect(c, right: false);
                    PutIn(c);
                    ChainsWorked++;
                    if (goOn != null && m_Collect.Count > 0 && !goOn()) return false;
                }

                foreach (KeyValuePair<(int, int), List<Run>> was in m_Before)
                {
                    m_Tiles.TryGetValue(was.Key, out List<Run> now);
                    now?.Sort(s_InOrder);
                    if (!Equal(was.Value, now)) m_ChangedTiles.Add(was.Key);
                    if (now != null && now.Count == 0) m_Tiles.Remove(was.Key);
                }

                m_Before.Clear();
                return true;
            }

            static int Compare(Vector3 a, Vector3 b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z);

            static readonly Comparison<Run> s_InOrder = (p, q) => Compare(p.Section.Samples[p.From].Left, q.Section.Samples[q.From].Left);

            List<Run> Noted((int, int) tile)
            {
                if (!m_Tiles.TryGetValue(tile, out List<Run> runs)) m_Tiles[tile] = runs = new List<Run>();
                if (!m_Before.ContainsKey(tile)) m_Before[tile] = new List<Run>(runs);
                return runs;
            }

            void TakeOut(Chain chain)
            {
                if (chain.Tiles.Count == 0) return;
                var own = new HashSet<Section>(chain.Sections);
                foreach ((int, int) tile in chain.Tiles) Noted(tile).RemoveAll(r => own.Contains(r.Section));
                chain.Tiles.Clear();
            }

            void PutIn(Chain chain)
            {
                foreach (Section s in chain.Sections)
                {
                    for (int from = 0; from + 1 < s.Samples.Count;)
                    {
                        (int, int) tile = TileOf(s.Samples[from].Left);
                        int to = from + 1;
                        while (to + 1 < s.Samples.Count && TileOf(s.Samples[to].Left) == tile) to++;
                        Noted(tile).Add(new Run { Section = s, From = from, To = to });
                        chain.Tiles.Add(tile);
                        from = to;
                    }
                }
            }

            /// <summary>Whether two squares' slices are drawn alike.</summary>
            static bool Equal(List<Run> a, List<Run> b)
            {
                if (a.Count != (b?.Count ?? 0)) return false;
                for (int i = 0; i < a.Count; i++)
                {
                    Run p = a[i], q = b[i];
                    if (p.To - p.From != q.To - q.From || p.Section.Wide != q.Section.Wide || p.Section.Deck != q.Section.Deck ||
                        p.From == 0 != (q.From == 0) || p.To == p.Section.Samples.Count - 1 != (q.To == q.Section.Samples.Count - 1))
                    {
                        return false;
                    }

                    for (int k = 0; k <= p.To - p.From; k++)
                    {
                        Sample s = p.Section.Samples[p.From + k], t = q.Section.Samples[q.From + k];
                        if (s.Left != t.Left || s.Right != t.Right) return false;
                    }
                }

                return true;
            }

            /// <summary>Puts a chain's cross-sections on one side together into sections.</summary>
            void Collect(Chain chain, bool right)
            {
                var run = new List<Sample>();
                Station last = default;
                float offset = 0f;
                foreach (Strand strand in chain.Strands)
                {
                    foreach (Station raw in right ? strand.Right : strand.Left)
                    {
                        Station s = raw;
                        s.At += offset;
                        if (s.State == State.Hole && run.Count > 0 && s.At - last.At <= HoleMetres) continue;
                        if (!Reserve(chain, ref s))
                        {
                            Close(chain, last.Other, run);
                            continue;
                        }

                        if (run.Count > 0)
                        {
                            // Where an edge steps (or runs more across than along), the strip steps square across, at the wider side's end.
                            float moved = Math.Max(Math.Abs(s.Near - last.Near), Math.Abs(s.Far - last.Far));
                            bool step = moved > EdgeMargin && moved > s.At - last.At;
                            float near = Math.Max(s.Near, last.Near), far = Math.Min(s.Far, last.Far);
                            if (s.Other != last.Other || s.At - last.At > HoleMetres ||
                                step && (far - near < MinGapMetres || s.At - last.At > StationMetres * 1.5f))
                            {
                                Close(chain, last.Other, run);
                            }
                            else if (step)
                            {
                                Station from = last, to = s;
                                from.Near = to.Near = near;
                                from.Far = to.Far = far;
                                run.Add(from.Sample());
                                run.Add(to.Sample());
                            }
                            else if (s.At <= last.At)
                            {
                                continue; // where two pieces join, the second starts with the first's last
                            }
                        }

                        run.Add(s.Sample());
                        last = s;
                    }

                    offset += strand.Length;
                }

                Close(chain, last.Other, run);
            }

            static void Close(Chain chain, Chain other, List<Sample> run)
            {
                if (run.Count >= 2 && Length(run, 0, run.Count - 1) >= MinLengthMetres) Split(chain.Id, other.Id, run, chain.Sections);
                run.Clear();
            }
        }
    }
}
