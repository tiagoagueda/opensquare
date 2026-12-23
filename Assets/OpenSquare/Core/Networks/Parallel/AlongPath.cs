using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Networks.Parallel
{
    /// <summary>
    /// Copies placed along a curve or a kerb at regular spacing (issue #704):
    /// where each stands and its heading, spacing measured along the path. Pure.
    /// </summary>
    public static class AlongPath
    {
        /// <summary>One copy every <paramref name="spacing"/> metres from the start, headed along the path plus <paramref name="turn"/> degrees.</summary>
        public static List<(PlanarPoint point, double heading)> Row(IReadOnlyList<PlanarCubic> path, double spacing, double turn, int max)
        {
            var result = new List<(PlanarPoint, double)>();
            if (path == null || max <= 0 || !(spacing > 0.0)) return result;
            foreach ((PlanarPoint point, PlanarPoint direction) in PlanarPath.PointsAlong(path, spacing, 0.0, max))
            {
                result.Add((point, Wrap(ParallelLayout.Heading(direction) + turn)));
            }

            return result;
        }

        /// <summary>
        /// Pieces of a fence, wall or hedge (issue #703) end to end along the path,
        /// each on its own chord, its long side along it: the last ones overlap a
        /// little rather than leave a gap, as on a straight row.
        /// </summary>
        public static List<(PlanarPoint point, double heading)> Run(IReadOnlyList<PlanarCubic> path, double piece, double turn, int max)
        {
            var result = new List<(PlanarPoint, double)>();
            if (path == null || path.Count == 0 || max <= 0 || !(piece > 0.0)) return result;
            double length = PlanarPath.Length(path);
            if (length <= 1e-3) return result;
            int count = Math.Min(max, Math.Max(1, (int)Math.Ceiling(length / piece - 1e-3)));
            double step = count > 1 ? Math.Min(piece, (length - piece) / (count - 1)) : 0.0;
            double first = length < piece ? length * 0.5 : piece * 0.5;
            for (int i = 0; i < count; i++)
            {
                double middle = first + Math.Max(0.0, step) * i;
                PlanarPoint a = At(path, middle - piece * 0.5), b = At(path, middle + piece * 0.5);
                PlanarPoint chord = (b - a).Normalised(new PlanarPoint(0, 1));
                result.Add((PlanarPoint.Lerp(a, b, 0.5), Wrap(ParallelLayout.Heading(chord) - 90.0 + turn)));
            }

            return result;
        }

        static PlanarPoint At(IReadOnlyList<PlanarCubic> path, double distance)
        {
            for (int i = 0; i < path.Count; i++)
            {
                double length = path[i].Length();
                if (distance <= length || i == path.Count - 1) return path[i].Position(path[i].TAtDistance(distance));
                distance -= length;
            }

            return path[path.Count - 1].D;
        }

        static double Wrap(double degrees)
        {
            double d = degrees % 360.0;
            return d < 0.0 ? d + 360.0 : d;
        }
    }
}
