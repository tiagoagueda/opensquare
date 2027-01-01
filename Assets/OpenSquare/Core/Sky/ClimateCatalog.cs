using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Sky
{
    /// <summary>
    /// Picks a map's climate from its place. Maps near one of the shipped
    /// stations get that station's normals (rounded from the published
    /// 1981-2010 IPMA normals for Portugal); everywhere else on land gets the
    /// normals of the shipped world grid at the map's own height
    /// (<see cref="WorldClimate"/>, issue #1819), and only far out at sea and
    /// in Antarctica a generic climate built from the latitude. Invented maps have no place: the
    /// player picks a climate type for them (<see cref="Types"/>, issue #595),
    /// Mediterranean unless they choose another.
    /// </summary>
    public static class ClimateCatalog
    {
        /// <summary>How far a map may be from a station and still use its normals, km: beyond, the world grid's half-degree cells are nearer.</summary>
        public const double StationRadiusKm = 40.0;

        /// <summary>The source recorded for a <see cref="Generic"/> climate; maps made before the world grid have it for most of the world.</summary>
        public const string GenericSource = "Generic climate from the latitude";

        /// <summary>Where invented maps are, for the sky and the climate: Lisbon.</summary>
        public const double DefaultLatitude = 38.7223;
        public const double DefaultLongitude = -9.1393;

        internal sealed class WeatherStation
        {
            public string Name;
            public double Latitude, Longitude;
            public float Height;
            public float[] Mean, Range, Precip, Wet, Fog, Thunder, Wind, WindFrom;
        }

        static readonly WeatherStation[] s_Stations =
        {
            new WeatherStation
            {
                Name = "Lisboa", Latitude = 38.72, Longitude = -9.15, Height = 77,
                Mean = new[] { 11.6f, 12.6f, 14.9f, 15.9f, 18.3f, 21.4f, 23.3f, 23.8f, 22.4f, 19.3f, 15.4f, 12.8f },
                Range = new[] { 6.5f, 6.9f, 7.8f, 7.9f, 8.4f, 9.0f, 9.4f, 9.5f, 8.6f, 7.2f, 6.3f, 5.6f },
                Precip = new[] { 100f, 90f, 55f, 65f, 52f, 14f, 4f, 6f, 33f, 98f, 113f, 127f },
                Wet = new[] { 10.1f, 9.0f, 7.7f, 8.9f, 6.0f, 2.5f, 0.9f, 1.3f, 3.8f, 8.4f, 9.6f, 10.9f },
                Fog = new[] { 2.5f, 2f, 1.5f, 1f, 1f, 1f, 1f, 1f, 1.5f, 2f, 2.5f, 3f },
                Thunder = new[] { 1f, 0.8f, 0.8f, 1f, 1f, 0.5f, 0.3f, 0.3f, 1f, 1.5f, 1.5f, 1f },
                Wind = new[] { 4.1f, 4.2f, 4.3f, 4.4f, 4.6f, 4.8f, 5.1f, 4.9f, 4.2f, 3.9f, 3.9f, 4.0f },
                WindFrom = new[] { 0f, 330f, 330f, 330f, 340f, 345f, 350f, 350f, 340f, 300f, 270f, 0f },
            },
            new WeatherStation
            {
                Name = "Porto", Latitude = 41.15, Longitude = -8.60, Height = 93,
                Mean = new[] { 9.6f, 10.6f, 12.6f, 13.6f, 15.9f, 18.6f, 20.3f, 20.4f, 19.2f, 16.5f, 12.8f, 10.9f },
                Range = new[] { 7.5f, 7.8f, 8.4f, 8.2f, 8.4f, 8.8f, 9.3f, 9.5f, 9.1f, 8.2f, 7.4f, 7.0f },
                Precip = new[] { 158f, 118f, 90f, 113f, 90f, 40f, 18f, 25f, 72f, 150f, 165f, 200f },
                Wet = new[] { 14f, 12f, 11f, 12f, 10f, 5f, 3f, 4f, 7f, 12f, 13f, 15f },
                Fog = new[] { 4f, 3f, 2f, 2f, 2f, 3f, 4f, 4f, 4f, 4f, 3f, 4f },
                Thunder = new[] { 1f, 1f, 1f, 1f, 1.2f, 0.8f, 0.5f, 0.5f, 1f, 1.5f, 1.5f, 1f },
                Wind = new[] { 3.8f, 3.9f, 3.9f, 3.8f, 3.7f, 3.6f, 3.7f, 3.5f, 3.2f, 3.4f, 3.6f, 3.9f },
                WindFrom = new[] { 120f, 150f, 330f, 330f, 330f, 330f, 330f, 330f, 330f, 150f, 120f, 120f },
            },
            new WeatherStation
            {
                Name = "Faro", Latitude = 37.02, Longitude = -7.97, Height = 8,
                Mean = new[] { 12.1f, 12.9f, 14.8f, 16.1f, 18.6f, 21.7f, 24.3f, 24.5f, 22.6f, 19.6f, 15.8f, 13.3f },
                Range = new[] { 8.4f, 8.4f, 8.6f, 8.5f, 8.4f, 8.6f, 8.8f, 8.7f, 8.3f, 8.1f, 8.2f, 8.2f },
                Precip = new[] { 55f, 50f, 35f, 35f, 20f, 7f, 1f, 3f, 12f, 50f, 80f, 85f },
                Wet = new[] { 6f, 6f, 5f, 5f, 3f, 1f, 0.3f, 0.5f, 2f, 5f, 7f, 7f },
                Fog = new[] { 1f, 1f, 1f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 1f, 1f, 1f },
                Thunder = new[] { 0.8f, 0.7f, 0.7f, 0.7f, 0.6f, 0.3f, 0.2f, 0.3f, 1f, 1.3f, 1.3f, 1f },
                Wind = new[] { 3.9f, 4.1f, 4.2f, 4.2f, 4.1f, 4.1f, 4.1f, 4.0f, 3.8f, 3.7f, 3.8f, 3.9f },
                WindFrom = new[] { 30f, 270f, 250f, 240f, 240f, 240f, 240f, 240f, 250f, 60f, 30f, 30f },
            },
            new WeatherStation
            {
                Name = "Bragança", Latitude = 41.80, Longitude = -6.73, Height = 690,
                Mean = new[] { 4.4f, 6.0f, 8.7f, 10.3f, 13.9f, 18.4f, 21.6f, 21.2f, 17.8f, 12.7f, 7.8f, 5.3f },
                Range = new[] { 8.9f, 10.6f, 12.6f, 12.9f, 14.0f, 15.8f, 17.2f, 17.0f, 15.2f, 11.9f, 9.6f, 8.4f },
                Precip = new[] { 100f, 80f, 60f, 70f, 65f, 35f, 15f, 20f, 40f, 90f, 105f, 115f },
                Wet = new[] { 11f, 9f, 8f, 10f, 9f, 5f, 2f, 3f, 6f, 10f, 11f, 12f },
                Fog = new[] { 6f, 3f, 1f, 1f, 0.5f, 0.3f, 0.2f, 0.3f, 1f, 3f, 5f, 7f },
                Thunder = new[] { 0.2f, 0.3f, 0.6f, 1.5f, 3f, 3f, 2f, 2f, 1.5f, 0.7f, 0.2f, 0.2f },
                Wind = new[] { 2.8f, 3.0f, 3.1f, 3.1f, 2.9f, 2.8f, 2.8f, 2.7f, 2.5f, 2.6f, 2.7f, 2.8f },
                WindFrom = new[] { 250f, 250f, 250f, 270f, 270f, 270f, 270f, 270f, 270f, 250f, 250f, 250f },
            },
            new WeatherStation
            {
                Name = "Funchal", Latitude = 32.65, Longitude = -16.91, Height = 58,
                Mean = new[] { 16.1f, 15.9f, 16.5f, 16.9f, 18.2f, 20.0f, 21.6f, 22.7f, 22.6f, 21.2f, 18.9f, 17.3f },
                Range = new[] { 6.0f, 6.0f, 6.0f, 5.8f, 5.6f, 5.4f, 5.6f, 5.8f, 6.0f, 6.0f, 6.0f, 6.0f },
                Precip = new[] { 95f, 75f, 65f, 35f, 18f, 6f, 2f, 3f, 25f, 85f, 100f, 105f },
                Wet = new[] { 8f, 7f, 7f, 5f, 3f, 1f, 0.5f, 0.5f, 3f, 7f, 8f, 9f },
                Fog = new[] { 0.3f, 0.3f, 0.3f, 0.3f, 0.3f, 0.3f, 0.3f, 0.3f, 0.3f, 0.3f, 0.3f, 0.3f },
                Thunder = new[] { 0.8f, 0.6f, 0.6f, 0.3f, 0.2f, 0.1f, 0.1f, 0.1f, 0.4f, 0.8f, 1f, 1f },
                Wind = new[] { 3.4f, 3.5f, 3.6f, 3.6f, 3.6f, 3.6f, 3.6f, 3.5f, 3.3f, 3.2f, 3.3f, 3.4f },
                WindFrom = new[] { 270f, 270f, 300f, 330f, 330f, 340f, 340f, 340f, 330f, 300f, 270f, 270f },
            },
            new WeatherStation
            {
                Name = "Ponta Delgada", Latitude = 37.74, Longitude = -25.68, Height = 35,
                Mean = new[] { 14.4f, 14.0f, 14.3f, 14.9f, 16.3f, 18.4f, 20.6f, 21.9f, 21.1f, 19.2f, 17.0f, 15.4f },
                Range = new[] { 5.2f, 5.2f, 5.2f, 5.3f, 5.3f, 5.3f, 5.4f, 5.6f, 5.5f, 5.3f, 5.2f, 5.1f },
                Precip = new[] { 105f, 95f, 90f, 60f, 50f, 35f, 25f, 35f, 75f, 105f, 115f, 110f },
                Wet = new[] { 15f, 13f, 13f, 10f, 9f, 6f, 5f, 6f, 9f, 13f, 14f, 15f },
                Fog = new[] { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f },
                Thunder = new[] { 1.5f, 1.2f, 1f, 0.5f, 0.3f, 0.2f, 0.2f, 0.3f, 0.6f, 1f, 1.5f, 1.5f },
                Wind = new[] { 6.0f, 6.0f, 5.8f, 5.3f, 4.8f, 4.3f, 4.0f, 4.0f, 4.5f, 5.2f, 5.7f, 6.0f },
                WindFrom = new[] { 250f, 250f, 250f, 250f, 30f, 30f, 30f, 30f, 30f, 250f, 250f, 250f },
            },
        };

        /// <summary>
        /// A kind of climate a player picks for an invented map (issue #595),
        /// roughly a Köppen group, named for anyone anywhere rather than by a
        /// weather station: its id (stored in map.json), its English name and
        /// one line on its character (both translated where shown).
        /// </summary>
        public sealed class ClimateType
        {
            public string Id;
            public string Name;
            public string Description;
            internal WeatherStation Normals;
        }

        static WeatherStation StationNamed(string name) => Array.Find(s_Stations, s => s.Name == name);

        // Representative stations for the climates Portugal has none of: approximate 1991-2020
        // normals, rounded. They are only the types' data, never picked by place.
        static readonly WeatherStation s_Continental = new WeatherStation
        {
            Name = "continental", Height = 106,   // as Warsaw
            Mean = new[] { -1.5f, -0.5f, 3.0f, 9.0f, 14.3f, 17.6f, 19.6f, 18.9f, 14.0f, 8.7f, 3.9f, 0.1f },
            Range = new[] { 6.0f, 7.0f, 8.5f, 11.0f, 12.0f, 12.0f, 12.0f, 12.0f, 11.0f, 9.0f, 6.0f, 5.5f },
            Precip = new[] { 33f, 28f, 34f, 32f, 58f, 63f, 83f, 62f, 47f, 37f, 38f, 38f },
            Wet = new[] { 9f, 8f, 8f, 7f, 9f, 9f, 10f, 8f, 7f, 7f, 9f, 9f },
            Fog = new[] { 4f, 3f, 2f, 1f, 1f, 1f, 1f, 1.5f, 3f, 5f, 5f, 5f },
            Thunder = new[] { 0f, 0.1f, 0.3f, 1f, 4f, 6f, 7f, 5f, 2f, 0.3f, 0.1f, 0f },
            Wind = new[] { 4.0f, 4.0f, 4.0f, 3.6f, 3.2f, 3.0f, 3.0f, 2.9f, 3.1f, 3.4f, 3.8f, 4.0f },
            WindFrom = new[] { 270f, 270f, 270f, 270f, 290f, 290f, 290f, 270f, 260f, 250f, 250f, 260f },
        };

        static readonly WeatherStation s_Subarctic = new WeatherStation
        {
            Name = "subarctic", Height = 15,   // as Oulu
            Mean = new[] { -9.6f, -9.4f, -5.6f, 0.5f, 7.0f, 13.3f, 16.4f, 14.0f, 8.9f, 3.0f, -2.7f, -6.9f },
            Range = new[] { 6.5f, 7.0f, 8.5f, 8.5f, 9.5f, 9.5f, 9.0f, 8.5f, 7.5f, 5.5f, 5.0f, 6.0f },
            Precip = new[] { 31f, 26f, 26f, 25f, 32f, 50f, 69f, 67f, 53f, 47f, 41f, 33f },
            Wet = new[] { 10f, 8f, 8f, 6f, 7f, 8f, 10f, 11f, 10f, 11f, 11f, 11f },
            Fog = new[] { 2f, 2f, 2f, 2f, 2f, 1f, 1f, 2f, 3f, 3f, 3f, 2f },
            Thunder = new[] { 0f, 0f, 0f, 0.1f, 0.5f, 2f, 3f, 2f, 0.5f, 0f, 0f, 0f },
            Wind = new[] { 3.8f, 3.6f, 3.5f, 3.4f, 3.4f, 3.4f, 3.2f, 3.2f, 3.5f, 3.8f, 3.8f, 3.8f },
            WindFrom = new[] { 180f, 180f, 200f, 200f, 220f, 240f, 240f, 220f, 200f, 190f, 180f, 180f },
        };

        static readonly WeatherStation s_Tropical = new WeatherStation
        {
            Name = "tropical", Height = 4,   // as Bangkok: a wet monsoon season and a dry one
            Mean = new[] { 27.0f, 28.0f, 29.3f, 30.3f, 30.0f, 29.5f, 29.0f, 28.8f, 28.4f, 28.1f, 27.6f, 26.5f },
            Range = new[] { 10.0f, 9.5f, 8.5f, 8.0f, 8.0f, 7.5f, 7.5f, 7.5f, 7.0f, 7.0f, 8.5f, 10.0f },
            Precip = new[] { 13f, 20f, 42f, 91f, 248f, 236f, 218f, 252f, 350f, 289f, 48f, 10f },
            Wet = new[] { 1f, 2f, 3f, 6f, 16f, 16f, 17f, 19f, 21f, 17f, 5f, 1f },
            Fog = new[] { 1f, 0.5f, 0.3f, 0.1f, 0f, 0f, 0f, 0f, 0f, 0.1f, 0.5f, 1f },
            Thunder = new[] { 0.5f, 1f, 3f, 7f, 14f, 12f, 11f, 12f, 15f, 11f, 3f, 0.5f },
            Wind = new[] { 2.6f, 2.8f, 3.0f, 3.0f, 2.8f, 2.8f, 2.8f, 2.6f, 2.2f, 2.2f, 2.6f, 2.8f },
            WindFrom = new[] { 45f, 180f, 180f, 180f, 225f, 225f, 225f, 225f, 225f, 45f, 45f, 45f },
        };

        static readonly WeatherStation s_Desert = new WeatherStation
        {
            Name = "desert", Height = 612,   // as Riyadh
            Mean = new[] { 14.5f, 17.0f, 21.4f, 26.9f, 32.2f, 34.6f, 35.7f, 35.5f, 32.6f, 27.4f, 20.8f, 16.0f },
            Range = new[] { 13.0f, 13.5f, 13.5f, 13.5f, 14.0f, 14.5f, 14.5f, 14.5f, 14.5f, 14.5f, 13.5f, 13.0f },
            Precip = new[] { 12f, 8f, 22f, 27f, 6f, 0f, 0f, 0f, 0f, 1f, 11f, 12f },
            Wet = new[] { 2f, 1f, 3f, 4f, 1f, 0f, 0f, 0f, 0f, 0.2f, 1f, 2f },
            Fog = new[] { 0.1f, 0.1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.1f, 0.2f },
            Thunder = new[] { 0.3f, 0.5f, 2f, 2.5f, 0.5f, 0f, 0f, 0f, 0f, 0.1f, 0.5f, 0.3f },
            Wind = new[] { 3.6f, 3.9f, 4.2f, 4.2f, 4.0f, 4.6f, 4.6f, 4.2f, 3.6f, 3.2f, 3.3f, 3.5f },
            WindFrom = new[] { 350f, 350f, 350f, 350f, 350f, 330f, 330f, 340f, 350f, 350f, 350f, 350f },
        };

        static ClimateType[] s_Types;

        /// <summary>The climate types an invented map may have, in the order the new-game page offers them.</summary>
        public static IReadOnlyList<ClimateType> Types => s_Types ??= new[]
        {
            // TRANSLATORS: A name or label in the climate catalog. Short text: keep the translation short too
            new ClimateType { Id = "temperate", Name = Translations.Mark("Temperate"), Normals = StationNamed("Porto"),
                Description = Translations.Mark("Mild all year; rain in every season, most of it in winter.") },
            // TRANSLATORS: A name or label in the climate catalog. Short text: keep the translation short too
            new ClimateType { Id = "mediterranean", Name = Translations.Mark("Mediterranean"), Normals = StationNamed("Lisboa"),
                Description = Translations.Mark("Mild, wet winters; warm, dry summers.") },
            // TRANSLATORS: A name or label in the climate catalog. Short text: keep the translation short too
            new ClimateType { Id = "subtropical", Name = Translations.Mark("Subtropical"), Normals = StationNamed("Funchal"),
                Description = Translations.Mark("Warm all year, the seasons hardly differ; dry summers.") },
            // TRANSLATORS: A name or label in the climate catalog. Short text: keep the translation short too
            new ClimateType { Id = "continental", Name = Translations.Mark("Continental"), Normals = s_Continental,
                Description = Translations.Mark("Cold, snowy winters; warm summers with thunderstorms.") },
            // TRANSLATORS: A name or label in the climate catalog. Short text: keep the translation short too
            new ClimateType { Id = "subarctic", Name = Translations.Mark("Subarctic"), Normals = s_Subarctic,
                Description = Translations.Mark("Long, freezing winters with snow; short, mild summers.") },
            // TRANSLATORS: A name or label in the climate catalog. Short text: keep the translation short too
            new ClimateType { Id = "tropical", Name = Translations.Mark("Tropical"), Normals = s_Tropical,
                Description = Translations.Mark("Hot all year; a long rainy season and a dry one.") },
            // TRANSLATORS: A name or label in the climate catalog. Short text: keep the translation short too
            new ClimateType { Id = "desert", Name = Translations.Mark("Desert"), Normals = s_Desert,
                Description = Translations.Mark("Hot and almost rainless; mild winters.") },
        };

        /// <summary>The type an invented map has unless the player picks another.</summary>
        public const string DefaultTypeId = "mediterranean";

        /// <summary>A climate type by its id, or null.</summary>
        public static ClimateType Type(string id)
        {
            foreach (ClimateType t in Types)
            {
                if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) return t;
            }

            return null;
        }

        /// <summary>A climate type's normals, named by its id (as map.json stores it), or null.</summary>
        public static Climate OfType(string id)
        {
            ClimateType t = Type(id);
            if (t == null) return null;
            Climate c = FromStation(t.Normals);
            c.Name = t.Id;
            return c;
        }

        /// <summary>The climate of a place. NaN latitude or longitude (an invented map) means Lisbon.</summary>
        public static Climate ForPlace(double latitude, double longitude) => ForPlace(latitude, longitude, out _);

        /// <summary>
        /// The climate of a place, and where its normals come from (for the
        /// map's climate file). <paramref name="height"/> is the mean height of
        /// the map's land: the world grid's normals are brought to it, so a city
        /// in a valley or on a plateau has its own air and not its cell's. NaN
        /// leaves them at the grid's heights. A station's are its own.
        /// </summary>
        public static Climate ForPlace(double latitude, double longitude, out string source, double height = double.NaN)
        {
            if (double.IsNaN(latitude) || double.IsNaN(longitude))
            {
                latitude = DefaultLatitude;
                longitude = DefaultLongitude;
            }

            WeatherStation station = Nearest(latitude, longitude, out double km);
            if (station != null)
            {
                source = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Weather station {0}, {1:0} km away: IPMA 1981-2010 normals, rounded", station.Name, km);
                return FromStation(station);
            }

            Climate grid = WorldClimate.Shipped?.ClimateAt(latitude, longitude, height);
            source = grid != null ? WorldClimate.ClimateSource : GenericSource;
            return grid ?? Generic(latitude);
        }

        /// <summary>Whether a climate file's values are those of <see cref="Generic"/>, untouched since the game wrote them.</summary>
        public static bool IsGeneric(Climate climate, double latitude) => ClimateFile.Write(climate) == ClimateFile.Write(Generic(latitude));

        /// <summary>The shipped weather stations' names (real places, picked by a real map's location; older maps store one).</summary>
        public static string[] WeatherStationNames
        {
            get
            {
                var names = new string[s_Stations.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    names[i] = s_Stations[i].Name;
                }

                return names;
            }
        }

        /// <summary>
        /// The climate a map uses: its own climate file's when it has one, else
        /// the named station's (a generated map's chosen climate), else its
        /// place's (<see cref="ForPlace(double, double)"/>).
        /// </summary>
        public static Climate ForMap(Climate fromFile, string stationName, double latitude, double longitude)
        {
            if (fromFile != null)
            {
                return fromFile;
            }

            Climate named = string.IsNullOrEmpty(stationName) ? null : Named(stationName);
            return named ?? ForPlace(latitude, longitude);
        }

        /// <summary>The nearest station within the radius (and its distance), or null.</summary>
        static WeatherStation Nearest(double latitude, double longitude, out double bestKm)
        {
            WeatherStation best = null;
            bestKm = StationRadiusKm;
            foreach (WeatherStation s in s_Stations)
            {
                double km = DistanceKm(latitude, longitude, s.Latitude, s.Longitude);
                if (km <= bestKm)
                {
                    best = s;
                    bestKm = km;
                }
            }

            return best;
        }

        /// <summary>
        /// A climate by the name a map stores: a climate type's id
        /// ("mediterranean", issue #595), or a shipped station's name, as maps
        /// and saves made before the types name theirs ("Funchal"). Null when
        /// neither.
        /// </summary>
        public static Climate Named(string name)
        {
            foreach (WeatherStation s in s_Stations)
            {
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return FromStation(s);
                }
            }

            return OfType(name);
        }

        public static Climate Lisbon => Named("Lisboa");

        static Climate FromStation(WeatherStation s) => new Climate
        {
            Name = s.Name,
            StationHeight = s.Height,
            MeanTemperature = (float[])s.Mean.Clone(),
            DailyRange = (float[])s.Range.Clone(),
            Precipitation = (float[])s.Precip.Clone(),
            WetDays = (float[])s.Wet.Clone(),
            FogDays = (float[])s.Fog.Clone(),
            ThunderDays = (float[])s.Thunder.Clone(),
            WindSpeed = (float[])s.Wind.Clone(),
            WindFrom = (float[])s.WindFrom.Clone(),
        };

        /// <summary>
        /// A rough climate from latitude alone: warmer towards the equator,
        /// stronger seasons towards the poles, wetter winters in the middle
        /// latitudes, a summer rainy season in the tropics. For the places the
        /// world grid leaves out.
        /// </summary>
        public static Climate Generic(double latitude)
        {
            double lat = Math.Abs(latitude);
            bool south = latitude < 0;
            float annual = (float)(28.0 - 0.45 * Math.Max(0.0, lat - 15.0));
            float amplitude = (float)Math.Min(18.0, 0.5 + 0.18 * lat);
            bool tropics = lat < 23.5;
            float annualRain = tropics ? 1500f : lat < 35 ? 500f : lat < 60 ? 800f : 550f;

            var c = new Climate
            {
                Name = $"Generic, {lat:0}° {(south ? "S" : "N")}",
                StationHeight = 0f,
            };

            for (int i = 0; i < 12; i++)
            {
                // Coldest in mid January (mid July in the south), warmest half a year later.
                double season = -Math.Cos(2.0 * Math.PI * (i - 0.4) / 12.0); // -1 winter, +1 summer
                if (south)
                {
                    season = -season;
                }

                c.MeanTemperature[i] = annual + amplitude * (float)season;
                c.DailyRange[i] = 8f + 2f * (float)season;

                // Middle latitudes: wet winters. Tropics: wet summers.
                double share = tropics ? 1.0 + 0.8 * season : 1.0 - 0.35 * season;
                c.Precipitation[i] = annualRain / 12f * (float)share;
                c.WetDays[i] = Math.Max(0.5f, Math.Min(25f, c.Precipitation[i] / (tropics ? 9f : 7f)));
                c.FogDays[i] = (float)(2.0 - 1.0 * season);
                c.ThunderDays[i] = (float)(tropics ? 4.0 + 3.0 * season : Math.Max(0.1, 1.0 + 1.5 * season));
                c.WindSpeed[i] = (float)(4.0 - 0.5 * season);
                c.WindFrom[i] = lat < 30 ? (south ? 135f : 45f) : lat < 60 ? 260f : 90f;
            }

            return c;
        }

        /// <summary>Great-circle distance, km.</summary>
        public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
        {
            double p1 = Astronomy.Rad(lat1), p2 = Astronomy.Rad(lat2);
            double dp = p2 - p1, dl = Astronomy.Rad(lon2 - lon1);
            double a = Math.Sin(dp / 2) * Math.Sin(dp / 2) + Math.Cos(p1) * Math.Cos(p2) * Math.Sin(dl / 2) * Math.Sin(dl / 2);
            return 6371.0 * 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }
    }
}
