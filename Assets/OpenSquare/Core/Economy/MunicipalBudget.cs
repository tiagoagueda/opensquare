using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Core.Economy
{
    /// <summary>A bank loan to the municipality, repaid in equal monthly instalments.</summary>
    public sealed class Loan
    {
        public int Id { get; internal set; }
        public long PrincipalCents { get; internal set; }
        public long OutstandingCents { get; internal set; }
        public int RateBp { get; internal set; }
        public int MonthsLeft { get; internal set; }
        public long MonthlyPaymentCents { get; internal set; }
        public long TakenMs { get; internal set; }
    }

    public enum GrantStatus : byte
    {
        Applied,
        Approved,
        Rejected,
        Completed,
        ClawedBack,

        /// <summary>
        /// The whole project is spent; it settles (<see cref="Completed"/>) at the next month end, once
        /// nothing of it can be undone for its money any more (issue #1786). Last: saves keep the number.
        /// </summary>
        Met,
    }

    /// <summary>A project grant the municipality applied for, and how its conditions stand.</summary>
    public sealed class Grant
    {
        public int Id { get; internal set; }
        public GrantRule Rule { get; internal set; }
        public GrantStatus Status { get; internal set; }
        public long AppliedMs { get; internal set; }
        public long DecisionMs { get; internal set; }
        public long DeadlineMs { get; internal set; }

        /// <summary>Spent so far on projects that meet the condition, in cents.</summary>
        public long SpentCents { get; internal set; }

        /// <summary>Applied for or running: another application for the same grant waits.</summary>
        public bool Open => Status == GrantStatus.Applied || Status == GrantStatus.Approved || Status == GrantStatus.Met;

        /// <summary>Whole project cost the grant expects: the grant plus the municipality's share.</summary>
        public long RequiredSpendCents => Rule.CoFundingBp >= EconomyMath.BasisPoints
            ? Rule.AmountCents
            : EconomyMath.MulDiv(Rule.AmountCents, EconomyMath.BasisPoints, EconomyMath.BasisPoints - Rule.CoFundingBp);
    }

    /// <summary>A monthly cost another system runs (a service, a utility), registered by id.</summary>
    public sealed class RecurringCost
    {
        public string Id;
        public string Name;
        public long MonthlyCents;
    }

    /// <summary>
    /// An incentive to attract firms: a business tax break for firms founded
    /// while it is on, and the municipality paying part of their rent.
    /// </summary>
    public sealed class Incentive
    {
        /// <summary>Industry id, or "*" for every industry.</summary>
        public string IndustryId;
        public int TaxReliefBp;
        public int Years;
        public int RentSubsidyBp;
    }

    /// <summary>One closed (or the current) month of the budget, line by line, in cents.</summary>
    public sealed class BudgetMonth
    {
        public int Year;
        public int Month;
        public readonly SortedDictionary<string, long> Income = new SortedDictionary<string, long>(StringComparer.Ordinal);
        public readonly SortedDictionary<string, long> Expenses = new SortedDictionary<string, long>(StringComparer.Ordinal);

        /// <summary>Taxes, fees, utility tariffs and transfers: the revenue the debt limit is measured on.</summary>
        public long CurrentRevenue;
        public long ClosingBalance;

        /// <summary>Taxes and fees the municipality could not collect (households without money).</summary>
        public long Uncollected;

        public long TotalIncome => Income.Values.Sum();
        public long TotalExpenses => Expenses.Values.Sum();
        public long Net => TotalIncome - TotalExpenses;
    }

    /// <summary>
    /// The municipality's money: taxes and fees at the rates the player sets
    /// within the ruleset's ranges, transfers from higher government, grants,
    /// bank loans under the legal debt limit, and the costs other systems
    /// charge. Ledger lines are named "kind:id" ("tax:income",
    /// "upkeep:water", "loan:3") so the panels can group them.
    /// </summary>
    public sealed partial class MunicipalBudget
    {
        public const int HistoryMonths = 36;

        readonly SortedDictionary<string, int> m_TaxRates = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly SortedDictionary<string, long> m_Fees = new SortedDictionary<string, long>(StringComparer.Ordinal);
        readonly SortedDictionary<string, RecurringCost> m_Recurring = new SortedDictionary<string, RecurringCost>(StringComparer.Ordinal);
        readonly List<Loan> m_Loans = new List<Loan>();
        readonly List<Grant> m_Grants = new List<Grant>();
        readonly List<Incentive> m_Incentives = new List<Incentive>();
        readonly List<BudgetMonth> m_History = new List<BudgetMonth>();
        int m_NextLoanId = 1;
        int m_NextGrantId = 1;

        public IFiscalRules Rules { get; private set; }
        public long BalanceCents { get; private set; }

        /// <summary>The cheat: spending never fails and the balance shows as unlimited.</summary>
        public bool UnlimitedMoney { get; set; }

        public BudgetMonth Current { get; private set; } = new BudgetMonth();

        /// <summary>Told of every movement of money: the ledger line and the cents, signed (in positive). The economy's treasury notes the big ones (issue #415).</summary>
        internal Action<string, long> Moved;

        /// <summary>Closed months, oldest first, at most <see cref="HistoryMonths"/>.</summary>
        public IReadOnlyList<BudgetMonth> History => m_History;

        public IReadOnlyList<Loan> Loans => m_Loans;
        public IReadOnlyList<Grant> Grants => m_Grants;
        public IReadOnlyList<Incentive> Incentives => m_Incentives;
        public IEnumerable<RecurringCost> RecurringCosts => m_Recurring.Values;

        public long DebtCents => m_Loans.Sum(l => l.OutstandingCents);

        /// <summary>Most debt the rules allow now, in cents.</summary>
        public long DebtLimitCents { get; private set; }

        public bool OverDebtLimit => DebtCents > DebtLimitCents;

        /// <summary>The no-debt-limit cheat (issue #894): loans may pass the debt limit and are made under the state's oversight too. Read from the game's setup.</summary>
        public static bool NoDebtLimit => GameSetup.Current?.Has(Cheats.NoDebtLimit) ?? false;

        /// <summary>The money grant (issue #894): a one-off sum credited to the budget, gentler than unlimited money.</summary>
        public void Grant(long cents)
        {
            if (cents > 0) Receive("grant:cheat", cents);
        }
        public bool Overdrawn => !UnlimitedMoney && BalanceCents < 0;

        /// <summary>Raised for notifications: (importance 0-3, title, body).</summary>
        /// <summary>Raised for notifications: importance 0-3, English title and body formats, their arguments.</summary>
        internal Action<int, string, string, object[]> Notify = (_, _, _, _) => { };

        /// <summary>As <see cref="Notify"/>, for a warning that bankruptcy is coming (the auto-pause rules, issue #709); unset, such warnings go to <see cref="Notify"/>.</summary>
        internal Action<int, string, string, object[]> NotifyBankruptcyWarning;

        void WarnOfBankruptcy(int importance, string title, string body, object[] args) =>
            (NotifyBankruptcyWarning ?? Notify)(importance, title, body, args);

        public MunicipalBudget(IFiscalRules rules, long calendarMs)
        {
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            BalanceCents = rules.StartingCashCents;
            foreach (TaxRate t in rules.Taxes) m_TaxRates[t.Id] = t.RateBp;
            foreach (FeeRule f in rules.Fees) m_Fees[f.Id] = f.AmountCents;
            StartMonth(calendarMs);
            DebtLimitCents = ComputeDebtLimit();
        }

        void StartMonth(long calendarMs)
        {
            Calendar.CalendarDate d = Calendar.GameCalendar.ToDate(calendarMs);
            Current = new BudgetMonth { Year = d.Year, Month = d.Month };
        }

        // ---------- Rates ----------

        public int TaxRateBp(string taxId) => m_TaxRates.TryGetValue(taxId, out int r) ? r : 0;
        public long FeeCents(string feeId) => m_Fees.TryGetValue(feeId, out long c) ? c : 0;

        // The rates the month running is charged at: those set when it began (issue #1786), so that raising one for the
        // month's last hour is worth nothing. Empty before a first month has closed (and in older saves): the rates set now count.
        readonly SortedDictionary<string, int> m_MonthTaxRates = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly SortedDictionary<string, long> m_MonthFees = new SortedDictionary<string, long>(StringComparer.Ordinal);

        /// <summary>The rate this month's monthly taxes (income, property, profit) are charged at; one set since counts from the next month.</summary>
        public int ChargedTaxRateBp(string taxId) => m_MonthTaxRates.TryGetValue(taxId, out int r) ? r : TaxRateBp(taxId);

        /// <summary>What a fee costs this month; an amount set since counts from the next month.</summary>
        public long ChargedFeeCents(string feeId) => m_MonthFees.TryGetValue(feeId, out long c) ? c : FeeCents(feeId);

        /// <summary>What a fee cost in the month closed last, for the tick that closes it: <see cref="ChargedFeeCents"/> is the next month's by then.</summary>
        public long ClosedFeeCents(string feeId) => m_ClosedFees.TryGetValue(feeId, out long c) ? c : ChargedFeeCents(feeId);

        void KeepMonthsRates()
        {
            m_MonthTaxRates.Clear();
            foreach (KeyValuePair<string, int> r in m_TaxRates) m_MonthTaxRates[r.Key] = r.Value;
            m_MonthFees.Clear();
            foreach (KeyValuePair<string, long> f in m_Fees) m_MonthFees[f.Key] = f.Value;
        }

        /// <summary>
        /// God mode (issue #329): the player acts as the state too, so the
        /// rates the state sets (<see cref="TaxRate.SetByState"/>) are theirs
        /// to set, within the ruleset's range, with <c>state.taxes</c>.
        /// </summary>
        public static bool GodMode;

        /// <summary>True when <paramref name="taxId"/> is a tax the state sets under <paramref name="rules"/>.</summary>
        public static bool IsStateTax(IFiscalRules rules, string taxId)
        {
            if (rules == null || taxId == null) return false;
            foreach (TaxRate t in rules.Taxes)
            {
                if (t.Id == taxId) return t.SetByState;
            }

            return false;
        }

        /// <summary>What setting the tax's rate needs: <c>state.taxes</c> for a tax the state sets, else <c>finance.taxes</c>.</summary>
        public static string TaxPermission(IFiscalRules rules, string taxId) =>
            IsStateTax(rules, taxId) ? Politics.Permissions.StateTaxes : Politics.Permissions.FinanceTaxes;

        /// <summary>True when the player may set the tax's rate at all: a municipal tax, or the state's in god mode.</summary>
        public static bool PlayerSets(IFiscalRules rules, string taxId) => GodMode || !IsStateTax(rules, taxId);

        /// <summary>Every tax on <paramref name="taxBase"/>, with the rate in force.</summary>
        public List<TaxRate> TaxesOn(TaxBase taxBase)
        {
            var list = new List<TaxRate>();
            TaxesOn(taxBase, list);
            return list;
        }

        /// <summary>As <see cref="TaxesOn(TaxBase)"/>, with the rates the month is charged at (<see cref="ChargedTaxRateBp"/>): for what is paid at month end.</summary>
        public List<TaxRate> MonthlyTaxesOn(TaxBase taxBase)
        {
            List<TaxRate> list = TaxesOn(taxBase);
            for (int i = 0; i < list.Count; i++)
            {
                TaxRate tax = list[i];
                tax.RateBp = ChargedTaxRateBp(tax.Id);
                list[i] = tax;
            }

            return list;
        }

        /// <summary>As <see cref="MonthlyTaxesOn"/>, with the rates the month closed last was charged at (<see cref="ClosedFeeCents"/>).</summary>
        public List<TaxRate> ClosedTaxesOn(TaxBase taxBase)
        {
            List<TaxRate> list = MonthlyTaxesOn(taxBase);
            for (int i = 0; i < list.Count; i++)
            {
                TaxRate tax = list[i];
                if (m_ClosedTaxRates.TryGetValue(tax.Id, out int rate)) tax.RateBp = rate;
                list[i] = tax;
            }

            return list;
        }

        /// <summary>As <see cref="TaxesOn(TaxBase)"/>, into a list of the caller's (cleared first), so a loop allocates nothing.</summary>
        public void TaxesOn(TaxBase taxBase, List<TaxRate> into)
        {
            into.Clear();
            foreach (TaxRate t in Rules.Taxes)
            {
                if (t.Base != taxBase) continue;
                TaxRate tax = t;
                tax.RateBp = TaxRateBp(t.Id);
                into.Add(tax);
            }
        }

        /// <summary>
        /// Takes a rate from the game's rule state (where <c>SetTaxRateCommand</c>
        /// stores what the player chose), without checks: the command checked.
        /// </summary>
        public void SyncTaxRate(string taxId, int rateBp)
        {
            // Under the state's recovery programme the rate cannot go below its floor (Bankruptcy.cs).
            if (m_TaxRates.ContainsKey(taxId)) m_TaxRates[taxId] = Math.Max(rateBp, TaxFloorBp(taxId));
        }

        /// <summary>Sets a tax rate. Returns an error message, or null when done.</summary>
        public string SetTaxRate(string taxId, int rateBp)
        {
            foreach (TaxRate t in Rules.Taxes)
            {
                if (t.Id != taxId) continue;
                // TRANSLATORS: A text in the municipal budget. {0} is the t
                if (t.SetByState) return Translations.T("{0}: the state sets this rate.", Translations.T(t.Name));
                if (rateBp < t.MinRateBp || rateBp > t.MaxRateBp)
                    // TRANSLATORS: A text in the municipal budget. {0} is the t; {1} is a percentage; {2} is a percentage
                    return Translations.T("{0}: the rules allow {1} to {2}.", Translations.T(t.Name), Percent(t.MinRateBp), Percent(t.MaxRateBp));
                if (rateBp < TaxFloorBp(taxId))
                    // TRANSLATORS: A text in the municipal budget. {0} is the t; {1} is a percentage
                    return Translations.T("{0}: under the state's recovery programme it stays at {1}.", Translations.T(t.Name), Percent(TaxFloorBp(taxId)));
                m_TaxRates[taxId] = rateBp;
                return null;
            }

            // TRANSLATORS: A text in the municipal budget. {0} is the tax id
            return Translations.T("There is no tax '{0}' in these rules.", taxId);
        }

        public string SetFee(string feeId, long cents)
        {
            foreach (FeeRule f in Rules.Fees)
            {
                if (f.Id != feeId) continue;
                if (cents < f.MinCents || cents > f.MaxCents)
                    // TRANSLATORS: A text in the municipal budget. {0} is the t; {1} is an amount of money; {2} is an amount of money
                    return Translations.T("{0}: the rules allow {1} to {2} a month.", Translations.T(f.Name), Money(f.MinCents), Money(f.MaxCents));
                m_Fees[feeId] = cents;
                return null;
            }

            // TRANSLATORS: A text in the municipal budget. {0} is the fee id
            return Translations.T("There is no fee '{0}' in these rules.", feeId);
        }

        // ---------- Money in and out ----------

        public void Receive(string line, long cents)
        {
            if (cents == 0) return;
            BalanceCents += cents;
            Moved?.Invoke(line, cents);
            Current.Income.TryGetValue(line, out long v);
            Current.Income[line] = v + cents;
            if (line.StartsWith("tax:", StringComparison.Ordinal) || line.StartsWith("fee:", StringComparison.Ordinal) || line.StartsWith("transfer:", StringComparison.Ordinal) ||
                line.StartsWith("tariff:", StringComparison.Ordinal) || line == "concession:rent")
            {
                Current.CurrentRevenue += cents;
            }
        }

        public void Pay(string line, long cents)
        {
            if (cents == 0) return;
            if (!UnlimitedMoney) BalanceCents -= cents;
            Moved?.Invoke(line, -cents);
            Current.Expenses.TryGetValue(line, out long v);
            Current.Expenses[line] = v + cents;
        }

        /// <summary>
        /// Gives back what the city paid for something built, on a <c>refund:</c> line, and takes it off the
        /// grants that counted it (<paramref name="tags"/>, as it was reported to
        /// <see cref="ReportProject(long, string[])"/>): a grant is for what stands (issue #1786).
        /// </summary>
        public void Refund(string line, long cents, params string[] tags)
        {
            if (cents <= 0) return;
            Receive(line, cents);
            if (tags == null || tags.Length == 0) return;
            TakeOffWorks(tags[0], cents);
            long left = cents;
            for (int i = m_Grants.Count - 1; i >= 0 && left > 0; i--)
            {
                Grant g = m_Grants[i];
                if (g.Status != GrantStatus.Approved && g.Status != GrantStatus.Met || Array.IndexOf(tags, g.Rule.Requires) < 0) continue;
                long off = Math.Min(left, g.SpentCents);
                g.SpentCents -= off;
                left -= off;
                if (g.SpentCents < g.RequiredSpendCents) g.Status = GrantStatus.Approved;
            }
        }

        /// <summary>
        /// Whether a one-off cost can be paid now (the cheat always can). Under
        /// the state's recovery programme it must also fit the month's spending
        /// ceiling (<see cref="OversightSpendingCapCents"/>).
        /// </summary>
        public bool CanAfford(long cents) => UnlimitedMoney || (BalanceCents >= cents && WithinOversightCeiling(cents));

        public void NoteUncollected(long cents) => Current.Uncollected += cents;

        /// <summary>
        /// Adds or replaces a monthly cost; 0 removes it. The game's difficulty
        /// scales it (<see cref="GameSetup.UpkeepPercent"/>, #645): callers give
        /// the full cost, and the budget keeps and saves the scaled one.
        /// </summary>
        public void SetRecurring(string id, string name, long monthlyCents)
        {
            monthlyCents = Difficulty.Scale(monthlyCents, GameSetup.Current.UpkeepPercent);
            if (monthlyCents <= 0) m_Recurring.Remove(id);
            else m_Recurring[id] = new RecurringCost { Id = id, Name = name ?? id, MonthlyCents = monthlyCents };
        }

        public void SetIncentive(Incentive incentive)
        {
            m_Incentives.RemoveAll(i => i.IndustryId == incentive.IndustryId);
            if (incentive.TaxReliefBp > 0 || incentive.RentSubsidyBp > 0) m_Incentives.Add(incentive);
        }

        public Incentive IncentiveFor(string industryId) =>
            m_Incentives.FirstOrDefault(i => i.IndustryId == industryId) ?? m_Incentives.FirstOrDefault(i => i.IndustryId == "*");

        /// <summary>
        /// How much likelier a firm is to be founded for an incentive, bp of
        /// its chance (issue #1786): the share of its rent paid, and of its
        /// taxes waived as far as they are worth anything. Relief from taxes
        /// at the most the law allows counts whole, from taxes at a tenth of
        /// it a tenth, and nothing where the state sets them all.
        /// </summary>
        public int IncentiveBoostBp(Incentive incentive)
        {
            if (incentive == null || incentive.Years <= 0) return 0;
            long rates = 0, most = 0;
            foreach (TaxRate t in Rules.Taxes)
            {
                bool business = t.Base == TaxBase.BusinessProfit || t.Base == TaxBase.Property && t.Scope != PropertyScope.Homes;
                if (!business || t.SetByState || t.MaxRateBp <= 0) continue;
                rates += TaxRateBp(t.Id);
                most += t.MaxRateBp;
            }

            long relief = most > 0 ? EconomyMath.MulDiv(incentive.TaxReliefBp, Math.Min(rates, most), most) : 0;
            return (int)relief + incentive.RentSubsidyBp;
        }

        /// <summary>Whole currency units, in the language's number style, for messages.</summary>
        public static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        static string DeadlineText(long calendarMs)
        {
            Calendar.CalendarDate d = Calendar.GameCalendar.ToDate(calendarMs);
            return d.Year.ToString("0000", System.Globalization.CultureInfo.InvariantCulture) + "-" + d.Month.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        static string Percent(int bp) => DisplayUnits.Number(bp / 100.0, "0.##") + " %";

        // ---------- Loans ----------

        /// <summary>Yearly interest a bank would charge on a new loan that brings debt to <paramref name="debtAfter"/>.</summary>
        public int OfferedRateBp(long debtAfter)
        {
            DebtRule r = Rules.Debt;
            // The base rate plus what the credit rating costs (CreditRating.cs, issue #747).
            long premium = CreditRating.PremiumBp(RatingWithDebt(debtAfter).Grade, r.RiskPremiumBp);
            return (int)Math.Min(5000, r.BaseInterestBp + premium);
        }

        /// <summary>Equal monthly payment that repays <paramref name="principal"/> in <paramref name="months"/> at a yearly rate.</summary>
        public static long Annuity(long principal, int rateBp, int months)
        {
            if (months <= 0) return principal;
            if (rateBp <= 0) return (principal + months - 1) / months;
            decimal r = rateBp / 10000m / 12m;
            decimal growth = 1m;
            for (int i = 0; i < months; i++) growth *= 1m + r;
            decimal payment = principal * r * growth / (growth - 1m);
            return (long)decimal.Ceiling(payment);
        }

        /// <summary>No bank lends in this game: the challenge modifier "Tight budget" (#654).</summary>
        public static bool NoLoans => Goals.GoalRunSession.Has(Goals.GoalModifiers.TightBudget);

        // TRANSLATORS: Why the city cannot borrow. {0} is the name of a challenge rule chosen for the game, "Tight budget"
        public static string NoLoansReason => Translations.T("No bank lends to the city in this game: {0}", Goals.GoalModifiers.NameOf(Goals.GoalModifiers.TightBudget));

        /// <summary>
        /// A new game on a scenario's starting city, whose budget comes with it: it begins with the money the scenario
        /// names (<paramref name="ownCents"/>, #1793), or with the city's own when it names none, cut under
        /// "Tight budget" (#654). Once, as the game starts.
        /// </summary>
        public void OpenStartingCity(long? ownCents) => BalanceCents = Goals.GoalModifiers.TightStart(ownCents ?? BalanceCents);

        /// <summary>Borrows from a bank. Returns an error message, or null when the money arrived.</summary>
        public string TakeLoan(long amountCents, int years, long calendarMs)
        {
            DebtRule rule = Rules.Debt;
            if (amountCents <= 0) return Translations.T("The amount must be above zero.");
            if (NoLoans) return NoLoansReason;
            if (UnderOversight && !NoDebtLimit) return Translations.T("Under the state's recovery programme the municipality cannot borrow.");
            // TRANSLATORS: A text in the municipal budget. {0} is the count
            if (years < 1 || years > rule.MaxYears) return Translations.N(rule.MaxYears, "Loans run for 1 to {0} year.", "Loans run for 1 to {0} years.");
            long after = DebtCents + amountCents;
            if (after > DebtLimitCents && !NoDebtLimit)
                // TRANSLATORS: A text in the municipal budget. {0} is an amount of money; {1} is an amount of money
                return Translations.T("The legal debt limit is {0}; debt would reach {1}.", Money(DebtLimitCents), Money(after));

            int rate = OfferedRateBp(after);
            var loan = new Loan
            {
                Id = m_NextLoanId++,
                PrincipalCents = amountCents,
                OutstandingCents = amountCents,
                RateBp = rate,
                MonthsLeft = years * 12,
                MonthlyPaymentCents = Annuity(amountCents, rate, years * 12),
                TakenMs = calendarMs,
            };
            m_Loans.Add(loan);
            Receive("loan:" + loan.Id, amountCents);
            return null;
        }

        /// <summary>
        /// Everything borrowed this month and in the twelve before it, paid back since or not (issue #1786): the ruleset's
        /// approval tiers judge a new loan together with it, so a big one is not taken in slices.
        /// </summary>
        public long BorrowedLastYearCents
        {
            get
            {
                long sum = Borrowed(Current);
                for (int i = Math.Max(0, m_History.Count - 12); i < m_History.Count; i++) sum += Borrowed(m_History[i]);
                return sum;
            }
        }

        static long Borrowed(BudgetMonth month)
        {
            long sum = 0;
            foreach (KeyValuePair<string, long> line in month.Income)
            {
                if (line.Key.StartsWith("loan:", StringComparison.Ordinal)) sum += line.Value;
            }

            return sum;
        }

        /// <summary>Pays back part or all of a loan early. Returns an error message, or null.</summary>
        public string RepayLoan(int loanId, long amountCents)
        {
            Loan loan = m_Loans.FirstOrDefault(l => l.Id == loanId);
            // TRANSLATORS: A text in the municipal budget. {0} is the loan id
            if (loan == null) return Translations.T("There is no loan {0}.", loanId);
            amountCents = Math.Min(amountCents <= 0 ? loan.OutstandingCents : amountCents, loan.OutstandingCents);
            if (!CanAfford(amountCents)) return Translations.T("There is not enough money.");
            Pay("principal:" + loan.Id, amountCents);
            loan.OutstandingCents -= amountCents;
            if (loan.OutstandingCents <= 0) m_Loans.Remove(loan);
            else loan.MonthlyPaymentCents = Annuity(loan.OutstandingCents, loan.RateBp, loan.MonthsLeft);
            return null;
        }

        long ComputeDebtLimit()
        {
            // Revenue per past year, most recent first; a part year counts as a whole year at its pace.
            var years = new List<long>();
            for (int end = m_History.Count; end > 0; end -= 12)
            {
                int start = Math.Max(0, end - 12);
                long sum = 0;
                for (int i = start; i < end; i++) sum += m_History[i].CurrentRevenue;
                years.Add(sum * 12 / (end - start));
            }

            long limit = Rules.DebtLimitCents(years);
            return Math.Max(m_MinimumDebtLimit, limit);
        }

        /// <summary>Debt limit before the municipality has a revenue history (a new town can still borrow to start).</summary>
        public long MinimumDebtLimitCents
        {
            get => m_MinimumDebtLimit;
            set
            {
                m_MinimumDebtLimit = value;
                DebtLimitCents = ComputeDebtLimit();
            }
        }

        long m_MinimumDebtLimit;

        // ---------- Grants ----------

        /// <summary>Applies for a grant the rules offer. Returns an error message, or null when the application is in.</summary>
        public string ApplyForGrant(string grantId, int population, long calendarMs)
        {
            foreach (GrantRule g in Rules.Grants)
            {
                if (g.Id != grantId) continue;
                if (m_Grants.Any(x => x.Rule.Id == grantId && x.Open))
                    // TRANSLATORS: A text in the municipal budget. {0} is the t
                    return Translations.T("{0}: an application is already open.", Translations.T(g.Name));
                long again = GrantAgainMs(g);
                if (calendarMs < again)
                    // TRANSLATORS: Why the city cannot apply for a grant it already had. {0} is the grant's name; {1} is a year and month, such as 2031-05
                    return Translations.T("{0}: the city had it already and can apply again from {1}.", Translations.T(g.Name), DeadlineText(again));
                if (population < g.MinPopulation)
                    // TRANSLATORS: A text in the municipal budget. {0} is the count; {1} is the t
                    return Translations.N(g.MinPopulation, "{1}: needs at least {0} resident.", "{1}: needs at least {0} residents.", Translations.T(g.Name));
                m_Grants.Add(new Grant { Id = m_NextGrantId++, Rule = g, Status = GrantStatus.Applied, AppliedMs = calendarMs });
                return null;
            }

            // TRANSLATORS: A text in the municipal budget. {0} is the grant id
            return Translations.T("There is no grant '{0}' in these rules.", grantId);
        }

        /// <summary>
        /// From when the city may apply for <paramref name="rule"/> again (calendar ms), by when it last had the
        /// money and <see cref="GrantRule.AgainAfterYears"/> (issue #1786); <see cref="long.MinValue"/> when it never had it.
        /// A grant paid back counts too: its money was the city's to use until then.
        /// </summary>
        public long GrantAgainMs(in GrantRule rule)
        {
            long again = long.MinValue;
            foreach (Grant g in m_Grants)
            {
                if (g.Rule.Id != rule.Id || g.Status == GrantStatus.Applied || g.Status == GrantStatus.Rejected) continue;
                again = Math.Max(again, g.DecisionMs + rule.AgainAfterYears * 365L * EconomyMath.MsPerDay);
            }

            return again;
        }

        /// <summary>
        /// A grant decided elsewhere (the state's co-funding the mayor lobbied
        /// for, issue #325): approved at once and paid now, on the same terms as
        /// the rules' grants: clawed back unless the whole project is reported
        /// spent on <see cref="GrantRule.Requires"/> by the deadline.
        /// </summary>
        public Grant AwardGrant(GrantRule rule, long calendarMs)
        {
            var g = new Grant
            {
                Id = m_NextGrantId++, Rule = rule, Status = GrantStatus.Approved, AppliedMs = calendarMs, DecisionMs = calendarMs,
                DeadlineMs = calendarMs + rule.DeadlineMonths * 30L * EconomyMath.MsPerDay,
            };
            m_Grants.Add(g);
            Receive("grant:" + rule.Id, rule.AmountCents);
            // TRANSLATORS: "{0} approved": A message to the player in the municipal budget. {0} is a value | "{1} received. Spend {2} on {3}": A message to the player in the municipal budget. {1} is a value; {2} is a value; {3} is a value; {4} is a value
            Notify(1, Translations.Mark("{0} approved"), Translations.Mark("{1} received. Spend {2} on {3} by {4}, or it is paid back."),
                new object[] { rule.Name, Money(rule.AmountCents), Money(g.RequiredSpendCents), rule.Requires, DeadlineText(g.DeadlineMs) });
            return g;
        }

        /// <summary>
        /// A building system reports money spent on a finished project with a
        /// tag ("transit", "school"...). Counts towards grants that require it.
        /// </summary>
        public void ReportProject(string tag, long costCents) => ReportProject(costCents, tag);

        /// <summary>
        /// The same for a project with more than one tag (a bus depot is both
        /// "transport" and "transit"; see <see cref="ProjectTags"/>). The cost
        /// counts once, towards the first approved grant that requires any of them
        /// and is not spent yet.
        /// </summary>
        public void ReportProject(long costCents, params string[] tags) => ReportProject(costCents, default(ProjectSite), tags);

        /// <summary>The same, saying what the project is and where, for its opening ceremony (issue #762).</summary>
        public void ReportProject(long costCents, ProjectSite site, params string[] tags)
        {
            if (tags == null || tags.Length == 0) return;
            ProjectReported?.Invoke(this, costCents, tags[0], site);
            Grant counts = null;
            foreach (Grant g in m_Grants)
            {
                if (g.Status != GrantStatus.Approved && g.Status != GrantStatus.Met || Array.IndexOf(tags, g.Rule.Requires) < 0) continue;
                // One already spent takes more only when no other wants it: then undoing one of its projects leaves the rest.
                bool full = g.SpentCents >= g.RequiredSpendCents;
                if (counts == null || !full) counts = g;
                if (!full) break;
            }

            // Kept only at a month end (CloseMonth): until then it can still be undone and refunded (issue #1786).
            long granted = 0;
            if (counts != null)
            {
                long needed = Math.Max(0, Math.Min(costCents, counts.RequiredSpendCents - counts.SpentCents));
                granted = EconomyMath.ApplyBp(needed, EconomyMath.BasisPoints - counts.Rule.CoFundingBp);
                counts.SpentCents += costCents;
            }

            if (costCents > 0) m_Works.Add(new MonthWork { Tag = tags[0], X = site.X, Z = site.Z, Cents = costCents, GrantedCents = granted });
        }

        /// <summary>
        /// Raised for every project reported: the budget that paid, the cost in
        /// cents, the first (broad) tag, and what and where it is when the
        /// builder says. Output only, for the city's chronicle (#672); nothing
        /// in the simulation may listen.
        /// </summary>
        public static event Action<MunicipalBudget, long, string, ProjectSite> ProjectReported;

        List<MonthWork> m_Works = new List<MonthWork>();
        List<MonthWork> m_ClosedWorks = new List<MonthWork>();

        /// <summary>The works reported this month, in the order built.</summary>
        public IReadOnlyList<MonthWork> Works => m_Works;

        /// <summary>The works of the month closed last. Not saved: the agreements are settled in the tick that closes it.</summary>
        public IReadOnlyList<MonthWork> ClosedWorks => m_ClosedWorks;

        // Money given back: off the last built of its kind, which is what an undo takes. What was built in an earlier month is not here.
        void TakeOffWorks(string tag, long cents)
        {
            for (int i = m_Works.Count - 1; i >= 0 && cents > 0; i--)
            {
                MonthWork w = m_Works[i];
                if (w.Tag != tag) continue;
                long off = Math.Min(cents, w.Cents);
                cents -= off;
                if (off == w.Cents)
                {
                    m_Works.RemoveAt(i);
                    continue;
                }

                w.GrantedCents = EconomyMath.MulDiv(w.GrantedCents, w.Cents - off, w.Cents);
                w.Cents -= off;
                m_Works[i] = w;
            }
        }

        // ---------- Month end ----------

        /// <summary>
        /// The state's transfers this year in basis points of the ruleset's formula: one national government for the
        /// main town, its neighbours and the region (issue #1794). 10 000 without politics.
        /// </summary>
        public static int StateTransferFactorBp => Politics.PoliticsSession.Home?.StateTransferFactorBp ?? EconomyMath.BasisPoints;

        /// <summary>
        /// The factor the transfers of a month in <paramref name="year"/> were paid with, for a label beside them: known for the
        /// current budget year only (December's are still in the books when January sets a new one). 10 000 for any other year.
        /// </summary>
        public static int StateTransferFactorIn(int year) =>
            Politics.PoliticsSession.Home?.National.BudgetTransferYear == year ? StateTransferFactorBp : EconomyMath.BasisPoints;

        /// <summary>A transfer's yearly sum for so many residents, as this year's state budget pays it.</summary>
        static long TransferCents(in TransferRule t, long residents) =>
            EconomyMath.MulDiv(t.BasePerYearCents + t.PerResidentPerYearCents * residents, StateTransferFactorBp, EconomyMath.BasisPoints);

        /// <summary>
        /// Closes the month: transfers, recurring costs, loan instalments,
        /// overdraft interest, grant decisions and deadlines, the debt limit.
        /// <paramref name="decide"/> draws whether a grant application succeeds (bp);
        /// <paramref name="zones"/> says how the districts change the property tax from the next month.
        /// </summary>
        internal void CloseMonth(long calendarMs, int population, Func<long, bool> decide, ITaxZones zones = null)
        {
            foreach (TransferRule t in Rules.Transfers)
            {
                Receive("transfer:" + t.Id, TransferCents(t, population) / 12);
            }

            // Each department within its budget share, when the budget is shared out (BudgetDepartments.cs).
            PayRecurringCosts();

            for (int i = m_Loans.Count - 1; i >= 0; i--)
            {
                Loan loan = m_Loans[i];
                long interest = EconomyMath.MulDiv(loan.OutstandingCents, loan.RateBp, 12L * EconomyMath.BasisPoints);
                long payment = Math.Min(loan.MonthlyPaymentCents, loan.OutstandingCents + interest);
                long principal = payment - interest;
                Pay("interest:" + loan.Id, interest);
                Pay("principal:" + loan.Id, principal);
                loan.OutstandingCents -= principal;
                loan.MonthsLeft--;
                if (loan.OutstandingCents <= 0 || loan.MonthsLeft <= 0)
                {
                    if (loan.OutstandingCents > 0) Pay("principal:" + loan.Id, loan.OutstandingCents);
                    m_Loans.RemoveAt(i);
                }
            }

            if (BalanceCents < 0 && !UnlimitedMoney)
            {
                Pay("overdraft", EconomyMath.MulDiv(-BalanceCents, Rules.Debt.OverdraftInterestBp, 12L * EconomyMath.BasisPoints));
            }

            foreach (Grant g in m_Grants)
            {
                if (g.Status == GrantStatus.Applied && calendarMs - g.AppliedMs >= 55L * EconomyMath.MsPerDay)
                {
                    g.DecisionMs = calendarMs;
                    // Applications from municipalities in financial trouble rarely succeed.
                    bool approved = decide(OverDebtLimit || Overdrawn ? 2000 : 7000);
                    if (approved)
                    {
                        g.Status = GrantStatus.Approved;
                        g.DeadlineMs = calendarMs + g.Rule.DeadlineMonths * 30L * EconomyMath.MsPerDay;
                        Receive("grant:" + g.Rule.Id, g.Rule.AmountCents);
                        // TRANSLATORS: "{0} approved": A message to the player in the municipal budget. {0} is a value | "{1} received. Spend {2} on {3}": A message to the player in the municipal budget. {1} is a value; {2} is a value; {3} is a value; {4} is a value
                        Notify(1, Translations.Mark("{0} approved"), Translations.Mark("{1} received. Spend {2} on {3} by {4}, or it is paid back."),
                            new object[] { g.Rule.Name, Money(g.Rule.AmountCents), Money(g.RequiredSpendCents), g.Rule.Requires, DeadlineText(g.DeadlineMs) });
                    }
                    else
                    {
                        g.Status = GrantStatus.Rejected;
                        // TRANSLATORS: A message to the player in the municipal budget. {0} is a value
                        Notify(2, Translations.Mark("{0} refused"), Translations.Mark("The application was not successful this time."), new object[] { g.Rule.Name });
                    }
                }
                else if (g.Status == GrantStatus.Approved && g.SpentCents >= g.RequiredSpendCents)
                {
                    g.Status = GrantStatus.Met; // a whole month more, for what was built on its last day
                }
                else if (g.Status == GrantStatus.Met)
                {
                    g.Status = GrantStatus.Completed;
                    // TRANSLATORS: A message to the player in the municipal budget. {0} is a value
                    Notify(1, Translations.Mark("{0}: conditions met"), Translations.Mark("The grant is now ours to keep."), new object[] { g.Rule.Name });
                }
                else if (g.Status == GrantStatus.Approved && calendarMs >= g.DeadlineMs)
                {
                    g.Status = GrantStatus.ClawedBack;
                    Pay("clawback:" + g.Rule.Id, g.Rule.AmountCents);
                    // TRANSLATORS: A message to the player in the municipal budget. {0} is a value
                    Notify(3, Translations.Mark("{0} clawed back"), Translations.Mark("The conditions were not met by the deadline; the grant has been paid back."), new object[] { g.Rule.Name });
                }
            }

            Current.ClosingBalance = BalanceCents;
            m_History.Add(Current);
            NoteClosedRates(); // what this month's taxes and fees were charged at (BudgetForecast.cs)
            if (m_History.Count > HistoryMonths) m_History.RemoveAt(0);

            bool wasOver = OverDebtLimit;
            DebtLimitCents = ComputeDebtLimit();
            if (OverDebtLimit && !wasOver)
            {
                // TRANSLATORS: A name or label in the municipal budget. {0} is a value; {1} is a value
                WarnOfBankruptcy(3, Translations.Mark("Over the legal debt limit"), Translations.Mark("Debt of {0} is above the limit of {1}. No new loans until it is back under; bankruptcy can follow."),
                    new object[] { Money(DebtCents), Money(DebtLimitCents) });
            }

            if (Overdrawn)
            {
                // Told every month, but a warning only in the first (the months are counted just below).
                Action<int, string, string, object[]> tell = OverdrawnMonths == 0 ? WarnOfBankruptcy : Notify;
                tell(2, Translations.Mark("The municipality is overdrawn"), Translations.Mark("The bank charges overdraft interest every month. Raise revenue, cut costs or take a loan."), Array.Empty<object>());
            }

            // Insolvency and the state's recovery programme (issue #306, Bankruptcy.cs).
            StepStanding();

            (m_Works, m_ClosedWorks) = (m_ClosedWorks, m_Works);
            m_Works.Clear();
            KeepMonthsRates();
            KeepDistrictTaxes(zones);
            StartMonth(calendarMs);
        }
    }

    /// <summary>Works the city paid for in a month, by what and where they are: what its neighbours share the cost of (issue #1786).</summary>
    public struct MonthWork
    {
        /// <summary>The broad tag it was reported with (<see cref="ProjectTags"/>): the budget's <c>construction:</c> line.</summary>
        public string Tag;

        /// <summary>World metres; NaN when it was not said.</summary>
        public float X, Z;

        public long Cents;

        /// <summary>How much of it a grant covers.</summary>
        public long GrantedCents;
    }

    /// <summary>What a reported project is and where; the default says neither.</summary>
    public readonly struct ProjectSite
    {
        /// <summary>English, translated when shown ("Primary school").</summary>
        public readonly string Name;

        readonly float m_X, m_Z;
        readonly bool m_Placed;

        public ProjectSite(string name, float x, float z)
        {
            Name = name;
            m_X = x;
            m_Z = z;
            m_Placed = true;
        }

        /// <summary>World metres; NaN when nowhere in particular.</summary>
        public float X => m_Placed ? m_X : float.NaN;

        public float Z => m_Placed ? m_Z : float.NaN;
    }

    /// <summary>
    /// The tags a finished project reports to<see cref="MunicipalBudget.ReportProject(long, string[])"/>,
    /// which a grant's <c>requires</c> names: the broad one for what kind of
    /// building it is ("roads", "transport", "utilities") and, where it fits,
    /// what it is for ("transit", "water", "school"). <see cref="All"/> lists
    /// every tag something reports, so content's grants can be checked
    /// against it (issue #577).
    /// </summary>
    public static class ProjectTags
    {
        public const string Roads = "roads";
        public const string Transport = "transport";
        public const string Utilities = "utilities";
        public const string Transit = "transit";
        public const string Water = "water";

        /// <summary>A building taken into the municipality's social housing stock (issue #267).</summary>
        public const string SocialHousing = "social_housing";

        /// <summary>Any service building (the budget department; issue #300).</summary>
        public const string Services = Departments.Services;

        /// <summary>A school: an <c>education.*</c> service but day care and higher education (as promises count it, issue #577).</summary>
        public const string School = Politics.PromiseTags.School;

        /// <summary>The fixed tags (a service building also reports its category id, such as "education.primary").</summary>
        public static readonly IReadOnlyList<string> All = new[] { Roads, Transport, Utilities, Transit, Water, SocialHousing, Services, School };

        /// <summary>A service building: services, its category id, and "school" for a school.</summary>
        public static string[] ForService(string categoryId)
        {
            var tags = new List<string> { Services };
            if (!string.IsNullOrEmpty(categoryId)) tags.Add(categoryId);
            if (Politics.PromiseTags.ForService(categoryId) == School) tags.Add(School);
            return tags.ToArray();
        }

        /// <summary>Buying and refitting a building for social housing.</summary>
        public static string[] ForSocialHousing() => new[] { SocialHousing };

        /// <summary>A road, or tram or railway track (<paramref name="track"/>), which is also transit.</summary>
        public static string[] ForRoad(bool track) => track ? new[] { Roads, Transit } : new[] { Roads };

        /// <summary>A car park is only transport; depots, stops and stations are transit too.</summary>
        public static string[] ForTransport(TransportFacilityKind kind)
        {
            switch (kind)
            {
                case TransportFacilityKind.SurfaceParking:
                case TransportFacilityKind.ParkingGarage:
                case TransportFacilityKind.UndergroundParking:
                    return new[] { Transport };
                default:
                    return new[] { Transport, Transit };
            }
        }

        /// <summary>Water supply, sewerage and drainage are water too; power, gas, telecom and heating only utilities.</summary>
        public static string[] ForUtility(UtilityLayer layer)
        {
            switch (layer)
            {
                case UtilityLayer.WaterSources:
                case UtilityLayer.WaterBulk:
                case UtilityLayer.WaterDistribution:
                case UtilityLayer.SewageCollection:
                case UtilityLayer.SewageTreatment:
                case UtilityLayer.StormDrainage:
                    return new[] { Utilities, Water };
                default:
                    return new[] { Utilities };
            }
        }
    }
}
