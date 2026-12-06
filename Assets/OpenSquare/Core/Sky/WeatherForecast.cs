using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;

namespace OpenSquare.Core.Sky
{
    /// <summary>One hour of the forecast. Everything but <see cref="HourNumber"/> and <see cref="LeadHours"/> is an estimate, wrong by more the further out it is.</summary>
    public readonly struct ForecastHour
    {
        public readonly long HourNumber;
        public readonly int LeadHours;

        /// <summary>The expected temperature, °C, and the range it is likely to fall in (plus or minus).</summary>
        public readonly float Temperature;
        public readonly float TemperatureSpread;

        /// <summary>The expected precipitation, mm in the hour, its kind, and the chance there is any, 0 to 1.</summary>
        public readonly float PrecipitationMm;
        public readonly PrecipitationKind Kind;
        public readonly float PrecipitationChance;

        public readonly float WindSpeed;
        public readonly float CloudCover;
        public readonly WeatherCondition Condition;

        public ForecastHour(long hourNumber, int leadHours, float temperature, float spread, float precipitationMm, PrecipitationKind kind,
            float chance, float windSpeed, float cloudCover, WeatherCondition condition)
        {
            HourNumber = hourNumber;
            LeadHours = leadHours;
            Temperature = temperature;
            TemperatureSpread = spread;
            PrecipitationMm = precipitationMm;
            Kind = kind;
            PrecipitationChance = chance;
            WindSpeed = windSpeed;
            CloudCover = cloudCover;
            Condition = condition;
        }

        /// <summary>The calendar hour of the day, 0 to 23.</summary>
        public int HourOfDay => (int)(((HourNumber % 24) + 24) % 24);
    }

    /// <summary>One day of the forecast, from its hours.</summary>
    public readonly struct ForecastDay
    {
        public readonly long DayNumber;

        /// <summary>Days from today: 1 is tomorrow.</summary>
        public readonly int LeadDays;

        public readonly float High;
        public readonly float Low;

        /// <summary>The range the high and low are likely to fall in (plus or minus).</summary>
        public readonly float Spread;

        public readonly float PrecipitationMm;
        public readonly PrecipitationKind Kind;
        public readonly float PrecipitationChance;
        public readonly float WindSpeed;
        public readonly WeatherCondition Condition;

        public ForecastDay(long dayNumber, int leadDays, float high, float low, float spread, float precipitationMm, PrecipitationKind kind,
            float chance, float windSpeed, WeatherCondition condition)
        {
            DayNumber = dayNumber;
            LeadDays = leadDays;
            High = high;
            Low = low;
            Spread = spread;
            PrecipitationMm = precipitationMm;
            Kind = kind;
            PrecipitationChance = chance;
            WindSpeed = windSpeed;
            Condition = condition;
        }
    }

    /// <summary>What a forecast warns of.</summary>
    public enum ForecastWarningKind : byte
    {
        Heat,
        Cold,
        HeavyRain,
        Snow,
        Storm,
        Wind,
    }

    /// <summary>A warning the forecast itself gives: what, and in how many hours it starts.</summary>
    public readonly struct ForecastWarning
    {
        public readonly ForecastWarningKind Kind;
        public readonly int InHours;

        public ForecastWarning(ForecastWarningKind kind, int inHours)
        {
            Kind = kind;
            InHours = inHours;
        }
    }

    /// <summary>
    /// The weather to come, for the forecast panel (issue #414). The real
    /// coming weather is worked out by running a copy of the current state
    /// forward hour by hour (<see cref="WeatherModel.Advance"/>, forced
    /// weather and dry spells included), and what the player sees is that
    /// plus an error that grows with the lead time, so the forecast is
    /// believable and not perfect. The error is seeded from the world seed and
    /// the hour or day forecast, never from when the forecast was made: the
    /// same in multiplayer and after a reload, and a day's forecast moves
    /// smoothly towards what happens as it comes near. Unity-free.
    /// </summary>
    public sealed class WeatherForecast
    {
        /// <summary>Hours of the hourly strip.</summary>
        public const int HourCount = 48;

