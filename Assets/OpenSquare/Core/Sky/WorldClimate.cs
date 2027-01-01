using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace OpenSquare.Core.Sky
{
    /// <summary>
    /// The climate and the natural hazards of every place on land (issue
    /// #1819), shipped with the game and read offline
    /// (<c>Resources/Data/world_climate.bytes</c>, written by
    /// <c>Tools/climate/build_world_climate.py</c>, which names every source):
    /// the 1991-2020 monthly normals of half-degree cells with the height they
    /// are for (CRU TS 4.09), the wind on a 2.5 degree grid (NASA POWER), and
    /// by degree the earthquakes (USGS and NOAA lists) and tornadoes (NOAA
    /// and national counts), with the storm surges of the coasts (COAST-RP).
    /// The file holds whole numbers only, and blending them needs no more than
    /// sums and products, so every machine reads the same climate.
    ///
    /// Format, little-endian: "OSWC", version 1; the count of runs and the runs
    /// of sea and land cells in turn (uint32), 360 rows of 720 cells from 90 S
    /// and 180 W; then planes of <see cref="Unpredict"/> bytes, the twelve
    /// months one after the other: height (low bytes, high bytes; 20 m, from -500),
    /// temperature (half degrees, from -60), daily range (degrees), rain
    /// (c * c / 8 mm), wet days (c * c / 32), wind speed (72 rows of 144 cells,
    /// quarters of a m/s), where the wind is from (18 sectors, plain bytes),
    /// and on 180 rows of 360 cells the 475-year shaking (hundredths of g),
    /// largest magnitude (tenths), usual depth (km) and tornadoes (c * c / 16
    /// a year on a million square kilometres); last the coasts: a count, then
    /// uint16 rows, columns, and the location and scale of the year's largest
    /// surge (cm).
    /// </summary>
    public sealed class WorldClimate
    {
        /// <summary>The credit of the climate, as a map's climate file names it.</summary>
        public const string ClimateSource = "World grid: CRU TS 4.09 1991-2020 normals (Climatic Research Unit, University of East Anglia, and Met Office), wind from NASA POWER";

        const int Rows = 360, Columns = 720, WindRows = 72, WindColumns = 144, HazardRows = 180, HazardColumns = 360;

        /// <summary>A place at sea takes the nearest land cell's climate up to this many cells away (some 200 km).</summary>
        const int NearestCells = 4;

        /// <summary>A coast's surges reach a map whose centre is this near, km.</summary>
        const double SurgeKm = 100;

        readonly int[] m_Land = new int[Rows * Columns];  // the land cell's number, -1 at sea
        readonly short[] m_Height;
        readonly short[] m_Temperature, m_Range, m_Rain, m_Wet;
        readonly short[] m_Wind;
        readonly byte[] m_WindFrom;
        readonly short[] m_Shaking, m_Magnitude, m_Depth, m_Tornadoes;
        readonly ushort[] m_SurgeRow, m_SurgeColumn, m_SurgePlace, m_SurgeScale;

        static readonly Lazy<WorldClimate> s_Shipped = new Lazy<WorldClimate>(() =>
        {
            using BinaryReader r = WorldTable.Open(WorldTable.Climate);
            return r == null ? null : new WorldClimate(r);
        }, LazyThreadSafetyMode.PublicationOnly); // so a first question off the main thread, where nothing can be loaded, is not the last

        /// <summary>The table that ships with the game, or null if it is missing.</summary>
        public static WorldClimate Shipped => s_Shipped.Value;

        WorldClimate(BinaryReader r)
        {
            if (r.ReadUInt32() != 0x4357534F || r.ReadUInt32() != 1) throw new InvalidDataException("Not a world climate table."); // "OSWC"
            int runs = r.ReadInt32(), at = 0, cells = 0;
            for (int i = 0; i < runs; i++)
            {
                for (int n = r.ReadInt32(); n > 0; n--) m_Land[at++] = i % 2 == 0 ? -1 : cells++;
            }

            short[] low = Unpredict(r, m_Land, Rows, Columns, cells, 1), high = Unpredict(r, m_Land, Rows, Columns, cells, 1);
            m_Height = new short[cells];
            for (int i = 0; i < cells; i++) m_Height[i] = (short)((high[i] * 256 + low[i]) * 20 - 500);
            m_Temperature = Unpredict(r, m_Land, Rows, Columns, cells, 12);
            m_Range = Unpredict(r, m_Land, Rows, Columns, cells, 12);
            m_Rain = Unpredict(r, m_Land, Rows, Columns, cells, 12);
            m_Wet = Unpredict(r, m_Land, Rows, Columns, cells, 12);
            m_Wind = Unpredict(r, null, WindRows, WindColumns, WindRows * WindColumns, 12);
            m_WindFrom = r.ReadBytes(12 * WindRows * WindColumns);
            const int degrees = HazardRows * HazardColumns;
            m_Shaking = Unpredict(r, null, HazardRows, HazardColumns, degrees, 1);
            m_Magnitude = Unpredict(r, null, HazardRows, HazardColumns, degrees, 1);
            m_Depth = Unpredict(r, null, HazardRows, HazardColumns, degrees, 1);
            m_Tornadoes = Unpredict(r, null, HazardRows, HazardColumns, degrees, 1);
            int coasts = r.ReadInt32();
            m_SurgeRow = Words(r, coasts);
            m_SurgeColumn = Words(r, coasts);
            m_SurgePlace = Words(r, coasts);
            m_SurgeScale = Words(r, coasts);
        }

        static ushort[] Words(BinaryReader r, int count)
        {
            var words = new ushort[count];
            for (int i = 0; i < count; i++) words[i] = r.ReadUInt16();
            return words;
        }

        /// <summary>
        /// Reads a series' planes. Each byte is what the month's change (January:
        /// the value) differs, plus 128, from what the cells to the west and the
        /// south foretell; small numbers, which pack well. Values are 0 to 255
        /// and changes -127 to 127, so a difference that ran over a byte is found again.
        /// </summary>
        static short[] Unpredict(BinaryReader r, int[] land, int rows, int columns, int cells, int months)
        {
            byte[] bytes = r.ReadBytes(cells * months);
            if (bytes.Length != cells * months) throw new InvalidDataException("The world climate table is cut short.");
            var values = new short[bytes.Length];
            for (int m = 0; m < months; m++)
            {
                int plane = m * cells, before = 0;
                for (int i = 0; i < rows * columns; i++)
                {
                    int cell = land != null ? land[i] : i;
                    if (cell < 0) continue;
                    int west = i % columns == 0 ? -1 : land != null ? land[i - 1] : i - 1;
                    int south = i < columns ? -1 : land != null ? land[i - columns] : i - columns;
                    int guess = before;
                    if (west >= 0 && south >= 0)
                    {
                        int w = values[plane + west], s = values[plane + south];
                        int corner = land != null ? land[i - columns - 1] : i - columns - 1;
                        guess = corner < 0 ? (w + s) >> 1
                            : Math.Max(Math.Min(w, s), Math.Min(Math.Max(w, s), w + s - values[plane + corner]));
                    }
                    else if (west >= 0 || south >= 0)
                    {
                        guess = values[plane + Math.Max(west, south)];
                    }

                    before = guess + bytes[plane + cell] - 128;
                    before = m == 0 ? before & 255 : (sbyte)before;
                    values[plane + cell] = (short)before;
                }
            }

            // The changes from month to month, added up.
            for (int i = cells; i < values.Length; i++) values[i] += values[i - cells];
            return values;
        }

        /// <summary>
        /// The climate of a place, blended from the land cells around it at one
        /// height: <paramref name="height"/>, the map's own mean, or the cells'
        /// when it is NaN. Null far out at sea and in Antarctica, which the
        /// normals leave out.
        /// </summary>
        public Climate ClimateAt(double latitude, double longitude, double height = double.NaN)
        {
            Span<int> cells = stackalloc int[4];
            Span<double> weights = stackalloc double[4];
            int count = Around(latitude, longitude, cells, weights);
            if (count == 0) return null;

            double ground = 0;
            for (int k = 0; k < count; k++) ground += weights[k] * m_Height[cells[k]];
            if (double.IsNaN(height)) height = ground;
            double colder = (height - ground) * Climate.LapseRatePerMetre;
            var c = new Climate { Name = NameOf(latitude, longitude), StationHeight = (float)Math.Round(height) };
            int land = m_Height.Length;
            double year = 0;
            for (int m = 0; m < 12; m++)
            {
                double mean = 0, range = 0, rain = 0, wet = 0;
                for (int k = 0; k < count; k++)
                {
                    int i = m * land + cells[k];
                    mean += weights[k] * (m_Temperature[i] / 2.0 - 60);
                    range += weights[k] * m_Range[i];
                    rain += weights[k] * (m_Rain[i] * m_Rain[i] / 8.0);
                    wet += weights[k] * (m_Wet[i] * m_Wet[i] / 32.0);
                }

                c.MeanTemperature[m] = Tenths(mean - colder);
                c.DailyRange[m] = Tenths(range);
                c.Precipitation[m] = Tenths(rain);
                // A month with rain has some wet days to bring it.
                c.WetDays[m] = Math.Min(Climate.DaysInMonth[m], Math.Max(Tenths(wet), Tenths(rain / 50)));
                year += c.MeanTemperature[m] / 12;
            }

            for (int m = 0; m < 12; m++)
            {
                c.ThunderDays[m] = Tenths(ThunderDays(c.WetDays[m], c.MeanTemperature[m], year));
                c.FogDays[m] = Tenths(FogDays(c.WetDays[m], c.MeanTemperature[m], m));
            }

            Wind(latitude, longitude, c);
            return c;
        }

        static float Tenths(double value) => (float)(Math.Round(value * 10) / 10);

        /// <summary>
        /// Days with thunder, which no open world grid has: a share of the wet
        /// days that grows with the warmth and with how far the month is above
        /// the year's mean. Fitted by eye to the normals of the stations and
        /// climate types in <see cref="ClimateCatalog"/>.
        /// </summary>
        internal static double ThunderDays(double wetDays, double mean, double yearMean) =>
            wetDays * Math.Max(0, Math.Min(0.8, 0.04 + 0.022 * (mean - 5) + 0.02 * (mean - yearMean)));

        /// <summary>Days with fog, an estimate in the same way: damp and cold make it, heat and drought keep it off.</summary>
        internal static double FogDays(double wetDays, double mean, int month) =>
            wetDays / Climate.DaysInMonth[month] * Math.Max(1, Math.Min(14, 14 - 0.5 * mean));

        /// <summary>"52.5° N, 13.4° E".</summary>
        static string NameOf(double latitude, double longitude) => string.Format(CultureInfo.InvariantCulture, "{0:0.0}° {1}, {2:0.0}° {3}",
            Math.Abs(latitude), latitude < 0 ? "S" : "N", Math.Abs(longitude), longitude < 0 ? "W" : "E");

        /// <summary>The land cells round a place and their shares (which add up to 1): up to four, else the nearest one, else none.</summary>
        int Around(double latitude, double longitude, Span<int> cells, Span<double> weights)
        {
            double y = (latitude + 90) * 2 - 0.5, x = (longitude + 180) * 2 - 0.5;
            int row = (int)Math.Floor(y), column = (int)Math.Floor(x), count = 0;
            double total = 0;
            for (int k = 0; k < 4; k++)
            {
                int r = row + k / 2, i = k % 2;
                double w = (k < 2 ? 1 - (y - row) : y - row) * (i == 0 ? 1 - (x - column) : x - column);
                int cell = r < 0 || r >= Rows ? -1 : m_Land[r * Columns + Wrap(column + i, Columns)];
                if (cell < 0 || !(w > 0)) continue;
                cells[count] = cell;
                weights[count++] = w;
                total += w;
            }

            if (count == 0)
            {
                double best = double.MaxValue;
                for (int r = Math.Max(0, row - NearestCells); r <= Math.Min(Rows - 1, row + NearestCells + 1); r++)
                {
                    for (int i = column - NearestCells; i <= column + NearestCells + 1; i++)
                    {
                        int cell = m_Land[r * Columns + Wrap(i, Columns)];
                        double d = (r - y) * (r - y) + (i - x) * (i - x);
                        if (cell < 0 || d >= best) continue;
                        best = d;
                        cells[0] = cell;
                        count = 1;
                    }
                }

                weights[0] = total = 1;
            }

            for (int k = 0; k < count; k++) weights[k] /= total;
            return count;
        }

        void Wind(double latitude, double longitude, Climate c)
        {
            double y = (latitude + 90) / 2.5 - 0.5, x = (longitude + 180) / 2.5 - 0.5;
            int row = (int)Math.Floor(y), column = (int)Math.Floor(x);
            int near = Clamp((int)Math.Floor(y + 0.5), WindRows) * WindColumns + Wrap((int)Math.Floor(x + 0.5), WindColumns);
            for (int m = 0; m < 12; m++)
            {
                int plane = m * WindRows * WindColumns;
                double speed = 0;
                for (int k = 0; k < 4; k++)
                {
                    double w = (k < 2 ? 1 - (y - row) : y - row) * (k % 2 == 0 ? 1 - (x - column) : x - column);
                    speed += w * m_Wind[plane + Clamp(row + k / 2, WindRows) * WindColumns + Wrap(column + k % 2, WindColumns)] / 4.0;
                }

                c.WindSpeed[m] = Tenths(speed);
                c.WindFrom[m] = m_WindFrom[plane + near] * 20;
            }
        }

        /// <summary>The 475-year shaking on rock (g), the region's largest magnitude and its quakes' usual depth (km).</summary>
        public void Earthquakes(double latitude, double longitude, out double shakingG, out double largest, out double depthKm)
        {
            double y = latitude + 89.5, x = longitude + 179.5;
            int row = (int)Math.Floor(y), column = (int)Math.Floor(x);
            shakingG = 0;
            for (int k = 0; k < 4; k++)
            {
                double w = (k < 2 ? 1 - (y - row) : y - row) * (k % 2 == 0 ? 1 - (x - column) : x - column);
                shakingG += w * m_Shaking[Clamp(row + k / 2, HazardRows) * HazardColumns + Wrap(column + k % 2, HazardColumns)] / 100.0;
            }

            shakingG = Math.Round(shakingG, 3);
            int here = HazardCell(latitude, longitude);
            largest = m_Magnitude[here] / 10.0;
            depthKm = m_Depth[here];
        }

        /// <summary>Tornadoes a square kilometre a year.</summary>
        public double TornadoesPerKm2(double latitude, double longitude)
        {
            int c = m_Tornadoes[HazardCell(latitude, longitude)];
            return c * c / 16.0 / 1e6;
        }

        /// <summary>A coast this near is a place's own, km: Kiel has the Baltic's surges, not the North Sea's behind it.</summary>
        const double OwnCoastKm = 40;

        /// <summary>
        /// The Gumbel location and scale of the year's largest storm surge, metres: the nearest coast's when it is the
        /// place's own (<see cref="OwnCoastKm"/>), else, for a town up an estuary, the one with the highest surge once
        /// a century, each counting less the farther it is: Hamburg has the North Sea's from the mouth of its river,
        /// not those of the nearer Baltic. False inland, beyond <see cref="SurgeKm"/>.
        /// </summary>
        public bool TrySurge(double latitude, double longitude, out float location, out float scale)
        {
            location = scale = 0f;
            const double cellKm = 55.66; // half a degree
            double nearest = double.MaxValue, strongest = 0;
            double narrow = Math.Cos(latitude * Math.PI / 180);
            for (int i = 0; i < m_SurgeRow.Length; i++)
            {
                double y = m_SurgeRow[i] + 0.5 - (latitude + 90) * 2, x = m_SurgeColumn[i] + 0.5 - (longitude + 180) * 2;
                if (x > Columns / 2) x -= Columns;
                if (x < -Columns / 2) x += Columns;
                x *= narrow;
                double km = Math.Sqrt(x * x + y * y) * cellKm;
                if (km >= SurgeKm) continue;
                bool own = km < OwnCoastKm;
                if (own ? km >= nearest : nearest < OwnCoastKm) continue;
                double century = m_SurgePlace[i] + 4.6 * m_SurgeScale[i]; // -ln(-ln(1 - 1/100))
                double weight = century * (1 - km / (1.3 * SurgeKm));
                if (!own && weight <= strongest) continue;
                nearest = km;
                strongest = weight;
                location = m_SurgePlace[i] / 100f;
                scale = m_SurgeScale[i] / 100f;
            }

            return scale > 0f;
        }

        static int HazardCell(double latitude, double longitude) =>
            Clamp((int)Math.Floor(latitude + 90), HazardRows) * HazardColumns + Wrap((int)Math.Floor(longitude + 180), HazardColumns);

        static int Clamp(int i, int count) => Math.Max(0, Math.Min(count - 1, i));

        static int Wrap(int i, int count) => (i % count + count) % count;
    }
}
