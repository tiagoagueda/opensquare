using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Explain;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI.Economy
{
    /// <summary>
    /// The treasury (issue #415): the cash itself and how it moves. The balance now with its trend and a warning
    /// when it is heading for zero, the balance over the last twelve months or thirty days, income and spending
    /// by month as stacked bars by category, where the balance will be at the end of the month and the year, the
    /// loan payments due, the biggest recent movements, what was not collected and the overdraft. With the
    /// unlimited-money cheat it shows spending only. Pictures first; names and sums are on mouse-over.
    ///
    /// A view on its own: <see cref="Root"/> goes in any frame (the <see cref="TreasuryPanel"/> below, or a tab
    /// of the finances manager), and <see cref="Refresh"/> brings it up to date (it rebuilds only when
    /// something it shows has changed). It reads the economy and changes nothing.
    /// </summary>
    public sealed class TreasuryView
    {
        const int MonthsShown = 6;
        const int MovementsShown = 8;
        const float BarHeight = 80f;

        /// <summary>The balance chart's zoom: the last twelve months, or the last thirty days.</summary>
        enum Span
        {
            Year,
            Month,
        }

        public VisualElement Root { get; }

        Span m_Span = Span.Year;
        string m_Stamp;
        string m_Language;

        public TreasuryView()
        {
            Root = Ui.Box("os-col", "os-treasury");
        }

        /// <summary>Builds the view again if the money, the day, the zoom or the language changed.</summary>
        public void Refresh()
        {
            EconomyWorld world = EconomySession.Current;
            MunicipalBudget budget = BudgetNow(world, out bool home);
            string stamp = budget == null ? "none" : string.Join("|", budget.BalanceCents, world.NowMs / GameCalendar.MsPerDay, budget.History.Count,
                budget.Current.TotalIncome, budget.Current.TotalExpenses, budget.Loans.Count, budget.UnlimitedMoney, m_Span, home ? world.Treasury.Movements.Count : -1);
            if (stamp == m_Stamp && ReferenceEquals(m_Language, Translations.Language)) return;
            m_Stamp = stamp;
            m_Language = Translations.Language;
            Root.Clear();
            if (budget == null)
            {
                Root.Add(Ui.Text("The treasury starts with the economy.", "os-dim", "os-wrap"));
                return;
            }

            Build(world, budget, home);
        }

        /// <summary>The budget the local player keeps: the city's, or a neighbour's own (issue #442). Null before the economy runs.</summary>
        static MunicipalBudget BudgetNow(EconomyWorld world, out bool home)
        {
            home = true;
            if (world == null) return null;
            if (!LocalMunicipality.IsNeighbour) return world.HomeBudget;
            home = false;
            return GovernanceSession.BudgetOf(LocalMunicipality.Number);
        }

        // ---------- Building ----------

        void Build(EconomyWorld world, MunicipalBudget b, bool home)
        {
            long today = GameCalendar.DayNumber(world.NowMs);
            bool unlimited = b.UnlimitedMoney;
            BudgetForecast forecast = home && !unlimited && world.Services.Households != null
                ? b.Forecast(world.Services.Households.Population, BudgetForecast.GrowthFrom(world.History)) : null;

            BuildBalance(world, b, home, today, unlimited, forecast);
            if (!unlimited && home) BuildChart(world, b, today);
            BuildCashFlow(b, unlimited);
            if (forecast != null) BuildProjection(forecast);
            BuildDebts(b, forecast);
            if (home) BuildMovements(world, b);
        }

        void BuildBalance(EconomyWorld world, MunicipalBudget b, bool home, long today, bool unlimited, BudgetForecast forecast)
        {
            var row = Ui.Box("os-row", "os-tr-balance-row");
            row.Add(new Icon(IconKind.Money).Classes("os-lead-lg"));
            Label balance = Ui.Raw(unlimited ? "∞" : MunicipalBudget.Money(b.BalanceCents), "os-tr-balance");
            balance.EnableInClassList("os-econ-bad", !unlimited && b.BalanceCents < 0);
            // TRANSLATORS: A tooltip in the treasury view. Short text: keep the translation short too
            balance.tooltip = unlimited ? Translations.T("Unlimited money (cheat): only what is spent is counted.") : Translations.T("Municipal balance");
            row.Add(balance);

            if (!unlimited && home)
            {
                long? daily = world.Treasury.DailyChange((int)today, b.BalanceCents);
                if (daily.HasValue && daily.Value != 0)
                {
                    bool up = daily.Value > 0;
                    var trend = Ui.Box("os-trend", up ? "os-trend-up" : "os-trend-down");
                    trend.Add(new Icon(up ? IconKind.MoveUp : IconKind.MoveDown));
                    trend.Add(Ui.Raw(Short(Math.Abs(daily.Value)), "os-trend-label"));
                    // TRANSLATORS: A tooltip in the treasury view. {0} is a value
                    trend.tooltip = Translations.T("About {0} a day over the last month", (up ? "+" : "−") + MunicipalBudget.Money(Math.Abs(daily.Value)));
                    row.Add(trend);
                }

                // The money heading for zero: days by the daily trend, else the month the forecast gives.
                int? days = TreasuryHistory.DaysUntilEmpty(b.BalanceCents, daily);
                if (days.HasValue && days.Value <= 366)
                {
                    // TRANSLATORS: "{0} d": A text in the treasury view. {0} is the value | "At this rate the money runs ou": A text in the treasury view. {0} is the value
                    row.Add(Warning(Translations.T("{0} d", days.Value), Translations.T("At this rate the money runs out in about {0} days.", days.Value)));
                }
                else if (forecast != null && forecast.RunsOut >= 0 && b.BalanceCents >= 0)
                {
                    ForecastMonth m = forecast.Months[forecast.RunsOut];
                    string month = MonthAndYear(m.Year, m.Month);
                    // TRANSLATORS: A text in the treasury view. {0} is the month
                    row.Add(Warning(month, Translations.T("As things stand, the money runs out in {0}.", month)));
                }
            }

            Root.Add(row);
        }

        static VisualElement Warning(string text, string tooltip)
        {
            var chip = Ui.Box("os-tr-chip", "os-tr-bad");
            chip.Add(new Icon(IconKind.Warning).Classes("os-icon-sm"));
            chip.Add(Ui.Raw(text, "os-tr-chip-value"));
            chip.tooltip = tooltip;
            return chip;
        }

        static VisualElement Chip(IconKind icon, string value, string tooltip, bool bad = false)
        {
            var chip = Ui.Box("os-tr-chip");
            chip.EnableInClassList("os-tr-bad", bad);
            chip.Add(new Icon(icon).Classes("os-icon-sm"));
            chip.Add(Ui.Raw(value, "os-tr-chip-value"));
            chip.tooltip = tooltip;
            return chip;
        }

        void BuildChart(EconomyWorld world, MunicipalBudget b, long today)
        {
            var head = Ui.Box("os-row", "os-tr-head");
            head.Add(new Icon(IconKind.Savings).Classes("os-icon-sm"));
            head.Add(Ui.Box("os-grow"));
            head.Add(SpanButton(IconKind.Calendar, "The last twelve months", Span.Year));
            head.Add(SpanButton(IconKind.Clock, "The last thirty days", Span.Month));
            Root.Add(head);

            bool year = m_Span == Span.Year;
            int points = year ? 13 : 31;
            int step = year ? 30 : 1;
            var labels = new string[points];
            var titles = new string[points];
            var values = new double[points];
            int known = 0;
            for (int i = 0; i < points; i++)
            {
                long day = today - (long)(points - 1 - i) * step;
                CalendarDate date = GameCalendar.ToDate(day * GameCalendar.MsPerDay);
                string month = GameDates.MonthName(date.Month);
                labels[i] = year ? (month.Length > 3 ? month.Substring(0, 3) : month) : date.Day.ToString(Translations.Culture);
                titles[i] = GameDates.Day(day * GameCalendar.MsPerDay);
                long? cents = i == points - 1 ? b.BalanceCents : world.Treasury.BalanceOn((int)day);
                // Before the first day noted there is nothing to draw.
                bool noted = i == points - 1 || (world.Treasury.Days.Count > 0 && day >= world.Treasury.Days[0].Day);
                values[i] = noted && cents.HasValue ? cents.Value / 100.0 : double.NaN;
                if (!double.IsNaN(values[i])) known++;
            }

            if (known < 2)
            {
                Root.Add(Ui.Text("The chart fills in as the days pass.", "os-dim", "os-wrap"));
                return;
            }

            var chart = new Chart { Format = v => DisplayUnits.Money(v), AxisFormat = v => Short((long)(v * 100)), IncludeZero = false };
            // TRANSLATORS: A text in the treasury view. Short text: keep the translation short too
            chart.SetData(ChartKind.Line, labels, titles, new ChartSeries("Balance", values));
            Root.Add(chart);
        }

        Button SpanButton(IconKind icon, string english, Span span)
        {
            Button button = Ui.IconButton(icon, english, () =>
            {
                m_Span = span;
                m_Stamp = null;
                Refresh();
            }, "os-econ-small");
            button.EnableInClassList("os-on", m_Span == span);
            return button;
        }

        /// <summary>Income and spending by month as two stacked bars side by side, by category.</summary>
        void BuildCashFlow(MunicipalBudget b, bool unlimited)
        {
            var months = new List<BudgetMonth>();
            int from = Math.Max(0, b.History.Count - (MonthsShown - 1));
            for (int i = from; i < b.History.Count; i++) months.Add(b.History[i]);
            months.Add(b.Current);

            int incomeKinds = Enum.GetValues(typeof(IncomeCategory)).Length;
            int spendingKinds = Enum.GetValues(typeof(SpendingCategory)).Length;
            var income = months.Select(m => TreasuryCategories.SumIncome(m.Income)).ToList();
            var spending = months.Select(m => TreasuryCategories.SumSpending(m.Expenses)).ToList();
            long scale = 1;
            for (int i = 0; i < months.Count; i++)
            {
                scale = Math.Max(scale, unlimited ? 0 : income[i].Sum());
                scale = Math.Max(scale, spending[i].Sum());
            }

            var head = Ui.Box("os-row", "os-tr-head");
            head.Add(new Icon(IconKind.Economy).Classes("os-icon-sm"));
            head.tooltip = Translations.T("Income and spending by month, the latest month so far");
            Root.Add(head);

            // Nothing moved yet (a new town, or unlimited money with nothing built): words, not an empty chart and its key (#829).
            if (scale <= 1 && income.All(sums => sums.Sum() == 0) && spending.All(sums => sums.Sum() == 0))
            {
                Root.Add(Ui.Text("No money has come in or gone out yet.", "os-dim", "os-wrap"));
                return;
            }

            var chart = Ui.Box("os-row", "os-tr-bars");
            for (int i = 0; i < months.Count; i++)
            {
                BudgetMonth m = months[i];
                var group = Ui.Box("os-col", "os-tr-month");
                var pair = Ui.Box("os-row", "os-tr-pair");
                if (!unlimited) pair.Add(StackedBar(income[i], scale, IncomeName));
                pair.Add(StackedBar(spending[i], scale, SpendingName));
                group.Add(pair);
                string month = GameDates.MonthName(m.Month);
                group.Add(Ui.Raw(month.Length > 3 ? month.Substring(0, 3) : month, "os-tr-month-name", "os-dim"));
                string tip = MonthAndYear(m.Year, m.Month);
                // TRANSLATORS: A text in the treasury view. {0} is an amount of money
                if (!unlimited) tip += "\n" + Translations.T("Income: {0}", MunicipalBudget.Money(m.TotalIncome)) + Categories(income[i], IncomeName);
                // TRANSLATORS: A text in the treasury view. {0} is an amount of money
                tip += "\n" + Translations.T("Spending: {0}", MunicipalBudget.Money(m.TotalExpenses)) + Categories(spending[i], SpendingName);
                group.tooltip = tip;
                chart.Add(group);
            }

            Root.Add(chart);

            // The key: a swatch and a pictogram for each category; the name is on mouse-over.
            // A key's click opens its why card (#664): the ledger lines inside the category this month.
            if (!unlimited) Root.Add(Legend(IconKind.Income, incomeKinds, k => IncomeIcon((IncomeCategory)k), k => IncomeName((IncomeCategory)k), "Income",
                k => () => CategoryWhy(b, true, k)));
            Root.Add(Legend(IconKind.Expense, spendingKinds, k => SpendingIcon((SpendingCategory)k), k => SpendingName((SpendingCategory)k), "Spending",
                k => () => CategoryWhy(b, false, k)));
        }

        static VisualElement StackedBar(long[] sums, long scale, Func<int, string> name)
        {
            var bar = Ui.Box("os-tr-bar");
            // The first category sits at the bottom: add from the last, since the bar fills from the bottom.
            for (int c = sums.Length - 1; c >= 0; c--)
            {
                if (sums[c] <= 0) continue;
                var segment = Ui.Box("os-tr-seg", "os-tr-cat-" + c);
                segment.style.height = Mathf.Max(1f, sums[c] / (float)scale * BarHeight);
                segment.tooltip = name(c) + ": " + MunicipalBudget.Money(sums[c]);
                bar.Add(segment);
            }

            return bar;
        }

        static string Categories(long[] sums, Func<int, string> name)
        {
            string text = string.Empty;
            for (int c = 0; c < sums.Length; c++)
            {
                if (sums[c] > 0) text += "\n  " + name(c) + ": " + MunicipalBudget.Money(sums[c]);
            }

            return text;
        }

        static VisualElement Legend(IconKind lead, int kinds, Func<int, IconKind> icon, Func<int, string> name, string heading, Func<int, Func<WhyParts>> why = null)
        {
            var row = Ui.Box("os-row", "os-tr-legend");
            var title = new Icon(lead).Classes("os-icon-sm");
            Ui.LocaliseTooltip(title, heading);
            row.Add(title);
            for (int k = 0; k < kinds; k++)
            {
                var key = Ui.Box("os-tr-key");
                key.Add(Ui.Box("os-tr-swatch", "os-tr-cat-" + k));
                key.Add(new Icon(icon(k)).Classes("os-icon-sm"));
                key.tooltip = name(k);
                if (why != null)
                {
                    Func<WhyParts> parts = why(k);
                    key.AddToClassList("os-door");
                    key.tooltip += "\n" + Translations.T("Click for what is inside, this month");
                    key.RegisterCallback<ClickEvent>(_ => WhyCard.Open(parts, HudSlot.Manage));
                }

                row.Add(key);
            }

            return row;
        }

        /// <summary>
        /// A category's why card (#664): this month's ledger lines inside it,
        /// largest first, each by the rule's own name; last month's while this
        /// one has none yet.
        /// </summary>
        static WhyParts CategoryWhy(MunicipalBudget b, bool income, int category)
        {
            BudgetMonth month = b.Current;
            WhyParts why = CategoryWhy(b, month, income, category);
            if (why.Parts.Count == 0 && b.History.Count > 0) why = CategoryWhy(b, b.History[b.History.Count - 1], income, category);
            return why;
        }

        static WhyParts CategoryWhy(MunicipalBudget b, BudgetMonth month, bool income, int category)
        {
            string name = income ? IncomeName(category) : SpendingName(category);
            // TRANSLATORS: A heading in the treasury view. {0} is a name; {1} is the month and year
            var why = new WhyParts(Translations.T("{0}: {1}", name, MonthAndYear(month.Year, month.Month)), WhyUnit.Cents)
            {
                TitlePlain = true,
                NoteEnglish = Translations.Mark("Money in or out in this category, line by line, for the month named above."),
            };
            foreach (KeyValuePair<string, long> line in income ? month.Income : month.Expenses)
            {
                int c = income ? (int)TreasuryCategories.OfIncome(line.Key) : (int)TreasuryCategories.OfSpending(line.Key);
                if (c != category) continue;
                why.AddPlainPart(LineIcon(line.Key).ToString(), LineText(b, line.Key, income), income ? line.Value : -line.Value, "economy.budget");
            }

            return why;
        }

        static string IncomeName(int c) => IncomeName((IncomeCategory)c);

        static string IncomeName(IncomeCategory c) => c switch
        {
            // TRANSLATORS: A text in the treasury view. Short text: keep the translation short too
            IncomeCategory.Taxes => Translations.T("Taxes"),
            // TRANSLATORS: A text in the treasury view. Short text: keep the translation short too
            IncomeCategory.Fees => Translations.T("Fees"),
            IncomeCategory.Tariffs => Translations.T("Tariffs and concessions"),
            IncomeCategory.Grants => Translations.T("State transfers and grants"),
            IncomeCategory.Sales => Translations.T("Sales and rents"),
            // TRANSLATORS: A text in the treasury view. Short text: keep the translation short too
            _ => Translations.T("Other income"),
        };

        static IconKind IncomeIcon(IncomeCategory c) => c switch
        {
            IncomeCategory.Taxes => IconKind.Tax,
            IncomeCategory.Fees => IconKind.Ticket,
            IncomeCategory.Tariffs => IconKind.Utilities,
            IncomeCategory.Grants => IconKind.Grant,
            IncomeCategory.Sales => IconKind.Shop,
            _ => IconKind.Money,
        };

        static string SpendingName(int c) => SpendingName((SpendingCategory)c);

        static string SpendingName(SpendingCategory c) => c switch
        {
            SpendingCategory.Upkeep => Translations.T("Running the city and its upkeep"),
            // TRANSLATORS: A text in the treasury view. Short text: keep the translation short too
            SpendingCategory.Construction => Translations.T("Construction"),
            SpendingCategory.Loans => Translations.T("Loans and interest"),
            SpendingCategory.Programmes => Translations.T("Programmes and subsidies"),
            // TRANSLATORS: A text in the treasury view. Short text: keep the translation short too
            _ => Translations.T("Other spending"),
        };

        static IconKind SpendingIcon(SpendingCategory c) => c switch
        {
            SpendingCategory.Upkeep => IconKind.Building,
            SpendingCategory.Construction => IconKind.Construction,
            SpendingCategory.Loans => IconKind.Loan,
            SpendingCategory.Programmes => IconKind.Handshake,
            _ => IconKind.Money,
        };

        /// <summary>The balance at the end of this month and of the year, as things stand.</summary>
        void BuildProjection(BudgetForecast forecast)
        {
            var row = Ui.Box("os-row", "os-wrap-items", "os-tr-projection");
            ForecastMonth first = forecast.Months[0];
            row.Add(Chip(IconKind.Calendar, Short(first.ClosingBalanceCents),
                // TRANSLATORS: A text in the treasury view, beside the calendar icon. {0} is the month and year; {1} is an amount of money
                Translations.T("At the end of {0}, as things stand: {1}", MonthAndYear(first.Year, first.Month), MunicipalBudget.Money(first.ClosingBalanceCents)),
                first.ClosingBalanceCents < 0));
            ForecastMonth end = forecast.Months.FirstOrDefault(m => m.Month == 12) ?? forecast.Months[forecast.Months.Count - 1];
            if (end != first)
            {
                row.Add(Chip(IconKind.Trophy, Short(end.ClosingBalanceCents),
                    // TRANSLATORS: A text in the treasury view, beside the trophy icon. {0} is the month and year; {1} is an amount of money
                    Translations.T("At the end of {0}, as things stand: {1}", MonthAndYear(end.Year, end.Month), MunicipalBudget.Money(end.ClosingBalanceCents)),
                    end.ClosingBalanceCents < 0));
            }

            Root.Add(row);
        }

        /// <summary>Loan payments due, what was not collected and the overdraft.</summary>
        void BuildDebts(MunicipalBudget b, BudgetForecast forecast)
        {
            var row = Ui.Box("os-row", "os-wrap-items", "os-tr-debts");
            if (b.Loans.Count > 0)
            {
                long due = b.Loans.Sum(l => l.MonthlyPaymentCents);
                // TRANSLATORS: A text in the treasury view. {0} is an amount of money
                string tip = Translations.T("Loan payments due each month: {0}", MunicipalBudget.Money(due));
                // TRANSLATORS: A text in the treasury view. {0} is an amount of money; {1} is the months left
                foreach (Loan l in b.Loans) tip += "\n  " + Translations.T("{0} owed, {1} months to go", MunicipalBudget.Money(l.OutstandingCents), l.MonthsLeft);
                row.Add(Chip(IconKind.Loan, Short(due), tip));
            }

            if (b.Current.Uncollected > 0)
            {
                row.Add(Chip(IconKind.Tax, Short(b.Current.Uncollected),
                    // TRANSLATORS: A text in the treasury view, beside the tax icon. {0} is an amount of money
                    Translations.T("Taxes and fees owed this month and not collected: {0}", MunicipalBudget.Money(b.Current.Uncollected)), true));
            }

            if (b.Overdrawn)
            {
                long interest = forecast != null ? forecast.Months[0].OverdraftCents : 0;
                string tip = Translations.T("The account is overdrawn: interest is charged on it.");
                // TRANSLATORS: A text in the treasury view. {0} is an amount of money
                if (interest > 0) tip += "\n" + Translations.T("Overdraft interest this month: {0}", MunicipalBudget.Money(interest));
                row.Add(Chip(IconKind.Warning, string.Empty, tip, true));
            }

            if (row.childCount > 0) Root.Add(row);
        }

        /// <summary>The latest big payments and receipts, the newest first.</summary>
        void BuildMovements(EconomyWorld world, MunicipalBudget b)
        {
            IReadOnlyList<LargeMovement> all = world.Treasury.Movements;
            if (all.Count == 0) return;
            var head = Ui.Box("os-row", "os-tr-head");
            head.Add(new Icon(IconKind.Notable).Classes("os-icon-sm"));
            head.tooltip = Translations.T("The biggest recent payments and receipts");
            Root.Add(head);
            for (int i = all.Count - 1; i >= 0 && i >= all.Count - MovementsShown; i--)
            {
                LargeMovement m = all[i];
                var row = Ui.Box("os-row", "os-tr-move");
                row.Add(new Icon(LineIcon(m.Line)).Classes("os-icon-sm"));
                Label amount = Ui.Raw((m.Cents > 0 ? "+" : "−") + MunicipalBudget.Money(Math.Abs(m.Cents)), "os-tr-move-amount");
                amount.EnableInClassList("os-econ-good", m.Cents > 0);
                amount.EnableInClassList("os-econ-bad", m.Cents < 0);
                row.Add(amount);
                CalendarDate date = GameCalendar.ToDate(m.Day * GameCalendar.MsPerDay);
                // TRANSLATORS: {0} day of the month, {1} month name.
                row.Add(Ui.Raw(Translations.TC("date", "{0} {1}", date.Day, GameDates.MonthName(date.Month)), "os-dim"));
                row.tooltip = MovementName(world, b, m) + "\n" + GameDates.Day(m.Day * GameCalendar.MsPerDay);
                Root.Add(row);
            }
        }

        // ---------- Words and pictures for the budget's lines ----------

        static IconKind LineIcon(string line)
        {
            string kind = line.Split(':')[0];
            return kind switch
            {
                "tax" => IconKind.Tax,
                "fee" => IconKind.Ticket,
                "tariff" or "concession" => IconKind.Utilities,
                "transfer" => IconKind.Politics,
                "grant" => IconKind.Grant,
                "cofunding" => IconKind.Handshake,
                "clawback" => IconKind.Critical,
                "loan" or "interest" or "principal" => IconKind.Loan,
                "upkeep" or "backlog" or "repairs" => IconKind.Building,
                "construction" => IconKind.Construction,
                "overdraft" => IconKind.Warning,
                "flood" => IconKind.Rain,
                "disposal" => IconKind.Bulldoze,
                "events" => IconKind.Trophy,
                _ => IconKind.Money,
            };
        }

        /// <summary>A movement's name: the budget panel's own wording for its line (<see cref="EconomyPanels.LineName"/>), else its category's.</summary>
        static string MovementName(EconomyWorld world, MunicipalBudget b, LargeMovement m)
        {
            string name = EconomyPanels.LineName(world, m.Line);
            return name == m.Line ? LineText(b, m.Line, m.Cents > 0) : name;
        }

        /// <summary>What a line is, for a tooltip: the rule's own name where the rules give one, else its category.</summary>
        static string LineText(MunicipalBudget b, string line, bool income)
        {
            string[] parts = line.Split(new[] { ':' }, 2);
            string id = parts.Length > 1 ? parts[1] : string.Empty;
            IFiscalRules rules = b.Rules;
            switch (parts[0])
            {
                case "tax": return Translations.T(rules.Taxes.FirstOrDefault(t => t.Id == id).Name ?? id);
                case "fee": return Translations.T(rules.Fees.FirstOrDefault(f => f.Id == id).Name ?? id);
                case "transfer": return Translations.T(rules.Transfers.FirstOrDefault(t => t.Id == id).Name ?? id);
                case "grant": return Translations.T(rules.Grants.FirstOrDefault(g => g.Id == id).Name ?? id);
                // TRANSLATORS: A text in the treasury view. {0} is a value
                case "loan": return Translations.T("Loan {0} received", id);
                // TRANSLATORS: A text in the treasury view. {0} is a value
                case "interest": return Translations.T("Interest on loan {0}", id);
                // TRANSLATORS: A text in the treasury view. {0} is a value
                case "principal": return Translations.T("Repayment of loan {0}", id);
                case "upkeep": return Translations.T(b.RecurringCosts.FirstOrDefault(c => c.Id == id)?.Name ?? id);
                case "construction": return Translations.T("Construction and terraforming");
                default:
                    return income ? IncomeName(TreasuryCategories.OfIncome(line)) : SpendingName(TreasuryCategories.OfSpending(line));
            }
        }

        static string MonthAndYear(int year, int month) =>
            // TRANSLATORS: {0} month name, {1} year.
            Translations.TC("date", "{0} {1}", GameDates.MonthName(month), year.ToString("0", System.Globalization.CultureInfo.InvariantCulture));

        /// <summary>Money in thousands or millions, for small chips: 840k, 1.2M (in the ruleset's currency).</summary>
        static string Short(long cents) => DisplayUnits.ShortMoney(cents / 100.0, Shortened);

        static string Shortened(double amount) =>
            // TRANSLATORS: A text in the treasury view. {0} is a number
            amount >= 1_000_000 ? Translations.T("{0}M", DisplayUnits.Number(amount / 1_000_000, "0.0"))
            // TRANSLATORS: A text in the treasury view. {0} is a number
            : amount >= 1_000 ? Translations.T("{0}k", DisplayUnits.Number(amount / 1_000, "0"))
            : DisplayUnits.Number(amount, "0");
    }

    /// <summary>
    /// The treasury in a frame of its own in the Manage slot (issue #415), opened by clicking the money on the
    /// status bar; a second click, Esc or its close button shuts it. A finances manager can mount
    /// <see cref="TreasuryView"/> as a tab instead and leave this to the money's click.
    /// </summary>
    public sealed class TreasuryPanel
    {
        public const string ToolId = "economy.treasury";

        readonly PanelFrame m_Frame;
        readonly TreasuryView m_View = new TreasuryView();

        public VisualElement Root => m_Frame.Root;

        public bool IsOpen => m_Frame.IsOpen;

        public TreasuryPanel()
        {
            // TRANSLATORS: A text in the treasury panel, beside the money icon. Short text: keep the translation short too
            m_Frame = new PanelFrame(ToolId, HudSlot.Manage, IconKind.Money, "Treasury");
            m_Frame.SetHelp("economy.budget"); // the treasury is a tab of the finances page
            m_Frame.Root.AddToClassList("os-treasury-frame");
            m_Frame.Body.Add(m_View.Root);
            m_Frame.Root.schedule.Execute(() =>
            {
                if (m_Frame.IsOpen) m_View.Refresh();
            }).Every(1000);
        }

        public void Toggle()
        {
            if (m_Frame.IsOpen)
            {
                m_Frame.Close();
                return;
            }

            m_Frame.Open();
            m_View.Refresh();
        }
    }
}
