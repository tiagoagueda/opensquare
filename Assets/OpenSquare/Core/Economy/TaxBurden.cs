using System;

namespace OpenSquare.Core.Economy
{
    /// <summary>
    /// How much heavier the local taxes are than under the ruleset's own
    /// rates, weighed by what they raise (issue #1787): each tax counts for
    /// the part of a typical household's income, or of a typical firm's
    /// profit, that its rate takes, so a point on wages weighs more than one
    /// on purchases, a tax that brings in little changes little, and nothing
    /// is capped: a rate at five times the ruleset's weighs as what it takes.
    /// The ruleset's own rates are neutral. Newcomers
    /// (<see cref="ArrivalsPermille"/>) and new firms and the space they look
    /// for (<see cref="BusinessPermille"/>) go by it; voters by their own bills.
    /// District rates are left out: it is the town newcomers compare.
    /// </summary>
    public static class TaxBurden
    {
        /// <summary>Of a household's income, percent: what it spends on taxed purchases.</summary>
        public const int PurchasesPercent = 60;

        /// <summary>
        /// A typical home's value, months of the income of the household in it: about 30 % of it
        /// goes on rent, and a home sells for 200 months of rent (<see cref="RentMarket.PriceMonths"/>).
        /// </summary>
        public const int HomeValueMonths = 60;

        /// <summary>The value of a typical firm's premises, months of its profit: 17 to 29 in the towns of TownBalanceTests.</summary>
        public const int PremisesValueMonths = 24;

        /// <summary>Of those who would move in, thousandths that stay away for each 1 % of income the taxes take over the neutral rates.</summary>
        public const int ArrivalsLostPerPercent = 40;

        /// <summary>Of new firms and the space firms look for, thousandths lost for each 1 % of profit the taxes take over the neutral rates.</summary>
        public const int BusinessLostPerPercent = 30;

        /// <summary>What the local taxes take of a typical household's income over the ruleset's own rates, basis points; below 0 when they take less.</summary>
        public static int HouseholdsBp(MunicipalBudget budget) => Excess(budget, WeightOnHouseholds);

        /// <summary>What they take of a typical firm's profit over the ruleset's own rates, basis points.</summary>
        public static int BusinessBp(MunicipalBudget budget) => Excess(budget, WeightOnBusiness);

        /// <summary>Share of the households who would move in that still do, thousandths: 1000 at the neutral rates, more under lighter taxes.</summary>
        public static int ArrivalsPermille(int householdsBp) => Permille(householdsBp, ArrivalsLostPerPercent);

        /// <summary>Share of the new firms, and of the space firms look for, that is left, thousandths.</summary>
        public static int BusinessPermille(int businessBp) => Permille(businessBp, BusinessLostPerPercent);

        static int Permille(int excessBp, int lostPerPercent) => (int)Math.Max(0, 1000 - (long)excessBp * lostPerPercent / 100);

        static int Excess(MunicipalBudget budget, Func<IFiscalRules, TaxRate, long> weightBp)
        {
            if (budget?.Rules == null) return 0;
            long sum = 0;
            foreach (TaxRate neutral in budget.Rules.Taxes)
            {
                sum += (budget.TaxRateBp(neutral.Id) - neutral.RateBp) * weightBp(budget.Rules, neutral);
            }

            return (int)(sum / EconomyMath.BasisPoints);
        }

        /// <summary>The tax's base as a share of a typical household's income, basis points.</summary>
        static long WeightOnHouseholds(IFiscalRules rules, TaxRate t) => t.Base switch
        {
            TaxBase.Income => EconomyMath.BasisPoints,
            TaxBase.IncomeTaxCollected => rules.StateIncomeTaxBp,
            TaxBase.Sales => PurchasesPercent * 100L,
            TaxBase.Property when t.Scope != PropertyScope.Business && t.Scope != PropertyScope.Rural => HomeValueMonths * EconomyMath.BasisPoints / 12,
            _ => 0,
        };

        /// <summary>The tax's base as a share of a typical firm's profit, basis points.</summary>
        static long WeightOnBusiness(IFiscalRules rules, TaxRate t) => t.Base switch
        {
            TaxBase.BusinessProfit => EconomyMath.BasisPoints,
            TaxBase.Property when t.Scope != PropertyScope.Homes && t.Scope != PropertyScope.Rural => PremisesValueMonths * EconomyMath.BasisPoints / 12,
            _ => 0,
        };
    }
}
