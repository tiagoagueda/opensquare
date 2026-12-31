using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Sky;

namespace OpenSquare.Tests
{
    /// <summary>Per-map climate files and real time zones (issue #341). Pure: runs in .NET too.</summary>
    public class MapClimateTests
    {
        static long Local(int y, int mo, int d, int h = 0) => GameCalendar.ToMilliseconds(y, mo, d, h, 0);

        [TestCase(38.72, -9.14, "Europe/Lisbon", 0)]
        [TestCase(41.15, -8.61, "Europe/Lisbon", 0)]
        [TestCase(41.81, -6.76, "Europe/Lisbon", 0)] // Bragança, east of 7° W
        [TestCase(38.88, -6.97, "Europe/Madrid", 60)] // Badajoz, across the border from Elvas
        [TestCase(37.74, -25.68, "Atlantic/Azores", -60)]
        [TestCase(32.65, -16.91, "Atlantic/Madeira", 0)]
        [TestCase(28.12, -15.43, "Atlantic/Canary", 0)]
        [TestCase(40.42, -3.70, "Europe/Madrid", 60)]
        [TestCase(41.39, 2.17, "Europe/Madrid", 60)]
        [TestCase(48.86, 2.35, "Europe/Paris", 60)]
        [TestCase(50.95, 1.86, "Europe/Paris", 60)] // Calais, not Britain
        [TestCase(51.51, -0.13, "Europe/London", 0)]
        [TestCase(51.13, 1.31, "Europe/London", 0)] // Dover
        [TestCase(49.45, -2.54, "Europe/London", 0)] // Guernsey
        [TestCase(53.35, -6.26, "Europe/Dublin", 0)]
        [TestCase(54.60, -5.93, "Europe/London", 0)] // Belfast
        [TestCase(41.90, 12.50, "Europe/Rome", 60)]
        [TestCase(52.52, 13.40, "CET", 60)]
        [TestCase(52.23, 21.01, "Europe/Warsaw", 60)]
        [TestCase(55.68, 12.57, "Europe/Copenhagen", 60)]
        [TestCase(59.33, 18.07, "Europe/Stockholm", 60)]
        [TestCase(63.83, 20.26, "Europe/Stockholm", 60)] // Umeå, across the gulf from Vaasa
        [TestCase(63.10, 21.62, "Europe/Helsinki", 120)]
        [TestCase(60.17, 24.94, "Europe/Helsinki", 120)]
        [TestCase(59.91, 10.75, "Europe/Oslo", 60)]
        [TestCase(64.15, -21.94, "Atlantic/Reykjavik", 0)]
        [TestCase(59.44, 24.75, "Europe/Tallinn", 120)]
        [TestCase(56.95, 24.11, "Europe/Riga", 120)]
        [TestCase(54.69, 25.28, "Europe/Vilnius", 120)]
        [TestCase(54.71, 20.51, "Europe/Kaliningrad", 120)]
        [TestCase(53.90, 27.56, "Europe/Minsk", 180)]
        [TestCase(50.45, 30.52, "Europe/Kyiv", 120)]
        [TestCase(49.84, 24.03, "Europe/Kyiv", 120)] // Lviv
        [TestCase(46.48, 30.73, "Europe/Kyiv", 120)] // Odesa
        [TestCase(47.01, 28.86, "Europe/Chisinau", 120)]
        [TestCase(44.43, 26.10, "Europe/Bucharest", 120)]
        [TestCase(45.75, 21.23, "Europe/Bucharest", 120)] // Timișoara
        [TestCase(47.53, 21.63, "CET", 60)] // Debrecen
        [TestCase(44.79, 20.45, "CET", 60)] // Belgrade
        [TestCase(42.70, 23.32, "Europe/Sofia", 120)]
        [TestCase(37.98, 23.73, "Europe/Athens", 120)]
        [TestCase(39.62, 19.92, "Europe/Athens", 120)] // Corfu
        [TestCase(41.33, 19.82, "Europe/Tirane", 60)]
        [TestCase(41.00, 28.98, "Europe/Istanbul", 180)]
        [TestCase(38.42, 27.14, "Europe/Istanbul", 180)] // Izmir
        [TestCase(35.17, 33.36, "Asia/Nicosia", 120)]
        [TestCase(41.72, 44.79, "Asia/Tbilisi", 240)]
        [TestCase(55.76, 37.62, "Europe/Moscow", 180)]
        [TestCase(59.94, 30.31, "Europe/Moscow", 180)]
        [TestCase(35.90, 14.51, "CET", 60)] // Valletta
        [TestCase(33.57, -7.59, "Africa/Casablanca", 0)] // UTC again since September 2026
        [TestCase(40.71, -74.01, "America/New_York", -300)]
        [TestCase(33.45, -112.07, "America/Phoenix", -420)]
        [TestCase(34.05, -118.24, "America/Los_Angeles", -480)]
        public void RealPlacesGetTheirZone(double lat, double lon, string id, int standardMinutes)
        {
            Assert.That(TimeZones.IdForPlace(lat, lon), Is.EqualTo(id));
            Assert.That(TimeZones.ForPlace(lat, lon).StandardOffsetMinutes, Is.EqualTo(standardMinutes));
        }

