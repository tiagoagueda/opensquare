using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>Where a river of <see cref="TerrainDrainage"/> ends.</summary>
    public enum DrainageEnd
    {
        /// <summary>It reaches the sea (or ground below the sea's level).</summary>
        Sea = 0,

        /// <summary>It leaves the map.</summary>
        Edge = 1,

        /// <summary>It runs into a lake (<see cref="DrainageRiver.Into"/> is the lake).</summary>
        Lake = 2,

        /// <summary>It joins a bigger river (<see cref="DrainageRiver.Into"/> is that river) at a confluence.</summary>
        Joins = 3,

        /// <summary>It ends in a hollow with no way out (issue #961): a dry pan, or a sink where it goes underground. <see cref="DrainageRiver.Into"/> is the hollow.</summary>
        Sink = 4,
    }

    /// <summary>A river of <see cref="TerrainDrainage"/>: the grid cells it runs through, from its source down.</summary>
    public sealed class DrainageRiver
    {
        /// <summary>Its cells, upstream first. The last is where it ends: a sea cell, an edge cell, a lake cell or a cell of the river it joins.</summary>
        public int[] Cells;

        public DrainageEnd End;

        /// <summary>The lake it runs into, or the river it joins (an index in <see cref="TerrainDrainage.Rivers"/>); -1 otherwise.</summary>
        public int Into = -1;

        /// <summary>The lake it drains, when it is a lake's outlet (its first cell is in the lake); -1 otherwise.</summary>
        public int FromLake = -1;
    }

    /// <summary>The knobs of <see cref="TerrainDrainage.Build"/>.</summary>
    public struct DrainageOptions
    {
        /// <summary>How many rounds of erosion.</summary>
        public int ErosionSteps;

        /// <summary>How fast running water cuts in, per round: the share of the drop to the next cell down is about this times the square root of the area drained, over the cell's length.</summary>
        public float Erodibility;

        /// <summary>The deepest the water ever cuts the ground, metres, and as a share of the height above the sea.</summary>
        public float MaxCut, CutShare;

        /// <summary>The steepest the ground stands, metres per metre; steeper slopes slump (thermal erosion).</summary>
        public float Talus;

        /// <summary>The area a cell must drain to carry a river, square metres.</summary>
        public float RiverArea;

        /// <summary>A hollow holds a lake when the water in it would be at least this deep, metres, and cover at least this area, square metres.</summary>
        public float LakeMinDepth, LakeMinArea;

        /// <summary>A river that nothing joins and that rises on land is dropped when it is shorter than this, in cells.</summary>
        public int MinRiverCells;

        /// <summary>
        /// Sediment (issue #958): how much running water can carry, metres of ground over a cell, per square root
        /// of the area drained (m) times the slope to the next cell down. 0 (or <see cref="Settling"/> 0) lays none down.
        /// </summary>
        public float Transport;

        /// <summary>The share of what the water carries beyond what it can that settles in a cell, per round.</summary>
        public float Settling;

        /// <summary>The most sediment a cell gains in a round, metres, and in all, above the ground given.</summary>
        public float FillPerStep, MaxFill;

        /// <summary>
        /// A hollow as deep and large as a lake keeps its bed (issue #1822): no sediment settles there. Otherwise it fills the
        /// shore cell by cell into a bank a little over the water, straight along the grid. Smaller hollows silt up.
        /// </summary>
        public bool StillWaterKeepsItsBed;

        /// <summary>
        /// Not 0: over flat ground, where nothing says which way is down, the water wanders by this seed (issue #1822)
        /// instead of running straight along the grid.
        /// </summary>
        public uint Wander;

        /// <summary>
        /// The options for a water level from 0 to 1 (<see cref="ProceduralSettings.SeaShare"/>): more water, more
        /// rivers and lakes. <paramref name="shape"/> is the map's <see cref="ProceduralSettings.Shape"/>: from 2
        /// the water lays its sediment down where it slows; 1 keeps the ground of the maps made before. From 4 it
        /// lays none in lakes and wanders over flat ground, by <paramref name="seed"/>.
        /// </summary>
        public static DrainageOptions For(float waterLevel, int shape = ProceduralSettings.CurrentShape, uint seed = 0)
        {
            float w = waterLevel < 0f ? 0f : waterLevel > 1f ? 1f : waterLevel;
            return new DrainageOptions
            {
                ErosionSteps = 16,
                Erodibility = 0.004f,
                MaxCut = 40f,
                CutShare = 0.5f,
                Talus = 0.8f,
                RiverArea = 2.5e6f + (0.4e6f - 2.5e6f) * w,
                LakeMinDepth = 2.5f,
                LakeMinArea = 0.3e6f + (0.05e6f - 0.3e6f) * w,
                MinRiverCells = 8,
                Transport = 4f,
                Settling = shape >= 2 ? 0.3f : 0f,
                FillPerStep = 0.3f,
                MaxFill = 6f,
                StillWaterKeepsItsBed = shape >= 4,
                Wander = shape >= 4 ? Geology.GeoNoise.Hash(seed, 0x3A7E51u) | 1u : 0u,
            };
        }
    }

    /// <summary>
    /// What a map brings to its drainage besides its ground (issue #958, maps laid out by side): edge samples that
    /// keep the water in instead of letting it leave the map, and water coming in from beyond the map.
    /// </summary>
    public sealed class DrainageInputs
    {
        /// <summary>Per sample: true for an edge sample the water does not leave the map by. Null for none.</summary>
        public bool[] Closed;

        /// <summary>Per sample: the area whose water comes in there from beyond the map, square metres. Null for none.</summary>
        public float[] Inflow;

        /// <summary>What the landforms of the map do to its ground and its hollows (issue #961). Null for none.</summary>
        public DrainageShaper Shaper;
    }

    /// <summary>
    /// What shapes the ground besides water (issue #961), asked while the drainage is worked out:
    /// <see cref="LandformField"/>. A cell is an index of the grid.
    /// </summary>
    public abstract class DrainageShaper
    {
        /// <summary>How much faster and deeper than elsewhere running water cuts at a cell.</summary>
        public virtual float CutAt(int cell) => 1f;

        /// <summary>Changes <see cref="TerrainDrainage.Ground"/> after the erosion; the drainage is then worked out on the new ground.</summary>
        public virtual void Reshape(TerrainDrainage drainage, int[] order, int[] receiver, float[] area)
        {
        }

        /// <summary>A cell whose water never dries nor sinks, as a river's from beyond the map (the lake asked for in the middle); -1 for none.</summary>
        public virtual int Source => -1;

        /// <summary>Whether the hollow whose deepest cell is this one holds no lake; <paramref name="fed"/> when a river from beyond the map, or the lake asked for, runs into it.</summary>
        public virtual bool Sinks(int cell, bool fed) => false;

        /// <summary>Whether the water of the sink goes underground, to rise again where the ground no longer lets it.</summary>
        public virtual bool GoesUnder(int cell) => false;

        /// <summary>Whether the hollow whose deepest cell is this one holds a lake even when it is small.</summary>
        public virtual bool KeepsSmallLakes(int cell) => false;
    }

    /// <summary>
    /// Invented ground worn by water, and where its water drains (issue #958):
    /// once per map, on a coarse grid of the raw noise, a fixed number of rounds
    /// of erosion (running water cuts each cell towards the next one down,
    /// faster the more ground drains through it; slopes steeper than
    /// <see cref="DrainageOptions.Talus"/> slump), then flow directions and the
    /// area each cell drains. Hollows deep and wide enough hold lakes at the
    /// level they spill at; cells that drain enough carry rivers, which join at
    /// confluences and end in the sea, a lake or off the map. What the water cuts
    /// it carries down, and lays down where it slows: on the plains, in
    /// hollows and at the foot of slopes (never in the sea). Everything runs in
    /// one thread in a fixed order with ties broken by the cell's index, so every
    /// machine makes the same bytes. Unity-free; tested in .NET
    /// (<c>TerrainDrainageTests</c>).
    /// </summary>
    public sealed class TerrainDrainage
    {
        /// <summary>The grid: <see cref="Width"/> by <see cref="Length"/> samples, <see cref="Cell"/> metres apart; cell (i, j) is index j * Width + i.</summary>
        public readonly int Width, Length;

        public readonly float Cell, SeaLevel;

        public readonly DrainageOptions Options;

        /// <summary>The ground given, before erosion.</summary>
        public readonly float[] Raw;

        /// <summary>The ground worn by water.</summary>
        public readonly float[] Ground;

        /// <summary>The next cell down, where each cell's water goes (-1 at the sea and the map's edge).</summary>
        public int[] Receiver { get; private set; }

        /// <summary>The area each cell drains, itself included, square metres.</summary>
        public float[] Accumulation { get; private set; }

        /// <summary>The lake each cell is in, or -1.</summary>
        public int[] LakeOf { get; private set; }

        /// <summary>Each lake's water level: the height at which its hollow spills.</summary>
        public readonly List<float> LakeLevels = new List<float>();

        public readonly List<DrainageRiver> Rivers = new List<DrainageRiver>();

        // The edge samples the water does not leave by, and the water coming in from beyond the map (null for none).
        bool[] m_Closed;
        float[] m_Inflow;
        DrainageShaper m_Shaper; // null for none (issue #961)
        float[] m_Rise; // how much the way over flat ground rises at each cell, in Epsilon; null for the same everywhere (#1822)
        bool[] m_Still; // the cells under a lake when the wearing begins; null where sediment may fill them (#1822)

        /// <summary>The hollow with no way out each cell is in, or -1; null on a map with no landforms (issue #961).</summary>
        public int[] SinkOf { get; private set; }

        /// <summary>Each such hollow's deepest ground, and the height it would spill at.</summary>
        public readonly List<float> SinkFloors = new List<float>(), SinkLevels = new List<float>();

        /// <summary>The cells where water that went underground rises again.</summary>
        public readonly List<int> Springs = new List<int>();

        /// <summary>Per cell, whether water from beyond the map runs through it; null on a map with no landforms (issue #961).</summary>
        public bool[] Fed { get; private set; }

        /// <summary>A small lake's least depth, metres, and area, square metres, where landforms keep one (issue #961).</summary>
        internal const float SmallLakeDepth = 2f, SmallLakeArea = 0.04e6f;

        TerrainDrainage(int width, int length, float cell, float sea, float[] raw, DrainageOptions options)
        {
            Width = width;
            Length = length;
            Cell = cell;
            SeaLevel = sea;
            Raw = raw;
            Ground = (float[])raw.Clone();
            Options = options;
        }

        /// <summary>How much the water lowered (or the slumping raised) a cell, metres.</summary>
        public float CorrectionOf(int cell) => Ground[cell] - Raw[cell];

        /// <summary>The correction between the samples, bilinear, at grid coordinates (in cells from sample 0, clamped to the grid).</summary>
        public float CorrectionAt(float gx, float gz)
        {
            gx = gx < 0f ? 0f : gx > Width - 1 ? Width - 1 : gx;
            gz = gz < 0f ? 0f : gz > Length - 1 ? Length - 1 : gz;
            int i = Math.Min((int)gx, Width - 2), j = Math.Min((int)gz, Length - 2);
            float fx = gx - i, fz = gz - j;
            int c = j * Width + i;
            float a = CorrectionOf(c) + (CorrectionOf(c + 1) - CorrectionOf(c)) * fx;
            float b = CorrectionOf(c + Width) + (CorrectionOf(c + Width + 1) - CorrectionOf(c + Width)) * fx;
            return a + (b - a) * fz;
        }

        /// <summary>The lake of the sample nearest grid coordinates, or -1 (issue #958: the river flow joins a lake's rivers through it).</summary>
        public int LakeAt(float gx, float gz)
        {
            int i = (int)Math.Floor(gx + 0.5f), j = (int)Math.Floor(gz + 0.5f);
            if (i < 0 || j < 0 || i >= Width || j >= Length) return -1;
            return LakeOf[j * Width + i];
        }

        /// <summary>The level of a lake in the sample nearest grid coordinates or one beside it (the highest if several), else NaN.</summary>
        public float LakeLevelNear(float gx, float gz)
        {
            if (LakeLevels.Count == 0) return float.NaN;
            int ci = (int)Math.Floor(gx + 0.5f), cj = (int)Math.Floor(gz + 0.5f);
            float level = float.NaN;
            for (int j = cj - 1; j <= cj + 1; j++)
            {
                if (j < 0 || j >= Length) continue;
                for (int i = ci - 1; i <= ci + 1; i++)
                {
                    if (i < 0 || i >= Width) continue;
                    int lake = LakeOf[j * Width + i];
                    if (lake >= 0 && !(LakeLevels[lake] <= level)) level = LakeLevels[lake];
                }
            }

            return level;
        }

        /// <summary>
        /// Wears <paramref name="raw"/> (<paramref name="width"/> by <paramref name="length"/> samples,
        /// <paramref name="cell"/> metres apart) by water and works out its drainage. The array is not changed.
        /// </summary>
        public static TerrainDrainage Build(int width, int length, float cell, float seaLevel, float[] raw, DrainageOptions options) =>
            Build(width, length, cell, seaLevel, raw, options, null);

        /// <summary>
        /// As <see cref="Build(int, int, float, float, float[], DrainageOptions)"/>, with edges that keep the water in
        /// and water coming in from beyond the map (<paramref name="inputs"/>, issue #958; null for none). Should every
        /// edge be closed and no sea be on the map, the edges are all open after all: the water must leave somewhere.
        /// </summary>
        public static TerrainDrainage Build(int width, int length, float cell, float seaLevel, float[] raw, DrainageOptions options, DrainageInputs inputs)
        {
            if (width < 2 || length < 2) throw new ArgumentException("The grid needs at least 2 by 2 samples.");
            if (raw == null || raw.Length != width * length) throw new ArgumentException("The heights do not fit the grid.");
            var d = new TerrainDrainage(width, length, cell, seaLevel, raw, options);
            int n = width * length;
            if (inputs?.Closed != null && inputs.Closed.Length == n) d.m_Closed = inputs.Closed;
            if (inputs?.Inflow != null && inputs.Inflow.Length == n) d.m_Inflow = inputs.Inflow;
            d.m_Shaper = inputs?.Shaper;
            if (d.m_Closed != null)
            {
                bool any = false;
                for (int c = 0; c < n && !any; c++) any = d.IsOutlet(c);
                if (!any) d.m_Closed = null;
            }

            if (options.Wander != 0u) d.m_Rise = Wandering(width, length, options.Wander);
            var order = new int[n];
            var filled = new float[n];
            var receiver = new int[n];
            var area = new float[n];
            var delta = new float[n];
            bool settles = options.Settling > 0f && options.Transport > 0f && options.MaxFill > 0f;
            float[] before = settles ? new float[n] : null, load = settles ? new float[n] : null;

            for (int step = 0; step < options.ErosionSteps; step++)
            {
                d.Flood(d.Ground, Epsilon, filled, order);
                d.Receivers(filled, receiver);
                d.Accumulate(order, receiver, area);
                if (step == 0 && settles && options.StillWaterKeepsItsBed) d.m_Still = d.Standing(filled);
                if (settles) Array.Copy(d.Ground, before, n);
                d.Incise(order, receiver, area, filled);
                if (settles) d.Settle(order, receiver, area, filled, before, load);
                d.Slump(delta);
            }

            d.Flood(d.Ground, Epsilon, filled, order);
            d.Receivers(filled, receiver);
            d.Accumulate(order, receiver, area);
            if (d.m_Shaper != null)
            {
                d.m_Shaper.Reshape(d, order, receiver, area);
                d.Flood(d.Ground, Epsilon, filled, order);
                d.Receivers(filled, receiver);
                d.Accumulate(order, receiver, area);
                d.TraceFed(receiver);
            }

            d.Receiver = receiver;
            d.Accumulation = area;

            var level = new float[n];
            d.Flood(d.Ground, 0f, level, new int[n]);
            d.FindLakes(level);
            if (d.SinkFloors.Count > 0) d.Undrain(order);
            d.FindRivers();
            return d;
        }

        // The cells the water from beyond the map runs through, down to where it leaves (issue #961).
        void TraceFed(int[] receiver)
        {
            Fed = new bool[receiver.Length];
            SinkOf = new int[receiver.Length];
            for (int c = 0; c < receiver.Length; c++) SinkOf[c] = -1;
            int source = m_Shaper.Source;
            for (int start = 0; start < Fed.Length; start++)
            {
                if (start != source && !ComesIn(start)) continue;
                for (int c = start; c >= 0 && !Fed[c]; c = receiver[c]) Fed[c] = true;
            }
        }

        /// <summary>
        /// The area each cell drains once the sinks keep their water (issue #961): nothing runs on from a dry pan;
        /// what goes underground rises at a spring down the way the hollow would spill, on the first ground that is
        /// lower than its floor or no longer lets water through.
        /// </summary>
        void Undrain(int[] order)
        {
            float own = Cell * Cell;
            int n = Accumulation.Length;
            float[] area = Accumulation;
            for (int c = 0; c < n; c++) area[c] = m_Inflow != null ? own + m_Inflow[c] : own;
            var spring = new int[SinkFloors.Count];
            for (int k = 0; k < spring.Length; k++) spring[k] = -2;
            for (int k = order.Length - 1; k >= 0; k--)
            {
                int c = order[k], r = Receiver[c];
                if (r < 0) continue;
                int sink = SinkOf[c];
                if (sink < 0 || SinkOf[r] == sink)
                {
                    area[r] += area[c];
                    continue;
                }

                if (!m_Shaper.GoesUnder(c)) continue;
                if (spring[sink] == -2)
                {
                    int at = r;
                    while (Receiver[at] >= 0 && m_Shaper.GoesUnder(at) && Ground[at] >= SinkFloors[sink]) at = Receiver[at];
                    spring[sink] = at;
                    if (Receiver[at] >= 0 && SinkOf[at] < 0 && LakeOf[at] < 0) Springs.Add(at);
                }

                area[spring[sink]] += area[c];
            }
        }

        /// <summary>How much higher than the cell it came from the water routed over a hollow stands, metres: so every cell has a way down.</summary>
        const float Epsilon = 1e-3f;

        /// <summary>
        /// How much the way over flat ground rises at each cell, in <see cref="Epsilon"/> (issue #1822): patches some cells
        /// across, easy and hard to cross, so the least way through them winds.
        /// </summary>
        static float[] Wandering(int width, int length, uint seed)
        {
            var rise = new float[width * length];
            for (int j = 0; j < length; j++)
            {
                for (int i = 0; i < width; i++)
                {
                    double v = 0.65 * Geology.GeoNoise.Value(seed, i / 9.0, j / 9.0) + 0.35 * Geology.GeoNoise.Value(seed ^ 0x51C3u, i / 3.5, j / 3.5);
                    rise[j * width + i] = (float)(0.15 + 6.0 * v * v);
                }
            }

            return rise;
        }

        // The cells more than 5 cm under the water of a hollow as deep and large as a lake.
        bool[] Standing(float[] filled)
        {
            var still = new bool[filled.Length];
            var seen = new bool[filled.Length];
            var hollow = new List<int>();
            for (int start = 0; start < still.Length; start++)
            {
                if (seen[start] || !(filled[start] - Ground[start] > 0.05f)) continue;
                hollow.Clear();
                hollow.Add(start);
                seen[start] = true;
                float deepest = 0f;
                for (int k = 0; k < hollow.Count; k++)
                {
                    int c = hollow[k], i = c % Width, j = c / Width;
                    deepest = Math.Max(deepest, filled[c] - Ground[c]);
                    for (int e = 0; e < 4; e++)
                    {
                        int ni = i + s_Dx[e], nj = j + s_Dz[e];
                        if (ni < 0 || nj < 0 || ni >= Width || nj >= Length) continue;
                        int nb = nj * Width + ni;
                        if (seen[nb] || !(filled[nb] - Ground[nb] > 0.05f)) continue;
                        seen[nb] = true;
                        hollow.Add(nb);
                    }
                }

                if (deepest < Options.LakeMinDepth || hollow.Count * Cell * Cell < Options.LakeMinArea) continue;
                foreach (int c in hollow) still[c] = true;
            }

            return still;
        }

        /// <summary>Whether water comes in at a cell from beyond the map (#958, <see cref="DrainageInputs.Inflow"/>).</summary>
        bool ComesIn(int c) => m_Inflow != null && m_Inflow[c] > 0f;

        bool IsOutlet(int c)
        {
            if (Ground[c] <= SeaLevel) return true;
            int i = c % Width, j = c / Width;
            return (i == 0 || j == 0 || i == Width - 1 || j == Length - 1) && (m_Closed == null || !m_Closed[c]);
        }

        // The eight neighbours, in a fixed order.
        static readonly int[] s_Dx = { 1, -1, 0, 0, 1, -1, 1, -1 };
        static readonly int[] s_Dz = { 0, 0, 1, -1, 1, 1, -1, -1 };

        /// <summary>
        /// Priority flood from the edges and the sea: fills every hollow to the level it spills at, raised by
        /// <paramref name="epsilon"/> a cell along the way when it is above 0 (more or less where the water wanders,
        /// <see cref="DrainageOptions.Wander"/>), and lists the cells in the order they
        /// were reached, lowest first (so each cell comes after the one its water runs to).
        /// </summary>
        void Flood(float[] h, float epsilon, float[] filled, int[] order)
        {
            int n = Width * Length;
            var done = new bool[n];
            var heap = new CellHeap(n);
            for (int c = 0; c < n; c++)
            {
                if (!IsOutlet(c)) continue;
                filled[c] = h[c];
                done[c] = true;
                heap.Push(h[c], c);
            }

            int k = 0;
            while (heap.Count > 0)
            {
                int c = heap.Pop();
                order[k++] = c;
                int i = c % Width, j = c / Width;
                for (int e = 0; e < 8; e++)
                {
                    int ni = i + s_Dx[e], nj = j + s_Dz[e];
                    if (ni < 0 || nj < 0 || ni >= Width || nj >= Length) continue;
                    int nb = nj * Width + ni;
                    if (done[nb]) continue;
                    done[nb] = true;
                    filled[nb] = Math.Max(h[nb], filled[c] + (m_Rise == null ? epsilon : epsilon * m_Rise[nb]));
                    // Above 4,096 m a float's step is 0.49 mm and the least rise rounds to nothing: the cell would have no way down
                    // (generator 4, #1822). Read back from the array, so it is the stored float on Mono too. Lake levels (0) stay flat.
                    if (m_Rise != null && epsilon > 0f && filled[nb] <= filled[c]) filled[nb] = NextUp(filled[c]);
                    heap.Push(filled[nb], nb);
                }
            }
        }

        // The next float above a finite number.
        static float NextUp(float v)
        {
            if (v == 0f) return float.Epsilon;
            int bits = BitConverter.SingleToInt32Bits(v);
            return BitConverter.Int32BitsToSingle(v > 0f ? bits + 1 : bits - 1);
        }

        /// <summary>Steepest way down over the filled ground, ties to the first neighbour in the fixed order; -1 for outlets.</summary>
        void Receivers(float[] filled, int[] receiver)
        {
            float diagonal = Cell * 1.41421356f;
            for (int c = 0; c < receiver.Length; c++)
            {
                receiver[c] = -1;
                if (IsOutlet(c)) continue;
                int i = c % Width, j = c / Width;
                float best = 0f;
                for (int e = 0; e < 8; e++)
                {
                    int ni = i + s_Dx[e], nj = j + s_Dz[e];
                    if (ni < 0 || nj < 0 || ni >= Width || nj >= Length) continue; // a closed edge's sample
                    int nb = nj * Width + ni;
                    float drop = filled[c] - filled[nb];
                    if (!(drop > 0f)) continue;
                    float slope = drop / (e < 4 ? Cell : diagonal);
                    if (slope > best)
                    {
                        best = slope;
                        receiver[c] = nb;
                    }
                }
            }
        }

        /// <summary>The area draining through each cell: its own, plus all that flows into it, from the highest down.</summary>
        void Accumulate(int[] order, int[] receiver, float[] area)
        {
            float own = Cell * Cell;
            for (int c = 0; c < area.Length; c++) area[c] = m_Inflow != null ? own + m_Inflow[c] : own;
            for (int k = order.Length - 1; k >= 0; k--)
            {
                int c = order[k];
                if (receiver[c] >= 0) area[receiver[c]] += area[c];
            }
        }

        /// <summary>
        /// Running water cuts each land cell towards the cell its water runs to (implicitly, from the sea up, so it
        /// is stable however much drains): never below that cell, nor deeper than the options allow, nor below the
        /// sea. Water standing in a hollow does not cut.
        /// </summary>
        void Incise(int[] order, int[] receiver, float[] area, float[] filled)
        {
            float diagonal = Cell * 1.41421356f;
            foreach (int c in order)
            {
                int r = receiver[c];
                if (r < 0) continue;
                float h = Ground[c];
                if (h <= SeaLevel || filled[c] - h > 0.01f || h <= Ground[r]) continue;
                bool straight = c % Width == r % Width || c / Width == r / Width;
                float eased = m_Shaper != null ? m_Shaper.CutAt(c) : 1f;
                float f = eased * Options.Erodibility * (float)Math.Sqrt(area[c]) / (straight ? Cell : diagonal);
                float cut = (h + f * Ground[r]) / (1f + f);
                float raw = Raw[c];
                float floor = Math.Max(raw - Math.Min(eased * Options.MaxCut, Options.CutShare * (raw - SeaLevel)), Math.Min(raw, SeaLevel + 0.5f));
                Ground[c] = Math.Min(h, Math.Max(cut, floor));
            }
        }

        /// <summary>
        /// Sediment (issue #958): from the highest cell down, the water carries what it cut in this round and what
        /// came from above; where it can carry less (a gentler slope, standing water) a share of the rest settles,
        /// at most <see cref="DrainageOptions.FillPerStep"/> a round, <see cref="DrainageOptions.MaxFill"/> in all
        /// above the ground given, and in a hollow at most half the depth of the water over it (water deeper than
        /// half a metre carries nothing on); from generator 4 none settles in a lake
        /// (<see cref="DrainageOptions.StillWaterKeepsItsBed"/>). What reaches the sea or the map's
        /// edge is gone: the sea floor is never raised. Depths are metres over a cell, so the ground is conserved.
        /// </summary>
        void Settle(int[] order, int[] receiver, float[] area, float[] filled, float[] before, float[] load)
        {
            Array.Clear(load, 0, load.Length);
            float diagonal = Cell * 1.41421356f;
            for (int k = order.Length - 1; k >= 0; k--)
            {
                int c = order[k];
                int r = receiver[c];
                if (r < 0) continue;
                float h = Ground[c];
                float carried = load[c] + Math.Max(0f, before[c] - h);
                if (h > SeaLevel && carried > 0f && (m_Still == null || !m_Still[c]))
                {
                    float still = filled[c] - h; // the depth of water standing over it, in a hollow
                    bool standing = still > 0.5f;
                    bool straight = c % Width == r % Width || c / Width == r / Width;
                    float slope = standing ? 0f : Math.Max(0f, before[c] - before[r]) / (straight ? Cell : diagonal); // the slope the water ran down this round
                    float capacity = Options.Transport * (float)Math.Sqrt(area[c]) * slope;
                    if (carried > capacity)
                    {
                        float room = Math.Min(Options.FillPerStep, Raw[c] + Options.MaxFill - h);
                        if (still > 0.01f) room = Math.Min(room, 0.5f * still);
                        float drop = Math.Min((carried - capacity) * Options.Settling, room);
                        if (drop > 0f)
                        {
                            Ground[c] = h + drop;
                            carried -= drop;
                        }
                    }
                }

                load[r] += carried;
            }
        }

        /// <summary>Slopes steeper than the talus slump: a quarter of the excess moves down, between each pair of land cells side by side, all at once.</summary>
        void Slump(float[] delta)
        {
            Array.Clear(delta, 0, delta.Length);
            float limit = Options.Talus * Cell;
            for (int j = 0; j < Length; j++)
            {
                for (int i = 0; i < Width; i++)
                {
                    int c = j * Width + i;
                    if (Ground[c] <= SeaLevel) continue;
                    for (int e = 0; e < 2; e++)
                    {
                        int ni = i + (e == 0 ? 1 : 0), nj = j + (e == 0 ? 0 : 1);
                        if (ni >= Width || nj >= Length) continue;
                        int nb = nj * Width + ni;
                        if (Ground[nb] <= SeaLevel) continue;
                        float drop = Ground[c] - Ground[nb];
                        float excess = Math.Abs(drop) - limit;
                        if (!(excess > 0f)) continue;
                        float moved = 0.25f * excess;
                        if (drop > 0f)
                        {
                            delta[c] -= moved;
                            delta[nb] += moved;
                        }
                        else
                        {
                            delta[c] += moved;
                            delta[nb] -= moved;
                        }
                    }
                }
            }

            for (int c = 0; c < delta.Length; c++) Ground[c] += delta[c];
        }

        /// <summary>Hollows that hold a lake: cells under their spill level, joined side by side, deep and wide enough.</summary>
        void FindLakes(float[] level)
        {
            int n = Width * Length;
            var lakeOf = new int[n];
            for (int c = 0; c < n; c++) lakeOf[c] = -1;
            var seen = new bool[n];
            var queue = new List<int>();
            for (int start = 0; start < n; start++)
            {
                if (seen[start] || !(level[start] - Ground[start] > 0.05f)) continue;
                queue.Clear();
                queue.Add(start);
                seen[start] = true;
                float top = float.MinValue, bottom = float.MaxValue;
                int deepest = start;
                bool fed = false;
                for (int q = 0; q < queue.Count; q++)
                {
                    int c = queue[q];
                    top = Math.Max(top, level[c]);
                    if (Ground[c] < bottom) deepest = c;
                    bottom = Math.Min(bottom, Ground[c]);
                    fed |= Fed != null && Fed[c];
                    int i = c % Width, j = c / Width;
                    for (int e = 0; e < 4; e++)
                    {
                        int ni = i + s_Dx[e], nj = j + s_Dz[e];
                        if (ni < 0 || nj < 0 || ni >= Width || nj >= Length) continue;
                        int nb = nj * Width + ni;
                        if (seen[nb] || !(level[nb] - Ground[nb] > 0.05f)) continue;
                        seen[nb] = true;
                        queue.Add(nb);
                    }
                }

                if (m_Shaper != null)
                {
                    // Landforms (issue #961): a hollow with no way out, or a small lake in a crater or a cirque.
                    bool sinks = m_Shaper.Sinks(deepest, fed);
                    bool small = top - bottom >= SmallLakeDepth && queue.Count * Cell * Cell >= SmallLakeArea;
                    if (sinks && small)
                    {
                        foreach (int c in queue) SinkOf[c] = SinkFloors.Count;
                        SinkFloors.Add(bottom);
                        SinkLevels.Add(top);
                    }

                    if (sinks) continue;
                    if (small && m_Shaper.KeepsSmallLakes(deepest))
                    {
                        foreach (int c in queue) lakeOf[c] = LakeLevels.Count;
                        LakeLevels.Add(top);
                        continue;
                    }
                }

                if (top - bottom < Options.LakeMinDepth || queue.Count * Cell * Cell < Options.LakeMinArea) continue;
                int lake = LakeLevels.Count;
                LakeLevels.Add(top);
                foreach (int c in queue) lakeOf[c] = lake;
            }

            LakeOf = lakeOf;
        }

        /// <summary>
        /// The rivers: cells on land, not in a lake, that drain at least <see cref="DrainageOptions.RiverArea"/>. Each
        /// river cell continues the river of the river cell above it that drains most (ties to the lower index); the
        /// others end there, joining it. A river rises where no river runs in, or leaves a lake.
        /// </summary>
        void FindRivers()
        {
            int n = Width * Length;
            int[] receiver = Receiver;
            float[] area = Accumulation;
            var river = new bool[n];
            for (int c = 0; c < n; c++)
            {
                // A river coming in from beyond the map (#958) is a river where it comes in, even where a lake stands against that edge.
                river[c] = receiver[c] >= 0 && (LakeOf[c] < 0 || ComesIn(c)) && (SinkOf == null || SinkOf[c] < 0) && Ground[c] > SeaLevel && area[c] >= Options.RiverArea;
            }

            var main = new int[n];
            var fromLake = new int[n];
            var mainArea = new float[n];
            var lakeArea = new float[n];
            for (int c = 0; c < n; c++)
            {
                main[c] = -1;
                fromLake[c] = -1;
            }

            for (int c = 0; c < n; c++)
            {
                int r = receiver[c];
                if (r < 0 || !river[r]) continue;
                if (river[c] && area[c] > mainArea[r])
                {
                    mainArea[r] = area[c];
                    main[r] = c;
                }
                else if (LakeOf[c] >= 0 && area[c] > lakeArea[r])
                {
                    lakeArea[r] = area[c];
                    fromLake[r] = c;
                }
            }

            var owner = new int[n];
            for (int c = 0; c < n; c++) owner[c] = -1;
            var joinsAt = new List<int>();
            var cells = new List<int>();
            for (int source = 0; source < n; source++)
            {
                if (!river[source] || main[source] >= 0) continue;
                cells.Clear();
                var r = new DrainageRiver();
                if (fromLake[source] >= 0 && !ComesIn(source))
                {
                    cells.Add(fromLake[source]);
                    r.FromLake = LakeOf[fromLake[source]];
                }

                int index = Rivers.Count;
                int at = source, join = -1;
                cells.Add(at);
                owner[at] = index;
                while (true)
                {
                    int next = receiver[at];
                    cells.Add(next);
                    if (LakeOf[next] >= 0)
                    {
                        r.End = DrainageEnd.Lake;
                        r.Into = LakeOf[next];
                        break;
                    }

                    if (SinkOf != null && SinkOf[next] >= 0)
                    {
                        r.End = DrainageEnd.Sink;
                        r.Into = SinkOf[next];
                        break;
                    }

                    if (Ground[next] <= SeaLevel)
                    {
                        r.End = DrainageEnd.Sea;
                        break;
                    }

                    if (receiver[next] < 0)
                    {
                        r.End = DrainageEnd.Edge;
                        break;
                    }

                    if (main[next] != at)
                    {
                        r.End = DrainageEnd.Joins;
                        join = next;
                        break;
                    }

                    owner[next] = index;
                    at = next;
                }

                r.Cells = cells.ToArray();
                Rivers.Add(r);
                joinsAt.Add(join);
            }

            for (int k = 0; k < Rivers.Count; k++)
            {
                if (joinsAt[k] >= 0) Rivers[k].Into = owner[joinsAt[k]];
            }

            DropShort();
        }

        /// <summary>Drops the short rivers that rise on land and that nothing joins, and numbers the rest again.</summary>
        void DropShort()
        {
            var joined = new int[Rivers.Count];
            foreach (DrainageRiver r in Rivers)
            {
                if (r.End == DrainageEnd.Joins && r.Into >= 0) joined[r.Into]++;
            }

            var newIndex = new int[Rivers.Count];
            var kept = new List<DrainageRiver>();
            for (int k = 0; k < Rivers.Count; k++)
            {
                DrainageRiver r = Rivers[k];
                // A river that comes in from beyond the map stays however short: it is where the player put a river (#958).
                bool drop = joined[k] == 0 && r.FromLake < 0 && r.Cells.Length < Options.MinRiverCells && !ComesIn(r.Cells[0]);
                newIndex[k] = drop ? -1 : kept.Count;
                if (!drop) kept.Add(r);
            }

            foreach (DrainageRiver r in kept)
            {
                if (r.End == DrainageEnd.Joins) r.Into = r.Into >= 0 ? newIndex[r.Into] : -1;
            }

            Rivers.Clear();
            Rivers.AddRange(kept);
        }

        /// <summary>A binary heap of cells by height, ties to the lower index, so the order is the same everywhere.</summary>
        sealed class CellHeap
        {
            readonly float[] m_Key;
            readonly int[] m_Cell;
            public int Count { get; private set; }

            public CellHeap(int capacity)
            {
                m_Key = new float[capacity];
                m_Cell = new int[capacity];
            }

            bool Less(int a, int b) => m_Key[a] < m_Key[b] || (m_Key[a] == m_Key[b] && m_Cell[a] < m_Cell[b]);

            void Swap(int a, int b)
            {
                (m_Key[a], m_Key[b]) = (m_Key[b], m_Key[a]);
                (m_Cell[a], m_Cell[b]) = (m_Cell[b], m_Cell[a]);
            }

            public void Push(float key, int cell)
            {
                int k = Count++;
                m_Key[k] = key;
                m_Cell[k] = cell;
                while (k > 0)
                {
                    int parent = (k - 1) >> 1;
                    if (!Less(k, parent)) break;
                    Swap(k, parent);
                    k = parent;
                }
            }

            public int Pop()
            {
                int top = m_Cell[0];
                Count--;
                if (Count > 0)
                {
                    m_Key[0] = m_Key[Count];
                    m_Cell[0] = m_Cell[Count];
                    int k = 0;
                    while (true)
                    {
                        int l = 2 * k + 1, r = l + 1, least = k;
                        if (l < Count && Less(l, least)) least = l;
                        if (r < Count && Less(r, least)) least = r;
                        if (least == k) break;
                        Swap(k, least);
                        k = least;
                    }
                }

                return top;
            }
        }
    }
}
