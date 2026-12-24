using System;

namespace OpenSquare.Core.Blueprints
{
    /// <summary>
    /// Where a blueprint's metres lie on a map (#1656): the place of its origin, and where one metre east and one metre
    /// north of it go. Straight over one ground patch, which is all it is used for.
    /// </summary>
    public readonly struct GroundFrame
    {
        public readonly double X, Z, Xx, Xz, Zx, Zz;

        public GroundFrame(double x, double z, double xx, double xz, double zx, double zz)
        {
            X = x;
            Z = z;
            Xx = xx;
            Xz = xz;
            Zx = zx;
            Zz = zz;
        }

        /// <summary>A blueprint put down by hand: its origin at a point of the map, turned clockwise by <paramref name="yaw"/> degrees.</summary>
        public static GroundFrame At(double x, double z, double yaw)
        {
            (double sin, double cos) = Blueprint.SinCos(yaw);
            return new GroundFrame(x, z, cos, -sin, sin, cos);
        }

        public (double X, double Z) ToMap(double x, double z) => (X + x * Xx + z * Zx, Z + x * Xz + z * Zz);

        public (double X, double Z) ToLocal(double x, double z)
        {
            double dx = x - X, dz = z - Z, det = Xx * Zz - Xz * Zx;
            return ((dx * Zz - dz * Zx) / det, (dz * Xx - dx * Xz) / det);
        }
    }

    /// <summary>
    /// A ground patch laid on a map (#1656, docs/design/BLUEPRINTS.md section 7.2): the height the ground is to have at
    /// a point, from the ground that is there. Its own height is worked out once, from the ground round the outline
    /// before anything moves, so every machine that reads the same ground gets the same heights. Unity-free.
    /// </summary>
    public sealed class GroundField
    {
        /// <summary>
        /// The most a level pad may rise or fall to meet the ground around it, metres per metre of its band
        /// (<see cref="GroundPatch.Blend"/>). A steeper site needs shaped ground, or a wider band.
        /// </summary>
        public const double MaxLevelSlope = 2;

        /// <summary>Metres between the points round an outline where the ground is read.</summary>
        const double OutlineStep = 4;

        const int MinOutlineSamples = 16, MaxOutlineSamples = 1024;

        readonly GroundPatch m_Patch;
        readonly GroundFrame m_Frame;
        readonly double[] m_Outline;

        /// <summary>The ground it can touch, metres on the map.</summary>
        public readonly double MinX, MinZ, MaxX, MaxZ;

        /// <summary>The pad's height for a level patch; for a shape, how far its heights are moved to meet the ground around it.</summary>
        public readonly double Height;

        /// <summary>
        /// How far nine tenths of the ground on the outline lie from <see cref="Height"/> at most, metres; the rest may
        /// be a neighbour's roof or a cliff's edge. What lies inside the outline does not count: a real map's heights
        /// hold tall buildings, the landmark's own first of all.
        /// </summary>
        public double OutlineChange { get; private set; }

        /// <summary>Whether the site is too steep for this level pad (<see cref="MaxLevelSlope"/>).</summary>
        public bool TooSteep => m_Patch.Mode == GroundMode.Level && OutlineChange > MaxLevelSlope * m_Patch.Blend;

        /// <summary>False when the ground round the outline tells no height: all of it is under water or off the map.</summary>
        public readonly bool Valid = true;

