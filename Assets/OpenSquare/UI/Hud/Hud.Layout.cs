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
        /// <summary>
        /// The status bar in three clusters (#471): the city, the role and the cheats; the vital figures
        /// (money, people, approval, demand); the clock, speed, weather, music and alerts. Every figure opens its
        /// panel. Its pieces are built in <c>Hud.StatusBar.cs</c>.
        /// </summary>
        VisualElement BuildTopBar()
        {
            var top = Ui.Box("os-hud-top");
            top.pickingMode = PickingMode.Ignore;
            var bar = Ui.Box("os-panel", "os-topbar");

            bar.Add(BuildCityCluster());
            bar.Add(BuildVitalsCluster());
            bar.Add(BuildClockCluster());
            EnsureStatusPanels();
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
            bottom.Add(LandmarkProposalHud.Build()); // a real landmark's card: its picture, its price and the button that builds it (#1665)
            bottom.Add(StateAskHud.Build()); // "Ask the state to build this", for what a tool has drawn (#608)
            m_LevelHeight = m_TerraformTool != null ? new LevelHeightBox(m_TerraformTool) : null;
            if (m_LevelHeight != null) bottom.Add(m_LevelHeight.Root);
            // The tools and options the player pinned (#695).
            m_Favourites = Ui.Box("os-panel", "os-favourites", "os-hidden");
            bottom.Add(m_Favourites);
            // A group's submenu sits in the column above the toolbar, so it never leaves the screen.
            m_Submenu = Ui.Box("os-panel", "os-submenu", "os-hidden");
            m_Submenu.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                PlaceSubmenu();
                ReportDockTray();
            });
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
                // A legend the lens box took in stays there (M13 w8 U, #829): taken back out, it floated over the box
                // and the Manage rail, and two legends (a lens's and the underground's) lay on top of each other.
                if (panel.Root != null && panel.Root.parent != null && panel.Root.ClassListContains("os-legend-hosted")) continue;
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

            RefreshVitals(clock); // money and people trends, approval and demand (#471)
            m_Date.text = GameDates.Day(clock.CalendarMs);
            DescribeDate(clock);
            m_Time.text = GameDates.Time(clock.CalendarMs);
            // The clock is the place's local time; the tooltip names its zone and today's offset (summer time included).
            int offset = TimeZones.OffsetMinutes(SkySession.Zone, clock.CalendarMs);
            string zoneId = SkySession.ZoneId;
            if (offset != m_TimeOffset || !ReferenceEquals(zoneId, m_TimeZoneId))
            {
                m_TimeOffset = offset;
                m_TimeZoneId = zoneId;
                // TRANSLATORS: A tooltip in the hud. {0} is the zone id; {1} is the offset text
                m_Time.tooltip = Translations.T("Local time: {0} ({1})", zoneId, TimeZones.OffsetText(offset));
            }
            m_PaceLabel.text = clock.Pace switch
            {
                // TRANSLATORS: A label in the hud. Short text: keep the translation short too
                CalendarPace.WeekPerHour => Translations.T("1 wk/h"),
                // TRANSLATORS: A label in the hud. Short text: keep the translation short too
                CalendarPace.MonthPerHour => Translations.T("1 mo/h"),
                // TRANSLATORS: A label in the hud. Short text: keep the translation short too
                CalendarPace.QuarterPerHour => Translations.T("1 qtr/h"),
                // TRANSLATORS: A label in the hud. Short text: keep the translation short too
                _ => Translations.T("1 d/h"),
            };

            long day = clock.DayNumber;
            long month = GameCalendar.MonthNumber(clock.CalendarMs);
            if (m_LastMonth != long.MinValue && month != m_LastMonth)
            {
                CalendarDate d = clock.Date;
                bool newYear = d.Month == 1;
                NotificationFeed.Post(clock.CalendarMs, NotificationArea.General, newYear ? Importance.Notable : Importance.Info,
                    // TRANSLATORS: "Happy new year: {0}": A text in the hud. {0} is the year | "{0} {1} begins": A text in the hud. {0} is the month name; {1} is the year
                    newYear ? Translations.T("Happy new year: {0}", d.Year) : Translations.T("{0} {1} begins", GameDates.MonthName(d.Month), d.Year));
            }

            if (m_LastPace.HasValue && m_LastPace.Value != clock.Pace)
            {
                NotificationFeed.Post(clock.CalendarMs, NotificationArea.General, Importance.Info,
                    // TRANSLATORS: A text in the hud. {0} is the pace name
                    Translations.T("Time now runs at {0}.", GameFlow.PaceName(clock.Pace)),
                    GameFlow.PaceMeaning(clock.Pace) + "\n" + Translations.T("F6, or the clock button on the top bar, changes it again."));
            }

            if (m_PaceTooltipShown != clock.Pace || m_PaceTooltipConstruction != GameSetup.Current.ConstructionSpeed)
            {
                m_PaceTooltipShown = clock.Pace;
                m_PaceTooltipConstruction = GameSetup.Current.ConstructionSpeed; // it says how long a house takes (#714)
                // TRANSLATORS: A tooltip in the hud. {0} is the pace name
                m_Pace.tooltip = Translations.T("Calendar pace: {0}.", GameFlow.PaceName(clock.Pace)) + "\n" + GameFlow.PaceMeaning(clock.Pace) + "\n" +
                    // TRANSLATORS: A tooltip in the hud. {0} is the pace name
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
            m_Weather.tooltip = SkyConsoleCommands.DescribeWeather(w) + "\n" + Translations.T("Click for the forecast.");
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
                // TRANSLATORS: A tooltip in the hud. {0} is the fastest
                : Translations.T("Run to the next notification: {0}× until one arrives, then pause (/).", GameSpeed.Fastest))
                // TRANSLATORS: A tooltip in the hud. {0} is the target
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
