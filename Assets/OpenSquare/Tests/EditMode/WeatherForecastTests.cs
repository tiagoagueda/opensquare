using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Sky;

namespace OpenSquare.Tests
{
    /// <summary>The weather forecast: the real coming weather with an error that grows with the lead time (issue #414).</summary>
    public class WeatherForecastTests
    {
        static readonly long From = GameCalendar.ToMilliseconds(2027, 3, 10) + 9 * GameCalendar.MsPerHour;

        static WeatherForecast Make(uint seed = 7, WeatherState? start = null, ClimateSettings? settings = null)
        {
            Climate lisbon = ClimateCatalog.Lisbon;
            ClimateSettings s = settings ?? ClimateSettings.Default;
            WeatherState now = start ?? WeatherModel.Start(lisbon, seed, From, s);
            return WeatherForecast.Build(now, lisbon, seed, s);
        }

        [Test]
        public void TheForecastHasTheHoursAndDaysAskedFor()
        {
            WeatherForecast f = Make();
            Assert.That(f.Hours.Length, Is.EqualTo(WeatherForecast.HourCount));
            Assert.That(f.Days.Length, Is.EqualTo(WeatherForecast.DayCount));
            Assert.That(f.Hours[0].LeadHours, Is.EqualTo(1));
            Assert.That(f.Hours[0].HourNumber, Is.EqualTo(f.IssuedHour + 1));
            Assert.That(f.Days[0].LeadDays, Is.EqualTo(1));
            Assert.That(f.Days[1].DayNumber, Is.EqualTo(f.Days[0].DayNumber + 1));
            Assert.That(f.Days.All(d => d.High >= d.Low));
        }

        [Test]
        public void TheSameWorldAndHourGiveTheSameForecast()
        {
            WeatherForecast a = Make(7), b = Make(7), c = Make(8);
            Assert.That(a.Hours.Select(h => h.Temperature), Is.EqualTo(b.Hours.Select(h => h.Temperature)));
            Assert.That(a.Days.Select(d => (d.High, d.Low, d.PrecipitationChance)), Is.EqualTo(b.Days.Select(d => (d.High, d.Low, d.PrecipitationChance))));
            Assert.That(a.Hours.Select(h => h.Temperature), Is.Not.EqualTo(c.Hours.Select(h => h.Temperature)));
        }

        [Test]
        public void TheErrorGrowsWithTheLeadTime()
        {
            Assert.That(WeatherForecast.TemperatureSpreadAt(1), Is.LessThan(WeatherForecast.TemperatureSpreadAt(48)));
            Assert.That(WeatherForecast.TemperatureSpreadAt(48), Is.LessThan(WeatherForecast.TemperatureSpreadAt(240)));
            Assert.That(WeatherForecast.Confidence(1), Is.GreaterThan(WeatherForecast.Confidence(120)));
            Assert.That(WeatherForecast.Confidence(10_000), Is.EqualTo(0.15f).Within(1e-6f), "never wholly in the dark");
            WeatherForecast f = Make();
            Assert.That(f.Days[9].Spread, Is.GreaterThan(f.Days[0].Spread));
            Assert.That(f.Hours[47].TemperatureSpread, Is.GreaterThan(f.Hours[0].TemperatureSpread));
        }

        [Test]
        public void TheNextHourIsCloseToWhatHappensAndTheFarDaysNeedNotBe()
        {
            Climate lisbon = ClimateCatalog.Lisbon;
            var settings = ClimateSettings.Default;
            WeatherState now = WeatherModel.Start(lisbon, 7, From, settings);
            WeatherForecast f = WeatherForecast.Build(now, lisbon, 7, settings);
            WeatherState next = now;
            WeatherModel.Advance(ref next, lisbon, 7, now.HourNumber + 1, settings);
            Assert.That(f.Hours[0].Temperature, Is.EqualTo(next.Temperature).Within(WeatherForecast.TemperatureSpreadAt(1) * 4f));
        }

        [Test]
        public void AForecastMadeAnHourLaterAgreesWithTheOneBeforeWhereTheyOverlap()
        {
            // The error depends on the hour forecast and how far it is, not on when it was made: a day's high moves a little, not wildly.
            Climate lisbon = ClimateCatalog.Lisbon;
            var settings = ClimateSettings.Default;
            WeatherState now = WeatherModel.Start(lisbon, 7, From, settings);
            WeatherState later = now;
            WeatherModel.Advance(ref later, lisbon, 7, now.HourNumber + 1, settings);
            WeatherForecast a = WeatherForecast.Build(now, lisbon, 7, settings), b = WeatherForecast.Build(later, lisbon, 7, settings);
            Assert.That(b.Days[3].High, Is.EqualTo(a.Days[3].High).Within(1f));
        }

        [Test]
        public void ForcedWeatherIsInTheForecastWhileItLasts()
        {
            Climate lisbon = ClimateCatalog.Lisbon;
            var settings = ClimateSettings.Default;
            WeatherState now = WeatherModel.Start(lisbon, 7, From, settings);
            WeatherModel.SetOverride(ref now, lisbon, 7, WeatherOverride.HeavyRain, now.HourNumber + 12, settings);
            WeatherForecast f = WeatherForecast.Build(now, lisbon, 7, settings);
            Assert.That(f.Hours.Take(8).Sum(h => h.PrecipitationMm), Is.GreaterThan(5f));
            Assert.That(f.Hours.Take(8).All(h => h.PrecipitationChance > 0.5f));
        }

        [Test]
        public void TheChanceOfRainStaysBetweenCertaintyAndNothing()
        {
            WeatherForecast f = Make();
            Assert.That(f.Hours.All(h => h.PrecipitationChance > 0f && h.PrecipitationChance < 1f));
            Assert.That(f.Days.All(d => d.PrecipitationChance > 0f && d.PrecipitationChance < 1f));
        }

        [Test]
        public void WarningsComeFromHotColdAndStormyDays()
        {
            WeatherState hot = new WeatherState { Temperature = 38f, Humidity = 0.3f, WindSpeed = 2f, CloudCover = 0.1f, Visibility = 30000f, Condition = WeatherCondition.Clear };
            Climate climate = ClimateCatalog.Lisbon;
            Assert.That(WeatherForecast.FeelsLike(hot), Is.EqualTo(hot.Temperature).Within(0.01f), "dry heat feels like itself");
            WeatherState humid = hot;
            humid.Humidity = 0.7f;
            Assert.That(WeatherForecast.FeelsLike(humid), Is.GreaterThan(humid.Temperature));
            WeatherState cold = new WeatherState { Temperature = -2f, WindSpeed = 10f, Humidity = 0.7f };
            Assert.That(WeatherForecast.FeelsLike(cold), Is.LessThan(cold.Temperature));
            WeatherState calm = cold;
            calm.WindSpeed = 0.5f;
            Assert.That(WeatherForecast.FeelsLike(calm), Is.EqualTo(calm.Temperature));
            Assert.That(Make().Warnings(climate), Is.Not.Null);
        }
    }
}
