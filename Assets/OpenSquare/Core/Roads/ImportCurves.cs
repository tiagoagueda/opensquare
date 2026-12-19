using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The curve limits a city import keeps to (issue #1123). A road that exists
    /// is not refused as the road tool would refuse a new one:
    /// <list type="bullet">
    /// <item>its radius is read over a length of road (<see cref="Window"/>), the arc
    /// the street really makes, not from a kink between two closely spaced OSM points;</item>
    /// <item>a ramp (<c>motorway_link</c>, <c>trunk_link</c>) is designed for its own
    /// speed, not held to the main road's curve limit;</item>
    /// <item>a road a little tighter than its class allows at its speed is signed
    /// slower (<see cref="FittedLimitKmh"/>), and only a curve no car could drive is refused.</item>
    /// </list>
    /// Free of Unity; the road editor and <c>ImportStreetsCommand</c> call it. Every
    /// sum runs in a fixed order, in doubles, measured from the line's first point,
    /// so a road far from the map's centre reads the same as one near it.
    /// </summary>
    public static class ImportCurves
    {
        /// <summary>The length of road a radius is read over, metres: 20 m each side of the point.</summary>
        public const float Window = 40f;

        /// <summary>Speed limits an import signs are whole steps of this, km/h.</summary>
        public const float SpeedStepKmh = 5f;

        /// <summary>
        /// Tighter than this, metres, a curve as built folds on itself (a cusp between two
        /// OSM points): it is refused, and the import lays straight pieces along the OSM line.
        /// </summary>
        public const float FoldRadius = 1f;

        /// <summary>Whether an OSM <c>highway</c> is a ramp (<c>*_link</c>).</summary>
        public static bool IsRamp(string highway) => highway != null && highway.EndsWith("_link", StringComparison.Ordinal);

        /// <summary>
        /// The least radius an imported road of this class keeps to, signed at
        /// <paramref name="limitKmh"/> (0 for none), metres: a ramp's from its own speed
        /// (R = V² / (127 (e + f)), <see cref="RoadCurves.RadiusFor"/>), any other road's
        /// as the road tool's (<see cref="RoadCurves.MinRadius(RoadClass, float, bool)"/>).
        /// </summary>
        public static float LeastRadius(RoadClass roadClass, float limitKmh, bool ramp) =>
            ramp ? RoadCurves.RadiusFor(RoadCurves.DesignSpeedKmh(roadClass, limitKmh)) : RoadCurves.MinRadius(roadClass, limitKmh);

        /// <summary>True when an imported road of this class may not be built with a curve of this radius at this limit.</summary>
        public static bool Refuses(RoadClass roadClass, float radius, float limitKmh, bool ramp) =>
            RoadCurves.Strict(roadClass) && !(radius >= LeastRadius(roadClass, limitKmh, ramp));

        /// <summary>
        /// The highest speed, km/h, whose least radius (<see cref="LeastRadius"/>) is no more than
        /// <paramref name="radius"/>, up to the class's design speed; 0 for no radius at all.
        /// </summary>
        public static float SpeedForRadiusKmh(RoadClass roadClass, float radius, bool ramp)
        {
            float design = RoadCurves.DesignSpeedKmh(roadClass);
            if (float.IsNaN(radius) || radius <= 0f) return 0f;
            if (radius >= LeastRadius(roadClass, design, ramp)) return design;
            double lo = 0.0, hi = design;
            for (int i = 0; i < 48; i++)
            {
                double mid = (lo + hi) * 0.5;
                if (LeastRadius(roadClass, (float)mid, ramp) <= radius) lo = mid;
                else hi = mid;
            }

            return (float)lo;
        }

        /// <summary>
        /// The speed limit, km/h, an imported road signed at <paramref name="limitKmh"/> is built
        /// with for a curve of <paramref name="radius"/>: its own when the curve allows it (or its
        /// class may curve tighter, and traffic slows there); else the fastest whole
        /// <see cref="SpeedStepKmh"/> the curve allows; 0 when that would be under
        /// <see cref="RoadCurves.MinAdvisedSpeedKmh"/>, a curve no car could drive, which is refused.
        /// </summary>
        public static float FittedLimitKmh(RoadClass roadClass, float limitKmh, float radius, bool ramp)
        {
            if (!Refuses(roadClass, radius, limitKmh, ramp)) return limitKmh;
            float speed = (float)Math.Floor(SpeedForRadiusKmh(roadClass, radius, ramp) / SpeedStepKmh) * SpeedStepKmh;
            if (limitKmh > 0f) speed = Math.Min(speed, limitKmh);
            return speed < RoadCurves.MinAdvisedSpeedKmh ? 0f : speed;
        }

        /// <summary>
        /// The tightest radius of a road along a polyline between <paramref name="from"/> and
        /// <paramref name="to"/> metres along it, read over <paramref name="window"/> metres of
        /// road: at each point of the line in that stretch, the circle through it and the road
        /// about half a window before and after (the mapped point nearest there, when one lies
        /// within a quarter window of it, as mapped points lie on the road and the lines between
        /// them cut its corners; clamped to the line's ends). A true arc reads its own radius; a
        /// kink of angle θ reads about window / (2θ), not the few metres the kink alone would give.
        /// Infinity for a straight line.
        /// </summary>
        public static float RoadRadius(IReadOnlyList<Vector2> line, float from, float to, float window = Window)
        {
            if (line == null || line.Count < 3) return float.PositiveInfinity;
            int n = line.Count;
            var along = new double[n];
            for (int i = 1; i < n; i++) along[i] = along[i - 1] + Distance(line, i - 1, i);
            double half = window * 0.5, least = double.PositiveInfinity;
            for (int i = 1; i < n - 1; i++)
            {
                double s = along[i];
                if (s < from - 1e-3 || s > to + 1e-3) continue;
                Outer(line, along, i, -half, out double ax, out double az);
                Outer(line, along, i, half, out double cx, out double cz);
                double bx = (double)line[i].X - line[0].X, bz = (double)line[i].Y - line[0].Y;
                least = Math.Min(least, Circumradius(ax, az, bx, bz, cx, cz));
            }

            return (float)least;
        }

        /// <summary>
        /// The road <paramref name="offset"/> metres along from point <paramref name="i"/> (clamped to the
        /// line's ends): the mapped point nearest that place when one lies within a quarter of the offset, else on the line.
        /// </summary>
        static void Outer(IReadOnlyList<Vector2> line, double[] along, int i, double offset, out double x, out double z)
        {
            int n = line.Count;
            double target = Math.Max(0.0, Math.Min(along[n - 1], along[i] + offset)), reach = Math.Abs(offset) * 0.25;
            int best = -1;
            double bestGap = double.PositiveInfinity;
            for (int j = offset < 0 ? i - 1 : i + 1; j >= 0 && j < n; j += offset < 0 ? -1 : 1)
            {
                double gap = Math.Abs(along[j] - target);
                if (gap < bestGap)
                {
                    bestGap = gap;
                    best = j;
                }

                if (offset < 0 ? along[j] < target - reach : along[j] > target + reach) break;
            }

            if (best >= 0 && bestGap <= reach)
            {
                x = (double)line[best].X - line[0].X;
                z = (double)line[best].Y - line[0].Y;
                return;
            }

            At(line, along, target, out x, out z);
        }

        /// <summary>
        /// The tightest radius of a cubic Bézier on the ground plan, metres (the circle through each
        /// three neighbouring samples), measured from its first point in doubles; infinity for a line.
        /// </summary>
        public static float BezierRadius(Vector2 a, Vector2 b, Vector2 c, Vector2 d, int samples = 32)
        {
            double bx = b.X - (double)a.X, bz = b.Y - (double)a.Y, cx = c.X - (double)a.X, cz = c.Y - (double)a.Y;
            double dx = d.X - (double)a.X, dz = d.Y - (double)a.Y;
            double least = double.PositiveInfinity;
            double px = 0, pz = 0, qx = 0, qz = 0;
            for (int i = 0; i <= samples; i++)
            {
                double t = (double)i / samples, u = 1.0 - t;
                double w1 = 3 * u * u * t, w2 = 3 * u * t * t, w3 = t * t * t;
                double x = w1 * bx + w2 * cx + w3 * dx, z = w1 * bz + w2 * cz + w3 * dz;
                if (i >= 2) least = Math.Min(least, Circumradius(px, pz, qx, qz, x, z));
                px = qx;
                pz = qz;
                qx = x;
                qz = z;
            }

            return (float)least;
        }

        /// <summary>The radius of the circle through three points; infinity when they lie on a line.</summary>
        public static double Circumradius(double ax, double az, double bx, double bz, double cx, double cz)
        {
            double ab = Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
            double bc = Math.Sqrt((cx - bx) * (cx - bx) + (cz - bz) * (cz - bz));
            double ca = Math.Sqrt((ax - cx) * (ax - cx) + (az - cz) * (az - cz));
            double twiceArea = Math.Abs((bx - ax) * (cz - az) - (bz - az) * (cx - ax));
            double longest = Math.Max(ab, Math.Max(bc, ca));
            // Collinear within a micrometre over the longest side: a straight line.
            if (twiceArea <= 1e-6 * longest) return double.PositiveInfinity;
            return ab * bc * ca / (2.0 * twiceArea);
        }

        static double Distance(IReadOnlyList<Vector2> line, int i, int j)
        {
            double x = (double)line[j].X - line[i].X, z = (double)line[j].Y - line[i].Y;
            return Math.Sqrt(x * x + z * z);
        }

        /// <summary>The point <paramref name="s"/> metres along the line, measured from its first point.</summary>
        static void At(IReadOnlyList<Vector2> line, double[] along, double s, out double x, out double z)
        {
            int n = line.Count;
            int i = 1;
            while (i < n - 1 && along[i] < s) i++;
            double span = along[i] - along[i - 1];
            double t = span > 1e-9 ? Math.Max(0.0, Math.Min(1.0, (s - along[i - 1]) / span)) : 0.0;
            double x0 = (double)line[i - 1].X - line[0].X, z0 = (double)line[i - 1].Y - line[0].Y;
            double x1 = (double)line[i].X - line[0].X, z1 = (double)line[i].Y - line[0].Y;
            x = x0 + (x1 - x0) * t;
            z = z0 + (z1 - z0) * t;
        }

        // ---------------------------------------------------------------- railways (issue #1116)

        /// <summary>The longest piece of track, metres, between two junctions that is read as a turnout's (issue #1116).</summary>
        public const float TurnoutLength = 40f;

        /// <summary>
        /// The least radius an imported piece of track keeps to at <paramref name="speed"/> m/s, metres
        /// (issue #1116). Open line at its speed keeps to its kind's least radius, as the track tool does.
        /// Track slower than that radius needs (a station, yard or siding at its service speed,
        /// <see cref="OpenSquare.Core.Rail.RailRules.TrackSpeed"/>, or a line signed slow through a town)
        /// curves as tight as its speed allows, R = 11.8 V² / (cant + cant deficiency), but never tighter
        /// than its kind's service radius (<see cref="OpenSquare.Core.Rail.RailRules.ServiceMinRadius"/>).
        /// </summary>
        public static float RailLeastRadius(OpenSquare.Core.Rail.RailRules rules, OpenSquare.Core.Rail.RailKind kind, float speed, int gaugeMm)
        {
            float open = rules.MinCurveRadius(kind, 0f, gaugeMm);
            float service = rules.ServiceMinRadius(kind, gaugeMm);
            OpenSquare.Core.Rail.RailKindRules k = rules.Kind(kind);
            float kmh = Math.Max(0f, speed) * 3.6f;
            float needs = 11.8f * kmh * kmh / Math.Max(1, k.MaxCantMm + k.MaxCantDeficiencyMm);
            return Math.Min(open, Math.Max(service, needs));
        }

        /// <summary>
        /// The mean radius of a curve (<see cref="OpenSquare.Core.Rail.RailBends.AverageRadius"/>): its length over the turn
        /// between its ends' directions, metres; infinity for a straight one. A turnout's short piece is
        /// judged by it (issue #1116): its few OSM points make a kink the fitted curve reads as a few metres' radius.
        /// </summary>
        public static float MeanRadius(Vector2 a, Vector2 b, Vector2 c, Vector2 d, int samples = 16)
        {
            Vector2 start = b - a, end = d - c;
            if (start.LengthSquared() < 1e-9f) start = d - a;
            if (end.LengthSquared() < 1e-9f) end = d - a;
            if (start.LengthSquared() < 1e-9f || end.LengthSquared() < 1e-9f) return float.PositiveInfinity;
            double cos = Math.Max(-1.0, Math.Min(1.0, Vector2.Dot(Vector2.Normalize(start), Vector2.Normalize(end))));
            float turn = (float)(Math.Acos(cos) * 180.0 / Math.PI);
            double length = 0.0;
            Vector2 previous = a;
            for (int i = 1; i <= samples; i++)
            {
                float t = i / (float)samples, u = 1f - t;
                Vector2 p = u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
                length += Vector2.Distance(previous, p);
                previous = p;
            }

            return OpenSquare.Core.Rail.RailBends.AverageRadius((float)length, turn);
        }
    }
}