        /// <param name="patch">The patch, its heights read.</param>
        /// <param name="frame">Where the blueprint lies on the map.</param>
        /// <param name="ground">The ground's height at a point of the map; NaN where there is none to go by (water, off the map).</param>
        public GroundField(GroundPatch patch, GroundFrame frame, Func<double, double, double> ground)
        {
            m_Patch = patch;
            m_Frame = frame;
            m_Outline = new double[patch.Outline.Length];
            MinX = MinZ = double.MaxValue;
            MaxX = MaxZ = double.MinValue;
            for (int i = 0; i < m_Outline.Length; i += 2)
            {
                (double x, double z) = frame.ToMap(patch.Outline[i], patch.Outline[i + 1]);
                m_Outline[i] = x;
                m_Outline[i + 1] = z;
                MinX = Math.Min(MinX, x);
                MaxX = Math.Max(MaxX, x);
                MinZ = Math.Min(MinZ, z);
                MaxZ = Math.Max(MaxZ, z);
            }

            switch (patch.Mode)
            {
                case GroundMode.Level:
                    Height = RoundOutline(ground, (x, z, g) => g);
                    break;
                case GroundMode.Shape:
                    double origin = patch.Datum == BlueprintDatum.Origin ? ground(frame.X, frame.Z) : 0;
                    Height = patch.Absolute ? origin : RoundOutline(ground, (x, z, g) => g - Grid(x, z));
                    break;
            }

            if (double.IsNaN(Height))
            {
                Height = 0;
                Valid = false;
            }
        }

        /// <summary>
        /// The median of a value at even steps round the outline, to the centimetre. The median, not the mean: one
        /// cliff or one tall building in the height data does not move a whole pad.
        /// </summary>
        double RoundOutline(Func<double, double, double> ground, Func<double, double, double, double> value)
        {
            int corners = m_Outline.Length / 2;
            var sides = new double[corners];
            double length = 0;
            for (int k = 0; k < corners; k++)
            {
                int next = (k + 1) % corners;
                double dx = m_Outline[2 * next] - m_Outline[2 * k], dz = m_Outline[2 * next + 1] - m_Outline[2 * k + 1];
                sides[k] = Math.Sqrt(dx * dx + dz * dz);
                length += sides[k];
            }

            int samples = Math.Max(MinOutlineSamples, Math.Min(MaxOutlineSamples, (int)Math.Ceiling(length / OutlineStep)));
            var values = new double[samples];
            int kept = 0, side = 0;
            double before = 0; // the length of the sides already passed
            for (int s = 0; s < samples; s++)
            {
                double at = length * s / samples;
                while (side < corners - 1 && at > before + sides[side]) before += sides[side++];
                double t = sides[side] > 0 ? Math.Min(1, (at - before) / sides[side]) : 0;
                int next = (side + 1) % corners;
                double x = m_Outline[2 * side] + (m_Outline[2 * next] - m_Outline[2 * side]) * t;
                double z = m_Outline[2 * side + 1] + (m_Outline[2 * next + 1] - m_Outline[2 * side + 1]) * t;
                double v = value(x, z, ground(x, z));
                if (!double.IsNaN(v)) values[kept++] = v;
            }

            if (kept == 0) return double.NaN;
            Array.Sort(values, 0, kept);
            double median = Math.Round((values[(kept - 1) / 2] + values[kept / 2]) / 2, 2);
            for (int i = 0; i < kept; i++) values[i] = Math.Abs(values[i] - median);
            Array.Sort(values, 0, kept);
            OutlineChange = values[(int)Math.Ceiling(0.9 * kept) - 1];
            return median;
        }

        /// <summary>
        /// The height the ground is to have at a point, <paramref name="kept"/> metres from ground that must stay as it
        /// is (a street beside the pad): the patch fades to it over its band, as at its outline.
        /// </summary>
        public double At(double x, double z, double ground, double kept)
        {
            double target = At(x, z, ground);
            return kept >= m_Patch.Blend ? target : ground + (target - ground) * Math.Max(0, kept / m_Patch.Blend);
        }

        /// <summary>The height the ground is to have at a point of the map where it now stands at <paramref name="ground"/>; the same where the patch leaves it alone.</summary>
        public double At(double x, double z, double ground)
        {
            if (!Valid || x < MinX || x > MaxX || z < MinZ || z > MaxZ) return ground;
            double inside = Inside(m_Outline, x, z);
            if (inside <= 0) return ground;
            double target = m_Patch.Mode switch
            {
                GroundMode.Level => Height,
                GroundMode.Shape => Grid(x, z) + Height,
                _ => ground + Grid(x, z),
            };
            if (double.IsNaN(target)) return ground;
            return inside >= m_Patch.Blend ? target : ground + (target - ground) * (inside / m_Patch.Blend);
        }

