using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Freight
{
    /// <summary>One piece of track as the yards see it (#1363): a segment between two nodes, by their persistent ids.</summary>
    public struct YardArc
    {
        public long Segment;
        public long Start, End;
        public FreightTrackRole Role;

        /// <summary>Freight trains run on it (main-line and commuter track).</summary>
        public bool Freight;

        /// <summary>Its length: how far apart two tracks of a yard lie (<see cref="YardTracks.Groups"/>).</summary>
        public float Metres;
    }

    /// <summary>
    /// The tracks of a city as its freight yards need them (#1363): how many tracks a role has whatever they are cut
    /// into, which tracks each terminal has, and which of them trains can reach from the edge of the map. Answers depend
    /// on ids only, never on the order the pieces are given in.
    /// </summary>
    public sealed partial class YardTracks
    {
        readonly List<YardArc> m_Arcs;
        readonly Dictionary<long, int> m_IndexOf = new Dictionary<long, int>();
        readonly Dictionary<long, List<int>> m_At = new Dictionary<long, List<int>>();

        public YardTracks(IEnumerable<YardArc> arcs)
        {
            m_Arcs = new List<YardArc>(arcs ?? Array.Empty<YardArc>());
            m_Arcs.Sort((a, b) => a.Segment.CompareTo(b.Segment));
            for (int i = 0; i < m_Arcs.Count; i++)
            {
                m_IndexOf[m_Arcs[i].Segment] = i;
                Arms(m_Arcs[i].Start).Add(i);
                if (m_Arcs[i].End != m_Arcs[i].Start) Arms(m_Arcs[i].End).Add(i);
            }

            List<int> Arms(long node)
            {
                if (!m_At.TryGetValue(node, out List<int> list)) m_At[node] = list = new List<int>();
                return list;
            }
        }

        public IReadOnlyList<YardArc> Arcs => m_Arcs;

        public bool TryArc(long segment, out YardArc arc)
        {
            bool found = m_IndexOf.TryGetValue(segment, out int i);
            arc = found ? m_Arcs[i] : default;
            return found;
        }

        /// <summary>
        /// How many tracks have a role. Pieces that run on from one another are one track, so cutting a track never makes
        /// two of it; where a third piece joins, it is a track of its own.
        /// </summary>
        public int Tracks(FreightTrackRole role)
        {
            if (role == FreightTrackRole.None) return 0;
            int tracks = 0;
            foreach (List<int> yard in Joined(a => a.Role == role))
            {
                var arms = new Dictionary<long, int>();
                foreach (int i in yard)
                {
                    Count(m_Arcs[i].Start);
                    Count(m_Arcs[i].End);
                }

                int joints = 0;
                foreach (KeyValuePair<long, int> node in arms) joints += node.Value / 2;
                // A loop closes on itself: still one track.
                tracks += Math.Max(1, yard.Count - joints);

                void Count(long node) => arms[node] = arms.TryGetValue(node, out int n) ? n + 1 : 1;
            }

            return tracks;
        }

        /// <summary>
        /// The whole track a segment is a piece of, by the lowest id of its pieces: those of its role that run on from it with
        /// nothing else joined between them, so that a train standing on it stands on no points (#1760). 0: not known.
        /// </summary>
        public long TrackOf(long segment)
        {
            long lowest = 0;
            foreach (int i in Whole(segment))
            {
                if (lowest == 0 || m_Arcs[i].Segment < lowest) lowest = m_Arcs[i].Segment;
            }

            return lowest;
        }

        /// <summary>
        /// Whether the track a segment is a piece of is part of a running line with no way round it: both its ends lead to
        /// places trains go to (<paramref name="places"/>, by node: the map's edge, platforms, other terminals), and nothing but
        /// this track joins the two. A train standing on it keeps every other waiting.
        /// </summary>
        public bool CutsLine(long segment, ISet<long> places)
        {
            HashSet<int> own = Whole(segment);
            if (own.Count == 0 || places == null) return false;
            var ends = new List<long>();
            foreach (int i in own)
            {
                if (IsEnd(m_Arcs[i].Start)) ends.Add(m_Arcs[i].Start);
                if (IsEnd(m_Arcs[i].End)) ends.Add(m_Arcs[i].End);
            }

            return ends.Count == 2 && Leads(ends[0], ends[1]) && Leads(ends[1], ends[0]);

            bool IsEnd(long node)
            {
                int pieces = 0;
                foreach (int i in m_At[node]) pieces += own.Contains(i) ? 1 : 0;
                return pieces == 1;
            }

            // Whether trains come to one of the places from one end, and never to the other end.
            bool Leads(long from, long other)
            {
                var seen = new HashSet<long> { from };
                var open = new Stack<long>();
                open.Push(from);
                bool any = false;
                while (open.Count > 0)
                {
                    long node = open.Pop();
                    if (node == other) return false;
                    any |= places.Contains(node);
                    foreach (int i in m_At[node])
                    {
                        if (own.Contains(i) || !m_Arcs[i].Freight) continue;
                        if (seen.Add(m_Arcs[i].Start)) open.Push(m_Arcs[i].Start);
                        if (seen.Add(m_Arcs[i].End)) open.Push(m_Arcs[i].End);
                    }
                }

                return any;
            }
        }

        // The pieces of the whole track a segment is of (TrackOf), itself among them; none when it is not known.
        HashSet<int> Whole(long segment)
        {
            var own = new HashSet<int>();
            if (!m_IndexOf.TryGetValue(segment, out int first)) return own;
            own.Add(first);
            foreach (long end in new[] { m_Arcs[first].Start, m_Arcs[first].End })
            {
                long node = end;
                for (int at = first; m_At[node].Count == 2;)
                {
                    int next = m_At[node][0] == at ? m_At[node][1] : m_At[node][0];
                    if (m_Arcs[next].Role != m_Arcs[first].Role || !own.Add(next)) break;
                    node = m_Arcs[next].Start == node ? m_Arcs[next].End : m_Arcs[next].Start;
                    at = next;
                }
            }

            return own;
        }

        // Pieces that pass, by yard: each joined to the others of its list through them. The lowest ids first.
        List<List<int>> Joined(Func<YardArc, bool> passes)
        {
            var yards = new List<List<int>>();
            var seen = new bool[m_Arcs.Count];
            for (int first = 0; first < m_Arcs.Count; first++)
            {
                if (seen[first] || !passes(m_Arcs[first])) continue;
                var yard = new List<int> { first };
                seen[first] = true;
                for (int k = 0; k < yard.Count; k++)
                {
                    YardArc a = m_Arcs[yard[k]];
                    Add(a.Start);
                    Add(a.End);
                }

                yards.Add(yard);

                void Add(long node)
                {
                    foreach (int j in m_At[node])
                    {
                        if (seen[j] || !passes(m_Arcs[j])) continue;
                        seen[j] = true;
                        yard.Add(j);
                    }
                }
            }

            return yards;
        }

        /// <summary>
        /// The tracks of each terminal, from the segments its places stand beside (<paramref name="places"/>: a segment and a
        /// terminal's number, from 1). A segment with places of two terminals is both's; every other one joined to them by
        /// track with roles is the nearest's, counted in pieces of track, and the lowest number's when even. In id order.
        /// Firms' <paramref name="sidings"/> come last: one has the tracks of its places, which stay its own though a yard is
        /// reached over them, and of those no public terminal reaches only loading tracks and sidings, never sorting tracks.
        /// </summary>
        /// <param name="sidings">The numbers of the terminals that are firms' sidings; null for none.</param>
        public Dictionary<int, List<long>> TracksOf(IEnumerable<(long segment, int terminal)> places, ISet<int> sidings = null)
        {
            var tracks = new Dictionary<int, List<long>>();
            var starts = new List<(long segment, int terminal)>(places ?? Array.Empty<(long, int)>());
            starts.Sort((a, b) => a.terminal != b.terminal ? a.terminal.CompareTo(b.terminal) : a.segment.CompareTo(b.segment));
            var owner = new int[m_Arcs.Count];
            var firms = new bool[m_Arcs.Count];
            foreach ((long segment, int terminal) in starts)
            {
                if (terminal <= 0 || !m_IndexOf.TryGetValue(segment, out int i)) continue;
                List<long> own = Of(terminal);
                if (!own.Contains(segment)) own.Add(segment);
                firms[i] |= IsSiding(terminal);
            }

            Spread(false);
            if (sidings != null && sidings.Count > 0) Spread(true);

            foreach (KeyValuePair<int, List<long>> t in tracks) t.Value.Sort();
            return tracks;

            bool IsSiding(int terminal) => sidings != null && sidings.Contains(terminal);

            // From the places of the public terminals, or of the sidings, over what nobody has yet.
            void Spread(bool ofSidings)
            {
                var next = new List<int>();
                foreach ((long segment, int terminal) in starts)
                {
                    if (terminal <= 0 || IsSiding(terminal) != ofSidings || !m_IndexOf.TryGetValue(segment, out int i) || owner[i] != 0) continue;
                    owner[i] = terminal;
                    if (m_Arcs[i].Role != FreightTrackRole.None) next.Add(i);
                }

                while (next.Count > 0)
                {
                    // A whole step at a time, each piece to the lowest number that reaches it.
                    var reached = new SortedDictionary<int, int>();
                    foreach (int i in next)
                    {
                        Reach(m_Arcs[i].Start, owner[i]);
                        Reach(m_Arcs[i].End, owner[i]);
                    }

                    next.Clear();
                    foreach (KeyValuePair<int, int> r in reached)
                    {
                        owner[r.Key] = r.Value;
                        // A public yard goes on past a firm's track, which stays the firm's.
                        if (!firms[r.Key]) Of(r.Value).Add(m_Arcs[r.Key].Segment);
                        next.Add(r.Key);
                    }

                    void Reach(long node, int terminal)
                    {
                        foreach (int j in m_At[node])
                        {
                            FreightTrackRole role = m_Arcs[j].Role;
                            if (owner[j] != 0 || role == FreightTrackRole.None || (ofSidings && role != FreightTrackRole.Loading && role != FreightTrackRole.Siding)) continue;
                            reached[j] = reached.TryGetValue(j, out int other) ? Math.Min(other, terminal) : terminal;
                        }
                    }
                }
            }

            List<long> Of(int terminal)
            {
                if (!tracks.TryGetValue(terminal, out List<long> list)) tracks[terminal] = list = new List<long>();
                return list;
            }
        }

        /// <summary>
        /// The segments freight trains can reach from the railway's ends at the edge of the map (<paramref name="ends"/>, by
        /// node). How trains may turn at each switch is for the lines to find out.
        /// </summary>
        public HashSet<long> Reached(IEnumerable<long> ends)
        {
            var reached = new HashSet<long>();
            var seen = new HashSet<long>();
            var open = new Stack<long>();
            foreach (long end in ends ?? Array.Empty<long>())
            {
                if (m_At.ContainsKey(end) && seen.Add(end)) open.Push(end);
            }

            while (open.Count > 0)
            {
                foreach (int i in m_At[open.Pop()])
                {
                    YardArc a = m_Arcs[i];
                    if (!a.Freight) continue;
                    reached.Add(a.Segment);
                    if (seen.Add(a.Start)) open.Push(a.Start);
                    if (seen.Add(a.End)) open.Push(a.End);
                }
            }

            return reached;
        }

        /// <summary>
        /// The heights of the two ends of a new yard (#1363): all its tracks lie in one plane, on the highest ground at each
        /// end, and the lower end is raised until no track is steeper than <paramref name="grade"/>.
        /// </summary>
        /// <param name="ground">The ground at the start and the end of each track, metres, and the track's length.</param>
        public static (float start, float end) Level(IReadOnlyList<(float start, float end, float length)> ground, float grade)
        {
            if (ground == null || ground.Count == 0) return (0f, 0f);
            float start = float.NegativeInfinity, end = float.NegativeInfinity, shortest = float.PositiveInfinity;
            foreach ((float a, float b, float length) in ground)
            {
                start = Math.Max(start, a);
                end = Math.Max(end, b);
                shortest = Math.Min(shortest, length);
            }

            float rise = Math.Max(0f, grade) * Math.Max(0f, shortest);
            return (Math.Max(start, end - rise), Math.Max(end, start - rise));
        }
    }
}
