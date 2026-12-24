using System.Collections.Generic;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Core.Surfaces
{
    /// <summary>What may be painted, and what it costs. Everything a player sends is held to these.</summary>
    public static class SurfaceRules
    {
        /// <summary>The most items a city's layer holds, and points one item has.</summary>
        public const int MaxItems = 65_535, MaxPoints = 128;

        public const float MinAreaSquareMetres = 1f, MaxAreaSquareMetres = 40_000f;
        public const float MinStripWidth = 0.2f, MaxStripWidth = 20f, MinStripLength = 0.5f, MaxStripLength = 2_000f;
        public const float MinScale = 0.25f, MaxScale = 4f;

        /// <summary>The farthest any two points of an item are apart, metres.</summary>
        public const float MaxExtent = 1_000f;

        /// <summary>Why the item cannot be laid, or <see cref="SurfaceProblem.None"/>. Shape only: what is under it is the game's to check.</summary>
        public static SurfaceProblem Check(SurfaceItem item)
        {
            SurfaceKindDef kind = item == null ? null : SurfaceKinds.Of(item.Kind);
            if (kind == null || item.Points == null) return SurfaceProblem.Unknown;
            if (item.Points.Length < kind.MinPoints) return SurfaceProblem.TooFewPoints;
            if (item.Points.Length > kind.MaxPoints) return SurfaceProblem.TooManyPoints;
            foreach (float2 p in item.Points)
            {
                if (!math.isfinite(p.x) || !math.isfinite(p.y)) return SurfaceProblem.Unknown;
                if (math.distance(p, item.Points[0]) > MaxExtent) return SurfaceProblem.TooLarge;
            }

            if (!math.isfinite(item.Yaw) || !math.isfinite(item.Scale) || !math.isfinite(item.Width)) return SurfaceProblem.Unknown;
            switch (item.Kind)
            {
                case SurfaceKind.Area:
                case SurfaceKind.Plaza:
                    SurfaceMaterial paving = SurfaceMaterials.Of(item.Material);
                    if (paving == null || !paving.Offered || item.Kind == SurfaceKind.Plaza && !paving.PavesPlazas) return SurfaceProblem.Unknown;
                    if (!SurfaceGeometry.IsSimple(item.Points)) return SurfaceProblem.CrossesItself;
                    double area = SurfaceGeometry.Area(item.Points);
                    if (area < (item.Kind == SurfaceKind.Plaza ? PlazaRules.MinSquareMetres : MinAreaSquareMetres)) return SurfaceProblem.TooSmall;
                    return area > MaxAreaSquareMetres ? SurfaceProblem.TooLarge : SurfaceProblem.None;
                case SurfaceKind.Strip:
                    SurfaceMaterial band = SurfaceMaterials.Of(item.Material);
                    if (band == null || !band.Offered) return SurfaceProblem.Unknown;
                    if (item.Width < MinStripWidth || item.Width > MaxStripWidth) return SurfaceProblem.Unknown;
                    float length = SurfaceGeometry.Length(item.Points);
                    return length < MinStripLength ? SurfaceProblem.TooSmall : length > MaxStripLength ? SurfaceProblem.TooLarge : SurfaceProblem.None;
                case SurfaceKind.Stamp:
                    return SurfaceStamps.Of(item.Material) == null || item.Scale < MinScale || item.Scale > MaxScale ? SurfaceProblem.Unknown : SurfaceProblem.None;
                default:
                    return Roads.Paint.RoadPaint.Check(item); // road markings (#1406)
            }
        }

        /// <summary>Square metres it covers (a strip's bends are not counted out).</summary>
        public static double SquareMetres(SurfaceItem item)
        {
            switch (item.Kind)
            {
                case SurfaceKind.Area:
                case SurfaceKind.Plaza: return SurfaceGeometry.Area(item.Points);
                case SurfaceKind.Strip: return SurfaceGeometry.Length(item.Points) * (double)item.Width;
                default: return Roads.Paint.RoadPaint.SquareMetres(item);
            }
        }

        /// <summary>What it costs to lay, cents: the surface by the square metre, a plaza's bed under it too; a stamp has its own price.</summary>
        public static long CostCents(SurfaceItem item)
        {
            if (item.Kind == SurfaceKind.Stamp) return SurfaceStamps.Of(item.Material)?.CostCents ?? 0;
            long each = SurfaceMaterials.CentsPerSquareMetre(item.Material);
            if (item.Kind == SurfaceKind.Plaza) each += RoadCostRules.Current.FootwayStructurePerSquareMetreCents;
            return (long)System.Math.Round(SquareMetres(item) * each);
        }

        /// <summary>What a plaza costs to clean and mend, cents a year; painted ground costs nothing.</summary>
        public static long UpkeepCentsPerYear(SurfaceItem item) =>
            item.Kind == SurfaceKind.Plaza ? (long)System.Math.Round(SquareMetres(item) * SurfaceMaterials.UpkeepCentsPerSquareMetre(item.Material)) : 0L;

        /// <summary>
        /// Points nearly on the line of their neighbours taken out, so a hand-drawn line is not
        /// refused for its points. The first and last stay.
        /// </summary>
        public static List<float2> Thinned(IReadOnlyList<float2> points, float tolerance)
        {
            var kept = new List<float2>();
            if (points.Count == 0) return kept;
            kept.Add(points[0]);
            Thin(points, 0, points.Count - 1, tolerance, kept);
            return kept;
        }

        static void Thin(IReadOnlyList<float2> points, int from, int to, float tolerance, List<float2> kept)
        {
            if (to <= from) return;
            int far = -1;
            float most = tolerance;
            for (int i = from + 1; i < to; i++)
            {
                float d = math.distance(points[i], SurfaceGeometry.Nearest(points[from], points[to], points[i]));
                if (d <= most) continue;
                most = d;
                far = i;
            }

            if (far >= 0)
            {
                Thin(points, from, far, tolerance, kept);
                Thin(points, far, to, tolerance, kept);
            }
            else
            {
                kept.Add(points[to]);
            }
        }
    }

    /// <summary>Why an item cannot be laid.</summary>
    public enum SurfaceProblem
    {
        None, Unknown, TooFewPoints, TooManyPoints, CrossesItself, TooSmall, TooLarge,
    }

    /// <summary>What a plaza is and does (#701): people cross it, and it is a little leisure to those near it.</summary>
    public static class PlazaRules
    {
        public const int MaxCorners = 64;
        public const double MinSquareMetres = 25;

        /// <summary>The most a plaza is worth as leisure (of 100), the size that is worth it, and how far people come for it.</summary>
        public const int LeisurePoints = 15;
        public const double FullSquareMetres = 10_000;
        public const float ReachMetres = 400f;

        /// <summary>The leisure plazas give a home: the best one's, by size, falling away to nothing at <see cref="ReachMetres"/> from its rim.</summary>
        public static int LeisureAt(IReadOnlyList<SurfaceItem> plazas, float2 home)
        {
            double best = 0;
            foreach (SurfaceItem plaza in plazas)
            {
                float off = SurfaceGeometry.DistanceToArea(plaza.World, home);
                if (off >= ReachMetres) continue;
                double size = System.Math.Min(1.0, System.Math.Sqrt(SurfaceGeometry.Area(plaza.World) / FullSquareMetres));
                best = System.Math.Max(best, LeisurePoints * size * (1.0 - off / ReachMetres));
            }

            return (int)System.Math.Round(best);
        }
    }
}