        [Test]
        public void SummerTimeFollowsEachZonesRules()
        {
            long winter = Local(2026, 1, 15, 12), summer = Local(2026, 7, 15, 12);
            Assert.That(TimeZones.OffsetMinutes(TimeZones.ForPlace(52.52, 13.40), summer), Is.EqualTo(120), "Berlin in summer");
            Assert.That(TimeZones.OffsetMinutes(TimeZones.ForPlace(37.98, 23.73), summer), Is.EqualTo(180), "Athens in summer");
            Assert.That(TimeZones.OffsetMinutes(TimeZones.ForPlace(41.00, 28.98), winter), Is.EqualTo(180), "Istanbul keeps +3");
            Assert.That(TimeZones.OffsetMinutes(TimeZones.ForPlace(41.00, 28.98), summer), Is.EqualTo(180));
            Assert.That(TimeZones.OffsetMinutes(TimeZones.ForPlace(64.15, -21.94), summer), Is.EqualTo(0), "Iceland has no summer time");
            Assert.That(TimeZones.OffsetMinutes(TimeZones.ForPlace(33.45, -112.07), summer), Is.EqualTo(-420), "Arizona has no summer time");
            Assert.That(TimeZones.OffsetMinutes(TimeZones.ForPlace(40.71, -74.01), summer), Is.EqualTo(-240));

            // The whole EU changes at 01:00 UTC: 03:00 in Athens, 02:00 in Paris, 01:00 in Lisbon, 00:00 in the Azores.
            MapTimeZone athens = TimeZones.ForPlace(37.98, 23.73);
            Assert.That(TimeZones.IsSummerTime(athens, Local(2026, 3, 29, 2) + 59 * GameCalendar.MsPerMinute), Is.False);
            Assert.That(TimeZones.IsSummerTime(athens, Local(2026, 3, 29, 4)), Is.True);
        }

