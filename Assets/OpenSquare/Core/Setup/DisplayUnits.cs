using System;
using System.Globalization;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Setup
{
    public enum UnitSystem : byte
    {
        Metric,
        Imperial,
    }

    /// <summary>
    /// Turns metric values from the simulation into text in the player's
    /// units and language. The simulation is always metric; imperial is
    /// display only. Numbers follow the language's style (decimal comma in
    /// pt-PT); unit symbols are translatable in the "unit" context, so a
    /// language that writes "км" or "{0}m" can.
    /// </summary>
    public static class DisplayUnits
    {
        public const double MetresPerFoot = 0.3048;
        public const double MetresPerMile = 1609.344;
        public const double SquareMetresPerAcre = 4046.8564224;
        public const double KilometresPerHourPerMph = 1.609344;

        /// <summary>The player's choice; set from the settings screen.</summary>
        public static UnitSystem System { get; set; } = UnitSystem.Metric;

        /// <summary>Context for unit symbols in translation files.</summary>
        public const string UnitContext = "unit";

        static string Unit([Localised(UnitContext)] string englishFormat, double value, string numberFormat) =>
            Translations.TC(UnitContext, englishFormat, value.ToString(numberFormat, Translations.Culture));

        /// <summary>A distance: "850 m" or "12.4 km"; "2,790 ft" or "7.7 mi".</summary>
        public static string Length(double metres, UnitSystem? system = null)
        {
            if ((system ?? System) == UnitSystem.Imperial)
            {
                double feet = metres / MetresPerFoot;
                return Math.Abs(feet) < 5280 * 0.5
                    ? Unit("{0} ft", feet, "#,0")
                    : Unit("{0} mi", metres / MetresPerMile, Math.Abs(metres) < 100 * MetresPerMile ? "#,0.0" : "#,0");
            }

            return Math.Abs(metres) < 1000
                ? Unit("{0} m", metres, "#,0")
                : Unit("{0} km", metres / 1000, Math.Abs(metres) < 100_000 ? "#,0.0" : "#,0");
        }

        /// <summary>A long distance that stays in km or miles, given in metres: "1.25 km" or "0.78 mi".</summary>
        public static string Kilometres(double metres, string numberFormat = "#,0.##", UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} mi", metres / MetresPerMile, numberFormat)
                : Unit("{0} km", metres / 1000, numberFormat);

        /// <summary>The unit a long distance is typed in: "km" or "mi".</summary>
        public static string DistanceSymbol(UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial ? Translations.TC(UnitContext, "mi") : Translations.TC(UnitContext, "km");

        /// <summary>The metres in one of <see cref="DistanceSymbol"/>.</summary>
        public static float DistanceEntryMetres(UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial ? (float)MetresPerMile : 1000f;

        /// <summary>A height or short length, never switching to km or miles: "100 m", "328 ft".</summary>
        public static string Height(double metres, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} ft", metres / MetresPerFoot, "#,0")
                : Unit("{0} m", metres, Math.Abs(metres) < 10 ? "#,0.#" : "#,0");

        /// <summary>A height of the ground above the sea, to a tenth: "12.5 m", "41 ft".</summary>
        public static string Elevation(double metres, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} ft", metres / MetresPerFoot, "#,0.#")
                : Unit("{0} m", metres, "#,0.#");

        /// <summary>The unit a typed height is in: "m" or "ft".</summary>
        public static string HeightSymbol(UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial ? Translations.TC(UnitContext, "ft") : Translations.TC(UnitContext, "m");

        /// <summary>A height as a box to type in shows it: the bare number in the player's unit.</summary>
        public static string HeightEntry(double metres, UnitSystem? system = null) =>
            ((system ?? System) == UnitSystem.Imperial ? metres / MetresPerFoot : metres).ToString("0.##", Translations.Culture);

        /// <summary>
        /// Reads a height typed in the player's unit (metres or feet), with the
        /// language's decimal separator or a point; no thousands separators, so
        /// "1,250" is not read as 1.25 where the comma groups thousands.
        /// </summary>
        public static bool TryParseHeight(string text, out double metres, UnitSystem? system = null)
        {
            const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint |
                                       NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
            metres = 0;
            if (string.IsNullOrWhiteSpace(text) ||
                !(double.TryParse(text, style, Translations.Culture, out double typed) ||
                  double.TryParse(text, style, CultureInfo.InvariantCulture, out typed)) ||
                double.IsNaN(typed) || double.IsInfinity(typed))
            {
                return false;
            }

            metres = (system ?? System) == UnitSystem.Imperial ? typed * MetresPerFoot : typed;
            return true;
        }

        /// <summary>The width of a lane or strip, to the centimetre: "3.25 m", "10.7 ft".</summary>
        public static string StripWidth(double metres, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} ft", metres / MetresPerFoot, "#,0.0")
                : Unit("{0} m", metres, "#,0.##");

        /// <summary>
        /// An area: "3.2 km²" or "1.2 mi²"; under 1 km² in hectares ("5 ha"), under 640 acres in acres; and one smaller than
        /// a hectare or an acre in whole square metres or feet (#1726), so that a room never reads "0 ha": "250 m²", "2,691 ft²".
        /// </summary>
        public static string Area(double squareMetres, UnitSystem? system = null)
        {
            if ((system ?? System) == UnitSystem.Imperial)
            {
                double acres = squareMetres / SquareMetresPerAcre;
                if (Math.Abs(acres) < 1) return Unit("{0} ft²", squareMetres / (MetresPerFoot * MetresPerFoot), "#,0");
                return acres < 640
                    ? Unit("{0} ac", acres, "#,0.#")
                    : Unit("{0} mi²", squareMetres / (MetresPerMile * MetresPerMile), "#,0.#");
            }

            if (Math.Abs(squareMetres) < 10_000) return Unit("{0} m²", squareMetres, "#,0");
            return squareMetres < 1_000_000
                ? Unit("{0} ha", squareMetres / 10_000, "#,0.#")
                : Unit("{0} km²", squareMetres / 1_000_000, "#,0.#");
        }

        /// <summary>A measured area (issue #705): as <see cref="Area"/>, which shows small ones in square metres or feet too since #1726.</summary>
        public static string SurveyArea(double squareMetres, UnitSystem? system = null) => Area(squareMetres, system);

        /// <summary>A small area with decimals, as room a person has (#1399): "0.45 m²" or "4.8 ft²".</summary>
        public static string PersonArea(double squareMetres, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} ft²", squareMetres / (MetresPerFoot * MetresPerFoot), "#,0.#")
                : Unit("{0} m²", squareMetres, "#,0.##");

        public const double CubicFeetPerCubicMetre = 35.3146667;
        public const double GallonsPerMinutePerLitrePerSecond = 15.850323;
        public const double TonnesPerShortTon = 0.90718474;
        public const double MillimetresPerInch = 25.4;

        /// <summary>A small size given in millimetres (a pipe's diameter, a track gauge, rain): "300 mm" or "11.8 in".</summary>
        public static string Millimetres(double millimetres, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} in", millimetres / MillimetresPerInch, "#,0.#")
                : Unit("{0} mm", millimetres, "#,0.#");

        /// <summary>A depth given in millimetres, shown in centimetres or inches: "12.5 cm" or "4.9 in".</summary>
        public static string Depth(double millimetres, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} in", millimetres / MillimetresPerInch, "0.#")
                : Unit("{0} cm", millimetres / 10, "0.#");

        /// <summary>A rate of rain: "2.5 mm/h" or "0.1 in/h".</summary>
        public static string RainRate(double millimetresPerHour, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} in/h", millimetresPerHour / MillimetresPerInch, "0.##")
                : Unit("{0} mm/h", millimetresPerHour, "0.#");

        /// <summary>A river's or a dam's flow: "120 m³/s" or "4,238 ft³/s".</summary>
        public static string Flow(double cubicMetresPerSecond, string numberFormat = "#,0.#", UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} ft³/s", cubicMetresPerSecond * CubicFeetPerCubicMetre, numberFormat)
                : Unit("{0} m³/s", cubicMetresPerSecond, numberFormat);

        /// <summary>A pipe's or a works' flow: "200 L/s" or "3,170 gpm".</summary>
        public static string SmallFlow(double litresPerSecond, string numberFormat = "#,0.#", UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} gpm", litresPerSecond * GallonsPerMinutePerLitrePerSecond, numberFormat)
                : Unit("{0} L/s", litresPerSecond, numberFormat);

        /// <summary>A weight given in tonnes: "40 t", or short tons: "44 tons".</summary>
        public static string Mass(double tonnes, string numberFormat = "#,0.#", UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} tons", tonnes / TonnesPerShortTon, numberFormat)
                : Unit("{0} t", tonnes, numberFormat);

        /// <summary>A price by weight, from the simulation's money per tonne: "€58 a tonne" or "€53 a short ton".</summary>
        public static string PricePerMass(double moneyPerTonne, string numberFormat = "#,0.00", UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Translations.TC(UnitContext, "{0} a short ton", Money(moneyPerTonne * TonnesPerShortTon, numberFormat))
                : Translations.TC(UnitContext, "{0} a tonne", Money(moneyPerTonne, numberFormat));

        /// <summary>A wind's speed: "12 m/s" or "27 mph".</summary>
        public static string WindSpeed(double metresPerSecond, string numberFormat = "#,0", UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} mph", metresPerSecond * 3.6 / KilometresPerHourPerMph, numberFormat)
                : Unit("{0} m/s", metresPerSecond, numberFormat);

        /// <summary>A count along a street, from the count per 100 metres: "12 per 100 m" or "3.7 per 100 ft".</summary>
        public static string PerHundredLength(double perHundredMetres, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} per 100 ft", perHundredMetres * MetresPerFoot, "0.#")
                : Unit("{0} per 100 m", perHundredMetres, "0.#");

        /// <summary>A running cost in cents for each kilometre, from the metric figure: "3.2 cents a place-km" or "5.1 cents a place-mile".</summary>
        public static string CentsPerPlaceDistance(double centsPerPlaceKm, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} cents a place-mile", centsPerPlaceKm * MetresPerMile / 1000, "0.0")
                : Unit("{0} cents a place-km", centsPerPlaceKm, "0.0");

        /// <summary>A price of land or floor: "€120 per m²" or "€11 per ft²", from the simulation's money per square metre.</summary>
        public static string PricePerArea(double moneyPerSquareMetre, string numberFormat = "#,0", UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Translations.TC(UnitContext, "{0} per ft²", Money(moneyPerSquareMetre * MetresPerFoot * MetresPerFoot, numberFormat))
                : Translations.TC(UnitContext, "{0} per m²", Money(moneyPerSquareMetre, numberFormat));

        /// <summary>A volume of earth or water: "1,250 m³" or "1,635 yd³".</summary>
        public static string Volume(double cubicMetres, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} yd³", cubicMetres / (MetresPerFoot * MetresPerFoot * MetresPerFoot * 27), "#,0")
                : Unit("{0} m³", cubicMetres, "#,0");

        /// <summary>A speed: "50 km/h" or "31 mph".</summary>
        public static string Speed(double kilometresPerHour, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} mph", kilometresPerHour / KilometresPerHourPerMph, "#,0")
                : Unit("{0} km/h", kilometresPerHour, "#,0");

        /// <summary>A temperature: "18 °C" or "64 °F".</summary>
        public static string Temperature(double celsius, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} °F", celsius * 9 / 5 + 32, "#,0")
                : Unit("{0} °C", celsius, "#,0");

        /// <summary>A difference of temperature, signed, to a tenth: "+2.5 °C" or "+4.5 °F".</summary>
        public static string TemperatureRise(double celsiusDegrees, UnitSystem? system = null) =>
            (system ?? System) == UnitSystem.Imperial
                ? Unit("{0} °F", celsiusDegrees * 9 / 5, "+#,0.#;-#,0.#;0")
                : Unit("{0} °C", celsiusDegrees, "+#,0.#;-#,0.#;0");

        /// <summary>
        /// An amount of the simulation's money as the game's currency shows
        /// it (<see cref="Currency.Current"/>: price scale, symbol and its
        /// place), with the language's thousands and decimal separators. A
        /// game without a currency shows the bare number.
        /// </summary>
        public static string Money(double amount, string numberFormat = "#,0")
        {
            Currency currency = Currency.Current;
            double value = currency.Convert(amount);
            string number = Math.Abs(value).ToString(numberFormat, Translations.Culture);
            return currency.Wrap(number, IsNegative(value, number), Translations.Culture.NumberFormat.NegativeSign);
        }

        /// <summary>
        /// An amount kept short (a card, a chart's axis): converted to the
        /// game's currency, written by <paramref name="shorten"/> without
        /// its sign, then given the symbol as <see cref="Money"/> does.
        /// </summary>
        public static string ShortMoney(double amount, Func<double, string> shorten)
        {
            Currency currency = Currency.Current;
            double value = currency.Convert(amount);
            string number = shorten(Math.Abs(value));
            return currency.Wrap(number, IsNegative(value, number), Translations.Culture.NumberFormat.NegativeSign);
        }

        /// <summary>Money as the status bar, the chips and the cards write it: "€840k", "€1.2M" (<see cref="ShortNumber"/>).</summary>
        public static string ShortMoney(double amount) => ShortMoney(amount, ShortNumber);

        /// <summary>The longest full figure the status bar holds: a balance of under a thousand million with a sign and a short symbol.</summary>
        public const int LongestMoney = 13;

        /// <summary>
        /// Money in full where it fits (<see cref="LongestMoney"/> characters, symbol and sign included), else short
        /// (issue #1710): "€12,345,678", but "Rp900.0bn" where prices are in the tens of thousands.
        /// </summary>
        public static string MoneyToFit(double amount)
        {
            string full = Money(amount);
            return full.Length <= LongestMoney ? full : ShortMoney(amount);
        }

        /// <summary>One step of the short numbers: from <see cref="From"/> on, a number is written in units of <see cref="Unit"/>.</summary>
        readonly struct ShortStep
        {
            public readonly double From, Unit;
            public readonly string Text, Format; // Text: the English around the number, null for the bare number
            public readonly int Decimals;

            public ShortStep(double from, double unit, string text, string format, int decimals)
            {
                From = from;
                Unit = unit;
                Text = text;
                Format = format;
                Decimals = decimals;
            }
        }

        // Tight, for the status bar, chips and cards (issue #1697).
        static readonly ShortStep[] s_ShortSteps =
        {
            new ShortStep(0, 1, null, "0", 0),
            // TRANSLATORS: A short number: {0} is a number of thousands (1,000). "840k" is 840,000. Shown in small places: use your language's shortest form
            new ShortStep(1e3, 1e3, Translations.Mark("{0}k"), "0", 0),
            // TRANSLATORS: A short number: {0} is a number of millions (1,000,000). "1.2M" is 1,200,000. Shown in small places: use your language's shortest form
            new ShortStep(1e6, 1e6, Translations.Mark("{0}M"), "0.0", 1),
            // TRANSLATORS: A short number: {0} is a number of thousands of millions (1,000,000,000, nine zeros). "1.2bn" is 1,200,000,000. Shown in small places: use your language's shortest form
            new ShortStep(1e9, 1e9, Translations.Mark("{0}bn"), "0.0", 1),
            // TRANSLATORS: A short number: {0} is a number of millions of millions (1,000,000,000,000, twelve zeros). "1.2tn" is 1,200,000,000,000; not tonnes. Shown in small places: use your language's shortest form
            new ShortStep(1e12, 1e12, Translations.Mark("{0}tn"), "#,0.0", 1),
        };

        // With a space and no empty decimals, for a chart's axis; thousands only from ten thousand on.
        static readonly ShortStep[] s_AxisSteps =
        {
            new ShortStep(0, 1, null, "#,0.##", 2),
            // TRANSLATORS: A short number on a chart's axis: {0} is a number of thousands (1,000). "12 k" is 12,000
            new ShortStep(1e4, 1e3, Translations.Mark("{0} k"), "0.#", 1),
            // TRANSLATORS: A short number on a chart's axis: {0} is a number of millions (1,000,000). "3.5 M" is 3,500,000
            new ShortStep(1e6, 1e6, Translations.Mark("{0} M"), "0.#", 1),
            // TRANSLATORS: A short number on a chart's axis: {0} is a number of thousands of millions (1,000,000,000, nine zeros). "1.2 bn" is 1,200,000,000
            new ShortStep(1e9, 1e9, Translations.Mark("{0} bn"), "0.#", 1),
            // TRANSLATORS: A short number on a chart's axis: {0} is a number of millions of millions (1,000,000,000,000, twelve zeros). "1.2 tn" is 1,200,000,000,000; not tonnes
            new ShortStep(1e12, 1e12, Translations.Mark("{0} tn"), "#,0.#", 1),
        };

        /// <summary>Languages that count large numbers their own way, and the steps they use in place of the usual ones.</summary>
        sealed class Counting
        {
            public string[] Languages; // without a region: "zh" is every Chinese
            public ShortStep[] Steps;
            public int Below, Above; // how many of the usual steps stay, at the start and at the end

            public ShortStep Step(int i, ShortStep[] usual) =>
                i < Below ? usual[i] : i < Below + Steps.Length ? Steps[i - Below] : usual[usual.Length + i - Count];

            public int Count => Below + Steps.Length + Above;
        }

        // Chinese, Japanese and Korean count in ten thousands: these stand in for the steps below a million millions.
        static readonly ShortStep[] s_TenThousandSteps =
        {
            // TRANSLATORS: Used only in Chinese, Japanese and Korean (in any other language copy the English). A short number: {0} is a number of ten thousands (10,000). "12.5 ten thousand" is 125,000. Shown in small places: use the shortest form
            new ShortStep(1e4, 1e4, Translations.Mark("{0} ten thousand"), "0.#", 1),
            // TRANSLATORS: Used only in Chinese, Japanese and Korean (in any other language copy the English). A short number: {0} is a number of hundreds of millions (100,000,000, eight zeros). "1.2 hundred million" is 120,000,000. Shown in small places: use the shortest form
            new ShortStep(1e8, 1e8, Translations.Mark("{0} hundred million"), "0.#", 1),
        };

        // South Asia counts in lakhs and crores (issue #1710): these come after the thousands.
        static readonly ShortStep[] s_LakhSteps =
        {
            // TRANSLATORS: Used only in Hindi, Bengali and the other languages that count in lakhs and crores (in any other language copy the English). A short number: {0} is a number of lakhs (1,00,000, five zeros). "8.4 lakh" is 8,40,000. Shown in small places: use the shortest form
            new ShortStep(1e5, 1e5, Translations.Mark("{0} lakh"), "0.#", 1),
            // TRANSLATORS: Used only in Hindi, Bengali and the other languages that count in lakhs and crores (in any other language copy the English). A short number: {0} is a number of crores (1,00,00,000, seven zeros). "1.2 crore" is 1,20,00,000. Shown in small places: use the shortest form
            new ShortStep(1e7, 1e7, Translations.Mark("{0} crore"), "#,0.#", 1),
            // TRANSLATORS: Used only in Hindi, Bengali and the other languages that count in lakhs and crores (in any other language copy the English). A short number: {0} is a number of lakhs of crores (twelve zeros). "1.2 lakh crore" is 1,20,000 crore. Shown in small places: use the shortest form
            new ShortStep(1e12, 1e12, Translations.Mark("{0} lakh crore"), "#,0.#", 1),
        };

        static readonly Counting[] s_Countings =
        {
            new Counting { Languages = new[] { "zh", "ja", "ko" }, Steps = s_TenThousandSteps, Below = 1, Above = 1 },
            // Of these the game ships Hindi and Bengali; the others are for a translation someone adds.
            new Counting { Languages = new[] { "hi", "bn", "gu", "kn", "ml", "mr", "ne", "pa", "si", "ta", "te", "ur" }, Steps = s_LakhSteps, Below = 2 },
        };

        /// <summary>A number kept short for a small place: "840", "840k", "1.2M", "18.0bn", "1.2tn".</summary>
        public static string ShortNumber(double value) => Shorten(value, s_ShortSteps);

        /// <summary>A number kept short for a chart's axis: "9,500", "12 k", "3.5 M", "1.2 bn", "1.2 tn".</summary>
        public static string AxisNumber(double value) => Shorten(value, s_AxisSteps);

        static string Shorten(double value, ShortStep[] steps)
        {
            Counting own = OwnCounting();
            ShortStep step = steps[0];
            int count = own?.Count ?? steps.Length;
            for (int i = 1; i < count; i++)
            {
                ShortStep next = own?.Step(i, steps) ?? steps[i];
                // The number as it will be written decides: 999,950 is 1.0M, never 1000k.
                if (Rounded(Math.Abs(value), step) * step.Unit < next.From) break;
                step = next;
            }

            string number = Number(Rounded(value, step), step.Format);
            return step.Text == null ? number : Translations.T(step.Text, number);
        }

        static double Rounded(double value, in ShortStep step) =>
            Math.Round(value / step.Unit, step.Decimals, MidpointRounding.AwayFromZero);

        // The language's own way to count, or null for the usual one. Only once all its texts are translated: until then
        // such a language keeps its thousands and millions.
        static Counting OwnCounting()
        {
            string language = Translations.Language;
            int region = language.IndexOf('-');
            if (region > 0) language = language.Substring(0, region);
            foreach (Counting counting in s_Countings)
            {
                if (Array.IndexOf(counting.Languages, language) < 0) continue;
                foreach (ShortStep step in counting.Steps)
                {
                    if (Translations.T(step.Text) == step.Text) return null;
                }

                return counting;
            }

            return null;
        }

        // An amount that rounds away to nothing has no sign.
        static bool IsNegative(double value, string written) => value < 0 && written.IndexOfAny(s_Digits) >= 0;

        static readonly char[] s_Digits = { '1', '2', '3', '4', '5', '6', '7', '8', '9' };

        /// <summary>A plain number in the language's style: "12,345" or "12 345".</summary>
        public static string Number(double value, string format = "#,0") => value.ToString(format, Translations.Culture);

        /// <summary>
        /// An amount of a good, from the economy's thousandths of its unit, to a
        /// tenth: the good's unit goes beside it. Never money (issue #1788).
        /// </summary>
        public static string GoodsAmount(long milliUnits) => Number(milliUnits / 1000.0, "#,0.#");

        /// <summary>A count of things (residents, households), in the language's style.</summary>
        public static string Count(long count) => Number(count);

        /// <summary>An angle in degrees, to a tenth: "45°" or "12.5°". The same in every unit system.</summary>
        public static string Angle(double degrees) => Unit("{0}°", degrees, "0.#");

        /// <summary>A share in tenths of a percent: "6.5%".</summary>
        public static string Permille(int permille) => Unit("{0}%", permille / 10.0, "0.#");
    }
}
