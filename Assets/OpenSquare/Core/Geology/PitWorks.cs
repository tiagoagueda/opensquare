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
    /// over the whole of its permit area, buying empty land ring by ring. It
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

            /// <summary>Where the pit stands now; its stages first deepen it, then widen it.</summary>
            public float DepthM, ReachM;
            public int DepthStages, Stages;

            /// <summary>Whether no ground beyond the window could add to it.</summary>
            public bool Whole;

            public bool[] Open;
            public float[] From;       // metres from the ground behind the yard
            public float[] Dug, Ever;  // metres below the original ground, now and ever
            public float[] Cap;        // the deepest each sample may go for everything but the pit's reach
            public float[] OriginalY;
            public CellBeds[] Cells;   // by sample
            public List<CellBeds> AllCells;

            public void At(int stage, out float depth, out float reach)
            {
                depth = Math.Min(FullDepth, DepthM + Math.Min(stage, DepthStages) * OpenPits.DepthStep);
                reach = ReachM + Math.Max(0, stage - DepthStages) * Cell;
            }

            /// <summary>How deep a sample goes at a stage, or 0 where it is not dug further.</summary>
            public float Target(int n, float depth, float reach)
            {
                if (!(Cap[n] > Dug[n] + Sliver)) return 0f;
                float inset = reach - From[n];
                if (inset <= 0f) return 0f;
                float t = Math.Min(Math.Min(depth, Cap[n]), OpenPits.WallDepth(Resource, inset));
                return t > Dug[n] + Sliver ? t : 0f;
            }
        }

        /// <summary>What digging a plan to a stage takes out.</summary>
        sealed class Haul
        {
            public double Tonnes, KnownTonnes;
            public readonly Dictionary<CellBeds, double[]> ByCell = new Dictionary<CellBeds, double[]>();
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
                ReachM = site?.ReachM ?? 0f,
            };
            if (site != null) p.Frame = site.Frame;
            else if (m_Around == null || !m_Around.FrameOf(at, out p.Frame)) p.Frame = PitFrame.Square(at, floorAreaM2);

            var permits = new List<ExtractionPermit>();
            if (m_Permits != null)
            {
                foreach (ExtractionPermit permit in m_Permits.All)
                {
                    if (permit.Resource == resource && permit.Contains(at)) permits.Add(permit);
                }
            }

            // The farthest a permit reaches from the plot; nothing without one.
            float farthest = 0f;
            foreach (ExtractionPermit permit in permits)
            {
                float dx = permit.Centre.X - at.X, dz = permit.Centre.Z - at.Z;
                farthest = Math.Max(farthest, (float)Math.Sqrt(dx * dx + dz * dz) + permit.RadiusM);
            }

            float cell = p.Cell;
            float halfDiagonal = (float)Math.Sqrt(p.Frame.Plot.HalfSize.x * p.Frame.Plot.HalfSize.x + p.Frame.Plot.HalfSize.y * p.Frame.Plot.HalfSize.y);
            float strip = Math.Max(SafetyStripM + 0.7f * cell, 1.5f * cell);
            float margin = strip + 2f * cell;
            float most = Math.Max(p.ReachM, farthest + halfDiagonal);
            float ahead = Math.Min(most, p.ReachM + lookAheadM);
            float cx = p.Frame.Plot.Centre.x, cz = p.Frame.Plot.Centre.y;
            float half = halfDiagonal + ahead + margin;
            Func<float, float, bool> free = m_Around?.FreeLand(at, cx - half, cz - half, cx + half, cz + half, p.FullDepth);
            if (free == null)
            {
                permits.Clear();
                most = ahead = p.ReachM;
            }

            p.Whole = ahead >= most;
            p.DepthStages = (int)Math.Ceiling(Math.Max(0f, p.FullDepth - p.DepthM) / OpenPits.DepthStep);
            p.Stages = p.DepthStages + (int)Math.Ceiling(Math.Max(0f, ahead - p.ReachM) / cell);

            p.I0 = (int)Math.Floor((cx - half - m_Ground.MinX) / cell);
            p.J0 = (int)Math.Floor((cz - half - m_Ground.MinZ) / cell);
            p.Width = (int)Math.Ceiling((cx + half - m_Ground.MinX) / cell) - p.I0 + 1;
            p.Height = (int)Math.Ceiling((cz + half - m_Ground.MinZ) / cell) - p.J0 + 1;
            int count = p.Width * p.Height;
            p.From = new float[count];
            p.Dug = new float[count];
            p.Ever = new float[count];
            p.Cap = new float[count];
            p.OriginalY = new float[count];
            p.Cells = new CellBeds[count];
            p.AllCells = new List<CellBeds>();
            var blocked = new bool[count];
            for (int n = 0; n < count; n++)
            {
                int i = p.I0 + n % p.Width, j = p.J0 + n / p.Width;
                float x = m_Ground.MinX + i * cell, z = m_Ground.MinZ + j * cell;
                p.From[n] = p.Frame.DistanceTo(x, z);
                blocked[n] = i < 1 || j < 1 || i >= m_Ground.SamplesX - 1 || j >= m_Ground.SamplesZ - 1 || !MayDig(p.Frame, permits, free, site, x, z, cell);
            }

            p.Open = Joined(p, blocked);
            for (int n = 0; n < count; n++) blocked[n] = !p.Open[n];
            float[] toBlocked = DistanceField.To(blocked, p.Width, p.Height, cell);

            // Ground that does not pay stays, with no strip: only the pit's own wall. So does the yard.
            var barren = new bool[count];
            var reach = new float[count];
            var cells = new Dictionary<(int, int), CellBeds>();
            for (int n = 0; n < count; n++)
            {
                if (!p.Open[n]) continue;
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

            return p;
        }

        bool MayDig(in PitFrame frame, List<ExtractionPermit> permits, Func<float, float, bool> free, PitSite site, float x, float z, float cell)
        {
            bool own = frame.Plot.Contains(new Unity.Mathematics.float2(x, z));
            if (!own)
            {
                bool covered = false;
                foreach (ExtractionPermit permit in permits)
                {
                    float dx = permit.Centre.X - x, dz = permit.Centre.Z - z;
                    if (dx * dx + dz * dz <= (float)permit.RadiusM * permit.RadiusM)
                    {
                        covered = true;
                        break;
                    }
                }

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

        /// <summary>The open samples a digger can get to from the plot without crossing a blocked one.</summary>
        static bool[] Joined(Plan p, bool[] blocked)
        {
            var joined = new bool[blocked.Length];
            var next = new Queue<int>();
            for (int n = 0; n < blocked.Length; n++)
            {
                if (blocked[n] || p.From[n] > 0.5f * p.Cell) continue;
                joined[n] = true;
                next.Enqueue(n);
            }

            while (next.Count > 0)
            {
                int n = next.Dequeue();
                int i = n % p.Width, j = n / p.Width;
                if (i > 0) Step(n - 1);
                if (i < p.Width - 1) Step(n + 1);
                if (j > 0) Step(n - p.Width);
                if (j < p.Height - 1) Step(n + p.Width);
            }

            return joined;

            void Step(int m)
            {
                if (blocked[m] || joined[m]) return;
                joined[m] = true;
                next.Enqueue(m);
            }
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
            p.At(stage, out float depth, out float reach);
            var haul = new Haul();
            double area = p.Cell * (double)p.Cell;
            for (int n = 0; n < p.Cap.Length; n++)
            {
                float target = p.Target(n, depth, reach);
                if (target <= 0f) continue;
                float topY = p.OriginalY[n] - Math.Max(p.Ever[n], p.Dug[n]), bottomY = p.OriginalY[n] - target;
                if (topY <= bottomY) continue;
                CellBeds beds = p.Cells[n];
                if (!haul.ByCell.TryGetValue(beds, out double[] by)) haul.ByCell.Add(beds, by = new double[p.Kinds.Length]);
                foreach (Bed b in beds.Beds)
                {
                    float overlap = Math.Min(topY, b.TopY) - Math.Max(bottomY, b.BottomY);
                    if (overlap > 0f) by[b.Kind] += overlap * area * b.TonnesPerCubicMetre;
                }
            }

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
            p.At(stage, out _, out float reach);
            if (reach <= p.ReachM) return 0;
            int samples = 0;
            for (int n = 0; n < p.Open.Length; n++)
            {
                if (p.Open[n] && p.From[n] > p.ReachM && p.From[n] <= reach && !InPlot(p, n)) samples++;
            }

            return samples * (double)p.Cell * p.Cell;
        }

        static bool InPlot(Plan p, int n) => p.From[n] <= 0f;

        /// <summary>The plan widened until it holds enough or there is no more ground.</summary>
        Plan MakeFor(string resource, MapPoint at, int floorAreaM2, PitSite site, double tonnes, bool known, out Haul all)
        {
            for (float ahead = LookAheadM; ; ahead *= 2f)
            {
                Plan p = Make(resource, at, floorAreaM2, site, ahead);
                all = Take(p, p.Stages);
                if (p.Whole || (known ? all.KnownTonnes : all.Tonnes) >= tonnes) return p;
            }
        }

        // ---- What sites ask ----------------------------------------------------

        /// <summary>Whether surveys show at least so many tonnes a pit at a site could take out. Changes nothing.</summary>
        public bool Shows(string resource, MapPoint at, int floorAreaM2, double tonnes)
        {
            MakeFor(resource, at, floorAreaM2, m_Book.Find(resource, at), tonnes, true, out Haul all);
            return all.KnownTonnes >= tonnes;
        }

        /// <summary>What a pit can still take out, tonnes: exact when it is little, else at least two years of its first workers' output and one of a full site's.</summary>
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

        static double Enough(in SiteOutput output) => Math.Max(2 * output.StartYearTonnes, output.FullYearTonnes);

        PitSite Site(string resource, MapPoint at, int floorAreaM2)
        {
            PitSite site = m_Book.Find(resource, at);
            if (site != null) return site;
            if (m_Around == null || !m_Around.FrameOf(at, out PitFrame frame)) frame = PitFrame.Square(at, floorAreaM2);
            return m_Book.Open(resource, at, frame);
        }

        void Measured(PitSite site, Plan p, double groundTonnes, in SiteOutput output)
        {
            site.LeftTonnes = site.LooseTonnes + groundTonnes;
            site.MeasureInDays = MeasureEveryDays;

            // The pit has now seen for itself what the surveys guessed.
            if (site.LeftTonnes >= output.StartYearTonnes || !p.Whole) return;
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
            if (site.LooseTonnes < tonnes) Blast(site, floorAreaM2, Math.Max(tonnes * BlastDays, tonnes - site.LooseTonnes), output);
            double got = Math.Min(tonnes, site.LooseTonnes);
            site.LooseTonnes -= got;
            site.LeftTonnes = Math.Max(site.LooseTonnes, site.LeftTonnes - got);
            return got;
        }

        void Blast(PitSite site, int floorAreaM2, double wanted, in SiteOutput output)
        {
            Plan p = MakeFor(site.Resource, site.At, floorAreaM2, site, Math.Max(wanted, Enough(output)), false, out Haul all);
            int stage = First(p.Stages, s => Take(p, s).Tonnes >= wanted);
            long money = Math.Max(0, m_Around?.LandMoney(site.Resource, site.At) ?? long.MaxValue);
            if (Price(p, stage) > money) stage = First(stage, s => Price(p, s) > money) - 1;
            Haul haul = Take(p, stage);
            if (haul.Tonnes > 0) Dig(site, p, stage, haul);
            Measured(site, p, Math.Max(0.0, all.Tonnes - haul.Tonnes), output);
        }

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
            p.At(stage, out float depth, out float reach);
            float minX = float.PositiveInfinity, minZ = minX, maxX = float.NegativeInfinity, maxZ = maxX;
            for (int n = 0; n < p.Cap.Length; n++)
            {
                float target = p.Target(n, depth, reach);
                if (target <= 0f) continue;
                int i = p.I0 + n % p.Width, j = p.J0 + n / p.Width;
                m_Ground.SetDelta(i, j, -target);
                if (target > p.Ever[n]) m_Ever.Set(i, j, target);
                float x = m_Ground.MinX + i * p.Cell, z = m_Ground.MinZ + j * p.Cell;
                minX = Math.Min(minX, x);
                minZ = Math.Min(minZ, z);
                maxX = Math.Max(maxX, x);
                maxZ = Math.Max(maxZ, z);
            }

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
            site.ReachM = reach;
            site.LooseTonnes += haul.Tonnes;
            m_Book.Changed();
            m_Ground.Commit(minX - p.Cell, minZ - p.Cell, maxX + p.Cell, maxZ + p.Cell);
        }
    }
}
