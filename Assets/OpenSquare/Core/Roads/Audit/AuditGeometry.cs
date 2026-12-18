using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>A point for the audit's plain maths: x east, y up, z north, metres.</summary>
    public struct AuditVec
    {
        public float X, Y, Z;

        public AuditVec(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool IsFinite => AuditGeometry.IsFinite(X) && AuditGeometry.IsFinite(Y) && AuditGeometry.IsFinite(Z);

        public override string ToString() => string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:0.0}, {1:0.0}, {2:0.0})", X, Y, Z);
    }

    /// <summary>A road segment's centre line as the game keeps it (a cubic Bezier, <c>Bezier3</c>), copied for the audit.</summary>
    public struct AuditCurve
    {
        public AuditVec A, B, C, D;

        public AuditCurve(AuditVec a, AuditVec b, AuditVec c, AuditVec d)
        {
            A = a;
            B = b;
            C = c;
            D = d;
        }

        /// <summary>A straight line from a to d.</summary>
        public static AuditCurve Line(AuditVec a, AuditVec d) => new AuditCurve(a, Lerp(a, d, 1f / 3f), Lerp(a, d, 2f / 3f), d);

        static AuditVec Lerp(AuditVec a, AuditVec b, float t) => new AuditVec(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        public bool IsFinite => A.IsFinite && B.IsFinite && C.IsFinite && D.IsFinite;

        public AuditVec Position(float t)
        {
            float u = 1f - t;
            float b0 = u * u * u, b1 = 3f * u * u * t, b2 = 3f * u * t * t, b3 = t * t * t;
            return new AuditVec(
                b0 * A.X + b1 * B.X + b2 * C.X + b3 * D.X,
                b0 * A.Y + b1 * B.Y + b2 * C.Y + b3 * D.Y,
                b0 * A.Z + b1 * B.Z + b2 * C.Z + b3 * D.Z);
        }

        /// <summary>Arc length in metres, by straight steps.</summary>
        public float Length(int steps = 24)
        {
            float length = 0f;
            AuditVec previous = A;
            for (int i = 1; i <= steps; i++)
            {
                AuditVec p = Position((float)i / steps);
                length += AuditGeometry.Distance(previous, p);
                previous = p;
            }

            return length;
        }

        /// <summary>The direction the curve leaves its start, on the ground plan (unit, or zero when it has none).</summary>
        public void StartDirectionXZ(out float dx, out float dz) => DirectionXZ(A, B, C, D, out dx, out dz);

        /// <summary>The direction the curve leaves its end going backwards, on the ground plan: from the end node into the segment.</summary>
        public void EndDirectionXZ(out float dx, out float dz) => DirectionXZ(D, C, B, A, out dx, out dz);

        static void DirectionXZ(AuditVec from, AuditVec first, AuditVec second, AuditVec last, out float dx, out float dz)
        {
            // The first control point that is not on top of the end gives the tangent; a degenerate curve has none.
            if (Towards(from, first, out dx, out dz) || Towards(from, second, out dx, out dz)) return;
            Towards(from, last, out dx, out dz);
        }

        static bool Towards(AuditVec from, AuditVec p, out float dx, out float dz)
        {
            float x = p.X - from.X, z = p.Z - from.Z;
            float l = (float)Math.Sqrt(x * x + z * z);
            if (l > 1e-3f)
            {
                dx = x / l;
                dz = z / l;
                return true;
            }

            dx = 0f;
            dz = 0f;
            return false;
        }
    }

    /// <summary>
    /// The audit's geometry (issue #1098): curve radius, self-overlap, steepest
    /// grade, crossing of two pieces of line on the ground plan and the angles
    /// between a junction's arms. Plain .NET, so it is tested without Unity.
    /// </summary>
    public static class AuditGeometry
    {
        [ThreadStatic] static AuditVec[] s_Samples;

        public static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        public static float Distance(AuditVec a, AuditVec b)
        {
            float x = b.X - a.X, y = b.Y - a.Y, z = b.Z - a.Z;
            return (float)Math.Sqrt(x * x + y * y + z * z);
        }

        public static float DistanceXZ(AuditVec a, AuditVec b)
        {
            float x = b.X - a.X, z = b.Z - a.Z;
            return (float)Math.Sqrt(x * x + z * z);
        }

        /// <summary>
        /// The tightest radius of the curve on the ground plan, metres: the circle
        /// through each three neighbouring sample points, as the game's
        /// <c>RailSections.MinRadius</c>. Infinity for a straight line.
        /// </summary>
        public static float MinRadius(in AuditCurve curve, int samples = 32)
        {
            // Measured from the curve's start (#1123), as the game's: far from the map's centre a float's rounding alone bends a line.
            var origin = new AuditVec(0f, 0f, 0f);
            return MinRadiusFromStart(new AuditCurve(origin, Minus(curve.B, curve.A), Minus(curve.C, curve.A), Minus(curve.D, curve.A)), samples);
        }

        static AuditVec Minus(AuditVec a, AuditVec b) => new AuditVec(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        static float MinRadiusFromStart(in AuditCurve curve, int samples)
        {
            float least = float.PositiveInfinity;
            AuditVec a = curve.Position(0f), b = curve.Position(1f / samples);
            for (int i = 2; i <= samples; i++)
            {
                AuditVec c = curve.Position((float)i / samples);
                float ab = DistanceXZ(a, b), bc = DistanceXZ(b, c), ca = DistanceXZ(c, a);
                float twiceArea = Math.Abs((b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X));
                if (twiceArea > 1e-5f)
                {
                    least = Math.Min(least, ab * bc * ca / (2f * twiceArea));
                }

                a = b;
                b = c;
            }

            return least;
        }

        /// <summary>
        /// Whether the curve crosses itself on the ground plan (a loop) or folds
        /// back on itself (a turn of more than <paramref name="foldDegrees"/>
        /// between two neighbouring sample chords: a cusp). Chords shorter than a
        /// centimetre are skipped.
        /// </summary>
        public static bool SelfOverlaps(in AuditCurve curve, int samples = 24, float foldDegrees = 120f)
        {
            // One buffer per thread: the audit asks this of every segment of a big network.
            AuditVec[] points = s_Samples;
            if (points == null || points.Length < samples + 1) s_Samples = points = new AuditVec[samples + 1];
            for (int i = 0; i <= samples; i++) points[i] = curve.Position((float)i / samples);

            float lastX = 0f, lastZ = 0f;
            bool haveLast = false;
            for (int i = 0; i < samples; i++)
            {
                float x = points[i + 1].X - points[i].X, z = points[i + 1].Z - points[i].Z;
                float l = (float)Math.Sqrt(x * x + z * z);
                if (l < 0.01f) continue;
                x /= l;
                z /= l;
                if (haveLast && AngleDegrees(lastX, lastZ, x, z) > foldDegrees) return true;
                lastX = x;
                lastZ = z;
                haveLast = true;
            }

            for (int i = 0; i < samples; i++)
            {
                for (int j = i + 2; j < samples; j++)
                {
                    if (IntersectXZ(points[i], points[i + 1], points[j], points[j + 1], out _, out _)) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The steepest grade along a line of points (rise over run on the plan),
        /// over stretches of at least <paramref name="window"/> metres so that one
        /// short step does not count for a slope; the whole line when it is shorter.
        /// 0 for fewer than two points or no run.
        /// </summary>
        public static float SteepestGrade(IReadOnlyList<AuditVec> points, float window)
        {
            int n = points?.Count ?? 0;
            if (n < 2) return 0f;
            var along = new float[n];
            for (int i = 1; i < n; i++) along[i] = along[i - 1] + DistanceXZ(points[i - 1], points[i]);
            float total = along[n - 1];
            if (total <= 1e-3f) return 0f;
            if (total <= window) return Math.Abs(points[n - 1].Y - points[0].Y) / total;

            float steepest = 0f;
            int j = 0;
            for (int i = 0; i < n; i++)
            {
                if (j < i) j = i;
                while (j < n - 1 && along[j] - along[i] < window) j++;
                float run = along[j] - along[i];
                if (run < window) break;
                steepest = Math.Max(steepest, Math.Abs(points[j].Y - points[i].Y) / run);
            }

            return steepest;
        }

        /// <summary>
        /// Whether the pieces p1-p2 and q1-q2 cross on the ground plan; s and t are
        /// where along each (0 to 1). Touching ends count; parallel pieces do not.
        /// </summary>
        public static bool IntersectXZ(AuditVec p1, AuditVec p2, AuditVec q1, AuditVec q2, out float s, out float t)
        {
            s = t = 0f;
            float rX = p2.X - p1.X, rZ = p2.Z - p1.Z;
            float qX = q2.X - q1.X, qZ = q2.Z - q1.Z;
            float denominator = rX * qZ - rZ * qX;
            if (Math.Abs(denominator) < 1e-9f) return false;
            float wX = q1.X - p1.X, wZ = q1.Z - p1.Z;
            s = (wX * qZ - wZ * qX) / denominator;
            t = (wX * rZ - wZ * rX) / denominator;
            const float slack = 1e-5f;
            return s >= -slack && s <= 1f + slack && t >= -slack && t <= 1f + slack;
        }

        /// <summary>The angle between two directions on the plan, 0 to 180 degrees (they need not be unit).</summary>
        public static float AngleDegrees(float ax, float az, float bx, float bz)
        {
            double la = Math.Sqrt(ax * ax + az * az), lb = Math.Sqrt(bx * bx + bz * bz);
            if (la < 1e-9 || lb < 1e-9) return 0f;
            double cos = (ax * bx + az * bz) / (la * lb);
            cos = Math.Max(-1.0, Math.Min(1.0, cos));
            return (float)(Math.Acos(cos) * 180.0 / Math.PI);
        }

        /// <summary>
        /// The smallest angle between two neighbouring arms of a junction, degrees:
        /// the arms are directions away from the node, sorted round it. 360 for
        /// fewer than two arms; arms with no direction are left out.
        /// </summary>
        public static float MinArmAngle(IReadOnlyList<float> dx, IReadOnlyList<float> dz)
        {
            var angles = new List<double>(dx.Count);
            for (int i = 0; i < dx.Count; i++)
            {
                if (Math.Abs(dx[i]) < 1e-6f && Math.Abs(dz[i]) < 1e-6f) continue;
                angles.Add(Math.Atan2(dz[i], dx[i]) * 180.0 / Math.PI);
            }

            if (angles.Count < 2) return 360f;
            angles.Sort();
            double least = angles[0] + 360.0 - angles[angles.Count - 1];
            for (int i = 1; i < angles.Count; i++) least = Math.Min(least, angles[i] - angles[i - 1]);
            return (float)least;
        }

        /// <summary>
        /// How sharply a line turns at a node of two arms, degrees: 0 when the arms
        /// leave in opposite directions (straight on), 180 when they double back.
        /// </summary>
        public static float Deflection(float ax, float az, float bx, float bz) => 180f - AngleDegrees(ax, az, bx, bz);

        /// <summary>
        /// Points along the curve no more than <paramref name="step"/> metres apart
        /// (between <paramref name="min"/> and <paramref name="max"/> of them, ends
        /// included), appended to <paramref name="into"/>; returns how many.
        /// </summary>
        public static int Sample(in AuditCurve curve, float length, float step, int min, int max, List<AuditVec> into)
        {
            int n = step > 0f && IsFinite(length) ? (int)Math.Ceiling(length / step) + 1 : min;
            n = Math.Max(min, Math.Min(max, n));
            n = Math.Max(2, n);
            for (int i = 0; i < n; i++) into.Add(curve.Position((float)i / (n - 1)));
            return n;
        }

        /// <summary>
        /// A segment's tightest radius on the plan as the city import reads a road's (#1240, <see cref="ImportCurves.RoadRadius"/>):
        /// over <see cref="ImportCurves.Window"/> metres of road, not at its tightest point, so a curve the import built is
        /// judged as the import judged it. Points about every <paramref name="step"/> metres along it. Infinity for a line.
        /// </summary>
        public static float ImportRadius(in AuditCurve curve, float step = 2f)
        {
            float length = curve.Length(32);
            if (!IsFinite(length) || length <= 0f) return float.PositiveInfinity;
            var points = new List<AuditVec>(66);
            Sample(curve, length, step, 8, 64, points);
            var line = new List<System.Numerics.Vector2>(points.Count);
            foreach (AuditVec p in points) line.Add(new System.Numerics.Vector2(p.X, p.Z));
            return ImportCurves.RoadRadius(line, 0f, float.MaxValue, ImportCurves.Window);
        }
    }
}
