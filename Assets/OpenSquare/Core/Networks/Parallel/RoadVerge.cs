using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Networks.Parallel
{
    /// <summary>
    /// One stretch of road as following it sees it (issues #696, #704): its
    /// centre line, half its width, and whether the outer strip on each side
    /// is a pavement. Left and right are looking from the curve's start.
    /// </summary>
    public readonly struct RoadStretch
    {
        public readonly ulong Id;
        public readonly PlanarCubic Curve;
        public readonly double HalfWidth;
        public readonly bool PavementLeft, PavementRight;

        public RoadStretch(ulong id, PlanarCubic curve, double halfWidth, bool pavementLeft, bool pavementRight)
        {
            Id = id;
            Curve = curve;
            HalfWidth = halfWidth;
            PavementLeft = pavementLeft;
            PavementRight = pavementRight;
        }

        /// <summary>The same stretch travelled the other way: left and right swap.</summary>
        public RoadStretch Reversed() => new RoadStretch(Id, Curve.Reversed(), HalfWidth, PavementRight, PavementLeft);

        public bool Pavement(bool right) => right ? PavementRight : PavementLeft;
    }

    /// <summary>Where something that follows a road stands beside it, and the spans of a line laid there. Pure.</summary>
    public static class RoadVerge
    {
        /// <summary>How far beyond a road's edge a click or the cursor still means that road, metres.</summary>
        public const double Reach = 6.0;

        /// <summary>How far inside the edge of a pavement poles and street furniture stand: the back of the footway.</summary>
        public const double PavementInset = 0.6;

        /// <summary>How far outside the edge of a road with no pavement on that side.</summary>
        public const double VergeClearance = 1.5;

        /// <summary>How far outside the edge a buried line runs, pavement or not.</summary>
        public const double BuriedClearance = 1.0;

        /// <summary>Longest span of a followed line, a little under <see cref="ParallelLayout.DefaultSpan"/> so that the build cuts none in two.</summary>
        public const double MaxSpan = ParallelLayout.DefaultSpan - 0.5;

        /// <summary>Shortest span kept where the path allows: above the shortest line the game builds.</summary>
        public const double MinSpan = 5.0;

        /// <summary>A turn sharper than this, radians, gets a pole of its own.</summary>
        const double Corner = 20.0 * Math.PI / 180.0;

        /// <summary>Distance from a road's centre line to a pole, a prop or a buried line that follows it, metres.</summary>
        public static double Offset(double halfWidth, bool pavement, bool buried) =>
            buried ? halfWidth + BuriedClearance
            : pavement ? Math.Max(0.0, halfWidth - PavementInset)
            : halfWidth + VergeClearance;

        /// <summary>
        /// The joints of a line laid along <paramref name="path"/>: spans at most
        /// <paramref name="maxSpan"/> long that stray at most <paramref name="sagitta"/>
        /// from it, a joint at each sharp corner, and short pieces of the path
        /// merged, so that no pole stands on top of another.
        /// </summary>
        public static List<PlanarPoint> Spans(IReadOnlyList<PlanarCubic> path, double maxSpan = MaxSpan,
            double sagitta = ParallelLayout.SpanSagitta, double minSpan = MinSpan)
        {
            var joints = new List<PlanarPoint>();
            if (path == null || path.Count == 0) return joints;
            var lengths = new double[path.Count];
            var corners = new List<double> { 0.0 };
            double total = 0.0;
            for (int i = 0; i < path.Count; i++)
            {
                if (i > 0 && PlanarPoint.Dot(path[i - 1].Direction(1.0), path[i].Direction(0.0)) < Math.Cos(Corner)) corners.Add(total);
                lengths[i] = path[i].Length();
                total += lengths[i];
            }

            corners.Add(total);

            // The path as sampled points with their distance along it: the fit of a span is tried many times over, every frame.
            const int samples = 32;
            var along = new double[path.Count * samples + 1];
            var points = new PlanarPoint[along.Length];
            points[0] = path[0].A;
            double before = 0.0;
            for (int i = 0; i < path.Count; i++)
            {
                double chords = 0.0;
                int first = i * samples;
                PlanarPoint last = path[i].A;
                for (int k = 1; k <= samples; k++)
                {
                    PlanarPoint p = path[i].Position(k / (double)samples);
                    chords += PlanarPoint.Distance(last, p);
                    along[first + k] = chords;
                    points[first + k] = last = p;
                }

                double scale = chords > 1e-9 ? lengths[i] / chords : 0.0;
                for (int k = 1; k <= samples; k++) along[first + k] = before + along[first + k] * scale;
                before += lengths[i];
            }

            PlanarPoint Sampled(double s)
            {
                int i = Array.BinarySearch(along, s);
                if (i >= 0) return points[i];
                i = ~i;
                if (i <= 0) return points[0];
                if (i >= along.Length) return points[points.Length - 1];
                double gap = along[i] - along[i - 1];
                return PlanarPoint.Lerp(points[i - 1], points[i], gap > 1e-12 ? (s - along[i - 1]) / gap : 1.0);
            }

            PlanarPoint At(double s)
            {
                for (int i = 0; i < path.Count; i++)
                {
                    if (s <= lengths[i] || i == path.Count - 1) return path[i].Position(path[i].TAtDistance(s));
                    s -= lengths[i];
                }

                return path[path.Count - 1].D;
            }

            bool Fits(double from, double to)
            {
                PlanarPoint a = Sampled(from), b = Sampled(to);
                for (int k = 1; k < 16; k++)
                {
                    if (PlanarPath.DistanceToSegment(Sampled(from + (to - from) * k / 16.0), a, b) > sagitta) return false;
                }

                return true;
            }

            joints.Add(At(0.0));
            double done = 0.0;
            for (int c = 1; c < corners.Count; c++)
            {
                double end = corners[c];
                // A corner too near the last joint, or the next too near the end, gets no pole of its own.
                if (c < corners.Count - 1 && (end - done < minSpan || total - end < minSpan)) continue;
                while (end - done > 1e-6)
                {
                    double left = end - done;
                    double step = left;
                    if (left > maxSpan || !Fits(done, end))
                    {
                        double low = minSpan, high = Math.Min(maxSpan, left - minSpan);
                        if (high <= low)
                        {
                            step = left > maxSpan || left >= 2.0 * minSpan ? left * 0.5 : left;
                        }
                        else if (Fits(done, done + high))
                        {
                            step = high;
                        }
                        else
                        {
                            for (int k = 0; k < 20; k++)
                            {
                                double mid = (low + high) * 0.5;
                                if (Fits(done, done + mid)) low = mid;
                                else high = mid;
                            }

                            step = low;
                        }
                    }

                    done = step >= left - 1e-6 ? end : done + step;
                    joints.Add(At(done));
                }
            }

            return joints;
        }

        /// <summary>The spans between joints as the straight pieces of a path, what the build command takes.</summary>
        public static List<PlanarCubic> Lines(IReadOnlyList<PlanarPoint> joints)
        {
            var lines = new List<PlanarCubic>();
            for (int i = 1; i < joints.Count; i++) lines.Add(PlanarCubic.Line(joints[i - 1], joints[i]));
            return lines;
        }

        /// <summary>
        /// Appends <paramref name="next"/> to a path beside a road: where the two
        /// cross (the inside of a corner) both are cut there, and where they leave
        /// a gap (the outside) a straight piece bridges it.
        /// </summary>
        public static void Join(List<PlanarCubic> path, List<PlanarCubic> next)
        {
            if (next.Count == 0) return;
            if (path.Count == 0)
            {
                path.AddRange(next);
                return;
            }

            if (PlanarPoint.Distance(path[path.Count - 1].D, next[0].A) <= 0.05)
            {
                path.AddRange(next);
                return;
            }

            // From the joint outwards, the first pieces that cross.
            for (int i = path.Count - 1; i >= Math.Max(0, path.Count - 4); i--)
            {
                for (int j = 0; j < Math.Min(4, next.Count); j++)
                {
                    if (!Crossing(path[i], next[j], out double ta, out double tb)) continue;
                    PlanarCubic head = path[i].Sub(0.0, ta);
                    PlanarCubic tail = next[j].Sub(tb, 1.0);
                    path.RemoveRange(i, path.Count - i);
                    path.Add(head);
                    path.Add(new PlanarCubic(head.D, tail.B, tail.C, tail.D));
                    for (int k = j + 1; k < next.Count; k++) path.Add(next[k]);
                    return;
                }
            }

            path.Add(PlanarCubic.Line(path[path.Count - 1].D, next[0].A));
            path.AddRange(next);
        }

        static bool Crossing(in PlanarCubic a, in PlanarCubic b, out double ta, out double tb)
        {
            const int n = 48;
            PlanarPoint p0 = a.A;
            for (int i = 1; i <= n; i++)
            {
                PlanarPoint p1 = a.Position(i / (double)n);
                PlanarPoint q0 = b.A;
                for (int j = 1; j <= n; j++)
                {
                    PlanarPoint q1 = b.Position(j / (double)n);
                    PlanarPoint r = p1 - p0, s = q1 - q0;
                    double d = PlanarPoint.Cross(r, s);
                    if (Math.Abs(d) > 1e-12)
                    {
                        double u = PlanarPoint.Cross(q0 - p0, s) / d;
                        double v = PlanarPoint.Cross(q0 - p0, r) / d;
                        if (u >= 0.0 && u <= 1.0 && v >= 0.0 && v <= 1.0)
                        {
                            ta = (i - 1 + u) / n;
                            tb = (j - 1 + v) / n;
                            return true;
                        }
                    }

                    q0 = q1;
                }

                p0 = p1;
            }

            ta = tb = 0.0;
            return false;
        }
    }
}
