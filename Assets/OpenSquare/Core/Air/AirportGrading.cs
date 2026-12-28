using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Core.Air
{
    /// <summary>What levelling the ground moves: cubic metres cut and filled, the samples changed and the most the ground moves under a part, metres.</summary>
    public struct GradingVolume
    {
        public double Cut, Fill;
        public int Samples;
        public float DeepestM;

        /// <summary>The shape spans more samples than <see cref="AirportGrading.MaxSamples"/>: nothing was measured or changed.</summary>
        public bool TooLarge;

        public double Total => Cut + Fill;
    }

    /// <summary>
    /// The ground levelled for an airport or for one of its parts (issue #1429; docs/AVIATION.md "Gradients"): the
    /// beds (the runway's graded strip, taxiways, aprons, stands and buildings, each a margin wider) and the height they
    /// are brought to, inside every preferred gradient. A whole airport lies on its runway's even grade; a taxiway keeps
    /// the ground's own heights where they are gentle enough; a stand lies on the plane that fits its ground best. Beyond
    /// the beds the cuttings and embankments are the roads' (<see cref="CorridorShape.EmbankmentSlope"/>). It reads and
    /// writes the ground through functions, so it runs without a map; <c>TerrainGrading</c> runs it on one.
    /// </summary>
    public sealed class AirportGrading
    {
        /// <summary>The cuttings and embankments reach this far beyond a bed, metres (as the roads').</summary>
        public const float ReachM = 45f;

        /// <summary>The deepest cut or fill under a part that may be levelled, metres: what the reach allows at 1 : 1.5.</summary>
        public const float MaxDepthM = ReachM * CorridorShape.EmbankmentSlope;

        /// <summary>The most samples one levelling may span (as <c>Terraformer.MaxSamples</c>, issue #1076), so no command keeps every machine busy.</summary>
        public const long MaxSamples = 1L << 24;

        /// <summary>The ground kept along an airport's own taxiways is at least this wide, metres: more than the pieces a taxiway is levelled in, so a crossing is never missed.</summary>
        const float LeastKeptM = 16f;

        /// <summary>A taxiway is levelled in pieces of at most this length, metres.</summary>
        const float PieceM = 15f;

        /// <summary>The beds are graded to this share of the preferred gradients, so the ground's rounding never takes them over.</summary>
        const double Within = 0.9;

        /// <summary>One bed: a polygon, or a line with a half width.</summary>
        sealed class Bed
        {
            public readonly List<(float x, float z)> Points = new List<(float x, float z)>();
            public bool Line;
            public float Half;
            public float MinX = float.MaxValue, MinZ = float.MaxValue, MaxX = float.MinValue, MaxZ = float.MinValue;

            public Bed Close()
            {
                foreach ((float x, float z) in Points)
                {
                    MinX = Math.Min(MinX, x - Half);
                    MinZ = Math.Min(MinZ, z - Half);
                    MaxX = Math.Max(MaxX, x + Half);
                    MaxZ = Math.Max(MaxZ, z + Half);
                }

                return this;
            }

            /// <summary>Metres from the bed's edge, 0 on it (<see cref="float.MaxValue"/> beyond the reach).</summary>
            public float Distance(float x, float z)
            {
                if (x < MinX - ReachM || x > MaxX + ReachM || z < MinZ - ReachM || z > MaxZ + ReachM) return float.MaxValue;
                float best = float.MaxValue;
                bool inside = false;
                int n = Points.Count;
                for (int i = Line ? 1 : 0; i < n; i++)
                {
                    (float ax, float az) = Points[i == 0 ? n - 1 : i - 1];
                    (float bx, float bz) = Points[i];
                    if (!Line && (az > z) != (bz > z) && x < (bx - ax) * (z - az) / (bz - az) + ax) inside = !inside;
                    best = Math.Min(best, CorridorShape.Locate(x, z, ax, az, bx, bz, false, false, out _, out _, out _));
                }

                return inside ? 0f : Math.Max(0f, best - Half);
            }
        }

        readonly List<Bed> m_Beds = new List<Bed>();

        /// <summary>The pavements and buildings the airport has already: their ground is not touched, whatever is levelled beside them.</summary>
        readonly List<Bed> m_Kept = new List<Bed>();
        readonly Func<float, float, float> m_Level;

        AirportGrading(Func<float, float, float> level) => m_Level = level;

        /// <summary>The ground it may change, the cuttings and embankments included.</summary>
        public float MinX { get; private set; } = float.MaxValue;
        public float MinZ { get; private set; } = float.MaxValue;
        public float MaxX { get; private set; } = float.MinValue;
        public float MaxZ { get; private set; } = float.MinValue;

        void Add(Bed bed)
        {
            if (bed.Points.Count == 0) return;
            if (bed.Line && bed.Points.Count > 2)
            {
                // Piece by piece: a long line's box is mostly ground it never reaches.
                for (int i = 1; i < bed.Points.Count; i++)
                {
                    var piece = new Bed { Line = true, Half = bed.Half };
                    piece.Points.Add(bed.Points[i - 1]);
                    piece.Points.Add(bed.Points[i]);
                    Add(piece);
                }

                return;
            }

            m_Beds.Add(bed.Close());
            MinX = Math.Min(MinX, bed.MinX - ReachM);
            MinZ = Math.Min(MinZ, bed.MinZ - ReachM);
            MaxX = Math.Max(MaxX, bed.MaxX + ReachM);
            MaxZ = Math.Max(MaxZ, bed.MaxZ + ReachM);
        }

        // ---------------------------------------------------------------- the levels

        /// <summary>The steepest a levelled stand or airport may lie so its stands pass, percent.</summary>
        static double StandTarget(AerodromeRules r) => r.StandSlopeMaxPct * Within;

        /// <summary>What a levelled stand falls at least, percent (0: it may be level).</summary>
        static double StandLeast(AerodromeRules r) => r.StandSlopeMinPct > 0 ? Math.Min(StandTarget(r), r.StandSlopeMinPct * 1.1) : 0;

        /// <summary>
        /// The heights of a runway's two ends on the even grade that moves the least ground (least squares through
        /// <paramref name="ground"/>, evenly spaced from end A to end B), no steeper than the preferred gradient; with
        /// <paramref name="wholeAirport"/> gentle enough for the stands beside it too.
        /// </summary>
        public static (float a, float b) RunwayEnds(double lengthM, IReadOnlyList<float> ground, bool wholeAirport, AerodromeRules rules = null)
        {
            if (ground == null || ground.Count == 0) return (0f, 0f);
            AerodromeRules r = rules ?? AerodromeRules.Current;
            double mean = 0, slope = 0, squares = 0;
            int n = ground.Count;
            foreach (float y in ground) mean += y;
            mean /= n;
            for (int i = 0; i < n && n > 1; i++)
            {
                double t = i / (double)(n - 1) - 0.5;
                slope += t * (ground[i] - mean);
                squares += t * t;
            }

            if (squares > 0) slope /= squares; // metres from end to end
            double most = r.RunwayGradientPreferred(AerodromeCode.NumberOfLength(lengthM)) * Within;
            if (wholeAirport) most = Math.Min(most, Math.Sqrt(Math.Max(0, StandTarget(r) * StandTarget(r) - StandLeast(r) * StandLeast(r))));
            double rise = Math.Max(-most, Math.Min(most, slope * 100 / Math.Max(1, lengthM))) * lengthM / 100;
            return ((float)(mean - rise / 2), (float)(mean + rise / 2));
        }

        /// <summary>
        /// The heights of points <paramref name="step"/> metres apart along a line, as near the ground's as they can be with
        /// no piece steeper than <paramref name="maxPct"/>: half way between the lowest such line above the ground and the
        /// highest below it, so ground that is gentle enough stays as it is. The points <paramref name="pinned"/> marks keep
        /// the ground's height; null when they are too far apart in height for the gradient.
        /// </summary>
        public static float[] Eased(IReadOnlyList<float> ground, double step, double maxPct, IReadOnlyList<bool> pinned = null)
        {
            int n = ground.Count;
            var over = new double[n];
            var under = new double[n];
            double rise = step * maxPct / 100;
            for (int i = 0; i < n; i++)
            {
                over[i] = i == 0 ? ground[0] : Math.Max(ground[i], over[i - 1] - rise);
                under[i] = i == 0 ? ground[0] : Math.Min(ground[i], under[i - 1] + rise);
            }

            for (int i = n - 2; i >= 0; i--)
            {
                over[i] = Math.Max(over[i], over[i + 1] - rise);
                under[i] = Math.Min(under[i], under[i + 1] + rise);
            }

            var eased = new float[n];
            for (int i = 0; i < n; i++) eased[i] = (float)((over[i] + under[i]) / 2);
            if (pinned == null) return eased;

            // What each pinned point allows at the others: no further from its height than the gradient climbs on the way.
            for (int i = 0; i < n; i++)
            {
                double least = pinned[i] ? ground[i] : double.NegativeInfinity, most = pinned[i] ? ground[i] : double.PositiveInfinity;
                over[i] = i == 0 ? least : Math.Max(least, over[i - 1] - rise);
                under[i] = i == 0 ? most : Math.Min(most, under[i - 1] + rise);
            }

            for (int i = n - 1; i >= 0; i--)
            {
                if (i < n - 1)
                {
                    over[i] = Math.Max(over[i], over[i + 1] - rise);
                    under[i] = Math.Min(under[i], under[i + 1] + rise);
                }

                if (over[i] > under[i] + 1e-6) return null;
                eased[i] = (float)Math.Max(over[i], Math.Min(under[i], eased[i]));
            }

            return eased;
        }

        // ---------------------------------------------------------------- the shapes

        /// <summary>
        /// The ground of a whole airport of parts, on the grade of its first runway (its heights set, <see cref="RunwayEnds"/>);
        /// across, it falls away from the runway's strip where the rules want stands to drain. <paramref name="marginM"/>
        /// is added round every part (at least a map cell, so the ground between two samples stays level under it).
        /// </summary>
        public static AirportGrading ForAirport(AirportLayout layout, float marginM, AerodromeRules rules = null)
        {
            if (layout?.Plan == null) return null;
            AirportRunway runway = layout.Runway;
            float fall = (float)(StandLeast(rules ?? AerodromeRules.Current) / 100);
            float strip = AerodromeCode.GradedHalfWidth(AerodromeCode.NumberOfLength(runway.LengthM), ApproachKind.Precision);
            var g = new AirportGrading((x, z) =>
            {
                runway.ToLocal(x, z, out float along, out float right);
                return runway.HeightAt(along) - fall * Math.Max(0f, Math.Abs(right) - strip);
            });
            foreach (LaidRunway lr in layout.Runways) g.Add(Strip(lr.Geometry, marginM));
            foreach (AirportPart p in layout.Plan.Parts)
            {
                if (p.Kind != AirportPartKind.Runway) g.Add(BedOf(runway, p, marginM));
            }

            return g.m_Beds.Count == 0 ? null : g;
        }

        /// <summary>
        /// The ground of one part added to an airport: a runway (its heights set on the part), a taxiway or a stand; null for
        /// a part no gradient is checked for, and where no levelling brings it within the limits. The ground under the
        /// runways, taxiways, stands and buildings of <paramref name="airport"/> stays as it is, and a taxiway meets it at its own height.
        /// </summary>
        public static AirportGrading ForPart(AirportPart part, Func<float, float, float> ground, float marginM, AirportLayout airport = null, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            List<Bed> kept = Kept(airport, marginM);
            AirportGrading g = Shape(part, ground, marginM, kept, r);
            if (g == null) return null;
            g.m_Kept.AddRange(kept);
            return AirportGradients.Refusal(part, (x, z) => g.HeightAt(x, z, ground(x, z)), r) == null ? g : null;
        }

        /// <summary>The ground under what an airport has: its runways' pavement (<paramref name="marginM"/> wider), taxiways, stands, buildings and heliport parts (a raised pad stands on it too). Aprons and roads follow the ground beside them.</summary>
        static List<Bed> Kept(AirportLayout airport, float marginM)
        {
            var kept = new List<Bed>();
            if (airport?.Plan == null) return kept;
            foreach (LaidRunway lr in airport.Runways)
            {
                AirportRunway rw = lr.Geometry;
                kept.Add(Rectangle(rw.CentreX, rw.CentreZ, rw.HeadingDeg, rw.WidthM * 0.5f + marginM, rw.LengthM * 0.5f + marginM).Close());
            }

            foreach (AirportPart p in airport.Plan.Parts)
            {
                if (p.Kind == AirportPartKind.Runway || p.Kind == AirportPartKind.Apron || p.Kind == AirportPartKind.ServiceRoad) continue;
                Bed bed = HeliportCatalog.IsHeliKind(p.Kind) ? HeliBed(p) : BedOf(airport.Runway, p, 0f);
                if (bed.Points.Count == 0) continue;
                if (bed.Line) bed.Half = Math.Max(bed.Half, LeastKeptM * 0.5f);
                kept.Add(bed.Close());
            }

            return kept;
        }

        /// <summary>The ground a heliport part takes; none for an approach path.</summary>
        static Bed HeliBed(AirportPart p)
        {
            (float w, float d) = HeliportCatalog.Size(p);
            return w > 0f ? Rectangle(p.At.x, p.At.z, p.HeadingDeg, w * 0.5f, d * 0.5f) : new Bed();
        }

        static bool On(List<Bed> beds, float x, float z)
        {
            foreach (Bed bed in beds)
            {
                if (bed.Distance(x, z) <= 0f) return true;
            }

            return false;
        }

        static AirportGrading Shape(AirportPart part, Func<float, float, float> ground, float marginM, List<Bed> kept, AerodromeRules r)
        {
            if (part == null || ground == null || part.Points.Count == 0) return null;
            AirportGrading g;
            switch (part.Kind)
            {
                case AirportPartKind.Runway:
                {
                    if (!(part.RunwayGeometry(0f) is AirportRunway runway)) return null;
                    g = new AirportGrading((x, z) =>
                    {
                        runway.ToLocal(x, z, out float along, out _);
                        return runway.HeightAt(along);
                    });
                    g.Add(Strip(runway, marginM));
                    return g;
                }

                case AirportPartKind.Taxiway when part.Points.Count >= 2:
                {
                    (List<(float x, float z)> line, double step) = Pieces(part.Points, PieceM);
                    var heights = new List<float>(line.Count);
                    var pinned = new List<bool>(line.Count);
                    foreach ((float x, float z) in line)
                    {
                        heights.Add(ground(x, z));
                        pinned.Add(On(kept, x, z));
                    }

                    // Between what the airport has already it may take the limit to get up or down.
                    float[] eased = Eased(heights, step, r.TaxiwayGradientPreferred(part.Letter) * Within, pinned)
                                    ?? Eased(heights, step, r.TaxiwayGradientLimit(part.Letter) * Within, pinned);
                    if (eased == null) return null;
                    g = new AirportGrading((x, z) =>
                    {
                        float best = float.MaxValue, level = eased[0];
                        for (int i = 1; i < line.Count; i++)
                        {
                            float d = CorridorShape.Locate(x, z, line[i - 1].x, line[i - 1].z, line[i].x, line[i].z, false, false, out float t, out _, out _);
                            if (d >= best) continue;
                            best = d;
                            level = eased[i - 1] + (eased[i] - eased[i - 1]) * t;
                        }

                        return level;
                    });
                    g.Add(BedOf(default, part, marginM));
                    return g;
                }

                case AirportPartKind.Stand:
                {
                    (float w, float d) = AirportPartCatalog.StandSize(part);
                    GroundPlane plane = GroundPlane.Fit(part.At.x, part.At.z, part.HeadingDeg, w, d, ground).Within(StandLeast(r), StandTarget(r));
                    g = new AirportGrading(plane.HeightAt);
                    g.Add(Rectangle(part.At.x, part.At.z, part.HeadingDeg, w * 0.5f + marginM, d * 0.5f + marginM));
                    return g;
                }

                default:
                {
                    // A cargo part (#1421) on the plane that fits its ground best.
                    double limit = AirportCargoPlacing.SlopeLimitPct(part.Kind);
                    if (limit <= 0) return null;
                    (float w, float d) = AirportPartCatalog.Size(part);
                    GroundPlane plane = GroundPlane.Fit(part.At.x, part.At.z, part.HeadingDeg, w, d, ground).Within(0, limit * Within);
                    g = new AirportGrading(plane.HeightAt);
                    g.Add(Rectangle(part.At.x, part.At.z, part.HeadingDeg, w * 0.5f + marginM, d * 0.5f + marginM));
                    return g;
                }
            }
        }

        /// <summary>A line cut into even pieces of at most <paramref name="most"/> metres (its bends are cut a little short, less than a piece).</summary>
        static (List<(float x, float z)> line, double step) Pieces(IReadOnlyList<(float x, float z)> points, float most)
        {
            double length = 0;
            for (int i = 1; i < points.Count; i++) length += Between(points[i - 1], points[i]);
            int pieces = Math.Max(1, (int)Math.Ceiling(length / most));
            double step = length / pieces;
            var line = new List<(float x, float z)> { points[0] };
            int at = 1;
            double before = 0;
            for (int k = 1; k < pieces; k++)
            {
                double want = step * k;
                while (at < points.Count - 1 && before + Between(points[at - 1], points[at]) < want) before += Between(points[at - 1], points[at++]);
                double piece = Between(points[at - 1], points[at]);
                float t = piece > 0 ? (float)((want - before) / piece) : 0f;
                line.Add((points[at - 1].x + (points[at].x - points[at - 1].x) * t, points[at - 1].z + (points[at].z - points[at - 1].z) * t));
            }

            line.Add(points[points.Count - 1]);
            return (line, step);
        }

        static double Between((float x, float z) a, (float x, float z) b)
        {
            double dx = b.x - a.x, dz = b.z - a.z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>A runway's graded strip: its code's graded half width, 60 m past each end (Annex 14 §3.4.8).</summary>
        static Bed Strip(in AirportRunway runway, float marginM)
        {
            float half = AerodromeCode.GradedHalfWidth(AerodromeCode.NumberOfLength(runway.LengthM), ApproachKind.Precision);
            return Rectangle(runway.CentreX, runway.CentreZ, runway.HeadingDeg, half + marginM, runway.LengthM * 0.5f + 60f + marginM);
        }

        static Bed Rectangle(float x, float z, float headingDeg, float halfWidth, float halfDepth)
        {
            double h = headingDeg * Math.PI / 180;
            float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h);
            var bed = new Bed();
            foreach ((float a, float c) in new[] { (-1f, -1f), (-1f, 1f), (1f, 1f), (1f, -1f) })
            {
                bed.Points.Add((x + fx * halfDepth * a + fz * halfWidth * c, z + fz * halfDepth * a - fx * halfWidth * c));
            }

            return bed;
        }

        /// <summary>A part's bed, empty for one that needs none (pipes under the ground, aids on their own masts, the landside's kerb, car parks and hotel).</summary>
        static Bed BedOf(in AirportRunway runway, AirportPart p, float marginM)
        {
            var bed = new Bed { Half = marginM };
            switch (p.Kind)
            {
                case AirportPartKind.Taxiway:
                    bed.Line = true;
                    bed.Half += AerodromeCode.TaxiwayWithShoulders(p.Letter) * 0.5f;
                    bed.Points.AddRange(p.Points);
                    return bed;
                case AirportPartKind.ServiceRoad:
                    bed.Line = true;
                    bed.Half += AirportPartCatalog.ServiceRoadWidth(p) * 0.5f;
                    bed.Points.AddRange(p.Points);
                    return bed;
                case AirportPartKind.Pier:
                case AirportPartKind.Connector:
                    bed.Line = true;
                    bed.Half += Math.Max(6f, p.WidthM) * 0.5f;
                    bed.Points.AddRange(p.Points);
                    return bed;
                case AirportPartKind.Apron:
                case AirportPartKind.Stand:
                case AirportPartKind.Terminal:
                case AirportPartKind.Tower:
                case AirportPartKind.FireStation:
                case AirportPartKind.DeIcingPad:
                case AirportPartKind.FuelFarm:
                case AirportPartKind.BowserBay:
                case AirportPartKind.Hangar:
                case AirportPartKind.ProcessorHall:
                case AirportPartKind.Satellite:
                case AirportPartKind.FuelRack:
                case AirportPartKind.GseYard:
                case AirportPartKind.CargoShed:
                case AirportPartKind.SortHub:
                case AirportPartKind.MailCentre:
                case AirportPartKind.TruckDocks:
                case AirportPartKind.LorryYard:
                    foreach ((float along, float right) in AirportReview.Outline(runway, p))
                    {
                        runway.ToWorld(along, right, out float x, out float z);
                        bed.Points.Add((x, z));
                    }

                    return bed;
                default:
                    return bed;
            }
        }

        // ---------------------------------------------------------------- the ground

        float Distance(float x, float z)
        {
            float best = float.MaxValue;
            foreach (Bed bed in m_Beds)
            {
                best = Math.Min(best, bed.Distance(x, z));
                if (best <= 0f) return 0f;
            }

            return best;
        }

        /// <summary>Whether a point lies on a bed, where the ground is brought to the bed's level whatever it was.</summary>
        public bool OnBed(float x, float z) => Distance(x, z) <= 0f && !On(m_Kept, x, z);

        /// <summary>The height the ground at a point is brought to: the bed's on it, within the cuttings' and embankments' slope beside it, itself beyond.</summary>
        public float HeightAt(float x, float z, float ground) => HeightAt(x, z, ground, out _);

        float HeightAt(float x, float z, float ground, out bool onBed) => HeightAt(x, z, ground, Distance(x, z), out onBed);

        float HeightAt(float x, float z, float ground, float distance, out bool onBed)
        {
            onBed = false;
            if (distance > ReachM || On(m_Kept, x, z)) return ground;
            onBed = distance <= 0f;
            float slack = distance * CorridorShape.EmbankmentSlope;
            return CorridorShape.Height(ground, m_Level(x, z), slack, false, 0f);
        }

        /// <summary>
        /// Works the ground out on a map's samples (<paramref name="cell"/> metres apart from the corner, column and row from
        /// 0 up to the counts) and hands each changed one to <paramref name="set"/> (null to measure only).
        /// </summary>
        public GradingVolume Run(float cornerX, float cornerZ, float cell, int columns, int rows, Func<int, int, float> ground, Action<int, int, float> set = null)
        {
            var volume = new GradingVolume();
            int i0 = Math.Max(0, (int)Math.Floor((MinX - cornerX) / cell)), i1 = Math.Min(columns - 1, (int)Math.Ceiling((MaxX - cornerX) / cell));
            int j0 = Math.Max(0, (int)Math.Floor((MinZ - cornerZ) / cell)), j1 = Math.Min(rows - 1, (int)Math.Ceiling((MaxZ - cornerZ) / cell));
            if (i1 < i0 || j1 < j0) return volume;
            int wide = i1 - i0 + 1;
            if ((long)wide * (j1 - j0 + 1) > MaxSamples)
            {
                volume.TooLarge = true;
                return volume;
            }

            // The distance to the nearest bed, bed by bed over its own box: an airport's box is mostly ground few of its beds reach.
            var distance = new float[wide * (j1 - j0 + 1)];
            for (int k = 0; k < distance.Length; k++) distance[k] = float.MaxValue;
            foreach (Bed bed in m_Beds)
            {
                int bi0 = Math.Max(i0, (int)Math.Floor((bed.MinX - ReachM - cornerX) / cell)), bi1 = Math.Min(i1, (int)Math.Ceiling((bed.MaxX + ReachM - cornerX) / cell));
                int bj0 = Math.Max(j0, (int)Math.Floor((bed.MinZ - ReachM - cornerZ) / cell)), bj1 = Math.Min(j1, (int)Math.Ceiling((bed.MaxZ + ReachM - cornerZ) / cell));
                for (int j = bj0; j <= bj1; j++)
                {
                    for (int i = bi0; i <= bi1; i++)
                    {
                        int k = (j - j0) * wide + i - i0;
                        if (distance[k] > 0f) distance[k] = Math.Min(distance[k], bed.Distance(cornerX + i * cell, cornerZ + j * cell));
                    }
                }
            }

            double area = (double)cell * cell;
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    float d = distance[(j - j0) * wide + i - i0];
                    if (d > ReachM) continue;
                    float was = ground(i, j);
                    float now = HeightAt(cornerX + i * cell, cornerZ + j * cell, was, d, out bool onBed);
                    float change = now - was;
                    if (Math.Abs(change) < 0.01f) continue;
                    if (change > 0f) volume.Fill += change * area;
                    else volume.Cut -= change * area;
                    if (onBed) volume.DeepestM = Math.Max(volume.DeepestM, Math.Abs(change));
                    volume.Samples++;
                    set?.Invoke(i, j, now);
                }
            }

            return volume;
        }
    }
}
