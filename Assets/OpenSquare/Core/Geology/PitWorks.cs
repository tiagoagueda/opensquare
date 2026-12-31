using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Geology
{
    /// <summary>What an extraction site takes out in a year, tonnes: with its first workers, and with as many as it can have.</summary>
    public readonly struct SiteOutput
    {
        public readonly double StartYearTonnes, FullYearTonnes;

        public SiteOutput(double startYearTonnes, double fullYearTonnes)
        {
            StartYearTonnes = startYearTonnes;
            FullYearTonnes = fullYearTonnes;
        }

        /// <summary>The most any industry working a resource takes out.</summary>
        public static SiteOutput Of(GoodsCatalog catalog, string resource)
        {
            double start = 0, full = 0;
            if (catalog != null)
            {
                foreach (IndustryDef i in catalog.Industries)
                {
                    if (i.Resource != resource) continue;
                    double year = 0;
                    foreach (GoodRate r in i.Outputs) year += r.MuPerWorkerDay * 365.0 * catalog.Goods[r.Good].MassKgPerUnit / 1_000_000.0;
                    start = Math.Max(start, year * i.StartWorkers);
                    full = Math.Max(full, year * i.MaxWorkers);
                }
            }

            return new SiteOutput(start, full);
        }
    }

    /// <summary>
    /// What an open pit has to know of the town round it (issue #1811). The
    /// game's is <c>Simulation.Economy.PitSurroundings</c>.
    /// </summary>
    public interface IPitSurroundings
    {
        /// <summary>The plot of the premises at a position; false when they have none of their own.</summary>
        bool FrameOf(MapPoint at, out PitFrame frame);

        /// <summary>
        /// Whether the ground at a point (x, z) of a rectangle may be dug down
        /// to a depth for the premises at a position: nothing stands on it or
        /// close under the pit, and it is no one else's plot. Null when that
        /// cannot be told: the pit then keeps to its own plot.
        /// </summary>
        Func<float, float, bool> FreeLand(MapPoint at, float minX, float minZ, float maxX, float maxZ, float depthM);

        /// <summary>What the site's firm can spend on land, cents.</summary>
        long LandMoney(string resource, MapPoint at);

        void BuyLand(string resource, MapPoint at, long cents);
    }

    /// <summary>
    /// Digs the quarries and clay pits (issue #1811, docs/GEOLOGY.md "Open
    /// pits"). A pit starts behind its yard, goes down in benches, and spreads
    /// over the whole of its permit area, buying empty land ring by ring
    /// (<see cref="PitSite.Land"/>: only what it bought is its own). It
    /// leaves a safety strip along the permit's edge and beside anything that
    /// stands there, and does not hop over it. A sample is dug only while the
    /// ground above the mineral is no thicker than the mineral itself.
    /// Everything it decides follows from saved state, so every machine digs
    /// the same. Main thread only, like the geology.
    /// </summary>
    public sealed class PitWorks
    {
        /// <summary>
        /// Ground left standing along the permit's edge and beside roads and
        /// buildings, metres: the 10 m French quarry law asks for (arrêté du 22
        /// septembre 1994, article 14.1).
        /// </summary>
        public const float SafetyStripM = 10f;

        /// <summary>
        /// Most ground moved off a mineral for each metre of it: the 1:1 the
        /// British industry works to (British Geological Survey, CR/04/216N).
        /// </summary>
        public const float MaxOverburdenRatio = 1f;

        /// <summary>The ramp's slope, 10 %: the steepest for long hauls (Tannant and Regensburg, Guidelines for Mine Haul Road Design, 2001).</summary>
        public const float RampGrade = 0.1f;

        /// <summary>A pit digs this many days' output at once, so the ground is redrawn now and then, not every day.</summary>
        public const int BlastDays = 30;

        /// <summary>What farmland costs, cents per square metre, as for a reservoir (<see cref="Terrain.DamCompensation"/>).</summary>
        public const long LandCentsPerM2 = 300;

        /// <summary>How far past the land it holds a pit is planned at first, metres.</summary>
        const float LookAheadM = 200f;

        /// <summary>
        /// The farthest past its land a pit looks for mineral, metres. It moves on
        /// as the pit spreads, so a wide permit is still worked to its edge, but a
        /// plan never covers a permit of several kilometres at once.
        /// </summary>
        public const float MostAheadM = 800f;

        /// <summary>The share of what it could still reach that is worth buying land for: the last scraps are not.</summary>
        const double WorthReaching = 0.99;

        /// <summary>How often a pit that runs low looks for more ground, days.</summary>
        const int MeasureEveryDays = 7;

        /// <summary>Below this a sample is not worth digging again, metres.</summary>
        const float Sliver = 0.01f;

        readonly ResourceDeposits m_Deposits;
        readonly IPitGround m_Ground;
        readonly ExtractionPermits m_Permits;
        readonly PitBook m_Book;
        readonly IPitSurroundings m_Around;
        readonly NumberLayer m_Ever;

        public PitWorks(ResourceDeposits deposits, IPitGround ground, ExtractionPermits permits, PitBook book, IPitSurroundings around)
        {
            m_Deposits = deposits;
            m_Ground = ground;
            m_Permits = permits;
            m_Book = book;
            m_Around = around;
            m_Ever = PitBook.EverDug(deposits.Layers);
        }

        public bool Fits(ResourceDeposits deposits, IPitGround ground, ExtractionPermits permits, PitBook book) =>
            deposits == m_Deposits && ground == m_Ground && permits == m_Permits && book == m_Book;

        // ---- What the ground holds -----------------------------------------

        /// <summary>One bed of mineral in a cell; beds of one cell never overlap.</summary>
        readonly struct Bed
        {
            public readonly float TopY, BottomY;
            public readonly int Kind;
            public readonly float TonnesPerCubicMetre;

            public Bed(float topY, float bottomY, int kind, float tonnesPerCubicMetre)
            {
                TopY = topY;
                BottomY = bottomY;
                Kind = kind;
                TonnesPerCubicMetre = tonnesPerCubicMetre;
            }
        }

        sealed class CellBeds
        {
            public int I, J;
            public Bed[] Beds;

            /// <summary>What is really left of each kind, and the share of the truth surveys show.</summary>
            public double[] Left, KnownShare;
        }

        CellBeds BedsOf(ResourceKind[] kinds, int ci, int cj)
        {
            var beds = new List<Bed>();
            var cell = new CellBeds { I = ci, J = cj, Left = new double[kinds.Length], KnownShare = new double[kinds.Length] };
            for (int k = 0; k < kinds.Length; k++)
            {
                double original = m_Deposits.Original(kinds[k], ci, cj);
                cell.Left[k] = Math.Max(0.0, original - m_Deposits.ExtractedAt(kinds[k], ci, cj));
                cell.KnownShare[k] = original > 0 ? m_Deposits.KnownOriginal(kinds[k], ci, cj) / original : 0.0;
                foreach (Deposit d in m_Deposits.DepositsAt(kinds[k], ci, cj))
                {
                    float density = ResourceDeposits.YieldPerCubicMetre(d.Kind) * d.GradePermille / 1000f;
                    if (!(density > 0f)) continue;

                    // Two minerals mapped at one depth are dug once: the first keeps it.
                    var parts = new List<(float top, float bottom)> { (d.TopY, d.BottomY) };
                    foreach (Bed b in beds)
                    {
                        for (int n = parts.Count - 1; n >= 0; n--)
                        {
                            (float top, float bottom) = parts[n];
                            if (b.BottomY >= top || b.TopY <= bottom) continue;
                            parts.RemoveAt(n);
                            if (top > b.TopY) parts.Add((top, b.TopY));
                            if (bottom < b.BottomY) parts.Add((b.BottomY, bottom));
                        }
                    }

                    foreach ((float top, float bottom) in parts) beds.Add(new Bed(top, bottom, k, density));
                }
            }

            beds.Sort((a, b) => a.TopY != b.TopY ? b.TopY.CompareTo(a.TopY) : a.Kind.CompareTo(b.Kind));
            cell.Beds = beds.ToArray();
            return cell;
        }

        // ---- The pit's plan --------------------------------------------------

        /// <summary>The samples round a pit, and how deep each may go.</summary>
        sealed class Plan
        {
            public string Resource;
            public ResourceKind[] Kinds;
            public PitFrame Frame;
            public int I0, J0, Width, Height;
            public float Cell, FullDepth;

            /// <summary>Where the pit's floor stands now; its stages first deepen it, then widen it by a ring each.</summary>
            public float DepthM;
            public int DepthStages, Stages;

            /// <summary>Whether it covers all a pit may look at: there is no wider plan.</summary>
            public bool Widest;

            /// <summary>The ring with which each sample joins the pit's land: 0 is its already, <see cref="Never"/> it cannot get to.</summary>
            public int[] Ring;
            public bool[] Held;        // on its plot or bought before

            /// <summary>The sample the digger came from to get to each.</summary>
            public int[] Before;

            /// <summary>The ring with which each sample is bought: where the pit digs, the strip beside that, and the way there. <see cref="Never"/>: it has no use for it.</summary>
            public int[] Bought;

            public float[] Dug, Ever;  // metres below the original ground, now and ever
            public float[] Cap;        // the deepest each sample may go for everything but the pit's reach
            public float[] OriginalY;
            public CellBeds[] Cells;   // by sample
            public List<CellBeds> AllCells;

            float[] m_Inset;
            int m_InsetRings = -1;

            public bool Open(int n) => Ring[n] != Never;

            public void At(int stage, out float depth, out int rings)
            {
                depth = Math.Min(FullDepth, DepthM + Math.Min(stage, DepthStages) * OpenPits.DepthStep);
                rings = Math.Max(0, stage - DepthStages);
            }

            /// <summary>Metres from the edge of the land held after so many rings, whose edge runs midway between two samples.</summary>
            float[] Inset(int rings)
            {
                if (m_InsetRings == rings) return m_Inset;
                var outside = new bool[Ring.Length];
                for (int n = 0; n < outside.Length; n++) outside[n] = !Held[n] && Bought[n] != Never && Bought[n] > rings;
                m_Inset = DistanceField.To(outside, Width, Height, Cell);
                for (int n = 0; n < m_Inset.Length; n++) m_Inset[n] = Math.Min(m_Inset[n] - 0.5f * Cell, 10_000f);   // no land left to buy: no edge
                m_InsetRings = rings;
                return m_Inset;
            }

            /// <summary>Calls back with each sample a stage digs further, and how deep it goes.</summary>
            public void Each(int stage, Action<int, float> dig)
            {
                At(stage, out float depth, out int rings);
                float[] inset = Inset(rings);
                for (int n = 0; n < Cap.Length; n++)
                {
                    if (!(Cap[n] > Dug[n] + Sliver) || Ring[n] > rings) continue;
                    float t = Math.Min(Math.Min(depth, Cap[n]), OpenPits.WallDepth(Resource, inset[n]));
                    if (t > Dug[n] + Sliver) dig(n, t);
                }
            }
        }

        /// <summary>The ring of ground a pit cannot get to.</summary>
        const int Never = int.MaxValue;

        /// <summary>What digging a plan to a stage takes out.</summary>
        sealed class Haul
        {
            public double Tonnes, KnownTonnes;
            public readonly Dictionary<CellBeds, double[]> ByCell = new Dictionary<CellBeds, double[]>();
        }

        /// <summary>The permits a site works under: those it had, and those that cover it now.</summary>
        List<PitGrant> GrantsOf(string resource, MapPoint at, PitSite site)
        {
            var grants = new List<PitGrant>();
            if (site != null) grants.AddRange(site.Grants);
            if (m_Permits == null) return grants;
            foreach (ExtractionPermit permit in m_Permits.All)
            {
                if (permit.Resource != resource || !permit.Contains(at)) continue;
                var grant = new PitGrant(permit.Centre, permit.RadiusM);
                if (!grants.Contains(grant)) grants.Add(grant);
            }

            return grants;
        }

        PitFrame FrameOf(MapPoint at, int floorAreaM2, PitSite site) =>
            site != null ? site.Frame : m_Around != null && m_Around.FrameOf(at, out PitFrame frame) ? frame : PitFrame.Square(at, floorAreaM2);

        static float HalfDiagonal(in PitFrame frame) =>
            (float)Math.Sqrt(frame.Plot.HalfSize.x * frame.Plot.HalfSize.x + frame.Plot.HalfSize.y * frame.Plot.HalfSize.y);

        /// <summary>The farthest any of the permits reaches from the plot, metres; 0 without one.</summary>
        static float Farthest(List<PitGrant> grants, MapPoint at, in PitFrame frame)
        {
            float farthest = 0f;
            foreach (PitGrant grant in grants)
            {
                float dx = grant.Centre.X - at.X, dz = grant.Centre.Z - at.Z;
                farthest = Math.Max(farthest, (float)Math.Sqrt(dx * dx + dz * dz) + grant.RadiusM + HalfDiagonal(frame));
            }

            return farthest;
        }

        Plan Make(string resource, MapPoint at, int floorAreaM2, PitSite site, float lookAheadM)
        {
            var p = new Plan
            {
                Resource = resource,
                Kinds = ResourceDeposits.ForIndustryResource(resource),
                FullDepth = ExtractionReach.Depth(resource),
                Cell = m_Ground.CellSize,
                DepthM = site?.DepthM ?? 0f,
                Frame = FrameOf(at, floorAreaM2, site),
            };
            List<PitGrant> grants = GrantsOf(resource, at, site);
            float cell = p.Cell, held = site?.ReachM ?? 0f;
            float strip = Math.Max(SafetyStripM + 0.7f * cell, 1.5f * cell);
            float margin = strip + 2f * cell;
            float most = Farthest(grants, at, p.Frame);
            float ahead = Math.Min(most, lookAheadM);
            float cx = p.Frame.Plot.Centre.x, cz = p.Frame.Plot.Centre.y;
            float half = HalfDiagonal(p.Frame) + Math.Max(held, Math.Min(most, held + ahead)) + margin;
            Func<float, float, bool> free = m_Around?.FreeLand(at, cx - half, cz - half, cx + half, cz + half, p.FullDepth);
            if (free == null)
            {
                grants.Clear();
                most = ahead = 0f;
            }

            p.Widest = ahead >= most || lookAheadM >= MostAheadM;
            p.DepthStages = (int)Math.Ceiling(Math.Max(0f, p.FullDepth - p.DepthM) / OpenPits.DepthStep);
            p.Stages = p.DepthStages + (int)Math.Ceiling(ahead / cell);

            p.I0 = (int)Math.Floor((cx - half - m_Ground.MinX) / cell);
            p.J0 = (int)Math.Floor((cz - half - m_Ground.MinZ) / cell);
            p.Width = (int)Math.Ceiling((cx + half - m_Ground.MinX) / cell) - p.I0 + 1;
            p.Height = (int)Math.Ceiling((cz + half - m_Ground.MinZ) / cell) - p.J0 + 1;
            int count = p.Width * p.Height;
            p.Dug = new float[count];
            p.Ever = new float[count];
            p.Cap = new float[count];
            p.OriginalY = new float[count];
            p.Cells = new CellBeds[count];
            p.AllCells = new List<CellBeds>();
            p.Held = new bool[count];
            Rings(p, site, grants, free, (int)Math.Ceiling((ahead + margin) / cell) + 1);
            var blocked = new bool[count];
            for (int n = 0; n < count; n++) blocked[n] = !p.Open(n);
            float[] toBlocked = DistanceField.To(blocked, p.Width, p.Height, cell);

            // Ground that does not pay stays, with no strip: only the pit's own wall. So does the yard.
            var barren = new bool[count];
            var reach = new float[count];
            var cells = new Dictionary<(int, int), CellBeds>();
            for (int n = 0; n < count; n++)
            {
                if (!p.Open(n)) continue;
                int i = p.I0 + n % p.Width, j = p.J0 + n / p.Width;
                float x = m_Ground.MinX + i * cell, z = m_Ground.MinZ + j * cell;
                m_Deposits.CellOf(x, z, out int ci, out int cj);
                if (!cells.TryGetValue((ci, cj), out CellBeds beds))
                {
                    beds = BedsOf(p.Kinds, ci, cj);
                    cells.Add((ci, cj), beds);
                    p.AllCells.Add(beds);
                }

                p.Cells[n] = beds;
                p.OriginalY[n] = m_Ground.OriginalY(i, j);
                p.Dug[n] = -m_Ground.Delta(i, j);
                p.Ever[n] = m_Ever.Get(i, j);
                reach[n] = p.Frame.InYard(x, z) ? 0f : Worth(p, n);
                bool pitNow = p.Ever[n] > 0f && p.Dug[n] >= p.Ever[n] - 1f;
                barren[n] = !(reach[n] > 0f) && !pitNow;
            }

            float[] toBarren = DistanceField.To(barren, p.Width, p.Height, cell);
            float halfRamp = 0.75f * cell;
            float rampX = Math.Max(0f, p.Frame.Plot.HalfSize.x - halfRamp);
            float rampLength = OpenPits.BenchHeight(resource) / RampGrade;
            for (int n = 0; n < count; n++)
            {
                if (!(reach[n] > 0f)) continue;
                float cap = Math.Min(reach[n], OpenPits.WallDepth(resource, Math.Min(toBlocked[n] - strip, toBarren[n])));
                if (cap <= 0f) continue;
                if (p.Frame.YardM > 0f)
                {
                    // The ramp down from the yard to the first bench, with the pit's wall beside it.
                    int i = p.I0 + n % p.Width, j = p.J0 + n / p.Width;
                    Unity.Mathematics.float2 local = p.Frame.Local(m_Ground.MinX + i * cell, m_Ground.MinZ + j * cell);
                    float along = Math.Max(0f, Math.Min(rampLength, p.Frame.YardLine - local.y));
                    float dx = local.x - rampX, dy = p.Frame.YardLine - local.y - along;
                    float beside = Math.Max(0f, (float)Math.Sqrt(dx * dx + dy * dy) - halfRamp);
                    cap = Math.Min(cap, along * RampGrade + OpenPits.WallDepth(resource, beside));
                }

                p.Cap[n] = cap;
            }

            Needs(p, strip + cell);
            return p;
        }

        /// <summary>Says which land the pit has to buy, and when: ground with nothing to dig is left to its owner.</summary>
        static void Needs(Plan p, float beside)
        {
            int count = p.Ring.Length;
            var paying = new bool[count];
            var byRing = new List<int>();
            for (int n = 0; n < count; n++)
            {
                paying[n] = p.Cap[n] > p.Dug[n] + Sliver;
                if (paying[n]) byRing.Add(n);
            }

            float[] toPaying = DistanceField.To(paying, p.Width, p.Height, p.Cell);
            p.Bought = new int[count];
            for (int n = 0; n < count; n++) p.Bought[n] = p.Open(n) && toPaying[n] <= beside ? p.Ring[n] : Never;

            // The way there, for the nearest ground that wants it.
            byRing.Sort((a, b) => p.Ring[a] != p.Ring[b] ? p.Ring[a].CompareTo(p.Ring[b]) : a.CompareTo(b));
            var walked = new bool[count];
            foreach (int target in byRing)
            {
                for (int n = target; n >= 0 && !walked[n]; n = p.Before[n])
                {
                    walked[n] = true;
                    p.Bought[n] = Math.Min(p.Bought[n], p.Ring[target]);
                }
            }
        }

        /// <summary>
        /// Says with which ring each sample would join the pit's land: the ring
        /// it lies in round the land held now, or the last one the digger has to
        /// cross to get there. Whether it may be dug is asked only of ground the
        /// digger comes to, so a town behind a road costs nothing.
        /// </summary>
        void Rings(Plan p, PitSite site, List<PitGrant> grants, Func<float, float, bool> free, int last)
        {
            int count = p.Width * p.Height;
            float cell = p.Cell;
            var from = new float[count];
            var land = new bool[count];
            for (int n = 0; n < count; n++)
            {
                int i = p.I0 + n % p.Width, j = p.J0 + n / p.Width;
                float x = m_Ground.MinX + i * cell, z = m_Ground.MinZ + j * cell;
                from[n] = p.Frame.DistanceTo(x, z);
                bool bought = site != null && site.Land.Has(i, j);
                land[n] = bought || from[n] <= 0f;                                                // the yard does not spread
                p.Held[n] = bought || p.Frame.Plot.Contains(new Unity.Mathematics.float2(x, z));  // but it is paid for
            }

            float[] toLand = DistanceField.To(land, p.Width, p.Height, cell);
            p.Ring = new int[count];
            p.Before = new int[count];
            var state = new byte[count];   // 0 not come to yet, 1 may be dug, 2 may not
            var rings = new List<int>[last + 1];
            for (int n = 0; n < count; n++)
            {
                p.Ring[n] = Never;
                if (from[n] <= 0.5f * cell) Come(n, 0, -1);
            }

            for (int ring = 0; ring <= last; ring++)
            {
                for (int k = 0; rings[ring] != null && k < rings[ring].Count; k++)
                {
                    int n = rings[ring][k];
                    if (p.Ring[n] != ring) continue;   // come to sooner by another way
                    int i = n % p.Width, j = n / p.Width;
                    if (i > 0) Come(n - 1, ring, n);
                    if (i < p.Width - 1) Come(n + 1, ring, n);
                    if (j > 0) Come(n - p.Width, ring, n);
                    if (j < p.Height - 1) Come(n + p.Width, ring, n);
                }
            }

            void Come(int n, int ring, int before)
            {
                if (state[n] == 2) return;
                if (!p.Held[n])
                {
                    float distance = Math.Min(Math.Max(0f, from[n]), toLand[n] - 0.5f * cell);
                    ring = Math.Max(ring, Math.Max(1, (int)Math.Ceiling(distance / cell)));
                }

                if (ring > last || ring >= p.Ring[n]) return;
                if (state[n] == 0)
                {
                    int i = p.I0 + n % p.Width, j = p.J0 + n / p.Width;
                    bool may = i >= 1 && j >= 1 && i < m_Ground.SamplesX - 1 && j < m_Ground.SamplesZ - 1 &&
                               MayDig(p.Held[n], grants, free, site, m_Ground.MinX + i * cell, m_Ground.MinZ + j * cell, cell);
                    state[n] = may ? (byte)1 : (byte)2;
                    if (!may) return;
                }

                p.Ring[n] = ring;
                p.Before[n] = before;
                (rings[ring] ??= new List<int>()).Add(n);
            }
        }

        bool MayDig(bool held, List<PitGrant> grants, Func<float, float, bool> free, PitSite site, float x, float z, float cell)
        {
            if (!held)
            {
                bool covered = false;
                foreach (PitGrant grant in grants) covered |= grant.Contains(x, z);
                if (!covered || m_Book.Holds(x, z, site)) return false;
            }

            if (free == null) return true;

            // The ground between samples goes down with them: look between them too, so nothing narrow is missed.
            int steps = Math.Max(1, (int)Math.Ceiling(cell / 4f));
            for (int b = 0; b < steps; b++)
            {
                for (int a = 0; a < steps; a++)
                {
                    float px = x + ((a + 0.5f) / steps - 0.5f) * cell, pz = z + ((b + 0.5f) / steps - 0.5f) * cell;
                    if (!free(px, pz)) return false;
                }
            }

            return true;
        }

        /// <summary>How deep a sample is worth digging: to the bottom of the last bed whose cover, fill included, is no thicker than the mineral found by then.</summary>
        static float Worth(Plan p, int n)
        {
            float original = p.OriginalY[n], floorY = original - p.FullDepth, dugY = original - Math.Max(p.Ever[n], p.Dug[n]);
            float y = original - p.Dug[n], cover = 0f, mineral = 0f, worth = 0f;
            foreach (Bed b in p.Cells[n].Beds)
            {
                float top = Math.Min(Math.Min(b.TopY, dugY), y), bottom = Math.Max(b.BottomY, floorY);
                if (top <= bottom) continue;
                cover += y - top;
                mineral += top - bottom;
                y = bottom;
                if (cover <= mineral * MaxOverburdenRatio) worth = original - bottom;
            }

            return worth;
        }

        static Haul Take(Plan p, int stage)
        {
            var haul = new Haul();
            double area = p.Cell * (double)p.Cell;
            p.Each(stage, (n, target) =>
            {
                float topY = p.OriginalY[n] - Math.Max(p.Ever[n], p.Dug[n]), bottomY = p.OriginalY[n] - target;
                if (topY <= bottomY) return;
                CellBeds beds = p.Cells[n];
                if (!haul.ByCell.TryGetValue(beds, out double[] by)) haul.ByCell.Add(beds, by = new double[p.Kinds.Length]);
                foreach (Bed b in beds.Beds)
                {
                    float overlap = Math.Min(topY, b.TopY) - Math.Max(bottomY, b.BottomY);
                    if (overlap > 0f) by[b.Kind] += overlap * area * b.TonnesPerCubicMetre;
                }
            });

            foreach (CellBeds beds in p.AllCells)
            {
                if (!haul.ByCell.TryGetValue(beds, out double[] by)) continue;
                for (int k = 0; k < by.Length; k++)
                {
                    by[k] = Math.Min(by[k], beds.Left[k]);
                    haul.Tonnes += by[k];
                    haul.KnownTonnes += by[k] * beds.KnownShare[k];
                }
            }

            return haul;
        }

        /// <summary>The land bought to reach a stage, square metres.</summary>
        static double LandTo(Plan p, int stage)
        {
            p.At(stage, out _, out int rings);
            int samples = 0;
            for (int n = 0; n < p.Ring.Length; n++)
            {
                if (Buys(p, n, rings)) samples++;
            }

            return samples * (double)p.Cell * p.Cell;
        }

        static bool Buys(Plan p, int n, int rings) => !p.Held[n] && p.Bought[n] <= rings;

        /// <summary>The plan widened until it holds enough, or the pit may look no farther.</summary>
        Plan MakeFor(string resource, MapPoint at, int floorAreaM2, PitSite site, double tonnes, bool known, out Haul all)
        {
            for (float ahead = LookAheadM; ; ahead *= 2f)
            {
                Plan p = Make(resource, at, floorAreaM2, site, Math.Min(ahead, MostAheadM));
                all = Take(p, p.Stages);
                if (p.Widest || (known ? all.KnownTonnes : all.Tonnes) >= tonnes) return p;
            }
        }

        /// <summary>Whether surveys show so many tonnes at all under the permits near a site, whatever stands there: quick, and mostly the answer is no.</summary>
        bool KnownNear(string resource, MapPoint at, int floorAreaM2, PitSite site, double tonnes)
        {
            List<PitGrant> grants = GrantsOf(resource, at, site);
            PitFrame frame = FrameOf(at, floorAreaM2, site);
            float slack = HalfDiagonal(frame) + 2f * m_Ground.CellSize;
            float reach = Math.Min(Farthest(grants, at, frame), (site?.ReachM ?? 0f) + MostAheadM + SafetyStripM) + slack;
            List<(int i, int j)> cells = m_Deposits.CellsAround(at.X, at.Z, reach + 32f);
            double known = 0;
            foreach (ResourceKind kind in ResourceDeposits.ForIndustryResource(resource))
            {
                foreach ((int i, int j) in cells)
                {
                    double shown = m_Deposits.KnownOriginal(kind, i, j), original = shown > 0 ? m_Deposits.Original(kind, i, j) : 0;
                    if (!(original > 0)) continue;
                    known += shown * Math.Max(0.0, 1.0 - m_Deposits.ExtractedAt(kind, i, j) / original);
                    if (known >= tonnes) return true;
                }
            }

            return false;
        }

        // ---- What sites ask ----------------------------------------------------

        /// <summary>Whether surveys show at least so many tonnes a pit at a site could take out. Changes nothing.</summary>
        public bool Shows(string resource, MapPoint at, int floorAreaM2, double tonnes)
        {
            PitSite site = m_Book.Find(resource, at);
            if (!KnownNear(resource, at, floorAreaM2, site, tonnes)) return false;
            MakeFor(resource, at, floorAreaM2, site, tonnes, true, out Haul all);
            return all.KnownTonnes >= tonnes;
        }

        /// <summary>What a pit can still take out, tonnes: exact when it is little, else at least two years of its first workers' output and one of a full site's, with what goes before it digs again.</summary>
        public double Remaining(string resource, MapPoint at, int floorAreaM2, in SiteOutput output)
        {
            PitSite site = Site(resource, at, floorAreaM2);
            if (site.MeasureInDays > 0)
            {
                if (site.LeftTonnes < output.StartYearTonnes) site.MeasureInDays--;
                return site.LeftTonnes;
            }

            Plan p = MakeFor(resource, at, floorAreaM2, site, Enough(output), false, out Haul all);
            Measured(site, p, all.Tonnes, output);
            return site.LeftTonnes;
        }

        /// <summary>
        /// What is measured is at least a full site's year and what it hauls until the next blast measures again: a site
        /// slows once less than a year is left (<see cref="EconomyTuning.ExhaustedPermille"/>), never for want of looking.
        /// </summary>
        static double Enough(in SiteOutput output) => Math.Max(2 * output.StartYearTonnes, output.FullYearTonnes * (1.0 + (BlastDays + 1) / 365.0));

        PitSite Site(string resource, MapPoint at, int floorAreaM2)
        {
            PitSite site = m_Book.Find(resource, at);
            site ??= m_Book.Open(resource, at, FrameOf(at, floorAreaM2, null), new PitLand(m_Ground.MinX, m_Ground.MinZ, m_Ground.CellSize));
            foreach (PitGrant grant in GrantsOf(resource, at, site)) site.Granted(grant);
            return site;
        }

        void Measured(PitSite site, Plan p, double groundTonnes, in SiteOutput output)
        {
            site.LeftTonnes = site.LooseTonnes + groundTonnes;
            site.MeasureInDays = MeasureEveryDays;

            // The pit has now seen for itself what the surveys guessed.
            if (site.LeftTonnes >= output.StartYearTonnes || !p.Widest) return;
            foreach (CellBeds beds in p.AllCells)
            {
                foreach (ResourceKind kind in p.Kinds) m_Deposits.RecordSurvey(kind, beds.I, beds.J, 0);
            }
        }

        /// <summary>
        /// Hauls up to so many tonnes out of a pit, digging first when too
        /// little lies loose: deeper while its land allows, then wider, buying
        /// what the firm can pay for. Returns what it got.
        /// </summary>
        public double Haulage(string resource, MapPoint at, int floorAreaM2, double tonnes, in SiteOutput output)
        {
            if (!(tonnes > 0)) return 0;
            PitSite site = Site(resource, at, floorAreaM2);
            if (site.RestDays > 0) site.RestDays--;
            else if (site.LooseTonnes < tonnes)
            {
                double dug = Blast(site, floorAreaM2, Math.Max(tonnes * BlastDays, tonnes - site.LooseTonnes), output);
                if (dug < tonnes * MeasureEveryDays) site.RestDays = MeasureEveryDays;
            }

            double got = Math.Min(tonnes, site.LooseTonnes);
            site.LooseTonnes -= got;
            site.LeftTonnes = Math.Max(site.LooseTonnes, site.LeftTonnes - got);
            return got;
        }

        /// <summary>Digs so many tonnes, or what there is and the firm can pay the land for. Returns what came loose.</summary>
        double Blast(PitSite site, int floorAreaM2, double wanted, in SiteOutput output)
        {
            Plan p = MakeFor(site.Resource, site.At, floorAreaM2, site, Math.Max(wanted, Enough(output)), false, out Haul all);
            int stage = Cheapest(p, p.Stages, Math.Min(wanted, all.Tonnes * WorthReaching));
            long money = Math.Max(0, m_Around?.LandMoney(site.Resource, site.At) ?? long.MaxValue);
            if (Price(p, stage) > money)
            {
                stage = First(stage, s => Price(p, s) > money) - 1;
                stage = Cheapest(p, stage, Take(p, stage).Tonnes * WorthReaching);
            }

            Haul haul = Take(p, stage);
            if (haul.Tonnes > 0) Dig(site, p, stage, haul);
            Measured(site, p, Math.Max(0.0, all.Tonnes - haul.Tonnes), output);
            return haul.Tonnes;
        }

        /// <summary>The first stage that yields so many tonnes: no land is bought past it.</summary>
        static int Cheapest(Plan p, int last, double tonnes) => First(last, s => Take(p, s).Tonnes >= tonnes);

        static long Price(Plan p, int stage) => (long)Math.Ceiling(LandTo(p, stage) * LandCentsPerM2);

        /// <summary>The first stage up to a last one at which a test holds; the last when none does. The test holds for every stage after the first.</summary>
        static int First(int last, Func<int, bool> holds)
        {
            int low = 0, high = last;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (holds(middle)) high = middle;
                else low = middle + 1;
            }

            return low;
        }

        void Dig(PitSite site, Plan p, int stage, Haul haul)
        {
            long price = Price(p, stage);
            if (price > 0) m_Around?.BuyLand(site.Resource, site.At, price);
            p.At(stage, out float depth, out int rings);
            if (price > 0) Buy(site, p, rings);
            float minX = float.PositiveInfinity, minZ = minX, maxX = float.NegativeInfinity, maxZ = maxX;
            p.Each(stage, (n, target) =>
            {
                int i = p.I0 + n % p.Width, j = p.J0 + n / p.Width;
                m_Ground.SetDelta(i, j, -target);
                if (target > p.Ever[n]) m_Ever.Set(i, j, target);
                float x = m_Ground.MinX + i * p.Cell, z = m_Ground.MinZ + j * p.Cell;
                minX = Math.Min(minX, x);
                minZ = Math.Min(minZ, z);
                maxX = Math.Max(maxX, x);
                maxZ = Math.Max(maxZ, z);
            });

            m_Ever.Flush();
            for (int k = 0; k < p.Kinds.Length; k++)
            {
                NumberLayer taken = null;
                foreach (CellBeds beds in p.AllCells)
                {
                    if (!haul.ByCell.TryGetValue(beds, out double[] by) || !(by[k] > 0)) continue;
                    taken ??= m_Deposits.Extracted(p.Kinds[k]);
                    taken.Add(beds.I, beds.J, (float)by[k]);
                }

                taken?.Flush();
            }

            site.DepthM = depth;
            site.LooseTonnes += haul.Tonnes;
            m_Book.Changed();
            m_Ground.Commit(minX - p.Cell, minZ - p.Cell, maxX + p.Cell, maxZ + p.Cell);
        }

        void Buy(PitSite site, Plan p, int rings)
        {
            site.Land.Reserve(p.I0, p.J0, p.I0 + p.Width - 1, p.J0 + p.Height - 1);
            for (int n = 0; n < p.Ring.Length; n++)
            {
                if (!Buys(p, n, rings)) continue;
                int i = p.I0 + n % p.Width, j = p.J0 + n / p.Width;
                site.Land.Add(i, j);
                site.ReachM = Math.Max(site.ReachM, p.Frame.DistanceTo(m_Ground.MinX + i * p.Cell, m_Ground.MinZ + j * p.Cell));
            }
        }
    }
}