        // The rest of the world (issue #1819): 31 cities, with half hours, both summer times and none. Offsets as in the IANA database 2026f.
        [TestCase(35.68, 139.69, "Asia/Tokyo", 540, 540)]
        [TestCase(37.57, 126.98, "Asia/Seoul", 540, 540)]
        [TestCase(39.90, 116.40, "Asia/Shanghai", 480, 480)]
        [TestCase(43.83, 87.62, "Asia/Shanghai", 480, 480)] // Ürümqi: all of China keeps one official time
        [TestCase(1.35, 103.82, "Asia/Singapore", 480, 480)]
        [TestCase(-6.21, 106.85, "Asia/Jakarta", 420, 420)]
        [TestCase(14.60, 120.98, "Asia/Manila", 480, 480)]
        [TestCase(19.08, 72.88, "Asia/Kolkata", 330, 330)]
        [TestCase(27.72, 85.32, "Asia/Kathmandu", 345, 345)]
        [TestCase(16.84, 96.17, "Asia/Yangon", 390, 390)]
        [TestCase(34.56, 69.21, "Asia/Kabul", 270, 270)]
        [TestCase(35.69, 51.39, "Asia/Tehran", 210, 210)]
        [TestCase(25.20, 55.27, "Asia/Dubai", 240, 240)]
        [TestCase(30.04, 31.24, "Africa/Cairo", 120, 180)]
        [TestCase(6.52, 3.38, "Africa/Lagos", 60, 60)]
        [TestCase(-1.29, 36.82, "Africa/Nairobi", 180, 180)]
        [TestCase(-33.93, 18.42, "Africa/Johannesburg", 120, 120)]
        [TestCase(43.65, -79.38, "America/Toronto", -300, -240)]
        [TestCase(49.90, -97.14, "America/Winnipeg", -300, -300)] // Manitoba stopped changing its clocks in 2026
        [TestCase(50.45, -104.62, "America/Regina", -360, -360)]
        [TestCase(47.56, -52.71, "America/St_Johns", -210, -150)]
        [TestCase(19.43, -99.13, "America/Mexico_City", -360, -360)]
        [TestCase(4.71, -74.07, "America/Bogota", -300, -300)]
        [TestCase(-22.90, -43.20, "America/Sao_Paulo", -180, -180)]
        [TestCase(-34.60, -58.38, "America/Argentina/Buenos_Aires", -180, -180)]
        [TestCase(21.31, -157.86, "Pacific/Honolulu", -600, -600)]
        // Southern summer time: the offset in July is the standard one.
        [TestCase(-33.87, 151.21, "Australia/Sydney", 660, 600)]
        [TestCase(-34.93, 138.60, "Australia/Adelaide", 630, 570)]
        [TestCase(-12.46, 130.84, "Australia/Darwin", 570, 570)]
        [TestCase(-36.85, 174.76, "Pacific/Auckland", 780, 720)]
        [TestCase(-33.45, -70.67, "America/Santiago", -180, -240)]
        public void CitiesOfEveryContinentKeepTheirClocks(double lat, double lon, string id, int january, int july)
        {
            Assert.That(TimeZones.IdForPlace(lat, lon), Is.EqualTo(id));
            MapTimeZone zone = TimeZones.ForPlace(lat, lon);
            Assert.That(TimeZones.OffsetMinutes(zone, Local(2026, 1, 15, 12)), Is.EqualTo(january), id + " in January");
            Assert.That(TimeZones.OffsetMinutes(zone, Local(2026, 7, 15, 12)), Is.EqualTo(july), id + " in July");
            Assert.That(TimeZones.TryFromId(id, out MapTimeZone named), Is.True, "a map can store it");
            Assert.That(named.StandardOffsetMinutes, Is.EqualTo(zone.StandardOffsetMinutes));
            Assert.That(named.Saving, Is.EqualTo(zone.Saving));
        }

        /// <summary>Parts of a country far from it keep their own clocks, and a map that stored the right nautical zone keeps the hour.</summary>
        [TestCase(-20.88, 55.45, "Indian/Reunion", 240)]
        [TestCase(-12.78, 45.23, "Indian/Mayotte", 180)]
        [TestCase(16.24, -61.53, "America/Guadeloupe", -240)]
        [TestCase(14.60, -61.07, "America/Martinique", -240)]
        [TestCase(4.92, -52.31, "America/Cayenne", -180)]
        [TestCase(12.15, -68.27, "America/Kralendijk", -240)] // Bonaire
        [TestCase(17.63, -63.23, "America/Kralendijk", -240)] // Saba
        [TestCase(17.48, -62.98, "America/Kralendijk", -240)] // St Eustatius
        [TestCase(18.40, -75.01, "America/Port-au-Prince", -300)] // Navassa
        [TestCase(-26.47, -105.36, "Pacific/Easter", -360)] // Salas y Gómez
        [TestCase(68.36, -133.72, "America/Inuvik", -360)] // no longer changing its clocks since 2026
        [TestCase(28.12, -15.43, "Atlantic/Canary", 0)]
        [TestCase(37.74, -25.67, "Atlantic/Azores", -60)]
        [TestCase(78.22, 15.65, "Arctic/Longyearbyen", 60)]
        [TestCase(-21.13, -175.20, "Pacific/Tongatapu", 780)]
        public void OverseasPartsKeepTheirOwnClocks(double lat, double lon, string id, int standardMinutes)
        {
            Assert.That(TimeZones.IdForPlace(lat, lon), Is.EqualTo(id));
            Assert.That(TimeZones.ForPlace(lat, lon).StandardOffsetMinutes, Is.EqualTo(standardMinutes));
        }