        /// <summary>Days of the daily list, from tomorrow.</summary>
        public const int DayCount = 10;

        public const uint ErrorStream = 0x5EA70F01u;

        /// <summary>Warmer than this a day, °C, the forecast warns of heat; colder, of cold. Relative to the climate's normal as well: see <see cref="Warnings"/>.</summary>
        public const float HeatWarningHigh = 30f;
        public const float ColdWarningLow = -5f;

        /// <summary>Rain a day, mm, that is heavy; wind, m/s, that is strong.</summary>
        public const float HeavyRainMm = 25f;
        public const float StrongWind = 15f;

        public readonly long IssuedHour;
        public readonly ForecastHour[] Hours;
        public readonly ForecastDay[] Days;

        WeatherForecast(long issuedHour, ForecastHour[] hours, ForecastDay[] days)
        {
            IssuedHour = issuedHour;
            Hours = hours;
            Days = days;
        }

        /// <summary>The likely error of a temperature <paramref name="leadHours"/> ahead, °C (one standard deviation).</summary>
        public static float TemperatureSpreadAt(float leadHours) => 0.4f + 0.45f * Math.Max(0f, leadHours) / 24f;

        /// <summary>How much of a forecast is knowledge and not the climate's average, 1 at once and about 0.15 ten days out.</summary>
        public static float Confidence(float leadHours) => Math.Max(0.15f, Math.Min(1f, 1f - Math.Max(0f, leadHours) / (24f * 12f)));

        /// <summary>A number from a standard normal curve, close enough, from the seed, a stream and an index.</summary>
        static float Gauss(uint seed, uint stream, long index)
        {
            var r = new SkyRandom(seed, stream, index);
            return (r.NextFloat() + r.NextFloat() + r.NextFloat() - 1.5f) * 2f;
        }

        // Errors are drawn every six hours and blended between, so a day's forecast does not jump at midnight.
        const int AnchorHours = 6;

        static float Smooth(uint seed, uint stream, long hourNumber)
        {
            long anchor = FloorDiv(hourNumber, AnchorHours);
            float t = (hourNumber - anchor * AnchorHours) / (float)AnchorHours;
            return Gauss(seed, stream, anchor) * (1f - t) + Gauss(seed, stream, anchor + 1) * t;
        }

        static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        /// <summary>
        /// The forecast made at <paramref name="now"/>'s hour: the next
        /// <see cref="HourCount"/> hours and <see cref="DayCount"/> days from tomorrow.
        /// </summary>
        public static WeatherForecast Build(in WeatherState now, Climate climate, uint worldSeed, in ClimateSettings settings)
        {
            long hour0 = now.HourNumber;
            long today = FloorDiv(hour0, 24);
            long lastHour = (today + DayCount + 1) * 24 - 1;
            int total = (int)(lastHour - hour0);

            // The weather that will come: the state moved on, hour by hour, on a copy.
            var truth = new WeatherState[total + 1];
            WeatherState s = now;
            truth[0] = s;
            for (int i = 1; i <= total; i++)
            {
                WeatherModel.Advance(ref s, climate, worldSeed, hour0 + i, settings);
                truth[i] = s;
            }

            // What is said of each hour.
            var said = new ForecastHour[total + 1];
            for (int i = 0; i <= total; i++) said[i] = Say(truth[i], i, climate, worldSeed);

            var hours = new ForecastHour[HourCount];
            Array.Copy(said, 1, hours, 0, HourCount);

            var days = new ForecastDay[DayCount];
            for (int d = 0; d < DayCount; d++)
            {
                long day = today + 1 + d;
                days[d] = SayDay(said, truth, hour0, day, d + 1, climate, worldSeed);
            }

            return new WeatherForecast(hour0, hours, days);
        }

