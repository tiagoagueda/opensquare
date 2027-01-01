using System;
using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Utilities
{
    /// <summary>Sewage going into a river, lake or the sea at a point: a works' overflow, its treated effluent, a storm outfall.</summary>
    public readonly struct WaterSpill
    {
        public readonly float X, Z;

        /// <summary>Millilitres per second, as raw sewage (treated effluent and storm water count as a small share of their flow).</summary>
        public readonly long MlPerS;

        /// <summary>The flow of the river it goes into, m³/s (issue #393); 0 where not known: the model's <see cref="SurfaceWaterPollution.ReferenceFlowM3PerS"/>.</summary>
        public readonly float RiverM3PerS;

        public WaterSpill(float x, float z, long mlPerS, float riverM3PerS = 0f)
        {
            X = x;
            Z = z;
            MlPerS = mlPerS;
            RiverM3PerS = riverM3PerS;
        }
    }

    /// <summary>
    /// Sewage in the rivers, lakes and sea of the map (issue #114): a saved
    /// number layer (<see cref="LayerName"/>) of parts per million of raw
    /// sewage in the water, in cells of <see cref="CellMetres"/>. Spills go
    /// into the water cell nearest them. On the map's rivers (issue #1814) it
    /// goes the way the river's line runs (<see cref="RiverCourse"/>), however
    /// level the water, at the river's own speed, several cells a step, and
    /// never back up. Elsewhere, each step, flowing water (a cell
    /// whose neighbour's surface is lower) carries half of what it holds one
    /// cell downstream and spreads a little to the sides, still water (lakes,
    /// the sea) spreads to its neighbours, cells on the map's
    /// edge let some out of the map, and everything fades (bacteria die,
    /// sunlight, mixing into water the cells do not hold). Land cells hold
    /// nothing. A river's outfall cell settles near the spill over
    /// <see cref="ReferenceFlowM3PerS"/>: 50 L/s of raw sewage is about 1 %.
    /// Effects: water intakes downstream need more treatment and give less
    /// (<see cref="ExtraTreatmentPermille"/>, <see cref="IntakeOutputPermille"/>),
    /// and homes along dirty water lose amenity (<see cref="ShoreNuisancePermille"/>).
    /// Deterministic: fixed iteration, cells visited in a fixed order, no time or random input.
    /// </summary>
    public sealed class SurfaceWaterPollution
    {
        public const string LayerName = "water-pollution";

        /// <summary>Size of a cell, metres: fine enough to find a 10 m stream between samples.</summary>
        public const float CellMetres = 32f;

        /// <summary>Most a cell can hold: undiluted sewage.</summary>
        public const float MaxPpm = 1_000_000f;

        /// <summary>A cell this clean counts as clean.</summary>
        public const float NegligiblePpm = 0.01f;

        /// <summary>Seconds of one transport iteration.</summary>
        public const long IterationSeconds = 300;

        /// <summary>Most iterations in one step (a long pause between solves).</summary>
        public const int MaxIterations = 24;

        /// <summary>A river's flow that dilutes a spill at the outfall where the river's own flow is not known, m³/s.</summary>
        public const float ReferenceFlowM3PerS = 5f;

        /// <summary>Least flow a spill is diluted by, m³/s: a dry stream bed still has some water to mix into.</summary>
        public const float MinDilutionM3PerS = 0.05f;

        /// <summary>The flow that dilutes a spill: its river's (issue #393) when known, else the reference flow.</summary>
        public static float DilutionFlow(in WaterSpill s) =>
            s.RiverM3PerS > 0f ? Math.Max(MinDilutionM3PerS, s.RiverM3PerS) : ReferenceFlowM3PerS;

        /// <summary>Share of a flowing cell's load carried one cell downstream per iteration.</summary>
        public const float MoveShare = 0.5f;

        /// <summary>Share of a flowing cell's load spread to each water neighbour per iteration (across the river, into a lake).</summary>
        public const float FlowingSpread = 0.04f;

        /// <summary>Share of a still cell's load spread to each water neighbour per iteration.</summary>
        public const float StillSpread = 0.2f;

        /// <summary>Share of a still cell on the map's edge let out of the map per iteration (the open sea, the river beyond).</summary>
        public const float EdgeLoss = 0.1f;

        /// <summary>What a flowing cell keeps per iteration (half-life about 5 hours).</summary>
        public const float FlowingKeep = 0.989f;

        /// <summary>Speed a river carries the dirt at, m/s: the river model's own.</summary>
        public const float RiverSpeedMPerS = (float)Terrain.RiverFlow.ChannelSpeed;

        /// <summary>What a river's water keeps per iteration, 300 m further down: half is left after about 5 km, so a plume reaches kilometres.</summary>
        public const float RiverKeep = 0.96f;

        /// <summary>Share of a river cell's load that crosses to each neighbour beside it with every hop downstream.</summary>
        public const float RiverSpread = 0.01f;

        /// <summary>What a still cell keeps per iteration (half-life about 3 hours: sunlight, mixing with deeper water).</summary>
        public const float StillKeep = 0.98f;

        /// <summary>A neighbour's surface must be this much lower for the water to flow to it, metres.</summary>
        public const float MinDropM = 0.02f;

        /// <summary>Longest dry stretch of a river's line that its water still crosses, metres: a dam, a culvert, a wide bridge.</summary>
        public const float GapM = 400f;

        /// <summary>How far from a spill or an intake the water is looked for, metres.</summary>
        public const float ReachM = 96f;

        /// <summary>Above this, unfit for bathing and intakes need more treatment (about the EU's limit for poor bathing water).</summary>
        public const float BathingLimitPpm = 100f;

        /// <summary>Treatment costs twice as much energy and chemicals at this level.</summary>
        public const float HeavyTreatmentPpm = 2_000f;

        /// <summary>An intake shuts at this level: the works cannot make it drinkable.</summary>
        public const float IntakeClosePpm = 20_000f;

        /// <summary>Share of treated effluent that still counts as raw sewage, thousandths.</summary>
        public const int TreatedEffluentPermille = 5;

        /// <summary>Share of storm water that counts as raw sewage (street dirt, misconnections), thousandths.</summary>
        public const int StormWaterPermille = 1;

        /// <summary>How far homes feel dirty water (smell, no swimming, a spoiled view), metres.</summary>
        public const float ShoreReachM = 100f;

        /// <summary>
        /// A spill's ppm over the reference flow, times this, goes in each
        /// iteration: a flowing cell keeps r = keep x (1 - move - 4 x spread) of
        /// what it holds after the spill, so it settles at the spill's ppm when
        /// it takes (1 - r) / r of it each time.
        /// </summary>
        static readonly float InjectScale = (1f - FlowingKeep * (1f - MoveShare - 4f * FlowingSpread)) / (FlowingKeep * (1f - MoveShare - 4f * FlowingSpread));

        readonly Func<float, float, float> m_SurfaceAt;
        readonly Dictionary<int, float> m_Surface = new Dictionary<int, float>();
        readonly Dictionary<int, int> m_Down = new Dictionary<int, int>();
        readonly RiverCourse m_Course;
        readonly Func<float, float, bool> m_StillAt;
        readonly Dictionary<int, LinePlace> m_Lines = new Dictionary<int, LinePlace>();
        readonly Dictionary<int, RiverCell> m_Rivers = new Dictionary<int, RiverCell>();
        readonly Dictionary<int, bool> m_Still = new Dictionary<int, bool>();
        readonly Dictionary<int, Feed> m_Feeds = new Dictionary<int, Feed>();

        /// <summary>The cells: parts per million of raw sewage. Saved with the game (<c>core.number-layers</c>).</summary>
        public NumberLayer Layer { get; }

        /// <summary>
        /// The model over <paramref name="layer"/>, reading the water surface
        /// with <paramref name="waterSurfaceAt"/> (x, z to height; NaN where dry).
        /// <paramref name="course"/> gives the way the rivers run (null: none
        /// known), <paramref name="stillAt"/> where a lake or a reservoir
        /// stands over one.
        /// </summary>
        public SurfaceWaterPollution(NumberLayer layer, Func<float, float, float> waterSurfaceAt, RiverCourse course = null, Func<float, float, bool> stillAt = null)
        {
            m_Course = course;
            m_StillAt = stillAt;
            Layer = layer ?? throw new ArgumentNullException(nameof(layer));
            m_SurfaceAt = waterSurfaceAt ?? throw new ArgumentNullException(nameof(waterSurfaceAt));
        }

        /// <summary>The layer on a map's set, made if missing.</summary>
        public static NumberLayer LayerOf(NumberLayerSet set) =>
            set.GetOrCreateMetres(LayerName, NumberLayerKind.Saved, CellMetres, 0f, 0f, MaxPpm, NegligiblePpm);

        /// <summary>Forget where the water is (the water changed); read again as needed.</summary>
        public void ForgetWater()
        {
            m_Surface.Clear();
            m_Down.Clear();
            m_Rivers.Clear();
            m_Still.Clear();
            m_Feeds.Clear();
        }

        // ---- Where the water is ---------------------------------------------

        int Index(int i, int j) => j * Layer.CellsX + i;

        /// <summary>The water surface over a cell, NaN for land: the mean of nine points across it that are wet.</summary>
        float Surface(int i, int j)
        {
            int key = Index(i, j);
            if (m_Surface.TryGetValue(key, out float s)) return s;
            float cx = Layer.CellX(i), cz = Layer.CellZ(j), step = Layer.CellSize / 3f;
            double sum = 0;
            int wet = 0;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    float w = m_SurfaceAt(cx + dx * step, cz + dz * step);
                    if (float.IsNaN(w)) continue;
                    sum += w;
                    wet++;
                }
            }

            s = wet == 0 ? float.NaN : (float)(sum / wet);
            m_Surface[key] = s;
            return s;
        }

        /// <summary>Whether cell (i, j) is water.</summary>
        public bool IsWater(int i, int j) =>
            i >= 0 && j >= 0 && i < Layer.CellsX && j < Layer.CellsZ && !float.IsNaN(Surface(i, j));

        static readonly int[] s_Di = { 1, -1, 0, 0 };
        static readonly int[] s_Dj = { 0, 0, 1, -1 };

        /// <summary>The neighbour (as a cell index) a water cell flows to, -1 for still water: the lowest whose surface is <see cref="MinDropM"/> lower.</summary>
        int Downstream(int i, int j)
        {
            int key = Index(i, j);
            if (m_Down.TryGetValue(key, out int down)) return down;
            float here = Surface(i, j);
            down = -1;
            float best = here - MinDropM;
            for (int n = 0; n < 4; n++)
            {
                int ni = i + s_Di[n], nj = j + s_Dj[n];
                if (!IsWater(ni, nj)) continue;
                float there = Surface(ni, nj);
                if (there < best)
                {
                    best = there;
                    down = Index(ni, nj);
                }
            }

            m_Down[key] = down;
            return down;
        }

        // ---- Rivers (issue #1814) ---------------------------------------------

        /// <summary>Not a river cell; the water leaves the map from it.</summary>
        const int NotRiver = -1, OffMap = -2;

        /// <summary>Where a cell lies on the rivers' lines; it depends on the lines alone, so it is worked out once.</summary>
        struct LinePlace
        {
            public bool On, Wide;
            public int Stretch;
            public float MetresLeft, X, Z, WayX, WayZ;
        }

        /// <summary>A river cell: the cell its water goes to (and a second, where the river runs aslant of the cells), the share that goes to each with each hop, and the neighbours beside it.</summary>
        struct RiverCell
        {
            public int Down, Down2;
            public bool IntoStill;
            public float Share, Share2;
            public int Sides, Side0, Side1, Side2;

            public readonly int Side(int n) => n == 0 ? Side0 : n == 1 ? Side1 : Side2;
        }

        /// <summary>Hops in an iteration: enough that water going from corner to corner keeps up with the river.</summary>
        int Hops => Math.Max(1, (int)Math.Ceiling(RiverSpeedMPerS * IterationSeconds / (Layer.CellSize * 0.7f)));

        LinePlace LineOf(int i, int j)
        {
            int key = Index(i, j);
            if (m_Lines.TryGetValue(key, out LinePlace line)) return line;
            line.On = m_Course.TryAt(Layer.CellX(i), Layer.CellZ(j), out line.Stretch, out line.MetresLeft, out line.X, out line.Z, out line.WayX, out line.WayZ, out line.Wide);
            m_Lines[key] = line;
            return line;
        }

        /// <summary>Whether a cell is water of a lake or a reservoir.</summary>
        bool StillWater(int i, int j)
        {
            if (m_StillAt == null || !IsWater(i, j)) return false;
            int key = Index(i, j);
            if (!m_Still.TryGetValue(key, out bool still)) m_Still[key] = still = m_StillAt(Layer.CellX(i), Layer.CellZ(j));
            return still;
        }

        /// <summary>Metres of river left below a cell, NaN where it is not a river's water: dry, a lake or reservoir, or no river's line in reach over open water.</summary>
        float MetresLeft(int i, int j)
        {
            if (m_Course == null || !IsWater(i, j)) return float.NaN;
            LinePlace line = LineOf(i, j);
            if (!line.On || StillWater(i, j)) return float.NaN;
            float x = Layer.CellX(i), z = Layer.CellZ(j);
            if (line.Wide)
            {
                float dx = line.X - x, dz = line.Z - z;
                int steps = (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dz)) / Layer.CellSize);
                for (int s = 1; s < steps; s++)
                {
                    Layer.CellOf(x + dx * s / steps, z + dz * s / steps, out int ci, out int cj);
                    if (!IsWater(ci, cj)) return float.NaN;
                }
            }

            return line.MetresLeft;
        }

        /// <summary>
        /// Whether a river cell on the way from a place lies further down: less river is left below it, or as much where both
        /// are nearest to the same point of the line (behind its start, outside a bend) and it runs alike.
        /// </summary>
        bool IsAhead(in LinePlace from, int i, int j)
        {
            float there = MetresLeft(i, j);
            if (there != from.MetresLeft) return there < from.MetresLeft;
            LinePlace line = LineOf(i, j);
            return line.Stretch == from.Stretch && line.WayX == from.WayX && line.WayZ == from.WayZ;
        }

        /// <summary>
        /// How a river cell passes its water on: to the neighbours ahead of it
        /// along the river's line, east or west and north or south, as much to
        /// each as the river goes that way, so the dirt keeps its place across
        /// a river that runs aslant; into the lake or reservoir ahead, however
        /// far the line runs on under it; where neither is water, to the one with
        /// the least river left below it (past a gap of a cell where a bridge or a
        /// narrow place breaks the water), else on along the line to the next
        /// water (<see cref="GapM"/>), at a river's end into the sea it runs
        /// into, or off the map. <see cref="RiverCell.Down"/> is
        /// <see cref="NotRiver"/> for all other water.
        /// </summary>
        RiverCell RiverAt(int key)
        {
            if (m_Rivers.TryGetValue(key, out RiverCell cell)) return cell;
            int i = key % Layer.CellsX, j = key / Layer.CellsX;
            float size = Layer.CellSize, here = MetresLeft(i, j), share = 0f;
            cell.Down = cell.Down2 = NotRiver;
            float hop = RiverSpeedMPerS * IterationSeconds / Hops;
            if (!float.IsNaN(here))
            {
                LinePlace line = LineOf(i, j);
                int di0 = Math.Sign(line.WayX), dj0 = Math.Sign(line.WayZ);
                float across = Math.Abs(line.WayX) * hop / size, along = Math.Abs(line.WayZ) * hop / size;
                bool east = di0 != 0 && IsAhead(line, i + di0, j), north = dj0 != 0 && IsAhead(line, i, j + dj0);
                if (east || north)
                {
                    cell.Down = east ? Index(i + di0, j) : Index(i, j + dj0);
                    share = east && north ? across : across + along;
                    if (east && north)
                    {
                        cell.Down2 = Index(i, j + dj0);
                        cell.Share2 = along;
                    }
                }
                else if (across >= along ? StillWater(i + di0, j) : StillWater(i, j + dj0))
                {
                    cell.Down = across >= along ? Index(i + di0, j) : Index(i, j + dj0);
                    cell.IntoStill = true;
                    share = across + along;
                }

                float best = here - size * 0.1f, lowest = here - size * 4f;
                for (int ring = 1; ring <= 2 && cell.Down < 0; ring++)
                {
                    for (int corners = 0; corners < 2 && cell.Down < 0; corners++)
                    {
                        for (int dj = -ring; dj <= ring; dj++)
                        for (int di = -ring; di <= ring; di++)
                        {
                            if (Math.Max(Math.Abs(di), Math.Abs(dj)) != ring || (di != 0 && dj != 0) != (corners == 1)) continue;
                            float there = MetresLeft(i + di, j + dj);
                            if (!(there < best) || there < lowest) continue;
                            best = there;
                            cell.Down = Index(i + di, j + dj);
                        }
                    }
                }

                if (cell.Down >= 0)
                {
                    // Over a gap as fast as elsewhere: slower, the dirt would pile up before it.
                    if (share <= 0f) share = hop / Math.Min(size, here - best);
                }
                else if (TryNextWater(line, here, i, j, out int next))
                {
                    cell.Down = next;
                    cell.IntoStill = StillWater(next % Layer.CellsX, next / Layer.CellsX);
                    share = hop / size;
                }
                else if (here < size * 3f)
                {
                    // The river's end: the map's edge, or the water it runs into.
                    share = hop / size;
                    if (i <= 1 || j <= 1 || i >= Layer.CellsX - 2 || j >= Layer.CellsZ - 2) cell.Down = OffMap;
                    for (int n = 0; n < 4 && cell.Down == NotRiver; n++)
                    {
                        int ni = i + s_Di[n], nj = j + s_Dj[n];
                        if (!IsWater(ni, nj) || !float.IsNaN(MetresLeft(ni, nj))) continue;
                        cell.Down = Index(ni, nj);
                        cell.IntoStill = true;
                    }
                }
            }

            if (cell.Down != NotRiver)
            {
                cell.Share = Math.Min(share, 1f - 4f * RiverSpread - cell.Share2);
                for (int n = 0; n < 4 && cell.Sides < 3; n++)
                {
                    int ni = i + s_Di[n], nj = j + s_Dj[n];
                    if (!IsWater(ni, nj) || Index(ni, nj) == cell.Down || Index(ni, nj) == cell.Down2 || MetresLeft(ni, nj) > here + size * 0.5f) continue;
                    int side = Index(ni, nj);
                    if (cell.Sides == 0) cell.Side0 = side;
                    else if (cell.Sides == 1) cell.Side1 = side;
                    else cell.Side2 = side;
                    cell.Sides++;
                }
            }

            m_Rivers[key] = cell;
            return cell;
        }

        /// <summary>The next water down the line from a river cell that has none beside it: more of the river, or a lake or reservoir.</summary>
        bool TryNextWater(in LinePlace line, float here, int i, int j, out int next)
        {
            float size = Layer.CellSize;
            for (float gap = size; gap <= GapM; gap += size * 0.5f)
            {
                if (!m_Course.TryBelow(line.Stretch, here, gap, out float x, out float z)) break;
                Layer.CellOf(x, z, out int ni, out int nj);
                if ((ni == i && nj == j) || (!StillWater(ni, nj) && !(MetresLeft(ni, nj) < here))) continue;
                next = Index(ni, nj);
                return true;
            }

            next = NotRiver;
            return false;
        }

        /// <summary>
        /// Where other water feeds a river: the river cells (or <see cref="NotRiver"/>) that start from it and the share
        /// of their water it brings with each hop. <see cref="Alone"/>: the cell gets all its water so, from as many
        /// cells as feed it.
        /// </summary>
        struct Feed
        {
            public int To, To2;
            public float Share, Share2;
            public bool Alone;
        }

        /// <summary>
        /// The river a cell of other water feeds: out of a lake or reservoir on the river's line, as a river cell in its
        /// place would pass it on, or over the dam below it; and a stream without a line at the head of a river's line.
        /// </summary>
        Feed FeedOf(int key)
        {
            if (m_Feeds.TryGetValue(key, out Feed feed)) return feed;
            int i = key % Layer.CellsX, j = key / Layer.CellsX;
            float size = Layer.CellSize, hop = RiverSpeedMPerS * IterationSeconds / Hops;
            feed.To = feed.To2 = NotRiver;
            if (StillWater(i, j))
            {
                LinePlace line = LineOf(i, j);
                if (line.On)
                {
                    int di = Math.Sign(line.WayX), dj = Math.Sign(line.WayZ);
                    float across = Math.Abs(line.WayX) * hop / size, along = Math.Abs(line.WayZ) * hop / size;
                    bool Fed(int ni, int nj) => IsAhead(line, ni, nj) && IsRiver(Index(ni, nj));
                    bool east = di != 0 && Fed(i + di, j), north = dj != 0 && Fed(i, j + dj);
                    if (east)
                    {
                        feed.To = Index(i + di, j);
                        feed.Share = dj != 0 && IsWater(i, j + dj) ? across : across + along;
                    }

                    if (north)
                    {
                        feed.To2 = Index(i, j + dj);
                        feed.Share2 = di != 0 && IsWater(i + di, j) ? along : across + along;
                    }

                    // Dry ahead: a dam. The river below it, each cell from the water straight behind it.
                    for (float gap = size; !east && !north && gap <= GapM; gap += size * 0.5f)
                    {
                        float x = Layer.CellX(i) + line.WayX * gap, z = Layer.CellZ(j) + line.WayZ * gap;
                        Layer.CellOf(x, z, out int ni, out int nj);
                        if ((ni == i && nj == j) || !IsWater(ni, nj)) continue;
                        if (Fed(ni, nj)) FeedAlone(Index(ni, nj), ref feed);
                        break;
                    }
                }
            }
            else
            {
                int down = Downstream(i, j);
                if (down >= 0 && IsRiver(down) && IsHead(down)) FeedAlone(down, ref feed);
            }

            m_Feeds[key] = feed;
            return feed;
        }

        void FeedAlone(int to, ref Feed feed)
        {
            RiverCell c = RiverAt(to);
            feed.To = to;
            feed.Share = c.Share + c.Share2;
            feed.Alone = true;
        }

        /// <summary>Whether a river cell is where its line's water starts: no river beside it with more left below.</summary>
        bool IsHead(int key)
        {
            int i = key % Layer.CellsX, j = key / Layer.CellsX;
            float here = MetresLeft(i, j) + Layer.CellSize * 0.5f;
            for (int dj = -1; dj <= 1; dj++)
            for (int di = -1; di <= 1; di++)
            {
                if (MetresLeft(i + di, j + dj) > here) return false;
            }

            return true;
        }

        bool IsRiver(int key) => m_Course != null && RiverAt(key).Down != NotRiver;

        /// <summary>
        /// Carries what the river cells hold down their rivers for one
        /// iteration: <see cref="Hops"/> hops from cell to cell. Works on
        /// <paramref name="next"/>, the cells after the other water moved.
        /// What a spill puts in is what keeps its cell at the spill over the
        /// river's flow, so the whole river below settles there and fades.
        /// <paramref name="feeds"/>: what lakes, reservoirs and streams bring
        /// the rivers that start from them with each hop.
        /// </summary>
        void RunRivers(List<(int cell, float ppm)> spills, List<(int cell, float ppm)> feeds, Dictionary<int, float> next, List<int> nextOrder)
        {
            var slots = new Dictionary<int, int>();
            var cells = new List<int>();
            var info = new List<RiverCell>();
            var load = new List<float>();
            var coming = new List<float>();
            int Slot(int cell)
            {
                if (slots.TryGetValue(cell, out int slot)) return slot;
                slot = cells.Count;
                slots[cell] = slot;
                cells.Add(cell);
                info.Add(RiverAt(cell));
                load.Add(0f);
                coming.Add(0f);
                return slot;
            }

            foreach (int key in nextOrder)
            {
                if (IsRiver(key)) load[Slot(key)] = next[key];
            }

            int hops = Hops;
            float keep = 1f - (1f - RiverKeep) / hops;
            var inject = new List<(int slot, float ppm)>();
            foreach ((int cell, float ppm) in spills)
            {
                int slot = Slot(cell);
                RiverCell c = info[slot];
                inject.Add((slot, ppm * (1f - keep * (1f - c.Share - c.Share2 - c.Sides * RiverSpread))));
            }

            foreach ((int cell, float ppm) in feeds) inject.Add((Slot(cell), ppm));
            if (cells.Count == 0) return;
            // The sea or a lake is far more water than a cell of river: it takes in what a slowly flowing cell would give it, not a whole river's worth.
            float intoStill = MoveShare * Layer.CellSize / (RiverSpeedMPerS * IterationSeconds);
            void Still(int cell, float amount)
            {
                amount *= intoStill;
                if (next.TryGetValue(cell, out float had)) next[cell] = had + amount;
                else
                {
                    next[cell] = amount;
                    nextOrder.Add(cell);
                }
            }

            // A cell whose water finds no way on is no river's: it takes in what still water does, so nothing piles up in it.
            // From one stretch into the next, a tributary into its river, it mixes into the flow there.
            void Carry(int stretch, int cell, float amount)
            {
                if (IsRiver(cell)) coming[Slot(cell)] += amount * m_Course.MixInto(stretch, m_Lines[cell].Stretch);
                else Still(cell, amount);
            }

            const float least = NegligiblePpm * 0.1f;
            for (int hop = 0; hop < hops; hop++)
            {
                int count = cells.Count;
                for (int s = 0; s < count; s++)
                {
                    float v = load[s] * keep;
                    load[s] = 0f;
                    if (v <= least) continue;
                    RiverCell c = info[s];
                    int stretch = m_Lines[cells[s]].Stretch;
                    float moved = v * c.Share, moved2 = v * c.Share2, stay = v - moved - moved2;
                    if (c.IntoStill) Still(c.Down, moved);
                    else if (c.Down >= 0) Carry(stretch, c.Down, moved);
                    if (c.Down2 >= 0) Carry(stretch, c.Down2, moved2);

                    float beside = v * RiverSpread;
                    for (int n = 0; n < c.Sides; n++)
                    {
                        stay -= beside;
                        Carry(stretch, c.Side(n), beside);
                    }

                    coming[s] += stay;
                }

                foreach ((int slot, float ppm) in inject) coming[slot] += ppm;
                (load, coming) = (coming, load);
            }

            for (int s = 0; s < cells.Count; s++)
            {
                if (!next.ContainsKey(cells[s])) nextOrder.Add(cells[s]);
                next[cells[s]] = load[s];
            }
        }

        /// <summary>
        /// The water cell nearest a point within <paramref name="reachM"/>
        /// (rings outwards, each in a fixed order), for a works or an intake
        /// standing on the bank.
        /// </summary>
        public bool TryWaterCell(float x, float z, float reachM, out int i, out int j)
        {
            Layer.CellOf(x, z, out int ci, out int cj);
            int rings = (int)Math.Ceiling(Math.Max(0f, reachM) / Layer.CellSize);
            for (int r = 0; r <= rings; r++)
            {
                int bestI = -1, bestJ = -1;
                float bestD = float.MaxValue;
                for (int dj = -r; dj <= r; dj++)
                {
                    for (int di = -r; di <= r; di++)
                    {
                        if (Math.Max(Math.Abs(di), Math.Abs(dj)) != r) continue;
                        int ni = ci + di, nj = cj + dj;
                        if (!IsWater(ni, nj)) continue;
                        float ex = Layer.CellX(ni) - x, ez = Layer.CellZ(nj) - z;
                        float d = ex * ex + ez * ez;
                        if (d < bestD)
                        {
                            bestD = d;
                            bestI = ni;
                            bestJ = nj;
                        }
                    }
                }

                if (bestI >= 0)
                {
                    i = bestI;
                    j = bestJ;
                    return true;
                }
            }

            i = j = -1;
            return false;
        }

        /// <summary>Raw sewage in the water nearest a point (an intake on the bank), parts per million; 0 when there is no water within reach.</summary>
        public float ConcentrationNear(float x, float z, float reachM = ReachM) =>
            TryWaterCell(x, z, reachM, out int i, out int j) ? Layer.Get(i, j) : 0f;

        // ---- Stepping ---------------------------------------------------------

        /// <summary>
        /// Moves the water on by <paramref name="seconds"/>: whole iterations
        /// of <see cref="IterationSeconds"/> (rounded, at least one), each
        /// taking in the spills, carrying, spreading and fading.
        /// </summary>
        public void Step(long seconds, IReadOnlyList<WaterSpill> spills)
        {
            if (seconds <= 0) return;
            int iterations = (int)Math.Min(MaxIterations, Math.Max(1, (seconds + IterationSeconds / 2) / IterationSeconds));

            // Each spill goes into its water cell, scaled so a river's outfall cell settles at the spill over the river's flow.
            var inject = new List<(int cell, float ppm)>();
            var rivers = new List<(int cell, float ppm)>();
            if (spills != null)
            {
                foreach (WaterSpill s in spills)
                {
                    if (s.MlPerS <= 0 || !TryWaterCell(s.X, s.Z, ReachM, out int i, out int j)) continue;
                    if (IsRiver(Index(i, j))) rivers.Add((Index(i, j), s.MlPerS / DilutionFlow(s)));
                    else inject.Add((Index(i, j), s.MlPerS / DilutionFlow(s) * InjectScale));
                }
            }

            for (int n = 0; n < iterations; n++)
            {
                Iterate(inject, rivers);
            }

            Layer.Compact();
            Layer.Flush();
        }

        void Iterate(List<(int cell, float ppm)> inject, List<(int cell, float ppm)> rivers)
        {
            int cellsX = Layer.CellsX, cellsZ = Layer.CellsZ;
            var order = new List<int>();
            var current = new Dictionary<int, float>();
            for (int tj = 0; tj < Layer.TilesZ; tj++)
            {
                for (int ti = 0; ti < Layer.TilesX; ti++)
                {
                    if (!Layer.HasTile(ti, tj)) continue;
                    int i0 = ti << NumberLayer.TileShift, j0 = tj << NumberLayer.TileShift;
                    int i1 = Math.Min(cellsX, i0 + NumberLayer.TileSize), j1 = Math.Min(cellsZ, j0 + NumberLayer.TileSize);
                    for (int j = j0; j < j1; j++)
                    {
                        for (int i = i0; i < i1; i++)
                        {
                            float v = Layer.Get(i, j);
                            if (v <= 0f) continue;
                            int key = Index(i, j);
                            order.Add(key);
                            current[key] = v;
                        }
                    }
                }
            }

            foreach ((int cell, float ppm) in inject)
            {
                if (current.TryGetValue(cell, out float v)) current[cell] = v + ppm;
                else
                {
                    order.Add(cell);
                    current[cell] = ppm;
                }
            }

            var feeds = new List<(int cell, float ppm)>();
            var alone = new Dictionary<int, (int slot, int count, float sum)>();
            var next = new Dictionary<int, float>();
            var nextOrder = new List<int>();
            void Put(int cell, float amount)
            {
                if (next.TryGetValue(cell, out float had)) next[cell] = had + amount;
                else
                {
                    next[cell] = amount;
                    nextOrder.Add(cell);
                }
            }

            foreach (int key in order)
            {
                int i = key % cellsX, j = key / cellsX;
                if (!IsWater(i, j)) continue; // never on land
                if (IsRiver(key))
                {
                    Put(key, current[key]); // carried on below
                    continue;
                }

                if (m_Course != null)
                {
                    // The river takes the water as it is: its dirt is as strong as here, and here no weaker for it.
                    Feed f = FeedOf(key);
                    if (f.Alone)
                    {
                        if (!alone.TryGetValue(f.To, out (int slot, int count, float sum) had))
                        {
                            had.slot = feeds.Count;
                            feeds.Add(default);
                        }

                        alone[f.To] = (had.slot, had.count + 1, had.sum + current[key] * f.Share);
                        feeds[had.slot] = (f.To, (had.sum + current[key] * f.Share) / (had.count + 1));
                    }
                    else
                    {
                        if (f.To >= 0) feeds.Add((f.To, current[key] * f.Share));
                        if (f.To2 >= 0) feeds.Add((f.To2, current[key] * f.Share2));
                    }
                }

                int down = Downstream(i, j);
                bool edge = i == 0 || j == 0 || i == cellsX - 1 || j == cellsZ - 1;
                float v = current[key] * (down >= 0 ? FlowingKeep : StillKeep);
                float stay = v;
                if (down >= 0)
                {
                    float moved = v * MoveShare;
                    Put(down, moved);
                    stay -= moved;
                }
                else if (edge)
                {
                    stay -= v * EdgeLoss;
                }

                float spread = down >= 0 ? FlowingSpread : StillSpread;
                for (int n = 0; n < 4; n++)
                {
                    int ni = i + s_Di[n], nj = j + s_Dj[n];
                    if (!IsWater(ni, nj)) continue;
                    float d = v * spread;
                    Put(Index(ni, nj), d);
                    stay -= d;
                }

                Put(key, stay);
            }

            if (m_Course != null) RunRivers(rivers, feeds, next, nextOrder);
            foreach (int key in order)
            {
                if (!next.ContainsKey(key)) Layer.Set(key % cellsX, key / cellsX, 0f);
            }

            foreach (int key in nextOrder)
            {
                float v = next[key];
                Layer.Set(key % cellsX, key / cellsX, v <= NegligiblePpm ? 0f : v);
            }
        }

        // ---- Reading ------------------------------------------------------------

        /// <summary>Water cells holding at least <paramref name="ppm"/>: centre and level, tiles by Z then X.</summary>
        public IEnumerable<(float x, float z, float ppm)> CellsAbove(float ppm)
        {
            for (int tj = 0; tj < Layer.TilesZ; tj++)
            {
                for (int ti = 0; ti < Layer.TilesX; ti++)
                {
                    if (!Layer.HasTile(ti, tj)) continue;
                    int i0 = ti << NumberLayer.TileShift, j0 = tj << NumberLayer.TileShift;
                    int i1 = Math.Min(Layer.CellsX, i0 + NumberLayer.TileSize), j1 = Math.Min(Layer.CellsZ, j0 + NumberLayer.TileSize);
                    for (int j = j0; j < j1; j++)
                    {
                        for (int i = i0; i < i1; i++)
                        {
                            float v = Layer.Get(i, j);
                            if (v >= ppm && v > 0f) yield return (Layer.CellX(i), Layer.CellZ(j), v);
                        }
                    }
                }
            }
        }

        // ---- Effects ------------------------------------------------------------

        /// <summary>Whether a facility draws its water from a river, lake or the sea (intakes, river works, desalination), so dirty water there reaches it.</summary>
        public static bool IsSurfaceIntake(FacilityType type) =>
            type != null && type.Kind == UtilityKind.Water && type.Role == FacilityRole.Producer && type.WellDepthM <= 0
            && type.Site != SiteRequirement.Anywhere;

        /// <summary>Extra treatment energy and chemicals for an intake drawing water this dirty, thousandths of the usual: 0 up to the bathing limit, 1000 (twice the usual) at <see cref="HeavyTreatmentPpm"/>, at most 2000.</summary>
        public static int ExtraTreatmentPermille(float ppm)
        {
            if (!(ppm > BathingLimitPpm)) return 0;
            double extra = (ppm - BathingLimitPpm) * 1000.0 / (HeavyTreatmentPpm - BathingLimitPpm);
            return (int)Math.Min(2000.0, extra);
        }

        /// <summary>What an intake drawing water this dirty can still give, thousandths: all of it up to <see cref="HeavyTreatmentPpm"/>, falling to nothing at <see cref="IntakeClosePpm"/>.</summary>
        public static int IntakeOutputPermille(float ppm)
        {
            if (!(ppm > HeavyTreatmentPpm)) return 1000;
            if (ppm >= IntakeClosePpm) return 0;
            return (int)(1000.0 - (ppm - HeavyTreatmentPpm) * 1000.0 / (IntakeClosePpm - HeavyTreatmentPpm));
        }

        /// <summary>How much dirty water spoils the shore around it, thousandths (the sanitation field's overflow nuisance): nothing below the bathing limit, 50 at it, all at twenty times it.</summary>
        public static int ShoreNuisancePermille(float ppm)
        {
            if (!(ppm >= BathingLimitPpm)) return 0;
            return (int)Math.Min(1000.0, ppm * 1000.0 / (BathingLimitPpm * 20f));
        }
    }
}
