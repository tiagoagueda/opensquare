using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// Plants on the map's underground heat (issue #1812, docs/GEOLOGY.md
    /// "Geothermal plants"): a pair of deep wells that warms the district
    /// heating, and a power plant where volcanic ground is hot close to the
    /// surface. Like <see cref="GasWells"/> they open where surveys show enough
    /// heat within reach and inside a permit for it, draw it out of the
    /// deposits' saved layers, and give less as the ground cools. Pure: the
    /// utility system keeps each plant's running state.
    /// </summary>
    public static class GeothermalWells
    {
        public const string HeatTypeId = "heat.geothermal_plant";
        public const string PowerTypeId = "power.geothermal";

        /// <summary>The resource its deposits and permits go by.</summary>
        public const string Resource = "geothermal";

        /// <summary>
        /// Heat turned into electricity, thousandths: the 12 % average of 94 plants
        /// (Zarrouk and Moon, "Efficiency of geothermal power plants: a
        /// worldwide review", Geothermics 51, 2014).
        /// </summary>
        public const int PowerPermille = 120;

        /// <summary>
        /// A power plant needs rock hot enough for steam, which is close to the
        /// surface only on volcanic ground: deposits that begin above this
        /// depth, metres. Pico Vermelho in the Azores (10 MW) draws on 240 to
        /// 300 degrees from 1 km down; under the Paris basin 1.7 km gives 70.
        /// </summary>
        public const float HotDepthM = 1_000f;

        /// <summary>How fast a field gives up its heat, years, as for gas (<see cref="GasWells.DeclineYears"/>).</summary>
        public const double DeclineYears = 5;

        /// <summary>Heat owed to the deposits before it is taken out of them, MWh.</summary>
        public const double TakeMwh = 200;

        /// <summary>Its place among heating sources, cents a MWh: after waste heat, which is lost if not used, and before any fuel.</summary>
        public const long HeatMeritCentsPerMwh = 1;

        const double HoursPerYear = 8_760;

        public static bool IsWell(FacilityType type) => type != null && (type.Id == HeatTypeId || type.Id == PowerTypeId);

        /// <summary>Heat drawn from the ground to give so many watts, watts.</summary>
        public static double HeatWatts(FacilityType type, long outputWatts) =>
            type?.Id == PowerTypeId ? Math.Max(0, outputWatts) * 1000.0 / PowerPermille : Math.Max(0, outputWatts);

        /// <summary>The cells a plant draws on, by Z then X; for a power plant only those hot close to the surface.</summary>
        static List<(int i, int j)> Cells(ResourceDeposits deposits, FacilityType type, MapPoint at)
        {
            List<(int i, int j)> cells = deposits.CellsAround(at.X, at.Z, ExtractionReach.Radius(Resource, GasWells.FloorAreaM2(type)));
            if (type.Id != PowerTypeId) return cells;
            float hotY = ExtractionSites.SurfaceY(deposits, at) - HotDepthM;
            cells.RemoveAll(c =>
            {
                Deposit[] found = deposits.DepositsAt(ResourceKind.Geothermal, c.i, c.j);
                return found.Length == 0 || found[0].TopY < hotY;
            });
            return cells;
        }

        /// <summary>The heat left within reach, MWh: what surveys show, or the truth.</summary>
        public static double Mwh(ResourceDeposits deposits, FacilityType type, MapPoint at, ResourceView view)
        {
            if (deposits == null || type == null) return 0;
            double sum = 0;
            foreach ((int i, int j) in Cells(deposits, type, at)) sum += deposits.RemainingAt(ResourceKind.Geothermal, i, j, view);
            return sum;
        }

        /// <summary>The heat a plant draws at its full rate over the years it is to last, MWh.</summary>
        public static double FullMwh(FacilityType type) => HeatWatts(type, type?.Capacity ?? 0) / 1e6 * HoursPerYear * DeclineYears;

        /// <summary>Why a plant cannot be put at a place, or null: surveys must show the heat for half its rate, inside a permit.</summary>
        public static string Refusal(ResourceDeposits deposits, ExtractionPermits permits, FacilityType type, MapPoint at)
        {
            if (Mwh(deposits, type, at, ResourceView.Known) < FullMwh(type) / 2)
            {
                return type.Id == PowerTypeId
                    ? Translations.Mark("Not enough heat close to the surface is known here: it takes volcanic ground, and a survey of it.")
                    : Translations.Mark("Not enough underground heat is known here: survey the ground for it first.");
            }

            return permits != null && !permits.Covers(Resource, at)
                ? Translations.Mark("Needs an environmental permit for geothermal heat here.")
                : null;
        }

        /// <summary>What a plant can give now, watts, with so much heat left in its reach: less once that would not last <see cref="DeclineYears"/>.</summary>
        public static long Capacity(FacilityType type, double remainingMwh)
        {
            if (type == null || type.Capacity <= 0 || !(remainingMwh > 0)) return 0;
            double full = FullMwh(type);
            long cap = remainingMwh >= full ? type.Capacity : (long)Math.Floor(type.Capacity * (remainingMwh / full));
            return cap * 1000 < type.Capacity * GasWells.WorkedOutPermille ? 0 : cap;
        }

        /// <summary>
        /// A plant's step after a solve: the heat it drew joins what it owes;
        /// once that adds up to <see cref="TakeMwh"/> (or when
        /// <paramref name="measure"/> asks) it is taken out of the deposits,
        /// shared by what each cell holds, and what is left is measured again.
        /// </summary>
        public static void Step(ResourceDeposits deposits, FacilityType type, MapPoint at, long outputW, long elapsedMs,
            ref double owedMwh, ref double remainingMwh, bool measure)
        {
            if (elapsedMs > 0) owedMwh += HeatWatts(type, outputW) / 1e6 * (elapsedMs / 3_600_000.0);
            if (!measure && owedMwh < TakeMwh) return;
            double left = Mwh(deposits, type, at, ResourceView.True);
            if (left > 0 && owedMwh > 0)
            {
                double share = Math.Min(1.0, owedMwh / left);
                NumberLayer taken = deposits.Extracted(ResourceKind.Geothermal);
                foreach ((int i, int j) in Cells(deposits, type, at)) taken.Add(i, j, (float)(deposits.Remaining(ResourceKind.Geothermal, i, j) * share));
                taken.Flush();
                left *= 1.0 - share;
            }

            owedMwh = 0;
            remainingMwh = left;
        }
    }
}
