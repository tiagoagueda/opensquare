using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Terrain
{
    /// <summary>A river line as the flow model takes it (issue #393): its width and its points, from upstream to downstream, in map metres.</summary>
    public readonly struct RiverLine
    {
        public readonly float Width;
        public readonly float[] Xs, Zs;

        /// <summary>A bed that runs only after storms (a wadi, issue #961): no groundwater feeds it, and hard rain runs off the crusted land into it.</summary>
        public readonly bool Dry;

        public RiverLine(float width, float[] xs, float[] zs, bool dry = false)
        {
            Dry = dry;
            Width = width;
            Xs = xs;
            Zs = zs;
        }
    }

    /// <summary>
    /// A river's real mean flow, from the map (issue #581): its OpenStreetMap
    /// tags or the map's hydrology file (<c>water/river-means.json</c>). The
    /// point is anywhere on the river's line; <see cref="Name"/> says which
    /// river, for the card.
    /// </summary>
    public readonly struct RiverMeanFlow
    {
        public readonly float X, Z;
        public readonly double M3s;
        public readonly string Name;

        public RiverMeanFlow(float x, float z, double m3s, string name = null)
        {
            X = x;
            Z = z;
            M3s = m3s;
            Name = name;
        }
    }

    /// <summary>Where a stretch's mean flow comes from (issue #581), for its card.</summary>
    public enum RiverMeanSource : byte
    {
        /// <summary>The model alone: the rain over the land that drains to it.</summary>
        Catchment,

        /// <summary>A river coming in from beyond the map, its inflow estimated from its width (<see cref="RiverFlow.EdgeMeanFromWidth"/>).</summary>
        Width,

        /// <summary>A river coming in from beyond the map with its real mean flow from the map's data.</summary>
        MapData,
    }

    /// <summary>Water put into (positive) or taken out of (negative) a reach, m³/s: an intake, treated effluent, a storm outfall.</summary>
    public readonly struct RiverExchange
    {
        public readonly int Reach;
        public readonly double M3PerS;

        public RiverExchange(int reach, double m3PerS)
        {
            Reach = reach;
            M3PerS = m3PerS;
        }
    }

    /// <summary>
    /// The weather over the map since the rivers last moved on (issue #393):
    /// water reaching the ground (rain and melting snow, mm) and the air's
    /// warmth (degree hours above 0 °C, which drive evaporation), added up a
    /// few minutes at a time.
    /// </summary>
    public struct RiverWeather
    {
        public double Hours;
        public double WaterMm;
        public double DegreeHours;

        public void Add(double hours, double waterMmPerHour, double temperatureC)
        {
            if (hours <= 0d) return;
            Hours += hours;
            WaterMm += Math.Max(0d, waterMmPerHour) * hours;
            DegreeHours += Math.Max(0d, temperatureC) * hours;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Hours);
            w.Write(WaterMm);
            w.Write(DegreeHours);
        }

        public static RiverWeather Read(BinaryReader r) => new RiverWeather { Hours = r.ReadDouble(), WaterMm = r.ReadDouble(), DegreeHours = r.ReadDouble() };
    }

    /// <summary>
    /// One stretch of river (issue #393), at most <see cref="RiverFlow.ReachMaxM"/>
    /// long: where it runs, the stretch its water goes on to, the land that
    /// drains to it and the water in it now. Changed only through <see cref="RiverFlow"/>.
    /// </summary>
    public sealed class RiverReach
    {
        internal float[] Xs, Zs;

        /// <summary>Index in <see cref="RiverFlow"/>; the same for the same map, so saves can refer to it.</summary>
        public int Index { get; internal set; }

        /// <summary>The river line (in the map's order) this stretch is part of.</summary>
        public int Line { get; internal set; }

        /// <summary>A bed that runs only after storms (a wadi, issue #961).</summary>
        public bool Dry { get; internal set; }

        public float Width { get; internal set; }

        public float LengthM { get; internal set; }

        /// <summary>The stretch this one's water flows into; -1 where it leaves the map or reaches the sea.</summary>
        public int Down { get; internal set; } = -1;

        /// <summary>Land that drains straight to this stretch, m².</summary>
        public double CatchmentM2 { get; internal set; }

        /// <summary>Land on the map that drains to this stretch or any above it, m².</summary>
        public double UpstreamM2 { get; internal set; }

        /// <summary>Mean flow coming in across the map's edge (a river that rises beyond the map), m³/s; 0 for one that rises on it.</summary>
        public double EdgeMeanM3s { get; internal set; }

        /// <summary>Where its mean flow comes from (issue #581): the model's catchment, a width estimate at the edge, or the map's data.</summary>
        public RiverMeanSource MeanSource { get; internal set; }

        /// <summary>The real mean flow the map gives for its river, m³/s; NaN when it gives none (issue #581).</summary>
        public double KnownMeanM3s { get; internal set; } = double.NaN;

        /// <summary>The name the map gives that river (with its mean flow or without one), or null.</summary>
        public string KnownName { get; internal set; }

        /// <summary>
        /// What the model's runoff from this stretch's land is multiplied by
        /// (issue #581): 1, unless a real mean on a river rising on the map
        /// calibrates the land above it (<see cref="RiverFlow.Gauged"/>).
        /// </summary>
        public double RunoffScale { get; internal set; } = 1d;

        /// <summary>What its land runs off in a year by its river's real mean, mm; NaN for land no gauge calibrates. From the map alone, so the same before and after a load.</summary>
        internal double GaugedMm = double.NaN;

        /// <summary>Share of its land that is sealed (roofs, roads, paving), 0 to 1.</summary>
        public float SealedShare { get; internal set; }

        /// <summary>Share of its land under tree canopy, 0 to 1.</summary>
        public float TreeShare { get; internal set; }

        // The water account, saved.
        internal double SoilMm, GroundMm, QuickMm, ChannelM3;
        internal double YearM3sHours, YearHours, YearMin = double.MaxValue, LastMean = double.NaN, LastMin = double.NaN;
        internal double Release = double.NaN;

        /// <summary>Water leaving the stretch at its lower end, m³/s (mean over the last step).</summary>
        public double FlowM3s { get; internal set; }

        /// <summary>Water arriving: from upstream, the map's edge, its own land and what was put in or taken out, m³/s.</summary>
        public double InflowM3s { get; internal set; }

        /// <summary>From its own land alone, m³/s.</summary>
        public double LocalM3s { get; internal set; }

        /// <summary>What intakes took from it in the last step, m³/s (no more than there was).</summary>
        public double TakenM3s { get; internal set; }

        /// <summary>Whether a dam sets what leaves it (<see cref="RiverFlow.SetRelease"/>).</summary>
        public bool Regulated => !double.IsNaN(Release);

        /// <summary>Mean flow over the last whole calendar year, or this year so far before one has passed, m³/s.</summary>
        public double YearlyMeanM3s => !double.IsNaN(LastMean) ? LastMean : YearHours > 0d ? YearM3sHours / YearHours : FlowM3s;

        /// <summary>Lowest flow of the last whole calendar year, or of this year so far, m³/s.</summary>
        public double LowestM3s => !double.IsNaN(LastMin) ? LastMin : YearMin < double.MaxValue ? YearMin : FlowM3s;

        /// <summary>The points of its line, in order (issue #580: the evacuation of its plain walks them).</summary>
        public int PointCount => Xs?.Length ?? 0;
        public float PointX(int i) => Xs[i];
        public float PointZ(int i) => Zs[i];

        public float StartX => Xs[0];
        public float StartZ => Zs[0];
        public float EndX => Xs[Xs.Length - 1];
        public float EndZ => Zs[Zs.Length - 1];

        internal float MinX, MinZ, MaxX, MaxZ;

        internal RiverReach Copy() => (RiverReach)MemberwiseClone();
    }

    /// <summary>What the rivers will bring in the weather to come (<see cref="RiverFlow.Ahead"/>), step by step: each a mean over its hours, by stretch.</summary>
    public sealed class RiverAhead
    {
        public double[] Hours;
        public double[][] FlowM3s, InflowM3s;

        /// <summary>Water reaching the ground in each step, mm an hour.</summary>
        public double[] WaterMmPerHour;

        public int Count => Hours?.Length ?? 0;
    }

    /// <summary>
    /// River flow from the rain over each river's catchment, passed
    /// downstream (issue #393).
    ///
    /// Built once per map from its river lines (which point downstream) and
    /// its ground: lines are cut into stretches (<see cref="RiverReach"/>) of
    /// up to <see cref="ReachMaxM"/>; each line's last stretch flows into the
    /// stretch it ends on, so tributaries join their rivers. On a coarse grid
    /// (at most <see cref="MaxGridSide"/> cells a side) a priority flood from
    /// the map's edges and the sea gives every cell a way downhill with no
    /// pits; each cell drains to the first river cell on that way, which
    /// gives every stretch its own land. A line that starts on the map's
    /// edge brings in a river from beyond it, with a mean flow estimated
    /// from its width (<see cref="EdgeMeanFromWidth"/>) unless set.
    ///
    /// Each step (a few game hours; <see cref="Step"/>) the water reaching
    /// the ground over each stretch's land goes through a simple account:
    /// sealed ground sends most of it straight off; trees catch some; the
    /// rest soaks into a soil store that runs off more the wetter it is,
    /// dries by evaporation in the warmth and drains slowly to groundwater,
    /// which keeps rivers running in dry spells. Quick runoff reaches the
    /// river through a store that empties over hours (longer for larger
    /// land); each stretch's channel delays the water by its travel time.
    /// Stretches are visited upstream first, so flows add up where rivers
    /// meet. Intakes take out and outfalls put in (<see cref="RiverExchange"/>);
    /// a dam sets what a stretch lets out (<see cref="SetRelease"/>).
    ///
    /// Deterministic: fixed visiting orders, no time or random input. The
    /// network is worked out again from the map; only the water account is
    /// saved (<see cref="Write"/>).
    /// </summary>
    public sealed class RiverFlow
    {
        /// <summary>Longest stretch, metres.</summary>
        public const float ReachMaxM = 2000f;

        /// <summary>Most cells along a side of the catchment grid.</summary>
        public const int MaxGridSide = 256;

        /// <summary>Smallest catchment cell, metres.</summary>
        public const float MinGridCellM = 32f;

        /// <summary>How near another line a line's end must be to flow into it, metres (or that line's width, if more).</summary>
        public const float JoinM = 60f;

        /// <summary>Soil water store when full, mm.</summary>
        public const double SoilCapacityMm = 120d;

        /// <summary>Soil water above this share of the store drains to groundwater.</summary>
        public const double FieldCapacityShare = 0.4d;

        /// <summary>Share of the soil water above field capacity that drains each hour.</summary>
        public const double PercolationPerHour = 0.01d;

        /// <summary>Share of the groundwater store that seeps into the river each hour (about a 45-day recession).</summary>
        public const double BaseflowPerHour = 1d / (45d * 24d);

        /// <summary>Share of the rain on sealed ground that runs off; the rest wets it and evaporates.</summary>
        public const double SealedRunoff = 0.9d;

        /// <summary>Share of the rain full tree cover catches on its leaves (it evaporates).</summary>
        public const double TreeInterception = 0.2d;

        /// <summary>Evaporation from wet soil, mm per hour per °C above 0 (about 4.5 mm a day at 23 °C).</summary>
        public const double EvaporationPerDegreeHour = 0.008d;

        /// <summary>Speed water travels down a channel, m/s.</summary>
        public const double ChannelSpeed = 1d;

        /// <summary>The rain the crusted ground of dry land lets in, mm an hour, and the share of what falls faster that runs off into its dry beds (issue #961).</summary>
        public const double CrustSoaksMmPerHour = 1d, CrustRunoff = 0.5d;

        /// <summary>Mean runoff a year that is assumed without a climate, mm, and the least (a dry Mediterranean catchment).</summary>
        public const double WarmStartRunoffMmPerYear = 200d;

        /// <summary>Format of <see cref="Write"/>.</summary>
        /// <summary>1: the first; 2 (#581): each stretch's runoff scale.</summary>
        public const int FormatVersion = 2;

        /// <summary>The bounds of a stretch's runoff scale (issue #581).</summary>
        public const double MinRunoffScale = 0.05d, MaxRunoffScale = 20d;

        /// <summary>
        /// Share of a year a gauged stretch's mean must cover before the
        /// year's end corrects its land's runoff scale (issue #581).
        /// </summary>
        public const double GaugeYearShare = 0.75d;

        /// <summary>A real mean on a river rising on the map (issue #581): the stretch it was matched to, the mean, and the stretches whose runoff it sets.</summary>
        sealed class Gauge
        {
            public int Reach;
            public double MeanM3s;
            public int[] Own;
        }

        readonly List<Gauge> m_Gauges = new List<Gauge>();

        readonly List<RiverReach> m_Reaches = new List<RiverReach>();
        readonly int[] m_Order;
        readonly int[] m_CellReach;
        readonly int m_GridX, m_GridZ;
        readonly float m_GridMinX, m_GridMinZ, m_GridCell;
        readonly uint m_Signature;
        int m_Year = int.MinValue;

        public int Count => m_Reaches.Count;

        public RiverReach Reach(int index) => m_Reaches[index];

        public IReadOnlyList<RiverReach> Reaches => m_Reaches;

        /// <summary>Stretches upstream first: each comes after every stretch that flows into it.</summary>
        public IReadOnlyList<int> UpstreamFirst => m_Order;

        /// <summary>Changes when the network differs (another map, other river lines): a save of another network is not read.</summary>
        public uint Signature => m_Signature;

        /// <summary>The catchment grid's cell size, metres.</summary>
        public float GridCellM => m_GridCell;

        /// <summary>Bumped every step, so readers know the flows moved on.</summary>
        public uint Revision { get; private set; }

        /// <summary>
        /// Works out the network for a map: its river lines, its extent and
        /// sea level, and its ground (<paramref name="heightAt"/>, metres at a
        /// point). Lines with fewer than two points are skipped.
        /// <paramref name="lakeAt"/>, when given, says which lake a point is in
        /// (-1 for none): a line ending in a lake then flows into the line that
        /// leaves it (issue #958).
        /// </summary>
        public RiverFlow(IReadOnlyList<RiverLine> lines, float minX, float minZ, float width, float length, float seaLevel, Func<float, float, float> heightAt,
            IReadOnlyList<RiverMeanFlow> knownMeans = null, Func<float, float, int> lakeAt = null)
        {
            m_GridCell = Math.Max(MinGridCellM, Math.Max(width, length) / MaxGridSide);
            m_GridX = Math.Max(1, (int)Math.Ceiling(width / m_GridCell));
            m_GridZ = Math.Max(1, (int)Math.Ceiling(length / m_GridCell));
            m_GridMinX = minX;
            m_GridMinZ = minZ;

            CutReaches(lines);
            JoinLines(lines);
            if (lakeAt != null) JoinThroughLakes(lakeAt);
            m_Order = TopologicalOrder();

            m_CellReach = new int[m_GridX * m_GridZ];
            DrainCells(seaLevel, heightAt);
            MarkEdges(minX, minZ, width, length);
            List<(int reach, double mean)> gauged = knownMeans != null ? ApplyKnownMeans(knownMeans) : null;

            // Land drained by each stretch and everything above it.
            foreach (int r in m_Order)
            {
                RiverReach reach = m_Reaches[r];
                reach.UpstreamM2 += reach.CatchmentM2;
                if (reach.Down >= 0) m_Reaches[reach.Down].UpstreamM2 += reach.UpstreamM2;
            }

            if (gauged != null) Calibrate(gauged);

            unchecked
            {
                uint h = 2166136261u;
                void Mix(uint v) => h = (h ^ v) * 16777619u;
                Mix((uint)m_GridX);
                Mix((uint)m_GridZ);
                foreach (RiverReach reach in m_Reaches)
                {
                    Mix((uint)(int)Math.Round(reach.StartX));
                    Mix((uint)(int)Math.Round(reach.StartZ));
                    Mix((uint)(int)Math.Round(reach.EndX));
                    Mix((uint)(int)Math.Round(reach.EndZ));
                    Mix((uint)reach.Down);
                }

                m_Signature = h;
            }

            WarmStart(1000);
        }

        // ------------------------------------------------------------ building

        void CutReaches(IReadOnlyList<RiverLine> lines)
        {
            for (int l = 0; l < lines.Count; l++)
            {
                RiverLine line = lines[l];
                if (line.Xs == null || line.Zs == null || line.Xs.Length < 2 || line.Zs.Length != line.Xs.Length) continue;

                var xs = new List<float> { line.Xs[0] };
                var zs = new List<float> { line.Zs[0] };
                float along = 0f;
                RiverReach previous = null;
                for (int p = 1; p < line.Xs.Length; p++)
                {
                    float dx = line.Xs[p] - line.Xs[p - 1], dz = line.Zs[p] - line.Zs[p - 1];
                    along += (float)Math.Sqrt(dx * dx + dz * dz);
                    xs.Add(line.Xs[p]);
                    zs.Add(line.Zs[p]);
                    bool last = p == line.Xs.Length - 1;
                    if (along >= ReachMaxM || last)
                    {
                        RiverReach reach = NewReach(l, line.Width, along, xs, zs);
                        reach.Dry = line.Dry;
                        if (previous != null) previous.Down = reach.Index;
                        previous = reach;
                        xs = new List<float> { line.Xs[p] };
                        zs = new List<float> { line.Zs[p] };
                        along = 0f;
                    }
                }
            }
        }

        RiverReach NewReach(int line, float width, float length, List<float> xs, List<float> zs)
        {
            var reach = new RiverReach
            {
                Index = m_Reaches.Count, Line = line, Width = Math.Max(0.5f, width), LengthM = Math.Max(1f, length),
                Xs = xs.ToArray(), Zs = zs.ToArray(),
            };
            reach.MinX = reach.MaxX = reach.Xs[0];
            reach.MinZ = reach.MaxZ = reach.Zs[0];
            for (int i = 1; i < reach.Xs.Length; i++)
            {
                reach.MinX = Math.Min(reach.MinX, reach.Xs[i]);
                reach.MaxX = Math.Max(reach.MaxX, reach.Xs[i]);
                reach.MinZ = Math.Min(reach.MinZ, reach.Zs[i]);
                reach.MaxZ = Math.Max(reach.MaxZ, reach.Zs[i]);
            }

            m_Reaches.Add(reach);
            return reach;
        }

        /// <summary>Each line's last stretch flows into the stretch of another line it ends on, unless that would loop.</summary>
        void JoinLines(IReadOnlyList<RiverLine> lines)
        {
            for (int r = 0; r < m_Reaches.Count; r++)
            {
                RiverReach reach = m_Reaches[r];
                if (reach.Down >= 0) continue;

                float x = reach.EndX, z = reach.EndZ;
                int best = -1;
                float bestDistance = float.MaxValue;
                foreach (RiverReach other in m_Reaches)
                {
                    if (other.Line == reach.Line) continue;
                    float join = Math.Max(JoinM, other.Width);
                    if (x < other.MinX - join || x > other.MaxX + join || z < other.MinZ - join || z > other.MaxZ + join) continue;
                    float d = Distance(other, x, z);
                    if (d <= join && d < bestDistance)
                    {
                        bestDistance = d;
                        best = other.Index;
                    }
                }

                if (best < 0) continue;

                // Refuse a link that would come back to this line.
                bool loops = false;
                for (int down = best, guard = 0; down >= 0 && guard <= m_Reaches.Count; down = m_Reaches[down].Down, guard++)
                {
                    if (m_Reaches[down].Line == reach.Line)
                    {
                        loops = true;
                        break;
                    }
                }

                if (!loops) reach.Down = best;
            }
        }

        // Stretches fed through a lake (issue #958): they bring no river in from beyond the map.
        readonly HashSet<int> m_LakeFed = new HashSet<int>();

        /// <summary>
        /// A line whose end lies in a lake, and that flows into no other line, flows into the line that leaves the
        /// lake (its first stretch starts in the same lake; the lowest such line if several), unless that would loop,
        /// so the water of the rivers that run into a lake carries on down its outlet (issue #958).
        /// </summary>
        void JoinThroughLakes(Func<float, float, int> lakeAt)
        {
            // The lake each line starts in, from its first stretch.
            var outletOf = new Dictionary<int, int>();
            var seenLine = new HashSet<int>();
            foreach (RiverReach reach in m_Reaches)
            {
                if (!seenLine.Add(reach.Line)) continue; // the first stretch of each line comes first
                int lake = lakeAt(reach.StartX, reach.StartZ);
                if (lake >= 0 && !outletOf.ContainsKey(lake)) outletOf[lake] = reach.Index;
            }

            if (outletOf.Count == 0) return;
            foreach (RiverReach reach in m_Reaches)
            {
                if (reach.Down >= 0) continue;
                int lake = lakeAt(reach.EndX, reach.EndZ);
                if (lake < 0 || !outletOf.TryGetValue(lake, out int outlet)) continue;
                if (m_Reaches[outlet].Line == reach.Line) continue;
                bool loops = false;
                for (int down = outlet, guard = 0; down >= 0 && guard <= m_Reaches.Count; down = m_Reaches[down].Down, guard++)
                {
                    if (m_Reaches[down].Line == reach.Line)
                    {
                        loops = true;
                        break;
                    }
                }

                if (loops) continue;
                reach.Down = outlet;
                m_LakeFed.Add(outlet);
            }
        }

        int[] TopologicalOrder()
        {
            int n = m_Reaches.Count;
            var into = new int[n];
            foreach (RiverReach reach in m_Reaches)
            {
                if (reach.Down >= 0) into[reach.Down]++;
            }

            var order = new int[n];
            int head = 0, tail = 0;
            for (int r = 0; r < n; r++)
            {
                if (into[r] == 0) order[tail++] = r;
            }

            while (head < tail)
            {
                int down = m_Reaches[order[head++]].Down;
                if (down >= 0 && --into[down] == 0) order[tail++] = down;
            }

            // A loop left over (it cannot happen: JoinLines refuses them) would be missed: cut it.
            for (int r = 0; r < n && tail < n; r++)
            {
                if (into[r] > 0)
                {
                    into[r] = 0;
                    m_Reaches[r].Down = -1;
                    order[tail++] = r;
                }
            }

            return order;
        }

        void DrainCells(float seaLevel, Func<float, float, float> heightAt)
        {
            int nx = m_GridX, nz = m_GridZ, n = nx * nz;
            var height = new float[n];
            var river = new int[n];
            for (int c = 0; c < n; c++)
            {
                river[c] = -1;
                height[c] = heightAt(m_GridMinX + (c % nx + 0.5f) * m_GridCell, m_GridMinZ + (c / nx + 0.5f) * m_GridCell);
                if (float.IsNaN(height[c])) height[c] = seaLevel;
            }

            // River cells: every cell a stretch runs through; the widest stretch has a cell they share.
            float step = m_GridCell * 0.5f;
            foreach (RiverReach reach in m_Reaches)
            {
                for (int p = 0; p < reach.Xs.Length; p++)
                {
                    float ax = reach.Xs[p], az = reach.Zs[p];
                    float bx = p + 1 < reach.Xs.Length ? reach.Xs[p + 1] : ax, bz = p + 1 < reach.Zs.Length ? reach.Zs[p + 1] : az;
                    float len = (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                    int samples = Math.Max(1, (int)Math.Ceiling(len / step));
                    for (int s = 0; s <= samples; s++)
                    {
                        float t = s / (float)samples;
                        int c = CellAt(ax + (bx - ax) * t, az + (bz - az) * t);
                        if (c < 0) continue;
                        if (river[c] < 0 || m_Reaches[river[c]].Width < reach.Width) river[c] = reach.Index;
                    }
                }
            }

            // Priority flood from the map's edges and the sea: each cell's way downhill, pits filled.
            var fill = new float[n];
            var parent = new int[n];
            var done = new bool[n];
            var order = new int[n];
            int popped = 0;
            var heap = new CellHeap(fill, n);
            for (int c = 0; c < n; c++)
            {
                parent[c] = -1;
                int i = c % nx, j = c / nx;
                if (i == 0 || j == 0 || i == nx - 1 || j == nz - 1 || height[c] < seaLevel)
                {
                    fill[c] = height[c];
                    done[c] = true;
                    heap.Push(c);
                }
            }

            while (heap.Count > 0)
            {
                int c = heap.Pop();
                order[popped++] = c;
                int i = c % nx, j = c / nx;
                for (int k = 0; k < 8; k++)
                {
                    int ni = i + s_Di[k], nj = j + s_Dj[k];
                    if (ni < 0 || nj < 0 || ni >= nx || nj >= nz) continue;
                    int nc = nj * nx + ni;
                    if (done[nc]) continue;
                    done[nc] = true;
                    parent[nc] = c;
                    fill[nc] = Math.Max(height[nc], fill[c]);
                    heap.Push(nc);
                }
            }

            // Each cell drains to the first river cell on its way down (parents are popped before their children).
            double cellArea = (double)m_GridCell * m_GridCell;
            for (int k = 0; k < popped; k++)
            {
                int c = order[k];
                int label = river[c] >= 0 ? river[c] : parent[c] >= 0 ? m_CellReach[parent[c]] : -1;

                // The sea drains nowhere, unless a river runs through it.
                if (river[c] < 0 && height[c] < seaLevel) label = -1;
                m_CellReach[c] = label;
                if (label >= 0 && height[c] >= seaLevel) m_Reaches[label].CatchmentM2 += cellArea;
            }
        }

        static readonly int[] s_Di = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] s_Dj = { 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>A line that starts on the map's edge, where no other line ends (it is not a continuation), brings a river in from beyond.</summary>
        void MarkEdges(float minX, float minZ, float width, float length)
        {
            // Stretches with a stretch of their own line above them, or another line ending at their start.
            var fed = new bool[m_Reaches.Count];
            foreach (RiverReach reach in m_Reaches)
            {
                if (reach.Down < 0) continue;
                RiverReach down = m_Reaches[reach.Down];
                float dx = reach.EndX - down.StartX, dz = reach.EndZ - down.StartZ;
                if (down.Line == reach.Line || dx * dx + dz * dz <= JoinM * JoinM || m_LakeFed.Contains(reach.Down)) fed[reach.Down] = true;
            }

            float edge = Math.Max(2f * m_GridCell, 100f);
            foreach (RiverReach reach in m_Reaches)
            {
                if (fed[reach.Index] || reach.Dry) continue; // nothing comes down a dry bed from beyond the map (#961)
                float x = reach.StartX, z = reach.StartZ;
                bool onEdge = x - minX <= edge || minX + width - x <= edge || z - minZ <= edge || minZ + length - z <= edge;
                if (onEdge)
                {
                    reach.EdgeMeanM3s = EdgeMeanFromWidth(reach.Width);
                    reach.MeanSource = RiverMeanSource.Width;
                }
            }
        }

        /// <summary>How far from a river's line a known mean's point may lie, metres.</summary>
        public const float KnownMeanWithinM = 100f;

        /// <summary>
        /// The map's real mean flows and names (issue #581): each is matched
        /// to the river line nearest its point (within <see cref="KnownMeanWithinM"/>)
        /// and recorded on every stretch of that line; an entry with a name
        /// and no mean names the river only. Where the line comes in from
        /// beyond the map, its inflow at the edge becomes the mean instead of
        /// the width estimate (<see cref="RiverMeanSource.MapData"/>); on a
        /// river rising on the map the mean calibrates the runoff of the land
        /// above (<see cref="Calibrate"/>). In the order given, so a later
        /// entry for the same river wins. Returns the means on rivers rising
        /// on the map, by the stretch each was matched to.
        /// </summary>
        List<(int reach, double mean)> ApplyKnownMeans(IReadOnlyList<RiverMeanFlow> means)
        {
            var gauged = new List<(int reach, double mean)>();
            foreach (RiverMeanFlow m in means)
            {
                bool hasMean = !double.IsNaN(m.M3s) && !double.IsInfinity(m.M3s) && m.M3s > 0d;
                bool hasName = !string.IsNullOrEmpty(m.Name);
                if (!hasMean && !hasName) continue;
                int r = ReachAt(m.X, m.Z, KnownMeanWithinM);
                if (r < 0) continue;
                int line = m_Reaches[r].Line;
                foreach (RiverReach reach in m_Reaches)
                {
                    if (reach.Line != line) continue;
                    if (hasName) reach.KnownName = m.Name;
                    if (!hasMean) continue;
                    reach.KnownMeanM3s = Math.Min(1_000_000d, m.M3s);
                    if (reach.MeanSource != RiverMeanSource.Catchment)
                    {
                        reach.EdgeMeanM3s = reach.KnownMeanM3s;
                        reach.MeanSource = RiverMeanSource.MapData;
                    }
                }

                if (hasMean)
                {
                    gauged.RemoveAll(g => m_Reaches[g.reach].Line == line);
                    if (LineSource(r) == RiverMeanSource.Catchment) gauged.Add((r, Math.Min(1_000_000d, m.M3s)));
                }
            }

            return gauged;
        }

        /// <summary>
        /// Real means on rivers rising on the map (issue #581), upstream
        /// first: each sets the runoff scale of the land above its stretch not
        /// already set by a gauge further up, so that at
        /// <see cref="WarmStartRunoffMmPerYear"/> the stretch carries its
        /// mean, less what comes in across the edge and from gauged land
        /// above. Each year's end corrects the scale by how far the year's
        /// mean flow fell from the real one (<see cref="Step"/>).
        /// </summary>
        void Calibrate(List<(int reach, double mean)> gauged)
        {
            var rank = new int[m_Reaches.Count];
            for (int k = 0; k < m_Order.Length; k++) rank[m_Order[k]] = k;
            gauged.Sort((a, b) => rank[a.reach] != rank[b.reach] ? rank[a.reach].CompareTo(rank[b.reach]) : a.reach.CompareTo(b.reach));

            var owner = new int[m_Reaches.Count];
            for (int i = 0; i < owner.Length; i++) owner[i] = -1;
            double perM2 = WarmStartRunoffMmPerYear / 1000d / (8760d * 3600d);
            foreach ((int at, double mean) in gauged)
            {
                var own = new List<int>();
                double fixedM3s = 0d, freeM2 = 0d;
                foreach (int r in m_Order)
                {
                    if (!Above(r, at)) continue;
                    RiverReach reach = m_Reaches[r];
                    fixedM3s += reach.EdgeMeanM3s;
                    if (owner[r] >= 0)
                    {
                        fixedM3s += reach.CatchmentM2 * perM2 * reach.RunoffScale;
                    }
                    else
                    {
                        own.Add(r);
                        freeM2 += reach.CatchmentM2;
                    }
                }

                if (own.Count == 0 || freeM2 <= 0d) continue;
                double scale = Clamp((mean - fixedM3s) / (freeM2 * perM2));
                foreach (int r in own)
                {
                    owner[r] = m_Gauges.Count;
                    m_Reaches[r].RunoffScale = scale;
                    m_Reaches[r].GaugedMm = WarmStartRunoffMmPerYear * scale;
                }

                m_Gauges.Add(new Gauge { Reach = at, MeanM3s = mean, Own = own.ToArray() });
            }
        }

        static double Clamp(double scale) => double.IsNaN(scale) ? 1d : Math.Max(MinRunoffScale, Math.Min(MaxRunoffScale, scale));

        /// <summary>Whether stretch <paramref name="r"/> is <paramref name="at"/> or drains to it.</summary>
        bool Above(int r, int at)
        {
            for (int k = 0; r >= 0 && k <= m_Reaches.Count; k++)
            {
                if (r == at) return true;
                r = m_Reaches[r].Down;
            }

            return false;
        }

        /// <summary>Whether a real mean on a river rising on the map calibrates the runoff of the land above this stretch (issue #581).</summary>
        public bool Gauged(int reach)
        {
            foreach (Gauge g in m_Gauges)
            {
                if (Array.IndexOf(g.Own, reach) >= 0) return true;
            }

            return false;
        }

        /// <summary>
        /// At a year's end (issue #581): each gauge whose stretch ran
        /// unregulated for most of the year moves its land's runoff scale
        /// halfway (geometrically) towards what would have given the real
        /// mean, by at most a factor of two.
        /// </summary>
        void CorrectGauges(double[] yearMean, double[] yearHours)
        {
            foreach (Gauge g in m_Gauges)
            {
                RiverReach at = m_Reaches[g.Reach];
                double got = yearMean[g.Reach];
                if (at.Regulated || yearHours[g.Reach] < 8760d * GaugeYearShare || !(got > 0d)) continue;
                double factor = Math.Sqrt(Math.Max(0.25d, Math.Min(4d, g.MeanM3s / got)));
                foreach (int r in g.Own) m_Reaches[r].RunoffScale = Clamp(m_Reaches[r].RunoffScale * factor);
            }
        }

        /// <summary>
        /// Where the mean flow of a stretch's river comes from: its line's
        /// inflow at the map's edge (estimated from the width, or the map's
        /// data), or the model's catchment for a river rising on the map.
        /// </summary>
        public RiverMeanSource LineSource(int reach)
        {
            int line = m_Reaches[reach].Line;
            foreach (RiverReach r in m_Reaches)
            {
                if (r.Line == line && r.MeanSource != RiverMeanSource.Catchment) return r.MeanSource;
            }

            return RiverMeanSource.Catchment;
        }

        /// <summary>
        /// A river's mean flow from its width where nothing better is known,
        /// m³/s: width grows about as the square root of mean flow (about
        /// 4.5 m for 1 m³/s, 25 m for 30 m³/s), so flow = (width / 4.5)².
        /// </summary>
        public static double EdgeMeanFromWidth(float widthM)
        {
            double q = widthM / 4.5d;
            return Math.Min(5000d, Math.Max(0.02d, q * q));
        }

        // ------------------------------------------------------------ reading

        /// <summary>The catchment grid cell's stretch at a point (the stretch the land there drains to); -1 for none or off the grid.</summary>
        public int DrainsTo(float x, float z)
        {
            int c = CellAt(x, z);
            return c < 0 ? -1 : m_CellReach[c];
        }

        /// <summary>The stretch nearest a point within <paramref name="maxDistance"/> metres; -1 when none is that near. Ties go to the wider, then the lower index.</summary>
        public int ReachAt(float x, float z, float maxDistance)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            foreach (RiverReach reach in m_Reaches)
            {
                float reachOut = maxDistance + reach.Width * 0.5f;
                if (x < reach.MinX - reachOut || x > reach.MaxX + reachOut || z < reach.MinZ - reachOut || z > reach.MaxZ + reachOut) continue;
                float d = Math.Max(0f, Distance(reach, x, z) - reach.Width * 0.5f);
                if (d > maxDistance) continue;
                if (d < bestDistance - 0.01f || (Math.Abs(d - bestDistance) <= 0.01f && best >= 0 && reach.Width > m_Reaches[best].Width))
                {
                    bestDistance = d;
                    best = reach.Index;
                }
            }

            return best;
        }

        /// <summary>Flow of the stretch nearest a point, m³/s; false when no river is within <paramref name="maxDistance"/>.</summary>
        public bool TryFlowAt(float x, float z, float maxDistance, out double m3s)
        {
            int r = ReachAt(x, z, maxDistance);
            m3s = r >= 0 ? m_Reaches[r].FlowM3s : 0d;
            return r >= 0;
        }

        /// <summary>Sets the mean flow a river brings in across the map's edge (the real river's, from the map definition), m³/s; 0 for none.</summary>
        public void SetEdgeMean(int reach, double m3s) => m_Reaches[reach].EdgeMeanM3s = Math.Max(0d, m3s);

        /// <summary>
        /// A dam (#394, #395) sets what a stretch lets out, m³/s, from the
        /// next step: its <see cref="RiverReach.InflowM3s"/> is what reaches
        /// the reservoir, and its flow downstream is this release.
        /// </summary>
        public void SetRelease(int reach, double m3s) => m_Reaches[reach].Release = Math.Max(0d, m3s);

        /// <summary>The stretch runs free again (the dam is gone).</summary>
        public void ClearRelease(int reach) => m_Reaches[reach].Release = double.NaN;

        /// <summary>Sets each stretch's sealed and tree-covered shares from a sample of its land: <paramref name="cover"/> gives both at a point.</summary>
        public void RefreshCover(Func<float, float, (float sealedShare, float treeShare)> cover)
        {
            int n = m_Reaches.Count;
            var cells = new int[n];
            var sealedSum = new double[n];
            var treeSum = new double[n];
            for (int c = 0; c < m_CellReach.Length; c++)
            {
                int r = m_CellReach[c];
                if (r < 0) continue;
                (float s, float t) = cover(m_GridMinX + (c % m_GridX + 0.5f) * m_GridCell, m_GridMinZ + (c / m_GridX + 0.5f) * m_GridCell);
                cells[r]++;
                sealedSum[r] += Clamp01(s);
                treeSum[r] += Clamp01(t);
            }

            for (int r = 0; r < n; r++)
            {
                m_Reaches[r].SealedShare = cells[r] == 0 ? 0f : (float)(sealedSum[r] / cells[r]);
                m_Reaches[r].TreeShare = cells[r] == 0 ? 0f : (float)(treeSum[r] / cells[r]);
            }
        }

        static float Clamp01(float v) => float.IsNaN(v) ? 0f : Math.Min(1f, Math.Max(0f, v));

        // ------------------------------------------------------------ stepping

        /// <summary>What the map's land runs off in a year in its climate, mm: what a stretch's mean flow is taken from until it has run some years.</summary>
        public double RunoffMmPerYear { get; set; } = WarmStartRunoffMmPerYear;

        /// <summary>The runoff the gauged land's scales were set for, mm a year.</summary>
        double m_CalibratedMm = WarmStartRunoffMmPerYear;

        /// <summary>
        /// Runs the rivers on through the weather to come and puts them back as they are: what each stretch will carry,
        /// by the same account as <see cref="Step"/>, so a flood is foreseen as it will be. What dams let out,
        /// <paramref name="exchanges"/> and what the edge brings are taken to stay as they are.
        /// </summary>
        public RiverAhead Ahead(IReadOnlyList<RiverWeather> steps, int edgePermille, IReadOnlyList<RiverExchange> exchanges = null)
        {
            int n = m_Reaches.Count, count = steps?.Count ?? 0;
            var ahead = new RiverAhead { Hours = new double[count], WaterMmPerHour = new double[count], FlowM3s = new double[count][], InflowM3s = new double[count][] };
            var now = new List<RiverReach>(m_Reaches);
            uint revision = Revision;
            int year = m_Year;
            for (int r = 0; r < n; r++) m_Reaches[r] = now[r].Copy();
            try
            {
                for (int k = 0; k < count; k++)
                {
                    ahead.Hours[k] = steps[k].Hours;
                    ahead.WaterMmPerHour[k] = steps[k].Hours > 0d ? steps[k].WaterMm / steps[k].Hours : 0d;
                    Step(steps[k], edgePermille, exchanges, year);
                    var flow = new double[n];
                    var inflow = new double[n];
                    for (int r = 0; r < n; r++)
                    {
                        flow[r] = m_Reaches[r].FlowM3s;
                        inflow[r] = m_Reaches[r].InflowM3s;
                    }

                    ahead.FlowM3s[k] = flow;
                    ahead.InflowM3s[k] = inflow;
                }
            }
            finally
            {
                for (int r = 0; r < n; r++) m_Reaches[r] = now[r];
                Revision = revision;
                m_Year = year;
            }

            return ahead;
        }

        /// <summary>
        /// Starts the water account as if the rivers had run a long time at
        /// <paramref name="seasonPermille"/> of their mean, their land running off
        /// <paramref name="runoffMmPerYear"/> (<see cref="Sky.RiverRegime.RunoffMmPerYear"/>): the soil half full,
        /// groundwater and channels holding what that flow needs.
        /// </summary>
        public void WarmStart(int seasonPermille, double runoffMmPerYear = WarmStartRunoffMmPerYear)
        {
            // Rivers with a real mean: their land runs off so much less than this climate's as the mean says.
            RunoffMmPerYear = Math.Max(1d, runoffMmPerYear);
            foreach (Gauge g in m_Gauges)
            {
                foreach (int r in g.Own) m_Reaches[r].RunoffScale = Clamp(m_Reaches[r].RunoffScale * m_CalibratedMm / RunoffMmPerYear);
            }

            m_CalibratedMm = RunoffMmPerYear;
            double share = Math.Max(0, seasonPermille) / 1000d;
            double baseMmPerHour = RunoffMmPerYear / 8760d * share;
            foreach (int r in m_Order)
            {
                RiverReach reach = m_Reaches[r];
                reach.SoilMm = SoilCapacityMm * (reach.Dry ? 0.1d : 0.5d);
                reach.GroundMm = reach.Dry ? 0d : baseMmPerHour / BaseflowPerHour;
                reach.QuickMm = 0d;
                reach.LocalM3s = reach.Dry ? 0d : baseMmPerHour * reach.CatchmentM2 / 1000d / 3600d * reach.RunoffScale;
                reach.TakenM3s = 0d;
                reach.InflowM3s = reach.LocalM3s + reach.EdgeMeanM3s * share;
                reach.Release = double.NaN;
                reach.YearM3sHours = reach.YearHours = 0d;
                reach.YearMin = double.MaxValue;
                reach.LastMean = reach.LastMin = double.NaN;
            }

            foreach (int r in m_Order)
            {
                RiverReach reach = m_Reaches[r];
                reach.FlowM3s = reach.InflowM3s;
                reach.ChannelM3 = reach.FlowM3s * TravelSeconds(reach);
                if (reach.Down >= 0) m_Reaches[reach.Down].InflowM3s += reach.FlowM3s;
            }

            m_Year = int.MinValue;
            Revision++;
        }

        static double TravelSeconds(RiverReach reach) => reach.LengthM / ChannelSpeed;

        /// <summary>Hours quick runoff takes to reach a stretch from its land: longer for larger land.</summary>
        static double QuickHours(RiverReach reach) => Math.Min(48d, 2d + 1.5d * Math.Sqrt(reach.CatchmentM2 / 1e6d));

        /// <summary>
        /// Moves the rivers on by the weather's hours: runoff from each
        /// stretch's land, then upstream first, what comes in from above, the
        /// edge (its mean times <paramref name="edgePermille"/>, the season
        /// beyond the map) and the exchanges, through the channel. Takes are
        /// cut to what there is. <paramref name="year"/> is the calendar year,
        /// for each stretch's yearly mean and lowest flow.
        /// <paramref name="putLitres"/> (by stretch) is water works, storm
        /// outfalls and basins let out over these hours. <paramref name="drainedLitres"/>
        /// is the rain that storm drains and combined sewers took off each
        /// stretch's own land over them (issue #1814): it does not run off a
        /// second time, but comes back where and when the drains let it out.
        /// </summary>
        public void Step(in RiverWeather weather, int edgePermille, IReadOnlyList<RiverExchange> exchanges, int year,
            long[] putLitres = null, long[] drainedLitres = null)
        {
            double hours = weather.Hours;
            if (hours <= 0d) return;

            if (year != m_Year)
            {
                if (m_Year != int.MinValue)
                {
                    double[] yearMean = m_Gauges.Count > 0 ? new double[m_Reaches.Count] : null;
                    double[] yearHours = m_Gauges.Count > 0 ? new double[m_Reaches.Count] : null;
                    foreach (RiverReach reach in m_Reaches)
                    {
                        reach.LastMean = reach.YearHours > 0d ? reach.YearM3sHours / reach.YearHours : reach.FlowM3s;
                        reach.LastMin = reach.YearMin < double.MaxValue ? reach.YearMin : reach.FlowM3s;
                        if (yearMean != null)
                        {
                            yearMean[reach.Index] = reach.LastMean;
                            yearHours[reach.Index] = reach.YearHours;
                        }

                        reach.YearM3sHours = reach.YearHours = 0d;
                        reach.YearMin = double.MaxValue;
                    }

                    if (yearMean != null) CorrectGauges(yearMean, yearHours);
                }

                m_Year = year;
            }

            int n = m_Reaches.Count;
            var put = new double[n];
            if (exchanges != null)
            {
                foreach (RiverExchange e in exchanges)
                {
                    if (e.Reach >= 0 && e.Reach < n && !double.IsNaN(e.M3PerS)) put[e.Reach] += e.M3PerS;
                }
            }

            var fromAbove = new double[n];
            double water = weather.WaterMm;
            double warmth = weather.DegreeHours;
            double seconds = hours * 3600d;
            for (int r = 0; putLitres != null && r < n && r < putLitres.Length; r++) put[r] += putLitres[r] / 1000d / seconds;
            double edgeShare = Math.Max(0, edgePermille) / 1000d;
            foreach (int r in m_Order)
            {
                RiverReach reach = m_Reaches[r];
                // A litre over a square metre is a millimetre.
                double drained = drainedLitres != null && r < drainedLitres.Length && reach.CatchmentM2 > 0d
                    ? drainedLitres[r] / reach.CatchmentM2 / reach.RunoffScale : 0d;
                double local = Land(reach, water, warmth, hours, drained) * reach.CatchmentM2 / 1000d / seconds * reach.RunoffScale;
                double inflow = local + fromAbove[r] + reach.EdgeMeanM3s * edgeShare;
                double net = inflow + put[r];
                reach.TakenM3s = put[r] < 0d ? Math.Min(-put[r], inflow) : 0d;
                net = Math.Max(0d, net);
                reach.LocalM3s = local;
                reach.InflowM3s = net;

                double outflow;
                if (reach.Regulated)
                {
                    outflow = reach.Release;
                }
                else
                {
                    // A linear store emptying over the travel time, exact for an inflow steady over the step.
                    double t = TravelSeconds(reach);
                    double steady = net * t;
                    double after = steady + (reach.ChannelM3 - steady) * Math.Exp(-seconds / t);
                    outflow = Math.Max(0d, net - (after - reach.ChannelM3) / seconds);
                    reach.ChannelM3 = Math.Max(0d, after);
                }

                reach.FlowM3s = outflow;
                reach.YearM3sHours += outflow * hours;
                reach.YearHours += hours;
                reach.YearMin = Math.Min(reach.YearMin, outflow);
                if (reach.Down >= 0) fromAbove[reach.Down] += outflow;
            }

            Revision++;
        }

        /// <summary>One stretch's land over a step: mm of water over all its land that reaches the river, without the <paramref name="drained"/> mm the drains took.</summary>
        static double Land(RiverReach reach, double water, double warmth, double hours, double drained)
        {
            double sealedShare = reach.SealedShare, tree = reach.TreeShare;
            double quick = water * sealedShare * SealedRunoff;

            // Pervious ground: the wetter the soil, the more runs off.
            double soaking = water * (1d - sealedShare) * (1d - TreeInterception * tree);
            double wet = reach.SoilMm / SoilCapacityMm;
            double runs = soaking * wet * wet;
            if (reach.Dry)
            {
                // Dry land (issue #961): rain harder than its crust lets in runs off, however dry the soil under it.
                double beyond = (water / hours - CrustSoaksMmPerHour) * hours * (1d - sealedShare);
                runs = Math.Min(soaking, Math.Max(runs, CrustRunoff * beyond));
            }

            quick += runs;
            reach.SoilMm += soaking - runs;
            if (reach.SoilMm > SoilCapacityMm)
            {
                quick += reach.SoilMm - SoilCapacityMm;
                reach.SoilMm = SoilCapacityMm;
            }

            // Evaporation from the soil, less as it dries; trees draw more.
            double evaporation = EvaporationPerDegreeHour * warmth * (1d - sealedShare) * (1d + 0.3d * tree)
                * Math.Min(1d, reach.SoilMm / (SoilCapacityMm * 0.6d));
            reach.SoilMm -= Math.Min(reach.SoilMm, evaporation);

            // Drainage to groundwater, and groundwater seeping back into the river.
            double field = SoilCapacityMm * FieldCapacityShare;
            if (reach.SoilMm > field)
            {
                double down = (reach.SoilMm - field) * (1d - Math.Exp(-PercolationPerHour * hours));
                reach.SoilMm -= down;
                reach.GroundMm += down;
            }

            double baseflow = reach.GroundMm * (1d - Math.Exp(-BaseflowPerHour * hours));
            reach.GroundMm -= baseflow;
            if (reach.Dry) baseflow = 0d; // the water table lies far below a dry bed

            reach.QuickMm = Math.Max(0d, reach.QuickMm + quick - drained);
            double released = reach.QuickMm * (1d - Math.Exp(-hours / QuickHours(reach)));
            reach.QuickMm -= released;
            return released + baseflow;
        }

        // ------------------------------------------------------------ saving

        /// <summary>Writes the water account: the network's signature, then each stretch's stores, flows and year so far.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(FormatVersion);
            w.Write(m_Signature);
            w.Write(m_Reaches.Count);
            w.Write(m_Year);
            foreach (RiverReach r in m_Reaches)
            {
                w.Write(r.SoilMm);
                w.Write(r.GroundMm);
                w.Write(r.QuickMm);
                w.Write(r.ChannelM3);
                w.Write(r.FlowM3s);
                w.Write(r.InflowM3s);
                w.Write(r.LocalM3s);
                w.Write(r.TakenM3s);
                w.Write(r.YearM3sHours);
                w.Write(r.YearHours);
                w.Write(r.YearMin);
                w.Write(r.LastMean);
                w.Write(r.LastMin);
                w.Write(r.Release);
                w.Write(r.EdgeMeanM3s);
                w.Write(r.SealedShare);
                w.Write(r.TreeShare);
                w.Write(r.RunoffScale);
            }
        }

        /// <summary>Bytes a stretch takes in a save of <paramref name="version"/>.</summary>
        static long ReachBytes(int version) => 15 * 8 + 2 * 4 + (version >= 2 ? 8 : 0);

        /// <summary>Skips what <see cref="Write"/> wrote without reading it into a network.</summary>
        public static void Skip(BinaryReader r)
        {
            int version = r.ReadInt32();
            r.ReadUInt32();
            int count = r.ReadInt32();
            r.ReadInt32();
            r.BaseStream.Seek(count * ReachBytes(version), SeekOrigin.Current);
        }

        /// <summary>
        /// Reads what <see cref="Write"/> wrote. False, leaving the account as
        /// it was (warm started), when it was saved for another network (the
        /// map or its rivers changed); the data is skipped either way.
        /// </summary>
        public bool Read(BinaryReader r)
        {
            int version = r.ReadInt32();
            uint signature = r.ReadUInt32();
            int count = r.ReadInt32();
            int year = r.ReadInt32();
            if (version > FormatVersion || signature != m_Signature || count != m_Reaches.Count)
            {
                r.BaseStream.Seek(count * ReachBytes(version), SeekOrigin.Current);
                return false;
            }

            m_Year = year;
            foreach (RiverReach reach in m_Reaches)
            {
                reach.SoilMm = r.ReadDouble();
                reach.GroundMm = r.ReadDouble();
                reach.QuickMm = r.ReadDouble();
                reach.ChannelM3 = r.ReadDouble();
                reach.FlowM3s = r.ReadDouble();
                reach.InflowM3s = r.ReadDouble();
                reach.LocalM3s = r.ReadDouble();
                reach.TakenM3s = r.ReadDouble();
                reach.YearM3sHours = r.ReadDouble();
                reach.YearHours = r.ReadDouble();
                reach.YearMin = r.ReadDouble();
                reach.LastMean = r.ReadDouble();
                reach.LastMin = r.ReadDouble();
                reach.Release = r.ReadDouble();
                reach.EdgeMeanM3s = r.ReadDouble();
                reach.SealedShare = r.ReadSingle();
                reach.TreeShare = r.ReadSingle();
                if (version >= 2) reach.RunoffScale = Clamp(r.ReadDouble());
            }

            Revision++;
            return true;
        }

        // ------------------------------------------------------------ geometry

        int CellAt(float x, float z)
        {
            int i = (int)Math.Floor((x - m_GridMinX) / m_GridCell);
            int j = (int)Math.Floor((z - m_GridMinZ) / m_GridCell);
            if (i == m_GridX) i--;
            if (j == m_GridZ) j--;
            if (i < 0 || j < 0 || i >= m_GridX || j >= m_GridZ) return -1;
            return j * m_GridX + i;
        }

        static float Distance(RiverReach reach, float x, float z)
        {
            float best = float.MaxValue;
            for (int p = 0; p + 1 < reach.Xs.Length; p++)
            {
                float ax = reach.Xs[p], az = reach.Zs[p], bx = reach.Xs[p + 1], bz = reach.Zs[p + 1];
                float dx = bx - ax, dz = bz - az;
                float len2 = dx * dx + dz * dz;
                float t = len2 > 0f ? Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / len2)) : 0f;
                float ex = ax + dx * t - x, ez = az + dz * t - z;
                best = Math.Min(best, (float)Math.Sqrt(ex * ex + ez * ez));
            }

            return best;
        }

        /// <summary>A binary heap of cells by filled height, then index, so the flood visits cells in one order everywhere.</summary>
        sealed class CellHeap
        {
            readonly float[] m_Key;
            readonly int[] m_Items;
            public int Count;

            public CellHeap(float[] key, int capacity)
            {
                m_Key = key;
                m_Items = new int[Math.Max(1, capacity)];
            }

            bool Less(int a, int b) => m_Key[a] < m_Key[b] || (m_Key[a] == m_Key[b] && a < b);

            public void Push(int c)
            {
                int i = Count++;
                m_Items[i] = c;
                while (i > 0)
                {
                    int up = (i - 1) >> 1;
                    if (!Less(m_Items[i], m_Items[up])) break;
                    (m_Items[i], m_Items[up]) = (m_Items[up], m_Items[i]);
                    i = up;
                }
            }

            public int Pop()
            {
                int top = m_Items[0];
                m_Items[0] = m_Items[--Count];
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1, r = l + 1, m = i;
                    if (l < Count && Less(m_Items[l], m_Items[m])) m = l;
                    if (r < Count && Less(m_Items[r], m_Items[m])) m = r;
                    if (m == i) break;
                    (m_Items[i], m_Items[m]) = (m_Items[m], m_Items[i]);
                    i = m;
                }

                return top;
            }
        }
    }
}
