using System;
using System.IO;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Disasters
{
    /// <summary>
    /// The disaster relief fund (issue #768; docs/design/DISASTERS.md, "The
    /// relief fund"). Each closed month the city puts aside a chosen share of
    /// that month's taxes, up to a cap of a tenth of a year's revenue. After a
    /// disaster the fund pays the city's repair instalments while it has a
    /// balance, before the state's refund arrives; the refund is still worked
    /// out on the full bill. Integer arithmetic, so every machine agrees.
    /// </summary>
    public sealed class ReliefFund
    {
        /// <summary>The most of a month's taxes the player may set aside, per cent. 0 (the default) is off.</summary>
        public const int MaxRatePercent = 5;

        /// <summary>The balance stops growing at this share of a year's current revenue, bp.</summary>
        public const int CapBp = 1_000;

        /// <summary>The budget line money goes into the fund on, and the one it comes back on.</summary>
        public const string SetAsideLine = "relief:set-aside", PayoutLine = "relief:payout";

        /// <summary>The save layout (<see cref="Write"/>).</summary>
        public const int SaveVersion = 1;

        public long BalanceCents { get; private set; }
        public int RatePercent { get; private set; }

        /// <summary>The latest month set aside for (year × 12 + month − 1), <see cref="int.MinValue"/> before the first.</summary>
        public int LastMonth { get; private set; } = int.MinValue;

        /// <summary>Everything ever paid out of the fund, cents.</summary>
        public long PaidOutCents { get; private set; }

        public void SetRate(int percent) => RatePercent = Math.Max(0, Math.Min(MaxRatePercent, percent));

        /// <summary>The most the fund holds with this budget's revenue, cents.</summary>
        public static long CapCents(MunicipalBudget budget)
        {
            if (budget == null || budget.History.Count == 0) return 0;
            int months = Math.Min(12, budget.History.Count);
            long sum = 0;
            for (int i = budget.History.Count - months; i < budget.History.Count; i++) sum += budget.History[i].CurrentRevenue;
            return sum <= 0 ? 0 : sum * 12 / months / 10_000 * CapBp;
        }

        /// <summary>
        /// Sets money aside for the budget's latest closed month, once. Nothing
        /// while the rate is 0, the fund is full, the treasury cannot pay it or
        /// money is unlimited. Returns what moved, cents.
        /// </summary>
        public long MonthClosed(MunicipalBudget budget)
        {
            if (budget == null || budget.History.Count == 0) return 0;
            BudgetMonth closed = budget.History[budget.History.Count - 1];
            int month = closed.Year * 12 + closed.Month - 1;
            if (month <= LastMonth) return 0;
            LastMonth = month;
            if (RatePercent <= 0 || budget.UnlimitedMoney) return 0;
            long taxes = 0;
            foreach (var line in closed.Income)
            {
                if (line.Key.StartsWith("tax:", StringComparison.Ordinal)) taxes += line.Value;
            }

            long amount = Math.Min(taxes / 100 * RatePercent, CapCents(budget) - BalanceCents);
            if (amount <= 0 || !budget.CanAfford(amount)) return 0;
            budget.Pay(SetAsideLine, amount);
            BalanceCents += amount;
            return amount;
        }

        /// <summary>
        /// Pays a repair instalment on <paramref name="line"/>: from the fund as
        /// far as it goes, the rest from the treasury. False, with nothing
        /// moved, when the treasury cannot pay the rest.
        /// </summary>
        public bool TryPay(MunicipalBudget budget, string line, long cents)
        {
            if (budget == null || cents <= 0) return true;
            long covered = budget.UnlimitedMoney ? 0 : Math.Min(BalanceCents, cents);
            long rest = cents - covered;
            if (rest > 0 && !budget.CanAfford(rest)) return false;
            Pay(budget, line, cents);
            return true;
        }

        /// <summary>
        /// Pays a repair already done or that cannot wait (a flood's, a storm-felled line's, issues #1642 and #1817):
        /// from the fund as far as it goes, the rest from the treasury even if that takes it below zero.
        /// </summary>
        public void Pay(MunicipalBudget budget, string line, long cents)
        {
            if (budget == null || cents <= 0) return;
            long covered = budget.UnlimitedMoney ? 0 : Math.Min(BalanceCents, cents);
            if (covered > 0)
            {
                BalanceCents -= covered;
                PaidOutCents += covered;
                budget.Receive(PayoutLine, covered);
            }

            budget.Pay(line, cents);
        }

        public void Write(BinaryWriter o)
        {
            o.Write(BalanceCents);
            o.Write(RatePercent);
            o.Write(LastMonth);
            o.Write(PaidOutCents);
        }

        public static ReliefFund Read(BinaryReader i, int version)
        {
            if (version < 1 || version > SaveVersion) throw new InvalidDataException($"relief fund: unknown layout {version}");
            var fund = new ReliefFund { BalanceCents = Math.Max(0, i.ReadInt64()) };
            fund.SetRate(i.ReadInt32());
            fund.LastMonth = i.ReadInt32();
            fund.PaidOutCents = Math.Max(0, i.ReadInt64());
            return fund;
        }
    }
}
