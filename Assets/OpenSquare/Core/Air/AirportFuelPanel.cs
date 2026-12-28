using System;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The fuel panel of an airport's card as pictures (issue #1441;
    /// docs/AVIATION.md "Fuel"): how full each tank picture is, how many days of
    /// cover are lit out of those wanted, and the day's demand beside what the
    /// pipelines and the road tankers bring, all on one scale. The numbers are
    /// <see cref="Status"/>'s, on mouse-over. Works from <see cref="AirportFuel.Status"/>.
    /// </summary>
    public sealed class AirportFuelPanel
    {
        /// <summary>The most tank pictures drawn; a farm of more has each stand for several.</summary>
        public const int MaxTanksDrawn = 10;

        /// <summary>The most day pictures drawn.</summary>
        public const int MaxDaysDrawn = 14;

        public FuelStatus Status;

        /// <summary>Whether the airport has a farm open (else the panel says only that).</summary>
        public bool HasFarm;

        /// <summary>The stock over the capacity, permille.</summary>
        public int StockPermille;

        /// <summary>Each tank picture's filling, permille, filled one after the other.</summary>
        public int[] Tanks = Array.Empty<int>();

        /// <summary>Each day picture's filling, permille: the days wanted (<see cref="AerodromeRules.FuelDaysPreferred"/>), lit as far as the stock covers.</summary>
        public int[] Days = Array.Empty<int>();

        /// <summary>The day's demand, the pipelines', the road tankers' and the railway's supply, permille of the largest of demand and supply.</summary>
        public int DemandPermille, PipelinePermille, RoadPermille, RailPermille;

        /// <summary>What comes by every way together, litres a day.</summary>
        public long SupplyL;

        /// <summary>Whether the supply keeps up with the demand.</summary>
        public bool KeepsUp;

        /// <summary>Whether the pipelines or the road are cut off today.</summary>
        public bool PipelineDown, RoadDown;

        public static AirportFuelPanel Of(AirportPlan plan, long day, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            var p = new AirportFuelPanel();
            if (plan == null) return p;
            p.Status = AirportFuel.Status(plan, day, r);
            p.HasFarm = p.Status.Farms > 0;
            p.SupplyL = p.Status.PipelineL + p.Status.RoadL + p.Status.RailL;
            p.KeepsUp = p.SupplyL >= p.Status.DemandPerDayL;
            p.PipelineDown = plan.Count(AirportPartKind.FuelPipeline) > 0 && day != long.MinValue && plan.Fuel.PipelineDownUntil > day;
            p.RoadDown = plan.Count(AirportPartKind.FuelRack) > 0 && day != long.MinValue && plan.Fuel.RoadDownUntil > day;
            p.StockPermille = Permille(p.Status.StockL, p.Status.CapacityL);
            p.Tanks = Fill(Math.Min(MaxTanksDrawn, Math.Max(p.HasFarm ? 1 : 0, p.Status.Tanks)), p.StockPermille / 1000.0);

            int days = Math.Max(1, Math.Min(MaxDaysDrawn, (int)Math.Ceiling(r.FuelDaysPreferred)));
            double share = double.IsPositiveInfinity(p.Status.CoverDays) ? p.Status.StockL > 0 ? 1 : 0 : p.Status.CoverDays / Math.Max(1e-6, Math.Min(days, r.FuelDaysPreferred));
            p.Days = Fill(p.HasFarm ? days : 0, share);

            long scale = Math.Max(p.Status.DemandPerDayL, p.SupplyL);
            p.DemandPermille = Permille(p.Status.DemandPerDayL, scale);
            p.PipelinePermille = Permille(p.Status.PipelineL, scale);
            p.RoadPermille = Permille(p.Status.RoadL, scale);
            p.RailPermille = Permille(p.Status.RailL, scale);
            return p;
        }

        static int Permille(long part, long whole) => whole <= 0 ? 0 : (int)Math.Max(0, Math.Min(1000, Math.Round(part * 1000.0 / whole)));

        /// <summary><paramref name="share"/> of <paramref name="count"/> pictures filled, the first ones first.</summary>
        static int[] Fill(int count, double share)
        {
            var fill = new int[count];
            double left = Math.Max(0, Math.Min(1, share)) * count;
            for (int i = 0; i < count; i++)
            {
                fill[i] = (int)Math.Round(Math.Max(0, Math.Min(1, left - i)) * 1000);
            }

            return fill;
        }
    }
}