        [Test]
        public void SouthernSummerTimeRunsOverTheNewYear()
        {
            // Sydney: from the first Sunday of October to the first of April (4 October 2026, 5 April 2026).
            MapTimeZone sydney = TimeZones.ForPlace(-33.87, 151.21);
            Assert.That(TimeZones.IsSummerTime(sydney, Local(2026, 4, 4, 12)), Is.True);
            Assert.That(TimeZones.IsSummerTime(sydney, Local(2026, 4, 5, 12)), Is.False);
            Assert.That(TimeZones.IsSummerTime(sydney, Local(2026, 10, 3, 12)), Is.False);
            Assert.That(TimeZones.IsSummerTime(sydney, Local(2026, 10, 4, 12)), Is.True);
            Assert.That(TimeZones.IsSummerTime(sydney, Local(2026, 12, 31, 23)), Is.True);
            Assert.That(TimeZones.IsSummerTime(sydney, Local(2027, 1, 1, 1)), Is.True);
            // Auckland: from the last Sunday of September (27 September 2026).
            MapTimeZone auckland = TimeZones.ForPlace(-36.85, 174.76);
            Assert.That(TimeZones.IsSummerTime(auckland, Local(2026, 9, 26, 12)), Is.False);
            Assert.That(TimeZones.IsSummerTime(auckland, Local(2026, 9, 27, 12)), Is.True);
        }

        [Test]
        public void AnOldMapsNauticalNameBecomesItsPlacesZone()
        {
            Assert.That(TimeZones.Known("Etc/GMT-9", 35.68, 139.69), Is.EqualTo("Asia/Tokyo"), "a Tokyo map made before the table");
            Assert.That(TimeZones.Known("Etc/GMT-5", 19.08, 72.88), Is.EqualTo("Asia/Kolkata"), "Mumbai was half an hour out");
            Assert.That(TimeZones.Known("Etc/GMT-3", 35.68, 139.69), Is.EqualTo("Etc/GMT-3"), "one a player put there stays");
            Assert.That(TimeZones.Known("Europe/Lisbon", 35.68, 139.69), Is.EqualTo("Europe/Lisbon"));
            Assert.That(TimeZones.Known("Etc/GMT", 0.0, 3.0), Is.EqualTo("Etc/GMT"), "at sea");
            Assert.That(TimeZones.Known(null, 35.68, 139.69), Is.Null);
        }

        [Test]
        public void AtSeaTheNauticalZoneHasAName()
        {
            Assert.That(TimeZones.IdForPlace(30.0, -150.0), Is.EqualTo("Etc/GMT+10"));
            Assert.That(TimeZones.IdForPlace(-40.0, 88.0), Is.EqualTo("Etc/GMT-6"));
            Assert.That(TimeZones.IdForPlace(0.0, 3.0), Is.EqualTo("Etc/GMT"));
            Assert.That(TimeZones.IdForPlace(double.NaN, double.NaN), Is.EqualTo("Etc/UTC"));

            Assert.That(TimeZones.TryFromId("Etc/GMT-9", out MapTimeZone tokyo), Is.True);
            Assert.That(tokyo.StandardOffsetMinutes, Is.EqualTo(540));
            Assert.That(TimeZones.TryFromId("Etc/GMT+3", out MapTimeZone rio), Is.True);
            Assert.That(rio.StandardOffsetMinutes, Is.EqualTo(-180));
            Assert.That(TimeZones.TryFromId("europe/lisbon", out MapTimeZone lisbon), Is.True, "names ignore case");
            Assert.That(lisbon.Saving, Is.EqualTo(DaylightSaving.European));
            Assert.That(TimeZones.TryFromId("Mars/Olympus_Mons", out _), Is.False);
            Assert.That(TimeZones.TryFromId("Etc/GMT+99", out _), Is.False);
            Assert.That(TimeZones.TryFromId(null, out _), Is.False);
        }

