using System;

namespace OpenSquare.Core.Economy
{
    /// <summary>Where the money came from, for the treasury's cash flow bars (issue #415).</summary>
    public enum IncomeCategory : byte
    {
        Taxes,
        Fees,
        Tariffs,
        Grants,
        Sales,
        Other,
    }

    /// <summary>Where the money went, for the treasury's cash flow bars (issue #415).</summary>
    public enum SpendingCategory : byte
    {
        Upkeep,
        Construction,
        Loans,
        Programmes,
        Other,
    }

    /// <summary>
    /// Sorts the budget's ledger lines ("tax:income", "upkeep:water"; see
    /// <see cref="MunicipalBudget"/>) into the few groups the treasury view
    /// draws. A line it does not know goes to "other". Unity-free.
    /// </summary>
    public static class TreasuryCategories
    {
        public static IncomeCategory OfIncome(string line)
        {
            if (Starts(line, "tax:")) return IncomeCategory.Taxes;
            if (Starts(line, "fee:")) return IncomeCategory.Fees;
            if (Starts(line, "tariff:") || line == "concession:rent" || line == "concession:penalties") return IncomeCategory.Tariffs;
            if (Starts(line, "transfer:") || Starts(line, "grant:") || Starts(line, "cofunding:") || Starts(line, "refund:") || Starts(line, "recovery:")) return IncomeCategory.Grants;
            if (Starts(line, "sales:") || Starts(line, "sale:") || Starts(line, "trade:") || Starts(line, "assets:") || Starts(line, "attractions:") || Starts(line, "events:")
                || line == "transit:vehicle_sales") return IncomeCategory.Sales;
            return IncomeCategory.Other;
        }

        public static SpendingCategory OfSpending(string line)
        {
            if (Starts(line, "upkeep:") || Starts(line, "backlog:") || Starts(line, "repairs:") || Starts(line, "flood:") || Starts(line, "damage:") || line == "transit:operations" || line == "transit:concessions" || line == "transit:repairs") return SpendingCategory.Upkeep;
            if (Starts(line, "construction:") || Starts(line, "property:") || line == "transit:vehicles" || Starts(line, "dams:")) return SpendingCategory.Construction;
            if (Starts(line, "interest:") || Starts(line, "principal:") || Starts(line, "loan:") || line == "overdraft") return SpendingCategory.Loans;
            if (Starts(line, "disposal:") || Starts(line, "undertakers:") || Starts(line, "subsidy:") || Starts(line, "incentive:") || Starts(line, "relief:") || Starts(line, "social_housing:") || Starts(line, "clawback:")) return SpendingCategory.Programmes;
            return SpendingCategory.Other;
        }

        /// <summary>Money in each income category, in cents, from a month's income lines.</summary>
        public static long[] SumIncome(System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, long>> lines)
        {
            var sums = new long[Enum.GetValues(typeof(IncomeCategory)).Length];
            foreach (System.Collections.Generic.KeyValuePair<string, long> kv in lines) sums[(int)OfIncome(kv.Key)] += kv.Value;
            return sums;
        }

        /// <summary>Money out in each spending category, in cents, from a month's expense lines.</summary>
        public static long[] SumSpending(System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, long>> lines)
        {
            var sums = new long[Enum.GetValues(typeof(SpendingCategory)).Length];
            foreach (System.Collections.Generic.KeyValuePair<string, long> kv in lines) sums[(int)OfSpending(kv.Key)] += kv.Value;
            return sums;
        }

        static bool Starts(string line, string prefix) => line != null && line.StartsWith(prefix, StringComparison.Ordinal);
    }
}
