using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Which roads side by side are not held to one height (#1205, #1206): the road that leads up to a bridge and the road
    /// that passes under that bridge. At a slanting crossing they run beside each other, or over each other on the plan, for
    /// tens of metres. Joined there (<see cref="LinkSideBySide"/>), the road below was raised with the approach, the bridge was then
    /// raised to clear it, and so on round: a whole interchange stood 17 m over its ground, with the road still in the deck.
    /// </summary>
    public sealed partial class ImportHeightPlan
    {
        /// <summary>
        /// For each vertex near a crossing on two levels: the crossing and how far the deck's ends and the place under the deck are
        /// from it, as shares of the way a road needs to climb one level (<see cref="Far"/> for a whole one or more). The deck's
        /// along the roads; the place under it also across to the roads side by side, for nothing.
        /// </summary>
        Dictionary<int, List<(int Crossing, double Deck, double Under)>> m_Levels;

        const double Far = 2;

        /// <summary>The vertices side by side with each, for <see cref="FindLevels"/>.</summary>
        Dictionary<int, List<int>> m_Beside;

        const double LevelMargin = 1.15;

        /// <summary>The crossings of a planned bridge or lifted street over a road on the ground, and the roads each side leads to as far as a level takes to climb.</summary>
        void FindLevels()
        {
            m_Levels = null;
            Rules rules = m_Rules;
            IReadOnlyList<OsmStreetPiece> pieces = m_Pieces;
            if (pieces == null || rules.LiftPerLevel == null || m_RoadPieces.Count == 0) return;

            // The roads under, by their crossing.
            var under = new Dictionary<(long, long), List<(int Piece, Vector2 At)>>();
            for (int r = 0; r < m_RoadPieces.Count; r++)
            {
                foreach (OsmStreetPass pass in m_RoadPieces[r].Piece.Passes ?? Array.Empty<OsmStreetPass>())
                {
                    if (pass.Over) continue;
                    (long, long) key = Key(pass.At.X, pass.At.Y);
                    if (!under.TryGetValue(key, out List<(int, Vector2)> list)) under[key] = list = new List<(int, Vector2)>(1);
                    list.Add((r, pass.At));
                }
            }

            if (under.Count == 0) return;

            // The bridges as links between their ends, so a deck in several pieces leads on to its approach.
            var decks = new Dictionary<(long, long), List<((long, long) To, double Length)>>();
            var seen = new HashSet<int>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (p?.Profile == null || !Structure(p) || !Planned(p) || !seen.Add(p.Edge)) continue;
                (long, long) a = Key(p.EdgeStart.X, p.EdgeStart.Y), b = Key(p.EdgeEnd.X, p.EdgeEnd.Y);
                Deck(a, b, p.EdgeLength);
                Deck(b, a, p.EdgeLength);
            }

            int crossing = 0;
            var sources = new List<(int Vertex, double Distance)>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (p?.Profile == null || p.Passes == null || !Structure(p) || !Planned(p)) continue;
                foreach (OsmStreetPass pass in p.Passes)
                {
                    if (!pass.Over || !under.TryGetValue(Key(pass.At.X, pass.At.Y), out List<(int Piece, Vector2 At)> roads)) continue;
                    foreach ((int r, Vector2 at) in roads)
                    {
                        (OsmStreetPiece road, List<int> line) = m_RoadPieces[r];
                        double reach = LevelMargin * rules.LiftPerLevel(p) / Math.Max(1e-3, Math.Min(rules.MaxGrade(road), rules.MaxGrade(p)) * rules.GradeShare);
                        sources.Clear();
                        DeckEndsWithin(sources, reach, decks, Key(p.EdgeStart.X, p.EdgeStart.Y), Key(p.EdgeEnd.X, p.EdgeEnd.Y));
                        int nearest = line[0];
                        double best = double.MaxValue;
                        foreach (int i in line)
                        {
                            double dx = m_Vertices[i].X - at.X, dz = m_Vertices[i].Z - at.Y, d = dx * dx + dz * dz;
                            if (d >= best) continue;
                            best = d;
                            nearest = i;
                        }

                        Share(crossing, reach, sources, nearest);
                        crossing++;
                    }
                }
            }

            void Deck((long, long) from, (long, long) to, double length)
            {
                if (!decks.TryGetValue(from, out List<((long, long), double)> list)) decks[from] = list = new List<((long, long), double)>(2);
                list.Add((to, length));
            }
        }

        /// <summary>The road vertices where a deck comes down within <paramref name="reach"/>, over the bridges that go on from it too, and how far each is.</summary>
        void DeckEndsWithin(List<(int Vertex, double Distance)> into, double reach, Dictionary<(long, long), List<((long, long) To, double Length)>> decks, params (long, long)[] from)
        {
            var open = new List<((long, long) At, double Distance)>();
            foreach ((long, long) at in from) open.Add((at, 0));
            var reached = new Dictionary<(long, long), double>();
            for (int k = 0; k < open.Count; k++)
            {
                ((long, long) at, double distance) = open[k];
                if (distance > reach || (reached.TryGetValue(at, out double had) && had <= distance)) continue;
                reached[at] = distance;
                if (m_ByPlace.TryGetValue(at, out int i) && m_Vertices[i].Road) into.Add((i, distance));
                if (!decks.TryGetValue(at, out List<((long, long) To, double Length)> on)) continue;
                foreach (((long, long) to, double length) in on) open.Add((to, distance + length));
            }
        }

        /// <summary>
        /// Notes how far the road vertices within <paramref name="reach"/> of a crossing are from its deck's ends (<paramref name="ends"/>)
        /// and from the place under it. A carriageway beside the road under the deck is down with it, and the next beside that:
        /// one between the approach and the road under would join the two all the same.
        /// </summary>
        void Share(int crossing, double reach, List<(int Vertex, double Distance)> ends, int under)
        {
            Dictionary<int, double> above = Within(reach, ends, across: false);
            Dictionary<int, double> below = Within(reach, new List<(int, double)> { (under, 0) }, across: true);
            // By vertex, so the order of the sets does not matter.
            foreach (KeyValuePair<int, double> v in above) Note(v.Key, v.Value / reach, below.TryGetValue(v.Key, out double other) ? other / reach : Far);
            foreach (KeyValuePair<int, double> v in below)
            {
                if (!above.ContainsKey(v.Key)) Note(v.Key, Far, v.Value / reach);
            }

            void Note(int vertex, double deck, double low)
            {
                m_Levels ??= new Dictionary<int, List<(int, double, double)>>();
                if (!m_Levels.TryGetValue(vertex, out List<(int, double, double)> list)) m_Levels[vertex] = list = new List<(int, double, double)>(1);
                list.Add((crossing, deck, low));
            }
        }

        /// <summary>The road vertices nearer than <paramref name="reach"/> to any of some, along the roads and, with <paramref name="across"/>, over to those side by side.</summary>
        Dictionary<int, double> Within(double reach, List<(int Vertex, double Distance)> from, bool across)
        {
            var best = new Dictionary<int, double>();
            var heap = new Heap(highest: false);
            foreach ((int i, double d) in from) Push(i, d);
            while (heap.Count > 0)
            {
                (double d, int i) = heap.Pop();
                if (d != best[i]) continue;
                if (m_Vertices[i].RoadLinks != null)
                {
                    foreach ((int to, double length) in m_Vertices[i].RoadLinks) Push(to, d + length);
                }

                if (!across || !m_Beside.TryGetValue(i, out List<int> beside)) continue;
                foreach (int to in beside) Push(to, d);
            }

            return best;

            void Push(int i, double d)
            {
                if (d >= reach || (best.TryGetValue(i, out double had) && had <= d)) return;
                best[i] = d;
                heap.Push(d, i);
            }
        }

        /// <summary>Two road vertices side by side, what it costs to climb from one to the other, and which of the two holds the other.</summary>
        struct SideLink
        {
            public int A, B;
            public double Cost;
            public bool FromA, FromB;
        }

        /// <summary>
        /// Links the vertices side by side but those on two levels.
        /// </summary>
        void AddSideLinks(List<SideLink> sides)
        {
            m_Beside = new Dictionary<int, List<int>>();
            foreach (SideLink s in sides)
            {
                Beside(s.A, s.B);
                Beside(s.B, s.A);
            }

            FindLevels();
            m_Beside = null;
            foreach (SideLink s in sides)
            {
                if (OnTwoLevels(s.A, s.B)) continue;
                if (s.FromB) m_Vertices[s.B].Links.Add((s.A, s.Cost));
                if (s.FromA) m_Vertices[s.A].Links.Add((s.B, s.Cost));
            }

            void Beside(int i, int j)
            {
                if (!m_Beside.TryGetValue(i, out List<int> list)) m_Beside[i] = list = new List<int>(2);
                list.Add(j);
            }
        }

        /// <summary>Whether one of two road vertices leads to a deck and the other passes under it, too near both for the roads to climb a level between.</summary>
        bool OnTwoLevels(int i, int j)
        {
            if (m_Levels == null || !m_Levels.TryGetValue(i, out List<(int Crossing, double Deck, double Under)> a) ||
                !m_Levels.TryGetValue(j, out List<(int Crossing, double Deck, double Under)> b)) return false;
            foreach ((int crossing, double deck, double under) in a)
            {
                foreach ((int other, double otherDeck, double otherUnder) in b)
                {
                    if (other == crossing && (deck + otherUnder < 1 || otherDeck + under < 1)) return true;
                }
            }

            return false;
        }

        /// <summary>How many times its grade a road is let climb between a node already built and a deck it must lead to, tried in this order.</summary>
        static readonly double[] s_Steeper = { 1, 1.25, 1.5, 2, 2.5, 3, 4, 6, 9, 14 };

        /// <summary>
        /// A road held up near a node already built that stands too low for it: between the two an even grade, as little
        /// over the road's as joins them. The height a crossing needs spread out at the road's own grade right up to the node,
        /// and the whole difference was left to the last metres before it (a landmark's deck that slip roads come down to).
        /// </summary>
        void EvenToPins(double[] pinned, double[] least, double[] ceiling)
        {
            var open = new List<int>();
            for (int i = 0; i < m_Vertices.Count; i++)
            {
                Vertex v = m_Vertices[i];
                if (double.IsNaN(v.Pinned) && !double.IsNaN(v.Height) && v.Height > ceiling[i] + 0.05) open.Add(i);
            }

            if (open.Count == 0) return;
            double[] wasUp = null, wasDown = null;
            foreach (double share in s_Steeper)
            {
                double[] up = Spread(least, highest: true, share), down = share == 1 ? ceiling : Spread(pinned, highest: false, share);
                for (int k = open.Count - 1; k >= 0; k--)
                {
                    int i = open[k];
                    double need = double.IsNaN(up[i]) ? double.NegativeInfinity : up[i];
                    if (need > down[i]) continue;   // steeper still
                    double h = down[i];
                    if (wasUp != null)
                    {
                        // Between this grade and the one before: where the line down from the crossing and the one up from the node meet.
                        double gap = wasUp[i] - wasDown[i], t = gap / Math.Max(1e-9, gap + down[i] - need);
                        h = wasDown[i] + (down[i] - wasDown[i]) * t;
                    }

                    m_Vertices[i].Height = Math.Min(m_Vertices[i].Height, Math.Max(h, double.IsNaN(least[i]) ? h : least[i]));
                    open.RemoveAt(k);
                }

                if (open.Count == 0) return;
                wasUp = up;
                wasDown = down;
            }
        }
    }
}
