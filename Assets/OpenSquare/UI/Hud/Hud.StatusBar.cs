using System;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Explain;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation;
using OpenSquare.UI.Economy;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The status bar's second and third clusters (issues #471, #472): the
    /// vital figures (money with its trend, people with theirs, approval, the
    /// four demands) and the four speed buttons with who set the pace. Every
    /// figure is a door to its panel. Part of <see cref="Hud"/>.
    /// </summary>
    public sealed partial class Hud
    {
        // ---------- Speed ----------

        VisualElement m_SpeedGroup;
        Button m_PauseButton;
        Button[] m_SpeedButtons;
        Label[] m_SpeedFigures;
        VisualElement m_PaceBy;
        Label m_PaceByName;
        (bool paused, int multiplier, double? behind, bool may, int requester, string language)? m_SpeedKey;

        // ---------- Vitals ----------

        VisualElement m_MoneyTrend;
        VisualElement m_PeopleTrendBox;
        VisualElement m_ApprovalBox;
        VisualElement m_ApprovalWhy;
        VisualElement m_DemandWhy;
        Label m_ApprovalValue;
        VisualElement m_DemandBox;
        readonly VisualElement[] m_DemandFill = new VisualElement[4];
        readonly VisualElement[] m_DemandItem = new VisualElement[4];
        readonly int[] m_DemandShown = { -1, -1, -1, -1 };
        readonly FigureTrend m_PeopleTrend = new FigureTrend();
        float m_NextVitals;
        string m_TrendKey;
        int m_ApprovalShown = int.MinValue;

        // ---------- Panels the bar opens ----------

        TreasuryPanel m_Treasury;
        WeatherForecastPanel m_Forecast;

        /// <summary>The calendar, opened by the date (#761), and what the date's tooltip was last written for.</summary>
        CalendarPanel m_Calendar;
        VisualElement m_DateDoor;
        (long day, long log, object language) m_DateTooltipShown;

        /// <summary>The first cluster: the menu, the city's name, the player's role and any cheats.</summary>
        VisualElement BuildCityCluster()
        {
            var menu = Ui.Box("os-topbar-section", "os-cluster");
            // TRANSLATORS: A button label in the hud, beside the menu icon. Short text: keep the translation short too
            // Every piece of the bar has a name, status.*, for scripted runs and tests (issue #908).
            Button menuButton = Ui.IconButton(IconKind.Menu, "Menu (Esc)", () => SetPauseMenu(true));
            menuButton.name = "status.menu";
            menu.Add(menuButton);
            m_CityName = Ui.Raw(GameSetup.Current.CityNameOr(MapSession.Name) ?? Translations.T("City"), "os-city-name");
            m_CityName.name = "status.city";
            m_LanguageTexts.Keep(() => m_CityName.tooltip = Translations.T("The city's name: click to rename it"));
            m_CityName.RegisterCallback<ClickEvent>(_ => CityRenameDialog.Open(m_CityName.text));
            menu.Add(m_CityName);
            m_PlayerRole = Ui.Raw(string.Empty, "os-player-role");
            m_PlayerRole.name = "status.role";
            m_LanguageTexts.Keep(() => m_PlayerRole.tooltip = Translations.T("Your role: click for the team"));
            // The role opens the team panel (TeamHud), like its toolbar button.
            m_PlayerRole.RegisterCallback<ClickEvent>(_ => ToggleTool(TeamHud.ToolId));
            menu.Add(m_PlayerRole);
            // TRANSLATORS: A label in the hud (element os-cheats-badge). Short text: keep the translation short too
            m_CheatsBadge = Ui.Text("Cheats", "os-cheats-badge");
            m_CheatsBadge.name = "status.cheats";
            m_CheatsShown = Cheats.None;
            menu.Add(m_CheatsBadge);
            RefreshPlayerRole();
            return menu;
        }

        /// <summary>The second cluster: money, people, approval and the demand for homes, shops, offices and industry. Each opens its panel.</summary>
        VisualElement BuildVitalsCluster()
        {
            var vitals = Ui.Box("os-topbar-section", "os-cluster");

            // Money: opens the treasury (#415); under it the average change a day.
            var money = new Button(() => { if (!EconomyPanels.ShowTreasury()) m_Treasury?.Toggle(); }); // Finances' Treasury tab (#415, #490)
            money.name = "status.money";
            money.AddToClassList("os-stat");
            money.AddToClassList("os-stat-button");
            m_Money = Ui.Raw("-", "os-stat-value");
            money.Add(new Icon(IconKind.Money));
            money.Add(m_Money);
            m_MoneyTrend = BuildTrend();
            money.Add(m_MoneyTrend);
            m_MoneyTooltip = money;
            vitals.Add(money);

            // People: statistics; a right-click, the residents' panel (H).
            var population = new Button(() => ToggleTool("statistics"));
            population.name = "status.people";
            population.AddToClassList("os-stat");
            population.AddToClassList("os-stat-button");
            population.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 1) m_People?.Toggle();
            });
            m_Population = Ui.Raw("0", "os-stat-value");
            population.Add(new Icon(IconKind.Residents));
            population.Add(m_Population);
            m_PeopleTrendBox = BuildTrend();
            population.Add(m_PeopleTrendBox);
            Ui.LocaliseTooltip(population, "Residents: click for the statistics, right-click or press H for who lives here");
            vitals.Add(population);

            // Approval: politics.
            var approval = new Button(() => ToggleTool("politics.panel"));
            approval.name = "status.approval";
            approval.AddToClassList("os-stat");
            approval.AddToClassList("os-stat-button");
            approval.Add(new Icon(IconKind.Opinion));
            m_ApprovalValue = Ui.Raw("-", "os-stat-value");
            approval.Add(m_ApprovalValue);
            m_ApprovalBox = approval;
            m_ApprovalShown = int.MinValue;
            approval.SetShown(false);
            vitals.Add(approval);
            // Its why glyph (#664): what pulls approval up and down. Beside the figure, not in it, so the figure stays a door.
            m_ApprovalWhy = WhyCard.Glyph(LocalApprovalWhy, HudSlot.Status);
            m_ApprovalWhy.name = "status.approval.why";
            m_ApprovalWhy.SetShown(false);
            vitals.Add(m_ApprovalWhy);

            // Demand: four little bars; a click shows the zoning lens.
            var demand = new Button(ToggleDemandLens) { name = "status.demand" };
            demand.AddToClassList("os-stat-button");
            demand.AddToClassList("os-demand");
            IconKind[] icons = { IconKind.Home, IconKind.Shop, IconKind.Jobs, IconKind.Factory };
            string[] kinds = { "homes", "shops", "offices", "industry" };
            for (int i = 0; i < 4; i++)
            {
                var item = Ui.Box("os-demand-item", "os-demand-" + kinds[i]);
                item.pickingMode = PickingMode.Ignore;
                item.Add(new Icon(icons[i]));
                var bar = Ui.Box("os-demand-bar");
                m_DemandFill[i] = Ui.Box("os-demand-fill");
                bar.Add(m_DemandFill[i]);
                item.Add(bar);
                m_DemandItem[i] = item;
                demand.Add(item);
                m_DemandShown[i] = -1;
            }

            m_DemandBox = demand;
            demand.SetShown(false);
            vitals.Add(demand);
            // Its why glyph (#664): the use in most demand, in its parts.
            m_DemandWhy = WhyCard.Glyph(MainDemandWhy, HudSlot.Status);
            m_DemandWhy.name = "status.demand.why";
            m_DemandWhy.SetShown(false);
            vitals.Add(m_DemandWhy);
            m_TrendKey = null;
            return vitals;
        }

        /// <summary>A chevron up or down and a short figure, hidden until it has something to say.</summary>
        static VisualElement BuildTrend()
        {
            var trend = Ui.Box("os-trend", "os-hidden");
            trend.pickingMode = PickingMode.Position;
            trend.Add(new Icon(IconKind.MoveUp));
            trend.Add(Ui.Raw(string.Empty, "os-trend-label"));
            return trend;
        }

        static void SetTrend(VisualElement trend, long change, string text, string tooltip)
        {
            bool shown = change != 0 && text != null;
            trend.SetShown(shown);
            if (!shown) return;
            trend.Q<Icon>().Kind = change > 0 ? IconKind.MoveUp : IconKind.MoveDown;
            trend.Q<Label>().text = text;
            trend.EnableInClassList("os-trend-up", change > 0);
            trend.EnableInClassList("os-trend-down", change < 0);
            trend.tooltip = tooltip;
        }

        /// <summary>The third cluster: the date and the calendar pace, the four speed buttons, the weather, the music and the alerts.</summary>
        VisualElement BuildClockCluster()
        {
            var clock = Ui.Box("os-topbar-section", "os-cluster", "os-last");

            // The date (a click opens the calendar, #761), and the calendar pace (a click steps it).
            var date = Ui.Box("os-cluster", "os-door");
            date.name = "status.date";
            date.Add(new Icon(IconKind.Calendar).Classes("os-lead"));
            var dateText = Ui.Box("os-col");
            m_Date = Ui.Raw("-", "os-date");
            m_Time = Ui.Raw("-", "os-tiny", "os-dim");
            m_Time.AddToClassList("os-center");
            dateText.Add(m_Date);
            dateText.Add(m_Time);
            date.Add(dateText);
            date.RegisterCallback<ClickEvent>(_ => m_Calendar?.Toggle());
            m_DateDoor = date;
            m_DateTooltipShown = (long.MinValue, 0, null);
            clock.Add(date);
            m_Pace = Ui.Button(string.Empty, CyclePace, "os-pace");
            m_Pace.name = "status.pace";
            m_Pace.Add(new Icon(IconKind.Pace).Classes("os-icon-sm", "os-lead-sm"));
            m_PaceLabel = Ui.Raw(string.Empty);
            m_PaceLabel.pickingMode = PickingMode.Ignore;
            m_Pace.Add(m_PaceLabel);
            m_PaceTooltipShown = null; // what the pace means in play terms, set with the clock (#713)
            clock.Add(m_Pace);

            clock.Add(BuildSpeedButtons());

            // The weather: a pictogram and the temperature; a click opens the forecast (#414).
            m_Weather = Ui.Box("os-cluster", "os-door", "os-weather");
            m_Weather.name = "status.weather";
            m_WeatherIcon = new Icon(IconKind.Sun).Classes("os-lead-sm");
            m_WeatherTemperature = Ui.Raw("-", "os-stat-value");
            m_Weather.Add(m_WeatherIcon);
            m_Weather.Add(m_WeatherTemperature);
            m_Weather.RegisterCallback<ClickEvent>(_ => m_Forecast?.Toggle());
            clock.Add(m_Weather);

            VisualElement music = MusicWidget.Build();
            if (music != null && string.IsNullOrEmpty(music.name)) music.name = "status.music";
            clock.Add(music);

            // TRANSLATORS: A button label in the hud, beside the bell icon. Short text: keep the translation short too
            m_TimelineButton = Ui.IconButton(IconKind.Bell, "Notifications", () => m_Timeline.SetOpen(!m_Timeline.IsOpen));
            m_TimelineButton.name = "status.notifications";
            m_Unread = Ui.Raw(string.Empty, "os-unread");
            m_Unread.pickingMode = PickingMode.Ignore;
            m_TimelineButton.Add(m_Unread);
            clock.Add(m_TimelineButton);
            return clock;
        }

        /// <summary>Pause, normal, fast and fastest as four buttons, the lit one the pace; the run-until button beside them (#472).</summary>
        VisualElement BuildSpeedButtons()
        {
            m_SpeedGroup = Ui.Box("os-cluster", "os-speed-group");
            m_SpeedGroup.name = "status.speed";
            m_PauseButton = SpeedStep(IconKind.Pause, () =>
            {
                if (AutoPause.MayPause) GameSpeed.TogglePause();
            });
            m_PauseButton.AddToClassList("os-speed-pause");
            m_PauseButton.name = "status.pause";
            m_SpeedGroup.Add(m_PauseButton);
            IconKind[] icons = { IconKind.Speed1, IconKind.Speed2, IconKind.Speed3 };
            m_SpeedButtons = new Button[3];
            m_SpeedFigures = new Label[3];
            for (int i = 0; i < 3; i++)
            {
                int multiplier = GameSpeed.Steps[i];
                Button button = SpeedStep(icons[i], () =>
                {
                    if (AutoPause.MayPause) GameSpeed.Set(false, multiplier);
                });
                // Past 4x the three arrows say no more, so the figure is written on the button.
                m_SpeedFigures[i] = Ui.Raw(string.Empty, "os-speed-figure");
                m_SpeedFigures[i].pickingMode = PickingMode.Ignore;
                button.Add(m_SpeedFigures[i]);
                button.name = "status.speed." + (i + 1); // normal, fast, fastest
                m_SpeedButtons[i] = button;
                m_SpeedGroup.Add(button);
            }

            m_RunUntilButton = Ui.IconButton(IconKind.RunUntil, string.Empty, () => RunUntil.Toggle());
            m_RunUntilButton.name = "status.run-until";
            m_RunUntilButton.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 1) NextRunTarget();
            });
            m_RunUntilShown = null;
            m_SpeedGroup.Add(m_RunUntilButton);

            // In a shared game: who set the pace.
            m_PaceBy = Ui.Box("os-paceby", "os-hidden");
            m_PaceBy.name = "status.pace-by";
            m_PaceBy.Add(new Icon(IconKind.Person).Classes("os-icon-sm", "os-lead-sm"));
            m_PaceByName = Ui.Raw(string.Empty, "os-paceby-name");
            m_PaceBy.Add(m_PaceByName);
            m_SpeedGroup.Add(m_PaceBy);
            m_SpeedKey = null;
            return m_SpeedGroup;
        }

        static Button SpeedStep(IconKind icon, Action clicked)
        {
            var button = new Button(clicked);
            button.AddToClassList("os-icon-button");
            button.AddToClassList("os-speed-step");
            button.Add(new Icon(icon));
            return button;
        }

        /// <summary>The buttons' lit one, the figure past 4x, the tooltips and who set the pace; written again only when something changes.</summary>
        void RefreshSpeedButton()
        {
            RefreshRunUntilButton();
            bool paused = GameSpeed.Paused;
            int multiplier = GameSpeed.Multiplier;
            // The speed reached when the city's ticks cannot keep up (#828).
            double? behind = paused ? null : SpeedMeter.Behind(GameSpeed.Reached.Multiplier, multiplier);
            bool may = AutoPause.MayPause;
            int requester = GameSpeed.Shared ? GameSpeed.SharedRequester : GameSpeed.NoRequester;
            var key = (paused, multiplier, behind, may, requester, Translations.Language);
            if (m_SpeedKey.HasValue && m_SpeedKey.Value.Equals(key)) return;
            m_SpeedKey = key;

            int lit = paused ? -1 : multiplier >= GameSpeed.Steps[2] ? 2 : multiplier >= GameSpeed.Steps[1] ? 1 : 0;
            m_PauseButton.EnableInClassList("os-on", paused);
            m_PauseButton.EnableInClassList("os-paused", paused);
            // TRANSLATORS: A tooltip in the hud. Short text: keep the translation short too
            m_PauseButton.tooltip = (paused ? Translations.T("Paused. Click or press Space to go on.") : Translations.T("Pause (Space)"))
                + (may ? string.Empty : "\n" + GovernanceText.Missing(Permissions.GamePace));
            // TRANSLATORS: "Normal speed": A text in the hud. Short text: keep the translation short too | "Fast": A text in the hud. Short text: keep the translation short too | "Fastest": A text in the hud. Short text: keep the translation short too
            string[] names = { Translations.T("Normal speed"), Translations.T("Fast"), Translations.T("Fastest") };
            for (int i = 0; i < 3; i++)
            {
                m_SpeedButtons[i].EnableInClassList("os-on", i == lit);
                // TRANSLATORS: A text in the hud. {0} is the names; {1} is the steps
                string tooltip = Translations.T("{0}: {1}×. Comma and full stop slow down and speed up.", names[i], GameSpeed.Steps[i]);
                bool figure = i == lit && (behind != null || multiplier > GameSpeed.Steps[2]);
                m_SpeedFigures[i].text = figure ? (behind != null ? "~" + SpeedMeter.Figure(behind.Value) + "×" : SpeedName(multiplier)) : string.Empty;
                m_SpeedFigures[i].SetShown(figure);
                m_SpeedFigures[i].EnableInClassList("os-speed-behind", figure && behind != null);
                // TRANSLATORS: A tooltip in the hud. {0} is the multiplier
                if (i == lit && multiplier != GameSpeed.Steps[i]) tooltip += "\n" + Translations.T("Now {0}×.", multiplier);
                if (i == lit && behind != null)
                {
                    // TRANSLATORS: A tooltip in the hud. {0} is the figure
                    tooltip += "\n" + Translations.T("The city reaches about {0}×: its ticks take longer than this speed allows.", SpeedMeter.Figure(behind.Value));
                }

                m_SpeedButtons[i].tooltip = tooltip + (may ? string.Empty : "\n" + GovernanceText.Missing(Permissions.GamePace));
            }

            m_SpeedGroup.EnableInClassList("os-speed-asked", GameSpeed.Shared);
            // Who set the pace, in a shared game, unless it was the player at this screen and the game is running.
            bool known = GameSpeed.Shared && requester != GameSpeed.NoRequester;
            bool show = known && (paused || requester != GovernanceSession.LocalPlayer);
            m_PaceBy.SetShown(show);
            if (show)
            {
                string who = GovernanceText.Who(requester, GovernanceSession.LocalPlayer);
                m_PaceByName.text = who;
                // TRANSLATORS: "{0} paused the game.": A tooltip in the hud. {0} is the who | "{0} set the speed to {1}×.": A tooltip in the hud. {0} is the who; {1} is the multiplier
                m_PaceBy.tooltip = paused ? Translations.T("{0} paused the game.", who) : Translations.T("{0} set the speed to {1}×.", who, multiplier);
            }
        }

        // TRANSLATORS: A text in the hud. Short text: keep the translation short too
        static string SpeedName(int? speed) => speed == null ? Translations.T("pause") : speed.Value + "×";

        // ---------- The vital figures ----------

        /// <summary>Opens or closes the tool with this id (a manager panel), if the game has it.</summary>
        static void ToggleTool(string id) => HudRegistry.Tools.FirstOrDefault(t => t.Id == id)?.Toggle();

        /// <summary>Shows or hides the zoning lens, which has the demand legend.</summary>
        static void ToggleDemandLens()
        {
            HudOverlay zoning = HudRegistry.Overlays.FirstOrDefault(o => o.Id == "zoning");
            if (zoning != null && zoning.Available) zoning.Show(!zoning.IsShown());
        }

        /// <summary>Money, people, approval and demand, kept up to date twice a second (the money's figure itself is written in <c>Update</c>).</summary>
        void RefreshVitals(in SimClock clock)
        {
            float now = Time.unscaledTime;
            if (now < m_NextVitals) return;
            m_NextVitals = now + 0.5f;
            long day = clock.DayNumber;
            bool neighbour = LocalMunicipality.IsNeighbour;

            // People: the change over the last month, from days sampled while playing.
            if (m_ResidentsShown >= 0) m_PeopleTrend.Note(day, m_ResidentsShown);
            if (m_PeopleTrend.TryGetChange(out long change, out int days))
            {
                SetTrend(m_PeopleTrendBox, change, DisplayUnits.Count(Math.Abs(change)),
                    // TRANSLATORS: A text in the hud. {0} is a value; {1} is the days
                    Translations.T("Residents: {0} over the last {1} days", (change > 0 ? "+" : "−") + DisplayUnits.Count(Math.Abs(change)), days));
            }
            else
            {
                m_PeopleTrendBox.SetShown(false);
            }

            // Money: the average change a day over the last thirty, from the treasury's days.
            long? daily = null;
            if (!neighbour && Core.Economy.EconomySession.Current is EconomyWorld economy && !economy.Budget.UnlimitedMoney)
            {
                daily = economy.Treasury.DailyChange((int)day, economy.HomeBudget.BalanceCents);
            }

            if (daily.HasValue)
            {
                SetTrend(m_MoneyTrend, daily.Value, ShortMoney(Math.Abs(daily.Value)),
                    // TRANSLATORS: A text in the hud. {0} is a value
                    Translations.T("About {0} a day over the last month", (daily.Value > 0 ? "+" : "−") + MunicipalBudget.Money(Math.Abs(daily.Value))));
            }
            else
            {
                m_MoneyTrend.SetShown(false);
            }

            // Approval of the mayor.
            int approval = LocalApprovalBp();
            if (approval != m_ApprovalShown)
            {
                m_ApprovalShown = approval;
                m_ApprovalBox.SetShown(approval >= 0);
                m_ApprovalWhy.SetShown(approval >= 0);
                if (approval >= 0)
                {
                    m_ApprovalValue.text = DisplayUnits.Permille(approval / 10);
                    m_ApprovalValue.EnableInClassList("os-econ-good", approval >= 6_000);
                    m_ApprovalValue.EnableInClassList("os-econ-bad", approval < 4_000);
                    // TRANSLATORS: A tooltip in the hud. {0} is a percentage
                    m_ApprovalBox.tooltip = Translations.T("Residents who approve of the mayor: {0}. Click for politics.", DisplayUnits.Permille(approval / 10));
                }
            }

            RefreshDemand();
        }

        /// <summary>Approval of the mayor in basis points, in the local player's own municipality (#442); -1 when no politics run.</summary>
        static int LocalApprovalBp()
        {
            using IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality);
            PoliticsWorld w = PoliticsSession.Current;
            return w == null ? -1 : w.ApprovalBp;
        }

        /// <summary>Approval's parts in the local player's own municipality (#664), kept for the game day.</summary>
        static WhyParts LocalApprovalWhy()
        {
            using IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality);
            return WhyBuilders.Approval(PoliticsSession.Current);
        }

        /// <summary>The parts of the use in most demand, the one the zoning legend's headline is about (homes when none is).</summary>
        static WhyParts MainDemandWhy()
        {
            DevelopmentDemand demand = Simulation.Zoning.DevelopmentSystem.LastDemand;
            if (demand == null) return null;
            demand.MainReason(out int use);
            return WhyBuilders.Demand(demand, use < 0 ? DevelopmentDemand.Housing : use);
        }

        void RefreshDemand()
        {
            DevelopmentDemand demand = Simulation.Zoning.DevelopmentSystem.LastDemand;
            bool shown = demand != null && !demand.Unconstrained && HudRegistry.Overlays.Any(o => o.Id == "zoning");
            m_DemandBox.SetShown(shown);
            m_DemandWhy.SetShown(shown);
            if (!shown) return;
            string[] names = null;
            for (int i = 0; i < 4; i++)
            {
                int permille = Math.Max(0, Math.Min(1000, demand.Permille[i]));
                if (permille == m_DemandShown[i] && m_DemandBox.tooltip != null) continue;
                m_DemandShown[i] = permille;
                m_DemandFill[i].style.height = new Length(permille / 10f, LengthUnit.Percent);
                names ??= ZoningHud.DemandEntries(demand).Select(e => e.Name).ToArray();
                if (i < names.Length) m_DemandItem[i].tooltip = names[i];
            }

            m_DemandBox.tooltip = Translations.T("What is wanted most: homes, shops, offices, industry. Click for the zoning lens.");
        }

        /// <summary>Money kept short for the bar: 840k, 1.2M (in the ruleset's currency).</summary>
        static string ShortMoney(long cents) => DisplayUnits.ShortMoney(cents / 100.0, Shortened);

        static string Shortened(double amount) =>
            // TRANSLATORS: A text in the hud. {0} is a number
            amount >= 1_000_000 ? Translations.T("{0}M", DisplayUnits.Number(amount / 1_000_000, "0.0"))
            // TRANSLATORS: A text in the hud. {0} is a number
            : amount >= 1_000 ? Translations.T("{0}k", DisplayUnits.Number(amount / 1_000, "0"))
            : DisplayUnits.Number(amount, "0");

        // ---------- The panels the bar opens ----------

        /// <summary>The date's tooltip: today's holiday or rest day and the city's events, when there are any (#761, #773).</summary>
        void DescribeDate(in SimClock clock)
        {
            if (m_DateDoor == null || World.DefaultGameObjectInjectionWorld == null) return;
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var now = (clock.DayNumber, Simulation.Services.CityEventSystem.LogOrNull(em)?.Changes ?? -1, (object)Translations.Language);
            if (now.Equals(m_DateTooltipShown)) return;
            m_DateTooltipShown = now;
            string about = CalendarPanel.About(em, (int)clock.DayNumber);
            m_DateDoor.tooltip = about.Length > 0 ? about : Translations.T("Calendar");
        }

        /// <summary>The treasury (the money's door) and the weather forecast, made once for this HUD and hosted in its layer.</summary>
        void EnsureStatusPanels()
        {
            m_Treasury ??= new TreasuryPanel();
            m_Forecast ??= new WeatherForecastPanel(() => TryGetClock(out SimClock clock) ? clock : (SimClock?)null);
            m_Forecast.Opener = m_Weather; // a click on the weather is not "outside" the forecast
            HudRegistry.Register(new HudPanel { Id = TreasuryPanel.ToolId, Root = m_Treasury.Root });
            HudRegistry.Register(new HudPanel { Id = WeatherForecastPanel.PanelId, Root = m_Forecast.Root });
            // The calendar of rest days, holidays, city events and festive lights (#761, #773, #785).
            m_Calendar ??= new CalendarPanel(() => TryGetClock(out SimClock clock) ? clock : (SimClock?)null);
            HudRegistry.Register(new HudPanel { Id = CalendarPanel.PanelId, Root = m_Calendar.Root });
            // The why cards (#664), opened by the why glyphs beside figures across the HUD.
            WhyCard.Register();
        }
    }
}