        static ForecastHour Say(in WeatherState w, int lead, Climate climate, uint seed)
        {
            long hour = w.HourNumber;
            float sigma = TemperatureSpreadAt(lead);
            float temperature = w.Temperature + sigma * Smooth(seed, ErrorStream, hour);

            // Rain and its chance: what will fall, blurred; and how sure the forecast is that any will.
            float relative = 0.15f + 0.12f * lead / 24f;
            float mm = Math.Max(0f, w.PrecipitationRate * (1f + relative * Smooth(seed, ErrorStream + 1, hour)));
            float confidence = Confidence(lead);
            int month = Month(hour);
            float normal = climate != null ? Math.Min(0.6f, climate.WetDayChance(month) * 0.6f) : 0.2f;
            float wetNow = w.PrecipitationRate > 0.1f ? 0.95f : 0.05f;
            float chance = Clamp(confidence * wetNow + (1f - confidence) * normal + 0.08f * (1f - confidence) * Smooth(seed, ErrorStream + 2, hour), 0.02f, 0.98f);
            if (mm < 0.05f && chance > 0.5f) mm = Math.Max(mm, 0.1f);

            float wind = Math.Max(0f, w.WindSpeed * (1f + 0.1f * lead / 24f * Smooth(seed, ErrorStream + 3, hour)));
            float cloud = Clamp(w.CloudCover + (0.1f + 0.04f * lead / 24f) * Smooth(seed, ErrorStream + 4, hour), 0f, 1f);
            return new ForecastHour(hour, lead, temperature, sigma, mm, w.PrecipitationKind, chance, wind, cloud, w.Condition);
        }

        static ForecastDay SayDay(ForecastHour[] said, WeatherState[] truth, long hour0, long day, int leadDays, Climate climate, uint seed)
        {
            float high = float.MinValue, low = float.MaxValue, mm = 0f, wind = 0f, cloud = 0f;
            float chance = 0f, wettest = -1f, sigma = 0f;
            int n = 0;
            PrecipitationKind kind = PrecipitationKind.None;
            WeatherCondition wetCondition = WeatherCondition.Rain;
            bool storm = false;
            for (long h = day * 24; h < day * 24 + 24; h++)
            {
                int i = (int)(h - hour0);
                if (i < 0 || i >= said.Length) continue;
                ForecastHour f = said[i];
                high = Math.Max(high, f.Temperature);
                low = Math.Min(low, f.Temperature);
                mm += f.PrecipitationMm;
                wind = Math.Max(wind, f.WindSpeed);
                cloud += f.CloudCover;
                chance = Math.Max(chance, f.PrecipitationChance);
                sigma = f.TemperatureSpread;
                n++;
                if (f.PrecipitationMm > wettest)
                {
                    wettest = f.PrecipitationMm;
                    kind = f.Kind;
                    wetCondition = f.Condition;
                }

                storm |= truth[i].Condition == WeatherCondition.Thunderstorm;
            }

            if (n == 0) return new ForecastDay(day, leadDays, 0, 0, 0, 0, PrecipitationKind.None, 0, 0, WeatherCondition.Clear);

            // A day is wet when much of it is: the day's chance is the likeliest hour's, kept apart from a one-hour shower in a dry day.
            float dayChance = Clamp(Math.Min(chance, 0.25f + mm / 3f), 0.02f, 0.98f);
            WeatherCondition condition;
            if (dayChance >= 0.5f && mm >= 0.2f)
            {
                condition = storm ? WeatherCondition.Thunderstorm : wetCondition;
                if (condition < WeatherCondition.Drizzle) condition = WeatherCondition.Rain;
            }
            else
            {
                float meanCloud = cloud / n;
                condition = meanCloud < 0.25f ? WeatherCondition.Clear : meanCloud < 0.6f ? WeatherCondition.PartlyCloudy : WeatherCondition.Overcast;
                kind = dayChance >= 0.5f ? kind : PrecipitationKind.None;
            }

            return new ForecastDay(day, leadDays, high, low, sigma, mm, mm > 0.05f || dayChance >= 0.5f ? kind : PrecipitationKind.None, dayChance, wind, condition);
        }

