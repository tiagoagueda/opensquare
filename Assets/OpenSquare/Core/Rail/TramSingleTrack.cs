// Which tram track forms one single-track section (#1263): the occupancy hook for tram signals (#1259). OpenSquare's own (MIT).

using System.Collections.Generic;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// The single-track sections of a tram network (#1263): the stretches only one
    /// tram may be in at a time. A section is a run of tram track worked both ways
    /// (single track and gauntlet track, <see cref="TramTrackForm"/>) joined end to
    /// end at nodes where nothing else of the tram network meets; it ends where track
    /// one way only meets it (a passing loop, double track) or where three or more
    /// tracks meet (a junction). The two tracks of a passing loop built as two
    /// single tracks are each a section of their own, one tram in each.
    /// <para>
    /// This is the hook tram signals (#1259) work from: feed every piece of track
    /// trams run on (<see cref="Piece"/>, keyed by any id: a lane network's lane
    /// index, or a traffic lane's block, both ways of a two-way track sharing it),
    /// then ask which section a track is in (<see cref="Sections.SectionOf"/>) and
    /// where its ends are (<see cref="Section.Ends"/>: the nodes to signal at). The
    /// block that lets one tram in at a time is the signals' own.
    /// </para>
    /// </summary>
    public static class TramSingleTrack
    {
        /// <summary>One piece of tram track between two nodes; <see cref="TwoWay"/> when trams run it both ways, <see cref="Gauntlet"/> when it is gauntlet track.</summary>
        public readonly struct Piece
        {
            public readonly long Track;
            public readonly int From;
            public readonly int To;
            public readonly bool TwoWay;
            public readonly bool Gauntlet;

            public Piece(long track, int from, int to, bool twoWay, bool gauntlet = false)
            {
                Track = track;
                From = from;
                To = to;
                TwoWay = twoWay;
                Gauntlet = gauntlet;
            }
        }

        /// <summary>One single-track section: its pieces of track in order along it, and the nodes at its two ends (the same node twice when it runs round to where it began; none for a closed ring of single track).</summary>
        public sealed class Section
        {
            /// <summary>Its number, 0 up, in the order of its least track id.</summary>
            public int Id;

            /// <summary>Its tracks, from one end to the other.</summary>
            public readonly List<long> Tracks = new List<long>();

            /// <summary>The nodes where trams come in and go out: each end's, in the order <see cref="Tracks"/> runs.</summary>
            public readonly List<int> Ends = new List<int>();

            /// <summary>Some of it is gauntlet track (no switches at its ends).</summary>
            public bool Gauntlet;
        }

        /// <summary>The sections found, and each track's.</summary>
        public sealed class Sections
        {
            public readonly List<Section> All = new List<Section>();
            readonly Dictionary<long, int> m_Of = new Dictionary<long, int>();

            /// <summary>The section a track is in, -1 when it is one way only (trams pass on it).</summary>
            public int SectionOf(long track) => m_Of.TryGetValue(track, out int s) ? s : -1;

            /// <summary>Whether a track is single or gauntlet track: one tram in at a time.</summary>
            public bool IsSingle(long track) => m_Of.ContainsKey(track);

            internal void Add(Section s)
            {
                s.Id = All.Count;
                All.Add(s);
                foreach (long t in s.Tracks) m_Of[t] = s.Id;
            }
        }

        /// <summary>
        /// The single-track sections among <paramref name="pieces"/>. A track listed more
        /// than once (a two-way track's lane each way) counts once, two-way if any listing
        /// is, gauntlet if any is. Pieces that start and end at one node are left out.
        /// </summary>
        public static Sections Find(IEnumerable<Piece> pieces)
        {
            var byTrack = new SortedDictionary<long, Piece>();
            foreach (Piece p in pieces)
            {
                if (p.From == p.To) continue;
                if (byTrack.TryGetValue(p.Track, out Piece seen))
                {
                    byTrack[p.Track] = new Piece(p.Track, seen.From, seen.To, seen.TwoWay || p.TwoWay, seen.Gauntlet || p.Gauntlet);
                    continue;
                }

                byTrack[p.Track] = p;
            }

            // Every track at each node, whichever way it runs.
            var atNode = new Dictionary<int, List<long>>();
            foreach (Piece p in byTrack.Values)
            {
                AddAt(atNode, p.From, p.Track);
                AddAt(atNode, p.To, p.Track);
            }

            // A node joins two two-way tracks into one section when they are all that meet there.
            bool Through(int node)
            {
                List<long> here = atNode[node];
                return here.Count == 2 && byTrack[here[0]].TwoWay && byTrack[here[1]].TwoWay;
            }

            var result = new Sections();
            var done = new HashSet<long>();
            foreach (Piece start in byTrack.Values)
            {
                if (!start.TwoWay || done.Contains(start.Track)) continue;

                // Walk back to one end, then forward along the whole run.
                long track = start.Track;
                int node = start.From;
                var walked = new HashSet<long> { track };
                while (Through(node))
                {
                    long next = Other(atNode[node], track);
                    if (!walked.Add(next)) break; // a closed ring of single track
                    track = next;
                    node = Far(byTrack[track], node);
                }

                var section = new Section();
                int end = node;
                section.Ends.Add(end);
                int at = Far(byTrack[track], end);
                while (true)
                {
                    section.Tracks.Add(track);
                    section.Gauntlet |= byTrack[track].Gauntlet;
                    done.Add(track);
                    if (!Through(at)) break;
                    long next = Other(atNode[at], track);
                    if (done.Contains(next)) break;
                    track = next;
                    at = Far(byTrack[track], at);
                }

                // Stopped on a node trams pass through only when the run closes on itself: a ring of single track has no ends.
                if (Through(at)) section.Ends.Clear();
                else section.Ends.Add(at);
                result.Add(section);
            }

            return result;
        }

        static void AddAt(Dictionary<int, List<long>> atNode, int node, long track)
        {
            if (!atNode.TryGetValue(node, out List<long> list)) atNode[node] = list = new List<long>();
            if (!list.Contains(track)) list.Add(track);
        }

        static long Other(List<long> pair, long track) => pair[0] == track ? pair[1] : pair[0];

        static int Far(in Piece p, int node) => p.From == node ? p.To : p.From;
    }
}
