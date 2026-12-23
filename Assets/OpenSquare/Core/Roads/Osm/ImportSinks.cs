using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// How much deeper than its level an imported street tunnel's ends are sunk (issue #1205), worked out over the whole import. A tunnel
    /// runs on one even grade between its ends, each a level under the ground there; where the ground between them lies a little
    /// lower it was not deep enough for a tunnel, and was built there as an open cutting with a portal each side: in the middle of the
    /// roundabout that stands on it (Almada), which then dived into the cutting. Free of Unity.
    /// Under a street that passes over the tunnel the ground's dip is no opening, so there the ends are sunk for a deeper dip
    /// too (issue #1238): a tunnel under a square in a hollow came out in a cutting 31 m long under the square's streets (Lisbon).
    /// </summary>
    public static class ImportSinks
    {
        /// <summary>The most an end is sunk past its level, metres: under a real dip in the ground a tunnel comes out, as it does in the world.</summary>
        public const double MostDeeper = 3;

        /// <summary>
        /// The most an end is sunk past its level for the ground under a street that passes over the tunnel, metres (issue #1238):
        /// the street is there, so its ground is no opening. Deeper than this the map's ground and OSM's levels do not agree.
        /// </summary>
        public const double MostDeeperUnderAStreet = 6;

        /// <summary>Cover kept over the least a tunnel needs, metres: for ground the streets over it grade a little lower.</summary>
        public const double Spare = 0.25;

        /// <summary>How far past an end of a tunnel that comes up to the ground, or of one still sunk, the ground is not read, metres: its portal is there.</summary>
        const double AtEnd = 4, Step = 4;

        /// <summary>
        /// Sets <see cref="OsmStreetPiece.SinkStart"/> and <see cref="OsmStreetPiece.SinkEnd"/> of each tunnel's pieces.
        /// <paramref name="depth"/>: how deep a piece's street is sunk a level; <paramref name="least"/>: how deep it must be to be in a tunnel.
        /// Tunnels that meet share the deeper end. One that comes up at an end is left: its cutting is real.
        /// Ground too low by more than <see cref="MostDeeper"/> is a real dip, where the tunnel comes out, unless a street passes
        /// over the tunnel there (<see cref="OsmStreetPiece.Passes"/>): then up to <see cref="MostDeeperUnderAStreet"/>.
        /// </summary>
        public static void Set(IReadOnlyList<OsmStreetPiece> pieces, Func<double, double, double> ground, Func<OsmStreetPiece, double> depth, Func<OsmStreetPiece, double> least)
        {
            if (pieces == null) return;
            var edges = new Dictionary<int, List<OsmStreetPiece>>();
            var order = new List<int>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (p?.Profile == null) continue;
                p.SinkStart = p.SinkEnd = 0f;
                if (!p.Tunnel || p.Profile.Rail != null || p.EdgeStartLevel >= 0 || p.EdgeEndLevel >= 0 || p.EdgeLength <= 0f) continue;
                if (!edges.TryGetValue(p.Edge, out List<OsmStreetPiece> list))
                {
                    edges[p.Edge] = list = new List<OsmStreetPiece>();
                    order.Add(p.Edge);
                }

                list.Add(p);
            }

            var deeper = new Dictionary<(long, long), double>();
            foreach (int e in order)
            {
                OsmStreetPiece any = edges[e][0];
                double level = depth(any), need = least(any) + Spare, length = any.EdgeLength;
                double start = ground(any.EdgeStart.X, any.EdgeStart.Y) + level * any.EdgeStartLevel, end = ground(any.EdgeEnd.X, any.EdgeEnd.Y) + level * any.EdgeEndLevel;
                double more = 0;
                List<OsmStreetPass> over = null;   // the streets that pass over the tunnel
                foreach (OsmStreetPiece p in edges[e])
                {
                    if (p.Passes == null) continue;
                    foreach (OsmStreetPass pass in p.Passes)
                    {
                        if (!pass.Over) (over ??= new List<OsmStreetPass>()).Add(pass);
                    }
                }

                foreach (OsmStreetPiece p in edges[e])
                {
                    Vector2[] line = p.Points != null && p.Points.Length >= 2 ? p.Points : new[] { p.A, p.D };
                    double along = p.StartAlong;
                    for (int i = 1; i < line.Length; i++)
                    {
                        double step = Vector2.Distance(line[i - 1], line[i]);
                        int steps = Math.Max(1, (int)Math.Ceiling(step / Step));
                        for (int s = 0; s <= steps; s++)
                        {
                            double at = along + step * s / steps;
                            if (at < AtEnd || at > length - AtEnd) continue;
                            Vector2 q = line[i - 1] + (line[i] - line[i - 1]) * (s / (float)steps);
                            double shallow = start + (end - start) * at / length - (ground(q.X, q.Y) - need);
                            if (shallow <= MostDeeper || (shallow <= MostDeeperUnderAStreet && UnderAStreet(over, q))) more = Math.Max(more, shallow);
                        }

                        along += step;
                    }
                }

                if (more <= 0) continue;
                Deeper(any.EdgeStart, more);
                Deeper(any.EdgeEnd, more);
            }

            foreach (int e in order)
            {
                foreach (OsmStreetPiece p in edges[e])
                {
                    p.SinkStart = deeper.TryGetValue(Key(p.EdgeStart), out double a) ? (float)a : 0f;
                    p.SinkEnd = deeper.TryGetValue(Key(p.EdgeEnd), out double b) ? (float)b : 0f;
                }
            }

            void Deeper(Vector2 at, double more) => deeper[Key(at)] = deeper.TryGetValue(Key(at), out double had) ? Math.Max(had, more) : more;
        }

        /// <summary>Whether a place on a tunnel's line lies under one of the streets that pass over it: within the street's half width, and a step of the line.</summary>
        static bool UnderAStreet(List<OsmStreetPass> over, Vector2 q)
        {
            if (over == null) return false;
            foreach (OsmStreetPass pass in over)
            {
                double reach = pass.OtherHalfWidth + Step;
                if (Vector2.DistanceSquared(pass.At, q) <= reach * reach) return true;
            }

            return false;
        }

        static (long, long) Key(Vector2 p) => ((long)Math.Round(p.X * 8.0), (long)Math.Round(p.Y * 8.0));
    }
}