        static int Month(long hourNumber)
        {
            GameCalendar.CivilFromDays(FloorDiv(hourNumber, 24), out _, out int month, out _);
            return month - 1;
        }

        /// <summary>
        /// How the air feels, °C: the wind chill when it is cold (10 °C or less) and breezy, the heat index when it is hot
        /// (27 °C or more) and humid (40 % or more), the temperature itself otherwise.
        /// </summary>
        public static float FeelsLike(in WeatherState w)
        {
            float t = w.Temperature;
            float kmh = w.WindSpeed * 3.6f;
            if (t <= 10f && kmh > 4.8f)
            {
                double v = Math.Pow(kmh, 0.16);
                return (float)(13.12 + 0.6215 * t - 11.37 * v + 0.3965 * t * v);
            }

            if (t >= 27f && w.Humidity >= 0.4f)
            {
                double f = t * 9.0 / 5.0 + 32.0;
                double r = w.Humidity * 100.0;
                double hi = -42.379 + 2.04901523 * f + 10.14333127 * r - 0.22475541 * f * r - 0.00683783 * f * f - 0.05481717 * r * r
                    + 0.00122874 * f * f * r + 0.00085282 * f * r * r - 0.00000199 * f * f * r * r;
                return (float)((Math.Max(hi, f) - 32.0) * 5.0 / 9.0);
            }

            return t;
        }

        static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;

        /// <summary>
        /// What the forecast warns of in the days ahead, soonest first: heat
        /// (a high of 30 °C or more, or 10 degrees above the month's normal and
        /// 25 °C), cold (a low of -5 °C or less, or 10 degrees below normal and
        /// under 5 °C), heavy rain or snow, storms and strong wind. A warning
        /// needs the forecast to be at least half sure; the warnings of the
        /// disasters themselves come from the warning centre, not from here.
        /// </summary>
        public List<ForecastWarning> Warnings(Climate climate)
        {
            var list = new List<ForecastWarning>();
            var seen = new HashSet<ForecastWarningKind>();
            foreach (ForecastDay d in Days)
            {
                int inHours = (int)(d.DayNumber * 24 - IssuedHour);
                if (Confidence(inHours) < 0.5f) break;
                int month = Month(d.DayNumber * 24);
                float normalHigh = climate != null ? climate.MeanTemperature[month] + climate.DailyRange[month] / 2f : 15f;
                float normalLow = climate != null ? climate.MeanTemperature[month] - climate.DailyRange[month] / 2f : 5f;
                Add(ForecastWarningKind.Heat, d.High >= HeatWarningHigh || (d.High >= 25f && d.High - normalHigh >= 10f));
                Add(ForecastWarningKind.Cold, d.Low <= ColdWarningLow || (d.Low <= 5f && normalLow - d.Low >= 10f));
                Add(ForecastWarningKind.Storm, d.Condition == WeatherCondition.Thunderstorm);
                Add(ForecastWarningKind.Snow, d.PrecipitationChance >= 0.5f && d.Kind == PrecipitationKind.Snow && d.PrecipitationMm >= 3f);
                Add(ForecastWarningKind.HeavyRain, d.PrecipitationChance >= 0.5f && d.Kind == PrecipitationKind.Rain && d.PrecipitationMm >= HeavyRainMm);
                Add(ForecastWarningKind.Wind, d.WindSpeed >= StrongWind);

                void Add(ForecastWarningKind kind, bool applies)
                {
                    if (applies && seen.Add(kind)) list.Add(new ForecastWarning(kind, Math.Max(0, inHours)));
                }
            }

            return list;
        }
    }
}
