using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// How a real structure that is longer than the map fits it (issue #1110): a
    /// bridge's approach viaduct nearly a kilometre long on a map 500 m across. It
    /// stands on every map its decks run onto, not only the one its centre is on,
    /// and its decks are built only as far as the map goes: each deck line is cut
    /// where it leaves the map, and an end cut there joins nothing (the streets
    /// imported from OpenStreetMap are cut at the same edge). Free of Unity.
    /// </summary>
    public static class LandmarkMapFit
    {
        /// <summary>How far inside the map's edge a deck is cut, metres: the road editor builds nothing that touches the edge.</summary>
        public const double EdgeInset = 1.0;

        /// <summary>How much of a deck must lie on the map for the structure to stand there when its centre does not, metres.</summary>
        public const double LeastDeckOnMap = 30.0;

        /// <summary>
        /// Whether a deck of <paramref name="asset"/>, placed at (<paramref name="x"/>, <paramref name="z"/>)
        /// turned <paramref name="yawDegrees"/>, runs at least <see cref="LeastDeckOnMap"/> onto a map
        /// <paramref name="width"/> by <paramref name="length"/> metres centred on the origin.
        /// Road, railway and path decks count; utility lines and monorails do not.
        /// </summary>
        public static bool DeckOnMap(AssetDefinition asset, double x, double z, double yawDegrees, double width, double length)
        {
            if (asset?.Decks == null) return false;
            double hx = width / 2 - EdgeInset, hz = length / 2 - EdgeInset;
            if (hx <= 0 || hz <= 0) return false;
            for (int d = 0; d < asset.Decks.Count && d < StructureDeck.MaxDecks; d++)
            {
                StructureDeck deck = asset.Decks[d];
                if (deck.Network == DeckNetwork.Utility || deck.Network == DeckNetwork.Monorail || deck.Line.Count < 2) continue;
                bool joinStart = true, joinEnd = true;
                List<(double X, double Y, double Z)> inside = ClipToMap(deck.Place(x, z, yawDegrees, 0), -hx, -hz, hx, hz, ref joinStart, ref joinEnd);
                if (LengthXZ(inside) >= LeastDeckOnMap) return true;
            }

            return false;
        }

        /// <summary>
        /// The part of a placed deck line inside the rectangle (<paramref name="minX"/>, <paramref name="minZ"/>)
        /// to (<paramref name="maxX"/>, <paramref name="maxZ"/>): the line itself when it lies inside, else its
        /// longest run inside (the first of equal ones), cut at the edges with its height taken along. An end
        /// cut off no longer joins (<paramref name="joinStart"/>, <paramref name="joinEnd"/> set false). Empty
        /// when no run of two points is inside.
        /// </summary>
        public static List<(double X, double Y, double Z)> ClipToMap(List<(double X, double Y, double Z)> points,
            double minX, double minZ, double maxX, double maxZ, ref bool joinStart, ref bool joinEnd)
        {
            var empty = new List<(double X, double Y, double Z)>();
            if (points == null || points.Count < 2) return empty;
            bool all = true;
            foreach ((double X, double Y, double Z) p in points)
            {
                if (!Inside(p, minX, minZ, maxX, maxZ))
                {
                    all = false;
                    break;
                }
            }

            if (all) return points;

            List<(double X, double Y, double Z)> best = empty;
            bool bestFromStart = false, bestToEnd = false;
            double bestLength = 0;
            List<(double X, double Y, double Z)> run = null;
            bool runFromStart = false;
            for (int i = 1; i < points.Count; i++)
            {
                (double X, double Y, double Z) q = points[i - 1], p = points[i];
                if (!Clip(q, p, minX, minZ, maxX, maxZ, out double t0, out double t1))
                {
                    Close(ref run, false);
                    continue;
                }

                if (run == null || t0 > 0)
                {
                    Close(ref run, false);
                    run = new List<(double X, double Y, double Z)> { Lerp(q, p, t0) };
                    runFromStart = i == 1 && t0 <= 0;
                }

                Add(run, Lerp(q, p, t1));
                if (t1 < 1) Close(ref run, false);
            }

            Close(ref run, true);
            if (best.Count < 2) return empty;
            if (!bestFromStart) joinStart = false;
            if (!bestToEnd) joinEnd = false;
            return best;

            void Close(ref List<(double X, double Y, double Z)> open, bool atEnd)
            {
                if (open == null) return;
                double l = LengthXZ(open);
                if (open.Count >= 2 && l > bestLength + 1e-9)
                {
                    best = open;
                    bestLength = l;
                    bestFromStart = runFromStart;
                    bestToEnd = atEnd;
                }

                open = null;
            }
        }

        /// <summary>The length of a line across the ground, metres.</summary>
        public static double LengthXZ(List<(double X, double Y, double Z)> line)
        {
            double length = 0;
            if (line == null) return length;
            for (int i = 1; i < line.Count; i++)
            {
                double dx = line[i].X - line[i - 1].X, dz = line[i].Z - line[i - 1].Z;
                length += Math.Sqrt(dx * dx + dz * dz);
            }

            return length;
        }

        static void Add(List<(double X, double Y, double Z)> run, (double X, double Y, double Z) p)
        {
            (double X, double Y, double Z) last = run[run.Count - 1];
            double dx = p.X - last.X, dz = p.Z - last.Z;
            // The deck's points keep the spacing its file must have; a cut too near the last point replaces it.
            if (Math.Sqrt(dx * dx + dz * dz) < StructureDeck.MinPointSpacing)
            {
                if (run.Count > 1) run[run.Count - 1] = p;
                return;
            }

            run.Add(p);
        }

        static bool Inside((double X, double Y, double Z) p, double minX, double minZ, double maxX, double maxZ) =>
            p.X >= minX && p.X <= maxX && p.Z >= minZ && p.Z <= maxZ;

        static (double X, double Y, double Z) Lerp((double X, double Y, double Z) a, (double X, double Y, double Z) b, double t) =>
            (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        /// <summary>Liang–Barsky: the part of q..p inside the rectangle, as fractions along it.</summary>
        static bool Clip((double X, double Y, double Z) q, (double X, double Y, double Z) p, double minX, double minZ, double maxX, double maxZ,
            out double t0, out double t1)
        {
            t0 = 0;
            t1 = 1;
            double dx = p.X - q.X, dz = p.Z - q.Z;
            double[] pp = { -dx, dx, -dz, dz };
            double[] qq = { q.X - minX, maxX - q.X, q.Z - minZ, maxZ - q.Z };
            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(pp[i]) < 1e-12)
                {
                    if (qq[i] < 0) return false;
                    continue;
                }

                double r = qq[i] / pp[i];
                if (pp[i] < 0) t0 = Math.Max(t0, r);
                else t1 = Math.Min(t1, r);
                if (t0 > t1) return false;
            }

            return t1 - t0 > 1e-9;
        }
    }
}
