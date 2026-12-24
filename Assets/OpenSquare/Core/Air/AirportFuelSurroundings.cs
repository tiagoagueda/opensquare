using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Air
{
    /// <summary>What stands or runs near a fuel farm outside the airport (issue #1442).</summary>
    public enum FuelNeighbourKind : byte
    {
        Homes,

        /// <summary>Where the public gathers: shops, schools and the other services, stations.</summary>
        Public,

        /// <summary>A street, road or railway on the surface.</summary>
        Road,
    }

    /// <summary>One building or road near a fuel farm, on the map in metres.</summary>
    public sealed class FuelNeighbour
    {
        public FuelNeighbourKind Kind;

        /// <summary>A building's outline (at least three corners) or a road's centre line.</summary>
        public readonly List<(float x, float z)> Points = new List<(float x, float z)>();

        /// <summary>Half a road's width, metres.</summary>
        public float HalfWidth;

        public FuelNeighbour(FuelNeighbourKind kind, float halfWidth = 0f)
        {
            Kind = kind;
            HalfWidth = halfWidth;
        }
    }

    /// <summary>
    /// The public-area check of the fuel farms (issue #1442, decision AF1's
    /// distance): homes and places where the public gathers within
    /// <see cref="AerodromeRules.FuelPublicDistanceM"/> of a farm, and public roads
    /// and railways within <see cref="AerodromeRules.FuelRoadDistanceM"/>. Warnings, as
    /// the terminal's distance is; the nearest of each kind is named. The
    /// simulation gathers what is there.
    /// </summary>
    public static class AirportFuelSurroundings
    {
        /// <summary>How far round a farm there is anything to look for, metres.</summary>
        public static double ReachM(AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            return Math.Max(r.FuelPublicDistanceM, r.FuelRoadDistanceM);
        }

        /// <summary>A farm's four corners on the map.</summary>
        public static List<(float x, float z)> Corners(AirportPart farm)
        {
            (float w, float d) = AirportPartCatalog.Size(farm);
            double h = farm.HeadingDeg * Math.PI / 180;
            float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h), a = w * 0.5f, b = d * 0.5f;
            (float x, float z) At(float across, float along) => (farm.At.x + fz * across + fx * along, farm.At.z - fx * across + fz * along);
            return new List<(float x, float z)> { At(-a, -b), At(a, -b), At(a, b), At(-a, b) };
        }

        /// <summary>The gap between a farm's site and a neighbour, metres (0 when they touch).</summary>
        public static double Gap(AirportPart farm, FuelNeighbour n)
        {
            if (n.Kind != FuelNeighbourKind.Road) return AirportFuel.PolygonGap(Corners(farm), n.Points);
            double best = double.MaxValue;
            for (int i = 0; i + 1 < n.Points.Count; i++)
            {
                (float x, float z) p = n.Points[i], q = n.Points[i + 1];
                double dx = q.x - p.x, dz = q.z - p.z;
                int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / 5));
                for (int s = 0; s <= steps; s++)
                {
                    double t = s / (double)steps;
                    best = Math.Min(best, AirportFuel.DistanceToFarm(farm, ((float)(p.x + dx * t), (float)(p.z + dz * t))));
                }
            }

            return best == double.MaxValue ? best : Math.Max(0, best - n.HalfWidth);
        }

        /// <summary>The warnings of a plan's fuel farms for what is round them.</summary>
        public static List<AirportFinding> Check(AirportPlan plan, IReadOnlyList<FuelNeighbour> neighbours, AerodromeRules rules = null)
        {
            var found = new List<AirportFinding>();
            if (plan == null || neighbours == null) return found;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            foreach (AirportPart farm in plan.Of(AirportPartKind.FuelFarm))
            {
                var nearest = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
                foreach (FuelNeighbour n in neighbours) nearest[(int)n.Kind] = Math.Min(nearest[(int)n.Kind], Gap(farm, n));
                void Warn(FuelNeighbourKind kind, double least, string message)
                {
                    double gap = nearest[(int)kind];
                    if (gap < least) found.Add(new AirportFinding(FindingLevel.Warn, message, farm.Id, DisplayUnits.Length(Math.Round(gap)), DisplayUnits.Length(Math.Round(least))));
                }

                // TRANSLATORS: A check of the airport tool: homes stand too near a fuel farm; {0} and {1} are lengths with their units.
                Warn(FuelNeighbourKind.Homes, r.FuelPublicDistanceM, Translations.Mark("Homes stand {0} from the fuel farm: keep {1}."));
                // TRANSLATORS: A check of the airport tool: shops, a school, a station or another place where the public gathers stands too near a fuel farm; {0} and {1} are lengths with their units.
                Warn(FuelNeighbourKind.Public, r.FuelPublicDistanceM, Translations.Mark("A public place is {0} from the fuel farm: keep {1}."));
                // TRANSLATORS: A check of the airport tool: a public road or a railway passes too near a fuel farm; {0} and {1} are lengths with their units.
                Warn(FuelNeighbourKind.Road, r.FuelRoadDistanceM, Translations.Mark("A road or railway passes {0} from the fuel farm: keep {1}."));
            }

            return found;
        }
    }
}
