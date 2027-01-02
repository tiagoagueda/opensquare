using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Simulation.Disasters;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI.Economy
{
    /// <summary>
    /// The budget and economy panels, opened from two toolbar buttons. Visual
    /// first: pictograms and numbers, names in tooltips. They read the running
    /// <see cref="EconomyWorld"/> and act only through commands.
    /// </summary>
    public sealed partial class EconomyPanels : MonoBehaviour
    {
        enum Page
        {
            None,
            Budget,
            Economy,
        }

        /// <summary>The finances manager's tabs (issues #457, #490): the treasury (#415), the budget, and the incentives.</summary>
        enum FinanceTab
        {
            Treasury,
            Budget,
            Incentives,
            Concessions,   // M13 decision 6: ConcessionsView
            Services,      // #684: the services' levels and staffing (EconomyPanels.Services.cs)
        }

        static readonly (FinanceTab, string)[] s_FinanceTabs =
        {
            // TRANSLATORS: A name or label in the economy panels. Short text: keep the translation short too
            (FinanceTab.Treasury, Translations.Mark("Treasury")),
            // TRANSLATORS: A name or label in the economy panels. Short text: keep the translation short too
            (FinanceTab.Budget, Translations.Mark("Budget")),
            // TRANSLATORS: A name or label in the economy panels. Short text: keep the translation short too
            (FinanceTab.Services, Translations.Mark("Services")),
            // TRANSLATORS: A name or label in the economy panels. Short text: keep the translation short too
            (FinanceTab.Incentives, Translations.Mark("Incentives")),
            // TRANSLATORS: A name or label in the economy panels. Short text: keep the translation short too
            (FinanceTab.Concessions, Translations.Mark("Concessions")),
        };

        /// <summary>The economy manager's tabs (issue #490): firms and jobs, goods and trade (with the neighbours' electricity and water, and the oil pipelines), and housing.</summary>
        enum EconomyTab
        {
            Firms,
            Goods,
            Housing,
        }

        static readonly (EconomyTab, string)[] s_EconomyTabs =
        {
            (EconomyTab.Firms, Translations.Mark("Firms and jobs")),
            (EconomyTab.Goods, Translations.Mark("Goods and trade")),
            // TRANSLATORS: A name or label in the economy panels. Short text: keep the translation short too
            (EconomyTab.Housing, Translations.Mark("Housing")),
        };

        VisualElement m_Root;
        PanelFrame m_FinanceFrame;
        PanelFrame m_EconomyFrame;
        VisualElement m_FinancePage;
        FinanceTab m_FinanceTab = FinanceTab.Budget;
        VisualElement m_EconomyPage;
        EconomyTab m_EconomyTab = EconomyTab.Firms;
        // Made in Start, not here: their constructors build UI elements, which Unity
        // refuses while it constructs the MonoBehaviour.
        TreasuryView m_Treasury;
        ConcessionsView m_Concessions;
        VisualElement m_Body;
        Page m_Page;
        IVisualElementScheduledItem m_Refresh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<EconomyPanels>() != null)
            {
                return;
            }

            new GameObject("Economy panels").AddComponent<EconomyPanels>();
        }

        void Start()
        {
            m_Treasury = new TreasuryView();
            m_Concessions = new ConcessionsView();
            s_Instance = this;
            m_Root = Ui.CreateDocument(gameObject, 1);
            // TRANSLATORS: A text in the economy panels, beside the finance icon. Short text: keep the translation short too
            // The finances and the economy are frames in the Manage slot (#456, #457), each with its own id: the tool's.
            m_FinanceFrame = new PanelFrame("economy.budget", HudSlot.Manage, IconKind.Finance, "Finances");
            m_FinanceFrame.SetHelp();
            // TRANSLATORS: A text in the economy panels, beside the economy icon. Short text: keep the translation short too
            m_EconomyFrame = new PanelFrame("economy.economy", HudSlot.Manage, IconKind.Economy, "Economy");
            m_EconomyFrame.SetHelp();
            foreach (PanelFrame frame in new[] { m_FinanceFrame, m_EconomyFrame })
            {
                frame.Root.AddToClassList("os-econ-panel");
                frame.SetRoleNote(frame.Id); // co-op roles (#375): another role's panel says whose it is
                m_Root.Add(frame.Root);
            }

            m_FinanceFrame.Root.Q<Button>(className: "os-frame-close").name = "economy.close"; // for scripted runs (-osuiscript)
            m_FinanceFrame.Closed += () => { if (m_Page == Page.Budget) m_Page = Page.None; };
            m_EconomyFrame.Closed += () => { if (m_Page == Page.Economy) m_Page = Page.None; };
            SetUpTabs();
            Tooltips.Enable(m_Root);
            Register();
            HudRegistry.Changed += RegisterIfCleared;
            Translations.Changed += Rebuild;
            m_Refresh = m_Root.schedule.Execute(Refresh).Every(1000);
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
            HudRegistry.Changed -= RegisterIfCleared;
            Translations.Changed -= Rebuild;
        }

        // The HUD clears its registry when a city ends; put the buttons back for the next one.
        void RegisterIfCleared()
        {
            if (HudRegistry.Tools.All(t => t.Id != "economy.budget")) Register();
        }

        void Register()
        {
            HudRegistry.Register(new HudTool
            {
                // TRANSLATORS: A text in the economy panels, beside the finance icon. Short text: keep the translation short too
                Id = "economy.budget", Group = "City", Order = 90, Name = "Budget", Icon = IconKind.Finance,
                IsActive = () => m_Page == Page.Budget, Toggle = () => Show(m_Page == Page.Budget ? Page.None : Page.Budget),
            });
            HudRegistry.Register(new HudTool
            {
                // TRANSLATORS: A text in the economy panels, beside the economy icon. Short text: keep the translation short too
                Id = "economy.economy", Group = "City", Order = 90, Name = "Economy", Icon = IconKind.Economy,
                IsActive = () => m_Page == Page.Economy, Toggle = () => Show(m_Page == Page.Economy ? Page.None : Page.Economy),
            });
        }

        static EconomyPanels s_Instance;

        /// <summary>
        /// The status bar's money (#415): Finances on its Treasury tab, or closed again when that is what shows.
        /// False when there are no finances to open (no city).
        /// </summary>
        public static bool ShowTreasury()
        {
            EconomyPanels panels = s_Instance;
            if (panels == null || panels.m_FinanceFrame == null) return false;
            if (panels.m_Page == Page.Budget && panels.m_FinanceTab == FinanceTab.Treasury)
            {
                panels.Show(Page.None);
                return true;
            }

            if (panels.m_FinanceTab != FinanceTab.Treasury)
            {
                panels.m_FinanceTab = FinanceTab.Treasury;
                panels.SetUpTabs();
            }

            panels.Show(Page.Budget);
            return true;
        }

        void Show(Page page)
        {
            m_Page = page;
            if (page == Page.None)
            {
                m_FinanceFrame.Close();
                m_EconomyFrame.Close();
                m_Page = Page.None;
                return;
            }

            (page == Page.Budget ? m_FinanceFrame : m_EconomyFrame).Open(); // the other closes, as the slot holds one
            Rebuild();
        }

        /// <summary>The finances' and the economy's tabs; each tab's page is built when it opens.</summary>
        void SetUpTabs()
        {
            m_EconomyFrame.SetTabs(s_EconomyTabs, m_EconomyTab, (tab, page) =>
            {
                m_EconomyTab = tab;
                m_EconomyPage = page;
                Build(force: true);
            });

            m_FinanceFrame.SetTabs(s_FinanceTabs, m_FinanceTab, (tab, page) =>
            {
                m_FinanceTab = tab;
                m_FinancePage = page;
                if (tab == FinanceTab.Treasury)
                {
                    page.Add(m_Treasury.Root);
                    m_Treasury.Refresh();
                }
                else if (tab == FinanceTab.Concessions)
                {
                    page.Add(m_Concessions.Root);
                    m_Concessions.Refresh();
                }
                else
                {
                    Build(force: true);
                }
            });
        }

        // A page shown afresh or another language: built anew.
        void Rebuild()
        {
            if (m_FinanceFrame == null) return;
            SetUpTabs();
            Build(force: true);
        }

        // Every second: the figures change, the rows mostly do not (issue #559).
        void Refresh() => Build(force: false);

        /// <summary>
        /// Builds the page, detached, then either updates the rows on screen in
        /// place from it (<see cref="UiPatch"/>: no relayout, no flicker, the
        /// reader's place kept) or, when rows came or went, swaps it in.
        /// </summary>
        void Build(bool force)
        {
            if (m_FinanceFrame == null || m_Page == Page.None) return;
            bool finances = m_Page == Page.Budget;
            if (finances && m_FinanceTab == FinanceTab.Treasury)
            {
                m_Treasury.Refresh();
                return;
            }

            if (finances && m_FinanceTab == FinanceTab.Concessions)
            {
                m_Concessions.Refresh();
                return;
            }

            VisualElement target = finances ? m_FinancePage : m_EconomyPage;
            if (target == null) return;
            var fresh = new VisualElement();
            // A neighbour's player sees their own municipality's budget (issue #442); the governed municipality's for everyone else.
            using (Core.Politics.GovernanceSession.EnterMunicipality(Core.Politics.GovernanceSession.LocalMunicipality))
            {
                BuildPage(fresh);
            }

            if (!force && UiPatch.PatchChildren(target, fresh))
            {
                return;
            }

            // Rows came or went: the frame's scroll view keeps the reader's place.
            target.Clear();
            while (fresh.childCount > 0) target.Add(fresh[0]);
        }

        void BuildPage(VisualElement page)
        {
            EconomyWorld world = EconomySession.Current;
            m_Body = page;
            if (world == null)
            {
                m_Body.Add(Ui.Text("The economy starts with the first tick of a game.", "os-dim"));
                return;
            }

            if (m_Page == Page.Budget)
            {
                if (m_FinanceTab == FinanceTab.Incentives) BuildIncentives(world);
                else if (m_FinanceTab == FinanceTab.Services) BuildServices(world);
                else BuildBudget(world);
            }
            else if (m_EconomyTab == EconomyTab.Goods)
            {
                BuildGoodsAndTrade(world);
            }
            else if (m_EconomyTab == EconomyTab.Housing)
            {
                BuildHousing();
            }
            else
            {
                BuildEconomy(world);
            }
        }

        // ---------- Pieces ----------

        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        // TRANSLATORS: A text in the economy panels. {0} is a number
        // In the player's language (issue #549): DisplayUnits formats with the game's culture.
        static string Percent(int bp) => Translations.T("{0} %", DisplayUnits.Number(bp / 100.0, bp % 100 == 0 ? "0" : bp % 10 == 0 ? "0.0" : "0.00"));

        static VisualElement Stat(IconKind icon, string value, [Localised] string tooltip, string valueClass = null)
        {
            var stat = Ui.Box("os-stat", "os-econ-stat");
            stat.Add(new Icon(icon));
            Label label = Ui.Raw(value, "os-stat-value");
            if (valueClass != null) label.AddToClassList(valueClass);
            stat.Add(label);
            Ui.LocaliseTooltip(stat, tooltip);
            return stat;
        }

        static VisualElement Section(IconKind icon, [Localised] string tooltip)
        {
            var row = Ui.Box("os-row", "os-econ-section");
            row.Add(new Icon(icon));
            Ui.LocaliseTooltip(row, tooltip);
            return row;
        }

        static VisualElement Line(VisualElement icon, string tooltip, params VisualElement[] cells)
        {
            var row = Ui.Box("os-row", "os-econ-line");
            row.Add(icon);
            foreach (VisualElement c in cells) row.Add(c);
            if (tooltip != null) row.tooltip = tooltip;
            return row;
        }

        static Label Cell(string text, params string[] classes)
        {
            Label l = Ui.Raw(text, "os-econ-cell");
            foreach (string c in classes) l.AddToClassList(c);
            return l;
        }

        /// <summary>A rate as set; while the month is still charged at another (issue #1786), an arrow and the reason on mouse-over.</summary>
        static Label RateCell(string set, string charged, TaxBase monthly = TaxBase.Income)
        {
            bool atOnce = monthly == TaxBase.Sales || monthly == TaxBase.RoomPrice || monthly == TaxBase.PropertyTransfer;
            if (atOnce || set == charged) return Cell(set, "os-econ-strong");
            Label l = Cell(charged + " → " + set, "os-econ-strong");
            // TRANSLATORS: Tooltip of a tax rate or fee just changed. {0} and {1} are the old and the new rate or amount
            l.tooltip = Translations.T("This month is charged at {0}; {1} counts from next month", charged, set);
            return l;
        }

        static Button Small(IconKind icon, [Localised] string tooltip, Action clicked) => Ui.IconButton(icon, tooltip, clicked, "os-econ-small");

        static IconKind LineIcon(string line)
        {
            string kind = line.Split(':')[0];
            return kind switch
            {
                "tax" => IconKind.Tax,
                "fee" => IconKind.Money,
                "tariff" => IconKind.Utilities,
                "concession" => IconKind.Handshake,
                "transfer" => IconKind.Politics,
                "grant" => IconKind.Grant,
                "cofunding" => IconKind.Handshake,
                "clawback" => IconKind.Critical,
                "loan" or "interest" or "principal" => IconKind.Loan,
                "upkeep" or "backlog" or "repairs" => IconKind.Building,
                "construction" => IconKind.Mountain,
                "incentive" => IconKind.Shop,
                "overdraft" => IconKind.Warning,
                "flood" => IconKind.Rain,
                "disposal" => IconKind.Bulldoze,
                "events" => IconKind.Trophy,
                _ => IconKind.Money,
            };
        }

        /// <summary>A budget line's name for the player, in a month of <paramref name="year"/>; shared with the treasury's list of large movements.</summary>
        internal static string LineName(EconomyWorld world, string line, int year)
        {
            string[] parts = line.Split(new[] { ':' }, 2);
            string id = parts.Length > 1 ? parts[1] : string.Empty;
            IFiscalRules rules = world.Budget.Rules;
            switch (parts[0])
            {
                case "tax": return Translations.T(rules.Taxes.FirstOrDefault(t => t.Id == id).Name ?? id);
                case "fee":
                    if (line == Core.Zoning.BuildingPermitRules.FeeLine) return Translations.T("Building permit fees");
                    return Translations.T(rules.Fees.FirstOrDefault(f => f.Id == id).Name ?? id);
                case "tariff": return TariffName(id);
                case "concession": return id == "rent" ? Translations.T("Utility concessions: rent") : id == "penalties" ? Translations.T("Utility concessions: penalties")
                    : id == "compensation" ? Translations.T("Utility concessions bought out")
                    : id == "fees" ? Translations.T("Utility concessions: fees for projects") : line;
                case "transfer":
                {
                    string transfer = Translations.T(rules.Transfers.FirstOrDefault(t => t.Id == id).Name ?? id);
                    int factor = MunicipalBudget.StateTransferFactorIn(year);
                    // TRANSLATORS: A line of the budget. {0} is the name of a transfer from the state, {1} this year's share of its usual amount with the percent sign, as the national government sets it ("State transfer · 104 %")
                    return factor == EconomyMath.BasisPoints ? transfer : Translations.T("{0} · {1}", transfer, Percent(factor));
                }

                // The state's co-funding the mayor lobbied for (issue #325) is a grant the rules do not list.
                case "grant" when id.StartsWith(ChallengeCommandUtil.LinePrefix.Substring(6), StringComparison.Ordinal):
                    // TRANSLATORS: A text in the economy panels. {0} is the words
                    // A state challenge met (issue #651): grant:challenge_<id>.
                    return Translations.T("Challenge met: {0}", ChallengeViews.Words(id.Substring(ChallengeCommandUtil.LinePrefix.Length - 6)));
                case "grant": return Translations.T(rules.Grants.FirstOrDefault(g => g.Id == id).Name ?? world.Budget.Grants.FirstOrDefault(g => g.Rule.Id == id)?.Rule.Name ?? id);
                // TRANSLATORS: A text in the economy panels. {0} is the t
                case "clawback": return Translations.T("Grant clawed back: {0}", Translations.T(rules.Grants.FirstOrDefault(g => g.Id == id).Name
                    ?? world.Budget.Grants.FirstOrDefault(g => g.Rule.Id == id)?.Rule.Name ?? id));
                case "cofunding": return Translations.T("Our share of state works");
                // TRANSLATORS: A text in the economy panels. {0} is a value
                case "loan": return Translations.T("Loan {0} received", id);
                // TRANSLATORS: A text in the economy panels. {0} is a value
                case "interest": return Translations.T("Interest on loan {0}", id);
                // TRANSLATORS: A text in the economy panels. {0} is a value
                case "principal": return Translations.T("Repayment of loan {0}", id);
                case "upkeep": return Translations.T(world.Budget.RecurringCosts.FirstOrDefault(c => c.Id == id)?.Name ?? id);
                case "construction": return Translations.T("Construction and terraforming");
                case "disposal": return DisposalName(id);
                // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
                case "sales": return id == "recycling" ? Translations.T("Recycled materials sold") : id == "composting" ? Translations.T("Compost sold") : line;
                case "incentive": return Translations.T("Rent paid for new firms (incentive)");
                case "subsidy": return id == "rooftop_solar" ? Translations.T("Rooftop solar subsidies") : line;
                // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
                case "overdraft": return Translations.T("Overdraft interest");
                // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
                case "repairs": return id == "bridges" ? Translations.T("Bridge inspections and repairs") : Translations.T("Road resurfacing");
                case "flood": return id == "roads" ? Translations.T("Flood repairs: streets") : Translations.T("Flood repairs: public buildings");
                case "events" when id == "city": return Translations.T("City events: stalls and entries, stewards and stages");
                case "events": return Translations.T("Sports events: tickets and running costs");
                case "attractions": return Translations.T("Attractions: tickets bought by hotel guests");
                case "assets": return id == "rents" ? Translations.T("Rents of the shops and restaurants in the city's landmarks") : line;
                // TRANSLATORS: A line of the city's budget (issue #1756): what its direct-current power cables earn, the difference in the price of electricity between their two ends
                case "trade" when id == "links": return Translations.T("Direct-current links: the difference in price");
                case "trade": return id == "exit" ? Translations.T("Electricity and water contracts ended early") : Translations.T("Electricity and water sold to neighbours");
                case "fines": return id == "river_flow" ? Translations.T("Fines: the river below a dam kept under its minimum flow") : line;
                // TRANSLATORS: A text in the economy panels. {0} is the t
                case "backlog": return Translations.T("Maintenance put off, now done: {0}", Translations.T(Departments.All.FirstOrDefault(d => d.Id == id)?.Name ?? id));
                default: return line;
            }
        }

        /// <summary>A budget line of waste disposal (issues #283 and #284).</summary>
        static string DisposalName(string id) => id switch
        {
            "export" => Translations.T("Waste trucked out of the city"),
            "haul" => Translations.T("Waste hauled to the facilities"),
            // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
            "landfill" => Translations.T("Landfill tax"),
            // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
            "incinerator" => Translations.T("Incineration tax"),
            // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
            _ => Translations.T("Waste disposal"),
        };

        /// <summary>A budget line of utility bills the city collects (<see cref="Core.Utilities.UtilityTariffs"/>).</summary>
        static string TariffName(string id) => id switch
        {
            // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
            "electricity" => Translations.T("Electricity bills"),
            // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
            "water" => Translations.T("Water bills"),
            // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
            "sewage" => Translations.T("Sewage bills"),
            // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
            "gas" => Translations.T("Gas bills"),
            "heating" => Translations.T("District heating bills"),
            _ => id,
        };

        /// <summary>Insolvency and the state's recovery programme (issue #306): the player may accept bankruptcy here.</summary>
        void BuildStanding(MunicipalBudget b)
        {
            if (b.Insolvent)
            {
                // TRANSLATORS: A text in the economy panels. {0} is the overdrawn months; {1} is the over limit months
                string tip = Translations.T("Insolvent: overdrawn {0} months running, over the debt limit {1} months running.", b.OverdrawnMonths, b.OverLimitMonths)
                    + "\n" + Translations.T("Accepting bankruptcy hands the finances to the state: debts rolled into one long loan, taxes at their maximum, no new loans, a monthly ceiling on one-off spending. A scenario is lost and goes on as a sandbox.");
                // TRANSLATORS: "Accept bankruptcy": A text in the economy panels, beside the critical icon. Short text: keep the translation short too
                Button accept = Small(IconKind.Critical, "Accept bankruptcy", () => CommandQueue.Enqueue(new DeclareBankruptcyCommand()));
                // TRANSLATORS: A text in the economy panels, beside the critical icon. Short text: keep the translation short too
                m_Body.Add(Line(new Icon(IconKind.Critical), tip, Cell(Translations.T("Insolvent"), "os-econ-strong", "os-econ-bad"), Ui.Box("os-grow"), accept));
            }
            else if (b.UnderOversight)
            {
                // TRANSLATORS: A text in the economy panels. {0} is an amount of money; {1} is an amount of money
                string tip = Translations.T("Bankrupt: the state runs the finances. One-off spending this month {0} of {1} allowed.", Money(b.OneOffSpentThisMonthCents), Money(b.OversightSpendingCapCents))
                    // TRANSLATORS: A text in the economy panels. {0} is the min oversight months; {1} is the recovery months needed; {2} is the recovery months
                    + "\n" + Translations.T("The programme ends after {0} months once the balance is positive and the debt within the limit for {1} months running ({2} so far).",
                        MunicipalBudget.MinOversightMonths, MunicipalBudget.RecoveryMonthsNeeded, b.RecoveryMonths);
                m_Body.Add(Line(new Icon(IconKind.Politics), tip, Cell(Translations.T("Under the state's recovery programme"), "os-econ-strong", "os-econ-bad")));
            }
        }

        // ---------- Budget ----------

        void BuildBudget(EconomyWorld world)
        {
            MunicipalBudget b = world.Budget;
            BudgetMonth last = b.History.Count > 0 ? b.History[b.History.Count - 1] : null;
            BudgetMonth month = last ?? b.Current;

            var top = Ui.Box("os-row", "os-wrap");
            // TRANSLATORS: "Balance": A row in a panel in the economy panels, beside the money icon. Short text: keep the translation short too
            top.Add(Stat(IconKind.Money, b.UnlimitedMoney ? "∞" : Money(b.BalanceCents), "Balance", b.Overdrawn ? "os-econ-bad" : null));
            top.Add(Stat(IconKind.Income, Money(month.TotalIncome), last == null ? "Income this month so far" : "Income last month"));
            top.Add(Stat(IconKind.Expense, Money(month.TotalExpenses), last == null ? "Spending this month so far" : "Spending last month"));
            top.Add(Stat(IconKind.Loan, Money(b.DebtCents) + " / " + Money(b.DebtLimitCents), "Debt and the legal limit", b.OverDebtLimit ? "os-econ-bad" : null));
            top.Add(CreditStat(b));
            m_Body.Add(top);
            BuildStanding(b);
            BudgetForecast forecast = ForecastOf(world);
            BuildRunsOut(world, forecast);

            // TRANSLATORS: "Taxes": A text in the economy panels, beside the tax icon. Short text: keep the translation short too
            // Taxes and fees, each with - and + inside the ruleset's range.
            m_Body.Add(Section(IconKind.Tax, "Taxes"));
            foreach (TaxRate t in b.Rules.Taxes)
            {
                TaxRate tax = t;
                int rate = b.TaxRateBp(t.Id);
                int step = Math.Max(1, (t.MaxRateBp - t.MinRateBp) / 20);
                if (step > 10) step = step / 10 * 10;
                month.Income.TryGetValue("tax:" + t.Id, out long raised);
                bool asState = t.SetByState && MunicipalBudget.GodMode && Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateTaxes);
                if (asState)
                {
                    // God mode: the state's rate is the player's, a point at a time (state.taxes, issue #329).
                    step = Math.Min(step, 100);
                    m_Body.Add(Line(new Icon(IconKind.Politics),
                        // TRANSLATORS: A text in the economy panels, beside the politics icon. {0} is the t; {1} is a percentage
                        Translations.T("{0}: set by the state; {1} of it reaches the municipality", Translations.T(t.Name), Percent(t.MunicipalShareBp)),
                        // TRANSLATORS: "Lower": A text in the economy panels, beside the politics icon. Short text: keep the translation short too
                        Small(IconKind.Minus, "Lower", () => CommandQueue.Enqueue(new SetTaxRateCommand(tax.Id, Math.Max(tax.MinRateBp, rate - step), tax.MinRateBp, tax.MaxRateBp))),
                        RateCell(Percent(rate), Percent(b.ChargedTaxRateBp(t.Id)), t.Base),
                        // TRANSLATORS: "Raise": A text in the economy panels, beside the politics icon. Short text: keep the translation short too
                        Small(IconKind.Plus, "Raise", () => CommandQueue.Enqueue(new SetTaxRateCommand(tax.Id, Math.Min(tax.MaxRateBp, rate + step), tax.MinRateBp, tax.MaxRateBp))),
                        Cell(Money(raised), "os-econ-right", "os-dim")));
                    continue;
                }

                if (t.SetByState)
                {
                    // State taxes: shown with what reaches the municipality, not changeable.
                    m_Body.Add(Line(new Icon(IconKind.Politics),
                        // TRANSLATORS: A text in the economy panels, beside the politics icon. {0} is the t; {1} is a percentage
                        Translations.T("{0}: set by the state; {1} of it reaches the municipality", Translations.T(t.Name), Percent(t.MunicipalShareBp)),
                        Ui.Box("os-econ-small-space"), Cell(Percent(rate), "os-dim"), Ui.Box("os-econ-small-space"),
                        Cell(Money(raised), "os-econ-right", "os-dim")));
                    continue;
                }

                // Clicks go on from what is asked already, so a second one changes the proposal (#1791).
                Core.Politics.Proposal askedTax = PendingOf(Core.Politics.ProposalSubjects.Tax(t.Id));
                int from = askedTax != null ? (int)askedTax.Effect.Value : rate;
                var lowerTax = new SetTaxRateCommand(tax.Id, Math.Max(tax.MinRateBp, from - step), tax.MinRateBp, tax.MaxRateBp);
                var raiseTax = new SetTaxRateCommand(tax.Id, Math.Min(tax.MaxRateBp, from + step), tax.MinRateBp, tax.MaxRateBp);
                m_Body.Add(Line(new Icon(IconKind.Tax),
                    // TRANSLATORS: A text in the economy panels, beside the tax icon. {0} is the t; {1} is a percentage; {2} is a percentage
                    Translations.T("{0}: {1} to {2} allowed", Translations.T(t.Name), Percent(t.MinRateBp), Percent(t.MaxRateBp)),
                    // TRANSLATORS: "Lower": A text in the economy panels, beside the tax icon. Short text: keep the translation short too
                    Asking(Small(IconKind.Minus, "Lower", () => CommandQueue.Enqueue(lowerTax)), _ => TaxRequest(lowerTax, tax.Name, rate)),
                    RateCell(Percent(rate), Percent(b.ChargedTaxRateBp(t.Id)), t.Base),
                    // TRANSLATORS: "Raise": A text in the economy panels, beside the tax icon. Short text: keep the translation short too
                    Asking(Small(IconKind.Plus, "Raise", () => CommandQueue.Enqueue(raiseTax)), _ => TaxRequest(raiseTax, tax.Name, rate)),
                    Cell(Money(raised), "os-econ-right", "os-dim")));
                AddPending(askedTax, askedTax == null ? null : Percent((int)askedTax.Effect.Value));
            }

            foreach (FeeRule f in b.Rules.Fees)
            {
                FeeRule fee = f;
                long amount = b.FeeCents(f.Id);
                long step = Math.Max(1_00, (f.MaxCents - f.MinCents) / 20 / 100 * 100);
                month.Income.TryGetValue("fee:" + f.Id, out long raised);
                Core.Politics.Proposal askedFee = PendingOf(Core.Politics.ProposalSubjects.Fee(f.Id));
                long from = askedFee?.Effect.Value ?? amount;
                var lowerFee = new SetFeeCommand(fee.Id, Math.Max(fee.MinCents, from - step));
                var raiseFee = new SetFeeCommand(fee.Id, Math.Min(fee.MaxCents, from + step));
                m_Body.Add(Line(new Icon(IconKind.Money),
                    // TRANSLATORS: A text in the economy panels, beside the money icon. {0} is the t
                    Translations.T("{0}, per household a month", Translations.T(f.Name)),
                    // TRANSLATORS: "Lower": A text in the economy panels, beside the money icon. Short text: keep the translation short too
                    Asking(Small(IconKind.Minus, "Lower", () => CommandQueue.Enqueue(lowerFee)), _ => FeeRequest(lowerFee, fee.Name, amount)),
                    RateCell(Money(amount), Money(b.ChargedFeeCents(f.Id))),
                    // TRANSLATORS: "Raise": A text in the economy panels, beside the money icon. Short text: keep the translation short too
                    Asking(Small(IconKind.Plus, "Raise", () => CommandQueue.Enqueue(raiseFee)), _ => FeeRequest(raiseFee, fee.Name, amount)),
                    Cell(Money(raised), "os-econ-right", "os-dim")));
                AddPending(askedFee, askedFee == null ? null : Money(askedFee.Effect.Value));
            }

            BuildDepartments(b);

            // Where the money came from and went.
            m_Body.Add(Section(IconKind.Income, last == null ? "Income this month so far" : "Income last month"));
            foreach (KeyValuePair<string, long> kv in month.Income.OrderByDescending(kv => kv.Value).Take(10))
            {
                m_Body.Add(Line(new Icon(LineIcon(kv.Key)), LineName(world, kv.Key, month.Year), Cell(Money(kv.Value), "os-econ-right")));
            }

            m_Body.Add(Section(IconKind.Expense, last == null ? "Spending this month so far" : "Spending last month"));
            foreach (KeyValuePair<string, long> kv in month.Expenses.OrderByDescending(kv => kv.Value).Take(10))
            {
                m_Body.Add(Line(new Icon(LineIcon(kv.Key)), LineName(world, kv.Key, month.Year), Cell(Money(kv.Value), "os-econ-right")));
            }

            if (month.Uncollected > 0)
            {
                m_Body.Add(Line(new Icon(IconKind.Warning), Translations.T("Taxes and fees households could not pay"), Cell(Money(month.Uncollected), "os-econ-right", "os-econ-bad")));
            }

            // TRANSLATORS: "Loans": A text in the economy panels, beside the loan icon. Short text: keep the translation short too
            // Loans: the ones running, and new ones at the rate a bank offers now.
            m_Body.Add(Section(IconKind.Loan, "Loans"));
            foreach (Loan l in b.Loans)
            {
                Loan loan = l;
                VisualElement loanRow = Line(new Icon(IconKind.Loan),
                    // TRANSLATORS: A text in the economy panels, beside the loan icon. {0} is a value; {1} is an amount of money
                    Translations.T("Loan {0}: {1} a month", l.Id, Money(l.MonthlyPaymentCents)) + "\n"
                        // TRANSLATORS: A text in the economy panels, beside the loan icon. {0} is the count
                        + Translations.N(l.MonthsLeft, "{0} month left", "{0} months left"),
                    Cell(Money(l.OutstandingCents), "os-econ-strong"), Cell(Percent(l.RateBp), "os-dim"),
                    Small(IconKind.Close, "Repay in full", () => CommandQueue.Enqueue(new RepayLoanCommand(loan.Id))));
                loanRow.name = "loan-" + l.Id; // another loan in the same place is another row
                m_Body.Add(loanRow);
            }

            var offers = Ui.Box("os-row", "os-wrap");
            foreach (long amount in WaysOut.LoanOffersCents) // the same offers as the ways out of "can't afford it" (#882)
            {
                long a = amount;
                int rate = b.OfferedRateBp(b.DebtCents + a);
                // A ruleset may let loans run for fewer than 20 years (bank.max_years, issue #549).
                int years = Math.Max(1, Math.Min(20, b.Rules.Debt.MaxYears));
                Button take = Ui.Button(string.Empty, () => CommandQueue.Enqueue(new TakeLoanCommand(a, years)), "os-econ-offer");
                take.name = "loan.take." + (a / 1_000_000_00L) + "m"; // for scripted runs (-osuiscript): loan.take.1m, .5m, .20m
                take.Add(new Icon(IconKind.Plus));
                take.Add(Ui.Raw(Money(a)));
                take.SetEnabled(b.DebtCents + a <= b.DebtLimitCents && !b.UnderOversight && !MunicipalBudget.NoLoans);
                // TRANSLATORS: A tooltip in the economy panels. {0} is the count; {1} is an amount of money; {2} is a percentage
                take.tooltip = Translations.N(years, "Borrow {1} over {0} year at {2} a year", "Borrow {1} over {0} years at {2} a year", Money(a), Percent(rate))
                    // TRANSLATORS: A tooltip in the economy panels. {0} is the letters
                    + "\n" + Translations.T("Credit rating with this loan: {0}", CreditRating.Letters(b.RatingWithDebt(b.DebtCents + a).Grade));
                // A town's first small loan still goes to the vote where the rules want one, but no party opposes it (#882).
                if (Core.Politics.PoliticsSession.Current != null && Core.Politics.PlayerRequests.IsStartUpLoan(b.DebtCents, b.DebtLimitCents, a))
                    take.tooltip += "\n" + Translations.T("A first small loan: no party opposes it on principle.");
                // TRANSLATORS: A tooltip on a bank loan the city can take. {0} is an amount of money. The rules say up to what sum the mayor decides alone
                if (b.BorrowedLastYearCents > 0) take.tooltip += "\n" + Translations.T("Borrowed over the last year: {0}. It counts with this loan when the rules say who decides.", Money(b.BorrowedLastYearCents));
                bool startUp = Core.Politics.PlayerRequests.IsStartUpLoan(b.DebtCents, b.DebtLimitCents, a);
                Asking(take, w => Core.Politics.PlayerRequests.Loan(w.PlayerPartyId, a, years, null, startUp, b.BorrowedLastYearCents));
                if (MunicipalBudget.NoLoans) take.tooltip = MunicipalBudget.NoLoansReason; // #654
                offers.Add(take);
            }

            m_Body.Add(offers);
            if (Core.Politics.PoliticsSession.Current is Core.Politics.PoliticsWorld politics)
            {
                foreach (Core.Politics.Proposal p in politics.Proposals.Where(p => p.IsOpen && p.Kind == Core.Politics.Decisions.Loan)) AddPending(p, Money(p.CostCents));
            }

            // Grants the rules offer, and how each application stands.
            if (b.Rules.Grants.Count > 0)
            {
                // TRANSLATORS: "Grants": A text in the economy panels, beside the grant icon. Short text: keep the translation short too
                m_Body.Add(Section(IconKind.Grant, "Grants"));
                foreach (GrantRule g in b.Rules.Grants)
                {
                    GrantRule rule = g;
                    Grant latest = b.Grants.LastOrDefault(x => x.Rule.Id == g.Id);
                    string state = latest == null ? null : latest.Status switch
                    {
                        GrantStatus.Applied => Translations.T("Applied, waiting for a decision"),
                        // TRANSLATORS: A text in the economy panels. {0} is an amount of money; {1} is an amount of money
                        GrantStatus.Approved => Translations.T("Approved: {0} of {1} spent", Money(latest.SpentCents), Money(latest.RequiredSpendCents)),
                        // TRANSLATORS: A grant whose project is all spent. It is kept for good at the end of the next month, unless what was built is undone before
                        GrantStatus.Met => Translations.T("All spent: ours to keep once a month has closed on it"),
                        // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
                        GrantStatus.Rejected => Translations.T("Refused"),
                        // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
                        GrantStatus.Completed => Translations.T("Conditions met"),
                        // TRANSLATORS: A text in the economy panels. Short text: keep the translation short too
                        _ => Translations.T("Clawed back"),
                    };
                    // TRANSLATORS: A text in the economy panels. {0} is the t; {1} is an amount of money; {2} is a percentage; {3} is the t
                    string tip = Translations.T("{0}: {1}, the municipality pays {2} of the project, spent on {3}", Translations.T(g.Name), Money(g.AmountCents), Percent(g.CoFundingBp), Translations.T(g.Requires))
                        // TRANSLATORS: A text in the economy panels. {0} is the count
                        + "\n" + Translations.N(g.DeadlineMonths, "Deadline: {0} month after approval", "Deadline: {0} months after approval");
                    if (state != null) tip += "\n" + state;
                    bool open = latest != null && latest.Open;
                    long again = b.GrantAgainMs(g);
                    bool waits = !open && EconomySession.Current.NowMs < again;
                    // TRANSLATORS: A tooltip on a grant the city already had. {0} is a date
                    if (waits) tip += "\n" + Translations.T("The city can apply again from {0}", GameDates.Day(again));
                    // TRANSLATORS: "Apply": A text in the economy panels, beside the plus icon. Short text: keep the translation short too
                    Button apply = Small(IconKind.Plus, "Apply", () => CommandQueue.Enqueue(new ApplyForGrantCommand(rule.Id)));
                    apply.SetEnabled(!open && !waits);
                    IconKind mark = latest == null ? IconKind.Grant : latest.Status switch
                    {
                        GrantStatus.Approved or GrantStatus.Met or GrantStatus.Completed => IconKind.Grant,
                        GrantStatus.Applied => IconKind.Calendar,
                        _ => IconKind.Warning,
                    };
                    m_Body.Add(Line(new Icon(mark), tip, Cell(Money(g.AmountCents), "os-econ-strong"), Ui.Box("os-grow"), apply));
                }
            }

            BuildReliefFund();
            BuildChallenges();
            BuildForecast(forecast);
        }

        /// <summary>The disaster relief fund's balance (issue #768), once it is on or holds anything; set on the repairs panel.</summary>
        void BuildReliefFund()
        {
            ReliefFund fund = ReliefFundSession.Current;
            if (fund.RatePercent == 0 && fund.BalanceCents == 0) return;
            m_Body.Add(Section(IconKind.Savings, "Disaster relief fund: it pays the city's repairs while it lasts"));
            // TRANSLATORS: A tooltip in the economy panels. {0} is a percentage; {1} is an amount of money
            string tip = Translations.T("{0} % of each month's taxes goes in; {1} paid out so far", fund.RatePercent, Money(fund.PaidOutCents));
            m_Body.Add(Line(new Icon(IconKind.Savings), tip, Cell(Money(fund.BalanceCents), "os-econ-strong")));
        }

        /// <summary>The credit rating (issue #747), with what moves it and what a small new loan would cost.</summary>
        static VisualElement CreditStat(MunicipalBudget b)
        {
            CreditAssessment a = b.Rating;
            var stat = Ui.Box("os-stat", "os-econ-stat");
            stat.Add(new Icon(IconKind.Loan));
            Label label = Ui.Raw(CreditRating.Letters(a.Grade), "os-stat-value");
            if (a.Grade >= CreditGrade.Bb) label.AddToClassList("os-econ-bad");
            stat.Add(label);

            var lines = new List<string>
            {
                // TRANSLATORS: A text in the economy panels. {0} is a percentage
                Translations.T("Credit rating, from AAA (best) to CCC. It sets the rate on new loans: {0} a year just now. Loans already running keep theirs.", Percent(b.OfferedRateBp(b.DebtCents))),
                // TRANSLATORS: A text in the economy panels. {0} is a percentage
                Translations.T("Debt: {0} of the legal limit", DisplayUnits.Permille(a.DebtSharePermille)),
            };
            if (a.BalancePoints > 0) lines.Add(Translations.T("The overdraft lowers it."));
            // TRANSLATORS: A text in the economy panels. {0} is the count
            else if (a.BalancePoints < 0) lines.Add(Translations.N(CreditRating.ReserveMonths, "A reserve of over {0} month of revenue helps it.", "A reserve of over {0} months of revenue helps it."));
            if (a.DeficitPoints > 0) lines.Add(Translations.T("Running spending above running revenue over the last year lowers it."));
            if (a.HeldDown) lines.Add(b.UnderOversight ? Translations.T("The state's recovery programme holds it at the bottom.") : Translations.T("Insolvency holds it down."));
            stat.tooltip = string.Join("\n", lines);
            return stat;
        }

        const int ShareStepBp = 500;

        static readonly IconKind[] DepartmentIcons = { IconKind.Road, IconKind.Transport, IconKind.Utilities, IconKind.Building };

        /// <summary>The proposal of the player's party that would set <paramref name="subject"/>, or null (issue #1791).</summary>
        static Core.Politics.Proposal PendingOf(string subject)
        {
            Core.Politics.PoliticsWorld w = Core.Politics.PoliticsSession.Current;
            return w?.PendingFor(subject, CommandSponsor.PartyOf(w, Core.Politics.GovernanceSession.LocalPlayer));
        }

        /// <summary>What is asked, under what is in force: the vote mark, the value, the seats, the days left and a way to take it back.</summary>
        void AddPending(Core.Politics.Proposal p, string value)
        {
            if (p != null) m_Body.Add(VoteForecasts.Pending(Core.Politics.PoliticsSession.Current, p, value, c => CommandQueue.Enqueue(c)));
        }

        /// <summary>The button's tooltip also says who would decide and how they would vote, counted when it shows.</summary>
        static Button Asking(Button button, Func<Core.Politics.PoliticsWorld, Core.Politics.ProposalRequest> ask)
        {
            Tooltips.SetExtra(button, () => VoteForecasts.Words(ask));
            return button;
        }

        /// <summary>A tax change's request; none (default) when it asks for the rate in force.</summary>
        static Core.Politics.ProposalRequest TaxRequest(SetTaxRateCommand c, string name, int now) => c.RateBp == now ? default : PoliticalGate.TaxRateRequest(c, name, now);

        static Core.Politics.ProposalRequest FeeRequest(SetFeeCommand c, string name, long now) =>
            c.AmountCents == now ? default : Core.Politics.PlayerRequests.Fee(CommandSponsor.Of(c), c.FeeId, name, now, c.AmountCents, null);

        /// <summary>The budget shares being edited, not yet proposed; null: the ones asked for, or in force (issue #1791).</summary>
        int[] m_SharesDraft;

        void DraftShares(int[] shares)
        {
            m_SharesDraft = shares;
            Refresh();
        }

        /// <summary>Budget shares per department (finance.budget): each share with − and +, and last month's spending against it.</summary>
        void BuildDepartments(MunicipalBudget b)
        {
            m_Body.Add(Section(IconKind.Finance, "Departments: their share of the budget, and what they spent last month"));
            IReadOnlyList<int> shares = b.Shares;
            Core.Politics.Proposal asked = PendingOf(Core.Politics.ProposalSubjects.Budget);
            int[] start = Core.Politics.BudgetDraft.Start(shares, asked);
            if (start == null || Core.Politics.BudgetDraft.Same(m_SharesDraft, start)) m_SharesDraft = null;
            int[] draft = m_SharesDraft ?? start;
            long operating = b.OperatingBudgetCents;
            for (int d = 0; d < Departments.Count; d++)
            {
                Department dep = Departments.All[d];
                DepartmentSpending s = b.Spending[d];
                int index = d;
                IconKind icon = d < DepartmentIcons.Length ? DepartmentIcons[d] : IconKind.Building;
                long need = b.MonthlyNeedCents(dep.Id);
                string rule = dep.Rule switch
                {
                    OverrunRule.DeferMaintenance => Translations.T("Over its share, it puts maintenance off and catches up when there is room."),
                    OverrunRule.CutService => Translations.T("Over its share, it cuts its service."),
                    _ => Translations.T("Over its share, it spends anyway, with a warning."),
                };
                // TRANSLATORS: A text in the economy panels. {0} is an amount of money
                string tip = Translations.T(dep.Name) + "\n" + rule + "\n" + Translations.T("Its costs: {0} a month", Money(need));
                // TRANSLATORS: A text in the economy panels. {0} is an amount of money
                if (s.BacklogCents > 0) tip += "\n" + Translations.T("Maintenance put off: {0}", Money(s.BacklogCents));
                // TRANSLATORS: A text in the economy panels. {0} is a percentage
                if (s.ServiceLevelBp < 10_000) tip += "\n" + Translations.T("Paid for {0} of its costs last month", Percent(s.ServiceLevelBp));

                if (draft == null)
                {
                    m_Body.Add(Line(new Icon(icon), tip, Ui.Box("os-econ-small-space"), Cell("–", "os-dim"), Ui.Box("os-econ-small-space"),
                        Cell(Money(need), "os-econ-right", "os-dim")));
                    continue;
                }

                // A first share-out still being asked for has none in force: what the department needs stands beside it.
                long allocation = shares == null ? 0 : b.AllocationCents(dep.Id);
                string inForce = shares == null ? "–" : Percent(shares[d]);
                // TRANSLATORS: A text in the economy panels. {0} is an amount of money; {1} is an amount of money
                if (shares != null) tip += "\n" + Translations.T("Its share: {0} of {1} a month", Money(allocation), Money(operating));
                m_Body.Add(Line(new Icon(icon), tip,
                    // TRANSLATORS: "Smaller share": A text in the economy panels, beside the minus icon. Short text: keep the translation short too
                    Small(IconKind.Minus, "Smaller share", () => DraftShares(Core.Politics.BudgetDraft.Shifted(draft, index, -ShareStepBp))),
                    // In force, and beside it what is being asked when that is another share.
                    Cell(shares != null && draft[d] == shares[d] ? inForce : inForce + " \u2192 " + Percent(draft[d]), "os-econ-strong"),
                    // TRANSLATORS: "Bigger share": A text in the economy panels, beside the minus icon. Short text: keep the translation short too
                    Small(IconKind.Plus, "Bigger share", () => DraftShares(Core.Politics.BudgetDraft.Shifted(draft, index, ShareStepBp))),
                    shares == null ? Cell(Money(need), "os-econ-right", "os-dim")
                        : Cell(Money(s.SpentCents) + " / " + Money(allocation), "os-econ-right", s.Over ? "os-econ-bad" : "os-dim")));
            }

            var actions = Ui.Box("os-row", "os-wrap");
            if (Core.Politics.BudgetDraft.NothingAsked(shares, asked))
            {
                var first = new SetBudgetSharesCommand(b.SuggestedShares());
                Button shareOut = Small(IconKind.Plus, "Share out the budget between departments, starting from what each needs now", () => CommandQueue.Enqueue(first));
                shareOut.name = "budget.shares.first";
                actions.Add(Asking(shareOut, w => Core.Politics.PlayerRequests.BudgetShares(CommandSponsor.Of(first), null, first.SharesBp, null)));
            }
            else if (draft != null)
            {
                if (m_SharesDraft != null)
                {
                    var propose = new SetBudgetSharesCommand(m_SharesDraft);
                    Button go = Small(IconKind.Check, "Propose these shares, all at once", () =>
                    {
                        CommandQueue.Enqueue(propose);
                        DraftShares(null);
                    });
                    go.name = "budget.shares.propose";
                    Asking(go, w => Core.Politics.BudgetDraft.Same(shares, propose.SharesBp) ? default
                        : Core.Politics.PlayerRequests.BudgetShares(CommandSponsor.Of(propose), shares, propose.SharesBp, null));
                    actions.Add(go);
                    actions.Add(Small(IconKind.Restore, "Drop these changes", () => DraftShares(null)));
                }

                int unshared = 10_000 - draft.Sum();
                // TRANSLATORS: A text in the economy panels (element os-dim). {0} is a percentage
                if (unshared > 0) actions.Add(Cell(Translations.T("Not shared out: {0}", Percent(unshared)), "os-dim"));
                if (shares != null) actions.Add(Small(IconKind.Close, "Stop sharing out the budget: every department spends what it needs",
                    () => CommandQueue.Enqueue(new SetBudgetSharesCommand(null))));
            }

            m_Body.Add(actions);
            AddPending(asked, null);
        }

        // ---------- Incentives (issue #490) ----------

        /// <summary>
        /// The programmes that draw people and firms in, which were console-only: the share of private renovations the
        /// municipality pays, the training courses for the unskilled, and the cheap land on offer.
        /// </summary>
        void BuildIncentives(EconomyWorld world)
        {
            IncentiveProgrammes p = world.Budget.Programmes;
            const int GrantStepBp = 500;

            m_Body.Add(Section(IconKind.Building, "Renovation grant: the share of private renovations the municipality pays"));
            var grant = Ui.Box("os-row");
            // TRANSLATORS: "Pay less": A text in the economy panels, beside the minus icon. Short text: keep the translation short too
            grant.Add(Small(IconKind.Minus, "Pay less", () => CommandQueue.Enqueue(new SetRenovationGrantCommand(Math.Max(0, p.RenovationGrantBp - GrantStepBp)))));
            grant.Add(Cell(Percent(p.RenovationGrantBp), "os-econ-strong"));
            // TRANSLATORS: "Pay more": A text in the economy panels, beside the plus icon. Short text: keep the translation short too
            grant.Add(Small(IconKind.Plus, "Pay more", () => CommandQueue.Enqueue(new SetRenovationGrantCommand(Math.Min(10_000, p.RenovationGrantBp + GrantStepBp)))));
            grant.Add(Ui.Box("os-grow"));
            grant.Add(Stat(IconKind.Check, p.RenovationsFunded.ToString("#,0", Inv), "Renovations funded so far"));
            m_Body.Add(grant);

            m_Body.Add(Section(IconKind.Graduate, "Training: courses for unskilled job seekers, a month"));
            var training = Ui.Box("os-row");
            const int SeatStep = 10;
            long cost = p.TrainingCostCents >= IncentiveProgrammes.MinTrainingCostCents ? p.TrainingCostCents : 1_500_00;
            // TRANSLATORS: "Fewer courses": A text in the economy panels, beside the minus icon. Short text: keep the translation short too
            training.Add(Small(IconKind.Minus, "Fewer courses", () => CommandQueue.Enqueue(new SetTrainingProgrammeCommand(Math.Max(0, p.TrainingSeats - SeatStep), cost))));
            training.Add(Cell(p.TrainingSeats.ToString("#,0", Inv), "os-econ-strong"));
            // TRANSLATORS: "More courses": A text in the economy panels, beside the plus icon. Short text: keep the translation short too
            training.Add(Small(IconKind.Plus, "More courses", () => CommandQueue.Enqueue(new SetTrainingProgrammeCommand(Math.Min(IncentiveProgrammes.MaxTrainingSeats, p.TrainingSeats + SeatStep), cost))));
            training.Add(Ui.Box("os-grow"));
            training.Add(Stat(IconKind.Money, Money(p.TrainingCostCents), "What each course costs"));
            training.Add(Stat(IconKind.Check, p.TrainedLastMonth.ToString("#,0", Inv), "Trained last month"));
            m_Body.Add(training);

            m_Body.Add(Section(IconKind.Shop, "Cheap land for new firms: the part of their rent not charged"));
            bool any = false;
            foreach (LandOffer offer in p.LandOffers)
            {
                any = true;
                // TRANSLATORS: A text in the economy panels, beside the shop icon. {0} is the land use; {1} is a percentage; {2} is the years
                m_Body.Add(Line(new Icon(IconKind.Shop), Translations.T("{0}: {1} off the rent for {2} years", offer.LandUse, Percent(offer.DiscountBp), offer.Years),
                    Cell(offer.LandUse), Cell(Percent(offer.DiscountBp), "os-econ-strong"), Cell(offer.Years.ToString(Inv), "os-dim")));
            }

            if (!any) m_Body.Add(Ui.Text("No cheap land on offer.", "os-dim"));
            // TRANSLATORS: A text in the economy panels (element os-dim). {0} is the count
            m_Body.Add(Ui.Raw(Translations.N(p.Leases.Count, "{0} firm on cheap land.", "{0} firms on cheap land."), "os-dim"));
        }

        // ---------- Economy ----------

        void BuildEconomy(EconomyWorld world)
        {
            List<Firm> firms = world.ActiveFirms.ToList();
            int seekers = world.Labour.Sum(l => l.Seekers);
            var top = Ui.Box("os-row", "os-wrap");
            // TRANSLATORS: "Firms": A row in a panel in the economy panels, beside the building icon. Short text: keep the translation short too
            top.Add(Stat(IconKind.Building, firms.Count.ToString("#,0", Inv), "Firms"));
            // TRANSLATORS: "Jobs filled": A row in a panel in the economy panels, beside the jobs icon. Short text: keep the translation short too
            top.Add(Stat(IconKind.Jobs, firms.Sum(f => f.Workers).ToString("#,0", Inv), "Jobs filled"));
            top.Add(Stat(IconKind.Residents, seekers.ToString("#,0", Inv), "People looking for work"));
            top.Add(Stat(IconKind.Transport, world.Labour.Sum(l => l.InCommuters).ToString("#,0", Inv), "Workers commuting in from outside"));
            top.Add(Stat(IconKind.Freight, world.ShipmentsInTransit.ToString("#,0", Inv), "Shipments on the way"));
            m_Body.Add(top);

            // Wages by skill level: four steps, from no qualification to expert.
            m_Body.Add(Section(IconKind.Jobs, "Wages and jobs by skill level"));
            // TRANSLATORS: "No qualification": A name or label in the economy panels. Short text: keep the translation short too | "Vocational": A name or label in the economy panels. Short text: keep the translation short too | "Degree": A name or label in the economy panels. Short text: keep the translation short too | "Expert": A name or label in the economy panels. Short text: keep the translation short too
            string[] levels = { Translations.Mark("No qualification"), Translations.Mark("Vocational"), Translations.Mark("Degree"), Translations.Mark("Expert") };
            for (int s = 0; s < world.Labour.Length; s++)
            {
                SkillMarket m = world.Labour[s];
                var level = Ui.Box("os-row", "os-econ-level");
                for (int i = 0; i <= s; i++) level.Add(Ui.Box("os-econ-pip"));
                m_Body.Add(Line(level,
                    // TRANSLATORS: A text in the economy panels (element os-econ-strong). {0} is the t; {1} is the employed; {2} is the in commuters; {3} is the vacancies; {4} is the seekers
                    Translations.T("{0}\nWorking: {1}\nCommuting in: {2}\nJobs open: {3}\nLooking for work: {4}", Translations.T(levels[s]), m.Employed, m.InCommuters, m.Vacancies, m.Seekers),
                    Cell(Money(m.WageCents), "os-econ-strong"),
                    Cell("+" + m.Vacancies.ToString("#,0", Inv), "os-econ-good"),
                    Cell("−" + m.Seekers.ToString("#,0", Inv), "os-econ-bad")));
            }

            // Industries: firms, workers and last month's profit.
            m_Body.Add(Section(IconKind.Building, "Industries: firms, workers, profit last month"));
            foreach (IGrouping<IndustryDef, Firm> group in firms.GroupBy(f => f.Industry).OrderByDescending(g => g.Sum(f => f.Workers)))
            {
                IndustryDef i = group.Key;
                string icon = world.Catalog.Goods[i.Offers().First()].Icon;
                long profit = group.Sum(f => f.LastMonth.Profit);
                m_Body.Add(Line(new Icon(icon), Translations.T(i.Name),
                    Cell(group.Count().ToString("#,0", Inv), "os-econ-strong"),
                    Cell(group.Sum(f => f.Workers).ToString("#,0", Inv)),
                    Cell(Money(profit), profit < 0 ? "os-econ-bad" : "os-econ-good")));
            }

            BuildNeeds(world);
            BuildOutCommuters(world);
            BuildClosures(world);
        }
    }
}