        [Test]
        public void AMapsStoredZoneWinsAndAnUnknownOneFallsBackToThePlace()
        {
            // A Lisbon map that says it keeps Azores time keeps Azores time.
            Assert.That(TimeZones.ForMap("Atlantic/Azores", 38.72, -9.14).StandardOffsetMinutes, Is.EqualTo(-60));
            // Older maps (no zone) and zones this version does not know use the place.
            Assert.That(TimeZones.ForMap(null, 37.98, 23.73).StandardOffsetMinutes, Is.EqualTo(120));
            Assert.That(TimeZones.ForMap("Asia/Atlantis", 37.98, 23.73).StandardOffsetMinutes, Is.EqualTo(120));
        }

        [Test]
        public void OffsetsReadAsUtcPlusOrMinus()
        {
            Assert.That(TimeZones.OffsetText(0), Is.EqualTo("UTC"));
            Assert.That(TimeZones.OffsetText(60), Is.EqualTo("UTC+1"));
            Assert.That(TimeZones.OffsetText(-60), Is.EqualTo("UTC-1"));
            Assert.That(TimeZones.OffsetText(330), Is.EqualTo("UTC+5:30"));
        }

        [Test]
        public void SunStaysWhereItIsWhateverTheClock()
        {
            // The calendar is local time: noon on the clock in Madrid is 11:00 UTC in winter, 10:00 in summer,
            // and the sun is where it is at that UTC moment.
            MapTimeZone madrid = TimeZones.ForPlace(40.42, -3.70);
            long summerNoon = Local(2026, 7, 15, 12);
            SkyNow sky = SkyNow.At(summerNoon, 40.42, -3.70, madrid);
            Assert.That(sky.UtcMs, Is.EqualTo(Local(2026, 7, 15, 10)));
            Assert.That(sky.Sun.ElevationDegrees,
                Is.EqualTo(Astronomy.Sun(Local(2026, 7, 15, 10), 40.42, -3.70).ElevationDegrees).Within(1e-9));
            // Solar noon in Madrid is about 14:20 on the summer clock, so the sun is still climbing at 12:00.
            SkyNow later = SkyNow.At(Local(2026, 7, 15, 14), 40.42, -3.70, madrid);
            Assert.That(later.Sun.ElevationDegrees, Is.GreaterThan(sky.Sun.ElevationDegrees));
        }

        [Test]
        public void ClimateFileRoundTripsAStationExactly()
        {
            Climate porto = ClimateCatalog.Named("Porto");
            string text = ClimateFile.Write(porto, "Station Porto");
            Climate read = ClimateFile.Read(text, out string error);
            Assert.That(error, Is.Null);
            Assert.That(read, Is.Not.Null);
            Assert.That(read.Name, Is.EqualTo("Porto"));
            Assert.That(read.StationHeight, Is.EqualTo(porto.StationHeight));
            Assert.That(read.MeanTemperature, Is.EqualTo(porto.MeanTemperature));
            Assert.That(read.DailyRange, Is.EqualTo(porto.DailyRange));
            Assert.That(read.Precipitation, Is.EqualTo(porto.Precipitation));
            Assert.That(read.WetDays, Is.EqualTo(porto.WetDays));
            Assert.That(read.FogDays, Is.EqualTo(porto.FogDays));
            Assert.That(read.ThunderDays, Is.EqualTo(porto.ThunderDays));
            Assert.That(read.WindSpeed, Is.EqualTo(porto.WindSpeed));
            Assert.That(read.WindFrom, Is.EqualTo(porto.WindFrom));

            // Deterministic text: writing what was read gives the same file.
            Assert.That(ClimateFile.Write(read, "Station Porto"), Is.EqualTo(text));
            Assert.That(text, Does.Contain("\"MeanTemperature\": [9.6, 10.6, 12.6"));
        }