        /// <summary>The grid's height at a point of the map, between its samples; NaN off the grid or beside a sample that says nothing.</summary>
        double Grid(double mapX, double mapZ)
        {
            if (m_Patch.Flat is double flat) return flat;
            if (m_Patch.Heights == null) return double.NaN;
            (double x, double z) = m_Frame.ToLocal(mapX, mapZ);
            (double sin, double cos) = Blueprint.SinCos(m_Patch.Yaw);
            double dx = x - m_Patch.X, dz = z - m_Patch.Z;
            double u = (dx * cos - dz * sin) / m_Patch.Spacing, v = (dx * sin + dz * cos) / m_Patch.Spacing;
            const double Edge = 1e-3; // a point on the grid's edge, worked out through the frame and back
            if (!(u >= -Edge && v >= -Edge && u <= m_Patch.Columns - 1 + Edge && v <= m_Patch.Rows - 1 + Edge)) return double.NaN;
            int i = Math.Max(0, Math.Min(m_Patch.Columns - 2, (int)Math.Floor(u))), j = Math.Max(0, Math.Min(m_Patch.Rows - 2, (int)Math.Floor(v)));
            double fu = Math.Max(0, Math.Min(1, u - i)), fv = Math.Max(0, Math.Min(1, v - j));
            return Mix(Mix(Sample(i, j), Sample(i + 1, j), fu), Mix(Sample(i, j + 1), Sample(i + 1, j + 1), fu), fv);
        }

        double Sample(int column, int row) => m_Patch.Heights[row * m_Patch.Columns + column];

        /// <summary>Between two samples; one with no weight says nothing, NaN or not.</summary>
        static double Mix(double a, double b, double t) => t <= 0 ? a : t >= 1 ? b : a + (b - a) * t;

        /// <summary>Whether the ground already lies as the patch has it, to the decimetre a map keeps heights in: put down again, it moves nothing and its band is not faded twice.</summary>
        public bool IsMade(Func<double, double, double> ground)
        {
            // Between the edges, not on them: there the patch leaves every ground as it is, and a small one would always seem made.
            double extent = Math.Max(MaxX - MinX, MaxZ - MinZ), step = Math.Max(extent / 64, Math.Min(4, extent / 8));
            bool any = false;
            for (double z = MinZ + step / 2; z <= MaxZ; z += step)
            {
                for (double x = MinX + step / 2; x <= MaxX; x += step)
                {
                    double inside = Inside(m_Outline, x, z);
                    if (inside <= 0 || inside < m_Patch.Blend) continue;
                    double g = ground(x, z);
                    if (double.IsNaN(g)) continue;
                    any = true;
                    if (Math.Abs(At(x, z, g) - g) > 0.06) return false;
                }
            }

            return any && m_Patch.Mode != GroundMode.Offset;
        }

        /// <summary>How far inside an outline (x, z, x, z, …) a point lies, metres; negative outside.</summary>
        public static double Inside(double[] outline, double x, double z)
        {
            bool inside = false;
            double nearest = double.MaxValue;
            for (int i = 0, j = outline.Length - 2; i < outline.Length; j = i, i += 2)
            {
                double ax = outline[j], az = outline[j + 1], bx = outline[i], bz = outline[i + 1];
                if (bz > z != az > z && x < (ax - bx) * (z - bz) / (az - bz) + bx) inside = !inside;
                double lx = bx - ax, lz = bz - az, len = lx * lx + lz * lz;
                double t = len > 0 ? Math.Max(0, Math.Min(1, ((x - ax) * lx + (z - az) * lz) / len)) : 0;
                double ox = ax + lx * t - x, oz = az + lz * t - z;
                nearest = Math.Min(nearest, ox * ox + oz * oz);
            }

            double d = Math.Sqrt(nearest);
            return inside ? d : -d;
        }
    }
}
