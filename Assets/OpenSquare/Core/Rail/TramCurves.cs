// Tram curves round street corners (#1258): the corner's curve sized by radius, the tightest street curve by gauge
// (the rules'), and the swept path of a tram's body on a curve. OpenSquare's own (MIT). Free of Unity.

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
    /// radius needs, so the curve may cross the opposite lanes. The track's tightest
    /// curve depends on its gauge (the rules', #1260); a vehicle's own tightest curve
    /// is its asset's <c>min_curve_radius_m</c>. Pure geometry in metres on the ground plane.
    /// </summary>
    public static class TramCurves
    {
        /// <summary>Central-rail (Translohr) track's gauge, mm (#1261).</summary>
        public const int CentralRailGaugeMm = CentralRail.GaugeMm;

        /// <summary>Central-rail (Translohr) track's tightest curve, metres (#1261).</summary>
        public const float CentralRailMinRadius = CentralRail.TightestCurveMetres;

        /// <summary>The tightest street curve when no rules are in play, metres (light rail's depot figure, 18 m).</summary>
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
        /// The tightest curve tram track of <paramref name="gaugeMm"/> is laid to round a street corner, metres: the
        /// rules' tightest light-rail curve off the open line (<see cref="RailRules.ServiceMinRadius"/>), which
        /// takes each gauge's own figure (#1260: narrow gauge turns tighter). Grades by gauge are the rules' too
        /// (<see cref="RailRules.MaxGradeOf"/>): no figures are kept here.
        /// </summary>
        public static float MinRadius(int gaugeMm)
        {
            // Central-rail (Translohr) track is stored as gauge 0 (#1261, #1307). It is not a narrow gauge: it takes its own
            // tightest curve (CentralRail's, 10.5 m).
            if (gaugeMm == CentralRailGaugeMm) return CentralRailMinRadius;

            RailRules rules = RailRules.Current;
            return rules != null ? rules.ServiceMinRadius(RailKind.LightRail, gaugeMm) : DefaultMinRadius;
        }

        // ---------------------------------------------------------------- speed

        /// <summary>The slowest a curve makes a tram run, m/s (#1258): 10 km/h, as Lisbon's cars round their tightest corners.</summary>
        public const float CreepSpeed = 10f / 3.6f;

        /// <summary>
        /// The speed a tram takes a curve in a street at, m/s (#1308), in a bend and in a junction turn alike: the
        /// tighter, the slower, √(a R) for the sideways push a level curve allows (<see cref="TramGaugeRules.LevelCurveSpeed"/>:
        /// 15 km/h at 25 m, 12 at 18 m, 10 at 12 m), never under <see cref="CreepSpeed"/> and never over the
        /// line's own <paramref name="lineSpeed"/>.
        /// </summary>
        public static float CurveSpeed(float radius, int gaugeMm, float lineSpeed) =>
            float.IsInfinity(radius) ? lineSpeed
            : Math.Min(lineSpeed, Math.Max(CreepSpeed, TramGaugeRules.LevelCurveSpeed(RailRules.Current, radius, gaugeMm)));

        // ---------------------------------------------------------------- the curve track is laid to

        /// <summary>The longest track between two turns that are the two halves of one corner, metres (#1272).</summary>
        public const float JoinedCornerLink = 2f;

        /// <summary>How far up a straight the curve at its end may begin, metres, and never past its middle: the other half is the next curve's.</summary>
        public const float CurveRoom = 10f;

        /// <summary>How much closer to the corner inside the turn than drawn the laid curve may pass, metres: no more than a mapped street is off the real one.</summary>
        const float CornerSlack = 1f;

        /// <summary>A turn of less than this does not bend the track, only shifts it, radians (about 3°).</summary>
        const float LeastBend = 0.05f;

        /// <summary>The radius of a curve tighter than its track is laid to counts for nothing: this is as straight as makes no difference, metres.</summary>
        const float Straight = 1000f;

        /// <summary>
        /// The radius the track of a turn is laid to (#1272): the widest arc from the line it comes in by (through
        /// <paramref name="from"/>, running <paramref name="inWay"/>) to the one it leaves by (through <paramref name="to"/>,
        /// running <paramref name="outWay"/>). The turn is drawn as one smooth curve between its ends, tighter at one end than
        /// track would be wherever they are not as far from the corner as each other, and a joint of a degree or two a metre
        /// long looks like a hairpin. The arc may begin up to <paramref name="roomBefore"/> back up the straight before and
        /// end <paramref name="roomAfter"/> up the one after, cutting the corner no more than <see cref="CornerSlack"/>
        /// closer. Unit vectors, metres; positive infinity for track that runs straight on.
        /// </summary>
        public static float LaidRadius(Vector2 from, Vector2 inWay, float roomBefore, Vector2 to, Vector2 outWay, float roomAfter)
        {
            Vector2 d = to - from;
            double angle = Math.Abs(Math.Atan2(Cross(inWay, outWay), Vector2.Dot(inWay, outWay)));
            if (angle < LeastBend)
            {
                // A shift to one side: an S of two equal arcs.
                float shift = Math.Abs(Cross(inWay, d)), run = Vector2.Dot(inWay, d) + roomBefore + roomAfter;
                float s = run <= 0f ? 0f : shift < 1e-3f ? Straight : run * run / (4f * shift);
                return s >= Straight ? float.PositiveInfinity : s;
            }

            // How far each end is from where the two lines meet.
            float cross = Cross(inWay, outWay);
            float before = Cross(d, outWay) / cross, after = Cross(inWay, d) / cross;
            // from + inWay * before = to - outWay * after
            double tan = Math.Tan(Math.Min(angle, Math.PI - 1e-3) * 0.5);
            double drawn = Math.Max(0f, Math.Min(before, after)) / tan;
            double room = Math.Max(0f, Math.Min(before + roomBefore, after + roomAfter)) / tan;
            double cut = CornerSlack / (1.0 / Math.Cos(angle * 0.5) - 1.0);
            double radius = Math.Min(room, drawn + cut);
            return radius >= Straight ? float.PositiveInfinity : (float)radius;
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
