using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// What the economy asks of the firms' own sidings (#1363) as a month closes: the firm in the building pays the upkeep of
    /// its siding and the wages there. Null in <see cref="EconomyServices"/>: no firm has one.
    /// </summary>
    public interface IFirmSidings
    {
        /// <summary>
        /// Works out who pays for each terminal this month, before any firm is charged: the firms' shares are then in
        /// <see cref="MonthlyCents"/>, and the city's line on the budget is set to all the rest.
        /// </summary>
        void CloseMonth(EconomyWorld economy);

        /// <summary>What the firm at a site pays for its siding this month, cents; 0 for one without.</summary>
        long MonthlyCents(int siteId);
    }

    /// <summary>One freight terminal's running cost and who bears it: the city, or for a firm's siding the firm in its building.</summary>
    public struct TerminalBill
    {
        /// <summary>The premises (<see cref="Firm.SiteId"/>) whose firm pays; below 0: the city does, also for a siding whose firm has left.</summary>
        public int PayingSite;

        /// <summary>
        /// Its staff in the labour market. Whoever is still at work there is paid, also where a firm has just left and its
        /// people have not been let go yet.
        /// </summary>
        public int PostId;
        public long UpkeepCentsPerYear;

        /// <summary>A month of it, cents, as <see cref="StationBudget.MonthlyCents"/> sums the city's.</summary>
        public long MonthlyCents(Func<int, long> wages) => UpkeepCentsPerYear / 12 + (wages?.Invoke(PostId) ?? 0);
    }

    /// <summary>
    /// Shares the terminals' costs between the city and the firms (#1363). Both shares come from one list, worked out once as
    /// the month closes: a siding that changed hands since is paid by whoever has it then, and by nobody else.
    /// </summary>
    public sealed class FirmSidingBook : IFirmSidings
    {
        // TRANSLATORS: a line of the city's budget: what its railway goods terminals cost a month
        static readonly string s_BudgetName = Translations.Mark("Freight terminals: upkeep and staff");

        readonly Func<EconomyWorld, IReadOnlyList<TerminalBill>> m_Bills;
        readonly Dictionary<int, long> m_Due = new Dictionary<int, long>();

        /// <param name="bills">Every terminal's bill as things are when asked; null in a city without a firm's siding, whose budget then stays as it is.</param>
        public FirmSidingBook(Func<EconomyWorld, IReadOnlyList<TerminalBill>> bills) => m_Bills = bills ?? throw new ArgumentNullException(nameof(bills));

        public void CloseMonth(EconomyWorld economy)
        {
            m_Due.Clear();
            IReadOnlyList<TerminalBill> bills = m_Bills(economy);
            if (bills == null) return;
            Func<int, long> wages = economy.PublicStaff.MonthlyWagesCents;
            var trading = new HashSet<int>();
            foreach (Firm f in economy.Firms)
            {
                if (f.State == FirmState.Active) trading.Add(f.SiteId);
            }

            var shared = new List<TerminalBill>(bills.Count);
            foreach (TerminalBill bill in bills)
            {
                TerminalBill b = bill;
                if (b.PayingSite < 0 || !trading.Contains(b.PayingSite)) b.PayingSite = -1; // no firm is charged there: the city bears it
                else m_Due[b.PayingSite] = MonthlyCents(b.PayingSite) + b.MonthlyCents(wages);
                shared.Add(b);
            }

            BookCity(economy, shared);
        }

        /// <summary>The premises whose firm pays for a terminal and hires there; -1: the city does, or for a siding without a firm nobody hires.</summary>
        public static int PayingSite(TerminalModel terminal) => terminal.Firm != 0 && !terminal.FirmGone ? terminal.FirmSite : -1;

        public long MonthlyCents(int siteId) => m_Due.TryGetValue(siteId, out long cents) ? cents : 0;

        /// <summary>Sets the terminals' line on the city's budget: what no firm pays.</summary>
        public static void BookCity(EconomyWorld economy, IReadOnlyList<TerminalBill> bills)
        {
            long upkeep = 0;
            var posts = new List<int>();
            foreach (TerminalBill b in bills)
            {
                if (b.PayingSite >= 0) continue;
                upkeep += b.UpkeepCentsPerYear;
                posts.Add(b.PostId);
            }

            economy.Budget.SetRecurring(TerminalBudget.UpkeepId, s_BudgetName, StationBudget.MonthlyCents(upkeep, 0, posts, economy.PublicStaff.MonthlyWagesCents));
        }
    }
}
