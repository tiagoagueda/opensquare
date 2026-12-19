// Tram curves round street corners (#1258): the tightest curve and steepest grade by gauge, the corner's curve sized by
// radius, and the swept path of a tram's body on a curve. OpenSquare's own (MIT). Free of Unity.

using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Tram track round a street corner (#1258). A tram corner's curve is sized by
    /// radius, not by the junction's room: the largest the corner fits (its swept
    /// path clear of the kerb corners inside the turn), never below the tightest
    /// curve its track may be laid to (<see cref="MinRadius"/>) and never above
    /// <see cref="MaxCornerRadius"/>. Its ends move back up the arms as far as that
    /// radius needs, so the curve may cross the opposite lanes. The tightest curve
    /// and the steepest grade depend on the gauge (900 mm Lisbon cars take
    /// about 10 m and 13.8 %); a vehicle's own tightest curve is its asset's
    /// <c>min_curve_radius_m</c>. Pure geometry in metres on the ground plane.
    /// </summary>
    public static class TramCurves
    {
        /// <summary>The tightest curve street tram track is laid to where its gauge has no figure of its own, metres (Citadis and Flexity 2 depot figure, 18 m).</summary>
        public const float DefaultMinRadius = 18f;

        /// <summary>The largest a corner's curve is made, metres: light rail's least radius on the open line (<see cref="RailRules"/>), wide enough for any tram.</summary>
        public const float MaxCornerRadius = 25f;

        /// <summary>
        /// How far a kerb corner inside a turn must stay from the track's centre line, metres:
        /// half a 2.65 m tram, the little its middle swings in, and a margin (#1258).
        /// </summary>
        public const float CornerClearance = 1.6f;

        // ---------------------------------------------------------------- limits by gauge

        /// <summary>
        /// The tightest curve and steepest grade of street track by gauge (#1258), a small lookup
        /// the gauges work (#1260) may fill with <see cref="SetGauge"/>. A grade of 0 leaves the
        /// line's kind's own (light rail 6 %): steel-wheeled trams in general keep that unless the
        /// gauge's hill lines climb more.
        /// </summary>
        static readonly Dictionary<int, (float radius, float grade)> s_Gauges = Defaults();

        static Dictionary<int, (float radius, float grade)> Defaults() => new Dictionary<int, (float radius, float grade)>
        {
            // Lisbon's two-axle cars round R. Vítor Cordon on a ~10.5 m curve and climb 13.8 % (Calçada de São Francisco).
            [RailRules.LisbonGaugeMm] = (10f, 0.14f),
            // Zürich's metre-gauge network: 14.5 m (VBZ network access conditions, 2024).
            [RailRules.MetreGaugeMm] = (14.5f, 0f),
        };

        /// <summary>The tightest curve tram track of <paramref name="gaugeMm"/> is laid to in a street, metres.</summary>
        public static float MinRadius(int gaugeMm) =>
            gaugeMm > 0 && s_Gauges.TryGetValue(gaugeMm, out var g) && g.radius > 0f ? g.radius : DefaultMinRadius;

        /// <summary>The steepest grade light-rail track of <paramref name="gaugeMm"/> climbs: the gauge's own where it has one above the kind's <paramref name="kindMaxGrade"/>.</summary>
        public static float MaxGrade(int gaugeMm, float kindMaxGrade) =>
            gaugeMm > 0 && s_Gauges.TryGetValue(gaugeMm, out var g) && g.grade > kindMaxGrade ? g.grade : kindMaxGrade;

        /// <summary>Sets a gauge's tightest street curve (metres, 0 for the default) and steepest grade (a share, 0 for the kind's).</summary>
        public static void SetGauge(int gaugeMm, float minRadius, float maxGrade)
        {
            if (gaugeMm <= 0) return;
            s_Gauges[gaugeMm] = (Math.Max(0f, minRadius), Math.Max(0f, maxGrade));
        }

        /// <summary>Back to the built-in figures (tests, a new ruleset).</summary>
        public static void ResetGauges()
        {
            s_Gauges.Clear();
            foreach (KeyValuePair<int, (float radius, float grade)> g in Defaults()) s_Gauges[g.Key] = g.Value;
        }

        // ---------------------------------------------------------------- vehicles

        /// <summary>
        /// Whether a vehicle whose tightest curve is <paramref name="vehicleMinRadius"/> (0 for one
        /// that does not say) takes a curve of <paramref name="curveRadius"/>, with
        /// <see cref="RailBends.RadiusTolerance"/>'s slack.
        /// </summary>
        public static bool Fits(float curveRadius, float vehicleMinRadius) =>
            vehicleMinRadius <= 0f || float.IsInfinity(curveRadius) || RailBends.WideEnough(curveRadius, vehicleMinRadius);

        /// <summary>
        /// How far the outer front corner of a rigid car swings out beyond its side on a curve of
        /// <paramref name="radius"/> (track centre), metres: a car <paramref name="length"/> long and
        /// <paramref name="width"/> wide whose axles or bogie centres are <paramref name="wheelbase"/>
        /// apart, centred between them. The Lisbon two-axle car (8.385 m, 1.981 m, 2.378 m): 0.61 m at 12 m.
        /// </summary>
        public static float OuterSwing(float radius, float length, float wheelbase, float width)
        {
            if (radius <= 0f || float.IsInfinity(radius)) return 0f;
            double a = Math.Min(wheelbase * 0.5, radius * 0.999);
            double chord = Math.Sqrt(radius * (double)radius - a * a);
            double half = width * 0.5;
            double corner = Math.Sqrt(length * 0.5 * length * 0.5 + (chord + half) * (chord + half));
            return (float)Math.Max(0.0, corner - (radius + half));
        }

        /// <summary>How far the middle of a rigid car's inner side swings in towards the curve's centre, metres: R - √(R² - (wheelbase / 2)²).</summary>
        public static float InnerSwing(float radius, float wheelbase)
        {
            if (radius <= 0f || float.IsInfinity(radius)) return 0f;
            double a = Math.Min(wheelbase * 0.5, radius * 0.999);
            return (float)(radius - Math.Sqrt(radius * (double)radius - a * a));
        }

        // ---------------------------------------------------------------- the corner's curve

        /// <summary>
        /// The circle of <paramref name="radius"/> tangent to two track lines: one through
        /// <paramref name="pointA"/> running up its arm along <paramref name="awayA"/>, one through
        /// <paramref name="pointB"/> along <paramref name="awayB"/> (unit vectors, away from the
        /// corner). Its centre lies between the arms; the tangent points up each arm. False when
        /// the lines are parallel.
        /// </summary>
        public static bool Circle(Vector2 pointA, Vector2 awayA, Vector2 pointB, Vector2 awayB, float radius,
            out Vector2 centre, out Vector2 tangentA, out Vector2 tangentB)
        {
            centre = tangentA = tangentB = default;
            float cross = awayA.X * awayB.Y - awayA.Y * awayB.X;
            if (Math.Abs(cross) < 1e-6f) return false;

            // Where the lines meet: pointA + awayA s = pointB + awayB u.
            Vector2 d = pointB - pointA;
            float s = (d.X * awayB.Y - d.Y * awayB.X) / cross;
            Vector2 meet = pointA + awayA * s;
            double phi = Math.Acos(Math.Clamp(Vector2.Dot(awayA, awayB), -1f, 1f)); // the angle between the arms
            Vector2 bisector = Vector2.Normalize(awayA + awayB);
            float along = (float)(radius / Math.Tan(phi * 0.5));
            centre = meet + bisector * (float)(radius / Math.Sin(phi * 0.5));
            tangentA = meet + awayA * along;
            tangentB = meet + awayB * along;
            return true;
        }

        /// <summary>
        /// How far <paramref name="obstacle"/> (a kerb corner inside the turn) stays from the
        /// track's centre line round a curve of <paramref name="radius"/>, metres, positive on the
        /// inside of the curve, negative where the track passes inside it.
        /// </summary>
        public static float Clearance(Vector2 pointA, Vector2 awayA, Vector2 pointB, Vector2 awayB, float radius, Vector2 obstacle)
        {
            if (!Circle(pointA, awayA, pointB, awayB, radius, out Vector2 c, out Vector2 ta, out Vector2 tb))
            {
                return float.PositiveInfinity;
            }

            Vector2 v = obstacle - c, a = ta - c, b = tb - c;
            float ab = Cross(a, b);
            bool inArc = Cross(a, v) * ab >= 0f && Cross(v, b) * ab >= 0f && Vector2.Dot(v, a + b) > 0f;
            if (inArc) return radius - v.Length();

            // Beyond a tangent point the track runs straight up its arm: the obstacle's distance from that line, towards the curve's centre.
            if (Vector2.Dot(obstacle - ta, awayA) >= 0f && Vector2.Dot(obstacle - ta, awayA) >= Vector2.Dot(obstacle - tb, awayB))
            {
                return Vector2.Dot(obstacle - ta, Vector2.Normalize(c - ta));
            }

            if (Vector2.Dot(obstacle - tb, awayB) >= 0f)
            {
                return Vector2.Dot(obstacle - tb, Vector2.Normalize(c - tb));
            }

            return radius - v.Length();
        }

        /// <summary>
        /// The radius of a tram corner's curve (#1258): the largest from <paramref name="least"/>
        /// to <paramref name="most"/> whose track keeps <paramref name="clearance"/> from every kerb
        /// corner inside the turn (<paramref name="obstacles"/>); <paramref name="least"/> when not
        /// even that does (the track's tightest curve wins over the kerb; the swept-path check
        /// then says so). A larger curve cuts the corner closer, so the clearance falls as it grows.
        /// </summary>
        public static float CornerRadius(Vector2 pointA, Vector2 awayA, Vector2 pointB, Vector2 awayB,
            IReadOnlyList<Vector2> obstacles, float clearance, float least, float most)
        {
            if (most <= least) return least;
            bool Clear(float r)
            {
                if (obstacles == null) return true;
                foreach (Vector2 k in obstacles)
                {
                    if (Clearance(pointA, awayA, pointB, awayB, r, k) < clearance) return false;
                }

                return true;
            }

            if (Clear(most)) return most;
            if (!Clear(least)) return least;
            float lo = least, hi = most;
            for (int i = 0; i < 24; i++)
            {
                float mid = 0.5f * (lo + hi);
                if (Clear(mid)) lo = mid;
                else hi = mid;
            }

            return lo;
        }

        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    }
}
