using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Which of a real map's streets join the end of a landmark's deck (issue #925, #1205): those OSM joins to the street the deck
    /// carries, worked out over the whole import before its first batch. By distance alone every street with an end near
    /// the deck's was pulled onto it: at the Vasco da Gama Bridge the trunk road 10 m below it, and slip roads that leave the
    /// motorway further on, eleven arms on one node where cars turned from road to road and jammed. Free of Unity.
    /// <list type="bullet">
    /// <item>A street the deck carries is the deck (<see cref="OsmStreetPiece.OnDeck"/>), and so is what is left of one only to
    /// cross from the deck's line to the side of its end (a slip road on the bridge the deck does not have).</item>
    /// <item>The streets OSM joins to one of those by the deck's end are joined to the deck's end instead.</item>
    /// <item>A street that ends short of the deck, heading for it, is joined to it, as OSM may draw the bridge apart.</item>
    /// <item>Every other end is left where it is (<see cref="OsmStreetPiece.StartOffDecks"/>, <see cref="OsmStreetPiece.EndOffDecks"/>).</item>
    /// </list>
    /// </summary>
    public static class OsmDeckJoins
    {
        sealed class Near
        {
            public OsmStreetPiece Piece;
            public bool Moved;

            /// <summary>The line left of it where a deck takes over, the deck's end in its place; null for a piece no deck cuts.</summary>
            public List<(double X, double Z)> Cut;

            /// <summary>The deck end each end of the piece joins, -1 for none.</summary>
            public int Start = -1, End = -1;
        }

        static readonly double Aligned = Math.Cos(DeckEnds.AlongDegrees * Math.PI / 180.0);

        /// <summary>
        /// Marks the pieces at the decks' ends, and moves the ends that join one onto it. <paramref name="networkOf"/>: the deck
        /// network a piece belongs to. Returns the pieces changed or marked. Pieces in order, so the same on every machine.
        /// </summary>
        public static int Mark(IReadOnlyList<OsmStreetPiece> pieces, IReadOnlyList<DeckEnds.Line> decks, IReadOnlyList<DeckEnd> ends,
            Func<OsmStreetPiece, DeckNetwork> networkOf, Func<double, double, double> ground)
        {
            if (pieces == null || ends == null || ends.Count == 0) return 0;
            var near = new List<Near>();
            var at = new Dictionary<(long, long), List<(Near Piece, bool Start)>>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (p?.Profile == null) continue;
                p.OnDeck = p.StartOffDecks = p.EndOffDecks = false;
                if (!NearAny(ends, p.A) && !NearAny(ends, p.D)) continue;
                var n = new Near { Piece = p };
                near.Add(n);
                Add(p.A, n, true);
                Add(p.D, n, false);
            }

            if (near.Count == 0) return 0;

            // What the decks carry, and what OSM joins to it there.
            var open = new Queue<((long, long) At, int End)>();
            foreach (Near n in near)
            {
                OsmStreetPiece p = n.Piece;
                DeckNetwork network = networkOf(p);
                var points = new List<(double X, double Z)>();
                foreach (Vector2 q in LineOf(p)) points.Add((q.X, q.Y));
                DeckEnds.Fit fit = DeckEnds.FitApproach(points, network, p.Bridge || (p.Lifted && (p.StartLevel > 0 || p.EndLevel > 0)), decks, ends,
                    DeckEnds.ImportRadius, ground, joinStart: false, joinEnd: false);
                if (!fit.Changed) continue;
                if (fit.Points == null)
                {
                    Carry(n, network);
                    continue;
                }

                n.Cut = fit.Points;
                n.Start = fit.StartEnd;
                n.End = fit.EndEnd;
                int e = fit.StartEnd >= 0 ? fit.StartEnd : fit.EndEnd;
                if (e >= 0 && (fit.StartEnd < 0 || fit.EndEnd < 0) && Beside(ends[e], fit.StartEnd >= 0 ? p.D : p.A)) Carry(n, network);
            }

            while (open.Count > 0)
            {
                ((long, long) key, int e) = open.Dequeue();
                foreach ((Near n, bool start) in at[key])
                {
                    if (n.Piece.OnDeck || (start ? n.Start : n.End) >= 0 || networkOf(n.Piece) != ends[e].Network) continue;
                    if (start) n.Start = e;
                    else n.End = e;
                    Vector2 other = start ? n.Piece.D : n.Piece.A;
                    if (n.Start == n.End || Beside(ends[e], other)) Carry(n, ends[e].Network);
                    else n.Moved = true;
                }
            }

            // Streets that end short of a deck, heading for it.
            foreach (Near n in near)
            {
                if (n.Piece.OnDeck) continue;
                if (n.Start < 0) n.Start = Short(n, true);
                if (n.End < 0) n.End = Short(n, false);
            }

            foreach (Near n in near)
            {
                OsmStreetPiece p = n.Piece;
                if (p.OnDeck) continue;
                p.StartOffDecks = n.Start < 0;
                p.EndOffDecks = n.End < 0;
                if (n.Moved || n.Cut != null) Move(p, n.Cut, n.Start < 0 ? (DeckEnd?)null : ends[n.Start], n.End < 0 ? (DeckEnd?)null : ends[n.End]);
            }

            FollowEdges(pieces, near);
            return near.Count;

            void Add(Vector2 p, Near n, bool start)
            {
                (long, long) key = Key(p);
                if (!at.TryGetValue(key, out List<(Near, bool)> list)) at[key] = list = new List<(Near, bool)>();
                list.Add((n, start));
            }

            void Carry(Near n, DeckNetwork network)
            {
                n.Piece.OnDeck = true;
                foreach (Vector2 p in new[] { n.Piece.A, n.Piece.D })
                {
                    int e = Nearest(ends, network, p);
                    if (e >= 0) open.Enqueue((Key(p), e));
                }
            }

            int Short(Near n, bool start)
            {
                Vector2 here = start ? n.Piece.A : n.Piece.D;
                int e = Nearest(ends, networkOf(n.Piece), here);
                if (e < 0) return -1;
                var heading = new Vector2((float)ends[e].HeadingX, (float)ends[e].HeadingZ);
                bool headsFor = false;
                foreach ((Near other, bool otherStart) in at[Key(here)])
                {
                    if (networkOf(other.Piece) != ends[e].Network) continue;
                    float along = Vector2.Dot(Away(other.Piece, otherStart), heading);
                    if (along <= -Aligned) return -1;   // OSM's street goes on by itself
                    headsFor |= along >= Aligned;
                }

                var off = new Vector2((float)ends[e].X, (float)ends[e].Z) - here;
                return headsFor && Vector2.Dot(off, heading) <= DeckEnds.JoinRadius ? e : -1;
            }
        }

        /// <summary>
        /// A piece as the import builds it with the decks there (<see cref="DeckEnds.FitApproach"/>), after <see cref="Mark"/>
        /// has settled which of its ends join a deck's end. A piece that starts or ends on a deck far from the deck's ends,
        /// a slip road on a long bridge, is joined to the deck where it leaves the deck's line (issue #1238,
        /// <see cref="DeckEnds.Fit.StartOn"/>): tied to a deck end 120 m on, way 22935178 on the Vasco da Gama Bridge's
        /// north viaduct doubled back from it and was refused (a curve of no radius).
        /// </summary>
        public static DeckEnds.Fit Fit(OsmStreetPiece piece, DeckNetwork network, IReadOnlyList<DeckEnds.Line> decks, IReadOnlyList<DeckEnd> ends,
            Func<double, double, double> ground)
        {
            var points = new List<(double X, double Z)>();
            foreach (Vector2 q in LineOf(piece)) points.Add((q.X, q.Y));
            bool elevated = piece.Bridge || (piece.Lifted && (piece.StartLevel > 0 || piece.EndLevel > 0));
            return DeckEnds.FitApproach(points, network, elevated, decks, ends, DeckEnds.ImportRadius, ground,
                joinStart: !piece.StartOffDecks, joinEnd: !piece.EndOffDecks, sideJoins: true);
        }

        /// <summary>Whether a place lies by a deck's end and to its side: a street between the two would only cross over, not lead on.</summary>
        static bool Beside(in DeckEnd end, Vector2 p)
        {
            double dx = p.X - end.X, dz = p.Y - end.Z, l = Math.Sqrt(dx * dx + dz * dz);
            return l <= DeckEnds.ImportRadius && (l < 1e-3 || (dx * end.HeadingX + dz * end.HeadingZ) / l < Aligned);
        }

        static bool NearAny(IReadOnlyList<DeckEnd> ends, Vector2 p)
        {
            foreach (DeckEnd end in ends)
            {
                if (Within(end, p)) return true;
            }

            return false;
        }

        static bool Within(in DeckEnd end, Vector2 p) => DistanceSquared(end, p) <= DeckEnds.ImportRadius * DeckEnds.ImportRadius;

        static double DistanceSquared(in DeckEnd end, Vector2 p) => (end.X - p.X) * (end.X - p.X) + (end.Z - p.Y) * (end.Z - p.Y);

        static int Nearest(IReadOnlyList<DeckEnd> ends, DeckNetwork network, Vector2 p)
        {
            int best = -1;
            for (int i = 0; i < ends.Count; i++)
            {
                if (ends[i].Network != network || !Within(ends[i], p)) continue;
                if (best < 0 || DistanceSquared(ends[i], p) < DistanceSquared(ends[best], p)) best = i;
            }

            return best;
        }

        static (long, long) Key(Vector2 p) => ((long)Math.Round(p.X * 8.0), (long)Math.Round(p.Y * 8.0));

        static Vector2[] LineOf(OsmStreetPiece p) => p.Points != null && p.Points.Length >= 2 ? p.Points : new[] { p.A, p.D };

        /// <summary>The direction a piece leaves one of its ends in.</summary>
        static Vector2 Away(OsmStreetPiece p, bool start)
        {
            Vector2[] line = LineOf(p);
            Vector2 d = start ? line[1] - line[0] : line[line.Length - 2] - line[line.Length - 1];
            float l = d.Length();
            return l > 1e-6f ? d / l : default;
        }

        /// <summary>
        /// Moves an end, or both, onto a deck's. The line's points nearer the deck's end than twice the move are left out, so
        /// that the street bends over to it and does not jump.
        /// </summary>
        static void Move(OsmStreetPiece p, List<(double X, double Z)> cut, DeckEnd? start, DeckEnd? end)
        {
            var line = new List<Vector2>(cut == null ? LineOf(p) : cut.ConvertAll(q => new Vector2((float)q.X, (float)q.Z)));
            if (start.HasValue) Onto(line, start.Value, 0);
            if (end.HasValue) Onto(line, end.Value, line.Count - 1);
            p.Points = line.ToArray();
            p.A = line[0];
            p.D = line[line.Count - 1];
            var handles = DeckEnds.Handles((p.A.X, p.A.Y), Heading(start, p, true), (p.D.X, p.D.Y), Heading(end, p, false));
            p.B = new Vector2((float)handles.B.X, (float)handles.B.Z);
            p.C = new Vector2((float)handles.C.X, (float)handles.C.Z);
        }

        /// <summary>
        /// The streets in several curves whose end moved: each curve keeps its own ends, and knows where its street now starts and ends
        /// (what is left on the deck is no part of it), so the height plan sets it to the deck's end and not beside it.
        /// </summary>
        static void FollowEdges(IReadOnlyList<OsmStreetPiece> pieces, List<Near> near)
        {
            var moved = new HashSet<int>();
            foreach (Near n in near)
            {
                if (n.Moved || n.Cut != null || n.Piece.OnDeck) moved.Add(n.Piece.Edge);
            }

            var edges = new Dictionary<int, List<OsmStreetPiece>>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (p?.Profile == null || p.OnDeck || !moved.Contains(p.Edge)) continue;
                if (!edges.TryGetValue(p.Edge, out List<OsmStreetPiece> list)) edges[p.Edge] = list = new List<OsmStreetPiece>();
                list.Add(p);
            }

            foreach (List<OsmStreetPiece> list in edges.Values)
            {
                list.Sort((x, y) => x.Index.CompareTo(y.Index));
                float along = 0f;
                foreach (OsmStreetPiece p in list)
                {
                    Vector2[] line = LineOf(p);
                    p.StartAlong = along;
                    for (int i = 1; i < line.Length; i++) along += Vector2.Distance(line[i - 1], line[i]);
                    p.EndAlong = along;
                }

                foreach (OsmStreetPiece p in list)
                {
                    p.EdgeStart = list[0].A;
                    p.EdgeEnd = list[list.Count - 1].D;
                    p.EdgeLength = along;
                }
            }
        }

        static (double X, double Z)? Heading(DeckEnd? end, OsmStreetPiece p, bool start)
        {
            if (end.HasValue) return (end.Value.HeadingX, end.Value.HeadingZ);
            Vector2 away = Away(p, start);
            return away == default ? ((double X, double Z)?)null : (away.X, away.Y);
        }

        static void Onto(List<Vector2> line, in DeckEnd end, int i)
        {
            var at = new Vector2((float)end.X, (float)end.Z);
            float reach = 2f * Vector2.Distance(line[i], at);
            line[i] = at;
            while (line.Count > 2)
            {
                int next = i == 0 ? 1 : line.Count - 2;
                if (Vector2.Distance(line[next], at) >= reach) break;
                line.RemoveAt(next);
                if (i > 0) i--;
            }
        }
    }
}
