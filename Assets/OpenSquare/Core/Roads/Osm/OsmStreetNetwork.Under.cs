using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// A street the import builds after a bridge and that passes under it (issue #1246): a short
    /// stretch of its OSM line through the crossing, and its half width. The bridge keeps its piers
    /// off it, as it would off a street already built under it.
    /// </summary>
    public struct OsmStreetUnder
    {
        /// <summary>The stretch of the street's line through the crossing, map metres (X east, Z north as Y).</summary>
        public Vector2 A, D;

        /// <summary>Half the street's width, metres.</summary>
        public float HalfWidth;
    }

    /// <summary>
    /// Streets under bridges built before them (issue #1246). Lifted streets and bridges are built
    /// first (<see cref="Rank"/>): the streets that meet them at their ends then take the height of
    /// the end already there, and the streets crossing them pass under or over. But a bridge placed
    /// its piers knowing only what was built, so a pier could stand where a street still to come
    /// passes under it, and that street was refused (a Pier refusal). Each piece built on a structure
    /// now carries the streets of the import that pass under it later (<see cref="OsmStreetPiece.Under"/>),
    /// whichever batch they come in, and its bridge keeps its piers off them.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>How far each way from a crossing the stretch of a street kept on a bridge's piece reaches, metres.</summary>
        public const float UnderReach = 15f;

        /// <summary>Crossings of a street under a bridge built before it, kept on the bridge's pieces (issue #1246).</summary>
        public int StreetsUnderBridges;

        /// <summary>
        /// Whether the import builds a piece on a structure that stands on piers (a viaduct): a bridge,
        /// or a street lifted over others; not a tunnel, nor a street sunk under others. As
        /// <c>ImportStreetsCommand.ModeOf</c> decides.
        /// </summary>
        public static bool OnPiers(OsmStreetPiece p) =>
            p != null && (p.Bridge || p.Lifted) && !p.Tunnel && !(p.Lifted && p.Profile != null && p.Profile.Level < 0);

        /// <summary>The level OSM gives a piece's street: below 0 under the ground, above it over it.</summary>
        static int OsmLevel(OsmStreetPiece p) => p.Profile?.Level ?? 0;

        /// <summary>
        /// Keeps on each piece on piers the streets built after it that pass under it (issue #1246):
        /// streets of a lower OSM level whose line crosses its line away from both their ends, not of
        /// its own street. In the order the pieces are built, so the same on every machine.
        /// </summary>
        void MarkStreetsUnder()
        {
            StreetsUnderBridges = 0;
            const float cell = 64f;
            var grid = new Dictionary<(int, int), List<(int piece, int segment)>>();
            bool any = false;
            for (int q = 0; q < Pieces.Count; q++)
            {
                Pieces[q].Under = null;
                if (OnPiers(Pieces[q])) any = true;
            }

            if (!any) return;
            for (int q = 0; q < Pieces.Count; q++)
            {
                Vector2[] line = LineOf(Pieces[q]);
                for (int s = 1; s < line.Length; s++)
                {
                    Vector2 lo = Vector2.Min(line[s - 1], line[s]), hi = Vector2.Max(line[s - 1], line[s]);
                    for (int x = (int)Math.Floor(lo.X / cell); x <= (int)Math.Floor(hi.X / cell); x++)
                    for (int z = (int)Math.Floor(lo.Y / cell); z <= (int)Math.Floor(hi.Y / cell); z++)
                    {
                        if (!grid.TryGetValue((x, z), out List<(int, int)> list)) grid[(x, z)] = list = new List<(int, int)>();
                        list.Add((q, s));
                    }
                }
            }

            var seen = new HashSet<(int, int, int)>();
            var under = new List<(int piece, int segment, OsmStreetUnder street)>();
            for (int p = 0; p < Pieces.Count; p++)
            {
                OsmStreetPiece piece = Pieces[p];
                if (!OnPiers(piece)) continue;
                Vector2[] line = LineOf(piece);
                seen.Clear();
                under.Clear();
                for (int s = 1; s < line.Length; s++)
                {
                    Vector2 lo = Vector2.Min(line[s - 1], line[s]), hi = Vector2.Max(line[s - 1], line[s]);
                    for (int x = (int)Math.Floor(lo.X / cell); x <= (int)Math.Floor(hi.X / cell); x++)
                    for (int z = (int)Math.Floor(lo.Y / cell); z <= (int)Math.Floor(hi.Y / cell); z++)
                    {
                        if (!grid.TryGetValue((x, z), out List<(int piece, int segment)> list)) continue;
                        foreach ((int q, int segment) in list)
                        {
                            // Only what comes after it: what is built before stands under it already, and the bridge sees it.
                            if (q <= p || !seen.Add((s, q, segment))) continue;
                            OsmStreetPiece other = Pieces[q];
                            if (other.Edge == piece.Edge || other.Profile == null || OsmLevel(other) >= OsmLevel(piece)) continue;
                            Vector2[] o = LineOf(other);
                            Vector2 o0 = o[segment - 1], o1 = o[segment];
                            if (!Crosses(line[s - 1], line[s], o0, o1)) continue;
                            float length = Vector2.Distance(o0, o1);
                            if (length < 1e-3f) continue;
                            Vector2 direction = (o1 - o0) / length;
                            Vector2 at = o0 + (o1 - o0) * Fraction(o0, o1, line[s - 1], line[s]);
                            under.Add((q, segment, new OsmStreetUnder
                            {
                                A = at - direction * UnderReach,
                                D = at + direction * UnderReach,
                                HalfWidth = HalfWidthOf(other),
                            }));
                        }
                    }
                }

                if (under.Count == 0) continue;
                under.Sort((a, b) => a.piece != b.piece ? a.piece.CompareTo(b.piece) : a.segment.CompareTo(b.segment));
                piece.Under = new OsmStreetUnder[under.Count];
                for (int i = 0; i < under.Count; i++) piece.Under[i] = under[i].street;
                StreetsUnderBridges += under.Count;
            }
        }

        static float HalfWidthOf(OsmStreetPiece p) => Math.Max(0.5f, (p.Profile.Rail != null ? p.Profile.Rail.TotalWidth : p.Profile.TotalWidth) * 0.5f);

        /// <summary>A piece's OSM line, or its chord when it has none.</summary>
        static Vector2[] LineOf(OsmStreetPiece p) => p.Points != null && p.Points.Length >= 2 ? p.Points : new[] { p.A, p.D };
    }
}
