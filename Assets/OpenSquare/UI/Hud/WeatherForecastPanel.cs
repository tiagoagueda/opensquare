using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Sky;
using OpenSquare.Simulation.Disasters;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The weather forecast (issue #414), opened by clicking the weather on the status bar: the weather now,
    /// the next 48 hours hour by hour, the next ten days day by day with the range the weather is likely to
    /// fall in, the warnings and how this month compares with the climate's normals. The numbers come from
    /// <see cref="WeatherForecast"/>, worked out again once an hour (or when forced weather changes the hour);
    /// the further out, the wider the range. Pictures first: words and the detail are on mouse-over.
    /// </summary>
    public sealed class WeatherForecastPanel
    {
        public const string PanelId = "weather.forecast";

        readonly PanelFrame m_Frame;
        readonly Func<SimClock?> m_Clock;
        WeatherForecast m_Forecast;
        long m_Key = long.MinValue;
        string m_Language;
        bool m_Listening;

        static readonly string[] s_Compass =
        {
            Translations.Mark("compass", "N"), Translations.Mark("compass", "NE"), Translations.Mark("compass", "E"), Translations.Mark("compass", "SE"),
            Translations.Mark("compass", "S"), Translations.Mark("compass", "SW"), Translations.Mark("compass", "W"), Translations.Mark("compass", "NW"),
        };

        /// <summary>The whole frame, hosted by the HUD.</summary>
        public VisualElement Root => m_Frame.Root;

        public bool IsOpen => m_Frame.IsOpen;

        /// <summary>The element that opens it: a click on it is not "outside".</summary>
        public VisualElement Opener { get; set; }

        /// <summary>A panel that reads the clock from <paramref name="clock"/> (null when no city runs).</summary>
        public WeatherForecastPanel(Func<SimClock?> clock)
        {
            m_Clock = clock;
            // TRANSLATORS: A text in the weather forecast panel, beside the weather icon. Short text: keep the translation short too
            m_Frame = new PanelFrame(PanelId, HudSlot.Manage, IconKind.Weather, "Weather forecast");
            m_Frame.SetHelp();
            m_Frame.Root.AddToClassList("os-forecast");
            m_Frame.Closed += StopListening;
            m_Frame.Root.schedule.Execute(Refresh).Every(500);
        }

        public void Toggle()
        {
            if (m_Frame.IsOpen)
            {
                m_Frame.Close();
                return;
            }

            m_Key = long.MinValue;
            m_Frame.Open();
            Refresh();
            StartListening();
        }

        // A click outside it closes it (Esc does too, through the layout).
        void StartListening()
        {
            VisualElement tree = m_Frame.Root.panel?.visualTree;
            if (tree == null || m_Listening) return;
            m_Listening = true;
            tree.RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
        }

        void StopListening()
        {
            VisualElement tree = m_Frame.Root.panel?.visualTree;
            tree?.UnregisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            m_Listening = false;
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (!m_Frame.IsOpen) return;
            if (e.target is VisualElement target && (Inside(target, m_Frame.Root) || (Opener != null && Inside(target, Opener)))) return;
            m_Frame.Close();
        }

        static bool Inside(VisualElement element, VisualElement ancestor)
        {
            for (VisualElement e = element; e != null; e = e.parent)
            {
                if (e == ancestor) return true;
            }

            return false;
        }

        void Refresh()
        {
            if (!m_Frame.IsOpen) return;
            SimClock? clock = m_Clock();
            if (!WeatherReport.HasWeather || clock == null)
            {
                if (m_Key != -1)
                {
                    m_Key = -1;
                    m_Frame.Body.Clear();
                    m_Frame.Body.Add(Ui.Text("The weather starts with the game.", "os-dim", "os-wrap"));
                }

                return;
            }

            WeatherState now = WeatherReport.Current;
            // Once an hour, or when forced weather changes the current hour.
            long key = now.HourNumber * 64 + (long)now.Override * 4 + (long)now.Condition % 4;
            if (key == m_Key && ReferenceEquals(m_Language, Translations.Language)) return;
            m_Key = key;
            m_Language = Translations.Language;
            m_Forecast = WeatherForecast.Build(now, WeatherReport.Climate, clock.Value.WorldSeed, SkySession.Settings);
            Fill(now, clock.Value);
        }

        // ---------- Content ----------

        void Fill(in WeatherState now, in SimClock clock)
        {
            VisualElement body = m_Frame.Body;
            body.Clear();
            BuildNow(body, now, clock);
            BuildWarnings(body, clock);
            BuildHours(body, clock);
            BuildDays(body);
            BuildSeason(body, now, clock);
        }

        static VisualElement Stat(IconKind icon, string value, string tooltip)
        {
            var stat = Ui.Box("os-fc-stat");
            stat.Add(new Icon(icon).Classes("os-icon-sm"));
            stat.Add(Ui.Raw(value, "os-fc-value"));
            stat.tooltip = tooltip;
            return stat;
        }

        static string Compass(float from) => Translations.TC("compass", s_Compass[((int)Math.Round(from / 45f) % 8 + 8) % 8]);

        void BuildNow(VisualElement body, in WeatherState w, in SimClock clock)
        {
            bool night = SkySession.SkyAt(clock.CalendarMs).IsNight;
            var top = Ui.Box("os-row", "os-fc-now");
            Icon icon = new Icon(Hud.WeatherIcon(w.Condition, night, w.WindSpeed)).Classes("os-fc-big");
            icon.tooltip = SkyConsoleCommands.ConditionName(w.Condition);
            top.Add(icon);
            top.Add(Ui.Raw(DisplayUnits.Temperature(w.Temperature), "os-fc-temp"));
            float feels = WeatherForecast.FeelsLike(w);
            if (Math.Abs(feels - w.Temperature) >= 1f)
            {
                Label feelsLabel = Ui.Raw(DisplayUnits.Temperature(feels), "os-dim", "os-fc-feels");
                // TRANSLATORS: A tooltip in the weather forecast panel. {0} is a temperature
                feelsLabel.tooltip = Translations.T("Feels like {0}", DisplayUnits.Temperature(feels));
                top.Add(feelsLabel);
            }

            body.Add(top);

            var stats = Ui.Box("os-row", "os-wrap-items", "os-fc-stats");
            stats.Add(Stat(IconKind.Wind, DisplayUnits.WindSpeed(w.WindSpeed) + " " + Compass(w.WindFrom),
                // TRANSLATORS: A row in a panel in the weather forecast panel, beside the wind icon. {0} is a wind speed; {1} is a number; {2} is a wind speed
                Translations.T("Wind {0} from {1}°, gusts {2}", DisplayUnits.WindSpeed(w.WindSpeed), DisplayUnits.Number(w.WindFrom), DisplayUnits.WindSpeed(w.WindGust))));
            // TRANSLATORS: A row in a panel in the weather forecast panel, beside the drizzle icon. Short text: keep the translation short too
            stats.Add(Stat(IconKind.Drizzle, DisplayUnits.Number(w.Humidity * 100f) + "%", Translations.T("Humidity")));
            stats.Add(Stat(IconKind.Rain, DisplayUnits.RainRate(w.PrecipitationRate), Translations.T("Rain or snow falling now")));
            // TRANSLATORS: A row in a panel in the weather forecast panel, beside the cloud icon. Short text: keep the translation short too
            stats.Add(Stat(IconKind.Cloud, DisplayUnits.Number(w.CloudCover * 100f) + "%", Translations.T("Cloud cover")));
            // TRANSLATORS: "over {0}": A row in a panel in the weather forecast panel, beside the eye icon. {0} is a length | "Visibility": A row in a panel in the weather forecast panel, beside the eye icon. Short text: keep the translation short too
            stats.Add(Stat(IconKind.Eye, w.Visibility >= 10000f ? Translations.T("over {0}", DisplayUnits.Length(10000)) : DisplayUnits.Length(w.Visibility), Translations.T("Visibility")));

            MapTimeZone zone = SkySession.Zone;
            long midnight = GameCalendar.DayNumber(clock.CalendarMs) * GameCalendar.MsPerDay;
            long fromUtc = TimeZones.ToUtc(zone, midnight);
            long? rise = Astronomy.NextSunCrossing(fromUtc, SkySession.Latitude, SkySession.Longitude, rising: true);
            long? set = Astronomy.NextSunCrossing(fromUtc, SkySession.Latitude, SkySession.Longitude, rising: false);
            // TRANSLATORS: A row in a panel in the weather forecast panel, beside the sun icon. Short text: keep the translation short too
            stats.Add(Stat(IconKind.Sun, rise.HasValue ? GameDates.Time(TimeZones.ToLocal(zone, rise.Value)) : "-", Translations.T("Sunrise")));
            // TRANSLATORS: A row in a panel in the weather forecast panel, beside the moon icon. Short text: keep the translation short too
            stats.Add(Stat(IconKind.Moon, set.HasValue ? GameDates.Time(TimeZones.ToLocal(zone, set.Value)) : "-", Translations.T("Sunset")));
            body.Add(stats);
        }

        /// <summary>The disasters' warnings that are out, and what the forecast itself warns of.</summary>
        void BuildWarnings(VisualElement body, in SimClock clock)
        {
            var list = Ui.Box("os-row", "os-wrap-items", "os-fc-warnings");
            long movementMs = (long)(clock.MovementSeconds * 1000d);
            foreach (DisasterWarning w in WarningSession.Centre.Active)
            {
                if (!w.WasIssued || w.Stage == WarningStage.Over) continue;
                long left = w.ImpactMs - (w.Clock == WarningClock.Movement ? movementMs : clock.CalendarMs);
                string name = WarningRules.KindName(w.Kind);
                // TRANSLATORS: A text in the weather forecast panel. Short text: keep the translation short too
                string when = left > 0 ? LeadText((int)Math.Min(int.MaxValue, left / GameCalendar.MsPerHour)) : Translations.T("now");
                // TRANSLATORS: A text in the weather forecast panel, beside the critical icon. {0} is a name; {1} is the when
                list.Add(Warning(IconKind.Critical, when, Translations.T("Warning: {0}, {1}", name, when), true));
            }

            foreach (ForecastWarning f in m_Forecast.Warnings(WeatherReport.Climate))
            {
                (IconKind icon, string name) = Describe(f.Kind);
                // TRANSLATORS: A text in the weather forecast panel. Short text: keep the translation short too
                string when = f.InHours <= 0 ? Translations.T("now") : LeadText(f.InHours);
                // TRANSLATORS: A text in the weather forecast panel. {0} is a name; {1} is the when
                list.Add(Warning(icon, when, Translations.T("Forecast: {0}, {1}", name, when), false));
            }

            if (list.childCount == 0)
            {
                var none = Ui.Box("os-fc-warning", "os-fc-ok");
                none.Add(new Icon(IconKind.Check).Classes("os-icon-sm"));
                none.tooltip = Translations.T("No weather warnings.");
                list.Add(none);
            }

            body.Add(list);
            // Shelters, evacuation, water restrictions and the winter service are in the Emergency manager (#489).
            Button emergency = Ui.IconButton(IconKind.Warning, "Emergency: warnings, evacuation, water restrictions and winter service", EmergencyPanel.OpenWarnings, "os-quiet");
            emergency.name = "forecast.emergency";
            body.Add(emergency);
        }

        static VisualElement Warning(IconKind icon, string when, string tooltip, bool disaster)
        {
            var chip = Ui.Box("os-fc-warning");
            chip.EnableInClassList("os-fc-danger", disaster);
            chip.Add(new Icon(icon).Classes("os-icon-sm"));
            chip.Add(Ui.Raw(when, "os-fc-value"));
            chip.tooltip = tooltip;
            return chip;
        }

        static (IconKind, string) Describe(ForecastWarningKind kind) => kind switch
        {
            // TRANSLATORS: A text in the weather forecast panel, beside the sun icon. Short text: keep the translation short too
            ForecastWarningKind.Heat => (IconKind.Sun, Translations.T("Heat")),
            // TRANSLATORS: A text in the weather forecast panel, beside the sun icon. Short text: keep the translation short too
            ForecastWarningKind.Cold => (IconKind.Temperature, Translations.T("Cold")),
            // TRANSLATORS: A text in the weather forecast panel, beside the sun icon. Short text: keep the translation short too
            ForecastWarningKind.HeavyRain => (IconKind.Rain, Translations.T("Heavy rain")),
            // TRANSLATORS: A text in the weather forecast panel, beside the sun icon. Short text: keep the translation short too
            ForecastWarningKind.Snow => (IconKind.Snow, Translations.T("Snow")),
            // TRANSLATORS: A text in the weather forecast panel, beside the sun icon. Short text: keep the translation short too
            ForecastWarningKind.Storm => (IconKind.Storm, Translations.T("Thunderstorm")),
            // TRANSLATORS: A text in the weather forecast panel, beside the sun icon. Short text: keep the translation short too
            _ => (IconKind.Wind, Translations.T("Strong wind")),
        };

        // TRANSLATORS: "in {0} h": A text in the weather forecast panel. {0} is the hours | "in {0} d": A text in the weather forecast panel. {0} is the hours
        static string LeadText(int hours) => hours < 48 ? Translations.T("in {0} h", hours) : Translations.T("in {0} d", hours / 24);

        /// <summary>The strip shows every third hour, so that it fits without a sideways bar (#1993).</summary>
        const int HoursPerCell = 3;

        void BuildHours(VisualElement body, in SimClock clock)
        {
            ForecastHour[] hours = m_Forecast.Hours;
            var strip = Ui.Box("os-row", "os-fc-strip");
            var labels = new string[hours.Length];
            var titles = new string[hours.Length];
            var estimate = new double[hours.Length];
            var high = new double[hours.Length];
            var low = new double[hours.Length];
            for (int i = 0; i < hours.Length; i++)
            {
                ForecastHour h = hours[i];
                long ms = h.HourNumber * GameCalendar.MsPerHour;
                labels[i] = h.HourOfDay.ToString("00", Translations.Culture);
                titles[i] = GameDates.Time(ms);
                estimate[i] = h.Temperature;
                high[i] = h.Temperature + h.TemperatureSpread;
                low[i] = h.Temperature - h.TemperatureSpread;
                if (i % HoursPerCell != 0) continue;

                // The rain is the wettest hour of the three, so a shower between two cells is not lost.
                float chance = h.PrecipitationChance, millimetres = h.PrecipitationMm, share = 0f;
                for (int j = i; j < Math.Min(i + HoursPerCell, hours.Length); j++)
                {
                    float wet = Mathf.Clamp01(hours[j].PrecipitationMm / 5f) * hours[j].PrecipitationChance;
                    if (wet <= share) continue;
                    share = wet;
                    chance = hours[j].PrecipitationChance;
                    millimetres = hours[j].PrecipitationMm;
                }

                bool night = SkySession.SkyAt(ms).IsNight;
                var cell = Ui.Box("os-fc-hour");
                cell.Add(Ui.Raw(h.HourOfDay.ToString("00", Translations.Culture), "os-fc-hour-label", "os-dim"));
                cell.Add(new Icon(Hud.WeatherIcon(h.Condition, night, h.WindSpeed)));
                cell.Add(Ui.Raw(DisplayUnits.Number(h.Temperature, "0") + "°", "os-fc-hour-temp"));
                var bar = Ui.Box("os-fc-rain");
                bar.style.height = new Length(share * 100f, LengthUnit.Percent);
                var track = Ui.Box("os-fc-rain-track");
                track.Add(bar);
                cell.Add(track);
                // TRANSLATORS: A tooltip in the weather forecast panel. {0} is a time; {1} is the condition name; {2} is a temperature; {3} is a number; {4} is a percentage; {5} is the millimetres
                cell.tooltip = Translations.T("{0}: {1}, {2} (±{3}); {4} chance of rain or snow, about {5}",
                    GameDates.Time(ms), SkyConsoleCommands.ConditionName(h.Condition), DisplayUnits.Temperature(h.Temperature),
                    DisplayUnits.Number(h.TemperatureSpread, "0"), DisplayUnits.Permille((int)(chance * 1000f)), DisplayUnits.Millimetres(millimetres));
                strip.Add(cell);
            }

            body.Add(strip);
            var chart = new Chart { Format = v => DisplayUnits.Temperature(v), IncludeZero = false };
            chart.AddToClassList("os-fc-chart"); // room above for the top figure (#1993)
            chart.SetData(ChartKind.Line, labels, titles,
                // TRANSLATORS: A text in the weather forecast panel. Short text: keep the translation short too
                new ChartSeries("Expected", estimate), new ChartSeries("Likely at most", high), new ChartSeries("Likely at least", low));
            body.Add(chart);
        }

        void BuildDays(VisualElement body)
        {
            var list = Ui.Box("os-col", "os-fc-days");
            foreach (ForecastDay d in m_Forecast.Days)
            {
                long ms = d.DayNumber * GameCalendar.MsPerDay;
                CalendarDate date = GameCalendar.ToDate(ms);
                var row = Ui.Box("os-row", "os-fc-day");
                row.EnableInClassList("os-fc-far", d.LeadDays > 6);
                row.Add(Ui.Raw(GameDates.WeekdayName(d.DayNumber) + " " + date.Day, "os-fc-day-name"));
                row.Add(new Icon(Hud.WeatherIcon(d.Condition, false, d.WindSpeed)));
                row.Add(Ui.Raw(DisplayUnits.Temperature(d.High), "os-fc-high"));
                row.Add(Ui.Raw(DisplayUnits.Temperature(d.Low), "os-fc-low", "os-dim"));
                row.Add(Ui.Raw("±" + DisplayUnits.Number(d.Spread, "0"), "os-fc-range", "os-dim"));
                IconKind drop = d.Kind == PrecipitationKind.Snow ? IconKind.Snow : d.Kind == PrecipitationKind.Sleet ? IconKind.Sleet : IconKind.Rain;
                var rain = Ui.Box("os-fc-chance");
                rain.Add(new Icon(drop).Classes("os-icon-sm"));
                rain.Add(Ui.Raw(DisplayUnits.Permille((int)(d.PrecipitationChance * 1000f)), "os-fc-value"));
                row.Add(rain);
                var wind = Ui.Box("os-fc-chance");
                wind.Add(new Icon(IconKind.Wind).Classes("os-icon-sm"));
                wind.Add(Ui.Raw(DisplayUnits.WindSpeed(d.WindSpeed), "os-fc-value"));
                // TRANSLATORS: A tooltip in the weather forecast panel. {0} is a wind speed
                wind.tooltip = Translations.T("Wind up to {0}", DisplayUnits.WindSpeed(d.WindSpeed));
                row.Add(wind);
                // TRANSLATORS: A tooltip in the weather forecast panel. {0} is the day; {1} is the condition name; {2} is a temperature; {3} is a temperature; {4} is a number; {5} is a percentage; {6} is the millimetres; {7} is a wind speed
                row.tooltip = Translations.T("{0}: {1}. High {2}, low {3}, give or take {4} degrees; {5} chance of rain or snow, about {6}; wind up to {7}",
                    GameDates.Day(ms), SkyConsoleCommands.ConditionName(d.Condition), DisplayUnits.Temperature(d.High), DisplayUnits.Temperature(d.Low),
                    DisplayUnits.Number(d.Spread, "0"), DisplayUnits.Permille((int)(d.PrecipitationChance * 1000f)), DisplayUnits.Millimetres(d.PrecipitationMm),
                    DisplayUnits.WindSpeed(d.WindSpeed));
                list.Add(row);
            }

            body.Add(list);
        }

        /// <summary>The next ten days against the month's normals, and climate change when it is on.</summary>
        void BuildSeason(VisualElement body, in WeatherState now, in SimClock clock)
        {
            Climate climate = WeatherReport.Climate;
            if (climate == null) return;
            var chips = Ui.Box("os-row", "os-wrap-items", "os-fc-season");
            ForecastDay[] days = m_Forecast.Days;
            double mean = 0, rain = 0;
            foreach (ForecastDay d in days)
            {
                mean += (d.High + d.Low) / 2.0;
                rain += d.PrecipitationMm;
            }

            mean /= days.Length;
            ForecastDay middle = days[days.Length / 2];
            int doy = WeatherModel.DayOfYear(middle.DayNumber);
            float normalMean = Climate.Daily(climate.MeanTemperature, doy);
            GameCalendar.CivilFromDays(middle.DayNumber, out _, out int month, out _);
            double normalRain = climate.Precipitation[month - 1] / Climate.DaysInMonth[month - 1] * days.Length;

            double warmer = mean - normalMean;
            chips.Add(Trend(IconKind.Temperature, warmer, Math.Abs(warmer) < 1.0,
                DisplayUnits.TemperatureRise(Math.Round(warmer, 1)),
                Math.Abs(warmer) < 1.0 ? Translations.T("The next ten days are about as warm as usual for the time of year.")
                    // TRANSLATORS: A text in the weather forecast panel, beside the temperature icon. {0} is the temperature rise
                    : warmer > 0 ? Translations.T("The next ten days are {0} warmer than usual for the time of year.", DisplayUnits.TemperatureRise(Math.Round(warmer, 1)))
                    // TRANSLATORS: A text in the weather forecast panel, beside the temperature icon. {0} is the temperature rise
                    : Translations.T("The next ten days are {0} colder than usual for the time of year.", DisplayUnits.TemperatureRise(Math.Round(-warmer, 1)))));

            if (normalRain > 1.0)
            {
                double wetter = (rain - normalRain) / normalRain;
                bool usual = Math.Abs(wetter) < 0.25;
                chips.Add(Trend(IconKind.Rain, wetter, usual, DisplayUnits.Number(wetter * 100.0, "+0;-0") + "%",
                    usual ? Translations.T("The next ten days are about as wet as usual for the time of year.")
                        : wetter > 0 ? Translations.T("The next ten days are wetter than usual for the time of year.")
                        : Translations.T("The next ten days are drier than usual for the time of year.")));
            }

            if (now.Warming > 0.05f)
            {
                var change = Ui.Box("os-fc-warning", "os-fc-danger");
                change.Add(new Icon(IconKind.Environment).Classes("os-icon-sm"));
                change.Add(Ui.Raw(DisplayUnits.TemperatureRise(Math.Round(now.Warming, 1)), "os-fc-value"));
                // TRANSLATORS: A tooltip in the weather forecast panel. {0} is the temperature rise
                change.tooltip = Translations.T("Climate change: {0} warmer than at the start of the game.", DisplayUnits.TemperatureRise(Math.Round(now.Warming, 1)));
                chips.Add(change);
            }

            body.Add(chips);
        }

        static VisualElement Trend(IconKind icon, double difference, bool usual, string value, string tooltip)
        {
            var chip = Ui.Box("os-fc-warning");
            chip.Add(new Icon(icon).Classes("os-icon-sm"));
            chip.Add(new Icon(usual ? IconKind.Check : difference > 0 ? IconKind.MoveUp : IconKind.MoveDown).Classes("os-icon-sm"));
            if (!usual) chip.Add(Ui.Raw(value, "os-fc-value"));
            chip.tooltip = tooltip;
            return chip;
        }
    }
}
