using System;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Ticket validators on a drawn street stop (#1557): one a berth, so every vehicle that stands there has one beside it,
    /// at the price of <c>street_stop_costs.validator</c>. Unity-free.
    /// </summary>
    public sealed partial class StreetStopPlan
    {
        /// <summary>The stop gets validators (<see cref="StreetStopFlags.Validators"/>).</summary>
        public bool Validators { get; private set; }

        /// <summary>What a stop's validators cost, cents: one a berth; 0 where the ruleset prices none.</summary>
        public static long ValidatorsCents(int berths, StreetStopCosts costs = null, PriceFactors factors = null)
        {
            costs ??= StreetStopCosts.Current;
            return costs.Has(StreetStopKeys.Validator)
                ? costs.Part(StreetStopKeys.Validator).PriceCents(PartMeasure.One, factors ?? PriceFactors.Current) * Math.Max(1, berths)
                : 0L;
        }

        void FitValidators(bool wanted, StreetStopCosts costs, PriceFactors factors)
        {
            Validators = wanted;
            long cents = wanted ? ValidatorsCents(Berths, costs, factors) : 0L;
            if (cents > 0) Costs.Add((StreetStopKeys.Validator, cents));
        }
    }
}