        [Test]
        public void GenericClimatesSurviveTheFileToFourDecimals()
        {
            Climate generic = ClimateCatalog.ForPlace(-40.0, -120.0, out string source);
            Assert.That(source, Does.Contain("Generic"));
            Climate read = ClimateFile.Read(ClimateFile.Write(generic, source));
            Assert.That(read, Is.Not.Null);
            for (int m = 0; m < 12; m++)
            {
                Assert.That(read.MeanTemperature[m], Is.EqualTo(generic.MeanTemperature[m]).Within(1e-4f));
                Assert.That(read.Precipitation[m], Is.EqualTo(generic.Precipitation[m]).Within(1e-4f));
            }

            ClimateCatalog.ForPlace(38.75, -9.10, out string near);
            Assert.That(near, Does.StartWith("Weather station Lisboa"));
        }

        [Test]
        public void AnEditedGenericClimateIsNoLongerTheGames()
        {
            foreach (double latitude in new[] { 19.08, -33.87, 52.5, 68.4 })
            {
                Climate read = ClimateFile.Read(ClimateFile.Write(ClimateCatalog.Generic(latitude), ClimateCatalog.GenericSource));
                Assert.That(ClimateCatalog.IsGeneric(read, latitude), Is.True);
                read.Precipitation[6] += 1f;
                Assert.That(ClimateCatalog.IsGeneric(read, latitude), Is.False);
            }
        }

        [Test]
        public void HandEditedFilesAreReadAndBadOnesRefused()
        {
            string twelve = "[1,2,3,4,5,6,7,8,9,10,11,12]";
            string wet = "[1,1,1,1,1,1,1,1,1,1,1,1]";
            string json = "{\r\n  \"Name\": \"Sintra \\\"hills\\\"\", \"Note\": {\"by\": \"me\", \"x\": [true]}, \"StationHeight\": 2.5e2,\n" +
                          $"  \"MeanTemperature\": {twelve}, \"DailyRange\": {twelve}, \"Precipitation\": {twelve}, \"WetDays\": {wet},\n" +
                          $"  \"FogDays\": {wet}, \"ThunderDays\": {wet}, \"WindSpeed\": {twelve}, \"WindFrom\": {twelve}\n}}";
            Climate c = ClimateFile.Read(json, out string error);
            Assert.That(error, Is.Null);
            Assert.That(c.Name, Is.EqualTo("Sintra \"hills\""));
            Assert.That(c.StationHeight, Is.EqualTo(250f));
            Assert.That(c.MeanTemperature[11], Is.EqualTo(12f));

            Assert.That(ClimateFile.Read(json.Replace($"\"WindFrom\": {twelve}", "\"WindFrom\": [1,2]"), out error), Is.Null);
            Assert.That(error, Does.Contain("WindFrom"));
            Assert.That(ClimateFile.Read(json.Replace($"\"WetDays\": {wet}", "\"WetDays\": [40,1,1,1,1,1,1,1,1,1,1,1]"), out error), Is.Null);
            Assert.That(error, Does.Contain("WetDays"));
            Assert.That(ClimateFile.Read("{ \"Version\": 99 }", out error), Is.Null);
            Assert.That(error, Does.Contain("newer"));
            Assert.That(ClimateFile.Read("{ not json", out error), Is.Null);
            Assert.That(error, Is.Not.Null);
            Assert.That(ClimateFile.Read(string.Empty), Is.Null);
        }

        [Test]
        public void AMapsClimateComesFromItsFileThenItsStationThenItsPlace()
        {
            Climate own = ClimateCatalog.Named("Faro");
            own.Name = "My valley";
            Assert.That(ClimateCatalog.ForMap(own, "Porto", 38.72, -9.14).Name, Is.EqualTo("My valley"));
            Assert.That(ClimateCatalog.ForMap(null, "Porto", 38.72, -9.14).Name, Is.EqualTo("Porto"), "a generated map's chosen climate");
            Assert.That(ClimateCatalog.ForMap(null, "Nowhere", 38.72, -9.14).Name, Is.EqualTo("Lisboa"), "an unknown station falls back to the place");
            Assert.That(ClimateCatalog.ForMap(null, null, 41.80, -6.73).Name, Is.EqualTo("Bragança"), "older maps: the nearest station");
            Assert.That(ClimateCatalog.WeatherStationNames, Does.Contain("Funchal"));
        }
    }
}
