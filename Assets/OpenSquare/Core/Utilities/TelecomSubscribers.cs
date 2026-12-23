using System;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// Who subscribes to a private telecom operator, and what they pay (issue
    /// #1412). A building takes fibre from the operator whose cable it is
    /// joined to, and its residents' phones are with the operator whose mast
    /// serves them best. How many of them subscribe follows the price, against
    /// the ruleset's customary one, and for phones the speed the cell gives.
    /// Counts are thousandths, so a lone house weighs its share. Integers only:
    /// every machine counts the same.
    /// </summary>
    public static class TelecomSubscribers
    {
        const int Whole = 10_000;

        /// <summary>
        /// The share that subscribes at <paramref name="priceCents"/>, basis
        /// points: <paramref name="takeUpBp"/> at the customary price, falling in
        /// a straight line as the price rises and rising as it falls, from nobody
        /// to everybody.
        /// </summary>
        public static int TakeUpBp(int takeUpBp, long priceCents, long customaryCents, int sensitivityBp)
        {
            if (customaryCents <= 0) return Clamp(takeUpBp);
            long change = (priceCents - customaryCents) * sensitivityBp / customaryCents;
            return Clamp(takeUpBp * (Whole - change) / Whole);
        }

        /// <summary>
        /// How much of the mobile take-up a cell giving <paramref name="kbps"/>
        /// keeps, basis points: all of it from the rules' share of the speed
        /// people expect at home that year, down to the rules' floor at none.
        /// </summary>
        public static int QualityBp(long kbps, long expectedKbps, TelecomOperatorRules rules)
        {
            long wanted = Math.Max(1, expectedKbps * rules.MobileSpeedShareBp / Whole);
            long got = Math.Max(0, Math.Min(kbps, wanted));
            return Clamp(rules.SlowTakeUpBp + (Whole - rules.SlowTakeUpBp) * got / wanted);
        }

        /// <summary>The phones of <paramref name="homes"/> homes, thousandths, when <paramref name="phonePermille"/> of people carry one.</summary>
        public static long PhonesMilli(int homes, int phonePermille, TelecomOperatorRules rules) =>
            Math.Max(0, homes) * (long)rules.PhonesPerHomeMilli * phonePermille / 1000;

        /// <summary>Fibre lines a building takes, thousandths.</summary>
        public static long FibreMilli(in TelecomCustomer c, TelecomPrices prices, TelecomOperatorRules rules) =>
            c.FibreOperator == null ? 0
                : c.Premises * 1000L * TakeUpBp(rules.FibreTakeUpBp, prices.FibreCents, rules.FibrePriceCents, rules.PriceSensitivityBp) / Whole;

        /// <summary>Mobile subscriptions its residents take, thousandths.</summary>
        public static long MobileMilli(in TelecomCustomer c, TelecomPrices prices, TelecomOperatorRules rules) =>
            c.MobileOperator == null ? 0
                : c.PhonesMilli * TakeUpBp(rules.MobileTakeUpBp, prices.MobileCents, rules.MobilePriceCents, rules.PriceSensitivityBp) / Whole * c.QualityBp / Whole;

        /// <summary>A building's month with the private operators that serve it, cents: 0 where none does.</summary>
        public static long BillCents(in TelecomCustomer c, TelecomOperators operators, TelecomOperatorRules rules)
        {
            if (!c.Any) return 0;
            TelecomPrices fibre = operators.PricesOf(c.FibreOperator, rules), mobile = operators.PricesOf(c.MobileOperator, rules);
            return FibreMilli(c, fibre, rules) * fibre.FibreCents / 1000 + MobileMilli(c, mobile, rules) * mobile.MobileCents / 1000;
        }

        static int Clamp(long bp) => (int)Math.Max(0, Math.Min(Whole, bp));
    }
}
