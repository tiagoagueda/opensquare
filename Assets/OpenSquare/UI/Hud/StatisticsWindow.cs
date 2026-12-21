using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Chronicle;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Simulation.Chronicle;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The statistics window, opened from the toolbar (City group): a tab per
    /// area with history charts. Population and budget draw the histories the
    /// simulation keeps (<see cref="PopulationMonth"/>, ten years;
    /// <see cref="BudgetMonth"/>, three years), the economy its own
    /// (<see cref="EconomyWorld.History"/>, three years), traffic and the
    /// utilities theirs (<see cref="NetworkHistorySession"/>, ten years, issue
    /// #590), each beside the figures now. The month charts mark what happened
    /// (<see cref="ChronicleSession"/>, #672): elections, disasters, policies
    /// and big builds. Read-only, like every panel.
    /// </summary>
    public sealed partial class StatisticsWindow : MonoBehaviour
    {
        enum Area
        {
            Population,
            Budget,
            Economy,
            Traffic,
            Utilities,
            Services,
            Compare,
            Growth,
        }

        static readonly (Area, string)[] s_Tabs =
        {
            // TRANSLATORS: A name or label in the statistics window. Short text: keep the translation short too
            (Area.Population, Translations.Mark("Population")),
            // TRANSLATORS: A name or label in the statistics window. Short text: keep the translation short too
            (Area.Budget, Translations.Mark("Budget")),
            // TRANSLATORS: A name or label in the statistics window. Short text: keep the translation short too
            (Area.Economy, Translations.Mark("Economy")),
            // TRANSLATORS: A name or label in the statistics window. Short text: keep the translation short too
            (Area.Traffic, Translations.Mark("Traffic")),
            // TRANSLATORS: A name or label in the statistics window. Short text: keep the translation short too
            (Area.Utilities, Translations.Mark("Utilities")),
            // TRANSLATORS: A name or label in the statistics window. Short text: keep the translation short too
            (Area.Services, Translations.Mark("Services")),
            (Area.Growth, Translations.Mark("Growth")),
            (Area.Compare, Translations.Mark("Before and after")),
        };

        /// <summary>Months of births, deaths and migration drawn as bars (more would be too thin to read).</summary>
        const int BarMonths = 24;

        VisualElement m_Root;
        PanelFrame m_Frame;
        Area m_Area;
        VisualElement m_Page;
        ScrollView m_Scroll;
        string m_Shown;
        bool m_Open;

        // Today's population, counted for this window without writing anything (#1016).
        readonly PopulationView m_People = new PopulationView();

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
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<StatisticsWindow>() != null)
            {
                return;
            }

            new GameObject("Statistics window").AddComponent<StatisticsWindow>();
        }

        void Start()
        {
            m_Root = Ui.CreateDocument(gameObject, HudLayers.Windows);
            // TRANSLATORS: A text in the statistics window, beside the statistics icon. Short text: keep the translation short too
            // A frame in the Manage slot (#456, #457): the frame has the header, the pin and close; the tabs keep their own scrolling pages.
            m_Frame = new PanelFrame("statistics", HudSlot.Manage, IconKind.Statistics, "Statistics", scroll: false);
            m_Frame.SetHelp();
            m_Frame.Root.AddToClassList("os-stats-panel");
            m_Frame.Closed += () => m_Open = false;
            m_Root.Add(m_Frame.Root);
            Tooltips.Enable(m_Root);
            if (BeforeAfterSession.ShowOnOpen) m_Area = Area.Compare;
            Build();
            Register();
            HudRegistry.Changed += RegisterIfCleared;
            Translations.Changed += Build;
            m_Root.schedule.Execute(Refresh).Every(2000);
            m_Root.schedule.Execute(RefreshCompare).Every(250);
            if (BeforeAfterSession.ShowOnOpen)
            {
                // Back from a comparison: show its result.
                BeforeAfterSession.ShowOnOpen = false;
                SetOpen(true);
            }
        }

        void OnDestroy()
        {
            HudRegistry.Changed -= RegisterIfCleared;
            Translations.Changed -= Build;
        }

        // The HUD clears its registry when a city ends; put the button back for the next one.
        void RegisterIfCleared()
        {
            if (HudRegistry.Tools.All(t => t.Id != "statistics")) Register();
        }

        void Register()
        {
            HudRegistry.Register(new HudTool
            {
                // TRANSLATORS: A text in the statistics window, beside the statistics icon. Short text: keep the translation short too
                Id = "statistics", Group = "City", Order = 95, Name = "Statistics", Icon = IconKind.Statistics,
                IsActive = () => m_Open, Toggle = () => SetOpen(!m_Open),
            });
        }

        void SetOpen(bool open)
        {
            if (!open)
            {
                m_Frame.Close(); // its Closed clears m_Open
                m_Open = false;
                return;
            }

            m_Open = true;
            m_Frame.Open();   // one window in the Manage slot (#454)
            m_People.Recount();
            Fill(true);
        }

        /// <summary>The header and the tabs; the open tab's page is filled by <see cref="Fill"/>.</summary>
        void Build()
        {
            m_Frame.SetRoleNote("statistics");
            m_Frame.SetTabs(s_Tabs, m_Area, (area, tab) =>
            {
                m_Area = area;
                m_Page = tab;
                m_Scroll = null;
                m_Shown = null;
                Fill(true);
            });
        }

        void Refresh()
        {
            if (m_Open) Fill(false);
        }

        /// <summary>Draws the open tab again when its figures changed (or always, with <paramref name="force"/>), keeping the reader's place.</summary>
        void Fill(bool force)
        {
            if (m_Page == null || !m_Open) return;
            string now = Signature(m_Area);
            if (m_Area != Area.Compare && m_Area != Area.Growth) now += "/" + ChronicleSession.Current.Revision;
            if (!force && now == m_Shown) return;
            m_Shown = now;

            Vector2 offset = m_Scroll?.scrollOffset ?? Vector2.zero;
            m_Page.Clear();
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("os-grow");
            m_Page.Add(scroll);
            m_Scroll = scroll;
            scroll.schedule.Execute(() => scroll.scrollOffset = offset);
            VisualElement body = scroll.contentContainer;

            switch (m_Area)
            {
                case Area.Population: FillPopulation(body); break;
                case Area.Budget: FillBudget(body); break;
                case Area.Economy: FillEconomy(body); break;
                case Area.Traffic: FillTraffic(body); break;
                case Area.Services: FillServices(body); break;
                case Area.Compare: FillCompare(body); break;
                case Area.Growth: FillGrowth(body); break;
                default: FillUtilities(body); break;
            }
        }

        /// <summary>A short summary of what the tab shows, to skip redrawing when nothing changed.</summary>
        string Signature(Area area)
        {
            switch (area)
            {
                case Area.Population:
                    return m_People.TryRead(out PopulationStats stats, out _, out DynamicBuffer<PopulationMonth> history)
                        ? stats.Day + "/" + stats.Residents + "/" + history.Length
                        : "-";
                case Area.Budget:
                {
                    MunicipalBudget b = EconomySession.Current?.Budget;
                    return b == null ? "-" : b.History.Count + "/" + b.BalanceCents;
                }

                case Area.Economy:
                {
                    EconomyWorld w = EconomySession.Current;
                    return w == null ? "-" : w.History.Count + "/" + w.Labour.Sum(l => l.Employed + l.InCommuters + l.Seekers);
                }

                case Area.Traffic:
                {
                    TrafficSim sim = TrafficSystem.Of(World.DefaultGameObjectInjectionWorld);
                    return sim == null ? "-" : sim.Stats.TripsAdded + "/" + sim.Stats.Arrived + "/" + sim.ActiveCount + "/" + NetworkHistorySession.Current.Traffic.Count;
                }

                case Area.Services:
                    return ServicesSignature();

                case Area.Compare:
                    return CompareSignature();

                case Area.Growth:
                    return "growth";   // the timelapse draws itself (GrowthMap)

                default:
                    return UtilityStatus.Revision + "/" + NetworkHistorySession.Current.Utilities.Count;
            }
        }

        /// <summary>The timelapse of the city (#712): the map of its growth, month by month.</summary>
        static void FillGrowth(VisualElement body)
        {
            Heading(body, IconKind.Building, "The city's growth, month by month");
            body.Add(new GrowthMap().Root);
        }

        // ---------- Pieces ----------

        static VisualElement Heading(VisualElement body, IconKind icon, [Localised] string title)
        {
            var row = Ui.Box("os-row", "os-econ-section");
            row.Add(new Icon(icon).Classes("os-lead"));
            row.Add(Ui.Text(title));
            body.Add(row);
            return row;
        }

        static void Note(VisualElement body, [Localised] string english) => body.Add(Ui.Text(english, "os-note"));

        static VisualElement Stats(VisualElement body)
        {
            var row = Ui.Box("os-row", "os-wrap-items");
            body.Add(row);
            return row;
        }

        static void StatTile(VisualElement row, IconKind icon, string value, [Localised] string tooltip)
        {
            var stat = Ui.Box("os-stat", "os-econ-stat");
            stat.Add(new Icon(icon));
            stat.Add(Ui.Raw(value, "os-stat-value"));
            Ui.LocaliseTooltip(stat, tooltip);
            row.Add(stat);
        }

        static Chart AddChart(VisualElement body, ChartKind kind, IReadOnlyList<string> labels, IReadOnlyList<string> titles,
            Func<double, string> format, Func<double, string> axisFormat, params ChartSeries[] series)
        {
            var chart = new Chart();
            if (format != null) chart.Format = format;
            chart.AxisFormat = axisFormat;
            chart.SetData(kind, labels, titles, series);
            body.Add(chart);
            return chart;
        }

        /// <summary>The most events a column's tooltip names; the rest are counted.</summary>
        const int MaxMarkLines = 6;

        /// <summary>Marks the chronicle's events on a chart whose columns are the months <paramref name="months"/>.</summary>
        internal static void MarkEvents(Chart chart, IReadOnlyList<int> months)
        {
            List<ChronicleEvent>[] columns = CityChronicle.ByColumn(ChronicleSession.Current.Events, months);
            var notes = new string[columns.Length];
            for (int i = 0; i < columns.Length; i++)
            {
                List<ChronicleEvent> events = columns[i];
                if (events == null) continue;
                var lines = new List<string>();
                for (int k = 0; k < events.Count && k < MaxMarkLines; k++) lines.Add(events[k].Describe());
                // TRANSLATORS: A text in the statistics window. {0} is the count
                if (events.Count > MaxMarkLines) lines.Add(Translations.N(events.Count - MaxMarkLines, "and {0} more event", "and {0} more events"));
                notes[i] = string.Join("\n", lines);
            }

            chart.SetMarks(notes);
        }

        /// <summary>A month on a chart's axis, short: "3/27".</summary>
        internal static string MonthLabel(int monthNumber)
        {
            int month = (int)(((monthNumber % 12) + 12) % 12) + 1;
            int year = 1970 + (int)Math.Floor(monthNumber / 12.0);
            // TRANSLATORS: a month under a chart: {0} the month's number (1 to 12), {1} the year's last two digits.
            return Translations.T("{0}/{1}", month, (year % 100).ToString("00"));
        }

        /// <summary>A month in a tooltip: "March 2027".</summary>
        internal static string MonthTitle(int monthNumber)
        {
            int month = (int)(((monthNumber % 12) + 12) % 12) + 1;
            int year = 1970 + (int)Math.Floor(monthNumber / 12.0);
            // TRANSLATORS: a month and its year in a chart's tooltip: {0} month name, {1} year.
            return Translations.T("{0} {1}", GameDates.MonthName(month), year);
        }

        static string Money(double cents) => DisplayUnits.Money(cents / 100.0);

        /// <summary>Large numbers kept short for an axis: 12 k, 3.5 M, 1.2 bn.</summary>
        static string Short(double value)
        {
            double a = Math.Abs(value);
            // TRANSLATORS: short forms of numbers on a chart's axis: thousands, millions, billions.
            if (a >= 1e9) return Translations.T("{0} bn", DisplayUnits.Number(value / 1e9, "0.#"));
            // TRANSLATORS: A text in the statistics window. {0} is a number
            if (a >= 1e6) return Translations.T("{0} M", DisplayUnits.Number(value / 1e6, "0.#"));
            // TRANSLATORS: A text in the statistics window. {0} is a number
            if (a >= 1e4) return Translations.T("{0} k", DisplayUnits.Number(value / 1e3, "0.#"));
            return DisplayUnits.Number(value, "#,0.##");
        }

        static string ShortMoney(double cents) => DisplayUnits.ShortMoney(cents / 100.0, Short); // the ruleset's currency (#772)

        static string Percent(double value) => DisplayUnits.Permille((int)Math.Round(value * 10));

        // ---------- Population ----------

        void FillPopulation(VisualElement body)
        {
            if (!m_People.TryRead(out PopulationStats stats, out AgePyramidBand[] pyramid, out DynamicBuffer<PopulationMonth> history))
            {
                Note(body, "Statistics start with the first day of a game.");
                return;
            }

            VisualElement top = Stats(body);
            // TRANSLATORS: A text in the statistics window, beside the residents icon. Short text: keep the translation short too
            StatTile(top, IconKind.Residents, DisplayUnits.Count(stats.Residents), "Residents");
            // TRANSLATORS: A text in the statistics window, beside the home icon. Short text: keep the translation short too
            StatTile(top, IconKind.Home, DisplayUnits.Count(stats.Households), "Households");
            // TRANSLATORS: A text in the statistics window, beside the job seeking icon. Short text: keep the translation short too
            StatTile(top, IconKind.JobSeeking, DisplayUnits.Permille(stats.UnemploymentPermille), "Unemployment");
            if (history.Length == 0) Note(body, "No month has ended yet: the charts fill in as months go by.");
            if (ChronicleSession.Current.LastReview != null)
            {
                body.Add(Ui.Button("Show the last year in review", YearInReviewPanel.ShowLast, "os-quiet"));
            }

            // Every month kept, then now.
            int n = history.Length + 1;
            var labels = new string[n];
            var titles = new string[n];
            var at = new int[n];
            double[] residents = new double[n], households = new double[n], workers = new double[n], seekers = new double[n];
            for (int i = 0; i < history.Length; i++)
            {
                PopulationMonth m = history[i];
                at[i] = m.Month;
                labels[i] = MonthLabel(m.Month);
                titles[i] = MonthTitle(m.Month);
                residents[i] = m.Residents;
                households[i] = m.Households;
                workers[i] = m.Workers;
                seekers[i] = m.JobSeekers;
            }

            at[n - 1] = (int)GameCalendar.MonthNumber(stats.Day * GameCalendar.MsPerDay);
            // TRANSLATORS: A text in the statistics window. Short text: keep the translation short too
            labels[n - 1] = Translations.T("Now");
            // TRANSLATORS: A text in the statistics window. Short text: keep the translation short too
            titles[n - 1] = Translations.T("Now");
            residents[n - 1] = stats.Residents;
            households[n - 1] = stats.Households;
            workers[n - 1] = stats.Workers;
            seekers[n - 1] = stats.JobSeekers;

            Heading(body, IconKind.Residents, "Residents and households");
            MarkEvents(AddChart(body, ChartKind.Line, labels, titles, v => DisplayUnits.Count((long)v), Short,
                // TRANSLATORS: "Residents": A text in the statistics window. Short text: keep the translation short too | "Households": A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Residents", residents), new ChartSeries("Households", households)), at);

            Heading(body, IconKind.Work, "Workers and job seekers");
            MarkEvents(AddChart(body, ChartKind.Line, labels, titles, v => DisplayUnits.Count((long)v), Short,
                // TRANSLATORS: "Workers": A text in the statistics window. Short text: keep the translation short too | "Job seekers": A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Workers", workers), new ChartSeries("Job seekers", seekers)), at);

            // Births, deaths and migration: closed months only, the last two years.
            int from = Math.Max(0, history.Length - BarMonths);
            int months = history.Length - from;
            if (months > 0)
            {
                double[] births = new double[months], deaths = new double[months], arrivals = new double[months], departures = new double[months];
                for (int i = 0; i < months; i++)
                {
                    PopulationMonth m = history[from + i];
                    births[i] = m.Births;
                    deaths[i] = m.Deaths;
                    arrivals[i] = m.Arrivals;
                    departures[i] = m.Departures;
                }

                Heading(body, IconKind.Arrivals, "Births, deaths and moves, by month");
                MarkEvents(AddChart(body, ChartKind.Bar, labels.Skip(from).Take(months).ToArray(), titles.Skip(from).Take(months).ToArray(),
                    v => DisplayUnits.Count((long)v), Short,
                    // TRANSLATORS: "Births": A text in the statistics window. Short text: keep the translation short too | "Deaths": A text in the statistics window. Short text: keep the translation short too
                    new ChartSeries("Births", births), new ChartSeries("Deaths", deaths),
                    // TRANSLATORS: "Moved in": A text in the statistics window. Short text: keep the translation short too | "Moved away": A text in the statistics window. Short text: keep the translation short too
                    new ChartSeries("Moved in", arrivals), new ChartSeries("Moved away", departures)), at.Skip(from).Take(months).ToArray());
            }

            // The age pyramid as columns: men and women by five-year band.
            int bands = pyramid.Length;
            if (bands > 0)
            {
                var bandLabels = new string[bands];
                var bandTitles = new string[bands];
                double[] men = new double[bands], women = new double[bands];
                for (int i = 0; i < bands; i++)
                {
                    int age = i * AgePyramidBand.Years;
                    bandLabels[i] = DisplayUnits.Count(age);
                    bandTitles[i] = i == bands - 1
                        // TRANSLATORS: A heading in the statistics window. {0} is the age
                        ? Translations.T("Aged {0} and over", age)
                        // TRANSLATORS: A heading in the statistics window. {0} is the age; {1} is the years
                        : Translations.T("Aged {0} to {1}", age, age + AgePyramidBand.Years - 1);
                    men[i] = pyramid[i].Male;
                    women[i] = pyramid[i].Female;
                }

                Heading(body, IconKind.Calendar, "Residents by age");
                AddChart(body, ChartKind.Bar, bandLabels, bandTitles, v => DisplayUnits.Count((long)v), Short,
                    // TRANSLATORS: "Men": A heading in the statistics window. Short text: keep the translation short too | "Women": A heading in the statistics window. Short text: keep the translation short too
                    new ChartSeries("Men", men), new ChartSeries("Women", women));
            }
        }

        // ---------- Budget ----------

        void FillBudget(VisualElement body)
        {
            MunicipalBudget b = EconomySession.Current?.Budget;
            if (b == null)
            {
                Note(body, "The economy starts with the first tick of a game.");
                return;
            }

            VisualElement top = Stats(body);
            // TRANSLATORS: A text in the statistics window, beside the money icon. Short text: keep the translation short too
            StatTile(top, IconKind.Money, b.UnlimitedMoney ? "∞" : Money(b.BalanceCents), "Balance");
            // TRANSLATORS: A text in the statistics window, beside the loan icon. Short text: keep the translation short too
            StatTile(top, IconKind.Loan, Money(b.DebtCents), "Debt");

            IReadOnlyList<BudgetMonth> history = b.History;
            if (history.Count == 0)
            {
                Note(body, "No month has ended yet: the charts fill in as months go by.");
                return;
            }

            int n = history.Count;
            var labels = new string[n];
            var titles = new string[n];
            double[] income = new double[n], spending = new double[n], net = new double[n], balance = new double[n];
            var at = new int[n];
            for (int i = 0; i < n; i++)
            {
                BudgetMonth m = history[i];
                int month = (m.Year - 1970) * 12 + m.Month - 1;
                at[i] = month;
                labels[i] = MonthLabel(month);
                titles[i] = MonthTitle(month);
                income[i] = m.TotalIncome;
                spending[i] = m.TotalExpenses;
                net[i] = m.Net;
                balance[i] = m.ClosingBalance;
            }

            Heading(body, IconKind.Income, "Income and spending, by month");
            MarkEvents(AddChart(body, ChartKind.Line, labels, titles, Money, ShortMoney,
                // TRANSLATORS: "Income": A text in the statistics window. Short text: keep the translation short too | "Spending": A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Income", income), new ChartSeries("Spending", spending)), at);

            Heading(body, IconKind.Finance, "Surplus or deficit, by month");
            MarkEvents(AddChart(body, ChartKind.Bar, labels, titles, Money, ShortMoney, new ChartSeries("Surplus or deficit", net)), at);

            if (!b.UnlimitedMoney)
            {
                Heading(body, IconKind.Money, "Balance at the end of each month");
                // TRANSLATORS: A text in the statistics window. Short text: keep the translation short too
                MarkEvents(AddChart(body, ChartKind.Line, labels, titles, Money, ShortMoney, new ChartSeries("Balance", balance)), at);
            }
        }

        // ---------- Economy ----------

        void FillEconomy(VisualElement body)
        {
            EconomyWorld world = EconomySession.Current;
            if (world == null)
            {
                Note(body, "The economy starts with the first tick of a game.");
                return;
            }

            VisualElement top = Stats(body);
            // TRANSLATORS: A text in the statistics window, beside the building icon. Short text: keep the translation short too
            StatTile(top, IconKind.Building, DisplayUnits.Count(world.ActiveFirms.Count()), "Firms");
            // TRANSLATORS: A text in the statistics window, beside the jobs icon. Short text: keep the translation short too
            StatTile(top, IconKind.Jobs, DisplayUnits.Count(world.Labour.Sum(l => l.Employed + l.InCommuters)), "Jobs filled");
            StatTile(top, IconKind.Residents, DisplayUnits.Count(world.Labour.Sum(l => l.Seekers)), "People looking for work");
            FillEconomyLenses(body, world); // residents working in other towns (#682) and firms in need (#753)

            IReadOnlyList<EconomyMonth> history = world.History;
            if (history.Count == 0)
            {
                Note(body, "No month has ended yet: the charts fill in as months go by.");
                return;
            }

            int n = history.Count;
            var labels = new string[n];
            var titles = new string[n];
            double[] firms = new double[n], employed = new double[n], commuters = new double[n], vacancies = new double[n], seekers = new double[n], imports = new double[n];
            var at = new int[n];
            for (int i = 0; i < n; i++)
            {
                EconomyMonth m = history[i];
                at[i] = m.Month;
                labels[i] = MonthLabel(m.Month);
                titles[i] = MonthTitle(m.Month);
                firms[i] = m.Firms;
                employed[i] = m.Employed;
                commuters[i] = m.InCommuters;
                vacancies[i] = m.Vacancies;
                seekers[i] = m.Seekers;
                imports[i] = m.ImportValueCents;
            }

            // TRANSLATORS: A heading in the statistics window, beside the building icon. Short text: keep the translation short too
            Heading(body, IconKind.Building, "Firms");
            // TRANSLATORS: A text in the statistics window. Short text: keep the translation short too
            MarkEvents(AddChart(body, ChartKind.Line, labels, titles, v => DisplayUnits.Count((long)v), Short, new ChartSeries("Firms", firms)), at);

            Heading(body, IconKind.Jobs, "Jobs, by month");
            MarkEvents(AddChart(body, ChartKind.Line, labels, titles, v => DisplayUnits.Count((long)v), Short,
                // TRANSLATORS: "Residents working": A text in the statistics window. Short text: keep the translation short too | "Commuting in": A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Residents working", employed), new ChartSeries("Commuting in", commuters),
                // TRANSLATORS: A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Jobs open", vacancies), new ChartSeries("Looking for work", seekers)), at);

            Heading(body, IconKind.Freight, "Imports, by month");
            // TRANSLATORS: A text in the statistics window. Short text: keep the translation short too
            MarkEvents(AddChart(body, ChartKind.Bar, labels, titles, Money, ShortMoney, new ChartSeries("Imports", imports)), at);
        }

        // ---------- Traffic ----------

        static readonly string[] s_TripOutcomes =
        {
            Translations.Mark("trips", "Arrived"), Translations.Mark("trips", "No route"), Translations.Mark("trips", "Gridlock"),
            Translations.Mark("trips", "Stuck"), Translations.Mark("trips", "Flooded"), Translations.Mark("trips", "Road works"),
        };

        void FillTraffic(VisualElement body)
        {
            TrafficSim sim = TrafficSystem.Of(World.DefaultGameObjectInjectionWorld);
            if (sim == null)
            {
                Note(body, "No traffic yet.");
                return;
            }

            TrafficStats st = sim.Stats;
            VisualElement top = Stats(body);
            // TRANSLATORS: A text in the statistics window, beside the traffic icon. Short text: keep the translation short too
            StatTile(top, IconKind.Traffic, DisplayUnits.Count(sim.ActiveCount), "Moving now");
            StatTile(top, IconKind.Calendar, DisplayUnits.Count(sim.PendingCount), "Waiting to leave");
            // TRANSLATORS: "Average trip": A text in the statistics window, beside the clock icon. Short text: keep the translation short too | "{0} min": A text in the statistics window, beside the clock icon. {0} is a number
            StatTile(top, IconKind.Clock, st.Arrived > 0 ? Translations.T("{0} min", DisplayUnits.Number(st.TripSeconds / st.Arrived / 60.0, "0.#")) : "-", "Average trip");
            // TRANSLATORS: A text in the statistics window, beside the money icon. Short text: keep the translation short too
            if (st.TollsPaid > 0) StatTile(top, IconKind.Money, Money(st.TollCents), "Tolls collected");

            FillTrafficHistory(body);

            Heading(body, IconKind.Traffic, "How trips ended, since the game began");
            string[] names = s_TripOutcomes.Select(s => Translations.TC("trips", s)).ToArray();
            AddChart(body, ChartKind.Bar, names, null, v => DisplayUnits.Count((long)v), Short,
                // TRANSLATORS: A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Trips", new double[] { st.Arrived, st.NoRoute, st.GridlockRemovals, st.StuckRemovals, st.FloodRemovals, st.EditRemovals }));
        }

        /// <summary>The months kept (<see cref="NetworkHistory.Traffic"/>): trips by mode, trips given up and gridlocks, the average trip.</summary>
        static void FillTrafficHistory(VisualElement body)
        {
            IReadOnlyList<TrafficMonth> history = NetworkHistorySession.Current.Traffic;
            if (history.Count == 0)
            {
                Note(body, "No month has ended yet: the charts fill in as months go by.");
                return;
            }

            int n = history.Count;
            var labels = new string[n];
            var titles = new string[n];
            double[] driven = new double[n], bikes = new double[n], riders = new double[n], givenUp = new double[n], gridlocks = new double[n], minutes = new double[n],
                speed = new double[n], walks = new double[n];
            var at = new int[n];
            for (int i = 0; i < n; i++)
            {
                TrafficMonth m = history[i];
                at[i] = m.Month;
                labels[i] = MonthLabel(m.Month);
                titles[i] = MonthTitle(m.Month);
                driven[i] = m.Driven;
                walks[i] = m.Walks < 0 ? double.NaN : m.Walks; // a gap for months from before trips on foot were kept
                bikes[i] = m.Bikes;
                riders[i] = m.Riders;
                givenUp[i] = m.GivenUp;
                gridlocks[i] = m.Gridlocks;
                minutes[i] = m.AverageTripSeconds / 60.0;
                speed[i] = double.IsNaN(m.AverageSpeedShare) ? double.NaN : m.AverageSpeedShare * 100.0;
            }

            Heading(body, IconKind.Traffic, "Trips by mode, by month");
            MarkEvents(AddChart(body, ChartKind.Line, labels, titles, v => DisplayUnits.Count((long)v), Short,
                // TRANSLATORS: "By bike": A text in the statistics window. Short text: keep the translation short too | "On foot": A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("By road vehicle", driven), new ChartSeries("By bike", bikes), new ChartSeries("On foot", walks),
                new ChartSeries("By public transport", riders)), at);

            Heading(body, IconKind.Clock, "Average trip, by month");
            // TRANSLATORS: A text in the statistics window. {0} is a number
            MarkEvents(AddChart(body, ChartKind.Line, labels, titles, v => Translations.T("{0} min", DisplayUnits.Number(v, "0.#")), v => DisplayUnits.Number(v, "0.#"),
                // TRANSLATORS: A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Average trip", minutes)), at);

            // #590: how fast road vehicles go against their lanes' limits; months from before it was kept are gaps.
            if (speed.Any(v => !double.IsNaN(v)))
            {
                Heading(body, IconKind.Traffic, "Speed against the limit, by month");
                MarkEvents(AddChart(body, ChartKind.Line, labels, titles, Percent, Percent, new ChartSeries("Average speed against the limit", speed)), at);
            }

            Heading(body, IconKind.Warning, "Trips given up and gridlocks, by month");
            MarkEvents(AddChart(body, ChartKind.Bar, labels, titles, v => DisplayUnits.Count((long)v), Short,
                // TRANSLATORS: A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Trips given up", givenUp), new ChartSeries("Gridlocks", gridlocks)), at);
        }

        // ---------- Utilities ----------

        static readonly string[] s_Utilities =
        {
            Translations.Mark("utility", "Power"), Translations.Mark("utility", "Water"), Translations.Mark("utility", "Sewers"),
            Translations.Mark("utility", "Treated"), Translations.Mark("utility", "Gas"), Translations.Mark("utility", "Heat"),
            Translations.Mark("utility", "Fibre"),
        };

        static double Share(long served, long demand) => demand <= 0 ? double.NaN : Math.Min(100.0, served * 100.0 / demand);

        void FillUtilities(VisualElement body)
        {
            if (UtilityStatus.SolvedAtMs == 0)
            {
                Note(body, "The networks have not been checked yet.");
                return;
            }

            double[] shares =
            {
                Share(UtilityStatus.Power.Served, UtilityStatus.Power.Demand),
                Share(UtilityStatus.Water.Served, UtilityStatus.Water.Demand),
                Share(UtilityStatus.Sewage.Served, UtilityStatus.Sewage.Demand),
                Share(UtilityStatus.SewageTreated, UtilityStatus.SewageTreated + UtilityStatus.SewageOverflow),
                Share(UtilityStatus.Gas.Served, UtilityStatus.Gas.Demand),
                Share(UtilityStatus.Heat.Served, UtilityStatus.Heat.Demand),
                Share(UtilityStatus.Fibre.Served, UtilityStatus.Fibre.Demand),
            };
            string[] names = s_Utilities.Select(s => Translations.TC("utility", s)).ToArray();

            Heading(body, IconKind.Utilities, "Share of demand met");
            if (shares.All(double.IsNaN))
            {
                Note(body, "Nothing asks for a utility yet.");
                return;
            }

            // TRANSLATORS: A text in the statistics window. Short text: keep the translation short too
            AddChart(body, ChartKind.Bar, names, null, Percent, Percent, new ChartSeries("Demand met", shares));

            VisualElement problems = Stats(body);
            StatTile(problems, IconKind.Utilities, DisplayUnits.Count(UtilityStatus.Power.NotConnected + UtilityStatus.Water.NotConnected), "Buildings not connected to power or water");
            StatTile(problems, IconKind.Warning, DisplayUnits.Count(UtilityStatus.Power.Problems + UtilityStatus.Water.Problems + UtilityStatus.Sewage.Problems), "Buildings with a supply problem");
            StatTile(problems, IconKind.Water, DisplayUnits.Count(UtilityStatus.FloodedBuildings), "Buildings flooded by rain");

            FillUtilityHistory(body);
            FillDemandOutlook(body); // power and water against capacity, the years ahead (#746)
        }

        /// <summary>The months kept (<see cref="NetworkHistory.Utilities"/>): each utility's share of demand met, and the outages.</summary>
        static void FillUtilityHistory(VisualElement body)
        {
            IReadOnlyList<UtilityMonth> history = NetworkHistorySession.Current.Utilities;
            if (history.Count == 0)
            {
                Note(body, "No month has ended yet: the charts fill in as months go by.");
                return;
            }

            int n = history.Count;
            var labels = new string[n];
            var titles = new string[n];
            var met = new double[UtilitySample.Kinds][];
            for (int k = 0; k < UtilitySample.Kinds; k++) met[k] = new double[n];
            double[] tripped = new double[n], shed = new double[n], dry = new double[n], problems = new double[n];
            var at = new int[n];
            for (int i = 0; i < n; i++)
            {
                UtilityMonth m = history[i];
                at[i] = m.Month;
                labels[i] = MonthLabel(m.Month);
                titles[i] = MonthTitle(m.Month);
                for (int k = 0; k < UtilitySample.Kinds; k++) met[k][i] = m.Met(k) * 100.0;
                tripped[i] = m.Tripped;
                shed[i] = m.Shed;
                dry[i] = m.Dry;
                problems[i] = m.Problems;
            }

            // Only the utilities something asked for at some point.
            var series = new List<ChartSeries>();
            foreach (ChartSeries each in new[]
            {
                // TRANSLATORS: "Power": A text in the statistics window. Short text: keep the translation short too | "Water": A text in the statistics window. Short text: keep the translation short too | "Sewers": A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Power", met[0]), new ChartSeries("Water", met[1]), new ChartSeries("Sewers", met[2]),
                // TRANSLATORS: "Gas": A text in the statistics window. Short text: keep the translation short too | "Heat": A text in the statistics window. Short text: keep the translation short too | "Fibre": A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Gas", met[3]), new ChartSeries("Heat", met[4]), new ChartSeries("Fibre", met[5]),
            })
            {
                if (!each.Values.All(double.IsNaN)) series.Add(each);
            }

            if (series.Count > 0)
            {
                Heading(body, IconKind.Utilities, "Share of demand met, by month");
                MarkEvents(AddChart(body, ChartKind.Line, labels, titles, Percent, Percent, series.ToArray()), at);
            }

            Heading(body, IconKind.Warning, "Outages at their worst, by month");
            MarkEvents(AddChart(body, ChartKind.Bar, labels, titles, v => DisplayUnits.Count((long)v), Short,
                // TRANSLATORS: "Lines tripped": A text in the statistics window. Short text: keep the translation short too | "Loads shed": A text in the statistics window. Short text: keep the translation short too
                new ChartSeries("Lines tripped", tripped), new ChartSeries("Loads shed", shed),
                new ChartSeries("Buildings without water", dry), new ChartSeries("Buildings with a supply problem", problems)), at);
        }
    }
}
