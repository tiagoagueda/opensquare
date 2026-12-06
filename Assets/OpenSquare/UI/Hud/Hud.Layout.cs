using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Audio;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>The top bar and the bottom strip: their building, and the clock, weather, speed and notifications kept up to date each frame. Part of <see cref="Hud"/>.</summary>
    public sealed partial class Hud
    {
        VisualElement BuildTopBar()
        {
            var top = Ui.Box("os-hud-top");
            top.pickingMode = PickingMode.Ignore;
            var bar = Ui.Box("os-panel", "os-topbar");

            var menu = Ui.Box("os-topbar-section");
            menu.Add(Ui.IconButton(IconKind.Menu, "Menu (Esc)", () => SetPauseMenu(true)));
            m_CityName = Ui.Raw(GameSetup.Current.CityNameOr(MapSession.Name) ?? Translations.T("City"), "os-city-name");
            m_CityName.tooltip = Translations.T("The city's name: click to rename it");
            m_CityName.RegisterCallback<ClickEvent>(_ => CityRenameDialog.Open(m_CityName.text));
            menu.Add(m_CityName);
            m_PlayerRole = Ui.Raw(string.Empty, "os-player-role");
            m_PlayerRole.tooltip = Translations.T("Your role: click for the team");
            // The role opens the team panel (TeamHud), like its toolbar button.
            m_PlayerRole.RegisterCallback<ClickEvent>(_ => HudRegistry.Tools.FirstOrDefault(t => t.Id == TeamHud.ToolId)?.Toggle());
            menu.Add(m_PlayerRole);
            m_CheatsBadge = Ui.Text("Cheats", "os-cheats-badge");
            m_CheatsShown = Cheats.None;
            menu.Add(m_CheatsBadge);
            RefreshPlayerRole();
            bar.Add(menu);

            var date = Ui.Box("os-topbar-section");
            date.Add(new Icon(IconKind.Calendar).Classes("os-lead"));
            var dateText = Ui.Box("os-col");
            m_Date = Ui.Raw("-", "os-date");
            m_Time = Ui.Raw("-", "os-tiny", "os-dim");
            m_Time.AddToClassList("os-center");
            dateText.Add(m_Date);
            dateText.Add(m_Time);
            date.Add(dateText);
            m_Pace = Ui.Button(string.Empty, CyclePace, "os-pace");
            m_Pace.Add(new Icon(IconKind.Pace).Classes("os-icon-sm", "os-lead-sm"));
            m_PaceLabel = Ui.Raw(string.Empty);
            m_PaceLabel.pickingMode = PickingMode.Ignore;
            m_Pace.Add(m_PaceLabel);
            m_PaceTooltipShown = null; // what the pace means in play terms, set with the clock (#713)
            date.Add(m_Pace);
            bar.Add(date);

            // The weather: a pictogram and the temperature; details in the tooltip.
            m_Weather = Ui.Box("os-topbar-section");
            m_WeatherIcon = new Icon(IconKind.Sun).Classes("os-lead-sm");
            m_WeatherTemperature = Ui.Raw("-", "os-stat-value");
            m_Weather.Add(m_WeatherIcon);
            m_Weather.Add(m_WeatherTemperature);
            bar.Add(m_Weather);

            // One button for pause and speed: it shows the current state; a click goes to the
            // next (pause, 1x, 2x, 4x, 8x, 16x, pause...), a right-click to the one before.
            var speed = Ui.Box("os-topbar-section");
            m_SpeedButton = new Button(() => GameSpeed.Cycle(+1));
            m_SpeedButton.AddToClassList("os-icon-button");
            m_SpeedButton.AddToClassList("os-speed-cycle");
            m_SpeedIcon = new Icon(IconKind.Speed1);
            m_SpeedButton.Add(m_SpeedIcon);
            m_SpeedButton.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 1) GameSpeed.Cycle(-1);
            });
            // Past 4x the three arrows say no more, so the figure is written on the button.
            m_SpeedLabel = Ui.Raw(string.Empty, "os-speed-figure");
            m_SpeedLabel.pickingMode = PickingMode.Ignore;
            m_SpeedButton.Add(m_SpeedLabel);
            m_SpeedShown = null;
            speed.Add(m_SpeedButton);
            m_RunUntilButton = Ui.IconButton(IconKind.RunUntil, string.Empty, () => RunUntil.Toggle());
            m_RunUntilButton.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 1) NextRunTarget();
            });
            m_RunUntilShown = null;
            speed.Add(m_RunUntilButton);
            bar.Add(speed);

            var stats = Ui.Box("os-topbar-section");
            var money = Ui.Box("os-stat");
            m_Money = Ui.Raw("-", "os-stat-value");
            money.Add(new Icon(IconKind.Money));
            money.Add(m_Money);
            m_MoneyTooltip = money;
            stats.Add(money);
            var population = new Button(() => m_People?.Toggle());
            population.AddToClassList("os-stat");
            population.AddToClassList("os-stat-button");
            m_Population = Ui.Raw("0", "os-stat-value");
            population.Add(new Icon(IconKind.Residents));
            population.Add(m_Population);
            Ui.LocaliseTooltip(population, "Residents (H): who lives here");
            stats.Add(population);
            bar.Add(stats);

            bar.Add(MusicWidget.Build());

            var right = Ui.Box("os-topbar-section", "os-last");
            m_TimelineButton = Ui.IconButton(IconKind.Bell, "Notifications", () => m_Timeline.SetOpen(!m_Timeline.IsOpen));
            m_Unread = Ui.Raw(string.Empty, "os-unread");
            m_Unread.pickingMode = PickingMode.Ignore;
            m_TimelineButton.Add(m_Unread);
            right.Add(m_TimelineButton);
            bar.Add(right);

            top.Add(bar);

            // A stopped city says so (#639), with what stopped it; a click is Space.
            m_PausedBanner = Ui.Button(string.Empty, () =>
            {
                if (AutoPause.MayPause) GameSpeed.TogglePause();
            }, "os-paused-banner", "os-hidden");
            m_BannerShown = null;
            top.Add(m_PausedBanner);
            return top;
        }

        VisualElement BuildBottom()
        {
            var bottom = Ui.Box("os-hud-bottom");
            bottom.pickingMode = PickingMode.Ignore;
            // The news ticker (#668), on top of the bottom column so nothing under it moves much.
            m_Ticker = new NewsTickerStrip();
            m_Ticker.FocusRequested += FocusOn;
            m_Ticker.TimelineRequested += () => m_Timeline?.SetOpen(true);
            bottom.Add(m_Ticker.Root);
            m_Hint = Ui.Raw(string.Empty, "os-hint");
            m_Hint.pickingMode = PickingMode.Ignore;
            bottom.Add(m_Hint);
            bottom.Add(StateAskHud.Build()); // "Ask the state to build this", for what a tool has drawn (#608)
            m_LevelHeight = m_TerraformTool != null ? new LevelHeightBox(m_TerraformTool) : null;
            if (m_LevelHeight != null) bottom.Add(m_LevelHeight.Root);
            // The tools and options the player pinned (#695).
            m_Favourites = Ui.Box("os-panel", "os-favourites", "os-hidden");
            bottom.Add(m_Favourites);
            // A group's submenu sits in the column above the toolbar, so it never leaves the screen.
            m_Submenu = Ui.Box("os-panel", "os-submenu", "os-hidden");
            m_Submenu.RegisterCallback<GeometryChangedEvent>(_ => PlaceSubmenu());
            bottom.Add(m_Submenu);
            m_Toolbar = Ui.Box("os-panel", "os-toolbar");
            m_Toolbar.RegisterCallback<GeometryChangedEvent>(_ => PlaceSubmenu());
            bottom.Add(m_Toolbar);
            return bottom;
        }

        /// <summary>Hosts the panels other systems registered (again after a rebuild).</summary>
        void AttachPanels()
        {
            if (m_PanelLayer == null)
            {
                return;
            }

            foreach (HudPanel panel in HudRegistry.Panels)
            {
                if (panel.Root != null && panel.Root.parent != m_PanelLayer)
                {
                    m_PanelLayer.Add(panel.Root);
                }
            }
        }


        void UpdateClock()
        {
            if (!TryGetClock(out SimClock clock))
            {
                m_Date.text = "-";
                return;
            }

            m_Date.text = GameDates.Day(clock.CalendarMs);
            m_Time.text = GameDates.Time(clock.CalendarMs);
            // The clock is the place's local time; the tooltip names its zone and today's offset (summer time included).
            int offset = TimeZones.OffsetMinutes(SkySession.Zone, clock.CalendarMs);
            string zoneId = SkySession.ZoneId;
            if (offset != m_TimeOffset || !ReferenceEquals(zoneId, m_TimeZoneId))
            {
                m_TimeOffset = offset;
                m_TimeZoneId = zoneId;
                m_Time.tooltip = Translations.T("Local time: {0} ({1})", zoneId, TimeZones.OffsetText(offset));
            }
            m_PaceLabel.text = clock.Pace switch
            {
                CalendarPace.WeekPerHour => Translations.T("1 wk/h"),
                CalendarPace.MonthPerHour => Translations.T("1 mo/h"),
                CalendarPace.QuarterPerHour => Translations.T("1 qtr/h"),
                _ => Translations.T("1 d/h"),
            };

            long day = clock.DayNumber;
            long month = GameCalendar.MonthNumber(clock.CalendarMs);
            if (m_LastMonth != long.MinValue && month != m_LastMonth)
            {
                CalendarDate d = clock.Date;
                bool newYear = d.Month == 1;
                NotificationFeed.Post(clock.CalendarMs, NotificationArea.General, newYear ? Importance.Notable : Importance.Info,
                    newYear ? Translations.T("Happy new year: {0}", d.Year) : Translations.T("{0} {1} begins", GameDates.MonthName(d.Month), d.Year));
            }

            if (m_LastPace.HasValue && m_LastPace.Value != clock.Pace)
            {
                NotificationFeed.Post(clock.CalendarMs, NotificationArea.General, Importance.Info,
                    Translations.T("Time now runs at {0}.", GameFlow.PaceName(clock.Pace)),
                    GameFlow.PaceMeaning(clock.Pace) + "\n" + Translations.T("F6, or the clock button on the top bar, changes it again."));
            }

            if (m_PaceTooltipShown != clock.Pace || m_PaceTooltipConstruction != GameSetup.Current.ConstructionSpeed)
            {
                m_PaceTooltipShown = clock.Pace;
                m_PaceTooltipConstruction = GameSetup.Current.ConstructionSpeed; // it says how long a house takes (#714)
                m_Pace.tooltip = Translations.T("Calendar pace: {0}.", GameFlow.PaceName(clock.Pace)) + "\n" + GameFlow.PaceMeaning(clock.Pace) + "\n" +
                    Translations.T("Click or press F6 for {0}.", GameFlow.PaceName(GameCalendar.NextPace(clock.Pace)));
            }

            m_LastDay = day;
            m_LastMonth = month;
            m_LastPace = clock.Pace;
            RefreshUnread();
        }

        long m_WeatherHourShown = long.MinValue;
        WeatherCondition m_WeatherConditionShown;

        void UpdateWeather()
        {
            if (!WeatherReport.HasWeather || !TryGetClock(out SimClock clock))
            {
                m_Weather.SetShown(false);
                return;
            }

            m_Weather.SetShown(true);
            WeatherState w = WeatherReport.Current;
            bool night = SkySession.SkyAt(clock.CalendarMs).IsNight;
            m_WeatherIcon.Kind = WeatherIcon(w.Condition, night, w.WindSpeed);
            // Refresh once an hour, or when forced weather changes the current hour.
            long key = w.HourNumber * 64 + (long)w.Override * 4 + (long)w.Condition % 4;
            if (key == m_WeatherHourShown && w.Condition == m_WeatherConditionShown)
            {
                return;
            }

            m_WeatherHourShown = key;
            m_WeatherConditionShown = w.Condition;
            m_WeatherTemperature.text = DisplayUnits.Temperature(w.Temperature);
            m_Weather.tooltip = SkyConsoleCommands.DescribeWeather(w);
        }

        /// <summary>The pictogram for a weather condition.</summary>
        public static IconKind WeatherIcon(WeatherCondition condition, bool night, float windSpeed) => condition switch
        {
            WeatherCondition.Clear => windSpeed > 12f ? IconKind.Wind : night ? IconKind.Moon : IconKind.Sun,
            WeatherCondition.PartlyCloudy => night ? IconKind.CloudMoon : IconKind.CloudSun,
            WeatherCondition.Overcast => IconKind.Cloud,
            WeatherCondition.Fog => IconKind.Fog,
            WeatherCondition.Drizzle => IconKind.Drizzle,
            WeatherCondition.Rain or WeatherCondition.HeavyRain => IconKind.Rain,
            WeatherCondition.Sleet => IconKind.Sleet,
            WeatherCondition.Snow => IconKind.Snow,
            WeatherCondition.Thunderstorm => IconKind.Storm,
            _ => IconKind.Sun,
        };

        /// <summary>The speed button's pictogram (pause, or one to three arrows) and tooltip, when the speed changes.</summary>
        void RefreshSpeedButton()
        {
            RefreshRunUntilButton();
            int? now = GameSpeed.Paused ? (int?)null : GameSpeed.Multiplier;
            // The speed reached when the city's ticks cannot keep up (#828).
            int? behind = now == null ? null : Core.Calendar.SpeedMeter.Behind(GameSpeed.Reached.Multiplier, now.Value);
            if (now == m_SpeedShown && behind == m_BehindShown && m_SpeedButton.tooltip != null && m_SpeedButton.tooltip.Length > 0)
            {
                return;
            }

            m_SpeedShown = now;
            m_BehindShown = behind;
            m_SpeedIcon.Kind = now == null ? IconKind.Pause : SpeedIcon(now.Value);
            m_SpeedButton.EnableInClassList("os-paused", now == null);
            bool figure = now > 4 || behind != null;
            m_SpeedLabel.text = behind != null ? "~" + SpeedName(behind) : figure ? SpeedName(now) : string.Empty;
            m_SpeedLabel.SetShown(figure);
            m_SpeedLabel.EnableInClassList("os-speed-behind", behind != null);
            string tooltip = Translations.T("{0}. Click for {1}, right-click for {2}. Space pauses; comma and period slow down and speed up.",
                now == null ? Translations.T("Paused") : Translations.T("Speed {0}×", now.Value),
                SpeedName(GameSpeed.CycleTarget(+1)), SpeedName(GameSpeed.CycleTarget(-1)));
            if (behind != null)
            {
                tooltip += "\n" + Translations.T("The city reaches about {0}×: its ticks take longer than this speed allows.", behind.Value);
            }

            m_SpeedButton.tooltip = tooltip;
        }

        static string SpeedName(int? speed) => speed == null ? Translations.T("pause") : speed.Value + "×";

        /// <summary>The "run until something needs me" button (#635), and the timeline opened on what ended a run.</summary>
        void RefreshRunUntilButton()
        {
            if (m_RunStopped)
            {
                m_RunStopped = false;
                m_Timeline?.SetOpen(true);
            }

            bool running = RunUntil.Active;
            (bool, Importance) shown = (running, UserSettings.Current.RunUntilMinimum);
            if (m_RunUntilShown == shown)
            {
                return;
            }

            m_RunUntilShown = shown;
            m_RunUntilButton.EnableInClassList("os-on", running);
            string target = SettingsPage.ImportanceName(UserSettings.Current.RunUntilMinimum);
            m_RunUntilButton.tooltip = (running
                ? Translations.T("Running to the next notification. Click or press / to stop.")
                : Translations.T("Run to the next notification: {0}× until one arrives, then pause (/).", GameSpeed.Fastest))
                + "\n" + Translations.T("Stops at: {0}. Right-click to change.", target);
        }

        /// <summary>A right-click on the run button: the next importance to run to (#710), also for a run that is on.</summary>
        void NextRunTarget()
        {
            UserSettings settings = UserSettings.Current;
            settings.RunUntilMinimum = RunTargets.Next(settings.RunUntilMinimum);
            settings.Save();
            if (RunUntil.Active) RunUntil.Start(settings.RunUntilMinimum);
        }

        /// <summary>The "paused" banner under the top bar (#639), and the auto-pause's end of frame work.</summary>
        void RefreshPausedBanner()
        {
            AutoPause.Flush();
            bool paused = GameSpeed.Paused;
            m_PausedBanner.SetShown(paused);
            if (!paused)
            {
                return;
            }

            (bool, string) shown = (AutoPause.MayPause, AutoPause.Reason);
            if (m_BannerShown != shown)
            {
                m_BannerShown = shown;
                m_PausedBanner.text = PauseBanner.Words(shown.Item1, shown.Item2);
            }
        }

        /// <summary>One, two or three arrows, by the speed's place among <see cref="GameSpeed.Steps"/> (a faster console speed shows three).</summary>
        static IconKind SpeedIcon(int multiplier)
        {
            IconKind[] icons = { IconKind.Speed1, IconKind.Speed2, IconKind.Speed3 };
            int index = 0;
            for (int i = 0; i < GameSpeed.Steps.Length; i++)
            {
                if (GameSpeed.Steps[i] <= multiplier) index = i;
            }

            return icons[Mathf.Min(index, icons.Length - 1)];
        }

        void RefreshUnread()
        {
            if (m_Unread == null || m_Timeline == null)
            {
                return;
            }

            int unread = m_Timeline.Unread;
            m_Unread.text = unread > 99 ? "99+" : unread.ToString();
            m_Unread.SetShown(unread > 0);
        }

        void CyclePace()
        {
            if (!TryGetClock(out SimClock clock))
            {
                return;
            }

            CommandQueue.Enqueue(new SetCalendarPaceCommand(GameCalendar.NextPace(clock.Pace)));
        }

        void FocusOn(Notification n)
        {
            if (!n.HasLocation)
            {
                return;
            }

            FindAnyObjectByType<RtsCameraController>()?.JumpTo(n.Location);
        }

        bool TryGetClock(out SimClock clock)
        {
            clock = default;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            if (m_QueryWorld != world)
            {
                m_ClockQuery = world.EntityManager.CreateEntityQuery(typeof(SimClock));
                m_QueryWorld = world;
            }

            return m_ClockQuery.TryGetSingleton(out clock);
        }
    }
}
